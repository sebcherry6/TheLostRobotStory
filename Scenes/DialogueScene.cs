using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Story;

namespace TheLostRobotStory.Scenes
{
    // Bottom-of-screen dialogue box with typewriter text.
    // Pauses gameplay underneath while it is open.
    // Lines may carry an Action that runs when the line appears;
    // lines with an action but no text are executed and skipped.
    public class DialogueScene : Scene
    {
        private const float CharsPerSecond = 45f;

        private readonly List<DialogueLine> _lines;
        private readonly Action _onFinished;
        private readonly Action<DialogueLine> _onLineStart;

        // called every frame while open (story moments animate the camera, letterbox...)
        private readonly Action<float> _onTick;

        // called when the player picks an answer on a line with choices
        private readonly Action<DialogueChoice> _onChoice;
        private int _choice;

        private int _index;
        private float _visibleChars;
        private float _time;
        private string _wrapped = "";
        private bool _finished;

        public override bool IsOverlay => true;

        public DialogueScene(IEnumerable<DialogueLine> lines, Action onFinished = null, Action<DialogueLine> onLineStart = null, Action<float> onTick = null, Action<DialogueChoice> onChoice = null)
        {
            _onChoice = onChoice;
            _lines = lines?.ToList() ?? new List<DialogueLine>();
            _onFinished = onFinished;
            _onLineStart = onLineStart;
            _onTick = onTick;
        }

        private DialogueLine Current => _lines[_index];

        private bool HasChoices => _index < _lines.Count && Current.Choices != null && Current.Choices.Count > 0;

        // number of lines in the current (wrapped) text, so the box can grow for long translations
        private int _textLines = 1;

        // the box grows to fit the text and the answers on a line with choices
        private Rectangle Box
        {
            get
            {
                int extra = HasChoices ? Current.Choices.Count * 26 + 8 : 0;
                int height = Math.Max(140, 40 + _textLines * Scenes.Font.LineSpacing + 36) + extra;
                return new Rectangle(40, Scenes.ScreenHeight - 30 - height, Scenes.ScreenWidth - 80, height);
            }
        }

        public override void OnEnter()
        {
            _index = 0;
            PrepareLine();
        }

        // runs actions, skips text-less lines, finishes when out of lines
        private void PrepareLine()
        {
            while (_index < _lines.Count)
            {
                _onLineStart?.Invoke(Current);

                if (!string.IsNullOrEmpty(Current.Text))
                {
                    _visibleChars = 0;
                    _choice = 0;
                    _wrapped = Ui.Wrap(Scenes.Font, Current.Text, Box.Width - 40);
                    _textLines = 1;
                    foreach (char c in _wrapped)
                        if (c == '\n') _textLines++;

                    if (Current.Speaker == "THE CORE")
                        AudioManager.Play("nexus_blip", 0.6f);
                    else if (Current.Speaker == "M-4")
                        AudioManager.Play("m4_talk", 0.6f);

                    return;
                }

                _index++;
            }

            Finish();
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            if (_finished || _index >= _lines.Count)
                return;

            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            _time += dt;

            _onTick?.Invoke(dt);

            int before = (int)_visibleChars;
            _visibleChars = Math.Min(_visibleChars + CharsPerSecond * dt, _wrapped.Length);
            int after = (int)_visibleChars;

            // typing blip every few characters
            if (after > before && after % 3 == 0 && after < _wrapped.Length)
            {
                AudioManager.Play(IsCore ? "nexus_blip" : "text_blip", 0.35f, 0.15f);
            }

            // answers: up/down to pick, confirm to choose
            if (HasChoices && _visibleChars >= _wrapped.Length)
            {
                if (input.MenuUp())
                {
                    _choice = (_choice + Current.Choices.Count - 1) % Current.Choices.Count;
                    AudioManager.Play("ui_move");
                }

                if (input.MenuDown())
                {
                    _choice = (_choice + 1) % Current.Choices.Count;
                    AudioManager.Play("ui_move");
                }

                if (input.Confirm() || input.InteractPressed())
                {
                    DialogueChoice picked = Current.Choices[_choice];
                    AudioManager.Play("ui_select");

                    _index++;
                    _onChoice?.Invoke(picked);
                    PrepareLine();
                }

                return;
            }

            if (input.Confirm() || input.InteractPressed())
            {
                if (_visibleChars < _wrapped.Length)
                {
                    _visibleChars = _wrapped.Length; // finish the line instantly
                }
                else
                {
                    _index++;
                    PrepareLine();
                }
            }
        }

        private bool IsCore => _index < _lines.Count && Current.Speaker == "THE CORE";

        private void Finish()
        {
            if (_finished)
                return;

            _finished = true;
            Scenes.Pop();
            _onFinished?.Invoke();
        }

        public static Color SpeakerColor(string speaker)
        {
            switch (speaker)
            {
                case "R-01": return Theme.Info;
                case "THE CORE": return Theme.Accent;
                case "M-4": return Theme.Warning;
                case "WARDEN-7": return new Color(255, 120, 70);
                case "SYSTEM": return Theme.Positive;
                case "ALERT": return new Color(255, 70, 70);
                case "DATA": return Color.MediumPurple;
                case "": return Theme.TextDim;
                default:
                    // Haven NPCs use their own colour from quests.json
                    foreach (NpcDef npc in QuestBook.Npcs.Values)
                    {
                        if (npc.Name == speaker)
                            return LevelInfo.ParseColor(npc.Color, Theme.Warning);
                    }

                    return new Color(255, 160, 90); // terminal logs / people
            }
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            if (_finished || _index >= _lines.Count)
                return;

            SpriteFont font = Scenes.Font;
            Rectangle box = Box;
            Color color = SpeakerColor(Current.Speaker);

            string visible = _wrapped.Substring(0, Math.Min((int)_visibleChars, _wrapped.Length));
            Vector2 textPos = new Vector2(box.X + 20, box.Y + 40);
            Color textColor = Theme.Text;

            // THE CORE "glitches": jitter + corrupted characters on some frames
            if (IsCore)
            {
                Random glitch = new Random((int)(_time * 12f));

                if (glitch.Next(6) == 0)
                    textPos.X += glitch.Next(-3, 4);

                if (visible.Length > 4 && glitch.Next(4) == 0)
                {
                    char[] chars = visible.ToCharArray();
                    int i = glitch.Next(chars.Length);

                    if (chars[i] != '\n' && chars[i] != ' ')
                        chars[i] = "#%&$"[glitch.Next(4)];

                    visible = new string(chars);
                }
            }

            // alerts flash
            if (Current.Speaker == "ALERT")
                textColor = (int)(_time * 4) % 2 == 0 ? Theme.AccentLight : Theme.Text;

            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            Theme.Panel(spriteBatch, box, color, 0.95f);

            // speaker tag: mono, in the speaker's colour, with a short underline
            if (!string.IsNullOrEmpty(Current.Speaker))
            {
                Ui.Text(spriteBatch, Theme.Mono, Current.Speaker, new Vector2(box.X + 20, box.Y + 12), color);
                Vector2 tag = Theme.Mono.MeasureString(Ui.Safe(Loc.T(Current.Speaker)));
                Ui.Rect(spriteBatch, new Rectangle(box.X + 20, box.Y + 14 + (int)tag.Y, (int)tag.X, 1), color * 0.5f);
            }

            Ui.Text(spriteBatch, font, visible, textPos, textColor);

            if (HasChoices && _visibleChars >= _wrapped.Length)
            {
                // answers listed under the text, the picked one with the < > brackets
                float y = box.Bottom - 14 - Current.Choices.Count * 26;

                for (int i = 0; i < Current.Choices.Count; i++)
                {
                    bool selected = i == _choice;
                    Vector2 at = new Vector2(box.X + 40, y + i * 26);

                    if (selected)
                    {
                        Vector2 size = font.MeasureString(Ui.Safe(Loc.T(Current.Choices[i].Text)));
                        Theme.Highlight(spriteBatch, new Rectangle((int)at.X - 22, (int)at.Y - 3, (int)size.X + 44, (int)size.Y + 6), color);
                        Ui.Text(spriteBatch, font, ">", new Vector2(at.X - 16, at.Y), Theme.AccentLight);
                    }

                    Ui.Text(spriteBatch, font, Current.Choices[i].Text, at, selected ? Theme.Text : Theme.TextDim);
                }
            }
            else if (_visibleChars >= _wrapped.Length && (int)(_time * 2) % 2 == 0)
            {
                float next = Ui.Measure(Theme.Mono, "[E] NEXT >").X;
                Ui.Text(spriteBatch, Theme.Mono, "[E] NEXT >", new Vector2(box.Right - 20 - next, box.Bottom - 28), Theme.AccentLight);
            }

            spriteBatch.End();
        }
    }

    // =========================================================
    // CHAPTER CARD: "CHAPTER 2 / BELOW THE SURFACE" when a level begins
    // =========================================================

    public class ChapterCardScene : Scene
    {
        private const float Duration = 4.5f;

        private readonly string _chapter;
        private readonly string _title;
        private readonly string _area;
        private readonly string _goal;
        private readonly Texture2D _picture;
        private float _time;
        private bool _closing;

        public override bool IsOverlay => true;

        // picture: texture name for the background (Chapter/chapter_ch_<level>), null for none
        public ChapterCardScene(string chapter, string title, string area, string goal, string picture = null)
        {
            _chapter = chapter ?? "";
            _title = title ?? "";
            _area = area ?? "";
            _goal = goal ?? "";
            _picture = string.IsNullOrEmpty(picture) ? null : TextureManager.Get(picture);
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            _time += (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (!_closing && (_time > Duration || (_time > 0.6f && (input.Confirm() || input.Back()))))
            {
                _closing = true;
                _time = Math.Max(_time, Duration);
            }

            if (_closing && _time > Duration + 0.6f)
                Scenes.Pop();
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth;
            int h = Scenes.ScreenHeight;
            SpriteFont font = Scenes.Font;

            float fadeIn = MathHelper.Clamp(_time / 0.8f, 0f, 1f);
            float fadeOut = _time > Duration ? 1f - MathHelper.Clamp((_time - Duration) / 0.6f, 0f, 1f) : 1f;
            float text = fadeIn * fadeOut;

            spriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * fadeOut);

            // the chapter's picture behind the title, pushed in slowly and darkened in the middle
            if (_picture != null)
            {
                StoryScene.DrawCover(spriteBatch, _picture, w, h, _time, fadeOut, 0.5f);
                Ui.Rect(spriteBatch, new Rectangle(0, (int)(h * 0.26f), w, (int)(h * 0.46f)), Theme.Background * (0.62f * fadeOut));
                spriteBatch.Draw(Theme.Vignette, Scenes.Screen, Color.White * fadeOut);
            }

            // thin line that grows under the title
            int lineWidth = (int)(w * 0.4f * MathHelper.Clamp(_time / 1.2f, 0f, 1f));
            Theme.Divider(spriteBatch, w / 2f, h * 0.52f, lineWidth, Theme.Accent * fadeOut);

            Ui.TextCentered(spriteBatch, Theme.Mono, "// " + _chapter, w / 2f, h * 0.32f, Theme.AccentLight * text, 1.25f);
            // long titles in some languages shrink a bit rather than run off the screen
            float titleScale = Ui.Fit(Theme.Heading, _title, w - 120, Theme.TitleScale(3f));
            Ui.TextCentered(spriteBatch, Theme.Heading, _title, w / 2f, h * 0.38f, Theme.Text * text, titleScale);
            Ui.TextCentered(spriteBatch, Theme.Mono, _area, w / 2f, h * 0.56f, Theme.TextDim * text, Ui.Fit(Theme.Mono, _area, w - 120));

            float goalAlpha = MathHelper.Clamp((_time - 1.2f) / 0.8f, 0f, 1f) * fadeOut;
            Ui.TextCentered(spriteBatch, font, Ui.WrapCached(font, _goal, w * 0.7f), w / 2f, h * 0.64f, Theme.Text * goalAlpha);

            spriteBatch.End();
        }
    }

    // =========================================================
    // FULL SCREEN STORY PAGES (intro, endings, credits)
    // =========================================================

    public class StoryScene : Scene
    {
        private const float CharsPerSecond = 35f;

        private readonly List<string> _pages;
        private readonly List<string> _backgrounds;
        private readonly Action<SceneManager> _onFinished;

        // background picture fading from the previous page's
        private Texture2D _background, _previousBackground;
        private float _pageTime;

        private int _page;
        private float _visibleChars;
        private float _time;
        private string _wrapped = "";
        private bool _finished;

        public StoryScene(IEnumerable<string> pages, Action<SceneManager> onFinished)
            : this(pages, null, onFinished)
        {
        }

        // backgrounds: one texture name per page (null or missing = keep the previous picture)
        public StoryScene(IEnumerable<string> pages, IEnumerable<string> backgrounds, Action<SceneManager> onFinished)
        {
            _pages = pages?.ToList() ?? new List<string>();

            if (_pages.Count == 0)
                _pages.Add("");

            _backgrounds = backgrounds?.ToList() ?? new List<string>();
            _onFinished = onFinished;
        }

        public override void OnEnter()
        {
            PreparePage();
        }

        private void PreparePage()
        {
            _visibleChars = 0;

            string name = _page < _backgrounds.Count ? _backgrounds[_page] : null;
            Texture2D next = string.IsNullOrEmpty(name) ? _background : TextureManager.Get(name);

            if (next != _background)
            {
                _previousBackground = _background;
                _background = next;
                _pageTime = 0f;
            }

            _wrapped = Ui.Wrap(Scenes.Font, _pages[_page], Scenes.ScreenWidth * 0.7f, 1.25f);
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
            _time += dt;
            _pageTime += dt;

            int before = (int)_visibleChars;
            _visibleChars = Math.Min(_visibleChars + CharsPerSecond * dt, _wrapped.Length);

            if ((int)_visibleChars > before && (int)_visibleChars % 3 == 0)
                AudioManager.Play("text_blip", 0.25f, 0.1f);

            if (input.Back())
            {
                Finish(); // skip everything
                return;
            }

            if (input.Confirm())
            {
                if (_visibleChars < _wrapped.Length)
                {
                    _visibleChars = _wrapped.Length;
                }
                else if (_page + 1 < _pages.Count)
                {
                    _page++;
                    PreparePage();
                }
                else
                {
                    Finish();
                }
            }
        }

        private void Finish()
        {
            if (_finished)
                return;

            _finished = true;
            _onFinished?.Invoke(Scenes);
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            SpriteFont font = Scenes.Font;

            spriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: Display.Transform);

            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background);
            DrawBackground(spriteBatch);

            spriteBatch.End();
            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            string visible = _wrapped.Substring(0, (int)_visibleChars);

            // blinking terminal cursor
            if ((int)(_time * 3) % 2 == 0)
                visible += "_";

            // thin accent rule on the left of the text block, like a code gutter
            int left = (int)(Scenes.ScreenWidth * 0.15f);
            Ui.Rect(spriteBatch, new Rectangle(left - 22, (int)(Scenes.ScreenHeight * 0.3f), 2, (int)(Scenes.ScreenHeight * 0.36f)), Theme.Accent * 0.7f);

            Ui.Text(
                spriteBatch,
                font,
                visible,
                new Vector2(left, Scenes.ScreenHeight * 0.3f),
                Theme.Text,
                1.25f);

            // page dots
            for (int i = 0; i < _pages.Count; i++)
            {
                Ui.Rect(spriteBatch, new Rectangle(left + i * 14, Scenes.ScreenHeight - 34, 8, 3), i == _page ? Theme.Accent : Theme.Line);
            }

            Ui.Text(
                spriteBatch,
                Theme.Mono,
                "[ENTER] CONTINUE    [ESC] SKIP",
                new Vector2(Scenes.ScreenWidth - 40 - Ui.Measure(Theme.Mono, "[ENTER] CONTINUE    [ESC] SKIP").X, Scenes.ScreenHeight - 40),
                Theme.TextMuted);

            spriteBatch.End();
        }

        // the picture behind the text: slow push-in, cross-fade between pages, and darkened
        // on the left where the text sits
        private void DrawBackground(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth, h = Scenes.ScreenHeight;
            float fadeIn = MathHelper.Clamp(_pageTime / 1.2f, 0f, 1f);

            if (_previousBackground != null && fadeIn < 1f)
                DrawPicture(spriteBatch, _previousBackground, 12f + _pageTime, 1f - fadeIn);

            if (_background != null)
                DrawPicture(spriteBatch, _background, _pageTime, fadeIn);

            if (_background == null && _previousBackground == null)
                return;

            // text side darker, a little darker along the bottom for the page dots
            const int bands = 16;
            for (int i = 0; i < bands; i++)
            {
                float t = i / (float)(bands - 1);
                float shade = MathHelper.Lerp(0.82f, 0.25f, MathHelper.Clamp(t * 1.3f, 0f, 1f));
                Ui.Rect(spriteBatch, new Rectangle(w * i / bands, 0, w / bands + 1, h), Theme.Background * shade);
            }

            Ui.Rect(spriteBatch, new Rectangle(0, h - 60, w, 60), Theme.Background * 0.5f);
            spriteBatch.Draw(Theme.Vignette, Scenes.Screen, Color.White);
        }

        private void DrawPicture(SpriteBatch spriteBatch, Texture2D picture, float time, float alpha) =>
            DrawCover(spriteBatch, picture, Scenes.ScreenWidth, Scenes.ScreenHeight, time, alpha, 0.65f);

        // fill the screen with a picture, pushing in very slowly; anchorX picks which side it pushes towards
        public static void DrawCover(SpriteBatch spriteBatch, Texture2D picture, int w, int h, float time, float alpha, float anchorX)
        {
            float cover = Math.Max(w / (float)picture.Width, h / (float)picture.Height);
            float zoom = cover * (1.02f + Math.Min(time, 20f) * 0.004f);
            Vector2 size = new Vector2(picture.Width, picture.Height) * zoom;
            Vector2 at = new Vector2((w - size.X) * anchorX, (h - size.Y) * 0.5f);

            spriteBatch.Draw(picture, new Rectangle((int)at.X, (int)at.Y, (int)size.X, (int)size.Y), Color.White * alpha);
        }
    }
}
