using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Render
{
    public enum GraphicsQuality { Classic, Low, Medium, High }

    // The 2.5D renderer. Gameplay is still 2D: everything that moves lives on the
    // z = 0 plane and is drawn with SpriteBatch like before, the walls are real 3D
    // and every glow in the game becomes a light that casts shadows.
    //
    // Per frame:
    //   BeginFrame   -> G-buffer (3D level mesh), the caller then draws sprites with SpriteEffect
    //   AddLight     -> any number of lights
    //   Resolve      -> lights, composite, bloom, tonemap, into whatever target was active before
    public sealed class Renderer25D
    {
        public static Renderer25D Instance { get; private set; }

        // distance from the camera to the gameplay plane: bigger = flatter perspective
        public const float CameraDistance = 1300f;
        private const float DepthNear = LevelMesh.Back - 40f;
        private const float DepthFar = LevelMesh.Front + 120f;

        public struct LightSource
        {
            public Vector3 Position;
            public Vector3 Color;
            public float Radius;
        }

        public bool Available { get; private set; }
        public string LoadError { get; private set; }
        public GraphicsQuality Quality = GraphicsQuality.Medium;

        public Effect SpriteEffect => _gbuffer;

        // true between BeginSprites and EndSprites (the G-buffer sprite pass)
        public bool DrawingSprites { get; private set; }

        private Matrix _spriteMatrix;
        private SamplerState _spriteSampler;
        private EffectTechnique _spriteTechnique, _spriteNormalTechnique;

        private readonly GraphicsDevice _device;
        private Effect _gbuffer, _deferred;

        private RenderTarget2D _albedo, _normal, _glow, _light, _scene, _sceneWet, _scatter, _bloomA, _bloomB;
        private Texture2D _haze;
        private RenderTargetBinding[] _previous;

        private Level _level;
        private string _atmosphere;
        private Palette _palette;
        private LevelMesh _mesh;
        private Texture2D _mask;
        private int _maskVersion = -1;
        private const int MaskMargin = 12;

        private readonly List<LightSource> _lights = new();

        private Vector2 _cameraCenter, _halfView;
        private float _scale;
        private Matrix _viewProjection;
        private Rectangle _viewWorld;

        private static readonly BlendState AddBlend = new BlendState
        {
            ColorSourceBlend = Blend.One,
            ColorDestinationBlend = Blend.One,
            AlphaSourceBlend = Blend.One,
            AlphaDestinationBlend = Blend.One
        };

        private readonly VertexPositionTexture[] _quad = new VertexPositionTexture[4];

        private Renderer25D(GraphicsDevice device) => _device = device;

        // called once at startup. If the shaders can't load the game keeps the classic look.
        public static void Initialize(GraphicsDevice device, ContentManager content)
        {
            Instance = new Renderer25D(device);

            try
            {
                Instance._gbuffer = content.Load<Effect>("Effects/GBuffer");
                Instance._deferred = content.Load<Effect>("Effects/Deferred");
                Instance._gbuffer.CurrentTechnique = Instance._gbuffer.Techniques["Sprite"];
                Instance.Available = true;
            }
            catch (Exception e)
            {
                Instance.Available = false;
                Instance.LoadError = e.Message;
            }
        }

        // ---------------- level ----------------

        public void SetLevel(Level level, string atmosphere)
        {
            _mesh?.Dispose();
            _mesh = null;
            _level = level;
            _atmosphere = string.IsNullOrEmpty(atmosphere) ? "factory" : atmosphere;
            _palette = Materials.For(_atmosphere);
            _maskVersion = -1;

            if (!Available || level == null)
                return;

            Materials.Prepare(_atmosphere);
            _mesh = LevelMesh.Build(_device, level);
        }

        // true once the area's materials have finished generating
        public bool Ready =>
            Available && Quality != GraphicsQuality.Classic && _mesh != null && Materials.Ready(_atmosphere);

        public float LoadingProgress => _atmosphere == null ? 1f : Materials.Progress(_atmosphere);

        // ---------------- frame ----------------

        public void BeginFrame(Matrix camera2D)
        {
            EnsureTargets();
            UpdateMask();
            _lights.Clear();

            int w = _device.PresentationParameters.BackBufferWidth;
            int h = _device.PresentationParameters.BackBufferHeight;

            // the 2D camera is a scale + translation: recover what it looks at
            _scale = camera2D.M11;
            _cameraCenter = new Vector2((w / 2f - camera2D.M41) / _scale, (h / 2f - camera2D.M42) / _scale);
            _halfView = new Vector2(w / 2f / _scale, h / 2f / _scale);
            _viewProjection = BuildViewProjection(w, h);

            // everything that can be seen, back wall included (it spreads wider than the plane)
            float spread = CameraDistance / (CameraDistance - LevelMesh.Back);
            _viewWorld = new Rectangle(
                (int)(_cameraCenter.X - _halfView.X / spread) - 64, (int)(_cameraCenter.Y - _halfView.Y / spread) - 64,
                (int)(_halfView.X * 2 / spread) + 128, (int)(_halfView.Y * 2 / spread) + 128);

            _previous = _device.GetRenderTargets();
            _device.SetRenderTargets(_albedo, _normal, _glow);
            _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);

            DrawMesh();

            // ready for the caller's sprites
            Set(_gbuffer, "DepthRange", new Vector2(DepthNear, DepthFar));
            Set(_gbuffer, "SpriteBump", 2.6f);
            Set(_gbuffer, "SpriteGlow", 1.4f);
            Set(_gbuffer, "SpriteRough", 0.45f);
            Set(_gbuffer, "SpriteMetal", 0.35f);
            _gbuffer.CurrentTechnique = _gbuffer.Techniques["Sprite"];
        }

        // ---------------------------------------------------------------- sprites into the G-buffer

        public void BeginSprites(SpriteBatch spriteBatch, SamplerState sampler, Matrix camera)
        {
            _spriteMatrix = camera;
            _spriteSampler = sampler;
            _spriteTechnique ??= _gbuffer.Techniques["Sprite"];
            _spriteNormalTechnique ??= _gbuffer.Techniques["SpriteNormal"];   // null with an older GBuffer.fx

            _gbuffer.CurrentTechnique = _spriteTechnique;
            DrawingSprites = true;
            BeginBatch(spriteBatch);
        }

        public void EndSprites(SpriteBatch spriteBatch)
        {
            spriteBatch.End();
            DrawingSprites = false;
        }

        private void BeginBatch(SpriteBatch spriteBatch) =>
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, _spriteSampler,
                DepthStencilState.None, RasterizerState.CullNone, _gbuffer, _spriteMatrix);

        // Draws one sprite whose normals come from a normal map (same layout as the sprite sheet)
        // instead of being guessed from its brightness, so the level's lights shade it like a
        // 3D model. Breaks the batch for this one draw, so keep it for R-01 and the like.
        public void DrawWithNormals(SpriteBatch spriteBatch, Texture2D texture, Texture2D normals,
            Rectangle destination, Rectangle source, Color tint, SpriteEffects flip)
        {
            if (_spriteNormalTechnique == null || !DrawingSprites)
            {
                spriteBatch.Draw(texture, destination, source, tint, 0f, Vector2.Zero, flip, 0f);
                return;
            }

            spriteBatch.End();

            _gbuffer.CurrentTechnique = _spriteNormalTechnique;
            Set(_gbuffer, "SpriteNormalTexture", normals);
            // a mirrored sprite has its normals pointing the wrong way left/right
            Set(_gbuffer, "SpriteFlip", (flip & SpriteEffects.FlipHorizontally) != 0 ? -1f : 1f);

            BeginBatch(spriteBatch);
            spriteBatch.Draw(texture, destination, source, tint, 0f, Vector2.Zero, flip, 0f);
            spriteBatch.End();

            _gbuffer.CurrentTechnique = _spriteTechnique;
            BeginBatch(spriteBatch);
        }

        public void AddLight(Vector2 position, float radius, Color color, float intensity = 1f, float height = 48f)
        {
            if (radius < 4f)
                return;

            _lights.Add(new LightSource
            {
                Position = new Vector3(position, height),
                Color = color.ToVector3() * intensity,
                Radius = radius
            });
        }

        public void Resolve(float time = 0f)
        {
            int lightLimit = Quality switch { GraphicsQuality.Low => 16, GraphicsQuality.High => 48, _ => 32 };
            bool shadows = Quality != GraphicsQuality.Low;
            bool bloom = Quality != GraphicsQuality.Low;
            bool shafts = Quality != GraphicsQuality.Low && _palette.Scatter > 0;
            bool wet = Quality != GraphicsQuality.Low;

            // keep the lights nearest the middle of the screen when there are too many
            if (_lights.Count > lightLimit)
            {
                Vector2 c = _cameraCenter;
                _lights.Sort((a, b) =>
                    Vector2.DistanceSquared(new Vector2(a.Position.X, a.Position.Y), c)
                        .CompareTo(Vector2.DistanceSquared(new Vector2(b.Position.X, b.Position.Y), c)));
                _lights.RemoveRange(lightLimit, _lights.Count - lightLimit);
            }

            _device.DepthStencilState = DepthStencilState.None;
            _device.RasterizerState = RasterizerState.CullNone;

            SetCommon(_deferred);
            Set(_deferred, "AlbedoBuffer", _albedo);
            Set(_deferred, "NormalBuffer", _normal);
            Set(_deferred, "GlowBuffer", _glow);
            Set(_deferred, "Mask", _mask);

            // ---- lights
            _device.SetRenderTarget(_light);
            _device.Clear(Color.Black);
            _device.BlendState = AddBlend;
            _deferred.CurrentTechnique = _deferred.Techniques[shadows ? "Light" : "LightNoShadow"];
            Set(_deferred, "ShadowStrength", 0.92f);
            Set(_deferred, "SpriteShadow", 0.75f);

            foreach (LightSource l in _lights)
            {
                Rectangle? area = ScreenArea(l);
                if (area == null) continue;

                Set(_deferred, "LightPosition", l.Position);
                Set(_deferred, "LightColor", l.Color);
                Set(_deferred, "LightRadius", l.Radius);
                DrawQuad(_deferred, area.Value);
            }

            // ---- light shafts: the air round each light, half resolution
            _device.SetRenderTarget(_scatter);
            _device.Clear(Color.Black);

            if (shafts)
            {
                _deferred.CurrentTechnique = _deferred.Techniques[Quality == GraphicsQuality.High ? "ScatterHigh" : "ScatterLow"];

                foreach (LightSource l in _lights)
                {
                    Rectangle? area = ScreenArea(l);
                    if (area == null) continue;

                    Rectangle r = area.Value;
                    Set(_deferred, "LightPosition", l.Position);
                    Set(_deferred, "LightColor", l.Color);
                    Set(_deferred, "LightRadius", l.Radius);
                    DrawQuad(_deferred, new Rectangle(r.X / 2, r.Y / 2, r.Width / 2 + 2, r.Height / 2 + 2));
                }
            }

            // ---- composite
            _device.SetRenderTarget(_scene);
            _device.BlendState = BlendState.Opaque;
            _deferred.CurrentTechnique = _deferred.Techniques["Composite"];
            Set(_deferred, "LightBuffer", _light);
            // a floor under the ambient so even the darkest areas stay readable
            Vector3 ambient = Vector3.Max(_palette.Ambient * 2.4f, new Vector3(0.12f, 0.12f, 0.14f));
            Set(_deferred, "Ambient", ambient);
            Set(_deferred, "FillColor", ambient * 0.8f + new Vector3(0.035f));
            Set(_deferred, "FillDirection", Vector3.Normalize(new Vector3(0.35f, 0.8f, -0.5f)));
            Set(_deferred, "FogColor", _palette.Fog);
            Set(_deferred, "FogDensity", _palette.FogDensity);
            Set(_deferred, "GlowBoost", 2.2f);
            Set(_deferred, "AoStrength", 0.7f);
            Set(_deferred, "ScatterBuffer", _scatter);
            Set(_deferred, "ScatterStrength", shafts ? _palette.Scatter : 0f);
            DrawQuad(_deferred, null);

            // ---- wet floors mirror the room
            RenderTarget2D scene = _scene;

            if (wet)
            {
                _device.SetRenderTarget(_sceneWet);
                _deferred.CurrentTechnique = _deferred.Techniques["Reflect"];
                Set(_deferred, "SceneBuffer", _scene);
                Set(_deferred, "Wetness", 0.25f + _palette.Wet * 0.9f);
                DrawQuad(_deferred, null);
                scene = _sceneWet;
            }

            // ---- bloom (quarter size)
            if (bloom)
            {
                _device.SetRenderTarget(_bloomA);
                _deferred.CurrentTechnique = _deferred.Techniques["Bright"];
                Set(_deferred, "SceneBuffer", scene);
                Set(_deferred, "TexelSize", new Vector2(1f / scene.Width, 1f / scene.Height));
                Set(_deferred, "Threshold", 0.75f);
                DrawQuad(_deferred, null);

                _deferred.CurrentTechnique = _deferred.Techniques["Blur"];
                Set(_deferred, "TexelSize", new Vector2(1f / _bloomA.Width, 1f / _bloomA.Height));

                for (int i = 0; i < 2; i++)
                {
                    _device.SetRenderTarget(_bloomB);
                    Set(_deferred, "SceneBuffer", _bloomA);
                    Set(_deferred, "BlurDirection", new Vector2(1.5f + i, 0));
                    DrawQuad(_deferred, null);

                    _device.SetRenderTarget(_bloomA);
                    Set(_deferred, "SceneBuffer", _bloomB);
                    Set(_deferred, "BlurDirection", new Vector2(0, 1.5f + i));
                    DrawQuad(_deferred, null);
                }
            }
            else
            {
                _device.SetRenderTarget(_bloomA);
                _device.Clear(Color.Black);
            }

            // ---- tonemap into whatever the game was drawing to before
            _device.SetRenderTargets(_previous);
            _deferred.CurrentTechnique = _deferred.Techniques["Final"];
            Set(_deferred, "SceneBuffer", scene);
            Set(_deferred, "HazeMap", Haze());
            Set(_deferred, "HazeStrength", _palette.HeatHaze);
            Set(_deferred, "Time", time);
            Set(_deferred, "BloomBuffer", _bloomA);
            Set(_deferred, "BloomStrength", bloom ? _palette.Bloom : 0f);
            Set(_deferred, "Exposure", 1.35f * _palette.Exposure);
            Set(_deferred, "Saturation", _palette.Saturation);
            Set(_deferred, "Lift", _palette.Lift);
            Set(_deferred, "Gain", _palette.Gain);
            Set(_deferred, "Vignette", 1.1f);
            DrawQuad(_deferred, null);

            // leave the device the way SpriteBatch expects it
            _device.BlendState = BlendState.AlphaBlend;
            _device.DepthStencilState = DepthStencilState.None;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
        }

        // ---------------- internals ----------------

        private void DrawMesh()
        {
            if (_mesh == null) return;

            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullNone;
            _device.BlendState = BlendState.Opaque;

            _gbuffer.CurrentTechnique = _gbuffer.Techniques["Mesh"];
            Set(_gbuffer, "ViewProjection", _viewProjection);
            Set(_gbuffer, "DepthRange", new Vector2(DepthNear, DepthFar));

            foreach (Surface surface in Enum.GetValues<Surface>())
            {
                Material m = Materials.Get(_device, _atmosphere, surface);
                if (m == null) continue;

                Set(_gbuffer, "AlbedoMap", m.Albedo);
                Set(_gbuffer, "NormalMap", m.Normal);
                Set(_gbuffer, "DetailMap", m.Detail);
                Set(_gbuffer, "GlowColor", m.Glow);
                Set(_gbuffer, "GlowStrength", 1f);
                _mesh.Draw(_device, surface, _viewWorld, _gbuffer.CurrentTechnique.Passes[0]);
            }

            _device.DepthStencilState = DepthStencilState.None;
        }

        // perspective camera whose z = 0 plane lines up exactly with the 2D camera
        private Matrix BuildViewProjection(int w, int h)
        {
            float d = CameraDistance;
            float near = d - DepthFar, far = d - DepthNear + 200f;
            float a = far / (far - near), b = -near * far / (far - near);
            float kx = 2f * _scale * d / w, ky = 2f * _scale * d / h;

            return new Matrix(
                kx, 0, 0, 0,
                0, -ky, 0, 0,
                0, 0, -a, -1,
                -_cameraCenter.X * kx, _cameraCenter.Y * ky, a * d + b, d);
        }

        private Vector2 WorldToScreen(Vector3 p)
        {
            float k = CameraDistance / (CameraDistance - p.Z);
            return new Vector2(
                _halfView.X * _scale + (p.X - _cameraCenter.X) * k * _scale,
                _halfView.Y * _scale + (p.Y - _cameraCenter.Y) * k * _scale);
        }

        // the part of the screen a light can reach (its box from the block faces to the back wall)
        private Rectangle? ScreenArea(LightSource l)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;

            foreach (float z in new[] { LevelMesh.Back, LevelMesh.Front })
            {
                foreach (float dx in new[] { -l.Radius, l.Radius })
                {
                    foreach (float dy in new[] { -l.Radius, l.Radius })
                    {
                        Vector2 s = WorldToScreen(new Vector3(l.Position.X + dx, l.Position.Y + dy, z));
                        minX = Math.Min(minX, s.X); maxX = Math.Max(maxX, s.X);
                        minY = Math.Min(minY, s.Y); maxY = Math.Max(maxY, s.Y);
                    }
                }
            }

            int w = _light.Width, h = _light.Height;
            Rectangle r = Rectangle.Intersect(
                new Rectangle((int)minX, (int)minY, (int)(maxX - minX) + 1, (int)(maxY - minY) + 1),
                new Rectangle(0, 0, w, h));

            return r.Width <= 0 || r.Height <= 0 ? null : r;
        }

        private void SetCommon(Effect e)
        {
            Set(e, "CameraCenter", _cameraCenter);
            Set(e, "HalfView", _halfView);
            Set(e, "CameraDistance", CameraDistance);
            Set(e, "DepthRange", new Vector2(DepthNear, DepthFar));
            Set(e, "FrontZ", LevelMesh.Front);
            Set(e, "MaskOrigin", new Vector2(-MaskMargin * LevelMesh.Cell, -MaskMargin * LevelMesh.Cell));
            if (_mask != null)
                Set(e, "MaskSize", new Vector2(_mask.Width * LevelMesh.Cell, _mask.Height * LevelMesh.Cell));
        }

        // a quad in screen pixels (null = whole target), drawn with the effect's current technique
        private void DrawQuad(Effect effect, Rectangle? pixels)
        {
            Viewport vp = _device.Viewport;
            Rectangle r = pixels ?? new Rectangle(0, 0, vp.Width, vp.Height);

            float u0 = r.Left / (float)vp.Width, u1 = r.Right / (float)vp.Width;
            float v0 = r.Top / (float)vp.Height, v1 = r.Bottom / (float)vp.Height;
            float x0 = u0 * 2 - 1, x1 = u1 * 2 - 1, y0 = 1 - v0 * 2, y1 = 1 - v1 * 2;

            _quad[0] = new VertexPositionTexture(new Vector3(x0, y0, 0), new Vector2(u0, v0));
            _quad[1] = new VertexPositionTexture(new Vector3(x1, y0, 0), new Vector2(u1, v0));
            _quad[2] = new VertexPositionTexture(new Vector3(x0, y1, 0), new Vector2(u0, v1));
            _quad[3] = new VertexPositionTexture(new Vector3(x1, y1, 0), new Vector2(u1, v1));

            foreach (EffectPass pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleStrip, _quad, 0, 2);
            }
        }

        // the tile mask the shadows and ambient occlusion are traced through
        private void UpdateMask()
        {
            if (_level == null || _maskVersion == _level.SolidVersion && _mask != null)
                return;

            int w = _level.CellsWide + MaskMargin * 2, h = _level.CellsHigh + MaskMargin * 2;
            float[] solid = new float[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int cx = x - MaskMargin, cy = y - MaskMargin;
                    bool outside = cx < 0 || cy < 0 || cx >= _level.CellsWide || cy >= _level.CellsHigh;
                    solid[y * w + x] = outside || _level.IsSolidCell(cx, cy) ? 1f : 0f;
                }
            }

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float sum = 0, total = 0;
                    for (int oy = -2; oy <= 2; oy++)
                    {
                        for (int ox = -2; ox <= 2; ox++)
                        {
                            int sx = Math.Clamp(x + ox, 0, w - 1), sy = Math.Clamp(y + oy, 0, h - 1);
                            float weight = 1f / (1 + ox * ox + oy * oy);
                            sum += solid[sy * w + sx] * weight;
                            total += weight;
                        }
                    }
                    pixels[y * w + x] = new Color(solid[y * w + x], sum / total, 0f, 1f);
                }
            }

            if (_mask == null || _mask.Width != w || _mask.Height != h)
            {
                _mask?.Dispose();
                _mask = new Texture2D(_device, w, h, false, SurfaceFormat.Color);
            }

            _mask.SetData(pixels);
            _maskVersion = _level.SolidVersion;
        }

        private void EnsureTargets()
        {
            int w = _device.PresentationParameters.BackBufferWidth;
            int h = _device.PresentationParameters.BackBufferHeight;

            if (_albedo != null && _albedo.Width == w && _albedo.Height == h)
                return;

            foreach (RenderTarget2D t in new[] { _albedo, _normal, _glow, _light, _scene, _sceneWet, _scatter, _bloomA, _bloomB })
                t?.Dispose();

            _albedo = new RenderTarget2D(_device, w, h, false, SurfaceFormat.Color, DepthFormat.Depth24);
            _normal = new RenderTarget2D(_device, w, h, false, SurfaceFormat.Color, DepthFormat.None);
            _glow = new RenderTarget2D(_device, w, h, false, SurfaceFormat.Color, DepthFormat.None);
            _light = Hdr(w, h);
            _scene = Hdr(w, h);
            _sceneWet = Hdr(w, h);
            _scatter = Hdr(w / 2, h / 2);
            _bloomA = Hdr(w / 4, h / 4);
            _bloomB = Hdr(w / 4, h / 4);
        }

        // two channels of smooth noise for the heat haze, made once
        private Texture2D Haze()
        {
            if (_haze != null)
                return _haze;

            const int n = 128;
            Map a = Map.Noise(n, 901, 4, 3), b = Map.Noise(n, 902, 4, 3);
            Color[] pixels = new Color[n * n];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color(a.V[i], b.V[i], 0f, 1f);

            _haze = new Texture2D(_device, n, n, false, SurfaceFormat.Color);
            _haze.SetData(pixels);
            return _haze;
        }

        // half-float targets let lights add up past white for bloom; plain colour if the GPU can't
        private RenderTarget2D Hdr(int w, int h)
        {
            try
            {
                return new RenderTarget2D(_device, w, h, false, SurfaceFormat.HdrBlendable, DepthFormat.None);
            }
            catch (Exception)
            {
                return new RenderTarget2D(_device, w, h, false, SurfaceFormat.Color, DepthFormat.None);
            }
        }

        // the shader compiler drops parameters a technique never uses, so look them up safely
        private static void Set(Effect e, string name, float v) => e.Parameters[name]?.SetValue(v);
        private static void Set(Effect e, string name, Vector2 v) => e.Parameters[name]?.SetValue(v);
        private static void Set(Effect e, string name, Vector3 v) => e.Parameters[name]?.SetValue(v);
        private static void Set(Effect e, string name, Matrix v) => e.Parameters[name]?.SetValue(v);
        private static void Set(Effect e, string name, Texture v) => e.Parameters[name]?.SetValue(v);
    }
}
