using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Story;

namespace TheLostRobotStory.Scenes
{
    // Base class for every list menu (main menu, pause, options, choices).
    public abstract class MenuScene : Scene
    {
        protected class MenuItem
        {
            public Func<string> Label;
            public Action OnSelect;
            public Action<int> OnAdjust; // left/right (-1 / +1), e.g. volume
            public Func<bool> Enabled;
        }

        protected readonly List<MenuItem> Items = new();
        protected int Selected;
        protected string Title = "";
        protected string Subtitle;
        protected float TitleScale = 2f;
        protected float Time;

        protected void Add(string label, Action onSelect, Func<bool> enabled = null)
        {
            Items.Add(new MenuItem { Label = () => label, OnSelect = onSelect, Enabled = enabled });
        }

        protected void AddDynamic(Func<string> label, Action onSelect, Action<int> onAdjust = null, Func<bool> enabled = null)
        {
            Items.Add(new MenuItem { Label = label, OnSelect = onSelect, OnAdjust = onAdjust, Enabled = enabled });
        }

        protected virtual void OnBack() { }

        private static bool IsEnabled(MenuItem item) => item.Enabled == null || item.Enabled();

        public override void OnEnter()
        {
            Selected = 0;

            if (Items.Count > 0 && !IsEnabled(Items[0]))
                Move(1, playSound: false);
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            Time += (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (Items.Count == 0)
                return;

            if (input.MenuUp())
                Move(-1);

            if (input.MenuDown())
                Move(1);

            MenuItem item = Items[Selected];

            if (item.OnAdjust != null)
            {
                if (input.MenuLeft())
                {
                    item.OnAdjust(-1);
                    AudioManager.Play("ui_move");
                }

                if (input.MenuRight())
                {
                    item.OnAdjust(1);
                    AudioManager.Play("ui_move");
                }
            }

            if (input.Confirm() && item.OnSelect != null && IsEnabled(item))
            {
                AudioManager.Play("ui_select");
                item.OnSelect();
            }
            else if (input.Back())
            {
                OnBack();
            }
        }

        private void Move(int direction, bool playSound = true)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                Selected = (Selected + direction + Items.Count) % Items.Count;

                if (IsEnabled(Items[Selected]))
                    break;
            }

            if (playSound)
                AudioManager.Play("ui_move");
        }

        protected virtual void DrawBackground(SpriteBatch spriteBatch)
        {
            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * 0.86f);
        }

        protected virtual void DrawExtra(SpriteBatch spriteBatch) { }

        // widest menu row as drawn, so panels behind the menu can grow with the language
        protected float ItemsWidth()
        {
            SpriteFont font = Scenes.Font;
            float itemScale = font == Theme.Mono || !Theme.HasHeadingFont ? 1.25f : 1f;
            float widest = 0f;

            foreach (var item in Items)
            {
                string label = item.Label();
                widest = Math.Max(widest, Ui.Measure(font, label, Ui.Fit(font, label, Scenes.ScreenWidth - 200f, itemScale)).X);
            }

            return widest;
        }

        public override void Draw(SpriteBatch spriteBatch)
        {
            SpriteFont font = Scenes.Font;
            float centerX = Scenes.ScreenWidth / 2f;
            float maxWidth = Scenes.ScreenWidth * 0.8f;

            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);

            DrawBackground(spriteBatch);

            float y = Scenes.ScreenHeight * 0.18f;

            if (!string.IsNullOrEmpty(Title))
            {
                // headings use the brand heading font; the pixel fallback needs its old scale
                SpriteFont headingFont = Theme.Heading;
                float scale = Theme.HasHeadingFont ? (TitleScale >= 2f ? 1f : 0.7f) : TitleScale;

                string title = Ui.Wrap(headingFont, Title, maxWidth, scale);
                Ui.TextCentered(spriteBatch, headingFont, title, centerX, y, Theme.Text, scale);
                y += headingFont.MeasureString(Ui.Safe(Loc.T(title))).Y * scale + 12;

                Theme.Divider(spriteBatch, centerX, y - 4, 220, Theme.Accent);
                y += 8;
            }

            if (!string.IsNullOrEmpty(Subtitle))
                Ui.TextCentered(spriteBatch, Theme.Mono, Subtitle, centerX, y, Theme.TextDim);

            float itemY = Scenes.ScreenHeight * 0.45f;
            float itemScale = font == Theme.Mono || !Theme.HasHeadingFont ? 1.25f : 1f;

            for (int i = 0; i < Items.Count; i++)
            {
                bool selected = i == Selected;
                bool enabled = IsEnabled(Items[i]);

                string label = Items[i].Label();

                // long rows (workbench, translations) shrink to fit instead of running off the screen
                float rowScale = Ui.Fit(font, label, Scenes.ScreenWidth - 200f, itemScale);
                Vector2 size = Ui.Measure(font, label, rowScale);
                float rowY = itemY + i * 34;

                if (selected)
                {
                    // highlighted row: raised strip, accent edge and "< >" code brackets
                    Rectangle row = new Rectangle((int)(centerX - size.X / 2f) - 36, (int)rowY - 5, (int)size.X + 72, (int)size.Y + 10);
                    float pulse = 0.75f + 0.25f * (float)Math.Sin(Time * 5f);

                    Theme.Highlight(spriteBatch, row, Theme.Accent, pulse);

                    Ui.Text(spriteBatch, font, "<", new Vector2(row.X + 12, rowY), Theme.AccentLight * pulse, rowScale);
                    Ui.Text(spriteBatch, font, ">", new Vector2(row.Right - 12 - font.MeasureString(">").X * rowScale, rowY), Theme.AccentLight * pulse, rowScale);
                }

                Color color =
                    !enabled ? Theme.TextMuted :
                    selected ? Theme.Text :
                    Theme.TextDim;

                Ui.TextCentered(spriteBatch, font, label, centerX, rowY, color, rowScale);
            }

            DrawExtra(spriteBatch);

            spriteBatch.End();
        }
    }

    // =========================================================
    // MAIN MENU
    // =========================================================

    public class MainMenuScene : MenuScene
    {
        // Single save slot for now. SaveSystem already supports more.
        private const int Slot = 0;

        private SaveData _existingSave;

        public MainMenuScene()
        {
            // title is drawn by DrawExtra (logo or big text)
            Title = "";

            AddDynamic(ContinueLabel, Continue, enabled: () => _existingSave != null);
            Add("New Game", NewGame);
            Add("Options", () => Scenes.Push(new OptionsScene()));
            Add("Quit", () => Scenes.Game.Exit());
        }

        public override void OnEnter()
        {
            _existingSave = SaveSystem.Load(Slot);
            base.OnEnter();
            AudioManager.PlayMusic("menu");
        }

        private string ContinueLabel()
        {
            if (_existingSave == null)
                return "Continue";

            string id = _existingSave.CurrentLevel.Replace(".txt", "");
            string sector = id.StartsWith("level") ? Loc.F("Area {0}", id.Substring(5)) : Loc.T(id == "haven" ? "Haven" : id);
            int minutes = (int)(_existingSave.PlayTimeSeconds / 60);

            return Loc.F("Continue  ({0}, {1} min)", sector, minutes);
        }

        private void Continue()
        {
            if (_existingSave == null)
                return;

            Scenes.ClearAndPush(new GameplayScene(Slot, _existingSave));
        }

        private void NewGame()
        {
            if (_existingSave == null)
            {
                StartNewGame();
                return;
            }

            Scenes.Push(new ChoiceScene(
                "Start over? Your current save will be erased.",
                true,
                new ChoiceOption("Erase and start", StartNewGame),
                new ChoiceOption("Cancel", () => Scenes.Pop())));
        }

        private void StartNewGame()
        {
            SaveSystem.Delete(Slot);

            SaveData save = SaveData.NewGame();

            // the opening pages, each over its own picture
            Scenes.ClearAndPush(new StoryScene(
                StoryData.Instance.Intro,
                new[] { "Chapter/chapter_intro_station", "Chapter/chapter_intro_core", "Chapter/chapter_intro_hidden" },
                manager => manager.ClearAndPush(new GameplayScene(Slot, save))));
        }

        // =====================================================
        // MENU ARTWORK
        // A living scene built from the game's own sprites:
        // parallax factory, R-01 running on the assembly line, M-4
        // keeping up, and a ceiling turret tracking them.
        // Optional overrides: Textures/Menu/background.png, Textures/Menu/title.png
        // =====================================================

        protected override void DrawBackground(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth;
            int h = Scenes.ScreenHeight;

            Ui.Rect(spriteBatch, Scenes.Screen, new Color(10, 12, 18));

            Texture2D custom = TextureManager.Get("Menu/background");

            if (custom != null)
                spriteBatch.Draw(custom, Scenes.Screen, Color.White);
            else if (TextureManager.Get("Menu/menu_far") != null)
                DrawHallScene(spriteBatch, w, h);
            else if (TextureManager.Get("Backgrounds/level1_far") != null)
                DrawMenuScene(spriteBatch, w, h);
            else
                DrawGridFallback(spriteBatch, w, h);

            // brand-tinted shade over the scene, darker at the top for the title
            Ui.Rect(spriteBatch, Scenes.Screen, Theme.Background * 0.25f);
            Ui.Rect(spriteBatch, new Rectangle(0, 0, w, (int)(h * 0.34f)), Theme.Background * 0.55f);

            int panelWidth = (int)MathHelper.Clamp(ItemsWidth() + 110f, 480f, w - 80f);
            Rectangle panel = new Rectangle(w / 2 - panelWidth / 2, (int)(h * 0.45f) - 22, panelWidth, Items.Count * 34 + 38);
            Theme.Panel(spriteBatch, panel, Theme.Accent, 0.88f);
        }

        // =====================================================
        // ASSEMBLY HALL (rendered backdrop)
        // Three tileable layers from Tools/Generators/menu_blender.py scroll at
        // different speeds, the belt at the same speed R-01 runs.
        // =====================================================

        private const float BeltSpeed = 118f;

        private void DrawHallScene(SpriteBatch spriteBatch, int w, int h)
        {
            // the big rendered layers want smooth filtering, the rest of the menu stays crisp
            spriteBatch.End();
            spriteBatch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: Display.Transform);

            DrawScrollingLayer(spriteBatch, TextureManager.Get("Menu/menu_far"), Time * 14f, h);
            DrawDust(spriteBatch, w, h);
            DrawScrollingLayer(spriteBatch, TextureManager.Get("Menu/menu_mid"), Time * 46f, h);
            DrawScrollingLayer(spriteBatch, TextureManager.Get("Menu/menu_front"), Time * BeltSpeed, h);

            // the belt's top edge is 1.23m up a 9m-tall render
            int floorY = (int)(h * (1f - 1.23f / 9f));
            Color lit = new Color(228, 220, 208);

            // ---- R-01 running against the belt
            Texture2D player = TextureManager.Player;
            Vector2 feet = new Vector2(w * 0.26f, floorY + 1);

            if (player != null)
            {
                Shadow(spriteBatch, feet, 56);
                // 10-frame run cycle on the rendered sheet, 6 on the old pixel art
                int runFrames = Math.Min(10, player.Width / (32 * Sprites.ScaleOf(player)));
                int frame = (int)(Time / 0.066f) % runFrames;
                Rectangle source = Sprites.FrameRect(player, frame, 32, 32, 1);
                spriteBatch.Draw(player, new Rectangle((int)feet.X - 48, (int)feet.Y - 96, 96, 96), source, lit);
            }

            // ---- M-4 hovering behind, a little in the dark
            Texture2D m4 = TextureManager.Get("m4");

            if (m4 != null)
            {
                float bob = (float)Math.Sin(Time * 3f) * 8f;
                Rectangle dest = new Rectangle((int)feet.X - 150, (int)(feet.Y - 175 + bob), 78, 78);
                Sprites.DrawFrame(spriteBatch, m4, dest, (int)(Time * 6f) % 4, new Color(200, 195, 190), 26);
            }

            // ---- ceiling turret tracking them
            Texture2D turret = TextureManager.Get("turret");

            if (turret != null)
            {
                int s = Sprites.ScaleOf(turret);
                Vector2 pivot = new Vector2(w * 0.8f, 42);
                Vector2 aim = feet + new Vector2(0, -48) - pivot;
                float angle = (float)Math.Atan2(aim.Y, aim.X);
                float cycle = Time % 3f;
                int headFrame = cycle < 0.08f ? 3 : cycle < 0.22f ? 4 : cycle > 2.2f ? 2 : 1;

                spriteBatch.Draw(turret, new Rectangle((int)pivot.X - 42, 0, 84, 84), Sprites.FrameRect(turret, 0, 28), lit);
                spriteBatch.Draw(turret, pivot, Sprites.FrameRect(turret, headFrame, 28), lit, angle, new Vector2(14 * s, 14 * s), 3f / s, SpriteEffects.None, 0f);

                if (headFrame == 2)
                {
                    float length = aim.Length() - 40f;
                    spriteBatch.Draw(TextureManager.Pixel, pivot, null, Color.Red * 0.35f, angle, new Vector2(0, 0.5f), new Vector2(length, 2), SpriteEffects.None, 0f);
                }
            }

            // ---- low fog over the belt
            for (int i = 0; i < 6; i++)
            {
                float drift = (Time * (12f + i * 5f) + i * 230f) % (w + 400) - 200;
                spriteBatch.Draw(Theme.Glow, new Rectangle((int)drift - 160, floorY - 46 + i * 6, 520, 90), new Color(70, 76, 90) * 0.10f);
            }

            // the power dips now and then
            float flicker = Time % 7.3f;
            if (flicker > 6.9f && flicker < 7.05f || flicker > 7.12f && flicker < 7.18f)
                Ui.Rect(spriteBatch, Scenes.Screen, Color.Black * 0.35f);

            DrawPrecalcStatus(spriteBatch, h);

            spriteBatch.End();
            spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Display.Transform);
        }

        private static void Shadow(SpriteBatch spriteBatch, Vector2 feet, int width) =>
            spriteBatch.Draw(Theme.Glow, new Rectangle((int)feet.X - width / 2, (int)feet.Y - 6, width, 12), Color.Black * 0.6f);

        // dust drifting through the lamp light
        private void DrawDust(SpriteBatch spriteBatch, int w, int h)
        {
            for (int i = 0; i < 70; i++)
            {
                float seed = i * 12.9898f;
                float x = ((seed * 43758.5453f) % 1f) * (w + 200) - Time * (6f + i % 7) * 2f;
                x = ((x % (w + 200)) + w + 200) % (w + 200) - 100;
                float y = ((seed * 7919.31f) % 1f) * h * 0.8f + (float)Math.Sin(Time * 0.6f + i) * 14f;
                float twinkle = 0.35f + 0.65f * (0.5f + 0.5f * (float)Math.Sin(Time * (1.2f + i % 5 * 0.3f) + i));
                int size = 1 + i % 3;
                spriteBatch.Draw(TextureManager.Pixel, new Rectangle((int)x, (int)y, size, size), new Color(255, 214, 160) * (0.22f * twinkle));
            }
        }

        // .kkrieger would show its precalc bar here; so do we, while the 2.5D materials are made
        private static void DrawPrecalcStatus(SpriteBatch spriteBatch, int h)
        {
            if (Render.Renderer25D.Instance == null || !Render.Renderer25D.Instance.Available)
                return;

            string[] areas = { "factory", "tunnels", "haven", "lab", "furnace", "bay", "core" };
            float total = 0;
            foreach (string area in areas)
                total += Render.Materials.Progress(area);
            total /= areas.Length;

            if (total >= 1f)
                return;

            Ui.Text(spriteBatch, Theme.Mono, Loc.F("PRECALCULATING MATERIALS {0}%", (int)(total * 100)), new Vector2(24, h - 34), Theme.TextMuted);
        }

        private void DrawMenuScene(SpriteBatch spriteBatch, int w, int h)
        {
            const int scale = 3;
            int floorY = h - 96;

            // ---- parallax backgrounds (scrolling = R-01 running)
            DrawScrollingLayer(spriteBatch, TextureManager.Get("Backgrounds/level1_far"), Time * 10f, h);
            DrawScrollingLayer(spriteBatch, TextureManager.Get("Backgrounds/level1_near"), Time * 45f, h);

            // ---- assembly line floor
            Texture2D belt = TextureManager.Get("conveyor");
            int tile = 32 * 2;

            for (int x = 0; x < w; x += tile)
            {
                Rectangle dest = new Rectangle(x, floorY, tile, tile);

                if (belt != null)
                    Sprites.DrawFrame(spriteBatch, belt, dest, (int)(Time * 10f) % Sprites.FrameCount(belt, 32), Color.White, 32);
                else
                    Ui.Rect(spriteBatch, dest, new Color(55, 58, 66));
            }

            Ui.Rect(spriteBatch, new Rectangle(0, floorY + tile, w, h - floorY - tile), new Color(14, 15, 20));

            // ---- R-01 running against the belt
            Vector2 playerFeet = new Vector2(w * 0.26f, floorY + 2);
            Texture2D player = TextureManager.Player;

            if (player != null)
            {
                int frame = (int)(Time / 0.08f) % Math.Min(6, player.Width / 32);
                Rectangle source = new Rectangle(frame * 32, 32, 32, 32); // row 1 = run
                Rectangle dest = new Rectangle((int)playerFeet.X - 16 * scale, (int)playerFeet.Y - 32 * scale, 32 * scale, 32 * scale);
                spriteBatch.Draw(player, dest, source, Color.White);
            }

            // ---- M-4 hovering behind
            Texture2D m4 = TextureManager.Get("m4");

            if (m4 != null)
            {
                float bob = (float)Math.Sin(Time * 3f) * 8f;
                Rectangle dest = new Rectangle((int)playerFeet.X - 150, (int)(playerFeet.Y - 175 + bob), 26 * scale, 26 * scale);
                Sprites.DrawFrame(spriteBatch, m4, dest, (int)(Time * 6f) % 4, Color.White, 26);
            }

            // ---- ceiling turret tracking them
            Texture2D turret = TextureManager.Get("turret");

            if (turret != null)
            {
                int size = 28 * scale;
                Vector2 pivot = new Vector2(w * 0.8f, size / 2f);
                Vector2 target = playerFeet + new Vector2(0, -16 * scale);
                Vector2 aim = target - pivot;
                float angle = (float)Math.Atan2(aim.Y, aim.X);

                // fires a "warning shot" every few seconds
                float cycle = Time % 3f;
                int headFrame = cycle < 0.08f ? 3 : cycle < 0.22f ? 4 : cycle > 2.2f ? 2 : 1;

                spriteBatch.Draw(turret, new Rectangle((int)(pivot.X - size / 2f), 0, size, size), Sprites.FrameRect(turret, 0, 28), Color.White);
                spriteBatch.Draw(turret, pivot, Sprites.FrameRect(turret, headFrame, 28), Color.White, angle, new Vector2(14, 14), scale, SpriteEffects.None, 0f);

                // red targeting line while alert
                if (headFrame == 2)
                {
                    float length = aim.Length() - 40f;
                    spriteBatch.Draw(TextureManager.Pixel, pivot, null, Color.Red * 0.35f, angle, new Vector2(0, 0.5f), new Vector2(length, 2), SpriteEffects.None, 0f);
                }
            }
        }

        private static void DrawScrollingLayer(SpriteBatch spriteBatch, Texture2D texture, float scroll, int screenH)
        {
            if (texture == null)
                return;

            float scale = (float)screenH / texture.Height;
            int drawWidth = Math.Max(1, (int)(texture.Width * scale));
            int offset = -(int)(scroll % drawWidth);

            for (int x = offset; x < Display.VirtualWidth; x += drawWidth)
                spriteBatch.Draw(texture, new Rectangle(x, 0, drawWidth + 1, screenH), Color.White);
        }

        private void DrawGridFallback(SpriteBatch spriteBatch, int w, int h)
        {
            int offset = (int)(Time * 20f) % 40;
            Color line = new Color(30, 40, 55);

            for (int x = -40 + offset; x < w; x += 40)
                Ui.Rect(spriteBatch, new Rectangle(x, 0, 1, h), line);

            for (int y = -40 + offset; y < h; y += 40)
                Ui.Rect(spriteBatch, new Rectangle(0, y, w, 1), line);
        }

        protected override void DrawExtra(SpriteBatch spriteBatch)
        {
            int w = Scenes.ScreenWidth;
            int h = Scenes.ScreenHeight;
            SpriteFont font = Scenes.Font;

            Texture2D logo = TextureManager.Get("Menu/title");

            if (logo != null)
            {
                float scale = Math.Min(1f, w * 0.7f / logo.Width) * 2f;
                Rectangle dest = new Rectangle((int)(w / 2f - logo.Width * scale / 2f), (int)(h * 0.06f), (int)(logo.Width * scale), (int)(logo.Height * scale));
                spriteBatch.Draw(logo, dest, Color.White);
            }
            else
            {
                float y = h * 0.09f;
                SpriteFont heading = Theme.Heading;
                float scale = Theme.TitleScale(3f);

                Ui.TextCentered(spriteBatch, heading, "THE LOST ROBOT STORY", w / 2f + 3, y + 3, Color.Black * 0.7f, scale);
                Ui.TextCentered(spriteBatch, heading, "THE LOST ROBOT STORY", w / 2f, y, Theme.Text, scale);

                float under = y + heading.LineSpacing * scale + 10;
                Theme.Divider(spriteBatch, w / 2f, under, 420, Theme.Accent);

                bool flicker = Math.Sin(Time * 13f) > 0.93;
                Ui.TextCentered(spriteBatch, Theme.Mono, "// SIGNAL LOST", w / 2f, under + 12, (flicker ? Theme.Accent : Theme.AccentLight) * 0.95f);
            }

            // studio credit
            Theme.CherryWordmark(spriteBatch, new Vector2(w - 230, h - 34), 14f, 0.85f);

            int endings = Scenes.Game.Settings.EndingsSeen.Count;

            if (endings > 0)
            {
                Ui.Text(spriteBatch, Theme.Mono, Loc.F("EPILOGUES SEEN {0}", endings),
                    new Vector2(20, h - 54), Theme.TextDim);
            }

            // build number, so screenshots in bug reports show which version they came from
            Ui.Text(spriteBatch, Theme.Mono, "v" + GameVersion.Text, new Vector2(20, h - 30), Theme.TextMuted);
        }
    }

    // =========================================================
    // PAUSE
    // =========================================================

    public class PauseScene : MenuScene
    {
        private readonly GameplayScene _game;

        public override bool IsOverlay => true;

        public PauseScene(GameplayScene game)
        {
            _game = game;

            Title = "PAUSED";

            Add("Resume", () => Scenes.Pop());
            Add("Journal", () => _game.OpenJournal());
            Add("Options", () => Scenes.Push(new OptionsScene()));
            Add("Save and quit to menu", () =>
            {
                _game.SaveGame();
                Scenes.ClearAndPush(new MainMenuScene());
            });
            Add("Save and quit to desktop", () =>
            {
                _game.SaveGame();
                Scenes.Game.Exit();
            });
        }

        public override void OnEnter()
        {
            base.OnEnter();
            Subtitle = _game.ObjectiveText();
            AudioManager.SetDucked(true);
        }

        public override void OnExit()
        {
            AudioManager.SetDucked(false);
        }

        protected override void OnBack() => Scenes.Pop();
    }

    // =========================================================
    // OPTIONS
    // =========================================================

    public class OptionsScene : MenuScene
    {
        public override bool IsOverlay => true;

        private GameSettings Settings => Scenes.Game.Settings;

        public OptionsScene()
        {
            Title = "OPTIONS";
            Subtitle = "left / right to change";

            AddDynamic(
                () => Loc.F("Language: {0}", Loc.NameOf(Settings.Language)),
                () => Settings.Language = Loc.Next(Settings.Language),
                dir => Settings.Language = dir < 0 ? PreviousLanguage(Settings.Language) : Loc.Next(Settings.Language));

            AddDynamic(
                () => Loc.F("Music volume: {0}%", (int)Math.Round(Settings.MusicVolume * 100)),
                null,
                dir => Settings.MusicVolume = Math.Clamp(Settings.MusicVolume + dir * 0.1f, 0f, 1f));

            AddDynamic(
                () => Loc.F("Sound volume: {0}%", (int)Math.Round(Settings.SfxVolume * 100)),
                null,
                dir => Settings.SfxVolume = Math.Clamp(Settings.SfxVolume + dir * 0.1f, 0f, 1f));

            AddDynamic(
                () => Loc.F("Fullscreen: {0}", Loc.T(Settings.Fullscreen ? "On" : "Off")),
                () => Settings.Fullscreen = !Settings.Fullscreen,
                dir => Settings.Fullscreen = !Settings.Fullscreen);
            AddDynamic(
                () => Loc.F("Window size: {0}", Settings.WindowSize),
                () => Settings.WindowSize = NextWindowSize(Settings.WindowSize, 1),
                dir => Settings.WindowSize = NextWindowSize(Settings.WindowSize, dir));
            AddDynamic(
                () => Loc.F("Graphics: {0}", Loc.T(Settings.Graphics)),
                () => Settings.Graphics = NextGraphics(Settings.Graphics, 1),
                dir => Settings.Graphics = NextGraphics(Settings.Graphics, dir));
            AddDynamic(
                () => Loc.F("Screen effects: {0}", Loc.T(Settings.ScreenEffects ? "On" : "Off")),
                () => Settings.ScreenEffects = !Settings.ScreenEffects,
                dir => Settings.ScreenEffects = !Settings.ScreenEffects);

            Add("Back", Close);
        }

        public override void Update(GameTime gameTime, InputManager input)
        {
            base.Update(gameTime, input);

            // apply live so the player hears the volume change
            Scenes.Game.ApplySettings(Settings);
        }

        protected override void OnBack() => Close();

        private static readonly string[] GraphicsLevels = { "Classic", "Low", "Medium", "High" };

        private static string PreviousLanguage(string code)
        {
            string previous = code;
            // walking forward round the list lands on the one before
            for (int i = 0; i < Loc.Languages.Length - 1; i++)
                previous = Loc.Next(previous);
            return previous;
        }

        private static string NextWindowSize(string current, int direction)
        {
            string[] sizes = Array.ConvertAll(Display.WindowSizes, p => $"{p.X}x{p.Y}");
            int i = Array.IndexOf(sizes, current);
            if (i < 0) i = 0;
            return sizes[(i + (direction < 0 ? -1 : 1) + sizes.Length) % sizes.Length];
        }

        private static string NextGraphics(string current, int direction)
        {
            int i = Array.IndexOf(GraphicsLevels, current);
            if (i < 0) i = 2;
            return GraphicsLevels[(i + (direction < 0 ? -1 : 1) + GraphicsLevels.Length) % GraphicsLevels.Length];
        }

        private void Close()
        {
            SaveSystem.SaveSettings(Settings);
            Scenes.Pop();
        }
    }

    // =========================================================
    // CHOICE (confirmations + the ending decision)
    // =========================================================

    public record ChoiceOption(string Label, Action OnSelect);

    public class ChoiceScene : MenuScene
    {
        private readonly bool _allowBack;

        public override bool IsOverlay => true;

        public ChoiceScene(string prompt, bool allowBack, params ChoiceOption[] options)
        {
            Title = prompt;
            TitleScale = 1.25f;
            _allowBack = allowBack;

            foreach (ChoiceOption option in options)
                Add(option.Label, option.OnSelect);
        }

        protected override void OnBack()
        {
            if (_allowBack)
                Scenes.Pop();
        }
    }
}
