using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;

namespace TheLostRobotStory
{
    // Small drawing helpers shared by menus, dialogue and story screens.
    public static class Ui
    {
        public static void Rect(SpriteBatch spriteBatch, Rectangle rect, Color color)
        {
            spriteBatch.Draw(TextureManager.Pixel, rect, color);
        }

        public static void Border(SpriteBatch spriteBatch, Rectangle rect, Color color, int thickness = 2)
        {
            Rect(spriteBatch, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
            Rect(spriteBatch, new Rectangle(rect.X, rect.Bottom - thickness, rect.Width, thickness), color);
            Rect(spriteBatch, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
            Rect(spriteBatch, new Rectangle(rect.Right - thickness, rect.Y, thickness, rect.Height), color);
        }

        public static void Line(SpriteBatch spriteBatch, Vector2 from, Vector2 to, Color color, float thickness = 1f)
        {
            Vector2 d = to - from;
            float length = d.Length();

            if (length < 0.01f)
                return;

            spriteBatch.Draw(
                TextureManager.Pixel,
                from,
                null,
                color,
                (float)System.Math.Atan2(d.Y, d.X),
                new Vector2(0f, 0.5f),
                new Vector2(length, thickness),
                SpriteEffects.None,
                0f);
        }

        // every string drawn goes through Loc.T, so whole sentences from the JSON files and the
        // menus get translated without each call site having to remember
        public static void Text(SpriteBatch spriteBatch, SpriteFont font, string text, Vector2 position, Color color, float scale = 1f)
        {
            spriteBatch.DrawString(
                font,
                Safe(Loc.T(text)),
                new Vector2((int)position.X, (int)position.Y),
                color,
                0f,
                Vector2.Zero,
                scale,
                SpriteEffects.None,
                0f);
        }

        public static void TextCentered(SpriteBatch spriteBatch, SpriteFont font, string text, float centerX, float y, Color color, float scale = 1f)
        {
            text = Safe(Loc.T(text));

            // centre every line separately
            string[] lines = text.Split('\n');
            float lineHeight = font.LineSpacing * scale;

            for (int i = 0; i < lines.Length; i++)
            {
                Vector2 size = font.MeasureString(lines[i]) * scale;

                Text(
                    spriteBatch,
                    font,
                    lines[i],
                    new Vector2(centerX - size.X / 2f, y + i * lineHeight),
                    color,
                    scale);
            }
        }

        // The fonts hold ASCII, Latin-1 and Latin Extended-A (enough for Polish, German, French
        // and Spanish). Any other character makes DrawString/MeasureString throw, so it's swapped
        // here. Most strings are already fine and come back as they are, without allocating.
        private static bool Drawable(char c) => (c >= 32 && c <= 126) || (c >= 160 && c <= 383) || c == '\n';

        public static string Safe(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            bool clean = true;
            foreach (char c in text)
            {
                if (!Drawable(c)) { clean = false; break; }
            }

            if (clean)
                return text;

            StringBuilder sb = new(text.Length);

            foreach (char c in text)
            {
                switch (c)
                {
                    case '\n':
                        sb.Append(c);
                        break;
                    case '\u2018':
                    case '\u2019':
                        sb.Append('\'');
                        break;
                    case '\u201C':
                    case '\u201D':
                        sb.Append('"');
                        break;
                    case '\u2013':
                    case '\u2014':
                        sb.Append('-');
                        break;
                    case '\u2026':
                        sb.Append("...");
                        break;
                    default:
                        sb.Append(Drawable(c) ? c : '?');
                        break;
                }
            }

            return sb.ToString();
        }

        // size of a string as it will actually be drawn (translated and cleaned up)
        public static Vector2 Measure(SpriteFont font, string text, float scale = 1f) =>
            string.IsNullOrEmpty(text) ? Vector2.Zero : font.MeasureString(Safe(Loc.T(text))) * scale;

        // scale that keeps a single line inside maxWidth (never bigger than the one asked for)
        public static float Fit(SpriteFont font, string text, float maxWidth, float scale = 1f)
        {
            float width = Measure(font, text, scale).X;
            return width > maxWidth && width > 0f ? scale * maxWidth / width : scale;
        }

        // Wrap() for text drawn every frame: remembers recent results so nothing is re-measured
        private static readonly System.Collections.Generic.Dictionary<(SpriteFont, string, int, string), string> _wrapCache = new();

        public static string WrapCached(SpriteFont font, string text, float maxWidth)
        {
            if (string.IsNullOrEmpty(text))
                return "";

            var key = (font, text, (int)maxWidth, Loc.Current);
            if (_wrapCache.TryGetValue(key, out string wrapped))
                return wrapped;

            if (_wrapCache.Count > 256)
                _wrapCache.Clear();

            wrapped = Wrap(font, text, maxWidth);
            _wrapCache[key] = wrapped;
            return wrapped;
        }

        // Word wrap that keeps the string length identical (spaces become
        // newlines), so a typewriter effect can Substring() the result safely.
        public static string Wrap(SpriteFont font, string text, float maxWidth, float scale = 1f)
        {
            text = Safe(Loc.T(text));

            char[] chars = text.ToCharArray();
            int lineStart = 0;
            int lastSpace = -1;

            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == '\n')
                {
                    lineStart = i + 1;
                    lastSpace = -1;
                    continue;
                }

                if (chars[i] == ' ')
                    lastSpace = i;

                string line = new string(chars, lineStart, i - lineStart + 1);

                if (font.MeasureString(line).X * scale > maxWidth && lastSpace > lineStart)
                {
                    chars[lastSpace] = '\n';
                    lineStart = lastSpace + 1;
                    lastSpace = -1;
                }
            }

            return new string(chars);
        }
    }
}
