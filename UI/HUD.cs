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
            int cellsWidth = player.MaxHealth * 19;
            int cardWidth = Math.Max(330, 92 + cellsWidth + 16);
            Rectangle card = new Rectangle(14, 12, cardWidth, rebootsLeft >= 0 ? 100 : 78);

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
            string state = player.Condition switch { 0 => "ONLINE", 1 => "DAMAGED", _ => "CRITICAL" };
            Color stateColor = player.Condition switch { 0 => Theme.Positive * 0.8f, 1 => Theme.Warning, _ => Theme.AccentLight };
            Ui.Text(spriteBatch, mono, state, new Vector2(textX + 52, card.Y + 10), stateColor);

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

            Ui.Text(spriteBatch, mono, UpgradeName(player.EvolutionStage), new Vector2(textX, card.Y + 50), Theme.TextDim);

            // reboots: spare respawns before the area restarts, drawn as little batteries
            if (rebootsLeft >= 0)
            {
                Ui.Rect(spriteBatch, new Rectangle(card.X + 14, card.Y + 76, card.Width - 28, 1), Theme.Line);
                Ui.Text(spriteBatch, mono, "REBOOTS", new Vector2(card.X + 14, card.Y + 80), Theme.TextMuted);

                for (int i = 0; i < maxReboots; i++)
                {
                    Rectangle cell = new Rectangle(card.X + 100 + i * 22, card.Y + 83, 15, 9);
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

            const int width = 360;
            int lineHeight = Math.Max(20, mono.LineSpacing + 6);
            Rectangle box = new Rectangle(screenWidth - width - 14, 12, width, 34 + objectives.Count * lineHeight);

            Theme.Panel(spriteBatch, box, Theme.AccentLight);
            Ui.Text(spriteBatch, mono, "// OBJECTIVES", new Vector2(box.X + 14, box.Y + 8), Theme.AccentLight);

            for (int i = 0; i < objectives.Count; i++)
            {
                var (text, done) = objectives[i];
                int rowY = box.Y + 30 + i * lineHeight;

                // checkbox
                Rectangle check = new Rectangle(box.X + 14, rowY + 3, 10, 10);
                Ui.Border(spriteBatch, check, done ? Theme.Positive : Theme.TextDim, 1);

                if (done)
                {
                    Ui.Line(spriteBatch, new Vector2(check.X + 2, check.Y + 5), new Vector2(check.X + 4, check.Y + 8), Theme.Positive, 2f);
                    Ui.Line(spriteBatch, new Vector2(check.X + 4, check.Y + 8), new Vector2(check.X + 9, check.Y + 1), Theme.Positive, 2f);
                }

                Ui.Text(spriteBatch, mono, text, new Vector2(box.X + 32, rowY), done ? Theme.TextMuted : Theme.Text);
            }
        }
    }
}
