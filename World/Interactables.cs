using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.Core;
using TheLostRobotStory.Entities;
using TheLostRobotStory.Story;

namespace TheLostRobotStory.World
{
    // =========================================================
    // FRIENDLY NPC ('n', id from levels.json "npcs" in map order)
    // Sprite: Textures/npc_<sprite>.png, a strip of frames Width wide.
    // =========================================================
    public class Npc
    {
        public string Id { get; }
        public NpcDef Def { get; }
        public Rectangle Bounds { get; private set; }
        public bool IsPlayerNear;
        public bool Visible = true;

        private readonly Vector2 _feet;
        private float _time;
        private int _facing = -1;

        public Npc(Vector2 tilePosition, string id, NpcDef def)
        {
            Id = id;
            Def = def ?? new NpcDef { Name = id.ToUpperInvariant() };
            _feet = new Vector2(tilePosition.X + 16, tilePosition.Y + 32);
            _time = tilePosition.X * 0.01f;
            UpdateBounds();
        }

        public Rectangle InteractArea
        {
            get
            {
                Rectangle area = Bounds;
                area.Inflate(28, 12);
                return area;
            }
        }

        private void UpdateBounds()
        {
            float lift = Def.Floats ? 14f + (float)Math.Sin(_time * 2.5f) * 4f : 0f;

            Bounds = new Rectangle(
                (int)(_feet.X - Def.Width / 2f),
                (int)(_feet.Y - Def.Height - lift),
                Def.Width,
                Def.Height);
        }

        public void Update(float dt, Player player)
        {
            _time += dt;

            // turn toward R-01 when it comes close
            if (Math.Abs(player.Center.X - _feet.X) < 220)
                _facing = player.Center.X < _feet.X ? -1 : 1;

            UpdateBounds();
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            if (!Visible)
                return;

            Texture2D texture = TextureManager.Get("npc_" + (string.IsNullOrEmpty(Def.Sprite) ? Id : Def.Sprite));
            Color accent = LevelInfo.ParseColor(Def.Color, Theme.Warning);
            SpriteEffects flip = _facing < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

            // soft shadow on the floor
            spriteBatch.Draw(Theme.Glow, new Rectangle((int)_feet.X - Def.Width / 2, (int)_feet.Y - 4, Def.Width, 8), Color.Black * 0.45f);

            if (texture != null)
            {
                int s = Sprites.ScaleOf(texture);
                int frames = Math.Max(1, texture.Width / (Def.Width * s));
                Rectangle source = new Rectangle((int)(_time * 5f) % frames * Def.Width * s, 0, Def.Width * s, Math.Min(Def.Height * s, texture.Height));

                if (IsPlayerNear)
                    Sprites.DrawOutline(spriteBatch, texture, Bounds, source, accent * 0.9f, flip);

                spriteBatch.Draw(texture, Bounds, source, Color.White, 0f, Vector2.Zero, flip, 0f);
            }
            else
            {
                // simple friendly robot until there's art
                Rectangle b = Bounds;
                spriteBatch.Draw(TextureManager.Pixel, b, Color.Lerp(accent, Color.Black, 0.45f));
                spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 3, b.Y + 3, b.Width - 6, b.Height / 2 - 2), Color.Lerp(accent, Color.Black, 0.2f));

                int eyeX = _facing > 0 ? b.Right - 10 : b.X + 4;
                spriteBatch.Draw(TextureManager.Pixel, new Rectangle(eyeX, b.Y + 6, 6, 4), accent);

                if (IsPlayerNear)
                {
                    Rectangle outline = b;
                    outline.Inflate(2, 2);
                    Ui.Border(spriteBatch, outline, accent * 0.8f, 1);
                }
            }

            // name tag while close
            if (IsPlayerNear)
            {
                SpriteFont font = Theme.Mono;
                Vector2 size = font.MeasureString(Ui.Safe(Loc.T(Def.Name)));
                Vector2 at = new Vector2(Bounds.Center.X - size.X / 2f, Bounds.Y - size.Y - 6);

                spriteBatch.Draw(TextureManager.Pixel, new Rectangle((int)at.X - 4, (int)at.Y - 1, (int)size.X + 8, (int)size.Y + 2), Theme.Background * 0.8f);
                Ui.Text(spriteBatch, font, Def.Name, at, accent);
            }
        }
    }

    // =========================================================
    // PANEL ('h', settings from levels.json "panels" in map order)
    // kind: hack | calibrate | memory | arcade | workbench | transit
    // Sprite: Textures/panel_<kind>.png, 2 frames of 24x40 (0 waiting, 1 done)
    // =========================================================
    public class PanelDef
    {
        public string Kind { get; set; } = "hack";
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        public int Difficulty { get; set; } = 1;
        public List<string> Actions { get; set; } = new();
        public bool Once { get; set; } = true;

        // conditions that must hold before it can be used (see QuestBook.Check)
        public List<string> Requires { get; set; } = new();
        public string LockedText { get; set; } = "";
    }

    public class Panel
    {
        public PanelDef Def { get; }
        public string Key { get; }
        public Rectangle Bounds { get; }
        public bool Done;
        public bool IsPlayerNear;

        private float _time;

        public Panel(Vector2 tilePosition, PanelDef def, string key)
        {
            Def = def;
            Key = key;

            // arcade cabinets are a bit taller than wall panels
            int height = def.Kind == "arcade" ? 56 : 40;
            Bounds = new Rectangle((int)tilePosition.X + 4, (int)tilePosition.Y + 32 - height, 24, height);
        }

        public Rectangle InteractArea
        {
            get
            {
                Rectangle area = Bounds;
                area.Inflate(18, 6);
                return area;
            }
        }

        public bool Reusable => !Def.Once || Def.Kind == "arcade" || Def.Kind == "workbench" || Def.Kind == "transit";

        public void Update(float dt) => _time += dt;

        private Color KindColor => Def.Kind switch
        {
            "hack" => Theme.Accent,
            "calibrate" => Theme.Warning,
            "memory" => new Color(170, 110, 255),
            "arcade" => Theme.Positive,
            "workbench" => Theme.Warning,
            "transit" => Theme.Info,
            _ => Theme.TextDim
        };

        public Color Glow => Done && !Reusable ? Theme.Positive : KindColor;

        public void Draw(SpriteBatch spriteBatch)
        {
            Texture2D texture = TextureManager.Get("panel_" + Def.Kind);
            bool finished = Done && !Reusable;

            if (texture != null)
            {
                int frameWidth = Math.Min(texture.Width, Bounds.Width);
                Rectangle source = Sprites.FrameRect(texture, finished ? 1 : 0, frameWidth);

                if (IsPlayerNear)
                    Sprites.DrawOutline(spriteBatch, texture, Bounds, source, KindColor * 0.9f);

                spriteBatch.Draw(texture, Bounds, source, Color.White);
                return;
            }

            // placeholder console: dark body, coloured screen, blinking light
            Rectangle b = Bounds;
            spriteBatch.Draw(TextureManager.Pixel, b, new Color(38, 40, 50));
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X, b.Y, b.Width, 2), new Color(70, 74, 88));

            float blink = 0.55f + 0.45f * (float)Math.Sin(_time * 4f);
            Rectangle screen = new Rectangle(b.X + 3, b.Y + 4, b.Width - 6, Math.Min(18, b.Height / 2));
            spriteBatch.Draw(TextureManager.Pixel, screen, Glow * (finished ? 0.5f : blink));

            // a few "code" lines on the screen
            for (int i = 0; i < 3; i++)
                spriteBatch.Draw(TextureManager.Pixel, new Rectangle(screen.X + 2, screen.Y + 3 + i * 5, 4 + (i * 7 + (int)(_time * 3)) % 12, 1), Color.Black * 0.5f);

            if (IsPlayerNear)
            {
                Rectangle outline = b;
                outline.Inflate(2, 2);
                Ui.Border(spriteBatch, outline, KindColor * 0.8f, 1);
            }
        }
    }

    // =========================================================
    // SCRAP: little bolts that fly out of destroyed machines and
    // get pulled toward R-01. Picked up on touch.
    // =========================================================
    public class ScrapBit
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public int Value;
        public bool Collected;

        private float _life;
        private readonly float _spin;

        public ScrapBit(Vector2 position, Vector2 velocity, int value)
        {
            Position = position;
            Velocity = velocity;
            Value = value;
            _spin = (float)Random.Shared.NextDouble() * 6f;
        }

        public Rectangle Bounds => new Rectangle((int)Position.X - 4, (int)Position.Y - 4, 8, 8);

        public void Update(float dt, Player player, Func<Vector2, bool> solidAt, float magnetRadius)
        {
            _life += dt;

            Vector2 toPlayer = player.Center - Position;
            float distance = toPlayer.Length();

            // after a short pop, nearby bits get pulled in
            if (_life > 0.35f && distance < magnetRadius && distance > 0.1f)
            {
                Velocity = Vector2.Lerp(Velocity, toPlayer / distance * 420f, 8f * dt);
                Position += Velocity * dt;
            }
            else
            {
                Velocity.Y = Math.Min(Velocity.Y + 1100f * dt, 500f);
                Vector2 next = Position + Velocity * dt;

                if (solidAt(new Vector2(next.X, Position.Y)))
                    Velocity.X *= -0.4f;
                else
                    Position.X = next.X;

                if (solidAt(new Vector2(Position.X, next.Y + 4)))
                {
                    Velocity.Y *= -0.35f;
                    Velocity.X *= 0.8f;
                }
                else
                {
                    Position.Y = next.Y;
                }
            }

            if (distance < 16f)
                Collected = true;
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            Texture2D texture = TextureManager.Get("scrap");
            float angle = _spin + _life * 6f;

            if (texture != null)
            {
                int s = Sprites.ScaleOf(texture);
                int frame = (int)(_life * 10f) % Sprites.FrameCount(texture, 8);
                spriteBatch.Draw(texture, Position, Sprites.FrameRect(texture, frame, 8), Color.White, 0f, new Vector2(4 * s, 4 * s), 1f / s, SpriteEffects.None, 0f);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, Position, null, Theme.Warning, angle, new Vector2(0.5f, 0.5f), 5f, SpriteEffects.None, 0f);
            spriteBatch.Draw(TextureManager.Pixel, Position, null, Color.White, angle, new Vector2(0.5f, 0.5f), 2f, SpriteEffects.None, 0f);
        }
    }

    // =========================================================
    // SCRAP CACHE ('$'): a hidden stash. Faint until R-01 is close
    // or a scan pulse lights it up. Opens on touch.
    // =========================================================
    public class ScrapCache
    {
        public Rectangle Bounds { get; }
        public string Key { get; }
        public bool Opened;
        public int Value = 15;

        public ScrapCache(Vector2 tilePosition, string key)
        {
            Bounds = new Rectangle((int)tilePosition.X + 4, (int)tilePosition.Y + 12, 24, 20);
            Key = key;
        }

        public void Draw(SpriteBatch spriteBatch, float reveal)
        {
            if (Opened)
                return;

            float alpha = MathHelper.Clamp(0.22f + reveal, 0f, 1f);
            Texture2D texture = TextureManager.Get("cache");

            if (texture != null)
            {
                if (reveal > 0.3f)
                    Sprites.DrawOutline(spriteBatch, texture, Bounds, Sprites.FrameRect(texture, 0, 24), Theme.Warning * reveal);

                spriteBatch.Draw(texture, Bounds, Sprites.FrameRect(texture, 0, 24), Color.White * alpha);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, Bounds, new Color(90, 70, 40) * alpha);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(Bounds.X, Bounds.Y + 7, Bounds.Width, 3), Theme.Warning * alpha);

            if (reveal > 0.3f)
                Ui.Border(spriteBatch, Bounds, Theme.Warning * reveal, 1);
        }
    }

    // =========================================================
    // QUEST ITEM ('i', type from levels.json "items" in map order)
    // Sprite: Textures/item_<type>.png (16x16)
    // =========================================================
    public class ItemPickup
    {
        public string Key { get; }
        public string Type { get; }
        public bool Collected;
        public Vector2 Position;

        private float _time;

        public ItemPickup(Vector2 tilePosition, string type, string key)
        {
            Position = tilePosition + new Vector2(8, 8);
            Type = type;
            Key = key;
        }

        public Rectangle Bounds =>
            new Rectangle((int)Position.X, (int)(Position.Y + Math.Sin(_time * 3f) * 4f), 16, 16);

        public void Update(float dt) => _time += dt;

        public void Draw(SpriteBatch spriteBatch)
        {
            if (Collected)
                return;

            Rectangle b = Bounds;
            DataFragment.DrawBeacon(spriteBatch, b, Theme.Warning, _time);

            Texture2D texture = TextureManager.Get("item_" + Type);

            if (texture != null)
            {
                Rectangle source = Sprites.FrameRect(texture, Sprites.AnimFrame(texture, 16, 6f), 16);
                Sprites.DrawOutline(spriteBatch, texture, b, source, Theme.Warning * (0.6f + 0.4f * (float)Math.Sin(_time * 4f)));
                spriteBatch.Draw(texture, b, source, Color.White);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, b, Theme.Warning);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 4, b.Y + 4, 8, 8), Color.White);
        }
    }

    // =========================================================
    // KEYCARD ('k', colour from levels.json "keycards" in map order)
    // =========================================================
    public class Keycard
    {
        public string Key { get; }
        public string ColorName { get; }
        public bool Collected;
        public Vector2 Position;

        private float _time;

        public Keycard(Vector2 tilePosition, string color, string key)
        {
            Position = tilePosition + new Vector2(8, 10);
            ColorName = color;
            Key = key;
        }

        public Rectangle Bounds => new Rectangle((int)Position.X, (int)(Position.Y + Math.Sin(_time * 3f) * 3f), 16, 12);

        public static Color ColorOf(string name) => name switch
        {
            "red" => Theme.Accent,
            "blue" => Theme.Info,
            "yellow" => Theme.Warning,
            "green" => Theme.Positive,
            _ => Theme.Text
        };

        public void Update(float dt) => _time += dt;

        public void Draw(SpriteBatch spriteBatch)
        {
            if (Collected)
                return;

            Rectangle b = Bounds;
            Color c = ColorOf(ColorName);
            DataFragment.DrawBeacon(spriteBatch, b, c, _time);

            Texture2D texture = TextureManager.Get("keycard");

            if (texture != null)
            {
                spriteBatch.Draw(texture, b, c);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, b, c);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 2, b.Y + 3, 6, 2), Color.White);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 2, b.Bottom - 4, 12, 2), Color.Black * 0.4f);
        }
    }

    // =========================================================
    // BLOCKS THAT OPEN: solid tiles until something removes them.
    //   b  bulkhead (opened by a panel action "unlock:<n>")
    //   |  keycard door (opens when R-01 brings the matching card)
    //   !  pressure gate (open while every plate is pressed)
    //   w  cracked wall (broken by a strike or a dash)
    // Neighbouring tiles of the same kind join into one block.
    // =========================================================
    public enum BlockKind { Bulkhead, KeyDoor, PlateGate, Breakable }

    public class DynamicBlock
    {
        public BlockKind Kind;
        public int Index;
        public string ColorName = "";
        public readonly List<Point> Cells = new();
        public bool Open;

        // 0..1 used for the opening animation
        public float OpenAmount;

        public Rectangle Bounds
        {
            get
            {
                if (Cells.Count == 0)
                    return Rectangle.Empty;

                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;

                foreach (Point c in Cells)
                {
                    x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y);
                    x1 = Math.Max(x1, c.X); y1 = Math.Max(y1, c.Y);
                }

                return new Rectangle(x0 * 32, y0 * 32, (x1 - x0 + 1) * 32, (y1 - y0 + 1) * 32);
            }
        }

        public string SaveKey(string levelId) => $"block:{levelId}:{Kind}{Index}";

        public void Update(float dt)
        {
            float target = Open ? 1f : 0f;
            OpenAmount = MathHelper.Clamp(OpenAmount + Math.Sign(target - OpenAmount) * dt * 4f, 0f, 1f);
        }

        public void Draw(SpriteBatch spriteBatch, float scanReveal, float time)
        {
            if (Kind == BlockKind.Breakable && Open)
                return;

            foreach (Point cell in Cells)
            {
                Rectangle tile = new Rectangle(cell.X * 32, cell.Y * 32, 32, 32);

                switch (Kind)
                {
                    case BlockKind.Breakable:
                        DrawCracked(spriteBatch, tile, scanReveal);
                        break;

                    case BlockKind.PlateGate:
                        DrawShutter(spriteBatch, tile, "plategate", Theme.Positive, time);
                        break;

                    case BlockKind.KeyDoor:
                        DrawShutter(spriteBatch, tile, "keydoor", Keycard.ColorOf(ColorName), time);
                        break;

                    default:
                        DrawShutter(spriteBatch, tile, "bulkhead", Theme.Accent, time);
                        break;
                }
            }
        }

        // a shutter slides up into the ceiling as it opens
        private void DrawShutter(SpriteBatch spriteBatch, Rectangle tile, string textureName, Color light, float time)
        {
            if (OpenAmount >= 1f)
                return;

            int hidden = (int)(tile.Height * OpenAmount);
            Rectangle visible = new Rectangle(tile.X, tile.Y, tile.Width, tile.Height - hidden);
            Texture2D texture = TextureManager.Get(textureName);

            if (texture != null)
            {
                // the shutter slides up into the ceiling, so the bottom of the art stays visible
                int cut = hidden * texture.Height / 32;
                Rectangle source = new Rectangle(0, cut, Math.Min(32 * Sprites.ScaleOf(texture), texture.Width), texture.Height - cut);
                spriteBatch.Draw(texture, visible, source, Kind == BlockKind.KeyDoor ? Color.Lerp(Color.White, light, 0.5f) : Color.White);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, visible, new Color(52, 56, 68));

            // horizontal slats
            for (int y = visible.Y + 6; y < visible.Bottom - 2; y += 8)
                spriteBatch.Draw(TextureManager.Pixel, new Rectangle(visible.X + 2, y, visible.Width - 4, 2), new Color(34, 36, 44));

            // status light strip down the middle
            float pulse = 0.6f + 0.4f * (float)Math.Sin(time * 3f);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(visible.Center.X - 1, visible.Y, 3, visible.Height), light * pulse);
        }

        private static void DrawCracked(SpriteBatch spriteBatch, Rectangle tile, float scanReveal)
        {
            Texture2D texture = TextureManager.Get("breakable") ?? TextureManager.Tile;

            if (texture != null)
                spriteBatch.Draw(texture, tile, Sprites.FrameRect(texture, 0, 32), Color.White);
            else
                spriteBatch.Draw(TextureManager.Pixel, tile, new Color(80, 84, 96));

            // cracks are faint on their own and glow during a scan
            Color crack = Color.Lerp(new Color(20, 20, 24) * 0.5f, Theme.Warning, scanReveal);

            Ui.Line(spriteBatch, new Vector2(tile.X + 6, tile.Y + 4), new Vector2(tile.X + 14, tile.Y + 15), crack, 1f);
            Ui.Line(spriteBatch, new Vector2(tile.X + 14, tile.Y + 15), new Vector2(tile.X + 10, tile.Y + 27), crack, 1f);
            Ui.Line(spriteBatch, new Vector2(tile.X + 14, tile.Y + 15), new Vector2(tile.X + 26, tile.Y + 20), crack, 1f);
        }
    }

    // =========================================================
    // CRATE ('='): falls with gravity and can be pushed along the floor.
    // =========================================================
    public class Crate
    {
        public Vector2 Position;
        private float _velocityY;
        public bool Grounded { get; private set; }

        public const int Size = 30;

        public Crate(Vector2 tilePosition)
        {
            Position = tilePosition + new Vector2(1, 2);
        }

        public Rectangle Bounds => new Rectangle((int)Math.Round(Position.X), (int)Math.Round(Position.Y), Size, Size);

        public void Update(float dt, List<Rectangle> solids)
        {
            _velocityY = Math.Min(_velocityY + 1600f * dt, 700f);
            Position.Y += _velocityY * dt;
            Grounded = false;

            foreach (Rectangle tile in solids)
            {
                if (!Bounds.Intersects(tile))
                    continue;

                if (_velocityY > 0)
                {
                    Position.Y = tile.Top - Size;
                    Grounded = true;
                }
                else
                {
                    Position.Y = tile.Bottom;
                }

                _velocityY = 0;
            }
        }

        // returns how far it actually moved
        public float TryPush(float amount, List<Rectangle> solids)
        {
            if (!Grounded)
                return 0f;

            float start = Position.X;
            Position.X += amount;

            foreach (Rectangle tile in solids)
            {
                if (Bounds.Intersects(tile))
                {
                    Position.X = amount > 0 ? tile.Left - Size : tile.Right;
                    break;
                }
            }

            return Position.X - start;
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            Texture2D texture = TextureManager.Get("crate");
            Rectangle b = Bounds;

            if (texture != null)
            {
                spriteBatch.Draw(texture, b, Color.White);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, b, new Color(96, 84, 64));
            Ui.Border(spriteBatch, b, new Color(60, 50, 38), 2);
            Ui.Line(spriteBatch, new Vector2(b.X + 3, b.Y + 3), new Vector2(b.Right - 3, b.Bottom - 3), new Color(60, 50, 38), 2f);
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 4, b.Y + 4, 6, 3), Theme.Warning);
        }
    }

    // =========================================================
    // PRESSURE PLATE ('_'): pressed by R-01 or a crate standing on it.
    // =========================================================
    public class PressurePlate
    {
        public Rectangle Bounds { get; }
        public bool Pressed;

        public PressurePlate(Vector2 tilePosition)
        {
            Bounds = new Rectangle((int)tilePosition.X + 3, (int)tilePosition.Y + 26, 26, 6);
        }

        // generous area above the plate that counts as "standing on it"
        public Rectangle TriggerArea => new Rectangle(Bounds.X, Bounds.Y - 8, Bounds.Width, 14);

        public void Draw(SpriteBatch spriteBatch)
        {
            Texture2D texture = TextureManager.Get("plate");
            Rectangle b = Bounds;

            if (Pressed)
                b = new Rectangle(b.X, b.Y + 3, b.Width, b.Height - 3);

            if (texture != null)
            {
                spriteBatch.Draw(texture, b, Sprites.FrameRect(texture, Pressed ? 1 : 0, 26), Color.White);
                return;
            }

            spriteBatch.Draw(TextureManager.Pixel, b, new Color(70, 74, 86));
            spriteBatch.Draw(TextureManager.Pixel, new Rectangle(b.X + 2, b.Y, b.Width - 4, 2), Pressed ? Theme.Positive : Theme.Accent);
        }
    }

    // =========================================================
    // MAG ANCHOR ('@'): something the tether can latch onto.
    // =========================================================
    public static class AnchorDrawer
    {
        public static void Draw(SpriteBatch spriteBatch, Vector2 centre, bool inRange, float time)
        {
            Texture2D texture = TextureManager.Get("anchor");
            float pulse = 0.6f + 0.4f * (float)Math.Sin(time * 4f);
            Rectangle dest = new Rectangle((int)centre.X - 10, (int)centre.Y - 10, 20, 20);

            if (texture != null)
            {
                spriteBatch.Draw(texture, dest, Color.White);
            }
            else
            {
                Theme.Disc(spriteBatch, centre, 9f, new Color(60, 64, 78));
                Theme.Disc(spriteBatch, centre, 5f, Theme.Info * (inRange ? pulse : 0.45f));
            }

            if (inRange)
            {
                Rectangle ring = dest;
                ring.Inflate(4, 4);
                Ui.Border(spriteBatch, ring, Theme.Info * pulse, 1);
            }
        }
    }
}
