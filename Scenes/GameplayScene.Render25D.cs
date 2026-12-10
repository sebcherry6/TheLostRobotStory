using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Render;

namespace TheLostRobotStory.Scenes
{
    // The 2.5D path of GameplayScene.Draw: lit 3D walls, sprites in the G-buffer,
    // and every glow in the game turned into a light. Falls back to the classic
    // drawing whenever the renderer isn't available or the area is still generating.
    public partial class GameplayScene
    {
        private Renderer25D _renderer => Renderer25D.Instance;

        // true while DrawLights is only collecting lights for the renderer
        private bool _collectLights;

        // true when DrawLights runs again after the lighting, just for a soft haze round each light
        private bool _hazeOnly;

        // the old glow colours were tuned for a faint sprite; real lights need more push
        private const float LightGain = 5.5f;

        private bool Use25D =>
            _renderer != null && _renderer.Available && Level != null && _renderer.Ready;

        private void SetupRenderer()
        {
            if (_renderer == null || !_renderer.Available)
                return;

            _renderer.SetLevel(Level, Info.Atmosphere);
        }

        private void DrawWorld25D(SpriteBatch spriteBatch, Matrix cameraMatrix)
        {
            // ---- G-buffer: 3D walls first, then everything on the gameplay plane
            _renderer.BeginFrame(cameraMatrix);

            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, Sprites.WorldSampler,
                DepthStencilState.None, RasterizerState.CullNone, _renderer.SpriteEffect, cameraMatrix);
            _gameManager.Draw(spriteBatch);
            spriteBatch.End();

            // ---- lights: the same calls that used to draw glow sprites
            _collectLights = true;
            DrawLights(spriteBatch);
            AddWorldLights();
            _collectLights = false;

            _renderer.Resolve(Sprites.Time);

            // ---- things that glow or fly about stay unlit, drawn on top
            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: cameraMatrix);
            DrawDebris(spriteBatch);
            spriteBatch.End();

            spriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: cameraMatrix);
            _particles.Draw(spriteBatch, TextureManager.Pixel);
            spriteBatch.End();

            spriteBatch.Begin(blendState: BlendState.Additive, samplerState: SamplerState.LinearClamp, transformMatrix: cameraMatrix);
            _hazeOnly = true;
            DrawLights(spriteBatch);
            _hazeOnly = false;
            DrawRings(spriteBatch);
            spriteBatch.End();
        }

        // lights that only exist in 2.5D
        private void AddWorldLights()
        {
            // R-01 carries a work light that gets stronger (and takes its colour) as it evolves,
            // plus a tight glow from the visor
            int stage = Player.EvolutionStage;
            Vector3 visor = Player.GlowColor;
            _renderer.AddLight(Player.Center + new Vector2(Player.FacingDirection * 24, -12), 320f + stage * 30f,
                new Color(Vector3.Lerp(visor, Vector3.One, 0.55f)), 1.05f + stage * 0.12f, 80f);
            _renderer.AddLight(Player.Center + new Vector2(Player.FacingDirection * 10, -14), 110f,
                new Color(visor), 0.9f + stage * 0.1f, 24f);

            // ceiling lamps throw a wide cone of light down the room
            foreach (Vector2 lamp in Level.Lamps)
            {
                Color warm = Info.Atmosphere == "lab" || Info.Atmosphere == "bay" ? new Color(170, 210, 255) : new Color(255, 196, 130);
                _renderer.AddLight(lamp + new Vector2(0, 30), 360f, warm, 2.0f, 40f);
            }
        }
    }
}
