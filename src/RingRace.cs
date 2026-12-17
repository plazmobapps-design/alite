using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>One checkpoint gate of a ring race: fly through its disc along <see cref="Normal"/>.</summary>
public sealed class RaceRing
{
    public Vector3 Pos;
    public Vector3 Normal;
    public float Radius;
}

/// <summary>
/// Ring race course in space: a winding chain of checkpoint rings. The clock starts at ring 1; pass every ring
/// in order before it runs out. Missing a ring means turning back for it; running out of time resets the course.
/// </summary>
public sealed partial class SpaceWorld
{
    public List<RaceRing> RaceRings { get; } = [];
    public string RaceMissionId { get; private set; } = "";
    public int RaceNextRing { get; private set; }
    public bool RaceRunning { get; private set; }
    public float RaceElapsed { get; private set; }
    public float RaceTimeLimit { get; private set; }
    public int RaceAttempts { get; private set; }
    /// <summary>Set when the last ring is passed in time; the mission engine consumes it.</summary>
    public float? RaceFinishTime { get; set; }

    private float _raceSide = float.NaN;
    private float _raceMissMsgCooldown;

    public void ClearRace()
    {
        RaceRings.Clear();
        RaceMissionId = "";
        RaceNextRing = 0;
        RaceRunning = false;
        RaceElapsed = 0f;
        RaceFinishTime = null;
        RaceAttempts = 0;
        _raceSide = float.NaN;
    }

    /// <summary>Lays a winding course starting ~2.2 km dead ahead. Returns the time limit in seconds.</summary>
    public float BuildRaceCourse(string missionId, int ringCount, float ringRadius, float timeFactor, int seed)
    {
        ClearRace();
        var rng = new Random(seed);
        var station = Entities.FirstOrDefault(e => e.IsStation);
        Vector3 dir = Vector3.UnitZ;
        Vector3 pos = new(0f, 0f, 2200f);
        float pathLen = 0f;
        for (int i = 0; i < ringCount; i++)
        {
            if (i > 0)
            {
                // Swing left/right and up/down so the course needs real flying, never a straight line
                Vector3 side = Vector3.Normalize(Vector3.Cross(MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, dir));
                Vector3 up = Vector3.Cross(dir, side);
                float yaw = (rng.NextSingle() * 2f - 1f) * 0.75f;
                float pitch = (rng.NextSingle() * 2f - 1f) * 0.4f;
                Vector3 next = Vector3.Normalize(dir + side * yaw + up * pitch);
                float step = 1200f + rng.NextSingle() * 600f;
                Vector3 cand = pos + next * step;
                // Steer clear of the planet, the sun and the station
                Vector3 fromPlanet = cand - PlanetPos;
                if (fromPlanet.Length() < PlanetRadius + 3500f)
                    next = Vector3.Normalize(next + Vector3.Normalize(fromPlanet) * 1.5f);
                if (station != null && Vector3.Distance(cand, station.Position) < 3000f)
                    next = Vector3.Normalize(next + Vector3.Normalize(cand - station.Position) * 1.5f);
                dir = next;
                pos += dir * step;
                pathLen += step;
            }
            RaceRings.Add(new RaceRing { Pos = pos, Normal = dir, Radius = ringRadius });
        }
        RaceMissionId = missionId;
        RaceTimeLimit = MathF.Round(pathLen / (MaxPlayerSpeed * 0.62f) * timeFactor + 6f);
        return RaceTimeLimit;
    }

    private void UpdateRace(float dt)
    {
        if (RaceRings.Count == 0 || RaceFinishTime.HasValue || IsDocked) return;
        if (_raceMissMsgCooldown > 0f) _raceMissMsgCooldown -= dt;
        if (RaceRunning)
        {
            RaceElapsed += dt;
            if (RaceElapsed > RaceTimeLimit)
            {
                RaceRunning = false;
                RaceNextRing = 0;
                RaceAttempts++;
                _raceSide = float.NaN;
                SetMessage("OUT OF TIME! FLY BACK THROUGH RING 1 TO TRY AGAIN", 4f);
                _audio.PlayAlert();
                return;
            }
        }

        var ring = RaceRings[RaceNextRing];
        // Signed distance of the player (at the origin) past the ring's plane
        float side = Vector3.Dot(-ring.Pos, ring.Normal);
        bool crossed = !float.IsNaN(_raceSide) && _raceSide < 0f && side >= 0f;
        _raceSide = side;
        if (!crossed) return;

        Vector3 lateral = -ring.Pos - ring.Normal * side;
        if (lateral.Length() > ring.Radius)
        {
            if (_raceMissMsgCooldown <= 0f)
            {
                _raceMissMsgCooldown = 2f;
                SetMessage($"MISSED RING {RaceNextRing + 1} - TURN BACK AND FLY THROUGH IT", 3f);
                _audio.PlayAlert();
            }
            return;
        }

        if (RaceNextRing == 0)
        {
            RaceRunning = true;
            RaceElapsed = 0f;
        }
        RaceNextRing++;
        _raceSide = float.NaN;
        _audio.PlayBeep(880f + RaceNextRing * 40f);
        if (RaceNextRing >= RaceRings.Count)
        {
            RaceRunning = false;
            RaceFinishTime = RaceElapsed;
            return;
        }
        SetMessage(RaceNextRing == 1
            ? $"RACE STARTED - {RaceRings.Count} RINGS, {FormatRaceTime(RaceTimeLimit)} ON THE CLOCK!"
            : $"RING {RaceNextRing}/{RaceRings.Count} - {FormatRaceTime(RaceTimeLimit - RaceElapsed)} LEFT", 1.6f);
    }

    internal void StepRaceForTest(float dt) => UpdateRace(dt);

    public static string FormatRaceTime(float seconds)
    {
        seconds = MathF.Max(0f, seconds);
        int m = (int)(seconds / 60f);
        float s = seconds - m * 60;
        return $"{m}:{s.ToString("00.0", System.Globalization.CultureInfo.InvariantCulture)}";
    }

    private void RotateRaceRings(Quaternion qRot)
    {
        foreach (var r in RaceRings)
        {
            r.Pos = Vector3.Transform(r.Pos, qRot);
            r.Normal = Vector3.Transform(r.Normal, qRot);
        }
    }

    private void ShiftRaceRings(float dz)
    {
        foreach (var r in RaceRings) r.Pos.Z -= dz;
    }

    /// <summary>Glowing gates (next one pulsing), an edge arrow to the next ring and the race clock.</summary>
    private void RenderRaceRings(float cx, float cy, float fov, Rectangle vp, BitmapFont font)
    {
        if (RaceRings.Count == 0 || RaceNextRing >= RaceRings.Count) return;
        float pulse = 0.5f + 0.5f * MathF.Sin(_simTime * 6f);
        int last = Math.Min(RaceRings.Count - 1, RaceNextRing + 4);
        for (int i = last; i >= RaceNextRing; i--)
        {
            var r = RaceRings[i];
            bool next = i == RaceNextRing;
            Color col = next ? C64Palette.Yellow : C64Palette.Cyan;
            byte glowA = next ? (byte)(90 + 80 * pulse) : (byte)Math.Max(30, 110 - (i - RaceNextRing) * 22);
            byte lineA = next ? (byte)255 : (byte)Math.Max(60, 200 - (i - RaceNextRing) * 35);
            Vector3 u = Vector3.Normalize(Vector3.Cross(r.Normal, MathF.Abs(r.Normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            Vector3 w = Vector3.Cross(r.Normal, u);
            const int seg = 40;
            Vector3 prev = WorldToViewSpace(r.Pos + u * r.Radius);
            for (int k = 1; k <= seg; k++)
            {
                float a = k * MathF.Tau / seg;
                Vector3 cur = WorldToViewSpace(r.Pos + (u * MathF.Cos(a) + w * MathF.Sin(a)) * r.Radius);
                DrawClipped3DLine(prev, cur, cx, cy, fov, C64Palette.WithAlpha(col, glowA), next ? 9f : 6f);
                DrawClipped3DLine(prev, cur, cx, cy, fov, C64Palette.WithAlpha(col, lineA), next ? 3f : 2f);
                prev = cur;
            }
        }

        // Marker / edge arrow for the next ring
        var nr = RaceRings[RaceNextRing];
        Vector3 v = WorldToViewSpace(nr.Pos);
        float dist = nr.Pos.Length();
        string label = $"RING {RaceNextRing + 1} {(dist / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}KM";
        Color mcol = C64Palette.Yellow;
        bool onScreen = false;
        if (v.Z > 20f)
        {
            float sx = cx + v.X * fov / v.Z, sy = cy - v.Y * fov / v.Z;
            float sr = nr.Radius * fov / v.Z;
            if (sx >= vp.X + 8 && sx <= vp.X + vp.Width - 8 && sy >= vp.Y + 8 && sy <= vp.Y + vp.Height - 8)
            {
                onScreen = true;
                font.DrawTextCentered(label, sx, sy + MathF.Max(14f, sr) + 6f, 1, mcol);
            }
        }
        if (!onScreen)
        {
            Vector2 dir = new(v.X, -v.Y);
            if (v.Z <= 20f && dir.LengthSquared() < 1e-4f) dir = new Vector2(0f, 1f);
            dir = Vector2.Normalize(dir);
            float hx = vp.Width * 0.5f - 26f, hy = vp.Height * 0.5f - 26f;
            float t = MathF.Min(hx / MathF.Max(1e-3f, MathF.Abs(dir.X)), hy / MathF.Max(1e-3f, MathF.Abs(dir.Y)));
            Vector2 tip = new(vp.X + vp.Width * 0.5f + dir.X * t, vp.Y + vp.Height * 0.5f + dir.Y * t);
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2 back = tip - dir * 14f;
            Raylib.DrawTriangle(tip, back - perp * 7f, back + perp * 7f, mcol);
            Raylib.DrawTriangle(tip, back + perp * 7f, back - perp * 7f, mcol);
            Vector2 lbl = tip - dir * 30f;
            float half = font.MeasureText(label, 1) * 0.5f + 4f;
            lbl.X = Math.Clamp(lbl.X, vp.X + half, vp.X + vp.Width - half);
            lbl.Y = Math.Clamp(lbl.Y, vp.Y + 10f, vp.Y + vp.Height - 14f);
            font.DrawTextCentered(label, lbl.X, lbl.Y - 4f, 1, mcol);
        }

        // Race clock
        string clock = RaceRunning
            ? $"RING {RaceNextRing + 1}/{RaceRings.Count}   TIME {FormatRaceTime(RaceElapsed)} / {FormatRaceTime(RaceTimeLimit)}"
            : $"RING RACE: {RaceRings.Count} RINGS, {FormatRaceTime(RaceTimeLimit)} - CLOCK STARTS AT RING 1";
        Color ccol = RaceRunning && RaceTimeLimit - RaceElapsed < 10f && pulse > 0.5f ? C64Palette.LightRed : C64Palette.Yellow;
        font.DrawTextCentered(clock, vp.X + vp.Width * 0.5f, vp.Y + vp.Height - 30f, 2, ccol);
    }
}
