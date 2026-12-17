using System.Numerics;
using Raylib_cs;

namespace Alite;

public enum GraphicsStyle
{
    Realistic = 0,
    Vibrant = 1,
    Wireframe = 2
}

public readonly record struct SystemVisualProfile(
    Vector3 SkyColorA,
    Vector3 SkyColorB,
    Vector3 SkyColorC,
    int Biome,
    Vector3 PlanetOcean,
    Vector3 PlanetLand,
    Vector3 PlanetAtmo,
    bool HasRings,
    Vector3 RingTilt,
    float TechPopFactor,
    Vector3 SunCore,
    Vector3 SunCorona,
    float SeedFloat
);

/// <summary>
/// Manages GLSL 3.30 fragment shaders supporting both Realistic Cinematic Space (Elite Dangerous style)
/// and Vibrant Sci-Fi Space (Homeworld / No Man's Sky style) for the 3D skybox, planets + rings, and sun.
/// </summary>
public sealed class SpaceShaders : IDisposable
{
    private Texture2D _whitePixel;
    private bool _hasTexture;

    private Shader _skyShader;
    private Shader _planetShader;
    private Shader _sunShader;
    private Shader _shipShader;
    private Shader _hyperspaceShader;
    private Shader _mistShader;
    private bool _hasShaders;
    private bool _hasMist;

    // Skybox uniform locations
    private int _skyCamRight, _skyCamUp, _skyCamFwd, _skyAspect, _skySeed, _skyTime, _skyRealistic;
    private int _skyColA, _skyColB, _skyColC;

    // Planet uniform locations
    private int _plSunDir, _plTime, _plSeed, _plBiome, _plTechPop, _plHasRings, _plRingTilt, _plSphereScale, _plRealistic;
    private int _plOcean, _plLand, _plAtmo;

    // Sun uniform locations
    private int _sunTime, _sunSphereScale, _sunRealistic, _sunCore, _sunCorona;

    // Spacecraft hull uniform locations
    private int _shSunDir, _shViewDir, _shNormalView, _shBaseCol, _shAccentCol, _shEmissiveCol;
    private int _shMaterialType, _shFaceSeed, _shDamage, _shHitFlash, _shRealistic, _shTime, _shNormalFromColor;

    // Hyperspace wormhole uniform locations
    private int _hyTime, _hyProgress, _hyAspect, _hyGalactic;

    // Glow-mist (Thargoid aura / gas cloud) uniform locations
    private int _miTime, _miSeed, _miColor, _miIntensity, _miSwirl;

    /// <summary>True when the volumetric glow-mist shader compiled (it is optional: a failure never disables the others).</summary>
    public bool MistReady => IsReady && _hasMist;

    public bool IsReady => _hasTexture && _hasShaders;

    public void Initialize()
    {
        if (IsReady) return;

        Image img = Raylib.GenImageColor(1, 1, Color.White);
        _whitePixel = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        _hasTexture = true;

        _skyShader = Raylib.LoadShaderFromMemory(null!, SkyboxFragmentShader);
        _planetShader = Raylib.LoadShaderFromMemory(null!, PlanetFragmentShader);
        _sunShader = Raylib.LoadShaderFromMemory(null!, SunFragmentShader);
        _shipShader = Raylib.LoadShaderFromMemory(ShipVertexShader, ShipFragmentShader);
        _hyperspaceShader = Raylib.LoadShaderFromMemory(null!, HyperspaceFragmentShader);

        if (!Raylib.IsShaderValid(_skyShader) ||
            !Raylib.IsShaderValid(_planetShader) ||
            !Raylib.IsShaderValid(_sunShader) ||
            !Raylib.IsShaderValid(_shipShader) ||
            !Raylib.IsShaderValid(_hyperspaceShader))
        {
            return;
        }

        _skyCamRight  = Raylib.GetShaderLocation(_skyShader, "uCamRight");
        _skyCamUp     = Raylib.GetShaderLocation(_skyShader, "uCamUp");
        _skyCamFwd    = Raylib.GetShaderLocation(_skyShader, "uCamFwd");
        _skyAspect    = Raylib.GetShaderLocation(_skyShader, "uAspect");
        _skySeed      = Raylib.GetShaderLocation(_skyShader, "uSeed");
        _skyTime      = Raylib.GetShaderLocation(_skyShader, "uTime");
        _skyRealistic = Raylib.GetShaderLocation(_skyShader, "uRealistic");
        _skyColA      = Raylib.GetShaderLocation(_skyShader, "uColorA");
        _skyColB      = Raylib.GetShaderLocation(_skyShader, "uColorB");
        _skyColC      = Raylib.GetShaderLocation(_skyShader, "uColorC");

        _plSunDir      = Raylib.GetShaderLocation(_planetShader, "uSunDir");
        _plTime        = Raylib.GetShaderLocation(_planetShader, "uTime");
        _plSeed        = Raylib.GetShaderLocation(_planetShader, "uSeed");
        _plBiome       = Raylib.GetShaderLocation(_planetShader, "uBiome");
        _plTechPop     = Raylib.GetShaderLocation(_planetShader, "uTechPop");
        _plHasRings    = Raylib.GetShaderLocation(_planetShader, "uHasRings");
        _plRingTilt    = Raylib.GetShaderLocation(_planetShader, "uRingTilt");
        _plSphereScale = Raylib.GetShaderLocation(_planetShader, "uSphereScale");
        _plRealistic   = Raylib.GetShaderLocation(_planetShader, "uRealistic");
        _plOcean       = Raylib.GetShaderLocation(_planetShader, "uColorOcean");
        _plLand        = Raylib.GetShaderLocation(_planetShader, "uColorLand");
        _plAtmo        = Raylib.GetShaderLocation(_planetShader, "uColorAtmo");

        _sunTime        = Raylib.GetShaderLocation(_sunShader, "uTime");
        _sunSphereScale = Raylib.GetShaderLocation(_sunShader, "uSphereScale");
        _sunRealistic   = Raylib.GetShaderLocation(_sunShader, "uRealistic");
        _sunCore        = Raylib.GetShaderLocation(_sunShader, "uColorCore");
        _sunCorona      = Raylib.GetShaderLocation(_sunShader, "uColorCorona");

        _shSunDir       = Raylib.GetShaderLocation(_shipShader, "uSunDir");
        _shViewDir      = Raylib.GetShaderLocation(_shipShader, "uViewDir");
        _shNormalView   = Raylib.GetShaderLocation(_shipShader, "uNormalView");
        _shBaseCol      = Raylib.GetShaderLocation(_shipShader, "uBaseColor");
        _shAccentCol    = Raylib.GetShaderLocation(_shipShader, "uAccentColor");
        _shEmissiveCol  = Raylib.GetShaderLocation(_shipShader, "uEmissiveColor");
        _shMaterialType = Raylib.GetShaderLocation(_shipShader, "uMaterialType");
        _shFaceSeed     = Raylib.GetShaderLocation(_shipShader, "uFaceSeed");
        _shNormalFromColor = Raylib.GetShaderLocation(_shipShader, "uNormalFromColor");
        _shDamage       = Raylib.GetShaderLocation(_shipShader, "uDamage");
        _shHitFlash     = Raylib.GetShaderLocation(_shipShader, "uHitFlash");
        _shRealistic    = Raylib.GetShaderLocation(_shipShader, "uRealistic");
        _shTime         = Raylib.GetShaderLocation(_shipShader, "uTime");

        _hyTime     = Raylib.GetShaderLocation(_hyperspaceShader, "uTime");
        _hyProgress = Raylib.GetShaderLocation(_hyperspaceShader, "uProgress");
        _hyAspect   = Raylib.GetShaderLocation(_hyperspaceShader, "uAspect");
        _hyGalactic = Raylib.GetShaderLocation(_hyperspaceShader, "uGalactic");

        _hasShaders = true;

        _mistShader = Raylib.LoadShaderFromMemory(null!, MistFragmentShader);
        if (Raylib.IsShaderValid(_mistShader))
        {
            _miTime      = Raylib.GetShaderLocation(_mistShader, "uTime");
            _miSeed      = Raylib.GetShaderLocation(_mistShader, "uSeed");
            _miColor     = Raylib.GetShaderLocation(_mistShader, "uColor");
            _miIntensity = Raylib.GetShaderLocation(_mistShader, "uIntensity");
            _miSwirl     = Raylib.GetShaderLocation(_mistShader, "uSwirl");
            _hasMist = true;
        }
    }

    public static SystemVisualProfile GetSystemVisualProfile(
        ushort seed0,
        ushort seed1,
        byte economy,
        byte techLevel,
        byte population,
        GraphicsStyle style = GraphicsStyle.Realistic)
    {
        bool realistic = style == GraphicsStyle.Realistic;

        // Biome selection driven by Elite economy & seed
        int biome = economy switch
        {
            5 or 6 => (seed0 & 3) == 0 ? 5 : 0, // Rich/Average Agricultural -> Lush Earthlike (or Exotic)
            4 or 7 => (seed0 & 1) == 0 ? 2 : 0, // Mainly/Poor Agricultural -> Desert/Canyon or Earthlike
            0 or 1 => ((seed1 >> 2) % 3) switch { 0 => 4, 1 => 1, _ => 3 }, // Rich/Average Industrial -> Volcanic, Gas Giant, or Ice
            _ => ((seed0 >> 2) + economy) % 6
        };

        int palIdx = ((seed0 >> 3) + economy) % 6;
        Vector3 skyA, skyB, skyC;
        Vector3 ocean, land, atmo;
        Vector3 sunCore, sunCorona;

        if (realistic)
        {
            // Restrained astronomical Milky Way & deep-space nebula palettes
            (skyA, skyB, skyC) = palIdx switch
            {
                0 => (new Vector3(0.11f, 0.14f, 0.22f), new Vector3(0.24f, 0.16f, 0.12f), new Vector3(0.46f, 0.36f, 0.25f)), // Galactic dust & pale gold core
                1 => (new Vector3(0.10f, 0.15f, 0.25f), new Vector3(0.20f, 0.08f, 0.10f), new Vector3(0.36f, 0.42f, 0.56f)), // Cosmic slate & faint H-alpha
                2 => (new Vector3(0.08f, 0.16f, 0.20f), new Vector3(0.22f, 0.18f, 0.14f), new Vector3(0.30f, 0.44f, 0.46f)), // Faint O-III teal & warm dust
                3 => (new Vector3(0.16f, 0.10f, 0.14f), new Vector3(0.12f, 0.16f, 0.26f), new Vector3(0.48f, 0.30f, 0.22f)), // Barnards Loop amber-crimson & blue
                4 => (new Vector3(0.09f, 0.13f, 0.24f), new Vector3(0.24f, 0.20f, 0.13f), new Vector3(0.42f, 0.46f, 0.52f)), // Pleiades reflection blue & silver
                _ => (new Vector3(0.14f, 0.11f, 0.20f), new Vector3(0.22f, 0.17f, 0.11f), new Vector3(0.44f, 0.34f, 0.28f))  // Orion faint violet & warm core
            };

            // Photorealistic orbital planet hues
            (ocean, land, atmo) = biome switch
            {
                0 => (new Vector3(0.03f, 0.14f, 0.32f), new Vector3(0.22f, 0.34f, 0.18f), new Vector3(0.32f, 0.62f, 0.96f)), // Earth-like (navy oceans, olive/tan land, Rayleigh sky)
                1 => (new Vector3(0.68f, 0.54f, 0.38f), new Vector3(0.44f, 0.34f, 0.26f), new Vector3(0.80f, 0.68f, 0.52f)), // Jupiter/Saturn cream & ochre bands
                2 => (new Vector3(0.38f, 0.20f, 0.14f), new Vector3(0.66f, 0.36f, 0.22f), new Vector3(0.84f, 0.54f, 0.38f)), // Mars / rocky iron oxide
                3 => (new Vector3(0.26f, 0.36f, 0.48f), new Vector3(0.82f, 0.86f, 0.90f), new Vector3(0.62f, 0.80f, 0.96f)), // Europa glacial ice
                4 => (new Vector3(0.92f, 0.28f, 0.06f), new Vector3(0.16f, 0.15f, 0.17f), new Vector3(0.72f, 0.36f, 0.22f)), // Dark basalt volcanic + magma rifts
                _ => (new Vector3(0.18f, 0.32f, 0.34f), new Vector3(0.48f, 0.44f, 0.30f), new Vector3(0.56f, 0.72f, 0.68f))  // Titan-like hazy world
            };

            // Main-sequence spectral star colors
            (sunCore, sunCorona) = ((seed1 >> 3) & 3) switch
            {
                0 => (new Vector3(1.00f, 0.98f, 0.92f), new Vector3(0.96f, 0.72f, 0.38f)), // G-type Sol-like
                1 => (new Vector3(0.92f, 0.96f, 1.00f), new Vector3(0.44f, 0.74f, 1.00f)), // A/B-type blue-white
                2 => (new Vector3(1.00f, 0.92f, 0.84f), new Vector3(0.96f, 0.48f, 0.24f)), // K-type orange dwarf
                _ => (new Vector3(1.00f, 0.99f, 0.95f), new Vector3(0.92f, 0.80f, 0.48f))  // F-type yellow-white
            };
        }
        else
        {
            // Vibrant Homeworld / No Man's Sky nebula palettes
            (skyA, skyB, skyC) = palIdx switch
            {
                0 => (new Vector3(0.05f, 0.34f, 0.46f), new Vector3(0.46f, 0.10f, 0.42f), new Vector3(0.14f, 0.56f, 0.62f)),
                1 => (new Vector3(0.42f, 0.22f, 0.06f), new Vector3(0.08f, 0.24f, 0.52f), new Vector3(0.62f, 0.40f, 0.14f)),
                2 => (new Vector3(0.06f, 0.40f, 0.26f), new Vector3(0.32f, 0.12f, 0.54f), new Vector3(0.18f, 0.60f, 0.44f)),
                3 => (new Vector3(0.46f, 0.09f, 0.18f), new Vector3(0.06f, 0.38f, 0.50f), new Vector3(0.60f, 0.26f, 0.14f)),
                4 => (new Vector3(0.08f, 0.20f, 0.52f), new Vector3(0.44f, 0.30f, 0.08f), new Vector3(0.24f, 0.44f, 0.64f)),
                _ => (new Vector3(0.28f, 0.10f, 0.48f), new Vector3(0.06f, 0.42f, 0.38f), new Vector3(0.52f, 0.24f, 0.56f))
            };

            (ocean, land, atmo) = biome switch
            {
                0 => (new Vector3(0.05f, 0.34f, 0.68f), new Vector3(0.14f, 0.62f, 0.32f), new Vector3(0.30f, 0.78f, 1.00f)),
                1 => (new Vector3(0.86f, 0.44f, 0.18f), new Vector3(0.38f, 0.22f, 0.62f), new Vector3(1.00f, 0.68f, 0.36f)),
                2 => (new Vector3(0.68f, 0.26f, 0.14f), new Vector3(0.94f, 0.64f, 0.28f), new Vector3(1.00f, 0.62f, 0.34f)),
                3 => (new Vector3(0.12f, 0.48f, 0.72f), new Vector3(0.84f, 0.96f, 1.00f), new Vector3(0.45f, 0.90f, 1.00f)),
                4 => (new Vector3(0.96f, 0.34f, 0.08f), new Vector3(0.22f, 0.18f, 0.24f), new Vector3(1.00f, 0.42f, 0.20f)),
                _ => (new Vector3(0.06f, 0.56f, 0.54f), new Vector3(0.62f, 0.18f, 0.76f), new Vector3(0.44f, 0.98f, 0.84f))
            };

            (sunCore, sunCorona) = ((seed1 >> 3) & 3) switch
            {
                0 => (new Vector3(1.00f, 0.96f, 0.78f), new Vector3(1.00f, 0.58f, 0.14f)),
                1 => (new Vector3(0.88f, 0.96f, 1.00f), new Vector3(0.28f, 0.76f, 1.00f)),
                2 => (new Vector3(1.00f, 0.86f, 0.74f), new Vector3(1.00f, 0.34f, 0.18f)),
                _ => (new Vector3(0.94f, 1.00f, 0.84f), new Vector3(0.95f, 0.76f, 0.22f))
            };
        }

        bool hasRings = (seed0 & 3) == 0 || biome == 1;
        Vector3 ringTilt = Vector3.Normalize(new Vector3(
            0.22f + ((seed0 >> 5) & 7) * 0.04f,
            0.84f,
            0.35f - ((seed1 >> 4) & 7) * 0.05f
        ));

        float techPop = Math.Clamp((techLevel / 14f) * 0.6f + (population / 70f) * 0.4f, 0.1f, 1.0f);
        float seedFloat = ((seed0 ^ seed1) & 0xFF) * 0.37f + 1.13f;

        return new SystemVisualProfile(
            skyA, skyB, skyC,
            biome, ocean, land, atmo,
            hasRings, ringTilt, techPop,
            sunCore, sunCorona, seedFloat
        );
    }

    public void DrawSkybox(
        Rectangle viewport,
        Vector3 camRight,
        Vector3 camUp,
        Vector3 camFwd,
        in SystemVisualProfile profile,
        float time,
        GraphicsStyle style = GraphicsStyle.Realistic)
    {
        if (!IsReady) return;

        float aspect = viewport.Width / MathF.Max(1f, viewport.Height);
        SetVec3(_skyShader, _skyCamRight, camRight);
        SetVec3(_skyShader, _skyCamUp, camUp);
        SetVec3(_skyShader, _skyCamFwd, camFwd);
        SetFloat(_skyShader, _skyAspect, aspect);
        SetFloat(_skyShader, _skySeed, profile.SeedFloat);
        SetFloat(_skyShader, _skyTime, time);
        SetFloat(_skyShader, _skyRealistic, style == GraphicsStyle.Realistic ? 1f : 0f);
        SetVec3(_skyShader, _skyColA, profile.SkyColorA);
        SetVec3(_skyShader, _skyColB, profile.SkyColorB);
        SetVec3(_skyShader, _skyColC, profile.SkyColorC);

        Raylib.BeginShaderMode(_skyShader);
        Raylib.DrawTexturePro(
            _whitePixel,
            new Rectangle(0, 0, 1, 1),
            viewport,
            Vector2.Zero,
            0f,
            Color.White);
        Raylib.EndShaderMode();
    }

    public void DrawPlanet(
        float sx,
        float sy,
        float sr,
        Vector3 sunDirView,
        Vector3 ringTiltView,
        in SystemVisualProfile profile,
        float time,
        GraphicsStyle style = GraphicsStyle.Realistic)
    {
        if (!IsReady) return;

        const float quadScale = 2.35f;
        float qr = sr * quadScale;
        Rectangle dest = new(sx - qr, sy - qr, qr * 2f, qr * 2f);

        SetVec3(_planetShader, _plSunDir, sunDirView);
        SetFloat(_planetShader, _plTime, time);
        SetFloat(_planetShader, _plSeed, profile.SeedFloat);
        SetFloat(_planetShader, _plBiome, profile.Biome);
        SetFloat(_planetShader, _plTechPop, profile.TechPopFactor);
        SetFloat(_planetShader, _plHasRings, profile.HasRings ? 1f : 0f);
        SetVec3(_planetShader, _plRingTilt, ringTiltView);
        SetFloat(_planetShader, _plSphereScale, quadScale);
        SetFloat(_planetShader, _plRealistic, style == GraphicsStyle.Realistic ? 1f : 0f);
        SetVec3(_planetShader, _plOcean, profile.PlanetOcean);
        SetVec3(_planetShader, _plLand, profile.PlanetLand);
        SetVec3(_planetShader, _plAtmo, profile.PlanetAtmo);

        Raylib.BeginShaderMode(_planetShader);
        Raylib.DrawTexturePro(
            _whitePixel,
            new Rectangle(0, 0, 1, 1),
            dest,
            Vector2.Zero,
            0f,
            Color.White);
        Raylib.EndShaderMode();
    }

    public void DrawSun(
        float sx,
        float sy,
        float sr,
        in SystemVisualProfile profile,
        float time,
        GraphicsStyle style = GraphicsStyle.Realistic)
    {
        if (!IsReady) return;

        const float quadScale = 2.45f;
        float qr = sr * quadScale;
        Rectangle dest = new(sx - qr, sy - qr, qr * 2f, qr * 2f);

        SetFloat(_sunShader, _sunTime, time);
        SetFloat(_sunShader, _sunSphereScale, quadScale);
        SetFloat(_sunShader, _sunRealistic, style == GraphicsStyle.Realistic ? 1f : 0f);
        SetVec3(_sunShader, _sunCore, profile.SunCore);
        SetVec3(_sunShader, _sunCorona, profile.SunCorona);

        Raylib.BeginShaderMode(_sunShader);
        Raylib.DrawTexturePro(
            _whitePixel,
            new Rectangle(0, 0, 1, 1),
            dest,
            Vector2.Zero,
            0f,
            Color.White);
        Raylib.EndShaderMode();
    }

    public void BeginShipMaterial(
        Vector3 sunDirView,
        Vector3 viewDir,
        Vector3 baseCol,
        Vector3 accentCol,
        Vector3 emissiveCol,
        int materialType,
        float damage,
        float hitFlash,
        float time,
        GraphicsStyle style)
    {
        if (!IsReady) return;
        Rlgl.DrawRenderBatchActive();
        Raylib.BeginShaderMode(_shipShader);
        SetVec3(_shipShader, _shSunDir, sunDirView);
        SetVec3(_shipShader, _shViewDir, viewDir);
        SetVec3(_shipShader, _shBaseCol, baseCol);
        SetVec3(_shipShader, _shAccentCol, accentCol);
        SetVec3(_shipShader, _shEmissiveCol, emissiveCol);
        SetFloat(_shipShader, _shMaterialType, materialType);
        SetFloat(_shipShader, _shDamage, Math.Clamp(damage, 0f, 1f));
        SetFloat(_shipShader, _shHitFlash, Math.Clamp(hitFlash, 0f, 1f));
        SetFloat(_shipShader, _shRealistic, style == GraphicsStyle.Realistic ? 1f : 0f);
        SetFloat(_shipShader, _shTime, time);
    }

    public void DrawShipFaceTriangles(
        Vector3 normalView,
        float faceSeed,
        ReadOnlySpan<Vector2> screenPts,
        ReadOnlySpan<Vector2> uvs,
        ReadOnlySpan<float> depth = default)
    {
        if (!IsReady || screenPts.Length < 3 || uvs.Length < screenPts.Length) return;
        bool persp = depth.Length >= screenPts.Length;
        // Depth rides in vertex z; the ship vertex shader turns it into clip-space w for perspective-correct UVs

        SetVec3(_shipShader, _shNormalView, normalView);
        SetFloat(_shipShader, _shFaceSeed, faceSeed);
        Rlgl.SetTexture(_whitePixel.Id);
        Rlgl.Begin(DrawMode.Triangles);

        Vector2 v0 = screenPts[0];
        Vector2 uv0 = uvs[0];
        for (int i = 1; i < screenPts.Length - 1; i++)
        {
            Vector2 v1 = screenPts[i];
            Vector2 v2 = screenPts[i + 1];
            Vector2 uv1 = uvs[i];
            Vector2 uv2 = uvs[i + 1];
            float cross = (v1.X - v0.X) * (v2.Y - v0.Y) - (v1.Y - v0.Y) * (v2.X - v0.X);

            Rlgl.Color4ub(255, 255, 255, 255);
            if (cross > 0f)
            {
                Rlgl.TexCoord2f(uv0.X, uv0.Y); Rlgl.Vertex3f(v0.X, v0.Y, (persp ? depth[0] : 1f));
                Rlgl.TexCoord2f(uv2.X, uv2.Y); Rlgl.Vertex3f(v2.X, v2.Y, (persp ? depth[i + 1] : 1f));
                Rlgl.TexCoord2f(uv1.X, uv1.Y); Rlgl.Vertex3f(v1.X, v1.Y, (persp ? depth[i] : 1f));
            }
            else
            {
                Rlgl.TexCoord2f(uv0.X, uv0.Y); Rlgl.Vertex3f(v0.X, v0.Y, (persp ? depth[0] : 1f));
                Rlgl.TexCoord2f(uv1.X, uv1.Y); Rlgl.Vertex3f(v1.X, v1.Y, (persp ? depth[i] : 1f));
                Rlgl.TexCoord2f(uv2.X, uv2.Y); Rlgl.Vertex3f(v2.X, v2.Y, (persp ? depth[i + 1] : 1f));
            }
        }

        Rlgl.End();
        Rlgl.DrawRenderBatchActive();
        Rlgl.SetTexture(0);
    }

    /// <summary>
    /// Batched mode for high-polygon Remastered hulls: every polygon's view-space normal travels in vertex colour RGB
    /// and its surface type (hull / glass / dark) in alpha, so a whole ship draws in one batch instead of one draw
    /// call per face. Call between BeginShipMaterial and EndShipMaterial.
    /// </summary>
    public void BeginShipMeshBatch(float shipSeed)
    {
        if (!IsReady) return;
        Rlgl.DrawRenderBatchActive();
        SetFloat(_shipShader, _shNormalFromColor, 1f);
        SetFloat(_shipShader, _shFaceSeed, shipSeed);
        Rlgl.SetTexture(_whitePixel.Id);
        Rlgl.Begin(DrawMode.Triangles);
    }

    public void AddShipMeshPolygon(ReadOnlySpan<Vector2> screenPts, ReadOnlySpan<Vector2> uvs, ReadOnlySpan<float> depth, Vector3 normalView, byte surface)
    {
        int count = screenPts.Length;
        if (count < 3) return;
        Rlgl.CheckRenderBatchLimit((count - 2) * 3);
        byte nr = (byte)Math.Clamp((int)MathF.Round((normalView.X * 0.5f + 0.5f) * 255f), 0, 255);
        byte ng = (byte)Math.Clamp((int)MathF.Round((normalView.Y * 0.5f + 0.5f) * 255f), 0, 255);
        byte nb = (byte)Math.Clamp((int)MathF.Round((normalView.Z * 0.5f + 0.5f) * 255f), 0, 255);
        Vector2 v0 = screenPts[0];
        for (int i = 1; i < count - 1; i++)
        {
            Vector2 v1 = screenPts[i], v2 = screenPts[i + 1];
            float cross = (v1.X - v0.X) * (v2.Y - v0.Y) - (v1.Y - v0.Y) * (v2.X - v0.X);
            int ia = 0, ib = cross > 0f ? i + 1 : i, ic = cross > 0f ? i : i + 1;
            Rlgl.Color4ub(nr, ng, nb, surface);
            Rlgl.TexCoord2f(uvs[ia].X, uvs[ia].Y); Rlgl.Vertex3f(screenPts[ia].X, screenPts[ia].Y, depth[ia]);
            Rlgl.TexCoord2f(uvs[ib].X, uvs[ib].Y); Rlgl.Vertex3f(screenPts[ib].X, screenPts[ib].Y, depth[ib]);
            Rlgl.TexCoord2f(uvs[ic].X, uvs[ic].Y); Rlgl.Vertex3f(screenPts[ic].X, screenPts[ic].Y, depth[ic]);
        }
    }

    public void EndShipMeshBatch()
    {
        if (!IsReady) return;
        Rlgl.End();
        Rlgl.DrawRenderBatchActive();
        Rlgl.SetTexture(0);
        SetFloat(_shipShader, _shNormalFromColor, 0f);
    }

    public void EndShipMaterial()
    {
        if (!IsReady) return;
        Rlgl.DrawRenderBatchActive();
        Raylib.EndShaderMode();
    }

    public void DrawHyperspace(Rectangle viewport, float progress, float time, bool isGalactic)
    {
        if (!IsReady) return;

        float aspect = viewport.Width / MathF.Max(1f, viewport.Height);
        SetFloat(_hyperspaceShader, _hyTime, time);
        SetFloat(_hyperspaceShader, _hyProgress, Math.Clamp(progress, 0f, 1f));
        SetFloat(_hyperspaceShader, _hyAspect, aspect);
        SetFloat(_hyperspaceShader, _hyGalactic, isGalactic ? 1f : 0f);

        Raylib.BeginShaderMode(_hyperspaceShader);
        Raylib.DrawTexturePro(
            _whitePixel,
            new Rectangle(0, 0, 1, 1),
            viewport,
            Vector2.Zero,
            0f,
            Color.White);
        Raylib.EndShaderMode();
    }

    /// <summary>
    /// Draws a soft, drifting volumetric glow-mist centred on (sx, sy) with screen radius sr, blended additively so it
    /// brightens whatever is behind it. Colour is linear RGB 0..1; intensity ~0.3 (faint haze) .. 1.2 (thick glow);
    /// swirl twists the wisps around the centre (0 = drifting fog, 1 = vortex). Seed decorrelates neighbouring clouds.
    /// </summary>
    public void DrawMist(float sx, float sy, float sr, Vector3 color, float intensity, float seed, float time, float swirl = 0.5f)
    {
        if (!MistReady || sr < 1f) return;

        Rectangle dest = new(sx - sr, sy - sr, sr * 2f, sr * 2f);
        SetFloat(_mistShader, _miTime, time);
        SetFloat(_mistShader, _miSeed, seed);
        SetVec3(_mistShader, _miColor, color);
        SetFloat(_mistShader, _miIntensity, intensity);
        SetFloat(_mistShader, _miSwirl, swirl);

        Raylib.BeginBlendMode(BlendMode.Additive);
        Raylib.BeginShaderMode(_mistShader);
        Raylib.DrawTexturePro(_whitePixel, new Rectangle(0, 0, 1, 1), dest, Vector2.Zero, 0f, Color.White);
        Raylib.EndShaderMode();
        Raylib.EndBlendMode();
    }

    private static void SetFloat(Shader shader, int loc, float value)
    {
        if (loc >= 0) Raylib.SetShaderValue(shader, loc, value, ShaderUniformDataType.Float);
    }

    private static void SetVec3(Shader shader, int loc, Vector3 value)
    {
        if (loc >= 0) Raylib.SetShaderValue(shader, loc, value, ShaderUniformDataType.Vec3);
    }

    public void Dispose()
    {
        if (_hasShaders)
        {
            Raylib.UnloadShader(_skyShader);
            Raylib.UnloadShader(_planetShader);
            Raylib.UnloadShader(_sunShader);
            Raylib.UnloadShader(_shipShader);
            Raylib.UnloadShader(_hyperspaceShader);
            _hasShaders = false;
        }
        if (_hasMist)
        {
            Raylib.UnloadShader(_mistShader);
            _hasMist = false;
        }
        if (_hasTexture)
        {
            Raylib.UnloadTexture(_whitePixel);
            _hasTexture = false;
        }
    }

    /// <summary>
    /// Glow-mist: domain-warped fbm wisps inside a soft radial falloff, slowly drifting and twisting, with a faint
    /// breathing pulse and a brighter core. Output alpha is the density; blended additively by DrawMist.
    /// </summary>
    private const string MistFragmentShader = @"
#version 330

in vec2 fragTexCoord;
out vec4 finalColor;

uniform float uTime;
uniform float uSeed;
uniform vec3 uColor;
uniform float uIntensity;
uniform float uSwirl;

float hash21(vec2 p)
{
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float noise2(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p)
{
    float v = 0.0;
    float a = 0.5;
    mat2 m = mat2(1.6, 1.2, -1.2, 1.6);
    for (int i = 0; i < 4; i++)
    {
        v += a * noise2(p);
        p = m * p + vec2(3.7, 8.1);
        a *= 0.5;
    }
    return v;
}

void main()
{
    vec2 p = fragTexCoord * 2.0 - 1.0;
    float r = length(p);
    if (r >= 1.0) discard;

    float t = uTime * 0.09;
    float ang = uSwirl * (1.0 - r) * 2.2 + t * 0.8 * uSwirl;
    float cs = cos(ang), sn = sin(ang);
    vec2 q = mat2(cs, -sn, sn, cs) * p * 1.7 + vec2(uSeed * 17.0, uSeed * 31.0);

    vec2 warp = vec2(fbm(q + vec2(t, -t * 0.7)), fbm(q + vec2(-t * 0.8, t) + 5.2));
    float n = fbm(q * 1.25 + warp * 1.9 + vec2(t * 0.6, -t * 0.3));
    float wisps = smoothstep(0.32, 0.82, n);

    float edge = 1.0 - smoothstep(0.15, 1.0, r);
    edge *= edge;
    float core = exp(-r * r * 7.0);

    float density = (wisps * 0.9 + 0.12) * edge + core * 0.30 * (0.6 + wisps);
    float pulse = 0.86 + 0.14 * sin(uTime * 1.6 + uSeed * 6.2831);
    float alpha = clamp(density * uIntensity * pulse, 0.0, 1.0);

    vec3 col = mix(uColor * 0.55, uColor, clamp(n * 1.3, 0.0, 1.0));
    col = mix(col, vec3(1.0), clamp(core * 0.35 + wisps * wisps * 0.12, 0.0, 0.5));
    finalColor = vec4(col, alpha);
}
";

    private const string SkyboxFragmentShader = @"
#version 330

in vec2 fragTexCoord;
out vec4 finalColor;

uniform vec3 uCamRight;
uniform vec3 uCamUp;
uniform vec3 uCamFwd;
uniform float uAspect;
uniform float uSeed;
uniform float uTime;
uniform float uRealistic;
uniform vec3 uColorA;
uniform vec3 uColorB;
uniform vec3 uColorC;

float hash31(vec3 p)
{
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p)
{
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = hash31(i + vec3(0.0, 0.0, 0.0));
    float n100 = hash31(i + vec3(1.0, 0.0, 0.0));
    float n010 = hash31(i + vec3(0.0, 1.0, 0.0));
    float n110 = hash31(i + vec3(1.0, 1.0, 0.0));
    float n001 = hash31(i + vec3(0.0, 0.0, 1.0));
    float n101 = hash31(i + vec3(1.0, 0.0, 1.0));
    float n011 = hash31(i + vec3(0.0, 1.0, 1.0));
    float n111 = hash31(i + vec3(1.0, 1.0, 1.0));

    float nx00 = mix(n000, n100, f.x);
    float nx10 = mix(n010, n110, f.x);
    float nx01 = mix(n001, n101, f.x);
    float nx11 = mix(n011, n111, f.x);

    float nxy0 = mix(nx00, nx10, f.y);
    float nxy1 = mix(nx01, nx11, f.y);
    return mix(nxy0, nxy1, f.z);
}

float fbm(vec3 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        v += a * noise3(p);
        p = p * 2.07 + vec3(11.3, 7.1, 17.7);
        a *= 0.5;
    }
    return v;
}

void main()
{
    vec2 uv = fragTexCoord * 2.0 - 1.0;
    uv.y = -uv.y;
    uv.x *= uAspect;

    vec3 dir = normalize(uCamFwd + uv.x * uCamRight * 0.78 + uv.y * uCamUp * 0.78);
    vec3 bandAxis = normalize(vec3(0.32, 0.86, 0.39));

    if (uRealistic > 0.5)
    {
        // Pitch-dark deep space (Elite Dangerous style)
        vec3 col = vec3(0.004, 0.006, 0.012);

        float bandCoord = dot(dir, bandAxis);
        float band = exp(-pow(bandCoord * 4.2, 2.0));

        vec3 sp = dir * 2.6 + vec3(uSeed, uSeed * 0.7, -uSeed * 0.5);
        float warp = fbm(sp * 0.85);
        float n1 = fbm(sp + warp * 1.3);
        float n2 = fbm(sp * 2.2 - warp * 0.9 + vec3(4.2, -3.1, 2.5));
        float dustRift = smoothstep(0.42, 0.72, fbm(sp * 3.4 + vec3(9.0, 2.0, -5.0)));

        // Milky Way stellar glow + subtle astronomical emission wisps
        float milky = smoothstep(0.30, 0.86, n1) * band;
        float core = pow(clamp(n1 * n2 * 2.2, 0.0, 1.0), 1.8) * band;

        col += uColorA * smoothstep(0.38, 0.85, n1) * (0.18 + 0.52 * band);
        col += uColorB * smoothstep(0.45, 0.88, n2) * (0.14 + 0.48 * band);
        col += uColorC * (milky * 0.32 + core * 0.58);

        // Dark silhouetted interstellar dust lanes splitting the Milky Way
        col *= (1.0 - dustRift * 0.74 * band);

        // Layer 1: dense faint astronomical starfield
        vec3 g1 = dir * 195.0;
        float r1 = hash31(floor(g1) + vec3(uSeed * 2.1));
        if (r1 > 0.955)
        {
            float d = length(fract(g1) - 0.5);
            float star = smoothstep(0.22, 0.02, d);
            float lum = 0.25 + 0.45 * fract(r1 * 53.0);
            col += vec3(0.84, 0.90, 1.0) * star * lum;
        }

        // Layer 2: sparse bright spectral stars (O/B blue, G gold, K amber)
        vec3 g2 = dir * 95.0;
        float r2 = hash31(floor(g2) + vec3(uSeed * 4.7));
        if (r2 > 0.985)
        {
            float d = length(fract(g2) - 0.5);
            float star = smoothstep(0.24, 0.01, d);
            float specPick = fract(r2 * 41.0);
            vec3 specCol = specPick < 0.35 ? vec3(0.72, 0.86, 1.0)
                         : (specPick < 0.75 ? vec3(1.0, 0.96, 0.88) : vec3(1.0, 0.76, 0.52));
            col += specCol * star * 0.95;
        }

        col = min(col, vec3(0.55));
        finalColor = vec4(col, 1.0);
        return;
    }

    // Vibrant Homeworld / No Man's Sky style
    vec3 vcol = vec3(0.015, 0.018, 0.045);
    float vband = exp(-pow(dot(dir, bandAxis) * 3.1, 2.0));

    vec3 vsp = dir * 2.4 + vec3(uSeed, uSeed * 0.7, -uSeed * 0.5);
    float vwarp = fbm(vsp * 0.9 + vec3(uTime * 0.004, 0.0, 0.0));
    float vn1 = fbm(vsp + vwarp * 1.45);
    float vn2 = fbm(vsp * 1.85 - vwarp * 1.15 + vec3(4.2, -3.1, 2.5));
    float vdust = smoothstep(0.44, 0.76, fbm(vsp * 2.7 + vec3(9.0, 2.0, -5.0)));

    float cloudA = smoothstep(0.34, 0.84, vn1) * (0.45 + 0.75 * vband);
    float cloudB = smoothstep(0.40, 0.88, vn2) * (0.35 + 0.65 * vband);
    float coreGlow = pow(clamp(vn1 * vn2 * 2.4, 0.0, 1.0), 1.6) * (0.35 + 0.85 * vband);

    vcol += uColorA * cloudA * 0.62;
    vcol += uColorB * cloudB * 0.58;
    vcol += uColorC * coreGlow * 0.75;
    vcol *= (1.0 - vdust * 0.42 * vband);

    vec3 starGrid = dir * 135.0;
    float rnd = hash31(floor(starGrid) + vec3(uSeed * 3.0));
    if (rnd > 0.962)
    {
        float d = length(fract(starGrid) - 0.5);
        float twinkle = 0.82 + 0.18 * sin(uTime * 2.6 + rnd * 90.0);
        float star = smoothstep(0.26, 0.02, d) * twinkle;
        vec3 tint = mix(vec3(0.75, 0.88, 1.0), uColorC + 0.55, fract(rnd * 37.0));
        vcol += tint * star * 0.85;
    }

    vcol = min(vcol, vec3(0.62));
    finalColor = vec4(vcol, 1.0);
}
";

    private const string PlanetFragmentShader = @"
#version 330

in vec2 fragTexCoord;
out vec4 finalColor;

uniform vec3 uSunDir;
uniform float uTime;
uniform float uSeed;
uniform float uBiome;
uniform float uTechPop;
uniform float uHasRings;
uniform vec3 uRingTilt;
uniform float uSphereScale;
uniform float uRealistic;
uniform vec3 uColorOcean;
uniform vec3 uColorLand;
uniform vec3 uColorAtmo;

float hash31(vec3 p)
{
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p)
{
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = hash31(i + vec3(0.0, 0.0, 0.0));
    float n100 = hash31(i + vec3(1.0, 0.0, 0.0));
    float n010 = hash31(i + vec3(0.0, 1.0, 0.0));
    float n110 = hash31(i + vec3(1.0, 1.0, 0.0));
    float n001 = hash31(i + vec3(0.0, 0.0, 1.0));
    float n101 = hash31(i + vec3(1.0, 0.0, 1.0));
    float n011 = hash31(i + vec3(0.0, 1.0, 1.0));
    float n111 = hash31(i + vec3(1.0, 1.0, 1.0));

    return mix(
        mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
        mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y),
        f.z
    );
}

float fbm(vec3 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 5; i++)
    {
        v += a * noise3(p);
        p = p * 2.05 + vec3(5.2, 1.3, 9.7);
        a *= 0.5;
    }
    return v;
}

vec4 evalRing(vec3 rayOrigin, vec3 rayDir, out float ringZ)
{
    ringZ = -9999.0;
    if (uHasRings < 0.5) return vec4(0.0);

    vec3 ringN = normalize(uRingTilt);
    float denom = dot(rayDir, ringN);
    if (abs(denom) < 0.02) return vec4(0.0);

    float t = -dot(rayOrigin, ringN) / denom;
    vec3 hit = rayOrigin + rayDir * t;
    float rr = length(hit);
    if (rr < 1.26 || rr > 2.12) return vec4(0.0);

    ringZ = hit.z;
    float u = (rr - 1.26) / (2.12 - 1.26);

    float bands = sin(u * 42.0 + uSeed) * 0.5 + 0.5;
    float fine = noise3(vec3(u * 26.0, uSeed, 1.0));
    float cassini = smoothstep(0.02, 0.09, abs(u - 0.58));
    float edgeFade = smoothstep(0.0, 0.08, u) * smoothstep(1.0, 0.88, u);

    float alpha = (0.35 + 0.50 * bands * fine) * cassini * edgeFade;

    vec3 sunD = normalize(uSunDir);
    float proj = dot(hit, sunD);
    float shadow = 1.0;
    if (proj < 0.0)
    {
        float perp = length(hit - sunD * proj);
        float minUmbra = uRealistic > 0.5 ? 0.04 : 0.14;
        shadow = mix(minUmbra, 1.0, smoothstep(0.94, 1.05, perp));
    }

    vec3 ringTintA = uRealistic > 0.5 ? vec3(0.76, 0.72, 0.66) : uColorAtmo * 0.9;
    vec3 ringTintB = uRealistic > 0.5 ? vec3(0.48, 0.44, 0.40) : uColorLand * 1.15;
    float litFactor = uRealistic > 0.5 ? (0.08 + 0.95 * shadow) : (0.45 + 0.65 * shadow);
    vec3 ringCol = mix(ringTintA, ringTintB, bands) * litFactor;
    return vec4(ringCol, clamp(alpha, 0.0, 0.88));
}

void main()
{
    vec2 p = (fragTexCoord * 2.0 - 1.0) * uSphereScale;
    p.y = -p.y;

    float r2 = dot(p, p);
    float r = sqrt(r2);

    vec3 rayOrigin = vec3(p, 4.0);
    vec3 rayDir = vec3(0.0, 0.0, -1.0);
    vec3 sunD = normalize(uSunDir);

    float ringZ;
    vec4 ring = evalRing(rayOrigin, rayDir, ringZ);

    // Outer Rayleigh atmospheric halo
    vec4 outCol = vec4(0.0);
    if (r > 0.98 && r < 1.30)
    {
        float falloff = uRealistic > 0.5 ? 13.5 : 9.5;
        float halo = exp(-(r - 0.99) * falloff);
        float sunSide = uRealistic > 0.5
            ? clamp(dot(normalize(vec3(p, 0.25)), sunD) * 0.65 + 0.45, 0.05, 1.0)
            : clamp(dot(normalize(vec3(p, 0.2)), sunD) * 0.5 + 0.65, 0.25, 1.0);
        outCol = vec4(uColorAtmo * 1.1, halo * (uRealistic > 0.5 ? 0.58 : 0.65) * sunSide);
    }

    if (r2 <= 1.0)
    {
        float z = sqrt(max(0.0, 1.0 - r2));
        vec3 n = normalize(vec3(p, z));

        float ang = uTime * 0.035;
        float ca = cos(ang), sa = sin(ang);
        vec3 sp = vec3(n.x * ca - n.z * sa, n.y, n.x * sa + n.z * ca);

        float ndotl = dot(n, sunD);
        float diff = uRealistic > 0.5
            ? smoothstep(-0.06, 0.72, ndotl)
            : smoothstep(-0.14, 0.92, ndotl);
        float fresnel = pow(1.0 - max(0.0, n.z), 3.4);

        vec3 surf = vec3(0.0);
        float spec = 0.0;
        float nightMask = smoothstep(0.05, -0.22, ndotl);

        if (uBiome < 0.5)
        {
            float elev = fbm(sp * 2.6 + vec3(uSeed));
            float detail = fbm(sp * 7.2 - vec3(uSeed * 0.4));
            bool isLand = elev > 0.49;
            vec3 highLand = uRealistic > 0.5 ? vec3(0.46, 0.42, 0.34) : uColorLand * vec3(1.35, 1.15, 0.72);
            vec3 landCol = mix(uColorLand, highLand, smoothstep(0.50, 0.78, elev + detail * 0.18));
            vec3 oceanCol = mix(uColorOcean * 0.65, uColorOcean * 1.25, smoothstep(0.20, 0.49, elev));
            surf = isLand ? landCol : oceanCol;
            if (!isLand)
            {
                vec3 halfV = normalize(sunD + vec3(0.0, 0.0, 1.0));
                spec = pow(max(0.0, dot(n, halfV)), 38.0) * (uRealistic > 0.5 ? 0.70 : 0.55);
            }
            float ice = smoothstep(0.76, 0.90, abs(sp.y) + (elev - 0.5) * 0.25);
            surf = mix(surf, vec3(0.90, 0.95, 0.99), ice);

            // Cloud layer with subtle sun-cast cloud shadows in realistic mode
            vec3 cloudPos = sp * 3.4 + vec3(uTime * 0.018, 0.0, uSeed);
            float clouds = smoothstep(0.50, 0.78, fbm(cloudPos));
            if (uRealistic > 0.5)
            {
                float cloudShadow = smoothstep(0.52, 0.80, fbm(cloudPos + sunD * 0.08));
                surf *= (1.0 - cloudShadow * 0.28);
            }
            surf = mix(surf, vec3(0.95, 0.97, 0.99), clouds * 0.68);

            // Night-side city lights (stored separately so dark ambient doesn't dim them)
            float cityNoise = smoothstep(0.63, 0.80, noise3(sp * 24.0 + vec3(uSeed)));
            vec3 cityGlow = (isLand && ice < 0.3)
                ? vec3(1.0, 0.78, 0.38) * cityNoise * nightMask * uTechPop * (uRealistic > 0.5 ? 1.15 : 0.95)
                : vec3(0.0);

            float ambient = uRealistic > 0.5 ? 0.018 : 0.08;
            vec3 lit = surf * (ambient + 0.98 * diff) + vec3(spec) * diff + cityGlow;
            float terminator = exp(-pow(ndotl * 5.5, 2.0));
            vec3 twilight = uRealistic > 0.5 ? vec3(0.95, 0.45, 0.18) * terminator * 0.22 : vec3(0.0);
            lit += uColorAtmo * fresnel * (0.12 + 0.90 * diff) + twilight;

            float edgeAA = smoothstep(1.0, 0.975, r);
            vec4 sphereCol = vec4(lit, edgeAA);
            outCol = sphereCol;
        }
        else
        {
            if (uBiome < 1.5)
            {
                float turb = fbm(sp * 3.8 + vec3(uSeed));
                float bands = sin(sp.y * 14.0 + turb * 5.5 + uSeed) * 0.5 + 0.5;
                float storm = smoothstep(0.62, 0.82, fbm(sp * 6.0 + vec3(uTime * 0.02)));
                surf = mix(uColorOcean, uColorLand, bands);
                surf = mix(surf, uColorAtmo, storm * 0.40);
            }
            else if (uBiome < 2.5)
            {
                float elev = fbm(sp * 3.2 + vec3(uSeed));
                float strata = sin(elev * 18.0) * 0.5 + 0.5;
                surf = mix(uColorOcean, uColorLand, smoothstep(0.32, 0.74, elev));
                surf = mix(surf, surf * 1.22, strata * 0.20);
            }
            else if (uBiome < 3.5)
            {
                float cracks = abs(fbm(sp * 5.0 + vec3(uSeed)) - 0.5) * 2.0;
                surf = mix(uColorOcean * 1.15, uColorLand, smoothstep(0.06, 0.32, cracks));
                vec3 halfV = normalize(sunD + vec3(0.0, 0.0, 1.0));
                spec = pow(max(0.0, dot(n, halfV)), 24.0) * 0.45;
            }
            else if (uBiome < 4.5)
            {
                float crust = fbm(sp * 3.8 + vec3(uSeed));
                float crack = 1.0 - smoothstep(0.0, 0.072, abs(crust - 0.5));
                surf = mix(uColorLand, uColorLand * 0.55, crust);
                float lavaGlow = crack * (0.55 + 0.90 * smoothstep(0.15, -0.35, ndotl));
                float ambientV = uRealistic > 0.5 ? 0.02 : 0.08;
                vec3 litV = surf * (ambientV + 0.96 * diff) + uColorOcean * lavaGlow * 1.45;
                litV += uColorAtmo * fresnel * (0.14 + 0.80 * diff);
                outCol = vec4(litV, smoothstep(1.0, 0.975, r));
                surf = vec3(-1.0); // handled
            }
            else
            {
                float elev = fbm(sp * 2.9 + vec3(uSeed));
                bool isLand = elev > 0.47;
                surf = isLand ? mix(uColorLand, uColorAtmo, smoothstep(0.55, 0.82, elev)) : uColorOcean;
                float clouds = smoothstep(0.54, 0.80, fbm(sp * 3.8 + vec3(uTime * 0.022)));
                surf = mix(surf, uColorAtmo * 0.92, clouds * 0.45);
            }

            if (surf.x >= 0.0)
            {
                float ambient = uRealistic > 0.5 ? 0.018 : 0.08;
                vec3 lit = surf * (ambient + 0.98 * diff) + vec3(spec) * diff;
                float terminator = exp(-pow(ndotl * 5.0, 2.0)) * 0.24;
                lit += uColorAtmo * (fresnel * (0.14 + 0.85 * diff) + terminator * 0.42);
                outCol = vec4(lit, smoothstep(1.0, 0.975, r));
            }
        }

        // Composite rings behind or in front of planet sphere
        if (ring.a > 0.01 && ringZ > z)
        {
            vec3 combined = mix(outCol.rgb, ring.rgb, ring.a);
            outCol = vec4(combined, max(outCol.a, ring.a));
        }
        else if (ring.a > 0.01)
        {
            vec3 combined = mix(ring.rgb * ring.a, outCol.rgb, outCol.a);
            outCol = vec4(combined, max(outCol.a, ring.a));
        }
    }
    else if (ring.a > 0.01)
    {
        vec3 base = mix(outCol.rgb * outCol.a, ring.rgb, ring.a);
        outCol = vec4(base, max(outCol.a, ring.a));
    }

    if (outCol.a < 0.01) discard;
    finalColor = outCol;
}
";

    private const string SunFragmentShader = @"
#version 330

in vec2 fragTexCoord;
out vec4 finalColor;

uniform float uTime;
uniform float uSphereScale;
uniform float uRealistic;
uniform vec3 uColorCore;
uniform vec3 uColorCorona;

float hash21(vec2 p)
{
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float noise2(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm2(vec2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        v += a * noise2(p);
        p = p * 2.1 + vec2(3.7, 8.1);
        a *= 0.5;
    }
    return v;
}

void main()
{
    vec2 p = (fragTexCoord * 2.0 - 1.0) * uSphereScale;
    p.y = -p.y;
    float r = length(p);

    if (r > uSphereScale) discard;

    if (r <= 1.0)
    {
        float z = sqrt(max(0.0, 1.0 - r * r));
        float freq = uRealistic > 0.5 ? 5.2 : 3.4;
        vec2 surfUV = p * freq + vec2(uTime * 0.12, -uTime * 0.08);
        float gran = fbm2(surfUV + fbm2(surfUV * 1.4));
        float limb = pow(z, uRealistic > 0.5 ? 0.36 : 0.42);
        vec3 col = mix(uColorCorona, uColorCore, clamp(limb * 0.80 + gran * 0.35, 0.0, 1.0));
        col += uColorCore * (gran * (uRealistic > 0.5 ? 0.18 : 0.25));
        float alpha = smoothstep(1.0, 0.96, r);
        finalColor = vec4(col, alpha);
        return;
    }

    float ang = atan(p.y, p.x);
    float ray = fbm2(vec2(ang * 3.5, uTime * 0.25)) * 0.5 + 0.5;
    float dist = max(0.0, r - 0.96);
    float falloff = uRealistic > 0.5 ? (3.2 - ray * 0.7) : (2.6 - ray * 0.95);
    float corona = exp(-dist * falloff);

    float streakY = uRealistic > 0.5 ? 24.0 : 14.0;
    float streakX = uRealistic > 0.5 ? 0.95 : 1.25;
    float streak = exp(-abs(p.y) * streakY) * exp(-abs(p.x) * streakX) * (uRealistic > 0.5 ? 0.48 : 0.55);

    float totalGlow = clamp(corona * (uRealistic > 0.5 ? 0.78 : 0.85) + streak, 0.0, 1.0);
    vec3 glowCol = mix(uColorCorona, uColorCore, clamp(corona * corona + streak * 0.65, 0.0, 1.0));
    finalColor = vec4(glowCol, totalGlow);
}
";

    /// <summary>
    /// Hull faces arrive as pre-projected 2D screen triangles with view depth in z. Scaling the clip position by
    /// that depth (w = z) leaves the screen position unchanged after the divide but makes the GPU interpolate
    /// panel UVs perspective-correctly, so seams stay straight on faces seen at an angle.
    /// </summary>
    private const string ShipVertexShader = @"
#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
out vec2 fragTexCoord;
out vec4 fragColor;
void main()
{
    float w = max(vertexPosition.z, 0.001);
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    gl_Position = (mvp * vec4(vertexPosition.xy, 0.0, 1.0)) * w;
}
";

    private const string ShipFragmentShader = @"
#version 330

in vec2 fragTexCoord;
in vec4 fragColor;
uniform float uNormalFromColor;
out vec4 finalColor;

uniform vec3 uSunDir;
uniform vec3 uViewDir;
uniform vec3 uNormalView;
uniform vec3 uBaseColor;
uniform vec3 uAccentColor;
uniform vec3 uEmissiveColor;
uniform float uMaterialType;
uniform float uFaceSeed;
uniform float uDamage;
uniform float uHitFlash;
uniform float uRealistic;
uniform float uTime;

float hash21(vec2 p)
{
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.23);
    return fract(p.x * p.y);
}

float noise2(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm2(vec2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        v += a * noise2(p);
        p = p * 2.05 + vec2(5.1, 9.3);
        a *= 0.5;
    }
    return v;
}

float hexDist(vec2 p)
{
    p = abs(p);
    float c = dot(p, normalize(vec2(1.0, 1.73205)));
    return max(c, p.x);
}

vec4 hexCoords(vec2 uv)
{
    vec2 r = vec2(1.0, 1.73205);
    vec2 h = r * 0.5;
    vec2 a = mod(uv, r) - h;
    vec2 b = mod(uv - h, r) - h;
    vec2 gv = dot(a, a) < dot(b, b) ? a : b;
    float edge = 0.5 - hexDist(gv);
    return vec4(gv.x, gv.y, edge, 0.0);
}

void main()
{
    // UVs are ship-wide (model-space box projection), so no per-face offset: seams line up across edges
    vec2 uv = fragTexCoord;
    bool batched = uNormalFromColor > 0.5;
    vec3 N = batched ? normalize(fragColor.rgb * 2.0 - 1.0) : normalize(uNormalView);
    float surfaceTag = batched ? fragColor.a : 1.0;
    vec3 L = normalize(uSunDir);
    vec3 V = normalize(uViewDir);

    vec3 albedo = uBaseColor;
    vec3 emissive = vec3(0.0);
    float rough = 0.36;
    float metallic = 0.72;
    float seamFactor = 0.0;

    if (uMaterialType < 0.5)
    {
        // Material 0: Aerospace Spacecraft Hull (armor plates, seams, rivets, livery stripe)
        vec2 pUV = uv * vec2(2.6, 3.4);
        vec2 cell = floor(pUV);
        vec2 pf = fract(pUV);
        float plateRnd = hash21(cell + vec2(floor(uFaceSeed / 13.0) * 7.13));

        float seamX = min(pf.x, 1.0 - pf.x);
        float seamY = min(pf.y, 1.0 - pf.y);
        float seam = 1.0 - smoothstep(0.0, 0.055, min(seamX, seamY));
        seamFactor = seam;

        // Sub-panel grid
        vec2 subF = fract(uv * 6.8);
        float subSeam = 1.0 - smoothstep(0.0, 0.045, min(min(subF.x, 1.0 - subF.x), min(subF.y, 1.0 - subF.y)));
        seamFactor = max(seamFactor, subSeam * 0.45);

        // Micro-rivets near panel corners
        vec2 rv = abs(pf - 0.5);
        float rivet = step(0.41, rv.x) * step(0.41, rv.y) * smoothstep(0.045, 0.01, length(rv - 0.43));

        // Brushed aerospace grain
        float grain = (noise2(vec2(uv.x * 48.0, uv.y * 8.0)) - 0.5) * 0.08;

        albedo = uBaseColor * (0.82 + 0.30 * plateRnd + grain);
        albedo = mix(albedo, uBaseColor * 0.38, seamFactor);
        albedo += vec3(0.12) * rivet;

        // Subtle faction livery accent stripe
        float stripe = smoothstep(0.06, 0.02, abs(fract(uv.y * 0.55) - 0.5));
        albedo = mix(albedo, uAccentColor, stripe * 0.72);

        // Select illuminated cabin / sensor ports
        if (plateRnd > 0.88 && seam < 0.1)
        {
            float port = smoothstep(0.12, 0.04, length(pf - 0.5));
            emissive += uEmissiveColor * port * 0.85;
        }

        rough = mix(0.28, 0.52, plateRnd);
    }
    else if (uMaterialType < 1.5)
    {
        // Material 1: Space Station (Monumental brushed titanium armor plates & clean seams)
        vec2 pUV = uv * 1.15;
        vec2 cell = floor(pUV);
        vec2 pf = fract(pUV);
        float plateRnd = hash21(cell + vec2(floor(uFaceSeed / 13.0) * 7.13));
        float seam = 1.0 - smoothstep(0.0, 0.028, min(min(pf.x, 1.0 - pf.x), min(pf.y, 1.0 - pf.y)));
        seamFactor = seam * 0.55;

        float grain = (noise2(vec2(uv.x * 26.0, uv.y * 6.0)) - 0.5) * 0.04;
        albedo = uBaseColor * (0.88 + 0.14 * plateRnd + grain);
        albedo = mix(albedo, uBaseColor * 0.66, seamFactor);

        // Single refined architectural bulkhead channel with sparse subtle viewport accents
        float band = 1.0 - smoothstep(0.025, 0.055, abs(pf.y - 0.5));
        albedo = mix(albedo, uBaseColor * 0.78, band * 0.45);

        vec2 wUV = uv * vec2(8.0, 1.15);
        vec2 wCell = floor(wUV);
        vec2 wf = fract(wUV);
        float wRnd = hash21(wCell + vec2(uFaceSeed * 3.0));
        float inSlit = band * step(0.28, wf.x) * step(wf.x, 0.72) * step(0.47, pf.y) * step(pf.y, 0.53);
        if (wRnd > 0.88 && seam < 0.15)
        {
            vec3 winCol = wRnd > 0.95 ? uEmissiveColor : vec3(0.95, 0.82, 0.52);
            emissive += winCol * inSlit * 0.42;
        }

        rough = mix(0.32, 0.44, plateRnd);
        metallic = 0.72;
    }
    else if (uMaterialType < 2.5)
    {
        // Material 2: Kryll Alien Bio-Alloy (hexagonal chitin + pulsing energy veins)
        vec4 hx = hexCoords(uv * 4.5);
        float pulse = 0.65 + 0.35 * sin(uTime * 3.2 + uFaceSeed + hx.x * 4.0);
        float vein = 1.0 - smoothstep(0.0, 0.08, hx.z);
        albedo = uBaseColor * (0.85 + 0.25 * noise2(uv * 8.0));
        emissive += uEmissiveColor * vein * pulse * 1.15;
        rough = 0.24;
        metallic = 0.85;
    }
    else if (uMaterialType < 3.5)
    {
        // Material 3: Rocky Asteroid / Boulder
        float rock = fbm2(uv * 3.2);
        float craters = smoothstep(0.62, 0.85, noise2(uv * 7.5));
        float ore = smoothstep(0.76, 0.90, noise2(uv * 13.0));
        albedo = uBaseColor * (0.55 + 0.75 * rock) * (1.0 - craters * 0.35);
        albedo = mix(albedo, uAccentColor, ore * 0.55);
        rough = 0.86;
        metallic = 0.14;
    }
    else
    {
        // Material 4: Hazard Canister / Missile / Escape Pod
        float stripe = step(0.5, fract((uv.x + uv.y) * 2.2));
        albedo = mix(uBaseColor, uAccentColor, stripe * 0.45);
        rough = 0.35;
        metallic = 0.75;
    }

    // Battle damage scorch marks & glowing embers when hull energy is low
    if (uDamage > 0.15)
    {
        float dmgMask = smoothstep(0.75 - uDamage * 0.55, 0.92 - uDamage * 0.45, fbm2(uv * 3.6 + vec2(uFaceSeed)));
        albedo = mix(albedo, vec3(0.06, 0.05, 0.05), dmgMask * 0.85);
        float ember = smoothstep(0.78, 0.96, noise2(uv * 11.0 + vec2(uTime * 0.4))) * dmgMask * uDamage;
        emissive += vec3(1.0, 0.42, 0.10) * ember * 1.4;
    }

    // Remastered surface tags: cockpit glass and dark nozzle throats / gun bores
    if (surfaceTag < 0.4)
    {
        albedo = vec3(0.035, 0.035, 0.04);
        emissive = vec3(0.0);
        rough = 0.7; metallic = 0.2; seamFactor = 0.0;
    }
    else if (surfaceTag < 0.75)
    {
        albedo = vec3(0.03, 0.05, 0.08) + uAccentColor * 0.04;
        emissive = uEmissiveColor * 0.10 + vec3(0.02, 0.05, 0.08);
        rough = 0.05; metallic = 0.95; seamFactor = 0.0;
    }

    // Lighting: Diffuse + Metallic Blinn-Phong Specular + Cosmic Fresnel Rim
    float ndotl = max(0.0, dot(N, L));
    vec3 H = normalize(L + V);
    float shininess = mix(96.0, 12.0, rough);
    float spec = pow(max(0.0, dot(N, H)), shininess) * mix(0.25, 1.15, metallic) * (1.0 - seamFactor * 0.7);
    float fresnel = pow(1.0 - max(0.0, dot(N, V)), 3.2);

    float ambient = uRealistic > 0.5 ? 0.13 : 0.24;
    vec3 specCol = mix(vec3(1.0), albedo, metallic * 0.65);
    vec3 rimCol = uRealistic > 0.5 ? vec3(0.32, 0.52, 0.78) : uAccentColor;

    vec3 lit = albedo * (ambient + 0.95 * ndotl)
             + specCol * spec * (0.25 + 0.85 * ndotl)
             + rimCol * fresnel * (uRealistic > 0.5 ? 0.34 : 0.48)
             + emissive;

    // Electric shield shimmer on laser / collision impact
    if (uHitFlash > 0.01)
    {
        vec4 shHex = hexCoords(uv * 7.0 + vec2(uTime * 4.0));
        float grid = 1.0 - smoothstep(0.0, 0.12, shHex.z);
        lit = mix(lit, vec3(0.55, 0.92, 1.0) * (0.65 + 0.85 * grid), clamp(uHitFlash, 0.0, 1.0));
    }

    finalColor = vec4(clamp(lit, 0.0, 1.0), 1.0);
}
";

    private const string HyperspaceFragmentShader = @"
#version 330

in vec2 fragTexCoord;
out vec4 finalColor;

uniform float uTime;
uniform float uProgress;
uniform float uAspect;
uniform float uGalactic;

float hash21(vec2 p)
{
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 41.23);
    return fract(p.x * p.y);
}

float noise2(vec2 p)
{
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm2(vec2 p)
{
    float v = 0.0;
    float a = 0.5;
    for (int i = 0; i < 4; i++)
    {
        v += a * noise2(p);
        p = p * 2.08 + vec2(3.1, 7.4);
        a *= 0.5;
    }
    return v;
}

vec3 evalWormhole(vec2 uv, float speed, vec3 cDeep, vec3 cMid, vec3 cBright, vec3 cAccent)
{
    float r = length(uv);
    float z = 1.0 / (r + 0.085);
    float ang = atan(uv.y, uv.x);

    // Spiraling vortex twist down the wormhole (smooth cosmic flow)
    float twist = ang + z * 0.36 + sin(uTime * 0.9 + z * 0.25) * 0.14;
    vec2 tunnelUV = vec2(twist * 1.91, z * 0.8 - uTime * speed);

    float warp = fbm2(tunnelUV * 0.72 + vec2(0.0, uTime * 0.45));
    float p1 = fbm2(tunnelUV + warp * 1.15);
    float p2 = fbm2(tunnelUV * 1.65 - warp * 0.95 + vec2(3.7, -uTime * 0.75));

    float wallMask = smoothstep(0.06, 0.44, r);
    vec3 col = mix(cDeep, cMid, smoothstep(0.30, 0.80, p1));
    col = mix(col, cBright, smoothstep(0.48, 0.90, p2) * 0.68);
    col += cAccent * pow(clamp(p1 * p2 * 2.1, 0.0, 1.0), 2.3) * 0.55;

    // Gentle starlight streaks streaming past from the singularity
    float streakAng = ang + sin(uTime * 0.6) * 0.08;
    float radialCell = floor(streakAng * 22.0);
    float radialSeed = hash21(vec2(radialCell, 7.0));
    float radialSharp = pow(1.0 - abs(fract(streakAng * 22.0) - 0.5) * 2.0, 4.0);
    float streakTravel = smoothstep(0.48, 0.95, sin(z * 3.8 - uTime * speed * 1.15 + radialSeed * 25.0) * 0.5 + 0.5);
    float ramp = smoothstep(0.0, 0.28, uProgress);
    col += mix(cBright, vec3(0.95), 0.45) * radialSharp * streakTravel * ramp * 0.52;

    col *= wallMask;
    return col;
}

void main()
{
    vec2 uv = fragTexCoord * 2.0 - 1.0;
    uv.y = -uv.y;
    uv.x *= uAspect;

    // Subtle slow drift instead of dizzying wobble
    float wobble = sin(uTime * 1.3) * 0.009 * smoothstep(0.08, 0.55, uProgress);
    uv += vec2(cos(uTime * 0.95), sin(uTime * 1.15)) * wobble;

    vec3 cDeep   = uGalactic > 0.5 ? vec3(0.015, 0.06, 0.05) : vec3(0.015, 0.02, 0.08);
    vec3 cMid    = uGalactic > 0.5 ? vec3(0.06, 0.34, 0.28) : vec3(0.07, 0.24, 0.56);
    vec3 cBright = uGalactic > 0.5 ? vec3(0.26, 0.72, 0.58) : vec3(0.24, 0.62, 0.86);
    vec3 cAccent = uGalactic > 0.5 ? vec3(0.82, 0.68, 0.32) : vec3(0.55, 0.32, 0.78);

    float speed = mix(2.2, 5.2, smoothstep(0.0, 0.45, uProgress));
    float r = length(uv);

    // Subtle edge chromatic aberration
    vec2 caDir = r > 0.001 ? uv / r : vec2(0.0);
    float caOff = r * 0.008 * smoothstep(0.12, 0.65, uProgress);

    vec3 colR = evalWormhole(uv + caDir * caOff, speed, cDeep, cMid, cBright, cAccent);
    vec3 colG = evalWormhole(uv, speed, cDeep, cMid, cBright, cAccent);
    vec3 colB = evalWormhole(uv - caDir * caOff, speed, cDeep, cMid, cBright, cAccent);
    vec3 col = vec3(colR.r, colG.g, colB.b);

    // Soft energy rings gliding toward the cockpit
    float ringWave = sin(1.0 / (r + 0.12) * 3.4 - uTime * speed * 0.95);
    float ringGlow = smoothstep(0.75, 0.99, ringWave) * smoothstep(0.08, 0.38, r);
    col += mix(cBright, cAccent, 0.35) * ringGlow * 0.22;

    // Luminous central singularity + gentle exit swell
    float exitPulse = 1.0 + 1.4 * smoothstep(0.68, 0.98, uProgress);
    float core = exp(-r * (4.8 / exitPulse));
    col += mix(cBright, vec3(0.95, 0.98, 1.0), 0.60) * core * (0.62 + 0.42 * smoothstep(0.70, 1.0, uProgress));

    float exitFlash = smoothstep(0.86, 0.995, uProgress);
    col = mix(col, vec3(0.72, 0.86, 0.96), exitFlash * 0.45);
    col *= 1.0 - smoothstep(0.75, 1.55, r) * 0.32;

    finalColor = vec4(clamp(col, 0.0, 1.0), 1.0);
}
";
}
