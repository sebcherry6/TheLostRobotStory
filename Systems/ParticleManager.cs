using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory.Core
{
    // All the little bits that fly about: explosions, sparks, embers, smoke, dust, bubbles.
    // Glowing particles draw additively inside the normal sprite batch (see Particle.Draw).
    public class ParticleManager
    {
        private readonly List<Particle> _particles = new();

        // keeps a big fight from piling up thousands of particles
        private const int Limit = 1600;

        private static float Rnd => (float)Random.Shared.NextDouble();

        private static Vector2 Dir(float angle) => new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));

        private void Add(Particle p)
        {
            if (_particles.Count < Limit)
                _particles.Add(p);
        }

        private Particle Make(ParticleKind kind, Vector2 position, Vector2 velocity, Color color, float size, float life, float gravity, float drag = 0.96f, float grow = 0f)
        {
            var p = new Particle(position, velocity, color)
            {
                Kind = kind, Size = size, MaxLife = life, Life = life, Gravity = gravity, Drag = drag, Grow = grow
            };
            Add(p);
            return p;
        }

        // ==========================================
        // EXPLOSION: flash, hot sparks, tumbling scrap, embers and a smoke cloud
        // ==========================================

        public void SpawnExplosion(Vector2 position, Color color)
        {
            Make(ParticleKind.Flash, position, Vector2.Zero, Color.Lerp(color, Color.White, 0.5f), 90f, 0.16f, 0f);
            Make(ParticleKind.Flash, position, Vector2.Zero, color, 150f, 0.32f, 0f);

            for (int i = 0; i < 18; i++)
            {
                Vector2 v = Dir(Rnd * MathHelper.TwoPi) * (160f + Rnd * 260f) + new Vector2(0, -60f);
                Make(ParticleKind.Spark, position, v, color, 2f + Rnd * 2f, 0.35f + Rnd * 0.4f, 600f, 0.95f);
            }

            for (int i = 0; i < 7; i++)
            {
                Vector2 v = Dir(-MathHelper.PiOver2 + (Rnd - 0.5f) * 2.4f) * (90f + Rnd * 170f);
                Make(ParticleKind.Chunk, position, v, new Color(110, 112, 120), 3f + Rnd * 3f, 0.8f + Rnd * 0.6f, 700f, 0.985f);
            }

            for (int i = 0; i < 8; i++)
            {
                Vector2 v = new Vector2((Rnd - 0.5f) * 80f, -30f - Rnd * 60f);
                Make(ParticleKind.Ember, position + new Vector2((Rnd - 0.5f) * 16f, (Rnd - 0.5f) * 16f), v,
                    Color.Lerp(color, new Color(255, 160, 60), 0.5f), 2f + Rnd * 2f, 0.9f + Rnd * 0.9f, -25f, 0.95f);
            }

            for (int i = 0; i < 6; i++)
            {
                Vector2 v = new Vector2((Rnd - 0.5f) * 60f, -20f - Rnd * 40f);
                Make(ParticleKind.Smoke, position + new Vector2((Rnd - 0.5f) * 14f, (Rnd - 0.5f) * 10f), v,
                    new Color(40, 40, 46), 10f + Rnd * 8f, 1.0f + Rnd * 0.8f, -15f, 0.93f, 22f);
            }
        }

        // ==========================================
        // ACID / MOLTEN METAL: a bubble that rises a little and pops, sometimes with a spit of embers
        // ==========================================

        public void SpawnBubble(Vector2 position, Color color)
        {
            float xOffset = (Rnd - 0.5f) * 30f;
            Vector2 at = position + new Vector2(xOffset, 0);

            Make(ParticleKind.Bubble, at, new Vector2(xOffset * 0.05f, -12f - Rnd * 18f), color, 4f + Rnd * 4f, 0.7f + Rnd * 0.5f, 0f, 0.9f, 3f);

            if (Rnd < 0.35f)
            {
                for (int i = 0; i < 3; i++)
                    Make(ParticleKind.Ember, at, new Vector2((Rnd - 0.5f) * 50f, -70f - Rnd * 60f), color, 1.5f + Rnd, 0.5f + Rnd * 0.4f, 260f, 0.97f);
            }

            if (Rnd < 0.25f)
                Make(ParticleKind.Smoke, at, new Vector2(0, -25f), Color.Lerp(color, Color.Black, 0.6f), 8f, 1.2f, -10f, 0.95f, 14f);
        }

        // ==========================================
        // DUST (jumps, landings, footsteps)
        // ==========================================

        public void SpawnDust(Vector2 feet, int count, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                float side = Rnd * 2 - 1;
                Vector2 v = new Vector2(side * 80f, -8f - Rnd * 30f);
                Make(ParticleKind.Dust, feet + new Vector2(side * 6f, -2f), v, color, 4f + Rnd * 3f, 0.4f + Rnd * 0.3f, -15f, 0.9f, 14f);
            }
        }

        // ==========================================
        // SPARKS (hits, pickups, destroyed machines)
        // ==========================================

        public void SpawnSparks(Vector2 position, Color color, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 v = (Dir(Rnd * MathHelper.TwoPi) + new Vector2(0, -0.4f)) * (150f + Rnd * 220f);
                Make(ParticleKind.Spark, position, v, color, 1.5f + Rnd * 1.5f, 0.22f + Rnd * 0.3f, 650f, 0.94f);
            }

            Make(ParticleKind.Flash, position, Vector2.Zero, color, 40f + count * 2f, 0.12f, 0f);
        }

        // ==========================================
        // UPDATE / DRAW
        // ==========================================

        public int Count => _particles.Count;

        public void Update(GameTime gameTime)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                _particles[i].Update(gameTime);

                if (_particles[i].IsDead)
                    _particles.RemoveAt(i);
            }
        }

        public void Draw(SpriteBatch spriteBatch, Texture2D pixel)
        {
            // smoke and dust first so the glowing bits sit on top of them
            foreach (Particle particle in _particles)
                if (particle.Kind is ParticleKind.Smoke or ParticleKind.Dust or ParticleKind.Chunk)
                    particle.Draw(spriteBatch, pixel);

            foreach (Particle particle in _particles)
                if (particle.Kind is not (ParticleKind.Smoke or ParticleKind.Dust or ParticleKind.Chunk))
                    particle.Draw(spriteBatch, pixel);
        }
    }
}
