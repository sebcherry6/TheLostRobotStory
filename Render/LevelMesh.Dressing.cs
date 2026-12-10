using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TheLostRobotStory.Core;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Render
{
    // Set dressing: the 3D clutter that makes the rooms feel built rather than carved.
    // Pipes along the back wall, railings behind the floors, I-beams under the ceilings,
    // sagging cables, tanks and cabinets, plus 3D versions of the ceiling lamps and wall
    // pipes the 2D level already places. All of it sits behind the gameplay plane and
    // is picked with a stable hash per cell, so a level always looks the same.
    public sealed partial class LevelMesh
    {
        private sealed class DressContext
        {
            public readonly Level Level;
            public readonly Dictionary<Point, List<Rectangle>> Lamps = new();
            public readonly Dictionary<Point, List<Rectangle>> WallPipes = new();

            public DressContext(Level level)
            {
                Level = level;

                foreach (var (dest, _, sheet) in level.Props)
                {
                    var into = sheet == "lamp" ? Lamps : sheet == "wall_pipe" ? WallPipes : null;
                    if (into == null) continue;

                    Point cell = new Point(dest.X / Cell, dest.Y / Cell);
                    if (!into.TryGetValue(cell, out var list)) into[cell] = list = new List<Rectangle>();
                    list.Add(dest);
                }
            }

            public bool Solid(int x, int y) => Level.IsStaticSolid(x, y);
            public bool Open(int x, int y) => !Level.IsStaticSolid(x, y);
            public bool Floor(int x, int y) => Open(x, y) && Solid(x, y + 1);
            public bool Ceiling(int x, int y) => Open(x, y) && Solid(x, y - 1);

            // topmost open cell under the ceiling straight above, -1 if it's too far up
            public int CeilingAbove(int cx, int cy)
            {
                for (int top = cy; top > cy - 40; top--)
                    if (Solid(cx, top - 1)) return top;
                return -1;
            }

            // first cell and length of the horizontal run of cells that pass the test
            public (int start, int length) Run(int cx, int cy, Func<int, int, bool> member)
            {
                int start = cx, end = cx;
                while (start > cx - 256 && member(start - 1, cy)) start--;
                while (end < cx + 256 && member(end + 1, cy)) end++;
                return (start, end - start + 1);
            }
        }

        private static int Hash(int x, int y) => Sprites.CellHash(x * 31 + 7, y * 17 + 3);

        private static void Dress(DressContext d, Builder[] b, int cx, int cy)
        {
            if (!d.Open(cx, cy))
                return;

            Builder trim = b[(int)Surface.Trim], lamp = b[(int)Surface.Lamp];
            float x0 = cx * Cell, y0 = cy * Cell, x1 = x0 + Cell, y1 = y0 + Cell;

            // ---- pipes running along the back wall
            var (start, length) = d.Run(cx, cy, d.Open);
            int h = Hash(start * 5 + 1, cy * 7 + 3);
            int along = cx - start;

            // pipes keep to the floors and ceilings; tall open shafts only get the odd one
            bool hugging = d.Solid(start, cy - 1) || d.Solid(start, cy + 1) || d.Solid(start, cy + 2) || d.Solid(start, cy + 3);

            if (length >= 3 && h % (hugging ? 4 : 11) == 0)
            {
                float py = y0 + 9 + h / 4 % 3 * 6, pz = Back + 12;
                Pipe(trim, new Vector3(x0 - 0.5f, py, pz), new Vector3(x1 + 0.5f, py, pz), 5f);

                if (along % 3 == 1)
                {
                    Pipe(trim, new Vector3(x0 - 2, py, pz), new Vector3(x0 + 2, py, pz), 7f);
                    Box(trim, new Vector3(x0 + 14, py, Back), new Vector3(x0 + 18, py + 8, pz));
                }

                // now and then the pipe turns up into the ceiling
                if (along % 7 == 3 && Hash(cx, cy * 11) % 3 == 0)
                {
                    int top = d.CeilingAbove(cx, cy);
                    if (top >= 0)
                        Pipe(trim, new Vector3(x0 + 16, py, pz), new Vector3(x0 + 16, top * Cell - 1, pz), 4f);
                }

                if (h % 8 == 0)
                {
                    float py2 = Math.Min(py + 13, y0 + 29), pz2 = Back + 22;
                    Pipe(trim, new Vector3(x0 - 0.5f, py2, pz2), new Vector3(x1 + 0.5f, py2, pz2), 3f);
                }
            }

            // ---- floors: a railing a little behind R-01, plus tanks and cabinets on the back wall
            if (d.Floor(cx, cy))
            {
                var (fs, fl) = d.Run(cx, cy, d.Floor);
                int fa = cx - fs;
                float floorY = y1;

                if (fl >= 4 && Hash(fs, cy * 3) % 3 != 0)
                {
                    const float zr = -30f;
                    Box(trim, new Vector3(x0, floorY - 3, zr - 0.6f), new Vector3(x1, floorY, zr + 0.6f));
                    Pipe(trim, new Vector3(x0, floorY - 23, zr), new Vector3(x1, floorY - 23, zr), 1.3f);
                    Pipe(trim, new Vector3(x0, floorY - 12, zr), new Vector3(x1, floorY - 12, zr), 1.1f);

                    if (fa % 2 == 0)
                        Box(trim, new Vector3(x0 + 1, floorY - 25, zr - 1.5f), new Vector3(x0 + 4, floorY, zr + 1.5f));
                    if (fa == fl - 1)
                        Box(trim, new Vector3(x1 - 4, floorY - 25, zr - 1.5f), new Vector3(x1 - 1, floorY, zr + 1.5f));
                }

                bool roomAbove = d.Open(cx, cy - 1) && d.Open(cx, cy - 2) && d.Open(cx, cy - 3);
                int th = Hash(cx * 11, cy * 13);

                if (roomAbove && fa >= 1 && fa <= fl - 2 && fa % 5 == 2 && th % 3 == 0)
                    Tank(trim, lamp, x0 + 16, floorY, Back + 42, 30f, 96f);
                else if (d.Open(cx, cy - 1) && fa % 5 != 2 && th % 13 == 4)
                {
                    Box(trim, new Vector3(x0 + 3, floorY - 56, Back), new Vector3(x0 + 29, floorY, Back + 16));
                    Box(trim, new Vector3(x0 + 5, floorY - 30, Back + 16), new Vector3(x0 + 27, floorY - 8, Back + 18));
                    Box(lamp, new Vector3(x0 + 7, floorY - 48, Back + 16), new Vector3(x0 + 25, floorY - 45, Back + 16.8f));
                }
            }

            // ---- structural columns up the back wall, every so often along a floor
            if (d.Floor(cx, cy))
            {
                var (fs, _) = d.Run(cx, cy, d.Floor);
                if ((cx - fs) % 8 == 5 && Hash(cx * 7, cy) % 2 == 0)
                {
                    int top = d.CeilingAbove(cx, cy);
                    float ceilY = top >= 0 ? top * Cell : y1;
                    Box(trim, new Vector3(x0 + 10, ceilY, Back), new Vector3(x0 + 22, y1, Back + 3));
                    Box(trim, new Vector3(x0 + 14.5f, ceilY, Back + 3), new Vector3(x0 + 17.5f, y1, Back + 11));
                    Box(trim, new Vector3(x0 + 10, ceilY, Back + 11), new Vector3(x0 + 22, y1, Back + 14));
                }
            }

            // ---- ceilings: I-beams and cables
            if (d.Ceiling(cx, cy))
            {
                var (cs, cl) = d.Run(cx, cy, d.Ceiling);
                int ca = cx - cs;

                if (cl >= 4 && Hash(cs * 3, cy) % 2 == 0)
                {
                    const float zb = -80f;
                    Box(trim, new Vector3(x0, y0, zb - 6), new Vector3(x1, y0 + 2, zb + 6));
                    Box(trim, new Vector3(x0, y0 + 2, zb - 1.2f), new Vector3(x1, y0 + 12, zb + 1.2f));
                    Box(trim, new Vector3(x0, y0 + 12, zb - 6), new Vector3(x1, y0 + 14, zb + 6));
                }

                if (cl >= 6 && ca % 4 == 1 && ca + 4 < cl && Hash(cx, cy * 5) % 2 == 0)
                {
                    float sag = 14 + Hash(cx, cy) % 14;
                    Cable(trim, new Vector3(x0 + 16, y0 + 2, Back + 6), new Vector3(x0 + 16 + 4 * Cell, y0 + 2, Back + 6), sag, 1.4f);
                }
            }

            // ---- 3D versions of the lamps and wall pipes the 2D level placed
            Point here = new Point(cx, cy);

            if (d.Lamps.TryGetValue(here, out var lamps))
            {
                foreach (Rectangle r in lamps)
                {
                    float lx = r.Center.X, ly = r.Y;
                    const float lz = -8f;
                    Pipe(trim, new Vector3(lx, ly - 1, lz), new Vector3(lx, ly + 6, lz), 0.9f, 6);
                    Pipe(trim, new Vector3(lx, ly + 5, lz), new Vector3(lx, ly + 11, lz), 3f, 12, 8f);
                    Pipe(lamp, new Vector3(lx, ly + 10.5f, lz), new Vector3(lx, ly + 14, lz), 6.2f, 12, 0.5f);
                }
            }

            if (d.WallPipes.TryGetValue(here, out var pipes))
            {
                foreach (Rectangle r in pipes)
                {
                    float px = r.Center.X;
                    Pipe(trim, new Vector3(px, r.Y - 0.5f, -10), new Vector3(px, r.Bottom + 0.5f, -10), 3.2f);
                    if (Hash(cx, cy * 9) % 2 == 0)
                        Pipe(trim, new Vector3(px, r.Y + 12, -10), new Vector3(px, r.Y + 16, -10), 4.6f);
                }
            }
        }

        // ---------------- shapes ----------------

        // a cylinder (or a cone when the radii differ) from a to c; texture u runs along it
        private static void Pipe(Builder b, Vector3 a, Vector3 c, float r0, int segments = 10, float r1 = -1f)
        {
            if (r1 < 0) r1 = r0;

            Vector3 axis = c - a;
            float length = axis.Length();
            if (length < 0.01f) return;
            Vector3 dir = axis / length;

            Vector3 u = Math.Abs(dir.Z) < 0.9f ? Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitZ)) : Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitX));
            Vector3 v = Vector3.Cross(dir, u);

            // texture: along the pipe in world units, round it by arc length
            float along0 = Vector3.Dot(a, dir);
            int first = -1;

            for (int i = 0; i <= segments; i++)
            {
                float t = MathHelper.TwoPi * i / segments;
                Vector3 radial = u * (float)Math.Cos(t) + v * (float)Math.Sin(t);
                float around = t * Math.Max(r0, r1) * 2f;
                int ia = b.Vertex(a + radial * r0, radial, dir, new Vector2(along0, around));
                int ic = b.Vertex(c + radial * r1, radial, dir, new Vector2(along0 + length, around));
                if (first < 0) first = ia;

                if (i > 0)
                {
                    b.Tri(ia - 2, ia - 1, ic);
                    b.Tri(ia - 2, ic, ia);
                }
            }
        }

        // an axis-aligned box; the face pointing away from the camera is left out
        private static void Box(Builder b, Vector3 min, Vector3 max)
        {
            Vector3 p000 = min, p111 = max;
            Vector3 p100 = new(max.X, min.Y, min.Z), p010 = new(min.X, max.Y, min.Z), p001 = new(min.X, min.Y, max.Z);
            Vector3 p110 = new(max.X, max.Y, min.Z), p101 = new(max.X, min.Y, max.Z), p011 = new(min.X, max.Y, max.Z);

            Vector2 XY(Vector3 p) => new(p.X, p.Y);
            Vector2 XZ(Vector3 p) => new(p.X, p.Z);
            Vector2 ZY(Vector3 p) => new(p.Z, p.Y);

            b.Quad(p001, p101, p111, p011, Vector3.UnitZ, Vector3.UnitX, XY);       // front
            b.Quad(p000, p100, p101, p001, -Vector3.UnitY, Vector3.UnitX, XZ);      // top (y is down)
            b.Quad(p011, p111, p110, p010, Vector3.UnitY, Vector3.UnitX, XZ);       // bottom
            b.Quad(p000, p001, p011, p010, -Vector3.UnitX, Vector3.UnitZ, ZY);      // left
            b.Quad(p101, p100, p110, p111, Vector3.UnitX, -Vector3.UnitZ, ZY);      // right
        }

        // a cable hanging between two points
        private static void Cable(Builder b, Vector3 a, Vector3 c, float sag, float r)
        {
            const int steps = 10;
            Vector3 prev = a;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                Vector3 p = Vector3.Lerp(a, c, t) + new Vector3(0, sag * 4 * t * (1 - t), 0);
                Pipe(b, prev, p, r, 6);
                prev = p;
            }
        }

        // a big storage tank standing on the floor against the back wall
        private static void Tank(Builder trim, Builder lamp, float x, float floorY, float z, float r, float height)
        {
            Vector3 bottom = new(x, floorY, z), top = new(x, floorY - height, z);
            Pipe(trim, bottom, top, r, 18);
            foreach (float k in new[] { 8f, 48f, height - 8 })
                Pipe(trim, new Vector3(x, floorY - k + 2, z), new Vector3(x, floorY - k - 2, z), r + 1.6f, 18);
            Pipe(trim, top, top - new Vector3(0, 14, 0), r, 18, r * 0.35f);
            Pipe(trim, top - new Vector3(0, 13, 0), top - new Vector3(0, 40, 0), 4f, 8);
            Box(lamp, new Vector3(x - 6, floorY - 64, z + r - 1), new Vector3(x + 6, floorY - 60, z + r + 1.2f));
        }
    }
}
