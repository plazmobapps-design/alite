using System.Globalization;
using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// One ground site per rocky planet: a beacon on the planet's surface. With a Human Teleport Unit fitted the
/// commander can beam down from orbit ([Z] within <see cref="TeleportRange"/>) and explore it on foot
/// (<see cref="SurfaceExpedition"/>). Gas giants and witchspace have no site; roughly 3 rocky worlds in 5 do.
/// </summary>
public sealed partial class SpaceWorld
{
    /// <summary>The site must be this close (metres, ship to beacon) for the teleport to lock on.</summary>
    public const float TeleportRange = 4500f;
    /// <summary>Off-screen edge arrow for the site appears inside this range.</summary>
    private const float LandingArrowRange = 30000f;

    public bool HasLandingSite { get; private set; }
    /// <summary>Unit vector from the planet centre to the site, in view space (rotates with the world).</summary>
    public Vector3 LandingSiteDir { get; private set; } = Vector3.UnitY;
    public string LandingSiteName { get; private set; } = "";
    public Vector3 LandingSitePos => PlanetPos + LandingSiteDir * PlanetRadius;
    public float LandingSiteDistance => HasLandingSite ? LandingSitePos.Length() : float.MaxValue;

    public bool CanTeleportDown => HasLandingSite && !IsDocked && !IsDying && !IsDockingInProgress
        && HyperspaceTimer <= 0f && !IsHyperspaceCountingDown && !InSystemJumpActive
        && LandingSiteDistance <= TeleportRange;

    /// <summary>Planet biome of a system (same rule as the planet shader; 1 = gas giant).</summary>
    public static int PlanetBiome(StarSystem s) =>
        SpaceShaders.GetSystemVisualProfile(s.Seed0, s.Seed1, s.Economy, s.TechLevel, s.Population).Biome;

    /// <summary>Extra sites: a mission with a ground job puts a landing beacon on its world even if it has no natural one.</summary>
    public static Func<StarSystem, bool>? MissionSiteRule;

    public static bool SystemHasLandingSite(StarSystem s)
    {
        if (PlanetBiome(s) == 1) return false;   // gas giant: nothing to stand on
        return ((s.Seed1 * 7 + s.Seed2 * 3 + s.Index * 11) % 5) < 3;
    }

    public static string LandingSiteNameFor(StarSystem s)
    {
        string[] kinds = ["RUINS", "OUTPOST", "CRASH SITE", "EXCAVATION", "RELAY", "CRATER"];
        return $"{s.Name.ToUpperInvariant()} {kinds[(s.Seed0 + s.Seed2) % kinds.Length]}";
    }

    /// <summary>Places the site on the hemisphere facing the ship, nudged by the system seed.</summary>
    private void SetupLandingSite(StarSystem system)
    {
        HasLandingSite = SystemHasLandingSite(system) || (PlanetBiome(system) != 1 && MissionSiteRule?.Invoke(system) == true);
        LandingSiteName = HasLandingSite ? LandingSiteNameFor(system) : "";
        if (!HasLandingSite) return;
        Vector3 toPlayer = PlanetPos.LengthSquared() > 1f ? Vector3.Normalize(-PlanetPos) : -Vector3.UnitZ;
        Vector3 side = Vector3.Normalize(Vector3.Cross(MathF.Abs(toPlayer.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, toPlayer));
        Vector3 up = Vector3.Cross(toPlayer, side);
        float a = ((system.Seed1 >> 3) & 63) / 63f * MathF.Tau;
        float spread = 0.25f + ((system.Seed2 >> 2) & 15) / 15f * 0.35f;
        LandingSiteDir = Vector3.Normalize(toPlayer + (side * MathF.Cos(a) + up * MathF.Sin(a)) * spread);
    }

    private void ClearLandingSite()
    {
        HasLandingSite = false;
        LandingSiteName = "";
    }

    private void RotateLandingSite(Quaternion qRot)
    {
        if (HasLandingSite) LandingSiteDir = Vector3.Normalize(Vector3.Transform(LandingSiteDir, qRot));
    }

    /// <summary>Test / scripted helper: parks the ship <paramref name="altitude"/> metres above the site.</summary>
    public void MoveToLandingSiteForTest(float altitude)
    {
        if (!HasLandingSite) return;
        Vector3 target = LandingSitePos + LandingSiteDir * altitude;
        PlanetPos -= target;
        SunPos -= target;
        foreach (var e in Entities)
        {
            e.Position -= target;
            e.PrevPosition = e.Position;
        }
        Speed = 0f;
    }

    private void RenderLandingSite(float cx, float cy, float fov, Rectangle vp, BitmapFont font, CommanderState cmd)
    {
        if (!HasLandingSite) return;
        Vector3 site = LandingSitePos;
        float dist = site.Length();
        // Beacon on the far side of the planet: hidden
        bool facing = Vector3.Dot(LandingSiteDir, -site) > 0f;
        bool inRange = dist <= TeleportRange;
        Color col = inRange ? C64Palette.Green : C64Palette.LightGreen;
        string km = (dist / 1000f).ToString("0.0", CultureInfo.InvariantCulture);
        string label = $"{LandingSiteName} {km}KM";

        Vector3 v = WorldToViewSpace(site);
        bool onScreen = false;
        if (facing && v.Z > 20f)
        {
            float sx = cx + v.X * fov / v.Z, sy = cy - v.Y * fov / v.Z;
            if (sx >= vp.X + 8 && sx <= vp.X + vp.Width - 8 && sy >= vp.Y + 8 && sy <= vp.Y + vp.Height - 8)
            {
                onScreen = true;
                float pulse = 0.5f + 0.5f * MathF.Sin(_simTime * 4f);
                float r = 7f + pulse * 3f;
                // Beacon diamond with a "beam" tick above it
                Raylib.DrawLineEx(new Vector2(sx, sy - r), new Vector2(sx + r, sy), 2f, col);
                Raylib.DrawLineEx(new Vector2(sx + r, sy), new Vector2(sx, sy + r), 2f, col);
                Raylib.DrawLineEx(new Vector2(sx, sy + r), new Vector2(sx - r, sy), 2f, col);
                Raylib.DrawLineEx(new Vector2(sx - r, sy), new Vector2(sx, sy - r), 2f, col);
                Raylib.DrawLineEx(new Vector2(sx, sy - r - 3f), new Vector2(sx, sy - r - 16f), 2f, C64Palette.WithAlpha(col, 160));
                font.DrawTextCentered(label, sx, sy + r + 6f, 1, col);
            }
        }
        if (!onScreen && facing && dist < LandingArrowRange)
        {
            Vector2 dir = new(v.X, -v.Y);
            if (dir.LengthSquared() < 1e-4f) dir = new Vector2(0f, 1f);
            dir = Vector2.Normalize(dir);
            float hx = vp.Width * 0.5f - 30f, hy = vp.Height * 0.5f - 30f;
            float t = MathF.Min(hx / MathF.Max(1e-3f, MathF.Abs(dir.X)), hy / MathF.Max(1e-3f, MathF.Abs(dir.Y)));
            Vector2 tip = new(vp.X + vp.Width * 0.5f + dir.X * t, vp.Y + vp.Height * 0.5f + dir.Y * t);
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2 back = tip - dir * 12f;
            Raylib.DrawTriangle(tip, back - perp * 6f, back + perp * 6f, col);
            Raylib.DrawTriangle(tip, back + perp * 6f, back - perp * 6f, col);
            Vector2 lbl = tip - dir * 28f;
            float half = font.MeasureText(label, 1) * 0.5f + 4f;
            lbl.X = Math.Clamp(lbl.X, vp.X + half, vp.X + vp.Width - half);
            lbl.Y = Math.Clamp(lbl.Y, vp.Y + 10f, vp.Y + vp.Height - 14f);
            font.DrawTextCentered(label, lbl.X, lbl.Y - 4f, 1, col);
        }

        if (inRange)
        {
            bool blink = ((int)(_simTime * 2.5f) & 1) == 0;
            string prompt = cmd.HasHumanTeleport
                ? "SURFACE SITE LOCKED - PRESS [Z] TO TELEPORT DOWN"
                : "SURFACE SITE IN RANGE - HUMAN TELEPORT UNIT REQUIRED";
            font.DrawTextCentered(prompt, vp.X + vp.Width * 0.5f, vp.Y + vp.Height * 0.3f, 2,
                cmd.HasHumanTeleport ? (blink ? C64Palette.Green : C64Palette.White) : C64Palette.LightRed);
        }
    }
}
