using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>A rigged glTF model with its clips and PBR textures (albedo, normal, ORM, emissive).</summary>
internal sealed unsafe class SkinnedModel
{
    public Model Model;
    public ModelAnimation* Anims;
    public int AnimCount;
    public readonly Dictionary<string, int> Clips = new(StringComparer.OrdinalIgnoreCase);
    public Texture2D Alb, Nrm, Orm, Emi;
    public bool OwnEmi, OwnAlb;
    /// <summary>Applied before the enemy's own transform (scale, axis fix, pivot offset).</summary>
    public Matrix4x4 Fix = Matrix4x4.Identity;

    public int Clip(string name) => Clips.TryGetValue(name, out int i) ? i : -1;
    public float Length(int clip) => clip < 0 ? 0f : Anims[clip].FrameCount * SurfaceRenderer.AnimStep;

    /// <summary>Loads a .gltf/.glb with its animations; null when the file is missing or unusable.</summary>
    public static SkinnedModel? Load(string path, string? emissivePath, string? albedoPath = null)
    {
        if (!File.Exists(path)) return null;
        var model = Raylib.LoadModel(path);
        if (model.MeshCount == 0) { Raylib.UnloadModel(model); return null; }
        var sm = new SkinnedModel { Model = model };
        int count = 0;
        sm.Anims = Raylib.LoadModelAnimations(path, ref count);
        sm.AnimCount = sm.Anims == null ? 0 : count;
        for (int i = 0; i < sm.AnimCount; i++) sm.Clips[new string(sm.Anims[i].Name)] = i;

        // The glTF loader puts base colour in map 0, the normal map in 2 and metal/roughness (ORM) in 3
        var mat = model.Materials[model.MeshMaterial[0]];
        sm.Alb = mat.Maps[(int)MaterialMapIndex.Albedo].Texture;
        sm.Nrm = mat.Maps[(int)MaterialMapIndex.Normal].Texture;
        sm.Orm = mat.Maps[(int)MaterialMapIndex.Roughness].Texture;
        if (sm.Orm.Id <= 1) sm.Orm = mat.Maps[(int)MaterialMapIndex.Metalness].Texture;
        if (albedoPath != null && File.Exists(albedoPath))
        {
            sm.Alb = Raylib.LoadTexture(albedoPath);
            sm.OwnAlb = sm.Alb.Id > 0;
        }
        if (emissivePath != null && File.Exists(emissivePath))
        {
            sm.Emi = Raylib.LoadTexture(emissivePath);
            sm.OwnEmi = sm.Emi.Id > 0;
        }
        foreach (var t in new[] { sm.Alb, sm.Nrm, sm.Orm, sm.Emi })
        {
            if (t.Id <= 1) continue;
            var tt = t;
            Raylib.GenTextureMipmaps(ref tt);
            Raylib.SetTextureFilter(tt, TextureFilter.Trilinear);
        }
        return sm;
    }

    public void Unload()
    {
        // Raylib's UnloadModel frees the material maps but leaves their textures alive
        var ids = new HashSet<uint>();
        for (int m = 0; m < Model.MaterialCount; m++)
            for (int k = 0; k < 11; k++)
            {
                var t = Model.Materials[m].Maps[k].Texture;
                if (t.Id > 1 && ids.Add(t.Id)) Raylib.UnloadTexture(t);
            }
        if (OwnEmi) Raylib.UnloadTexture(Emi);
        if (OwnAlb) Raylib.UnloadTexture(Alb);
        if (Anims != null) Raylib.UnloadModelAnimations(Anims, AnimCount);
        Raylib.UnloadModel(Model);
    }
}

/// <summary>
/// Rigged enemy models (Quaternius Sci-Fi Essentials, CC0): the QuadShell as the crawler, the Trilobite as the
/// brute mech and the EyeDrone as the drone. Raylib skins each one on the CPU per draw (one shared model per kind,
/// re-posed for every enemy), and the lit shader shades them in mode 5 with their own normal / ORM / emissive maps.
/// When a file is missing the procedural models are drawn instead.
/// </summary>
public sealed partial class SurfaceRenderer
{
    /// <summary>Seconds per frame of raylib's resampled glTF animations.</summary>
    public const float AnimStep = 1f / 60f;

    private SkinnedModel? _mTrilobite, _mQuadShell, _mEyeDrone;
    /// <summary>War mech variants (Quaternius Animated Mech Pack, CC0): George, Leela, Mike, Stan.</summary>
    private readonly SkinnedModel?[] _mMechs = new SkinnedModel?[4];
    private Texture2D _flatNrm, _plainOrm;
    private Material _skinMat;
    private bool _skinMatOk;
    private readonly Dictionary<SurfaceEnemy, EnemyAnim> _anims = new();
    private float _animClock = -1f;

    /// <summary>When false the procedural enemy models are used even if the files exist (tests / comparison).</summary>
    public static bool UseModelEnemies = true;

    private sealed class EnemyAnim
    {
        public int Base = -1;
        public float Phase;
        public int OneShot = -1;
        public float OneT;
        public float PrevAttack, PrevFire, PrevHit;
    }

    private static string ModelDir => Path.Combine(AppContext.BaseDirectory, "Assets", "Models", "Enemies");

    private unsafe void BuildSkinnedModels()
    {
        _anims.Clear();
        _animClock = -1f;
        try
        {
            _mTrilobite = SkinnedModel.Load(Path.Combine(ModelDir, "Enemy_Trilobite.gltf"), Path.Combine(ModelDir, "T_Enemies_Large_Emissive.png"));
            _mQuadShell = SkinnedModel.Load(Path.Combine(ModelDir, "Enemy_QuadShell.gltf"), Path.Combine(ModelDir, "T_Enemies_Emissive.png"));
            _mEyeDrone = SkinnedModel.Load(Path.Combine(ModelDir, "Enemy_EyeDrone.gltf"), Path.Combine(ModelDir, "T_Enemies_Emissive.png"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Enemy models unavailable: {ex.Message}");
        }
        string mechDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Models", "Mechs");
        string[] mechNames = ["George", "Leela", "Mike", "Stan"];
        for (int i = 0; i < 4; i++)
        {
            try { _mMechs[i] = SkinnedModel.Load(Path.Combine(mechDir, $"Mech_{mechNames[i]}.glb"), null, Path.Combine(mechDir, $"Mech_{mechNames[i]}.png")); }
            catch (Exception ex) { Console.WriteLine($"Mech model unavailable: {ex.Message}"); }
            if (_mMechs[i] is { } mm) mm.Fix = Matrix4x4.CreateScale(MechScale[i]);
        }
        // Painted-texture models without normal / ORM maps get a flat normal and a satin paint finish
        _flatNrm = SolidTex(new Color(128, 128, 255, 255));
        _plainOrm = SolidTex(new Color(255, 120, 70, 255));
        foreach (var m in _mMechs.Append(_mTrilobite).Append(_mQuadShell).Append(_mEyeDrone))
        {
            if (m == null) continue;
            if (m.Nrm.Id <= 1) m.Nrm = _flatNrm;
            if (m.Orm.Id <= 1) m.Orm = _plainOrm;
        }
        if (_mTrilobite != null) _mTrilobite.Fix = Matrix4x4.CreateScale(2.0f);
        if (_mQuadShell != null) _mQuadShell.Fix = Matrix4x4.CreateScale(1.05f);
        if (_mEyeDrone != null) _mEyeDrone.Fix = Matrix4x4.CreateScale(1.7f);

        _skinMat = Raylib.LoadMaterialDefault();
        _skinMat.Shader = _lit;
        _skinMat.Maps[1].Texture = _terrainTex;
        if (_shadowOk) _skinMat.Maps[2].Texture = _shadowRT.Depth;
        _skinMat.Maps[3].Texture = _terrainShadowTex;
        _skinMatOk = true;
        SetI(_lit, "skinNrm", 4);
        SetI(_lit, "skinOrm", 5);
        SetI(_lit, "skinEmi", 6);
        SetV3(_lit, "skinGlowCol", Vector3.One);
    }

    private unsafe void ReleaseSkinnedModels()
    {
        foreach (var m in new[] { _mTrilobite, _mQuadShell, _mEyeDrone }.Concat(_mMechs)) m?.Unload();
        _mTrilobite = _mQuadShell = _mEyeDrone = null;
        Array.Clear(_mMechs);
        if (_flatNrm.Id > 0) Raylib.UnloadTexture(_flatNrm);
        if (_plainOrm.Id > 0) Raylib.UnloadTexture(_plainOrm);
        _flatNrm = _plainOrm = default;
        if (_skinMatOk) Raylib.MemFree(_skinMat.Maps);
        _skinMatOk = false;
        _anims.Clear();
    }

    // Native heights 6.5, 5.3, 5.3 and 6.5 m: all scaled to a ~2.9 m war mech
    private static readonly float[] MechScale = [0.45f, 0.55f, 0.54f, 0.45f];

    private static Texture2D SolidTex(Color c)
    {
        var img = Raylib.GenImageColor(4, 4, c);
        var t = Raylib.LoadTextureFromImage(img);
        Raylib.UnloadImage(img);
        return t;
    }

    /// <summary>Which of the four war mechs an enemy is (stable per spawn point).</summary>
    private static int MechVariant(SurfaceEnemy e) => e.Variant >= 0 ? e.Variant % 4 : (int)((uint)((int)MathF.Floor(e.Home.X * 3.1f) * 73856093 ^ (int)MathF.Floor(e.Home.Z * 2.7f) * 19349663) % 4u);

    private SkinnedModel? ModelFor(SurfaceEnemy e)
    {
        if (e.Kind != SurfaceEnemyKind.Mech) return ModelFor(e.Kind);
        if (!_skinMatOk) return null;
        int v = MechVariant(e);
        for (int i = 0; i < 4; i++) if (_mMechs[(v + i) % 4] is { } m) return m;
        return null;
    }

    private SkinnedModel? ModelFor(SurfaceEnemyKind k)
    {
        if (!UseModelEnemies || !_skinMatOk) return null;
        return k switch
        {
            SurfaceEnemyKind.Crawler => _mQuadShell,
            SurfaceEnemyKind.Brute => _mTrilobite,
            SurfaceEnemyKind.Drone => _mEyeDrone,
            _ => null
        };
    }

    /// <summary>Wrecks that stay on the ground for a few seconds, powering down (models with a TurnOff clip).</summary>
    private bool HasModelCorpse(SurfaceEnemy e) =>
        !e.Alive && e.DeadTime < 3.2f && ModelFor(e) is { } m && (m.Clip("TurnOff") >= 0 || m.Clip("Death") >= 0);

    /// <summary>Advances every enemy's clip state once per frame (drawing happens twice: shadow pass and colour pass).</summary>
    private void UpdateEnemyAnims(SurfaceExpedition ex, float time)
    {
        float dt = _animClock < 0f ? 0f : Math.Clamp(time - _animClock, 0f, 0.1f);
        _animClock = time;
        foreach (var e in ex.Enemies)
        {
            var sm = ModelFor(e);
            if (sm == null) continue;
            if (!_anims.TryGetValue(e, out var a))
            {
                a = new EnemyAnim { PrevAttack = e.AttackCd, PrevFire = e.FireCd, Phase = e.Anim };
                _anims[e] = a;
            }
            if (!e.Alive)
            {
                int off = DeathClip(sm);
                if (a.OneShot != off) { a.OneShot = off; a.OneT = 0f; }
                a.OneT += dt;
                continue;
            }

            float speed = new Vector2(e.Vel.X, e.Vel.Z).Length();
            int run = sm.Clip("Run"), walk = sm.Clip("Walk"), idle = sm.Clip(e.Aware ? "Look" : "Idle");
            if (idle < 0) idle = sm.Clip("Idle");
            float rate = 1f;
            int clip;
            switch (e.Kind)
            {
                case SurfaceEnemyKind.Crawler:
                    if (speed > 3.6f && run >= 0) { clip = run; rate = Math.Clamp(speed / 7.6f, 0.6f, 1.5f); }
                    else if (speed > 0.3f && walk >= 0) { clip = walk; rate = Math.Clamp(speed / 1.6f, 0.5f, 2.2f); }
                    else clip = idle;
                    break;
                case SurfaceEnemyKind.Mech:
                    if (speed > 3.0f && run >= 0) { clip = run; rate = Math.Clamp(speed / 5f, 0.6f, 1.4f); }
                    else if (speed > 0.25f && walk >= 0) { clip = walk; rate = Math.Clamp(speed / 2.2f, 0.5f, 1.8f); }
                    else clip = idle;
                    break;
                case SurfaceEnemyKind.Brute:
                    if (speed > 0.25f && walk >= 0) { clip = walk; rate = Math.Clamp(speed / 2.4f, 0.4f, 1.6f); }
                    else clip = idle;
                    break;
                default:
                    clip = idle;
                    break;
            }
            if (clip != a.Base) a.Base = clip;
            a.Phase += dt * rate;

            // One-shots: melee swing (attack cooldown reset), shot (fire cooldown reset), flinch (hit flash)
            int fresh = -1;
            bool mech = e.Kind == SurfaceEnemyKind.Mech;
            if (e.AttackCd > a.PrevAttack + 0.05f) fresh = sm.Clip(mech ? "Punch" : "Attack");
            else if (e.FireCd > a.PrevFire + 0.05f && (!mech || a.OneShot < 0)) fresh = sm.Clip(mech ? "Shoot" : e.Kind == SurfaceEnemyKind.Brute ? "AttackAuto" : "Attack");
            else if (e.HitFlash > 0f && a.PrevHit <= 0f && a.OneShot < 0) fresh = sm.Clip(mech ? "HitRecieve_1" : "Hit");
            if (fresh >= 0) { a.OneShot = fresh; a.OneT = 0f; }
            a.PrevAttack = e.AttackCd;
            a.PrevFire = e.FireCd;
            a.PrevHit = e.HitFlash;
            if (a.OneShot >= 0)
            {
                a.OneT += dt;
                if (a.OneT >= sm.Length(a.OneShot)) a.OneShot = -1;
            }
        }
        if (_anims.Count > ex.Enemies.Count + 16)
        {
            var live = new HashSet<SurfaceEnemy>(ex.Enemies);
            foreach (var k in _anims.Keys.Where(k => !live.Contains(k)).ToList()) _anims.Remove(k);
        }
    }

    private static int DeathClip(SkinnedModel sm) { int c = sm.Clip("TurnOff"); return c >= 0 ? c : sm.Clip("Death"); }

    /// <summary>Draws a model enemy; false when this kind has no model (the caller draws the procedural one).</summary>
    private unsafe bool DrawModelEnemy(SurfaceEnemy e, float time)
    {
        var sm = ModelFor(e);
        if (sm == null || sm.AnimCount == 0) return false;
        if (!_anims.TryGetValue(e, out var a)) return true;   // not posed yet this frame

        Matrix4x4 world;
        if (e.Kind == SurfaceEnemyKind.Drone)
        {
            float tilt = Math.Clamp(e.Vel.Length() * 0.03f, 0f, 0.3f);
            world = Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos);
        }
        else
        {
            float sink = !e.Alive ? MathF.Max(0f, e.DeadTime - 2.2f) * 0.9f : 0f;
            world = Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos - new Vector3(0f, sink, 0f));
        }
        int clip = a.OneShot >= 0 ? a.OneShot : a.Base;
        if (clip < 0) clip = 0;
        bool once = a.OneShot >= 0;
        float t = once ? a.OneT : a.Phase;
        if (!e.Alive) { clip = DeathClip(sm); once = true; t = e.DeadTime * 0.8f; }   // powers down and slumps
        float flash = e.Alive && e.HitFlash > 0f ? 0.55f : 0f;
        Color tint = e.MissionTarget ? C(1.3f, 0.62f, 0.55f) : Color.White;
        DrawSkinned(sm, clip, t, !once, world, flash, tint, e.Alive ? 1f : Math.Clamp(1f - e.DeadTime / 1.2f, 0f, 1f));
        return true;
    }

    private unsafe void DrawSkinned(SkinnedModel sm, int clip, float t, bool loop, Matrix4x4 world, float flash, Color tint, float glow)
    {
        var anim = sm.Anims[clip];
        int fc = Math.Max(1, anim.FrameCount);
        int frame = (int)(t / AnimStep);
        frame = loop ? ((frame % fc) + fc) % fc : Math.Clamp(frame, 0, fc - 1);
        Raylib.UpdateModelAnimation(sm.Model, anim, frame);
        Matrix4x4 xf = Raymath.MatrixMultiply(sm.Model.Transform, Rl(sm.Fix * world));
        if (_shadowPass)
        {
            SetF(_depth, "wind", 0f);
            for (int m = 0; m < sm.Model.MeshCount; m++) Raylib.DrawMesh(sm.Model.Meshes[m], _depthMat, xf);
            return;
        }
        _skinMat.Maps[0].Texture = sm.Alb;
        _skinMat.Maps[0].Color = tint;
        _skinMat.Maps[4].Texture = sm.Nrm;
        _skinMat.Maps[5].Texture = sm.Orm;
        _skinMat.Maps[6].Texture = sm.Emi.Id > 0 ? sm.Emi : sm.Alb;
        SetI(_lit, "mode", 5);
        SetF(_lit, "wind", 0f);
        SetF(_lit, "flash", flash);
        SetF(_lit, "skinGlow", sm.Emi.Id > 0 ? glow : 0f);
        for (int m = 0; m < sm.Model.MeshCount; m++) Raylib.DrawMesh(sm.Model.Meshes[m], _skinMat, xf);
    }
}
