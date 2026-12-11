using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;

namespace TheLostRobotStory
{
    // In-game HUD: status card top-left, objectives card top-right.
    // Styled with the WebCherry tokens from Theme.
    public class HUD
    {
        private readonly SpriteFont _font;

        public HUD(SpriteFont font)
        {
            _font = font;
        }

        // R-01's upgrades in the order the story hands them out
        public static string UpgradeName(int stage) => stage switch
        {
            0 => "MAINTENANCE TOOLS",
            1 => "MAG-THRUSTERS // DOUBLE JUMP",
            2 => "WELDING ARC // SHOOT",
            3 => "ARC SPLITTER // SPREAD",
            4 => "OVERCLOCK // DASH",
            _ => "UNKNOWN"
        };

        public void Draw(SpriteBatch spriteBatch, Player player, IReadOnlyList<(string Text, bool Done)> objectives, int screenWidth, int rebootsLeft = -1, int maxReboots = 3)
        {
            if (_font == null)
                return;

            SpriteFont mono = Theme.Mono;
            float time = Sprites.Time;

            // ---------- status card: portrait, energy cells, current upgrade, reboots
            // sized to whatever is in it, translations can be a lot longer than English
            string state = player.Condition switch { 0 => "ONLINE", 1 => "DAMAGED", _ => "CRITICAL" };
            string upgrade = UpgradeName(player.EvolutionStage);
            float rebootsLabel = Ui.Measure(mono, "REBOOTS").X;

            int cellsWidth = player.MaxHealth * 19;
            int topRow = 98 + (int)Ui.Measure(mono, "R-01").X + 12 + (int)Ui.Measure(mono, state).X + 16 + 5 * 14 + 10;
            int cardWidth = Math.Max(330, Math.Max(98 + cellsWidth + 16, Math.Max(topRow, 98 + (int)Ui.Measure(mono, upgrade).X + 16)));
            cardWidth = Math.Max(cardWidth, 14 + (int)rebootsLabel + 12 + maxReboots * 22 + 14);
            Rectangle card = new Rectangle(14, 12, cardWidth, rebootsLeft >= 0 ? 108 : 80);

            // the card takes R-01's colour for its current evolution stage
            Color stage = new Color(player.GlowColor);
            Theme.Panel(spriteBatch, card, stage);

            // R-01's face in a little monitor frame (the rendered sheet halves neatly to 48px)
            Rectangle frame = new Rectangle(card.X + 14, card.Y + 12, 56, 56);
            Theme.Chamfered(spriteBatch, frame, 5, frame.Y, frame.Bottom, Theme.Background);
            Ui.Border(spriteBatch, frame, stage * 0.45f, 1);
            Texture2D sheet = player.Sheet;

            if (sheet != null)
            {
                bool critical = player.Health == 1;
                Color tint = critical ? Color.Lerp(Color.White, Theme.Accent, 0.5f + 0.5f * (float)Math.Sin(time * 10f)) : Color.White;
                spriteBatch.Draw(sheet, new Rectangle(frame.X + 4, frame.Y + 6, 48, 48), Sprites.FrameRect(sheet, 0, 32, 32), tint);
            }

            // scan line sweeping down the monitor
            int sweep = (int)(time * 30f) % frame.Height;
            Ui.Rect(spriteBatch, new Rectangle(frame.X + 1, frame.Y + sweep, frame.Width - 2, 1), stage * 0.25f);

            int textX = frame.Right + 14;
            Ui.Text(spriteBatch, mono, "R-01", new Vector2(textX, card.Y + 10), Theme.Text);
            Color stateColor = player.Condition switch { 0 => Theme.Positive * 0.8f, 1 => Theme.Warning, _ => Theme.AccentLight };
            Ui.Text(spriteBatch, mono, state, new Vector2(textX + Ui.Measure(mono, "R-01").X + 12, card.Y + 10), stateColor);

            // evolution: five diamonds along the top right, lit up to the current stage
            for (int i = 0; i < 5; i++)
            {
                Vector2 at = new Vector2(card.Right - 20 - (4 - i) * 14, card.Y + 17);
                bool reached = i <= player.EvolutionStage;
                Color c = reached ? new Color(Player.GlowOf(i)) : Theme.Line;
                spriteBatch.Draw(TextureManager.Pixel, at, null, c, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), reached ? 7f : 5f, SpriteEffects.None, 0f);
            }

            // energy cells: lit ones glow, the last one flickers when it's all you have left
            for (int i = 0; i < player.MaxHealth; i++)
            {
                Rectangle cell = new Rectangle(textX + i * 19, card.Y + 32, 16, 10);
                bool full = i < player.Health;

                if (!full)
                {
                    Ui.Rect(spriteBatch, cell, Theme.Line);
                    continue;
                }

                float flicker = player.Health == 1 ? 0.6f + 0.4f * (float)Math.Sin(time * 10f) : 1f;
                Rectangle halo = cell;
                halo.Inflate(2, 2);
                Ui.Rect(spriteBatch, halo, Theme.Accent * (0.18f * flicker));
                Ui.Rect(spriteBatch, cell, Theme.Accent * flicker);
                Ui.Rect(spriteBatch, new Rectangle(cell.X, cell.Y, cell.Width, 2), Theme.AccentLight * flicker);
            }

            Ui.Text(spriteBatch, mono, upgrade, new Vector2(textX, card.Y + 50), Theme.TextDim);

            // reboots: spare respawns before the area restarts, drawn as little batteries
            if (rebootsLeft >= 0)
            {
                Ui.Rect(spriteBatch, new Rectangle(card.X + 14, card.Y + 76, card.Width - 28, 1), Theme.Line);
                Ui.Text(spriteBatch, mono, "REBOOTS", new Vector2(card.X + 14, card.Y + 80), Theme.TextMuted);

                for (int i = 0; i < maxReboots; i++)
                {
                    Rectangle cell = new Rectangle(card.X + 14 + (int)rebootsLabel + 12 + i * 22, card.Y + 83, 15, 9);
                    bool left = i < rebootsLeft;
                    Color color = left ? Theme.Positive : Theme.Line;

                    Ui.Border(spriteBatch, cell, color, 1);
                    if (left)
                        Ui.Rect(spriteBatch, new Rectangle(cell.X + 2, cell.Y + 2, cell.Width - 4, cell.Height - 4), color);
                    Ui.Rect(spriteBatch, new Rectangle(cell.Right, cell.Y + 3, 2, 3), color);
                }
            }

            // ---------- objectives card
            if (objectives == null || objectives.Count == 0)
                return;

            // the box grows to the longest line (up to a limit) and wraps anything longer
            const int textLeft = 32;
            int lineHeight = mono.LineSpacing;
            const int rowGap = 6;

            // the list only changes a few times a second, so only measure and wrap when it does
            if (!ReferenceEquals(objectives, _lastObjectives) || _lastLang != Loc.Current)
            {
                _lastObjectives = objectives;
                _lastLang = Loc.Current;
                Layout(objectives, mono);
            }

            int width = _boxWidth;
            int height = _boxHeight;
            Rectangle box = new Rectangle(screenWidth - width - 14, 12, width, height);

            Theme.Panel(spriteBatch, box, Theme.AccentLight);
            Ui.Text(spriteBatch, mono, "// OBJECTIVES", new Vector2(box.X + 14, box.Y + 8), Theme.AccentLight);

            int rowY = box.Y + 32;

            for (int i = 0; i < objectives.Count; i++)
            {
                bool done = objectives[i].Done;

                // checkbox
                Rectangle check = new Rectangle(box.X + 14, rowY + 3, 10, 10);
                Ui.Border(spriteBatch, check, done ? Theme.Positive : Theme.TextDim, 1);

                if (done)
                {
                    Ui.Line(spriteBatch, new Vector2(check.X + 2, check.Y + 5), new Vector2(check.X + 4, check.Y + 8), Theme.Positive, 2f);
                    Ui.Line(spriteBatch, new Vector2(check.X + 4, check.Y + 8), new Vector2(check.X + 9, check.Y + 1), Theme.Positive, 2f);
                }

                Ui.Text(spriteBatch, mono, _wrapped[i], new Vector2(box.X + textLeft, rowY), done ? Theme.TextMuted : Theme.Text);
                rowY += LineCount(_wrapped[i]) * lineHeight + rowGap;
            }
        }


        private IReadOnlyList<(string Text, bool Done)> _lastObjectives;
        private string _lastLang;
        private int _boxWidth, _boxHeight;

        private void Layout(IReadOnlyList<(string Text, bool Done)> objectives, SpriteFont mono)
        {
            const int minWidth = 300, maxWidth = 520, textLeft = 32, padRight = 16;
            int lineHeight = mono.LineSpacing;
            const int rowGap = 6;

            float widest = Ui.Measure(mono, "// OBJECTIVES").X + 28;
            foreach (var (text, _) in objectives)
                widest = Math.Max(widest, Ui.Measure(mono, text).X + textLeft + padRight);

            int width = (int)MathHelper.Clamp(widest, minWidth, maxWidth);
            float textWidth = width - textLeft - padRight;

            if (_wrapped.Length < objectives.Count)
                Array.Resize(ref _wrapped, objectives.Count);

            int height = 34;
            for (int i = 0; i < objectives.Count; i++)
            {
                _wrapped[i] = Ui.Wrap(mono, objectives[i].Text, textWidth);
                height += LineCount(_wrapped[i]) * lineHeight + rowGap;
            }

            _boxWidth = width;
            _boxHeight = height;
        }

        private string[] _wrapped = new string[8];

        private static int LineCount(string text)
        {
            int lines = 1;
            foreach (char c in text)
                if (c == '\n') lines++;
            return lines;
        }
    }
}
