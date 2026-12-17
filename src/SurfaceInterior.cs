using System.Numerics;

namespace Alite;

public enum SurfaceZone { Surface, Factory, Cave }

/// <summary>Decoration inside a factory or cave (collision comes from the cell grid).</summary>
public struct InteriorProp
{
    /// <summary>0 machine, 1 conveyor, 2 pipe, 3 stalactite, 4 stalagmite, 5 crystal cluster, 6 cave mushroom, 7 crate stack, 8 vat, 9 lamp</summary>
    public int Kind;
    public Vector3 Pos;
    public Vector3 Size;
    public float Yaw;
    public int Variant;
}

/// <summary>
/// A walk-in interior of a ground site, built on a cell grid: an abandoned automated <b>factory</b> (rooms joined by
/// corridors, machines, conveyors, ceiling lamps, a reactor core room) or a <b>cave</b> (cellular-automaton tunnels with
/// uneven floor and ceiling, stalactites and glowing crystals). The grid gives collision, ray casts, line of sight and
/// a flow field that lets crawling enemies find their way around walls.
/// Coordinates are local to the interior: cell (i, j) spans x in [i*Cell, (i+1)*Cell], z in [j*Cell, (j+1)*Cell].
/// </summary>
public sealed class SurfaceInterior
{
    public readonly SurfaceZone Kind;
    public readonly int W, H;
    public readonly float Cell;
    /// <summary>0 = rock / wall, 1 = floor, 2 = machine (solid, drawn as equipment).</summary>
    public readonly byte[] Cells;
    private readonly float[] _floor;   // (W+1)*(H+1) vertex heights
    private readonly float[] _ceil;
    public readonly List<InteriorProp> Props = [];
    /// <summary>Light sources (ceiling lamps, glowing crystals).</summary>
    public readonly List<(Vector3 Pos, Vector3 Color)> Lights = [];
    public Vector3 EntrancePos { get; private set; }
    public float EntranceYaw { get; private set; }
    /// <summary>Stand here and press [E] to go back outside.</summary>
    public Vector3 ExitPos { get; private set; }
    public Vector3 RelicPos { get; private set; }
    /// <summary>Room centres (factory) or open caverns (cave) for spawning.</summary>
    public readonly List<Vector3> SpawnSpots = [];
    public readonly List<Vector3> CrateSpots = [];
    public Vector3 BossSpot { get; private set; }
    public int FloorCells { get; private set; }

    private int[] _flow = [];
    private int _flowTarget = -1;

    public SurfaceInterior(SurfaceZone kind, int seed, int biome)
    {
        Kind = kind;
        if (kind == SurfaceZone.Factory) { W = 22; H = 22; Cell = 4f; }
        else { W = 30; H = 30; Cell = 3f; }
        Cells = new byte[W * H];
        _floor = new float[(W + 1) * (H + 1)];
        _ceil = new float[(W + 1) * (H + 1)];
        if (kind == SurfaceZone.Factory) BuildFactory(new Random(seed));
        else BuildCave(seed, biome);
        _flow = new int[W * H];
    }

    // ---------------- queries ----------------

    public bool InGrid(int i, int j) => i >= 0 && j >= 0 && i < W && j < H;
    public bool IsOpen(int i, int j) => InGrid(i, j) && Cells[j * W + i] == 1;
    public bool SolidAt(float x, float z)
    {
        int i = (int)MathF.Floor(x / Cell), j = (int)MathF.Floor(z / Cell);
        return !IsOpen(i, j);
    }
    public Vector3 CellCenter(int i, int j) => new((i + 0.5f) * Cell, FloorAt((i + 0.5f) * Cell, (j + 0.5f) * Cell), (j + 0.5f) * Cell);
    public (int i, int j) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Z / Cell));

    private float Vert(float[] a, int vi, int vj) => a[Math.Clamp(vj, 0, H) * (W + 1) + Math.Clamp(vi, 0, W)];
    public float FloorVertex(int vi, int vj) => Vert(_floor, vi, vj);
    public float CeilVertex(int vi, int vj) => Vert(_ceil, vi, vj);

    private float Sample(float[] a, float x, float z)
    {
        float fx = Math.Clamp(x / Cell, 0f, W - 0.001f), fz = Math.Clamp(z / Cell, 0f, H - 0.001f);
        int i = (int)fx, j = (int)fz;
        float u = fx - i, v = fz - j;
        float a00 = Vert(a, i, j), a10 = Vert(a, i + 1, j), a01 = Vert(a, i, j + 1), a11 = Vert(a, i + 1, j + 1);
        return (a00 * (1 - u) + a10 * u) * (1 - v) + (a01 * (1 - u) + a11 * u) * v;
    }

    public float FloorAt(float x, float z) => Sample(_floor, x, z);
    public float CeilAt(float x, float z) => Sample(_ceil, x, z);

    /// <summary>Pushes a circle of <paramref name="r"/> out of wall and machine cells.</summary>
    public Vector3 Collide(Vector3 p, float r)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            int ci = (int)MathF.Floor(p.X / Cell), cj = (int)MathF.Floor(p.Z / Cell);
            for (int j = cj - 1; j <= cj + 1; j++)
            {
                for (int i = ci - 1; i <= ci + 1; i++)
                {
                    if (IsOpen(i, j)) continue;
                    float minX = i * Cell, maxX = minX + Cell, minZ = j * Cell, maxZ = minZ + Cell;
                    float qx = Math.Clamp(p.X, minX, maxX), qz = Math.Clamp(p.Z, minZ, maxZ);
                    Vector2 d = new(p.X - qx, p.Z - qz);
                    float len = d.Length();
                    if (len < r)
                    {
                        if (len < 1e-4f)
                        {
                            // Centre inside the block: leave by the nearest face
                            float l = p.X - minX, rr = maxX - p.X, b = p.Z - minZ, t = maxZ - p.Z;
                            float m = MathF.Min(MathF.Min(l, rr), MathF.Min(b, t));
                            if (m == l) p.X = minX - r; else if (m == rr) p.X = maxX + r; else if (m == b) p.Z = minZ - r; else p.Z = maxZ + r;
                        }
                        else
                        {
                            Vector2 n = d / len;
                            p.X = qx + n.X * r;
                            p.Z = qz + n.Y * r;
                        }
                    }
                }
            }
        }
        return p;
    }

    /// <summary>Distance to the first wall, floor or ceiling hit, or float.MaxValue.</summary>
    public float Raycast(Vector3 o, Vector3 d, float range)
    {
        const float step = 0.25f;
        float prev = 0f;
        for (float t = step; t <= range; t += step)
        {
            Vector3 p = o + d * t;
            if (Blocked(p))
            {
                float lo = prev, hi = t;
                for (int k = 0; k < 6; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Blocked(o + d * mid)) hi = mid; else lo = mid;
                }
                return hi;
            }
            prev = t;
        }
        return float.MaxValue;
    }

    public bool Blocked(Vector3 p) => SolidAt(p.X, p.Z) || p.Y <= FloorAt(p.X, p.Z) || p.Y >= CeilAt(p.X, p.Z);

    public bool LineOfSight(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 0.01f) return true;
        return Raycast(a, d / len, len) >= len - 0.3f;
    }

    /// <summary>Breadth-first distances to the target's cell (cached while the target stays in one cell).</summary>
    public void UpdateFlow(Vector3 target)
    {
        var (ti, tj) = CellOf(target);
        if (!IsOpen(ti, tj)) return;
        int idx = tj * W + ti;
        if (idx == _flowTarget) return;
        _flowTarget = idx;
        Array.Fill(_flow, int.MaxValue);
        var q = new Queue<int>();
        _flow[idx] = 0;
        q.Enqueue(idx);
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            int ci = c % W, cj = c / W;
            foreach (var (di, dj) in Dirs4)
            {
                int ni = ci + di, nj = cj + dj;
                if (!IsOpen(ni, nj)) continue;
                int n = nj * W + ni;
                if (_flow[n] != int.MaxValue) continue;
                _flow[n] = _flow[c] + 1;
                q.Enqueue(n);
            }
        }
    }

    private static readonly (int, int)[] Dirs4 = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>Unit direction (xz) toward the next cell on the way to the flow target.</summary>
    public Vector3 FlowDir(Vector3 from)
    {
        var (ci, cj) = CellOf(from);
        if (!IsOpen(ci, cj)) return Vector3.Zero;
        int best = _flow[cj * W + ci];
        Vector3 dir = Vector3.Zero;
        foreach (var (di, dj) in Dirs4)
        {
            int ni = ci + di, nj = cj + dj;
            if (!IsOpen(ni, nj)) continue;
            int v = _flow[nj * W + ni];
            if (v < best)
            {
                best = v;
                Vector3 c = new((ni + 0.5f) * Cell, from.Y, (nj + 0.5f) * Cell);
                dir = c - from;
            }
        }
        dir.Y = 0f;
        return dir.LengthSquared() > 1e-4f ? Vector3.Normalize(dir) : Vector3.Zero;
    }

    private int CountReachable(int si, int sj, int[]? dist = null)
    {
        if (!IsOpen(si, sj)) return 0;
        var seen = new bool[W * H];
        var q = new Queue<int>();
        int start = sj * W + si;
        seen[start] = true;
        if (dist != null) { Array.Fill(dist, -1); dist[start] = 0; }
        q.Enqueue(start);
        int n = 0;
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            n++;
            int ci = c % W, cj = c / W;
            foreach (var (di, dj) in Dirs4)
            {
                int ni = ci + di, nj = cj + dj;
                if (!IsOpen(ni, nj)) continue;
                int k = nj * W + ni;
                if (seen[k]) continue;
                seen[k] = true;
                if (dist != null) dist[k] = dist[c] + 1;
                q.Enqueue(k);
            }
        }
        return n;
    }

    // ---------------- factory ----------------

    private void BuildFactory(Random r)
    {
        const float ceiling = 6.5f;
        Array.Fill(_floor, 0f);
        Array.Fill(_ceil, ceiling);
        var rooms = new List<(int x, int z, int w, int h)>();
        int mid = H / 2;
        rooms.Add((1, mid - 2, 4, 5));   // entrance hall on the west wall
        for (int tries = 0; tries < 120 && rooms.Count < 8; tries++)
        {
            int w = 3 + r.Next(4), h = 3 + r.Next(4);
            int x = 2 + r.Next(W - w - 3), z = 1 + r.Next(H - h - 2);
            bool ok = rooms.All(o => x + w + 1 <= o.x || o.x + o.w + 1 <= x || z + h + 1 <= o.z || o.z + o.h + 1 <= z);
            if (ok) rooms.Add((x, z, w, h));
        }
        foreach (var rm in rooms)
            for (int j = rm.z; j < rm.z + rm.h; j++)
                for (int i = rm.x; i < rm.x + rm.w; i++) Cells[j * W + i] = 1;

        (int, int) Center((int x, int z, int w, int h) rm) => (rm.x + rm.w / 2, rm.z + rm.h / 2);
        void Carve(int i, int j, bool wide)
        {
            if (i < 1 || j < 1 || i >= W - 1 || j >= H - 1) return;
            Cells[j * W + i] = 1;
            if (wide && j + 1 < H - 1) Cells[(j + 1) * W + i] = 1;
        }
        void Corridor((int, int) a, (int, int) b, bool wide)
        {
            var (ax, az) = a;
            var (bx, bz) = b;
            int x = ax, z = az;
            bool xFirst = r.Next(2) == 0;
            if (xFirst) { while (x != bx) { Carve(x, z, wide); x += Math.Sign(bx - x); } while (z != bz) { Carve(x, z, wide); z += Math.Sign(bz - z); } }
            else { while (z != bz) { Carve(x, z, wide); z += Math.Sign(bz - z); } while (x != bx) { Carve(x, z, wide); x += Math.Sign(bx - x); } }
            Carve(bx, bz, wide);
        }
        var order = rooms.Skip(1).OrderBy(rm => rm.x).ToList();
        var prev = rooms[0];
        foreach (var rm in order)
        {
            Corridor(Center(prev), Center(rm), r.Next(3) == 0);
            prev = rm;
        }
        for (int k = 0; k < 2 && rooms.Count > 3; k++)
            Corridor(Center(rooms[1 + r.Next(rooms.Count - 1)]), Center(rooms[1 + r.Next(rooms.Count - 1)]), false);

        // Entrance: the door sits in the west wall at (0, mid)
        EntrancePos = new Vector3(2.5f * Cell, 0f, (mid + 0.5f) * Cell);
        EntranceYaw = MathF.PI * 0.5f;   // facing +X
        ExitPos = new Vector3(1.15f * Cell, 0f, (mid + 0.5f) * Cell);

        // The reactor core room is the one furthest along the corridors
        var dist = new int[W * H];
        FloorCells = CountReachable(1, mid, dist);
        var core = rooms.Skip(1).OrderByDescending(rm => { var (cx, cz) = Center(rm); return dist[cz * W + cx]; }).First();
        var (kx, kz) = Center(core);
        RelicPos = CellCenter(kx, kz);
        BossSpot = CellCenter(core.x, core.z) + new Vector3(Cell * 0.3f, 0f, Cell * 0.3f);

        // Machines along room walls (never cutting a route off)
        foreach (var rm in rooms.Skip(1))
        {
            for (int j = rm.z; j < rm.z + rm.h; j++)
            {
                for (int i = rm.x; i < rm.x + rm.w; i++)
                {
                    bool edge = i == rm.x || j == rm.z || i == rm.x + rm.w - 1 || j == rm.z + rm.h - 1;
                    if (!edge || r.NextDouble() > 0.3 || (i == kx && j == kz)) continue;
                    if (Math.Abs(i - kx) + Math.Abs(j - kz) <= 1) continue;
                    Cells[j * W + i] = 2;
                    if (CountReachable(1, mid) != FloorCells - 1) { Cells[j * W + i] = 1; continue; }
                    FloorCells--;
                    bool vat = rm == core && r.Next(2) == 0;
                    Props.Add(new InteriorProp { Kind = vat ? 8 : 0, Pos = new Vector3((i + 0.5f) * Cell, 0f, (j + 0.5f) * Cell), Size = new Vector3(Cell * 0.86f, 2.6f + r.Next(3) * 0.8f, Cell * 0.86f), Variant = r.Next(1000) });
                }
            }
            // Conveyor along the room's long axis
            if (rm.w >= 4 && r.Next(2) == 0)
            {
                int cz = rm.z + rm.h / 2;
                Props.Add(new InteriorProp { Kind = 1, Pos = new Vector3((rm.x + rm.w * 0.5f) * Cell, 0f, (cz + 0.5f) * Cell), Size = new Vector3((rm.w - 1.2f) * Cell, 0.9f, 1.4f), Variant = r.Next(1000) });
            }
            SpawnSpots.Add(CellCenter(rm.x + rm.w / 2, rm.z + rm.h / 2) + new Vector3(Cell * 0.3f, 0f, -Cell * 0.3f));
            CrateSpots.Add(CellCenter(rm.x + (r.Next(2) == 0 ? 0 : rm.w - 1), rm.z + (r.Next(2) == 0 ? 0 : rm.h - 1)));
            Lights.Add((new Vector3((rm.x + rm.w * 0.5f) * Cell, ceiling - 0.6f, (rm.z + rm.h * 0.5f) * Cell), rm == core ? new Vector3(1.6f, 0.6f, 0.3f) : new Vector3(1.1f, 1.05f, 0.95f)));
        }
        Lights.Add((new Vector3(EntrancePos.X, ceiling - 0.6f, EntrancePos.Z), new Vector3(1.1f, 1.05f, 0.95f)));
        // Corridor lamps and pipes along walls
        for (int j = 1; j < H - 1; j++)
            for (int i = 1; i < W - 1; i++)
            {
                if (!IsOpen(i, j)) continue;
                bool inRoom = rooms.Any(rm => i >= rm.x && i < rm.x + rm.w && j >= rm.z && j < rm.z + rm.h);
                if (!inRoom && (i * 7 + j * 3) % 5 == 0)
                    Lights.Add((new Vector3((i + 0.5f) * Cell, ceiling - 0.5f, (j + 0.5f) * Cell), new Vector3(0.9f, 0.95f, 1.1f)));
                if (!IsOpen(i, j - 1) && (i + j) % 2 == 0)
                    Props.Add(new InteriorProp { Kind = 2, Pos = new Vector3(i * Cell, 5.2f, j * Cell + 0.35f), Size = new Vector3((i + 1) * Cell, 5.2f, j * Cell + 0.35f), Variant = 0 });
            }
        foreach (var l in Lights) Props.Add(new InteriorProp { Kind = 9, Pos = l.Pos, Size = new Vector3(1.6f, 0.15f, 0.6f), Variant = l.Color.Y < 0.8f ? 1 : 0 });
        SpawnSpots.RemoveAll(s => Vector3.Distance(s, EntrancePos) < 10f);
    }

    // ---------------- cave ----------------

    private void BuildCave(int seed, int biome)
    {
        int mid = H / 2;
        for (int attempt = 0; ; attempt++)
        {
            var r = new Random(seed + attempt * 101);
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                    Cells[j * W + i] = (byte)(i == 0 || j == 0 || i == W - 1 || j == H - 1 ? 0 : r.NextDouble() < 0.44 ? 0 : 1);
            for (int it = 0; it < 5; it++)
            {
                var next = (byte[])Cells.Clone();
                for (int j = 1; j < H - 1; j++)
                    for (int i = 1; i < W - 1; i++)
                    {
                        int n = 0;
                        for (int dj = -1; dj <= 1; dj++)
                            for (int di = -1; di <= 1; di++)
                                if ((di != 0 || dj != 0) && Cells[(j + dj) * W + i + di] == 0) n++;
                        next[j * W + i] = (byte)(n >= 5 ? 0 : n <= 3 ? 1 : Cells[j * W + i]);
                    }
                Array.Copy(next, Cells, Cells.Length);
            }
            // Tunnel in from the west wall
            for (int i = 1; i < W / 2; i++)
            {
                bool hit = Cells[mid * W + i] == 1 && i > 3;
                Cells[mid * W + i] = 1;
                Cells[(mid + 1) * W + i] = 1;
                if (hit) break;
            }
            // Keep only what's connected to the mouth
            var dist = new int[W * H];
            int count = CountReachable(1, mid, dist);
            if (count < 170 && attempt < 30) continue;
            for (int k = 0; k < Cells.Length; k++) if (dist[k] < 0) Cells[k] = 0;
            FloorCells = count;
            int far = 0;
            for (int k = 0; k < dist.Length; k++) if (dist[k] > dist[far]) far = k;
            RelicPos = new Vector3((far % W + 0.5f) * Cell, 0f, (far / W + 0.5f) * Cell);

            // Uneven floor and ceiling, lower near the rock walls
            var hr = new Random(seed * 7 + 3);
            for (int vj = 0; vj <= H; vj++)
                for (int vi = 0; vi <= W; vi++)
                {
                    int openAround = 0;
                    for (int dj = -1; dj <= 0; dj++)
                        for (int di = -1; di <= 0; di++)
                            if (IsOpen(vi + di, vj + dj)) openAround++;
                    float n1 = Noise(vi * 0.35f, vj * 0.35f, seed), n2 = Noise(vi * 0.9f + 9f, vj * 0.9f, seed);
                    _floor[vj * (W + 1) + vi] = n1 * 0.9f + n2 * 0.25f + (openAround < 4 ? 0.5f : 0f);
                    _ceil[vj * (W + 1) + vi] = 3.6f + Noise(vi * 0.28f + 4f, vj * 0.28f, seed) * 3.2f - (openAround < 4 ? 1.4f : 0f) + (float)hr.NextDouble() * 0.4f;
                }
            RelicPos = RelicPos with { Y = FloorAt(RelicPos.X, RelicPos.Z) };
            EntrancePos = new Vector3(2.6f * Cell, 0f, (mid + 1f) * Cell);
            EntrancePos = EntrancePos with { Y = FloorAt(EntrancePos.X, EntrancePos.Z) };
            EntranceYaw = MathF.PI * 0.5f;
            ExitPos = new Vector3(1.2f * Cell, 0f, (mid + 1f) * Cell);
            ExitPos = ExitPos with { Y = FloorAt(ExitPos.X, ExitPos.Z) };

            // Stalactites, stalagmites, glowing crystal clusters, fungus
            Vector3 glow = biome switch { 4 => new(1.6f, 0.5f, 0.15f), 5 => new(0.9f, 0.4f, 1.5f), 3 => new(0.4f, 1.0f, 1.6f), 2 => new(1.4f, 1.0f, 0.4f), _ => new(0.4f, 1.4f, 1.0f) };
            var openCells = new List<int>();
            for (int k = 0; k < Cells.Length; k++) if (Cells[k] == 1) openCells.Add(k);
            for (int n = 0; n < 70; n++)
            {
                int k = openCells[hr.Next(openCells.Count)];
                float x = (k % W + 0.15f + (float)hr.NextDouble() * 0.7f) * Cell, z = (k / W + 0.15f + (float)hr.NextDouble() * 0.7f) * Cell;
                if (Vector2.Distance(new(x, z), new(EntrancePos.X, EntrancePos.Z)) < 4f) continue;
                if (n % 3 == 0)
                    Props.Add(new InteriorProp { Kind = 4, Pos = new Vector3(x, FloorAt(x, z), z), Size = new Vector3(0.35f + (float)hr.NextDouble() * 0.3f, 0.6f + (float)hr.NextDouble() * 1.4f, 0f), Variant = hr.Next(1000) });
                else
                    Props.Add(new InteriorProp { Kind = 3, Pos = new Vector3(x, CeilAt(x, z), z), Size = new Vector3(0.3f + (float)hr.NextDouble() * 0.35f, 0.8f + (float)hr.NextDouble() * 1.8f, 0f), Variant = hr.Next(1000) });
            }
            int lit = 0;
            foreach (int k in openCells.OrderBy(_ => hr.Next()))
            {
                int i = k % W, j = k / W;
                bool byWall = !IsOpen(i + 1, j) || !IsOpen(i - 1, j) || !IsOpen(i, j + 1) || !IsOpen(i, j - 1);
                if (!byWall) continue;
                Vector3 p = CellCenter(i, j);
                if (Lights.Any(l => Vector3.Distance(l.Pos, p) < 9f) || Vector3.Distance(p, EntrancePos) < 6f) continue;
                Props.Add(new InteriorProp { Kind = 5, Pos = p, Size = new Vector3(0.6f, 1.2f + (float)hr.NextDouble(), 0f), Variant = hr.Next(1000) });
                Lights.Add((p + new Vector3(0f, 1f, 0f), glow * (0.8f + (float)hr.NextDouble() * 0.4f)));
                if (++lit >= 12) break;
            }
            if (biome is 0 or 5)
                for (int n = 0; n < 25; n++)
                {
                    int k = openCells[hr.Next(openCells.Count)];
                    Vector3 p = CellCenter(k % W, k / W) + new Vector3(((float)hr.NextDouble() - 0.5f) * Cell, 0f, ((float)hr.NextDouble() - 0.5f) * Cell);
                    p.Y = FloorAt(p.X, p.Z);
                    Props.Add(new InteriorProp { Kind = 6, Pos = p, Size = new Vector3(0.25f, 0.3f + (float)hr.NextDouble() * 0.5f, 0f), Variant = hr.Next(1000) });
                }
            // Spawn spots: open cells away from the mouth
            foreach (int k in openCells.OrderBy(_ => hr.Next()))
            {
                Vector3 p = CellCenter(k % W, k / W);
                if (Vector3.Distance(p, EntrancePos) < 18f || SpawnSpots.Any(s => Vector3.Distance(s, p) < 9f)) continue;
                SpawnSpots.Add(p);
                if (SpawnSpots.Count >= 7) break;
            }
            foreach (int k in openCells.OrderBy(_ => hr.Next()).Take(3)) CrateSpots.Add(CellCenter(k % W, k / W));
            BossSpot = SpawnSpots.Count > 0 ? SpawnSpots[0] : RelicPos;
            return;
        }
    }

    private static float Noise(float x, float z, int seed)
    {
        static float H(int a, int b, int s)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        float ux = fx * fx * (3 - 2 * fx), uz = fz * fz * (3 - 2 * fz);
        float a = H(ix, iz, seed), b = H(ix + 1, iz, seed), c = H(ix, iz + 1, seed), d = H(ix + 1, iz + 1, seed);
        return (a + (b - a) * ux) * (1 - uz) + (c + (d - c) * ux) * uz;
    }
}
