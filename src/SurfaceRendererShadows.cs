using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Real-time sun shadows and material textures for the ground mode.
/// <para>
/// Shadows: every frame outdoors, terrain, props, relics, pickups, mission props and enemies are drawn into a
/// 2048² depth map from the sun, covering a box around the commander (snapped to texels so edges don't crawl).
/// The lit shader filters it (Poisson PCF) and fades back to the baked light map at the edge of the box.
/// </para>
/// <para>
/// Materials: tiling texture sets from <see cref="SurfaceMaterials"/> bound to material slots 3-10
/// (ground, rock, metal, bark), plus the terrain-only shadow in slot 3 and the depth map in slot 2.
/// </para>
/// </summary>
public sealed partial class SurfaceRenderer
{
    private const int ShadowSize = 2048;
    private const float ShadowBox = 150f;      // metres across
    private const float ShadowDist = 260f;     // light camera distance from the box centre
    private const float ShadowFar = 620f;

    private RenderTexture2D _shadowRT;
    private bool _shadowOk;
    private bool _shadowPass;
    private Shader _depth;
    private Material _depthMat;
    private Texture2D _terrainShadowTex, _groundAlb, _groundNrm, _rockAlb, _rockNrm, _metalAlb, _metalNrm, _barkAlb;
    private bool _matGpu;
    /// <summary>False skips the shadow pass (the baked light map is used everywhere, as before).</summary>
    public static bool ShadowsEnabled = true;

    private const string DepthFs = @"#version 330
in vec3 fragPos;
in vec3 fragNormal;
in vec4 fragColor;
in vec2 fragTexCoord;
out vec4 finalColor;
void main() { finalColor = vec4(1.0); }";

    /// <summary>Creates the depth map, the depth-only shader and the material textures; wires all samplers to slots.</summary>
    private unsafe void BuildShadowsAndMaterials(SurfaceExpedition ex, byte[] terrainShadow)
    {
        _depth = Raylib.LoadShaderFromMemory(SurfaceShaders.LitVs, DepthFs);
        _depthMat = Raylib.LoadMaterialDefault();
        _depthMat.Shader = _depth;

        // Depth-only framebuffer
        _shadowRT = new RenderTexture2D { Id = Rlgl.LoadFramebuffer() };
        _shadowRT.Texture.Width = ShadowSize;
        _shadowRT.Texture.Height = ShadowSize;
        Rlgl.EnableFramebuffer(_shadowRT.Id);
        _shadowRT.Depth.Id = Rlgl.LoadTextureDepth(ShadowSize, ShadowSize, false);
        _shadowRT.Depth.Width = ShadowSize;
        _shadowRT.Depth.Height = ShadowSize;
        _shadowRT.Depth.Format = (PixelFormat)19;
        _shadowRT.Depth.Mipmaps = 1;
        Rlgl.FramebufferAttach(_shadowRT.Id, _shadowRT.Depth.Id, FramebufferAttachType.Depth, FramebufferAttachTextureType.Texture2D, 0);
        _shadowOk = Rlgl.FramebufferComplete(_shadowRT.Id);
        Rlgl.DisableFramebuffer();

        // Terrain-only sun visibility (no prop blobs): real shadows replace those near the commander
        fixed (byte* p = terrainShadow)
        {
            var img = new Image { Data = p, Width = TexSize, Height = TexSize, Mipmaps = 1, Format = PixelFormat.UncompressedGrayscale };
            _terrainShadowTex = Raylib.LoadTextureFromImage(img);
        }
        Raylib.SetTextureFilter(_terrainShadowTex, TextureFilter.Bilinear);
        Raylib.SetTextureWrap(_terrainShadowTex, TextureWrap.Clamp);

        var g = SurfaceMaterials.Ground(ex.Biome);
        var r = SurfaceMaterials.Rock(ex.Biome);
        var m = SurfaceMaterials.Metal();
        var b = SurfaceMaterials.Bark();
        _groundAlb = SurfaceMaterials.Upload(g.Albedo);
        _groundNrm = SurfaceMaterials.Upload(g.Normal!);
        _rockAlb = SurfaceMaterials.Upload(r.Albedo);
        _rockNrm = SurfaceMaterials.Upload(r.Normal!);
        _metalAlb = SurfaceMaterials.Upload(m.Albedo);
        _metalNrm = SurfaceMaterials.Upload(m.Normal!);
        _barkAlb = SurfaceMaterials.Upload(b.Albedo);
        _matGpu = true;

        // Sampler slots. Raylib binds material map i to texture unit i (and treats maps 7-9 as cubemaps), so
        // maps 0-6 carry the 2D textures it can bind; the rest sit on units 11-14, bound by hand every frame.
        string[] names = ["texture0", "texture1", "shadowMap", "terrainShadow", "groundAlb", "groundNrm", "rockAlb"];
        for (int i = 0; i < names.Length; i++)
            _lit.Locs[(int)ShaderLocationIndex.MapAlbedo + i] = Raylib.GetShaderLocation(_lit, names[i]);
        foreach (var mat in new[] { _terrainMat, _objMat })
        {
            if (_shadowOk) mat.Maps[2].Texture = _shadowRT.Depth;
            mat.Maps[3].Texture = _terrainShadowTex;
            mat.Maps[4].Texture = _groundAlb;
            mat.Maps[5].Texture = _groundNrm;
            mat.Maps[6].Texture = _rockAlb;
        }
        SetI(_lit, "rockNrm", 11);
        SetI(_lit, "metalAlb", 12);
        SetI(_lit, "metalNrm", 13);
        SetI(_lit, "barkAlb", 14);
        SetF(_lit, "shadowTexel", 1f / ShadowSize);
        SetF(_lit, "matScale", ex.Biome == 2 ? 0.8f : 1f);
    }

    private unsafe void ReleaseShadowsAndMaterials()
    {
        if (!_matGpu) return;
        Raylib.UnloadShader(_depth);
        Raylib.MemFree(_depthMat.Maps);
        if (_shadowRT.Id != 0)
        {
            Rlgl.UnloadFramebuffer(_shadowRT.Id);   // also deletes the attached depth texture
        }
        _shadowRT = default;
        foreach (var t in new[] { _terrainShadowTex, _groundAlb, _groundNrm, _rockAlb, _rockNrm, _metalAlb, _metalNrm, _barkAlb })
            Raylib.UnloadTexture(t);
        _matGpu = false;
        _shadowOk = false;
    }

    /// <summary>Renders the sun's depth map around the commander and hands the light matrix to the lit shader.</summary>
    private void RenderShadowPass(SurfaceExpedition ex, float time, Vector3 eye, Vector3 f)
    {
        bool on = _shadowOk && ShadowsEnabled && ex.Zone == SurfaceZone.Surface;
        SetF(_lit, "shadowOn", on ? 1f : 0f);
        if (!on) return;

        // Box centred a little ahead of the commander, snapped to whole texels in light space
        Vector3 sun = ex.SunDir;
        Vector3 lr = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, sun));
        if (float.IsNaN(lr.X)) lr = Vector3.UnitX;
        Vector3 lu = Vector3.Cross(sun, lr);
        Vector3 c = eye + new Vector3(f.X, 0f, f.Z) * (ShadowBox * 0.25f);
        float texel = ShadowBox / ShadowSize;
        float cx = MathF.Round(Vector3.Dot(c, lr) / texel) * texel, cy = MathF.Round(Vector3.Dot(c, lu) / texel) * texel, cz = Vector3.Dot(c, sun);
        c = lr * cx + lu * cy + sun * cz;
        var lightCam = new Camera3D(c + sun * ShadowDist, c, lu, ShadowBox, CameraProjection.Orthographic);

        Raylib.BeginTextureMode(_shadowRT);
        Raylib.ClearBackground(Color.White);
        Rlgl.SetClipPlanes(1f, ShadowFar);
        Raylib.BeginMode3D(lightCam);
        Matrix4x4 view = Rlgl.GetMatrixModelview();
        Matrix4x4 proj = Rlgl.GetMatrixProjection();
        SetF(_depth, "time", time);
        _shadowPass = true;
        try
        {
            DrawLit(_terrainMesh, _terrainMat, 1, Matrix4x4.Identity, 0f);
            DrawLit(_propsMesh, _objMat, 0, Matrix4x4.Identity, 0.6f);
            foreach (var r in ex.Relics)
            {
                if (r.Taken || r.Zone != ex.Zone) continue;
                Vector3 rc = r.Pos + new Vector3(0f, 1.55f + MathF.Sin(time * 2f) * 0.18f, 0f);
                DrawLit(_relicCoreMesh, _objMat, 0, Xf(rc, time * 1.2f, r.Kind == 0 ? 1f : 1.35f), 0f);
            }
            DrawPickups(ex, time);
            DrawObjectiveProps(ex, time);
            foreach (var e in ex.Enemies)
            {
                if (e.Zone != ex.Zone || e.Cloak > 0.5f) continue;
                if (e.Alive || (e.IsHumanoid && e.DeadTime < 3.8f) || HasModelCorpse(e)) DrawEnemy(e, time);
            }
        }
        finally { _shadowPass = false; }
        Raylib.EndMode3D();
        Rlgl.SetClipPlanes(0.01f, 1000f);
        Raylib.EndTextureMode();

        SetM(_lit, "lightVP", Raymath.MatrixMultiply(view, proj));
        SetV3(_lit, "shadowCenter", c);
        SetF(_lit, "shadowHalf", ShadowBox * 0.5f);
    }

    /// <summary>Binds the material textures that don't fit raylib's material slots to texture units 11-14.</summary>
    private void BindExtraTextures()
    {
        if (!_matGpu) return;
        uint[] ids = [_rockNrm.Id, _metalAlb.Id, _metalNrm.Id, _barkAlb.Id];
        for (int i = 0; i < ids.Length; i++)
        {
            Rlgl.ActiveTextureSlot(11 + i);
            Rlgl.EnableTexture(ids[i]);
        }
        Rlgl.ActiveTextureSlot(0);
    }

    private void SetM(Shader s, string n, Matrix4x4 m) => Raylib.SetShaderValueMatrix(s, Loc(s, n), m);
}
