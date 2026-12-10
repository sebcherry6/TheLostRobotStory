using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory.Core
{
    public enum ParticleKind
    {
        Chunk,   // a bit of metal: tumbles and drops
        Spark,   // hot streak stretched along its velocity, cools from white to its colour
        Ember,   // glowing speck that drifts up and flickers out
        Smoke,   // soft puff that grows and rises
        Flash,   // one big soft glow for the first instant of an explosion
        Dust,    // floor dust
        Bubble   // acid / molten metal bubble: a ring that pops
    }

    public class Particle
    {
        public ParticleKind Kind = ParticleKind.Chunk;

        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public float MaxLife;
        public Color Color;
        public float Size;
        public float Gravity;
        public float Drag = 0.96f;     // velocity kept per 1/60 s
        public float Grow;             // size added per second

        private float _rotation;
        private readonly float _rotationSpeed;
        private readonly float _seed;

        public Particle(Vector2 position, Vector2 velocity, Color color, float sizeMultiplier = 1f)
        {
            Position = position;
            Velocity = velocity;
            Color = color;

            MaxLife = 0.5f + (float)Random.Shared.NextDouble() * 0.8f;
            Life = MaxLife;
            Size = (3f + (float)Random.Shared.NextDouble() * 5f) * sizeMultiplier;
            Gravity = 80f + (float)Random.Shared.NextDouble() * 120f;

            _rotation = (float)Random.Shared.NextDouble() * MathHelper.TwoPi;
            _rotationSpeed = ((float)Random.Shared.NextDouble() - 0.5f) * 12f;
            _seed = (float)Random.Shared.NextDouble() * 100f;
        }

        public bool IsDead => Life <= 0;

        // 1 when born, 0 when gone
        private float Fade => MathHelper.Clamp(Life / MaxLife, 0f, 1f);

        public void Update(GameTime gameTime)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

            Life -= dt;
            Velocity.Y += Gravity * dt;
            Velocity *= (float)Math.Pow(Drag, dt * 60f);
            Position += Velocity * dt;
            Size = Math.Max(0f, Size + Grow * dt);
            _rotation += _rotationSpeed * dt;
        }

        // glowing kinds are drawn with alpha 0: with SpriteBatch's premultiplied blending that
        // adds the colour on top, so sparks and embers glow without needing their own batch
        private static Color Additive(Color c, float strength) =>
            new Color((byte)(c.R * strength), (byte)(c.G * strength), (byte)(c.B * strength), (byte)0);

        public void Draw(SpriteBatch spriteBatch, Texture2D pixel)
        {
            float fade = Fade;
            Texture2D glow = Theme.Glow ?? pixel;
            Vector2 glowOrigin = new Vector2(glow.Width / 2f, glow.Height / 2f);

            switch (Kind)
            {
                case ParticleKind.Spark:
                {
                    // white-hot at first, then its own colour, then a dull red as it dies
                    Color hot = fade > 0.7f
                        ? Color.Lerp(Color, Color.White, (fade - 0.7f) / 0.3f)
                        : Color.Lerp(new Color(120, 30, 10), Color, fade / 0.7f);

                    float speed = Velocity.Length();
                    float angle = (float)Math.Atan2(Velocity.Y, Velocity.X);
                    float length = Math.Max(2f, speed * 0.028f);

                    spriteBatch.Draw(pixel, Position, null, Additive(hot, fade), angle, new Vector2(1f, 0.5f),
                        new Vector2(length, Math.Max(1f, Size * 0.45f)), SpriteEffects.None, 0f);
                    spriteBatch.Draw(glow, Position, null, Additive(hot, 0.35f * fade), 0f, glowOrigin,
                        Size * 3.2f / glow.Width, SpriteEffects.None, 0f);
                    break;
                }

                case ParticleKind.Ember:
                {
                    float flicker = 0.65f + 0.35f * (float)Math.Sin(_seed + Life * 22f);
                    spriteBatch.Draw(glow, Position, null, Additive(Color, fade * flicker * 0.8f), 0f, glowOrigin,
                        Size * 3f / glow.Width, SpriteEffects.None, 0f);
                    spriteBatch.Draw(pixel, Position, null, Additive(Color.Lerp(Color, Color.White, 0.5f), fade * flicker), 0f,
                        new Vector2(0.5f, 0.5f), Math.Max(1f, Size * 0.4f), SpriteEffects.None, 0f);
                    break;
                }

                case ParticleKind.Flash:
                    spriteBatch.Draw(glow, Position, null, Additive(Color, fade * fade), 0f, glowOrigin,
                        Size * (1.4f - fade * 0.4f) / glow.Width, SpriteEffects.None, 0f);
                    break;

                case ParticleKind.Smoke:
                case ParticleKind.Dust:
                {
                    // soft puff: fades in quickly, out slowly
                    float alpha = Math.Min(1f, (1f - fade) * 6f) * fade * (Kind == ParticleKind.Smoke ? 0.55f : 0.4f);
                    spriteBatch.Draw(glow, Position, null, Color * alpha, _rotation, glowOrigin,
                        Size * 2f / glow.Width, SpriteEffects.None, 0f);
                    break;
                }

                case ParticleKind.Bubble:
                {
                    Texture2D ring = Theme.Ring ?? pixel;
                    float pop = fade < 0.15f ? 1f + (0.15f - fade) * 8f : 1f;
                    spriteBatch.Draw(ring, Position, null, Additive(Color, fade), 0f, new Vector2(ring.Width / 2f, ring.Height / 2f),
                        Size * 1.6f * pop / ring.Width, SpriteEffects.None, 0f);
                    break;
                }

                default:
                {
                    // chunk: a tumbling sliver of metal that catches the light now and then
                    float glint = 0.75f + 0.25f * (float)Math.Sin(_rotation * 2f);
                    Color c = Color.Lerp(Color, Color.Black, 0.35f) * glint;
                    spriteBatch.Draw(pixel, Position, null, c * Math.Min(1f, fade * 2f), _rotation, new Vector2(0.5f, 0.5f),
                        new Vector2(Size, Size * 0.55f), SpriteEffects.None, 0f);
                    break;
                }
            }
        }
    }
}
