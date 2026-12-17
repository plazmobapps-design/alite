using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Humanoid troopers (raider, sniper, heavy) drawn as a jointed figure: pelvis, torso, head, upper and lower arms,
/// thighs, shins, boots and a held weapon, each its own mesh. A small skeleton is posed every frame: the torso and
/// head turn and tilt toward the commander, two-bone IK keeps feet planted on a walk cycle and hands on the gun,
/// snipers kneel while they charge, shots kick the gun back with a muzzle flash, hits make them flinch, and when
/// killed they crumple backward and sink away.
/// </summary>
public sealed partial class SurfaceRenderer
{
    /// <summary>Per trooper type: pelvis, torso, head, head (variant), upper arm, forearm, thigh, shin, boot, gun.</summary>
    private readonly Mesh[][] _hum = new Mesh[3][];
    private readonly Dictionary<SurfaceEnemy, Vector3> _muzzles = [];

    private sealed record HumSpec(float Bulk, float Height, Color Armor, Color Cloth, Color Dark, Color Visor, Color Web,
        float UpperArm, float Forearm, float Thigh, float Shin, float Spine, float GunFore, float BarrelLen);

    private static HumSpec SpecOf(int type) => type switch
    {
        1 => new(0.9f, 1.02f, MeshBuilder.Col(0.22f, 0.23f, 0.25f), MeshBuilder.Col(0.17f, 0.19f, 0.15f), MeshBuilder.Col(0.08f, 0.08f, 0.09f),
                 MeshBuilder.Col(1f, 0.12f, 0.1f, 0.05f), MeshBuilder.Col(0.24f, 0.28f, 0.17f), 0.30f, 0.28f, 0.47f, 0.47f, 0.52f, 0.34f, 1.02f),
        2 => new(1.32f, 1.08f, MeshBuilder.Col(0.55f, 0.47f, 0.18f), MeshBuilder.Col(0.22f, 0.21f, 0.18f), MeshBuilder.Col(0.09f, 0.09f, 0.1f),
                 MeshBuilder.Col(1f, 0.82f, 0.2f, 0.05f), MeshBuilder.Col(0.16f, 0.15f, 0.13f), 0.32f, 0.29f, 0.49f, 0.49f, 0.56f, 0.3f, 0.72f),
        _ => new(1f, 1f, MeshBuilder.Col(0.44f, 0.40f, 0.29f), MeshBuilder.Col(0.29f, 0.28f, 0.21f), MeshBuilder.Col(0.09f, 0.09f, 0.1f),
                 MeshBuilder.Col(1f, 0.55f, 0.15f, 0.05f), MeshBuilder.Col(0.2f, 0.18f, 0.13f), 0.30f, 0.27f, 0.46f, 0.46f, 0.52f, 0.27f, 0.62f)
    };

    private void BuildHumanoidModels()
    {
        for (int t = 0; t < 3; t++)
        {
            var sp = SpecOf(t);
            _hum[t] =
            [
                Keep(BuildHumPelvis(sp)), Keep(BuildHumTorso(sp, t)), Keep(BuildHumHead(sp, t, 0)), Keep(BuildHumHead(sp, t, 1)),
                Keep(BuildHumUpperArm(sp, t)), Keep(BuildHumForearm(sp, t)), Keep(BuildHumThigh(sp, t)), Keep(BuildHumShin(sp, t)),
                Keep(BuildHumBoot(sp)), Keep(BuildHumGun(t))
            ];
        }
    }

    // ---------------- parts (local frames: origin at the proximal joint, +Y along the bone, +Z forward) ----------------

    private static Mesh BuildHumPelvis(HumSpec s)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk;
        mb.Box(new Vector3(0f, 0f, 0f), new Vector3(0.32f * b, 0.2f, 0.21f * b), 0f, s.Cloth);
        mb.Box(new Vector3(0f, 0.08f, 0f), new Vector3(0.35f * b, 0.06f, 0.24f * b), 0f, s.Web);                    // belt
        mb.Box(new Vector3(0f, 0.08f, 0.125f * b), new Vector3(0.07f, 0.05f, 0.02f), 0f, s.Dark);                     // buckle
        mb.Box(Matrix4x4.CreateScale(0.16f * b, 0.16f, 0.03f) * Matrix4x4.CreateRotationX(0.12f) * Matrix4x4.CreateTranslation(0f, -0.04f, 0.115f * b), s.Armor);
        foreach (float x in new[] { -0.13f, 0.13f })
        {
            mb.Box(new Vector3(x * b, 0.03f, -0.06f), new Vector3(0.07f, 0.09f, 0.08f), 0f, s.Web);                  // hip pouches
            mb.Box(Matrix4x4.CreateScale(0.04f, 0.18f, 0.16f * b) * Matrix4x4.CreateRotationZ(x > 0 ? -0.12f : 0.12f) * Matrix4x4.CreateTranslation(x * b * 1.25f, -0.05f, 0f), s.Armor);
        }
        return mb.Upload();
    }

    private static Mesh BuildHumTorso(HumSpec s, int type)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk, L = s.Spine;
        Color plateHi = MeshBuilder.Shade(s.Armor, 1.15f);
        // Abdomen and ribcage
        mb.Box(new Vector3(0f, 0.11f, 0f), new Vector3(0.28f * b, 0.22f, 0.19f * b), 0f, s.Cloth);
        mb.Sphere(new Vector3(0f, L * 0.62f, 0f), new Vector3(0.21f * b, 0.2f, 0.13f * b), 4, 10, s.Cloth);
        // Chest armour: front plate, back plate, collar
        mb.Box(Matrix4x4.CreateScale(0.4f * b, 0.3f, 0.07f) * Matrix4x4.CreateRotationX(-0.08f) * Matrix4x4.CreateTranslation(0f, L * 0.64f, 0.12f * b), s.Armor, plateHi);
        mb.Box(new Vector3(0f, L * 0.66f, -0.12f * b), new Vector3(0.38f * b, 0.3f, 0.06f), 0f, s.Armor);
        mb.Cylinder(new Vector3(0f, L * 0.9f, 0f), new Vector3(0f, L * 1.0f, 0f), 0.11f * b, 0.08f * b, 10, s.Dark);
        foreach (float x in new[] { -1f, 1f })
        {
            // Shoulder pads and side plates
            mb.Sphere(new Vector3(x * 0.22f * b, L * 0.88f, 0f), new Vector3(0.1f * b, 0.07f, 0.11f * b), 3, 8, s.Armor);
            mb.Box(new Vector3(x * 0.2f * b, L * 0.5f, 0f), new Vector3(0.04f, 0.22f, 0.2f * b), 0f, s.Armor);
        }
        // Webbing straps and front pouches
        foreach (float x in new[] { -0.09f, 0.09f })
            mb.Box(Matrix4x4.CreateScale(0.035f, 0.42f, 0.015f) * Matrix4x4.CreateRotationZ(x > 0 ? 0.18f : -0.18f) * Matrix4x4.CreateTranslation(x * b, L * 0.6f, 0.16f * b), s.Web);
        for (int i = 0; i < 3; i++)
            mb.Box(new Vector3((i - 1) * 0.09f * b, L * 0.3f, 0.12f * b), new Vector3(0.075f, 0.1f, 0.05f), 0f, s.Web, MeshBuilder.Shade(s.Web, 1.2f));
        // Backpack
        mb.Box(new Vector3(0f, L * 0.62f, -0.2f * b), new Vector3(0.3f * b, 0.34f, 0.12f), 0f, s.Web, MeshBuilder.Shade(s.Web, 1.2f));
        mb.Cylinder(new Vector3(-0.12f * b, L * 0.4f, -0.21f * b), new Vector3(0.12f * b, L * 0.4f, -0.21f * b), 0.05f, 0.05f, 8, s.Cloth);
        switch (type)
        {
            case 0:
                // Raider: radio with a whip antenna, a scarf knot
                mb.Box(new Vector3(0.1f * b, L * 0.85f, -0.27f), new Vector3(0.08f, 0.12f, 0.05f), 0f, s.Dark);
                mb.Cylinder(new Vector3(0.12f * b, L * 0.9f, -0.27f), new Vector3(0.16f * b, L * 1.65f, -0.34f), 0.008f, 0.004f, 4, s.Dark);
                mb.Sphere(new Vector3(0f, L * 0.95f, 0.07f), new Vector3(0.1f, 0.05f, 0.06f), 3, 8, MeshBuilder.Col(0.5f, 0.2f, 0.12f));
                break;
            case 1:
                // Sniper: ghillie cloak flaps hanging from the shoulders and back
                var r = new Random(41);
                for (int i = 0; i < 11; i++)
                {
                    float a = -2.2f + i * 0.44f;
                    float x = MathF.Sin(a) * 0.22f * b, z = -MathF.Cos(a) * 0.16f * b - 0.03f;
                    float len = 0.5f + (float)r.NextDouble() * 0.35f;
                    Color c = i % 3 == 0 ? s.Web : i % 3 == 1 ? s.Cloth : MeshBuilder.Col(0.3f, 0.3f, 0.18f);
                    mb.Box(Matrix4x4.CreateScale(0.1f, len, 0.015f) * Matrix4x4.CreateRotationX(-0.12f) * Matrix4x4.CreateRotationY(a)
                        * Matrix4x4.CreateTranslation(x, L * 0.95f - len * 0.5f, z), c);
                }
                mb.Sphere(new Vector3(0f, L * 0.92f, -0.05f), new Vector3(0.26f * b, 0.08f, 0.2f * b), 3, 10, s.Web);
                break;
            default:
                // Heavy: big pauldrons with hazard stripes, an ammo drum feeding the gun
                foreach (float x in new[] { -1f, 1f })
                {
                    mb.Box(Matrix4x4.CreateScale(0.2f, 0.08f, 0.26f * b) * Matrix4x4.CreateRotationZ(x * -0.35f) * Matrix4x4.CreateTranslation(x * 0.27f * b, L * 0.95f, 0f), s.Armor, plateHi);
                    mb.Box(Matrix4x4.CreateScale(0.2f, 0.02f, 0.05f) * Matrix4x4.CreateRotationZ(x * -0.35f) * Matrix4x4.CreateTranslation(x * 0.27f * b, L * 0.995f, 0.08f * b), MeshBuilder.Col(0.08f, 0.08f, 0.08f));
                }
                mb.Cylinder(new Vector3(0f, L * 0.5f, -0.3f * b), new Vector3(0f, L * 0.9f, -0.3f * b), 0.14f, 0.14f, 12, s.Dark);
                mb.Cylinder(new Vector3(0f, L * 0.68f, -0.3f * b), new Vector3(0f, L * 0.72f, -0.3f * b), 0.15f, 0.15f, 12, s.Armor);
                mb.Box(new Vector3(0f, L * 0.64f, 0.165f * b), new Vector3(0.12f, 0.06f, 0.01f), 0f, MeshBuilder.Col(0.3f, 1f, 0.4f, 0.2f));
                break;
        }
        return mb.Upload();
    }

    private static Mesh BuildHumHead(HumSpec s, int type, int variant)
    {
        var mb = new MeshBuilder();
        Color skin = MeshBuilder.Col(0.55f, 0.42f, 0.33f);
        mb.Cylinder(Vector3.Zero, new Vector3(0f, 0.09f, 0f), 0.055f, 0.05f, 8, s.Dark);
        switch (type)
        {
            case 1:
                // Hooded sniper with a scope eyepiece
                mb.Sphere(new Vector3(0f, 0.17f, 0.01f), new Vector3(0.1f, 0.11f, 0.11f), 4, 10, s.Dark);
                mb.Sphere(new Vector3(0f, 0.2f, -0.02f), new Vector3(0.14f, 0.14f, 0.15f), 4, 10, s.Web);
                mb.Box(new Vector3(0f, 0.17f, 0.1f), new Vector3(0.16f, 0.04f, 0.03f), 0f, s.Dark);
                mb.Cylinder(new Vector3(0.04f, 0.175f, 0.1f), new Vector3(0.04f, 0.175f, 0.15f), 0.022f, 0.026f, 8, s.Dark);
                mb.Cylinder(new Vector3(0.04f, 0.175f, 0.15f), new Vector3(0.04f, 0.175f, 0.155f), 0.022f, 0.022f, 8, s.Visor);
                break;
            case 2:
                // Heavy: blocky full helmet with a slit visor and breather
                mb.Box(new Vector3(0f, 0.19f, 0f), new Vector3(0.22f, 0.22f, 0.24f), 0f, s.Armor, MeshBuilder.Shade(s.Armor, 1.15f));
                mb.Box(new Vector3(0f, 0.2f, 0.122f), new Vector3(0.17f, 0.035f, 0.01f), 0f, s.Visor);
                mb.Box(new Vector3(0f, 0.11f, 0.12f), new Vector3(0.1f, 0.07f, 0.05f), 0f, s.Dark);
                foreach (float x in new[] { -0.05f, 0.05f })
                    mb.Cylinder(new Vector3(x, 0.1f, 0.14f), new Vector3(x * 1.6f, 0.08f, 0.17f), 0.02f, 0.025f, 6, s.Dark);
                mb.Box(new Vector3(0f, 0.31f, 0f), new Vector3(0.06f, 0.02f, 0.2f), 0f, s.Dark);
                break;
            default:
                if (variant == 0)
                {
                    // Raider: open helmet, goggles, face mask
                    mb.Sphere(new Vector3(0f, 0.16f, 0.02f), new Vector3(0.09f, 0.11f, 0.1f), 4, 10, skin);
                    mb.Sphere(new Vector3(0f, 0.21f, -0.01f), new Vector3(0.12f, 0.09f, 0.13f), 4, 10, s.Armor);
                    mb.Box(new Vector3(0f, 0.12f, 0.08f), new Vector3(0.15f, 0.07f, 0.05f), 0f, s.Web);
                    foreach (float x in new[] { -0.04f, 0.04f })
                        mb.Cylinder(new Vector3(x, 0.175f, 0.08f), new Vector3(x, 0.175f, 0.115f), 0.03f, 0.03f, 8, s.Visor);
                    mb.Box(new Vector3(0f, 0.175f, 0.07f), new Vector3(0.2f, 0.02f, 0.06f), 0f, s.Dark);
                }
                else
                {
                    // Raider: closed helmet with a wraparound visor
                    mb.Sphere(new Vector3(0f, 0.18f, 0f), new Vector3(0.12f, 0.13f, 0.13f), 4, 10, s.Armor);
                    mb.Box(Matrix4x4.CreateScale(0.19f, 0.05f, 0.05f) * Matrix4x4.CreateTranslation(0f, 0.18f, 0.1f), s.Visor);
                    mb.Box(new Vector3(0f, 0.1f, 0.09f), new Vector3(0.12f, 0.06f, 0.05f), 0f, s.Dark);
                    mb.Box(new Vector3(0.12f, 0.2f, 0f), new Vector3(0.03f, 0.08f, 0.06f), 0f, s.Dark);
                }
                break;
        }
        return mb.Upload();
    }

    private static Mesh BuildHumUpperArm(HumSpec s, int type)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk, L = s.UpperArm;
        mb.Sphere(Vector3.Zero, new Vector3(0.065f * b), 3, 8, s.Cloth);
        mb.Cylinder(Vector3.Zero, new Vector3(0f, L, 0f), 0.058f * b, 0.046f * b, 8, s.Cloth);
        mb.Cylinder(new Vector3(0f, L * 0.05f, 0f), new Vector3(0f, L * 0.45f, 0f), 0.068f * b, 0.06f * b, 8, type == 2 ? s.Armor : s.Web);
        mb.Sphere(new Vector3(0f, L, 0f), new Vector3(0.05f * b), 3, 8, s.Cloth);
        mb.Sphere(new Vector3(0f, L, -0.03f), new Vector3(0.045f * b, 0.04f, 0.035f), 3, 6, s.Armor);   // elbow pad
        return mb.Upload();
    }

    private static Mesh BuildHumForearm(HumSpec s, int type)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk, L = s.Forearm;
        mb.Cylinder(Vector3.Zero, new Vector3(0f, L, 0f), 0.047f * b, 0.036f * b, 8, s.Cloth);
        mb.Cylinder(new Vector3(0f, L * 0.35f, 0f), new Vector3(0f, L * 0.9f, 0f), 0.05f * b, 0.042f * b, 8, type == 1 ? s.Dark : s.Armor);  // bracer
        // Gloved hand
        mb.Box(new Vector3(0f, L + 0.045f, 0.01f), new Vector3(0.075f * b, 0.09f, 0.05f * b), 0f, s.Dark);
        mb.Box(new Vector3(0f, L + 0.09f, 0.03f), new Vector3(0.07f * b, 0.03f, 0.06f), 0f, s.Dark);
        return mb.Upload();
    }

    private static Mesh BuildHumThigh(HumSpec s, int type)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk, L = s.Thigh;
        mb.Cylinder(Vector3.Zero, new Vector3(0f, L, 0f), 0.08f * b, 0.058f * b, 9, s.Cloth);
        mb.Box(new Vector3(0f, L * 0.35f, 0.07f * b), new Vector3(0.1f * b, 0.18f, 0.03f), 0f, type == 2 ? s.Armor : s.Web);   // thigh pouch / plate
        mb.Sphere(new Vector3(0f, L, 0.04f), new Vector3(0.06f * b, 0.065f, 0.045f), 3, 8, s.Armor);                        // knee pad
        return mb.Upload();
    }

    private static Mesh BuildHumShin(HumSpec s, int type)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk, L = s.Shin;
        mb.Cylinder(Vector3.Zero, new Vector3(0f, L, 0f), 0.058f * b, 0.045f * b, 8, s.Cloth);
        mb.Box(Matrix4x4.CreateScale(0.08f * b, L * 0.6f, 0.03f) * Matrix4x4.CreateTranslation(0f, L * 0.4f, 0.05f * b), type == 1 ? s.Dark : s.Armor);
        mb.Cylinder(new Vector3(0f, L * 0.72f, 0f), new Vector3(0f, L, 0f), 0.06f * b, 0.062f * b, 8, s.Dark);   // boot shaft
        return mb.Upload();
    }

    private static Mesh BuildHumBoot(HumSpec s)
    {
        var mb = new MeshBuilder();
        float b = s.Bulk;
        mb.Box(new Vector3(0f, -0.03f, 0.04f), new Vector3(0.11f * b, 0.1f, 0.24f), 0f, s.Dark);
        mb.Box(new Vector3(0f, -0.075f, 0.045f), new Vector3(0.12f * b, 0.03f, 0.27f), 0f, MeshBuilder.Col(0.05f, 0.05f, 0.05f));
        mb.Sphere(new Vector3(0f, -0.04f, 0.15f), new Vector3(0.055f * b, 0.045f, 0.04f), 3, 6, s.Dark);
        return mb.Upload();
    }

    /// <summary>Weapon with the grip at the origin, barrel along +Z.</summary>
    private static Mesh BuildHumGun(int type)
    {
        var mb = new MeshBuilder();
        Color gun = MeshBuilder.Col(0.15f, 0.16f, 0.18f), metal = MeshBuilder.Col(0.32f, 0.33f, 0.36f), dark = MeshBuilder.Col(0.07f, 0.07f, 0.08f);
        switch (type)
        {
            case 1:
            {
                // Long rifle: stock, receiver, fluted barrel with a muzzle brake, big scope, folded bipod
                mb.Box(new Vector3(0f, 0.05f, 0.12f), new Vector3(0.05f, 0.07f, 0.42f), 0f, gun);
                mb.Box(Matrix4x4.CreateScale(0.045f, 0.1f, 0.26f) * Matrix4x4.CreateRotationX(0.08f) * Matrix4x4.CreateTranslation(0f, 0.02f, -0.2f), MeshBuilder.Col(0.22f, 0.24f, 0.17f));
                mb.Cylinder(new Vector3(0f, 0.06f, 0.33f), new Vector3(0f, 0.06f, 0.95f), 0.017f, 0.014f, 8, metal);
                mb.Box(new Vector3(0f, 0.06f, 0.97f), new Vector3(0.04f, 0.03f, 0.06f), 0f, dark);
                mb.Cylinder(new Vector3(0f, 0.125f, 0.0f), new Vector3(0f, 0.125f, 0.3f), 0.028f, 0.034f, 10, dark);
                mb.Cylinder(new Vector3(0f, 0.125f, 0.3f), new Vector3(0f, 0.125f, 0.305f), 0.03f, 0.03f, 10, MeshBuilder.Col(1f, 0.25f, 0.2f, 0.3f));
                mb.Box(new Vector3(0f, -0.05f, 0f), new Vector3(0.035f, 0.1f, 0.05f), 0f, gun);
                mb.Box(new Vector3(0f, 0.0f, 0.12f), new Vector3(0.03f, 0.07f, 0.06f), 0f, dark);
                foreach (float x in new[] { -0.015f, 0.015f })
                    mb.Cylinder(new Vector3(x, 0.03f, 0.5f), new Vector3(x, 0.03f, 0.75f), 0.008f, 0.008f, 4, dark);
                break;
            }
            case 2:
            {
                // Rotary cannon with a carry handle and an under-slung launcher
                mb.Box(new Vector3(0f, 0.04f, 0.08f), new Vector3(0.12f, 0.15f, 0.38f), 0f, gun, metal);
                for (int i = 0; i < 6; i++)
                {
                    float a = i * MathF.Tau / 6f;
                    Vector3 o = new(MathF.Cos(a) * 0.035f, 0.05f + MathF.Sin(a) * 0.035f, 0f);
                    mb.Cylinder(o + new Vector3(0f, 0f, 0.27f), o + new Vector3(0f, 0f, 0.7f), 0.014f, 0.014f, 6, metal);
                }
                mb.Cylinder(new Vector3(0f, 0.05f, 0.4f), new Vector3(0f, 0.05f, 0.44f), 0.06f, 0.06f, 10, dark);
                mb.Cylinder(new Vector3(0f, 0.05f, 0.64f), new Vector3(0f, 0.05f, 0.67f), 0.06f, 0.06f, 10, dark);
                mb.Box(new Vector3(0f, 0.16f, 0.1f), new Vector3(0.03f, 0.05f, 0.22f), 0f, dark);
                mb.Cylinder(new Vector3(0f, -0.07f, 0.16f), new Vector3(0f, -0.07f, 0.48f), 0.035f, 0.035f, 10, MeshBuilder.Col(0.45f, 0.4f, 0.17f));
                mb.Box(new Vector3(0f, -0.06f, 0f), new Vector3(0.04f, 0.11f, 0.05f), 0f, dark);
                mb.Box(new Vector3(0f, 0.02f, 0.3f), new Vector3(0.035f, 0.1f, 0.04f), 0f, dark);
                break;
            }
            default:
            {
                // Assault rifle: stock, receiver, curved magazine, rail sight, barrel with flash hider
                mb.Box(new Vector3(0f, 0.05f, 0.1f), new Vector3(0.05f, 0.09f, 0.34f), 0f, gun, metal);
                mb.Box(Matrix4x4.CreateScale(0.04f, 0.08f, 0.2f) * Matrix4x4.CreateRotationX(0.1f) * Matrix4x4.CreateTranslation(0f, 0.03f, -0.16f), gun);
                mb.Cylinder(new Vector3(0f, 0.065f, 0.27f), new Vector3(0f, 0.065f, 0.56f), 0.018f, 0.016f, 8, metal);
                mb.Cylinder(new Vector3(0f, 0.065f, 0.54f), new Vector3(0f, 0.065f, 0.6f), 0.024f, 0.024f, 8, dark);
                mb.Box(new Vector3(0f, 0.065f, 0.33f), new Vector3(0.045f, 0.055f, 0.14f), 0f, MeshBuilder.Col(0.3f, 0.28f, 0.2f));
                mb.Box(Matrix4x4.CreateScale(0.035f, 0.14f, 0.055f) * Matrix4x4.CreateRotationX(0.3f) * Matrix4x4.CreateTranslation(0f, -0.04f, 0.15f), dark);
                mb.Box(new Vector3(0f, 0.11f, 0.1f), new Vector3(0.03f, 0.035f, 0.1f), 0f, dark);
                mb.Box(new Vector3(0f, 0.11f, 0.06f), new Vector3(0.01f, 0.01f, 0.01f), 0f, MeshBuilder.Col(1f, 0.3f, 0.2f, 0.2f));
                mb.Box(new Vector3(0f, -0.05f, 0f), new Vector3(0.035f, 0.1f, 0.05f), 0f, dark);
                break;
            }
        }
        return mb.Upload();
    }

    // ---------------- rig ----------------

    /// <summary>Row-vector transform taking local +Y along a→b and local +Z toward <paramref name="fwd"/>.</summary>
    private static Matrix4x4 BoneM(Vector3 a, Vector3 b, Vector3 fwd)
    {
        Vector3 y = b - a;
        float l = y.Length();
        y = l > 1e-5f ? y / l : Vector3.UnitY;
        Vector3 z = fwd - y * Vector3.Dot(fwd, y);
        if (z.LengthSquared() < 1e-4f)
        {
            Vector3 alt = MathF.Abs(y.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ;
            z = alt - y * Vector3.Dot(alt, y);
        }
        z = Vector3.Normalize(z);
        Vector3 x = Vector3.Cross(y, z);
        return new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, a.X, a.Y, a.Z, 1f);
    }

    /// <summary>Two-bone IK: the middle joint for a chain of <paramref name="l1"/> + <paramref name="l2"/> reaching for <paramref name="target"/>.</summary>
    private static Vector3 Ik(Vector3 root, Vector3 target, float l1, float l2, Vector3 hint, out Vector3 end)
    {
        Vector3 d = target - root;
        float len = MathF.Max(1e-3f, d.Length());
        float reach = Math.Clamp(len, MathF.Abs(l1 - l2) + 1e-3f, l1 + l2 - 1e-3f);
        Vector3 dn = d / len;
        float x = (l1 * l1 - l2 * l2 + reach * reach) / (2f * reach);
        float h = MathF.Sqrt(MathF.Max(0f, l1 * l1 - x * x));
        Vector3 bend = hint - dn * Vector3.Dot(hint, dn);
        bend = bend.LengthSquared() > 1e-6f ? Vector3.Normalize(bend) : Vector3.UnitZ;
        end = root + dn * reach;
        return root + dn * x + bend * h;
    }

    private static Vector3 RotY(Vector3 v, float a) => Vector3.Transform(v, Matrix4x4.CreateRotationY(a));

    private unsafe void DrawHumanoid(SurfaceEnemy e, float time)
    {
        var ex = _built!;
        int type = e.Kind switch { SurfaceEnemyKind.Sniper => 1, SurfaceEnemyKind.Heavy => 2, _ => 0 };
        var sp = SpecOf(type);
        var m = _hum[type];
        int variant = Math.Abs((int)(e.Home.X * 13.1f) ^ (int)(e.Home.Z * 7.3f));
        bool dead = !e.Alive;
        float flash = e.HitFlash > 0f && !dead ? 0.6f : 0f;

        // ---- what the body is doing ----
        Matrix4x4 yawM = Matrix4x4.CreateRotationY(e.Yaw);
        Vector3 velL = Vector3.Transform(e.Vel, Matrix4x4.CreateRotationY(-e.Yaw));
        float speed = new Vector2(velL.X, velL.Z).Length();
        float moving = dead ? 0f : Math.Clamp(speed / 4.5f, 0f, 1f);
        Vector2 ldir = speed > 0.1f ? new Vector2(velL.X, velL.Z) / speed : Vector2.UnitY;
        float H = sp.Height, b = sp.Bulk;
        float stride = e.Anim * (type == 2 ? 6.5f : 8.5f) * (0.6f + 0.4f * moving);
        bool aware = e.Aware && !dead;
        float crouch = type == 1 && e.Charge > 0.02f ? Math.Clamp(e.Charge * 3f, 0f, 1f)
            : type == 0 && aware && moving < 0.2f && e.HasLos ? 0.35f : 0f;
        float flinch = dead ? 1f : Math.Clamp(e.HitFlash / 0.12f, 0f, 1f);
        float recoil = Math.Clamp(e.ShotFlash / 0.09f, 0f, 1f);
        float breathe = MathF.Sin(time * 1.7f + variant) * 0.008f;

        // Aim at the commander, in model space
        Vector3 toEye = Vector3.Transform(ex.Eye - new Vector3(0f, 0.2f, 0f) - e.Pos, Matrix4x4.CreateRotationY(-e.Yaw));
        float hip = 0.95f * H - crouch * 0.4f * H - MathF.Abs(MathF.Sin(stride)) * 0.05f * moving;
        float aimYaw = 0f, aimPitch = -0.55f;   // low ready
        if (aware)
        {
            aimYaw = Math.Clamp(MathF.Atan2(toEye.X, toEye.Z), -0.8f, 0.8f);
            aimPitch = Math.Clamp(MathF.Atan2(toEye.Y - (hip + 0.55f * H), new Vector2(toEye.X, toEye.Z).Length()), -0.9f, 0.9f);
        }
        else if (!dead) aimYaw = MathF.Sin(time * 0.4f + variant) * 0.35f;   // looking around

        // ---- skeleton (model space: feet at y = 0, facing +Z, trooper's right = -X) ----
        Vector3 U = Vector3.UnitY, F = Vector3.UnitZ;
        float pelvisYaw = MathF.Sin(stride) * 0.12f * moving + aimYaw * 0.3f;
        Vector3 rP = RotY(-Vector3.UnitX, pelvisYaw);
        Vector3 P = new(MathF.Sin(stride) * 0.025f * moving, hip, 0f);
        float lean = 0.07f + 0.12f * moving + 0.3f * crouch - 0.45f * flinch + (dead ? 0f : recoil * -0.06f);
        float torsoYaw = aimYaw * 0.8f;
        Vector3 S = RotY(new Vector3(0f, MathF.Cos(lean), MathF.Sin(lean)), torsoYaw);
        Vector3 rT = RotY(-Vector3.UnitX, torsoYaw);
        Vector3 fT = RotY(F, torsoYaw);
        Vector3 waist = P + new Vector3(0f, 0.1f + breathe, 0f);
        Vector3 neck = waist + S * sp.Spine * H;
        Vector3 shR = neck - S * 0.07f + rT * 0.21f * b, shL = neck - S * 0.07f - rT * 0.21f * b;

        Vector3 aim = new(MathF.Sin(aimYaw) * MathF.Cos(aimPitch), MathF.Sin(aimPitch), MathF.Cos(aimYaw) * MathF.Cos(aimPitch));
        Vector3 gz = Vector3.Normalize(aim + U * recoil * 0.12f);
        Vector3 gx = Vector3.Normalize(Vector3.Cross(U, gz));
        Vector3 gy = Vector3.Cross(gz, gx);
        Vector3 grip = type == 2
            ? shR + gz * 0.28f - gy * 0.3f - rT * 0.02f
            : shR + gz * 0.2f - gy * 0.09f - rT * 0.05f;
        grip -= gz * 0.07f * recoil;
        if (dead) grip = shR + new Vector3(0f, -0.35f, 0.25f);
        Vector3 fore = grip + gz * sp.GunFore - gy * 0.02f;

        Vector3 elR = Ik(shR, grip, sp.UpperArm * H, sp.Forearm * H, rT * 0.7f - U, out Vector3 handR);
        Vector3 elL = Ik(shL, fore, sp.UpperArm * H, sp.Forearm * H, -rT * 0.5f - U, out Vector3 handL);

        // Legs: planted walk cycle, a kneel for snipers on aim
        var legs = new (Vector3 hipJ, Vector3 knee, Vector3 ankle, float lift)[2];
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;   // 0 = right leg, 1 = left leg
            Vector3 hipJ = P + rP * s * 0.1f * b - new Vector3(0f, 0.06f, 0f);
            float ph = stride + (i == 0 ? 0f : MathF.PI);
            float swing = MathF.Sin(ph) * 0.38f * moving;
            float lift = MathF.Max(0f, MathF.Cos(ph)) * 0.17f * moving;
            Vector3 walk = new(hipJ.X + rP.X * s * 0.03f + ldir.X * swing, 0.09f + lift, hipJ.Z + ldir.Y * swing);
            Vector3 kneel = i == 0
                ? new Vector3(hipJ.X + rP.X * 0.05f, 0.1f, hipJ.Z - 0.42f)      // right knee down, foot behind
                : new Vector3(hipJ.X - rP.X * 0.04f, 0.09f, hipJ.Z + 0.42f);    // left foot forward
            if (type != 1) kneel = new Vector3(hipJ.X + rP.X * s * 0.08f, 0.09f, hipJ.Z + (i == 0 ? -0.22f : 0.25f));
            Vector3 target = Vector3.Lerp(walk, kneel, crouch);
            Vector3 knee = Ik(hipJ, target, sp.Thigh * H, sp.Shin * H, RotY(F, pelvisYaw) + rP * s * 0.15f, out Vector3 ankle);
            legs[i] = (hipJ, knee, ankle, lift);
        }

        // ---- body placement: death fall, then sink ----
        Matrix4x4 world = yawM * Matrix4x4.CreateTranslation(e.Pos);
        if (dead)
        {
            float t = e.DeadTime;
            float fall = Math.Clamp(t / 0.85f, 0f, 1f);
            fall *= fall;
            Matrix4x4 fallM = Matrix4x4.CreateTranslation(0f, 0f, 0.15f) * Matrix4x4.CreateRotationX(-fall * 1.42f) * Matrix4x4.CreateTranslation(0f, 0.16f * fall, -0.15f);
            float sink = MathF.Max(0f, t - 2.6f) * 0.5f;
            world = fallM * Matrix4x4.CreateTranslation(0f, -sink, 0f) * world;
        }

        Color prevTint = _objMat.Maps[0].Color;
        float tv = 0.88f + (variant % 7) * 0.035f;
        _objMat.Maps[0].Color = e.MissionTarget ? C(1.3f, 0.62f, 0.55f) : C(tv, 0.9f + (variant % 5) * 0.03f, tv * 0.97f);
        void Part(Mesh mesh, Matrix4x4 local) => DrawLit(mesh, _objMat, 0, Rl(local * world), 0f, flash);

        Part(m[0], BoneM(P, P + U, RotY(F, pelvisYaw)));
        Part(m[1], BoneM(waist, waist + S, fT));
        Vector3 headUp = Vector3.Normalize(S * 0.5f + U * 0.5f + (dead ? Vector3.Zero : -F * flinch * 0.3f));
        Vector3 look = dead ? fT : Vector3.Normalize(new Vector3(MathF.Sin(aimYaw), MathF.Sin(aimPitch) * 0.7f, MathF.Cos(aimYaw)));
        Part(m[type == 0 && variant % 2 == 1 ? 3 : 2], BoneM(neck, neck + headUp, look));
        Part(m[4], BoneM(shR, elR, -U + fT * 0.2f));
        Part(m[5], BoneM(elR, handR, gy));
        Part(m[4], BoneM(shL, elL, -U + fT * 0.2f));
        Part(m[5], BoneM(elL, handL, gy));
        foreach (var leg in legs)
        {
            Part(m[6], BoneM(leg.hipJ, leg.knee, RotY(F, pelvisYaw)));
            Part(m[7], BoneM(leg.knee, leg.ankle, RotY(F, pelvisYaw)));
            Vector3 toe = Vector3.Normalize(RotY(F, pelvisYaw * 0.5f) - U * leg.lift * 1.6f);
            Part(m[8], BoneM(leg.ankle, leg.ankle + Vector3.Normalize(U + toe * leg.lift * 0.8f), toe));
        }
        Part(m[9], BoneM(grip, grip + gy, gz));
        _objMat.Maps[0].Color = prevTint;

        // Muzzle (for the flash and the sniper's laser sight)
        Vector3 muzzle = Vector3.Transform(grip + gz * sp.BarrelLen + gy * (type == 1 ? 0.06f : 0.06f), world);
        _muzzles[e] = muzzle;
        if (recoil > 0f && !dead && !_shadowPass)
        {
            Vector3 dirW = Vector3.Normalize(Vector3.TransformNormal(gz, world));
            Raylib.BeginBlendMode(BlendMode.Additive);
            Rlgl.DisableDepthMask();
            float k = recoil * (type == 2 ? 1.4f : 1f);
            Raylib.DrawSphereEx(muzzle + dirW * 0.08f, 0.13f * k, 5, 7, new Color(255, 230, 150, 230));
            Raylib.DrawCylinderEx(muzzle, muzzle + dirW * 0.45f * k, 0.1f * k, 0f, 7, new Color(255, 170, 60, 160));
            Raylib.DrawSphereEx(muzzle, 0.35f * k, 5, 7, new Color(255, 140, 40, 50));
            Rlgl.DrawRenderBatchActive();
            Rlgl.EnableDepthMask();
            Raylib.EndBlendMode();
        }
    }
}
