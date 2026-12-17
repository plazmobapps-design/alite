using System.Globalization;
using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Draws a <see cref="SurfaceExpedition"/> in first person with real Raylib 3D and GLSL shaders:
/// a smooth terrain mesh with baked soft shadows and ambient occlusion, a per-pixel lit world (sun, sky/ground
/// ambient, rim light, four point lights for muzzle flashes, blasts and relics), procedural sky with clouds,
/// sun halo and a moon or ringed planet, swaying grass and biome flora, water / lava / acid / ice lakes,
/// modelled drones, crawlers and rifle, and a post pass (bloom, grading, vignette, grain, hit aberration).
/// GPU resources are built per expedition and released by <see cref="Release"/>.
/// </summary>
public sealed partial class SurfaceRenderer : IDisposable
{
    private const int TexSize = 1024;
    private const float FovY = 72f;
    private const float GunScale = 0.25f;
    /// <summary>Rifle size about its own centre (scaling toward the eye would not change how big it looks).</summary>
    private const float GunSize = 0.74f;

    private SurfaceExpedition? _built;
    private bool _gpu;
    private Shader _lit, _sky, _post;
    private Material _terrainMat, _objMat;
    private Texture2D _terrainTex;
    private Mesh _terrainMesh, _propsMesh, _grassMesh, _liquidMesh, _relicCoreMesh, _relicRingMesh,
        _droneMesh, _rotorMesh, _crawlerMesh, _legMesh, _gunMesh, _coilMesh;
    private readonly List<Mesh> _meshes = [];
    private RenderTexture2D _rt;
    private int _rtW, _rtH;
    private Look _look;
    private Vector3[] _motes = [];
    private readonly Dictionary<string, int> _locs = [];

    /// <summary>Per-biome art direction.</summary>
    private readonly record struct Look(Vector3 Zenith, Vector3 Horizon, Vector3 Sun, float Clouds, Vector3 CloudTint, float Stars,
        Vector3 MoonColor, float MoonSize, float MoonBands, float MoonRing, float FogDensity, Vector3 Grade,
        Color Creature, Color Accent, Color Rock, int MoteKind);

    private static Look LookFor(int biome) => biome switch
    {
        2 => new(new(0.50f, 0.36f, 0.30f), new(0.93f, 0.74f, 0.55f), new(1f, 0.9f, 0.74f), 0.18f, new(1f, 0.92f, 0.85f), 0f,
                 new(0.85f, 0.6f, 0.5f), 0.16f, 0f, 0f, 0.0036f, new(1.04f, 1f, 0.94f),
                 MeshBuilder.Col(0.55f, 0.32f, 0.16f), MeshBuilder.Col(1f, 0.75f, 0.35f), MeshBuilder.Col(0.55f, 0.33f, 0.22f), 2),
        3 => new(new(0.16f, 0.30f, 0.55f), new(0.78f, 0.86f, 0.94f), new(1f, 0.98f, 0.95f), 0.38f, new(1f, 1f, 1f), 0.22f,
                 new(0.92f, 0.82f, 0.62f), 0.3f, 1f, 1f, 0.0042f, new(0.96f, 1f, 1.06f),
                 MeshBuilder.Col(0.25f, 0.35f, 0.55f), MeshBuilder.Col(0.5f, 0.9f, 1f), MeshBuilder.Col(0.36f, 0.40f, 0.47f), 1),
        4 => new(new(0.10f, 0.07f, 0.09f), new(0.44f, 0.32f, 0.28f), new(1f, 0.82f, 0.66f), 0.62f, new(0.5f, 0.44f, 0.42f), 0.35f,
                 new(0.95f, 0.5f, 0.35f), 0.12f, 0f, 0f, 0.0030f, new(1.04f, 0.98f, 0.95f),
                 MeshBuilder.Col(0.55f, 0.12f, 0.1f), MeshBuilder.Col(1f, 0.42f, 0.08f), MeshBuilder.Col(0.13f, 0.12f, 0.13f), 3),
        5 => new(new(0.16f, 0.10f, 0.36f), new(0.56f, 0.72f, 0.64f), new(0.95f, 1f, 0.85f), 0.42f, new(0.9f, 1f, 0.95f), 0.18f,
                 new(0.45f, 0.85f, 0.8f), 0.26f, 1f, 0.8f, 0.0052f, new(0.98f, 1.02f, 1.04f),
                 MeshBuilder.Col(0.45f, 0.2f, 0.55f), MeshBuilder.Col(0.75f, 0.35f, 1f), MeshBuilder.Col(0.58f, 0.56f, 0.46f), 4),
        _ => new(new(0.18f, 0.40f, 0.80f), new(0.70f, 0.82f, 0.94f), new(1f, 0.95f, 0.86f), 0.5f, new(1f, 1f, 1f), 0f,
                 new(0.82f, 0.82f, 0.86f), 0.1f, 0f, 0f, 0.0034f, new(1f, 1.01f, 0.98f),
                 MeshBuilder.Col(0.3f, 0.45f, 0.18f), MeshBuilder.Col(0.55f, 1f, 0.6f), MeshBuilder.Col(0.44f, 0.42f, 0.40f), 0)
    };

    private static Color C(float r, float g, float b, float a = 1f) =>
        new((byte)Math.Clamp((int)(r * 255f), 0, 255), (byte)Math.Clamp((int)(g * 255f), 0, 255), (byte)Math.Clamp((int)(b * 255f), 0, 255), (byte)Math.Clamp((int)(a * 255f), 0, 255));
    private static Color A(Color c, float a) => new(c.R, c.G, c.B, (byte)Math.Clamp((int)(a * 255f), 0, 255));
    private static Vector3 V(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    // ---------------- build ----------------

    private unsafe void Build(SurfaceExpedition ex)
    {
        Release();
        _built = ex;
        _muzzles.Clear();
        _look = LookFor(ex.Biome);
        var t = ex.Terrain;

        _lit = Raylib.LoadShaderFromMemory(SurfaceShaders.LitVs, SurfaceShaders.LitFs);
        _sky = Raylib.LoadShaderFromMemory(null!, SurfaceShaders.SkyFs);
        _post = Raylib.LoadShaderFromMemory(null!, SurfaceShaders.PostFs);
        _locs.Clear();

        // Terrain colour + light map (rgb albedo with AO, a = sun visibility)
        var shadowSpheres = new List<(Vector3 c, float r)>();
        var props = new MeshBuilder();
        foreach (var p in ex.Props) AddProp(props, p, ex, shadowSpheres);
        props.Material = 4;
        foreach (var r in ex.Relics) if (r.Zone == SurfaceZone.Surface) AddRelicBase(props, r.Pos, shadowSpheres);
        props.Material = 3;
        AddPad(props, ex.PadPos);
        props.Material = 0;

        var tex = BakeTerrain(ex, shadowSpheres, out byte[] terrainShadow);
        fixed (Color* p = tex)
        {
            var img = new Image { Data = p, Width = TexSize, Height = TexSize, Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8 };
            _terrainTex = Raylib.LoadTextureFromImage(img);
        }
        Raylib.GenTextureMipmaps(ref _terrainTex);
        Raylib.SetTextureFilter(_terrainTex, TextureFilter.Trilinear);
        Raylib.SetTextureWrap(_terrainTex, TextureWrap.Clamp);

        _terrainMat = Raylib.LoadMaterialDefault();
        _terrainMat.Shader = _lit;
        _terrainMat.Maps[0].Texture = _terrainTex;
        _terrainMat.Maps[1].Texture = _terrainTex;
        _objMat = Raylib.LoadMaterialDefault();
        _objMat.Shader = _lit;
        _objMat.Maps[1].Texture = _terrainTex;

        _meshes.Clear();
        _terrainMesh = Keep(BuildTerrainMesh(t));
        _propsMesh = Keep(props.Upload());
        _grassMesh = Keep(BuildGrass(ex));
        _liquidMesh = Keep(BuildLiquid(t));
        _relicCoreMesh = Keep(BuildRelicCore());
        _relicRingMesh = Keep(BuildRelicRing());
        _droneMesh = Keep(BuildDrone());
        _rotorMesh = Keep(BuildRotor());
        _crawlerMesh = Keep(BuildCrawler(_look.Creature));
        _legMesh = Keep(BuildLeg());
        _gunMesh = Keep(BuildGun());
        _coilMesh = Keep(BuildCoil());
        BuildExtraModels(ex);
        _gpu = true;

        BuildShadowsAndMaterials(ex, terrainShadow);
        BuildSkinnedModels();
        BuildGunModels();
        SetStaticUniforms(ex);

        var rnd = new Random(t.Seed);
        _motes = new Vector3[_look.MoteKind == 0 ? 70 : 260];
        for (int i = 0; i < _motes.Length; i++)
            _motes[i] = new Vector3((float)rnd.NextDouble() * 40f - 20f, (float)rnd.NextDouble() * 16f, (float)rnd.NextDouble() * 40f - 20f);
    }

    private Mesh Keep(Mesh m)
    {
        _meshes.Add(m);
        return m;
    }

    private int Loc(Shader s, string name)
    {
        string key = s.Id + ":" + name;
        if (!_locs.TryGetValue(key, out int l)) { l = Raylib.GetShaderLocation(s, name); _locs[key] = l; }
        return l;
    }

    private void SetF(Shader s, string n, float v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Float);
    private void SetI(Shader s, string n, int v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Int);
    private void SetV3(Shader s, string n, Vector3 v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Vec3);
    private void SetV2(Shader s, string n, Vector2 v) => Raylib.SetShaderValue(s, Loc(s, n), v, ShaderUniformDataType.Vec2);

    private void SetStaticUniforms(SurfaceExpedition ex)
    {
        var l = _look;
        SetV3(_lit, "sunDir", ex.SunDir);
        SetV3(_lit, "sunColor", l.Sun * 1.05f);
        _outSkyAmb = Vector3.Lerp(l.Horizon, l.Zenith, 0.35f) * (ex.Biome == 4 ? 0.85f : 0.55f);
        _outGroundAmb = V(l.Rock) * 0.35f + l.Horizon * (ex.Biome == 4 ? 0.2f : 0.08f);
        SetV3(_lit, "skyZenith", l.Zenith);
        SetF(_lit, "alphaMul", 1f);
        SetF(_lit, "terrainSize", SurfaceTerrain.Size);
        SetI(_lit, "liquidKind", ex.Terrain.LiquidKind);
        SetF(_lit, "lavaGlow", ex.Biome == 4 ? 1f : 0f);
        SetF(_lit, "detailAmt", ex.Biome switch { 3 => 0.35f, 2 => 0.75f, _ => 1f });

        SetV3(_sky, "sunDir", ex.SunDir);
        SetV3(_sky, "sunColor", l.Sun);
        SetV3(_sky, "zenith", l.Zenith);
        SetV3(_sky, "horizon", l.Horizon);
        SetF(_sky, "cloudCover", l.Clouds);
        SetV3(_sky, "cloudTint", l.CloudTint);
        SetF(_sky, "starAmt", l.Stars);
        float sunAz = MathF.Atan2(ex.SunDir.Z, ex.SunDir.X);
        float moonAz = sunAz + 2.3f, moonEl = 0.32f + (ex.Terrain.Seed & 3) * 0.06f;
        SetV3(_sky, "moonDir", Vector3.Normalize(new Vector3(MathF.Cos(moonAz) * MathF.Cos(moonEl), MathF.Sin(moonEl), MathF.Sin(moonAz) * MathF.Cos(moonEl))));
        SetV3(_sky, "moonColor", l.MoonColor);
        SetF(_sky, "moonSize", l.MoonSize);
        SetF(_sky, "moonBands", l.MoonBands);
        SetF(_sky, "moonRing", l.MoonRing);
        SetV3(_post, "grade", l.Grade);
    }

    private Vector3 _outSkyAmb, _outGroundAmb;

    /// <summary>Per-frame lighting environment: open sky outside, dark fog + flashlight in the factory and the cave.</summary>
    private void SetEnvironment(SurfaceExpedition ex, Vector3 eye, Vector3 f)
    {
        var zone = ex.Zone;
        if (zone == SurfaceZone.Surface)
        {
            SetV3(_lit, "skyAmb", _outSkyAmb);
            SetV3(_lit, "groundAmb", _outGroundAmb);
            SetV3(_lit, "fogColor", _look.Horizon);
            SetF(_lit, "fogDensity", _look.FogDensity);
            SetF(_lit, "sunScale", 1f);
            SetF(_lit, "useMap", 1f);
            SetF(_lit, "spotOn", 0f);
            SetF(_lit, "lightFalloff", 0.09f);
            SetI(_lit, "interiorKind", 0);
            return;
        }
        bool factory = zone == SurfaceZone.Factory;
        Vector3 rock = V(_look.Rock);
        SetV3(_lit, "skyAmb", factory ? new Vector3(0.10f, 0.11f, 0.13f) : rock * 0.06f + new Vector3(0.015f));
        SetV3(_lit, "groundAmb", factory ? new Vector3(0.06f, 0.06f, 0.07f) : rock * 0.04f + new Vector3(0.01f));
        SetV3(_lit, "fogColor", factory ? new Vector3(0.05f, 0.055f, 0.065f) : rock * 0.05f + new Vector3(0.01f));
        SetF(_lit, "fogDensity", factory ? 0.022f : 0.04f);
        SetF(_lit, "sunScale", 0f);
        SetF(_lit, "useMap", 0f);
        SetF(_lit, "spotOn", ex.End == SurfaceEnd.Died ? 0f : factory ? 0.6f : 1f);
        SetV3(_lit, "spotPos", eye + ex.Right * 0.15f - new Vector3(0f, 0.12f, 0f));
        SetV3(_lit, "spotDir", f);
        SetF(_lit, "lightFalloff", 0.035f);
        SetI(_lit, "interiorKind", factory ? 1 : 2);
    }

    public unsafe void Release()
    {
        if (_gpu)
        {
            foreach (var m in _meshes) if (m.VertexCount > 0) Raylib.UnloadMesh(m);
            _meshes.Clear();
            Raylib.UnloadTexture(_terrainTex);
            Raylib.UnloadShader(_lit);
            Raylib.UnloadShader(_sky);
            Raylib.UnloadShader(_post);
            Raylib.MemFree(_terrainMat.Maps);
            Raylib.MemFree(_objMat.Maps);
            ReleaseGunModels();
            ReleaseSkinnedModels();
            ReleaseShadowsAndMaterials();
        }
        _gpu = false;
        _built = null;
    }

    public void Dispose()
    {
        Release();
        if (_rtW > 0) Raylib.UnloadRenderTexture(_rt);
        _rtW = _rtH = 0;
    }

    // ---------------- terrain ----------------

    private static float Hash01(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093 ^ b * 19349663);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    private Color[] BakeTerrain(SurfaceExpedition ex, List<(Vector3 c, float r)> casters, out byte[] terrainOnly)
    {
        var t = ex.Terrain;
        var tex = new Color[TexSize * TexSize];
        var light = new float[TexSize * TexSize];
        Vector3 sun = ex.SunDir;
        float texel = SurfaceTerrain.Size / TexSize;
        Parallel.For(0, TexSize, z =>
        {
            for (int x = 0; x < TexSize; x++)
            {
                float wx = -SurfaceTerrain.Half + (x + 0.5f) * texel;
                float wz = -SurfaceTerrain.Half + (z + 0.5f) * texel;
                float h = t.HeightAt(wx, wz);
                Vector3 n = t.NormalAt(wx, wz);

                // Soft sun shadow from the terrain itself
                float k = 1f;
                Vector3 o = new(wx, h + 0.25f, wz);
                for (float d = 1.5f; d < 340f; d += 1.2f + d * 0.045f)
                {
                    Vector3 q = o + sun * d;
                    if (MathF.Abs(q.X) > SurfaceTerrain.Half || MathF.Abs(q.Z) > SurfaceTerrain.Half) break;
                    float gap = q.Y - t.HeightAt(q.X, q.Z);
                    k = MathF.Min(k, 9f * gap / d);
                    if (k <= 0f) break;
                    if (q.Y > t.HeightScale * 1.25f) break;
                }
                float sh = Math.Clamp(k, 0f, 1f);
                sh = sh * sh * (3f - 2f * sh);
                if (Vector3.Dot(n, sun) <= 0f) sh = 0f;

                // Ambient occlusion from the surrounding relief
                float occ = 0f;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * MathF.Tau / 8f;
                    float ca = MathF.Cos(a), sa = MathF.Sin(a);
                    occ += MathF.Max(0f, (t.HeightAt(wx + ca * 4f, wz + sa * 4f) - h) / 4f) * 0.5f;
                    occ += MathF.Max(0f, (t.HeightAt(wx + ca * 14f, wz + sa * 14f) - h) / 14f);
                }
                float ao = 1f - Math.Clamp(occ / 8f * 1.1f, 0f, 0.55f);

                Vector3 alb = TerrainAlbedo(ex, wx, wz, h, n) * ao;
                light[z * TexSize + x] = sh;
                tex[z * TexSize + x] = C(alb.X, alb.Y, alb.Z);
            }
        });

        terrainOnly = new byte[light.Length];
        for (int i = 0; i < light.Length; i++) terrainOnly[i] = (byte)Math.Clamp((int)(light[i] * 255f), 0, 255);

        // Rocks, ruins, trees and wrecks cast soft shadows onto the ground (used beyond the real-time shadow box)
        Vector2 sxz = new(sun.X, sun.Z);
        foreach (var (c, r) in casters)
        {
            float g = t.HeightAt(c.X, c.Z);
            float above = MathF.Max(0f, c.Y - g);
            Vector2 tip = new Vector2(c.X, c.Z) - sxz / MathF.Max(0.15f, sun.Y) * (above + r);
            float minX = MathF.Min(c.X, tip.X) - r * 1.6f, maxX = MathF.Max(c.X, tip.X) + r * 1.6f;
            float minZ = MathF.Min(c.Z, tip.Y) - r * 1.6f, maxZ = MathF.Max(c.Z, tip.Y) + r * 1.6f;
            int x0 = Math.Max(0, (int)((minX + SurfaceTerrain.Half) / texel)), x1 = Math.Min(TexSize - 1, (int)((maxX + SurfaceTerrain.Half) / texel));
            int z0 = Math.Max(0, (int)((minZ + SurfaceTerrain.Half) / texel)), z1 = Math.Min(TexSize - 1, (int)((maxZ + SurfaceTerrain.Half) / texel));
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float wx = -SurfaceTerrain.Half + (x + 0.5f) * texel, wz = -SurfaceTerrain.Half + (z + 0.5f) * texel;
                    Vector3 gp = new(wx, t.HeightAt(wx, wz), wz);
                    Vector3 oc = c - gp;
                    float along = Vector3.Dot(oc, sun);
                    if (along <= 0f) continue;
                    float dist = (oc - sun * along).Length();
                    float occl = 1f - SurfaceTerrain.SmoothStep(r * 0.55f, r * 1.15f, dist);
                    if (occl > 0f) light[z * TexSize + x] *= 1f - occl * 0.85f;
                    // Contact darkening right under the object
                    float flat = new Vector2(oc.X, oc.Z).Length();
                    if (flat < r * 1.3f && above < r * 1.5f)
                    {
                        int idx = z * TexSize + x;
                        float f = 0.65f + 0.35f * SurfaceTerrain.SmoothStep(0f, r * 1.3f, flat);
                        tex[idx] = new Color((byte)(tex[idx].R * f), (byte)(tex[idx].G * f), (byte)(tex[idx].B * f), (byte)255);
                    }
                }
            }
        }
        for (int i = 0; i < tex.Length; i++) tex[i].A = (byte)Math.Clamp((int)(light[i] * 255f), 0, 255);
        return tex;
    }

    private Vector3 TerrainAlbedo(SurfaceExpedition ex, float x, float z, float h, Vector3 n)
    {
        var t = ex.Terrain;
        float hf = h / t.HeightScale;
        float slope = 1f - n.Y;
        float macro = t.Fbm(x * 0.012f + 40f, z * 0.012f, 3);
        float mid = t.Fbm(x * 0.06f, z * 0.06f + 13f, 3);
        float fine = t.Fbm(x * 0.4f, z * 0.4f, 2);
        float shore = t.HasLiquid ? h - t.LiquidLevel : 99f;
        Vector3 c;
        static Vector3 L(Vector3 a, Vector3 b, float k) => Vector3.Lerp(a, b, Math.Clamp(k, 0f, 1f));
        static float S(float a, float b, float v) => SurfaceTerrain.SmoothStep(a, b, v);
        switch (ex.Biome)
        {
            case 2:
            {
                Vector3 sand = L(new(0.80f, 0.58f, 0.36f), new(0.86f, 0.66f, 0.42f), macro);
                sand *= 0.93f + 0.07f * MathF.Sin(x * 0.9f + mid * 6f);
                sand = L(sand, new(0.64f, 0.42f, 0.25f), S(0.55f, 0.75f, mid) * 0.5f);
                Vector3 rock = L(new(0.58f, 0.31f, 0.19f), new(0.72f, 0.46f, 0.28f), 0.5f + 0.5f * MathF.Sin(h * 1.4f + mid * 3f));
                c = L(sand, rock, S(0.2f, 0.38f, slope));
                break;
            }
            case 3:
            {
                Vector3 snow = L(new(0.90f, 0.93f, 0.98f), new(0.97f, 0.98f, 1f), fine);
                Vector3 blue = L(new(0.60f, 0.74f, 0.88f), new(0.74f, 0.84f, 0.94f), mid);
                c = L(snow, blue, S(0.16f, 0.34f, slope) + S(0.7f, 0.85f, macro) * 0.15f);
                c = L(c, new(0.33f, 0.37f, 0.44f), S(0.38f, 0.55f, slope));
                break;
            }
            case 4:
            {
                Vector3 basalt = L(new(0.15f, 0.14f, 0.15f), new(0.24f, 0.21f, 0.20f), mid);
                Vector3 ash = new(0.40f, 0.37f, 0.35f);
                c = L(basalt, ash, S(0.55f, 0.75f, macro) * S(0.1f, 0.0f, slope));
                float crack = S(0.014f, 0.0f, MathF.Abs(t.Fbm(x * 0.03f + 5f, z * 0.03f, 4) - 0.5f))
                    * S(0.5f, 0.62f, t.Fbm(x * 0.008f + 21f, z * 0.008f, 2)) * S(0.3f, 0.15f, hf);
                c = L(c, new(1.0f, 0.34f, 0.05f), crack);
                if (shore < 3f) c = L(c, new(0.9f, 0.3f, 0.05f), S(3f, 0f, shore) * 0.85f);
                break;
            }
            case 5:
            {
                Vector3 moss = L(new(0.16f, 0.34f, 0.32f), new(0.24f, 0.44f, 0.38f), macro);
                Vector3 soil = new(0.36f, 0.22f, 0.40f);
                c = L(moss, soil, S(0.5f, 0.7f, mid));
                c = L(c, new(0.60f, 0.58f, 0.48f), S(0.25f, 0.45f, slope));
                if (fine > 0.78f) c = L(c, new(0.4f, 0.9f, 0.85f), (fine - 0.78f) * 3f);
                if (shore < 1.5f) c = L(c, new(0.5f, 0.6f, 0.2f), S(1.5f, 0f, shore) * 0.7f);
                break;
            }
            default:
            {
                Vector3 grass = L(new(0.19f, 0.33f, 0.10f), new(0.29f, 0.41f, 0.14f), macro);
                grass = L(grass, new(0.45f, 0.42f, 0.24f), S(0.6f, 0.8f, mid) * 0.6f);
                c = L(grass, new(0.36f, 0.28f, 0.18f), S(0.18f, 0.3f, slope));
                c = L(c, new(0.43f, 0.41f, 0.38f), S(0.32f, 0.48f, slope));
                c = L(c, new(0.93f, 0.95f, 0.98f), S(0.6f, 0.7f, hf) * S(0.4f, 0.2f, slope));
                if (shore < 1.4f) c = L(c, shore < 0f ? new(0.22f, 0.2f, 0.15f) : new(0.70f, 0.64f, 0.48f), S(1.4f, 0.2f, shore));
                break;
            }
        }
        // Scorched landing ring and a cleared path look around the pad
        float d = MathF.Sqrt(x * x + z * z);
        if (d < 10f) c *= 0.55f + 0.45f * S(4f, 10f, d);
        return c * (0.9f + fine * 0.2f);
    }

    private static Mesh BuildTerrainMesh(SurfaceTerrain t)
    {
        const int N = SurfaceTerrain.N;
        var pts = new Vector3[N * N];
        var nrm = new Vector3[N * N];
        for (int gz = 0; gz < N; gz++)
            for (int gx = 0; gx < N; gx++)
            {
                pts[gz * N + gx] = new Vector3(-SurfaceTerrain.Half + gx * SurfaceTerrain.Cell, t.Heights[gz * N + gx], -SurfaceTerrain.Half + gz * SurfaceTerrain.Cell);
                nrm[gz * N + gx] = t.GridNormal(gx, gz);
            }
        var mb = new MeshBuilder();
        Color w = Color.White;
        Vector2 Uv(int gx, int gz) => new(gx / (float)(N - 1), gz / (float)(N - 1));
        for (int gz = 0; gz < N - 1; gz++)
        {
            for (int gx = 0; gx < N - 1; gx++)
            {
                int i00 = gz * N + gx, i10 = i00 + 1, i01 = i00 + N, i11 = i01 + 1;
                // Same split as SurfaceTerrain.HeightAt: (00, 01, 10) and (10, 01, 11), counter-clockwise from above
                mb.VertexUv(pts[i00], nrm[i00], w, Uv(gx, gz)); mb.VertexUv(pts[i01], nrm[i01], w, Uv(gx, gz + 1)); mb.VertexUv(pts[i10], nrm[i10], w, Uv(gx + 1, gz));
                mb.VertexUv(pts[i10], nrm[i10], w, Uv(gx + 1, gz)); mb.VertexUv(pts[i01], nrm[i01], w, Uv(gx, gz + 1)); mb.VertexUv(pts[i11], nrm[i11], w, Uv(gx + 1, gz + 1));
            }
        }
        return mb.Upload();
    }

    private static Mesh BuildLiquid(SurfaceTerrain t)
    {
        var mb = new MeshBuilder();
        if (!t.HasLiquid) return mb.Upload();
        float y = t.LiquidLevel, e = SurfaceTerrain.Half;
        const int seg = 16;
        float step = 2f * e / seg;
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < seg; j++)
            {
                Vector3 a = new(-e + i * step, y, -e + j * step), b = a + new Vector3(step, 0, 0), c = a + new Vector3(0, 0, step), d = a + new Vector3(step, 0, step);
                mb.Vertex(a, Vector3.UnitY, Color.White); mb.Vertex(c, Vector3.UnitY, Color.White); mb.Vertex(b, Vector3.UnitY, Color.White);
                mb.Vertex(b, Vector3.UnitY, Color.White); mb.Vertex(c, Vector3.UnitY, Color.White); mb.Vertex(d, Vector3.UnitY, Color.White);
            }
        return mb.Upload();
    }

    private Mesh BuildGrass(SurfaceExpedition ex)
    {
        var t = ex.Terrain;
        var mb = new MeshBuilder();
        int count = ex.Biome switch { 0 => 30000, 5 => 16000, 2 => 2500, _ => 0 };
        var r = new Random(t.Seed + 77);
        float lim = SurfaceTerrain.Half - 26f;
        for (int i = 0; i < count; i++)
        {
            float x = (float)(r.NextDouble() * 2 - 1) * lim, z = (float)(r.NextDouble() * 2 - 1) * lim;
            float h = t.HeightAt(x, z);
            if (t.HasLiquid && h < t.LiquidLevel + 0.3f) continue;
            if (x * x + z * z < 30f) continue;
            if (new Vector2(x - ex.FactoryPos.X, z - ex.FactoryPos.Z).Length() < 17f) continue;
            if (1f - t.NormalAt(x, z).Y > 0.3f) continue;
            float dens = t.Fbm(x * 0.03f + 7f, z * 0.03f, 3);
            if (dens < (ex.Biome == 2 ? 0.55f : 0.36f)) continue;
            int blades = ex.Biome == 2 ? 4 : 3;
            for (int b = 0; b < blades; b++)
            {
                float yaw = (float)r.NextDouble() * MathF.Tau;
                float height = ex.Biome switch { 5 => 0.5f + (float)r.NextDouble() * 0.8f, 2 => 0.25f + (float)r.NextDouble() * 0.35f, _ => 0.18f + (float)r.NextDouble() * 0.34f } * (0.7f + dens * 0.6f);
                float width = ex.Biome == 5 ? 0.1f : 0.04f + (float)r.NextDouble() * 0.03f;
                Vector3 side = new(MathF.Cos(yaw) * width, 0f, MathF.Sin(yaw) * width);
                Vector3 lean = new((float)(r.NextDouble() - 0.5) * height * 0.6f, height, (float)(r.NextDouble() - 0.5) * height * 0.6f);
                Vector3 p = new(x + (b > 0 ? (float)(r.NextDouble() - 0.5) * 0.3f : 0f), h - 0.04f, z + (b > 0 ? (float)(r.NextDouble() - 0.5) * 0.3f : 0f));
                Color root, tip;
                switch (ex.Biome)
                {
                    case 5:
                        root = MeshBuilder.Col(0.18f, 0.30f, 0.32f);
                        tip = r.Next(3) == 0 ? MeshBuilder.Col(0.75f, 0.45f, 0.95f) : MeshBuilder.Col(0.35f, 0.8f, 0.7f);
                        break;
                    case 2:
                        root = MeshBuilder.Col(0.42f, 0.34f, 0.20f);
                        tip = MeshBuilder.Col(0.78f, 0.68f, 0.42f);
                        break;
                    default:
                        root = MeshBuilder.Col(0.12f, 0.22f, 0.06f);
                        tip = r.Next(5) == 0 ? MeshBuilder.Col(0.62f, 0.6f, 0.28f) : MeshBuilder.Col(0.36f, 0.56f, 0.18f);
                        break;
                }
                mb.Blade(p - side, p + side, p + lean, root, tip);
            }
        }
        return mb.Upload();
    }

    // ---------------- models ----------------

    private void AddProp(MeshBuilder mb, SurfaceProp p, SurfaceExpedition ex, List<(Vector3 c, float r)> sh)
    {
        var rnd = new Random(p.Variant * 7919 + (int)(p.Pos.X * 13) + (int)(p.Pos.Z * 7));
        Vector3 up = Vector3.UnitY;
        int biome = ex.Biome;
        mb.Material = p.Kind switch
        {
            SurfacePropKind.Factory or SurfacePropKind.Wreck => 3,
            SurfacePropKind.Rock or SurfacePropKind.CaveMouth => 1,
            SurfacePropKind.Pillar => 4,
            SurfacePropKind.Flora => 2,
            _ => 0
        };
        try { AddPropBody(mb, p, ex, sh, rnd, up, biome); }
        finally { mb.Material = 0; }
    }

    private void AddPropBody(MeshBuilder mb, SurfaceProp p, SurfaceExpedition ex, List<(Vector3 c, float r)> sh, Random rnd, Vector3 up, int biome)
    {
        switch (p.Kind)
        {
            case SurfacePropKind.Factory:
                AddFactoryBuilding(mb, p, sh);
                break;
            case SurfacePropKind.CaveMouth:
                AddCaveArch(mb, p, sh);
                break;
            case SurfacePropKind.Rock:
            {
                Vector3 c = p.Pos + up * p.Size.Y * 0.38f;
                Vector3 rc = V(_look.Rock) * (0.85f + (float)rnd.NextDouble() * 0.3f);
                Vector3 topC = biome switch { 0 => new(0.25f, 0.36f, 0.14f), 3 => new(0.93f, 0.95f, 0.99f), 2 => new(0.78f, 0.58f, 0.38f), 5 => new(0.3f, 0.5f, 0.45f), _ => rc * 1.2f };
                mb.Sphere(c, p.Size * 0.5f, 4, 7, Color.White, 0.42f, p.Variant, flat: true,
                    shade: nrm =>
                    {
                        float k = SurfaceTerrain.SmoothStep(0.45f, 0.85f, nrm.Y);
                        Vector3 v = Vector3.Lerp(rc * (0.85f + 0.15f * nrm.Y), topC, k * (biome == 4 ? 0.2f : 0.8f));
                        return MeshBuilder.Col(v.X, v.Y, v.Z);
                    }, rot: Matrix4x4.CreateRotationY(p.Yaw) * Matrix4x4.CreateRotationZ((float)(rnd.NextDouble() - 0.5) * 0.4f));
                // A few smaller stones around the big ones
                if (p.Size.X > 2.5f)
                    for (int i = 0; i < 3; i++)
                    {
                        float a = (float)rnd.NextDouble() * MathF.Tau, d = p.Size.X * (0.6f + (float)rnd.NextDouble() * 0.4f);
                        Vector3 sp = new(p.Pos.X + MathF.Cos(a) * d, 0f, p.Pos.Z + MathF.Sin(a) * d);
                        sp.Y = ex.Terrain.HeightAt(sp.X, sp.Z);
                        float s = 0.2f + (float)rnd.NextDouble() * 0.35f;
                        mb.Sphere(sp + up * s * 0.3f, new Vector3(s, s * 0.7f, s), 3, 5, MeshBuilder.Col(rc.X * 0.9f, rc.Y * 0.9f, rc.Z * 0.9f), 0.5f, p.Variant + i, flat: true);
                    }
                sh.Add((c, (p.Size.X + p.Size.Z) * 0.22f));
                break;
            }
            case SurfacePropKind.Pillar:
            {
                Color stone = MeshBuilder.Col(0.50f, 0.47f, 0.42f), dark = MeshBuilder.Col(0.38f, 0.36f, 0.33f);
                bool broken = p.Variant % 3 == 0;
                float h = broken ? p.Size.Y * 0.5f : p.Size.Y;
                mb.Box(p.Pos + up * 0.35f, new Vector3(1.9f, 0.7f, 1.9f), p.Yaw, dark);
                int segs = Math.Max(2, (int)(h / 1.6f));
                float segH = (h - 0.7f) / segs;
                for (int i = 0; i < segs; i++)
                {
                    float y = 0.7f + segH * (i + 0.5f);
                    float wob = ((float)rnd.NextDouble() - 0.5f) * 0.12f;
                    mb.Box(p.Pos + up * y + new Vector3(wob, 0f, -wob), new Vector3(1.25f, segH * 0.96f, 1.25f), p.Yaw + wob, i % 2 == 0 ? stone : MeshBuilder.Shade(stone, 0.93f));
                }
                if (!broken)
                    mb.Box(p.Pos + up * (h + 0.25f), new Vector3(1.75f, 0.5f, 1.75f), p.Yaw, dark);
                else
                {
                    // The fallen top lies beside the stump
                    Vector3 fall = p.Pos + new Vector3(MathF.Cos(p.Yaw) * 2.4f, 0f, MathF.Sin(p.Yaw) * 2.4f);
                    fall.Y = ex.Terrain.HeightAt(fall.X, fall.Z) + 0.55f;
                    mb.Box(Matrix4x4.CreateScale(1.2f, 1.1f, p.Size.Y * 0.45f) * Matrix4x4.CreateRotationX(0.15f) * Matrix4x4.CreateRotationY(p.Yaw + 1.2f) * Matrix4x4.CreateTranslation(fall), stone);
                    sh.Add((fall, 0.9f));
                }
                // Glowing glyph band
                Color glyph = MeshBuilder.Shade(_look.Accent, 1f, 0.75f);
                float gy = 0.7f + (h - 0.7f) * 0.55f;
                Vector3 fwd = new(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw)), rt = new(MathF.Cos(p.Yaw), 0f, -MathF.Sin(p.Yaw));
                mb.Box(p.Pos + up * gy + fwd * 0.64f, new Vector3(0.7f, 0.16f, 0.04f), p.Yaw, glyph);
                mb.Box(p.Pos + up * gy - fwd * 0.64f, new Vector3(0.7f, 0.16f, 0.04f), p.Yaw, glyph);
                mb.Box(p.Pos + up * (gy - 0.35f) + rt * 0.64f, new Vector3(0.04f, 0.1f, 0.5f), p.Yaw, glyph);
                for (float y = 1.2f; y < h; y += 1.3f) sh.Add((p.Pos + up * y, 0.85f));
                break;
            }
            case SurfacePropKind.Crystal:
            {
                Color body = biome == 4 ? MeshBuilder.Col(0.07f, 0.06f, 0.08f) : MeshBuilder.Shade(_look.Accent, 0.8f, 0.25f);
                Color tip = biome == 4 ? MeshBuilder.Col(1f, 0.45f, 0.1f, 0.5f) : MeshBuilder.Shade(_look.Accent, 1.1f, 0.65f);
                int n = 3 + rnd.Next(3);
                for (int i = 0; i < n; i++)
                {
                    float hgt = p.Size.Y * (i == 0 ? 1f : 0.4f + (float)rnd.NextDouble() * 0.5f);
                    float rad = p.Size.X * (i == 0 ? 0.7f : 0.35f + (float)rnd.NextDouble() * 0.3f);
                    Vector3 dir = Vector3.Normalize(up + new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * (i == 0 ? 0.3f : 1.1f));
                    Vector3 b0 = p.Pos - up * 0.3f + new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * p.Size.X;
                    Vector3 shaftEnd = b0 + dir * hgt * 0.75f;
                    mb.Cylinder(b0, shaftEnd, rad, rad * 0.9f, 6, body, caps: false);
                    mb.Cylinder(shaftEnd, b0 + dir * hgt, rad * 0.9f, 0f, 6, body, tipCol: tip);
                }
                sh.Add((p.Pos + up * p.Size.Y * 0.5f, p.Size.X * 0.9f));
                break;
            }
            case SurfacePropKind.Wreck:
                AddWreck(mb, p, sh);
                break;
            case SurfacePropKind.Flora:
                AddFlora(mb, p, biome, rnd, sh);
                break;
        }
    }

    private static void AddWreck(MeshBuilder mb, SurfaceProp p, List<(Vector3 c, float r)> sh)
    {
        Matrix4x4 m = Matrix4x4.CreateRotationX(-0.08f) * Matrix4x4.CreateRotationZ(0.2f) * Matrix4x4.CreateRotationY(p.Yaw) * Matrix4x4.CreateTranslation(p.Pos);
        Vector3 T(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), m);
        Color hull = MeshBuilder.Col(0.42f, 0.44f, 0.48f), burnt = MeshBuilder.Col(0.12f, 0.11f, 0.11f), panel = MeshBuilder.Col(0.55f, 0.52f, 0.30f);
        mb.Cylinder(T(0, 1.4f, -6.5f), T(0, 1.4f, 4.5f), 1.7f, 1.5f, 8, hull, tipCol: burnt);
        mb.Cylinder(T(0, 1.4f, 4.5f), T(0, 1.1f, 8.2f), 1.5f, 0.35f, 8, hull);
        mb.Sphere(T(0, 2.4f, 3.4f), new Vector3(0.8f, 0.55f, 1.3f), 4, 8, MeshBuilder.Col(0.15f, 0.25f, 0.3f), rot: Matrix4x4.CreateRotationY(p.Yaw));
        mb.Box(Matrix4x4.CreateScale(7f, 0.25f, 3.2f) * Matrix4x4.CreateRotationZ(0.1f) * Matrix4x4.CreateTranslation(-4.6f, 1.0f, -1.5f) * m, hull, panel);
        mb.Box(Matrix4x4.CreateScale(3.2f, 0.25f, 2.6f) * Matrix4x4.CreateRotationZ(-0.6f) * Matrix4x4.CreateTranslation(3.0f, 0.6f, -1.8f) * m, burnt);
        mb.Cylinder(T(-1.2f, 1.6f, -7.6f), T(-1.2f, 1.6f, -5.8f), 0.7f, 0.75f, 8, MeshBuilder.Col(0.3f, 0.3f, 0.32f), tipCol: burnt);
        mb.Cylinder(T(1.2f, 1.6f, -7.6f), T(1.2f, 1.6f, -5.8f), 0.7f, 0.75f, 8, MeshBuilder.Col(0.3f, 0.3f, 0.32f), tipCol: burnt);
        mb.Box(Matrix4x4.CreateScale(0.3f, 2.2f, 1.4f) * Matrix4x4.CreateTranslation(0, 3.2f, -5.5f) * m, hull);
        for (int i = 0; i < 5; i++)
            mb.Box(Matrix4x4.CreateScale(0.8f + i * 0.2f, 0.15f, 0.6f + i * 0.1f) * Matrix4x4.CreateRotationY(i * 1.3f) * Matrix4x4.CreateTranslation(-3f + i * 2.1f, 0.15f, 7f + (i % 2) * 2f) * m, i % 2 == 0 ? hull : burnt);
        for (float z = -6f; z <= 7f; z += 2.6f) sh.Add((T(0, 1.4f, z), 1.8f));
        sh.Add((T(-4.6f, 1.0f, -1.5f), 1.6f));
    }

    private static void AddConifer(MeshBuilder mb, Vector3 b, float h, Color bark, Color leaf, Color tip, List<(Vector3 c, float r)> sh)
    {
        Vector3 up = Vector3.UnitY;
        mb.Cylinder(b - up * 0.2f, b + up * h * 0.35f, h * 0.045f, h * 0.03f, 6, bark);
        for (int k = 0; k < 4; k++)
        {
            float y0 = h * (0.2f + k * 0.17f), rr = h * 0.27f * (1f - k * 0.2f);
            mb.Cylinder(b + up * y0, b + up * (y0 + h * 0.36f), rr, 0f, 9, MeshBuilder.Shade(leaf, 0.85f + k * 0.07f), tipCol: tip, sway0: y0 / h * 0.4f, sway1: (y0 + h * 0.36f) / h * 0.5f);
            sh.Add((b + up * (y0 + h * 0.1f), rr * 0.85f));
        }
    }

    private static void AddDeadTree(MeshBuilder mb, Vector3 b, float h, Random r, Color bark, Color? ember, List<(Vector3 c, float r)> sh)
    {
        Vector3 up = Vector3.UnitY;
        Vector3 top = b + new Vector3(((float)r.NextDouble() - 0.5f) * h * 0.2f, h * 0.75f, ((float)r.NextDouble() - 0.5f) * h * 0.2f);
        mb.Cylinder(b - up * 0.2f, top, h * 0.06f, h * 0.025f, 6, bark);
        for (int i = 0; i < 4; i++)
        {
            float y = 0.35f + i * 0.13f;
            Vector3 s0 = Vector3.Lerp(b, top, y);
            float a = (float)r.NextDouble() * MathF.Tau;
            Vector3 e = s0 + new Vector3(MathF.Cos(a) * h * 0.3f, h * (0.15f + (float)r.NextDouble() * 0.2f), MathF.Sin(a) * h * 0.3f);
            mb.Cylinder(s0, e, h * 0.022f, h * 0.008f, 5, bark, caps: false, sway0: 0.2f, sway1: 0.5f);
            if (ember.HasValue && i % 2 == 0) mb.Sphere(e, new Vector3(h * 0.025f), 2, 4, ember.Value);
        }
        sh.Add((Vector3.Lerp(b, top, 0.5f), h * 0.07f));
    }

    private void AddFlora(MeshBuilder mb, SurfaceProp p, int biome, Random r, List<(Vector3 c, float r)> sh)
    {
        Vector3 b = p.Pos, up = Vector3.UnitY;
        float h = p.Size.Y;
        int v = p.Variant % 3;
        Color bark = MeshBuilder.Col(0.30f, 0.21f, 0.14f);
        switch (biome)
        {
            case 0:
                if (v == 0)
                    AddConifer(mb, b, h, bark, MeshBuilder.Col(0.10f + (float)r.NextDouble() * 0.05f, 0.24f + (float)r.NextDouble() * 0.06f, 0.12f), MeshBuilder.Col(0.2f, 0.36f, 0.16f), sh);
                else if (v == 1)
                {
                    mb.Cylinder(b - up * 0.2f, b + up * h * 0.55f, h * 0.06f, h * 0.04f, 7, bark);
                    mb.Cylinder(b + up * h * 0.38f, b + new Vector3(h * 0.18f, h * 0.62f, 0f), h * 0.025f, h * 0.015f, 5, bark, caps: false);
                    for (int i = 0; i < 5; i++)
                    {
                        Vector3 cc = b + up * h * (0.66f + (float)r.NextDouble() * 0.16f) + new Vector3(((float)r.NextDouble() - 0.5f) * h * 0.36f, 0f, ((float)r.NextDouble() - 0.5f) * h * 0.36f);
                        float rr = h * (0.17f + (float)r.NextDouble() * 0.09f);
                        Vector3 g = new(0.18f + (float)r.NextDouble() * 0.08f, 0.33f + (float)r.NextDouble() * 0.1f, 0.10f);
                        mb.Sphere(cc, new Vector3(rr, rr * 0.85f, rr), 4, 7, Color.White, 0.3f, p.Variant + i, flat: true,
                            shade: n => { float k = 0.7f + 0.4f * MathF.Max(0f, n.Y); return MeshBuilder.Col(g.X * k, g.Y * k, g.Z * k); });
                        sh.Add((cc, rr));
                    }
                }
                else
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 cc = b + new Vector3(((float)r.NextDouble() - 0.5f) * h, h * 0.35f, ((float)r.NextDouble() - 0.5f) * h);
                        mb.Sphere(cc, new Vector3(h * 0.5f, h * 0.4f, h * 0.5f), 3, 6, MeshBuilder.Col(0.15f, 0.30f, 0.09f), 0.35f, p.Variant + i, flat: true);
                    }
                break;
            case 2:
                if (v == 0)
                {
                    Color cac = MeshBuilder.Col(0.30f, 0.42f, 0.22f);
                    mb.Cylinder(b - up * 0.2f, b + up * h * 0.9f, h * 0.1f, h * 0.09f, 9, cac, caps: false);
                    mb.Sphere(b + up * h * 0.9f, new Vector3(h * 0.09f), 3, 9, cac);
                    int arms = 1 + r.Next(2);
                    for (int i = 0; i < arms; i++)
                    {
                        float side = i == 0 ? 1f : -1f, y = h * (0.35f + (float)r.NextDouble() * 0.2f);
                        Vector3 dir = new(MathF.Cos(p.Yaw) * side, 0f, -MathF.Sin(p.Yaw) * side);
                        Vector3 elbow = b + up * y + dir * h * 0.22f;
                        mb.Cylinder(b + up * y, elbow, h * 0.06f, h * 0.06f, 7, cac, caps: false);
                        mb.Sphere(elbow, new Vector3(h * 0.06f), 3, 7, cac);
                        mb.Cylinder(elbow, elbow + up * h * 0.3f, h * 0.06f, h * 0.055f, 7, cac, caps: false);
                        mb.Sphere(elbow + up * h * 0.3f, new Vector3(h * 0.055f), 3, 7, cac);
                    }
                    sh.Add((b + up * h * 0.5f, h * 0.12f));
                }
                else if (v == 1)
                    for (int i = 0; i < 7; i++)
                    {
                        float a = i * MathF.Tau / 7f + (float)r.NextDouble();
                        mb.Cylinder(b, b + new Vector3(MathF.Cos(a) * h * 0.6f, h, MathF.Sin(a) * h * 0.6f), 0.03f, 0.005f, 4, MeshBuilder.Col(0.45f, 0.38f, 0.28f), caps: false, sway0: 0f, sway1: 0.8f);
                    }
                else AddDeadTree(mb, b, h, r, MeshBuilder.Col(0.45f, 0.39f, 0.32f), null, sh);
                break;
            case 3:
                if (v == 1)
                {
                    Color ice = MeshBuilder.Col(0.65f, 0.82f, 0.95f, 0.15f);
                    mb.Cylinder(b - up * 0.3f, b + up * h * 0.7f, h * 0.12f, h * 0.08f, 6, ice, caps: false);
                    mb.Cylinder(b + up * h * 0.7f, b + up * h, h * 0.08f, 0f, 6, ice);
                    sh.Add((b + up * h * 0.5f, h * 0.12f));
                }
                else AddConifer(mb, b, h, bark, MeshBuilder.Col(0.10f, 0.20f, 0.17f), MeshBuilder.Col(0.92f, 0.95f, 1f), sh);
                break;
            case 4:
                if (v == 2)
                {
                    Color rock = MeshBuilder.Col(0.12f, 0.1f, 0.1f);
                    mb.Cylinder(b - up * 0.3f, b + up * h * 0.45f, h * 0.45f, h * 0.12f, 8, rock, caps: false, tipCol: MeshBuilder.Col(0.4f, 0.15f, 0.05f));
                    mb.Cylinder(b + up * h * 0.43f, b + up * h * 0.46f, h * 0.11f, h * 0.11f, 8, MeshBuilder.Col(1f, 0.55f, 0.15f, 0.9f));
                    sh.Add((b + up * h * 0.2f, h * 0.3f));
                }
                else AddDeadTree(mb, b, h, r, MeshBuilder.Col(0.06f, 0.05f, 0.05f), MeshBuilder.Col(1f, 0.4f, 0.08f, 0.9f), sh);
                break;
            default:
                if (v == 0)
                {
                    // Giant mushroom with glowing gills and spots
                    Color stem = MeshBuilder.Col(0.82f, 0.78f, 0.72f);
                    Vector3 top = b + up * h * 0.8f + new Vector3(((float)r.NextDouble() - 0.5f) * h * 0.15f, 0f, ((float)r.NextDouble() - 0.5f) * h * 0.15f);
                    mb.Cylinder(b - up * 0.2f, top, h * 0.09f, h * 0.06f, 9, stem, caps: false);
                    float capR = h * 0.36f;
                    Vector3 capC = new(0.62f + (float)r.NextDouble() * 0.2f, 0.18f, 0.55f + (float)r.NextDouble() * 0.2f);
                    mb.Sphere(top, new Vector3(capR, h * 0.15f, capR), 6, 12, Color.White,
                        shade: n => n.Y > 0.05f ? MeshBuilder.Col(capC.X * (0.7f + 0.3f * n.Y), capC.Y, capC.Z * (0.7f + 0.3f * n.Y)) : MeshBuilder.Col(0.3f, 0.95f, 0.9f, 0.7f));
                    for (int i = 0; i < 6; i++)
                    {
                        float a = (float)r.NextDouble() * MathF.Tau, d = capR * (0.2f + (float)r.NextDouble() * 0.6f);
                        Vector3 sp = top + new Vector3(MathF.Cos(a) * d, h * 0.15f * MathF.Sqrt(1f - d * d / (capR * capR)), MathF.Sin(a) * d);
                        mb.Sphere(sp, new Vector3(h * 0.025f), 2, 5, MeshBuilder.Col(1f, 0.95f, 0.8f, 0.5f));
                    }
                    sh.Add((top, capR));
                }
                else if (v == 1)
                {
                    // Swaying tendrils with glowing tips
                    int n = 4 + r.Next(3);
                    for (int i = 0; i < n; i++)
                    {
                        float a = (float)r.NextDouble() * MathF.Tau;
                        Vector3 prev = b - up * 0.1f;
                        for (int s = 1; s <= 4; s++)
                        {
                            float f = s / 4f;
                            Vector3 next = b + new Vector3(MathF.Cos(a) * h * 0.25f * f * f, h * f, MathF.Sin(a) * h * 0.25f * f * f);
                            mb.Cylinder(prev, next, h * 0.04f * (1.1f - f * 0.6f), h * 0.04f * (1f - f * 0.6f), 5, MeshBuilder.Col(0.18f, 0.5f, 0.45f), caps: false, sway0: (f - 0.25f) * 1.2f, sway1: f * 1.2f);
                            prev = next;
                        }
                        mb.Sphere(prev, new Vector3(h * 0.05f), 2, 5, MeshBuilder.Col(0.6f, 1f, 0.9f, 0.4f));
                    }
                }
                else
                {
                    mb.Cylinder(b - up * 0.1f, b + up * h * 0.3f, h * 0.05f, h * 0.05f, 5, MeshBuilder.Col(0.3f, 0.25f, 0.35f), caps: false);
                    mb.Sphere(b + up * h * 0.55f, new Vector3(h * 0.26f, h * 0.32f, h * 0.26f), 5, 10, Color.White,
                        shade: n => MeshBuilder.Col(0.42f + 0.1f * n.Y, 0.2f, 0.58f, n.Y > 0.6f ? 0.35f : 0.12f));
                }
                break;
        }
    }

    private void AddRelicBase(MeshBuilder mb, Vector3 pos, List<(Vector3 c, float r)> sh)
    {
        Color stone = MeshBuilder.Col(0.36f, 0.34f, 0.32f);
        mb.Cylinder(pos - Vector3.UnitY * 0.4f, pos + Vector3.UnitY * 0.25f, 2.2f, 2.0f, 8, stone);
        mb.Cylinder(pos + Vector3.UnitY * 0.25f, pos + Vector3.UnitY * 0.55f, 1.45f, 1.3f, 8, MeshBuilder.Shade(stone, 1.15f));
        mb.Cylinder(pos + Vector3.UnitY * 0.55f, pos + Vector3.UnitY * 0.6f, 1.0f, 1.0f, 8, MeshBuilder.Shade(_look.Accent, 1f, 0.6f));
        sh.Add((pos + Vector3.UnitY * 0.3f, 1.4f));
    }

    private static void AddPad(MeshBuilder mb, Vector3 c)
    {
        Vector3 up = Vector3.UnitY;
        Color metal = MeshBuilder.Col(0.34f, 0.36f, 0.40f), dark = MeshBuilder.Col(0.17f, 0.18f, 0.21f), glow = MeshBuilder.Col(0.4f, 0.95f, 1f, 0.75f);
        mb.Cylinder(c - up * 0.4f, c + up * 0.22f, 3.7f, 3.5f, 28, metal);
        mb.Cylinder(c + up * 0.22f, c + up * 0.3f, 2.9f, 2.9f, 28, dark);
        mb.Cylinder(c + up * 0.3f, c + up * 0.33f, 2.2f, 2.2f, 28, glow);
        mb.Cylinder(c + up * 0.33f, c + up * 0.36f, 1.6f, 1.6f, 28, dark);
        mb.Cylinder(c + up * 0.36f, c + up * 0.38f, 0.8f, 0.8f, 20, glow);
        for (int i = 0; i < 4; i++)
        {
            float a = i * MathF.Tau / 4f + 0.4f;
            Vector3 p = c + new Vector3(MathF.Cos(a) * 3.2f, 0f, MathF.Sin(a) * 3.2f);
            mb.Box(p + up * 0.9f, new Vector3(0.3f, 1.4f, 0.3f), a, metal, dark);
            mb.Sphere(p + up * 1.75f, new Vector3(0.17f), 3, 6, glow);
            // Hazard chevrons on the rim
            mb.Box(c + new Vector3(MathF.Cos(a + 0.78f) * 3.6f, 0.2f, MathF.Sin(a + 0.78f) * 3.6f), new Vector3(0.9f, 0.06f, 0.25f), -(a + 0.78f), MeshBuilder.Col(0.9f, 0.7f, 0.1f));
        }
    }

    private static Mesh BuildRelicCore()
    {
        var mb = new MeshBuilder();
        Color gold = MeshBuilder.Col(1f, 0.78f, 0.3f, 0.4f), deep = MeshBuilder.Col(0.8f, 0.5f, 0.12f, 0.2f);
        Vector3[] v = [new(0.42f, 0, 0), new(-0.42f, 0, 0), new(0, 0.62f, 0), new(0, -0.62f, 0), new(0, 0, 0.42f), new(0, 0, -0.42f)];
        int[][] f = [[2, 0, 4], [2, 4, 1], [2, 1, 5], [2, 5, 0], [3, 4, 0], [3, 1, 4], [3, 5, 1], [3, 0, 5]];
        for (int i = 0; i < f.Length; i++) mb.Tri(v[f[i][0]], v[f[i][1]], v[f[i][2]], i % 2 == 0 ? gold : deep, Vector3.Zero);
        mb.Sphere(Vector3.Zero, new Vector3(0.16f), 3, 6, MeshBuilder.Col(1f, 1f, 0.85f, 0f));
        return mb.Upload();
    }

    private static Mesh BuildRelicRing()
    {
        var mb = new MeshBuilder();
        Color c = MeshBuilder.Col(0.5f, 0.95f, 1f, 0.2f);
        const int seg = 20;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * MathF.Tau / seg, a1 = (i + 1) * MathF.Tau / seg;
            mb.Cylinder(new Vector3(MathF.Cos(a0) * 0.85f, 0f, MathF.Sin(a0) * 0.85f), new Vector3(MathF.Cos(a1) * 0.85f, 0f, MathF.Sin(a1) * 0.85f), 0.035f, 0.035f, 5, c, caps: false);
        }
        return mb.Upload();
    }

    private static Mesh BuildDrone()
    {
        var mb = new MeshBuilder();
        Color metal = MeshBuilder.Col(0.30f, 0.32f, 0.36f), dark = MeshBuilder.Col(0.13f, 0.14f, 0.16f), warn = MeshBuilder.Col(0.85f, 0.55f, 0.1f);
        mb.Sphere(Vector3.Zero, new Vector3(0.6f, 0.42f, 0.72f), 7, 14, Color.White,
            shade: n => n.Y > 0.55f ? MeshBuilder.Col(0.42f, 0.44f, 0.48f) : n.Y < -0.4f ? MeshBuilder.Col(0.16f, 0.17f, 0.19f) : MeshBuilder.Col(0.3f, 0.32f, 0.36f));
        mb.Box(new Vector3(0f, 0.38f, -0.05f), new Vector3(0.62f, 0.12f, 0.85f), 0f, dark, metal);
        mb.Box(new Vector3(0f, 0.02f, 0.62f), new Vector3(0.44f, 0.3f, 0.3f), 0f, dark);
        mb.Sphere(new Vector3(0f, 0.04f, 0.79f), new Vector3(0.15f), 4, 8, MeshBuilder.Col(1f, 0.15f, 0.1f, 0.05f));
        mb.Sphere(new Vector3(0.15f, -0.05f, 0.76f), new Vector3(0.05f), 2, 5, MeshBuilder.Col(1f, 0.6f, 0.1f, 0.3f));
        foreach (float s in new[] { -1f, 1f })
        {
            mb.Box(new Vector3(s * 0.75f, 0.05f, 0f), new Vector3(0.75f, 0.1f, 0.22f), 0f, metal, warn);
            // Rotor shroud ring
            const int seg = 14;
            for (int i = 0; i < seg; i++)
            {
                float a0 = i * MathF.Tau / seg, a1 = (i + 1) * MathF.Tau / seg;
                mb.Cylinder(new Vector3(s * 1.15f + MathF.Cos(a0) * 0.5f, 0.05f, MathF.Sin(a0) * 0.5f), new Vector3(s * 1.15f + MathF.Cos(a1) * 0.5f, 0.05f, MathF.Sin(a1) * 0.5f), 0.06f, 0.06f, 5, dark, caps: false);
            }
            mb.Cylinder(new Vector3(s * 1.15f, -0.08f, 0f), new Vector3(s * 1.15f, 0.08f, 0f), 0.08f, 0.08f, 8, metal);
            mb.Cylinder(new Vector3(s * 0.22f, -0.25f, 0.3f), new Vector3(s * 0.22f, -0.25f, 0.95f), 0.05f, 0.04f, 6, dark);
        }
        mb.Cylinder(new Vector3(0f, -0.35f, -0.1f), new Vector3(0f, -0.6f, -0.1f), 0.17f, 0.12f, 10, dark);
        mb.Cylinder(new Vector3(0f, -0.6f, -0.1f), new Vector3(0f, -0.62f, -0.1f), 0.12f, 0.12f, 10, MeshBuilder.Col(0.4f, 0.8f, 1f, 0.1f));
        mb.Cylinder(new Vector3(0.1f, 0.42f, -0.4f), new Vector3(0.14f, 0.95f, -0.62f), 0.02f, 0.01f, 4, dark);
        mb.Sphere(new Vector3(0.14f, 0.97f, -0.63f), new Vector3(0.035f), 2, 4, MeshBuilder.Col(1f, 0.2f, 0.2f, 0.2f));
        return mb.Upload();
    }

    private static Mesh BuildRotor()
    {
        var mb = new MeshBuilder();
        Color blade = MeshBuilder.Col(0.2f, 0.2f, 0.22f);
        mb.Box(Vector3.Zero, new Vector3(0.9f, 0.02f, 0.1f), 0.2f, blade);
        mb.Box(Vector3.Zero, new Vector3(0.9f, 0.02f, 0.1f), 0.2f + MathF.PI * 0.5f, blade);
        return mb.Upload();
    }

    private static Mesh BuildCrawler(Color creature)
    {
        var mb = new MeshBuilder();
        Vector3 cc = V(creature);
        Color bone = MeshBuilder.Col(0.85f, 0.8f, 0.66f), eye = MeshBuilder.Col(1f, 0.9f, 0.2f, 0.05f);
        Func<Vector3, Color> carapace = n =>
        {
            float stripe = 0.82f + 0.18f * MathF.Sin(n.Z * 9f);
            Vector3 v = n.Y < -0.3f ? cc * 1.5f + new Vector3(0.1f) : cc * (0.7f + 0.45f * MathF.Max(0f, n.Y)) * stripe;
            return MeshBuilder.Col(v.X, v.Y, v.Z);
        };
        mb.Sphere(new Vector3(0f, 0.85f, 0.1f), new Vector3(0.62f, 0.42f, 0.78f), 6, 12, Color.White, shade: carapace);
        mb.Sphere(new Vector3(0f, 0.98f, -0.95f), new Vector3(0.78f, 0.62f, 0.98f), 6, 12, Color.White, shade: carapace);
        mb.Sphere(new Vector3(0f, 0.9f, 1.02f), new Vector3(0.4f, 0.33f, 0.42f), 5, 10, Color.White, shade: carapace);
        foreach (float s in new[] { -1f, 1f })
        {
            mb.Cylinder(new Vector3(s * 0.16f, 0.76f, 1.3f), new Vector3(s * 0.06f, 0.58f, 1.72f), 0.08f, 0.01f, 5, bone);
            mb.Sphere(new Vector3(s * 0.15f, 1.06f, 1.38f), new Vector3(0.075f), 3, 6, eye);
            mb.Sphere(new Vector3(s * 0.28f, 0.98f, 1.3f), new Vector3(0.05f), 2, 5, eye);
        }
        for (int i = 0; i < 5; i++)
        {
            float z = 0.45f - i * 0.42f;
            float y = i < 2 ? 1.2f : 1.5f - (i - 2) * 0.12f;
            mb.Cylinder(new Vector3(0f, y - 0.1f, z), new Vector3(0f, y + 0.32f, z - 0.25f), 0.09f, 0f, 5, bone);
        }
        mb.Sphere(new Vector3(0f, 0.75f, -1.85f), new Vector3(0.18f), 3, 6, MeshBuilder.Col(0.6f, 1f, 0.3f, 0.4f));
        return mb.Upload();
    }

    /// <summary>Unit leg segment along +Y (radius 1 at the root, 0.6 at the end), scaled per joint.</summary>
    private Mesh BuildLeg()
    {
        var mb = new MeshBuilder();
        Vector3 cc = V(_look.Creature) * 0.75f;
        mb.Cylinder(Vector3.Zero, Vector3.UnitY, 1f, 0.6f, 6, MeshBuilder.Col(cc.X, cc.Y, cc.Z));
        return mb.Upload();
    }

    /// <summary>Rifle and both arms in view space: +X is LEFT (keeps the basis right-handed), +Y up, +Z forward.</summary>
    private static Mesh BuildGun()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.16f;
        Color body = MeshBuilder.Col(0.17f, 0.18f, 0.21f), plate = MeshBuilder.Col(0.38f, 0.40f, 0.45f), trim = MeshBuilder.Col(0.42f, 0.30f, 0.09f);
        Color fabric = MeshBuilder.Col(0.2f, 0.22f, 0.18f), glove = MeshBuilder.Col(0.12f, 0.1f, 0.09f);
        mb.Box(new Vector3(gx, gy, 0.46f), new Vector3(0.075f, 0.1f, 0.36f), 0f, body, plate);
        mb.Box(new Vector3(gx, gy + 0.012f, 0.70f), new Vector3(0.064f, 0.075f, 0.22f), 0f, plate, body);
        mb.Box(new Vector3(gx + 0.04f, gy + 0.01f, 0.46f), new Vector3(0.008f, 0.05f, 0.2f), 0f, trim);
        mb.Cylinder(new Vector3(gx, gy + 0.012f, 0.8f), new Vector3(gx, gy + 0.012f, 0.97f), 0.019f, 0.017f, 10, body);
        mb.Cylinder(new Vector3(gx, gy + 0.012f, 0.94f), new Vector3(gx, gy + 0.012f, 0.975f), 0.028f, 0.028f, 10, plate);
        mb.Box(new Vector3(gx, gy + 0.072f, 0.42f), new Vector3(0.035f, 0.035f, 0.15f), 0f, body, plate);
        mb.Cylinder(new Vector3(gx, gy + 0.072f, 0.495f), new Vector3(gx, gy + 0.072f, 0.5f), 0.016f, 0.016f, 8, MeshBuilder.Col(1f, 0.2f, 0.15f, 0.2f));
        mb.Box(new Vector3(gx, gy + 0.053f, 0.56f), new Vector3(0.02f, 0.012f, 0.3f), 0f, plate);
        mb.Box(new Vector3(gx, gy - 0.085f, 0.44f), new Vector3(0.05f, 0.08f, 0.09f), 0f, body);
        mb.Box(new Vector3(gx - 0.026f, gy - 0.085f, 0.44f), new Vector3(0.004f, 0.05f, 0.06f), 0f, MeshBuilder.Col(0.3f, 0.9f, 1f, 0.2f));
        mb.Box(Matrix4x4.CreateScale(0.045f, 0.12f, 0.06f) * Matrix4x4.CreateRotationX(-0.35f) * Matrix4x4.CreateTranslation(gx, gy - 0.1f, 0.33f), body);
        mb.Box(Matrix4x4.CreateScale(0.05f, 0.07f, 0.16f) * Matrix4x4.CreateTranslation(gx, gy - 0.01f, 0.22f), plate, body);
        // Right arm and gloved hand on the grip, left hand under the barrel
        mb.Cylinder(new Vector3(gx - 0.14f, gy - 0.30f, 0.06f), new Vector3(gx - 0.01f, gy - 0.12f, 0.31f), 0.055f, 0.045f, 8, fabric);
        mb.Sphere(new Vector3(gx, gy - 0.1f, 0.33f), new Vector3(0.05f, 0.048f, 0.065f), 4, 8, glove);
        mb.Cylinder(new Vector3(gx + 0.26f, gy - 0.34f, 0.32f), new Vector3(gx + 0.03f, gy - 0.06f, 0.6f), 0.05f, 0.042f, 8, fabric);
        mb.Sphere(new Vector3(gx + 0.02f, gy - 0.05f, 0.62f), new Vector3(0.048f, 0.044f, 0.06f), 4, 8, glove);
        return mb.Upload();
    }

    private static Mesh BuildCoil()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.148f;
        Color c = MeshBuilder.Col(1f, 1f, 1f, 0.85f);
        for (int i = 0; i < 5; i++)
        {
            float z = 0.62f + i * 0.035f;
            mb.Cylinder(new Vector3(gx, gy, z), new Vector3(gx, gy, z + 0.012f), 0.042f, 0.042f, 10, c);
        }
        return mb.Upload();
    }

    // ---------------- frame ----------------

    private static Matrix4x4 Rl(Matrix4x4 numerics) => Matrix4x4.Transpose(numerics);

    /// <summary>Raylib-layout transform from a System.Numerics row-vector matrix.</summary>
    private static Matrix4x4 Xf(Vector3 pos, float yaw, float scale = 1f) =>
        Rl(Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(pos));

    private Camera3D MakeCamera(SurfaceExpedition ex, out Vector3 eye)
    {
        float bob = MathF.Sin(ex.BobPhase) * 0.05f;
        eye = ex.Eye + new Vector3(0f, bob, 0f);
        if (ex.ShakeTimer > 0f)
        {
            float k = ex.ShakeTimer * 0.9f;
            eye += new Vector3(MathF.Sin(ex.Elapsed * 91f), MathF.Sin(ex.Elapsed * 77f + 1f), MathF.Cos(ex.Elapsed * 83f)) * k * 0.25f;
        }
        return new Camera3D(eye, eye + ex.Forward, Vector3.UnitY, FovY, CameraProjection.Perspective);
    }

    public unsafe void Render(SurfaceExpedition ex, Rectangle area, BitmapFont font)
    {
        if (!ReferenceEquals(_built, ex)) Build(ex);
        int w = Math.Max(64, (int)area.Width), h = Math.Max(64, (int)area.Height);
        if (w != _rtW || h != _rtH)
        {
            if (_rtW > 0) Raylib.UnloadRenderTexture(_rt);
            _rt = Raylib.LoadRenderTexture(w, h);
            Raylib.SetTextureFilter(_rt.Texture, TextureFilter.Bilinear);
            _rtW = w;
            _rtH = h;
        }

        var cam = MakeCamera(ex, out Vector3 eye);
        Vector3 f = Vector3.Normalize(cam.Target - cam.Position);
        Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, f);
        float time = ex.Elapsed;

        UpdateEnemyAnims(ex, time);
        RenderShadowPass(ex, time, eye, f);

        Raylib.BeginTextureMode(_rt);
        Raylib.ClearBackground(Color.Black);
        bool indoor = ex.Zone != SurfaceZone.Surface;

        // Sky
        if (!indoor)
        {
            SetV2(_sky, "resolution", new Vector2(w, h));
            SetV3(_sky, "camF", f);
            SetV3(_sky, "camR", right);
            SetV3(_sky, "camU", up);
            SetF(_sky, "tanHalf", MathF.Tan(FovY * 0.5f * MathF.PI / 180f));
            SetF(_sky, "time", time);
            Raylib.BeginShaderMode(_sky);
            Raylib.DrawRectangle(0, 0, w, h, Color.White);
            Raylib.EndShaderMode();
        }

        Raylib.BeginMode3D(cam);
        BindExtraTextures();
        SetV3(_lit, "camPos", eye);
        SetF(_lit, "time", time);
        SetEnvironment(ex, eye, f);
        SetLights(ex, eye, f, right, up);

        if (!indoor)
        {
            DrawLit(_terrainMesh, _terrainMat, 1, Matrix4x4.Identity, 0f);
            DrawLit(_propsMesh, _objMat, 0, Matrix4x4.Identity, 0.6f);
            DrawLit(_grassMesh, _objMat, 2, Matrix4x4.Identity, 1f);
        }
        else DrawLit(ex.Zone == SurfaceZone.Factory ? _factoryMesh : _caveMesh, _objMat, 4, Matrix4x4.Identity, 0f);

        Color prevTint = _objMat.Maps[0].Color;
        foreach (var r in ex.Relics)
        {
            if (r.Taken || r.Zone != ex.Zone) continue;
            Vector3 c = r.Pos + new Vector3(0f, 1.55f + MathF.Sin(time * 2f) * 0.18f, 0f);
            float sc = r.Kind == 0 ? 1f : 1.35f;
            _objMat.Maps[0].Color = RelicTint(r.Kind);
            DrawLit(_relicCoreMesh, _objMat, 0, Xf(c, time * 1.2f, sc), 0f);
            DrawLit(_relicRingMesh, _objMat, 0, Rl(Matrix4x4.CreateScale(sc) * Matrix4x4.CreateRotationX(0.5f) * Matrix4x4.CreateRotationY(time * 1.7f) * Matrix4x4.CreateTranslation(c)), 0f);
            DrawLit(_relicRingMesh, _objMat, 0, Rl(Matrix4x4.CreateScale(1.25f * sc) * Matrix4x4.CreateRotationZ(1.1f) * Matrix4x4.CreateRotationY(-time * 1.1f) * Matrix4x4.CreateTranslation(c)), 0f);
        }
        _objMat.Maps[0].Color = prevTint;
        DrawPickups(ex, time);
        DrawObjectiveProps(ex, time);
        foreach (var e in ex.Enemies)
        {
            if (e.Zone != ex.Zone) continue;
            if (e.Alive && e.Cloak < 0.05f) DrawEnemy(e, time);
            else if (!e.Alive && e.IsHumanoid && e.DeadTime < 3.8f) DrawEnemy(e, time);   // falling bodies
            else if (HasModelCorpse(e)) DrawEnemy(e, time);                               // powered-down wrecks
        }

        // Blob shadows under the hostiles, then liquids
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        foreach (var e in ex.Enemies)
        {
            if (!e.Alive || e.Zone != ex.Zone || e.Cloak > 0.5f) continue;
            float g = ex.FloorAt(e.Pos.X, e.Pos.Z);
            float alt = e.Pos.Y - g;
            float baseR = e.Kind switch
            {
                SurfaceEnemyKind.Thargoid => 2.6f, SurfaceEnemyKind.Brute => 2.4f, SurfaceEnemyKind.Swarmer => 0.45f,
                SurfaceEnemyKind.Thargon => 0.6f, SurfaceEnemyKind.Drone => 1.0f, SurfaceEnemyKind.Mech => 1.0f, _ when e.IsHumanoid => 0.6f, _ => 1.5f
            };
            float rad = baseR * (1f + alt * 0.04f);
            float blob = indoor || !_shadowOk || !ShadowsEnabled ? 1f : 0.35f;   // real shadows outside: keep only a little contact darkening
            Raylib.DrawCylinder(new Vector3(e.Pos.X, g + 0.06f, e.Pos.Z), rad, rad, 0.02f, 14, new Color(0, 0, 0, (int)(Math.Clamp(110 - alt * 8, 30, 110) * blob)));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthMask();
        if (!indoor && ex.Terrain.HasLiquid) DrawLit(_liquidMesh, _objMat, 3, Matrix4x4.Identity, 0f);

        // Cloaked stalkers: a faint shimmer, drawn after everything solid
        foreach (var e in ex.Enemies)
        {
            if (!e.Alive || e.Zone != ex.Zone || e.Cloak < 0.05f) continue;
            SetF(_lit, "alphaMul", MathF.Max(0.06f, 1f - e.Cloak));
            DrawEnemy(e, time);
        }
        SetF(_lit, "alphaMul", 1f);

        DrawEffects(ex, time);
        DrawGun(ex, eye, f, right, up);
        Raylib.EndMode3D();
        Raylib.EndTextureMode();

        // Post-process into the window
        SetV2(_post, "resolution", new Vector2(w, h));
        SetF(_post, "time", time);
        SetF(_post, "damage", Math.Clamp(ex.DamageFlash + (ex.Hp < 30f ? 0.25f : 0f), 0f, 1f));
        Raylib.BeginShaderMode(_post);
        Raylib.DrawTexturePro(_rt.Texture, new Rectangle(0, 0, w, -h), new Rectangle(area.X, area.Y, w, h), Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        DrawHud(ex, area, font, cam, w, h);
    }

    private static Color RelicTint(int kind) => kind switch
    {
        1 => new Color(255, 140, 90, 255),
        2 => new Color(200, 140, 255, 255),
        3 => new Color(120, 255, 110, 255),
        _ => Color.White
    };

    private void DrawLit(Mesh mesh, Material mat, int mode, Matrix4x4 transform, float wind, float flash = 0f)
    {
        if (mesh.VertexCount == 0) return;
        if (_shadowPass)
        {
            if (mode is 2 or 3) return;   // grass and liquids don't cast
            SetF(_depth, "wind", wind);
            Raylib.DrawMesh(mesh, _depthMat, transform);
            return;
        }
        SetI(_lit, "mode", mode);
        SetF(_lit, "wind", wind);
        SetF(_lit, "flash", flash);
        Raylib.DrawMesh(mesh, mat, transform);
    }

    private const int MaxLights = 8;
    private readonly Vector3[] _lightPos = new Vector3[MaxLights];
    private readonly Vector3[] _lightCol = new Vector3[MaxLights];

    private void SetLights(SurfaceExpedition ex, Vector3 eye, Vector3 f, Vector3 right, Vector3 up)
    {
        var cands = new List<(Vector3 p, Vector3 c, float score)>();
        bool indoor = ex.Zone != SurfaceZone.Surface;
        Vector3 muzzle = ex.Weapon switch
        {
            SurfaceWeapon.Scatter => new Vector3(2.2f, 1.5f, 0.7f),
            SurfaceWeapon.Plasma => new Vector3(0.6f, 2.2f, 1.0f),
            SurfaceWeapon.Rail => new Vector3(0.8f, 1.4f, 2.6f),
            _ => new Vector3(0.5f, 1.4f, 1.8f)
        };
        if (ex.Recoil > 0.05f) cands.Add((eye + f * 1.2f + right * 0.25f - up * 0.2f, muzzle * ex.Recoil * 2.2f, 100f));
        foreach (var fx in ex.Fx)
        {
            if (fx.Kind == 5) cands.Add((fx.A, new Vector3(3.2f, 1.6f, 0.5f) * (fx.Life / fx.MaxLife) * 2.5f * MathF.Max(1f, fx.Vel.X), 90f - Vector3.Distance(fx.A, eye)));
            else if (fx.Kind == 6) cands.Add((fx.A, new Vector3(0.8f, 2.4f, 0.4f) * (fx.Life / fx.MaxLife), 70f - Vector3.Distance(fx.A, eye)));
            else if (fx.Kind == 7) cands.Add(((fx.A + fx.B) * 0.5f, new Vector3(0.8f, 1.6f, 3.2f) * (fx.Life / fx.MaxLife), 80f));
        }
        foreach (var b in ex.Bolts)
        {
            float d = Vector3.Distance(b.Pos, eye);
            if (d < 30f) cands.Add((b.Pos, BoltLight(b.Kind), 60f - d));
        }
        foreach (var r in ex.Relics)
        {
            if (r.Taken || r.Zone != ex.Zone) continue;
            float d = Vector3.Distance(r.Pos, eye);
            Vector3 tc = V(RelicTint(r.Kind));
            if (d < 45f) cands.Add((r.Pos + new Vector3(0f, 1.6f, 0f), new Vector3(1.6f, 1.2f, 0.4f) * tc * 1.2f, 40f - d));
        }
        foreach (var e in ex.Enemies)
        {
            if (!e.Alive || e.Zone != ex.Zone) continue;
            float d = Vector3.Distance(e.Pos, eye);
            if (e.Kind == SurfaceEnemyKind.Thargoid && d < 90f) cands.Add((e.Pos - new Vector3(0f, 1.2f, 0f), new Vector3(0.6f, 2.6f, 0.5f), 55f - d * 0.3f));
            else if (e.Kind == SurfaceEnemyKind.Sniper && e.Charge > 0.05f && d < 60f) cands.Add((e.Pos + new Vector3(0f, 1.5f, 0f), new Vector3(1.2f, 0.1f, 0.1f) * e.Charge, 30f - d * 0.3f));
        }
        if (indoor)
        {
            var inter = ex.Interior!;
            foreach (var l in inter.Lights)
            {
                float d = Vector3.Distance(l.Pos, eye);
                if (d < 40f) cands.Add((l.Pos, l.Color * (ex.Zone == SurfaceZone.Factory ? 2.0f : 1.4f), 30f - d));
            }
            Vector3 ext = inter.ExitPos + new Vector3(-0.6f, 2f, 0f);
            float de = Vector3.Distance(ext, eye);
            if (de < 30f) cands.Add((ext, new Vector3(1.2f, 1.3f, 1.4f), 32f - de));
        }
        else
        {
            float pd = Vector3.Distance(ex.PadPos, eye);
            if (pd < 40f) cands.Add((ex.PadPos + new Vector3(0f, 1.2f, 0f), new Vector3(0.3f, 1.0f, 1.3f), 35f - pd));
            Vector3 door = ex.FactoryDoor + new Vector3(0f, 5.4f, 0f);
            float dd = Vector3.Distance(door, eye);
            if (dd < 50f) cands.Add((door, new Vector3(1.6f, 1.3f, 0.8f), 25f - dd * 0.5f));
        }
        cands.Sort((a, b) => b.score.CompareTo(a.score));
        for (int i = 0; i < MaxLights; i++)
        {
            if (i < cands.Count) { _lightPos[i] = cands[i].p; _lightCol[i] = cands[i].c; }
            else { _lightPos[i] = new Vector3(0f, -1000f, 0f); _lightCol[i] = Vector3.Zero; }
        }
        Raylib.SetShaderValueV(_lit, Loc(_lit, "lightPos"), _lightPos, ShaderUniformDataType.Vec3, MaxLights);
        Raylib.SetShaderValueV(_lit, Loc(_lit, "lightColor"), _lightCol, ShaderUniformDataType.Vec3, MaxLights);
    }

    private static Vector3 BoltLight(int kind) => kind switch
    {
        1 => new Vector3(0.5f, 1.4f, 0.2f),
        2 => new Vector3(1.8f, 0.8f, 0.2f),
        3 => new Vector3(0.4f, 1.8f, 1.2f),
        4 => new Vector3(0.6f, 0.15f, 0.1f),
        5 => new Vector3(1.4f, 0.4f, 1.6f),
        6 => new Vector3(1.4f, 1.0f, 0.4f),
        7 => new Vector3(0.5f, 2.0f, 0.4f),
        _ => new Vector3(1.6f, 0.25f, 0.2f)
    };

    private void DrawEnemy(SurfaceEnemy e, float time)
    {
        if (DrawModelEnemy(e, time)) return;
        float flash = e.HitFlash > 0f ? 0.8f : 0f;
        if (e.Kind is not (SurfaceEnemyKind.Drone or SurfaceEnemyKind.Crawler))
        {
            DrawExtraEnemy(e, time);
            return;
        }
        if (e.Kind == SurfaceEnemyKind.Drone)
        {
            float tilt = Math.Clamp(e.Vel.Length() * 0.03f, 0f, 0.3f);
            Matrix4x4 body = Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos);
            DrawLit(_droneMesh, _objMat, 0, Rl(body), 0f, flash);
            foreach (float s in new[] { -1f, 1f })
            {
                Matrix4x4 rotor = Matrix4x4.CreateRotationY(time * 38f * s) * Matrix4x4.CreateTranslation(s * 1.15f, 0.1f, 0f) * body;
                DrawLit(_rotorMesh, _objMat, 0, Rl(rotor), 0f, flash);
            }
            return;
        }

        Matrix4x4 world = Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos);
        float stride = e.Anim * 11f;
        float bob = MathF.Abs(MathF.Sin(stride)) * 0.07f * Math.Clamp(e.Vel.Length() / 5f, 0f, 1f);
        Matrix4x4 bodyM = Matrix4x4.CreateTranslation(0f, bob, 0f) * world;
        DrawLit(_crawlerMesh, _objMat, 0, Rl(bodyM), 0f, flash);
        float moving = Math.Clamp(e.Vel.Length() / 4f, 0.15f, 1f);
        for (int i = 0; i < 3; i++)
        {
            float z = 0.55f - i * 0.55f;
            for (int s = -1; s <= 1; s += 2)
            {
                float phase = stride + i * 2.1f + (s > 0 ? MathF.PI : 0f);
                float swing = MathF.Sin(phase) * 0.38f * moving;
                float lift = MathF.Max(0f, MathF.Cos(phase)) * 0.25f * moving;
                Vector3 hip = new(s * 0.5f, 0.85f + bob, z);
                Vector3 knee = new(s * 1.15f, 1.35f + bob + lift, z + swing * 0.6f);
                Vector3 foot = new(s * 1.5f, 0.02f + lift * 0.6f, z + swing * 1.3f);
                DrawSegment(Vector3.Transform(hip, world), Vector3.Transform(knee, world), 0.1f, flash);
                DrawSegment(Vector3.Transform(knee, world), Vector3.Transform(foot, world), 0.075f, flash);
            }
        }
    }

    private void DrawSegment(Vector3 a, Vector3 b, float r, float flash)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 1e-3f) return;
        Vector3 dir = d / len;
        Quaternion q;
        float dot = Vector3.Dot(Vector3.UnitY, dir);
        if (dot > 0.9999f) q = Quaternion.Identity;
        else if (dot < -0.9999f) q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        else q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitY, dir)), MathF.Acos(dot));
        Matrix4x4 m = Matrix4x4.CreateScale(r, len, r) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(a);
        DrawLit(_legMesh, _objMat, 0, Rl(m), 0f, flash);
    }

    private unsafe void DrawGun(SurfaceExpedition ex, Vector3 eye, Vector3 f, Vector3 right, Vector3 up)
    {
        if (ex.End == SurfaceEnd.Died) return;
        float kick = ex.Recoil;
        float bobX = MathF.Sin(ex.BobPhase * 0.5f) * 0.012f, bobY = MathF.Abs(MathF.Cos(ex.BobPhase * 0.5f)) * 0.012f;
        Vector3 F = Vector3.Normalize(f + up * kick * 0.04f);
        Vector3 L = -Vector3.Normalize(Vector3.Cross(F, up));   // gun space +X = left
        Vector3 U = Vector3.Normalize(up - F * Vector3.Dot(up, F));
        // Shrink about the rifle's centre (-0.17, -0.16, 0.5) and tuck it a little lower right
        Vector3 pivot = L * -0.17f + U * -0.16f + F * 0.5f;
        // Weapon switch: dip out of view and come back up
        float sw = ex.SwitchTimer > 0f ? MathF.Sin(Math.Clamp(ex.SwitchTimer / 0.35f, 0f, 1f) * MathF.PI) : 0f;
        Vector3 origin = eye + (L * (-bobX - 0.015f) + U * (bobY - 0.025f - sw * 0.35f) - F * kick * (ex.Weapon == SurfaceWeapon.Laser ? 0.045f : 0.09f) + pivot * (1f - GunSize)) * GunScale;
        float s = GunScale * GunSize;
        // Raylib layout: rows hold the basis components, the 4th column the translation
        var m = new Matrix4x4(
            L.X * s, U.X * s, F.X * s, origin.X,
            L.Y * s, U.Y * s, F.Y * s, origin.Y,
            L.Z * s, U.Z * s, F.Z * s, origin.Z,
            0f, 0f, 0f, 1f);
        if (DrawGunModel(ex, m)) return;
        DrawLit(WeaponMesh(ex.Weapon), _objMat, 0, m, 0f);
        if (ex.Weapon == SurfaceWeapon.Plasma)
        {
            float charge = Math.Clamp(ex.Ammo[2] / 6f, 0.15f, 1f) * (0.75f + 0.25f * MathF.Sin(ex.Elapsed * 6f));
            Color pc = _objMat.Maps[0].Color;
            _objMat.Maps[0].Color = C(0.18f * charge, 0.6f * charge, 0.36f * charge);
            DrawLit(_plasmaGlowMesh, _objMat, 0, m, 0f);
            _objMat.Maps[0].Color = pc;
        }
        if (ex.Weapon != SurfaceWeapon.Laser) return;
        Vector3 hc = ex.Overheated ? new Vector3(1f, 0.3f, 0.12f) : Vector3.Lerp(new Vector3(0.3f, 0.85f, 1f), new Vector3(1f, 0.45f, 0.12f), ex.Heat);
        Color prev = _objMat.Maps[0].Color;
        _objMat.Maps[0].Color = C(hc.X, hc.Y, hc.Z);
        DrawLit(_coilMesh, _objMat, 0, m, 0f);
        _objMat.Maps[0].Color = prev;
    }

    private void DrawEffects(SurfaceExpedition ex, float time)
    {
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();

        // Smoke (alpha blended)
        foreach (var fx in ex.Fx)
        {
            if (fx.Kind != 4) continue;
            float k = fx.Life / fx.MaxLife;
            float r = 0.5f + (1f - k) * 2.2f;
            byte g = (byte)(ex.Biome == 4 ? 40 : 70);
            Raylib.DrawSphereEx(fx.A, r, 5, 7, new Color(g, g, (byte)(g + 4), (byte)(120 * k)));
        }
        Rlgl.DrawRenderBatchActive();

        // Solid projectile bodies (rockets, grenades) before the glow pass
        foreach (var b in ex.Bolts)
        {
            Vector3 dir = Vector3.Normalize(b.Vel);
            if (b.Kind == 2)
            {
                Raylib.DrawCylinderEx(b.Pos - dir * 0.7f, b.Pos, 0.11f, 0.09f, 8, new Color(70, 72, 78, 255));
                Raylib.DrawCylinderEx(b.Pos, b.Pos + dir * 0.18f, 0.09f, 0f, 8, new Color(200, 60, 40, 255));
            }
            else if (b.Kind == 4) Raylib.DrawSphereEx(b.Pos, 0.16f, 5, 7, new Color(45, 50, 40, 255));
        }
        Rlgl.DrawRenderBatchActive();

        Raylib.BeginBlendMode(BlendMode.Additive);
        foreach (var b in ex.Bolts)
        {
            Vector3 dir = Vector3.Normalize(b.Vel);
            switch (b.Kind)
            {
                case 1:
                    Raylib.DrawSphereEx(b.Pos, 0.22f, 5, 7, new Color(140, 255, 60, 220));
                    Raylib.DrawSphereEx(b.Pos, 0.45f, 5, 7, new Color(80, 200, 30, 60));
                    break;
                case 2:
                    Raylib.DrawCylinderEx(b.Pos - dir * 0.7f, b.Pos - dir * (1.3f + MathF.Sin(time * 60f) * 0.15f), 0.12f, 0f, 7, new Color(255, 170, 60, 230));
                    Raylib.DrawSphereEx(b.Pos - dir * 0.75f, 0.35f, 5, 6, new Color(255, 120, 40, 70));
                    break;
                case 3:
                    Raylib.DrawSphereEx(b.Pos, 0.3f, 6, 8, new Color(190, 255, 220, 255));
                    Raylib.DrawSphereEx(b.Pos, 0.65f, 6, 8, new Color(60, 255, 150, 80));
                    Raylib.DrawCylinderEx(b.Pos - dir * 1.4f, b.Pos, 0.02f, 0.25f, 7, new Color(60, 220, 140, 60));
                    break;
                case 4:
                    if (((int)(time * 8f) & 1) == 0) Raylib.DrawSphereEx(b.Pos, 0.22f, 4, 6, new Color(255, 40, 30, 160));
                    break;
                case 5:
                    Raylib.DrawCylinderEx(b.Pos - dir * 5f, b.Pos, 0.015f, 0.05f, 6, new Color(255, 200, 255, 255));
                    Raylib.DrawCylinderEx(b.Pos - dir * 5f, b.Pos, 0.05f, 0.15f, 6, new Color(200, 60, 255, 90));
                    break;
                case 6:
                    Raylib.DrawCylinderEx(b.Pos - dir * 1.8f, b.Pos, 0.012f, 0.035f, 5, new Color(255, 230, 140, 255));
                    break;
                case 7:
                {
                    float pul = 1f + MathF.Sin(time * 30f + b.Pos.X) * 0.2f;
                    float big = b.Splash > 0f ? 1.5f : 1f;
                    Raylib.DrawSphereEx(b.Pos, 0.25f * pul * big, 5, 7, new Color(210, 255, 200, 255));
                    Raylib.DrawSphereEx(b.Pos, 0.6f * pul * big, 5, 7, new Color(70, 255, 60, 90));
                    Raylib.DrawCylinderEx(b.Pos - dir * 1.2f * big, b.Pos, 0.02f, 0.2f * big, 6, new Color(80, 255, 80, 70));
                    break;
                }
                default:
                    Raylib.DrawCylinderEx(b.Pos - dir * 1.6f, b.Pos, 0.06f, 0.13f, 6, new Color(255, 70, 50, 255));
                    Raylib.DrawSphereEx(b.Pos, 0.28f, 5, 6, new Color(255, 120, 80, 150));
                    Raylib.DrawSphereEx(b.Pos, 0.6f, 5, 6, new Color(255, 60, 40, 50));
                    break;
            }
        }
        foreach (var fx in ex.Fx)
        {
            float k = fx.Life / fx.MaxLife;
            float size = fx.Vel.X > 0f ? fx.Vel.X : 1f;
            switch (fx.Kind)
            {
                case 0:
                    Raylib.DrawCylinderEx(fx.A, fx.B, 0.035f, 0.05f, 6, A(new Color(170, 255, 255, 255), k));
                    Raylib.DrawCylinderEx(fx.A, fx.B, 0.12f, 0.16f, 8, A(new Color(40, 170, 255, 255), 0.5f * k));
                    Raylib.DrawSphereEx(fx.B, 0.35f * k + 0.1f, 5, 6, A(new Color(120, 230, 255, 255), k));
                    break;
                case 1:
                    Color sc = fx.B.X >= 2f ? new Color(255, 110, 60, 255) : fx.B.X >= 1f ? new Color(255, 220, 110, 255) : new Color(140, 230, 255, 255);
                    Raylib.DrawCube(fx.A, 0.09f, 0.09f, 0.09f, A(sc, k));
                    Raylib.DrawLine3D(fx.A, fx.A - fx.Vel * 0.04f, A(sc, k));
                    break;
                case 2:
                    Color dc = fx.B.X > 0.5f ? new Color(120, 255, 60, 255) : new Color(255, 120, 40, 255);
                    Raylib.DrawCube(fx.A, 0.2f, 0.2f, 0.2f, A(dc, MathF.Max(0f, k * 2f - 1f)));
                    break;
                case 3:
                    Raylib.DrawSphereEx(fx.A, (1.2f + (1f - k) * 4f) * MathF.Sqrt(size), 7, 9, A(new Color(255, 220, 150, 255), k * 0.6f));
                    break;
                case 5:
                {
                    float rr = (0.6f + (1f - k) * 2.4f) * size;
                    Raylib.DrawSphereEx(fx.A, rr, 7, 9, A(new Color(255, 140, 40, 255), k * 0.85f));
                    Raylib.DrawSphereEx(fx.A, rr * 0.6f, 6, 8, A(new Color(255, 240, 180, 255), k));
                    break;
                }
                case 6:
                {
                    float rr = (0.4f + (1f - k) * 2f) * size;
                    Raylib.DrawSphereEx(fx.A, rr, 6, 8, A(new Color(110, 255, 50, 255), k * 0.6f));
                    Raylib.DrawSphereEx(fx.A, rr * 0.5f, 5, 7, A(new Color(220, 255, 160, 255), k * 0.8f));
                    break;
                }
                case 7:
                {
                    Raylib.DrawCylinderEx(fx.A, fx.B, 0.03f * k + 0.01f, 0.03f * k + 0.01f, 6, A(new Color(230, 245, 255, 255), k));
                    Raylib.DrawCylinderEx(fx.A, fx.B, 0.18f * (2f - k), 0.18f * (2f - k), 8, A(new Color(60, 120, 255, 255), 0.4f * k));
                    // Spiral ions around the slug path
                    Vector3 d = fx.B - fx.A;
                    float len = d.Length();
                    if (len > 0.1f)
                    {
                        Vector3 dn = d / len;
                        Vector3 u = Vector3.Normalize(Vector3.Cross(dn, MathF.Abs(dn.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(dn, u);
                        int steps = Math.Min(160, (int)(len * 2f));
                        for (int i = 0; i < steps; i++)
                        {
                            float t = i / (float)steps * len, ang = t * 2.2f + time * 6f;
                            Vector3 p = fx.A + dn * t + (u * MathF.Cos(ang) + v * MathF.Sin(ang)) * (0.12f + (1f - k) * 0.5f);
                            Raylib.DrawCube(p, 0.05f, 0.05f, 0.05f, A(new Color(140, 190, 255, 255), k));
                        }
                    }
                    break;
                }
                case 8:
                    Raylib.DrawCylinderEx(fx.A, fx.B, 0.012f, 0.012f, 4, A(new Color(255, 220, 140, 255), k * 0.8f));
                    break;
            }
        }
        // Relic beacons, pad uplink, drone thrusters
        foreach (var r in ex.Relics)
        {
            if (r.Taken || r.Zone != ex.Zone) continue;
            Vector3 c = r.Pos + new Vector3(0f, 1.55f, 0f);
            Color tc = RelicTint(r.Kind);
            Raylib.DrawSphereEx(c, 1.1f + MathF.Sin(time * 3f) * 0.1f, 7, 9, new Color(tc.R, (byte)(tc.G * 190 / 255), (byte)(tc.B * 70 / 255), (byte)45));
            if (ex.Zone == SurfaceZone.Surface) Raylib.DrawCylinder(r.Pos, 0.35f, 0.15f, 120f, 8, new Color(tc.R, (byte)(tc.G * 200 / 255), (byte)(tc.B * 90 / 255), (byte)40));
        }
        if (ex.Zone == SurfaceZone.Surface)
        {
            Vector3 pad = ex.PadPos;
            float pulse = 0.5f + 0.5f * MathF.Sin(time * 3f);
            Raylib.DrawCylinder(pad + new Vector3(0f, 0.4f, 0f), 0.9f, 0.6f, 180f, 14, new Color(90, 220, 255, (int)(ex.AtPad ? 60 : 32)));
            Raylib.DrawCylinder(pad + new Vector3(0f, 0.4f, 0f), 0.25f, 0.2f, 180f, 8, new Color(200, 255, 255, 70));
            for (int i = 0; i < 3; i++)
            {
                float y = (time * 1.5f + i * 0.7f) % 2.1f;
                Raylib.DrawCircle3D(pad + new Vector3(0f, 0.5f + y, 0f), 2.4f - y * 0.6f, Vector3.UnitX, 90f, new Color(120, 240, 255, (int)(150 * (1f - y / 2.1f) * (0.6f + 0.4f * pulse))));
            }
        }
        foreach (var e in ex.Enemies)
        {
            if (!e.Alive || e.Zone != ex.Zone) continue;
            if (e.Kind is SurfaceEnemyKind.Drone or SurfaceEnemyKind.Brute && ModelFor(e.Kind) != null) continue;   // the models glow by themselves
            switch (e.Kind)
            {
                case SurfaceEnemyKind.Drone:
                {
                    Vector3 n = e.Pos - new Vector3(0f, 0.62f, 0f);
                    Raylib.DrawCylinderEx(n, n - new Vector3(0f, 0.7f + MathF.Sin(time * 40f + e.Anim) * 0.12f, 0f), 0.11f, 0f, 8, new Color(120, 200, 255, 150));
                    Raylib.DrawSphereEx(e.Pos + new Vector3(MathF.Sin(e.Yaw) * 0.8f, 0.04f, MathF.Cos(e.Yaw) * 0.8f), 0.35f, 5, 6, new Color(255, 40, 30, 60));
                    break;
                }
                case SurfaceEnemyKind.Thargoid:
                {
                    float p = 0.7f + 0.3f * MathF.Sin(time * 4f + e.Anim);
                    Raylib.DrawSphereEx(e.Pos - new Vector3(0f, 0.95f, 0f), 0.9f * p, 6, 8, new Color(80, 255, 70, 70));
                    Raylib.DrawCylinderEx(e.Pos - new Vector3(0f, 0.9f, 0f), e.Pos - new Vector3(0f, 3.2f, 0f), 0.6f, 0f, 10, new Color(60, 255, 60, 28));
                    Raylib.DrawCircle3D(e.Pos, 2.9f + MathF.Sin(time * 2f) * 0.1f, Vector3.UnitX, 90f, new Color(90, 255, 90, 90));
                    break;
                }
                case SurfaceEnemyKind.Thargon:
                    Raylib.DrawSphereEx(e.Pos, 0.45f, 5, 6, new Color(80, 255, 80, 45));
                    break;
                case SurfaceEnemyKind.Sniper when e.Charge > 0.02f:
                {
                    // Laser sight on the player while the shot charges
                    Vector3 from = _muzzles.TryGetValue(e, out Vector3 mz) ? mz : e.Pos + new Vector3(0f, 1.54f, 0f) + new Vector3(MathF.Sin(e.Yaw), 0f, MathF.Cos(e.Yaw)) * 1.3f;
                    Vector3 to = ex.Eye - new Vector3(0f, 0.25f, 0f);
                    byte al = (byte)Math.Clamp((int)(80 + e.Charge * 170), 0, 255);
                    Raylib.DrawCylinderEx(from, to, 0.012f, 0.02f, 4, new Color((byte)255, (byte)30, (byte)40, al));
                    Raylib.DrawSphereEx(from, 0.08f + e.Charge * 0.12f, 4, 6, new Color((byte)255, (byte)60, (byte)60, al));
                    break;
                }
                case SurfaceEnemyKind.Brute:
                    Raylib.DrawSphereEx(e.Pos + new Vector3(0f, 3.5f, 0f) + new Vector3(MathF.Sin(e.Yaw), 0f, MathF.Cos(e.Yaw)) * 1.35f, 0.45f, 5, 6, new Color(255, 90, 30, 50));
                    break;
            }
        }
        DrawObjectiveGlow(ex, time);
        DrawMotes(ex, time);
        Raylib.EndBlendMode();
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthMask();
    }

    private void DrawMotes(SurfaceExpedition ex, float time)
    {
        if (_motes.Length == 0 || ex.Zone != SurfaceZone.Surface) return;
        Vector3 c = ex.Eye;
        Color col = _look.MoteKind switch
        {
            1 => new Color(230, 240, 255, 200),
            2 => new Color(200, 160, 110, 90),
            3 => new Color(255, 130, 40, 220),
            4 => new Color(170, 120, 255, 160),
            _ => new Color(255, 255, 200, 90)
        };
        Vector3 drift = _look.MoteKind switch
        {
            1 => new Vector3(0.6f, -1.6f, 0.3f),
            2 => new Vector3(4f, -0.2f, 1f),
            3 => new Vector3(0.2f, 1.2f, 0.4f),
            _ => new Vector3(0.3f, 0.15f, 0.2f)
        };
        for (int i = 0; i < _motes.Length; i++)
        {
            Vector3 m = _motes[i] + drift * time + new Vector3(MathF.Sin(time + i), 0f, MathF.Cos(time * 0.7f + i)) * 0.3f;
            float x = Wrap(m.X - c.X, 40f), y = Wrap(m.Y - c.Y + 6f, 16f) - 6f, z = Wrap(m.Z - c.Z, 40f);
            float s = _look.MoteKind == 1 ? 0.045f : 0.035f;
            Raylib.DrawCube(c + new Vector3(x, y, z), s, s, s, col);
        }
    }

    private static float Wrap(float v, float size)
    {
        v %= size;
        if (v < -size * 0.5f) v += size;
        if (v > size * 0.5f) v -= size;
        return v;
    }

    // ---------------- HUD ----------------

    private void DrawHud(SurfaceExpedition ex, Rectangle area, BitmapFont font, Camera3D cam, int w, int h)
    {
        float cx = area.X + w * 0.5f, cy = area.Y + h * 0.5f;
        var inv = CultureInfo.InvariantCulture;

        // World markers: pad, entrances, relics in this zone, a Kryll if one is about
        if (ex.Zone == SurfaceZone.Surface)
        {
            DrawMarker(ex.PadPos + new Vector3(0f, 3f, 0f), $"PAD {Dist(ex, ex.PadPos)}M", new Color(110, 240, 255, 255), area, font, cam, w, h, clampToEdge: true);
            DrawMarker(ex.FactoryDoor + new Vector3(0f, 8.5f, 0f), $"FACTORY {Dist(ex, ex.FactoryDoor)}M", new Color(255, 170, 90, 255), area, font, cam, w, h, clampToEdge: false);
            DrawMarker(ex.CaveMouth + new Vector3(0f, 7.5f, 0f), $"CAVE {Dist(ex, ex.CaveMouth)}M", new Color(190, 160, 255, 255), area, font, cam, w, h, clampToEdge: false);
        }
        else
        {
            Vector3 exit = ex.Interior!.ExitPos;
            DrawMarker(exit + new Vector3(0f, 2.6f, 0f), $"EXIT {Dist(ex, exit)}M", new Color(110, 240, 255, 255), area, font, cam, w, h, clampToEdge: true);
        }
        foreach (var r in ex.Relics)
            if (!r.Taken && r.Zone == ex.Zone)
            {
                string label = r.Kind switch { 1 => "CORE", 2 => "HEART", 3 => "ARTEFACT", _ => "RELIC" };
                DrawMarker(r.Pos + new Vector3(0f, 2.5f, 0f), $"{label} {Dist(ex, r.Pos)}M", new Color(255, 220, 100, 255), area, font, cam, w, h, clampToEdge: r.Kind == 3);
            }
        foreach (var e in ex.Enemies)
            if (e.Alive && e.Kind == SurfaceEnemyKind.Thargoid && e.Zone == ex.Zone)
                DrawMarker(e.Pos + new Vector3(0f, 3.2f, 0f), $"KRYLL {Dist(ex, e.Pos)}M", new Color(120, 255, 110, 255), area, font, cam, w, h, clampToEdge: true);
        DrawObjectiveHud(ex, area, font, cam, w, h);


        // Crosshair
        Color ch = ex.Overheated ? C64Palette.LightRed : new Color(220, 255, 255, 230);
        Raylib.DrawLineEx(new Vector2(cx - 12, cy), new Vector2(cx - 4, cy), 2f, ch);
        Raylib.DrawLineEx(new Vector2(cx + 4, cy), new Vector2(cx + 12, cy), 2f, ch);
        Raylib.DrawLineEx(new Vector2(cx, cy - 12), new Vector2(cx, cy - 4), 2f, ch);
        Raylib.DrawLineEx(new Vector2(cx, cy + 4), new Vector2(cx, cy + 12), 2f, ch);
        if (ex.HitMarker > 0f)
        {
            Color hm = A(new Color(255, 230, 120, 255), ex.HitMarker);
            Raylib.DrawLineEx(new Vector2(cx - 14, cy - 14), new Vector2(cx - 7, cy - 7), 2f, hm);
            Raylib.DrawLineEx(new Vector2(cx + 14, cy - 14), new Vector2(cx + 7, cy - 7), 2f, hm);
            Raylib.DrawLineEx(new Vector2(cx - 14, cy + 14), new Vector2(cx - 7, cy + 7), 2f, hm);
            Raylib.DrawLineEx(new Vector2(cx + 14, cy + 14), new Vector2(cx + 7, cy + 7), 2f, hm);
        }

        // Clock
        int secs = (int)MathF.Ceiling(ex.TimeLeft);
        string clock = $"{secs / 60}:{secs % 60:00}";
        Color clockCol = ex.TimeLeft <= 30f ? (((int)(ex.Elapsed * 4f) & 1) == 0 ? C64Palette.LightRed : C64Palette.White)
            : ex.TimeLeft <= 60f ? C64Palette.Yellow : C64Palette.White;
        Raylib.DrawRectangle((int)cx - 110, (int)area.Y + 8, 220, 54, new Color(0, 0, 0, 120));
        font.DrawTextCentered(clock, cx, area.Y + 12, 3, clockCol);
        font.DrawTextCentered(ex.SiteName, cx, area.Y + 44, 1, new Color(160, 230, 255, 255));

        // Top-left haul panel
        int relicsTotal = ex.Relics.Count;
        Raylib.DrawRectangle((int)area.X + 10, (int)area.Y + 10, 250, 64, new Color(0, 0, 0, 120));
        font.DrawText(ex.RelicsAvailable ? $"RELICS {ex.RelicsTaken}/{relicsTotal}" : "RELICS - PICKED CLEAN", area.X + 18, area.Y + 16, 1, new Color(255, 220, 100, 255));
        font.DrawText($"KILLS  {ex.Kills}", area.X + 18, area.Y + 32, 1, C64Palette.LightRed);
        font.DrawText($"HAUL   {MarketDatabase.FormatCredits(ex.TotalCashTenths)}", area.X + 18, area.Y + 48, 1, C64Palette.LightGreen);

        // Bottom-left vitals
        float bx = area.X + 18, by = area.Y + h - 70;
        Raylib.DrawRectangle((int)bx - 8, (int)by - 10, 280, 64, new Color(0, 0, 0, 120));
        font.DrawText("HEALTH", bx, by - 2, 1, C64Palette.White);
        Raylib.DrawRectangle((int)bx + 70, (int)by - 4, 180, 14, new Color(40, 0, 0, 200));
        Color hpCol = ex.Hp > 50f ? C64Palette.Green : ex.Hp > 25f ? C64Palette.Yellow : C64Palette.LightRed;
        Raylib.DrawRectangle((int)bx + 70, (int)by - 4, (int)(180 * Math.Clamp(ex.Hp / 100f, 0f, 1f)), 14, hpCol);
        if (ex.Weapon == SurfaceWeapon.Laser)
        {
            font.DrawText("HEAT", bx, by + 24, 1, C64Palette.White);
            Raylib.DrawRectangle((int)bx + 70, (int)by + 22, 180, 14, new Color(0, 20, 30, 200));
            Color heatCol = ex.Overheated ? C64Palette.LightRed : ex.Heat > 0.7f ? C64Palette.Yellow : C64Palette.Cyan;
            Raylib.DrawRectangle((int)bx + 70, (int)by + 22, (int)(180 * Math.Clamp(ex.Heat, 0f, 1f)), 14, heatCol);
            if (ex.Overheated) font.DrawText("HOT", bx + 210, by + 25, 1, C64Palette.White);
        }
        else
        {
            int wi = (int)ex.Weapon, ammo = ex.Ammo[wi], max = SurfaceExpedition.MaxAmmo[wi];
            font.DrawText("AMMO", bx, by + 24, 1, C64Palette.White);
            Raylib.DrawRectangle((int)bx + 70, (int)by + 22, 180, 14, new Color(30, 20, 0, 200));
            Color ac = ammo == 0 ? C64Palette.LightRed : ammo * 4 <= max ? C64Palette.Yellow : C64Palette.LightGreen;
            Raylib.DrawRectangle((int)bx + 70, (int)by + 22, (int)(180 * Math.Clamp(ammo / (float)max, 0f, 1f)), 14, ac);
            font.DrawText(ammo.ToString(inv), bx + 256, by + 25, 1, C64Palette.White);
        }

        // Bottom-right weapon rack: 1-4 with ammo
        float wx = area.X + w - 300, wy = area.Y + h - 70;
        Raylib.DrawRectangle((int)wx - 8, (int)wy - 10, 296, 64, new Color(0, 0, 0, 120));
        font.DrawText(SurfaceExpedition.WeaponNames[(int)ex.Weapon], wx, wy - 2, 2, C64Palette.Yellow);
        for (int i = 0; i < 4; i++)
        {
            bool sel = i == (int)ex.Weapon;
            bool has = i == 0 || ex.Ammo[i] > 0;
            float sx = wx + i * 72;
            Raylib.DrawRectangle((int)sx, (int)wy + 22, 66, 22, sel ? new Color(255, 220, 100, 90) : new Color(40, 40, 40, 140));
            if (sel) Raylib.DrawRectangleLines((int)sx, (int)wy + 22, 66, 22, C64Palette.Yellow);
            string txt = i == 0 ? "1 LAS" : $"{i + 1} {ex.Ammo[i]}";
            font.DrawText(txt, sx + 6, wy + 28, 1, has ? C64Palette.White : C64Palette.Grey);
        }

        DrawRadar(ex, area.X + w - 92, area.Y + 92, 76f);

        // Pad prompt / messages / help
        if (ex.End == SurfaceEnd.None && ex.AtPad)
            font.DrawTextCentered("[Z] BEAM UP TO THE SHIP", cx, cy + 60, 2, ((int)(ex.Elapsed * 3f) & 1) == 0 ? new Color(120, 240, 255, 255) : C64Palette.White);
        if (ex.End == SurfaceEnd.None && ex.UsePrompt.Length > 0)
            font.DrawTextCentered(ex.UsePrompt, cx, cy + 90, 2, ((int)(ex.Elapsed * 3f) & 1) == 0 ? new Color(255, 200, 120, 255) : C64Palette.White);
        if (ex.MessageTimer > 0f && ex.Message.Length > 0)
            font.DrawTextCentered(ex.Message, cx, cy - 90, 2, C64Palette.Yellow);
        if (ex.Elapsed < 7f && ex.End == SurfaceEnd.None)
            font.DrawTextCentered("WASD MOVE  MOUSE LOOK  LMB FIRE  1-4/WHEEL WEAPON  E USE  SHIFT SPRINT  SPACE JUMP  Z BEAM UP  ESC/P PAUSE",
                cx, area.Y + h - 24, 1, new Color(200, 220, 230, 220));

        // Damage, low health, beam-in / beam-out
        if (ex.DamageFlash > 0f) Raylib.DrawRectangle((int)area.X, (int)area.Y, w, h, A(new Color(200, 0, 0, 255), ex.DamageFlash * 0.32f));
        if (ex.Hp < 30f && ex.End == SurfaceEnd.None)
        {
            float p = 0.5f + 0.5f * MathF.Sin(ex.Elapsed * 6f);
            Raylib.DrawRectangleLinesEx(new Rectangle(area.X, area.Y, w, h), 18f, A(new Color(220, 0, 0, 255), 0.25f + 0.25f * p));
        }
        if (ex.ZoneFade > 0f) Raylib.DrawRectangle((int)area.X, (int)area.Y, w, h, A(Color.Black, Math.Clamp(ex.ZoneFade, 0f, 1f)));
        if (ex.BeamInTimer > 0f) Raylib.DrawRectangle((int)area.X, (int)area.Y, w, h, A(new Color(200, 250, 255, 255), ex.BeamInTimer / 1.1f));
        if (ex.End != SurfaceEnd.None)
        {
            Color fade = ex.End == SurfaceEnd.Died ? new Color(120, 0, 0, 255) : new Color(200, 250, 255, 255);
            float a = ex.End == SurfaceEnd.Died && ex.BeamOutTimer <= 0f ? 0.45f : Math.Clamp(ex.BeamOutTimer / 1.2f, 0f, 1f);
            Raylib.DrawRectangle((int)area.X, (int)area.Y, w, h, A(fade, a));
        }
        if (ex.Paused)
        {
            Raylib.DrawRectangle((int)area.X, (int)area.Y, w, h, new Color(0, 0, 0, 150));
            font.DrawTextCentered("EXPEDITION PAUSED", cx, cy - 40, 3, C64Palette.White);
            font.DrawTextCentered("ESC  RESUME", cx, cy + 10, 2, C64Palette.Cyan);
            font.DrawTextCentered("Q  EMERGENCY RECALL (LEAVES THE HAUL BEHIND)", cx, cy + 40, 2, C64Palette.LightRed);
        }
        _ = inv;
    }

    private static string Dist(SurfaceExpedition ex, Vector3 p) =>
        ((int)new Vector2(p.X - ex.Pos.X, p.Z - ex.Pos.Z).Length()).ToString(CultureInfo.InvariantCulture);

    private static void DrawMarker(Vector3 world, string label, Color col, Rectangle area, BitmapFont font, Camera3D cam, int w, int h, bool clampToEdge)
    {
        Vector3 d = world - cam.Position;
        Vector3 f = Vector3.Normalize(cam.Target - cam.Position);
        bool ahead = Vector3.Dot(d, f) > 0.5f;
        Vector2 s = Raylib.GetWorldToScreenEx(world, cam, w, h);
        bool inside = ahead && s.X > 20 && s.X < w - 20 && s.Y > 70 && s.Y < h - 20;
        if (inside)
        {
            Vector2 p = new(area.X + s.X, area.Y + s.Y);
            Raylib.DrawTriangle(p + new Vector2(0, 6), p + new Vector2(6, -4), p + new Vector2(-6, -4), col);
            font.DrawTextCentered(label, p.X, p.Y - 18, 1, col);
            return;
        }
        if (!clampToEdge) return;
        // Edge arrow toward the target
        Vector3 right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY));
        Vector2 dir = new(Vector3.Dot(d, right), -Vector3.Dot(d, Vector3.Cross(right, f)));
        if (!ahead && dir.LengthSquared() < 1e-3f) dir = new Vector2(0, 1);
        if (!ahead) dir.Y = MathF.Abs(dir.Y) + 0.2f;
        dir = Vector2.Normalize(dir);
        float hx = w * 0.5f - 40f, hy = h * 0.5f - 60f;
        float t = MathF.Min(hx / MathF.Max(1e-3f, MathF.Abs(dir.X)), hy / MathF.Max(1e-3f, MathF.Abs(dir.Y)));
        Vector2 tip = new(area.X + w * 0.5f + dir.X * t, area.Y + h * 0.5f + dir.Y * t);
        Vector2 perp = new(-dir.Y, dir.X);
        Vector2 back = tip - dir * 14f;
        Raylib.DrawTriangle(tip, back - perp * 7f, back + perp * 7f, col);
        Raylib.DrawTriangle(tip, back + perp * 7f, back - perp * 7f, col);
        font.DrawTextCentered(label, Math.Clamp(back.X - dir.X * 26f, area.X + 50, area.X + w - 50), back.Y - dir.Y * 20f - 4f, 1, col);
    }

    private static void DrawRadar(SurfaceExpedition ex, float rx, float ry, float r)
    {
        const float range = 130f;
        Raylib.DrawCircleV(new Vector2(rx, ry), r, new Color(0, 20, 10, 150));
        Raylib.DrawCircleLinesV(new Vector2(rx, ry), r, new Color(90, 220, 140, 200));
        Raylib.DrawCircleLinesV(new Vector2(rx, ry), r * 0.5f, new Color(90, 220, 140, 90));
        Raylib.DrawTriangle(new Vector2(rx, ry - 7), new Vector2(rx - 5, ry + 5), new Vector2(rx + 5, ry + 5), C64Palette.White);
        Vector3 f = ex.FlatForward, right = ex.Right;
        void Blip(Vector3 p, Color c, float size)
        {
            Vector3 d = p - ex.Pos;
            float x = Vector3.Dot(d, right) / range * r, y = -Vector3.Dot(d, f) / range * r;
            float len = MathF.Sqrt(x * x + y * y);
            if (len > r - 3f) { x *= (r - 3f) / len; y *= (r - 3f) / len; size *= 0.7f; }
            Raylib.DrawRectangle((int)(rx + x - size * 0.5f), (int)(ry + y - size * 0.5f), (int)size, (int)size, c);
        }
        if (ex.Zone == SurfaceZone.Surface)
        {
            Blip(ex.PadPos, new Color(110, 240, 255, 255), 7f);
            Blip(ex.FactoryDoor, new Color(255, 170, 90, 255), 6f);
            Blip(ex.CaveMouth, new Color(190, 160, 255, 255), 6f);
        }
        else Blip(ex.Interior!.ExitPos, new Color(110, 240, 255, 255), 7f);
        foreach (var rl in ex.Relics) if (!rl.Taken && rl.Zone == ex.Zone) Blip(rl.Pos, new Color(255, 220, 100, 255), 6f);
        ObjectiveBlips(ex, Blip);
        foreach (var e in ex.Enemies)
        {
            if (!e.Alive || e.Zone != ex.Zone || e.Cloak > 0.6f) continue;
            Color bc = e.IsAlien ? new Color(110, 255, 100, 255) : e.Flies ? new Color(255, 80, 70, 255) : e.IsHumanoid ? new Color(255, 230, 90, 255) : new Color(255, 150, 60, 255);
            Blip(e.Pos, bc, e.Kind is SurfaceEnemyKind.Brute or SurfaceEnemyKind.Thargoid ? 8f : e.Kind == SurfaceEnemyKind.Swarmer ? 3f : 5f);
        }
    }

}
