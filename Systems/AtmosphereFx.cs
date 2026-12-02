using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;

namespace TheLostRobotStory.Systems
{
    // Screen-space mood for each area, drawn in two layers:
    //   back  - behind the level (light shafts, fog, stars, distant glow)
    //   front - over the level (sparks, drips, embers, data bits, fireflies)
    // Everything is generated, so it works without any extra art.
    public class AtmosphereFx
    {
        private struct Bit
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public float Size;
            public float Phase;
            public bool Alive;
        }

        private readonly Bit[] _front = new Bit[140];
        private readonly Bit[] _back = new Bit[60];
        private readonly Random _random = new();

        private string _kind = "factory";
        private float _time;
        private float _spawn;
        private float _burst;
        private int _w = 1280, _h = 720;

        public void Configure(string kind)
        {
            _kind = string.IsNullOrEmpty(kind) ? "factory" : kind;
            Array.Clear(_front, 0, _front.Length);
            Array.Clear(_back, 0, _back.Length);

            // stars and fog start already spread over the screen
            for (int i = 0; i < _back.Length; i++)
                SpawnBack(ref _back[i], true);
        }

        private float Rand(float min, float max) => min + (float)_random.NextDouble() * (max - min);

        // =====================================================
        // UPDATE
        // =====================================================

        public void Update(float dt, Vector2 cameraDelta, int screenW, int screenH)
        {
            _time += dt;
            _w = screenW;
            _h = screenH;

            // ---- back layer drifts slowly, slides a little with the camera
            for (int i = 0; i < _back.Length; i++)
            {
                ref Bit b = ref _back[i];
                b.Position += b.Velocity * dt + cameraDelta * 0.15f;
                b.Phase += dt;

                if (b.Position.X < -200) b.Position.X += _w + 400;
                if (b.Position.X > _w + 200) b.Position.X -= _w + 400;
                if (b.Position.Y < -200) b.Position.Y += _h + 400;
                if (b.Position.Y > _h + 200) b.Position.Y -= _h + 400;
            }

            // ---- front layer: spawn at a rate per mood
            float rate = _kind switch
            {
                "furnace" => 26f,
                "lab" => 14f,
                "tunnels" => 10f,
                "core" => 18f,
                "haven" => 4f,
                "bay" => 6f,
                _ => 0f
            };

            _spawn += rate * dt;

            while (_spawn >= 1f)
            {
                _spawn -= 1f;
                SpawnFront();
            }

            // factories throw bursts of welding sparks every few seconds
            if (_kind == "factory")
            {
                _burst -= dt;

                if (_burst <= 0)
                {
                    _burst = Rand(2.5f, 5f);
                    float x = Rand(_w * 0.1f, _w * 0.9f);

                    for (int i = 0; i < 18; i++)
                        SpawnFront(new Vector2(x, Rand(-10, 30)), new Vector2(Rand(-80, 80), Rand(20, 160)), Rand(0.8f, 1.6f), 2f);
                }
            }

            float gravity = _kind == "factory" || _kind == "tunnels" || _kind == "core" ? 380f : 0f;

            for (int i = 0; i < _front.Length; i++)
            {
                ref Bit b = ref _front[i];

                if (!b.Alive)
                    continue;

                b.Life -= dt;
                b.Phase += dt;

                if (b.Life <= 0 || b.Position.Y > _h + 20 || b.Position.Y < -40)
                {
                    b.Alive = false;
                    continue;
                }

                b.Velocity.Y += gravity * dt;

                // embers and fireflies wander sideways
                if (_kind == "furnace" || _kind == "haven")
                    b.Velocity.X += (float)Math.Sin(b.Phase * 3f + i) * 30f * dt;

                b.Position += b.Velocity * dt + cameraDelta * 0.6f;
            }
        }

        private void SpawnFront()
        {
            switch (_kind)
            {
                case "furnace":
                    SpawnFront(new Vector2(Rand(0, _w), _h + 10), new Vector2(Rand(-20, 20), Rand(-90, -40)), Rand(3f, 6f), Rand(1f, 3f));
                    break;

                case "lab":
                    SpawnFront(new Vector2(Rand(0, _w), _h + 10), new Vector2(0, Rand(-50, -20)), Rand(5f, 9f), Rand(2f, 3f));
                    break;

                case "tunnels":
                    SpawnFront(new Vector2(Rand(0, _w), -10), new Vector2(0, Rand(40, 80)), 3f, 2f);
                    break;

                case "core":
                    SpawnFront(new Vector2(Rand(0, _w), -10), new Vector2(Rand(-10, 10), Rand(60, 140)), 3f, Rand(1f, 2f));
                    break;

                case "haven":
                    SpawnFront(new Vector2(Rand(0, _w), Rand(_h * 0.2f, _h * 0.9f)), new Vector2(Rand(-12, 12), Rand(-10, 10)), Rand(4f, 8f), Rand(2f, 4f));
                    break;

                case "bay":
                    SpawnFront(new Vector2(Rand(0, _w), Rand(0, _h)), new Vector2(Rand(-8, 8), Rand(-6, 6)), Rand(4f, 7f), 1.5f);
                    break;
            }
        }

        private void SpawnFront(Vector2 position, Vector2 velocity, float life, float size)
        {
            for (int i = 0; i < _front.Length; i++)
            {
                if (_front[i].Alive)
                    continue;

                _front[i] = new Bit
                {
                    Position = position,
                    Velocity = velocity,
                    Life = life,
                    MaxLife = life,
                    Size = size,
                    Phase = Rand(0, 6.28f),
                    Alive = true
                };

                return;
            }
        }

        private void SpawnBack(ref Bit b, bool anywhere)
        {
            b.Position = new Vector2(Rand(0, _w), Rand(0, _h));
            b.Phase = Rand(0, 6.28f);
            b.Alive = true;

            switch (_kind)
            {
                case "tunnels":
                    b.Velocity = new Vector2(Rand(-14, 14), 0);
                    b.Size = Rand(180, 360);     // fog banks
                    break;

                case "bay":
                    b.Velocity = new Vector2(-2, 0);
                    b.Size = Rand(1, 2.5f);       // stars
                    break;

                case "factory":
                case "haven":
                    b.Velocity = new Vector2(0, Rand(-10, -4));
                    b.Size = Rand(60, 140);       // steam / warm haze
                    break;

                default:
                    b.Velocity = new Vector2(Rand(-6, 6), Rand(-6, 6));
                    b.Size = Rand(80, 200);
                    break;
            }
        }

        // =====================================================
        // DRAW
        // =====================================================

        // behind the level, additive blending
        public void DrawBack(SpriteBatch spriteBatch, Color tint)
        {
            Texture2D glow = Theme.Glow;
            Texture2D px = TextureManager.Pixel;
            Rectangle screen = new Rectangle(0, 0, _w, _h);

            switch (_kind)
            {
                case "factory":
                case "haven":
                    {
                        // slanted light shafts from high windows, swaying slowly
                        Color shaft = _kind == "haven" ? new Color(255, 190, 120) : new Color(150, 170, 210);

                        for (int i = 0; i < 4; i++)
                        {
                            float x = (i * 0.27f + 0.08f) * _w + (float)Math.Sin(_time * 0.2f + i) * 30f;
                            float alpha = 0.05f + 0.025f * (float)Math.Sin(_time * 0.7f + i * 2f);

                            spriteBatch.Draw(px, new Vector2(x, -40), null, shaft * alpha, 0.38f, Vector2.Zero, new Vector2(70 + i * 18, _h * 1.4f), SpriteEffects.None, 0f);
                        }

                        foreach (Bit b in _back)
                        {
                            float a = 0.05f * (0.5f + 0.5f * (float)Math.Sin(b.Phase * 0.5f));
                            spriteBatch.Draw(glow, Centered(b.Position, b.Size, b.Size * 0.6f), (_kind == "haven" ? new Color(255, 170, 90) : new Color(180, 190, 210)) * a);
                        }
                    }
                    break;

                case "tunnels":
                    foreach (Bit b in _back)
                        spriteBatch.Draw(glow, Centered(b.Position, b.Size, b.Size * 0.35f), new Color(60, 160, 90) * 0.07f);
                    break;

                case "lab":
                    {
                        // a slow scanning line and faint grid glow
                        float y = (_time * 40f) % (_h + 200) - 100;
                        spriteBatch.Draw(glow, new Rectangle(-100, (int)y - 40, _w + 200, 80), new Color(80, 200, 230) * 0.06f);
                        spriteBatch.Draw(px, new Rectangle(0, (int)y, _w, 1), new Color(80, 200, 230) * 0.15f);

                        foreach (Bit b in _back)
                            spriteBatch.Draw(glow, Centered(b.Position, b.Size, b.Size), new Color(80, 160, 220) * 0.035f);
                    }
                    break;

                case "furnace":
                    {
                        // heat rising from below, pulsing
                        float pulse = 0.18f + 0.06f * (float)Math.Sin(_time * 1.3f);
                        spriteBatch.Draw(glow, new Rectangle(-_w / 2, _h - _h / 3, _w * 2, _h), new Color(255, 90, 30) * pulse);

                        foreach (Bit b in _back)
                            spriteBatch.Draw(glow, Centered(b.Position, b.Size, b.Size * 0.5f), new Color(255, 110, 40) * 0.04f);
                    }
                    break;

                case "bay":
                    foreach (Bit b in _back)
                    {
                        float twinkle = 0.5f + 0.5f * (float)Math.Sin(b.Phase * 2.3f);
                        spriteBatch.Draw(px, new Rectangle((int)b.Position.X, (int)b.Position.Y, (int)b.Size, (int)b.Size), Color.White * (0.25f + 0.5f * twinkle));
                    }

                    // a shuttle light crossing far away every so often
                    {
                        float cycle = _time % 14f;

                        if (cycle < 4f)
                        {
                            float x = cycle / 4f * (_w + 200) - 100;
                            spriteBatch.Draw(glow, Centered(new Vector2(x, _h * 0.18f), 40, 12), new Color(120, 200, 255) * 0.5f);
                        }
                    }
                    break;

                case "core":
                    {
                        // rings pulsing out from the middle of the screen
                        Vector2 centre = new Vector2(_w / 2f, _h / 2f);

                        for (int i = 0; i < 3; i++)
                        {
                            float t = (_time * 0.25f + i / 3f) % 1f;
                            float size = 200 + t * _w * 1.2f;
                            spriteBatch.Draw(Theme.Ring, Centered(centre, size, size), tint * (0.12f * (1f - t)));
                        }
                    }
                    break;
            }
        }

        // over the level, alpha blending
        public void DrawFront(SpriteBatch spriteBatch)
        {
            Texture2D px = TextureManager.Pixel;
            Texture2D glow = Theme.Glow;

            foreach (Bit b in _front)
            {
                if (!b.Alive)
                    continue;

                float fade = MathHelper.Clamp(b.Life / b.MaxLife * 2f, 0f, 1f);

                switch (_kind)
                {
                    case "factory":
                        // spark streaks
                        Ui.Line(spriteBatch, b.Position, b.Position - b.Velocity * 0.03f, new Color(255, 200, 120) * fade, 1.5f);
                        break;

                    case "furnace":
                        spriteBatch.Draw(glow, Centered(b.Position, b.Size * 5, b.Size * 5), new Color(255, 120, 40) * (0.35f * fade));
                        spriteBatch.Draw(px, new Rectangle((int)b.Position.X, (int)b.Position.Y, (int)b.Size, (int)b.Size), new Color(255, 210, 120) * fade);
                        break;

                    case "lab":
                        {
                            float flicker = (int)(b.Phase * 6) % 3 == 0 ? 0.3f : 0.8f;
                            spriteBatch.Draw(px, new Rectangle((int)b.Position.X, (int)b.Position.Y, (int)b.Size, (int)b.Size), new Color(90, 210, 255) * (0.5f * fade * flicker));
                        }
                        break;

                    case "tunnels":
                        Ui.Line(spriteBatch, b.Position, b.Position + new Vector2(0, 6), new Color(150, 220, 255) * (0.45f * fade), 1f);
                        break;

                    case "core":
                        Ui.Line(spriteBatch, b.Position, b.Position - b.Velocity * 0.08f, new Color(255, 60, 90) * (0.4f * fade), 1f);
                        break;

                    case "haven":
                        {
                            float blink = 0.5f + 0.5f * (float)Math.Sin(b.Phase * 2f);
                            spriteBatch.Draw(glow, Centered(b.Position, 16, 16), new Color(255, 200, 110) * (0.45f * blink * fade));
                            spriteBatch.Draw(px, new Rectangle((int)b.Position.X, (int)b.Position.Y, 2, 2), new Color(255, 230, 170) * (blink * fade));
                        }
                        break;

                    case "bay":
                        spriteBatch.Draw(px, new Rectangle((int)b.Position.X, (int)b.Position.Y, 1, 1), new Color(180, 210, 255) * (0.4f * fade));
                        break;
                }
            }
        }

        private static Rectangle Centered(Vector2 centre, float width, float height) =>
            new Rectangle((int)(centre.X - width / 2f), (int)(centre.Y - height / 2f), (int)width, (int)height);
    }
}
