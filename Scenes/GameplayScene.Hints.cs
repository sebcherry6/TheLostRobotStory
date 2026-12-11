using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Scenes
{
    // How-to cards. Each hint shows once per save, the first time it makes sense (R-01 walks up
    // to its first crusher, gets the tether, ...) and goes away once the player has done the
    // thing it explains. Area 1 is built so most of them come up there in a sensible order,
    // which makes it the tutorial; later mechanics explain themselves when they unlock.
    public partial class GameplayScene
    {
        private sealed class Hint
        {
            public string Id;
            public string Text;           // English, with {JUMP} style button names
            public Func<bool> When;       // show it now?
            public Func<bool> Done;       // the player did it
        }

        private List<Hint> _hints;
        private Hint _hint;

        // a card goes away on its own after this long, done or not
        private const float HintLife = 7f;
        private bool _hintSucceeded;
        private bool _hintLeaving;

        // top of the card on screen, so the [E] prompt can sit above it (-1 = no card)
        private int _hintTop = -1;

        // wrapping text every frame was wasteful, so keep the last result until something changes
        private Hint _hintCachedFor;
        private bool _hintCachedPad;
        private string _hintCachedLang;
        private string _hintWrapped;
        private Vector2 _hintSize;
        private float _hintTime, _hintFade, _hintDoneTimer = -1f, _hintCheck;

        // what the player has done, for the Done checks
        private bool _didJump, _didAirJump, _didAttack, _didShoot, _didDash, _didTether, _didWallJump, _didScan, _didInteract;
        private float _startX, _levelTime;
        private bool _airborne;

        private void InitHints()
        {
            _startX = PlayerCenter.X;
            _levelTime = 0f;

            Player.Jumped += _ => { if (_airborne) _didAirJump = true; _didJump = true; _airborne = true; };
            Player.Landed += _ => _airborne = false;
            Player.TetherAttached += _ => _didTether = true;
            Player.WallJumped += _ => _didWallJump = true;

            bool Near(IEnumerable<Rectangle> things, float range = 220f)
            {
                Vector2 p = PlayerCenter;
                foreach (Rectangle r in things)
                    if (Math.Abs(r.Center.X - p.X) < range && Math.Abs(r.Center.Y - p.Y) < 200)
                        return true;
                return false;
            }

            Rectangle Box(Vector2 v, int size = 32) => new Rectangle((int)v.X, (int)v.Y, size, size);
            bool Moved() => Math.Abs(PlayerCenter.X - _startX) > 120;

            _hints = new List<Hint>
            {
                // ---- area 1: the basics, in the order the level brings them up
                new() { Id = "move", Text = "Move with {MOVE}.", When = () => LevelId == "level1" && _levelTime > 1.5f, Done = Moved },
                new() { Id = "jump", Text = "Jump with {JUMP}. Hold it to jump higher, let go early for a hop.", When = () => LevelId == "level1" && Moved(), Done = () => _didJump },
                new() { Id = "terminal", Text = "Terminals keep logs about ECHO-9. Read one with {INTERACT}.", When = () => Near(Level._terminals.Select(t => t.Bounds), 140), Done = () => _didInteract },
                new() { Id = "crusher", Text = "Crushers slam down in turns. Wait until one lifts, then run under it.", When = () => Near(Level._crushers.Select(c => c.Head), 260), Done = () => !Near(Level._crushers.Select(c => c.Head), 300) },
                new() { Id = "spikes", Text = "Spikes hurt. Jump over them.", When = () => Near(Level._spikes.Select(s => s.Bounds), 200), Done = () => !Near(Level._spikes.Select(s => s.Bounds), 260) },
                new() { Id = "crumble", Text = "Cracked platforms give way under you. Keep moving.", When = () => Near(Level._movingPlatforms.Where(m => m.Crumbles).Select(m => m.Bounds), 200), Done = () => !Near(Level._movingPlatforms.Where(m => m.Crumbles).Select(m => m.Bounds), 260) },
                new() { Id = "attack", Text = "Attack with {ATTACK}. Security units take a few hits.", When = () => Near(Level._enemies.Where(e => !e.IsDead && !(e is Boss)).Select(e => e.Bounds), 260), Done = () => _didAttack },
                new() { Id = "checkpoint", Text = "Beacons save your progress. If you go down, you start again from the last one.", When = () => Near(Level._checkpoints.Select(c => c.Bounds), 160), Done = () => Level._checkpoints.Any(c => c.Activated) },
                new() { Id = "lockdown", Text = "Lockdown: the gates stay shut until every unit is down.", When = () => _ambush.Count > 0, Done = () => _ambush.Count == 0 },
                new() { Id = "upgrade", Text = "An upgrade core. Take it to evolve.", When = () => Near(Level._evolutionCores.Where(c => !c.Collected).Select(c => Box(c.Position)), 260), Done = () => Level._evolutionCores.All(c => c.Collected) },
                new() { Id = "health", Text = "Health upgrades add an energy cell.", When = () => Near(Level._healthUpgrades.Where(h => !h.IsCollected).Select(h => Box(h.Position)), 200), Done = () => Level._healthUpgrades.All(h => h.IsCollected) },
                new() { Id = "escape", Text = "Run! Get to the exit before the countdown runs out.", When = () => _escapeTimer > 0, Done = () => _escapeTimer < 0 },
                new() { Id = "pause", Text = "{PAUSE} pauses the game. Settings and controls are in there.", When = () => LevelId == "level1" && _levelTime > 75f, Done = () => false },

                // ---- new things in later areas
                new() { Id = "doublejump", Text = "Mag-thrusters: press {JUMP} again in the air to double jump.", When = () => Player.EvolutionStage >= 1, Done = () => _didAirJump },
                new() { Id = "shoot", Text = "Welding arc: shoot with {SHOOT}.", When = () => Player.EvolutionStage >= 2, Done = () => _didShoot },
                new() { Id = "spread", Text = "Arc splitter: your shots now split three ways.", When = () => Player.EvolutionStage >= 3, Done = () => _didShoot && _hintTime > 3f },
                new() { Id = "dash", Text = "Overclock: dash with {DASH}. Dash through gaps and out of trouble.", When = () => Player.EvolutionStage >= 4, Done = () => _didDash },
                new() { Id = "tether", Text = "Mag-tether: near a blue anchor press {TETHER}. {UP} and {DOWN} reel in and out, {JUMP} lets go with a swing.", When = () => Player.CanTether && Near(Level._anchors.Select(a => Box(a, 4)), 300), Done = () => _didTether },
                new() { Id = "walljump", Text = "Wall clamps: jump into a wall to cling to it, then jump away from it.", When = () => Player.CanWallJump && Info.Id != "haven", Done = () => _didWallJump },
                new() { Id = "scan", Text = "Scan with {SCAN} to show hidden caches and weak walls for a moment.", When = () => HasFlag("ability:scan") && Info.Id != "haven", Done = () => _didScan },
                new() { Id = "talk", Text = "Talk to machines with {INTERACT}. A ! over someone means they have a job for you.", When = () => Level._npcs.Count > 0 && Near(Level._npcs.Where(n => n.Visible).Select(n => n.Bounds), 200), Done = () => _gameManager.NearNpc != null && _didInteract },
                new() { Id = "journal", Text = "{JOURNAL} opens the journal: every job, and which one the marker follows.", When = () => _quests.Active.Any(), Done = () => false },
                new() { Id = "flames", Text = "Flame vents fire in turns. Go when the warning light is off.", When = () => Near(Level._flameVents.Select(f => f.Area), 220), Done = () => !Near(Level._flameVents.Select(f => f.Area), 300) },
                new() { Id = "laser", Text = "Laser gates pulse on and off. Time your run.", When = () => Near(Level._laserGates.Select(l => l.Bounds), 220), Done = () => !Near(Level._laserGates.Select(l => l.Bounds), 300) },
                new() { Id = "acid", Text = "Don't touch the liquid. It melts anything that falls in.", When = () => Near(Level._acidPools.Select(a => a.Bounds), 200), Done = () => !Near(Level._acidPools.Select(a => a.Bounds), 280) },
                new() { Id = "keycard", Text = "This door needs the keycard of the same colour.", When = () => Near(Level._blocks.Where(b => b.Kind == BlockKind.KeyDoor && !b.Open).Select(b => b.Bounds), 160), Done = () => !Near(Level._blocks.Where(b => b.Kind == BlockKind.KeyDoor && !b.Open).Select(b => b.Bounds), 220) },
                new() { Id = "plate", Text = "A pressure plate. Something heavy, like a crate, keeps it pressed.", When = () => Near(Level._plates.Select(p => p.Bounds), 180), Done = () => !Near(Level._plates.Select(p => p.Bounds), 260) },
            };
        }

        private void UpdateHints(InputManager input, float dt)
        {
            if (_hints == null)
                return;

            _levelTime += dt;

            if (input.AttackPressed()) _didAttack = true;
            if (input.ShootPressed() && Player.EvolutionStage >= 2) _didShoot = true;
            if (Player.IsDashing) _didDash = true;
            if (input.ScanPressed()) _didScan = true;
            if (input.InteractPressed()) _didInteract = true;

            // the current card: done -> short pause -> fade; never stays up forever
            if (_hint != null)
            {
                _hintTime += dt;

                // decide once, then stay that way until the card is gone
                if (!_hintLeaving && (_hint.Done() || _hintTime > HintLife))
                {
                    _hintLeaving = true;
                    _hintSucceeded = _hint.Done();
                    _hintDoneTimer = _hintSucceeded ? 0.35f : 0f;
                    AddFlag("hint:" + _hint.Id);

                    if (_hintSucceeded)
                        AudioManager.Play("ui_select", 0.4f);
                }

                if (_hintLeaving)
                {
                    if (_hintDoneTimer > 0f)
                    {
                        _hintDoneTimer = Math.Max(0f, _hintDoneTimer - dt);
                    }
                    else
                    {
                        _hintFade = Math.Max(0f, _hintFade - dt * 5f);

                        if (_hintFade <= 0f)
                        {
                            _hint = null;
                            _hintLeaving = false;
                        }
                    }
                }
                else
                {
                    _hintFade = Math.Min(1f, _hintFade + dt * 5f);
                }

                return;
            }

            // nothing up: the first one that applies (and hasn't been seen) gets the stage.
            // Checked a few times a second, not every frame.
            if (_cinematic || _isTransitioning || _letterbox > 0.1f)
                return;

            _hintCheck -= dt;
            if (_hintCheck > 0f)
                return;
            _hintCheck = 0.2f;

            foreach (Hint hint in _hints)
            {
                if (HasFlag("hint:" + hint.Id))
                    continue;

                if (!hint.When())
                    continue;

                // already done before the card would have come up (e.g. jumped straight away)
                if (hint.Done() && hint.Id != "pause" && hint.Id != "journal")
                {
                    AddFlag("hint:" + hint.Id);
                    continue;
                }

                _hint = hint;
                _hintTime = 0f;
                _hintFade = 0f;
                _hintDoneTimer = 0f;
                _hintSucceeded = false;
                _hintLeaving = false;
                AudioManager.Play("ui_move", 0.5f);
                break;
            }
        }

        // button names for the device the player is using
        private static string Buttons(string text)
        {
            bool pad = InputManager.UsingGamepad;

            return text
                .Replace("{MOVE}", pad ? "[LEFT STICK]" : "[A] [D]")
                .Replace("{JUMP}", pad ? "[A]" : "[SPACE]")
                .Replace("{ATTACK}", pad ? "[X]" : "[J]")
                .Replace("{SHOOT}", pad ? "[Y]" : "[K]")
                .Replace("{DASH}", pad ? "[RB]" : "[L]")
                .Replace("{TETHER}", pad ? "[LB]" : "[I]")
                .Replace("{SCAN}", pad ? "[LT]" : "[Q]")
                .Replace("{INTERACT}", pad ? "[B]" : "[E]")
                .Replace("{JOURNAL}", pad ? "[BACK]" : "[TAB]")
                .Replace("{PAUSE}", pad ? "[START]" : "[ESC]")
                .Replace("{UP}", pad ? "[UP]" : "[W]")
                .Replace("{DOWN}", pad ? "[DOWN]" : "[S]");
        }

        private void DrawHint(SpriteBatch spriteBatch, int w, int h)
        {
            if (_hint == null || _hintFade <= 0.01f)
            {
                _hintTop = -1;
                return;
            }

            SpriteFont font = Scenes.Font;

            if (_hintCachedFor != _hint || _hintCachedPad != InputManager.UsingGamepad || _hintCachedLang != Loc.Current)
            {
                _hintCachedFor = _hint;
                _hintCachedPad = InputManager.UsingGamepad;
                _hintCachedLang = Loc.Current;
                _hintWrapped = Ui.Wrap(font, Buttons(Loc.T(_hint.Text)), 560f);
                _hintSize = font.MeasureString(Ui.Safe(_hintWrapped));
            }

            bool done = _hintLeaving && _hintSucceeded;

            // slides up from under the screen with a little overshoot, drops back down when leaving
            float t = MathHelper.Clamp(_hintFade, 0f, 1f);
            float c = 1.9f;
            float ease = 1f + (c + 1f) * (float)Math.Pow(t - 1f, 3) + c * (float)Math.Pow(t - 1f, 2);
            float slide = (1f - ease) * 90f;

            // quick pop when it's done
            float pop = done && _hintDoneTimer > 0f ? 1f + 0.06f * (float)Math.Sin((0.35f - _hintDoneTimer) / 0.35f * Math.PI) : 1f;

            int width = (int)(Math.Max(_hintSize.X + 48, 300) * pop);
            int height = (int)((_hintSize.Y + 40) * pop);
            Rectangle card = new Rectangle(w / 2 - width / 2, (int)(h - 30 - height + slide), width, height);
            _hintTop = card.Y;

            Color accent = done ? Theme.Positive : Theme.Info;
            float alpha = Math.Min(1f, _hintFade * 1.5f);

            // soft glow under the card that breathes
            float breathe = 0.5f + 0.5f * (float)Math.Sin(_hintTime * 4f);
            Rectangle glow = card;
            glow.Inflate(6, 6);
            Ui.Rect(spriteBatch, glow, accent * (0.08f + 0.06f * breathe) * alpha);

            Theme.Panel(spriteBatch, card, accent, 0.92f * alpha);
            Ui.Text(spriteBatch, Theme.Mono, done ? Loc.T("DONE") : Loc.T("HOW TO"), new Vector2(card.X + 20, card.Y + 7), accent * alpha);
            Ui.Text(spriteBatch, font, _hintWrapped, new Vector2(card.X + 20, card.Y + 27), Theme.Text * alpha);

            // time left before it goes away by itself
            if (!_hintLeaving)
            {
                float left = MathHelper.Clamp(1f - _hintTime / HintLife, 0f, 1f);
                Ui.Rect(spriteBatch, new Rectangle(card.X + 10, card.Bottom - 4, (int)((card.Width - 20) * left), 2), accent * 0.7f * alpha);
            }
        }
    }
}
