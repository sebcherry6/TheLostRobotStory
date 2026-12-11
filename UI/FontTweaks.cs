using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory
{
    // The DOS font is monospaced (every letter ~11px) but its space is only ~4px,
    // so words ran into each other. Rebuild the font with a wider space and a bit more
    // room between lines. Nothing else about the glyphs changes.
    public static class FontTweaks
    {
        public static SpriteFont Readable(SpriteFont font, float spaceWidth, int extraLineSpacing)
        {
            if (font == null)
                return null;

            var bounds = new List<Rectangle>();
            var cropping = new List<Rectangle>();
            var characters = new List<char>();
            var kerning = new List<Vector3>();

            foreach (SpriteFont.Glyph glyph in font.Glyphs)
            {
                float right = glyph.RightSideBearing;

                if (glyph.Character == ' ')
                {
                    float current = glyph.LeftSideBearing + glyph.Width + glyph.RightSideBearing;
                    if (current < spaceWidth)
                        right += spaceWidth - current;
                }

                bounds.Add(glyph.BoundsInTexture);
                cropping.Add(glyph.Cropping);
                characters.Add(glyph.Character);
                kerning.Add(new Vector3(glyph.LeftSideBearing, glyph.Width, right));
            }

            return new SpriteFont(
                font.Texture,
                bounds,
                cropping,
                characters,
                font.LineSpacing + extraLineSpacing,
                font.Spacing,
                kerning,
                font.DefaultCharacter);
        }
    }
}
