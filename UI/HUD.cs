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

            // ---------- status card
            int pipsWidth = player.MaxHealth * 18;
            int cardWidth = Math.Max(280, 96 + pipsWidth);
            Rectangle card = new Rectangle(14, 12, cardWidth, rebootsLeft >= 0 ? 86 : 62);

            Theme.Panel(spriteBatch, card, Theme.Accent);

            Ui.Text(spriteBatch, mono, "R-01", new Vector2(card.X + 14, card.Y + 10), Theme.Text);

            // health: filled accent pips, the last one pulses when it's all you have left
            for (int i = 0; i < player.MaxHealth; i++)
            {
                Rectangle pip = new Rectangle(card.X + 70 + i * 18, card.Y + 12, 12, 12);
                bool full = i < player.Health;
                Color color = full ? Theme.Accent : Theme.Line;

                if (full && player.Health == 1)
                    color *= 0.6f + 0.4f * (float)Math.Sin(time * 10f);

                Ui.Rect(spriteBatch, pip, color);

                if (full)
                    Ui.Rect(spriteBatch, new Rectangle(pip.X + 2, pip.Y + 2, 4, 3), Theme.AccentLight);
            }

            Ui.Text(spriteBatch, mono, UpgradeName(player.EvolutionStage), new Vector2(card.X + 14, card.Y + 36), Theme.TextDim);

            // reboots: spare respawns before the area restarts
            if (rebootsLeft >= 0)
            {
                Ui.Text(spriteBatch, mono, "REBOOTS", new Vector2(card.X + 14, card.Y + 60), Theme.TextMuted);

                for (int i = 0; i < maxReboots; i++)
                {
                    Rectangle cell = new Rectangle(card.X + 100 + i * 20, card.Y + 62, 14, 10);
                    Color color = i < rebootsLeft ? Theme.Positive : Theme.Line;

                    Ui.Rect(spriteBatch, cell, color);
                    Ui.Rect(spriteBatch, new Rectangle(cell.Right, cell.Y + 3, 2, 4), color);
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
                    Ui.Rect(spriteBatch, new Rectangle(check.X + 2, check.Y + 2, 6, 6), Theme.Positive);

                Ui.Text(spriteBatch, mono, text, new Vector2(box.X + 32, rowY), done ? Theme.TextMuted : Theme.Text);
            }
        }
    }
}
