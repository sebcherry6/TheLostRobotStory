using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;

namespace TheLostRobotStory.Scenes
{
    // Shared frame for every mini-game: dims the game behind it, draws a panel
    // with a title, and reports the result once through onDone.
    public abstract class MiniGameScene : Scene
    {
        private readonly Action<bool> _onDone;
        private bool _reported;

        protected float Time;
        protected float EndTimer = -1f;   // > 0 while the win/lose message shows
        protected bool Won;
        protected string Title = "";
        protected string Help = "";

        public override bool IsOverlay => true;

        protected MiniGameScene(Action<bool> onDone)
        {
            _onDone = onDone;
        }

        protected Rectangle Panel => new Rectangle(Scenes.ScreenWidth / 2 - 360, Scenes.ScreenHeight / 2 - 230, 720, 460);

        protected void Finish(bool won)
        {
            if (EndTimer >= 0)
                return;

            Won = won;
            EndTimer = 1.1f;
            AudioManager.Play(won ? "hack_success" : "hack_fail");
        }

        public override void OnEnter()
        {
            AudioManager.SetDucked(true);
        }

        public override void OnExit()
        {
            AudioManager.SetDucked(false);
        }

        public sealed override void Update(GameTime gameTime, InputManager input)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            Time += dt;

            if (EndTimer >= 0)
            {
                EndTimer -= dt;

                if (EndTimer < 0 && !_reported)
                {
                    _reported = true;
                    Scenes.Pop();
                    _onDone?.Invoke(Won);
                }

                return;
            }

            if (input.Back())
            {
                Finish(false);
                return;
            }

            Tick(dt, input);
        }

        protected abstract void Tick(float dt, InputManager input);
        protected abstract void DrawGame(SpriteBatch spriteBatch, Rectangle area);

        public sealed override void Draw(SpriteBatch spriteBatch)
        {
            Rectangle panel = Panel;

            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * 0.82f);
            Theme.Panel(spriteBatch, panel, Theme.Accent, 0.97f);
            Theme.Brackets(spriteBatch, new Rectangle(panel.X - 6, panel.Y - 6, panel.Width + 12, panel.Height + 12), Theme.Accent * 0.5f, 14);

            Ui.Text(spriteBatch, Theme.Mono, "// " + Loc.T(Title), new Vector2(panel.X + 24, panel.Y + 16), Theme.AccentLight);
            Ui.Text(spriteBatch, Theme.Mono, Help, new Vector2(panel.X + 24, panel.Bottom - 30), Theme.TextMuted, Ui.Fit(Theme.Mono, Help, panel.Width - 48));

            DrawGame(spriteBatch, new Rectangle(panel.X + 24, panel.Y + 48, panel.Width - 48, panel.Height - 90));

            if (EndTimer >= 0)
            {
                string text = Won ? "ACCESS GRANTED" : "FAILED";
                Color color = Won ? Theme.Positive : Theme.Accent;
                float scale = Theme.TitleScale(2.5f);

                Ui.Rect(spriteBatch, new Rectangle(panel.X, panel.Center.Y - 40, panel.Width, 80), Theme.Background * 0.92f);
                Ui.TextCentered(spriteBatch, Theme.Heading, text, panel.Center.X, panel.Center.Y - Theme.Heading.LineSpacing * scale / 2f, color, scale);
            }

            spriteBatch.End();
        }
    }

    // =========================================================
    // HACKING: rotate circuit tiles so the signal runs from the input
    // port on the left to the output on the right before THE CORE's
    // trace fills up.
    // =========================================================
    public class HackScene : MiniGameScene
    {
        // connection bits
        private const int N = 1, E = 2, S = 4, W = 8;

        private readonly int _cols;
        private readonly int _rows;
        private readonly int[,] _tiles;
        private readonly bool[,] _powered;
        private readonly int _sourceRow;
        private int _sinkRow;
        private readonly float _traceTime;
        private float _trace;
        private Point _cursor;

        public HackScene(int difficulty, Action<bool> onDone) : base(onDone)
        {
            difficulty = Math.Clamp(difficulty, 1, 3);

            _cols = 5 + difficulty;
            _rows = difficulty >= 2 ? 5 : 4;
            _traceTime = 34f - difficulty * 6f;
            _tiles = new int[_cols, _rows];
            _powered = new bool[_cols, _rows];

            Title = "BREACH THE NETWORK";
            Help = "ARROWS move   E / SPACE rotate   ESC give up";

            Random random = Random.Shared;
            _sourceRow = random.Next(_rows);
            BuildPuzzle(random);
            UpdatePower();
        }

        private void BuildPuzzle(Random random)
        {
            // carve a guaranteed route with a random walk that leans to the right
            var path = new List<Point>();
            var visited = new HashSet<Point>();

            bool Walk(Point at)
            {
                path.Add(at);
                visited.Add(at);

                if (at.X == _cols - 1 && random.Next(3) > 0)
                    return true;

                var options = new List<Point>
                {
                    new Point(at.X + 1, at.Y), new Point(at.X + 1, at.Y),
                    new Point(at.X, at.Y - 1), new Point(at.X, at.Y + 1)
                };

                // shuffle, keeping some preference for going right
                for (int i = options.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (options[i], options[j]) = (options[j], options[i]);
                }

                foreach (Point next in options)
                {
                    if (next.X < 0 || next.Y < 0 || next.X >= _cols || next.Y >= _rows || visited.Contains(next))
                        continue;

                    if (Walk(next))
                        return true;
                }

                if (at.X == _cols - 1)
                    return true;

                path.RemoveAt(path.Count - 1);
                return false;
            }

            Walk(new Point(0, _sourceRow));
            _sinkRow = path[^1].Y;

            var onPath = new HashSet<Point>(path);

            // connect each path tile to the previous and next one
            for (int i = 0; i < path.Count; i++)
            {
                Point at = path[i];
                int mask = 0;

                Point prev = i == 0 ? new Point(at.X - 1, at.Y) : path[i - 1];
                Point next = i == path.Count - 1 ? new Point(at.X + 1, at.Y) : path[i + 1];

                mask |= Direction(at, prev);
                mask |= Direction(at, next);

                _tiles[at.X, at.Y] = mask;
            }

            // the rest of the board is noise: straights, corners and tees
            int[] shapes = { N | S, N | E, N | E | S, E | W, S | W };

            for (int x = 0; x < _cols; x++)
            {
                for (int y = 0; y < _rows; y++)
                {
                    if (!onPath.Contains(new Point(x, y)))
                        _tiles[x, y] = shapes[random.Next(shapes.Length)];

                    // scramble every tile
                    int turns = random.Next(4);
                    for (int t = 0; t < turns; t++)
                        _tiles[x, y] = Rotate(_tiles[x, y]);
                }
            }

            _cursor = new Point(0, _sourceRow);
        }

        private static int Direction(Point from, Point to)
        {
            if (to.X > from.X) return E;
            if (to.X < from.X) return W;
            if (to.Y > from.Y) return S;
            return N;
        }

        private static int Rotate(int mask) => ((mask << 1) | (mask >> 3)) & 15;

        // flood the signal from the input port through matching connections
        private void UpdatePower()
        {
            Array.Clear(_powered, 0, _powered.Length);

            if ((_tiles[0, _sourceRow] & W) == 0)
                return;

            var stack = new Stack<Point>();
            stack.Push(new Point(0, _sourceRow));
            _powered[0, _sourceRow] = true;

            while (stack.Count > 0)
            {
                Point at = stack.Pop();
                int mask = _tiles[at.X, at.Y];

                TryFlow(stack, at, mask, N, 0, -1, S);
                TryFlow(stack, at, mask, E, 1, 0, W);
                TryFlow(stack, at, mask, S, 0, 1, N);
                TryFlow(stack, at, mask, W, -1, 0, E);
            }
        }

        private void TryFlow(Stack<Point> stack, Point at, int mask, int bit, int dx, int dy, int opposite)
        {
            if ((mask & bit) == 0)
                return;

            int x = at.X + dx, y = at.Y + dy;

            if (x < 0 || y < 0 || x >= _cols || y >= _rows || _powered[x, y])
                return;

            if ((_tiles[x, y] & opposite) == 0)
                return;

            _powered[x, y] = true;
            stack.Push(new Point(x, y));
        }

        private bool Solved => _powered[_cols - 1, _sinkRow] && (_tiles[_cols - 1, _sinkRow] & E) != 0;

        protected override void Tick(float dt, InputManager input)
        {
            _trace += dt;

            // warning blips speed up as the trace closes in
            float left = 1f - _trace / _traceTime;
            if (left < 0.35f && (int)(Time * (left < 0.15f ? 6 : 3)) != (int)((Time - dt) * (left < 0.15f ? 6 : 3)))
                AudioManager.Play("hack_trace", 0.4f, 0f);

            if (_trace >= _traceTime)
            {
                Finish(false);
                return;
            }

            if (input.MenuLeft()) _cursor.X = Math.Max(0, _cursor.X - 1);
            if (input.MenuRight()) _cursor.X = Math.Min(_cols - 1, _cursor.X + 1);
            if (input.MenuUp()) _cursor.Y = Math.Max(0, _cursor.Y - 1);
            if (input.MenuDown()) _cursor.Y = Math.Min(_rows - 1, _cursor.Y + 1);

            if (input.Confirm() || input.InteractPressed())
            {
                _tiles[_cursor.X, _cursor.Y] = Rotate(_tiles[_cursor.X, _cursor.Y]);
                AudioManager.Play("hack_rotate", 0.6f, 0.1f);
                UpdatePower();

                if (Solved)
                    Finish(true);
            }
        }

        protected override void DrawGame(SpriteBatch spriteBatch, Rectangle area)
        {
            int cell = Math.Min((area.Width - 80) / _cols, (area.Height - 50) / _rows);
            int gridW = cell * _cols, gridH = cell * _rows;
            int ox = area.Center.X - gridW / 2;
            int oy = area.Y + 36 + (area.Height - 36 - gridH) / 2;

            // trace bar
            float left = MathHelper.Clamp(1f - _trace / _traceTime, 0f, 1f);
            Rectangle bar = new Rectangle(area.X, area.Y, area.Width, 8);
            Ui.Rect(spriteBatch, bar, Theme.Line);
            Ui.Rect(spriteBatch, new Rectangle(bar.X, bar.Y, (int)(bar.Width * (1f - left)), bar.Height), Theme.Accent);
            Ui.Text(spriteBatch, Theme.Mono, Loc.F("CORE TRACE {0}%", (int)((1f - left) * 100)), new Vector2(area.X, area.Y + 12), left < 0.3f ? Theme.Accent : Theme.TextDim);

            // ports
            Rectangle source = new Rectangle(ox - 26, oy + _sourceRow * cell + cell / 2 - 8, 20, 16);
            Rectangle sink = new Rectangle(ox + gridW + 6, oy + _sinkRow * cell + cell / 2 - 8, 20, 16);
            Ui.Rect(spriteBatch, source, Theme.Positive);
            Ui.Rect(spriteBatch, sink, Solved ? Theme.Positive : Theme.Line);

            for (int x = 0; x < _cols; x++)
            {
                for (int y = 0; y < _rows; y++)
                {
                    Rectangle r = new Rectangle(ox + x * cell + 2, oy + y * cell + 2, cell - 4, cell - 4);
                    bool selected = _cursor == new Point(x, y);
                    Color wire = _powered[x, y] ? Theme.Positive : Theme.TextMuted;

                    Ui.Rect(spriteBatch, r, selected ? Theme.SurfaceRaised : Theme.Surface);
                    Ui.Border(spriteBatch, r, selected ? Theme.AccentLight : Theme.Line, selected ? 2 : 1);

                    int mask = _tiles[x, y];
                    int c = r.Center.X, m = r.Center.Y, t = Math.Max(3, cell / 9);

                    Ui.Rect(spriteBatch, new Rectangle(c - t, m - t, t * 2, t * 2), wire);
                    if ((mask & N) != 0) Ui.Rect(spriteBatch, new Rectangle(c - t / 2, r.Y, t, m - r.Y), wire);
                    if ((mask & S) != 0) Ui.Rect(spriteBatch, new Rectangle(c - t / 2, m, t, r.Bottom - m), wire);
                    if ((mask & W) != 0) Ui.Rect(spriteBatch, new Rectangle(r.X, m - t / 2, c - r.X, t), wire);
                    if ((mask & E) != 0) Ui.Rect(spriteBatch, new Rectangle(c, m - t / 2, r.Right - c, t), wire);
                }
            }
        }
    }

    // =========================================================
    // CALIBRATION: stop the moving needle inside the green zone.
    // The zone shrinks each round. Three misses and it's a fail.
    // =========================================================
    public class CalibrateScene : MiniGameScene
    {
        private readonly int _rounds;
        private int _round;
        private int _misses;
        private float _needle;      // 0..1
        private float _direction = 1f;
        private float _zoneCentre;
        private float _zoneWidth;
        private float _flash;
        private bool _hit;

        public CalibrateScene(int rounds, Action<bool> onDone) : base(onDone)
        {
            _rounds = Math.Max(1, rounds);
            Title = "CALIBRATE";
            Help = "E / SPACE lock the needle   ESC give up";
            NewZone();
        }

        private float Speed => 0.65f + _round * 0.25f;

        private void NewZone()
        {
            _zoneWidth = MathHelper.Clamp(0.24f - _round * 0.05f, 0.08f, 0.3f);
            _zoneCentre = 0.15f + (float)Random.Shared.NextDouble() * 0.7f;
        }

        protected override void Tick(float dt, InputManager input)
        {
            if (_flash > 0)
                _flash -= dt;

            _needle += _direction * Speed * dt;

            if (_needle > 1f) { _needle = 1f; _direction = -1f; }
            if (_needle < 0f) { _needle = 0f; _direction = 1f; }

            if (!(input.Confirm() || input.InteractPressed()))
                return;

            _hit = Math.Abs(_needle - _zoneCentre) <= _zoneWidth / 2f;
            _flash = 0.3f;

            if (_hit)
            {
                _round++;
                AudioManager.Play("calibrate_hit", 0.8f, 0f);

                if (_round >= _rounds)
                    Finish(true);
                else
                    NewZone();
            }
            else
            {
                _misses++;
                AudioManager.Play("block", 0.7f);

                if (_misses >= 3)
                    Finish(false);
            }
        }

        protected override void DrawGame(SpriteBatch spriteBatch, Rectangle area)
        {
            Rectangle track = new Rectangle(area.X + 30, area.Center.Y - 14, area.Width - 60, 28);

            Ui.Rect(spriteBatch, track, Theme.Surface);
            Ui.Border(spriteBatch, track, Theme.Line, 1);

            // tick marks
            for (int i = 0; i <= 20; i++)
            {
                int x = track.X + track.Width * i / 20;
                Ui.Rect(spriteBatch, new Rectangle(x, track.Bottom + 4, 1, i % 5 == 0 ? 10 : 5), Theme.TextMuted);
            }

            int zoneX = track.X + (int)(track.Width * (_zoneCentre - _zoneWidth / 2f));
            Ui.Rect(spriteBatch, new Rectangle(zoneX, track.Y + 2, (int)(track.Width * _zoneWidth), track.Height - 4), Theme.Positive * 0.55f);

            int needleX = track.X + (int)(track.Width * _needle);
            Ui.Rect(spriteBatch, new Rectangle(needleX - 2, track.Y - 16, 4, track.Height + 32), _flash > 0 ? (_hit ? Theme.Positive : Theme.Accent) : Theme.Text);

            Ui.TextCentered(spriteBatch, Theme.Mono, Loc.F("ROUND {0}/{1}", Math.Min(_round + 1, _rounds), _rounds), area.Center.X, area.Y + 20, Theme.TextDim);

            for (int i = 0; i < 3; i++)
                Ui.Rect(spriteBatch, new Rectangle(area.Center.X - 30 + i * 22, area.Y + 50, 14, 6), i < _misses ? Theme.Accent : Theme.Line);
        }
    }

    // =========================================================
    // MEMORY: watch the lights, then repeat them with the arrows.
    // =========================================================
    public class MemoryScene : MiniGameScene
    {
        private readonly List<int> _sequence = new();
        private int _shown;           // how far the playback is
        private int _entered;         // how many the player got right
        private bool _playback = true;
        private float _timer = 0.8f;
        private int _lit = -1;
        private float _litTimer;

        private static readonly Color[] Colors = { Theme.Info, Theme.Warning, Theme.Accent, Theme.Positive };

        public MemoryScene(int length, Action<bool> onDone) : base(onDone)
        {
            Title = "RESTORE MEMORY";
            Help = "WATCH, then repeat with the ARROWS   ESC give up";

            for (int i = 0; i < Math.Clamp(length, 3, 9); i++)
                _sequence.Add(Random.Shared.Next(4));
        }

        private void Light(int node)
        {
            _lit = node;
            _litTimer = 0.35f;
            AudioManager.Play("memory_" + node, 0.8f, 0f);
        }

        protected override void Tick(float dt, InputManager input)
        {
            if (_litTimer > 0)
            {
                _litTimer -= dt;

                if (_litTimer <= 0)
                    _lit = -1;
            }

            if (_playback)
            {
                _timer -= dt;

                if (_timer <= 0)
                {
                    if (_shown < _sequence.Count)
                    {
                        Light(_sequence[_shown]);
                        _shown++;
                        _timer = 0.6f;
                    }
                    else
                    {
                        _playback = false;
                    }
                }

                return;
            }

            int pressed =
                input.MenuUp() ? 0 :
                input.MenuRight() ? 1 :
                input.MenuDown() ? 2 :
                input.MenuLeft() ? 3 : -1;

            if (pressed < 0)
                return;

            Light(pressed);

            if (pressed != _sequence[_entered])
            {
                Finish(false);
                return;
            }

            _entered++;

            if (_entered >= _sequence.Count)
                Finish(true);
        }

        protected override void DrawGame(SpriteBatch spriteBatch, Rectangle area)
        {
            Vector2 centre = area.Center.ToVector2() + new Vector2(0, 10);
            Vector2[] offsets = { new(0, -110), new(110, 0), new(0, 110), new(-110, 0) };

            for (int i = 0; i < 4; i++)
            {
                bool lit = _lit == i;
                Theme.Disc(spriteBatch, centre + offsets[i], lit ? 42 : 36, Colors[i] * (lit ? 1f : 0.25f));
                Theme.Disc(spriteBatch, centre + offsets[i], 20, lit ? Color.White * 0.8f : Theme.Surface);
            }

            Theme.Disc(spriteBatch, centre, 22, Theme.SurfaceRaised);

            string status = _playback ? "WATCH" : $"{_entered}/{_sequence.Count}";
            Ui.TextCentered(spriteBatch, Theme.Mono, status, centre.X, centre.Y - 8, Theme.TextDim);
        }
    }

    // =========================================================
    // ARCADE CABINET: "BYTE RUN" - jump the crates for as long as you can.
    // onScore gets the final score each time a run ends.
    // =========================================================
    public class ArcadeScene : Scene
    {
        private readonly Action<int> _onScore;
        private readonly int _target;
        private int _best;

        private float _y;
        private float _vy;
        private float _speed;
        private float _distance;
        private float _spawn;
        private bool _dead;
        private bool _started;
        private float _time;
        private readonly List<Rectangle> _blocks = new();

        private const int Ground = 260;

        public override bool IsOverlay => true;

        public ArcadeScene(int best, int target, Action<int> onScore)
        {
            _best = best;
            _target = target;
            _onScore = onScore;
            Reset();
        }

        private int Score => (int)(_distance / 10f);

        private void Reset()
        {
            _y = Ground;
            _vy = 0;
            _speed = 260f;
            _distance = 0;
            _spawn = 1.2f;
            _dead = false;
            _blocks.Clear();
        }

        public override void OnEnter() => AudioManager.SetDucked(true);
        public override void OnExit() => AudioManager.SetDucked(false);

        public override void Update(GameTime gameTime, InputManager input)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            _time += dt;

            if (input.Back())
            {
                Scenes.Pop();
                return;
            }

            if (!_started || _dead)
            {
                if (input.Confirm() || input.JumpPressed())
                {
                    Reset();
                    _started = true;
                    AudioManager.Play("arcade_start", 0.7f, 0f);
                }

                return;
            }

            bool onGround = _y >= Ground;

            if ((input.JumpPressed() || input.Confirm()) && onGround)
            {
                _vy = -560f;
                AudioManager.Play("arcade_jump", 0.5f, 0.1f);
            }

            _vy += 1700f * dt;
            _y = Math.Min(Ground, _y + _vy * dt);

            if (_y >= Ground)
                _vy = 0;

            _speed += 8f * dt;
            _distance += _speed * dt;

            _spawn -= dt;

            if (_spawn <= 0)
            {
                int h = 16 + Random.Shared.Next(3) * 10;
                int w = 14 + Random.Shared.Next(2) * 14;
                _blocks.Add(new Rectangle(620, Ground - h, w, h));
                _spawn = 0.7f + (float)Random.Shared.NextDouble() * 0.9f - Math.Min(0.3f, _distance / 20000f);
            }

            Rectangle player = new Rectangle(80, (int)_y - 20, 16, 20);

            for (int i = _blocks.Count - 1; i >= 0; i--)
            {
                Rectangle b = _blocks[i];
                b.X -= (int)Math.Ceiling(_speed * dt);
                _blocks[i] = b;

                if (b.Right < 0)
                    _blocks.RemoveAt(i);
                else if (b.Intersects(player))
                    GameOver();
            }
        }

        private void GameOver()
        {
            _dead = true;
            AudioManager.Play("arcade_over", 0.8f, 0f);

            if (Score > _best)
                _best = Score;

            _onScore?.Invoke(Score);
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth, h = Scenes.ScreenHeight;
            Rectangle screen = new Rectangle(w / 2 - 320, h / 2 - 180, 640, 360);
            Color green = Theme.Positive;

            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * 0.85f);

            // cabinet bezel and the screen
            Ui.Rect(spriteBatch, new Rectangle(screen.X - 20, screen.Y - 50, screen.Width + 40, screen.Height + 90), new Color(28, 30, 38));
            Ui.Rect(spriteBatch, screen, new Color(6, 14, 10));
            Ui.TextCentered(spriteBatch, Theme.Mono, "B Y T E   R U N", screen.Center.X, screen.Y - 36, Theme.AccentLight);

            int ox = screen.X, oy = screen.Y;

            Ui.Rect(spriteBatch, new Rectangle(ox, oy + Ground, screen.Width, 2), green * 0.8f);

            // ground stripes scroll with the speed
            for (int x = -(int)(_distance % 40); x < screen.Width; x += 40)
                Ui.Rect(spriteBatch, new Rectangle(ox + x, oy + Ground + 8, 14, 2), green * 0.35f);

            // the little runner: blocky robot, legs alternate
            int py = oy + (int)_y - 20;
            Ui.Rect(spriteBatch, new Rectangle(ox + 80, py, 16, 14), green);
            Ui.Rect(spriteBatch, new Rectangle(ox + 90, py + 3, 4, 3), Color.Black);
            bool step = (int)(_distance / 30) % 2 == 0;
            Ui.Rect(spriteBatch, new Rectangle(ox + (step ? 82 : 86), py + 14, 4, 6), green);
            Ui.Rect(spriteBatch, new Rectangle(ox + (step ? 90 : 88), py + 14, 4, 6), green);

            foreach (Rectangle b in _blocks)
            {
                if (b.X < screen.Width)
                {
                    Ui.Rect(spriteBatch, new Rectangle(ox + b.X, oy + b.Y, b.Width, b.Height), Theme.Warning);
                    Ui.Border(spriteBatch, new Rectangle(ox + b.X, oy + b.Y, b.Width, b.Height), Color.Black * 0.5f, 1);
                }
            }

            Ui.Text(spriteBatch, Theme.Mono, Loc.F("SCORE {0:00000}", Score), new Vector2(ox + 12, oy + 10), green);
            string best = Loc.F("BEST {0:00000}", _best);
            Ui.Text(spriteBatch, Theme.Mono, best, new Vector2(ox + screen.Width - 12 - Ui.Measure(Theme.Mono, best).X, oy + 10), green * 0.7f);

            if (!_started || _dead)
            {
                string title = _dead ? "GAME OVER" : "PRESS SPACE";
                bool blink = (int)(_time * 2) % 2 == 0;

                Ui.TextCentered(spriteBatch, Theme.Mono, title, screen.Center.X, oy + 110, green);
                Ui.TextCentered(spriteBatch, Theme.Mono, Loc.F("REACH {0} FOR A PRIZE", _target), screen.Center.X, oy + 140, green * 0.6f);

                if (blink)
                    Ui.TextCentered(spriteBatch, Theme.Mono, "SPACE play   ESC leave", screen.Center.X, oy + 180, green * 0.8f);
            }

            // scanlines over the cabinet screen
            for (int y = screen.Y; y < screen.Bottom; y += 3)
                Ui.Rect(spriteBatch, new Rectangle(screen.X, y, screen.Width, 1), Color.Black * 0.25f);

            spriteBatch.End();
        }
    }

    // =========================================================
    // WORKBENCH: Sprocket's upgrade shop. Pick an upgrade, pay in scrap,
    // then calibrate the part to fit it.
    // =========================================================
    public class UpgradeDef
    {
        public string Id;
        public string Name;
        public string Description;
        public int[] Costs;
        public Func<SaveData, bool> Available;
    }

    public class WorkbenchScene : MenuScene
    {
        public static readonly UpgradeDef[] Upgrades =
        {
            new UpgradeDef { Id = "plating", Name = "Armour plating", Description = "+1 max health", Costs = new[] { 40, 70, 110 }, Available = s => true },
            new UpgradeDef { Id = "servo", Name = "Servo arm", Description = "+1 strike damage", Costs = new[] { 50, 100 }, Available = s => true },
            new UpgradeDef { Id = "capacitor", Name = "Arc capacitor", Description = "+1 shot damage", Costs = new[] { 60, 110 }, Available = s => s.EvolutionStage >= 2 },
            new UpgradeDef { Id = "coolant", Name = "Overclock coolant", Description = "Dash recharges faster", Costs = new[] { 50, 90 }, Available = s => s.EvolutionStage >= 4 },
            new UpgradeDef { Id = "magnet", Name = "Magnet coil", Description = "Pulls scrap from further away", Costs = new[] { 30, 60 }, Available = s => true },
            new UpgradeDef { Id = "lens", Name = "Scan lens", Description = "Scan reveals for longer", Costs = new[] { 40 }, Available = s => s.Flags.Contains("ability:scan") },
        };

        private readonly SaveData _save;
        private readonly Action<UpgradeDef> _onBought;

        public override bool IsOverlay => true;

        public WorkbenchScene(SaveData save, Action<UpgradeDef> onBought)
        {
            _save = save;
            _onBought = onBought;
            Title = "WORKBENCH";
            TitleScale = 1.5f;

            foreach (UpgradeDef upgrade in Upgrades)
            {
                UpgradeDef u = upgrade;
                AddDynamic(() => Label(u), () => Buy(u), null, () => CanBuy(u));
            }

            Add("Leave", () => Scenes.Pop());
        }

        public override void OnEnter()
        {
            base.OnEnter();
            Subtitle = Loc.F("SCRAP {0}", _save.Scrap);
        }

        protected override void OnBack() => Scenes.Pop();

        private string Label(UpgradeDef u)
        {
            int level = _save.UpgradeLevel(u.Id);

            if (!u.Available(_save))
                return Loc.F("{0}  [LOCKED]", Loc.T(u.Name));

            if (level >= u.Costs.Length)
                return Loc.F("{0}  [MAX]", Loc.T(u.Name));

            return Loc.F("{0} {1}/{2}  -  {3}  ({4} scrap)", Loc.T(u.Name), level + 1, u.Costs.Length, Loc.T(u.Description), u.Costs[level]);
        }

        private bool CanBuy(UpgradeDef u)
        {
            int level = _save.UpgradeLevel(u.Id);
            return u.Available(_save) && level < u.Costs.Length && _save.Scrap >= u.Costs[level];
        }

        private void Buy(UpgradeDef u)
        {
            if (!CanBuy(u))
                return;

            int cost = u.Costs[_save.UpgradeLevel(u.Id)];

            // the part only goes in once it's calibrated; a failed try costs nothing
            Scenes.Push(new CalibrateScene(2, won =>
            {
                if (!won || _save.Scrap < cost)
                    return;

                _save.Scrap -= cost;
                _save.Upgrades[u.Id] = _save.UpgradeLevel(u.Id) + 1;
                Subtitle = Loc.F("SCRAP {0}", _save.Scrap);

                AudioManager.Play("upgrade");
                _onBought?.Invoke(u);
            }));
        }
    }

    // =========================================================
    // TRANSIT: the Haven lift. Travel on, or back to a finished area.
    // =========================================================
    public class TransitScene : MenuScene
    {
        public override bool IsOverlay => true;

        public TransitScene(IEnumerable<(string Label, string Level)> destinations, Action<string> onPick)
        {
            Title = "HAVEN TRANSIT";
            TitleScale = 1.5f;
            Subtitle = "Old service lifts. THE CORE stopped watching them years ago.";

            foreach (var (label, level) in destinations)
            {
                string target = level;

                // a null level is a locked destination: listed, but it goes nowhere
                Add(label, () =>
                {
                    if (target == null)
                    {
                        AudioManager.Play("hack_fail");
                        return;
                    }

                    Scenes.Pop();
                    onPick?.Invoke(target);
                });
            }

            Add("Stay in Haven", () => Scenes.Pop());
        }

        protected override void OnBack() => Scenes.Pop();
    }
}
