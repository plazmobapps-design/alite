using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Special docks out in the system (hermit rocks, palaces, hulks, bazaars). Each is a dormant site until the
/// commander flies within range; docking is by "clamp": hold under <see cref="PoiDockSpeed"/> close to it.
/// </summary>
public sealed partial class SpaceWorld
{
    public const string PoiSiteId = "POI";
    public const float PoiDockSpeed = 80f;
    public const float PoiDockMargin = 450f;
    public const float PoiDockSeconds = 2f;
    public static readonly Color PoiColor = new(90, 230, 210, 255);

    /// <summary>Which special dock the commander is docked at (None = the GalCop station).</summary>
    public PoiKind DockedPoi { get; set; }
    public PoiKind SystemPoi { get; private set; }
    /// <summary>The commander's story ending (Warden hives only exist after "BRIDGE"). Set by the game loop.</summary>
    public string StoryEndingForPoi { get; set; } = "";
    public string SystemPoiTitle { get; private set; } = "";
    private float _poiClampTimer;
    private float _poiHintTimer;

    public MissionSite? PoiSite => MissionSites.FirstOrDefault(s => s.IsPoi);

    /// <summary>Places this system's special dock (if it has one) as a dormant site.</summary>
    private void SetupPointOfInterest(StarSystem sys)
    {
        SystemPoi = PointsOfInterest.ForSystem(sys, StoryEndingForPoi);
        SystemPoiTitle = "";
        _poiClampTimer = 0f;
        if (SystemPoi == PoiKind.None) return;
        SystemPoiTitle = PointsOfInterest.Title(SystemPoi, sys);

        var station = Entities.FirstOrDefault(e => e.IsStation);
        Vector3 pos = PlanetPos + PointsOfInterest.OffsetFromPlanet(sys, PlanetRadius);
        for (int attempt = 1; attempt < 8; attempt++)
        {
            bool nearStation = station != null && Vector3.Distance(pos, station.Position) < 9000f;
            bool nearSun = Vector3.Distance(pos, SunPos) < SunRadius + 12000f;
            if (!nearStation && !nearSun) break;
            pos = PlanetPos + PointsOfInterest.OffsetFromPlanet(sys, PlanetRadius, attempt);
        }

        var e = CreateEntity(PointsOfInterest.Hull(SystemPoi), pos, isStation: false);
        e.PoiKind = SystemPoi;
        e.Callsign = SystemPoiTitle;
        e.Speed = 0f;
        e.Energy = 1e7f;
        var site = CreateMissionSite(PoiSiteId, PointsOfInterest.KindLabel(SystemPoi), MissionSiteKind.Remote, pos, [e], pos,
            $"{SystemPoiTitle} - HOLD BELOW {(int)PoiDockSpeed} M/S CLOSE IN TO DOCK");
        site.IsPoi = true;
        site.RevealRange = 9000f;
    }

    public SpaceEntity? PoiEntity => Entities.FirstOrDefault(e => e.PoiKind != PoiKind.None);

    /// <summary>Docking clamps: close in slowly and the special dock pulls you in.</summary>
    private bool UpdatePoiDocking(float dt, CommanderState cmd, StarSystem sys, Action onDocked)
    {
        var poi = PoiEntity;
        if (poi == null) { _poiClampTimer = 0f; return false; }
        float dist = poi.Position.Length();
        float clampRange = poi.Blueprint.BoundingRadius + PoiDockMargin;
        _poiHintTimer -= dt;
        if (dist < clampRange && Speed < PoiDockSpeed)
        {
            _poiClampTimer += dt;
            if (_poiHintTimer <= 0f)
            {
                _poiHintTimer = 0.5f;
                SetMessage($"DOCKING CLAMPS {(int)(Math.Min(1f, _poiClampTimer / PoiDockSeconds) * 100f)}%", 0.8f);
            }
            if (_poiClampTimer >= PoiDockSeconds)
            {
                _poiClampTimer = 0f;
                DockedPoi = poi.PoiKind;   // set first: the dock callback routes on it
                Dock(cmd, sys, onDocked);
                SetMessage($"DOCKED AT {SystemPoiTitle}", 3.5f);
                return true;
            }
        }
        else
        {
            _poiClampTimer = 0f;
            if (dist < clampRange + 2500f && _poiHintTimer <= 0f)
            {
                _poiHintTimer = 4f;
                SetMessage($"{SystemPoiTitle}: SLOW BELOW {(int)PoiDockSpeed} M/S WITHIN {(int)clampRange} M TO DOCK", 3f);
            }
        }
        return false;
    }

    /// <summary>Test/automation hook: dock at the special dock immediately.</summary>
    public bool DockAtPoiNow(CommanderState cmd, StarSystem sys, Action onDocked)
    {
        if (SystemPoi == PoiKind.None) return false;
        DockedPoi = SystemPoi;
        Dock(cmd, sys, onDocked);
        return true;
    }

    /// <summary>Launches from wherever the commander is docked.</summary>
    public void Launch(StarSystem sys)
    {
        var kind = DockedPoi;
        LaunchFromStation(sys);
        if (kind == PoiKind.None || SystemPoi != kind) return;
        var site = PoiSite;
        if (site == null) return;
        // Put the special dock 1 km behind us; the GalCop station is out of the way
        Vector3 p = GetMissionSitePosition(site);
        ShiftWorld(p + new Vector3(0f, 0f, 1000f));
        ActivateMissionSite(site);
        SetMessage($"LAUNCHED FROM {SystemPoiTitle}", 3f);
    }

    /// <summary>Moves the player by <paramref name="delta"/> (everything else shifts the other way).</summary>
    private void ShiftWorld(Vector3 delta)
    {
        PlanetPos -= delta;
        SunPos -= delta;
        foreach (var e in Entities)
        {
            e.Position -= delta;
            e.PrevPosition = e.Position;
        }
    }
}
