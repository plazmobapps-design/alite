using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Procedural, seamlessly tiling material textures for the ground mode, generated once per biome on the CPU:
/// <list type="bullet">
/// <item>albedo maps hold a colour <i>modulation</i> (0.5 = unchanged, so the biome palette stays in charge) and a height in alpha;</item>
/// <item>normal maps hold a tangent-space normal in rgb and roughness in alpha.</item>
/// </list>
/// Layers: biome ground (grass and soil, sand ripples, snow crust, cracked basalt, spongy alien moss), layered rock,
/// riveted metal panels, and fibrous bark / organic.
/// </summary>
public static class SurfaceMaterials
{
    public const int Size = 512;

    public sealed record Layer(Color[] Albedo, Color[]? Normal);

    private static readonly Dictionary<string, Layer> Cache = [];

    public static Layer Ground(int biome) => Get($"ground{biome}", () => biome switch
    {
        2 => Sand(),
        3 => Snow(),
        4 => Basalt(),
        5 => Spongy(),
        _ => Soil()
    });

    public static Layer Rock(int biome) => Get($"rock{biome}", () => RockLayer(biome));
    public static Layer Metal() => Get("metal", MetalPanels);
    public static Layer Bark() => Get("bark", BarkLayer);

    private static Layer Get(string key, Func<Layer> make)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var l)) Cache[key] = l = make();
            return l;
        }
    }

    // ---------------- tiling noise ----------------

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
        }
    }

    private static int Wrap(int i, int p) => ((i % p) + p) % p;

    /// <summary>Value noise on a lattice that repeats every <paramref name="period"/> cells; (u, v) in [0, 1).</summary>
    private static float Noise(float u, float v, int period, int seed)
    {
        float x = u * period, y = v * period;
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int x0 = Wrap(xi, period), x1 = Wrap(xi + 1, period), y0 = Wrap(yi, period), y1 = Wrap(yi + 1, period);
        float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    private static float Fbm(float u, float v, int period, int octaves, int seed, float gain = 0.5f)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            sum += Noise(u, v, period, seed + o * 31) * amp;
            norm += amp;
            amp *= gain;
            period *= 2;
        }
        return sum / norm;
    }

    /// <summary>Tiling Worley noise: distance to the nearest and second-nearest feature point (in cell units) and the nearest cell's id.</summary>
    private static (float d1, float d2, float id) Voronoi(float u, float v, int cells, int seed, float jitter = 0.85f)
    {
        float x = u * cells, y = v * cells;
        int xi = (int)MathF.Floor(x), yi = (int)MathF.Floor(y);
        float d1 = 9f, d2 = 9f, id = 0f;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int cx = xi + i, cy = yi + j;
                int wx = Wrap(cx, cells), wy = Wrap(cy, cells);
                float px = cx + 0.5f + (Hash(wx, wy, seed) - 0.5f) * jitter;
                float py = cy + 0.5f + (Hash(wx, wy, seed + 7) - 0.5f) * jitter;
                float d = MathF.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < d1) { d2 = d1; d1 = d; id = Hash(wx, wy, seed + 13); }
                else if (d < d2) d2 = d;
            }
        return (d1, d2, id);
    }

    private static float S(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    // ---------------- assembly ----------------

    /// <summary>Runs <paramref name="px"/> per texel → (colour modulation, height, roughness), then derives normals from the height.</summary>
    private static Layer Make(Func<float, float, (Vector3 mod, float h, float rough)> px, float bump, bool normals = true)
    {
        int n = Size;
        var mod = new Vector3[n * n];
        var h = new float[n * n];
        var rough = new float[n * n];
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; x++)
            {
                var (m, hh, r) = px((x + 0.5f) / n, (y + 0.5f) / n);
                int i = y * n + x;
                mod[i] = m; h[i] = hh; rough[i] = r;
            }
        });
        var alb = new Color[n * n];
        for (int i = 0; i < alb.Length; i++)
            alb[i] = new Color((byte)Math.Clamp((int)(mod[i].X * 127.5f), 0, 255), (byte)Math.Clamp((int)(mod[i].Y * 127.5f), 0, 255),
                (byte)Math.Clamp((int)(mod[i].Z * 127.5f), 0, 255), (byte)Math.Clamp((int)(h[i] * 255f), 0, 255));
        if (!normals) return new Layer(alb, null);
        var nrm = new Color[n * n];
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; x++)
            {
                float hl = h[y * n + (x + n - 1) % n], hr = h[y * n + (x + 1) % n];
                float hd = h[((y + n - 1) % n) * n + x], hu = h[((y + 1) % n) * n + x];
                var v = Vector3.Normalize(new Vector3((hl - hr) * bump, (hd - hu) * bump, 1f));
                nrm[y * n + x] = new Color((byte)((v.X * 0.5f + 0.5f) * 255f), (byte)((v.Y * 0.5f + 0.5f) * 255f), (byte)((v.Z * 0.5f + 0.5f) * 255f),
                    (byte)Math.Clamp((int)(rough[y * n + x] * 255f), 0, 255));
            }
        });
        return new Layer(alb, nrm);
    }

    // ---------------- layers ----------------

    /// <summary>Earth-like: soil with grass clumps, pebbles and dark loam.</summary>
    private static Layer Soil() => Make((u, v) =>
    {
        float big = Fbm(u, v, 4, 4, 11);
        float clump = Fbm(u, v, 16, 3, 12);
        var (d1, _, id) = Voronoi(u, v, 22, 13);
        float pebble = id > 0.86f ? S(0.36f, 0.14f, d1) * (0.5f + 0.5f * Fbm(u, v, 8, 2, 15)) : 0f;
        float grain = Noise(u, v, 128, 14);
        float grassy = S(0.42f, 0.62f, clump * 0.7f + big * 0.3f);
        float h = 0.35f + 0.25f * clump + 0.15f * grain + pebble * 0.45f;
        Vector3 soil = new(1.02f, 0.92f, 0.78f), grass = new(0.92f, 1.10f, 0.86f), stone = new(1.12f, 1.08f, 1.04f);
        Vector3 m = Vector3.Lerp(soil, grass, grassy) * (0.86f + 0.24f * grain);
        m = Vector3.Lerp(m, stone * (0.9f + 0.2f * id), pebble * 0.8f);
        return (m, h, 0.92f - pebble * 0.3f);
    }, 3.2f);

    /// <summary>Desert: wind ripples over fine grains.</summary>
    private static Layer Sand() => Make((u, v) =>
    {
        float warp = Fbm(u, v, 3, 3, 21);
        float rip = 0.5f + 0.5f * MathF.Sin(MathF.Tau * (9f * v + 2.2f * warp + 1f * u));
        rip = MathF.Pow(rip, 1.6f);
        float grain = Noise(u, v, 256, 22) * 0.6f + Noise(u, v, 96, 23) * 0.4f;
        float h = 0.25f + 0.5f * rip + 0.12f * grain;
        Vector3 m = new Vector3(1.0f, 0.97f, 0.93f) * (0.9f + 0.14f * rip + 0.1f * grain);
        return (m, h, 0.96f);
    }, 2.4f);

    /// <summary>Ice world: wind-packed snow crust with sastrugi and icy glints (low roughness).</summary>
    private static Layer Snow() => Make((u, v) =>
    {
        float warp = Fbm(u, v, 4, 3, 31);
        float sast = MathF.Pow(0.5f + 0.5f * MathF.Sin(MathF.Tau * (5f * u + 1.6f * warp)), 3f);
        float soft = Fbm(u, v, 8, 4, 32);
        var (d1, d2, _) = Voronoi(u, v, 10, 33);
        float crust = S(0.0f, 0.12f, d2 - d1);
        float h = 0.3f + 0.34f * soft + 0.25f * sast + 0.025f * crust * soft;
        Vector3 m = Vector3.Lerp(new Vector3(0.88f, 0.94f, 1.08f), new Vector3(1.04f, 1.03f, 1.0f), S(0.3f, 0.7f, h));
        return (m, h, 0.45f + 0.35f * soft);
    }, 2.6f);

    /// <summary>Volcanic: basalt plates split by a crack network, with ash in the cracks.</summary>
    private static Layer Basalt() => Make((u, v) =>
    {
        var (d1, d2, id) = Voronoi(u, v, 9, 41, 0.9f);
        float edge = d2 - d1;
        float crack = S(0.09f, 0.0f, edge);
        var (e1, e2, _) = Voronoi(u, v, 27, 42);
        float fine = S(0.05f, 0.0f, e2 - e1) * 0.5f;
        float grain = Fbm(u, v, 32, 3, 43);
        float h = 0.65f + 0.15f * grain + 0.1f * id - crack * 0.6f - fine * 0.2f;
        Vector3 m = new Vector3(1f, 0.98f, 0.97f) * (0.85f + 0.22f * grain + 0.1f * id) * (1f - crack * 0.55f - fine * 0.2f);
        return (m, h, 0.7f + 0.25f * crack);
    }, 4.2f);

    /// <summary>Exotic: spongy, bulbous alien moss with pitted pores.</summary>
    private static Layer Spongy() => Make((u, v) =>
    {
        var (d1, _, id) = Voronoi(u, v, 14, 51);
        float dome = S(0.75f, 0.0f, d1);
        var (p1, _, pid) = Voronoi(u, v, 40, 52);
        float pore = pid > 0.55f ? S(0.22f, 0.08f, p1) : 0f;
        float big = Fbm(u, v, 4, 3, 53);
        float h = 0.25f + 0.55f * dome - pore * 0.35f + 0.1f * big;
        Vector3 hue = Vector3.Lerp(new Vector3(0.95f, 1.06f, 1.08f), new Vector3(1.08f, 0.95f, 1.06f), id);
        Vector3 m = hue * (0.82f + 0.3f * dome) * (1f - pore * 0.45f);
        return (m, h, 0.55f + 0.3f * (1f - dome));
    }, 3.6f);

    /// <summary>Layered rock: strata (v runs up the cliff under triplanar mapping), fractures and grit.</summary>
    private static Layer RockLayer(int biome) => Make((u, v) =>
    {
        float warp = Fbm(u, v, 2, 3, 61 + biome);
        float strata = 0.5f + 0.5f * MathF.Sin(MathF.Tau * (7f * v + 1.4f * warp));
        float body = Fbm(u, v, 4, 5, 62 + biome);
        // Fractures: a sparse, wandering crack network (warped Worley edges, only where noise lets them through)
        float wu = u + 0.06f * (Fbm(u, v, 4, 2, 66) - 0.5f), wv = v + 0.06f * (Fbm(u, v, 4, 2, 67) - 0.5f);
        var (d1, d2, id) = Voronoi(wu, wv, 4, 63 + biome, 0.95f);
        float gate = S(0.45f, 0.65f, Fbm(u, v, 3, 2, 68));
        float crack = S(0.035f, 0.0f, d2 - d1) * gate;
        float grit = Noise(u, v, 128, 64) * 0.6f + Noise(u, v, 48, 65) * 0.4f;
        float chips = Fbm(u, v, 16, 3, 69);
        float h = 0.45f + 0.32f * body + 0.12f * strata + 0.12f * chips + 0.04f * id - crack * 0.35f + 0.05f * grit;
        float band = biome == 3 ? 0.06f : 0.12f;
        Vector3 m = new Vector3(1f, 0.99f, 0.97f) * (0.8f + 0.32f * body + band * (strata - 0.5f) * 2f + 0.1f * (chips - 0.5f) + 0.06f * grit) * (1f - crack * 0.4f);
        if (biome == 3) m *= new Vector3(0.96f, 1f, 1.05f);
        return (m, h, 0.85f - 0.2f * body);
    }, 5.0f);

    /// <summary>Riveted metal plates (texture spans 2 m): seams, rivets, scratches, grime and per-plate wear.</summary>
    private static Layer MetalPanels() => Make((u, v) =>
    {
        // Plates: 2 across x 4 down, offset every other row
        float rows = 4f, cols = 2f;
        float ry = v * rows;
        int row = (int)MathF.Floor(ry);
        float rx = u * cols + (row % 2) * 0.5f;
        int col = (int)MathF.Floor(rx);
        float fx = rx - col, fy = ry - row;
        float pid = Hash(Wrap(col, (int)cols), Wrap(row, (int)rows), 71);
        float seam = MathF.Min(MathF.Min(fx, 1f - fx) * 1f, MathF.Min(fy, 1f - fy) * 0.5f);
        float seamH = S(0.0f, 0.012f, seam);
        // Rivets along the plate edges
        float rivet = 0f;
        float ex = MathF.Min(fx, 1f - fx), ey = MathF.Min(fy, 1f - fy);
        if (ex < 0.06f || ey < 0.12f)
        {
            float ax = ex < 0.06f ? (fy * 8f) % 1f : (fx * 6f) % 1f;
            float ay = ex < 0.06f ? ex / 0.06f : ey / 0.12f;
            float dd = MathF.Sqrt((ax - 0.5f) * (ax - 0.5f) + (ay - 0.5f) * (ay - 0.5f) * 0.5f);
            rivet = S(0.22f, 0.1f, dd);
        }
        float grime = Fbm(u, v, 4, 4, 72);
        float streak = Fbm(u * 0.5f, v, 16, 2, 73);
        // Scratches: thin stretched-noise lines
        float sc = Noise(u + v * 0.15f, v * 0.02f + u * 0.9f, 48, 74);
        float scratch = S(0.015f, 0.0f, MathF.Abs(sc - 0.5f)) * (Noise(u, v, 8, 75) > 0.55f ? 1f : 0f);
        float h = 0.6f * seamH + 0.25f + 0.2f * rivet - 0.05f * scratch;
        float wear = 0.9f + 0.16f * pid;
        float dirt = S(0.0f, 0.06f, seam) * 0.25f + 0.75f;
        Vector3 m = new Vector3(1f, 1f, 1.02f) * wear * dirt * (0.8f + 0.3f * grime) * (0.92f + 0.08f * streak);
        m += new Vector3(0.25f) * scratch;
        m *= 1f + rivet * 0.15f;
        float rough = 0.55f - 0.25f * scratch + 0.25f * (1f - grime) - 0.1f * pid;
        return (m, h, Math.Clamp(rough, 0.15f, 0.95f));
    }, 6.0f);

    /// <summary>Bark / organic: long fibres with plated ridges (v runs along the trunk).</summary>
    private static Layer BarkLayer() => Make((u, v) =>
    {
        float fib = Fbm(u * 1f, v, 24, 3, 81) * 0.6f + Noise(u, v * 0.125f, 64, 82) * 0.4f;
        var (d1, d2, id) = Voronoi(u, v * 0.4f, 10, 83);
        float ridge = S(0.0f, 0.18f, d2 - d1);
        float h = 0.3f + 0.4f * ridge + 0.3f * fib;
        Vector3 m = new Vector3(1f, 0.98f, 0.95f) * (0.72f + 0.38f * ridge + 0.18f * fib + 0.06f * id);
        return (m, h, 0.9f);
    }, 4f, normals: false);

    /// <summary>Uploads a layer texture with mipmaps, repeat wrap and anisotropic filtering.</summary>
    public static unsafe Texture2D Upload(Color[] px)
    {
        Texture2D tex;
        fixed (Color* p = px)
        {
            var img = new Image { Data = p, Width = Size, Height = Size, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
            tex = Raylib.LoadTextureFromImage(img);
        }
        Raylib.GenTextureMipmaps(ref tex);
        Raylib.SetTextureFilter(tex, TextureFilter.Trilinear);
        Raylib.SetTextureFilter(tex, TextureFilter.Anisotropic8X);
        Raylib.SetTextureWrap(tex, TextureWrap.Repeat);
        return tex;
    }
}
