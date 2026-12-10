using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;
using TheLostRobotStory.Story;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Scenes
{
    // Everything to do with Haven and the free machines: quests, talking to
    // NPCs, panels (mini-games, workbench, transit), scrap, scan, and where
    // each exit leads now that the game has a hub.
    public partial class GameplayScene
    {
        // story areas in order; the hub's exit leads to the first one not finished yet
        private static readonly string[] StoryAreas = { "level3.txt", "level4.txt", "level5.txt", "level6.txt" };

        private const string HubLevel = "haven.txt";
        private const int ArcadePrizeScore = 300;

        private QuestTracker _quests;
        private string _trackedQuest;

        private int _scrapShown;          // HUD counter ticks up toward the real value
        private float _scrapPulse;
        private float _scanCooldown;
        private float _npcRefresh;

        // =====================================================
        // SETUP
        // =====================================================

        private void InitHaven()
        {
            _quests = new QuestTracker(_save);
            _quests.Started += OnQuestStarted;
            _quests.StepCompleted += OnQuestStep;
            _quests.Completed += OnQuestCompleted;

            _gameManager.ItemCollected += item =>
            {
                ShowMessage(ItemName(item.Type).ToUpperInvariant() + " RECOVERED", 2.5f);
                _quests.Refresh();
                SaveGame();
            };

            _gameManager.KeycardCollected += card =>
            {
                ShowMessage(card.ColorName.ToUpperInvariant() + " KEYCARD - opens the matching door", 2.5f);
                SaveGame();
            };

            _gameManager.CacheOpened += cache =>
            {
                _quests.Report("cache");
                AddRing(cache.Bounds.Center.ToVector2(), Theme.Warning, 60f, 0.4f);
            };

            _gameManager.BlockOpened += block =>
            {
                AddRing(block.Bounds.Center.ToVector2(), Theme.Info, 80f, 0.4f);
                StartShake(0.15f, 3f);
            };

            _gameManager.ScrapCollected += amount => _scrapPulse = 0.25f;

            Player.WallJumped += at => _particles.SpawnDust(at, 6, DustColor);
            Player.TetherAttached += anchor =>
            {
                _particles.SpawnSparks(anchor, Theme.Info, 8);
                AddRing(anchor, Theme.Info, 36f, 0.25f);
            };

            _scrapShown = _save.Scrap;
            _trackedQuest = _quests.Active.Select(a => a.Def.Id).FirstOrDefault();
        }

        // called from OnLevelStarted, before the level's own story plays
        private void OnLevelStartedHaven()
        {
            ApplyAbilities();

            // where does the exit go?
            if (Info.IsHub)
                _gameManager.SetExitDestination(NextStoryArea());
            else if (HasFlag("done:" + LevelId) && LevelId != "level6")
                _gameManager.SetExitDestination(HubLevel);

                        RefreshNpcs();
            SetupAtmosphere();
            SetupRenderer();

            // coming home: Haven reacts to the area R-01 just finished (plays once each)
            if (Info.IsHub && _save.SeenStoryEvents.Contains(StartEventId()))
            {
                for (int i = StoryAreas.Length - 1; i >= 0; i--)
                {
                    string id = System.IO.Path.GetFileNameWithoutExtension(StoryAreas[i]);

                    if (HasFlag("done:" + id))
                    {
                        TriggerStory("haven_after_" + id);
                        break;
                    }
                }
            }
        }

        private string NextStoryArea()
        {
            foreach (string area in StoryAreas)
            {
                if (!HasFlag("done:" + System.IO.Path.GetFileNameWithoutExtension(area)))
                    return area;
            }

            return StoryAreas[^1];
        }

        private void ApplyAbilities()
        {
            Player.CanWallJump = HasFlag("ability:walljump");
            Player.CanTether = HasFlag("ability:tether");
            Player.ApplyUpgrades(_save);
        }

        // NPCs only show up once the story has brought them to this place
        private void RefreshNpcs()
        {
            foreach (Npc npc in Level._npcs)
                npc.Visible = QuestBook.Check(npc.Def.ShowWhen, _save);
        }

        // =====================================================
        // UPDATE
        // =====================================================

        private void UpdateHaven(InputManager input, float dt)
        {
            if (_scanCooldown > 0) _scanCooldown -= dt;
            if (_scrapPulse > 0) _scrapPulse -= dt;

            // the HUD counter rolls up rather than jumping
            if (_scrapShown != _save.Scrap)
            {
                int step = Math.Max(1, Math.Abs(_save.Scrap - _scrapShown) / 8);
                _scrapShown += Math.Sign(_save.Scrap - _scrapShown) * step;
            }

            _npcRefresh -= dt;

            if (_npcRefresh <= 0)
            {
                _npcRefresh = 0.5f;
                RefreshNpcs();
            }

            if (input.JournalPressed())
            {
                OpenJournal();
                return;
            }

            if (input.ScanPressed())
                Scan();

            if (!input.InteractPressed())
                return;

            // doors, switches, terminals and M-4 already had their turn this frame
            if (_gameManager.ActiveDoor != null || _gameManager.NearSwitch != null || _nearTerminal != null)
                return;

            if (_gameManager.NearNpc != null)
                TalkTo(_gameManager.NearNpc);
            else if (_gameManager.NearPanel != null)
                UsePanel(_gameManager.NearPanel);
        }

        public void OpenJournal()
        {
            AudioManager.Play("ui_select");
            Scenes.Push(new JournalScene(_quests, _save, _trackedQuest, id => _trackedQuest = id));
        }

        private void Scan()
        {
            if (!HasFlag("ability:scan"))
                return;

            if (_scanCooldown > 0)
            {
                AudioManager.Play("block", 0.4f);
                return;
            }

            _scanCooldown = 3f;
            Level.ScanReveal = 1f + 0.8f * _save.UpgradeLevel("lens");

            AudioManager.Play("scan");
            AddRing(PlayerCenter, Theme.Warning, 520f, 0.9f);
            _glitch = Math.Max(_glitch, 0.12f);
        }

        // =====================================================
        // NPCs
        // =====================================================

        private void TalkTo(Npc npc)
        {
            // handing something in finishes a quest step; the quest's own
            // event plays from OnQuestCompleted, so nothing else to say here
            if (_quests.Talk(npc.Id) && !_quests.Active.Any(a => a.Def.Giver == npc.Id))
                return;

            string eventId = QuestBook.TalkEvent(npc.Id, _save);
            List<DialogueLine> lines = eventId != null ? StoryData.Instance.GetEvent(eventId) : null;

            if (lines == null)
            {
                lines = new List<DialogueLine> { new DialogueLine(npc.Def.Name, "...") };
            }
            else if (eventId != null && !_save.SeenStoryEvents.Contains(eventId))
            {
                // NPC conversations repeat, but "seen" lets conditions tell first and later visits apart
                _save.SeenStoryEvents.Add(eventId);
            }

            AudioManager.Play("npc_talk", 0.6f);
            QueueDialogue(lines, null, false);
        }

        // =====================================================
        // PANELS
        // =====================================================

        private void UsePanel(Panel panel)
        {
            PanelDef def = panel.Def;

            if (panel.Done && !panel.Reusable)
            {
                ShowMessage("ALREADY DONE", 1.5f);
                return;
            }

            if (!QuestBook.Check(def.Requires, _save))
            {
                AudioManager.Play("block", 0.6f);
                ShowMessage(string.IsNullOrEmpty(def.LockedText) ? "LOCKED" : def.LockedText, 2.5f);
                return;
            }

            AudioManager.Play("terminal");

            switch (def.Kind)
            {
                case "hack":
                    Scenes.Push(new HackScene(def.Difficulty, won => OnPanelResult(panel, won)));
                    break;

                case "calibrate":
                    Scenes.Push(new CalibrateScene(1 + def.Difficulty, won => OnPanelResult(panel, won)));
                    break;

                case "memory":
                    Scenes.Push(new MemoryScene(3 + def.Difficulty * 2, won => OnPanelResult(panel, won)));
                    break;

                case "arcade":
                    Scenes.Push(new ArcadeScene(_save.ArcadeBest, ArcadePrizeScore, score => OnArcadeScore(panel, score)));
                    break;

                case "workbench":
                    Scenes.Push(new WorkbenchScene(_save, OnUpgradeBought));
                    break;

                case "transit":
                    Scenes.Push(new TransitScene(TransitDestinations(), level => StartLevelTransition(level)));
                    break;

                default:
                    OnPanelResult(panel, true);
                    break;
            }
        }

        private void OnPanelResult(Panel panel, bool won)
        {
            if (!won)
            {
                ShowMessage("TRY AGAIN WHEN YOU'RE READY", 2f);
                return;
            }

            if (panel.Def.Once)
            {
                panel.Done = true;
                Remember(panel.Key);
            }

            foreach (string action in panel.Def.Actions)
                RunAction(action);

            _quests.Report("win:" + panel.Def.Id);
            _quests.Report("win:" + panel.Def.Kind);

            AddRing(panel.Bounds.Center.ToVector2(), panel.Glow, 70f, 0.4f);
            SaveGame();
        }

        private void OnArcadeScore(Panel panel, int score)
        {
            _save.ArcadeBest = Math.Max(_save.ArcadeBest, score);

            if (score >= ArcadePrizeScore && !HasFlag("arcade_prize"))
            {
                AddFlag("arcade_prize");
                _save.Scrap += 50;
                ShowMessage("HIGH SCORE PRIZE: 50 SCRAP", 3f);
                _quests.Report("win:arcade");
                AudioManager.Play("quest_done");
            }

            SaveGame();
        }

        private void OnUpgradeBought(UpgradeDef upgrade)
        {
            if (upgrade.Id == "plating")
            {
                Player.IncreaseHealth();
                _save.MaxHealth = Player.MaxHealth;
            }

            ApplyAbilities();
            _quests.Report("upgrade");
            ShowMessage(upgrade.Name.ToUpperInvariant() + " INSTALLED", 2.5f);
            SaveGame();
        }

        // the lift goes on to the next story area, or back to any finished one
        private IEnumerable<(string Label, string Level)> TransitDestinations()
        {
            string next = NextStoryArea();
            string locked = LiftLock(next);

            if (locked == null)
                yield return ("Continue: " + LevelDatabase.Get(next).Title, next);
            else
                yield return ("Continue: LOCKED - " + locked, null);

            foreach (LevelInfo info in LevelDatabase.All)
            {
                if (!info.IsHub && info.Id != "level6" && HasFlag("done:" + info.Id))
                    yield return ("Revisit: " + info.Title, info.File);
            }
        }

        // Story gates on the lift: the way on opens when Haven can actually help.
        // Returns why the lift won't go yet, or null when it will.
        private string LiftLock(string nextFile)
        {
            string id = LevelDatabase.Get(nextFile).Id;

            if (id == "level3" && !_quests.IsDone("generators"))
                return "no power. Help SPROCKET steady the generators";

            if (id == "level6" && !_quests.IsDone("kx1_memories"))
                return "route unknown. KX-1 remembers the way";

            return null;
        }

        // =====================================================
        // ACTIONS used by quests.json, story.json and panels
        // =====================================================

        private bool RunHavenAction(string name, string arg)
        {
            switch (name)
            {
                case "scrap":
                    if (int.TryParse(arg, out int scrap))
                    {
                        _save.Scrap += scrap;
                        _scrapPulse = 0.4f;
                        AudioManager.Play("scrap");
                    }
                    return true;

                case "freed":
                    if (int.TryParse(arg, out int freed))
                    {
                        _save.MachinesFreed += freed;
                        ShowMessage($"{freed} MACHINES WOKE UP", 3f);
                    }
                    return true;

                case "quest":
                    {
                        // quest:start:<id>
                        string[] p = arg.Split(':');

                        if (p.Length == 2 && p[0] == "start")
                        {
                            _quests.Start(p[1]);
                            _trackedQuest ??= p[1];
                        }
                    }
                    return true;

                case "ability":
                    if (!HasFlag("ability:" + arg))
                    {
                        AddFlag("ability:" + arg);
                        ApplyAbilities();
                        AudioManager.Play("evolve");
                        StartShake(0.3f, 4f);
                        ShowMessage(AbilityText(arg), 4f);
                    }
                    return true;

                case "unlock":
                    if (int.TryParse(arg, out int index))
                    {
                        DynamicBlock block = Level.FindBlock(BlockKind.Bulkhead, index);

                        if (block != null && !block.Open)
                            _gameManager.OpenBlock(block, "door_open");
                    }
                    return true;

                case "item":
                    {
                        // give a quest item directly: item:<type>
                        string key = $"gift:{arg}:{_save.Items.Count}";
                        _save.Items.Add(key);
                        _save.ItemTypes[key] = arg;
                        ShowMessage(ItemName(arg).ToUpperInvariant() + " RECEIVED", 2.5f);
                        _quests.Refresh();
                    }
                    return true;

                case "take":
                    {
                        // remove quest items of a type: take:<type>
                        // remember the pickups as collected, or they'd be back on a revisit
                        foreach (string k in _save.Items.FindAll(k => _save.ItemTypes.TryGetValue(k, out string t) && t == arg))
                            _save.CollectedItems.Add(k);
                        _save.Items.RemoveAll(k => _save.ItemTypes.TryGetValue(k, out string t) && t == arg);
                    }
                    return true;

                case "event":
                    {
                        // play an event every time (unlike story events, which play once)
                        List<DialogueLine> lines = StoryData.Instance.GetEvent(arg);
                        QueueDialogue(lines, null, false);
                    }
                    return true;

                case "once":
                    TriggerStory(arg);
                    return true;

                case "heal":
                    Player.HealFull();
                    return true;

                case "turrets":
                    {
                        // hacked turrets fight for R-01 for a while
                        int count = 0;

                        foreach (Enemy enemy in Level._enemies)
                        {
                            if (enemy.Type == EnemyType.Turret && Vector2.Distance(enemy.Center, PlayerCenter) < 32 * 24)
                            {
                                enemy.FriendlyTimer = 30f;
                                count++;
                            }
                        }

                        ShowMessage(count > 0 ? $"{count} TURRETS NOW COVER YOU" : "NO TURRETS IN RANGE", 3f);
                    }
                    return true;

                case "npcs":
                    RefreshNpcs();
                    return true;

                default:
                    return false;
            }
        }

        private static string AbilityText(string ability) => ability switch
        {
            "walljump" => "WALL CLAMPS - jump again while touching a wall",
            "tether" => "MAG-TETHER - press I near a blue anchor to swing, W/S to reel",
            "scan" => "SCAN PULSE - press Q to reveal caches and cracked walls",
            _ => ability.ToUpperInvariant()
        };

        private static string ItemName(string type) => type switch
        {
            "servo_coil" => "Servo coil",
            "memory_chip" => "KX-1 memory chip",
            "lumen_bulb" => "Lumen's bulb",
            "warden_core" => "WARDEN-7 memory core",
            "keycard" => "Keycard",
            _ => type.Replace('_', ' ')
        };

        // =====================================================
        // QUEST EVENTS
        // =====================================================

        private void OnQuestStarted(QuestDef quest)
        {
            AudioManager.Play("quest_start");
            _bannerText = "NEW JOB: " + quest.Title;
            _bannerTimer = 3.5f;
            _trackedQuest ??= quest.Id;
        }

        private void OnQuestStep(QuestDef quest)
        {
            AudioManager.Play("quest_step", 0.7f);
            QuestStep step = _quests.CurrentStep(quest);

            if (step != null)
            {
                _bannerText = quest.Title + ": " + step.Text;
                _bannerTimer = 3.5f;
            }
        }

        private void OnQuestCompleted(QuestDef quest)
        {
            AudioManager.Play("quest_done");
            _bannerText = "JOB DONE: " + quest.Title;
            _bannerTimer = 4f;

            QuestReward reward = quest.Reward;

            if (reward.Scrap > 0)
                RunHavenAction("scrap", reward.Scrap.ToString());

            if (reward.Freed > 0)
                RunHavenAction("freed", reward.Freed.ToString());

            foreach (string action in reward.Actions)
                RunAction(action);

            if (!string.IsNullOrEmpty(quest.CompleteEvent))
                RunHavenAction("event", quest.CompleteEvent);

            if (_trackedQuest == quest.Id)
                _trackedQuest = _quests.Active.Select(a => a.Def.Id).FirstOrDefault();

            RefreshNpcs();
            SaveGame();
        }

        private static Dictionary<string, QuestState> CopyQuests(Dictionary<string, QuestState> quests) =>
            quests.ToDictionary(kv => kv.Key, kv => new QuestState { Status = kv.Value.Status, Step = kv.Value.Step, Count = kv.Value.Count });

        // =====================================================
        // OBJECTIVES / WAYPOINTS / HUD
        // =====================================================

        // the tracked job's current step, shown under the area objectives
        private (string Text, bool Done)? TrackedObjective()
        {
            if (_trackedQuest == null)
                return null;

            QuestDef quest = QuestBook.Get(_trackedQuest);

            if (quest == null || !_save.Quests.TryGetValue(quest.Id, out QuestState state) || state.Status != QuestStatus.Active)
                return null;

            QuestStep step = _quests.CurrentStep(quest);
            return step == null ? null : ("JOB: " + _quests.StepText(quest, step, state), false);
        }

        // where the tracked job wants R-01 to go, if it's in this area
        private (Vector2 Target, string Label)? QuestWaypoint()
        {
            if (_trackedQuest == null)
                return null;

            QuestDef quest = QuestBook.Get(_trackedQuest);
            QuestStep step = quest != null ? _quests.CurrentStep(quest) : null;

            if (step == null || string.IsNullOrEmpty(step.Marker))
                return null;

            string marker = step.Marker;

            if (marker.StartsWith("item:"))
            {
                string type = marker.Substring(5);
                var target = Nearest(Level._items.Where(i => !i.Collected && i.Type == type).Select(i => i.Bounds.Center.ToVector2()));
                return target.HasValue ? (target.Value, "JOB") : null;
            }

            if (marker.StartsWith("panel:"))
            {
                string id = marker.Substring(6);
                var target = Nearest(Level._panels.Where(p => p.Def.Id == id && !p.Done).Select(p => p.Bounds.Center.ToVector2()));
                return target.HasValue ? (target.Value, "JOB") : null;
            }

            if (marker == "cache")
            {
                var target = Nearest(Level._caches.Where(c => !c.Opened).Select(c => c.Bounds.Center.ToVector2()));
                return target.HasValue ? (target.Value, "CACHE") : null;
            }

            Npc npc = Level._npcs.FirstOrDefault(n => n.Id == marker && n.Visible);
            return npc != null ? (npc.Bounds.Center.ToVector2(), npc.Def.Name) : null;
        }

        private void DrawScrapCounter(SpriteBatch spriteBatch)
        {
            // small card under the status panel
            Rectangle card = new Rectangle(14, 124, 150, 30);
            float pulse = _scrapPulse > 0 ? 1f + _scrapPulse * 2f : 1f;

            Theme.Panel(spriteBatch, card, Theme.Warning);

            Vector2 icon = new Vector2(card.X + 20, card.Center.Y);
            spriteBatch.Draw(TextureManager.Pixel, icon, null, Theme.Warning, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), 9f * pulse, SpriteEffects.None, 0f);
            spriteBatch.Draw(TextureManager.Pixel, icon, null, Theme.Background, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), 3f, SpriteEffects.None, 0f);

            Ui.Text(spriteBatch, Theme.Mono, $"SCRAP {_scrapShown}", new Vector2(card.X + 36, card.Y + 7), _scrapPulse > 0 ? Theme.Warning : Theme.Text);

            // scan recharge pip
            if (HasFlag("ability:scan"))
            {
                float ready = 1f - MathHelper.Clamp(_scanCooldown / 3f, 0f, 1f);
                Rectangle bar = new Rectangle(card.Right + 8, card.Y + 4, 60, 22);
                Theme.Panel(spriteBatch, bar);
                Ui.Rect(spriteBatch, new Rectangle(bar.X + 4, bar.Bottom - 7, (int)((bar.Width - 8) * ready), 3), ready >= 1f ? Theme.Warning : Theme.TextMuted);
                Ui.Text(spriteBatch, Theme.Mono, "[Q]", new Vector2(bar.X + 16, bar.Y + 1), ready >= 1f ? Theme.Text : Theme.TextMuted);
            }
        }

        // prompt text for whatever R-01 is standing next to (null = nothing)
        private string HavenPrompt()
        {
            if (_gameManager.NearNpc != null)
                return "[E] Talk to " + _gameManager.NearNpc.Def.Name;

            Panel panel = _gameManager.NearPanel;

            if (panel == null)
                return null;

            if (panel.Done && !panel.Reusable)
                return panel.Def.Label + " - done";

            if (!QuestBook.Check(panel.Def.Requires, _save))
                return string.IsNullOrEmpty(panel.Def.LockedText) ? "LOCKED" : panel.Def.LockedText;

            string label = !string.IsNullOrEmpty(panel.Def.Label) ? panel.Def.Label : panel.Def.Kind switch
            {
                "hack" => "Hack the panel",
                "calibrate" => "Repair",
                "memory" => "Restore memory",
                "arcade" => "Play BYTE RUN",
                "workbench" => "Use the workbench",
                "transit" => "Take the lift",
                _ => "Use"
            };

            return "[E] " + label;
        }
    }
}
