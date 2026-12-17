using System.Numerics;

namespace Alite;

public enum ShipType
{
    Missile = 1,
    Coriolis = 2,
    EscapePod = 3,
    AlloyPlate = 4,
    CargoCanister = 5,
    Boulder = 6,
    Asteroid = 7,
    Splinter = 8,
    Shuttle = 9,
    Transporter = 10,
    CobraMk3 = 11,
    Python = 12,
    Boa = 13,
    Anaconda = 14,
    RockHermit = 15,
    Viper = 16,
    Sidewinder = 17,
    Mamba = 18,
    Krait = 19,
    Adder = 20,
    Gecko = 21,
    CobraMk1 = 22,
    Worm = 23,
    CobraMk3Pirate = 24,
    AspMk2 = 25,
    PythonPirate = 26,
    FerDeLance = 27,
    Moray = 28,
    Thargoid = 29,
    Thargon = 30,
    Constrictor = 31,
    Cougar = 32,
    Dodo = 33,
    Orbis = 34,
    Ocellus = 35,
    HexagonOutpost = 36,
    Bastion = 37,
    EagleMk2 = 38,
    Vulture = 39,
    ImperialCourier = 40,
    KraitMk2 = 41,
    ImperialClipper = 42,
    FederalCorvette = 43,
    // Later original designs
    MuleFreighter = 44,
    WaspInterceptor = 45,
    CorsairGunship = 46,
    Lancer = 47,
    MantaLiner = 48,
    // Story specials
    OmegaWraith = 49,
    PersephoneWreck = 50,
    SeedSpire = 51,
    AstralMonolith = 52,
    StarLeviathan = 53,
    VaultBarge = 54,
    // Special-dock stations (hermit rocks, palaces, hulks, bazaars)
    HermitHollow = 55,
    PalaceCrown = 56,
    DerelictHauler = 57,
    CaravanBazaar = 58,
    // Thargoid hive: Reaper set-piece in Act VI, dockable Warden hive after the Bridge ending
    ThargoidHive = 59
}

public readonly record struct BlueprintVertex(
    Vector3 Position,
    byte Face1,
    byte Face2,
    byte Face3,
    byte Face4,
    byte Visibility
);

public readonly record struct BlueprintEdge(
    byte Visibility,
    byte Face1,
    byte Face2,
    byte Vertex1,
    byte Vertex2
);

public readonly record struct BlueprintFace(
    Vector3 Normal,
    byte Visibility
);

public sealed class ShipBlueprint
{
    public ShipType Type { get; init; }
    public string Name { get; init; } = "";
    public byte MaxCanisters { get; init; }
    public ushort TargetableArea { get; init; }
    public byte MaxEdgeCount { get; init; }
    public byte GunVertex { get; init; }
    public byte ExplosionCount { get; init; }
    public ushort BountyTenths { get; init; }
    public byte VisibilityDistance { get; init; }
    public byte MaxEnergy { get; init; }
    public byte MaxSpeed { get; init; }
    public byte NormalScaleShift { get; init; }
    public byte LaserPower { get; init; }
    public byte Missiles { get; init; }
    public byte DefaultNewbFlags { get; init; }
    public double KillPoints { get; init; }

    public BlueprintVertex[] Vertices { get; init; } = [];
    public BlueprintEdge[] Edges { get; init; } = [];
    public BlueprintFace[] Faces { get; init; } = [];
    public float BoundingRadius { get; init; }
    public int[][] FacePolygons { get; init; } = [];
    public int[][] FaceInsetQuads { get; init; } = [];
    public Vector2[][] FaceUVs { get; init; } = [];
    public Vector3[] EngineMounts { get; init; } = [];
    public Vector3? PortWingtip { get; init; }
    public Vector3? StarboardWingtip { get; init; }
}

/// <summary>
/// Builds every ship, station, rock and pod in the game from Alite's own procedural designs.
/// No external game data is read.
/// </summary>
public static class ShipBlueprintLoader
{
    public static bool IsStationType(ShipType type) => type is
        ShipType.Coriolis or ShipType.Dodo or
        ShipType.Orbis or ShipType.Ocellus or
        ShipType.HexagonOutpost or ShipType.Bastion;

    // NPC role flags (only the trader and pirate bits drive behaviour; the rest are descriptive)
    private const byte RoleTrader = 0x01, RoleHunter = 0x02, RoleHostile = 0x04, RolePirate = 0x08,
        RoleBystander = 0x20, RolePolice = 0x40;

    public static IReadOnlyDictionary<ShipType, ShipBlueprint> LoadBuiltIn()
    {
        var dict = BuildAll();
        HullRemaster.BuildAll(dict);
        return dict;
    }

    public static IReadOnlyDictionary<ShipType, ShipBlueprint> BuildAll()
    {
        var dict = new Dictionary<ShipType, ShipBlueprint>(64);
        AddCoreFleet(dict);
        AddExtendedStations(dict);
        AddExtendedShips(dict);
        AddOriginalShips(dict);
        return dict;
    }

    /// <summary>Mirror a list of starboard (+X) points to port, keeping centre-line points once.</summary>
    private static Vector3[] Sym(params Vector3[] pts)
    {
        var list = new List<Vector3>(pts.Length * 2);
        foreach (var p in pts)
        {
            list.Add(p);
            if (MathF.Abs(p.X) > 0.01f) list.Add(new Vector3(-p.X, p.Y, p.Z));
        }
        return list.ToArray();
    }

    /// <summary>Mirror in both X and Y (for boxy sections).</summary>
    private static Vector3[] Sym4(params Vector3[] pts) =>
        Sym(pts.SelectMany(p => MathF.Abs(p.Y) > 0.01f ? new[] { p, new Vector3(p.X, -p.Y, p.Z) } : new[] { p }).ToArray());

    /// <summary>A lumpy rock: a Fibonacci sphere with deterministic per-point radius noise.</summary>
    private static Vector3[] Rock(int points, float radius, float lumpiness, uint seed)
    {
        var verts = new Vector3[points];
        float golden = MathF.PI * (3f - MathF.Sqrt(5f));
        uint s = seed;
        for (int i = 0; i < points; i++)
        {
            s = s * 1664525u + 1013904223u;
            float noise = ((s >> 8) & 0xFFFF) / 65535f;
            float y = 1f - (i + 0.5f) * 2f / points;
            float rr = MathF.Sqrt(1f - y * y);
            float a = i * golden;
            float r = radius * (1f - lumpiness + lumpiness * 2f * noise);
            verts[i] = new Vector3(MathF.Cos(a) * rr * r, y * r * 0.82f, MathF.Sin(a) * rr * r);
        }
        return verts;
    }

    private static void Ship(Dictionary<ShipType, ShipBlueprint> dict, ShipType type, string name, Vector3[] verts,
        byte energy, byte speed, byte laser, byte missiles, ushort bounty, double kills, byte canisters, byte roles)
    {
        dict[type] = BuildConvexShipBlueprint(type, name, verts,
            maxEnergy: energy, maxSpeed: speed, laserPower: laser, missiles: missiles,
            bountyTenths: bounty, killPoints: kills, maxCanisters: canisters, newbFlags: roles);
    }

    /// <summary>The 33 core classes: original Alite designs that fill the classic roles (trader, police, pirate, alien...).</summary>
    private static void AddCoreFleet(Dictionary<ShipType, ShipBlueprint> dict)
    {
        // Ordnance, debris and pods
        Ship(dict, ShipType.Missile, "Missile",
            [new(0, 0, 66), .. Ring(4, 11, 11, 30), .. Ring(4, 11, 11, -48)],
            3, 42, 0, 0, 0, 0.5, 0, RoleHostile);
        Ship(dict, ShipType.EscapePod, "Escape Pod",
            [new(0, 0, 30), .. Ring(6, 10, 10, 18), .. Ring(6, 15, 13, -14, MathF.PI / 6)],
            16, 8, 0, 0, 0, 0.06, 0, RoleTrader);
        Ship(dict, ShipType.AlloyPlate, "Alloy Plate",
            [new(-30, 3.5f, 20), new(28, 3.5f, 14), new(24, 3.5f, -20), new(-26, 3.5f, -16),
             new(-30, -3.5f, 20), new(28, -3.5f, 14), new(24, -3.5f, -20), new(-26, -3.5f, -16)],
            16, 15, 0, 0, 0, 0.04, 0, 0);
        Ship(dict, ShipType.CargoCanister, "Cargo Canister",
            [.. Ring(8, 13, 13, 16, MathF.PI / 8), .. Ring(8, 13, 13, -16, MathF.PI / 8)],
            17, 14, 0, 0, 0, 0.04, 0, 0);
        Ship(dict, ShipType.Boulder, "Boulder", Rock(11, 44, 0.22f, 0xB01D),
            20, 28, 0, 0, 1, 0.02, 0, 0);
        Ship(dict, ShipType.Asteroid, "Asteroid", Rock(16, 74, 0.18f, 0xA57E),
            60, 28, 0, 0, 5, 0.03, 0, 0);
        Ship(dict, ShipType.Splinter, "Splinter",
            [new(0, 0, 30), new(-22, 8, -10), new(20, 12, -6), new(4, -16, -14), new(-4, 2, -32)],
            20, 10, 0, 0, 0, 0.04, 0, 0);
        Ship(dict, ShipType.RockHermit, "Hollow Rock", Rock(14, 76, 0.2f, 0x4E2B),
            180, 28, 0, 2, 0, 0.33, 7, RoleTrader);

        // Civilian traffic
        Ship(dict, ShipType.Shuttle, "Shuttle",
            [new(0, -2, 34), .. Sym4(new Vector3(10, 8, 18), new Vector3(16, 12, -24))],
            32, 8, 0, 0, 0, 0.06, 10, RoleTrader | RoleBystander);
        Ship(dict, ShipType.Transporter, "Transporter",
            [new(0, 0, 32), new(0, 13, 2), .. Sym4(new Vector3(18, 8, 16), new Vector3(24, 10, -26))],
            32, 10, 0, 0, 0, 0.07, 0, RoleTrader | RoleBystander);

        // Drifter family: the player's hull. A broad arrowhead with a raised spine and swept wingtips.
        Vector3[] drifter3 =
        [
            .. Sym(new Vector3(20, 2, 76),                               // blunt nose
                   new Vector3(22, 14, 40), new Vector3(26, 18, -24),    // flat cockpit deck
                   new Vector3(118, -2, -30),                            // swept wingtips
                   new Vector3(56, 12, -50), new Vector3(56, -10, -50),  // drive block
                   new Vector3(26, -12, 24))                             // belly chine
        ];
        Ship(dict, ShipType.CobraMk3, "Drifter Mk III", drifter3, 150, 28, 2, 3, 0, 0.9, 3, RoleBystander);
        Ship(dict, ShipType.CobraMk3Pirate, "Drifter Mk III (Pirate)", drifter3, 150, 28, 2, 2, 175, 1.15, 1, RolePirate | RoleHostile);
        Ship(dict, ShipType.CobraMk1, "Drifter Mk I",
            [new(0, 4, 50), .. Sym(new Vector3(56, -2, -24), new Vector3(20, 14, -30), new Vector3(18, -10, -32), new Vector3(16, 8, 18))],
            90, 26, 2, 2, 75, 0.66, 3, RolePirate | RoleHostile);

        // Heavy freighters
        Vector3[] bison =
        [
            new(0, 0, 200), .. Sym(new Vector3(72, 0, 10)), new(0, 50, 20), new(0, -46, 20),
            .. Sym4(new Vector3(48, 30, -146))
        ];
        Ship(dict, ShipType.Python, "Bison", bison, 250, 20, 3, 3, 0, 0.66, 5, RoleTrader | RoleBystander);
        Ship(dict, ShipType.PythonPirate, "Bison (Pirate)", bison, 250, 20, 3, 3, 200, 1.15, 2, RolePirate | RoleHostile);
        Ship(dict, ShipType.Boa, "Walrus",
            [new(0, -8, 104), .. Ring(8, 52, 40, 28), .. Ring(8, 40, 30, -64, MathF.PI / 8)],
            250, 24, 3, 4, 0, 0.83, 5, RoleTrader | RoleBystander);
        Ship(dict, ShipType.Anaconda, "Colossus",
            [.. Sym4(new Vector3(36, 26, 234), new Vector3(72, 52, 40), new Vector3(60, 44, -204)), new(0, 70, -60)],
            252, 14, 7, 7, 0, 1.0, 7, RoleTrader);

        // Police
        Ship(dict, ShipType.Viper, "Marshal",
            [new(0, 0, 74), .. Sym(new Vector3(18, 8, 12), new Vector3(18, -6, 12), new Vector3(38, 0, -40),
                                   new Vector3(14, 11, -44), new Vector3(14, -9, -44))],
            140, 32, 2, 1, 0, 0.1, 0, RolePolice | RoleHunter);

        // Small fighters and pirates
        Ship(dict, ShipType.Sidewinder, "Gnat",
            [.. Sym(new Vector3(10, 0, 40), new Vector3(64, -2, -24), new Vector3(16, 6, -26)), new(0, 12, -18), new(0, -8, -24)],
            70, 37, 2, 0, 50, 0.33, 0, RolePirate | RoleHostile);
        Ship(dict, ShipType.Mamba, "Hornet",
            [new(0, 0, 72), .. Sym(new Vector3(50, -8, -40)), new(0, 18, -40), new(0, -14, -36)],
            90, 30, 2, 2, 150, 0.5, 1, RolePirate | RoleHostile);
        Ship(dict, ShipType.Krait, "Scorpion",
            [new(0, 0, 90), .. Sym(new Vector3(102, 0, -30), new Vector3(22, 14, -42), new Vector3(22, -12, -42), new Vector3(14, 8, 30))],
            80, 30, 2, 0, 100, 0.33, 1, RolePirate | RoleHostile);
        Ship(dict, ShipType.Adder, "Beetle",
            [new(0, 2, 42), .. Ring(6, 26, 16, 18), .. Ring(6, 30, 18, -26, MathF.PI / 6)],
            85, 24, 2, 0, 40, 0.35, 0, RolePirate | RoleHostile);
        Ship(dict, ShipType.Gecko, "Newt",
            [new(0, 0, 54), .. Sym(new Vector3(54, 0, -28), new Vector3(16, 10, -30), new Vector3(16, -8, -30))],
            70, 30, 2, 0, 55, 0.33, 0, RolePirate | RoleHostile);
        Ship(dict, ShipType.Worm, "Grub",
            [.. Sym(new Vector3(9, 0, 30)), .. Sym4(new Vector3(24, 10, -22))],
            30, 23, 1, 0, 0, 0.2, 0, RoleHostile | RoleTrader);
        Ship(dict, ShipType.AspMk2, "Kestrel Mk II",
            [new(0, 0, 82), .. Sym(new Vector3(40, 6, 10), new Vector3(64, -4, -30), new Vector3(22, 14, -40), new Vector3(24, -10, -44))],
            150, 40, 5, 1, 200, 1.08, 0, RolePirate | RoleHostile);
        Ship(dict, ShipType.FerDeLance, "Stiletto",
            [new(0, 0, 106), .. Sym(new Vector3(12, 6, 40), new Vector3(32, 0, -50), new Vector3(14, 12, -62), new Vector3(16, -10, -62))],
            160, 30, 2, 2, 0, 1.25, 0, RoleHunter);
        Ship(dict, ShipType.Moray, "Barracuda",
            [new(0, -4, 62), .. Ring(6, 22, 14, 10), new(0, 0, -52), new(0, 26, -32), .. Sym(new Vector3(18, -6, -40))],
            100, 25, 2, 0, 50, 0.75, 1, RolePirate | RoleHostile);
        Ship(dict, ShipType.Constrictor, "Garrotte",
            [new(0, 0, 84), .. Sym4(new Vector3(20, 10, 30), new Vector3(20, 14, -50)), .. Sym(new Vector3(46, 0, -30))],
            252, 36, 6, 4, 0, 5.33, 3, RoleHostile);
        Ship(dict, ShipType.Cougar, "Lynx",
            [new(0, 0, 68), new(0, 12, 0), .. Sym(new Vector3(50, 0, -10), new Vector3(14, 8, -46), new Vector3(14, -6, -46))],
            252, 40, 6, 4, 0, 5.33, 3, RoleBystander);

        // The Kryll: a three-lobed alien warship and its drone
        Ship(dict, ShipType.Thargoid, "Kryll",
            [.. Ring(3, 156, 156, 0, MathF.PI / 2), .. Ring(3, 92, 92, 42, -MathF.PI / 2), .. Ring(3, 92, 92, -42, -MathF.PI / 2),
             new(0, 0, 60), new(0, 0, -60)],
            240, 39, 2, 6, 500, 2.66, 0, RoleHostile);
        Ship(dict, ShipType.Thargon, "Krylling",
            [.. Ring(3, 38, 38, 0, MathF.PI / 2), new(0, 0, 18), new(0, 0, -16)],
            20, 30, 2, 0, 50, 0.13, 0, RoleHostile);

        // Core stations: a pentagonal lattice drum and a twelve-sided spindle (slot on the +Z cap)
        {
            var (verts, faces) = BuildRingedStationGeometry(sides: 5,
                rings: [(150f, 128f), (60f, 204f), (-60f, 204f), (-150f, 128f)]);
            dict[ShipType.Coriolis] = BuildConvexStationBlueprint(ShipType.Coriolis, "Lattice Station", verts, faces, frontSlotZ: 150f);
        }
        {
            var (verts, faces) = BuildRingedStationGeometry(sides: 12,
                rings: [(176f, 104f), (70f, 214f), (-70f, 214f), (-176f, 104f)]);
            dict[ShipType.Dodo] = BuildConvexStationBlueprint(ShipType.Dodo, "Dodeca Station", verts, faces, frontSlotZ: 176f);
        }
    }

    private static void AddExtendedStations(Dictionary<ShipType, ShipBlueprint> dict)
    {
        // 34. Orbis Ring Station (beveled 8-sided habitat drum)
        {
            var (verts, faces) = BuildRingedStationGeometry(
                sides: 8,
                rings: [(78f, 118f), (36f, 176f), (-36f, 176f), (-78f, 118f)]);
            dict[ShipType.Orbis] = BuildConvexStationBlueprint(ShipType.Orbis, "Halo Ring Station", verts, faces, frontSlotZ: 78f);
        }

        // 35. Ocellus Citadel (26-face uniform rhombicuboctahedron)
        {
            float a = 58f;
            float b = a * (1f + MathF.Sqrt(2f));
            var outerList = new List<Vector3>(24);
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        outerList.Add(new Vector3(sx * a, sy * a, sz * b));
                        outerList.Add(new Vector3(sx * a, sy * b, sz * a));
                        outerList.Add(new Vector3(sx * b, sy * a, sz * a));
                    }
            Vector3[] outer = outerList.ToArray();

            var normals = new List<Vector3>(26)
            {
                Vector3.UnitZ,  // Face 0: +Z docking bay square
                -Vector3.UnitZ, // Face 1: -Z rear square
                Vector3.UnitX, -Vector3.UnitX,
                Vector3.UnitY, -Vector3.UnitY
            };
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    normals.Add(Vector3.Normalize(new Vector3(i, j, 0f)));
                    normals.Add(Vector3.Normalize(new Vector3(i, 0f, j)));
                    normals.Add(Vector3.Normalize(new Vector3(0f, i, j)));
                }
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        normals.Add(Vector3.Normalize(new Vector3(x, y, z)));

            var faces = new int[normals.Count][];
            for (int f = 0; f < normals.Count; f++)
            {
                Vector3 n = normals[f];
                float maxDot = float.MinValue;
                for (int v = 0; v < outer.Length; v++)
                    maxDot = MathF.Max(maxDot, Vector3.Dot(outer[v], n));
                var loop = new List<int>(4);
                for (int v = 0; v < outer.Length; v++)
                {
                    if (Vector3.Dot(outer[v], n) >= maxDot - 0.5f)
                        loop.Add(v);
                }
                faces[f] = loop.ToArray();
            }
            dict[ShipType.Ocellus] = BuildConvexStationBlueprint(ShipType.Ocellus, "Iris Citadel", outer, faces, frontSlotZ: b);
        }

        // 36. Hexagon Outpost (long tapered hexagonal industrial refinery cylinder)
        {
            var (verts, faces) = BuildRingedStationGeometry(
                sides: 6,
                rings: [(156f, 86f), (105f, 120f), (-105f, 120f), (-156f, 86f)]);
            dict[ShipType.HexagonOutpost] = BuildConvexStationBlueprint(ShipType.HexagonOutpost, "Hexagon Outpost", verts, faces, frontSlotZ: 156f);
        }

        // 37. Bastion Fortress (armored octagonal-frustum frontier citadel)
        {
            var (verts, faces) = BuildRingedStationGeometry(
                sides: 8,
                rings: [(116f, 90f), (-22f, 172f), (-126f, 124f)]);
            dict[ShipType.Bastion] = BuildConvexStationBlueprint(ShipType.Bastion, "Bastion Fortress", verts, faces, frontSlotZ: 116f);
        }
    }

    private static void AddExtendedShips(Dictionary<ShipType, ShipBlueprint> dict)
    {
        // 38. Eagle Mk II - sleek high-speed swept-wing delta interceptor
        {
            Vector3[] verts =
            [
                new(0f, 0f, 64f),       // sharp nose
                new(-18f, 1f, 16f),     // port forward canard
                new(+18f, 1f, 16f),     // stbd forward canard
                new(0f, 13f, 8f),       // dorsal canopy peak
                new(0f, -9f, 10f),      // ventral keel
                new(-58f, -3f, -30f),   // port swept wingtip
                new(+58f, -3f, -30f),   // stbd swept wingtip
                new(-14f, 8f, -38f),    // port upper engine housing
                new(+14f, 8f, -38f),    // stbd upper engine housing
                new(-16f, -7f, -40f),   // port lower engine housing
                new(+16f, -7f, -40f)    // stbd lower engine housing
            ];
            dict[ShipType.EagleMk2] = BuildConvexShipBlueprint(
                ShipType.EagleMk2, "Merlin Mk II", verts,
                maxEnergy: 75, maxSpeed: 40, laserPower: 18, missiles: 2,
                bountyTenths: 180, killPoints: 0.75, maxCanisters: 1);
        }

        // 39. Vulture - compact broad-shouldered heavy assault fighter
        {
            Vector3[] verts =
            [
                new(-18f, 3f, 44f),     // port upper nose bumper
                new(+18f, 3f, 44f),     // stbd upper nose bumper
                new(-16f, -6f, 42f),    // port lower jaw
                new(+16f, -6f, 42f),    // stbd lower jaw
                new(-14f, 15f, 8f),     // port canopy roof
                new(+14f, 15f, 8f),     // stbd canopy roof
                new(-48f, 0f, -10f),    // port heavy wing sponson
                new(+48f, 0f, -10f),    // stbd heavy wing sponson
                new(0f, -14f, -4f),     // armored belly spine
                new(-26f, 12f, -38f),   // port upper stern
                new(+26f, 12f, -38f),   // stbd upper stern
                new(-24f, -11f, -40f),  // port lower stern
                new(+24f, -11f, -40f)   // stbd lower stern
            ];
            dict[ShipType.Vulture] = BuildConvexShipBlueprint(
                ShipType.Vulture, "Condor", verts,
                maxEnergy: 140, maxSpeed: 34, laserPower: 28, missiles: 2,
                bountyTenths: 320, killPoints: 1.5, maxCanisters: 2);
        }

        // 40. Imperial Courier - streamlined Gutamaya needle-nosed luxury interceptor
        {
            Vector3[] verts =
            [
                new(0f, 0f, 74f),       // needle bow
                new(-14f, 0f, 24f),     // port forward fuselage chine
                new(+14f, 0f, 24f),     // stbd forward fuselage chine
                new(0f, 13f, 8f),       // sleek glasshouse canopy ridge
                new(0f, -10f, 8f),      // smooth ventral spine
                new(-48f, -2f, -30f),   // port crescent wingtip
                new(+48f, -2f, -30f),   // stbd crescent wingtip
                new(0f, 16f, -44f),     // swept dorsal tail crest
                new(-18f, 4f, -52f),    // port aft engine housing
                new(+18f, 4f, -52f),    // stbd aft engine housing
                new(-14f, -8f, -50f),   // port ventral aft fairing
                new(+14f, -8f, -50f)    // stbd ventral aft fairing
            ];
            dict[ShipType.ImperialCourier] = BuildConvexShipBlueprint(
                ShipType.ImperialCourier, "Royal Courier", verts,
                maxEnergy: 110, maxSpeed: 42, laserPower: 22, missiles: 3,
                bountyTenths: 280, killPoints: 1.25, maxCanisters: 2);
        }

        // 41. Krait Mk II - wide-wing Faulcon DeLacy medium gunship/raider
        {
            Vector3[] verts =
            [
                new(-18f, 0f, 58f),     // port forward mandible brow
                new(+18f, 0f, 58f),     // stbd forward mandible brow
                new(-12f, 14f, 6f),     // port bridge ridge
                new(+12f, 14f, 6f),     // stbd bridge ridge
                new(0f, -12f, 12f),     // deep ventral bay
                new(-64f, -1f, -26f),   // port broad wingtip
                new(+64f, -1f, -26f),   // stbd broad wingtip
                new(-24f, 13f, -40f),   // port aft deck
                new(+24f, 13f, -40f),   // stbd aft deck
                new(-34f, -10f, -44f),  // port rear thruster block
                new(+34f, -10f, -44f)   // stbd rear thruster block
            ];
            dict[ShipType.KraitMk2] = BuildConvexShipBlueprint(
                ShipType.KraitMk2, "Scorpion Mk II", verts,
                maxEnergy: 165, maxSpeed: 33, laserPower: 28, missiles: 4,
                bountyTenths: 380, killPoints: 2.0, maxCanisters: 4);
        }

        // 42. Imperial Clipper - wide-span Gutamaya fast cruiser
        {
            Vector3[] verts =
            [
                new(0f, 1f, 80f),       // sculpted nose
                new(-17f, 6f, 40f),     // port forward shoulder
                new(+17f, 6f, 40f),     // stbd forward shoulder
                new(-15f, -7f, 38f),    // port forward chin
                new(+15f, -7f, 38f),    // stbd forward chin
                new(-14f, 16f, -8f),    // port upper spine
                new(+14f, 16f, -8f),    // stbd upper spine
                new(0f, -13f, -10f),    // central keel
                new(-84f, -2f, -46f),   // port wide wingtip nacelle
                new(+84f, -2f, -46f),   // stbd wide wingtip nacelle
                new(-26f, 12f, -62f),   // port stern upper deck
                new(+26f, 12f, -62f),   // stbd stern upper deck
                new(-26f, -9f, -62f),   // port stern lower deck
                new(+26f, -9f, -62f)    // stbd stern lower deck
            ];
            Vector3[] customEngines =
            [
                new(-20f, 1f, -64f),
                new(+20f, 1f, -64f),
                new(-68f, -2f, -49f),
                new(+68f, -2f, -49f)
            ];
            dict[ShipType.ImperialClipper] = BuildConvexShipBlueprint(
                ShipType.ImperialClipper, "Royal Clipper", verts,
                maxEnergy: 190, maxSpeed: 36, laserPower: 26, missiles: 3,
                bountyTenths: 420, killPoints: 2.25, maxCanisters: 6,
                overrideEngines: customEngines);
        }

        // 43. Federal Corvette - Core Dynamics heavy capital warship wedge
        {
            Vector3[] verts =
            [
                new(-10f, 4f, 102f),    // port upper bow prow
                new(+10f, 4f, 102f),    // stbd upper bow prow
                new(-9f, -5f, 100f),    // port lower bow prow
                new(+9f, -5f, 100f),    // stbd lower bow prow
                new(-34f, 11f, 22f),    // port mid-hull armor deck
                new(+34f, 11f, 22f),    // stbd mid-hull armor deck
                new(-30f, -11f, 20f),   // port mid-hull keel
                new(+30f, -11f, 20f),   // stbd mid-hull keel
                new(-16f, 22f, -38f),   // port elevated bridge tower
                new(+16f, 22f, -38f),   // stbd elevated bridge tower
                new(-52f, 4f, -68f),    // port aft wing armor
                new(+52f, 4f, -68f),    // stbd aft wing armor
                new(-38f, 14f, -84f),   // port rear engine deck
                new(+38f, 14f, -84f),   // stbd rear engine deck
                new(-38f, -14f, -84f),  // port rear ventral deck
                new(+38f, -14f, -84f)   // stbd rear ventral deck
            ];
            Vector3[] customEngines =
            [
                new(-24f, 4f, -86f),
                new(+24f, 4f, -86f),
                new(-24f, -7f, -86f),
                new(+24f, -7f, -86f)
            ];
            dict[ShipType.FederalCorvette] = BuildConvexShipBlueprint(
                ShipType.FederalCorvette, "Union Corvette", verts,
                maxEnergy: 245, maxSpeed: 26, laserPower: 36, missiles: 4,
                bountyTenths: 650, killPoints: 3.5, maxCanisters: 8,
                overrideEngines: customEngines);
        }
    }

    /// <summary>Story set-pieces with no thrusters: wrecks, alien structures and the living Leviathan.</summary>
    public static bool IsEnginelessStoryHull(ShipType type) => type is
        ShipType.PersephoneWreck or ShipType.SeedSpire or ShipType.AstralMonolith or ShipType.StarLeviathan
        || IsSpecialDockHull(type);

    /// <summary>The four non-GalCop stations that house the special docks.</summary>
    public static bool IsSpecialDockHull(ShipType type) => type is
        ShipType.HermitHollow or ShipType.PalaceCrown or ShipType.DerelictHauler or ShipType.CaravanBazaar or ShipType.ThargoidHive;

    /// <summary>Points on an elliptical ring (rx, ry) at depth z, rotated by phase (radians).</summary>
    private static IEnumerable<Vector3> Ring(int sides, float rx, float ry, float z, float phase = 0f)
    {
        for (int k = 0; k < sides; k++)
        {
            float a = phase + k * MathF.Tau / sides;
            yield return new Vector3(MathF.Cos(a) * rx, MathF.Sin(a) * ry, z);
        }
    }

    private static void AddOriginalShips(Dictionary<ShipType, ShipBlueprint> dict)
    {
        // 44. Mule Freighter - slab-sided bulk hauler: small cab bolted onto a huge cargo box
        {
            Vector3[] verts =
            [
                new(-14f, 8f, 74f), new(+14f, 8f, 74f), new(-14f, -10f, 72f), new(+14f, -10f, 72f),   // cab
                new(-36f, 24f, 36f), new(+36f, 24f, 36f), new(-36f, -24f, 36f), new(+36f, -24f, 36f), // cargo box front
                new(-36f, 24f, -66f), new(+36f, 24f, -66f), new(-36f, -24f, -66f), new(+36f, -24f, -66f), // cargo box rear
                new(-26f, 16f, -80f), new(+26f, 16f, -80f), new(-26f, -16f, -80f), new(+26f, -16f, -80f)  // drive block
            ];
            Vector3[] engines = [new(-16f, 8f, -82f), new(+16f, 8f, -82f), new(-16f, -8f, -82f), new(+16f, -8f, -82f)];
            dict[ShipType.MuleFreighter] = BuildConvexShipBlueprint(ShipType.MuleFreighter, "Mule Freighter", verts,
                maxEnergy: 170, maxSpeed: 18, laserPower: 8, missiles: 0, bountyTenths: 0, killPoints: 0.5, maxCanisters: 10,
                overrideEngines: engines);
        }

        // 45. Wasp Interceptor - tiny, twitchy pirate dart with a stinger tail
        {
            Vector3[] verts =
            [
                new(0f, 0f, 42f),
                new(-9f, 5f, 4f), new(+9f, 5f, 4f), new(0f, -6f, 6f),
                new(-32f, -2f, -22f), new(+32f, -2f, -22f),
                new(0f, 9f, -20f),
                new(-8f, -4f, -28f), new(+8f, -4f, -28f), new(0f, 2f, -34f)
            ];
            dict[ShipType.WaspInterceptor] = BuildConvexShipBlueprint(ShipType.WaspInterceptor, "Wasp Interceptor", verts,
                maxEnergy: 55, maxSpeed: 44, laserPower: 14, missiles: 1, bountyTenths: 120, killPoints: 0.5, maxCanisters: 0);
        }

        // 46. Corsair Gunship - forward-swept pirate brawler with a heavy chin battery
        {
            Vector3[] verts =
            [
                new(-20f, 3f, 58f), new(+20f, 3f, 58f), new(-15f, -9f, 54f), new(+15f, -9f, 54f),
                new(-66f, 0f, 22f), new(+66f, 0f, 22f),
                new(-18f, 17f, -4f), new(+18f, 17f, -4f), new(0f, -15f, -8f),
                new(-30f, 10f, -48f), new(+30f, 10f, -48f), new(-30f, -10f, -48f), new(+30f, -10f, -48f)
            ];
            dict[ShipType.CorsairGunship] = BuildConvexShipBlueprint(ShipType.CorsairGunship, "Corsair Gunship", verts,
                maxEnergy: 175, maxSpeed: 32, laserPower: 30, missiles: 3, bountyTenths: 450, killPoints: 2.25, maxCanisters: 3);
        }

        // 47. Lancer - long spear-hulled bounty hunter built around a spinal laser
        {
            Vector3[] verts =
            [
                new(0f, 0f, 92f),
                new(-10f, 6f, 40f), new(+10f, 6f, 40f), new(-10f, -6f, 40f), new(+10f, -6f, 40f),
                new(-42f, 0f, -22f), new(+42f, 0f, -22f),
                new(0f, 18f, -40f), new(0f, -14f, -40f),
                new(-18f, 7f, -58f), new(+18f, 7f, -58f), new(-18f, -7f, -58f), new(+18f, -7f, -58f)
            ];
            dict[ShipType.Lancer] = BuildConvexShipBlueprint(ShipType.Lancer, "Lancer", verts,
                maxEnergy: 130, maxSpeed: 39, laserPower: 26, missiles: 2, bountyTenths: 300, killPoints: 1.75, maxCanisters: 1);
        }

        // 48. Manta Liner - broad flat-winged passenger liner with a dorsal observation dome
        {
            Vector3[] verts =
            [
                new(0f, 0f, 72f),
                new(-40f, 5f, 30f), new(+40f, 5f, 30f), new(-40f, -5f, 30f), new(+40f, -5f, 30f),
                new(0f, 18f, -6f),
                new(-112f, 0f, -32f), new(+112f, 0f, -32f),
                new(-30f, 12f, -52f), new(+30f, 12f, -52f), new(-30f, -8f, -56f), new(+30f, -8f, -56f)
            ];
            Vector3[] engines = [new(-22f, 2f, -58f), new(0f, 2f, -58f), new(+22f, 2f, -58f)];
            dict[ShipType.MantaLiner] = BuildConvexShipBlueprint(ShipType.MantaLiner, "Manta Liner", verts,
                maxEnergy: 200, maxSpeed: 20, laserPower: 6, missiles: 0, bountyTenths: 0, killPoints: 1.0, maxCanisters: 6,
                overrideEngines: engines);
        }

        // 49. Omega Wraith - Section Omega black-ops stealth interceptor: faceted, wide, low
        {
            Vector3[] verts =
            [
                new(0f, 2f, 72f),
                new(-12f, 7f, 30f), new(+12f, 7f, 30f), new(0f, -8f, 34f),
                new(-72f, -4f, -34f), new(+72f, -4f, -34f),
                new(-22f, 12f, -40f), new(+22f, 12f, -40f),
                new(-24f, -8f, -46f), new(+24f, -8f, -46f), new(0f, 4f, -54f)
            ];
            dict[ShipType.OmegaWraith] = BuildConvexShipBlueprint(ShipType.OmegaWraith, "Omega Wraith", verts,
                maxEnergy: 160, maxSpeed: 43, laserPower: 32, missiles: 3, bountyTenths: 600, killPoints: 3.0, maxCanisters: 1);
        }

        // 50. Persephone Wreck - the 29th-century pioneer ark: a long octagonal hull, cold and dark
        {
            var verts = new List<Vector3> { new(0f, 0f, 176f), new(0f, 0f, -168f) };
            verts.AddRange(Ring(8, 34f, 30f, 120f, MathF.PI / 8f));
            verts.AddRange(Ring(8, 50f, 44f, 20f, MathF.PI / 8f));
            verts.AddRange(Ring(8, 46f, 40f, -120f, MathF.PI / 8f));
            dict[ShipType.PersephoneWreck] = BuildConvexShipBlueprint(ShipType.PersephoneWreck, "Persephone Wreck", verts.ToArray(),
                maxEnergy: 250, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 51. Seed Spire - a Thargoid witchspace seed: a twisting crystal bipyramid
        {
            var verts = new List<Vector3> { new(0f, 0f, 150f), new(0f, 0f, -150f) };
            verts.AddRange(Ring(6, 34f, 34f, 74f, 0f));
            verts.AddRange(Ring(6, 48f, 48f, 0f, MathF.PI / 6f));
            verts.AddRange(Ring(6, 34f, 34f, -74f, 0f));
            // Spire stands "up": rotate z -> y so it towers over the player
            var arr = verts.Select(v => new Vector3(v.X, v.Z, -v.Y)).ToArray();
            dict[ShipType.SeedSpire] = BuildConvexShipBlueprint(ShipType.SeedSpire, "Seed Spire", arr,
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 52. Astral Monolith - a perfectly black slab, 1:4:9, humming at the edge of witchspace
        {
            Vector3[] verts =
            [
                new(-44f, -100f, -11f), new(+44f, -100f, -11f), new(-44f, +100f, -11f), new(+44f, +100f, -11f),
                new(-44f, -100f, +11f), new(+44f, -100f, +11f), new(-44f, +100f, +11f), new(+44f, +100f, +11f)
            ];
            dict[ShipType.AstralMonolith] = BuildConvexShipBlueprint(ShipType.AstralMonolith, "Astral Monolith", verts,
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 53. Star Leviathan - a living void-whale: blunt head, broad body, sweeping fluke
        {
            var verts = new List<Vector3> { new(0f, 4f, 188f) };
            verts.AddRange(Ring(8, 40f, 30f, 130f));
            verts.AddRange(Ring(8, 66f, 44f, 30f));
            verts.AddRange(Ring(8, 44f, 30f, -90f));
            verts.Add(new(-92f, 0f, -170f));
            verts.Add(new(+92f, 0f, -170f));
            verts.Add(new(0f, 0f, -150f));
            dict[ShipType.StarLeviathan] = BuildConvexShipBlueprint(ShipType.StarLeviathan, "Star Leviathan", verts.ToArray(),
                maxEnergy: 255, maxSpeed: 24, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 55. Hermit's Hollow - a big lopsided asteroid, hollowed out and lived in
        {
            var verts = new List<Vector3>();
            const int n = 30;
            float golden = MathF.PI * (3f - MathF.Sqrt(5f));
            for (int i = 0; i < n; i++)
            {
                float y = 1f - 2f * (i + 0.5f) / n;
                float r = MathF.Sqrt(1f - y * y);
                float a = i * golden;
                float jitter = 0.78f + 0.22f * MathF.Abs(MathF.Sin(i * 12.9898f + 4.1414f) * 1.7f % 1f);
                verts.Add(new Vector3(MathF.Cos(a) * r * 170f, y * 120f, MathF.Sin(a) * r * 150f) * jitter);
            }
            dict[ShipType.HermitHollow] = BuildConvexShipBlueprint(ShipType.HermitHollow, "Hermit's Hollow", verts.ToArray(),
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 56. Palace Crown - a noble's orbital palace: tall spire, wide gilded crown, tapering keel
        {
            var verts = new List<Vector3> { new(0f, 200f, 0f), new(0f, -150f, 0f) };
            verts.AddRange(Ring(12, 48f, 48f, 0f).Select(p => new Vector3(p.X, 120f, p.Y)));
            verts.AddRange(Ring(12, 175f, 175f, 0f, MathF.PI / 12f).Select(p => new Vector3(p.X, 26f, p.Y)));
            verts.AddRange(Ring(12, 150f, 150f, 0f).Select(p => new Vector3(p.X, -8f, p.Y)));
            verts.AddRange(Ring(12, 80f, 80f, 0f, MathF.PI / 12f).Select(p => new Vector3(p.X, -78f, p.Y)));
            dict[ShipType.PalaceCrown] = BuildConvexShipBlueprint(ShipType.PalaceCrown, "Palace Crown", verts.ToArray(),
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 57. Derelict Hauler - a dead bulk freighter with a sheared-off, skewed bow
        {
            Vector3[] verts =
            [
                // drive section (rear)
                new(-46f, 34f, -196f), new(+46f, 34f, -196f), new(-46f, -34f, -196f), new(+46f, -34f, -196f),
                // main cargo spine
                new(-58f, 42f, -120f), new(+58f, 42f, -120f), new(-58f, -40f, -120f), new(+58f, -40f, -120f),
                new(-60f, 44f, 40f), new(+56f, 40f, 40f), new(-60f, -42f, 40f), new(+52f, -36f, 34f),
                // sheared bow: torn off at an angle, one side longer than the other
                new(-44f, 30f, 150f), new(-36f, -28f, 168f), new(+18f, 22f, 112f), new(+10f, -20f, 96f),
                // a buckled dorsal plate
                new(-10f, 58f, -40f)
            ];
            dict[ShipType.DerelictHauler] = BuildConvexShipBlueprint(ShipType.DerelictHauler, "Derelict Hauler", verts,
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 58. Caravan Bazaar - a nomad market drum with a fat lantern belt round its middle
        {
            var verts = new List<Vector3> { new(0f, 0f, 176f), new(0f, 0f, -170f) };
            verts.AddRange(Ring(10, 52f, 52f, 140f));
            verts.AddRange(Ring(10, 100f, 100f, 80f, MathF.PI / 10f));
            verts.AddRange(Ring(10, 156f, 140f, 0f));
            verts.AddRange(Ring(10, 100f, 100f, -80f, MathF.PI / 10f));
            verts.AddRange(Ring(10, 62f, 62f, -140f));
            dict[ShipType.CaravanBazaar] = BuildConvexShipBlueprint(ShipType.CaravanBazaar, "Caravan Bazaar", verts.ToArray(),
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 59. Thargoid Hive - the octagonal Thargoid motif grown to station size: a broad faceted
        //     disc with a domed crown and a long drone-spawning keel, rings offset like grown cells
        {
            var verts = new List<Vector3> { new(0f, 150f, 0f), new(0f, -200f, 0f) };
            verts.AddRange(Ring(8, 70f, 70f, 0f).Select(p => new Vector3(p.X, 118f, p.Y)));
            verts.AddRange(Ring(8, 165f, 165f, 0f, MathF.PI / 8f).Select(p => new Vector3(p.X, 58f, p.Y)));
            verts.AddRange(Ring(8, 230f, 230f, 0f).Select(p => new Vector3(p.X, 6f, p.Y)));
            verts.AddRange(Ring(8, 205f, 205f, 0f, MathF.PI / 8f).Select(p => new Vector3(p.X, -34f, p.Y)));
            verts.AddRange(Ring(8, 96f, 96f, 0f).Select(p => new Vector3(p.X, -110f, p.Y)));
            dict[ShipType.ThargoidHive] = BuildConvexShipBlueprint(ShipType.ThargoidHive, "Kryll Hive", verts.ToArray(),
                maxEnergy: 255, maxSpeed: 0, laserPower: 0, missiles: 0, bountyTenths: 0, killPoints: 0.0, maxCanisters: 0);
        }

        // 54. Syndicate Vault Barge - Crimson Syndicate armoured treasury: a fortress with engines
        {
            Vector3[] verts =
            [
                new(-20f, 14f, 112f), new(+20f, 14f, 112f), new(-20f, -14f, 112f), new(+20f, -14f, 112f),
                new(-62f, 30f, 34f), new(+62f, 30f, 34f), new(-62f, -30f, 34f), new(+62f, -30f, 34f),
                new(-62f, 30f, -88f), new(+62f, 30f, -88f), new(-62f, -30f, -88f), new(+62f, -30f, -88f),
                new(0f, 44f, -40f),
                new(-40f, 20f, -112f), new(+40f, 20f, -112f), new(-40f, -20f, -112f), new(+40f, -20f, -112f)
            ];
            Vector3[] engines = [new(-26f, 10f, -114f), new(+26f, 10f, -114f), new(-26f, -10f, -114f), new(+26f, -10f, -114f)];
            dict[ShipType.VaultBarge] = BuildConvexShipBlueprint(ShipType.VaultBarge, "Syndicate Vault Barge", verts,
                maxEnergy: 255, maxSpeed: 22, laserPower: 40, missiles: 6, bountyTenths: 900, killPoints: 4.0, maxCanisters: 10,
                overrideEngines: engines);
        }
    }

    private static int[][] ComputeConvexHullFaceLoops(Vector3[] verts)
    {
        var keptNormals = new List<Vector3>();
        var keptD = new List<float>();
        var faceLoops = new List<int[]>();
        int n = verts.Length;

        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                for (int k = j + 1; k < n; k++)
                {
                    Vector3 rawN = Vector3.Cross(verts[j] - verts[i], verts[k] - verts[i]);
                    if (rawN.LengthSquared() < 1e-2f) continue;

                    Vector3 normal = Vector3.Normalize(rawN);
                    if (Vector3.Dot(normal, verts[i]) < 0f) normal = -normal;

                    float planeD = Vector3.Dot(normal, verts[i]);
                    if (planeD <= 0.5f) continue;

                    bool onHull = true;
                    for (int m = 0; m < n; m++)
                    {
                        if (Vector3.Dot(normal, verts[m]) > planeD + 0.08f)
                        {
                            onHull = false;
                            break;
                        }
                    }
                    if (!onHull) continue;

                    var coplanar = new List<int>(6);
                    for (int m = 0; m < n; m++)
                    {
                        if (Vector3.Dot(normal, verts[m]) >= planeD - 0.15f)
                            coplanar.Add(m);
                    }
                    if (coplanar.Count < 3) continue;

                    // A face is identified by the corners lying on it, not by its normal: comparing normals merged
                    // distinct nearly-parallel faces (the Corvette's fore/aft belly), leaving holes. Same or subset
                    // corner set = same face; a strictly larger set replaces the smaller one.
                    var set = new HashSet<int>(coplanar);
                    int dupOf = -1;
                    bool replace = false;
                    for (int q = 0; q < faceLoops.Count; q++)
                    {
                        if (set.IsSubsetOf(faceLoops[q])) { dupOf = q; break; }
                        if (set.IsSupersetOf(faceLoops[q])) { dupOf = q; replace = true; break; }
                    }
                    if (dupOf >= 0)
                    {
                        if (replace) { faceLoops[dupOf] = coplanar.ToArray(); keptNormals[dupOf] = normal; keptD[dupOf] = planeD; }
                        continue;
                    }

                    keptNormals.Add(normal);
                    keptD.Add(planeD);
                    faceLoops.Add(coplanar.ToArray());
                }
            }
        }

        return faceLoops.ToArray();
    }

    private static (Vector3[] verts, int[][] faces) BuildRingedStationGeometry(int sides, (float z, float r)[] rings)
    {
        var verts = new Vector3[rings.Length * sides];
        for (int r = 0; r < rings.Length; r++)
        {
            for (int k = 0; k < sides; k++)
            {
                float ang = (k + 0.5f) * (2f * MathF.PI / sides);
                verts[r * sides + k] = new Vector3(
                    MathF.Cos(ang) * rings[r].r,
                    MathF.Sin(ang) * rings[r].r,
                    rings[r].z);
            }
        }

        var faceList = new List<int[]>(2 + (rings.Length - 1) * sides);

        // Face 0: front +Z cap; Face 1: rear -Z cap
        var frontCap = new int[sides];
        var rearCap = new int[sides];
        int lastRingOffset = (rings.Length - 1) * sides;
        for (int k = 0; k < sides; k++)
        {
            frontCap[k] = k;
            rearCap[k] = lastRingOffset + k;
        }
        faceList.Add(frontCap);
        faceList.Add(rearCap);

        // Connect adjacent rings with planar trapezoidal/rectangular quads
        for (int r = 0; r < rings.Length - 1; r++)
        {
            int curOff = r * sides;
            int nxtOff = (r + 1) * sides;
            for (int k = 0; k < sides; k++)
            {
                int kNext = (k + 1) % sides;
                faceList.Add([curOff + k, curOff + kNext, nxtOff + kNext, nxtOff + k]);
            }
        }

        return (verts, faceList.ToArray());
    }

    private static ShipBlueprint BuildConvexStationBlueprint(
        ShipType type,
        string name,
        Vector3[] outerVerts,
        int[][] faceLoops,
        float frontSlotZ,
        float slotHalfW = 32f,
        float slotHalfH = 12f)
    {
        return BuildConvexHullBlueprint(
            type, name, outerVerts, faceLoops,
            hasDockingSlot: true, frontSlotZ: frontSlotZ, slotHalfW: slotHalfW, slotHalfH: slotHalfH,
            maxEnergy: 240, maxSpeed: 0, laserPower: 0, missiles: 0,
            bountyTenths: 0, killPoints: 0.0, maxCanisters: 0,
            overrideEngines: null);
    }

    private static ShipBlueprint BuildConvexShipBlueprint(
        ShipType type,
        string name,
        Vector3[] outerVerts,
        byte maxEnergy,
        byte maxSpeed,
        byte laserPower,
        byte missiles,
        ushort bountyTenths,
        double killPoints,
        byte maxCanisters,
        Vector3[]? overrideEngines = null,
        byte newbFlags = 0)
    {
        int[][] faceLoops = ComputeConvexHullFaceLoops(outerVerts);
        return BuildConvexHullBlueprint(
            type, name, outerVerts, faceLoops,
            hasDockingSlot: false, frontSlotZ: 0f, slotHalfW: 0f, slotHalfH: 0f,
            maxEnergy: maxEnergy, maxSpeed: maxSpeed, laserPower: laserPower, missiles: missiles,
            bountyTenths: bountyTenths, killPoints: killPoints, maxCanisters: maxCanisters,
            overrideEngines: overrideEngines, newbFlags: newbFlags);
    }

    private static ShipBlueprint BuildConvexHullBlueprint(
        ShipType type,
        string name,
        Vector3[] outerVerts,
        int[][] faceLoops,
        bool hasDockingSlot,
        float frontSlotZ,
        float slotHalfW,
        float slotHalfH,
        byte maxEnergy,
        byte maxSpeed,
        byte laserPower,
        byte missiles,
        ushort bountyTenths,
        double killPoints,
        byte maxCanisters,
        Vector3[]? overrideEngines,
        byte newbFlags = 0)
    {
        int nOuter = outerVerts.Length;
        var allVerts = new BlueprintVertex[hasDockingSlot ? nOuter + 4 : nOuter];
        for (int v = 0; v < nOuter; v++)
        {
            allVerts[v] = new BlueprintVertex(outerVerts[v], 0, 0, 0, 0, 31);
        }

        if (hasDockingSlot)
        {
            Vector3[] slotPts =
            [
                new(-slotHalfW, -slotHalfH, frontSlotZ),
                new(+slotHalfW, -slotHalfH, frontSlotZ),
                new(+slotHalfW, +slotHalfH, frontSlotZ),
                new(-slotHalfW, +slotHalfH, frontSlotZ)
            ];
            for (int s = 0; s < 4; s++)
            {
                allVerts[nOuter + s] = new BlueprintVertex(slotPts[s], 0, 0, 0, 0, 31);
            }
        }

        // Order each face loop CCW around its outward normal and build exact BlueprintFaces
        var faces = new BlueprintFace[faceLoops.Length];
        var orderedLoops = new int[faceLoops.Length][];
        for (int f = 0; f < faceLoops.Length; f++)
        {
            int[] loop = faceLoops[f];
            Vector3 centroid = Vector3.Zero;
            for (int k = 0; k < loop.Length; k++)
                centroid += outerVerts[loop[k]];
            centroid /= loop.Length;

            Vector3 approxN = Vector3.Normalize(Vector3.Cross(
                outerVerts[loop[1]] - outerVerts[loop[0]],
                outerVerts[loop[2]] - outerVerts[loop[0]]));
            if (Vector3.Dot(approxN, centroid) < 0f) approxN = -approxN;
            Vector3 nUnit = approxN;

            Vector3 refUp = MathF.Abs(nUnit.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            Vector3 u = Vector3.Normalize(Vector3.Cross(refUp, nUnit));
            Vector3 vAxis = Vector3.Cross(nUnit, u);
            orderedLoops[f] = loop
                .OrderBy(idx =>
                {
                    Vector3 d = outerVerts[idx] - centroid;
                    return MathF.Atan2(Vector3.Dot(d, vAxis), Vector3.Dot(d, u));
                })
                .ToArray();

            float planeDist = MathF.Abs(Vector3.Dot(nUnit, outerVerts[orderedLoops[f][0]]));
            faces[f] = new BlueprintFace(nUnit * planeDist, 31);
        }

        // Pair shared undirected outer edges to their 2 adjacent faces
        var edgeMap = new Dictionary<(int a, int b), List<int>>();
        for (int f = 0; f < orderedLoops.Length; f++)
        {
            int[] loop = orderedLoops[f];
            for (int k = 0; k < loop.Length; k++)
            {
                int vA = loop[k];
                int vB = loop[(k + 1) % loop.Length];
                var key = vA < vB ? (vA, vB) : (vB, vA);
                if (!edgeMap.TryGetValue(key, out var fl))
                {
                    fl = new List<int>(2);
                    edgeMap[key] = fl;
                }
                if (!fl.Contains(f)) fl.Add(f);
            }
        }

        var edges = new List<BlueprintEdge>(edgeMap.Count + (hasDockingSlot ? 4 : 0));
        foreach (var (key, fl) in edgeMap)
        {
            byte f1 = (byte)fl[0];
            byte f2 = (byte)(fl.Count > 1 ? fl[1] : fl[0]);
            edges.Add(new BlueprintEdge(31, f1, f2, (byte)key.a, (byte)key.b));
        }

        if (hasDockingSlot)
        {
            for (int s = 0; s < 4; s++)
            {
                byte v1 = (byte)(nOuter + s);
                byte v2 = (byte)(nOuter + ((s + 1) & 3));
                edges.Add(new BlueprintEdge(31, 0, 0, v1, v2));
            }
        }

        var edgeArr = edges.ToArray();
        BuildFacePolygons(allVerts, edgeArr, faces, out int[][] facePolygons, out int[][] faceInsetQuads, out Vector2[][] faceUVs);

        float maxR = 16f;
        for (int v = 0; v < allVerts.Length; v++)
            maxR = MathF.Max(maxR, allVerts[v].Position.Length());

        BuildMountPoints(type, allVerts, out Vector3[] engineMounts, out Vector3? portWing, out Vector3? stbdWing);
        if (overrideEngines is { Length: > 0 })
            engineMounts = overrideEngines;

        return new ShipBlueprint
        {
            Type = type,
            Name = name,
            MaxCanisters = maxCanisters,
            TargetableArea = (ushort)(hasDockingSlot ? 250 : 140),
            MaxEdgeCount = (byte)Math.Min(255, edgeArr.Length),
            GunVertex = 0,
            ExplosionCount = (byte)(hasDockingSlot ? 31 : 22),
            BountyTenths = bountyTenths,
            VisibilityDistance = 255,
            MaxEnergy = maxEnergy,
            MaxSpeed = maxSpeed,
            NormalScaleShift = 0,
            LaserPower = laserPower,
            Missiles = missiles,
            DefaultNewbFlags = newbFlags,
            KillPoints = killPoints,
            Vertices = allVerts,
            Edges = edgeArr,
            Faces = faces,
            BoundingRadius = maxR,
            FacePolygons = facePolygons,
            FaceInsetQuads = faceInsetQuads,
            FaceUVs = faceUVs,
            EngineMounts = engineMounts,
            PortWingtip = portWing,
            StarboardWingtip = stbdWing
        };
    }

    private static void BuildMountPoints(
        ShipType type,
        BlueprintVertex[] vertices,
        out Vector3[] engineMounts,
        out Vector3? portWing,
        out Vector3? stbdWing)
    {
        engineMounts = [];
        portWing = null;
        stbdWing = null;

        if (vertices.Length == 0) return;

        bool isStationOrInert = IsStationType(type)
            || IsEnginelessStoryHull(type)
            || type is ShipType.AlloyPlate or ShipType.CargoCanister
            or ShipType.Boulder or ShipType.Asteroid or ShipType.Splinter or ShipType.RockHermit;
        if (isStationOrInert) return;

        float minZ = float.MaxValue;
        float minX = float.MaxValue, maxX = float.MinValue;
        Vector3 portV = Vector3.Zero, stbdV = Vector3.Zero;

        foreach (var bv in vertices)
        {
            var p = bv.Position;
            if (p.Z < minZ) minZ = p.Z;
            if (p.X < minX) { minX = p.X; portV = p; }
            if (p.X > maxX) { maxX = p.X; stbdV = p; }
        }

        if (type != ShipType.Missile && type != ShipType.EscapePod && (maxX - minX) >= 32f)
        {
            portWing = portV;
            stbdWing = stbdV;
        }

        float rearMaxAbsX = 0f;
        float rearYSum = 0f;
        int rearCount = 0;
        foreach (var bv in vertices)
        {
            var p = bv.Position;
            if (p.Z <= minZ + 12f)
            {
                if (MathF.Abs(p.X) > rearMaxAbsX) rearMaxAbsX = MathF.Abs(p.X);
                rearYSum += p.Y;
                rearCount++;
            }
        }
        float yAvg = rearCount > 0 ? rearYSum / rearCount : 0f;

        if (type != ShipType.Missile && type != ShipType.EscapePod && rearMaxAbsX >= 14f)
        {
            float xOff = Math.Clamp(rearMaxAbsX * 0.36f, 7f, 26f);
            engineMounts =
            [
                new Vector3(-xOff, yAvg, minZ - 2f),
                new Vector3(+xOff, yAvg, minZ - 2f)
            ];
        }
        else
        {
            engineMounts = [new Vector3(0f, yAvg, minZ - 2f)];
        }
    }

    private static void BuildFacePolygons(
        BlueprintVertex[] vertices,
        BlueprintEdge[] edges,
        BlueprintFace[] faces,
        out int[][] facePolygons,
        out int[][] faceInsetQuads,
        out Vector2[][] faceUVs)
    {
        facePolygons = new int[faces.Length][];
        faceInsetQuads = new int[faces.Length][];
        faceUVs = new Vector2[faces.Length][];

        for (int f = 0; f < faces.Length; f++)
        {
            var outer = new HashSet<int>();
            var inset = new HashSet<int>();
            var outerEdges = new List<(int a, int b)>();

            foreach (var e in edges)
            {
                bool hasF = e.Face1 == f || e.Face2 == f;
                if (!hasF) continue;

                if (e.Face1 != e.Face2)
                {
                    outerEdges.Add((e.Vertex1, e.Vertex2));
                }
                else
                {
                    inset.Add(e.Vertex1);
                    inset.Add(e.Vertex2);
                }
            }

            // Prune dangling line details (e.g. the Cobra's gun barrel, a single edge poking out of the nose):
            // a real face outline visits every corner twice, so strip vertices with < 2 edges until stable.
            PruneDanglingEdges(outerEdges);
            foreach (var (a, b) in outerEdges) { outer.Add(a); outer.Add(b); }

            bool usedOuterSplit = outer.Count >= 3;
            if (!usedOuterSplit)
            {
                foreach (var e in edges)
                {
                    if (e.Face1 == f || e.Face2 == f)
                    {
                        outer.Add(e.Vertex1);
                        outer.Add(e.Vertex2);
                    }
                }
            }

            if (outer.Count < 3)
            {
                for (int v = 0; v < vertices.Length; v++)
                {
                    var bv = vertices[v];
                    if (bv.Face1 == f || bv.Face2 == f || bv.Face3 == f || bv.Face4 == f)
                        outer.Add(v);
                }
            }

            Vector3 normal = faces[f].Normal;
            facePolygons[f] = SortLoop(outer, vertices, normal, out Vector2[] uvs);
            faceUVs[f] = uvs;
            faceInsetQuads[f] = (usedOuterSplit && inset.Count >= 3)
                ? SortLoop(inset, vertices, normal, out _)
                : [];
        }
    }

    private static void PruneDanglingEdges(List<(int a, int b)> edgeList)
    {
        bool changed = true;
        while (changed && edgeList.Count > 3)
        {
            changed = false;
            var degree = new Dictionary<int, int>();
            foreach (var (a, b) in edgeList)
            {
                degree[a] = degree.GetValueOrDefault(a) + 1;
                degree[b] = degree.GetValueOrDefault(b) + 1;
            }
            int removed = edgeList.RemoveAll(e => degree[e.a] < 2 || degree[e.b] < 2);
            if (removed > 0 && edgeList.Count >= 3) changed = true;
        }
    }

    /// <summary>
    /// Ship-wide box-projected texture coordinates: every face samples the panel grid from the same model-space
    /// lattice (projected along its dominant axis), so panel seams and livery bands continue across shared edges
    /// instead of restarting at each face's centre.
    /// </summary>
    public static Vector2 HullUV(Vector3 p, Vector3 n)
    {
        float ax = MathF.Abs(n.X), ay = MathF.Abs(n.Y), az = MathF.Abs(n.Z);
        Vector2 uv = az >= ax && az >= ay ? new Vector2(p.X, p.Y)
                   : ax >= ay ? new Vector2(p.Y, p.Z)
                   : new Vector2(p.X, p.Z);
        return uv / 40f;
    }

    private static int[] SortLoop(HashSet<int> indices, BlueprintVertex[] vertices, Vector3 rawNormal, out Vector2[] uvs)
    {
        if (indices.Count < 3 || rawNormal.LengthSquared() < 1e-4f)
        {
            uvs = [];
            return [];
        }

        Vector3 centroid = Vector3.Zero;
        foreach (int idx in indices)
            centroid += vertices[idx].Position;
        centroid /= indices.Count;

        Vector3 n = Vector3.Normalize(rawNormal);
        Vector3 refUp = MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 u = Vector3.Normalize(Vector3.Cross(refUp, n));
        Vector3 v = Vector3.Cross(n, u);

        int[] sorted = indices
            .OrderBy(idx =>
            {
                Vector3 d = vertices[idx].Position - centroid;
                return MathF.Atan2(Vector3.Dot(d, v), Vector3.Dot(d, u));
            })
            .ToArray();

        uvs = new Vector2[sorted.Length];
        for (int k = 0; k < sorted.Length; k++)
        {
            uvs[k] = HullUV(vertices[sorted[k]].Position, n);
        }

        return sorted;
    }
}
