using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Story;

namespace TheLostRobotStory.Scenes
{
    // Quest journal (TAB or from the pause menu): active quests on the left,
    // details of the selected one on the right, R-01's stats along the bottom.
    public class JournalScene : Scene
    {
        private readonly QuestTracker _tracker;
        private readonly SaveData _save;
        private int _selected;
        private float _time;

        public override bool IsOverlay => true;

        // tracked: id of the quest the waypoint follows; onTrack sets a new one
        private string _tracked;
        private readonly Action<string> _onTrack;

        public JournalScene(QuestTracker tracker, SaveData save, string tracked, Action<string> onTrack)
        {
            _tracker = tracker;
            _save = save;
            _tracked = tracked;
            _onTrack = onTrack;
        }

        private List<QuestDef> Entries =>
            _tracker.Active.Select(a => a.Def).Concat(_tracker.Finished).ToList();

        public override void OnEnter() => AudioManager.SetDucked(true);
        public override void OnExit() => AudioManager.SetDucked(false);

        public override void Update(GameTime gameTime, InputManager input)
        {
            _time += (float)gameTime.ElapsedGameTime.TotalSeconds;
            List<QuestDef> entries = Entries;

            if (input.Back() || input.JournalPressed())
            {
                Scenes.Pop();
                return;
            }

            if (entries.Count == 0)
                return;

            if (input.MenuUp()) { _selected = (_selected + entries.Count - 1) % entries.Count; AudioManager.Play("ui_move"); }
            if (input.MenuDown()) { _selected = (_selected + 1) % entries.Count; AudioManager.Play("ui_move"); }

            _selected = Math.Clamp(_selected, 0, entries.Count - 1);

            // track the selected quest with the waypoint arrow
            if (input.Confirm() && _save.Quests.TryGetValue(entries[_selected].Id, out QuestState s) && s.Status == QuestStatus.Active)
            {
                _tracked = entries[_selected].Id;
                _onTrack?.Invoke(_tracked);
                AudioManager.Play("ui_select");
            }
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth, h = Scenes.ScreenHeight;
            Rectangle panel = new Rectangle(60, 50, w - 120, h - 100);
            SpriteFont font = Scenes.Font;
            SpriteFont mono = Theme.Mono;
            List<QuestDef> entries = Entries;

            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * 0.86f);
            Theme.Panel(spriteBatch, panel, Theme.Accent, 0.97f);

            Ui.Text(spriteBatch, Theme.Heading, "JOURNAL", new Vector2(panel.X + 28, panel.Y + 18), Theme.Text, Theme.TitleScale(2f));
            Theme.Divider(spriteBatch, panel.X + 140, panel.Y + 70, 220, Theme.Accent);

            // ---- list
            int listX = panel.X + 28, listY = panel.Y + 92;
            int split = panel.X + (int)(panel.Width * 0.38f);

            if (entries.Count == 0)
                Ui.Text(spriteBatch, mono, Ui.WrapCached(mono, "No jobs yet. Talk to the machines in Haven.", split - listX - 20), new Vector2(listX, listY), Theme.TextDim);

            for (int i = 0; i < entries.Count; i++)
            {
                QuestDef q = entries[i];
                bool done = _save.Quests[q.Id].Status == QuestStatus.Done;
                bool selected = i == _selected;
                int y = listY + i * 30;

                if (selected)
                {
                    Theme.Highlight(spriteBatch, new Rectangle(listX - 10, y - 4, split - listX - 10, 26), Theme.Accent);
                }

                string mark = done ? "[x]" : q.Id == _tracked ? "[>]" : "[ ]";
                Ui.Text(spriteBatch, mono, mark, new Vector2(listX, y), done ? Theme.Positive : Theme.AccentLight);
                Ui.Text(spriteBatch, font, q.Title, new Vector2(listX + 40, y - 1), done ? Theme.TextMuted : Theme.Text, Ui.Fit(font, q.Title, split - listX - 60));
            }

            Ui.Rect(spriteBatch, new Rectangle(split, panel.Y + 92, 1, panel.Height - 170), Theme.Line);

            // ---- details
            if (entries.Count > 0)
            {
                QuestDef q = entries[Math.Clamp(_selected, 0, entries.Count - 1)];
                QuestState state = _save.Quests[q.Id];
                int dx = split + 28, dy = panel.Y + 92;
                int width = panel.Right - dx - 28;

                Ui.Text(spriteBatch, font, q.Title, new Vector2(dx, dy), Theme.Text, Ui.Fit(font, q.Title, width));

                NpcDef giver = QuestBook.GetNpc(q.Giver);
                if (giver != null)
                    Ui.Text(spriteBatch, mono, Loc.F("FROM {0}", giver.Name), new Vector2(dx, dy + 26), LevelInfo.ParseColor(giver.Color, Theme.Warning));

                string description = Ui.WrapCached(font, q.Description, width);
                Ui.Text(spriteBatch, font, description, new Vector2(dx, dy + 56), Theme.TextDim);

                int stepY = dy + 70 + (int)font.MeasureString(description).Y;

                for (int i = 0; i < q.Steps.Count; i++)
                {
                    bool done = state.Status == QuestStatus.Done || i < state.Step;
                    bool current = !done && i == state.Step;

                    // future steps stay hidden so quests can surprise
                    if (!done && !current)
                        break;

                    string text = current ? _tracker.StepText(q, q.Steps[i], state) : q.Steps[i].Text;
                    Ui.Text(spriteBatch, mono, done ? "[x]" : "[ ]", new Vector2(dx, stepY), done ? Theme.Positive : Theme.AccentLight);
                    // long steps wrap under themselves instead of running out of the panel
                    string wrapped = Ui.WrapCached(font, text, width - 36);
                    Ui.Text(spriteBatch, font, wrapped, new Vector2(dx + 36, stepY - 1), done ? Theme.TextMuted : Theme.Text);
                    stepY += (int)font.MeasureString(wrapped).Y + 6;
                }

                if (state.Status == QuestStatus.Done)
                    Ui.Text(spriteBatch, mono, "COMPLETE", new Vector2(dx, stepY + 8), Theme.Positive);
                else if (q.Id != _tracked)
                    Ui.Text(spriteBatch, mono, "[ENTER] TRACK THIS JOB", new Vector2(dx, stepY + 8), Theme.TextMuted);
            }

            // ---- stats strip
            int sy = panel.Bottom - 56;
            Ui.Rect(spriteBatch, new Rectangle(panel.X + 1, sy - 10, panel.Width - 2, 1), Theme.Line);

            string stats =
                Loc.F("SCRAP {0}     MACHINES FREED {1}     ", _save.Scrap, _save.MachinesFreed) +
                Loc.F("LOGS {0}     DATA {1}", _save.ReadLogs.Count, _save.CollectedItems.Count(k => k.StartsWith("frag:")));

            Ui.Text(spriteBatch, mono, stats, new Vector2(panel.X + 28, sy + 4), Theme.TextDim);
            Ui.Text(spriteBatch, mono, "TAB / ESC close", new Vector2(panel.Right - 28 - Ui.Measure(mono, "TAB / ESC close").X, sy + 4), Theme.TextMuted);

            spriteBatch.End();
        }
    }
}
