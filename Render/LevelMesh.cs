using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TheLostRobotStory.World;

namespace TheLostRobotStory.Render
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WorldVertex : IVertexType
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector3 Tangent;
        public Vector2 TexCoord;
        public float Shade; // baked ambient occlusion

        public static readonly VertexDeclaration Declaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.Tangent, 0),
            new VertexElement(36, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(44, VertexElementFormat.Single, VertexElementUsage.TextureCoordinate, 1));

        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }

    // Turns the tile map into 3D: every solid cell becomes a block whose face sits
    // just in front of the gameplay plane, open cells get tunnel walls going back
    // and a recessed back wall. Gameplay still happens on the flat z = 0 plane.
    //
    //    camera  --->   z = Front (block faces)   z = 0 (R-01)   z = Back (back wall)
    public sealed partial class LevelMesh : IDisposable
    {
        public const float Front = 20f;
        public const float Bevel = 5f;
        public const float Back = -150f;
        public const int Cell = 32;
        public const float TextureWorldSize = 256f; // one material tile covers 256x256 px of world

        private const int Chunk = 24;  // cells per chunk side
        private const int Margin = 12; // solid cells added round the map so the camera never sees the void

        private sealed class ChunkData
        {
            public Rectangle Bounds;
            public VertexBuffer Vertices;
            public IndexBuffer Indices;
            public readonly int[] Start = new int[SurfaceCount];
            public readonly int[] Count = new int[SurfaceCount];
        }

        private static readonly int SurfaceCount = Enum.GetValues<Surface>().Length;

        private readonly List<ChunkData> _chunks = new();

        public static LevelMesh Build(GraphicsDevice device, Level level)
        {
            LevelMesh mesh = new LevelMesh();
            Generate(level, (builders, bounds) => mesh.Upload(device, builders, bounds));
            return mesh;
        }

        // builds the geometry chunk by chunk and hands each one over
        private static void Generate(Level level, Action<Builder[], Rectangle> chunkReady)
        {
            int w = level.CellsWide, h = level.CellsHigh;
            var dressing = new DressContext(level);

            for (int cy0 = -Margin; cy0 < h + Margin; cy0 += Chunk)
            {
                for (int cx0 = -Margin; cx0 < w + Margin; cx0 += Chunk)
                {
                    var builders = new Builder[SurfaceCount];
                    for (int i = 0; i < SurfaceCount; i++) builders[i] = new Builder();

                    for (int cy = cy0; cy < Math.Min(cy0 + Chunk, h + Margin); cy++)
                        for (int cx = cx0; cx < Math.Min(cx0 + Chunk, w + Margin); cx++)
                        {
                            AddCell(level, builders, cx, cy);
                            Dress(dressing, builders, cx, cy);
                        }

                    chunkReady(builders, new Rectangle(cx0 * Cell - 64, cy0 * Cell - 64, Chunk * Cell + 128, Chunk * Cell + 128));
                }
            }
        }

        private static void AddCell(Level level, Builder[] b, int cx, int cy)
        {
            bool Solid(int x, int y) => level.IsStaticSolid(x, y);

            float x0 = cx * Cell, y0 = cy * Cell, x1 = x0 + Cell, y1 = y0 + Cell;

            if (!Solid(cx, cy))
            {
                // back wall, darker where walls crowd round it
                float Ao(float vx, float vy) => 1f - 0.65f * Crowd(level, vx, vy);
                b[(int)Surface.Back].Quad(
                    new Vector3(x0, y0, Back), new Vector3(x1, y0, Back), new Vector3(x1, y1, Back), new Vector3(x0, y1, Back),
                    Vector3.UnitZ, Vector3.UnitX, p => new Vector2(p.X, p.Y),
                    Ao(x0, y0), Ao(x1, y0), Ao(x1, y1), Ao(x0, y1));
                return;
            }

            bool openL = !Solid(cx - 1, cy), openR = !Solid(cx + 1, cy);
            bool openT = !Solid(cx, cy - 1), openB = !Solid(cx, cy + 1);
            float z = Front, zb = Front - Bevel, k = Bevel;

            // face of the block, pulled in where a bevel runs round it
            float fx0 = x0 + (openL ? k : 0), fx1 = x1 - (openR ? k : 0);
            float fy0 = y0 + (openT ? k : 0), fy1 = y1 - (openB ? k : 0);
            Builder wall = b[(int)Surface.Wall];
            wall.Quad(new Vector3(fx0, fy0, z), new Vector3(fx1, fy0, z), new Vector3(fx1, fy1, z), new Vector3(fx0, fy1, z),
                Vector3.UnitZ, Vector3.UnitX, p => new Vector2(p.X, p.Y));

            Vector2 Planar(Vector3 p) => new Vector2(p.X, p.Y);
            float s = 0.70710678f;

            // bevels (mitred at outside corners) and the walls of the room going back
            if (openT)
            {
                wall.Quad(new Vector3(x0, y0, zb), new Vector3(x1, y0, zb), new Vector3(fx1, fy0, z), new Vector3(fx0, fy0, z),
                    new Vector3(0, -s, s), Vector3.UnitX, Planar);
                Side(b[(int)Surface.Floor], new Vector3(x0, y0, 0), new Vector3(x1, y0, 0), new Vector3(0, -1, 0), Vector3.UnitX, zb,
                    p => new Vector2(p.X, p.Z), level, cx, cy - 1);
            }

            if (openB)
            {
                wall.Quad(new Vector3(fx0, fy1, z), new Vector3(fx1, fy1, z), new Vector3(x1, y1, zb), new Vector3(x0, y1, zb),
                    new Vector3(0, s, s), Vector3.UnitX, Planar);
                Side(b[(int)Surface.Side], new Vector3(x1, y1, 0), new Vector3(x0, y1, 0), new Vector3(0, 1, 0), Vector3.UnitX, zb,
                    p => new Vector2(p.X, -p.Z), level, cx, cy + 1);
            }

            if (openL)
            {
                wall.Quad(new Vector3(x0, y1, zb), new Vector3(x0, y0, zb), new Vector3(fx0, fy0, z), new Vector3(fx0, fy1, z),
                    new Vector3(-s, 0, s), Vector3.Normalize(new Vector3(1, 0, 1)), Planar);
                Side(b[(int)Surface.Side], new Vector3(x0, y1, 0), new Vector3(x0, y0, 0), new Vector3(-1, 0, 0), Vector3.UnitZ, zb,
                    p => new Vector2(p.Z, p.Y), level, cx - 1, cy);
            }

            if (openR)
            {
                wall.Quad(new Vector3(x1, y0, zb), new Vector3(x1, y1, zb), new Vector3(fx1, fy1, z), new Vector3(fx1, fy0, z),
                    new Vector3(s, 0, s), Vector3.Normalize(new Vector3(1, 0, -1)), Planar);
                Side(b[(int)Surface.Side], new Vector3(x1, y0, 0), new Vector3(x1, y1, 0), new Vector3(1, 0, 0), -Vector3.UnitZ, zb,
                    p => new Vector2(-p.Z, p.Y), level, cx + 1, cy);
            }
        }

        // a strip of wall running from the bevel back to the back wall; darker towards the back
        private static void Side(Builder b, Vector3 a, Vector3 c, Vector3 normal, Vector3 tangent, float zFront,
            Func<Vector3, Vector2> uv, Level level, int openX, int openY)
        {
            float crowd = 1f - 0.4f * Crowd(level, (openX + 0.5f) * Cell, (openY + 0.5f) * Cell);
            Vector3 af = new Vector3(a.X, a.Y, zFront), cf = new Vector3(c.X, c.Y, zFront);
            Vector3 ab = new Vector3(a.X, a.Y, Back), cb = new Vector3(c.X, c.Y, Back);
            b.Quad(af, cf, cb, ab, normal, tangent, uv, crowd, crowd, crowd * 0.45f, crowd * 0.45f);
        }

        // how boxed-in a point is: share of solid cells in a 5x5 neighbourhood
        private static float Crowd(Level level, float x, float y)
        {
            int cx = (int)Math.Floor(x / Cell), cy = (int)Math.Floor(y / Cell);
            float solid = 0, total = 0;

            for (int oy = -2; oy <= 1; oy++)
            {
                for (int ox = -2; ox <= 1; ox++)
                {
                    float weight = (ox == -2 || ox == 1 || oy == -2 || oy == 1) ? 0.5f : 1f;
                    total += weight;
                    if (level.IsStaticSolid(cx + ox, cy + oy)) solid += weight;
                }
            }

            return solid / total;
        }

        private void Upload(GraphicsDevice device, Builder[] builders, Rectangle bounds)
        {
            int vertexCount = 0, indexCount = 0;
            foreach (Builder b in builders) { vertexCount += b.Vertices.Count; indexCount += b.Indices.Count; }
            if (vertexCount == 0) return;

            var chunk = new ChunkData { Bounds = bounds };
            var vertices = new WorldVertex[vertexCount];
            var indices = new int[indexCount];
            int v = 0, i = 0;

            for (int s = 0; s < SurfaceCount; s++)
            {
                chunk.Start[s] = i;
                chunk.Count[s] = builders[s].Indices.Count;
                foreach (int index in builders[s].Indices) indices[i++] = index + v;
                builders[s].Vertices.CopyTo(vertices, v);
                v += builders[s].Vertices.Count;
            }

            chunk.Vertices = new VertexBuffer(device, WorldVertex.Declaration, vertices.Length, BufferUsage.WriteOnly);
            chunk.Vertices.SetData(vertices);
            chunk.Indices = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
            chunk.Indices.SetData(indices);
            _chunks.Add(chunk);
        }

        // draws one surface type of every chunk that touches `view`; the caller sets the material first
        public void Draw(GraphicsDevice device, Surface surface, Rectangle view, EffectPass pass)
        {
            int s = (int)surface;

            foreach (ChunkData chunk in _chunks)
            {
                if (chunk.Count[s] == 0 || !chunk.Bounds.Intersects(view))
                    continue;

                device.SetVertexBuffer(chunk.Vertices);
                device.Indices = chunk.Indices;
                pass.Apply();
                device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, chunk.Start[s], chunk.Count[s] / 3);
            }
        }

        public void Dispose()
        {
            foreach (ChunkData c in _chunks)
            {
                c.Vertices?.Dispose();
                c.Indices?.Dispose();
            }
            _chunks.Clear();
        }

        private sealed class Builder
        {
            public readonly List<WorldVertex> Vertices = new();
            public readonly List<int> Indices = new();

            // one vertex with its texture position already in world units
            public int Vertex(Vector3 p, Vector3 n, Vector3 t, Vector2 uv, float shade = 1f)
            {
                Add(p, n, t, uv, shade);
                return Vertices.Count - 1;
            }

            public void Tri(int a, int b, int c)
            {
                Indices.Add(a); Indices.Add(b); Indices.Add(c);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector3 tangent,
                Func<Vector3, Vector2> uv, float sa = 1f, float sb = 1f, float sc = 1f, float sd = 1f)
            {
                int start = Vertices.Count;
                Add(a, normal, tangent, uv(a), sa);
                Add(b, normal, tangent, uv(b), sb);
                Add(c, normal, tangent, uv(c), sc);
                Add(d, normal, tangent, uv(d), sd);
                Indices.Add(start); Indices.Add(start + 1); Indices.Add(start + 2);
                Indices.Add(start); Indices.Add(start + 2); Indices.Add(start + 3);
            }

            private void Add(Vector3 p, Vector3 n, Vector3 t, Vector2 uv, float shade) =>
                Vertices.Add(new WorldVertex
                {
                    Position = p,
                    Normal = Vector3.Normalize(n),
                    Tangent = t,
                    TexCoord = uv / TextureWorldSize,
                    Shade = shade
                });
        }
    }
}
