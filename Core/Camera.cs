using System;
using Microsoft.Xna.Framework;

namespace TheLostRobotStory.Core
{
    // The gameplay camera. Follows a target with a critically damped spring (snappy sideways,
    // a bit softer up and down), zooms smoothly towards whatever zoom the scene asks for,
    // and takes "punches" (quick zoom kicks) and "kicks" (quick nudges) that settle back by
    // themselves. Shake is still handled by GameplayScene on top of this.
    public class Camera
    {
        private readonly Vector2 _screenSize;
        private Rectangle? _worldBounds;

        // what the camera looks at (world), and how fast it's moving there
        public Vector2 Center { get; private set; }
        private Vector2 _velocity;

        public float Zoom { get; private set; } = 1f;
        public float TargetZoom { get; set; } = 1f;
        private float _punch;

        private Vector2 _kick, _kickVelocity;

        // seconds the spring takes to roughly catch up
        public float SmoothX = 0.11f;
        public float SmoothY = 0.18f;

        public Camera(int screenWidth, int screenHeight)
        {
            _screenSize = new Vector2(screenWidth, screenHeight);
        }

        // kept for the older code: minus the top-left corner of the view, in world units
        public Vector2 Position => -(Center - HalfView);

        public Vector2 HalfView => _screenSize / (2f * Zoom);

        public Rectangle ViewRect
        {
            get
            {
                Vector2 half = HalfView;
                return new Rectangle((int)(Center.X - half.X), (int)(Center.Y - half.Y), (int)(half.X * 2), (int)(half.Y * 2));
            }
        }

        public void Follow(Vector2 targetPosition, GameTime gameTime)
        {
            float dt = Math.Min((float)gameTime.ElapsedGameTime.TotalSeconds, 0.05f);

            Vector2 c = Center;
            c.X = SmoothDamp(c.X, targetPosition.X, ref _velocity.X, SmoothX, dt);
            c.Y = SmoothDamp(c.Y, targetPosition.Y, ref _velocity.Y, SmoothY, dt);
            Center = c;

            _extraBottom = MathHelper.Lerp(_extraBottom, 0f, 1f - (float)Math.Exp(-3f * dt));

            // zoom: ease towards the target, punches fade out quickly
            _punch = MathHelper.Lerp(_punch, 0f, 1f - (float)Math.Exp(-9f * dt));
            float wanted = MathHelper.Clamp(TargetZoom, 0.7f, 1.4f) * (1f + _punch);
            Zoom = MathHelper.Lerp(Zoom, wanted, 1f - (float)Math.Exp(-4f * dt));

            // kick: a stiff spring back to zero
            Vector2 force = -_kick * 320f - _kickVelocity * 26f;
            _kickVelocity += force * dt;
            _kick += _kickVelocity * dt;

            ClampToWorld();
        }

        // Unity-style SmoothDamp: critically damped, frame-rate independent
        private static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float dt)
        {
            smoothTime = Math.Max(0.0001f, smoothTime);
            float omega = 2f / smoothTime;
            float x = omega * dt;
            float exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
            float change = current - target;
            float temp = (velocity + omega * change) * dt;
            velocity = (velocity - omega * temp) * exp;
            return target + (change + temp) * exp;
        }

        public void SetWorldBounds(Rectangle bounds) => _worldBounds = bounds;

        // how far the camera may go below the bottom of the level. Used in conversations so the
        // people talking sit above the dialogue box instead of behind it; eases back to 0 after.
        private float _extraBottom;

        private void ClampToWorld()
        {
            if (_worldBounds == null)
                return;

            Rectangle world = _worldBounds.Value;
            Vector2 half = HalfView;
            Vector2 c = Center;

            c.X = world.Width <= half.X * 2 ? world.X + world.Width / 2f : MathHelper.Clamp(c.X, world.X + half.X, world.Right - half.X);
            c.Y = world.Height <= half.Y * 2 ? world.Y + world.Height / 2f : MathHelper.Clamp(c.Y, world.Y + half.Y, world.Bottom - half.Y + _extraBottom);

            Center = c;
        }

        // quick zoom kick: positive = in, negative = out
        public void Punch(float amount) => _punch = MathHelper.Clamp(_punch + amount, -0.15f, 0.15f);

        // quick nudge in a direction (world pixels)
        public void Kick(Vector2 offset) => _kickVelocity += offset * 18f;

        // move toward a world point (used by story moments)
        public void Focus(Vector2 targetPosition, float dt, float speed = 3f)
        {
            Center = Vector2.Lerp(Center, targetPosition, MathHelper.Clamp(speed * dt, 0f, 1f));
            _velocity = Vector2.Zero;
            ClampToWorld();
        }

        public void SetZoom(float zoom) => TargetZoom = zoom;

        // used while the world is paused (conversations): glide to a point and a zoom
        public void Frame(Vector2 target, float zoom, float dt, float allowBelow = 0f)
        {
            dt = Math.Min(dt, 0.05f);
            _extraBottom = MathHelper.Lerp(_extraBottom, allowBelow, 1f - (float)Math.Exp(-4f * dt));

            Vector2 c = Center;
            c.X = SmoothDamp(c.X, target.X, ref _velocity.X, 0.35f, dt);
            c.Y = SmoothDamp(c.Y, target.Y, ref _velocity.Y, 0.35f, dt);
            Center = c;

            TargetZoom = zoom;
            Zoom = MathHelper.Lerp(Zoom, MathHelper.Clamp(zoom, 0.7f, 1.4f), 1f - (float)Math.Exp(-3f * dt));

            _kick = Vector2.Lerp(_kick, Vector2.Zero, 1f - (float)Math.Exp(-10f * dt));
            _kickVelocity = Vector2.Zero;

            ClampToWorld();
        }

        // jump straight to a point (level start, respawn)
        public void Reset(Vector2 position)
        {
            Center = position;
            _velocity = Vector2.Zero;
            _kick = _kickVelocity = Vector2.Zero;
            _extraBottom = 0f;
            Zoom = TargetZoom;
            ClampToWorld();
        }

        public Vector2 WorldToScreen(Vector2 world) => (world - Center - _kick) * Zoom + _screenSize / 2f;

        public Vector2 ScreenToWorld(Vector2 screen) => (screen - _screenSize / 2f) / Zoom + Center + _kick;

        public Matrix GetViewMatrix()
        {
            Vector2 t = _screenSize / 2f - (Center + _kick) * Zoom;
            return Matrix.CreateScale(Zoom, Zoom, 1f) * Matrix.CreateTranslation((float)Math.Round(t.X), (float)Math.Round(t.Y), 0f);
        }
    }
}
