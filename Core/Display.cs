using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory.Core
{
    // The game is laid out for a 1280x720 screen, but drawn at the real
    // resolution of the window or monitor. Every SpriteBatch goes through
    // Transform, which scales that 1280x720 layout up (and centres it with
    // black bars if the screen isn't 16:9). The world and the 2.5D lighting
    // then get the extra pixels for free.
    public static class Display
    {
        public const int VirtualWidth = 1280;
        public const int VirtualHeight = 720;

        public static float Scale { get; private set; } = 1f;
        public static Vector2 Offset { get; private set; }
        public static Matrix Transform { get; private set; } = Matrix.Identity;

        // real pixels of the back buffer
        public static int Width { get; private set; } = VirtualWidth;
        public static int Height { get; private set; } = VirtualHeight;

        public static Rectangle VirtualArea => new Rectangle(0, 0, VirtualWidth, VirtualHeight);

        // the part of the back buffer the game actually covers
        public static Rectangle Area => new Rectangle(
            (int)Offset.X, (int)Offset.Y, (int)Math.Round(VirtualWidth * Scale), (int)Math.Round(VirtualHeight * Scale));

        public static void Update(GraphicsDevice device)
        {
            Width = device.PresentationParameters.BackBufferWidth;
            Height = device.PresentationParameters.BackBufferHeight;

            Scale = Math.Min(Width / (float)VirtualWidth, Height / (float)VirtualHeight);
            Offset = new Vector2(
                (float)Math.Round((Width - VirtualWidth * Scale) / 2f),
                (float)Math.Round((Height - VirtualHeight * Scale) / 2f));

            Transform = Matrix.CreateScale(Scale, Scale, 1f) * Matrix.CreateTranslation(Offset.X, Offset.Y, 0f);
        }

        // window sizes offered in Options (fullscreen always uses the monitor's own resolution)
        public static readonly Point[] WindowSizes =
        {
            new Point(1280, 720), new Point(1600, 900), new Point(1920, 1080), new Point(2560, 1440)
        };
    }
}
