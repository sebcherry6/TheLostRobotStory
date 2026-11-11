using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace TheLostRobotStory.Core
{
    public class ParticleManager
    {

        private readonly List<Particle> _particles = new();







        // ==========================================
        // NORMAL EXPLOSION
        // ==========================================

        public void SpawnExplosion(
            Vector2 position,
            Color color)
        {

            // Main particles

            for (int i = 0; i < 25; i++)
            {

                float angle =
                    MathHelper.ToRadians(
                        Random.Shared.Next(360));



                float speed =
                    40f +
                    (float)Random.Shared.NextDouble()
                    * 80f;



                Vector2 velocity =
                    new Vector2(
                        (float)Math.Cos(angle),
                        (float)Math.Sin(angle))
                    *
                    speed;



                _particles.Add(
                    new Particle(
                        position,
                        velocity,
                        color));

            }





            // Small bright center particles

            for (int i = 0; i < 8; i++)
            {

                float angle =
                    MathHelper.ToRadians(
                        Random.Shared.Next(360));



                float speed =
                    60f +
                    (float)Random.Shared.NextDouble()
                    * 60f;



                Vector2 velocity =
                    new Vector2(
                        (float)Math.Cos(angle),
                        (float)Math.Sin(angle))
                    *
                    speed;



                _particles.Add(
                    new Particle(
                        position,
                        velocity,
                        Color.White));

            }

        }







        // ==========================================
        // ACID BUBBLE EFFECT
        // ==========================================

        public void SpawnBubble(
            Vector2 position,
            Color color)
        {

            float xOffset =
                (float)(Random.Shared.NextDouble() - 0.5f)
                *
                30f;



            Vector2 spawnPosition =
                position +
                new Vector2(
                    xOffset,
                    0);



            Vector2 velocity =
                new Vector2(
                    xOffset * 0.05f,
                    -30f -
                    (float)Random.Shared.NextDouble() * 40f);



            Particle bubble =
                new Particle(
                    spawnPosition,
                    velocity,
                    color);



            bubble.Size =
                3f +
                (float)Random.Shared.NextDouble() * 5f;



            bubble.MaxLife =
                1f;



            bubble.Life =
                bubble.MaxLife;



            _particles.Add(
                bubble);

        }








        // ==========================================
        // UPDATE
        // ==========================================

        // little puff of floor dust (jumps, landings, footsteps)
        public void SpawnDust(Vector2 feet, int count, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                float side = (float)(Random.Shared.NextDouble() * 2 - 1);
                Vector2 velocity = new Vector2(side * 70f, -10f - (float)Random.Shared.NextDouble() * 35f);

                Particle dust = new Particle(feet + new Vector2(side * 6f, -2f), velocity, color, 0.45f)
                {
                    Gravity = -20f,
                    MaxLife = 0.35f + (float)Random.Shared.NextDouble() * 0.25f
                };

                dust.Life = dust.MaxLife;
                _particles.Add(dust);
            }
        }

        // fast, small sparks that drop quickly (hits and destroyed machines)
        public void SpawnSparks(Vector2 position, Color color, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (float)(Random.Shared.NextDouble() * MathHelper.TwoPi);
                float speed = 140f + (float)Random.Shared.NextDouble() * 160f;

                Particle spark = new Particle(position, new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle) - 0.4f) * speed, color, 0.35f)
                {
                    Gravity = 520f,
                    MaxLife = 0.25f + (float)Random.Shared.NextDouble() * 0.3f
                };

                spark.Life = spark.MaxLife;
                _particles.Add(spark);
            }
        }

        public int Count => _particles.Count;

        public void Update(
            GameTime gameTime)
        {

            for (int i = _particles.Count - 1;
                 i >= 0;
                 i--)
            {

                _particles[i].Update(
                    gameTime);



                if (_particles[i].IsDead)
                {
                    _particles.RemoveAt(i);
                }

            }

        }







        // ==========================================
        // DRAW
        // ==========================================

        public void Draw(
            SpriteBatch spriteBatch,
            Texture2D pixel)
        {

            foreach (Particle particle in _particles)
            {

                particle.Draw(
                    spriteBatch,
                    pixel);

            }

        }

    }
}