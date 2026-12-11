using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory
{
    // The DOS font is monospaced: every letter sits in an ~11px cell. MonoGame's importer drops
    // the left bearing though, so every letter ends up pushed to the left of its cell and thin
    // ones (i, l, t, punctuation) leave a hole on their right ("Conti nue"). On top of that the
    // space is only ~4px. Rebuild the font with each letter centred in its cell, a wider space
    // and a bit more room between lines.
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
                float cell = glyph.LeftSideBearing + glyph.Width + glyph.RightSideBearing;
                Vector3 metrics;

                if (glyph.Character == ' ')
                {
                    metrics = new Vector3(0f, 0f, Math.Max(cell, spaceWidth));
                }
                else
                {
                    // centre the actual ink in the cell, keep the cell width the same
                    float ink = glyph.BoundsInTexture.Width;
                    float left = (float)Math.Floor((cell - ink) / 2f);
                    metrics = new Vector3(left, ink, cell - left - ink);
                }

                bounds.Add(glyph.BoundsInTexture);
                cropping.Add(glyph.Cropping);
                characters.Add(glyph.Character);
                kerning.Add(metrics);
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
