using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;
using TheLostRobotStory.Systems;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Scenes
{
    // Visual extras on top of the gameplay: area atmosphere, broken machine
    // debris, impact rings, extra lights and the full-screen effects
    // (glitch + colour split when hurt, film grain, scanlines).
    public partial class GameplayScene
    {
        private readonly AtmosphereFx _atmosphere = new();
        private Vector2 _lastCameraFx;

        // > 0 while the screen glitches (hurt, scan, surge)
        private float _glitch;
        private float _fxTime;

        private RenderTarget2D _sceneTarget;

        // write only one colour channel: drawing the scene three times with
        // these and small offsets splits red and blue apart without a shader
        private static readonly BlendState RedOnly = ChannelBlend(ColorWriteChannels.Red);
        private static readonly BlendState BlueOnly = ChannelBlend(ColorWriteChannels.Blue);

        private struct Debris
        {
            public Texture2D Texture;
            public Rectangle Source;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Rotation;
            public float Spin;
            public float Life;
            public Color Color;
            public Vector2 Size;
        }

        private readonly List<Debris> _debris = new();
        private readonly List<(Vector2 Centre, Color Color, float Radius, float Life, float MaxLife)> _rings = new();

        private static BlendState ChannelBlend(ColorWriteChannels channels) => new BlendState
        {
            ColorSourceBlend = Blend.One,
            ColorDestinationBlend = Blend.Zero,
            AlphaSourceBlend = Blend.One,
            AlphaDestinationBlend = Blend.Zero,
            ColorWriteChannels = channels
        };

        private void SetupAtmosphere()
        {
            _atmosphere.Configure(Info.Atmosphere);
            _lastCameraFx = _camera.Position;
            AudioManager.PlayAmbient("amb_" + (string.IsNullOrEmpty(Info.Atmosphere) ? "factory" : Info.Atmosphere));
        }

        private void UpdateFx(float dt)
        {
            _fxTime += dt;

            if (_glitch > 0)
                _glitch -= dt;

            Vector2 delta = _camera.Position - _lastCameraFx;
            _lastCameraFx = _camera.Position;

            if (delta.LengthSquared() > 200 * 200)
                delta = Vector2.Zero;

            _atmosphere.Update(dt, delta, Scenes.ScreenWidth, Scenes.ScreenHeight);

            // debris falls, spins and fades
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                Debris d = _debris[i];
                d.Life -= dt;

                if (d.Life <= 0)
                {
                    _debris.RemoveAt(i);
                    continue;
                }

                d.Velocity.Y += 1200f * dt;
                d.Position += d.Velocity * dt;
                d.Rotation += d.Spin * dt;

                // bounce once off the floor
                if (d.Velocity.Y > 0 && Level.IsSolidAt(d.Position + new Vector2(0, d.Size.Y / 2f)))
                {
                    d.Velocity.Y *= -0.35f;
                    d.Velocity.X *= 0.6f;
                    d.Spin *= 0.5f;
                }

                _debris[i] = d;
            }

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Life -= dt;

                if (r.Life <= 0)
                    _rings.RemoveAt(i);
                else
                    _rings[i] = r;
            }
        }

        // =====================================================
        // DEBRIS: a destroyed machine breaks into four pieces of its own sprite
        // =====================================================

        private void SpawnDebris(Enemy enemy)
        {
            SpriteShape shape = enemy.GetShape();
            Vector2 centre = enemy.Center;

            for (int qx = 0; qx < 2; qx++)
            {
                for (int qy = 0; qy < 2; qy++)
                {
                    Debris d = new Debris
                    {
                        Velocity = new Vector2((qx == 0 ? -1 : 1) * (60f + (float)Random.Shared.NextDouble() * 120f), -220f - (float)Random.Shared.NextDouble() * 200f),
                        Spin = (float)(Random.Shared.NextDouble() * 2 - 1) * 12f,
                        Life = 0.9f + (float)Random.Shared.NextDouble() * 0.5f,
                        Color = Color.White
                    };

                    if (shape.HasPixels)
                    {
                        int hw = shape.Source.Width / 2, hh = shape.Source.Height / 2;
                        d.Texture = shape.Texture;
                        d.Source = new Rectangle(shape.Source.X + qx * hw, shape.Source.Y + qy * hh, hw, hh);
                        d.Size = new Vector2(shape.Destination.Width / 2f, shape.Destination.Height / 2f);
                    }
                    else
                    {
                        d.Texture = TextureManager.Pixel;
                        d.Source = new Rectangle(0, 0, 1, 1);
                        d.Size = new Vector2(enemy.size.X / 2f, enemy.size.Y / 2f);
                        d.Color = new Color(120, 60, 60);
                    }

                    d.Position = centre + new Vector2((qx - 0.5f) * d.Size.X, (qy - 0.5f) * d.Size.Y);
                    _debris.Add(d);
                }
            }
        }

        private void DrawDebris(SpriteBatch spriteBatch)
        {
            foreach (Debris d in _debris)
            {
                float fade = Math.Min(1f, d.Life * 2f);
                Vector2 scale = new Vector2(d.Size.X / Math.Max(1, d.Source.Width), d.Size.Y / Math.Max(1, d.Source.Height));

                spriteBatch.Draw(
                    d.Texture,
                    d.Position,
                    d.Source,
                    Color.Lerp(d.Color, new Color(255, 140, 90), 0.25f) * fade,
                    d.Rotation,
                    new Vector2(d.Source.Width / 2f, d.Source.Height / 2f),
                    scale,
                    SpriteEffects.None,
                    0f);
            }
        }

        // =====================================================
        // RINGS: expanding circles for impacts, scans and pickups
        // =====================================================

        private void AddRing(Vector2 centre, Color color, float radius, float duration)
        {
            _rings.Add((centre, color, radius, duration, duration));
        }

        // drawn in the additive light pass
        private void DrawRings(SpriteBatch spriteBatch)
        {
            foreach (var (centre, color, radius, life, maxLife) in _rings)
            {
                float t = 1f - life / maxLife;
                float size = radius * 2f * (0.2f + 0.8f * (float)Math.Sqrt(t));

                spriteBatch.Draw(Theme.Ring, new Rectangle((int)(centre.X - size / 2f), (int)(centre.Y - size / 2f), (int)size, (int)size), color * (0.9f * (1f - t)));
            }
        }

        // =====================================================
        // ATMOSPHERE LAYERS
        // =====================================================

        private void DrawAtmosphereBack(SpriteBatch spriteBatch)
        {
            spriteBatch.Begin(blendState: BlendState.Additive, samplerState: SamplerState.LinearClamp, transformMatrix: Display.Transform);
            _atmosphere.DrawBack(spriteBatch, Info.HazardTint);
            spriteBatch.End();
        }

        private void DrawAtmosphereFront(SpriteBatch spriteBatch)
        {
            _atmosphere.DrawFront(spriteBatch);
        }

        // extra light sources from the new content (called from DrawLights)
        private void DrawHavenLights(SpriteBatch spriteBatch)
        {
            float t = _fxTime;

            // ceiling lamps flicker now and then
            for (int i = 0; i < Level.Lamps.Count; i++)
            {
                Vector2 lamp = Level.Lamps[i];
                bool flicker = Math.Sin(t * 17f + i * 3.1f) > 0.97;
                Color warm = Info.Atmosphere == "lab" || Info.Atmosphere == "bay" ? new Color(170, 210, 255) : new Color(255, 200, 140);

                Light(spriteBatch, lamp + new Vector2(0, 26), 110, 90, warm * (flicker ? 0.05f : 0.2f));
                Light(spriteBatch, lamp, 26, 26, warm * (flicker ? 0.1f : 0.45f));
            }

            foreach (Npc npc in Level._npcs)
            {
                if (npc.Visible)
                    Light(spriteBatch, npc.Bounds.Center.ToVector2(), 70, 70, LevelInfo.ParseColor(npc.Def.Color, Theme.Warning) * 0.16f);
            }

            foreach (Panel panel in Level._panels)
                Light(spriteBatch, new Vector2(panel.Bounds.Center.X, panel.Bounds.Y + 12), 60, 50, panel.Glow * 0.25f);

            foreach (ItemPickup item in Level._items)
            {
                if (!item.Collected)
                    Light(spriteBatch, item.Bounds.Center.ToVector2(), 80, 80, Theme.Warning * 0.3f);
            }

            foreach (Keycard card in Level._keycards)
            {
                if (!card.Collected)
                    Light(spriteBatch, card.Bounds.Center.ToVector2(), 70, 70, Keycard.ColorOf(card.ColorName) * 0.3f);
            }

            foreach (ScrapBit bit in Level._scrap)
                Light(spriteBatch, bit.Position, 18, 18, Theme.Warning * 0.35f);

            foreach (Vector2 anchor in Level._anchors)
                Light(spriteBatch, anchor, 40, 40, Theme.Info * 0.18f);

            foreach (DynamicBlock block in Level._blocks)
            {
                if (!block.Open && block.Kind != BlockKind.Breakable)
                {
                    Color c = block.Kind == BlockKind.KeyDoor ? Keycard.ColorOf(block.ColorName) : block.Kind == BlockKind.PlateGate ? Theme.Positive : Theme.Accent;
                    Rectangle b = block.Bounds;
                    Light(spriteBatch, b.Center.ToVector2(), b.Width + 40, b.Height + 20, c * 0.12f);
                }
            }

            // the rope glows
            if (Player.TetherAnchor.HasValue)
                Light(spriteBatch, Vector2.Lerp(Player.Center, Player.TetherAnchor.Value, 0.5f), 60, 60, Theme.Info * 0.2f);
        }

        // =====================================================
        // FULL-SCREEN EFFECTS
        // =====================================================

        private bool ScreenEffectsOn => Scenes.Game.Settings.ScreenEffects;

        // returns true when the world is being drawn to the off-screen target
        private bool BeginSceneTarget()
        {
            if (!ScreenEffectsOn)
                return false;

            GraphicsDevice device = Scenes.GraphicsDevice;
            int w = device.PresentationParameters.BackBufferWidth;
            int h = device.PresentationParameters.BackBufferHeight;

            if (_sceneTarget == null || _sceneTarget.Width != w || _sceneTarget.Height != h)
            {
                _sceneTarget?.Dispose();
                _sceneTarget = new RenderTarget2D(device, w, h);
            }

            device.SetRenderTarget(_sceneTarget);
            device.Clear(Theme.Background);
            return true;
        }

        private void EndSceneTarget(SpriteBatch spriteBatch, bool active)
        {
            if (!active)
                return;

            GraphicsDevice device = Scenes.GraphicsDevice;
            device.SetRenderTarget(null);

            // the target is in real screen pixels, so these blits are too
            Rectangle screen = new Rectangle(0, 0, Display.Width, Display.Height);
            float glitch = MathHelper.Clamp(_glitch * 4f, 0f, 1f);
            int split = (int)Math.Round(glitch * 6f * Display.Scale);

            // the scene itself
            spriteBatch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.PointClamp);
            spriteBatch.Draw(_sceneTarget, screen, Color.White);
            spriteBatch.End();

            if (split > 0)
            {
                // colour split: red to one side, blue to the other
                spriteBatch.Begin(blendState: RedOnly, samplerState: SamplerState.PointClamp);
                spriteBatch.Draw(_sceneTarget, new Rectangle(screen.X + split, screen.Y, screen.Width, screen.Height), Color.White);
                spriteBatch.End();

                spriteBatch.Begin(blendState: BlueOnly, samplerState: SamplerState.PointClamp);
                spriteBatch.Draw(_sceneTarget, new Rectangle(screen.X - split, screen.Y, screen.Width, screen.Height), Color.White);
                spriteBatch.End();

                // a few torn horizontal slices
                spriteBatch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.PointClamp);

                Random random = new Random((int)(_fxTime * 30));

                for (int i = 0; i < 4; i++)
                {
                    int y = random.Next(screen.Height);
                    int sliceH = (int)((4 + random.Next(18)) * Display.Scale);
                    int offset = (int)(random.Next(-24, 25) * Display.Scale);

                    spriteBatch.Draw(_sceneTarget, new Rectangle(offset, y, screen.Width, sliceH), new Rectangle(0, y, screen.Width, sliceH), Color.White);
                }

                spriteBatch.End();
            }

            // grain and scanlines: subtle, they give the image some texture
            spriteBatch.Begin(samplerState: SamplerState.PointWrap, transformMatrix: Display.Transform);
            screen = Scenes.Screen;

            Random grain = new Random((int)(_fxTime * 24));
            Rectangle grainSource = new Rectangle(grain.Next(256), grain.Next(256), screen.Width / 2, screen.Height / 2);
            spriteBatch.Draw(Theme.Noise, screen, grainSource, Color.White * 0.05f);
            spriteBatch.Draw(Theme.Scanlines, screen, new Rectangle(0, 0, 1, screen.Height / 2), Color.White * 0.09f);

            spriteBatch.End();
        }

        private void DisposeFx()
        {
            _sceneTarget?.Dispose();
            _sceneTarget = null;
            AudioManager.StopAmbient();
        }
    }
}
