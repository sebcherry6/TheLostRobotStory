using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Render;
using TheLostRobotStory.Scenes;
using TheLostRobotStory.Story;

namespace TheLostRobotStory
{
    // Game1 is now only the "host": it loads shared resources and runs
    // the scene stack. Gameplay code moved to Scenes/GameplayScene.cs.
    public class Game1 : Game
    {
        public static readonly Color BackgroundColor = Theme.Background;

        private readonly GraphicsDeviceManager _graphics;
        private SpriteBatch _spriteBatch;
        private InputManager _input;
        private SceneManager _scenes;

        public GameSettings Settings { get; private set; } = new GameSettings();

        public Game1()
        {
            _graphics = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = 1280,
                PreferredBackBufferHeight = 720,

                // the 2.5D renderer needs several render targets at once and half-float light buffers
                GraphicsProfile = GraphicsProfile.HiDef
            };

            Content.RootDirectory = "Content";
            IsMouseVisible = false;
        }

        protected override void Initialize()
        {
            Window.Title = "The Lost Robot Story";
            _input = new InputManager();
            base.Initialize();
        }

        protected override void LoadContent()
        {
            _spriteBatch = new SpriteBatch(GraphicsDevice);

            TextureManager.Load(Content, GraphicsDevice);
            Renderer25D.Initialize(GraphicsDevice, Content);
            AudioManager.Initialize(Content);
            AudioManager.Preload();
            StoryData.Load();
            QuestBook.Load();
            LevelDatabase.Load();

            ApplySettings(SaveSystem.LoadSettings());

            // start making every area's materials in the background while the menu is up
            // (only slow the very first time, after that they come from the cache)
            if (Renderer25D.Instance.Available)
                foreach (string area in new[] { "factory", "tunnels", "haven", "lab", "furnace", "bay", "core" })
                    Materials.Prepare(area);

            // UIFont is the fallback; the WebCherry fonts are picked up once they're in Content/Fonts
            SpriteFont fallback = Content.Load<SpriteFont>("UIFont");
            SpriteFont body = TryLoadFont("Fonts/Body") ?? fallback;

            Theme.Initialize(GraphicsDevice, body, TryLoadFont("Fonts/Heading"), TryLoadFont("Fonts/Mono"));

            _scenes = new SceneManager(this, body);
            _scenes.Push(new SplashScene());
        }

        private SpriteFont TryLoadFont(string asset)
        {
            try
            {
                return Content.Load<SpriteFont>(asset);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public void ApplySettings(GameSettings settings)
        {
            Settings = settings;

            AudioManager.SetVolumes(settings.MusicVolume, settings.SfxVolume);

            if (Renderer25D.Instance != null)
            {
                GraphicsQuality quality = System.Enum.TryParse(settings.Graphics, out GraphicsQuality q) ? q : GraphicsQuality.Medium;
                Renderer25D.Instance.Quality = quality;
                Materials.TextureSize = quality == GraphicsQuality.High ? 512 : 256;
            }

            if (_graphics.IsFullScreen != settings.Fullscreen)
            {
                _graphics.IsFullScreen = settings.Fullscreen;
                _graphics.ApplyChanges();
            }
        }

        protected override void Update(GameTime gameTime)
        {
            float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

            _input.Update();
            AudioManager.Update(dt);
            _scenes.Update(gameTime, _input);

            base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
            GraphicsDevice.Clear(BackgroundColor);

            _scenes.Draw(_spriteBatch);

            base.Draw(gameTime);
        }
    }
}
