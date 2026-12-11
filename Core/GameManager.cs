using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Entities;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Core
{
    // Runs the simulation of the current level: player, enemies, projectiles,
    // machinery and pickups. Story reactions are left to GameplayScene,
    // which listens to the events below.
    public class GameManager
    {
        public Level CurrentLevel { get; private set; }
        public LevelInfo Info => CurrentLevel?.Info;
        public Player Player { get; private set; }

        public Door ActiveDoor { get; private set; }
        public PowerSwitch NearSwitch { get; private set; }

        public bool ChangeLevelRequested { get; private set; }
        public string NextLevel { get; private set; }

        // Persistent progress (collected items, flags). Set by GameplayScene.
        public SaveData Save;

        // Extra exit condition only the story knows about (e.g. "met M-4")
        public Func<bool> ExtraDoorCondition;

        public event Action<Enemy> EnemyKilled;
        public event Action<Enemy, bool, int> EnemyHit;   // enemy, damage landed, side R-01 hit from
        public event Action<string> HealthUpgradeCollected;
        public event Action<DataFragment> FragmentCollected;
        public event Action<PowerSwitch> SwitchActivated;
        public event Action<StoryTrigger> TriggerEntered;
        public event Action<Boss> BossDefeated;
        public event Action<Boss> BossDespawned;

        // side content
        public event Action<int> ScrapCollected;
        public event Action<ItemPickup> ItemCollected;
        public event Action<Keycard> KeycardCollected;
        public event Action<ScrapCache> CacheOpened;
        public event Action<DynamicBlock> BlockOpened;

        public Npc NearNpc { get; private set; }
        public Panel NearPanel { get; private set; }

        private readonly WorldManager _worldManager;
        private readonly ParticleManager _particles;
        private readonly List<Projectile> _projectiles;
        private readonly PlayerData _playerData;

        private readonly HashSet<Enemy> _hitThisSwing = new();

        // reused list for "tiles near this entity" queries (no per-frame allocations)
        private readonly List<Rectangle> _nearSolids = new(64);

        // enemies further than this from the player stop updating until you come back
        private const float SleepDistance = 1500f;
        private readonly List<Enemy> _pendingSpawns = new();

        public GameManager(ParticleManager particles, List<Projectile> projectiles)
        {
            _particles = particles;
            _projectiles = projectiles;
            _playerData = new PlayerData();
            _worldManager = new WorldManager(particles);
        }

        // =====================================================
        // LOADING
        // =====================================================

        public void LoadFromSave(SaveData save)
        {
            Save = save;

            _worldManager.LoadLevel(save.CurrentLevel);
            CurrentLevel = _worldManager.CurrentLevel;

            Vector2 spawn = save.HasCheckpoint
                ? new Vector2(save.CheckpointX, save.CheckpointY)
                : CurrentLevel._spawnPoint;

            Player = new Player(spawn);
            Player.RestoreFromSave(save.EvolutionStage, save.MaxHealth, spawn);
            _playerData.Save(Player);

            ApplySaveState();
            _projectiles.Clear();
        }

        public void ChangeLevel(string levelName)
        {
            PlayerData data = Player.GetPlayerData();

            _worldManager.LoadLevel(levelName);
            CurrentLevel = _worldManager.CurrentLevel;

            Player.position = CurrentLevel._spawnPoint;
            Player.LoadPlayerData(data);
            Player.SpawnPoint = CurrentLevel._spawnPoint;
            Player.ResetVelocity();

            ApplySaveState();
            _projectiles.Clear();
        }

        // Re-apply things already done in this level (after loading a save)
        private void ApplySaveState()
        {
            if (Save == null)
                return;

            string id = Info.Id;

            for (int i = 0; i < CurrentLevel._healthUpgrades.Count; i++)
            {
                if (Save.CollectedItems.Contains(HealthUpgradeKey(i)))
                    CurrentLevel._healthUpgrades[i].IsCollected = true;
            }

            foreach (DataFragment fragment in CurrentLevel._fragments)
                fragment.Collected = Save.CollectedItems.Contains(fragment.Key);

            foreach (PowerSwitch powerSwitch in CurrentLevel._switches)
                powerSwitch.On = Save.CollectedItems.Contains(powerSwitch.Key);

            int relaysRemoved = CurrentLevel._enemies.RemoveAll(e =>
                e.Type == EnemyType.Relay && e.Tag != null && Save.CollectedItems.Contains(e.Tag));

            CurrentLevel.RelaysDestroyed += relaysRemoved;

            if (Save.Flags.Contains("boss:" + id))
            {
                CurrentLevel._enemies.RemoveAll(e => e is Boss);
                CurrentLevel.BossDefeated = true;
            }

            foreach (EvolutionCore core in CurrentLevel._evolutionCores)
            {
                if (core.TargetEvolutionStage <= Player.EvolutionStage)
                    core.Collected = true;
            }

            UpdateMachines();

            // CollectedItems holds the ones already handed over to their owner
            foreach (ItemPickup item in CurrentLevel._items)
                item.Collected = Save.Items.Contains(item.Key) || Save.CollectedItems.Contains(item.Key);

            foreach (Keycard card in CurrentLevel._keycards)
                card.Collected = Save.Items.Contains(card.Key);

            foreach (ScrapCache cache in CurrentLevel._caches)
                cache.Opened = Save.CollectedItems.Contains(cache.Key);

            foreach (Panel panel in CurrentLevel._panels)
                panel.Done = Save.CollectedItems.Contains(panel.Key);

            foreach (DynamicBlock block in CurrentLevel._blocks)
            {
                if (block.Kind != BlockKind.PlateGate && Save.CollectedItems.Contains(block.SaveKey(Info.Id)))
                {
                    CurrentLevel.SetBlockOpen(block, true);
                    block.OpenAmount = 1f;
                }
            }

            Player.Anchors = CurrentLevel._anchors;
        }

        public string HealthUpgradeKey(int index) => CurrentLevel.CurrentLevelName + ":hp" + index;

        // =====================================================
        // UPDATE
        // =====================================================

        public void Update(GameTime gameTime, InputManager input)
        {
            if (CurrentLevel == null || Player == null)
                return;

            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

            _worldManager.Update(gameTime, Player);
            Player.RideMovingPlatform(NearSolids(Player.Bounds, 72));

            UpdateConveyorPush();

            List<Rectangle> nearPlayer = NearSolids(Player.Bounds, 72);
            AddCrates(nearPlayer);

            Player.Update(gameTime, input, _projectiles, nearPlayer, CurrentLevel._movingPlatforms);

            List<Rectangle> collide = NearSolids(Player.Bounds, 72);
            AddCrates(collide);
            Player.ApplyCollision(collide, dt);

            UpdateCrates(input, dt);
            UpdatePlates();
            UpdateBlocks(dt);
            UpdateSideContent(dt);
            Player.ApplyPlatformCollision(CurrentLevel._movingPlatforms, dt);

            if (Player.AttackStarted)
                _hitThisSwing.Clear();

            foreach (Crusher crusher in CurrentLevel._crushers)
                crusher.Update(dt, Player, CurrentLevel._enemies, _particles);

            foreach (Spikes spikes in CurrentLevel._spikes)
                spikes.Update(Player);

            foreach (FlameVent vent in CurrentLevel._flameVents)
                vent.Update(dt, Player, _particles);

            UpdatePickups(dt);
            UpdateSwitches(input, dt);
            UpdateTriggers();
            UpdateDoors(gameTime, input);
            UpdateEnemies(gameTime);
            UpdateProjectiles(gameTime);

            CurrentLevel.M4?.Update(dt, Player);

            Player.CheckEnemyCollision(CurrentLevel._enemies);
            Player.CheckDeath();
        }

        private void UpdateConveyorPush()
        {
            Player.ConveyorPush = 0;

            if (CurrentLevel.MachinesDisabled)
                return;

            Rectangle feet = new Rectangle(Player.Bounds.X + 2, Player.Bounds.Bottom, Player.Bounds.Width - 4, 2);

            foreach (Conveyor conveyor in CurrentLevel._conveyors)
            {
                if (feet.Intersects(conveyor.Bounds))
                {
                    Player.ConveyorPush = conveyor.Direction * Conveyor.Speed;
                    return;
                }
            }
        }

        private void UpdatePickups(float dt)
        {
            foreach (var collectible in CurrentLevel._collectibles)
            {
                if (!collectible.IsCollected && Player.Bounds.Intersects(collectible.Bounds))
                {
                    collectible.Collect(Player);
                    AudioManager.Play("collect_crystal");

                    // energy cells repair one point of damage
                    if (Player.Health < Player.MaxHealth)
                        Player.Health++;
                    _particles.SpawnExplosion(collectible.Position, Color.Yellow);
                }
            }

            foreach (DataFragment fragment in CurrentLevel._fragments)
            {
                fragment.Update(dt);

                if (!fragment.Collected && Player.Bounds.Intersects(fragment.Bounds))
                {
                    fragment.Collected = true;
                    _particles.SpawnExplosion(fragment.Position, Color.MediumPurple);
                    FragmentCollected?.Invoke(fragment);
                }
            }

            foreach (var core in CurrentLevel._evolutionCores)
            {
                if (!core.Collected && Player.Bounds.Intersects(core.Bounds))
                {
                    int oldStage = Player.EvolutionStage;
                    core.Collect(Player);

                    if (Player.EvolutionStage > oldStage)
                        _particles.SpawnExplosion(core.Position, Color.Cyan);
                }
            }

            for (int i = 0; i < CurrentLevel._healthUpgrades.Count; i++)
            {
                var upgrade = CurrentLevel._healthUpgrades[i];

                if (!upgrade.IsCollected && Player.Bounds.Intersects(upgrade.Bounds))
                {
                    upgrade.Collect(Player);
                    HealthUpgradeCollected?.Invoke(HealthUpgradeKey(i));
                    _particles.SpawnExplosion(upgrade.Position, Color.Red);
                }
            }
        }

        private void UpdateSwitches(InputManager input, float dt)
        {
            NearSwitch = null;

            foreach (PowerSwitch powerSwitch in CurrentLevel._switches)
            {
                powerSwitch.Update(dt);
                powerSwitch.IsPlayerNear = !powerSwitch.On && Player.Bounds.Intersects(powerSwitch.InteractArea);

                if (powerSwitch.IsPlayerNear)
                    NearSwitch = powerSwitch;
            }

            if (NearSwitch != null && input.InteractPressed())
            {
                NearSwitch.On = true;
                AudioManager.Play("switch");
                _particles.SpawnExplosion(NearSwitch.Bounds.Center.ToVector2(), Color.LimeGreen);

                UpdateMachines();
                SwitchActivated?.Invoke(NearSwitch);
            }
        }

        // all switches on -> machinery stops (if the level says so)
        private void UpdateMachines()
        {
            CurrentLevel.MachinesDisabled =
                Info.SwitchesStopMachines &&
                CurrentLevel.SwitchesTotal > 0 &&
                CurrentLevel.SwitchesOn == CurrentLevel.SwitchesTotal;

            foreach (Crusher crusher in CurrentLevel._crushers)
                crusher.Disabled = CurrentLevel.MachinesDisabled;
        }

        private void UpdateTriggers()
        {
            foreach (StoryTrigger trigger in CurrentLevel._triggers)
            {
                if (!trigger.Fired && Player.Bounds.Intersects(trigger.Bounds))
                {
                    trigger.Fired = true;
                    TriggerEntered?.Invoke(trigger);
                }
            }
        }

        public bool ExitOpen =>
            CurrentLevel.RequirementsMet() &&
            (ExtraDoorCondition?.Invoke() ?? true);

        private void UpdateDoors(GameTime gameTime, InputManager input)
        {
            bool open = ExitOpen;

            ActiveDoor = null;

            foreach (var door in CurrentLevel._doors)
            {
                door.CanOpen = open;
                door.IsPlayerNear = Player.Bounds.Intersects(door.Bounds);
                door.Update(gameTime);

                if (!door.IsPlayerNear)
                    continue;

                ActiveDoor = door;

                if (door.CanOpen && input.InteractPressed() && !string.IsNullOrEmpty(door.DestinationLevel))
                {
                    _playerData.Save(Player);
                    ChangeLevelRequested = true;
                    NextLevel = door.DestinationLevel;
                    AudioManager.Play("door_open");
                    break;
                }
            }
        }

        private void UpdateEnemies(GameTime gameTime)
        {
            List<Enemy> enemies = CurrentLevel._enemies;
            Enemy.All = enemies;

            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                Enemy enemy = enemies[i];

                // off-screen regulars sleep; bosses and lockdown waves always run
                bool asleep =
                    !(enemy is Boss) && enemy.Tag != "ambush" &&
                    Vector2.DistanceSquared(enemy.Center, Player.Center) > SleepDistance * SleepDistance;

                if (enemy is Boss walker)
                    walker.Pools = CurrentLevel._acidPools;

                if (!asleep)
                    enemy.Update(gameTime, NearSolids(enemy.Bounds, enemy is Boss ? 96 : 64), Player, _projectiles);

                // melee
                if (!enemy.IsDead && !enemy.Despawned &&
                    PixelCollision.Overlaps(enemy.GetShape(), Player.AttackHitbox) &&
                    _hitThisSwing.Add(enemy))
                {
                    int side = Player.Center.X < enemy.Center.X ? -1 : 1;
                    bool landed = enemy.TakeHit(Player.MeleeDamage, false, side);

                    _particles.SpawnSparks(enemy.Center, landed ? Color.Orange : Color.White, landed ? 12 : 6);
                    EnemyHit?.Invoke(enemy, landed, side);
                }

                if (enemy is Boss boss && boss.SpawnedEnemies.Count > 0)
                {
                    _pendingSpawns.AddRange(boss.SpawnedEnemies);
                    boss.SpawnedEnemies.Clear();
                }

                if (enemy.IsDead)
                {
                    if (enemy is Boss defeated)
                    {
                        CurrentLevel.BossDefeated = true;
                        BossDefeated?.Invoke(defeated);
                    }
                    else if (enemy.Type == EnemyType.Relay)
                    {
                        CurrentLevel.RelaysDestroyed++;
                        SpawnWave(enemy);
                    }

                    EnemyKilled?.Invoke(enemy);
                    _particles.SpawnExplosion(enemy.Center, Color.Red);
                    DropScrap(enemy);
                    enemies.RemoveAt(i);
                }
                else if (enemy.Despawned)
                {
                    if (enemy is Boss gone)
                        BossDespawned?.Invoke(gone);

                    _particles.SpawnExplosion(enemy.Center, Color.Gray);
                    enemies.RemoveAt(i);
                }
            }

            if (_pendingSpawns.Count > 0)
            {
                enemies.AddRange(_pendingSpawns);
                _pendingSpawns.Clear();
            }
        }

        // Destroying a relay calls in reinforcements from the nearest spawn points
        private void SpawnWave(Enemy relay)
        {
            if (CurrentLevel._waveSpawns.Count == 0)
                return;

            EnemyType[] wave = CurrentLevel.RelaysDestroyed switch
            {
                1 => new[] { EnemyType.Normal, EnemyType.Fast },
                2 => new[] { EnemyType.Normal, EnemyType.Laser, EnemyType.Fast },
                3 => new[] { EnemyType.Tank, EnemyType.Fast, EnemyType.Laser },
                _ => new[] { EnemyType.Tank, EnemyType.Normal, EnemyType.Fast, EnemyType.Laser }
            };

            List<Vector2> points = CurrentLevel._waveSpawns
                .OrderBy(p => Vector2.DistanceSquared(p, relay.Center))
                .Take(2)
                .ToList();

            for (int i = 0; i < wave.Length; i++)
            {
                Vector2 point = points[i % points.Count];
                _pendingSpawns.Add(new Enemy(point, wave[i]));
                _particles.SpawnExplosion(point + new Vector2(16, 16), Color.Cyan);
            }

            AudioManager.Play("alarm", 0.7f);
        }

        private void UpdateProjectiles(GameTime gameTime)
        {
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                Projectile projectile = _projectiles[i];
                projectile.Update(gameTime, NearSolids(projectile.Bounds, 32));

                if (projectile.FromPlayer)
                {
                    foreach (Enemy enemy in CurrentLevel._enemies)
                    {
                        if (projectile.HitEnemy(enemy))
                            break;
                    }
                }
                else
                {
                    projectile.HitPlayer(Player);
                }

                if (projectile.IsDead)
                    _projectiles.RemoveAt(i);
            }
        }

        // =====================================================
        // DRAW / MISC
        // =====================================================

        public void Draw(SpriteBatch spriteBatch)
        {
            if (CurrentLevel == null)
                return;

            _worldManager.Draw(spriteBatch);
            Player.Draw(spriteBatch);

            foreach (var projectile in _projectiles)
                projectile.Draw(spriteBatch);
        }

// =====================================================
        // SIDE CONTENT
        // =====================================================

        private void AddCrates(List<Rectangle> solids)
        {
            foreach (Crate crate in CurrentLevel._crates)
            {
                if (Vector2.DistanceSquared(crate.Position, Player.position) < 160 * 160)
                    solids.Add(crate.Bounds);
            }
        }

        // R-01 pushes a crate by walking into its side while both are on the ground
        private void UpdateCrates(InputManager input, float dt)
        {
            foreach (Crate crate in CurrentLevel._crates)
            {
                crate.Update(dt, NearSolids(crate.Bounds, 40));

                Rectangle p = Player.Bounds;
                Rectangle c = crate.Bounds;
                bool overlapY = p.Bottom > c.Top + 6 && p.Top < c.Bottom - 2;

                if (!overlapY)
                    continue;

                int direction = 0;

                if (input.Right() && Math.Abs(p.Right - c.Left) <= 2) direction = 1;
                if (input.Left() && Math.Abs(p.Left - c.Right) <= 2) direction = -1;

                if (direction == 0)
                    continue;

                List<Rectangle> around = NearSolids(crate.Bounds, 40);

                // other crates block a push too
                foreach (Crate other in CurrentLevel._crates)
                {
                    if (other != crate)
                        around.Add(other.Bounds);
                }

                if (Math.Abs(crate.TryPush(direction * 85f * dt, around)) > 0.01f)
                    AudioManager.Play("crate_push", 0.35f, 0.15f);
            }
        }

        // every plate pressed -> pressure gates open
        private void UpdatePlates()
        {
            if (CurrentLevel._plates.Count == 0)
                return;

            bool all = true;

            foreach (PressurePlate plate in CurrentLevel._plates)
            {
                bool pressed = plate.TriggerArea.Intersects(Player.Bounds);

                foreach (Crate crate in CurrentLevel._crates)
                    pressed |= plate.TriggerArea.Intersects(crate.Bounds);

                if (pressed && !plate.Pressed)
                    AudioManager.Play("plate", 0.6f);

                plate.Pressed = pressed;
                all &= pressed;
            }

            foreach (DynamicBlock block in CurrentLevel._blocks)
            {
                if (block.Kind != BlockKind.PlateGate || block.Open == all)
                    continue;

                // never shut a gate on top of R-01 or a crate
                if (!all && (block.Bounds.Intersects(Player.Bounds) || CurrentLevel._crates.Exists(c => block.Bounds.Intersects(c.Bounds))))
                    continue;

                CurrentLevel.SetBlockOpen(block, all);
                AudioManager.Play(all ? "door_open" : "block", 0.7f);
            }
        }

        private void UpdateBlocks(float dt)
        {
            string levelId = Info.Id;

            foreach (DynamicBlock block in CurrentLevel._blocks)
            {
                block.Update(dt);

                if (block.Open)
                    continue;

                switch (block.Kind)
                {
                    case BlockKind.KeyDoor:
                        {
                            Rectangle near = block.Bounds;
                            near.Inflate(28, 0);

                            if (near.Intersects(Player.Bounds) && Save.Items.Contains($"key:{levelId}:{block.ColorName}"))
                                OpenBlock(block, "keycard");
                        }
                        break;

                    case BlockKind.Breakable:
                        {
                            Rectangle touch = Player.Bounds;
                            touch.Inflate(4, 0);

                            bool struck = !Player.AttackHitbox.IsEmpty && Player.AttackHitbox.Intersects(block.Bounds);
                            bool rammed = Player.IsDashing && touch.Intersects(block.Bounds);

                            if (struck || rammed)
                            {
                                OpenBlock(block, "wall_break");

                                for (int i = 0; i < block.Cells.Count; i++)
                                {
                                    Point cell = block.Cells[i];
                                    _particles.SpawnSparks(new Vector2(cell.X * 32 + 16, cell.Y * 32 + 16), new Color(150, 150, 160), 10);
                                }
                            }
                        }
                        break;
                }
            }
        }

        // opens a block for good and remembers it in the save
        public void OpenBlock(DynamicBlock block, string sound)
        {
            CurrentLevel.SetBlockOpen(block, true);
            AudioManager.Play(sound);

            string key = block.SaveKey(Info.Id);

            if (!Save.CollectedItems.Contains(key))
                Save.CollectedItems.Add(key);

            BlockOpened?.Invoke(block);
        }

        private void UpdateSideContent(float dt)
        {
            Level level = CurrentLevel;

            level.PlayerCenter = Player.Center;
            level.PlayerCanTether = Player.CanTether;
            level.ScanReveal = Math.Max(0f, level.ScanReveal - dt * 0.35f);

            // ---- scrap bits
            float magnet = 70f + 45f * Save.UpgradeLevel("magnet");

            for (int i = level._scrap.Count - 1; i >= 0; i--)
            {
                ScrapBit bit = level._scrap[i];
                bit.Update(dt, Player, level.IsSolidAt, magnet);

                if (bit.Collected)
                {
                    Save.Scrap += bit.Value;
                    level._scrap.RemoveAt(i);
                    AudioManager.Play("scrap", 0.5f, 0.25f);
                    ScrapCollected?.Invoke(bit.Value);
                }
            }

            // ---- caches open on touch
            foreach (ScrapCache cache in level._caches)
            {
                if (cache.Opened || !cache.Bounds.Intersects(Player.Bounds))
                    continue;

                cache.Opened = true;
                Save.CollectedItems.Add(cache.Key);
                SpawnScrap(cache.Bounds.Center.ToVector2(), cache.Value);
                AudioManager.Play("cache_open");
                CacheOpened?.Invoke(cache);
            }

            // ---- quest items and keycards
            foreach (ItemPickup item in level._items)
            {
                item.Update(dt);

                if (item.Collected || !item.Bounds.Intersects(Player.Bounds))
                    continue;

                item.Collected = true;
                Save.Items.Add(item.Key);
                Save.ItemTypes[item.Key] = item.Type;
                _particles.SpawnSparks(item.Bounds.Center.ToVector2(), Theme.Warning, 14);
                AudioManager.Play("item");
                ItemCollected?.Invoke(item);
            }

            foreach (Keycard card in level._keycards)
            {
                card.Update(dt);

                if (card.Collected || !card.Bounds.Intersects(Player.Bounds))
                    continue;

                card.Collected = true;
                Save.Items.Add(card.Key);
                Save.ItemTypes[card.Key] = "keycard";
                _particles.SpawnSparks(card.Bounds.Center.ToVector2(), Keycard.ColorOf(card.ColorName), 14);
                AudioManager.Play("keycard");
                KeycardCollected?.Invoke(card);
            }

            // ---- who is R-01 standing next to?
            NearNpc = null;

            foreach (Npc npc in level._npcs)
            {
                npc.Update(dt, Player);
                npc.IsPlayerNear = npc.Visible && npc.InteractArea.Intersects(Player.Bounds);

                if (npc.IsPlayerNear && NearNpc == null)
                    NearNpc = npc;
            }

            NearPanel = null;

            foreach (Panel panel in level._panels)
            {
                panel.Update(dt);
                panel.IsPlayerNear = panel.InteractArea.Intersects(Player.Bounds);

                if (panel.IsPlayerNear && NearPanel == null)
                    NearPanel = panel;
            }
        }

        // how much scrap each kind of machine leaves behind
        private void DropScrap(Enemy enemy)
        {
            int amount = enemy is Boss ? 40 : enemy.Type switch
            {
                EnemyType.Tank => 6,
                EnemyType.Laser => 3,
                EnemyType.Turret => 3,
                EnemyType.Relay => 5,
                EnemyType.Drone => 1,
                _ => 2
            };

            SpawnScrap(enemy.Center, amount);
        }

        public void SpawnScrap(Vector2 at, int amount)
        {
            // big amounts come out as a few heavier bits instead of a flood
            int bits = Math.Min(amount, 10);
            int each = amount / bits;
            int extra = amount - each * bits;

            for (int i = 0; i < bits; i++)
            {
                Vector2 velocity = new Vector2(
                    (float)(Random.Shared.NextDouble() * 2 - 1) * 160f,
                    -180f - (float)Random.Shared.NextDouble() * 220f);

                CurrentLevel._scrap.Add(new ScrapBit(at, velocity, each + (i < extra ? 1 : 0)));
            }
        }

        // the hub and finished areas lead somewhere other than levels.json "next"
        public void SetExitDestination(string level)
        {
            foreach (Door door in CurrentLevel._doors)
                door.DestinationLevel = level;
        }

        private List<Rectangle> NearSolids(Rectangle area, int margin)
        {
            area.Inflate(margin, margin);
            return CurrentLevel.SolidsAround(area, _nearSolids);
        }

        public void ClearLevelRequest()
        {
            ChangeLevelRequested = false;
            NextLevel = null;
        }

        public bool HasLevelLoaded() => CurrentLevel != null;
    }
}
