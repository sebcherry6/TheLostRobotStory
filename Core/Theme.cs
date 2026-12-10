using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory.Core
{
    // WebCherry design tokens. Every screen pulls its colours, fonts and
    // panel style from here so the whole game shares one look.
    public static class Theme
    {
        // ---- brand palette
        public static readonly Color Background = new Color(0x10, 0x11, 0x15);
        public static readonly Color Surface = new Color(0x17, 0x18, 0x1E);
        public static readonly Color SurfaceRaised = new Color(0x20, 0x22, 0x2A);
        public static readonly Color Line = new Color(0x2E, 0x30, 0x3B);
        public static readonly Color Accent = new Color(0xE3, 0x32, 0x55);
        public static readonly Color AccentLight = new Color(0xFF, 0x55, 0x75);
        public static readonly Color Text = new Color(0xE8, 0xE9, 0xEF);
        public static readonly Color TextDim = new Color(0x9A, 0x9C, 0xA8);
        public static readonly Color TextMuted = new Color(0x5E, 0x60, 0x6C);

        // ---- game colours that sit next to the brand ones
        public static readonly Color Positive = new Color(0x5A, 0xDC, 0x8C);
        public static readonly Color Warning = new Color(0xFF, 0xC4, 0x5C);
        public static readonly Color Info = new Color(0x5C, 0xC8, 0xFF);

        // ---- fonts (Space Grotesk / Inter / JetBrains Mono when present, UIFont otherwise)
        public static SpriteFont Body { get; private set; }
        public static SpriteFont Heading { get; private set; }
        public static SpriteFont Mono { get; private set; }
        public static bool HasHeadingFont { get; private set; }

        // ---- generated textures
        public static Texture2D Circle { get; private set; }
        public static Texture2D Glow { get; private set; }
        public static Texture2D Vignette { get; private set; }
        public static Texture2D Ring { get; private set; }
        public static Texture2D Noise { get; private set; }
        public static Texture2D Scanlines { get; private set; }

        public static void Initialize(GraphicsDevice device, SpriteFont body, SpriteFont heading, SpriteFont mono)
        {
            Body = body;
            Heading = heading ?? body;
            Mono = mono ?? body;
            HasHeadingFont = heading != null;

            Circle = MakeCircle(device, 64);
            Glow = MakeGlow(device, 64);
            Vignette = MakeVignette(device, 320, 180);
            Ring = MakeRing(device, 128);
            Noise = MakeNoise(device, 256);
            Scanlines = MakeScanlines(device);
        }

        // Big titles: the pixel fallback font has to be scaled up, the real heading font doesn't.
        public static float TitleScale(float fallbackScale) => HasHeadingFont ? 1f : fallbackScale;

        // =====================================================
        // PANELS
        // =====================================================

        // Dark glass panel to sit over the lit 2.5D world: soft shadow underneath, a slight
        // top-to-bottom gradient, cut corners, a faint highlight along the top edge and an
        // accent strip with a glow on the left. Every overlay in the game goes through here.
        public static void Panel(SpriteBatch spriteBatch, Rectangle rect, Color? accent = null, float alpha = 0.92f)
        {
            const int cut = 10;

            // shadow, so the panel lifts off busy backgrounds (stacked layers: no texture
            // needed, so it looks the same whatever sampler the caller uses)
            for (int k = 4; k >= 1; k--)
            {
                Rectangle shadow = rect;
                shadow.Inflate(k * 4, k * 4);
                shadow.Offset(0, 5);
                Chamfered(spriteBatch, shadow, cut + k * 2, shadow.Y, shadow.Bottom, Color.Black * (0.12f * alpha));
            }

            // body in eight bands, lighter at the top
            const int bands = 8;
            for (int i = 0; i < bands; i++)
            {
                int y0 = rect.Y + rect.Height * i / bands, y1 = rect.Y + rect.Height * (i + 1) / bands;
                Color c = Color.Lerp(SurfaceRaised, Background, i / (float)(bands - 1)) * alpha;
                Chamfered(spriteBatch, rect, cut, y0, y1, c);
            }

            // faint scan lines
            for (int y = rect.Y + 3; y < rect.Bottom - 2; y += 3)
                Chamfered(spriteBatch, rect, cut, y, y + 1, Color.Black * (0.12f * alpha));

            // outline: hairline round the cut shape, a brighter edge along the top
            Color line = Line * alpha;
            Ui.Rect(spriteBatch, new Rectangle(rect.X + cut, rect.Y, rect.Width - cut, 1), Color.Lerp(Line, Text, 0.25f) * alpha);
            Ui.Rect(spriteBatch, new Rectangle(rect.X, rect.Bottom - 1, rect.Width - cut, 1), line);
            Ui.Rect(spriteBatch, new Rectangle(rect.X, rect.Y + cut, 1, rect.Height - cut), line);
            Ui.Rect(spriteBatch, new Rectangle(rect.Right - 1, rect.Y, 1, rect.Height - cut), line);
            Ui.Line(spriteBatch, new Vector2(rect.X, rect.Y + cut), new Vector2(rect.X + cut, rect.Y), line, 1f);
            Ui.Line(spriteBatch, new Vector2(rect.Right - cut, rect.Bottom), new Vector2(rect.Right, rect.Bottom - cut), line, 1f);

            if (accent.HasValue)
            {
                Color a = accent.Value;
                Rectangle strip = new Rectangle(rect.X, rect.Y + cut + 2, 3, rect.Height - cut * 2 - 4);
                Ui.Rect(spriteBatch, new Rectangle(strip.X, strip.Y, 9, strip.Height), a * (0.07f * alpha));
                Ui.Rect(spriteBatch, new Rectangle(strip.X, strip.Y, 5, strip.Height), a * (0.1f * alpha));
                Ui.Rect(spriteBatch, strip, a * alpha);

                // code-bracket ticks on the two square corners
                Ui.Rect(spriteBatch, new Rectangle(rect.Right - 14, rect.Y + 3, 11, 1), a * (0.8f * alpha));
                Ui.Rect(spriteBatch, new Rectangle(rect.Right - 4, rect.Y + 3, 1, 8), a * (0.8f * alpha));
                Ui.Rect(spriteBatch, new Rectangle(rect.X + 3, rect.Bottom - 4, 11, 1), a * (0.5f * alpha));
                Ui.Rect(spriteBatch, new Rectangle(rect.X + 3, rect.Bottom - 11, 1, 8), a * (0.5f * alpha));
            }
        }

        // the rows y0..y1 of a rectangle whose top-left and bottom-right corners are cut off
        public static void Chamfered(SpriteBatch spriteBatch, Rectangle rect, int cut, int y0, int y1, Color color)
        {
            for (int y = y0; y < y1;)
            {
                int fromTop = y - rect.Y, fromBottom = rect.Bottom - 1 - y;

                if (fromTop >= cut && fromBottom >= cut)
                {
                    // straight part: one rectangle down to the next corner
                    int end = Math.Min(y1, rect.Bottom - cut);
                    Ui.Rect(spriteBatch, new Rectangle(rect.X, y, rect.Width, end - y), color);
                    y = end;
                    continue;
                }

                int left = fromTop < cut ? cut - fromTop : 0;
                int right = fromBottom < cut ? cut - fromBottom : 0;
                Ui.Rect(spriteBatch, new Rectangle(rect.X + left, y, rect.Width - left - right, 1), color);
                y++;
            }
        }

        // a highlighted row (menu choice, dialogue answer): cut corners, accent edge, soft glow
        public static void Highlight(SpriteBatch spriteBatch, Rectangle row, Color accent, float pulse = 1f)
        {
            for (int k = 3; k >= 1; k--)
            {
                Rectangle halo = row;
                halo.Inflate(k * 3, k * 2);
                Chamfered(spriteBatch, halo, 6 + k, halo.Y, halo.Bottom, accent * (0.05f * pulse));
            }
            Chamfered(spriteBatch, row, 6, row.Y, row.Bottom, SurfaceRaised * 0.95f);
            Chamfered(spriteBatch, row, 6, row.Y, row.Y + 1, Color.Lerp(SurfaceRaised, Text, 0.2f));
            Ui.Rect(spriteBatch, new Rectangle(row.X, row.Y + 6, 3, row.Height - 6), accent);
        }

        // little "< >" corner brackets around a rectangle - the code-cherry motif
        public static void Brackets(SpriteBatch spriteBatch, Rectangle rect, Color color, int arm = 8)
        {
            int t = 2;

            // left bracket
            Ui.Rect(spriteBatch, new Rectangle(rect.X, rect.Y, t, rect.Height), color);
            Ui.Rect(spriteBatch, new Rectangle(rect.X, rect.Y, arm, t), color);
            Ui.Rect(spriteBatch, new Rectangle(rect.X, rect.Bottom - t, arm, t), color);

            // right bracket
            Ui.Rect(spriteBatch, new Rectangle(rect.Right - t, rect.Y, t, rect.Height), color);
            Ui.Rect(spriteBatch, new Rectangle(rect.Right - arm, rect.Y, arm, t), color);
            Ui.Rect(spriteBatch, new Rectangle(rect.Right - arm, rect.Bottom - t, arm, t), color);
        }

        // thin accent line that fades out at both ends
        public static void Divider(SpriteBatch spriteBatch, float centreX, float y, int width, Color color)
        {
            const int steps = 12;
            int segment = Math.Max(1, width / steps);

            for (int i = 0; i < steps; i++)
            {
                float t = Math.Abs(i - (steps - 1) / 2f) / (steps / 2f);
                Ui.Rect(spriteBatch, new Rectangle((int)(centreX - width / 2f) + i * segment, (int)y, segment, 1), color * (1f - t * 0.85f));
            }
        }

        // =====================================================
        // CODE CHERRY MARK  < o >
        // Drawn from shapes so it works before the logo PNG exists.
        // =====================================================

        public static void CherryMark(SpriteBatch spriteBatch, Vector2 centre, float size, float alpha = 1f)
        {
            float bracketW = size * 0.38f;
            float bracketH = size * 0.42f;
            float thickness = Math.Max(2f, size * 0.07f);

            // brackets
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 tip = centre + new Vector2(side * size * 0.95f, 0);
                Vector2 top = tip + new Vector2(-side * bracketW, -bracketH);
                Vector2 bottom = tip + new Vector2(-side * bracketW, bracketH);

                Ui.Line(spriteBatch, top, tip, TextDim * alpha, thickness);
                Ui.Line(spriteBatch, tip, bottom, TextDim * alpha, thickness);
            }

            // the cherry
            float radius = size * 0.3f;
            Vector2 cherry = centre + new Vector2(0, size * 0.08f);

            Disc(spriteBatch, cherry, radius, Accent * alpha);
            Disc(spriteBatch, cherry + new Vector2(-radius * 0.35f, -radius * 0.35f), radius * 0.3f, AccentLight * alpha);

            // stem and leaf
            Vector2 stemTop = cherry + new Vector2(radius * 0.6f, -radius * 2.1f);
            Ui.Line(spriteBatch, cherry + new Vector2(0, -radius * 0.9f), stemTop, Text * alpha, Math.Max(1.5f, thickness * 0.7f));
            Disc(spriteBatch, stemTop + new Vector2(radius * 0.45f, 0), radius * 0.32f, Positive * alpha);
        }

        // the mark followed by the WEBCHERRY wordmark
        public static void CherryWordmark(SpriteBatch spriteBatch, Vector2 left, float size, float alpha = 1f)
        {
            CherryMark(spriteBatch, left + new Vector2(size, 0), size, alpha);

            SpriteFont font = Heading;
            float scale = TitleScale(1f) * (HasHeadingFont ? size / 40f : size / 20f);
            Vector2 textSize = font.MeasureString("WEBCHERRY") * scale;

            Ui.Text(spriteBatch, font, "WEBCHERRY", new Vector2(left.X + size * 2.3f, left.Y - textSize.Y / 2f), Text * alpha, scale);
        }

        public static void Disc(SpriteBatch spriteBatch, Vector2 centre, float radius, Color color)
        {
            spriteBatch.Draw(Circle, new Rectangle((int)(centre.X - radius), (int)(centre.Y - radius), (int)(radius * 2), (int)(radius * 2)), color);
        }

        // =====================================================
        // GENERATED TEXTURES (premultiplied alpha)
        // =====================================================

        private static Texture2D MakeCircle(GraphicsDevice device, int size)
        {
            Color[] data = new Color[size * size];
            float r = size / 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                    float a = MathHelper.Clamp(r - d, 0f, 1f);
                    data[y * size + x] = Color.White * a;
                }
            }

            Texture2D texture = new Texture2D(device, size, size);
            texture.SetData(data);
            return texture;
        }

        // soft radial falloff used by the light pass
        private static Texture2D MakeGlow(GraphicsDevice device, int size)
        {
            Color[] data = new Color[size * size];
            float r = size / 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float a = MathHelper.Clamp(1f - d, 0f, 1f);
                    data[y * size + x] = Color.White * (a * a);
                }
            }

            Texture2D texture = new Texture2D(device, size, size);
            texture.SetData(data);
            return texture;
        }

        // thin soft circle for shockwaves and scan pulses
        private static Texture2D MakeRing(GraphicsDevice device, int size)
        {
            Color[] data = new Color[size * size];
            float r = size / 2f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                    float a = MathHelper.Clamp(1f - Math.Abs(d - 0.9f) / 0.1f, 0f, 1f);
                    data[y * size + x] = Color.White * (a * a);
                }
            }

            Texture2D texture = new Texture2D(device, size, size);
            texture.SetData(data);
            return texture;
        }

        // random grey speckles, tiled and shifted every frame for film grain
        private static Texture2D MakeNoise(GraphicsDevice device, int size)
        {
            Color[] data = new Color[size * size];
            Random random = new Random(1337);

            for (int i = 0; i < data.Length; i++)
            {
                int v = random.Next(256);
                data[i] = new Color(v, v, v, 255);
            }

            Texture2D texture = new Texture2D(device, size, size);
            texture.SetData(data);
            return texture;
        }

        // one dark row, one clear row - tiled down the screen
        private static Texture2D MakeScanlines(GraphicsDevice device)
        {
            Texture2D texture = new Texture2D(device, 1, 2);
            texture.SetData(new[] { new Color(0, 0, 0, 255), Color.Transparent });
            return texture;
        }

        // transparent middle, dark corners - stretched over the screen
        private static Texture2D MakeVignette(GraphicsDevice device, int width, int height)
        {
            Color[] data = new Color[width * height];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width * 2f - 1f;
                    float ny = (y + 0.5f) / height * 2f - 1f;
                    float d = (float)Math.Sqrt(nx * nx * 0.8f + ny * ny);
                    float a = MathHelper.Clamp((d - 0.55f) / 0.75f, 0f, 1f);

                    data[y * width + x] = new Color(0, 0, 0) * (a * a * 0.75f);
                }
            }

            Texture2D texture = new Texture2D(device, width, height);
            texture.SetData(data);
            return texture;
        }
    }
}
