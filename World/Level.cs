using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;
using TheLostRobotStory.Story;

namespace TheLostRobotStory.World
{
    // Level file legend (32x32 tiles)
    //   #  solid            <  >  conveyor (moves left / right, solid)
    //   P  player start     D  exit door (top-left of a 2x3 door)
    //   C  checkpoint (2 tiles tall)        T  lore terminal
    //   E  security unit    F  interceptor   K  heavy enforcer
    //   S  sentry (shooter) U  turret        Y  power relay (2 tall)
    //   B  boss (type from levels.json)      W  WARDEN-7 encounter point
    //   G  enemy wave spawn point            V  crusher (under a ceiling)
    //   Z  power switch     R  research data fragment
    //   N  M-4              J  M-4's cage
    //   O  energy cell      X  evolution core   H  armour upgrade
    //   A  acid / molten    L  laser gate (3 tiles tall)
    //   M  moving platform (5 tiles right)    I  lift (5 tiles up)
    //   Q  crumbling platform   ^  spikes   f  flame vent (fire 3 tiles up)
    //   g  lockdown gate (open, seals during an ambush)
    //   n  NPC (levels.json "npcs")   h  panel (levels.json "panels")
    //   $  scrap cache   i  quest item (levels.json "items")   @  tether anchor
    //   k  keycard (levels.json "keycards")   |  keycard door (levels.json "keyDoors")
    //   b  bulkhead (opened by "unlock:n")   w  cracked wall   =  crate
    //   _  pressure plate   !  pressure gate (open while every plate is pressed)
    //   1-9 story trigger zones
    public class Level
    {
        // OBJECT LISTS
        public List<Rectangle> _solids = new();
        public List<Collectible> _collectibles = new();
        public List<Enemy> _enemies = new();
        public List<Door> _doors = new();
        public List<EvolutionCore> _evolutionCores = new();
        public List<Checkpoint> _checkpoints = new();
        public List<HealthUpgrade> _healthUpgrades = new();
        public List<Acid> _acidPools = new();
        public List<LaserGate> _laserGates = new();
        public List<MovingPlatform> _movingPlatforms = new();
        public List<Terminal> _terminals = new();

        public List<Conveyor> _conveyors = new();
        public List<Crusher> _crushers = new();
        public List<PowerSwitch> _switches = new();
        public List<DataFragment> _fragments = new();
        public List<StoryTrigger> _triggers = new();
        public List<Vector2> _waveSpawns = new();
        public List<Spikes> _spikes = new();
        public List<FlameVent> _flameVents = new();

        // ---- Haven / side content
        public List<Npc> _npcs = new();
        public List<Panel> _panels = new();
        public List<ScrapBit> _scrap = new();
        public List<ScrapCache> _caches = new();
        public List<ItemPickup> _items = new();
        public List<Keycard> _keycards = new();
        public List<DynamicBlock> _blocks = new();
        public List<Crate> _crates = new();
        public List<PressurePlate> _plates = new();
        public List<Vector2> _anchors = new();

        // background decorations and ceiling lamps (lamps also cast light)
        public readonly List<(Rectangle Dest, int Frame, string Sheet)> Props = new();
        public readonly List<Vector2> Lamps = new();

        // 0..1, how strongly hidden things show (raised by a scan pulse)
        public float ScanReveal;

        private readonly HashSet<Point> _blockCells = new();

        // lockdown gates ('g'): open until an ambush seals them
        public List<Rectangle> _gates = new();
        private readonly List<Rectangle> _closedGates = new();
        public bool GatesClosed => _closedGates.Count > 0;

        public NpcM4 M4;
        public Vector2? M4Spawn;
        public Vector2? CagePosition;
        public Vector2? WardenSpawn;

        public Vector2 _spawnPoint;
        public string CurrentLevelName;
        public LevelInfo Info { get; private set; } = new LevelInfo();

        // progress inside this level
        public bool BossDefeated;
        public bool MachinesDisabled;
        public int RelaysDestroyed;

        public int WidthInPixels { get; private set; }
        public int HeightInPixels { get; private set; }

        private readonly ParticleManager _particles;
        private const int TileSize = 32;

        private HashSet<Point> _solidCells = new();
        private readonly HashSet<Point> _gateCells = new();

        // world area currently on screen (set by GameplayScene before drawing).
        // Empty = draw everything.
        public Rectangle View = Rectangle.Empty;

        // 2.5D mode builds the walls as 3D geometry, so the flat tiles are skipped
        public bool HideTiles;

        // goes up every time a cell turns solid or open (gates, bulkheads...),
        // so the 2.5D shadow map knows when to refresh
        public int SolidVersion { get; private set; }

        public int CellsWide => WidthInPixels / TileSize;
        public int CellsHigh => HeightInPixels / TileSize;

        public bool IsSolidCell(int x, int y) => _solidCells.Contains(new Point(x, y));

        // walls that never change: what the 3D mesh is built from
        public bool IsStaticSolid(int x, int y)
        {
            if (x < 0 || y < 0 || x >= CellsWide || y >= CellsHigh)
                return true;

            Point p = new Point(x, y);
            return _solidCells.Contains(p) && !_gateCells.Contains(p) && !_blockCells.Contains(p);
        }

        // per-area tileset: tile_<level>.png / tile_top_<level>.png, falling back to tile.png
        private Texture2D _tileTexture;
        private Texture2D _tileTopTexture;

        public Level(ParticleManager particles = null)
        {
            _particles = particles;
        }

        // =====================================================
        // COUNTERS
        // =====================================================

        public int CollectiblesRemaining => _collectibles.FindAll(c => !c.IsCollected).Count;

        public int EnemiesRemaining =>
            _enemies.FindAll(e => e.CountsAsEnemy && !e.IsDead && !e.Despawned).Count;

        public int SwitchesTotal => _switches.Count;
        public int SwitchesOn => _switches.FindAll(s => s.On).Count;

        public int RelaysRemaining =>
            _enemies.FindAll(e => e.Type == EnemyType.Relay && !e.IsDead).Count;

        public int RelaysTotal => RelaysRemaining + RelaysDestroyed;

        public int FragmentsTotal => _fragments.Count;
        public int FragmentsCollected => _fragments.FindAll(f => f.Collected).Count;

        public bool HasBoss => !string.IsNullOrEmpty(Info.Boss);

        public Boss ActiveBoss
        {
            get
            {
                foreach (Enemy enemy in _enemies)
                {
                    if (enemy is Boss boss && !boss.IsDead && !boss.Despawned)
                        return boss;
                }

                return null;
            }
        }

        // Exit requirements from levels.json (M-4 meeting is checked by the scene)
        public bool RequirementsMet()
        {
            LevelRequirements r = Info.Requires;

            if (r.Enemies && EnemiesRemaining > 0) return false;
            if (r.Crystals && CollectiblesRemaining > 0) return false;
            if (r.Switches && SwitchesOn < SwitchesTotal) return false;
            if (r.Relays && RelaysRemaining > 0) return false;
            if (r.Fragments > 0 && FragmentsCollected < r.Fragments) return false;
            if (r.Boss && !BossDefeated) return false;

            foreach (string type in r.Items)
                if (!ItemsFound(type)) return false;

            return true;
        }

        public bool IsCleared() => RequirementsMet();

        // every quest item of a type in this area has been picked up (true if there are none)
        public bool ItemsFound(string type) => _items.TrueForAll(i => i.Type != type || i.Collected);

        // Solid tiles overlapping an area. Collisions only need the handful of
        // tiles around an entity instead of looping over every tile in the level.
        public List<Rectangle> SolidsAround(Rectangle area, List<Rectangle> buffer)
        {
            buffer.Clear();

            int x0 = Math.Max(0, area.Left / TileSize);
            int y0 = Math.Max(0, area.Top / TileSize);
            int x1 = (area.Right - 1) / TileSize;
            int y1 = (area.Bottom - 1) / TileSize;

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (_solidCells.Contains(new Point(x, y)))
                        buffer.Add(new Rectangle(x * TileSize, y * TileSize, TileSize, TileSize));
                }
            }

            return buffer;
        }

        public bool IsVisible(Rectangle rect) => View.IsEmpty || View.Intersects(rect);

        public bool IsSolidAt(Vector2 point)
        {
            if (point.X < 0 || point.Y < 0)
                return true;

            return _solidCells.Contains(new Point((int)point.X / TileSize, (int)point.Y / TileSize));
        }

        // =====================================================
        // LOAD
        // =====================================================

        public void Load(string filePath)
        {
            CurrentLevelName = Path.GetFileName(filePath);
            Info = LevelDatabase.Get(CurrentLevelName);

            string levelId = Info.Id;
            string[] lines = File.ReadAllLines(filePath);

            var bossCells = new List<(Boss boss, Point cell)>();

            int terminalIndex = 0;
            int switchIndex = 0;
            int fragmentIndex = 0;
            int relayIndex = 0;
            int crusherIndex = 0;
            int npcIndex = 0;
            int panelIndex = 0;
            int cacheIndex = 0;
            int itemIndex = 0;
            int keycardIndex = 0;

            // tiles of blocks that open; joined into groups after the map is read
            var blockTiles = new Dictionary<Point, BlockKind>();

            int width = 0;

            for (int y = 0; y < lines.Length; y++)
            {
                width = Math.Max(width, lines[y].Length);

                for (int x = 0; x < lines[y].Length; x++)
                {
                    char tile = lines[y][x];
                    Vector2 pos = new Vector2(x * TileSize, y * TileSize);
                    Rectangle rect = new Rectangle((int)pos.X, (int)pos.Y, TileSize, TileSize);

                    switch (tile)
                    {
                        case '#':
                            AddSolid(rect, x, y);
                            break;

                        case '<':
                        case '>':
                            AddSolid(rect, x, y);
                            _conveyors.Add(new Conveyor(rect, tile == '<' ? -1 : 1));
                            break;

                        case 'P': _spawnPoint = pos; break;

                        case 'E': _enemies.Add(new Enemy(pos, EnemyType.Normal)); break;
                        case 'F': _enemies.Add(new Enemy(pos, EnemyType.Fast)); break;
                        case 'K': _enemies.Add(new Enemy(pos, EnemyType.Tank)); break;
                        case 'S': _enemies.Add(new Enemy(pos, EnemyType.Laser)); break;
                        case 'U': _enemies.Add(new Enemy(pos, EnemyType.Turret)); break;

                        case 'Y':
                            _enemies.Add(new Enemy(pos, EnemyType.Relay) { Tag = $"relay:{levelId}:{relayIndex++}" });
                            break;

                        case 'B':
                            Boss boss = CreateBoss(pos);
                            _enemies.Add(boss);
                            bossCells.Add((boss, new Point(x, y)));
                            break;

                        case 'W': WardenSpawn = pos; break;
                        case 'G': _waveSpawns.Add(pos); break;
                        case 'N': M4Spawn = pos; break;
                        case 'J': CagePosition = pos; break;

                        case 'D': _doors.Add(new Door(pos, Info.Next)); break;
                        case 'O': _collectibles.Add(new Collectible(pos, CollectibleType.EnergyCrystal)); break;
                        case 'X': _evolutionCores.Add(new EvolutionCore(pos, Info.CoreStage)); break;
                        case 'C': _checkpoints.Add(new Checkpoint(pos)); break;
                        case 'H': _healthUpgrades.Add(new HealthUpgrade(pos)); break;
                        case 'A': _acidPools.Add(new Acid(pos, _particles)); break;
                        case 'L': _laserGates.Add(new LaserGate(pos, _particles)); break;

                        case 'M':
                            _movingPlatforms.Add(new MovingPlatform(pos, pos + new Vector2(160, 0)));
                            break;

                        case 'I':
                            _movingPlatforms.Add(new MovingPlatform(pos, pos + new Vector2(0, -160), speed: 60f));
                            break;

                        case 'T':
                            _terminals.Add(new Terminal(pos, levelId + "_log" + terminalIndex++));
                            break;

                        case 'Z':
                            _switches.Add(new PowerSwitch(pos, $"switch:{levelId}:{switchIndex++}"));
                            break;

                        case 'R':
                            _fragments.Add(new DataFragment(pos, $"frag:{levelId}:{fragmentIndex++}"));
                            break;

                        case 'V':
                            _crushers.Add(new Crusher(pos, 0, crusherIndex++ * 0.7f));
                            break;

                        case 'Q':
                            _movingPlatforms.Add(MovingPlatform.Crumbling(pos));
                            break;

                        case '^':
                            _spikes.Add(new Spikes(pos));
                            break;

                        case 'g':
                            _gates.Add(rect);
                            _gateCells.Add(new Point(x, y));
                            break;

                        case 'n':
                            {
                                string id = npcIndex < Info.Npcs.Count ? Info.Npcs[npcIndex] : "citizen";
                                _npcs.Add(new Npc(pos, id, QuestBook.GetNpc(id)));
                                npcIndex++;
                            }
                            break;

                        case 'h':
                            {
                                PanelDef def = panelIndex < Info.Panels.Count ? Info.Panels[panelIndex] : new PanelDef();
                                _panels.Add(new Panel(pos, def, $"panel:{levelId}:{panelIndex}"));
                                panelIndex++;
                            }
                            break;

                        case '$':
                            _caches.Add(new ScrapCache(pos, $"cache:{levelId}:{cacheIndex++}"));
                            break;

                        case 'i':
                            {
                                string type = itemIndex < Info.Items.Count ? Info.Items[itemIndex] : "part";
                                _items.Add(new ItemPickup(pos, type, $"item:{levelId}:{itemIndex}"));
                                itemIndex++;
                            }
                            break;

                        case 'k':
                            {
                                string color = keycardIndex < Info.Keycards.Count ? Info.Keycards[keycardIndex] : "red";
                                _keycards.Add(new Keycard(pos, color, $"key:{levelId}:{color}"));
                                keycardIndex++;
                            }
                            break;

                        case '@':
                            _anchors.Add(pos + new Vector2(16, 16));
                            break;

                        case '=':
                            _crates.Add(new Crate(pos));
                            break;

                        case '_':
                            _plates.Add(new PressurePlate(pos));
                            break;

                        case 'b': blockTiles[new Point(x, y)] = BlockKind.Bulkhead; AddSolid(rect, x, y); break;
                        case '|': blockTiles[new Point(x, y)] = BlockKind.KeyDoor; AddSolid(rect, x, y); break;
                        case '!': blockTiles[new Point(x, y)] = BlockKind.PlateGate; AddSolid(rect, x, y); break;
                        case 'w': blockTiles[new Point(x, y)] = BlockKind.Breakable; AddSolid(rect, x, y); break;

                        case 'f':
                            _flameVents.Add(new FlameVent(pos, _flameVents.Count * 0.9f));
                            break;

                        default:
                            if (tile >= '1' && tile <= '9')
                                _triggers.Add(new StoryTrigger(pos, levelId, tile));
                            break;
                    }
                }
            }

            WidthInPixels = width * TileSize;
            HeightInPixels = lines.Length * TileSize;

            // crushers travel down until the floor below them
            for (int i = 0; i < _crushers.Count; i++)
            {
                Rectangle head = _crushers[i].Head;
                int cx = head.X / TileSize;
                int cy = head.Y / TileSize;
                int free = 0;

                while (free < 12 && !_solidCells.Contains(new Point(cx, cy + free)))
                    free++;

                _crushers[i] = new Crusher(new Vector2(head.X, head.Y), free * TileSize - 24, i * 0.7f);
            }

            foreach (var (boss, cell) in bossCells)
                boss.Arena = ComputeArena(cell);

            BuildBlocks(blockTiles);
            Decorate(lines);

            _tileTexture = TextureManager.Get("tile_" + levelId) ?? TextureManager.Tile;
            _tileTopTexture = TextureManager.Get("tile_top_" + levelId) ?? TextureManager.TileTop ?? _tileTexture;

            Acid.Tint = Info.HazardTint;
            Acid.Sheet = TextureManager.Get("acid_" + levelId) ?? TextureManager.Acid;

            // acid tiles with acid above them draw the deep part of the sheet
            var acidCells = new HashSet<Point>();

            foreach (Acid acid in _acidPools)
                acidCells.Add(new Point(acid.Bounds.X / TileSize, acid.Bounds.Y / TileSize));

            foreach (Acid acid in _acidPools)
                acid.IsSurface = !acidCells.Contains(new Point(acid.Bounds.X / TileSize, acid.Bounds.Y / TileSize - 1));
            Enemy.SolidQuery = IsSolidAt;
        }

// =====================================================
        // BLOCKS THAT OPEN
        // =====================================================

        // joins touching tiles of the same kind into blocks, numbered in map order
        private void BuildBlocks(Dictionary<Point, BlockKind> tiles)
        {
            var seen = new HashSet<Point>();
            var counters = new Dictionary<BlockKind, int>();
            int keyDoorIndex = 0;

            List<Point> ordered = new(tiles.Keys);
            ordered.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));

            foreach (Point start in ordered)
            {
                if (seen.Contains(start))
                    continue;

                BlockKind kind = tiles[start];
                counters.TryGetValue(kind, out int index);
                counters[kind] = index + 1;

                var block = new DynamicBlock { Kind = kind, Index = index };

                if (kind == BlockKind.KeyDoor)
                {
                    block.ColorName = keyDoorIndex < Info.KeyDoors.Count ? Info.KeyDoors[keyDoorIndex] : "red";
                    keyDoorIndex++;
                }

                // flood fill over neighbours of the same kind
                var stack = new Stack<Point>();
                stack.Push(start);
                seen.Add(start);

                while (stack.Count > 0)
                {
                    Point c = stack.Pop();
                    block.Cells.Add(c);
                    _blockCells.Add(c);

                    foreach (Point n in new[] { new Point(c.X + 1, c.Y), new Point(c.X - 1, c.Y), new Point(c.X, c.Y + 1), new Point(c.X, c.Y - 1) })
                    {
                        if (!seen.Contains(n) && tiles.TryGetValue(n, out BlockKind k) && k == kind)
                        {
                            seen.Add(n);
                            stack.Push(n);
                        }
                    }
                }

                _blocks.Add(block);
            }
        }

        public void SetBlockOpen(DynamicBlock block, bool open)
        {
            if (block.Open == open)
                return;

            block.Open = open;

            foreach (Point c in block.Cells)
            {
                Rectangle rect = new Rectangle(c.X * TileSize, c.Y * TileSize, TileSize, TileSize);

                if (open)
                {
                    _solids.Remove(rect);
                    _solidCells.Remove(c);
                    SolidVersion++;
                }
                else
                {
                    _solids.Add(rect);
                    _solidCells.Add(c);
                    SolidVersion++;
                }
            }
        }

        public DynamicBlock FindBlock(BlockKind kind, int index) =>
            _blocks.Find(b => b.Kind == kind && b.Index == index);

        // =====================================================
        // DECORATIONS
        // Props are placed on empty floor, wall and ceiling cells using a
        // stable hash, so every play-through looks the same. They never sit
        // on a tile that holds an object. Sheets: Textures/props_<atmosphere>.png
        // (32x32 frames), lamp.png (16x16), wall_pipe.png (8x32).
        // =====================================================

        private void Decorate(string[] map)
        {
            string sheet = "props_" + (string.IsNullOrEmpty(Info.Atmosphere) ? "factory" : Info.Atmosphere);
            Texture2D props = TextureManager.Get(sheet);
            int propFrames = props != null ? Math.Max(1, props.Width / 32) : 0;

            char At(int x, int y) => y >= 0 && y < map.Length && x >= 0 && x < map[y].Length ? map[y][x] : '#';
            bool Empty(int x, int y) => At(x, y) == '.';
            bool Solid(int x, int y) => At(x, y) == '#';

            for (int y = 1; y < map.Length - 1; y++)
            {
                for (int x = 1; x < map[y].Length - 1; x++)
                {
                    if (!Empty(x, y))
                        continue;

                    int hash = Sprites.CellHash(x * 7 + 3, y * 13 + 1);

                    // standing props: open floor with room on both sides
                    if (propFrames > 0 && Solid(x, y + 1) && Empty(x - 1, y) && Empty(x + 1, y) && Empty(x, y - 1) && hash % 9 == 0)
                    {
                        Props.Add((new Rectangle(x * TileSize, y * TileSize, TileSize, TileSize), hash / 9 % propFrames, sheet));
                        continue;
                    }

                    // ceiling lamps
                    if (Solid(x, y - 1) && Empty(x, y + 1) && hash % 11 == 1)
                    {
                        Props.Add((new Rectangle(x * TileSize + 8, y * TileSize, 16, 16), 0, "lamp"));
                        Lamps.Add(new Vector2(x * TileSize + 16, y * TileSize + 14));
                        continue;
                    }

                    // pipes running down walls
                    if ((Solid(x - 1, y) || Solid(x + 1, y)) && hash % 7 == 2)
                    {
                        int px = Solid(x - 1, y) ? x * TileSize : x * TileSize + TileSize - 8;
                        Props.Add((new Rectangle(px, y * TileSize, 8, TileSize), 0, "wall_pipe"));
                    }
                }
            }
        }

        private void DrawProps(SpriteBatch spriteBatch)
        {
            foreach (var (dest, frame, sheetName) in Props)
            {
                if (!IsVisible(dest))
                    continue;

                // in 2.5D the lamps and wall pipes are part of the 3D level mesh
                if (HideTiles && (sheetName == "lamp" || sheetName == "wall_pipe"))
                    continue;

                Texture2D texture = TextureManager.Get(sheetName);

                if (texture != null)
                {
                    int w = Math.Min(texture.Width, dest.Width);
                    spriteBatch.Draw(texture, dest, Sprites.FrameRect(texture, frame, w), new Color(200, 200, 210));
                    continue;
                }

                // no art: lamps and pipes still get a simple shape, props are skipped
                if (sheetName == "lamp")
                {
                    spriteBatch.Draw(TextureManager.Pixel, new Rectangle(dest.Center.X - 1, dest.Y, 2, 8), new Color(60, 62, 72));
                    spriteBatch.Draw(TextureManager.Pixel, new Rectangle(dest.X + 2, dest.Y + 8, 12, 5), new Color(70, 72, 84));
                    spriteBatch.Draw(TextureManager.Pixel, new Rectangle(dest.X + 4, dest.Y + 12, 8, 2), Theme.Warning);
                }
                else if (sheetName == "wall_pipe")
                {
                    spriteBatch.Draw(TextureManager.Pixel, new Rectangle(dest.X + 2, dest.Y, 4, dest.Height), new Color(64, 68, 80));
                }
            }
        }

        // Seal (or open) every gate within radius of a point
        public void SetGates(bool closed, Vector2 near, float radius)
        {
            if (closed)
            {
                foreach (Rectangle gate in _gates)
                {
                    if (_closedGates.Contains(gate) || Vector2.Distance(gate.Center.ToVector2(), near) > radius)
                        continue;

                    _closedGates.Add(gate);
                    _solids.Add(gate);
                    _solidCells.Add(new Point(gate.X / TileSize, gate.Y / TileSize));
                    SolidVersion++;
                }
            }
            else
            {
                foreach (Rectangle gate in _closedGates)
                {
                    _solids.Remove(gate);
                    _solidCells.Remove(new Point(gate.X / TileSize, gate.Y / TileSize));
                    SolidVersion++;
                }

                _closedGates.Clear();
            }
        }

        private void DrawGates(SpriteBatch spriteBatch)
        {
            Texture2D texture = TextureManager.Get("gate");
            float t = Sprites.Time;

            foreach (Rectangle gate in _gates)
            {
                bool closed = _closedGates.Contains(gate);

                if (texture != null)
                {
                    Sprites.DrawFrame(spriteBatch, texture, gate, closed ? 1 : 0, Color.White, 32);
                    continue;
                }

                if (closed)
                {
                    // flickering red energy bars
                    for (int i = 0; i < 4; i++)
                    {
                        float flicker = 0.6f + 0.4f * (float)Math.Sin(t * 20f + i * 1.7f + gate.Y * 0.1f);
                        spriteBatch.Draw(TextureManager.Pixel, new Rectangle(gate.X + 6 + i * 6, gate.Y, 3, gate.Height), new Color(255, 50, 60) * flicker);
                    }
                }
                else
                {
                    // dormant emitter marks
                    spriteBatch.Draw(TextureManager.Pixel, new Rectangle(gate.X + 4, gate.Y + gate.Height - 3, gate.Width - 8, 3), new Color(255, 50, 60) * 0.25f);
                }
            }
        }

        private void AddSolid(Rectangle rect, int x, int y)
        {
            _solids.Add(rect);
            _solidCells.Add(new Point(x, y));
        }

        private Boss CreateBoss(Vector2 pos)
        {
            switch (Info.Boss)
            {
                case "guardian": return new GuardianBoss(pos);
                case "warden": return new WardenBoss(pos, false);
                default: return new CoreBoss(pos);
            }
        }

        // The open room around a cell: scan left/right/up/down to the walls
        public Rectangle ComputeArena(Point cell)
        {
            int left = cell.X, right = cell.X, top = cell.Y, bottom = cell.Y;

            while (left > 0 && !_solidCells.Contains(new Point(left - 1, cell.Y))) left--;
            while (right < 500 && !_solidCells.Contains(new Point(right + 1, cell.Y))) right++;
            while (top > 0 && !_solidCells.Contains(new Point(cell.X, top - 1))) top--;
            while (bottom < 500 && !_solidCells.Contains(new Point(cell.X, bottom + 1))) bottom++;

            return new Rectangle(left * TileSize, top * TileSize, (right - left + 1) * TileSize, (bottom - top + 1) * TileSize);
        }

        public Rectangle ComputeArena(Vector2 worldPosition) =>
            ComputeArena(new Point((int)worldPosition.X / TileSize, (int)worldPosition.Y / TileSize));

        // =====================================================
        // DRAW
        // =====================================================

        public void Draw(SpriteBatch spriteBatch)
        {
            DrawProps(spriteBatch);

            if (!HideTiles)
                DrawSolids(spriteBatch);

            float t = Sprites.Time;

            foreach (DynamicBlock block in _blocks)
                if (IsVisible(block.Bounds)) block.Draw(spriteBatch, ScanReveal, t);

            foreach (PressurePlate plate in _plates) if (IsVisible(plate.Bounds)) plate.Draw(spriteBatch);
            foreach (Vector2 anchor in _anchors) AnchorDrawer.Draw(spriteBatch, anchor, AnchorInRange(anchor), t);
            foreach (ScrapCache cache in _caches) if (IsVisible(cache.Bounds)) cache.Draw(spriteBatch, CacheReveal(cache));
            foreach (Panel panel in _panels) if (IsVisible(panel.Bounds)) panel.Draw(spriteBatch);
            foreach (ItemPickup item in _items) if (IsVisible(item.Bounds)) item.Draw(spriteBatch);
            foreach (Keycard card in _keycards) if (IsVisible(card.Bounds)) card.Draw(spriteBatch);
            foreach (Crate crate in _crates) if (IsVisible(crate.Bounds)) crate.Draw(spriteBatch);
            foreach (Npc npc in _npcs) if (IsVisible(npc.Bounds)) npc.Draw(spriteBatch);
            foreach (ScrapBit bit in _scrap) bit.Draw(spriteBatch);

            // only what's on screen (levels have thousands of objects and tiles)
            foreach (Conveyor conveyor in _conveyors)
                if (IsVisible(conveyor.Bounds)) conveyor.Draw(spriteBatch, MachinesDisabled);

            foreach (var platform in _movingPlatforms) if (IsVisible(platform.Bounds)) platform.Draw(spriteBatch);
            foreach (var acid in _acidPools) if (IsVisible(acid.Bounds)) acid.Draw(spriteBatch);
            foreach (var laser in _laserGates) if (IsVisible(laser.Bounds)) laser.Draw(spriteBatch);
            foreach (var item in _collectibles) if (IsVisible(item.Bounds)) item.Draw(spriteBatch);
            foreach (var fragment in _fragments) if (IsVisible(fragment.Bounds)) fragment.Draw(spriteBatch);
            foreach (var core in _evolutionCores) if (IsVisible(core.Bounds)) core.Draw(spriteBatch);
            foreach (var health in _healthUpgrades) if (IsVisible(health.Bounds)) health.Draw(spriteBatch);
            foreach (var checkpoint in _checkpoints) if (IsVisible(checkpoint.Bounds)) checkpoint.Draw(spriteBatch);
            foreach (var door in _doors) if (IsVisible(door.Bounds)) door.Draw(spriteBatch);
            foreach (var terminal in _terminals) if (IsVisible(terminal.Bounds)) terminal.Draw(spriteBatch);
            foreach (var powerSwitch in _switches) if (IsVisible(powerSwitch.Bounds)) powerSwitch.Draw(spriteBatch);

            if (CagePosition.HasValue && (M4 == null || M4.State != NpcM4.NpcState.Captured))
            {
                // empty, opened cage
                NpcM4.DrawCage(spriteBatch, CagePosition.Value);
            }

            M4?.Draw(spriteBatch);

            DrawGates(spriteBatch);

            foreach (var spikes in _spikes) if (IsVisible(spikes.Bounds)) spikes.Draw(spriteBatch);
            foreach (var vent in _flameVents) if (IsVisible(vent.Area)) vent.Draw(spriteBatch);

            // bosses always draw: THE CORE's laser reaches well past its own bounds
            foreach (var enemy in _enemies)
                if (enemy is Boss || IsVisible(enemy.Bounds)) enemy.Draw(spriteBatch);

            foreach (var crusher in _crushers) crusher.Draw(spriteBatch);
        }

        // tile.png     : strip of 32x32 variations (picked per cell)
        // tile_top.png : same, used where the tile has open air above it
// set by GameManager each frame so anchors light up when the tether could reach them
        public Vector2 PlayerCenter;
        public bool PlayerCanTether;

        private bool AnchorInRange(Vector2 anchor) =>
            PlayerCanTether && Vector2.Distance(anchor, PlayerCenter) < 240f && anchor.Y < PlayerCenter.Y + 8;

        // caches show faintly, clearly when close, and brightly during a scan
        private float CacheReveal(ScrapCache cache)
        {
            float distance = Vector2.Distance(cache.Bounds.Center.ToVector2(), PlayerCenter);
            float near = MathHelper.Clamp(1f - (distance - 48f) / 96f, 0f, 0.6f);
            return Math.Max(near, ScanReveal);
        }

        private void DrawSolids(SpriteBatch spriteBatch)
        {
            Color baseColor = Info.TileTint;
            Color edge = Color.Lerp(baseColor, Color.White, 0.35f);
            Color dark = Color.Lerp(baseColor, Color.Black, 0.25f);

            // walk the grid cells under the view instead of every solid in the level
            int x0 = 0, y0 = 0, x1 = WidthInPixels / TileSize, y1 = HeightInPixels / TileSize;

            if (!View.IsEmpty)
            {
                x0 = Math.Max(0, View.Left / TileSize);
                y0 = Math.Max(0, View.Top / TileSize);
                x1 = Math.Min(x1, View.Right / TileSize + 1);
                y1 = Math.Min(y1, View.Bottom / TileSize + 1);
            }

            for (int cy = y0; cy <= y1; cy++)
            {
                for (int cx = x0; cx <= x1; cx++)
                {
                    Point cell = new Point(cx, cy);

                    // closed gates are solid but draw themselves
                    if (!_solidCells.Contains(cell) || _gateCells.Contains(cell) || _blockCells.Contains(cell))
                        continue;

                    Rectangle tile = new Rectangle(cx * TileSize, cy * TileSize, TileSize, TileSize);
                    bool openTop = !_solidCells.Contains(new Point(cx, cy - 1)) || _gateCells.Contains(new Point(cx, cy - 1));

                    Texture2D texture = openTop ? _tileTopTexture : _tileTexture;

                    if (texture != null)
                    {
                        int variants = Sprites.FrameCount(texture, TileSize);
                        Sprites.DrawFrame(spriteBatch, texture, tile, Sprites.CellHash(cx, cy) % variants, Color.White, TileSize);
                        continue;
                    }

                    // placeholder: subtle checker so large walls read as structure
                    spriteBatch.Draw(TextureManager.Pixel, tile, (cx + cy) % 2 == 0 ? baseColor : dark);

                    if (openTop)
                        spriteBatch.Draw(TextureManager.Pixel, new Rectangle(tile.X, tile.Y, tile.Width, 3), edge);
                }
            }
        }
    }
}
