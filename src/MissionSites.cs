using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>Where a mission encounter waits: out in the system, or on the approach to the station.</summary>
public enum MissionSiteKind
{
    /// <summary>Off the station lane - the commander has to turn away and go looking.</summary>
    Remote,
    /// <summary>On the lane to the station - an interception point the commander flies through.</summary>
    Route
}

/// <summary>
/// A mission encounter parked somewhere in the system. Its ships are held out of the world until the
/// commander flies within <see cref="SpaceWorld.MissionSiteRevealRange"/>; until then it is only a
/// marker on the scanner, compass and in-flight HUD.
/// </summary>
public sealed class MissionSite
{
    public string MissionId = "";
    public string Label = "";
    public MissionSiteKind Kind;
    /// <summary>Site centre relative to the planet, in the world frame fixed at system entry.</summary>
    public Vector3 OffsetFromPlanet;
    /// <summary>Held ships: position relative to the site centre, orientation in the world frame.</summary>
    public readonly List<(SpaceEntity Entity, Vector3 Rel)> Dormant = new();
    public string RevealMessage = "";
    public bool Activated;
    /// <summary>Signal searches: the marker shows an estimate this far (radius) from the true site; 0 = exact.</summary>
    public float Uncertainty;
    /// <summary>World-frame offset of the shown estimate from the true site.</summary>
    public Vector3 EstimateOffset;
    public float RevealRange = SpaceWorld.MissionSiteRevealRange;
    /// <summary>A special dock rather than a mission encounter.</summary>
    public bool IsPoi;
}

public sealed partial class SpaceWorld
{
    public const float MissionSiteRevealRange = 6000f;
    /// <summary>The in-system jump drive drops out this far from a waiting site.</summary>
    public const float MissionSiteJumpStop = 4500f;

    public static readonly Color MissionSiteColor = new(255, 120, 235, 255);

    public readonly List<MissionSite> MissionSites = new();

    /// <summary>Planet and the world-rotation track every player turn and translation, so a planet-anchored
    /// offset rotated into the player frame is a fixed point in space.</summary>
    public Vector3 GetMissionSitePosition(MissionSite s) =>
        PlanetPos + Vector3.Transform(s.OffsetFromPlanet, WorldToPlayerRotation);

    /// <summary>Where the HUD shows the site: the true position, or the current estimate for an unresolved signal.</summary>
    public Vector3 GetMissionSiteDisplayPosition(MissionSite s) =>
        PlanetPos + Vector3.Transform(s.OffsetFromPlanet + s.EstimateOffset, WorldToPlayerRotation);

    /// <summary>The player's position in the planet-anchored world frame (for "have I moved?" checks).</summary>
    public Vector3 PlayerWorldOffsetFromPlanet() =>
        Vector3.Transform(-PlanetPos, Quaternion.Inverse(WorldToPlayerRotation));

    /// <summary>Removes a ship with a hyperspace-departure flash (runners escaping).</summary>
    public void RemoveWithJumpFlash(SpaceEntity e)
    {
        SpawnExplosion(e.Position, C64Palette.Cyan, 14, speedScale: 0.5f);
        Entities.Remove(e);
        _audio.PlayBeep(990f);
    }

    public IEnumerable<MissionSite> DormantMissionSites => MissionSites.Where(s => !s.Activated);

    public MissionSite? NearestDormantMissionSite() =>
        DormantMissionSites.Where(s => !s.IsPoi).OrderBy(s => GetMissionSitePosition(s).LengthSquared()).FirstOrDefault();

    public bool IsMissionSiteDormant(string missionId) =>
        MissionSites.Any(s => !s.Activated && s.MissionId == missionId);

    /// <summary>Lifts freshly spawned encounter ships out of the world and parks them at a site.</summary>
    public MissionSite CreateMissionSite(string missionId, string label, MissionSiteKind kind,
        Vector3 sitePlayerFrame, IReadOnlyList<SpaceEntity> ships, Vector3 layoutCentre, string revealMessage)
    {
        Quaternion inv = Quaternion.Inverse(WorldToPlayerRotation);
        var site = new MissionSite
        {
            MissionId = missionId,
            Label = label,
            Kind = kind,
            OffsetFromPlanet = Vector3.Transform(sitePlayerFrame - PlanetPos, inv),
            RevealMessage = revealMessage
        };
        foreach (var e in ships)
        {
            Entities.Remove(e);
            e.Nose = Vector3.Transform(e.Nose, inv);
            e.Side = Vector3.Transform(e.Side, inv);
            e.Roof = Vector3.Transform(e.Roof, inv);
            e.AiManeuverDir = Vector3.Transform(e.AiManeuverDir, inv);
            site.Dormant.Add((e, Vector3.Transform(e.Position - layoutCentre, inv)));
        }
        MissionSites.Add(site);
        return site;
    }

    public void ActivateMissionSite(MissionSite s)
    {
        if (s.Activated) return;
        s.Activated = true;
        Vector3 c = GetMissionSitePosition(s);
        Quaternion q = WorldToPlayerRotation;
        foreach (var (e, rel) in s.Dormant)
        {
            e.Position = c + Vector3.Transform(rel, q);
            e.PrevPosition = e.Position;
            e.Nose = Vector3.Transform(e.Nose, q);
            e.Side = Vector3.Transform(e.Side, q);
            e.Roof = Vector3.Transform(e.Roof, q);
            e.AiManeuverDir = Vector3.Transform(e.AiManeuverDir, q);
            Entities.Add(e);
        }
        s.Dormant.Clear();
        if (!string.IsNullOrEmpty(s.RevealMessage))
            SetMessage(s.RevealMessage, 3.8f);
        _audio.PlayBeep(520f);
    }

    public void ActivateAllMissionSites()
    {
        foreach (var s in MissionSites) ActivateMissionSite(s);
    }

    /// <summary>Wakes any site the commander has flown into.</summary>
    public void UpdateMissionSites()
    {
        foreach (var s in MissionSites)
            if (!s.Activated && GetMissionSitePosition(s).Length() < s.RevealRange)
                ActivateMissionSite(s);
    }

    /// <summary>Shortens an in-system jump so the drive drops out next to a waiting site instead of overshooting it.</summary>
    private float ClampJumpForMissionSites(float jumpDist)
    {
        foreach (var s in DormantMissionSites)
        {
            if (s.Uncertainty > 1500f) continue;   // the drive can't lock onto a signal you haven't found
            Vector3 p = GetMissionSitePosition(s);
            if (p.Z <= 0f) continue;
            float latSq = p.X * p.X + p.Y * p.Y;
            if (latSq >= MissionSiteJumpStop * MissionSiteJumpStop) continue;
            float zStop = MathF.Sqrt(MissionSiteJumpStop * MissionSiteJumpStop - latSq);
            if (p.Z > zStop) jumpDist = MathF.Min(jumpDist, p.Z - zStop);
        }
        return jumpDist;
    }

    /// <summary>Front-view marker: a diamond with label and range, or an edge arrow when the site is off-screen.</summary>
    private void RenderMissionSiteMarkers(float cx, float cy, float fov, Rectangle vp, BitmapFont font)
    {
        bool blinkOn = (_frameTick / 20) % 2 == 0;
        foreach (var s in DormantMissionSites)
        {
            Vector3 world = GetMissionSiteDisplayPosition(s);
            float dist = world.Length();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string txt = s.Uncertainty > 0f
                ? $"{s.Label} ~{(dist / 1000f).ToString("0.0", inv)}KM +/-{(s.Uncertainty / 1000f).ToString("0.0", inv)}"
                : $"{s.Label} {(dist / 1000f).ToString("0.0", inv)}KM";
            Vector3 v = WorldToViewSpace(world);
            Color baseCol = s.IsPoi ? PoiColor : MissionSiteColor;
            Color col = blinkOn || s.IsPoi ? baseCol : C64Palette.WithAlpha(baseCol, 170);

            if (v.Z > 20f)
            {
                float sx = cx + v.X * fov / v.Z;
                float sy = cy - v.Y * fov / v.Z;
                if (sx >= vp.X + 8 && sx <= vp.X + vp.Width - 8 && sy >= vp.Y + 8 && sy <= vp.Y + vp.Height - 8)
                {
                    const float r = 11f;
                    Raylib.DrawLineEx(new Vector2(sx, sy - r), new Vector2(sx + r, sy), 2f, col);
                    Raylib.DrawLineEx(new Vector2(sx + r, sy), new Vector2(sx, sy + r), 2f, col);
                    Raylib.DrawLineEx(new Vector2(sx, sy + r), new Vector2(sx - r, sy), 2f, col);
                    Raylib.DrawLineEx(new Vector2(sx - r, sy), new Vector2(sx, sy - r), 2f, col);
                    Raylib.DrawCircle((int)sx, (int)sy, 2f, col);
                    if (s.Uncertainty > 0f)
                    {
                        float ringR = Math.Clamp(s.Uncertainty * fov / v.Z, 16f, vp.Height * 0.45f);
                        Raylib.DrawCircleLines((int)sx, (int)sy, ringR, C64Palette.WithAlpha(baseCol, 120));
                    }
                    font.DrawTextCentered(txt, sx, sy + r + 4f, 1, col);
                    continue;
                }
            }

            // Off-screen: arrow on the viewport edge pointing the way to turn
            Vector2 dir = new(v.X, -v.Y);
            if (dir.LengthSquared() < 1e-4f) dir = new Vector2(0f, 1f);
            dir = Vector2.Normalize(dir);
            float hx = vp.Width * 0.5f - 26f, hy = vp.Height * 0.5f - 26f;
            float t = MathF.Min(hx / MathF.Max(1e-3f, MathF.Abs(dir.X)), hy / MathF.Max(1e-3f, MathF.Abs(dir.Y)));
            Vector2 tip = new(vp.X + vp.Width * 0.5f + dir.X * t, vp.Y + vp.Height * 0.5f + dir.Y * t);
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2 back = tip - dir * 14f;
            Raylib.DrawTriangle(tip, back - perp * 7f, back + perp * 7f, col);
            Raylib.DrawTriangle(tip, back + perp * 7f, back - perp * 7f, col);
            Vector2 lbl = tip - dir * 30f;
            float half = font.MeasureText(txt, 1) * 0.5f + 4f;
            lbl.X = Math.Clamp(lbl.X, vp.X + half, vp.X + vp.Width - half);
            lbl.Y = Math.Clamp(lbl.Y, vp.Y + 10f, vp.Y + vp.Height - 14f);
            font.DrawTextCentered(txt, lbl.X, lbl.Y - 4f, 1, col);
        }
    }
}
