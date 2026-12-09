using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;

namespace TheLostRobotStory.Scenes
{
    // WebCherry studio splash before the main menu. Uses Textures/Brand/webcherry_logo.png
    // when it exists, otherwise draws the code-cherry mark from shapes.
    public class SplashScene : Scene
    {
        private const float Duration = 2.8f;
        private float _time;
        private bool _done;

        public override void OnEnter()
        {
            AudioManager.Play("webcherry_sting");
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            _time += (float)gameTime.ElapsedGameTime.TotalSeconds;

            bool skip = _time > 0.4f && (input.Confirm() || input.Back());

            if (!_done && (_time >= Duration || skip))
            {
                _done = true;
                Scenes.ClearAndPush(new MainMenuScene());
            }
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth;
            int h = Scenes.ScreenHeight;

            float fadeIn = MathHelper.Clamp(_time / 0.6f, 0f, 1f);
            float fadeOut = MathHelper.Clamp((Duration - _time) / 0.5f, 0f, 1f);
            float alpha = fadeIn * fadeOut;

            // the mark slides up a few pixels as it appears
            float rise = (1f - fadeIn) * 12f;
            Vector2 centre = new Vector2(w / 2f, h * 0.44f + rise);

            spriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background);

            // soft accent glow behind the logo
            spriteBatch.Draw(Theme.Glow, new Rectangle((int)centre.X - 220, (int)centre.Y - 160, 440, 320), Theme.Accent * (0.18f * alpha));

            Texture2D logo = TextureManager.Get("Brand/webcherry_logo");

            if (logo != null)
            {
                float scale = Math.Min(1f, 260f / logo.Width);
                Rectangle dest = new Rectangle((int)(centre.X - logo.Width * scale / 2f), (int)(centre.Y - logo.Height * scale / 2f), (int)(logo.Width * scale), (int)(logo.Height * scale));
                spriteBatch.Draw(logo, dest, Color.White * alpha);
            }
            else
            {
                Theme.CherryMark(spriteBatch, centre, 46f, alpha);
            }

            SpriteFont heading = Theme.Heading;
            float titleScale = Theme.TitleScale(2f);

            Ui.TextCentered(spriteBatch, heading, "WEBCHERRY", w / 2f, centre.Y + 70, Theme.Text * alpha, titleScale);

            float tagAlpha = MathHelper.Clamp((_time - 0.7f) / 0.5f, 0f, 1f) * fadeOut;
            Ui.TextCentered(spriteBatch, Theme.Mono, "presents", w / 2f, centre.Y + 70 + heading.LineSpacing * titleScale + 6, Theme.TextDim * tagAlpha);

            Theme.Divider(spriteBatch, w / 2f, centre.Y + 60, (int)(260 * fadeIn), Theme.Accent * alpha);

            spriteBatch.End();
        }
    }
}
