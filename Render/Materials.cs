using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TheLostRobotStory.Render
{
    // Trim = pipes, rails, beams and tanks of the set dressing, Lamp = anything that glows on its own
    public enum Surface { Wall, Side, Floor, Back, Trim, Lamp }

    // the four generated maps of one surface, CPU side (generated on a worker thread)
    public sealed class MaterialData
    {
        public int Size;
        public Color[] Albedo;   // rgb colour
        public Color[] Normal;   // rgb tangent normal, a = cavity/AO
        public Color[] Detail;   // r roughness, g metal, b glow mask
    }

    // GPU side
    public sealed class Material
    {
        public Texture2D Albedo, Normal, Detail;
        public Vector3 Glow;
    }

    // Look of one area: colours for the generator plus how the renderer lights it
    public sealed class Palette
    {
        public string Name;
        public Ramp Metal, Concrete;
        public Color Rust, Grime, Paint, Glow;
        public float PaintChance, RustAmount, GlowDensity, Wet;
        public bool GlowCracks, Traces;
        public int Seed;

        // renderer settings
        public Vector3 Ambient, Fog;
        public float FogDensity = 0.0018f, Exposure = 1.0f, Bloom = 0.6f, Saturation = 0.85f;
        public float Scatter = 0.6f;   // how much the air glows round each light (light shafts)
        public float HeatHaze = 0f;    // shimmer over hot areas
        public Vector3 Lift = Vector3.Zero, Gain = Vector3.One;
    }

    public static class Materials
    {
        // bump when a recipe changes so old cache files are ignored
        private const int RecipeVersion = 4;

        public static int TextureSize = 256;

        private static readonly ConcurrentDictionary<string, Task<MaterialData>> Jobs = new();
        private static readonly Dictionary<string, Material> Uploaded = new();

        private static string CacheFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TheLostRobotStory", "texcache");

        // ---------------- palettes ----------------

        private static Color C(int r, int g, int b) => new Color(r, g, b);

        public static Palette For(string atmosphere) => atmosphere switch
        {
            "tunnels" => new Palette
            {
                Name = "tunnels", Seed = 210,
                Metal = new Ramp((0f, C(18, 22, 22)), (0.5f, C(52, 60, 58)), (1f, C(92, 100, 94))),
                Concrete = new Ramp((0f, C(22, 26, 24)), (0.6f, C(58, 64, 58)), (1f, C(86, 92, 82))),
                Rust = C(70, 58, 34), Grime = C(26, 44, 30), Paint = C(60, 80, 60), Glow = C(80, 230, 200),
                PaintChance = 0.05f, RustAmount = 0.35f, GlowDensity = 0.3f, Wet = 0.55f,
                Ambient = new Vector3(0.05f, 0.08f, 0.08f), Fog = new Vector3(0.04f, 0.07f, 0.07f), FogDensity = 0.0026f, Scatter = 1.1f, Exposure = 1.2f,
                Lift = new Vector3(0.00f, 0.01f, 0.01f), Gain = new Vector3(0.92f, 1.02f, 1.0f)
            },
            "lab" => new Palette
            {
                Name = "lab", Seed = 330,
                Metal = new Ramp((0f, C(40, 44, 50)), (0.5f, C(120, 126, 134)), (1f, C(176, 182, 188))),
                Concrete = new Ramp((0f, C(46, 48, 52)), (0.6f, C(104, 108, 114)), (1f, C(150, 154, 158))),
                Rust = C(90, 80, 64), Grime = C(40, 44, 50), Paint = C(200, 204, 210), Glow = C(90, 200, 255),
                PaintChance = 0.35f, RustAmount = 0.08f, GlowDensity = 1f, Wet = 0.1f,
                Ambient = new Vector3(0.07f, 0.08f, 0.10f), Fog = new Vector3(0.05f, 0.07f, 0.10f), FogDensity = 0.0015f, Scatter = 0.45f,
                Saturation = 0.75f, Gain = new Vector3(0.94f, 1.0f, 1.08f)
            },
            "furnace" => new Palette
            {
                Name = "furnace", Seed = 440,
                Metal = new Ramp((0f, C(14, 10, 8)), (0.5f, C(48, 38, 32)), (1f, C(88, 72, 60))),
                Concrete = new Ramp((0f, C(16, 12, 10)), (0.6f, C(46, 38, 32)), (1f, C(72, 60, 50))),
                Rust = C(110, 50, 22), Grime = C(12, 8, 6), Paint = C(140, 90, 30), Glow = C(255, 110, 30),
                PaintChance = 0.08f, RustAmount = 0.6f, GlowDensity = 0.2f, Wet = 0f, GlowCracks = true,
                Ambient = new Vector3(0.09f, 0.05f, 0.03f), Fog = new Vector3(0.12f, 0.05f, 0.02f), FogDensity = 0.0022f, Scatter = 0.9f, HeatHaze = 1f,
                Bloom = 0.9f, Lift = new Vector3(0.015f, 0.005f, 0f), Gain = new Vector3(1.08f, 0.98f, 0.88f)
            },
            "bay" => new Palette
            {
                Name = "bay", Seed = 550,
                Metal = new Ramp((0f, C(16, 20, 30)), (0.5f, C(50, 62, 84)), (1f, C(100, 112, 130))),
                Concrete = new Ramp((0f, C(20, 22, 28)), (0.6f, C(60, 64, 74)), (1f, C(96, 100, 110))),
                Rust = C(90, 64, 44), Grime = C(18, 20, 26), Paint = C(36, 62, 110), Glow = C(150, 200, 255),
                PaintChance = 0.5f, RustAmount = 0.25f, GlowDensity = 0.7f, Wet = 0.2f,
                Ambient = new Vector3(0.05f, 0.06f, 0.10f), Fog = new Vector3(0.03f, 0.05f, 0.10f), Exposure = 1.12f,
                Gain = new Vector3(0.92f, 0.98f, 1.1f)
            },
            "core" => new Palette
            {
                Name = "core", Seed = 660,
                Metal = new Ramp((0f, C(6, 6, 8)), (0.5f, C(24, 22, 28)), (1f, C(60, 56, 64))),
                Concrete = new Ramp((0f, C(8, 8, 10)), (0.6f, C(28, 26, 30)), (1f, C(50, 46, 52))),
                Rust = C(40, 20, 24), Grime = C(4, 4, 6), Paint = C(30, 26, 34), Glow = C(255, 40, 70),
                PaintChance = 0.1f, RustAmount = 0.05f, GlowDensity = 1.4f, Wet = 0.6f, Traces = true,
                Ambient = new Vector3(0.05f, 0.03f, 0.04f), Fog = new Vector3(0.08f, 0.02f, 0.04f), FogDensity = 0.002f, Scatter = 0.8f, HeatHaze = 0.25f, Exposure = 1.2f,
                Bloom = 1.0f, Saturation = 0.9f, Gain = new Vector3(1.06f, 0.94f, 0.98f)
            },
            "haven" => new Palette
            {
                Name = "haven", Seed = 770,
                Metal = new Ramp((0f, C(24, 16, 14)), (0.5f, C(78, 58, 48)), (1f, C(130, 104, 84))),
                Concrete = new Ramp((0f, C(26, 20, 18)), (0.6f, C(70, 58, 50)), (1f, C(110, 94, 80))),
                Rust = C(120, 62, 30), Grime = C(30, 20, 16), Paint = C(150, 50, 70), Glow = C(255, 190, 110),
                PaintChance = 0.25f, RustAmount = 0.5f, GlowDensity = 0.6f, Wet = 0.05f,
                Ambient = new Vector3(0.10f, 0.07f, 0.05f), Fog = new Vector3(0.10f, 0.06f, 0.04f), FogDensity = 0.0014f,
                Saturation = 0.95f, Lift = new Vector3(0.01f, 0.005f, 0f), Gain = new Vector3(1.06f, 1.0f, 0.9f)
            },
            _ => new Palette // factory
            {
                Name = "factory", Seed = 110,
                Metal = new Ramp((0f, C(16, 18, 22)), (0.5f, C(60, 66, 74)), (1f, C(118, 124, 132))),
                Concrete = new Ramp((0f, C(20, 20, 22)), (0.6f, C(62, 62, 64)), (1f, C(98, 96, 94))),
                Rust = C(104, 58, 30), Grime = C(14, 14, 16), Paint = C(170, 130, 30), Glow = C(255, 170, 60),
                PaintChance = 0.12f, RustAmount = 0.35f, GlowDensity = 0.5f, Wet = 0.15f,
                Ambient = new Vector3(0.06f, 0.065f, 0.08f), Fog = new Vector3(0.05f, 0.055f, 0.07f),
                Gain = new Vector3(0.98f, 1.0f, 1.04f)
            }
        };

        // ---------------- loading ----------------

        // start generating (or reading from cache) every surface of an area in the background
        public static void Prepare(string atmosphere)
        {
            Palette palette = For(atmosphere);
            foreach (Surface s in Enum.GetValues<Surface>())
                Job(palette, s);
        }

        public static float Progress(string atmosphere)
        {
            Palette palette = For(atmosphere);
            int done = 0, total = 0;
            foreach (Surface s in Enum.GetValues<Surface>())
            {
                total++;
                if (Job(palette, s).IsCompleted) done++;
            }
            return done / (float)total;
        }

        public static bool Ready(string atmosphere) => Progress(atmosphere) >= 1f;

        // GPU textures for a surface; null until the worker has finished
        public static Material Get(GraphicsDevice device, string atmosphere, Surface surface)
        {
            Palette palette = For(atmosphere);
            string key = Key(palette, surface);

            if (Uploaded.TryGetValue(key, out Material m))
                return m;

            Task<MaterialData> job = Job(palette, surface);
            if (!job.IsCompleted)
                return null;

            MaterialData data = job.Result;
            m = new Material
            {
                Albedo = Upload(device, data.Size, data.Albedo),
                Normal = Upload(device, data.Size, data.Normal),
                Detail = Upload(device, data.Size, data.Detail),
                Glow = palette.Glow.ToVector3() * 2.5f
            };

            Uploaded[key] = m;
            return m;
        }

        private static Texture2D Upload(GraphicsDevice device, int size, Color[] pixels)
        {
            Texture2D t = new Texture2D(device, size, size, true, SurfaceFormat.Color);
            t.SetData(pixels);

            // mip chain by hand (SetData only fills level 0): keeps distant faces from shimmering
            Color[] level = pixels;
            int s = size;
            for (int mip = 1; s > 1; mip++)
            {
                int half = s / 2;
                Color[] next = new Color[half * half];
                for (int y = 0; y < half; y++)
                {
                    for (int x = 0; x < half; x++)
                    {
                        Vector4 sum =
                            level[(y * 2) * s + x * 2].ToVector4() + level[(y * 2) * s + x * 2 + 1].ToVector4() +
                            level[(y * 2 + 1) * s + x * 2].ToVector4() + level[(y * 2 + 1) * s + x * 2 + 1].ToVector4();
                        next[y * half + x] = new Color(sum * 0.25f);
                    }
                }
                t.SetData(mip, null, next, 0, next.Length);
                level = next;
                s = half;
            }

            return t;
        }

        private static string Key(Palette p, Surface s) => $"{p.Name}_{s}_{TextureSize}_v{RecipeVersion}";

        private static Task<MaterialData> Job(Palette palette, Surface surface) =>
            Jobs.GetOrAdd(Key(palette, surface), key => Task.Run(() => LoadOrGenerate(key, palette, surface)));

        private static MaterialData LoadOrGenerate(string key, Palette palette, Surface surface)
        {
            string file = Path.Combine(CacheFolder, key + ".bin");

            try
            {
                if (File.Exists(file))
                {
                    MaterialData cached = ReadCache(file);
                    if (cached != null && cached.Size == TextureSize)
                        return cached;
                }
            }
            catch (Exception) { /* broken cache file: just make it again */ }

            MaterialData data = Generate(palette, surface, TextureSize);

            try
            {
                Directory.CreateDirectory(CacheFolder);
                WriteCache(file, data);
            }
            catch (Exception) { /* read-only disk etc: fine, it's only a cache */ }

            return data;
        }

        private static void WriteCache(string file, MaterialData d)
        {
            using var w = new BinaryWriter(File.Create(file));
            w.Write(0x544C5253); // "TLRS"
            w.Write(d.Size);
            foreach (Color[] map in new[] { d.Albedo, d.Normal, d.Detail })
                foreach (Color c in map) w.Write(c.PackedValue);
        }

        private static MaterialData ReadCache(string file)
        {
            using var r = new BinaryReader(File.OpenRead(file));
            if (r.ReadInt32() != 0x544C5253) return null;
            int size = r.ReadInt32();
            var d = new MaterialData { Size = size };
            Color[] Read()
            {
                Color[] map = new Color[size * size];
                for (int i = 0; i < map.Length; i++) map[i] = new Color { PackedValue = r.ReadUInt32() };
                return map;
            }
            d.Albedo = Read(); d.Normal = Read(); d.Detail = Read();
            return d;
        }

        // ---------------- recipes ----------------

        public static MaterialData Generate(Palette p, Surface surface, int n)
        {
            int seed = p.Seed + (int)surface * 97;
            return surface switch
            {
                Surface.Wall => Wall(p, n, seed),
                Surface.Side => Side(p, n, seed),
                Surface.Floor => Floor(p, n, seed),
                Surface.Trim => Trim(p, n, seed),
                Surface.Lamp => Lamp(p, n, seed),
                _ => Back(p, n, seed)
            };
        }

        // big structural plates on the face of the rock, with rivets, rust and drips
        private static MaterialData Wall(Palette p, int n, int seed)
        {
            float k = n / 256f;
            Map plates = Map.Plates(n, seed, 2, 2, 2.5f * k, 6f * k, out Map ids, stagger: true);
            Map warpX = Map.Noise(n, seed + 11, 4, 3), warpY = Map.Noise(n, seed + 12, 4, 3);
            plates.Warp(warpX, warpY, 3f * k);

            Map broad = Map.Noise(n, seed + 1, 4, 5);
            Map fine = Map.Noise(n, seed + 2, 32, 3);
            Map rivets = Map.Rivets(n, 2, 2, 8f * k, 2.4f * k, 4);
            Map dents = Map.Cells(n, seed + 3, 30).Invert().Pow(6f);
            Map scratches = Map.Scratches(n, seed + 4, (int)(60 * k * k), 8 * k, 40 * k, 0.4f).Blur(0);

            Map seams = plates.Copy().Invert().Blur((int)(4 * k)).Levels(0f, 0.6f);
            Map drips = Map.Streaks(n, seed + 5, (int)(36 * k), 110 * k, 1.5f * k).Blur((int)k).Mul(broad.Copy().Levels(0.3f, 0.7f));
            Map rust = broad.Copy().Warp(warpY, warpX, 30 * k).Add(seams, 0.5f).Add(fine, 0.25f)
                .SmoothStep(1.15f - p.RustAmount * 0.6f, 1.35f - p.RustAmount * 0.6f);

            Map height = plates.Copy().Scale(0.55f).Add(rivets, 0.4f).Add(fine, 0.05f).Add(dents, -0.06f).Add(scratches, -0.05f).Add(rust, -0.04f);

            // paint flakes off in patches, bare metal shows on the bevels
            Map chips = Map.Noise(n, seed + 6, 16, 4).Add(fine, 0.3f).SmoothStep(0.62f, 0.7f);
            Map edges = plates.Copy();
            for (int j = 0; j < edges.V.Length; j++) edges.V[j] = edges.V[j] > 0.02f && edges.V[j] < 0.85f ? 1f : 0f;
            edges.Mul(Map.Noise(n, seed + 7, 64, 2).SmoothStep(0.45f, 0.6f));
            Map grunge = Map.Noise(n, seed + 8, 2, 6, 0.6f).Levels(0.15f, 0.85f);
            Map sag = Map.Plates(n, seed, 2, 2, 0f, 64f * k, out _, stagger: true).Invert(); // darker towards plate edges

            return Compose(n, height, 5f, (i, a) =>
            {
                float shade = 0.8f + 0.3f * ids.V[i] + 0.25f * (fine.V[i] - 0.5f);
                Vector3 c = p.Metal.At(MathHelper.Clamp(broad.V[i] * 0.55f + fine.V[i] * 0.3f + 0.1f, 0f, 1f)) * shade;

                bool painted = ids.V[i] < p.PaintChance;
                if (painted)
                {
                    Vector3 paint = p.Paint.ToVector3() * (0.65f + 0.3f * fine.V[i]);
                    paint = Vector3.Lerp(paint, new Vector3((paint.X + paint.Y + paint.Z) / 3f), 0.35f);
                    c = Vector3.Lerp(c, paint, (1f - chips.V[i]) * (1f - scratches.V[i]));
                }

                c = Vector3.Lerp(c, p.Metal.At(1f) * 1.2f, edges.V[i] * 0.45f);
                c *= 0.6f + 0.4f * grunge.V[i];
                c *= 1f - sag.V[i] * 0.25f;

                c = Vector3.Lerp(c, p.Rust.ToVector3() * (0.6f + 0.6f * fine.V[i]), rust.V[i]);
                c = Vector3.Lerp(c, p.Grime.ToVector3(), MathHelper.Clamp(seams.V[i] * 0.7f + drips.V[i] * 0.6f, 0f, 0.85f));
                c += new Vector3(scratches.V[i] * 0.12f * (1f - rust.V[i]));

                float rough = MathHelper.Clamp(0.42f + fine.V[i] * 0.2f + rust.V[i] * 0.45f + drips.V[i] * 0.15f + (1f - grunge.V[i]) * 0.15f - scratches.V[i] * 0.2f - edges.V[i] * 0.2f - p.Wet * 0.25f, 0.08f, 1f);
                float metal = (1f - rust.V[i]) * (painted ? MathHelper.Lerp(0.15f, 0.85f, chips.V[i]) : 0.85f);
                return (c, rough, metal, 0f, 1f - seams.V[i] * 0.6f);
            });
        }

        // poured concrete tunnel walls: pores, cracks, tie holes, water stains
        private static MaterialData Side(Palette p, int n, int seed)
        {
            float k = n / 256f;
            Map broad = Map.Noise(n, seed + 1, 4, 6, 0.55f);
            Map fine = Map.Noise(n, seed + 2, 64, 2);
            Map pores = Map.Cells(n, seed + 3, 900).Levels(0f, 0.22f).Invert().Pow(2f).Mul(Map.Noise(n, seed + 9, 16, 3).SmoothStep(0.5f, 0.62f));
            Map cracks = Map.Cells(n, seed + 4, 10, borders: true);
            cracks.Warp(Map.Noise(n, seed + 5, 8, 3), Map.Noise(n, seed + 6, 8, 3), 14 * k).Levels(0f, 0.05f).Invert();
            Map crackMask = broad.Copy().SmoothStep(0.45f, 0.65f);
            cracks.Mul(crackMask);

            Map ties = Map.Rivets(n, 2, 2, 22f * k, 3.2f * k, 2);
            Map stains = Map.Streaks(n, seed + 7, (int)(24 * k), 160 * k, 3f * k).Blur((int)(2 * k)).Mul(broad.Copy().Levels(0.2f, 0.8f));
            Map boards = Map.Plates(n, seed + 8, 1, 4, 0.8f * k, 1.5f * k, out _); // shuttering lines

            Map grunge = Map.Noise(n, seed + 10, 2, 6, 0.6f).Levels(0.15f, 0.85f);
            Map height = broad.Copy().Scale(0.25f).Add(fine, 0.08f).Add(pores, -0.15f).Add(cracks, -0.45f).Add(ties, -0.35f).Add(boards, 0.06f);

            return Compose(n, height, 4f, (i, a) =>
            {
                Vector3 c = p.Concrete.At(MathHelper.Clamp(broad.V[i] * 0.6f + fine.V[i] * 0.4f, 0f, 1f)) * (0.65f + 0.35f * grunge.V[i]);
                c *= 1f - pores.V[i] * 0.3f - cracks.V[i] * 0.5f - ties.V[i] * 0.5f;
                c = Vector3.Lerp(c, p.Grime.ToVector3(), MathHelper.Clamp(stains.V[i] * 0.8f, 0f, 0.8f));

                float glow = p.GlowCracks ? cracks.V[i] * MathHelper.Clamp(broad.V[i] * 2f - 0.7f, 0f, 1f) : 0f;
                float rough = MathHelper.Clamp(0.88f - stains.V[i] * p.Wet * 0.9f - p.Wet * 0.3f, 0.15f, 1f);
                return (c, rough, 0f, glow, 1f - cracks.V[i] * 0.5f - pores.V[i] * 0.2f);
            });
        }

        // diamond tread plate, worn shiny where feet go
        private static MaterialData Floor(Palette p, int n, int seed)
        {
            float k = n / 256f;
            float cell = 16f * k;
            Map tread = new Map(n);

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int cx = (int)(x / cell), cy = (int)(y / cell);
                    float lx = x / cell - cx - 0.5f, ly = y / cell - cy - 0.5f;
                    // alternate the lozenge direction like real tread plate
                    float ax = (cx + cy) % 2 == 0 ? lx + ly : lx - ly;
                    float bx = (cx + cy) % 2 == 0 ? lx - ly : lx + ly;
                    float d = Math.Abs(ax) * 2.2f + Math.Abs(bx) * 6f;
                    tread[x, y] = MathHelper.Clamp(1.2f - d, 0f, 1f);
                }
            }

            Map broad = Map.Noise(n, seed + 1, 4, 5);
            Map fine = Map.Noise(n, seed + 2, 32, 3);
            Map wear = broad.Copy().Levels(0.35f, 0.75f);
            Map plates = Map.Plates(n, seed + 3, 2, 1, 1.5f * k, 2f * k, out Map ids);
            Map rust = broad.Copy().Add(fine, 0.4f).Add(plates.Copy().Invert().Blur((int)(3 * k)), 0.6f)
                .SmoothStep(1.2f - p.RustAmount * 0.5f, 1.4f - p.RustAmount * 0.5f);
            Map dirt = tread.Copy().Invert().Blur((int)k).Mul(broad.Copy().Invert().Levels(0.2f, 0.9f));

            Map height = tread.Copy().Scale(0.35f).Add(plates, 0.4f).Add(fine, 0.05f).Add(rust, -0.05f);

            return Compose(n, height, 4f, (i, a) =>
            {
                Vector3 c = p.Metal.At(MathHelper.Clamp(0.25f + fine.V[i] * 0.3f + ids.V[i] * 0.15f, 0f, 1f)) * (0.7f + 0.3f * broad.V[i]);
                c = Vector3.Lerp(c, p.Metal.At(1f) * 1.15f, tread.V[i] * wear.V[i] * 0.7f);
                c = Vector3.Lerp(c, p.Rust.ToVector3() * (0.5f + 0.5f * fine.V[i]), rust.V[i] * 0.85f);
                c = Vector3.Lerp(c, p.Grime.ToVector3(), MathHelper.Clamp(dirt.V[i] * 0.8f, 0f, 0.8f));

                float rough = MathHelper.Clamp(0.55f - tread.V[i] * wear.V[i] * 0.35f + rust.V[i] * 0.4f - p.Wet * 0.3f, 0.06f, 1f);
                return (c, rough, 0.9f * (1f - rust.V[i]), 0f, 1f - dirt.V[i] * 0.5f);
            });
        }

        // the recessed back wall: tall panels, vents, cable runs and small status lights
        private static MaterialData Back(Palette p, int n, int seed)
        {
            float k = n / 256f;
            Map panels = Map.Plates(n, seed, 4, 2, 2f * k, 3f * k, out Map ids, stagger: true);
            Map broad = Map.Noise(n, seed + 1, 4, 5);
            Map fine = Map.Noise(n, seed + 2, 32, 3);

            // vent slots on some panels
            Map vents = new Map(n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float slot = ((y / (4f * k)) % 1f) < 0.45f ? 1f : 0f;
                    float id = ids[x, y];
                    vents[x, y] = id > 0.78f && panels[x, y] > 0.9f && ((x / (n / 8f)) % 1f) is > 0.25f and < 0.75f ? slot : 0f;
                }

            Map cables = Map.Scratches(n, seed + 3, (int)(6 * k), 60 * k, 220 * k, 0.15f, (float)Math.PI / 2f).Blur((int)k).Levels(0f, 0.5f);
            Map traces = p.Traces
                ? Map.Scratches(n, seed + 6, (int)(50 * k), 12 * k, 70 * k, 0f, 0f).Max(Map.Scratches(n, seed + 7, (int)(40 * k), 12 * k, 60 * k, 0f, (float)Math.PI / 2f))
                : new Map(n);
            Map lights = new Map(n);
            Random random = new Random(seed + 4);
            int count = (int)(10 * p.GlowDensity * k * k);
            for (int i = 0; i < count; i++)
            {
                int x = random.Next(n), y = random.Next(n);
                if (panels[x, y] < 0.9f) continue;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        lights[x + dx, y + dy] = Math.Max(lights[x + dx, y + dy], (Math.Abs(dx) + Math.Abs(dy) == 2) ? 0.4f : 1f);
            }

            Map drips = Map.Streaks(n, seed + 5, (int)(30 * k), 140 * k, 1.5f * k).Blur((int)k).Mul(broad.Copy().Levels(0.25f, 0.75f));
            Map seams = panels.Copy().Invert().Blur((int)(3 * k)).Levels(0f, 0.6f);

            Map height = panels.Copy().Scale(0.45f).Add(vents, -0.3f).Add(cables, 0.35f).Add(fine, 0.04f).Add(traces, 0.08f);

            return Compose(n, height, 4.5f, (i, a) =>
            {
                Vector3 c = p.Metal.At(MathHelper.Clamp(broad.V[i] * 0.45f + fine.V[i] * 0.25f + ids.V[i] * 0.15f, 0f, 1f)) * (0.5f + 0.35f * broad.V[i]);
                c *= 1f - vents.V[i] * 0.75f;
                c = Vector3.Lerp(c, new Vector3(0.04f), cables.V[i] * 0.9f);
                c = Vector3.Lerp(c, p.Rust.ToVector3() * 0.7f, MathHelper.Clamp(seams.V[i] * p.RustAmount, 0f, 1f));
                c = Vector3.Lerp(c, p.Grime.ToVector3(), MathHelper.Clamp(drips.V[i] * 0.7f + seams.V[i] * 0.4f, 0f, 0.85f));

                float glow = Math.Max(lights.V[i], traces.V[i] * 0.8f);
                float rough = MathHelper.Clamp(0.5f + fine.V[i] * 0.2f + drips.V[i] * 0.2f - cables.V[i] * 0.2f - p.Wet * 0.2f, 0.1f, 1f);
                return (c, rough, 0.6f * (1f - cables.V[i]), glow, 1f - seams.V[i] * 0.5f - vents.V[i] * 0.4f);
            });
        }

        // machined metal for the set dressing. u runs along a pipe or beam, v round it:
        // long brushed streaks, painted bands, bolt rings and a bit of rust
        private static MaterialData Trim(Palette p, int n, int seed)
        {
            float k = n / 256f;
            Map broad = Map.Noise(n, seed + 1, 4, 5);
            Map fine = Map.Noise(n, seed + 2, 32, 3);
            Map brushed = Map.Scratches(n, seed + 3, (int)(260 * k * k), 30 * k, 140 * k, 0.02f).Blur(0);
            Map rust = broad.Copy().Add(fine, 0.35f).SmoothStep(1.2f - p.RustAmount * 0.55f, 1.4f - p.RustAmount * 0.55f);
            Map grunge = Map.Noise(n, seed + 4, 2, 6, 0.6f).Levels(0.15f, 0.85f);

            // a joint every quarter of the tile along the length, with a ring of bolts
            Map joints = new Map(n);
            Map bolts = new Map(n);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float u = (x % (n / 4)) / (float)(n / 4);
                    float d = Math.Min(u, 1f - u) * (n / 4);
                    joints[x, y] = MathHelper.Clamp(1.5f - d / k, 0f, 1f);
                    float by = (y % (n / 8)) - n / 16f;
                    float bx = d - 6 * k;
                    bolts[x, y] = MathHelper.Clamp(1.2f - (float)Math.Sqrt(bx * bx + by * by) / (2.2f * k), 0f, 1f);
                }
            }

            Map height = joints.Copy().Scale(-0.25f).Add(bolts, 0.35f).Add(brushed, 0.04f).Add(fine, 0.04f).Add(rust, -0.04f);

            return Compose(n, height, 4f, (i, a) =>
            {
                int y = i / n;
                // every other band of the tile (v) is painted in the area colour
                bool painted = ((y * 4 / n) % 2 == 0) && p.PaintChance > 0.1f;
                Vector3 c = p.Metal.At(MathHelper.Clamp(0.45f + broad.V[i] * 0.3f + brushed.V[i] * 0.2f, 0f, 1f)) * (0.75f + 0.25f * grunge.V[i]);
                if (painted)
                    c = Vector3.Lerp(c, p.Paint.ToVector3() * (0.6f + 0.3f * fine.V[i]), 0.55f);
                c *= 1f - joints.V[i] * 0.45f;
                c = Vector3.Lerp(c, p.Rust.ToVector3() * (0.5f + 0.5f * fine.V[i]), rust.V[i] * 0.8f);
                c += new Vector3(bolts.V[i] * 0.06f);

                float rough = MathHelper.Clamp(0.32f + fine.V[i] * 0.15f + rust.V[i] * 0.5f - brushed.V[i] * 0.12f + (1f - grunge.V[i]) * 0.15f - p.Wet * 0.15f, 0.08f, 1f);
                float metal = (1f - rust.V[i]) * (painted ? 0.35f : 0.9f);
                return (c, rough, metal, 0f, 1f - joints.V[i] * 0.5f);
            });
        }

        // lamp glass and indicator strips: glows in the area's light colour
        private static MaterialData Lamp(Palette p, int n, int seed)
        {
            Map fine = Map.Noise(n, seed + 1, 16, 3);
            Map ribs = new Map(n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    ribs[x, y] = (x / (n / 32)) % 2 == 0 ? 0.15f : 0f;

            return Compose(n, ribs, 2f, (i, a) =>
            {
                Vector3 c = Vector3.Lerp(p.Glow.ToVector3(), Vector3.One, 0.35f);
                return (c, 0.15f, 0f, 0.75f + 0.25f * fine.V[i] - ribs.V[i], 1f);
            });
        }

        // turns the per-pixel recipe into the three packed maps
        private static MaterialData Compose(int n, Map height, float bump,
            Func<int, int, (Vector3 color, float rough, float metal, float glow, float cavity)> pixel)
        {
            var d = new MaterialData { Size = n, Albedo = new Color[n * n], Detail = new Color[n * n] };
            Color[] normals = height.ToNormals(bump * n / 256f);

            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    var (color, rough, metal, glow, cavity) = pixel(i, 0);
                    d.Albedo[i] = new Color(Vector3.Clamp(color, Vector3.Zero, Vector3.One));
                    d.Detail[i] = new Color(rough, metal, MathHelper.Clamp(glow, 0f, 1f), 1f);
                    Color nm = normals[i];
                    nm.A = (byte)(MathHelper.Clamp(cavity, 0f, 1f) * 255);
                    normals[i] = nm;
                }
            });

            d.Normal = normals;
            return d;
        }
    }
}
