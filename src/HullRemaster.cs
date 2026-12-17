using System.Numerics;

namespace Alite;

/// <summary>Per-polygon surface flag, carried to the hull shader in vertex-colour alpha.</summary>
public enum DetailSurface : byte
{
    Hull = 255,
    Glass = 150,     // cockpit canopy: dark, glossy, faint interior glow
    Dark = 60        // nacelle throats / gun bores: matte black
}

/// <summary>A high-polygon "Remastered" hull, generated from a Classic blueprint. Render-only: physics keeps the Classic hull.</summary>
public sealed class DetailMesh
{
    public required Vector3[] Verts { get; init; }
    public required int[][] Polys { get; init; }
    public required Vector3[] Normals { get; init; }
    public required Vector2[][] UVs { get; init; }
    public required DetailSurface[] Surfaces { get; init; }
    public required Vector3[] Centers { get; init; }
    /// <summary>How far engine glows/plumes move along Z so they sit on the nacelle tips instead of the hull.</summary>
    public float EngineZShift { get; init; }
    public int PolyCount => Polys.Length;
}

/// <summary>
/// Builds Remastered hulls procedurally so every ship keeps its classic silhouette but gains real surface detail:
/// each face becomes a raised armour plate with bevelled rims and (when large enough) a recessed inner panel;
/// ships additionally get engine nacelles at their thrusters, a faceted cockpit canopy and a gun barrel.
/// </summary>
public static class HullRemaster
{
    /// <summary>Player setting: draw Remastered hulls instead of Classic ones (Wireframe style always uses Classic).</summary>
    public static bool UseRemastered { get; set; } = true;
    /// <summary>Draw every ship as a classic vector wireframe (overrides Remastered/Classic hull shading).</summary>
    public static bool WireframeShips { get; set; }

    /// <summary>The ship-model option as one value: 0 = Remastered, 1 = Classic C64, 2 = Wireframe.</summary>
    public static int ModelChoice
    {
        get => WireframeShips ? 2 : UseRemastered ? 0 : 1;
        set
        {
            WireframeShips = value == 2;
            if (value == 0) UseRemastered = true;
            else if (value == 1) UseRemastered = false;   // wireframe keeps the shaded choice for when you switch back
        }
    }

    public static string ModelLabel => ModelChoice switch { 2 => "WIREFRAME", 1 => "CLASSIC (LOW-POLY)", _ => "REMASTERED (HIGH DETAIL)" };

    private static readonly Dictionary<ShipType, DetailMesh> Meshes = new();

    public static DetailMesh? Get(ShipType type) => UseRemastered && Meshes.TryGetValue(type, out var m) ? m : null;
    public static DetailMesh? GetAlways(ShipType type) => Meshes.TryGetValue(type, out var m) ? m : null;
    public static int MeshCount => Meshes.Count;

    /// <summary>Hulls that stay Classic on purpose: the perfectly smooth / organic story pieces.</summary>
    public static bool KeepsClassicHull(ShipType t) => t is
        ShipType.AstralMonolith or ShipType.SeedSpire or ShipType.StarLeviathan;

    public static bool IsRock(ShipType t) => t is
        ShipType.Asteroid or ShipType.Boulder or ShipType.Splinter or ShipType.RockHermit or ShipType.HermitHollow;

    private static bool IsSmallProp(ShipType t) => t is
        ShipType.CargoCanister or ShipType.AlloyPlate or ShipType.Missile or ShipType.EscapePod;

    public static void BuildAll(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints)
    {
        Meshes.Clear();
        foreach (var (type, bp) in blueprints)
        {
            if (KeepsClassicHull(type)) continue;
            var mesh = Build(bp);
            if (mesh != null) Meshes[type] = mesh;
        }
    }

    // ───────────────────────────── builder ─────────────────────────────

    private sealed class Builder
    {
        public readonly List<Vector3> V = new();
        public readonly List<int[]> P = new();
        public readonly List<Vector3> Hint = new();      // outward direction hint per polygon
        public readonly List<DetailSurface> S = new();

        public int Add(Vector3 p) { V.Add(p); return V.Count - 1; }
        public void Poly(int[] idx, Vector3 outwardHint, DetailSurface s = DetailSurface.Hull)
        {
            if (idx.Length < 3) return;
            P.Add(idx); Hint.Add(outwardHint); S.Add(s);
        }
    }

    public static DetailMesh? Build(ShipBlueprint bp)
    {
        if (bp.FacePolygons.Length == 0 || bp.Vertices.Length < 4) return null;
        if (IsRock(bp.Type)) return BuildRock(bp);
        var b = new Builder();
        float R = bp.BoundingRadius;
        bool station = ShipBlueprintLoader.IsStationType(bp.Type);
        bool prop = IsSmallProp(bp.Type);
        Vector3 bodyCenter = Vector3.Zero;
        foreach (var v in bp.Vertices) bodyCenter += v.Position;
        bodyCenter /= bp.Vertices.Length;

        for (int f = 0; f < bp.FacePolygons.Length; f++)
        {
            int[] loop = bp.FacePolygons[f];
            if (loop.Length < 3) continue;
            Vector3[] pts = loop.Select(i => bp.Vertices[i].Position).ToArray();
            Vector3 c = Centroid(pts);
            Vector3 n = Newell(pts);
            if (n.LengthSquared() < 1e-8f) continue;
            n = Vector3.Normalize(n);
            Vector3 stored = bp.Faces[f].Normal;
            Vector3 hint = stored.LengthSquared() > 1e-6f ? stored : c - bodyCenter;
            if (Vector3.Dot(n, hint) < 0f) { n = -n; Array.Reverse(pts); }

            float rIn = InRadius(pts, c);
            float bevel = Math.Min(rIn * 0.32f, R * (prop ? 0.07f : 0.045f));
            Vector3[]? innerFlat = bevel >= 0.35f && rIn >= 1.5f ? Inset(pts, n, bevel) : null;
            if (innerFlat == null)
            {
                b.Poly(pts.Select(b.Add).ToArray(), n);
                continue;
            }
            float lift = bevel * 0.6f;

            int k = pts.Length;
            int[] outer = pts.Select(b.Add).ToArray();
            Vector3[] innerP = innerFlat.Select(p => p + n * lift).ToArray();
            int[] inner = innerP.Select(b.Add).ToArray();

            // Bevelled rims: outer edge (shared exactly with the neighbouring face) up to the raised plate
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k;
                Vector3 edgeMid = (pts[i] + pts[j]) * 0.5f;
                b.Poly([outer[i], outer[j], inner[j], inner[i]], n + Vector3.Normalize(edgeMid - c) * 0.8f);
            }

            // Constant-width frame around a recessed inner panel (only where the face is broad enough)
            float frame = R * 0.035f;
            Vector3[]? panel = !prop && !(station && f == 0) && rIn - bevel > frame * 2.2f && rIn > R * 0.07f
                ? Inset(innerFlat, n, frame) : null;
            if (panel == null)
            {
                b.Poly(inner, n);
                continue;
            }

            float depth = lift * 0.9f;
            Vector3[] frameP = panel.Select(p => p + n * lift).ToArray();
            Vector3[] floorP = panel.Select(p => p + n * (lift - depth)).ToArray();
            int[] fr = frameP.Select(b.Add).ToArray();
            int[] fl = floorP.Select(b.Add).ToArray();
            for (int i = 0; i < k; i++)
            {
                int j = (i + 1) % k;
                b.Poly([inner[i], inner[j], fr[j], fr[i]], n);
                Vector3 edgeMid = (frameP[i] + frameP[j]) * 0.5f;
                b.Poly([fr[i], fr[j], fl[j], fl[i]], Vector3.Normalize(c - edgeMid) + n * 0.2f);
            }
            b.Poly(fl, n);
        }

        bool isShip = !station && !prop && !ShipBlueprintLoader.IsEnginelessStoryHull(bp.Type)
                      && bp.Type is not (ShipType.Thargoid or ShipType.Thargon);
        float engineShift = 0f;
        if (isShip)
        {
            if (bp.EngineMounts.Length > 0)
            {
                float rN = Math.Clamp(R * 0.045f, 1.6f, 6f) * (bp.EngineMounts.Length > 2 ? 0.85f : 1f);
                engineShift = -rN * 1.7f;
            }
            AddNacelles(b, bp, R);
            AddCanopy(b, bp, R, bodyCenter);
            if (bp.LaserPower > 0) AddGunBarrel(b, bp, R);
        }

        return Finish(b, engineShift);
    }

    /// <summary>
    /// Rocks get no armour plating: every face is finely triangulated and the surface is pushed in and out with
    /// fractal noise plus a handful of rimmed impact craters, giving a lumpy, faceted, natural silhouette. Displacement
    /// is a pure function of position, so vertices shared along face edges land in exactly the same place (no cracks).
    /// </summary>
    private static DetailMesh BuildRock(ShipBlueprint bp)
    {
        var b = new Builder();
        float R = bp.BoundingRadius;
        int seed = (int)bp.Type * 7919;
        Vector3 center = Vector3.Zero;
        foreach (var v in bp.Vertices) center += v.Position;
        center /= bp.Vertices.Length;

        // Crater directions + angular radius, fixed per rock type
        var rng = new Random(seed);
        int craterCount = bp.Type == ShipType.Splinter ? 2 : 6;
        var craters = new (Vector3 dir, float radius, float depth)[craterCount];
        for (int i = 0; i < craterCount; i++)
        {
            var d = new Vector3(rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1);
            craters[i] = (Vector3.Normalize(d + new Vector3(0.001f, 0, 0)), 0.22f + rng.NextSingle() * 0.28f, 0.05f + rng.NextSingle() * 0.06f);
        }

        Vector3 Displace(Vector3 p)
        {
            Vector3 rel = p - center;
            float len = rel.Length();
            if (len < 1e-4f) return p;
            Vector3 dir = rel / len;
            float f = 3.2f / R;
            float lump = Fbm(p * f, seed) * 0.16f + Fbm(p * f * 3.1f, seed + 17) * 0.05f;
            float crater = 0f;
            foreach (var (cd, cr, depth) in craters)
            {
                float ang = MathF.Acos(Math.Clamp(Vector3.Dot(dir, cd), -1f, 1f)) / cr;   // 0 at crater centre, 1 at rim
                if (ang < 1f) crater -= depth * (1f - ang * ang);                         // bowl
                else if (ang < 1.35f) crater += depth * 0.45f * (1f - (ang - 1f) / 0.35f); // raised rim
            }
            return center + dir * (len * (1f + lump + crater));
        }

        float targetEdge = R * 0.16f;
        foreach (int[] loop in bp.FacePolygons)
        {
            if (loop.Length < 3) continue;
            Vector3[] pts = loop.Select(i => bp.Vertices[i].Position).ToArray();
            Vector3 faceN = Newell(pts);
            if (faceN.LengthSquared() < 1e-8f) continue;
            faceN = Vector3.Normalize(faceN);
            if (Vector3.Dot(faceN, Centroid(pts) - center) < 0f) { faceN = -faceN; Array.Reverse(pts); }

            // Fan-triangulate, then split each triangle into an n x n grid of small triangles
            for (int t = 1; t < pts.Length - 1; t++)
            {
                Vector3 a = pts[0], bb = pts[t], c = pts[t + 1];
                float longest = MathF.Max(Vector3.Distance(a, bb), MathF.Max(Vector3.Distance(bb, c), Vector3.Distance(c, a)));
                int n = Math.Clamp((int)MathF.Ceiling(longest / targetEdge), 1, 7);
                var grid = new int[n + 1][];
                for (int i = 0; i <= n; i++)
                {
                    grid[i] = new int[n + 1 - i];
                    for (int j = 0; j <= n - i; j++)
                    {
                        Vector3 p = a + (bb - a) * (i / (float)n) + (c - a) * (j / (float)n);
                        grid[i][j] = b.Add(Displace(p));
                    }
                }
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n - i; j++)
                    {
                        b.Poly([grid[i][j], grid[i + 1][j], grid[i][j + 1]], faceN);
                        if (j + 1 <= n - i - 1)
                            b.Poly([grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]], faceN);
                    }
            }
        }
        return Finish(b, 0f);
    }

    private static float Hash3(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + seed * 144665);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF * 2f - 1f;
        }
    }

    /// <summary>Smooth 3D value noise in [-1, 1].</summary>
    private static float ValueNoise(Vector3 p, int seed)
    {
        int x0 = (int)MathF.Floor(p.X), y0 = (int)MathF.Floor(p.Y), z0 = (int)MathF.Floor(p.Z);
        float fx = p.X - x0, fy = p.Y - y0, fz = p.Z - z0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float L(float a, float c, float t) => a + (c - a) * t;
        float x00 = L(Hash3(x0, y0, z0, seed), Hash3(x0 + 1, y0, z0, seed), fx);
        float x10 = L(Hash3(x0, y0 + 1, z0, seed), Hash3(x0 + 1, y0 + 1, z0, seed), fx);
        float x01 = L(Hash3(x0, y0, z0 + 1, seed), Hash3(x0 + 1, y0, z0 + 1, seed), fx);
        float x11 = L(Hash3(x0, y0 + 1, z0 + 1, seed), Hash3(x0 + 1, y0 + 1, z0 + 1, seed), fx);
        return L(L(x00, x10, fy), L(x01, x11, fy), fz);
    }

    private static float Fbm(Vector3 p, int seed) =>
        ValueNoise(p, seed) * 0.6f + ValueNoise(p * 2.03f, seed + 1) * 0.28f + ValueNoise(p * 4.1f, seed + 2) * 0.12f;

    private static void AddNacelles(Builder b, ShipBlueprint bp, float R)
    {
        float rN = Math.Clamp(R * 0.045f, 1.6f, 6f);
        if (bp.EngineMounts.Length > 2) rN *= 0.85f;
        const int Seg = 10;
        foreach (var m in bp.EngineMounts)
        {
            // Nacelles stick OUT of the stern (never embedded in the hull, which painter's sorting can't resolve)
            float zFront = m.Z + 1.5f;
            float zRear = m.Z - rN * 1.7f;
            var rear = new int[Seg];
            var lip = new int[Seg];
            var front = new int[Seg];
            var throat = new int[Seg];
            for (int i = 0; i < Seg; i++)
            {
                float a = i * MathF.Tau / Seg;
                var dir = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f);
                lip[i] = b.Add(new Vector3(m.X, m.Y, zRear) + dir * rN * 1.15f);
                rear[i] = b.Add(new Vector3(m.X, m.Y, zRear + rN * 0.5f) + dir * rN);
                front[i] = b.Add(new Vector3(m.X, m.Y, zFront) + dir * rN * 0.92f);
                throat[i] = b.Add(new Vector3(m.X, m.Y, zRear + 0.35f) + dir * rN * 0.8f);
            }
            for (int i = 0; i < Seg; i++)
            {
                int j = (i + 1) % Seg;
                float a = (i + 0.5f) * MathF.Tau / Seg;
                var radial = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f);
                b.Poly([rear[i], rear[j], front[j], front[i]], radial);                          // barrel
                b.Poly([lip[i], lip[j], rear[j], rear[i]], radial - Vector3.UnitZ * 0.6f);       // flared bell
                b.Poly([throat[i], throat[j], lip[j], lip[i]], -Vector3.UnitZ, DetailSurface.Dark); // nozzle ring
            }
            b.Poly(throat.Reverse().ToArray(), -Vector3.UnitZ, DetailSurface.Dark);
            b.Poly(front.Reverse().ToArray(), Vector3.UnitZ);
        }
    }

    private static void AddCanopy(Builder b, ShipBlueprint bp, float R, Vector3 bodyCenter)
    {
        // Pick the forward-most upward-facing face as the cockpit deck
        int best = -1;
        float bestScore = float.MinValue;
        for (int f = 0; f < bp.FacePolygons.Length; f++)
        {
            int[] loop = bp.FacePolygons[f];
            if (loop.Length < 3) continue;
            var pts = loop.Select(i => bp.Vertices[i].Position).ToArray();
            var n = Newell(pts);
            if (n.LengthSquared() < 1e-8f) continue;
            n = Vector3.Normalize(n);
            var c = Centroid(pts);
            if (Vector3.Dot(n, c - bodyCenter) < 0f) n = -n;
            if (n.Y < 0.55f) continue;
            float score = c.Z + InRadius(pts, c) * 0.8f;
            if (score > bestScore) { bestScore = score; best = f; }
        }
        if (best < 0) return;

        var face = bp.FacePolygons[best].Select(i => bp.Vertices[i].Position).ToArray();
        Vector3 fc = Centroid(face);
        Vector3 fn = Vector3.Normalize(Newell(face));
        if (Vector3.Dot(fn, fc - bodyCenter) < 0f) fn = -fn;
        float rIn = InRadius(face, fc);
        float ax = Math.Min(rIn * 0.42f, R * 0.11f);
        if (ax < 1.5f) return;

        // In-plane axes: "forward" is +Z projected onto the deck
        Vector3 fwd = Vector3.UnitZ - fn * Vector3.Dot(Vector3.UnitZ, fn);
        fwd = fwd.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(fwd);
        Vector3 right = Vector3.Normalize(Vector3.Cross(fn, fwd));
        float az = ax * 1.55f;
        float lift = Math.Min(rIn * 0.22f, R * 0.032f) * 0.45f;
        Vector3 baseC = fc + fwd * (rIn * 0.12f) + fn * lift;
        float h = ax * 0.62f;
        const int Seg = 10;
        var ring0 = new int[Seg];
        var ring1 = new int[Seg];
        var ring2 = new int[Seg];
        for (int i = 0; i < Seg; i++)
        {
            float a = i * MathF.Tau / Seg;
            Vector3 d = right * MathF.Cos(a) * ax + fwd * MathF.Sin(a) * az;
            ring0[i] = b.Add(baseC + d);
            ring1[i] = b.Add(baseC + d * 0.82f + fn * h * 0.62f);
            ring2[i] = b.Add(baseC + d * 0.45f + fn * h);
        }
        for (int i = 0; i < Seg; i++)
        {
            int j = (i + 1) % Seg;
            float a = (i + 0.5f) * MathF.Tau / Seg;
            Vector3 d = Vector3.Normalize(right * MathF.Cos(a) + fwd * MathF.Sin(a));
            b.Poly([ring0[i], ring0[j], ring1[j], ring1[i]], d + fn * 0.4f, DetailSurface.Glass);
            b.Poly([ring1[i], ring1[j], ring2[j], ring2[i]], d * 0.6f + fn, DetailSurface.Glass);
        }
        b.Poly(ring2, fn, DetailSurface.Glass);
    }

    private static void AddGunBarrel(Builder b, ShipBlueprint bp, float R)
    {
        // Forward-most vertex near the centreline is the gun mount
        Vector3 g = bp.Vertices.Select(v => v.Position).OrderByDescending(p => p.Z - MathF.Abs(p.X) * 0.6f).First();
        float w = Math.Clamp(R * 0.014f, 0.6f, 2.2f);
        float len = R * 0.14f;
        const int Seg = 6;
        var back = new int[Seg];
        var tip = new int[Seg];
        var bore = new int[Seg];
        for (int i = 0; i < Seg; i++)
        {
            float a = i * MathF.Tau / Seg;
            var d = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f) * w;
            back[i] = b.Add(g + d - Vector3.UnitZ * 0.5f);
            tip[i] = b.Add(g + d + Vector3.UnitZ * len);
            bore[i] = b.Add(g + d * 0.5f + Vector3.UnitZ * (len + 0.05f));
        }
        for (int i = 0; i < Seg; i++)
        {
            int j = (i + 1) % Seg;
            float a = (i + 0.5f) * MathF.Tau / Seg;
            b.Poly([back[i], back[j], tip[j], tip[i]], new Vector3(MathF.Cos(a), MathF.Sin(a), 0f));
            b.Poly([tip[i], tip[j], bore[j], bore[i]], Vector3.UnitZ);
        }
        b.Poly(bore, Vector3.UnitZ, DetailSurface.Dark);
    }

    private static DetailMesh Finish(Builder b, float engineShift)
    {
        int n = b.P.Count;
        var polys = new int[n][];
        var normals = new Vector3[n];
        var uvs = new Vector2[n][];
        var centers = new Vector3[n];
        var verts = b.V.ToArray();
        for (int i = 0; i < n; i++)
        {
            int[] loop = b.P[i];
            var pts = loop.Select(x => verts[x]).ToArray();
            Vector3 nn = Newell(pts);
            nn = nn.LengthSquared() < 1e-10f ? Vector3.Normalize(b.Hint[i]) : Vector3.Normalize(nn);
            if (Vector3.Dot(nn, b.Hint[i]) < 0f) { nn = -nn; loop = loop.Reverse().ToArray(); }
            polys[i] = loop;
            normals[i] = nn;
            centers[i] = Centroid(loop.Select(x => verts[x]).ToArray());
            uvs[i] = loop.Select(x => ShipBlueprintLoader.HullUV(verts[x], nn)).ToArray();
        }
        return new DetailMesh { Verts = verts, Polys = polys, Normals = normals, UVs = uvs, Surfaces = b.S.ToArray(), Centers = centers, EngineZShift = engineShift };
    }

    // ───────────────────────────── geometry helpers ─────────────────────────────

    /// <summary>
    /// True constant-width inset of a convex planar polygon: every edge moves inward by <paramref name="d"/> and
    /// adjacent offset edges are intersected. Returns null if the inset would collapse or flip the polygon.
    /// </summary>
    private static Vector3[]? Inset(Vector3[] pts, Vector3 n, float d)
    {
        int k = pts.Length;
        var res = new Vector3[k];
        for (int i = 0; i < k; i++)
        {
            Vector3 prev = pts[(i - 1 + k) % k], cur = pts[i], next = pts[(i + 1) % k];
            Vector3 e1 = cur - prev, e2 = next - cur;
            if (e1.LengthSquared() < 1e-6f || e2.LengthSquared() < 1e-6f) return null;
            Vector3 m1 = Vector3.Normalize(Vector3.Cross(n, Vector3.Normalize(e1)));   // inward for CCW loops
            Vector3 m2 = Vector3.Normalize(Vector3.Cross(n, Vector3.Normalize(e2)));
            float denom = 1f + Vector3.Dot(m1, m2);
            if (denom < 0.15f) return null;                                           // razor-sharp corner
            res[i] = cur + (m1 + m2) * (d / denom);
        }
        // Reject collapsed/flipped results: each inset edge must keep its original direction and length sign
        for (int i = 0; i < k; i++)
        {
            Vector3 o = pts[(i + 1) % k] - pts[i];
            Vector3 q = res[(i + 1) % k] - res[i];
            if (Vector3.Dot(o, q) <= o.LengthSquared() * 0.05f) return null;
        }
        return res;
    }

    private static Vector3 Centroid(Vector3[] pts)
    {
        Vector3 c = Vector3.Zero;
        foreach (var p in pts) c += p;
        return c / pts.Length;
    }

    /// <summary>Newell's method: robust polygon normal (length = 2 x area), works for slightly non-planar loops.</summary>
    private static Vector3 Newell(Vector3[] pts)
    {
        Vector3 n = Vector3.Zero;
        for (int i = 0; i < pts.Length; i++)
        {
            Vector3 a = pts[i], c = pts[(i + 1) % pts.Length];
            n.X += (a.Y - c.Y) * (a.Z + c.Z);
            n.Y += (a.Z - c.Z) * (a.X + c.X);
            n.Z += (a.X - c.X) * (a.Y + c.Y);
        }
        return n;
    }

    /// <summary>Smallest distance from the centroid to any edge line - how far a uniform inset can go safely.</summary>
    private static float InRadius(Vector3[] pts, Vector3 c)
    {
        float best = float.MaxValue;
        for (int i = 0; i < pts.Length; i++)
        {
            Vector3 a = pts[i], d = pts[(i + 1) % pts.Length] - a;
            float len2 = d.LengthSquared();
            if (len2 < 1e-6f) continue;
            float t = Vector3.Dot(c - a, d) / len2;
            best = MathF.Min(best, Vector3.Distance(c, a + d * t));
        }
        return best == float.MaxValue ? 0f : best;
    }
}
