using System;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;

namespace TheLostRobotStory.Render
{
    // A tiny .kkrieger-style texture generator. Every texture in the 2.5D world
    // is a recipe of these operators run at load time instead of a painted PNG.
    // A Map is one square, tileable channel of floats (0..1 most of the time),
    // so everything wraps at the edges and repeats without seams.
    public sealed class Map
    {
        public readonly int Size;
        public readonly float[] V;

        public Map(int size)
        {
            Size = size;
            V = new float[size * size];
        }

        public float this[int x, int y]
        {
            get => V[(y & (Size - 1)) * Size + (x & (Size - 1))];
            set => V[(y & (Size - 1)) * Size + (x & (Size - 1))] = value;
        }

        // bilinear read with wrap, for warps and gradients
        public float Sample(float x, float y)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            float a = this[x0, y0], b = this[x0 + 1, y0], c = this[x0, y0 + 1], d = this[x0 + 1, y0 + 1];
            return MathHelper.Lerp(MathHelper.Lerp(a, b, fx), MathHelper.Lerp(c, d, fx), fy);
        }

        public Map Copy()
        {
            Map m = new Map(Size);
            Array.Copy(V, m.V, V.Length);
            return m;
        }

        private void Each(Func<int, int, float, float> f)
        {
            int n = Size;
            Parallel.For(0, n, y =>
            {
                int row = y * n;
                for (int x = 0; x < n; x++)
                    V[row + x] = f(x, y, V[row + x]);
            });
        }

        // ---------------- generators ----------------

        public static Map Fill(int size, float value)
        {
            Map m = new Map(size);
            Array.Fill(m.V, value);
            return m;
        }

        // fractal value noise on a wrapping lattice: the basic "dirt" of every material
        public static Map Noise(int size, int seed, int frequency, int octaves = 4, float persistence = 0.5f)
        {
            Map m = new Map(size);
            float amp = 1f, total = 0f;

            for (int o = 0; o < octaves; o++)
            {
                int f = frequency << o;
                if (f > size) break;

                float[] lattice = Lattice(f, seed + o * 1013);
                float scale = f / (float)size;
                float a = amp;

                Parallel.For(0, size, y =>
                {
                    float gy = y * scale;
                    int y0 = (int)gy;
                    float ty = Smooth(gy - y0);
                    int r0 = (y0 % f) * f, r1 = ((y0 + 1) % f) * f;

                    for (int x = 0; x < size; x++)
                    {
                        float gx = x * scale;
                        int x0 = (int)gx;
                        float tx = Smooth(gx - x0);
                        int c0 = x0 % f, c1 = (x0 + 1) % f;

                        float top = MathHelper.Lerp(lattice[r0 + c0], lattice[r0 + c1], tx);
                        float bottom = MathHelper.Lerp(lattice[r1 + c0], lattice[r1 + c1], tx);
                        m.V[y * size + x] += MathHelper.Lerp(top, bottom, ty) * a;
                    }
                });

                total += amp;
                amp *= persistence;
            }

            for (int i = 0; i < m.V.Length; i++)
                m.V[i] /= total;

            return m;
        }

        // Worley cells: distance to the nearest feature point (F1), or F2-F1 for cracks/borders
        public static Map Cells(int size, int seed, int count, bool borders = false)
        {
            Random random = new Random(seed);
            int grid = Math.Max(1, (int)Math.Round(Math.Sqrt(count)));
            float cell = size / (float)grid;
            Vector2[] points = new Vector2[grid * grid];

            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector2(((i % grid) + (float)random.NextDouble()) * cell, ((i / grid) + (float)random.NextDouble()) * cell);

            Map m = new Map(size);

            Parallel.For(0, size, y =>
            {
                int gy = (int)(y / cell);

                for (int x = 0; x < size; x++)
                {
                    int gx = (int)(x / cell);
                    float f1 = float.MaxValue, f2 = float.MaxValue;

                    for (int oy = -1; oy <= 1; oy++)
                    {
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int cx = gx + ox, cy = gy + oy;
                            int wx = ((cx % grid) + grid) % grid, wy = ((cy % grid) + grid) % grid;
                            Vector2 p = points[wy * grid + wx] + new Vector2((cx - wx) * cell, (cy - wy) * cell);
                            float d = Vector2.Distance(p, new Vector2(x, y));

                            if (d < f1) { f2 = f1; f1 = d; }
                            else if (d < f2) f2 = d;
                        }
                    }

                    m.V[y * size + x] = borders ? Math.Min(1f, (f2 - f1) / cell * 2f) : Math.Min(1f, f1 / cell);
                }
            });

            return m;
        }

        // metal panels: a grid of plates with bevelled seams. Returns height (1 = plate face, 0 = seam)
        // and fills `ids` with a random value per plate so each one can get its own tint.
        public static Map Plates(int size, int seed, int columns, int rows, float seam, float bevel, out Map ids, bool stagger = false)
        {
            Random random = new Random(seed);
            Map m = new Map(size);
            Map id = new Map(size);
            float pw = size / (float)columns, ph = size / (float)rows;
            float[] rowShift = new float[rows];
            float[] plateValue = new float[columns * rows + rows];

            for (int r = 0; r < rows; r++) rowShift[r] = stagger && r % 2 == 1 ? pw * 0.5f : 0f;
            for (int i = 0; i < plateValue.Length; i++) plateValue[i] = (float)random.NextDouble();

            Parallel.For(0, size, y =>
            {
                int r = (int)(y / ph);
                float ly = y - r * ph;

                for (int x = 0; x < size; x++)
                {
                    float sx = (x + rowShift[r]) % size;
                    int c = (int)(sx / pw);
                    float lx = sx - c * pw;

                    float edge = Math.Min(Math.Min(lx, pw - lx), Math.Min(ly, ph - ly));
                    float h = edge < seam ? 0f : Math.Min(1f, (edge - seam) / Math.Max(0.001f, bevel));

                    m.V[y * size + x] = h;
                    id.V[y * size + x] = plateValue[r * columns + c];
                }
            });

            ids = id;
            return m;
        }

        // round rivets/bolts along the inside of every plate edge
        public static Map Rivets(int size, int columns, int rows, float inset, float radius, int perSide)
        {
            Map m = new Map(size);
            float pw = size / (float)columns, ph = size / (float)rows;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    float x0 = c * pw, y0 = r * ph;

                    for (int i = 0; i < perSide; i++)
                    {
                        float t = (i + 0.5f) / perSide;
                        Dot(m, x0 + inset, y0 + ph * t, radius);
                        Dot(m, x0 + pw - inset, y0 + ph * t, radius);
                        Dot(m, x0 + pw * t, y0 + inset, radius);
                        Dot(m, x0 + pw * t, y0 + ph - inset, radius);
                    }
                }
            }

            return m;
        }

        // short random lines: scratches, wear marks, cable runs
        public static Map Scratches(int size, int seed, int count, float minLength, float maxLength, float angleJitter, float baseAngle = 0f)
        {
            Random random = new Random(seed);
            Map m = new Map(size);

            for (int i = 0; i < count; i++)
            {
                float x = (float)random.NextDouble() * size, y = (float)random.NextDouble() * size;
                float a = baseAngle + ((float)random.NextDouble() * 2 - 1) * angleJitter;
                float len = minLength + (float)random.NextDouble() * (maxLength - minLength);
                float strength = 0.4f + 0.6f * (float)random.NextDouble();
                int steps = (int)len;

                for (int s = 0; s < steps; s++)
                {
                    int px = (int)(x + Math.Cos(a) * s), py = (int)(y + Math.Sin(a) * s);
                    m[px, py] = Math.Max(m[px, py], strength * (1f - Math.Abs(s / len - 0.5f) * 1.2f));
                }
            }

            return m;
        }

        // vertical drips: rust and grime running down from seams
        public static Map Streaks(int size, int seed, int count, float length, float width)
        {
            Random random = new Random(seed);
            Map m = new Map(size);

            for (int i = 0; i < count; i++)
            {
                int x = random.Next(size), y = random.Next(size);
                float len = length * (0.4f + 0.8f * (float)random.NextDouble());
                float w = width * (0.5f + (float)random.NextDouble());

                for (int s = 0; s < len; s++)
                {
                    float fade = 1f - s / len;
                    for (int dx = -(int)w; dx <= (int)w; dx++)
                    {
                        float across = 1f - Math.Abs(dx) / (w + 1f);
                        m[x + dx, y + s] = Math.Max(m[x + dx, y + s], fade * fade * across);
                    }
                }
            }

            return m;
        }

        // ---------------- filters ----------------

        public Map Blur(int radius)
        {
            if (radius <= 0) return this;
            int n = Size;
            float[] tmp = new float[V.Length];
            float inv = 1f / (radius * 2 + 1);

            Parallel.For(0, n, y =>
            {
                float sum = 0;
                for (int k = -radius; k <= radius; k++) sum += this[k, y];
                for (int x = 0; x < n; x++)
                {
                    tmp[y * n + x] = sum * inv;
                    sum += this[x + radius + 1, y] - this[x - radius, y];
                }
            });

            Parallel.For(0, n, x =>
            {
                float sum = 0;
                for (int k = -radius; k <= radius; k++) sum += tmp[((k + n) % n) * n + x];
                for (int y = 0; y < n; y++)
                {
                    V[y * n + x] = sum * inv;
                    sum += tmp[((y + radius + 1) % n) * n + x] - tmp[((y - radius + n) % n) * n + x];
                }
            });

            return this;
        }

        // push every pixel around by two noise maps: turns grids into hand-made looking surfaces
        public Map Warp(Map dx, Map dy, float amount)
        {
            Map src = Copy();
            int n = Size;
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    V[i] = src.Sample(x + (dx.V[i] - 0.5f) * amount, y + (dy.V[i] - 0.5f) * amount);
                }
            });
            return this;
        }

        public Map Levels(float low, float high)
        {
            float range = Math.Max(0.0001f, high - low);
            Each((x, y, v) => MathHelper.Clamp((v - low) / range, 0f, 1f));
            return this;
        }

        public Map Pow(float p) { Each((x, y, v) => (float)Math.Pow(Math.Max(0, v), p)); return this; }
        public Map Invert() { Each((x, y, v) => 1f - v); return this; }
        public Map Scale(float k) { Each((x, y, v) => v * k); return this; }
        public Map Offset(float k) { Each((x, y, v) => v + k); return this; }
        public Map Clamp() { Each((x, y, v) => MathHelper.Clamp(v, 0f, 1f)); return this; }

        public Map SmoothStep(float a, float b)
        {
            Each((x, y, v) => { float t = MathHelper.Clamp((v - a) / (b - a), 0f, 1f); return t * t * (3 - 2 * t); });
            return this;
        }

        public Map Add(Map o, float k = 1f) { Each((x, y, v) => v + o.V[y * Size + x] * k); return this; }
        public Map Mul(Map o) { Each((x, y, v) => v * o.V[y * Size + x]); return this; }
        public Map Max(Map o) { Each((x, y, v) => Math.Max(v, o.V[y * Size + x])); return this; }
        public Map Min(Map o) { Each((x, y, v) => Math.Min(v, o.V[y * Size + x])); return this; }

        // blend towards `o` where `mask` is high
        public Map Lerp(Map o, Map mask) { Each((x, y, v) => MathHelper.Lerp(v, o.V[y * Size + x], mask.V[y * Size + x])); return this; }

        // ---------------- outputs ----------------

        // height -> tangent-space normal map (z up), the "emboss" op
        public Color[] ToNormals(float strength)
        {
            int n = Size;
            Color[] result = new Color[n * n];

            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (this[x + 1, y] - this[x - 1, y]) * strength;
                    float dy = (this[x, y + 1] - this[x, y - 1]) * strength;
                    Vector3 normal = Vector3.Normalize(new Vector3(-dx, -dy, 1f));
                    result[y * n + x] = new Color(normal * 0.5f + new Vector3(0.5f));
                }
            });

            return result;
        }

        // ---------------- helpers ----------------

        private static float Smooth(float t) => t * t * (3 - 2 * t);

        private static float[] Lattice(int f, int seed)
        {
            Random random = new Random(seed);
            float[] l = new float[f * f];
            for (int i = 0; i < l.Length; i++) l[i] = (float)random.NextDouble();
            return l;
        }

        private static void Dot(Map m, float cx, float cy, float r)
        {
            int ri = (int)Math.Ceiling(r) + 1;
            for (int y = -ri; y <= ri; y++)
            {
                for (int x = -ri; x <= ri; x++)
                {
                    float d = (float)Math.Sqrt(x * x + y * y) / r;
                    if (d < 1f)
                    {
                        int px = (int)cx + x, py = (int)cy + y;
                        m[px, py] = Math.Max(m[px, py], (float)Math.Sqrt(1 - d * d));
                    }
                }
            }
        }
    }

    // colour ramp for the "gradient map" op: map a grey value to a colour
    public sealed class Ramp
    {
        private readonly (float At, Vector3 Color)[] _stops;

        public Ramp(params (float, Color)[] stops)
        {
            _stops = new (float, Vector3)[stops.Length];
            for (int i = 0; i < stops.Length; i++)
                _stops[i] = (stops[i].Item1, stops[i].Item2.ToVector3());
        }

        public Vector3 At(float t)
        {
            if (t <= _stops[0].At) return _stops[0].Color;

            for (int i = 1; i < _stops.Length; i++)
            {
                if (t <= _stops[i].At)
                {
                    float k = (t - _stops[i - 1].At) / Math.Max(0.0001f, _stops[i].At - _stops[i - 1].At);
                    return Vector3.Lerp(_stops[i - 1].Color, _stops[i].Color, k);
                }
            }

            return _stops[^1].Color;
        }
    }
}
