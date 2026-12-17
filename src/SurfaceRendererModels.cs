using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Ground-mode models added with the factory and the cave: interior meshes (factory halls with machines, conveyors,
/// pipes and lamps; cave tunnels with displaced rock, stalactites, crystals and fungus), the factory building and the
/// cave arch on the surface, pickups, the new enemies (turret, spitter, stalker, swarmer, Brute mech, Kryll and
/// kryllings, and the raider / sniper / heavy troopers with walking limbs) and the extra weapon view models.
/// </summary>
public sealed partial class SurfaceRenderer
{
    private Mesh _factoryMesh, _caveMesh, _crateMesh, _cellMesh, _medMesh, _turretBaseMesh, _turretHeadMesh, _spitterMesh,
        _stalkerMesh, _swarmerMesh, _bruteMesh, _thargoidMesh, _thargonMesh,
        _limbMechMesh, _limbStalkerMesh, _scatterMesh, _plasmaMesh, _railMesh, _plasmaGlowMesh;

    private void BuildExtraModels(SurfaceExpedition ex)
    {
        _factoryMesh = Keep(BuildInterior(ex.Factory, ex.Biome, ex.Relics));
        _caveMesh = Keep(BuildInterior(ex.Cave, ex.Biome, ex.Relics));
        _crateMesh = Keep(BuildCrate());
        _cellMesh = Keep(BuildCell());
        _medMesh = Keep(BuildMedkit());
        _turretBaseMesh = Keep(BuildTurretBase());
        _turretHeadMesh = Keep(BuildTurretHead());
        _spitterMesh = Keep(BuildSpitter(_look.Creature));
        _stalkerMesh = Keep(BuildStalker());
        _swarmerMesh = Keep(BuildSwarmer(_look.Creature));
        _bruteMesh = Keep(BuildBrute());
        _thargoidMesh = Keep(BuildThargoid());
        _thargonMesh = Keep(BuildThargon());
        _limbMechMesh = Keep(BuildLimb(MeshBuilder.Col(0.30f, 0.31f, 0.33f)));
        _limbStalkerMesh = Keep(BuildLimb(MeshBuilder.Col(0.12f, 0.10f, 0.14f)));
        BuildHumanoidModels();
        BuildObjectiveModels();
        _scatterMesh = Keep(BuildScatter());
        _plasmaMesh = Keep(BuildPlasma());
        _plasmaGlowMesh = Keep(BuildPlasmaGlow());
        _railMesh = Keep(BuildRail());
    }

    // ---------------- interiors ----------------

    private static float H3(int x, int y, int z, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + s * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    /// <summary>Same displacement for every vertex at the same spot, so cave walls, floor and ceiling stay sealed.</summary>
    private static Vector3 CaveJitter(Vector3 p)
    {
        int x = (int)MathF.Round(p.X * 4f), y = (int)MathF.Round(p.Y * 4f), z = (int)MathF.Round(p.Z * 4f);
        return new Vector3(H3(x, y, z, 1) - 0.5f, (H3(x, y, z, 2) - 0.5f) * 0.3f, H3(x, y, z, 3) - 0.5f) * 1.1f;
    }

    private Mesh BuildInterior(SurfaceInterior it, int biome, List<SurfaceRelic> relics)
    {
        var mb = new MeshBuilder();
        bool factory = it.Kind == SurfaceZone.Factory;
        float cs = it.Cell;
        Vector3 rock = V(_look.Rock);
        Vector3 accent = V(_look.Accent);
        bool Solid(int i, int j) => !it.InGrid(i, j) || it.Cells[j * it.W + i] == 0;

        Vector3 Fl(int vi, int vj) { var p = new Vector3(vi * cs, it.FloorVertex(vi, vj), vj * cs); return factory ? p : p + CaveJitter(p) * 0.35f; }
        Vector3 Ce(int vi, int vj) { var p = new Vector3(vi * cs, it.CeilVertex(vi, vj), vj * cs); return factory ? p : p + CaveJitter(p) * 0.6f; }

        for (int j = 0; j < it.H; j++)
        for (int i = 0; i < it.W; i++)
        {
            if (Solid(i, j)) continue;
            float v = 0.92f + H3(i, j, 0, 7) * 0.16f;
            // Floor and ceiling
            Color floorC, ceilC;
            if (factory)
            {
                floorC = MeshBuilder.Col(0.30f * v, 0.31f * v, 0.33f * v);
                ceilC = MeshBuilder.Col(0.16f, 0.17f, 0.19f);
            }
            else
            {
                Vector3 fc = rock * (0.75f + H3(i, j, 1, 9) * 0.35f) + new Vector3(0.04f);
                floorC = MeshBuilder.Col(fc.X, fc.Y, fc.Z);
                Vector3 cc = rock * 0.6f;
                ceilC = MeshBuilder.Col(cc.X, cc.Y, cc.Z);
            }
            Vector3 f00 = Fl(i, j), f10 = Fl(i + 1, j), f01 = Fl(i, j + 1), f11 = Fl(i + 1, j + 1);
            Vector3 mid = new((i + 0.5f) * cs, it.FloorAt((i + 0.5f) * cs, (j + 0.5f) * cs), (j + 0.5f) * cs);
            mb.Tri(f00, f10, f11, floorC, mid - Vector3.UnitY * 3f);
            mb.Tri(f00, f11, f01, floorC, mid - Vector3.UnitY * 3f);
            Vector3 c00 = Ce(i, j), c10 = Ce(i + 1, j), c01 = Ce(i, j + 1), c11 = Ce(i + 1, j + 1);
            Vector3 cmid = mid with { Y = it.CeilAt(mid.X, mid.Z) };
            mb.Tri(c00, c10, c11, ceilC, cmid + Vector3.UnitY * 3f);
            mb.Tri(c00, c11, c01, ceilC, cmid + Vector3.UnitY * 3f);
            if (factory && (i + j) % 2 == 0)
                mb.Box(new Vector3(mid.X, cmid.Y - 0.25f, mid.Z), new Vector3(cs, 0.4f, 0.35f), 0f, MeshBuilder.Col(0.22f, 0.22f, 0.24f));

            // Walls toward solid neighbours
            for (int side = 0; side < 4; side++)
            {
                int ni = i + (side == 0 ? -1 : side == 1 ? 1 : 0), nj = j + (side == 2 ? -1 : side == 3 ? 1 : 0);
                if (!Solid(ni, nj)) continue;
                (int ai, int aj, int bi, int bj) = side switch
                {
                    0 => (i, j, i, j + 1),
                    1 => (i + 1, j, i + 1, j + 1),
                    2 => (i, j, i + 1, j),
                    _ => (i, j + 1, i + 1, j + 1)
                };
                Vector3 outward = new(ni - i, 0f, nj - j);   // into the rock / wall
                if (factory) AddFactoryWall(mb, it, ai, aj, bi, bj, outward, cs, i, j);
                else AddCaveWall(mb, it, ai, aj, bi, bj, outward, cs, rock);
            }
        }

        // Exit: a glowing doorway on the west wall
        Vector3 ex0 = it.ExitPos;
        float wallX = MathF.Floor(ex0.X / cs) * cs + 0.04f;
        if (factory)
        {
            Color frame = MeshBuilder.Col(0.75f, 0.6f, 0.1f), day = MeshBuilder.Col(0.85f, 0.95f, 1f, 0.15f);
            mb.Box(new Vector3(wallX + 0.1f, 1.8f, ex0.Z), new Vector3(0.12f, 3.6f, 3.2f), 0f, day);
            mb.Box(new Vector3(wallX + 0.2f, 3.75f, ex0.Z), new Vector3(0.3f, 0.3f, 3.8f), 0f, frame);
            foreach (float s in new[] { -1f, 1f })
                mb.Box(new Vector3(wallX + 0.2f, 1.9f, ex0.Z + s * 1.8f), new Vector3(0.3f, 3.8f, 0.3f), 0f, frame);
            mb.Box(new Vector3(wallX + 0.22f, 4.3f, ex0.Z), new Vector3(0.05f, 0.4f, 1.3f), 0f, MeshBuilder.Col(0.2f, 1f, 0.4f, 0.1f));
        }
        else
        {
            float fy = it.FloorAt(ex0.X, ex0.Z);
            mb.Box(new Vector3(wallX + 0.05f, fy + 1.6f, ex0.Z), new Vector3(0.1f, 3.2f, 3.6f), 0f, MeshBuilder.Col(0.9f, 0.95f, 1f, 0.05f));
        }

        // Relic pedestals in here
        foreach (var r in relics)
        {
            if (r.Zone != it.Kind) continue;
            Color stone = factory ? MeshBuilder.Col(0.25f, 0.26f, 0.3f) : MeshBuilder.Col(rock.X * 0.8f, rock.Y * 0.8f, rock.Z * 0.8f);
            Color glow = factory ? MeshBuilder.Col(1f, 0.45f, 0.15f, 0.4f) : MeshBuilder.Col(accent.X, accent.Y, accent.Z, 0.4f);
            mb.Cylinder(r.Pos - Vector3.UnitY * 0.3f, r.Pos + Vector3.UnitY * 0.5f, 1.4f, 1.1f, 10, stone);
            mb.Cylinder(r.Pos + Vector3.UnitY * 0.5f, r.Pos + Vector3.UnitY * 0.56f, 0.9f, 0.9f, 10, glow);
            if (factory)
                for (int k = 0; k < 4; k++)
                {
                    float a = k * MathF.Tau / 4f + 0.785f;
                    Vector3 p = r.Pos + new Vector3(MathF.Cos(a) * 2.2f, 0f, MathF.Sin(a) * 2.2f);
                    mb.Cylinder(p, p + Vector3.UnitY * 4.5f, 0.22f, 0.18f, 8, MeshBuilder.Col(0.3f, 0.3f, 0.33f));
                    mb.Cylinder(p + Vector3.UnitY * 2.2f, p + Vector3.UnitY * 2.6f, 0.26f, 0.26f, 8, glow);
                }
        }

        foreach (var p in it.Props) AddInteriorProp(mb, p, it, biome, rock, accent);
        return mb.Upload();
    }

    private static void AddFactoryWall(MeshBuilder mb, SurfaceInterior it, int ai, int aj, int bi, int bj, Vector3 outward, float cs, int ci, int cj)
    {
        Vector3 a = new(ai * cs, 0f, aj * cs), b = new(bi * cs, 0f, bj * cs);
        float top = it.CeilVertex(ai, aj);
        Vector3 inside = (a + b) * 0.5f + outward * 2f;
        void Band(float y0, float y1, Color c, float inset = 0f)
        {
            Vector3 o = -outward * inset;
            mb.Quad(a + o + Vector3.UnitY * y0, b + o + Vector3.UnitY * y0, b + o + Vector3.UnitY * y1, a + o + Vector3.UnitY * y1, c, inside + Vector3.UnitY * (y0 + y1) * 0.5f);
        }
        float v = 0.9f + H3(ai, aj, bi + bj, 3) * 0.2f;
        Band(0f, 1.1f, MeshBuilder.Col(0.17f, 0.18f, 0.2f));
        Band(1.1f, 1.35f, ((ai + aj) & 1) == 0 ? MeshBuilder.Col(0.85f, 0.65f, 0.08f) : MeshBuilder.Col(0.12f, 0.12f, 0.12f));
        Band(1.35f, 3.9f, MeshBuilder.Col(0.40f * v, 0.42f * v, 0.46f * v));
        Band(3.9f, 4.0f, MeshBuilder.Col(0.3f, 0.85f, 1f, 0.2f), 0.02f);
        Band(4.0f, top, MeshBuilder.Col(0.26f, 0.27f, 0.30f));
        // Wall ribs at cell corners
        Vector3 side = Vector3.Normalize(b - a);
        mb.Box(Matrix4x4.CreateScale(0.35f, top, 0.35f) * Matrix4x4.CreateTranslation(a + Vector3.UnitY * top * 0.5f - outward * 0.1f + side * 0.0f), MeshBuilder.Col(0.24f, 0.25f, 0.28f));
        if (H3(ci, cj, ai, 11) < 0.18f)
        {
            // Wall terminal with a glowing screen
            Vector3 c = (a + b) * 0.5f - outward * 0.2f;
            float yaw = MathF.Atan2(outward.X, outward.Z);
            mb.Box(c + Vector3.UnitY * 1.6f, new Vector3(1.4f, 1.2f, 0.4f), yaw, MeshBuilder.Col(0.2f, 0.21f, 0.24f));
            mb.Box(c - outward * 0.21f + Vector3.UnitY * 1.7f, new Vector3(1.0f, 0.65f, 0.02f), yaw, H3(ci, cj, 5, 2) < 0.5f ? MeshBuilder.Col(0.2f, 1f, 0.6f, 0.25f) : MeshBuilder.Col(1f, 0.55f, 0.2f, 0.25f));
        }
    }

    private static void AddCaveWall(MeshBuilder mb, SurfaceInterior it, int ai, int aj, int bi, int bj, Vector3 outward, float cs, Vector3 rock)
    {
        const int rows = 4;
        Vector3 a = new(ai * cs, 0f, aj * cs), b = new(bi * cs, 0f, bj * cs);
        float fa = it.FloorVertex(ai, aj), fb = it.FloorVertex(bi, bj), ca = it.CeilVertex(ai, aj), cb = it.CeilVertex(bi, bj);
        Vector3 P(int col, int row)
        {
            Vector3 basePt = col == 0 ? a : b;
            float y0 = col == 0 ? fa : fb, y1 = col == 0 ? ca : cb;
            Vector3 p = basePt with { Y = y0 + (y1 - y0) * row / rows };
            float bulge = row == 0 || row == rows ? 0f : MathF.Sin(MathF.PI * row / rows) * 0.25f;
            return p + CaveJitter(p) * (row == 0 ? 0.35f : row == rows ? 0.6f : 1f) - outward * bulge;
        }
        Vector3 inside0 = (a + b) * 0.5f + outward * 3f;
        for (int r = 0; r < rows; r++)
        {
            float k = 0.65f + 0.25f * (r / (float)rows) + H3(ai, aj, r, 5) * 0.2f;
            Vector3 c = rock * k;
            Color col = MeshBuilder.Col(c.X, c.Y, c.Z);
            Vector3 p00 = P(0, r), p10 = P(1, r), p01 = P(0, r + 1), p11 = P(1, r + 1);
            Vector3 inside = inside0 with { Y = (p00.Y + p11.Y) * 0.5f };
            mb.Tri(p00, p10, p11, col, inside);
            mb.Tri(p00, p11, p01, col, inside);
        }
    }

    private static void AddInteriorProp(MeshBuilder mb, InteriorProp p, SurfaceInterior it, int biome, Vector3 rock, Vector3 accent)
    {
        var r = new Random(p.Variant + 17);
        Vector3 up = Vector3.UnitY;
        Color steel = MeshBuilder.Col(0.28f, 0.30f, 0.33f), dark = MeshBuilder.Col(0.13f, 0.14f, 0.16f), warn = MeshBuilder.Col(0.85f, 0.62f, 0.1f);
        switch (p.Kind)
        {
            case 0:
            {
                // Machine block: housing, control screen, vents, pipes on top
                Vector3 s = p.Size;
                float hgt = s.Y;
                mb.Box(p.Pos + up * hgt * 0.5f, new Vector3(s.X, hgt, s.Z), 0f, steel, dark);
                mb.Box(p.Pos + up * 0.15f, new Vector3(s.X + 0.2f, 0.3f, s.Z + 0.2f), 0f, warn);
                Color screen = r.Next(3) switch { 0 => MeshBuilder.Col(0.2f, 1f, 0.5f, 0.2f), 1 => MeshBuilder.Col(1f, 0.4f, 0.15f, 0.2f), _ => MeshBuilder.Col(0.3f, 0.7f, 1f, 0.2f) };
                foreach (float sx in new[] { -1f, 1f })
                {
                    mb.Box(p.Pos + new Vector3(sx * (s.X * 0.5f + 0.01f), hgt * 0.6f, 0f), new Vector3(0.02f, 0.5f, s.Z * 0.5f), 0f, screen);
                    mb.Box(p.Pos + new Vector3(0f, hgt * 0.4f, sx * (s.Z * 0.5f + 0.01f)), new Vector3(s.X * 0.6f, 0.9f, 0.02f), 0f, dark);
                }
                mb.Cylinder(p.Pos + new Vector3(-s.X * 0.25f, hgt, 0f), p.Pos + new Vector3(-s.X * 0.25f, hgt + 1.0f, 0f), 0.35f, 0.3f, 10, steel);
                mb.Cylinder(p.Pos + new Vector3(s.X * 0.2f, hgt, s.Z * 0.2f), p.Pos + new Vector3(s.X * 0.2f, 6.5f, s.Z * 0.2f), 0.14f, 0.14f, 6, dark, caps: false);
                break;
            }
            case 8:
            {
                // Chemical vat with a glowing band
                Vector3 s = p.Size;
                float rad = MathF.Min(s.X, s.Z) * 0.45f;
                Color liquid = r.Next(2) == 0 ? MeshBuilder.Col(0.3f, 1f, 0.3f, 0.3f) : MeshBuilder.Col(1f, 0.6f, 0.15f, 0.3f);
                mb.Cylinder(p.Pos, p.Pos + up * s.Y, rad, rad, 16, steel);
                mb.Cylinder(p.Pos + up * s.Y * 0.45f, p.Pos + up * s.Y * 0.7f, rad + 0.03f, rad + 0.03f, 16, liquid, caps: false);
                mb.Cylinder(p.Pos + up * s.Y, p.Pos + up * (s.Y + 0.4f), rad, rad * 0.5f, 16, dark);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * MathF.Tau / 4f;
                    mb.Box(p.Pos + new Vector3(MathF.Cos(a) * rad, s.Y * 0.5f, MathF.Sin(a) * rad), new Vector3(0.15f, s.Y, 0.15f), -a, dark);
                }
                break;
            }
            case 1:
            {
                // Conveyor along x
                Vector3 s = p.Size;
                Vector3 c = p.Pos + up * 0.75f;
                mb.Box(c, new Vector3(s.X, 0.2f, s.Z), 0f, steel, MeshBuilder.Col(0.08f, 0.08f, 0.09f));
                mb.Box(c + new Vector3(0f, 0.12f, s.Z * 0.5f), new Vector3(s.X, 0.12f, 0.08f), 0f, warn);
                mb.Box(c + new Vector3(0f, 0.12f, -s.Z * 0.5f), new Vector3(s.X, 0.12f, 0.08f), 0f, warn);
                int legs = Math.Max(2, (int)(s.X / 2.5f));
                for (int k = 0; k <= legs; k++)
                {
                    float x = -s.X * 0.5f + s.X * k / legs;
                    foreach (float sz in new[] { -1f, 1f })
                        mb.Box(p.Pos + new Vector3(x, 0.35f, sz * s.Z * 0.4f), new Vector3(0.12f, 0.7f, 0.12f), 0f, dark);
                }
                for (int k = 0; k < (int)(s.X / 3f); k++)
                {
                    float x = -s.X * 0.5f + 1.5f + k * 3f;
                    mb.Box(c + new Vector3(x, 0.4f, 0f), new Vector3(0.7f + r.NextSingle() * 0.4f, 0.5f, 0.7f), r.NextSingle(), MeshBuilder.Col(0.45f, 0.36f, 0.22f));
                }
                break;
            }
            case 2:
                mb.Cylinder(p.Pos, p.Size, 0.2f, 0.2f, 8, MeshBuilder.Col(0.36f, 0.28f, 0.2f), caps: false);
                mb.Cylinder(p.Pos + new Vector3(0f, 0.32f, 0f), p.Size + new Vector3(0f, 0.32f, 0f), 0.1f, 0.1f, 6, MeshBuilder.Col(0.2f, 0.35f, 0.45f), caps: false);
                break;
            case 9:
            {
                Color glow = p.Variant == 1 ? MeshBuilder.Col(1f, 0.55f, 0.25f, 0f) : MeshBuilder.Col(0.95f, 0.97f, 1f, 0f);
                mb.Box(p.Pos + up * 0.12f, new Vector3(p.Size.X + 0.2f, 0.22f, p.Size.Z + 0.2f), 0f, dark);
                mb.Box(p.Pos, new Vector3(p.Size.X, 0.05f, p.Size.Z), 0f, glow);
                mb.Cylinder(p.Pos + new Vector3(-p.Size.X * 0.4f, 0.2f, 0f), p.Pos + new Vector3(-p.Size.X * 0.4f, 1.2f, 0f), 0.02f, 0.02f, 4, dark, caps: false);
                mb.Cylinder(p.Pos + new Vector3(p.Size.X * 0.4f, 0.2f, 0f), p.Pos + new Vector3(p.Size.X * 0.4f, 1.2f, 0f), 0.02f, 0.02f, 4, dark, caps: false);
                break;
            }
            case 3:
            case 4:
            {
                Vector3 dir = p.Kind == 3 ? -up : up;
                Vector3 c = rock * (0.7f + r.NextSingle() * 0.25f);
                Color col = MeshBuilder.Col(c.X, c.Y, c.Z), tip = MeshBuilder.Col(c.X * 1.25f, c.Y * 1.25f, c.Z * 1.25f);
                Vector3 b0 = p.Pos - dir * 0.3f;
                mb.Cylinder(b0, b0 + dir * (p.Size.Y * 0.55f), p.Size.X, p.Size.X * 0.55f, 7, col);
                mb.Cylinder(b0 + dir * (p.Size.Y * 0.55f), b0 + dir * p.Size.Y, p.Size.X * 0.55f, 0f, 7, col, tipCol: tip);
                break;
            }
            case 5:
            {
                Vector3 g = biome switch { 3 => new(0.45f, 0.85f, 1f), 4 => new(1f, 0.45f, 0.1f), 5 => new(0.8f, 0.35f, 1f), 2 => new(1f, 0.75f, 0.3f), _ => new(0.35f, 1f, 0.6f) };
                Color glow = MeshBuilder.Col(g.X, g.Y, g.Z, 0.35f), core = MeshBuilder.Col(g.X, g.Y, g.Z, 0.7f);
                int n = 4 + r.Next(4);
                for (int k = 0; k < n; k++)
                {
                    float a = r.NextSingle() * MathF.Tau, tilt = 0.15f + r.NextSingle() * 0.5f;
                    float len = p.Size.Y * (0.5f + r.NextSingle() * 0.7f);
                    Vector3 d = Vector3.Normalize(new Vector3(MathF.Cos(a) * tilt, 1f, MathF.Sin(a) * tilt));
                    Vector3 b0 = p.Pos + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r.NextSingle() * 0.3f - up * 0.1f;
                    float rad = 0.08f + r.NextSingle() * 0.12f;
                    mb.Cylinder(b0, b0 + d * len * 0.8f, rad, rad, 6, k % 2 == 0 ? glow : core);
                    mb.Cylinder(b0 + d * len * 0.8f, b0 + d * len, rad, 0f, 6, core);
                }
                break;
            }
            case 6:
            {
                Color stem = MeshBuilder.Col(0.75f, 0.72f, 0.62f);
                Vector3 cap = biome == 5 ? new(0.6f, 0.3f, 0.95f) : new(0.3f, 0.85f, 0.75f);
                float hgt = p.Size.Y;
                mb.Cylinder(p.Pos - up * 0.05f, p.Pos + up * hgt, p.Size.X * 0.35f, p.Size.X * 0.25f, 6, stem);
                mb.Sphere(p.Pos + up * hgt, new Vector3(p.Size.X, p.Size.X * 0.45f, p.Size.X), 3, 8, MeshBuilder.Col(cap.X, cap.Y, cap.Z, 0.45f));
                break;
            }
            case 7:
                for (int k = 0; k < 3; k++)
                    mb.Box(p.Pos + new Vector3((k - 1) * 0.9f, 0.4f + (k == 1 ? 0.8f : 0f), 0f), new Vector3(0.8f, 0.8f, 0.8f), r.NextSingle() * 0.3f, MeshBuilder.Col(0.45f, 0.36f, 0.22f));
                break;
        }
    }

    // ---------------- surface entrances ----------------

    private void AddFactoryBuilding(MeshBuilder mb, SurfaceProp p, List<(Vector3 c, float r)> sh)
    {
        Vector3 f = new(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw)), s = new(f.Z, 0f, -f.X), up = Vector3.UnitY;
        Matrix4x4 rot = Matrix4x4.CreateRotationY(p.Yaw);
        Vector3 W(float x, float y, float z) => p.Pos + s * x + up * y + f * z;
        Color wall = MeshBuilder.Col(0.42f, 0.43f, 0.46f), roof = MeshBuilder.Col(0.26f, 0.27f, 0.30f), dark = MeshBuilder.Col(0.15f, 0.16f, 0.18f);
        Color warn = MeshBuilder.Col(0.85f, 0.62f, 0.1f), rust = MeshBuilder.Col(0.42f, 0.27f, 0.17f);
        Color lamp = MeshBuilder.Col(1f, 0.85f, 0.5f, 0f), glowG = MeshBuilder.Col(0.3f, 1f, 0.5f, 0.15f);
        void Bx(Vector3 c, Vector3 size, Color col, Color? top = null) => mb.Box(Matrix4x4.CreateScale(size) * rot * Matrix4x4.CreateTranslation(c), col, top);

        Bx(W(0f, -1f, 0f), new Vector3(28f, 2f, 20f), dark);                // foundation
        Bx(W(0f, 5.5f, 0f), new Vector3(26f, 11f, 18f), wall, roof);       // main hall
        Bx(W(0f, 11.4f, 0f), new Vector3(26.6f, 0.8f, 18.6f), roof);       // roof lip
        // Sawtooth roof
        for (int k = 0; k < 4; k++)
        {
            float x = -9.75f + k * 6.5f;
            Bx(W(x, 12.6f, -2f), new Vector3(5.8f, 1.6f, 12f), roof);
            Bx(W(x, 12.6f, 4.05f), new Vector3(5.8f, 1.2f, 0.1f), MeshBuilder.Col(0.4f, 0.7f, 0.9f, 0.5f));
        }
        // Wall ribs and a rust stripe
        for (int k = -6; k <= 6; k++)
        {
            Bx(W(k * 2.1f, 5.5f, 9.08f), new Vector3(0.35f, 11f, 0.25f), roof);
            Bx(W(k * 2.1f, 5.5f, -9.08f), new Vector3(0.35f, 11f, 0.25f), roof);
        }
        Bx(W(0f, 1.2f, 9.06f), new Vector3(26f, 0.6f, 0.2f), warn);
        Bx(W(0f, 8.5f, -9.1f), new Vector3(20f, 1.4f, 0.2f), rust);
        // Big door with a lit frame (front, facing the pad)
        Bx(W(0f, 3.2f, 9.12f), new Vector3(7f, 6.4f, 0.25f), dark);
        Bx(W(0f, 2.6f, 9.2f), new Vector3(5.8f, 5.2f, 0.1f), MeshBuilder.Col(0.08f, 0.09f, 0.1f));
        Bx(W(0f, 6.6f, 9.3f), new Vector3(7.4f, 0.3f, 0.3f), warn);
        Bx(W(-3.6f, 3.2f, 9.3f), new Vector3(0.3f, 6.4f, 0.3f), warn);
        Bx(W(3.6f, 3.2f, 9.3f), new Vector3(0.3f, 6.4f, 0.3f), warn);
        Bx(W(0f, 7.3f, 9.35f), new Vector3(2.4f, 0.6f, 0.1f), glowG);
        Bx(W(-4.6f, 5.6f, 9.4f), new Vector3(0.5f, 0.3f, 0.5f), lamp);
        Bx(W(4.6f, 5.6f, 9.4f), new Vector3(0.5f, 0.3f, 0.5f), lamp);
        // Chimneys, tanks, a gantry
        foreach (float x in new[] { -9f, -5.5f })
        {
            mb.Cylinder(W(x, 11f, -5f), W(x, 22f, -5f), 1.1f, 0.85f, 12, rust);
            mb.Cylinder(W(x, 21.4f, -5f), W(x, 22.1f, -5f), 1.0f, 1.0f, 12, warn);
            sh.Add((W(x, 16f, -5f), 1.2f));
        }
        foreach (float x in new[] { 15.5f, 18.6f })
        {
            mb.Cylinder(W(x, 0f, -3f), W(x, 6f, -3f), 1.4f, 1.4f, 14, wall);
            mb.Sphere(W(x, 6f, -3f), new Vector3(1.4f, 0.8f, 1.4f), 4, 14, wall);
            mb.Cylinder(W(x, 4f, -3f), W(13f, 4f, -3f), 0.25f, 0.25f, 8, rust);
            sh.Add((W(x, 3f, -3f), 1.6f));
        }
        Bx(W(-15f, 2.5f, 3f), new Vector3(4f, 5f, 6f), roof, dark);
        Bx(W(-15f, 5.2f, 3f), new Vector3(0.6f, 0.4f, 0.6f), lamp);
        for (float x = -12f; x <= 12f; x += 4f)
            for (float z = -8f; z <= 8f; z += 4f) sh.Add((W(x, 6f, z), 3.2f));
    }

    private void AddCaveArch(MeshBuilder mb, SurfaceProp p, List<(Vector3 c, float r)> sh)
    {
        Vector3 f = new(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw)), s = new(f.Z, 0f, -f.X), up = Vector3.UnitY;
        Vector3 W(float x, float y, float z) => p.Pos + s * x + up * y + f * z;
        Vector3 rc = V(_look.Rock);
        Func<Vector3, Color> shade = n =>
        {
            float k = 0.7f + 0.3f * MathF.Max(0f, n.Y);
            return MeshBuilder.Col(rc.X * k, rc.Y * k, rc.Z * k);
        };
        // Black throat, framed by two boulders and a lintel slab, with the hillside behind
        mb.Box(Matrix4x4.CreateScale(6.5f, 6f, 0.2f) * Matrix4x4.CreateRotationY(p.Yaw) * Matrix4x4.CreateTranslation(W(0f, 2.8f, -3.6f)), MeshBuilder.Col(0.01f, 0.01f, 0.012f));
        mb.Sphere(W(-4.5f, 2.6f, -2.5f), new Vector3(2.6f, 3.6f, 2.8f), 5, 9, Color.White, 0.35f, 11, flat: true, shade: shade);
        mb.Sphere(W(4.5f, 2.4f, -2.5f), new Vector3(2.5f, 3.4f, 2.8f), 5, 9, Color.White, 0.35f, 12, flat: true, shade: shade);
        mb.Sphere(W(0f, 6.4f, -2.8f), new Vector3(6.6f, 1.9f, 3.2f), 4, 10, Color.White, 0.3f, 13, flat: true, shade: shade);
        mb.Sphere(W(0f, 4f, -7f), new Vector3(9f, 6f, 4f), 5, 10, Color.White, 0.3f, 14, flat: true, shade: shade);
        // Warning beacon and a supply crate left by someone who never came back
        mb.Cylinder(W(5.5f, 0f, 2f), W(5.5f, 2.2f, 2f), 0.08f, 0.06f, 6, MeshBuilder.Col(0.3f, 0.3f, 0.32f));
        mb.Sphere(W(5.5f, 2.3f, 2f), new Vector3(0.16f), 3, 6, MeshBuilder.Col(1f, 0.6f, 0.15f, 0f));
        mb.Box(W(-5.2f, 0.4f, 1.8f), new Vector3(1.1f, 0.8f, 0.8f), p.Yaw + 0.3f, MeshBuilder.Col(0.45f, 0.36f, 0.22f));
        sh.Add((W(-4.5f, 2.5f, -2.5f), 2.6f));
        sh.Add((W(4.5f, 2.5f, -2.5f), 2.6f));
        sh.Add((W(0f, 6f, -3f), 3.5f));
    }

    // ---------------- pickups ----------------

    private static Mesh BuildCrate()
    {
        var mb = new MeshBuilder();
        Color olive = MeshBuilder.Col(0.30f, 0.34f, 0.2f), dark = MeshBuilder.Col(0.14f, 0.15f, 0.12f), glow = MeshBuilder.Col(0.5f, 1f, 0.4f, 0.4f);
        mb.Box(new Vector3(0f, 0.35f, 0f), new Vector3(1.1f, 0.7f, 0.7f), 0f, olive, dark);
        mb.Box(new Vector3(0f, 0.35f, 0f), new Vector3(1.14f, 0.1f, 0.74f), 0f, dark);
        mb.Box(new Vector3(0.36f, 0.5f, 0.36f), new Vector3(0.18f, 0.12f, 0.02f), 0f, glow);
        mb.Box(new Vector3(-0.36f, 0.5f, -0.36f), new Vector3(0.18f, 0.12f, 0.02f), 0f, glow);
        foreach (float x in new[] { -0.45f, 0.45f }) mb.Box(new Vector3(x, 0.35f, 0f), new Vector3(0.08f, 0.74f, 0.74f), 0f, dark);
        return mb.Upload();
    }

    private static Mesh BuildCell()
    {
        var mb = new MeshBuilder();
        Color shell = MeshBuilder.Col(0.32f, 0.34f, 0.38f), glow = MeshBuilder.Col(0.4f, 0.9f, 1f, 0.2f);
        mb.Cylinder(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.1f, 0f), 0.2f, 0.2f, 10, shell);
        mb.Cylinder(new Vector3(0f, 0.1f, 0f), new Vector3(0f, 0.45f, 0f), 0.15f, 0.15f, 10, glow);
        mb.Cylinder(new Vector3(0f, 0.45f, 0f), new Vector3(0f, 0.55f, 0f), 0.2f, 0.17f, 10, shell);
        return mb.Upload();
    }

    private static Mesh BuildMedkit()
    {
        var mb = new MeshBuilder();
        Color white = MeshBuilder.Col(0.9f, 0.92f, 0.9f), red = MeshBuilder.Col(1f, 0.15f, 0.12f, 0.35f);
        mb.Box(new Vector3(0f, 0.25f, 0f), new Vector3(0.8f, 0.5f, 0.55f), 0f, white);
        foreach (float z in new[] { -0.28f, 0.28f })
        {
            mb.Box(new Vector3(0f, 0.25f, z), new Vector3(0.36f, 0.1f, 0.02f), 0f, red);
            mb.Box(new Vector3(0f, 0.25f, z), new Vector3(0.1f, 0.36f, 0.02f), 0f, red);
        }
        mb.Box(new Vector3(0f, 0.53f, 0f), new Vector3(0.3f, 0.06f, 0.08f), 0f, MeshBuilder.Col(0.2f, 0.2f, 0.2f));
        return mb.Upload();
    }

    // ---------------- enemies ----------------

    private static Mesh BuildTurretBase()
    {
        var mb = new MeshBuilder();
        Color steel = MeshBuilder.Col(0.3f, 0.31f, 0.34f), dark = MeshBuilder.Col(0.13f, 0.14f, 0.16f), warn = MeshBuilder.Col(0.85f, 0.62f, 0.1f);
        for (int k = 0; k < 3; k++)
        {
            float a = k * MathF.Tau / 3f;
            mb.Cylinder(new Vector3(0f, 0.9f, 0f), new Vector3(MathF.Cos(a) * 1.3f, 0f, MathF.Sin(a) * 1.3f), 0.12f, 0.09f, 6, dark);
            mb.Box(new Vector3(MathF.Cos(a) * 1.3f, 0.06f, MathF.Sin(a) * 1.3f), new Vector3(0.4f, 0.12f, 0.4f), -a, steel);
        }
        mb.Cylinder(new Vector3(0f, 0.6f, 0f), new Vector3(0f, 1.3f, 0f), 0.45f, 0.38f, 12, steel);
        mb.Cylinder(new Vector3(0f, 1.0f, 0f), new Vector3(0f, 1.1f, 0f), 0.47f, 0.47f, 12, warn);
        return mb.Upload();
    }

    private static Mesh BuildTurretHead()
    {
        var mb = new MeshBuilder();
        Color steel = MeshBuilder.Col(0.36f, 0.37f, 0.40f), dark = MeshBuilder.Col(0.13f, 0.14f, 0.16f);
        mb.Sphere(new Vector3(0f, 1.65f, 0f), new Vector3(0.62f, 0.45f, 0.7f), 5, 10, Color.White,
            shade: n => n.Y > 0.4f ? MeshBuilder.Col(0.42f, 0.43f, 0.46f) : MeshBuilder.Col(0.28f, 0.29f, 0.32f));
        foreach (float s in new[] { -0.2f, 0.2f })
        {
            mb.Cylinder(new Vector3(s, 1.62f, 0.4f), new Vector3(s, 1.62f, 1.35f), 0.09f, 0.08f, 8, dark);
            mb.Cylinder(new Vector3(s, 1.62f, 1.2f), new Vector3(s, 1.62f, 1.38f), 0.13f, 0.13f, 8, steel);
        }
        mb.Box(new Vector3(0f, 1.95f, 0.1f), new Vector3(0.5f, 0.18f, 0.5f), 0f, dark, steel);
        mb.Sphere(new Vector3(0f, 1.8f, 0.6f), new Vector3(0.12f), 3, 8, MeshBuilder.Col(1f, 0.2f, 0.1f, 0.05f));
        mb.Box(new Vector3(0.45f, 1.7f, -0.25f), new Vector3(0.25f, 0.4f, 0.5f), 0f, steel, dark);
        return mb.Upload();
    }

    private static Mesh BuildSpitter(Color creature)
    {
        var mb = new MeshBuilder();
        Vector3 cc = V(creature);
        Color sacGlow = MeshBuilder.Col(0.55f, 1f, 0.25f, 0.45f), bone = MeshBuilder.Col(0.85f, 0.8f, 0.66f);
        Func<Vector3, Color> skin = n =>
        {
            Vector3 v = cc * (0.6f + 0.5f * MathF.Max(0f, n.Y)) + new Vector3(0.05f, 0.08f, 0f);
            return MeshBuilder.Col(v.X, v.Y, v.Z);
        };
        mb.Sphere(new Vector3(0f, 1.0f, 0f), new Vector3(0.7f, 0.6f, 0.85f), 6, 12, Color.White, shade: skin);
        mb.Sphere(new Vector3(0f, 1.35f, -0.55f), new Vector3(0.62f, 0.62f, 0.62f), 6, 12, sacGlow);
        mb.Sphere(new Vector3(0f, 1.25f, 0.8f), new Vector3(0.35f, 0.32f, 0.4f), 5, 10, Color.White, shade: skin);
        mb.Cylinder(new Vector3(0f, 1.25f, 1.05f), new Vector3(0f, 1.3f, 1.35f), 0.2f, 0.12f, 8, sacGlow);
        foreach (float s in new[] { -1f, 1f })
        {
            mb.Sphere(new Vector3(s * 0.18f, 1.45f, 0.95f), new Vector3(0.06f), 2, 5, MeshBuilder.Col(1f, 0.9f, 0.2f, 0.05f));
            mb.Cylinder(new Vector3(s * 0.3f, 1.55f, 0.1f), new Vector3(s * 0.45f, 1.95f, -0.2f), 0.06f, 0f, 5, bone);
        }
        return mb.Upload();
    }

    private static Mesh BuildStalker()
    {
        var mb = new MeshBuilder();
        Color hide = MeshBuilder.Col(0.16f, 0.13f, 0.2f), plate = MeshBuilder.Col(0.28f, 0.22f, 0.34f), eye = MeshBuilder.Col(0.8f, 0.3f, 1f, 0.05f);
        Color blade = MeshBuilder.Col(0.75f, 0.72f, 0.8f);
        // Hunched torso leaning forward, long head, arm blades (legs are drawn as segments)
        mb.Sphere(new Vector3(0f, 1.45f, 0.1f), new Vector3(0.35f, 0.42f, 0.5f), 5, 10, hide, rot: Matrix4x4.CreateRotationX(0.5f));
        mb.Sphere(new Vector3(0f, 1.62f, 0.05f), new Vector3(0.3f, 0.2f, 0.42f), 4, 8, plate, rot: Matrix4x4.CreateRotationX(0.5f));
        mb.Sphere(new Vector3(0f, 1.62f, 0.72f), new Vector3(0.17f, 0.16f, 0.36f), 4, 8, plate);
        foreach (float s in new[] { -1f, 1f })
        {
            mb.Sphere(new Vector3(s * 0.09f, 1.66f, 0.98f), new Vector3(0.04f), 2, 5, eye);
            mb.Cylinder(new Vector3(s * 0.33f, 1.55f, 0.35f), new Vector3(s * 0.45f, 1.2f, 0.75f), 0.07f, 0.05f, 5, hide);
            mb.Cylinder(new Vector3(s * 0.45f, 1.2f, 0.75f), new Vector3(s * 0.38f, 1.0f, 1.5f), 0.06f, 0.0f, 4, blade);
        }
        mb.Cylinder(new Vector3(0f, 1.25f, -0.35f), new Vector3(0f, 0.85f, -1.3f), 0.12f, 0.02f, 6, hide);
        return mb.Upload();
    }

    private static Mesh BuildSwarmer(Color creature)
    {
        var mb = new MeshBuilder();
        Vector3 cc = V(creature) * 0.7f;
        Color body = MeshBuilder.Col(cc.X, cc.Y, cc.Z), leg = MeshBuilder.Col(0.1f, 0.09f, 0.08f), glow = MeshBuilder.Col(1f, 0.35f, 0.15f, 0.2f);
        mb.Sphere(new Vector3(0f, 0.3f, -0.05f), new Vector3(0.28f, 0.2f, 0.34f), 4, 8, body);
        mb.Sphere(new Vector3(0f, 0.3f, 0.3f), new Vector3(0.14f, 0.12f, 0.12f), 3, 6, body);
        mb.Sphere(new Vector3(0f, 0.42f, -0.12f), new Vector3(0.15f, 0.08f, 0.18f), 3, 6, glow);
        for (int i = 0; i < 3; i++)
            foreach (float s in new[] { -1f, 1f })
            {
                float z = 0.12f - i * 0.15f;
                Vector3 knee = new(s * 0.42f, 0.45f, z + 0.05f), foot = new(s * 0.6f, 0f, z + 0.1f);
                mb.Cylinder(new Vector3(s * 0.15f, 0.3f, z), knee, 0.03f, 0.025f, 4, leg);
                mb.Cylinder(knee, foot, 0.025f, 0.01f, 4, leg);
            }
        foreach (float s in new[] { -1f, 1f })
            mb.Cylinder(new Vector3(s * 0.06f, 0.28f, 0.4f), new Vector3(s * 0.12f, 0.2f, 0.55f), 0.03f, 0f, 4, MeshBuilder.Col(0.85f, 0.8f, 0.66f));
        return mb.Upload();
    }

    private static Mesh BuildBrute()
    {
        var mb = new MeshBuilder();
        Color hull = MeshBuilder.Col(0.34f, 0.33f, 0.30f), dark = MeshBuilder.Col(0.14f, 0.14f, 0.15f), warn = MeshBuilder.Col(0.85f, 0.55f, 0.1f);
        Color glass = MeshBuilder.Col(1f, 0.35f, 0.1f, 0.3f);
        // Torso on top of the hips (legs are drawn as segments from y = 2.3)
        mb.Box(new Vector3(0f, 2.45f, 0f), new Vector3(1.6f, 0.5f, 1.2f), 0f, dark);
        mb.Box(Matrix4x4.CreateScale(2.6f, 1.7f, 2.2f) * Matrix4x4.CreateRotationX(-0.08f) * Matrix4x4.CreateTranslation(0f, 3.4f, 0.1f), hull, MeshBuilder.Col(0.4f, 0.39f, 0.36f));
        mb.Box(new Vector3(0f, 3.5f, 1.25f), new Vector3(1.4f, 0.5f, 0.15f), 0f, glass);
        mb.Box(new Vector3(0f, 2.75f, 1.2f), new Vector3(2.2f, 0.25f, 0.1f), 0f, warn);
        foreach (float s in new[] { -1f, 1f })
        {
            // Rocket pods with launch tubes
            mb.Box(new Vector3(s * 1.5f, 4.1f, 0.1f), new Vector3(0.9f, 0.9f, 1.4f), 0f, hull, dark);
            for (int k = 0; k < 4; k++)
                mb.Cylinder(new Vector3(s * 1.5f + ((k & 1) - 0.5f) * 0.4f, 4.1f + ((k >> 1) - 0.5f) * 0.4f, 0.75f), new Vector3(s * 1.5f + ((k & 1) - 0.5f) * 0.4f, 4.1f + ((k >> 1) - 0.5f) * 0.4f, 0.85f), 0.13f, 0.13f, 6, MeshBuilder.Col(0.05f, 0.05f, 0.05f));
            // Arm cannon
            mb.Box(new Vector3(s * 1.65f, 3.0f, 0.3f), new Vector3(0.6f, 0.6f, 1.0f), 0f, dark);
            mb.Cylinder(new Vector3(s * 1.65f, 2.9f, 0.6f), new Vector3(s * 1.65f, 2.9f, 1.9f), 0.2f, 0.18f, 8, hull);
            mb.Cylinder(new Vector3(s * 1.65f, 2.9f, 1.85f), new Vector3(s * 1.65f, 2.9f, 1.95f), 0.24f, 0.24f, 8, warn);
        }
        mb.Cylinder(new Vector3(0.7f, 4.25f, -0.6f), new Vector3(0.9f, 5.4f, -0.9f), 0.04f, 0.02f, 4, dark);
        mb.Sphere(new Vector3(0.9f, 5.45f, -0.9f), new Vector3(0.07f), 2, 5, MeshBuilder.Col(1f, 0.2f, 0.1f, 0f));
        mb.Box(new Vector3(0f, 3.6f, -1.15f), new Vector3(1.6f, 1.2f, 0.4f), 0f, dark);
        return mb.Upload();
    }

    /// <summary>Kryll mothership: an octagonal saucer with a raised hub and glowing green vents around the rim.</summary>
    private static Mesh BuildThargoid()
    {
        var mb = new MeshBuilder();
        Color hull = MeshBuilder.Col(0.2f, 0.24f, 0.22f), ridge = MeshBuilder.Col(0.32f, 0.38f, 0.34f), under = MeshBuilder.Col(0.12f, 0.14f, 0.13f);
        Color vent = MeshBuilder.Col(0.4f, 1f, 0.35f, 0.15f), core = MeshBuilder.Col(0.6f, 1f, 0.5f, 0f);
        const int n = 8;
        Vector3 Ring(int k, float r, float y) { float a = (k + 0.5f) * MathF.Tau / n; return new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r); }
        for (int k = 0; k < n; k++)
        {
            int k1 = (k + 1) % n;
            // Top deck slopes up to the hub
            mb.Quad(Ring(k, 2.6f, 0.15f), Ring(k1, 2.6f, 0.15f), Ring(k1, 1.3f, 0.75f), Ring(k, 1.3f, 0.75f), k % 2 == 0 ? hull : ridge, new Vector3(0f, -2f, 0f));
            mb.Quad(Ring(k, 1.3f, 0.75f), Ring(k1, 1.3f, 0.75f), Ring(k1, 0.8f, 1.15f), Ring(k, 0.8f, 1.15f), ridge, new Vector3(0f, -2f, 0f));
            mb.Tri(Ring(k, 0.8f, 1.15f), Ring(k1, 0.8f, 1.15f), new Vector3(0f, 1.3f, 0f), hull, new Vector3(0f, -2f, 0f));
            // Rim band with vents
            mb.Quad(Ring(k, 2.6f, 0.15f), Ring(k1, 2.6f, 0.15f), Ring(k1, 2.6f, -0.2f), Ring(k, 2.6f, -0.2f), under, Vector3.Zero);
            Vector3 a = Ring(k, 2.62f, 0.08f), b = Ring(k1, 2.62f, 0.08f), c = Ring(k1, 2.62f, -0.13f), d = Ring(k, 2.62f, -0.13f);
            Vector3 m = (a + b + c + d) * 0.25f;
            mb.Quad(Vector3.Lerp(m, a, 0.7f), Vector3.Lerp(m, b, 0.7f), Vector3.Lerp(m, c, 0.7f), Vector3.Lerp(m, d, 0.7f), vent, Vector3.Zero);
            // Underside cone to the emitter
            mb.Quad(Ring(k, 2.6f, -0.2f), Ring(k1, 2.6f, -0.2f), Ring(k1, 1.2f, -0.75f), Ring(k, 1.2f, -0.75f), under, new Vector3(0f, 2f, 0f));
            mb.Quad(Ring(k, 1.2f, -0.75f), Ring(k1, 1.2f, -0.75f), Ring(k1, 0.55f, -0.85f), Ring(k, 0.55f, -0.85f), k % 2 == 0 ? vent : under, new Vector3(0f, 2f, 0f));
            // Spines along the deck seams
            Vector3 sp = Ring(k, 2.0f, 0.4f);
            mb.Cylinder(sp, sp + Vector3.Normalize(sp with { Y = 0f }) * 0.9f + new Vector3(0f, 0.35f, 0f), 0.08f, 0f, 4, ridge);
        }
        mb.Sphere(new Vector3(0f, -0.88f, 0f), new Vector3(0.5f, 0.22f, 0.5f), 3, 8, core);
        mb.Sphere(new Vector3(0f, 1.3f, 0f), new Vector3(0.18f), 3, 6, vent);
        return mb.Upload();
    }

    private static Mesh BuildThargon()
    {
        var mb = new MeshBuilder();
        Color shell = MeshBuilder.Col(0.22f, 0.27f, 0.24f), edge = MeshBuilder.Col(0.35f, 0.42f, 0.36f), glow = MeshBuilder.Col(0.5f, 1f, 0.4f, 0.1f);
        Vector3[] v = [new(0.6f, 0, 0), new(-0.6f, 0, 0), new(0, 0.35f, 0), new(0, -0.35f, 0), new(0, 0, 0.6f), new(0, 0, -0.6f)];
        int[][] f = [[2, 0, 4], [2, 4, 1], [2, 1, 5], [2, 5, 0], [3, 4, 0], [3, 1, 4], [3, 5, 1], [3, 0, 5]];
        for (int i = 0; i < f.Length; i++) mb.Tri(v[f[i][0]], v[f[i][1]], v[f[i][2]], i % 2 == 0 ? shell : edge, Vector3.Zero);
        mb.Sphere(Vector3.Zero, new Vector3(0.62f, 0.08f, 0.62f), 2, 8, glow);
        mb.Sphere(new Vector3(0f, -0.3f, 0f), new Vector3(0.14f), 2, 6, glow);
        return mb.Upload();
    }

    private static Mesh BuildLimb(Color c)
    {
        var mb = new MeshBuilder();
        mb.Cylinder(Vector3.Zero, Vector3.UnitY, 1f, 0.75f, 7, c);
        mb.Sphere(Vector3.Zero, new Vector3(1.05f, 0.12f, 1.05f), 2, 7, c);
        return mb.Upload();
    }

    // ---------------- weapon view models (same view space as the rifle) ----------------

    private static void AddArms(MeshBuilder mb, float gripZ, float foreZ, float foreX = 0.03f)
    {
        const float gx = -0.17f, gy = -0.16f;
        Color fabric = MeshBuilder.Col(0.2f, 0.22f, 0.18f), glove = MeshBuilder.Col(0.12f, 0.1f, 0.09f);
        mb.Cylinder(new Vector3(gx - 0.14f, gy - 0.30f, gripZ - 0.27f), new Vector3(gx - 0.01f, gy - 0.12f, gripZ - 0.02f), 0.055f, 0.045f, 8, fabric);
        mb.Sphere(new Vector3(gx, gy - 0.1f, gripZ), new Vector3(0.05f, 0.048f, 0.065f), 4, 8, glove);
        mb.Cylinder(new Vector3(gx + 0.26f, gy - 0.34f, foreZ - 0.3f), new Vector3(gx + foreX, gy - 0.06f, foreZ - 0.02f), 0.05f, 0.042f, 8, fabric);
        mb.Sphere(new Vector3(gx + foreX - 0.01f, gy - 0.05f, foreZ), new Vector3(0.048f, 0.044f, 0.06f), 4, 8, glove);
    }

    private static Mesh BuildScatter()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.16f;
        Color body = MeshBuilder.Col(0.2f, 0.17f, 0.14f), metal = MeshBuilder.Col(0.3f, 0.31f, 0.34f), wood = MeshBuilder.Col(0.38f, 0.24f, 0.13f);
        mb.Box(new Vector3(gx, gy, 0.42f), new Vector3(0.085f, 0.11f, 0.3f), 0f, metal, body);
        foreach (float s in new[] { -0.022f, 0.022f })
            mb.Cylinder(new Vector3(gx + s, gy + 0.025f, 0.55f), new Vector3(gx + s, gy + 0.025f, 0.98f), 0.022f, 0.022f, 8, metal);
        mb.Box(new Vector3(gx, gy - 0.03f, 0.7f), new Vector3(0.07f, 0.06f, 0.2f), 0f, wood);    // pump
        mb.Box(Matrix4x4.CreateScale(0.05f, 0.12f, 0.06f) * Matrix4x4.CreateRotationX(-0.35f) * Matrix4x4.CreateTranslation(gx, gy - 0.1f, 0.33f), wood);
        mb.Box(new Vector3(gx, gy - 0.02f, 0.2f), new Vector3(0.06f, 0.08f, 0.18f), 0f, wood);
        mb.Box(new Vector3(gx, gy + 0.065f, 0.45f), new Vector3(0.012f, 0.02f, 0.05f), 0f, MeshBuilder.Col(1f, 0.6f, 0.2f, 0.2f));
        for (int k = 0; k < 4; k++)
            mb.Cylinder(new Vector3(gx + 0.048f, gy - 0.02f, 0.36f + k * 0.04f), new Vector3(gx + 0.062f, gy - 0.02f, 0.36f + k * 0.04f), 0.014f, 0.014f, 6, MeshBuilder.Col(0.75f, 0.15f, 0.1f));
        AddArms(mb, 0.33f, 0.7f);
        return mb.Upload();
    }

    private static Mesh BuildPlasma()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.16f;
        Color body = MeshBuilder.Col(0.22f, 0.25f, 0.24f), plate = MeshBuilder.Col(0.4f, 0.44f, 0.42f), dark = MeshBuilder.Col(0.1f, 0.11f, 0.11f);
        mb.Box(new Vector3(gx, gy, 0.45f), new Vector3(0.11f, 0.13f, 0.4f), 0f, body, plate);
        mb.Cylinder(new Vector3(gx, gy + 0.01f, 0.65f), new Vector3(gx, gy + 0.01f, 0.92f), 0.05f, 0.04f, 10, plate);
        mb.Cylinder(new Vector3(gx, gy + 0.01f, 0.9f), new Vector3(gx, gy + 0.01f, 0.95f), 0.06f, 0.06f, 10, dark);
        mb.Box(Matrix4x4.CreateScale(0.045f, 0.12f, 0.06f) * Matrix4x4.CreateRotationX(-0.35f) * Matrix4x4.CreateTranslation(gx, gy - 0.1f, 0.33f), dark);
        mb.Box(new Vector3(gx, gy + 0.09f, 0.4f), new Vector3(0.04f, 0.04f, 0.2f), 0f, dark);
        AddArms(mb, 0.33f, 0.66f, 0.05f);
        return mb.Upload();
    }

    private static Mesh BuildPlasmaGlow()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.16f;
        Color c = MeshBuilder.Col(1f, 1f, 1f, 0.8f);
        mb.Cylinder(new Vector3(gx + 0.07f, gy + 0.02f, 0.32f), new Vector3(gx + 0.07f, gy + 0.02f, 0.52f), 0.035f, 0.035f, 10, c);
        for (int k = 0; k < 3; k++)
            mb.Cylinder(new Vector3(gx, gy + 0.01f, 0.7f + k * 0.06f), new Vector3(gx, gy + 0.01f, 0.715f + k * 0.06f), 0.056f, 0.056f, 10, c);
        return mb.Upload();
    }

    private static Mesh BuildRail()
    {
        var mb = new MeshBuilder();
        const float gx = -0.17f, gy = -0.16f;
        Color body = MeshBuilder.Col(0.16f, 0.17f, 0.2f), plate = MeshBuilder.Col(0.45f, 0.47f, 0.52f), blue = MeshBuilder.Col(0.4f, 0.7f, 1f, 0.3f);
        mb.Box(new Vector3(gx, gy, 0.4f), new Vector3(0.07f, 0.11f, 0.42f), 0f, body, plate);
        foreach (float s in new[] { -0.028f, 0.028f })
        {
            mb.Box(new Vector3(gx + s, gy + 0.01f, 0.82f), new Vector3(0.016f, 0.07f, 0.5f), 0f, plate);
            mb.Box(new Vector3(gx + s * 0.7f, gy + 0.01f, 0.82f), new Vector3(0.004f, 0.04f, 0.46f), 0f, blue);
        }
        mb.Cylinder(new Vector3(gx, gy + 0.08f, 0.3f), new Vector3(gx, gy + 0.08f, 0.52f), 0.03f, 0.03f, 8, body);
        mb.Box(Matrix4x4.CreateScale(0.045f, 0.12f, 0.06f) * Matrix4x4.CreateRotationX(-0.35f) * Matrix4x4.CreateTranslation(gx, gy - 0.1f, 0.33f), body);
        mb.Box(new Vector3(gx, gy - 0.06f, 0.55f), new Vector3(0.05f, 0.05f, 0.12f), 0f, body);
        for (int k = 0; k < 4; k++) mb.Box(new Vector3(gx - 0.04f, gy, 0.3f + k * 0.05f), new Vector3(0.004f, 0.05f, 0.02f), 0f, blue);
        AddArms(mb, 0.33f, 0.62f);
        return mb.Upload();
    }

    // ---------------- drawing ----------------

    private void DrawSegmentMesh(Mesh mesh, Vector3 a, Vector3 b, float r, float flash)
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
        DrawLit(mesh, _objMat, 0, Rl(m), 0f, flash);
    }

    /// <summary>Two-joint leg from <paramref name="hip"/> to the ground with a forward-bending knee, in model space.</summary>
    private void DrawLeg(Mesh limb, Matrix4x4 world, Vector3 hip, Vector3 foot, float thigh, float shin, float r, float flash, Vector3 kneeHint)
    {
        Vector3 d = foot - hip;
        float len = MathF.Max(0.01f, d.Length());
        float reach = MathF.Min(len, thigh + shin - 0.001f);
        float a = (thigh * thigh - shin * shin + reach * reach) / (2f * reach);
        float hgt = MathF.Sqrt(MathF.Max(0f, thigh * thigh - a * a));
        Vector3 dn = d / len;
        Vector3 bend = kneeHint - dn * Vector3.Dot(kneeHint, dn);
        bend = bend.LengthSquared() > 1e-6f ? Vector3.Normalize(bend) : Vector3.UnitZ;
        Vector3 knee = hip + dn * a + bend * hgt;
        DrawSegmentMesh(limb, Vector3.Transform(hip, world), Vector3.Transform(knee, world), r, flash);
        DrawSegmentMesh(limb, Vector3.Transform(knee, world), Vector3.Transform(hip + dn * reach, world), r * 0.85f, flash);
    }

    private void DrawExtraEnemy(SurfaceEnemy e, float time)
    {
        float flash = e.HitFlash > 0f ? 0.8f : 0f;
        Matrix4x4 world = Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos);
        float speed = new Vector2(e.Vel.X, e.Vel.Z).Length();
        float moving = Math.Clamp(speed / 4f, 0f, 1f);
        switch (e.Kind)
        {
            case SurfaceEnemyKind.Turret:
                DrawLit(_turretBaseMesh, _objMat, 0, Rl(Matrix4x4.CreateTranslation(e.Pos)), 0f, flash);
                DrawLit(_turretHeadMesh, _objMat, 0, Rl(world), 0f, flash);
                break;
            case SurfaceEnemyKind.Spitter:
            {
                float pulse = 1f + MathF.Sin(time * 5f + e.Anim) * 0.04f;
                DrawLit(_spitterMesh, _objMat, 0, Rl(Matrix4x4.CreateScale(pulse) * world), 0f, flash);
                float stride = e.Anim * 8f;
                for (int i = 0; i < 2; i++)
                    foreach (float s in new[] { -1f, 1f })
                    {
                        float z = 0.35f - i * 0.7f;
                        float ph = stride + i * 2f + (s > 0 ? MathF.PI : 0f);
                        Vector3 hip = new(s * 0.5f, 0.95f, z);
                        Vector3 foot = new(s * 1.2f, MathF.Max(0f, MathF.Cos(ph)) * 0.25f * moving, z + MathF.Sin(ph) * 0.4f * moving);
                        DrawLeg(_legMesh, world, hip, foot, 0.8f, 0.85f, 0.11f, flash, kneeHint: new Vector3(s, 1f, 0f));
                    }
                break;
            }
            case SurfaceEnemyKind.Stalker:
            {
                DrawLit(_stalkerMesh, _objMat, 0, Rl(world), 0f, flash);
                float stride = e.Anim * 10f;
                foreach (float s in new[] { -1f, 1f })
                {
                    float ph = stride + (s > 0 ? MathF.PI : 0f);
                    Vector3 hip = new(s * 0.2f, 1.2f, -0.1f);
                    Vector3 foot = new(s * 0.28f, MathF.Max(0f, MathF.Cos(ph)) * 0.35f * moving, MathF.Sin(ph) * 0.6f * moving);
                    DrawLeg(_limbStalkerMesh, world, hip, foot, 0.72f, 0.72f, 0.08f, flash, kneeHint: -Vector3.UnitZ);
                }
                break;
            }
            case SurfaceEnemyKind.Swarmer:
            {
                float hop = MathF.Abs(MathF.Sin(e.Anim * 14f)) * 0.08f * moving;
                DrawLit(_swarmerMesh, _objMat, 0, Rl(Matrix4x4.CreateRotationZ(MathF.Sin(e.Anim * 20f) * 0.1f) * Matrix4x4.CreateTranslation(0f, hop, 0f) * world), 0f, flash);
                break;
            }
            case SurfaceEnemyKind.Brute:
            {
                float stride = e.Anim * 3.2f;
                float bob = MathF.Abs(MathF.Sin(stride)) * 0.12f * moving;
                DrawLit(_bruteMesh, _objMat, 0, Rl(Matrix4x4.CreateTranslation(0f, bob - 0.12f * moving, 0f) * world), 0f, flash);
                foreach (float s in new[] { -1f, 1f })
                {
                    float ph = stride + (s > 0 ? MathF.PI : 0f);
                    Vector3 hip = new(s * 0.9f, 2.3f + bob, 0f);
                    Vector3 foot = new(s * 1.1f, MathF.Max(0f, MathF.Cos(ph)) * 0.45f * moving, MathF.Sin(ph) * 0.9f * moving);
                    DrawLeg(_limbMechMesh, world, hip, foot, 1.35f, 1.3f, 0.3f, flash, kneeHint: Vector3.UnitZ);
                    Vector3 f3 = Vector3.Transform(foot, world);
                    DrawLit(_turretBaseMesh, _objMat, 0, Rl(Matrix4x4.CreateScale(0.45f, 0.12f, 0.45f) * Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(f3)), 0f, flash);
                }
                break;
            }
            case SurfaceEnemyKind.Thargoid:
            {
                float wob = MathF.Sin(time * 1.3f + e.Anim) * 0.05f;
                DrawLit(_thargoidMesh, _objMat, 0, Rl(Matrix4x4.CreateRotationX(wob) * Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos)), 0f, flash);
                break;
            }
            case SurfaceEnemyKind.Thargon:
                DrawLit(_thargonMesh, _objMat, 0, Rl(Matrix4x4.CreateRotationY(e.Yaw) * Matrix4x4.CreateTranslation(e.Pos)), 0f, flash);
                break;
            case SurfaceEnemyKind.Raider:
            case SurfaceEnemyKind.Sniper:
            case SurfaceEnemyKind.Heavy:
            case SurfaceEnemyKind.Mech:   // fallback when the mech models are missing
                DrawHumanoid(e, time);
                break;
        }
    }

    private void DrawPickups(SurfaceExpedition ex, float time)
    {
        foreach (var p in ex.Pickups)
        {
            if (p.Taken || p.Zone != ex.Zone) continue;
            float spin = p.Kind == 0 ? 0f : time * 1.6f;
            float hover = p.Kind == 0 ? 0f : 0.35f + MathF.Sin(time * 2.4f + p.Pos.X) * 0.1f;
            Mesh m = p.Kind switch { 0 => _crateMesh, 1 => _cellMesh, _ => _medMesh };
            DrawLit(m, _objMat, 0, Rl(Matrix4x4.CreateRotationY(spin + p.Pos.Z) * Matrix4x4.CreateTranslation(p.Pos + new Vector3(0f, hover, 0f))), 0f);
        }
    }

    /// <summary>The weapon currently in hand (rifle body is drawn by the caller for the laser).</summary>
    private Mesh WeaponMesh(SurfaceWeapon w) => w switch
    {
        SurfaceWeapon.Scatter => _scatterMesh,
        SurfaceWeapon.Plasma => _plasmaMesh,
        SurfaceWeapon.Rail => _railMesh,
        _ => _gunMesh
    };
}
