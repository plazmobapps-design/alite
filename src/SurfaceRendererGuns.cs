using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// First-person weapon models (Quaternius, CC0): the laser is the Sci-Fi Essentials rifle, the scatter gun a
/// pump shotgun from the Ultimate Gun Pack with glowing shell lights, the plasma launcher a cut-down rifle frame with
/// a glass plasma cell and a ringed emitter, and the rail gun the sniper. Each is fitted to the hand position of the
/// old procedural gun from its own bounds; its glow shows heat, charge or readiness.
/// </summary>
public sealed partial class SurfaceRenderer
{
    private readonly SkinnedModel?[] _guns = new SkinnedModel?[4];
    private readonly Matrix4x4[] _gunFit = new Matrix4x4[4];
    private Mesh _plasmaKitMesh, _plasmaCoreMesh, _scatterKitMesh, _scatterLightMesh;
    private Texture2D _gunMetalOrm;
    private const int ScatterSlot = 1, PlasmaSlot = 2;

    /// <summary>When false the procedural guns are drawn (comparison / missing files).</summary>
    public static bool UseModelGuns = true;

    // Per weapon (Laser, Scatter, Plasma, Rail): file, texture batch (0 = untextured .glb, barrel along +X),
    // length in gun space, rear end, drop, outward yaw
    private static readonly (string File, int Batch, float Len, float Back, float Drop, float Yaw)[] GunSpec =
    [
        ("Gun_Rifle", 1, 0.95f, 0.10f, 0.00f, 0.00f),
        ("Gun_Shotgun", 0, 1.10f, -0.02f, 0.01f, 0.00f),
        ("Gun_Rifle", 1, 0.80f, 0.14f, 0.00f, 0.00f),     // plasma: a cut-down, bulked-up rifle frame plus the cell and emitter below
        ("Gun_Sniper", 2, 1.18f, 0.02f, 0.00f, 0.00f),
    ];

    private void BuildGunModels()
    {
        _gunMetalOrm = SolidTex(new Color(255, 95, 190, 255));   // gunmetal: fairly glossy, mostly metallic
        string dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Models", "Guns");
        for (int i = 0; i < 4; i++)
        {
            var spec = GunSpec[i];
            int same = Array.FindIndex(GunSpec, 0, i, o => o.File == spec.File);
            if (same >= 0) _guns[i] = _guns[same];
            else try
            {
                _guns[i] = spec.Batch == 0
                    ? SkinnedModel.Load(Path.Combine(dir, spec.File + ".glb"), null)
                    : SkinnedModel.Load(Path.Combine(dir, spec.File + ".gltf"), Path.Combine(dir, $"T_Guns_Batch{spec.Batch}_Emissive.png"));
            }
            catch (Exception ex) { Console.WriteLine($"Gun model unavailable: {ex.Message}"); }
            if (_guns[i] is not { } g) continue;
            if (g.Nrm.Id <= 1) g.Nrm = _flatNrm;
            if (g.Orm.Id <= 1) g.Orm = spec.Batch == 0 ? _gunMetalOrm : _plainOrm;
            // Model: barrel along -X (or +X for the untextured pack), up +Y. Gun space: forward +Z, up +Y, +X to the left; grip under the eye's right
            var bb = Raylib.GetModelBoundingBox(g.Model);
            float len = bb.Max.X - bb.Min.X;
            float k = spec.Len / MathF.Max(len, 1e-3f);
            bool plusX = spec.Batch == 0;
            Vector3 rearMid = new(plusX ? bb.Min.X : bb.Max.X, (bb.Min.Y + bb.Max.Y) * 0.5f, 0f);
            _gunFit[i] = Matrix4x4.CreateTranslation(-rearMid) * Matrix4x4.CreateRotationY(plusX ? -MathF.PI / 2f : MathF.PI / 2f) * Matrix4x4.CreateScale(k)
                       * (i == PlasmaSlot ? Matrix4x4.CreateScale(1.55f, 1.15f, 1f) : Matrix4x4.Identity)
                       * Matrix4x4.CreateRotationY(spec.Yaw) * Matrix4x4.CreateTranslation(-0.17f - spec.Drop * 0.9f, -0.16f - spec.Drop, spec.Back);
        }
        BuildPlasmaKit();
        BuildScatterKit();
    }

    /// <summary>Scatter gun extras in gun space: a receiver side plate with three shell lights and a muzzle band.</summary>
    private void BuildScatterKit()
    {
        const float gx = -0.17f, gy = -0.16f;
        var mb = new MeshBuilder { Material = 3 };
        Color plate = MeshBuilder.Col(0.2f, 0.21f, 0.22f);
        mb.Box(new Vector3(gx + 0.022f, gy + 0.012f, 0.36f), new Vector3(0.006f, 0.045f, 0.16f), 0f, plate);
        _scatterKitMesh = Keep(mb.Upload());
        var gb = new MeshBuilder();
        Color glow = MeshBuilder.Col(1f, 1f, 1f, 1f);
        for (int k = 0; k < 3; k++)
            gb.Box(new Vector3(gx + 0.026f, gy + 0.014f, 0.32f + k * 0.04f), new Vector3(0.004f, 0.014f, 0.02f), 0f, glow);
        _scatterLightMesh = Keep(gb.Upload());
    }

    /// <summary>The plasma launcher's own parts, in gun space: a side-mounted glass plasma cell and a ringed emitter.</summary>
    private void BuildPlasmaKit()
    {
        const float gx = -0.17f, gy = -0.16f;
        var mb = new MeshBuilder { Material = 3 };
        Color metal = MeshBuilder.Col(0.34f, 0.37f, 0.36f), dark = MeshBuilder.Col(0.12f, 0.13f, 0.13f);
        float cx = gx + 0.085f, cy = gy - 0.04f;
        // Cell cradle: end caps, a middle band, two brackets onto the frame
        mb.Cylinder(new Vector3(cx, cy, 0.41f), new Vector3(cx, cy, 0.44f), 0.039f, 0.039f, 12, metal);
        mb.Cylinder(new Vector3(cx, cy, 0.68f), new Vector3(cx, cy, 0.71f), 0.039f, 0.035f, 12, metal);
        mb.Cylinder(new Vector3(cx, cy, 0.55f), new Vector3(cx, cy, 0.565f), 0.037f, 0.037f, 12, dark);
        mb.Box(new Vector3(cx - 0.03f, cy, 0.425f), new Vector3(0.025f, 0.025f, 0.025f), 0f, dark);
        mb.Box(new Vector3(cx - 0.03f, cy, 0.695f), new Vector3(0.025f, 0.025f, 0.025f), 0f, dark);
        // Emitter shroud over the muzzle with cooling fins
        float ey = gy + 0.035f;
        mb.Cylinder(new Vector3(gx, ey, 0.84f), new Vector3(gx, ey, 1.03f), 0.062f, 0.055f, 14, dark);
        for (int k = 0; k < 3; k++)
            mb.Cylinder(new Vector3(gx, ey, 0.865f + k * 0.055f), new Vector3(gx, ey, 0.875f + k * 0.055f), 0.071f, 0.071f, 14, metal);
        _plasmaKitMesh = Keep(mb.Upload());

        // Glowing parts (fully emissive; tinted by the charge when drawn)
        var gb = new MeshBuilder();
        Color glow = MeshBuilder.Col(1f, 1f, 1f, 1f);
        gb.Cylinder(new Vector3(cx, cy, 0.44f), new Vector3(cx, cy, 0.68f), 0.03f, 0.03f, 12, glow);
        for (int k = 0; k < 2; k++)
            gb.Cylinder(new Vector3(gx, ey, 0.89f + k * 0.055f), new Vector3(gx, ey, 0.91f + k * 0.055f), 0.064f, 0.064f, 14, glow);
        gb.Cylinder(new Vector3(gx, ey, 1.03f), new Vector3(gx, ey, 1.034f), 0.042f, 0.042f, 14, glow);
        _plasmaCoreMesh = Keep(gb.Upload());
    }

    private void ReleaseGunModels()
    {
        foreach (var g in _guns.Where(g => g != null).Distinct()) g!.Unload();
        Array.Clear(_guns);
        if (_gunMetalOrm.Id > 0) Raylib.UnloadTexture(_gunMetalOrm);
        _gunMetalOrm = default;
    }

    /// <summary>Draws the weapon model in hand; false when it isn't available (the procedural gun is drawn).</summary>
    private unsafe bool DrawGunModel(SurfaceExpedition ex, Matrix4x4 handRaylib)
    {
        if (!UseModelGuns || !_skinMatOk) return false;
        int w = (int)ex.Weapon;
        if (w < 0 || w > 3 || _guns[w] is not { } g) return false;

        Vector3 glow = ex.Weapon switch
        {
            SurfaceWeapon.Laser => ex.Overheated ? new Vector3(1f, 0.3f, 0.12f) : Vector3.Lerp(new Vector3(0.3f, 0.85f, 1f), new Vector3(1f, 0.45f, 0.12f), ex.Heat),
            SurfaceWeapon.Plasma => new Vector3(0.35f, 1f, 0.5f) * Math.Clamp(ex.Ammo[2] / 6f, 0.15f, 1f) * (0.75f + 0.25f * MathF.Sin(ex.Elapsed * 6f)),
            SurfaceWeapon.Scatter => new Vector3(1f, 0.4f, 0.1f) * (ex.Ammo[1] > 0 ? 0.85f : 0.2f),
            _ => new Vector3(0.45f, 0.9f, 1f) * (ex.Ammo[3] > 0 ? 1f : 0.2f)
        };
        Matrix4x4 xf = Raymath.MatrixMultiply(Rl(_gunFit[w]), handRaylib);
        _skinMat.Maps[0].Texture = g.Alb;
        _skinMat.Maps[0].Color = w == PlasmaSlot ? C(0.72f, 0.9f, 0.8f) : Color.White;
        _skinMat.Maps[4].Texture = g.Nrm;
        _skinMat.Maps[5].Texture = g.Orm;
        _skinMat.Maps[6].Texture = g.Emi.Id > 0 ? g.Emi : g.Alb;
        SetI(_lit, "mode", 5);
        SetF(_lit, "wind", 0f);
        SetF(_lit, "flash", 0f);
        SetF(_lit, "skinGlow", g.Emi.Id > 0 ? 1f : 0f);
        SetV3(_lit, "skinGlowCol", glow);
        bool flat = GunSpec[w].Batch == 0;
        for (int m = 0; m < g.Model.MeshCount; m++)
        {
            if (flat)
            {
                // Untextured pack: per-part material colours (linear) shown as gunmetal greys
                Color lc = g.Model.Materials[g.Model.MeshMaterial[m]].Maps[0].Color;
                float L(byte v) => MathF.Pow(v / 255f, 1f / 2.2f) * 1.05f;
                _skinMat.Maps[0].Color = C(L(lc.R), L(lc.G), L(lc.B) * 1.06f);
            }
            Raylib.DrawMesh(g.Model.Meshes[m], _skinMat, xf);
        }
        SetV3(_lit, "skinGlowCol", Vector3.One);
        if (w == ScatterSlot && _scatterKitMesh.VertexCount > 0)
        {
            DrawLit(_scatterKitMesh, _objMat, 0, handRaylib, 0f);
            Color prev = _objMat.Maps[0].Color;
            int shells = ex.Ammo[1];
            _objMat.Maps[0].Color = C(glow.X, glow.Y, glow.Z);
            if (shells > 0) DrawLit(_scatterLightMesh, _objMat, 0, handRaylib, 0f);
            _objMat.Maps[0].Color = prev;
        }
        if (w == PlasmaSlot && _plasmaKitMesh.VertexCount > 0)
        {
            DrawLit(_plasmaKitMesh, _objMat, 0, handRaylib, 0f);
            Color prev = _objMat.Maps[0].Color;
            _objMat.Maps[0].Color = C(glow.X, glow.Y, glow.Z);
            DrawLit(_plasmaCoreMesh, _objMat, 0, handRaylib, 0f);
            _objMat.Maps[0].Color = prev;
        }
        return true;
    }
}
