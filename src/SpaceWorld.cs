using System.Numerics;
using Raylib_cs;

namespace Alite;

public enum CockpitView
{
    Front = 0,
    Rear = 1,
    Left = 2,
    Right = 3,
    ThirdPerson = 4
}

public enum MissileLockState
{
    None,
    Searching,
    Locked
}

public enum AlertCondition
{
    Docked,
    Green,
    Yellow,
    Red
}

/// <summary>Dogfight behaviour states for hostile ships.</summary>
public enum AiState
{
    Approach,    // closing from long range toward an intercept point
    Attack,      // committed gun run: lead the target, fire when aligned
    BreakOff,    // banking hard past / away from the target after a run
    Reposition,  // looping back round for the next run
    Evade,       // jinking out of the player's sights
    Flee         // damaged and running
}

public sealed class SpaceEntity
{
    public int Id { get; init; }
    public ShipType Type { get; init; }
    public ShipBlueprint Blueprint { get; init; } = null!;
    public Vector3 Position;
    public Vector3 PrevPosition;
    public Vector3 Side = Vector3.UnitX;
    public Vector3 Roof = Vector3.UnitY;
    public Vector3 Nose = Vector3.UnitZ;
    public float Speed;
    public float RollRate;
    public float PitchRate;
    public float Energy;
    public byte NewbFlags;
    public bool Hostile;
    public bool IsStation;
    public bool IsDerelictStation;
    public bool IsCop;
    public bool IsMissile;
    public bool IsCanister;
    public bool IsRock;
    public int CommodityIndex;
    public int TargetEntityId = -1;
    /// <summary>Raider attacking another ship (escort / distress encounters); -1 = attacks the player.</summary>
    public int PreyEntityId = -1;
    public float FireCooldown;
    public float MissileCooldown = 6f;
    public int MissilesLeft;
    public float HitFlashTimer;
    public float SmokeTimer;
    public float LifeTime;
    public string AttackReason = "";
    public string MissionId = "";
    public string Callsign = "";
    public bool IsMissionTarget;
    public bool IsScanTarget;
    public bool IsCloaked;
    public bool IsMissionEscort;
    public bool IsMissionProtectee;
    /// <summary>Cloaked ambushers: invisible to the scanner until they decloak.</summary>
    public bool HiddenFromScanner;
    /// <summary>Non-GalCop special dock (hermit rock, palace, hulk, bazaar).</summary>
    public PoiKind PoiKind;
    /// <summary>Hostile ship waiting for the commander to answer its hail.</summary>
    public bool HoldFire;
    /// <summary>Counts down to a hyperspace departure (ships leaving after a deal); 0 = staying.</summary>
    public float DepartTimer;

    // Dogfight AI state
    public AiState Ai = AiState.Approach;
    public float AiTimer;
    public float AiSkill = 1f;
    public float AiBreakRange = 1100f;
    public float AiJinkTimer;
    public float AiLastEnergy = -1f;
    public bool AiInitialized;
    public int AiBreakOffs;
    public float AiPrevDist = -1f;
    public float AiFlybyCooldown;
    /// <summary>Stored manoeuvre heading (player-relative space; rotated with the world each frame).</summary>
    public Vector3 AiManeuverDir = Vector3.UnitZ;

    public bool IsPirate => (NewbFlags & 0x08) != 0;
    public bool IsTrader => (NewbFlags & 0x01) != 0;
}

public struct ExplosionParticle
{
    public Vector3 Pos;
    public Vector3 Vel;
    public float Life;
    public float MaxLife;
    public Color Color;
    public float Size;
}

public struct ShockwaveRing
{
    public Vector3 Pos;
    public float Radius;
    public float MaxRadius;
    public float Life;
    public float MaxLife;
    public Color Color;
}

public struct LaserFlash
{
    public Vector3 Start;
    public Vector3 End;
    public Color Color;
    public float Timer;
}

public struct ExhaustTrailParticle
{
    public Vector3 Pos;
    public float Life;
    public float MaxLife;
    public float Size;
    public Color Color;
}

/// <summary>
/// Full 3D space simulation, solid collision physics, and HD shaded + vector renderer.
/// </summary>
public sealed partial class SpaceWorld
{
    public const float PlayerRadius = 32f;
    public const float HyperspaceDuration = 3.6f;
    public const float DockingSequenceDuration = 2.4f;

    private readonly IReadOnlyDictionary<ShipType, ShipBlueprint> _blueprints;
    private readonly AudioSynth _audio;
    private readonly SpaceShaders? _shaders;
    private readonly Random _rng = new();

    private int _nextEntityId = 1;
    private int _tidyCounter;
    private float _simTime;

    // Multi-depth starfield in player-local space
    private readonly Vector3[] _stars = new Vector3[260];
    private readonly Color[] _starColors = new Color[260];

    // System visual seed info
    private ushort _systemSeed0 = 0x5A4A;
    private ushort _systemSeed1 = 0x0248;
    private byte _systemEconomy = 5;
    private byte _systemTechLevel = 4;
    private byte _systemPopulation = 25;

    public Quaternion WorldToPlayerRotation { get; private set; } = Quaternion.Identity;

    // Celestial bodies in player-centered world space
    public Vector3 PlanetPos { get; set; }
    public float PlanetRadius { get; private set; } = 6000f;
    public Vector3 SunPos { get; set; }
    public float SunRadius { get; private set; } = 13500f;

    public List<SpaceEntity> Entities { get; } = [];
    public List<ExplosionParticle> Explosions { get; } = [];
    public List<ShockwaveRing> Shockwaves { get; } = [];
    public List<LaserFlash> LaserFlashes { get; } = [];
    public List<ExhaustTrailParticle> ThrusterTrails { get; } = [];

    // Rendering & telemetry
    public GraphicsStyle VisualStyle { get; set; } = GraphicsStyle.Realistic;
    public bool ShadedGraphics => VisualStyle != GraphicsStyle.Wireframe;
    public int CollisionCount { get; private set; }
    /// <summary>Solid hull-to-hull hits between the player and another ship (not canisters, rocks or stations).</summary>
    public int PlayerShipCollisionCount { get; private set; }
    /// <summary>Test harness only: player takes no damage (used by the --verify dogfight simulation).</summary>
    public bool DebugInvulnerable { get; set; }
    public float ScreenShakeTimer { get; private set; }
    public float ScreenShakeIntensity { get; private set; }

    // Player flight & combat state
    public bool IsDocked { get; set; } = true;
    public CockpitView View { get; set; } = CockpitView.Front;
    public bool IsThirdPerson => View == CockpitView.ThirdPerson;
    private int ActiveLaserMountIndex => View == CockpitView.ThirdPerson ? 0 : (int)View;
    public float Speed { get; set; } = 0f;
    public float MaxPlayerSpeed => TowSpeedCap > 0f ? TowSpeedCap : 420f;
    /// <summary>Set while a salvage tow is attached: caps speed and locks the in-system jump drive.</summary>
    public float TowSpeedCap { get; set; }
    public float RollRate { get; private set; }
    public float PitchRate { get; private set; }
    private float _chaseBankRoll;
    private float _chaseBankPitch;
    public bool MouseSteerEnabled { get; set; }
    public Rectangle LastViewport { get; private set; } = new(0, 34, 1280, 540);

    public void ToggleThirdPerson()
    {
        View = View == CockpitView.ThirdPerson ? CockpitView.Front : CockpitView.ThirdPerson;
        _audio.PlayBeep(View == CockpitView.ThirdPerson ? 720f : 600f);
        SetMessage(View == CockpitView.ThirdPerson ? "3RD-PERSON CHASE CAMERA [5 / K]" : "FRONT COCKPIT VIEW [1 / K]", 1.8f);
    }

    public void ToggleMouseSteer()
    {
        MouseSteerEnabled = !MouseSteerEnabled;
        _audio.PlayBeep(MouseSteerEnabled ? 660f : 480f);
        SetMessage(MouseSteerEnabled ? "MOUSE STEERING ON [V / R-CLICK]" : "MOUSE STEERING OFF [V / R-CLICK]", 1.8f);
    }

    public float FrontShield { get; private set; } = 100f;
    public float AftShield { get; private set; } = 100f;
    public float[] EnergyBanks { get; } = [100f, 100f, 100f, 100f];
    public float CabinTemp { get; private set; } = 15f;
    public float LaserTemp { get; private set; } = 0f;
    public bool LaserOverheated { get; private set; }
    public float PlayerLaserCooldown { get; private set; }
    public float PlayerLaserFlash { get; private set; }
    public Vector3? PlayerLaserHitWorld { get; private set; }
    public Color PlayerLaserColor { get; private set; } = C64Palette.Yellow;

    public MissileLockState MissileState { get; private set; } = MissileLockState.None;
    public int LockedEntityId { get; private set; } = -1;

    public bool InSafeZone { get; private set; }
    public bool EcmActive { get; private set; }
    public float EcmTimer { get; private set; }
    public bool DockingComputerActive { get; set; }
    public float DockingSequenceTimer { get; private set; }
    public bool IsDockingInProgress => DockingSequenceTimer > 0f;
    private int _dockingStationId = -1;
    private float _incomingDamageScale = 1f;
    /// <summary>Energy Shield Enhancer: 30% less incoming damage.</summary>
    public const float ShieldEnhancerDamageScale = 0.7f;
    /// <summary>Current commander's difficulty (set every frame from the commander; affects enemies and damage).</summary>
    public Difficulty Difficulty { get; set; } = Difficulty.Easy;
    public float IncomingDamageScale => _incomingDamageScale;
    private float _sinceLastHit = 99f;
    public float HyperspaceTimer { get; private set; }
    public int HyperspaceTargetSystem { get; private set; } = -1;
    public bool IsGalacticHyperspace { get; private set; }
    public string HyperspaceDestName { get; private set; } = "";
    public float ArrivalFlashTimer { get; private set; }

    // Pre-jump countdown: the pilot keeps full control and can abort; fuel / galactic drive are only consumed at engage.
    public const float HyperspaceCountdownDuration = 3.0f;
    public float HyperspaceCountdown { get; private set; }
    public bool IsHyperspaceCountingDown => HyperspaceCountdown > 0f;
    public string PendingHyperspaceDestName { get; private set; } = "";
    private int _pendingHyperTarget = -1;
    private bool _pendingHyperGalactic;
    private StarSystem? _pendingHyperCurrent;
    private StarSystem? _pendingHyperTargetSys;
    private int _pendingHyperFuelCost;
    private int _lastCountdownSecond;

    public string StatusMessage { get; private set; } = "";
    private float _statusTimer;
    public float ShieldHitFlash { get; private set; }
    public float AltitudeRatio { get; private set; } = 1f;
    public bool IsSupernovaSystem { get; set; }
    public float ActiveScanProgress { get; set; }
    public string ActiveScanTargetName { get; set; } = "";
    public List<MissionCompletionRecord> PendingEventDebriefs { get; } = [];
    private Vector3 _lastAttackerPos;
    private float _lastAttackerTimer;
    private string _lastAttackerLabel = "";
    private float _attackWarningCooldown;
    private Rectangle _timeSkipButtonRect;

    private float _spawnTimer = 18f;
    private int _frameTick;

    public SpaceWorld(IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, AudioSynth audio, SpaceShaders? shaders = null)
    {
        _blueprints = blueprints;
        _audio = audio;
        _shaders = shaders;
        InitStars();
    }

    public AlertCondition GetCondition()
    {
        if (IsDocked) return AlertCondition.Docked;
        if (TotalEnergyFraction < 0.35f || _lastAttackerTimer > 0f) return AlertCondition.Red;

        bool closeHostile = false;
        bool scannerContact = false;
        foreach (var e in Entities)
        {
            if (e.IsMissile && e.TargetEntityId < 0)
                return AlertCondition.Red;

            float d = e.Position.Length();
            if (e.Hostile && d < 3000f)
                closeHostile = true;
            if (!e.IsStation && !e.IsCanister && d <= 7000f)
                scannerContact = true;
        }
        if (closeHostile) return AlertCondition.Red;
        if (!InSafeZone && scannerContact) return AlertCondition.Yellow;
        return AlertCondition.Green;
    }

    public float TotalEnergyFraction =>
        (EnergyBanks[0] + EnergyBanks[1] + EnergyBanks[2] + EnergyBanks[3]) / 400f;

    public void SetMessage(string msg, float duration = 3.5f)
    {
        StatusMessage = msg;
        _statusTimer = duration;
    }

    private void TriggerShake(float duration, float intensity)
    {
        ScreenShakeTimer = MathF.Max(ScreenShakeTimer, duration);
        ScreenShakeIntensity = MathF.Max(ScreenShakeIntensity, intensity);
    }

    private void InitStars()
    {
        for (int i = 0; i < _stars.Length; i++)
        {
            _stars[i] = new Vector3(
                (_rng.NextSingle() * 2f - 1f) * 2000f,
                (_rng.NextSingle() * 2f - 1f) * 2000f,
                (_rng.NextSingle() * 2f - 1f) * 2000f
            );
            _starColors[i] = (i % 9) switch
            {
                0 => C64Palette.Cyan,
                1 => C64Palette.Yellow,
                2 => C64Palette.LightBlue,
                3 => C64Palette.LightRed,
                _ => (i % 2 == 0) ? C64Palette.White : C64Palette.LightGrey
            };
        }
    }

    public static ShipType GetStationTypeForSystem(StarSystem system)
    {
        if (system.Government <= 1)
            return (system.Seed0 & 3) == 0 ? ShipType.Coriolis : ShipType.Bastion;
        if (system.DisplayTechLevel >= 12)
            return (system.Seed0 & 1) == 0 ? ShipType.Ocellus : ShipType.Dodo;
        if (system.DisplayTechLevel >= 10)
            return (system.Seed0 & 1) == 0 ? ShipType.Dodo : ShipType.Ocellus;
        if (system.Economy is 5 or 6)
            return (system.Seed1 & 1) == 0 ? ShipType.Orbis : ShipType.Coriolis;
        if (system.Economy <= 1)
            return (system.Seed1 & 1) == 0 ? ShipType.HexagonOutpost : ShipType.Coriolis;

        return ((system.Seed0 + system.Economy + system.Government) & 3) switch
        {
            0 => ShipType.Coriolis,
            1 => ShipType.Orbis,
            2 => ShipType.HexagonOutpost,
            _ => ShipType.Bastion
        };
    }

    private void ConfigureSystemScale(StarSystem system)
    {
        var profile = SpaceShaders.GetSystemVisualProfile(
            system.Seed0, system.Seed1, system.Economy, system.TechLevel, system.Population, VisualStyle);

        // Scale planetary and solar radii monumentally above ship/station scales (gas giants largest)
        PlanetRadius = profile.Biome == 1
            ? Math.Clamp(system.RadiusKm * 2.15f, 9500f, 13500f)
            : Math.Clamp(system.RadiusKm * 1.45f, 4200f, 9200f);
        SunRadius = 11000f + (system.Seed0 % 5) * 1800f;
    }

    public void LaunchFromStation(StarSystem system)
    {
        _systemSeed0 = system.Seed0;
        _systemSeed1 = system.Seed1;
        _systemEconomy = system.Economy;
        _systemTechLevel = system.TechLevel;
        _systemPopulation = system.Population;
        ConfigureSystemScale(system);
        WorldToPlayerRotation = Quaternion.Identity;

        IsDocked = false;
        DockedPoi = PoiKind.None;
        View = CockpitView.Front;
        DockingComputerActive = false;
        DockingSequenceTimer = 0f;
        _dockingStationId = -1;
        IsSupernovaSystem = false;
        ActiveScanProgress = 0f;
        ActiveScanTargetName = "";
        PendingEventDebriefs.Clear();
        _spawnTimer = 18f;
        HyperspaceTimer = 0f;
        HyperspaceCountdown = 0f;
        _pendingHyperTarget = -1;
        Speed = 160f;
        RollRate = 0f;
        PitchRate = 0f;
        _chaseBankRoll = 0f;
        _chaseBankPitch = 0f;
        FrontShield = 100f;
        AftShield = 100f;
        for (int i = 0; i < 4; i++) EnergyBanks[i] = 100f;
        CabinTemp = 15f;
        LaserTemp = 0f;
        LaserOverheated = false;
        MissileState = MissileLockState.None;
        LockedEntityId = -1;

        Entities.Clear();
        MissionSites.Clear();
        Hail = null;
        CancelInSystemJump(silent: true);
        TowSpeedCap = 0f;
        Explosions.Clear();
        Shockwaves.Clear();
        MistClouds.Clear();
        ResetDistress();
        ClearRace();
        ClearLandingSite();
        ResetWitchspaceState();
        DeathTimer = -1f;
        LaserFlashes.Clear();
        ThrusterTrails.Clear();

        var stationType = GetStationTypeForSystem(system);
        var stationPos = new Vector3(0f, 0f, -720f);
        var station = CreateEntity(stationType, stationPos, isStation: true);
        station.Side = Vector3.UnitX;
        station.Roof = Vector3.UnitY;
        station.Nose = Vector3.UnitZ;
        station.RollRate = 0.25f;
        Entities.Add(station);

        PlanetPos = new Vector3(-PlanetRadius * 0.65f, -PlanetRadius * 0.34f, PlanetRadius * 2.65f);
        SunPos = new Vector3(SunRadius * 2.75f, SunRadius * 0.95f, -SunRadius * 1.45f);

        if (system.Government >= 2)
        {
            ShipType patrol = (system.Government >= 6 && (system.Seed1 & 3) == 0)
                ? ShipType.FederalCorvette
                : ((system.Seed0 & 1) == 0 ? ShipType.Viper : ShipType.EagleMk2);
            var patrolShip = SpawnShip(patrol, new Vector3(920f, 260f, 1650f), hostile: false);
            patrolShip.Nose = Vector3.Normalize(new Vector3(-0.35f, -0.10f, 0.93f));
            RebuildBasisFromNose(patrolShip);
        }
        ShipType localTraffic = system.DisplayTechLevel >= 10 && (system.Seed1 & 1) == 0
            ? ShipType.ImperialCourier
            : (system.DisplayTechLevel >= 12 && (system.Seed0 & 3) == 1 ? ShipType.ImperialClipper
            : (system.Economy <= 2 && (system.Seed1 & 2) == 0 ? ShipType.MuleFreighter
            : (system.DisplayTechLevel >= 8 && (system.Seed0 & 2) == 0 ? ShipType.MantaLiner : ShipType.Shuttle)));
        var traderShip = SpawnShip(localTraffic, new Vector3(-1180f, -190f, 2200f), hostile: false);
        traderShip.Nose = Vector3.Normalize(new Vector3(0.45f, 0.08f, -0.89f));
        RebuildBasisFromNose(traderShip);

        SetupLandingSite(system);
        SetupPointOfInterest(system);
        SetMessage($"LAUNCHED FROM {system.Name} STATION", 3.5f);
        _audio.PlayDockChime();
    }

    public void EnterSystemAfterHyperspace(StarSystem system, bool witchspaceMisjump = false)
    {
        _systemSeed0 = system.Seed0;
        _systemSeed1 = system.Seed1;
        _systemEconomy = system.Economy;
        _systemTechLevel = system.TechLevel;
        _systemPopulation = system.Population;
        ConfigureSystemScale(system);
        WorldToPlayerRotation = Quaternion.Identity;

        IsDocked = false;
        DockedPoi = PoiKind.None;
        View = CockpitView.Front;
        DockingComputerActive = false;
        DockingSequenceTimer = 0f;
        _dockingStationId = -1;
        IsSupernovaSystem = false;
        ActiveScanProgress = 0f;
        ActiveScanTargetName = "";
        PendingEventDebriefs.Clear();
        _spawnTimer = 18f;
        Speed = 220f;
        RollRate = 0f;
        PitchRate = 0f;
        _chaseBankRoll = 0f;
        _chaseBankPitch = 0f;
        MissileState = MissileLockState.None;
        LockedEntityId = -1;
        Entities.Clear();
        MissionSites.Clear();
        Hail = null;
        CancelInSystemJump(silent: true);
        TowSpeedCap = 0f;
        Explosions.Clear();
        Shockwaves.Clear();
        MistClouds.Clear();
        ResetDistress();
        ClearRace();
        ClearLandingSite();
        ResetWitchspaceState();
        DeathTimer = -1f;
        LaserFlashes.Clear();
        ThrusterTrails.Clear();

        if (witchspaceMisjump)
        {
            SetupWitchspace();
            return;
        }

        // Place Coriolis/orbital station 1 to 4 minutes away at max speed (27,000m - 98,000m)
        float tDist = ((system.Seed0 * 7 + system.Seed1 * 13 + system.Economy * 29) & 0xFF) / 255f;
        float stationTravelDist = 27000f + tDist * 71000f;
        float latX = (((system.Seed0 & 7) - 3.5f) * 0.028f) * stationTravelDist;
        float latY = ((((system.Seed1 >> 2) & 7) - 3.5f) * 0.018f) * stationTravelDist;
        var stationPos = new Vector3(latX, latY, stationTravelDist);

        Vector3 orbitalDir = Vector3.Normalize(new Vector3(0.22f, -0.14f, 1.0f));
        PlanetPos = stationPos + orbitalDir * (PlanetRadius + 2400f);
        SetupLandingSite(system);
        SunPos = new Vector3(-SunRadius * 2.9f, SunRadius * 1.0f, stationTravelDist * 0.45f + SunRadius * 1.6f);

        var stationType = GetStationTypeForSystem(system);
        var station = CreateEntity(stationType, stationPos, isStation: true);
        station.Nose = Vector3.Normalize(PlanetPos - stationPos);
        station.Side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, station.Nose));
        station.Roof = Vector3.Cross(station.Nose, station.Side);
        station.RollRate = 0.25f;
        Entities.Add(station);

        int pirateCount = system.Government switch
        {
            0 => 3,
            1 => 2,
            2 => 1 + _rng.Next(2),
            3 => 1,
            4 or 5 => _rng.Next(4) == 0 ? 1 : 0,
            _ => 0 // Democracy & Corporate State: safe arrival for Clean pilots
        };
        ShipType[] pirateTypes =
        [
            ShipType.Sidewinder, ShipType.Krait, ShipType.Mamba, ShipType.Adder,
            ShipType.Gecko, ShipType.CobraMk3Pirate, ShipType.EagleMk2, ShipType.Vulture, ShipType.KraitMk2,
            ShipType.WaspInterceptor, ShipType.WaspInterceptor, ShipType.CorsairGunship
        ];
        for (int i = 0; i < pirateCount; i++)
        {
            var pt = pirateTypes[_rng.Next(pirateTypes.Length)];
            var pos = EnsureClearOfCelestials(new Vector3(
                (_rng.NextSingle() - 0.5f) * 2600f,
                (_rng.NextSingle() - 0.5f) * 1400f,
                2500f + i * 520f));
            SpawnShip(pt, pos, hostile: true, "PIRATE RAID");
        }

        if (system.Government >= 4)
        {
            ShipType friendly = (system.Seed1 % 3) switch
            {
                0 => ShipType.ImperialCourier,
                1 => ShipType.ImperialClipper,
                _ => ShipType.Python
            };
            var trPos = EnsureClearOfCelestials(new Vector3(-1250f, 320f, 3400f));
            var tr = SpawnShip(friendly, trPos, hostile: false);
            Vector3 laneDir = stationPos - trPos;
            tr.Nose = laneDir.LengthSquared() > 1f ? Vector3.Normalize(laneDir) : Vector3.UnitZ;
            RebuildBasisFromNose(tr);
        }

        SpawnShip(ShipType.Asteroid, EnsureClearOfCelestials(new Vector3(1400f, -280f, 3100f)), hostile: false);

        SetupPointOfInterest(system);

        string arriveMsg = pirateCount > 0
            ? $"ARRIVED IN {system.Name} - {pirateCount} PIRATE SIGNATURE(S)"
            : $"ARRIVED IN {system.Name} ({system.GovernmentName.ToUpperInvariant()})";
        SetMessage(arriveMsg, 4.0f);
    }

    public SpaceEntity SpawnShip(ShipType type, Vector3 pos, bool hostile, string attackReason = "")
    {
        var e = CreateEntity(type, pos, isStation: false);
        e.Hostile = hostile;
        e.AttackReason = !string.IsNullOrEmpty(attackReason)
            ? attackReason
            : (hostile ? (e.IsCop ? "GALCOP INTERCEPT" : "PIRATE RAID") : "");
        e.Speed = e.IsRock ? 35f : e.Blueprint.MaxSpeed * 6.5f;
        e.Nose = Vector3.Normalize(hostile ? -pos : new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f));
        if (e.Nose.LengthSquared() < 0.01f) e.Nose = -Vector3.UnitZ;
        RebuildBasisFromNose(e);
        Entities.Add(e);
        return e;
    }

    private SpaceEntity CreateEntity(ShipType type, Vector3 pos, bool isStation)
    {
        var bp = _blueprints[type];
        return new SpaceEntity
        {
            Id = _nextEntityId++,
            Type = type,
            Blueprint = bp,
            Position = pos,
            PrevPosition = pos,
            Energy = Math.Max(1, (int)bp.MaxEnergy) * (isStation || !IsHardenedByDifficulty(type) ? 1f : DifficultyRules.EnemyHull(Difficulty)),
            NewbFlags = bp.DefaultNewbFlags,
            IsStation = isStation,
            IsCop = type is ShipType.Viper or ShipType.FederalCorvette,
            IsMissile = type == ShipType.Missile,
            IsCanister = type == ShipType.CargoCanister || type == ShipType.AlloyPlate || type == ShipType.Splinter,
            IsRock = type == ShipType.Asteroid || type == ShipType.Boulder || type == ShipType.RockHermit,
            CommodityIndex = type == ShipType.Splinter ? 12 : _rng.Next(0, 15),
            MissilesLeft = bp.Missiles
        };
    }

    public void StartHyperspace(int targetSystemIdx, bool galactic, StarSystem current, StarSystem? target)
    {
        if (IsDocked)
        {
            SetMessage("LAUNCH BEFORE HYPERSPACE!", 2.5f);
            _audio.PlayAlert();
            return;
        }
        HyperspaceCountdown = 0f;
        _pendingHyperTarget = -1;
        _audio.StopHyperdriveSpoolUp();
        HyperspaceTargetSystem = targetSystemIdx;
        IsGalacticHyperspace = galactic;
        HyperspaceTimer = HyperspaceDuration;
        RollMisjump(galactic);
        string dest = galactic ? $"GALAXY {((current.Index + 1) % 8) + 1}" : target?.Name ?? "DEST";
        HyperspaceDestName = dest;
        SetMessage(galactic ? "GALACTIC HYPERSPACE ENGAGED" : $"HYPERSPACE TO {dest}", HyperspaceDuration);
        _audio.PlayHyperspace();
    }

    /// <summary>
    /// Arms the 3-second hyperspace countdown. The player keeps flying (and can be shot) until it reaches zero;
    /// pressing H/G again aborts at no cost. Fuel (or the galactic drive) is only consumed when the jump engages.
    /// </summary>
    public bool BeginHyperspaceCountdown(int targetSystemIdx, bool galactic, StarSystem current, StarSystem? target, int fuelCost)
    {
        if (IsDocked)
        {
            SetMessage("LAUNCH BEFORE HYPERSPACE!", 2.5f);
            _audio.PlayAlert();
            return false;
        }
        if (HyperspaceTimer > 0f || IsDockingInProgress || IsHyperspaceCountingDown || IsDying) return false;
        if (InSystemJumpActive)
        {
            SetMessage("JUMP DRIVE ACTIVE - HYPERDRIVE LOCKED", 1.6f);
            _audio.PlayAlert();
            return false;
        }

        _pendingHyperTarget = targetSystemIdx;
        _pendingHyperGalactic = galactic;
        _pendingHyperCurrent = current;
        _pendingHyperTargetSys = target;
        _pendingHyperFuelCost = Math.Max(0, fuelCost);
        PendingHyperspaceDestName = galactic ? $"GALAXY {((current.Index + 1) % 8) + 1}" : target?.Name ?? "DEST";
        HyperspaceCountdown = HyperspaceCountdownDuration;
        _lastCountdownSecond = (int)MathF.Ceiling(HyperspaceCountdownDuration);
        _audio.PlayCountdownTick(_lastCountdownSecond);
        _audio.PlayHyperdriveSpoolUp(HyperspaceCountdownDuration);
        SetMessage(galactic ? "GALACTIC DRIVE CHARGING - [G] TO ABORT" : $"HYPERDRIVE CHARGING: {PendingHyperspaceDestName} - [H] TO ABORT", HyperspaceCountdownDuration);
        return true;
    }

    public void CancelHyperspaceCountdown(string reason = "HYPERSPACE ABORTED")
    {
        if (!IsHyperspaceCountingDown) return;
        HyperspaceCountdown = 0f;
        _pendingHyperTarget = -1;
        _audio.StopHyperdriveSpoolUp();
        _audio.PlayHyperspaceAbort();
        SetMessage(reason, 2.0f);
    }

    /// <summary>Advances the countdown; returns true on the frame the jump engages (tunnel starts).</summary>
    private bool UpdateHyperspaceCountdown(float dt, CommanderState cmd)
    {
        if (!IsHyperspaceCountingDown) return false;

        HyperspaceCountdown -= dt;
        float progress = 1f - Math.Clamp(HyperspaceCountdown / HyperspaceCountdownDuration, 0f, 1f);
        // Drive vibration builds as it charges
        ScreenShakeTimer = MathF.Max(ScreenShakeTimer, 0.06f);
        ScreenShakeIntensity = MathF.Max(ScreenShakeIntensity, 0.15f + progress * progress * 1.4f);

        int sec = (int)MathF.Ceiling(MathF.Max(0f, HyperspaceCountdown));
        if (sec < _lastCountdownSecond && sec > 0)
        {
            _lastCountdownSecond = sec;
            _audio.PlayCountdownTick(sec);
        }

        if (HyperspaceCountdown > 0f) return false;

        HyperspaceCountdown = 0f;
        int target = _pendingHyperTarget;
        _pendingHyperTarget = -1;
        if (target < 0 || _pendingHyperCurrent == null) return false;

        if (_pendingHyperGalactic)
        {
            if (!cmd.HasGalacticHyperdrive)
            {
                SetMessage("NO GALACTIC HYPERDRIVE FITTED", 2.0f);
                _audio.PlayAlert();
                return false;
            }
            cmd.HasGalacticHyperdrive = false;
        }
        else
        {
            if (_pendingHyperFuelCost > cmd.FuelTenths)
            {
                SetMessage("INSUFFICIENT FUEL FOR HYPERSPACE", 2.5f);
                _audio.PlayAlert();
                return false;
            }
            cmd.FuelTenths -= _pendingHyperFuelCost;
        }

        StartHyperspace(target, _pendingHyperGalactic, _pendingHyperCurrent, _pendingHyperTargetSys);
        return HyperspaceTimer > 0f;
    }

    /// <summary>Checks the jump drive and works out how far the next in-system jump would carry the ship.</summary>
    private bool PlanInSystemJump(CommanderState cmd, out float distance)
    {
        distance = 0f;
        if (IsDocked || IsDying) return false;
        if (IsHyperspaceCountingDown)
        {
            SetMessage("HYPERDRIVE CHARGING - JUMP DRIVE LOCKED", 1.6f);
            _audio.PlayAlert();
            return false;
        }
        if (InWitchspace)
        {
            SetMessage("WITCHSPACE - NO GRAVITY WELL FOR THE JUMP DRIVE", 2.0f);
            _audio.PlayAlert();
            return false;
        }
        if (TowSpeedCap > 0f)
        {
            SetMessage("TOW CABLE ATTACHED - JUMP DRIVE OFFLINE", 2.0f);
            _audio.PlayAlert();
            return false;
        }
        if (InSafeZone)
        {
            SetMessage("MASS LOCKED NEAR STATION", 2.0f);
            _audio.PlayAlert();
            return false;
        }
        foreach (var e in Entities)
        {
            if (!e.IsStation && e.Position.Length() < 1600f)
            {
                SetMessage("MASS LOCKED - SHIPS NEARBY", 2.0f);
                _audio.PlayAlert();
                return false;
            }
        }

        var st = Entities.FirstOrDefault(e => e.IsStation);
        bool aimingAtSun = SunPos.Z > 0f && SunPos.LengthSquared() > 1f
            && Vector3.Dot(Vector3.Normalize(SunPos), Vector3.UnitZ) > 0.72f;
        float navDist = st != null ? st.Position.Length() : PlanetPos.Length();
        float sunSurfDist = MathF.Max(0f, SunPos.Length() - SunRadius);
        float jumpDist = aimingAtSun
            ? Math.Clamp(sunSurfDist * 0.55f, 4500f, 24000f)
            : Math.Clamp(navDist * 0.16f, 3200f, 11000f);

        float planetMinClearR = PlanetRadius + 1600f;
        float planetLatSq = PlanetPos.X * PlanetPos.X + PlanetPos.Y * PlanetPos.Y;
        if (PlanetPos.Z > 0f && planetLatSq < planetMinClearR * planetMinClearR)
        {
            float zStop = MathF.Sqrt(planetMinClearR * planetMinClearR - planetLatSq);
            if (PlanetPos.Z <= zStop + 100f)
            {
                SetMessage("TOO CLOSE TO PLANET", 2.0f);
                return false;
            }
            jumpDist = MathF.Min(jumpDist, PlanetPos.Z - zStop);
        }

        float sunMinClearR = SunRadius + 1600f;
        float sunLatSq = SunPos.X * SunPos.X + SunPos.Y * SunPos.Y;
        if (SunPos.Z > 0f && sunLatSq < sunMinClearR * sunMinClearR)
        {
            float zStop = MathF.Sqrt(sunMinClearR * sunMinClearR - sunLatSq);
            if (SunPos.Z <= zStop + 100f)
            {
                SetMessage("TOO CLOSE TO SUN", 2.0f);
                return false;
            }
            jumpDist = MathF.Min(jumpDist, SunPos.Z - zStop);
        }

        if (st != null && st.Position.Z > 0f)
        {
            float stLatSq = st.Position.X * st.Position.X + st.Position.Y * st.Position.Y;
            if (stLatSq < 3900f * 3900f)
            {
                float zStop = MathF.Sqrt(3900f * 3900f - stLatSq);
                if (st.Position.Z > zStop)
                    jumpDist = MathF.Min(jumpDist, st.Position.Z - zStop);
            }
        }

        jumpDist = ClampJumpForMissionSites(jumpDist);

        if (jumpDist < 350f)
        {
            SetMessage("MASS LOCKED NEAR CELESTIAL BODY", 2.0f);
            return false;
        }

        distance = jumpDist;
        return true;
    }

    /// <summary>Moves the whole world back along the view axis (the ship advances by <paramref name="dist"/>).</summary>
    private void ShiftForJump(float dist)
    {
        PlanetPos -= new Vector3(0, 0, dist);
        SunPos -= new Vector3(0, 0, dist);
        foreach (var e in Entities)
        {
            e.Position.Z -= dist;
            e.PrevPosition = e.Position;
        }
        ShiftMistClouds(dist);
        ShiftRaceRings(dist);
    }

    /// <summary>Instant jump with no transit sequence or interdiction (scripted moves and tests).</summary>
    public bool InSystemJumpNow(CommanderState cmd)
    {
        if (InSystemJumpActive || !PlanInSystemJump(cmd, out float dist)) return false;
        ShiftForJump(dist);
        SetMessage("IN-SYSTEM JUMP", 1.5f);
        return true;
    }

    public bool CanTimeSkipToSun(CommanderState cmd)
    {
        if (IsDocked || IsDockingInProgress || HyperspaceTimer > 0f || IsHyperspaceCountingDown) return false;
        bool hasGoal = cmd.ActiveMissions.Count > 0
            || cmd.TrumbleCount > 0
            || (cmd.HasFuelScoops && cmd.FuelTenths < cmd.MaxFuelTenths);
        if (!hasGoal) return false;
        if (SunPos.Z <= 0f || SunPos.LengthSquared() < 1f) return false;
        float dist = SunPos.Length();
        if (dist <= SunRadius + 2400f) return false;
        return Vector3.Dot(SunPos / dist, Vector3.UnitZ) > 0.72f;
    }

    public bool TryTimeSkipToSun(CommanderState cmd)
    {
        if (!CanTimeSkipToSun(cmd)) return false;
        float curDist = SunPos.Length();
        float targetDist = SunRadius + 1800f;
        Vector3 delta = (SunPos / curDist) * (curDist - targetDist);

        SunPos -= delta;
        PlanetPos -= delta;
        foreach (var e in Entities)
        {
            e.Position -= delta;
            e.PrevPosition = e.Position;
        }
        Speed = 120f;
        ArrivalFlashTimer = 0.38f;
        _audio.PlayHyperspaceArrival();
        SetMessage(cmd.TrumbleCount > 0
            ? "TIME SKIPPED TO SUN CORONA - HOLD TO BURN TRUMBLES!"
            : "TIME SKIPPED TO SOLAR CORONA!", 3.5f);
        return true;
    }

    public bool WarpToClosestStation()
    {
        CabinTemp = 22f;
        var station = Entities.Where(e => e.IsStation).OrderBy(e => e.Position.LengthSquared()).FirstOrDefault();
        if (station == null) return false;

        Vector3 dest = station.Position + station.Nose * (GetStationSlotZ(station) + 1250f);
        SunPos -= dest;
        PlanetPos -= dest;
        foreach (var e in Entities)
        {
            e.Position -= dest;
            e.PrevPosition = e.Position;
        }

        if (station.Position.LengthSquared() > 1f)
        {
            Vector3 dir = Vector3.Normalize(station.Position);
            if (dir.Z < -0.999f)
            {
                ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
            }
            else if (dir.Z < 0.9999f)
            {
                Vector3 cross = Vector3.Cross(dir, Vector3.UnitZ);
                if (cross.LengthSquared() > 0.0001f)
                {
                    float angle = MathF.Acos(Math.Clamp(dir.Z, -1f, 1f));
                    ApplyWorldRotation(Quaternion.CreateFromAxisAngle(Vector3.Normalize(cross), angle));
                }
            }
        }

        Speed = 120f;
        RollRate = 0f;
        PitchRate = 0f;
        InSafeZone = true;
        ArrivalFlashTimer = 0.42f;
        _audio.PlayHyperspaceArrival();
        SetMessage("RETURNED TO CLOSEST STATION SAFE ZONE - PRESS [C] OR FLY IN!", 4.5f);
        return true;
    }

    public void ArmOrToggleMissile()
    {
        if (IsDocked) return;
        if (MissileState == MissileLockState.Locked)
        {
            MissileState = MissileLockState.None;
            LockedEntityId = -1;
            SetMessage("MISSILE UNARMED", 1.5f);
            return;
        }
        MissileState = MissileLockState.Searching;
        LockedEntityId = -1;
        SetMessage("MISSILE TARGETING...", 1.5f);
        _audio.PlayBeep(520f);
    }

    public void UnarmMissile()
    {
        MissileState = MissileLockState.None;
        LockedEntityId = -1;
        SetMessage("MISSILE UNARMED", 1.5f);
    }

    public void FireMissile(CommanderState cmd)
    {
        if (IsDocked || cmd.Missiles <= 0) return;
        if (MissileState != MissileLockState.Locked || LockedEntityId < 0)
        {
            SetMessage("LOCK TARGET WITH [T] FIRST", 2.0f);
            _audio.PlayAlert();
            return;
        }

        var target = Entities.FirstOrDefault(e => e.Id == LockedEntityId);
        if (target == null)
        {
            MissileState = MissileLockState.None;
            LockedEntityId = -1;
            return;
        }

        cmd.Missiles--;
        MissileState = MissileLockState.None;
        LockedEntityId = -1;

        var m = CreateEntity(ShipType.Missile, new Vector3(0, -18f, 45f), isStation: false);
        m.IsMissile = true;
        m.TargetEntityId = target.Id;
        m.Speed = 540f;
        m.Nose = Vector3.Normalize(target.Position - m.Position);
        RebuildBasisFromNose(m);
        Entities.Add(m);

        SetMessage($"MISSILE FIRED AT {target.Blueprint.Name.ToUpperInvariant()}", 2.0f);
        _audio.PlayMissileLaunch();
    }

    public void ActivateEcm(CommanderState cmd)
    {
        if (IsDocked || !cmd.HasEcm)
        {
            if (!IsDocked && !cmd.HasEcm) SetMessage("NO E.C.M. FITTED", 1.5f);
            return;
        }
        EcmActive = true;
        EcmTimer = 1.6f;
        DrainPlayerEnergy(12f);
        _audio.PlayEcm();

        int destroyed = 0;
        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            if (Entities[i].IsMissile)
            {
                SpawnExplosion(Entities[i].Position, C64Palette.Cyan, 12);
                Entities.RemoveAt(i);
                destroyed++;
            }
        }
        SetMessage(destroyed > 0 ? "E.C.M. DESTROYED MISSILE!" : "E.C.M. ACTIVE", 2.0f);
    }

    public void ActivateEnergyBomb(CommanderState cmd)
    {
        if (IsDocked || !cmd.HasEnergyBomb) return;
        cmd.HasEnergyBomb = false;
        _audio.PlayExplosion();
        ShieldHitFlash = 0.45f;
        TriggerShake(0.35f, 8f);

        int kills = 0;
        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            var e = Entities[i];
            if (e.IsStation) continue;
            if (e.Position.Length() < 2600f)
            {
                DestroyEntity(e, i, cmd, awardCredit: true);
                kills++;
            }
        }
        SetMessage($"ENERGY BOMB DETONATED ({kills} DESTROYED)", 3.0f);
    }

    public void ToggleDockingComputer(CommanderState cmd)
    {
        if (IsDocked) return;
        if (!cmd.HasDockingComputer)
        {
            SetMessage("NO DOCKING COMPUTER FITTED", 2.0f);
            _audio.PlayAlert();
            return;
        }
        if (!InSafeZone)
        {
            SetMessage("FLY CLOSER TO STATION (SAFE ZONE)", 2.5f);
            _audio.PlayAlert();
            return;
        }
        DockingComputerActive = !DockingComputerActive;
        SetMessage(DockingComputerActive ? "DOCKING COMPUTER ENGAGED" : "MANUAL CONTROL", 2.0f);
    }

    public SimulationOutcome Update(
        float dt,
        CommanderState cmd,
        StarSystem currentSystem,
        GalaxyStepCallback onHyperspaceComplete,
        Action onDocked,
        Action onPlayerDied)
    {
        dt = Math.Clamp(dt, 0.001f, 0.05f);
        _frameTick++;
        _simTime += dt;

        if (_statusTimer > 0f)
        {
            _statusTimer -= dt;
            if (_statusTimer <= 0f) StatusMessage = "";
        }

        if (ScreenShakeTimer > 0f)
        {
            ScreenShakeTimer = MathF.Max(0f, ScreenShakeTimer - dt);
            if (ScreenShakeTimer <= 0f) ScreenShakeIntensity = 0f;
        }
        if (ArrivalFlashTimer > 0f) ArrivalFlashTimer = MathF.Max(0f, ArrivalFlashTimer - dt);
        if (ShieldHitFlash > 0f) ShieldHitFlash = MathF.Max(0f, ShieldHitFlash - dt);
        if (_lastAttackerTimer > 0f) _lastAttackerTimer = MathF.Max(0f, _lastAttackerTimer - dt);
        if (_attackWarningCooldown > 0f) _attackWarningCooldown = MathF.Max(0f, _attackWarningCooldown - dt);
        if (PlayerLaserFlash > 0f)
        {
            PlayerLaserFlash = MathF.Max(0f, PlayerLaserFlash - dt);
            if (PlayerLaserFlash <= 0f) PlayerLaserHitWorld = null;
        }
        if (PlayerLaserCooldown > 0f) PlayerLaserCooldown = MathF.Max(0f, PlayerLaserCooldown - dt);
        if (EcmTimer > 0f)
        {
            EcmTimer -= dt;
            if (EcmTimer <= 0f) EcmActive = false;
        }

        _audio.SetEngine(Speed / MaxPlayerSpeed, !IsDocked && HyperspaceTimer <= 0f);

        if (IsDocked)
        {
            _audio.SetMusic(MusicTrack.None);
            return SimulationOutcome.None;
        }

        if (HyperspaceTimer > 0f)
        {
            HyperspaceTimer -= dt;
            float progress = 1f - Math.Clamp(HyperspaceTimer / HyperspaceDuration, 0f, 1f);
            ScreenShakeTimer = 0.08f;
            ScreenShakeIntensity = 0.4f + progress * 1.1f;
            UpdateMisjumpTunnel(progress);
            if (HyperspaceTimer <= 0f)
            {
                ArrivalFlashTimer = 0.45f;
                TriggerShake(0.22f, 2.2f);
                _audio.PlayHyperspaceArrival();
                onHyperspaceComplete(HyperspaceTargetSystem, IsGalacticHyperspace);
                return SimulationOutcome.Hyperspaced;
            }
            return SimulationOutcome.None;
        }

        if (DockingSequenceTimer > 0f)
        {
            _audio.SetMusic(MusicTrack.BlueDanube);
            var dockSt = Entities.FirstOrDefault(e => e.Id == _dockingStationId) ?? Entities.FirstOrDefault(e => e.IsStation);
            if (dockSt != null)
            {
                Vector3 bayTarget = dockSt.Position;
                float dockSlotZ = GetStationSlotZ(dockSt);
                // Steer at the station centre only while it is well ahead (it becomes unstable as we close in)
                if (bayTarget.LengthSquared() > dockSlotZ * dockSlotZ * 0.36f)
                {
                    Vector3 dir = Vector3.Normalize(bayTarget);
                    float yawErr = MathF.Atan2(dir.X, dir.Z);
                    float pitchErr = MathF.Atan2(dir.Y, MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z));
                    float rollErr = ComputeStationRollError(dockSt);
                    Quaternion align = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rollErr * Math.Min(1f, dt * 6f))
                                     * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yawErr * Math.Min(1f, dt * 6f))
                                     * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitchErr * Math.Min(1f, dt * 6f));
                    ApplyWorldRotation(align);
                }
                RollRate = 0f;
                PitchRate = 0f;
                // Ease to a stop in the hangar at the inner end of the slot, never through the hull
                float localZ = Vector3.Dot(-dockSt.Position, dockSt.Nose);
                float remaining = localZ - dockSlotZ * HangarDepthFraction;
                Speed = remaining > 0f ? Math.Clamp(remaining * 1.5f, 6f, 135f) : 0f;
                ApplyPlayerMotion(dt);
            }
            DockingSequenceTimer -= dt;
            if (DockingSequenceTimer <= 0f)
            {
                Dock(cmd, currentSystem, onDocked);
                return SimulationOutcome.Docked;
            }
            return SimulationOutcome.None;
        }

        _audio.SetMusic(DockingComputerActive ? MusicTrack.BlueDanube : MusicTrack.None);
        Difficulty = cmd.Difficulty;
        _incomingDamageScale = (cmd.HasDerelictRelic ? 0.88f : 1f) * (cmd.HasShieldEnhancer ? ShieldEnhancerDamageScale : 1f)
            * DifficultyRules.IncomingDamage(cmd.Difficulty);

        // 3-2-1 hyperspace countdown (flight continues normally until it engages)
        if (UpdateHyperspaceCountdown(dt, cmd))
            return SimulationOutcome.None;

        // Energy & shield recharge (Naval Energy Unit > Standard Energy Unit > Base, +Romance Bond)
        _sinceLastHit += dt;
        bool rechargeLocked = IsDying || _sinceLastHit < DifficultyRules.RechargeDelay(cmd.Difficulty);
        float recharge = rechargeLocked ? 0f : (cmd.HasNavalEnergyUnit ? 22f : (cmd.HasEnergyUnit ? 14f : 8f)) * DifficultyRules.PlayerRecharge(cmd.Difficulty);
        for (int i = 0; i < 4; i++)
        {
            if (EnergyBanks[i] < 100f)
            {
                EnergyBanks[i] = MathF.Min(100f, EnergyBanks[i] + recharge * dt);
                break;
            }
        }
        float shieldRate = (cmd.HasNavalEnergyUnit ? 11f : 6f) * (cmd.HasRomancePerk ? 1.30f : 1.0f) * DifficultyRules.PlayerRecharge(cmd.Difficulty) * (rechargeLocked ? 0f : 1f);
        if (FrontShield < 100f && TotalEnergyFraction > 0.25f)
            FrontShield = MathF.Min(100f, FrontShield + shieldRate * dt);
        if (AftShield < 100f && TotalEnergyFraction > 0.25f)
            AftShield = MathF.Min(100f, AftShield + shieldRate * dt);

        LaserTemp = MathF.Max(0f, LaserTemp - 22f * dt);
        if (LaserOverheated && LaserTemp < 25f) LaserOverheated = false;

        foreach (var e in Entities) e.PrevPosition = e.Position;

        if (IsDying)
        {
            Speed *= MathF.Max(0f, 1f - dt * 1.4f);   // the wreck coasts to a stop
            RollRate = 0f;
            PitchRate = 0f;
        }
        else if (Raylib.IsWindowReady())
            HandleFlightInput(dt, cmd);

        ApplyPlayerMotion(dt);

        var station = Entities.FirstOrDefault(e => e.IsStation);
        float stationDist = station != null ? station.Position.Length() : 99999f;
        InSafeZone = stationDist < 4000f;
        if (!IsDying && UpdatePoiDocking(dt, cmd, currentSystem, onDocked))
            return SimulationOutcome.Docked;

        float planetSurfaceDist = MathF.Max(0f, PlanetPos.Length() - PlanetRadius);
        float atmoCeiling = Math.Clamp(PlanetRadius * 0.85f, 3200f, 7500f);
        AltitudeRatio = Math.Clamp(planetSurfaceDist / atmoCeiling, 0f, 1f);
        if (AltitudeRatio < 0.055f && AltitudeRatio > 0.001f && (PlanetPos.Z > 0f || AltitudeRatio < 0.03f) && _frameTick % 90 == 0)
        {
            SetMessage("LOW ALTITUDE WARNING!", 1.0f);
        }

        // Player <-> Planet collision
        float planetDist = PlanetPos.Length();
        if (planetDist <= PlanetRadius + PlayerRadius)
        {
            CollisionCount++;
            Vector3 pushDir = planetDist > 1f ? PlanetPos / planetDist : Vector3.UnitZ;
            PlanetPos = pushDir * (PlanetRadius + PlayerRadius + 80f);
            Speed = 40f;
            ApplyPlayerImpactDamage(hitFront: PlanetPos.Z >= 0f, 130f);
            TriggerShake(0.45f, 11f);
            _audio.PlayExplosion();
            SetMessage("PLANETARY SURFACE IMPACT!", 2.5f);
        }

        // Sun temperature, scooping & Player <-> Sun collision
        float sunDist = SunPos.Length();
        float coronaRange = IsSupernovaSystem
            ? Math.Clamp(SunRadius * 0.65f, 4500f, 9500f)
            : Math.Clamp(SunRadius * 0.42f, 3200f, 6800f);
        if (sunDist <= SunRadius + PlayerRadius)
        {
            CollisionCount++;
            Vector3 pushDir = sunDist > 1f ? SunPos / sunDist : Vector3.UnitZ;
            SunPos = pushDir * (SunRadius + PlayerRadius + 100f);
            CabinTemp = 100f;
            Speed = 50f;
            ApplyPlayerImpactDamage(hitFront: SunPos.Z >= 0f, 165f);
            TriggerShake(0.50f, 12f);
            _audio.PlayExplosion();
            SetMessage("SOLAR CORONA IMPACT!", 2.5f);
        }
        else if (sunDist < SunRadius + coronaRange)
        {
            float prox = 1f - Math.Clamp((sunDist - SunRadius) / coronaRange, 0f, 1f);
            float heatRate = (IsSupernovaSystem ? 44f : 28f) * (cmd.HasVoidHarmonyPerk ? 0.75f : 1.0f);
            CabinTemp = MathF.Min(100f, CabinTemp + prox * heatRate * dt);
            int scoopInterval = cmd.HasVoidHarmonyPerk ? 8 : 12;
            if (cmd.HasFuelScoops && prox > 0.25f && cmd.FuelTenths < cmd.MaxFuelTenths && _frameTick % scoopInterval == 0)
            {
                cmd.FuelTenths = Math.Min(cmd.MaxFuelTenths, cmd.FuelTenths + 1);
                SetMessage("FUEL SCOOPING...", 1.0f);
                _audio.PlayScoop();
            }
            if (CabinTemp >= 99f)
            {
                DrainPlayerEnergy(20f * dt);
                SetMessage("WARNING: CABIN OVERHEATING!", 1.0f);
            }
        }
        else if (IsSupernovaSystem)
        {
            CabinTemp = Math.Clamp(CabinTemp + 3.5f * dt, 15f, 65f);
        }
        else
        {
            CabinTemp = MathF.Max(15f, CabinTemp - 10f * dt);
        }

        // Docking computer autopilot
        if (DockingComputerActive && station != null)
        {
            if (StepDockingComputer(dt, station))
            {
                Dock(cmd, currentSystem, onDocked);
                return SimulationOutcome.Docked;
            }
        }

        // Player <-> Station docking slot vs solid hull collision
        if (station != null)
        {
            stationDist = station.Position.Length();
            float stationRadius = station.Blueprint.BoundingRadius;
            float slotZ = GetStationSlotZ(station);
            if (stationDist < stationRadius + PlayerRadius + 60f)
            {
                Vector3 localP = new(
                    Vector3.Dot(-station.Position, station.Side),
                    Vector3.Dot(-station.Position, station.Roof),
                    Vector3.Dot(-station.Position, station.Nose)
                );

                Vector3 dirToStation = stationDist > 1f ? station.Position / stationDist : Vector3.UnitZ;
                float rollDot = MathF.Abs(Vector3.Dot(Vector3.UnitY, station.Roof));
                bool rollOk = rollDot >= 0.55f || (MathF.Abs(localP.X) < 34f && MathF.Abs(localP.Y) < 28f);
                bool inDockingCorridor = localP.Z >= slotZ - 26f
                    && MathF.Abs(localP.X) < 48f
                    && MathF.Abs(localP.Y) < 40f
                    && Vector3.Dot(dirToStation, Vector3.UnitZ) > 0.58f;

                if (inDockingCorridor && localP.Z <= slotZ + 44f && rollOk && Speed <= 280f)
                {
                    StartDockingSequence(station);
                    return SimulationOutcome.None;
                }
                else if (inDockingCorridor && localP.Z > slotZ + 20f)
                {
                    // Gliding cleanly inside the recessed front approach corridor toward slotZ
                }
                else if (stationDist < stationRadius + PlayerRadius || (inDockingCorridor && localP.Z <= slotZ + 20f))
                {
                    CollisionCount++;
                    Vector3 pushOut = inDockingCorridor
                        ? -station.Nose
                        : (stationDist > 1f ? station.Position / stationDist : Vector3.UnitZ);
                    if (inDockingCorridor)
                    {
                        float neededPush = (slotZ + 50f) - localP.Z;
                        station.Position -= station.Nose * MathF.Max(12f, neededPush);
                    }
                    else
                    {
                        station.Position = pushOut * (stationRadius + PlayerRadius + 24f);
                    }
                    station.PrevPosition = station.Position;
                    Speed = 60f;
                    ApplyPlayerImpactDamage(hitFront: station.Position.Z >= 0f, 55f);
                    SpawnExplosion(pushOut * (PlayerRadius + 10f), C64Palette.Orange, 12);
                    TriggerShake(0.32f, 8f);
                    _audio.PlayShieldHit();
                    string failMsg = inDockingCorridor
                        ? (Speed > 280f ? "TOO FAST TO DOCK! SLOW BELOW 280" : "MATCH ROLL WITH DOCKING SLOT!")
                        : "STATION HULL IMPACT! ALIGN WITH DOCKING SLOT";
                    SetMessage(failMsg, 2.2f);
                }
            }
        }

        UpdateMissileLock();

        // Update entity AI, swept missiles, canisters, and player-ship / ship-ship collisions
        UpdateEntities(dt, cmd, currentSystem, station);
        ResolveRaidCasualties(cmd);

        // Update explosions, shockwaves & laser flashes
        for (int i = Explosions.Count - 1; i >= 0; i--)
        {
            var p = Explosions[i];
            p.Pos += p.Vel * dt;
            p.Life -= dt;
            if (p.Life <= 0f) Explosions.RemoveAt(i);
            else Explosions[i] = p;
        }
        for (int i = Shockwaves.Count - 1; i >= 0; i--)
        {
            var sw = Shockwaves[i];
            sw.Life -= dt;
            if (sw.Life <= 0f)
            {
                Shockwaves.RemoveAt(i);
            }
            else
            {
                float t = 1f - sw.Life / sw.MaxLife;
                sw.Radius = sw.MaxRadius * t;
                Shockwaves[i] = sw;
            }
        }
        UpdateMistClouds(dt);
        UpdateDamageSmoke(dt);
        for (int i = LaserFlashes.Count - 1; i >= 0; i--)
        {
            var lf = LaserFlashes[i];
            lf.Timer -= dt;
            if (lf.Timer <= 0f) LaserFlashes.RemoveAt(i);
            else LaserFlashes[i] = lf;
        }
        for (int i = ThrusterTrails.Count - 1; i >= 0; i--)
        {
            var tr = ThrusterTrails[i];
            tr.Life -= dt;
            if (tr.Life <= 0f) ThrusterTrails.RemoveAt(i);
            else ThrusterTrails[i] = tr;
        }

        // Dynamic encounter spawner outside safe zone
        if (!InSafeZone && !InWitchspace && Entities.Count < 8)
        {
            _spawnTimer -= dt;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = (25f + _rng.NextSingle() * 15f) * DifficultyRules.EncounterInterval(Difficulty);
                SpawnRandomEncounter(currentSystem, cmd);
            }
        }

        MissionEngine.OnSpaceUpdate(dt, cmd, this);
        UpdateHails(dt);
        UpdateScanAudio(dt);
        UpdateDistress(cmd);
        UpdateRace(dt);
        UpdateWitchspace(dt, cmd, currentSystem);
        UpdateInSystemJump(dt, cmd, currentSystem);

        if (IsDying)
        {
            DeathTimer += dt;
            if (DeathTimer < DeathSequenceSeconds) return SimulationOutcome.None;
            DeathTimer = -1f;
            onPlayerDied();
            return SimulationOutcome.Died;
        }

        if (TotalEnergyFraction <= 0.001f)
        {
            if (cmd.HasEscapePod)
            {
                cmd.HasEscapePod = false;
                cmd.LegalScore = 0;
                Array.Clear(cmd.CargoHold, 0, cmd.CargoHold.Length);
                Dock(cmd, currentSystem, onDocked);
                SetMessage("ESCAPE POD ACTIVATED - CLEAN SLATE AT STATION", 4.5f);
                return SimulationOutcome.Docked;
            }
            StartDeathSequence(cmd);
            return SimulationOutcome.None;
        }

        return SimulationOutcome.None;
    }

    private void ApplyPlayerImpactDamage(bool hitFront, float totalDamage)
    {
        if (IsDying) return;   // already destroyed
        totalDamage *= _incomingDamageScale;
        if (DebugInvulnerable) totalDamage = 0f;
        if (totalDamage > 0f) _sinceLastHit = 0f;
        ShieldHitFlash = MathF.Max(ShieldHitFlash, 0.35f);
        if (hitFront)
        {
            FrontShield -= totalDamage;
            if (FrontShield < 0f)
            {
                DrainPlayerEnergy(-FrontShield);
                FrontShield = 0f;
            }
        }
        else
        {
            AftShield -= totalDamage;
            if (AftShield < 0f)
            {
                DrainPlayerEnergy(-AftShield);
                AftShield = 0f;
            }
        }
    }

    private void HandleFlightInput(float dt, CommanderState cmd)
    {
        bool hailKeys = Hail != null;   // while a comms channel is open, 1-5 answer it instead of switching views
        if (!hailKeys && Raylib.IsKeyPressed(KeyboardKey.One)) { View = CockpitView.Front; _audio.PlayBeep(600f); }
        if (!hailKeys && Raylib.IsKeyPressed(KeyboardKey.Two)) { View = CockpitView.Rear; _audio.PlayBeep(540f); }
        if (!hailKeys && Raylib.IsKeyPressed(KeyboardKey.Three)) { View = CockpitView.Left; _audio.PlayBeep(500f); }
        if (!hailKeys && Raylib.IsKeyPressed(KeyboardKey.Four)) { View = CockpitView.Right; _audio.PlayBeep(500f); }
        if (!hailKeys && Raylib.IsKeyPressed(KeyboardKey.Five)) { View = CockpitView.ThirdPerson; _audio.PlayBeep(720f); SetMessage("3RD-PERSON CHASE CAMERA", 1.5f); }
        if (Raylib.IsKeyPressed(KeyboardKey.K)) ToggleThirdPerson();
        if (Raylib.IsKeyPressed(KeyboardKey.V))
        {
            ToggleMouseSteer();
        }

        Vector2 m = Raylib.GetMousePosition();
        bool cursorInViewport = LastViewport.Width > 0 && LastViewport.Height > 0 &&
            Raylib.CheckCollisionPointRec(m, LastViewport);

        if (cursorInViewport && Raylib.IsMouseButtonPressed(MouseButton.Right))
        {
            ToggleMouseSteer();
        }

        float rollCmd = 0f;
        float pitchCmd = 0f;

        if (Raylib.IsKeyDown(KeyboardKey.A) || Raylib.IsKeyDown(KeyboardKey.Left)) rollCmd += 1f;
        if (Raylib.IsKeyDown(KeyboardKey.D) || Raylib.IsKeyDown(KeyboardKey.Right)) rollCmd -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.W) || Raylib.IsKeyDown(KeyboardKey.Up)) pitchCmd -= 1f;
        if (Raylib.IsKeyDown(KeyboardKey.S) || Raylib.IsKeyDown(KeyboardKey.Down)) pitchCmd += 1f;

        if (MouseSteerEnabled && cursorInViewport)
        {
            float cx = LastViewport.X + LastViewport.Width * 0.5f;
            float cy = LastViewport.Y + LastViewport.Height * 0.5f;
            float halfW = MathF.Max(120f, LastViewport.Width * 0.34f);
            float halfH = MathF.Max(100f, LastViewport.Height * 0.36f);
            float nx = Math.Clamp((m.X - cx) / halfW, -1f, 1f);
            float ny = Math.Clamp((m.Y - cy) / halfH, -1f, 1f);

            const float dead = 0.10f;
            if (MathF.Abs(nx) > dead)
            {
                float s = (MathF.Abs(nx) - dead) / (1f - dead);
                rollCmd += MathF.Sign(nx) * (0.45f * s + 0.55f * s * s);
            }
            if (MathF.Abs(ny) > dead)
            {
                float s = (MathF.Abs(ny) - dead) / (1f - dead);
                pitchCmd -= MathF.Sign(ny) * (0.45f * s + 0.55f * s * s);
            }
        }

        if (Raylib.IsGamepadAvailable(0))
        {
            float gx = Raylib.GetGamepadAxisMovement(0, GamepadAxis.LeftX);
            float gy = Raylib.GetGamepadAxisMovement(0, GamepadAxis.LeftY);
            if (MathF.Abs(gx) > 0.15f) rollCmd -= gx;
            if (MathF.Abs(gy) > 0.15f) pitchCmd -= gy;
        }

        rollCmd = Math.Clamp(rollCmd, -1f, 1f);
        pitchCmd = Math.Clamp(pitchCmd, -1f, 1f);

        float targetRoll = rollCmd * 2.35f;
        float targetPitch = pitchCmd * 1.35f;
        RollRate += (targetRoll - RollRate) * Math.Min(1f, dt * 10f);
        PitchRate += (targetPitch - PitchRate) * Math.Min(1f, dt * 10f);

        if (Raylib.IsKeyDown(KeyboardKey.Space) || Raylib.IsKeyDown(KeyboardKey.Equal))
            Speed = MathF.Min(MaxPlayerSpeed, Speed + 220f * dt);
        if (Raylib.IsKeyDown(KeyboardKey.LeftShift) || Raylib.IsKeyDown(KeyboardKey.RightShift) || Raylib.IsKeyDown(KeyboardKey.Minus))
            Speed = MathF.Max(0f, Speed - 220f * dt);

        float wheel = Raylib.GetMouseWheelMove();
        if (MathF.Abs(wheel) > 0.01f)
            Speed = Math.Clamp(Speed + wheel * 40f, 0f, MaxPlayerSpeed);

        bool onTimeSkipBtn = _timeSkipButtonRect.Width > 0 && Raylib.CheckCollisionPointRec(m, _timeSkipButtonRect);
        if (Raylib.IsKeyPressed(KeyboardKey.Y) && CanTimeSkipToSun(cmd))
        {
            TryTimeSkipToSun(cmd);
        }

        bool firePressed = Raylib.IsKeyDown(KeyboardKey.LeftControl)
            || Raylib.IsKeyDown(KeyboardKey.RightControl)
            || Raylib.IsKeyDown(KeyboardKey.F)
            || (MouseSteerEnabled && cursorInViewport && !onTimeSkipBtn && Raylib.IsMouseButtonDown(MouseButton.Left))
            || (Raylib.IsGamepadAvailable(0) && Raylib.IsGamepadButtonDown(0, GamepadButton.RightFaceDown));

        if (firePressed)
            TryFirePlayerLaser(cmd);
    }

    public void ApplyWorldRotation(Quaternion qRot)
    {
        WorldToPlayerRotation = Quaternion.Normalize(qRot * WorldToPlayerRotation);
        for (int i = 0; i < _stars.Length; i++)
            _stars[i] = Vector3.Transform(_stars[i], qRot);

        PlanetPos = Vector3.Transform(PlanetPos, qRot);
        SunPos = Vector3.Transform(SunPos, qRot);
        _lastAttackerPos = Vector3.Transform(_lastAttackerPos, qRot);

        foreach (var e in Entities)
        {
            e.Position = Vector3.Transform(e.Position, qRot);
            e.PrevPosition = Vector3.Transform(e.PrevPosition, qRot);
            e.Side = Vector3.Transform(e.Side, qRot);
            e.Roof = Vector3.Transform(e.Roof, qRot);
            e.Nose = Vector3.Transform(e.Nose, qRot);
            e.AiManeuverDir = Vector3.Transform(e.AiManeuverDir, qRot);
        }

        for (int i = 0; i < Explosions.Count; i++)
        {
            var p = Explosions[i];
            p.Pos = Vector3.Transform(p.Pos, qRot);
            p.Vel = Vector3.Transform(p.Vel, qRot);
            Explosions[i] = p;
        }
        for (int i = 0; i < Shockwaves.Count; i++)
        {
            var sw = Shockwaves[i];
            sw.Pos = Vector3.Transform(sw.Pos, qRot);
            Shockwaves[i] = sw;
        }
        for (int i = 0; i < ThrusterTrails.Count; i++)
        {
            var tr = ThrusterTrails[i];
            tr.Pos = Vector3.Transform(tr.Pos, qRot);
            ThrusterTrails[i] = tr;
        }
        RotateMistClouds(qRot);
        RotateRaceRings(qRot);
        RotateLandingSite(qRot);
    }

    private void ApplyPlayerMotion(float dt)
    {
        float dRoll = RollRate * dt;
        float dPitch = PitchRate * dt;
        float dz = Speed * dt;

        Quaternion qRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, dRoll)
                        * Quaternion.CreateFromAxisAngle(Vector3.UnitX, dPitch);
        ApplyWorldRotation(qRot);

        float targetBankRoll = Math.Clamp(-RollRate * 0.14f, -0.34f, 0.34f);
        float targetBankPitch = Math.Clamp(PitchRate * 0.10f, -0.18f, 0.18f);
        float smooth = Math.Min(1f, dt * 7f);
        _chaseBankRoll += (targetBankRoll - _chaseBankRoll) * smooth;
        _chaseBankPitch += (targetBankPitch - _chaseBankPitch) * smooth;

        for (int i = 0; i < _stars.Length; i++)
        {
            Vector3 s = _stars[i];
            s.Z -= dz;
            if (s.Z < -2000f) s.Z += 4000f;
            if (s.Z > 2000f) s.Z -= 4000f;
            if (s.X < -2000f) s.X += 4000f;
            if (s.X > 2000f) s.X -= 4000f;
            if (s.Y < -2000f) s.Y += 4000f;
            if (s.Y > 2000f) s.Y -= 4000f;
            _stars[i] = s;
        }

        PlanetPos -= new Vector3(0, 0, dz);
        SunPos -= new Vector3(0, 0, dz);

        foreach (var e in Entities)
        {
            e.Position.Z -= dz;
            e.PrevPosition.Z -= dz;
        }

        for (int i = 0; i < Explosions.Count; i++)
        {
            var p = Explosions[i];
            p.Pos.Z -= dz;
            Explosions[i] = p;
        }
        for (int i = 0; i < Shockwaves.Count; i++)
        {
            var sw = Shockwaves[i];
            sw.Pos.Z -= dz;
            Shockwaves[i] = sw;
        }
        for (int i = 0; i < ThrusterTrails.Count; i++)
        {
            var tr = ThrusterTrails[i];
            tr.Pos.Z -= dz;
            ThrusterTrails[i] = tr;
        }
        ShiftMistClouds(dz);
        ShiftRaceRings(dz);
    }

    private static float GetStationSlotZ(SpaceEntity station)
    {
        if (station.Blueprint.FaceInsetQuads.Length > 0 && station.Blueprint.FaceInsetQuads[0].Length > 0)
        {
            float z = station.Blueprint.Vertices[station.Blueprint.FaceInsetQuads[0][0]].Position.Z;
            if (z > 10f) return z;
        }
        if (station.Blueprint.Faces.Length > 0 && station.Blueprint.Faces[0].Normal.Z > 10f)
            return station.Blueprint.Faces[0].Normal.Z;
        return station.Blueprint.BoundingRadius * 0.85f;
    }

    private static float ComputeStationRollError(SpaceEntity station)
    {
        Vector3 targetUp = Vector3.Dot(Vector3.UnitY, station.Roof) >= 0f ? station.Roof : -station.Roof;
        return MathF.Atan2(targetUp.X, targetUp.Y);
    }

    private void StartDockingSequence(SpaceEntity station)
    {
        if (IsHyperspaceCountingDown)
        {
            HyperspaceCountdown = 0f;
            _pendingHyperTarget = -1;
            _audio.StopHyperdriveSpoolUp();
        }
        DockingSequenceTimer = DockingSequenceDuration;
        DockingComputerActive = false;
        _dockingStationId = station.Id;
        RollRate = 0f;
        PitchRate = 0f;
        Speed = Math.Clamp(Speed, 75f, 145f);
        _audio.PlayBeep(840f);
        SetMessage("DOCKING BAY ENTRY - TRACTOR LOCKED", 2.0f);
    }

    private bool _dockingComputerRouting;

    private bool StepDockingComputer(float dt, SpaceEntity station)
    {
        float slotZ = GetStationSlotZ(station);
        float distToCenter = station.Position.Length();
        Vector3 approachPoint = station.Position + station.Nose * (slotZ + 440f);
        Vector3 slotMouth = station.Position + station.Nose * (slotZ + 12f);

        bool inFrontCone = Vector3.Dot(-station.Position, station.Nose) > 0.80f * distToCenter;
        Vector3 targetPoint;
        bool routing = false;
        // Only head for the slot once lined up on its axis; otherwise go to the approach point first
        Vector3 rel = -station.Position;
        float along = Vector3.Dot(rel, station.Nose);
        float lateral = (rel - station.Nose * along).Length();
        bool onAxis = along > slotZ + 20f && lateral < 40f + (along - slotZ) * 0.06f;
        if (onAxis)
        {
            targetPoint = slotMouth;
        }
        else
        {
            targetPoint = approachPoint;
            // Never fly through the station: if the straight line to the approach point crosses the safety sphere,
            // swing around it on an arc instead (aim a fixed angle further round, toward the slot side).
            float safeR = station.Blueprint.BoundingRadius + 170f;
            if (SegmentPointDistance(Vector3.Zero, approachPoint, station.Position) < safeR)
            {
                routing = true;
                Vector3 p = -station.Position;                       // player relative to the station centre
                Vector3 u = distToCenter > 1f ? p / distToCenter : -station.Nose;
                Vector3 toFront = station.Nose - u * Vector3.Dot(station.Nose, u);
                if (toFront.LengthSquared() < 1e-4f) toFront = station.Roof - u * Vector3.Dot(station.Roof, u);   // dead astern
                toFront = Vector3.Normalize(toFront);
                const float step = 0.87f;                            // ~50 degrees ahead on the arc
                Vector3 nextDir = u * MathF.Cos(step) + toFront * MathF.Sin(step);
                float r = MathF.Max(distToCenter, safeR * 1.15f);
                targetPoint = station.Position + nextDir * r;
            }
        }
        _dockingComputerRouting = routing;

        Vector3 dir = targetPoint.LengthSquared() > 1f ? Vector3.Normalize(targetPoint) : Vector3.UnitZ;
        float yawErr = MathF.Atan2(dir.X, dir.Z);
        float pitchErr = MathF.Atan2(dir.Y, MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z));
        float rollErr = (inFrontCone || distToCenter < slotZ + 560f) ? ComputeStationRollError(station) : 0f;

        Quaternion autoTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rollErr * Math.Min(1f, dt * 4.2f))
                            * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yawErr * Math.Min(1f, dt * 3.8f))
                            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitchErr * Math.Min(1f, dt * 3.8f));
        ApplyWorldRotation(autoTurn);

        Speed = _dockingComputerRouting ? 210f : distToCenter > 650f ? 300f : (distToCenter > slotZ + 180f ? 195f : 145f);
        return distToCenter < slotZ * 0.72f;
    }

    private void Dock(CommanderState cmd, StarSystem sys, Action onDocked)
    {
        IsDocked = true;
        DockingComputerActive = false;
        DockingSequenceTimer = 0f;
        _dockingStationId = -1;
        Speed = 0f;
        Entities.Clear();
        MissionSites.Clear();
        Hail = null;
        CancelInSystemJump(silent: true);
        TowSpeedCap = 0f;
        Explosions.Clear();
        Shockwaves.Clear();
        MistClouds.Clear();
        ResetDistress();
        ClearRace();
        ClearLandingSite();
        ResetWitchspaceState();
        DeathTimer = -1f;
        LaserFlashes.Clear();
        ThrusterTrails.Clear();
        _lastAttackerTimer = 0f;
        if (cmd.LegalScore > 0 && sys.Government >= 2)
            cmd.LegalScore = Math.Max(0, cmd.LegalScore - 10);
        cmd.MarketFluctuation = (byte)((cmd.MarketFluctuation + _rng.Next(1, 31)) & 0xFF);
        SetMessage($"DOCKED AT {sys.Name}", 3.5f);
        _audio.PlayDockChime();
        onDocked();
    }

    private void TryFirePlayerLaser(CommanderState cmd)
    {
        if (LaserOverheated || PlayerLaserCooldown > 0f) return;
        byte power = cmd.Lasers[ActiveLaserMountIndex];
        if (power == 0)
        {
            string mountLabel = View == CockpitView.ThirdPerson ? "FRONT" : View.ToString().ToUpperInvariant();
            SetMessage($"NO {mountLabel} LASER FITTED", 1.5f);
            PlayerLaserCooldown = 0.35f;
            return;
        }

        bool isBeam = power >= 25;
        PlayerLaserCooldown = isBeam ? 0.09f : 0.17f;
        PlayerLaserFlash = 0.08f;
        PlayerLaserHitWorld = null;
        LaserTemp = MathF.Min(100f, LaserTemp + (power >= 40 ? 9f : 7f));
        if (LaserTemp >= 98f)
        {
            LaserOverheated = true;
            SetMessage("LASER OVERHEATED!", 1.5f);
            _audio.PlayAlert();
        }

        PlayerLaserColor = power switch
        {
            >= 40 => C64Palette.LightRed,
            >= 25 => C64Palette.Cyan,
            >= 20 => C64Palette.LightGreen,
            _ => C64Palette.Yellow
        };

        _audio.PlayLaser(power);

        Vector3 viewDir = GetViewForward();
        SpaceEntity? hitEntity = null;
        int hitIdx = -1;
        float bestDist = 3400f;
        Vector3 bestImpact = Vector3.Zero;

        for (int i = 0; i < Entities.Count; i++)
        {
            var e = Entities[i];
            float along = Vector3.Dot(e.Position, viewDir);
            if (along <= 0f || along > bestDist) continue;

            Vector3 perp = e.Position - viewDir * along;
            float hitRadius = MathF.Max(e.Blueprint.BoundingRadius * 0.85f, 26f);

            if (perp.Length() <= hitRadius)
            {
                float offsetBack = MathF.Sqrt(MathF.Max(0f, hitRadius * hitRadius - perp.LengthSquared()));
                float impactDist = MathF.Max(15f, along - offsetBack);
                if (impactDist < bestDist)
                {
                    bestDist = impactDist;
                    bestImpact = viewDir * impactDist;
                    hitEntity = e;
                    hitIdx = i;
                }
            }
        }

        if (hitEntity != null && hitIdx >= 0)
        {
            PlayerLaserHitWorld = bestImpact;
            SpawnExplosion(bestImpact, PlayerLaserColor, 6, speedScale: 0.65f);

            hitEntity.Energy -= power * (isBeam ? 0.75f : 1.0f);
            hitEntity.HitFlashTimer = 0.12f;
            _audio.PlayHit();

            if (!hitEntity.Hostile && !hitEntity.IsDerelictStation)
            {
                hitEntity.Hostile = true;
                if (hitEntity.IsStation)
                {
                    cmd.LegalScore += 30;
                    SetMessage("STATION UNDER ATTACK - POLICE DISPATCHED!", 2.5f);
                    for (int c = 0; c < 2; c++)
                    {
                        Vector3 launchPos = hitEntity.Position
                            + hitEntity.Nose * (hitEntity.Blueprint.BoundingRadius + 55f)
                            + hitEntity.Side * ((c == 0 ? -1 : 1) * 28f);
                        var cop = SpawnShip(ShipType.Viper, launchPos, hostile: true, "STATION DEFENSE");
                        cop.Nose = hitEntity.Nose;
                        RebuildBasisFromNose(cop);
                    }
                }
                else if (hitEntity.IsCop || hitEntity.IsTrader)
                {
                    cmd.LegalScore += 15;
                    hitEntity.AttackReason = "PROVOKED FIRE";
                    SetMessage($"CRIME: FIRED ON {hitEntity.Blueprint.Name.ToUpperInvariant()} ({cmd.LegalStatusText.ToUpperInvariant()})", 3.0f);
                }
            }

            if (hitEntity.Energy <= 0f && !hitEntity.IsStation && !hitEntity.IsDerelictStation
                && !MissionEngine.TrySpareCaptureTarget(cmd, hitEntity, this))
            {
                DestroyEntity(hitEntity, hitIdx, cmd, awardCredit: true);
            }
        }
    }

    private void UpdateMissileLock()
    {
        if (MissileState == MissileLockState.None) return;

        if (MissileState == MissileLockState.Locked)
        {
            if (!Entities.Any(e => e.Id == LockedEntityId))
            {
                MissileState = MissileLockState.None;
                LockedEntityId = -1;
            }
            return;
        }

        Vector3 fwd = GetViewForward();
        float bestAngle = 0.94f;
        SpaceEntity? candidate = null;

        foreach (var e in Entities)
        {
            if (e.IsStation || e.IsDerelictStation || e.IsCanister || e.IsMissile) continue;
            float len = e.Position.Length();
            if (len < 30f || len > 4200f) continue;
            float dot = Vector3.Dot(e.Position / len, fwd);
            if (dot > bestAngle)
            {
                bestAngle = dot;
                candidate = e;
            }
        }

        if (candidate != null)
        {
            MissileState = MissileLockState.Locked;
            LockedEntityId = candidate.Id;
            SetMessage($"TARGET LOCKED: {candidate.Blueprint.Name.ToUpperInvariant()}", 2.0f);
            _audio.PlayBeep(980f);
        }
    }

    private void UpdateEntities(float dt, CommanderState cmd, StarSystem sys, SpaceEntity? station)
    {
        _tidyCounter++;
        bool doTidy = (_tidyCounter % 16) == 0;

        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            var e = Entities[i];
            e.LifeTime += dt;
            if (e.HitFlashTimer > 0f) e.HitFlashTimer -= dt;
            if (e.FireCooldown > 0f) e.FireCooldown -= dt;
            if (e.MissileCooldown > 0f) e.MissileCooldown -= dt;

            float dist = e.Position.Length();
            // Mission ships stay in play over a much longer leash (convoys, runners, sites the player flew away from)
            if (!e.IsStation && !e.IsDerelictStation && dist > (string.IsNullOrEmpty(e.MissionId) && e.PoiKind == PoiKind.None ? 11500f : 90000f))
            {
                Entities.RemoveAt(i);
                continue;
            }

            // Missile homing & swept continuous hit detection
            if (e.IsMissile)
            {
                if (e.LifeTime > 18f)
                {
                    SpawnExplosion(e.Position, C64Palette.Yellow, 8);
                    Entities.RemoveAt(i);
                    continue;
                }

                Vector3 targetPos = Vector3.Zero;
                float hitRadius = PlayerRadius + 24f;
                int targetIdx = -1;

                if (e.TargetEntityId >= 0)
                {
                    targetIdx = Entities.FindIndex(x => x.Id == e.TargetEntityId);
                    if (targetIdx < 0)
                    {
                        SpawnExplosion(e.Position, C64Palette.Yellow, 8);
                        Entities.RemoveAt(i);
                        continue;
                    }
                    targetPos = Entities[targetIdx].Position;
                    hitRadius = Entities[targetIdx].Blueprint.BoundingRadius + 24f;
                }

                Vector3 desired = Vector3.Normalize(targetPos - e.Position);
                e.Nose = Vector3.Normalize(Vector3.Lerp(e.Nose, desired, Math.Min(1f, dt * 5.0f)));
                RebuildBasisFromNose(e);
                Vector3 prevPos = e.Position;
                e.Position += e.Nose * e.Speed * dt;

                // Subtle missile exhaust particles
                if (_frameTick % 2 == 0)
                {
                    Explosions.Add(new ExplosionParticle
                    {
                        Pos = e.Position - e.Nose * 20f,
                        Vel = -e.Nose * 40f,
                        Life = 0.25f,
                        MaxLife = 0.25f,
                        Color = C64Palette.Orange,
                        Size = 3f
                    });
                }

                float sweptDist = SegmentPointDistance(prevPos, e.Position, targetPos);
                if (sweptDist <= hitRadius)
                {
                    CollisionCount++;
                    if (e.TargetEntityId < 0)
                    {
                        ApplyPlayerImpactDamage(hitFront: e.Position.Z >= 0f, 52f);
                        TriggerShake(0.35f, 9f);
                        _audio.PlayExplosion();
                        SetMessage("MISSILE IMPACT!", 2.0f);
                        Entities.RemoveAt(i);
                    }
                    else if (targetIdx >= 0)
                    {
                        var victim = Entities[targetIdx];
                        Entities.RemoveAt(i);
                        if (victim.Type == ShipType.Constrictor)
                        {
                            SpawnExplosion(targetPos, C64Palette.Cyan, 10, speedScale: 0.6f);
                            _audio.PlayShieldHit();
                            SetMessage("GARROTTE HARDENED SHIELDS DEFLECTED MISSILE!", 2.6f);
                        }
                        else if (!victim.IsStation && !victim.IsDerelictStation)
                        {
                            int newTargetIdx = Entities.IndexOf(victim);
                            if (newTargetIdx >= 0)
                                DestroyEntity(victim, newTargetIdx, cmd, awardCredit: true);
                        }
                        else
                        {
                            SpawnExplosion(targetPos, C64Palette.Yellow, 14);
                        }
                        i = Math.Min(i, Entities.Count);
                    }
                }
                continue;
            }

            if (e.IsStation)
            {
                Quaternion q = Quaternion.CreateFromAxisAngle(e.Nose, e.RollRate * dt);
                e.Side = Vector3.Transform(e.Side, q);
                e.Roof = Vector3.Transform(e.Roof, q);
                if (doTidy) TidyBasis(e);
                continue;
            }

            // Ship AI & movement
            if (e.Hostile && !e.IsCanister && !e.IsRock)
            {
                if (!TryRaidPrey(e, dt))
                {
                    Vector3 toPlayer = -e.Position;
                    float d = MathF.Max(1f, toPlayer.Length());
                    Vector3 dirToPlayer = toPlayer / d;

                    UpdateDogfightAi(e, dt, station);
                    toPlayer = -e.Position;
                    d = MathF.Max(1f, toPlayer.Length());
                    dirToPlayer = toPlayer / d;
                    float aimDot = Vector3.Dot(e.Nose, dirToPlayer);
                    if (!e.HoldFire && !IsDying && aimDot > 0.93f && d < 1800f && e.Ai != AiState.Flee && e.FireCooldown <= 0f && e.Blueprint.LaserPower > 0)
                    {
                        e.FireCooldown = (1.1f + _rng.NextSingle() * 1.1f) * DifficultyRules.EnemyFireInterval(Difficulty);
                        _audio.PlayEnemyLaser(PanFor(e.Position), Math.Clamp(d / 1800f, 0f, 1f));
                        LaserFlashes.Add(new LaserFlash
                        {
                            Start = e.Position + e.Nose * (e.Blueprint.BoundingRadius * 0.6f),
                            End = new Vector3((_rng.NextSingle() - 0.5f) * 20f, -15f, 10f),
                            Color = C64Palette.LightRed,
                            Timer = 0.14f
                        });

                        // Accuracy falls off with range: ~70% point-blank, ~25% at the edge of gun range
                        float hitChance = 0.70f - 0.45f * Math.Clamp((d - 400f) / 1400f, 0f, 1f) + DifficultyRules.EnemyAccuracyBonus(Difficulty);
                        if (_rng.NextSingle() < hitChance)
                        {
                            float dmg = 6f + e.Blueprint.LaserPower * 0.45f + DifficultyRules.EnemyLaserBonus(Difficulty);
                            ApplyPlayerImpactDamage(hitFront: e.Position.Z >= 0f, dmg);
                            TriggerShake(0.16f, 4f);
                            _audio.PlayShieldHit();
                            _lastAttackerPos = e.Position;
                            _lastAttackerTimer = 2.2f;
                            string reason = !string.IsNullOrEmpty(e.AttackReason)
                                ? e.AttackReason
                                : (e.IsCop ? $"GALCOP [{cmd.LegalStatusText.ToUpperInvariant()}]" : "PIRATE RAID");
                            _lastAttackerLabel = $"{e.Blueprint.Name.ToUpperInvariant()} ({reason})";
                            if (_attackWarningCooldown <= 0f)
                            {
                                _attackWarningCooldown = 2.4f;
                                string dirTxt = e.Position.Z < -10f ? "BEHIND"
                                    : MathF.Abs(e.Position.X) > e.Position.Z * 0.55f ? (e.Position.X < 0f ? "PORT" : "STBD")
                                    : "AHEAD";
                                SetMessage($"UNDER FIRE: {_lastAttackerLabel} - {dirTxt}", 2.2f);
                            }
                        }
                    }

                    if (!e.HoldFire && e.MissilesLeft > 0 && e.MissileCooldown <= 0f && d < 2200f && d > 500f && _rng.NextSingle() < 0.12f * DifficultyRules.EnemyMissileChance(Difficulty))
                    {
                        e.MissilesLeft--;
                        e.MissileCooldown = 12f;
                        var em = CreateEntity(ShipType.Missile, e.Position + e.Nose * (e.Blueprint.BoundingRadius + 12f), isStation: false);
                        em.IsMissile = true;
                        em.Hostile = true;
                        em.TargetEntityId = -1;
                        em.Speed = 430f;
                        em.Nose = dirToPlayer;
                        RebuildBasisFromNose(em);
                        Entities.Add(em);
                        SetMessage("INCOMING MISSILE! PRESS [E] FOR E.C.M.", 3.0f);
                        _audio.PlayAlert();
                    }
            
                }
            }
            else if (e.IsDerelictStation)
            {
                Quaternion q = Quaternion.CreateFromAxisAngle(e.Nose, e.RollRate * dt);
                e.Side = Vector3.Transform(e.Side, q);
                e.Roof = Vector3.Transform(e.Roof, q);
            }
            else
            {
                e.Position += e.Nose * e.Speed * dt;
                if (e.IsCanister || e.IsRock)
                {
                    Quaternion spin = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f * dt);
                    e.Nose = Vector3.Transform(e.Nose, spin);
                    e.Side = Vector3.Transform(e.Side, spin);
                    e.Roof = Vector3.Transform(e.Roof, spin);
                }
            }

            // Keep ships outside Planet surface
            float ePlanetDist = Vector3.Distance(e.Position, PlanetPos);
            float minPlanetDist = PlanetRadius + e.Blueprint.BoundingRadius;
            if (ePlanetDist < minPlanetDist)
            {
                Vector3 outDir = ePlanetDist > 1f ? (e.Position - PlanetPos) / ePlanetDist : Vector3.UnitZ;
                e.Position = PlanetPos + outDir * (minPlanetDist + 15f);
                e.Nose = Vector3.Normalize(outDir);
                RebuildBasisFromNose(e);
            }

            if (doTidy) TidyBasis(e);

            // Emit persistent ion contrails behind moving spacecraft
            if ((_frameTick & 1) == 0 && !e.IsStation && !e.IsRock && !e.IsCanister && e.Speed > 25f && e.Blueprint.EngineMounts.Length > 0 && ThrusterTrails.Count < 320)
            {
                Color trCol = GetExhaustColor(e.Type, e.Hostile && !e.IsCop);
                float trailShift = ShadedGraphics ? HullRemaster.Get(e.Type)?.EngineZShift ?? 0f : 0f;
                foreach (var mount in e.Blueprint.EngineMounts)
                {
                    Vector3 wp = e.Position + e.Side * mount.X + e.Roof * mount.Y + e.Nose * (mount.Z - 4f + trailShift);
                    ThrusterTrails.Add(new ExhaustTrailParticle
                    {
                        Pos = wp,
                        Life = 0.85f,
                        MaxLife = 0.85f,
                        Size = e.IsMissile ? 2.5f : 4.2f,
                        Color = trCol
                    });
                }
            }

            // Player <-> Entity Canister Scoop or Solid Collision
            float curDist = e.Position.Length();
            float sweptPlayerDist = SegmentPointDistance(e.PrevPosition, e.Position, Vector3.Zero);
            float minDist = MathF.Min(curDist, sweptPlayerDist);
            float combinedRadius = e.Blueprint.BoundingRadius + PlayerRadius;

            // Mining contracts: ore fragments are pulled into the ore hopper (no fuel scoops or hold space needed)
            if (!IsDying && e.Type == ShipType.Splinter && minDist < combinedRadius + 95f && MissionEngine.WantsMissionOre(cmd))
            {
                MissionEngine.OnOreScooped(cmd, this);
                _audio.PlayScoop();
                Entities.RemoveAt(i);
                continue;
            }

            bool questPodMagnet = !IsDying && e.IsCanister && e.IsMissionTarget && minDist < combinedRadius + 95f;
            bool standardScoop = !IsDying && e.IsCanister && cmd.HasFuelScoops && e.Position.Y < 55f && cmd.FreeCargoTonnes > 0 && minDist < combinedRadius + 30f;
            if (questPodMagnet || standardScoop)
            {
                if (e.IsMissionTarget)
                {
                    MissionEngine.OnCanisterScooped(cmd, e, this);
                }
                else
                {
                    cmd.CargoHold[e.CommodityIndex]++;
                    var itemName = MarketDatabase.Commodities[e.CommodityIndex].Name.ToUpperInvariant();
                    SetMessage($"SCOOPED 1T {itemName}", 2.5f);
                }
                _audio.PlayScoop();
                Entities.RemoveAt(i);
                continue;
            }

            if (!IsDying && minDist < combinedRadius)
            {
                CollisionCount++;
                if (!e.IsCanister && !e.IsRock && !e.IsDerelictStation) PlayerShipCollisionCount++;
                Vector3 normal = curDist > 0.01f ? e.Position / curDist : Vector3.UnitZ;
                float impactDmg = Math.Clamp(14f + e.Blueprint.BoundingRadius * 0.25f + Speed * 0.04f, 14f, 45f);
                ApplyPlayerImpactDamage(hitFront: e.Position.Z >= 0f, impactDmg);
                SpawnExplosion(normal * PlayerRadius, C64Palette.Orange, 10);
                TriggerShake(0.28f, 7f);
                _audio.PlayShieldHit();

                e.Energy -= 35f + Speed * 0.12f;
                e.HitFlashTimer = 0.15f;
                Speed = MathF.Max(40f, Speed * 0.55f);

                if (e.IsCanister || e.Energy <= 0f)
                {
                    SetMessage($"{e.Blueprint.Name.ToUpperInvariant()} COLLISION!", 2.0f);
                    DestroyEntity(e, i, cmd, awardCredit: !e.IsCanister);
                    continue;
                }
                else
                {
                    e.Position = normal * (combinedRadius + 22f);
                    e.PrevPosition = e.Position;
                    if (!e.IsRock) e.Hostile = true;
                    SetMessage($"COLLISION WITH {e.Blueprint.Name.ToUpperInvariant()}!", 2.0f);
                }
            }
        }

        // Entity <-> Entity (and Entity <-> Station) pairwise solid collisions
        for (int a = 0; a < Entities.Count; a++)
        {
            var ea = Entities[a];
            if (ea.IsMissile) continue;

            for (int b = a + 1; b < Entities.Count; b++)
            {
                var eb = Entities[b];
                if (eb.IsMissile || (ea.IsStation && eb.IsStation)) continue;

                Vector3 delta = eb.Position - ea.Position;
                float d = delta.Length();
                float minSep = ea.Blueprint.BoundingRadius + eb.Blueprint.BoundingRadius;
                if (d >= minSep) continue;

                CollisionCount++;
                Vector3 sepDir = d > 0.01f ? delta / d : Vector3.UnitX;
                float overlap = minSep - d + 10f;

                if (ea.IsStation || ea.IsDerelictStation)
                {
                    eb.Position += sepDir * overlap;
                    eb.Nose = Vector3.Normalize(sepDir);
                    RebuildBasisFromNose(eb);
                    eb.Energy -= 25f;
                }
                else if (eb.IsStation || eb.IsDerelictStation)
                {
                    ea.Position -= sepDir * overlap;
                    ea.Nose = Vector3.Normalize(-sepDir);
                    RebuildBasisFromNose(ea);
                    ea.Energy -= 25f;
                }
                else
                {
                    ea.Position -= sepDir * (overlap * 0.5f);
                    eb.Position += sepDir * (overlap * 0.5f);
                    ea.Energy -= 18f;
                    eb.Energy -= 18f;
                }

                SpawnExplosion((ea.Position + eb.Position) * 0.5f, C64Palette.Yellow, 6, speedScale: 0.5f);
            }
        }

        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            if (!Entities[i].IsStation && !Entities[i].IsDerelictStation && !Entities[i].IsMissile && Entities[i].Energy <= 0f)
            {
                DestroyEntity(Entities[i], i, cmd, awardCredit: false);
            }
        }
    }

    private static float SegmentPointDistance(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f) return Vector3.Distance(a, p);
        float t = Math.Clamp(Vector3.Dot(p - a, ab) / lenSq, 0f, 1f);
        Vector3 closest = a + ab * t;
        return Vector3.Distance(closest, p);
    }

    /// <summary>Destroy an entity on behalf of mission logic (no bounty awarded); fires OnShipDestroyed as usual.</summary>
    public void DestroyMissionEntity(SpaceEntity victim, CommanderState cmd)
    {
        int idx = Entities.IndexOf(victim);
        if (idx >= 0) DestroyEntity(victim, idx, cmd, awardCredit: false);
    }

    private void DestroyEntity(SpaceEntity victim, int index, CommanderState cmd, bool awardCredit)
    {
        Vector3 pos = victim.Position;
        Entities.RemoveAt(index);

        SpawnShipExplosion(victim);
        _audio.PlayExplosion(PanFor(victim.Position), Math.Clamp(victim.Blueprint.BoundingRadius / 110f, 0.5f, 1.5f));
        SpawnDeathMist(victim);
        MissionEngine.OnShipDestroyed(cmd, victim, this);

        // Asteroid mining split
        if (victim.Type == ShipType.Asteroid || victim.Type == ShipType.RockHermit)
        {
            for (int b = 0; b < 2; b++)
                SpawnShip(ShipType.Boulder, pos + new Vector3((b == 0 ? -1 : 1) * 35f, (_rng.NextSingle() - 0.5f) * 20f, 0f), hostile: false);
        }
        else if (victim.Type == ShipType.Boulder)
        {
            for (int s = 0; s < 2; s++)
            {
                var spl = CreateEntity(ShipType.Splinter, pos + new Vector3((s == 0 ? -1 : 1) * 24f, 0f, 0f), isStation: false);
                spl.IsCanister = true;
                spl.Speed = 28f;
                spl.Nose = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f));
                RebuildBasisFromNose(spl);
                Entities.Add(spl);
            }
        }

        if (!awardCredit) return;

        cmd.KillPoints += victim.Blueprint.KillPoints;
        if (victim.Blueprint.BountyTenths > 0)
        {
            long bounty = DifficultyRules.ScaleReward(victim.Blueprint.BountyTenths, cmd.Difficulty);
            cmd.CashTenths += bounty;
            SetMessage($"{victim.Blueprint.Name.ToUpperInvariant()} DESTROYED! BOUNTY {MarketDatabase.FormatCredits(bounty)}", 2.8f);
        }
        else
        {
            SetMessage($"{victim.Blueprint.Name.ToUpperInvariant()} DESTROYED!", 2.2f);
        }

        int canisters = Math.Min((int)victim.Blueprint.MaxCanisters, _rng.Next(0, 3));
        for (int c = 0; c < canisters; c++)
        {
            var can = CreateEntity(ShipType.CargoCanister, pos + new Vector3((c - 0.5f) * 35f, (_rng.NextSingle() - 0.5f) * 20f, 0f), isStation: false);
            can.IsCanister = true;
            can.Speed = 24f;
            can.Nose = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f));
            RebuildBasisFromNose(can);
            Entities.Add(can);
        }
        DropAlienItems(victim);
    }

    private Vector3 EnsureClearOfCelestials(Vector3 pos)
    {
        Vector3 pDelta = pos - PlanetPos;
        float pDist = pDelta.Length();
        if (pDist < PlanetRadius + 400f)
        {
            Vector3 pDir = pDist > 1f ? pDelta / pDist : Vector3.UnitZ;
            pos = PlanetPos + pDir * (PlanetRadius + 450f);
        }

        Vector3 sDelta = pos - SunPos;
        float sDist = sDelta.Length();
        if (sDist < SunRadius + 600f)
        {
            Vector3 sDir = sDist > 1f ? sDelta / sDist : Vector3.UnitX;
            pos = SunPos + sDir * (SunRadius + 650f);
        }

        return pos;
    }

    private Vector3 PickFarApproachPosition(float minDist, float maxDist, bool preferFlank)
    {
        float minRad = preferFlank ? 0.44f : 0.30f; // avoid dead-center windshield pop-in
        float maxRad = preferFlank ? 2.45f : 1.32f;
        float theta = minRad + _rng.NextSingle() * (maxRad - minRad);
        float phi = _rng.NextSingle() * MathF.Tau;

        float sinT = MathF.Sin(theta);
        Vector3 dir = new(
            sinT * MathF.Cos(phi),
            sinT * MathF.Sin(phi),
            MathF.Cos(theta)
        );
        float dist = minDist + _rng.NextSingle() * (maxDist - minDist);
        return EnsureClearOfCelestials(dir * dist);
    }

    private void SpawnHyperspaceFlash(Vector3 pos, bool isCop)
    {
        Color ringCol = isCop ? C64Palette.Cyan : C64Palette.LightBlue;
        Shockwaves.Add(new ShockwaveRing
        {
            Pos = pos,
            Radius = 14f,
            MaxRadius = 190f,
            Life = 0.65f,
            MaxLife = 0.65f,
            Color = ringCol
        });
        SpawnExplosion(pos, ringCol, 8, speedScale: 0.35f);
    }

    private void SpawnRandomEncounter(StarSystem sys, CommanderState cmd)
    {
        bool spawnCop = cmd.Status != LegalStatus.Clean && sys.Government >= 2 && _rng.NextSingle() < 0.5f;
        if (spawnCop)
        {
            Vector3 pos = PickFarApproachPosition(4500f, 5800f, preferFlank: false);
            bool heavyCorvette = cmd.Status == LegalStatus.Fugitive && sys.Government >= 5 && _rng.NextSingle() < 0.35f;
            ShipType copType = heavyCorvette ? ShipType.FederalCorvette : ShipType.Viper;
            string copReason = $"GALCOP [{cmd.LegalStatusText.ToUpperInvariant()}]";
            var cop = SpawnShip(copType, pos, hostile: true, copReason);
            SpawnHyperspaceFlash(pos, isCop: true);
            if (OpenHail(HailKind.Police, cop, cmd, sys) != null) return;
            SetMessage(heavyCorvette
                ? $"UNION CORVETTE PURSUIT ({cmd.LegalStatusText.ToUpperInvariant()})!"
                : $"GALCOP MARSHAL INTERCEPT ({cmd.LegalStatusText.ToUpperInvariant()})!", 2.8f);
            return;
        }

        if (!DistressActive && _rng.NextSingle() < DistressChance && SpawnDistressCall(sys, cmd) != null) return;

        float roll = _rng.NextSingle();
        if (roll < 0.18f)
        {
            Vector3 pos = PickFarApproachPosition(4800f, 6600f, preferFlank: false);
            SpawnShip(ShipType.Asteroid, pos, hostile: false);
            return;
        }

        float pirateChance = Math.Clamp((6 - sys.Government) / 10f, 0.08f, 0.65f);
        if (_rng.NextSingle() < pirateChance)
        {
            ShipType[] pirates =
            [
                ShipType.Sidewinder, ShipType.Mamba, ShipType.Krait, ShipType.Adder,
                ShipType.Gecko, ShipType.CobraMk1, ShipType.AspMk2, ShipType.FerDeLance,
                ShipType.EagleMk2, ShipType.Vulture, ShipType.KraitMk2,
                ShipType.WaspInterceptor, ShipType.CorsairGunship, ShipType.Lancer
            ];
            var pt = pirates[_rng.Next(pirates.Length)];
            Vector3 pos = PickFarApproachPosition(4600f, 6200f, preferFlank: false);
            var raider = SpawnShip(pt, pos, hostile: true, "PIRATE RAID");
            SpawnHyperspaceFlash(pos, isCop: false);
            bool hailed = _rng.NextSingle() < HailPirateChance && OpenHail(HailKind.Pirate, raider, cmd, sys) != null;
            if (!hailed && string.IsNullOrEmpty(StatusMessage))
                SetMessage($"SENSOR CONTACT: PIRATE {raider.Blueprint.Name.ToUpperInvariant()}", 2.0f);
        }
        else
        {
            ShipType[] traders =
            [
                ShipType.CobraMk3, ShipType.Python, ShipType.Boa, ShipType.Anaconda,
                ShipType.Transporter, ShipType.ImperialCourier, ShipType.ImperialClipper,
                ShipType.MuleFreighter, ShipType.MuleFreighter, ShipType.MantaLiner
            ];
            var tt = traders[_rng.Next(traders.Length)];
            Vector3 pos = PickFarApproachPosition(5000f, 6600f, preferFlank: true);
            var trader = SpawnShip(tt, pos, hostile: false);

            var station = Entities.FirstOrDefault(e => e.IsStation);
            Vector3 laneTarget = station != null ? station.Position : PlanetPos;
            Vector3 lateralCross = Vector3.Cross(pos.LengthSquared() > 1f ? Vector3.Normalize(pos) : Vector3.UnitZ, Vector3.UnitY);
            if (lateralCross.LengthSquared() < 0.01f) lateralCross = Vector3.UnitX;
            Vector3 laneDir = Vector3.Normalize(laneTarget - pos + Vector3.Normalize(lateralCross) * ((_rng.NextSingle() - 0.5f) * 2800f));
            trader.Nose = laneDir;
            RebuildBasisFromNose(trader);
            if (_rng.NextSingle() < HailTraderChance) OpenHail(HailKind.Trader, trader, cmd, sys);
        }
    }

    private void SpawnExplosion(Vector3 origin, Color baseColor, int count, float speedScale = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = new(
                _rng.NextSingle() * 2f - 1f,
                _rng.NextSingle() * 2f - 1f,
                _rng.NextSingle() * 2f - 1f
            );
            if (dir.LengthSquared() < 0.001f) dir = Vector3.UnitY;
            dir = Vector3.Normalize(dir);
            float spd = (80f + _rng.NextSingle() * 240f) * speedScale;

            Explosions.Add(new ExplosionParticle
            {
                Pos = origin,
                Vel = dir * spd,
                Life = 0.7f + _rng.NextSingle() * 0.6f,
                MaxLife = 1.3f,
                Color = (i % 3 == 0) ? C64Palette.LightRed : (i % 2 == 0 ? C64Palette.White : baseColor),
                Size = 2.5f + _rng.NextSingle() * 2.5f
            });
        }
    }

    private void DrainPlayerEnergy(float amount)
    {
        for (int i = 3; i >= 0 && amount > 0f; i--)
        {
            float take = MathF.Min(EnergyBanks[i], amount);
            EnergyBanks[i] -= take;
            amount -= take;
        }
    }

    // ───────────────────────────── Dogfight AI ─────────────────────────────

    private readonly record struct AiProfile(
        float TurnRate,        // rad/s
        float AttackSpeedFrac, // fraction of top speed during gun runs
        float MinRange,        // break off when closer than this (surface-to-surface-ish)
        float BreakRangeMin,
        float BreakRangeMax,
        float EvadeChance,     // per-second chance to jink when in the player's sights
        bool CanFlee,
        float MaxRunTime);     // seconds before abandoning a run that isn't working

    private static AiProfile GetAiProfile(SpaceEntity e)
    {
        var bp = e.Blueprint;
        float r = bp.BoundingRadius;
        float turn = Math.Clamp(0.9f + bp.MaxSpeed * 0.035f - r * 0.003f, 0.7f, 2.4f);
        float minRange = 300f + r * 1.5f;

        if (e.Type == ShipType.Thargon)
            return new AiProfile(2.4f, 0.95f, 240f + r, 550f, 850f, 0.10f, false, 6f);
        if (e.Type == ShipType.Thargoid)
            return new AiProfile(turn, 0.85f, minRange, 900f, 1300f, 0.25f, false, 8f);
        if (e.IsCop)
            return new AiProfile(turn * 1.05f, 0.85f, minRange - 40f, 800f, 1150f, 0.30f, false, 8f);
        if (r > 150f || bp.MaxSpeed <= 20)
            // Heavy ships: wide standoff passes, slow turns, rarely jink
            return new AiProfile(turn, 0.75f, 520f + r * 1.3f, 1300f, 1800f, 0.08f, true, 9f);
        if (bp.LaserPower == 0)
            return new AiProfile(turn, 0.9f, minRange, 900f, 1400f, 0.6f, true, 4f);
        return new AiProfile(turn, 0.85f, minRange, 900f, 1400f, 0.45f, true, 7f);
    }

    private void EnterAiState(SpaceEntity e, AiState state, in AiProfile prof)
    {
        e.Ai = state;
        e.AiTimer = 0f;
        if (state == AiState.BreakOff)
        {
            e.AiBreakOffs++;
            e.AiBreakRange = prof.BreakRangeMin + _rng.NextSingle() * (prof.BreakRangeMax - prof.BreakRangeMin);
        }
    }

    /// <summary>Random unit vector perpendicular to <paramref name="axis"/>, biased by the ship's own roof so manoeuvres use all 3 axes.</summary>
    private Vector3 RandomPerpendicular(Vector3 axis, SpaceEntity e)
    {
        Vector3 u = Vector3.Cross(axis, e.Roof);
        if (u.LengthSquared() < 1e-4f) u = Vector3.Cross(axis, e.Side);
        u = Vector3.Normalize(u);
        Vector3 w = Vector3.Cross(axis, u);
        float a = _rng.NextSingle() * MathF.Tau;
        return Vector3.Normalize(u * MathF.Cos(a) + w * MathF.Sin(a));
    }

    private void UpdateDogfightAi(SpaceEntity e, float dt, SpaceEntity? station)
    {
        var prof = GetAiProfile(e);
        var bp = e.Blueprint;
        float topSpeed = bp.MaxSpeed * 6.5f;

        if (!e.AiInitialized)
        {
            e.AiInitialized = true;
            e.AiSkill = 0.8f + _rng.NextSingle() * 0.4f;
            e.AiLastEnergy = e.Energy;
            e.Ai = AiState.Approach;
            e.AiBreakRange = prof.BreakRangeMin + _rng.NextSingle() * (prof.BreakRangeMax - prof.BreakRangeMin);
        }
        e.AiTimer += dt;

        Vector3 toPlayer = -e.Position;
        float d = MathF.Max(1f, toPlayer.Length());
        Vector3 dirToPlayer = toPlayer / d;
        Vector3 playerVel = new(0f, 0f, Speed);
        Vector3 myVel = e.Nose * e.Speed;
        Vector3 relVel = myVel - playerVel;                       // my velocity relative to the player
        float closing = Vector3.Dot(relVel, dirToPlayer);         // >0 when closing
        float surfaceGap = d - bp.BoundingRadius - PlayerRadius;
        float aimDot = Vector3.Dot(e.Nose, dirToPlayer);

        // Was I hit since last frame?
        bool tookHit = e.AiLastEnergy >= 0f && e.Energy < e.AiLastEnergy - 0.5f;
        e.AiLastEnergy = e.Energy;

        // Am I in the player's gunsight?
        Vector3 viewFwd = GetViewForward();
        bool inPlayerSights = d < 2400f && Vector3.Dot(e.Position / d, viewFwd) > 0.975f;

        // ── State transitions ──
        bool canFlee = prof.CanFlee && !e.IsMissionTarget;
        if (e.Ai != AiState.Flee && canFlee && e.Energy < bp.MaxEnergy * 0.22f && tookHit && _rng.NextSingle() < 0.5f)
        {
            EnterAiState(e, AiState.Flee, prof);
            e.AiManeuverDir = Vector3.Normalize(-dirToPlayer + RandomPerpendicular(dirToPlayer, e) * 0.5f);
        }
        else if (e.Ai is AiState.Attack or AiState.Reposition or AiState.Approach
                 && (inPlayerSights || tookHit)
                 && _rng.NextSingle() < (tookHit ? 0.35f : prof.EvadeChance * e.AiSkill * dt))
        {
            EnterAiState(e, AiState.Evade, prof);
            e.AiJinkTimer = 0f;
        }

        switch (e.Ai)
        {
            case AiState.Approach:
                if (d < 1700f) EnterAiState(e, AiState.Attack, prof);
                break;
            case AiState.Attack:
            {
                float timeToGap = closing > 1f ? (surfaceGap - 70f) / closing : float.MaxValue;
                float breakLead = Math.Clamp((bp.BoundingRadius + 150f) / MathF.Max(60f, e.Speed), 1.1f, 3.0f);
                if (surfaceGap < prof.MinRange - bp.BoundingRadius || timeToGap < breakLead || e.AiTimer > prof.MaxRunTime)
                {
                    EnterAiState(e, AiState.BreakOff, prof);
                    // Bank hard to one side and keep some forward momentum so the ship flashes past
                    Vector3 perp = RandomPerpendicular(dirToPlayer, e);
                    e.AiManeuverDir = Vector3.Normalize(perp * 1.2f + e.Nose * 0.45f - dirToPlayer * 0.25f);
                }
                else if (d > 2600f) EnterAiState(e, AiState.Approach, prof);
                break;
            }
            case AiState.BreakOff:
                if ((d > e.AiBreakRange && e.AiTimer > 0.8f) || e.AiTimer > 4.5f)
                    EnterAiState(e, AiState.Reposition, prof);
                break;
            case AiState.Reposition:
                if ((aimDot > 0.8f && d > prof.MinRange + 150f) || e.AiTimer > 5.5f)
                    EnterAiState(e, d > 2600f ? AiState.Approach : AiState.Attack, prof);
                break;
            case AiState.Evade:
                if (e.AiTimer > 1.3f + e.AiSkill * 0.9f)
                    EnterAiState(e, AiState.Reposition, prof);
                break;
            case AiState.Flee:
                if (e.Energy > bp.MaxEnergy * 0.6f && e.AiTimer > 6f)
                    EnterAiState(e, AiState.Reposition, prof);
                break;
        }

        // ── Desired heading & throttle per state ──
        Vector3 desired;
        float targetSpeed;
        switch (e.Ai)
        {
            case AiState.Approach:
            {
                float leadT = Math.Clamp(d / MathF.Max(80f, e.Speed + Speed * 0.5f), 0f, 2.5f);
                desired = Vector3.Normalize(playerVel * leadT - e.Position);
                targetSpeed = topSpeed;
                break;
            }
            case AiState.Attack:
            {
                // Light lead (lasers are near-instant), throttle back as range closes so it can track
                float leadT = Math.Clamp(d / 2400f, 0f, 0.35f);
                desired = Vector3.Normalize(playerVel * leadT - e.Position);
                float rangeT = Math.Clamp((d - prof.MinRange) / 900f, 0f, 1f);
                // Not gaining on the target? Push the throttle through the gate to press the attack home.
                targetSpeed = closing < 60f && rangeT > 0.15f
                    ? topSpeed * 1.12f
                    : topSpeed * (prof.AttackSpeedFrac * (0.75f + 0.25f * rangeT));
                break;
            }
            case AiState.BreakOff:
                desired = e.AiManeuverDir;
                targetSpeed = topSpeed * 1.05f;
                break;
            case AiState.Reposition:
            {
                // Wide loop back: aim slightly off the target so the turn has radius
                Vector3 offset = Vector3.Cross(dirToPlayer, e.Roof);
                desired = Vector3.Normalize(dirToPlayer + (offset.LengthSquared() > 1e-4f ? Vector3.Normalize(offset) * 0.25f : Vector3.Zero));
                targetSpeed = topSpeed;
                break;
            }
            case AiState.Evade:
            {
                e.AiJinkTimer -= dt;
                if (e.AiJinkTimer <= 0f)
                {
                    e.AiJinkTimer = 0.35f + _rng.NextSingle() * 0.4f;
                    e.AiManeuverDir = Vector3.Normalize(RandomPerpendicular(dirToPlayer, e) + e.Nose * 0.5f);
                }
                desired = e.AiManeuverDir;
                targetSpeed = topSpeed;
                break;
            }
            default: // Flee
            {
                e.AiJinkTimer -= dt;
                if (e.AiJinkTimer <= 0f)
                {
                    e.AiJinkTimer = 0.6f + _rng.NextSingle() * 0.6f;
                    e.AiManeuverDir = Vector3.Normalize(-dirToPlayer + RandomPerpendicular(dirToPlayer, e) * 0.45f);
                }
                desired = e.AiManeuverDir;
                targetSpeed = topSpeed * 1.08f;
                break;
            }
        }

        // ── Collision avoidance (always on) ──
        Vector3 avoid = Vector3.Zero;
        float brake = 1f;

        // Player: closest point of approach on current relative course
        {
            float safeR = bp.BoundingRadius + PlayerRadius + 120f;
            // Big / slow ships need to see trouble coming from further out to have time to move their bulk
            float lookahead = Math.Clamp(safeR / MathF.Max(60f, e.Speed) * 1.6f, 2.5f, 6f);
            if (surfaceGap < 90f)
            {
                avoid += -dirToPlayer * 6f; // already far too close: get out
            }
            float rv2 = relVel.LengthSquared();
            if (rv2 > 1f)
            {
                float tCpa = -Vector3.Dot(e.Position, relVel) / rv2;
                if (tCpa > 0f && tCpa < lookahead)
                {
                    Vector3 cpa = e.Position + relVel * tCpa;
                    float miss = cpa.Length();
                    if (miss < safeR)
                    {
                        float urgency = (1f - tCpa / lookahead) * (1f - miss / safeR);
                        Vector3 push = miss > 1f ? cpa / miss : RandomPerpendicular(dirToPlayer, e);
                        avoid += push * (2.0f + 7f * urgency);
                        if (Vector3.Dot(e.Nose, dirToPlayer) > 0.3f) brake = MathF.Min(brake, 0.6f + 0.4f * (tCpa / lookahead));
                        if (tCpa < MathF.Max(1.0f, lookahead * 0.4f) && e.Ai is AiState.Attack or AiState.Approach or AiState.Reposition)
                        {
                            EnterAiState(e, AiState.BreakOff, prof);
                            e.AiManeuverDir = Vector3.Normalize(push * 1.4f + e.Nose * 0.35f);
                        }
                    }
                }
            }
        }

        // Other ships, stations & derelicts
        foreach (var o in Entities)
        {
            if (ReferenceEquals(o, e) || o.IsMissile) continue;
            Vector3 delta = o.Position - e.Position;
            float od = delta.Length();
            float safe = bp.BoundingRadius + o.Blueprint.BoundingRadius + ((o.IsStation || o.IsDerelictStation) ? 160f : 60f);
            if (od > safe + 700f || od < 0.01f) continue;
            if (od < safe)
            {
                avoid += -(delta / od) * 4f;
                continue;
            }
            Vector3 rv = myVel - o.Nose * o.Speed;
            float rvv = rv.LengthSquared();
            if (rvv < 1f) continue;
            float t = Vector3.Dot(delta, rv) / rvv;
            if (t <= 0f || t > 2f) continue;
            Vector3 miss = (e.Position + rv * t) - o.Position;
            float m = miss.Length();
            if (m < safe)
            {
                float urg = (1f - t / 2f) * (1f - m / safe);
                avoid += (m > 1f ? miss / m : RandomPerpendicular(Vector3.Normalize(delta), e)) * (1.2f + 4f * urg);
            }
        }

        // Planet surface
        Vector3 fromPlanet = e.Position - PlanetPos;
        float pd = fromPlanet.Length();
        if (pd > 1f && pd < PlanetRadius + 1500f && Vector3.Dot(e.Nose, fromPlanet) < 0f)
            avoid += (fromPlanet / pd) * 3f;

        if (avoid.LengthSquared() > 1e-4f)
            desired = Vector3.Normalize(desired + avoid);

        // ── Fly ──
        float turnRate = prof.TurnRate * (0.85f + 0.3f * (e.AiSkill - 0.8f) / 0.4f);
        SteerEntity(e, desired, turnRate, dt);
        targetSpeed *= brake;
        e.Speed += (targetSpeed - e.Speed) * Math.Min(1f, dt * 1.6f);
        e.Position += e.Nose * e.Speed * dt;

        // Fly-by whoosh: just passed the closest point of a fast, close pass
        float newD = e.Position.Length();
        if (e.AiFlybyCooldown > 0f) e.AiFlybyCooldown -= dt;
        if (e.AiPrevDist > 0f && newD > e.AiPrevDist && e.AiFlybyCooldown <= 0f)
        {
            float gap = e.AiPrevDist - bp.BoundingRadius - PlayerRadius;
            float relSpeed = relVel.Length();
            if (gap < 520f && relSpeed > 160f)
            {
                e.AiFlybyCooldown = 2.5f;
                float intensity = Math.Clamp((1f - gap / 520f) * (relSpeed / 450f), 0.15f, 1f);
                _audio.PlayFlyby(PanFor(e.Position), intensity);
            }
        }
        e.AiPrevDist = newD;
    }

    /// <summary>Stereo pan (-1 left .. +1 right) for a point in player-relative space, from the current cockpit view.</summary>
    private float PanFor(Vector3 pos)
    {
        Vector3 v = WorldToViewSpace(pos);
        return Math.Clamp(v.X / MathF.Max(150f, v.Length()), -1f, 1f) * 0.85f;
    }

    /// <summary>
    /// Rate-limited turn toward <paramref name="desired"/> that preserves the ship's own orientation (no snap to world-up)
    /// and banks the roof into the turn like a fighter.
    /// </summary>
    private static void SteerEntity(SpaceEntity e, Vector3 desired, float maxTurnRate, float dt)
    {
        if (desired.LengthSquared() < 1e-6f) return;
        desired = Vector3.Normalize(desired);

        float cos = Math.Clamp(Vector3.Dot(e.Nose, desired), -1f, 1f);
        float angle = MathF.Acos(cos);
        if (angle > 1e-4f)
        {
            Vector3 axis = Vector3.Cross(e.Nose, desired);
            axis = axis.LengthSquared() < 1e-8f ? e.Roof : Vector3.Normalize(axis);
            float step = MathF.Min(angle, maxTurnRate * dt);
            Quaternion q = Quaternion.CreateFromAxisAngle(axis, step);
            e.Nose = Vector3.Normalize(Vector3.Transform(e.Nose, q));
            e.Roof = Vector3.Transform(e.Roof, q);
            e.Side = Vector3.Transform(e.Side, q);
        }

        // Bank: roll the roof toward the lateral component of the turn
        Vector3 lateral = desired - e.Nose * Vector3.Dot(desired, e.Nose);
        float latLen = lateral.Length();
        if (latLen > 0.04f)
        {
            Vector3 latN = lateral / latLen;
            float err = MathF.Atan2(Vector3.Dot(Vector3.Cross(e.Roof, latN), e.Nose), Vector3.Dot(e.Roof, latN));
            float maxRoll = 2.8f * dt * Math.Min(1f, latLen * 3f);
            float roll = Math.Clamp(err, -maxRoll, maxRoll);
            Quaternion qr = Quaternion.CreateFromAxisAngle(e.Nose, roll);
            e.Roof = Vector3.Transform(e.Roof, qr);
            e.Side = Vector3.Transform(e.Side, qr);
        }

        // Re-orthonormalise
        e.Roof = Vector3.Normalize(e.Roof - e.Nose * Vector3.Dot(e.Roof, e.Nose));
        e.Side = Vector3.Cross(e.Roof, e.Nose);
    }

    private static void RebuildBasisFromNose(SpaceEntity e)
    {
        Vector3 up = MathF.Abs(e.Nose.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        e.Side = Vector3.Normalize(Vector3.Cross(up, e.Nose));
        e.Roof = Vector3.Cross(e.Nose, e.Side);
    }

    private static void TidyBasis(SpaceEntity e)
    {
        e.Nose = Vector3.Normalize(e.Nose);
        e.Roof = Vector3.Normalize(e.Roof - e.Nose * Vector3.Dot(e.Roof, e.Nose));
        e.Side = Vector3.Cross(e.Roof, e.Nose);
    }

    private Vector3 GetThirdPersonCameraOffset()
    {
        if (IsDying)
        {
            // Death cam: pull back and swing aside to watch the Cobra blow apart
            float t = Math.Clamp(DeathTimer / DeathSequenceSeconds, 0f, 1f);
            float pull = 1f - (1f - t) * (1f - t);
            return new(140f * pull, 50f + 90f * pull, -230f - 520f * pull);
        }
        return new(0f, 50f, -190f - (Speed / MaxPlayerSpeed) * 26f);
    }

    private Vector3 GetViewForward() => View switch
    {
        CockpitView.Front => Vector3.UnitZ,
        CockpitView.Rear => -Vector3.UnitZ,
        CockpitView.Left => -Vector3.UnitX,
        CockpitView.Right => Vector3.UnitX,
        CockpitView.ThirdPerson => Vector3.UnitZ,
        _ => Vector3.UnitZ
    };

    private Vector3 WorldDirToViewSpace(Vector3 d) => View switch
    {
        CockpitView.Front => d,
        CockpitView.Rear => new Vector3(-d.X, d.Y, -d.Z),
        CockpitView.Left => new Vector3(d.Z, d.Y, -d.X),
        CockpitView.Right => new Vector3(-d.Z, d.Y, d.X),
        CockpitView.ThirdPerson => d,
        _ => d
    };

    private Vector3 WorldToViewSpace(Vector3 p) => View switch
    {
        CockpitView.Front => p,
        CockpitView.Rear => new Vector3(-p.X, p.Y, -p.Z),
        CockpitView.Left => new Vector3(p.Z, p.Y, -p.X),
        CockpitView.Right => new Vector3(-p.Z, p.Y, p.X),
        CockpitView.ThirdPerson => p - GetThirdPersonCameraOffset(),
        _ => p
    };

    public static bool[] ComputeVisibleFaces(
        ShipBlueprint bp,
        Vector3 pos,
        Vector3 side,
        Vector3 roof,
        Vector3 nose)
    {
        var visible = new bool[bp.Faces.Length];
        if (bp.Faces.Length == 0) return visible;

        Vector3 camLocal = new(
            Vector3.Dot(-pos, side),
            Vector3.Dot(-pos, roof),
            Vector3.Dot(-pos, nose)
        );
        float scale = 1 << bp.NormalScaleShift;

        for (int f = 0; f < bp.Faces.Length; f++)
        {
            Vector3 n = bp.Faces[f].Normal;
            float lhs = Vector3.Dot(camLocal, n);
            float rhs = Vector3.Dot(n, n) / scale;
            visible[f] = lhs > rhs;
        }
        return visible;
    }

    public void GetSkyboxCameraBasis(out Vector3 right, out Vector3 up, out Vector3 fwd)
    {
        (Vector3 lr, Vector3 lu, Vector3 lf) = View switch
        {
            CockpitView.Front => (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
            CockpitView.Rear  => (-Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ),
            CockpitView.Left  => (Vector3.UnitZ, Vector3.UnitY, -Vector3.UnitX),
            CockpitView.Right => (-Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX),
            _ => (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ)
        };
        Quaternion inv = Quaternion.Inverse(WorldToPlayerRotation);
        right = Vector3.Normalize(Vector3.Transform(lr, inv));
        up    = Vector3.Normalize(Vector3.Transform(lu, inv));
        fwd   = Vector3.Normalize(Vector3.Transform(lf, inv));
    }

    public static float ComputeProjectedRadius(float boundingRadius, float z, float fov)
    {
        if (z <= 12f) return boundingRadius;
        return boundingRadius * fov / z;
    }

    public void RenderSpaceViewport(Rectangle viewport, CommanderState cmd, BitmapFont font)
    {
        LastViewport = viewport;
        Raylib.BeginScissorMode((int)viewport.X, (int)viewport.Y, (int)viewport.Width, (int)viewport.Height);
        Raylib.DrawRectangleRec(viewport, C64Palette.DeepSpace);

        float shakeX = 0f, shakeY = 0f;
        if (ScreenShakeTimer > 0f)
        {
            shakeX = (_rng.NextSingle() * 2f - 1f) * ScreenShakeIntensity;
            shakeY = (_rng.NextSingle() * 2f - 1f) * ScreenShakeIntensity;
        }

        float cx = viewport.X + viewport.Width * 0.5f + shakeX;
        float cy = viewport.Y + viewport.Height * 0.5f + shakeY;
        float fov = viewport.Height * 1.25f;

        if (HyperspaceTimer > 0f)
        {
            RenderHyperspaceTunnel(cx, cy, viewport, font);
            Raylib.EndScissorMode();
            return;
        }

        var profile = SpaceShaders.GetSystemVisualProfile(_systemSeed0, _systemSeed1, _systemEconomy, _systemTechLevel, _systemPopulation, VisualStyle);
        if (InWitchspace) profile = WitchspaceProfile(in profile);

        // 3D Rotating Skybox in Realistic or Vibrant mode
        if (ShadedGraphics)
        {
            if (_shaders?.IsReady == true)
            {
                GetSkyboxCameraBasis(out Vector3 camR, out Vector3 camU, out Vector3 camF);
                _shaders.DrawSkybox(viewport, camR, camU, camF, in profile, _simTime, VisualStyle);
            }
            else
            {
                RenderNebulaBackdrop(viewport, cx, cy);
            }
        }

        // Motion-streaked multi-depth starfield (dimmer far stars for better ship contrast)
        float streakScale = Math.Clamp(Speed / 420f, 0f, 1f);
        for (int i = 0; i < _stars.Length; i++)
        {
            Vector3 vs = WorldToViewSpace(_stars[i]);
            if (vs.Z <= 14f) continue;
            float sx = cx + vs.X * fov / vs.Z;
            float sy = cy - vs.Y * fov / vs.Z;
            if (sx < viewport.X - 10 || sx > viewport.X + viewport.Width + 10 || sy < viewport.Y - 10 || sy > viewport.Y + viewport.Height + 10)
                continue;

            byte starAlpha = vs.Z > 1100f ? (byte)115 : (vs.Z > 600f ? (byte)165 : (byte)230);
            Color sc = C64Palette.WithAlpha(_starColors[i], starAlpha);
            if (ShadedGraphics && streakScale > 0.25f && (View == CockpitView.Front || View == CockpitView.ThirdPerson) && vs.Z < 1400f)
            {
                Vector3 prev = vs + new Vector3(0, 0, Speed * 0.045f);
                float px = cx + prev.X * fov / prev.Z;
                float py = cy - prev.Y * fov / prev.Z;
                Raylib.DrawLineEx(new Vector2(px, py), new Vector2(sx, sy), vs.Z < 550f ? 1.8f : 1.0f, C64Palette.WithAlpha(_starColors[i], 180));
            }
            else
            {
                int sz = vs.Z < 650f ? 2 : 1;
                Raylib.DrawRectangle((int)sx, (int)sy, sz, sz, sc);
            }
        }

        // Planet & Sun
        Vector3 sunView = WorldToViewSpace(SunPos);
        Vector3 planetView = WorldToViewSpace(PlanetPos);
        if (InWitchspace) { }
        else if (planetView.Z > sunView.Z)
        {
            RenderPlanet(planetView, sunView, in profile, cx, cy, fov);
            RenderSun(sunView, in profile, cx, cy, fov);
        }
        else
        {
            RenderSun(sunView, in profile, cx, cy, fov);
            RenderPlanet(planetView, sunView, in profile, cx, cy, fov);
        }

        RenderMistClouds(viewport, cx, cy, fov);

        // Sort entities far-to-near and weave 3rd-person player Cobra Mk III cleanly at its depth
        var sorted = Entities.OrderByDescending(e => e.Position.LengthSquared()).ToList();
        SpaceEntity? bracketTarget = null;
        float bestBracketDot = 0.88f;
        Vector3 viewFwd = GetViewForward();
        bool thirdPerson = IsThirdPerson;
        float playerViewZ = thirdPerson ? -GetThirdPersonCameraOffset().Z : -99999f;
        bool playerDrawn = !thirdPerson;

        foreach (var e in sorted)
        {
            Color edgeCol = GetShipColor(e);
            Color fillCol = GetHullFillColor(e, VisualStyle);
            if (e.HitFlashTimer > 0f)
            {
                edgeCol = C64Palette.White;
                fillCol = C64Palette.White;
            }

            Vector3 viewPos = WorldToViewSpace(e.Position);
            if (thirdPerson && !playerDrawn && viewPos.Z < playerViewZ)
            {
                RenderPlayerShipThirdPerson(cmd, cx, cy, fov);
                playerDrawn = true;
            }
            if (e.IsDerelictStation)
            {
                bool pulse = ((_frameTick / 18) & 1) == 0;
                edgeCol = e.IsCloaked
                    ? new Color((byte)205, (byte)175, (byte)255, (byte)255)
                    : (pulse ? new Color((byte)255, (byte)115, (byte)65, (byte)255) : new Color((byte)185, (byte)95, (byte)55, (byte)255));
                fillCol = e.IsCloaked
                    ? new Color((byte)78, (byte)62, (byte)112, (byte)255)
                    : new Color((byte)34, (byte)36, (byte)44, (byte)255);
            }

            if (viewPos.Z < -320f && !e.IsStation && !e.IsDerelictStation) continue;

            if (!e.IsStation && !e.IsMissile && !e.IsCanister && e.Position.Length() < 7000f)
            {
                if (e.Id == LockedEntityId)
                {
                    bracketTarget = e;
                    bestBracketDot = 2f;
                }
                else
                {
                    float dot = Vector3.Dot(Vector3.Normalize(e.Position), viewFwd);
                    if (dot > bestBracketDot)
                    {
                        bestBracketDot = dot;
                        bracketTarget = e;
                    }
                }
            }

            // Ultra-distant beacon (> 9000m ships; > 16000m stations keep nav diamond active)
            if ((viewPos.Z > 9000f && !e.IsStation && !e.IsDerelictStation) || ((e.IsStation || e.IsDerelictStation) && viewPos.Z > 16000f))
            {
                float sx = cx + viewPos.X * fov / viewPos.Z;
                float sy = cy - viewPos.Y * fov / viewPos.Z;
                if ((e.IsStation || e.IsDerelictStation) && viewPos.Z > 30f &&
                    sx >= viewport.X + 8 && sx <= viewport.X + viewport.Width - 8 &&
                    sy >= viewport.Y + 8 && sy <= viewport.Y + viewport.Height - 8)
                {
                    RenderLongRangeSensorMarker(e, sx, sy, 4f, edgeCol, font);
                }
                else if (!e.IsStation && viewPos.Z > 30f)
                {
                    Raylib.DrawCircle((int)sx, (int)sy, 3f, C64Palette.WithAlpha(edgeCol, 190));
                }
                continue;
            }

            Vector3 lightDir = (SunPos - e.Position).LengthSquared() > 1f
                ? Vector3.Normalize(SunPos - e.Position)
                : Vector3.Normalize(new Vector3(0.5f, 0.7f, -0.5f));

            float damageRatio = e.IsDerelictStation
                ? (e.IsCloaked ? 0.15f : 0.88f)
                : 1f - Math.Clamp(e.Energy / Math.Max(1f, e.Blueprint.MaxEnergy), 0f, 1f);
            float hitFlash = Math.Clamp(e.HitFlashTimer / 0.12f, 0f, 1f);

            RenderShipMistAura(e, viewPos, damageRatio, hitFlash, viewport, cx, cy, fov);

            RenderBlueprintInSpace(
                e.Blueprint,
                e.Position,
                e.Side,
                e.Roof,
                e.Nose,
                fillCol,
                edgeCol,
                lightDir,
                damageRatio,
                hitFlash,
                e.Hostile,
                e.IsStation || e.IsDerelictStation,
                !e.IsStation && !e.IsDerelictStation && !e.IsRock && !e.IsCanister && e.Speed > 25f,
                cx, cy, fov,
                thickness: (e.IsStation || e.IsDerelictStation) ? 1.8f : 1.3f,
                isCloaked: e.IsCloaked);

            RenderShipMistAura(e, viewPos, damageRatio, hitFlash, viewport, cx, cy, fov, front: true);

            // Long-Range Sensor Diamond for distant / small contacts
            if (viewPos.Z > 30f && e.Id != bracketTarget?.Id)
            {
                float projR = ComputeProjectedRadius(e.Blueprint.BoundingRadius, viewPos.Z, fov);
                bool showMarker = projR < 26f || ((e.IsStation || e.IsDerelictStation) && viewPos.Z > 900f);
                if (showMarker)
                {
                    float sx = cx + viewPos.X * fov / viewPos.Z;
                    float sy = cy - viewPos.Y * fov / viewPos.Z;
                    if (sx >= viewport.X + 8 && sx <= viewport.X + viewport.Width - 8 &&
                        sy >= viewport.Y + 8 && sy <= viewport.Y + viewport.Height - 8)
                    {
                        RenderLongRangeSensorMarker(e, sx, sy, projR, edgeCol, font);
                    }
                }
            }
        }

        if (thirdPerson && !playerDrawn)
        {
            RenderPlayerShipThirdPerson(cmd, cx, cy, fov);
        }

        // Ion contrail wakes
        foreach (var tr in ThrusterTrails)
        {
            Vector3 vp = WorldToViewSpace(tr.Pos);
            if (vp.Z <= 14f) continue;
            float sx = cx + vp.X * fov / vp.Z;
            float sy = cy - vp.Y * fov / vp.Z;
            float frac = tr.Life / tr.MaxLife;
            float sz = Math.Clamp(tr.Size * (700f / vp.Z) * frac, 1.5f, 7.5f);
            byte alpha = (byte)Math.Clamp((int)(160f * frac), 12, 160);
            Raylib.DrawCircle((int)sx, (int)sy, sz, C64Palette.WithAlpha(tr.Color, alpha));
        }

        // Shockwave rings
        foreach (var sw in Shockwaves)
        {
            Vector3 vp = WorldToViewSpace(sw.Pos);
            if (vp.Z <= 20f) continue;
            float sx = cx + vp.X * fov / vp.Z;
            float sy = cy - vp.Y * fov / vp.Z;
            float sr = sw.Radius * fov / vp.Z;
            byte alpha = (byte)Math.Clamp((int)(220f * (sw.Life / sw.MaxLife)), 0, 220);
            Raylib.DrawCircleLines((int)sx, (int)sy, sr, C64Palette.WithAlpha(sw.Color, alpha));
        }

        // Explosion sparks (glowing streaks)
        RenderExplosionSparks(cx, cy, fov);

        // Enemy laser flashes (dual-layer glow)
        foreach (var lf in LaserFlashes)
        {
            Vector3 a = WorldToViewSpace(lf.Start);
            Vector3 b = WorldToViewSpace(lf.End);
            DrawClipped3DLine(a, b, cx, cy, fov, C64Palette.WithAlpha(lf.Color, 90), 5f);
            DrawClipped3DLine(a, b, cx, cy, fov, C64Palette.White, 1.8f);
        }

        // Player laser fire beams
        if (PlayerLaserFlash > 0f)
        {
            Vector2 target = new(cx, cy);
            if (PlayerLaserHitWorld.HasValue)
            {
                Vector3 vh = WorldToViewSpace(PlayerLaserHitWorld.Value);
                if (vh.Z > 12f)
                    target = new Vector2(cx + vh.X * fov / vh.Z, cy - vh.Y * fov / vh.Z);
            }
            Vector2 leftWing, rightWing;
            if (IsThirdPerson)
            {
                Quaternion qBank = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _chaseBankRoll)
                                 * Quaternion.CreateFromAxisAngle(Vector3.UnitX, _chaseBankPitch);
                Vector3 lw = WorldToViewSpace(Vector3.Transform(new Vector3(-48f, -2f, 18f), qBank));
                Vector3 rw = WorldToViewSpace(Vector3.Transform(new Vector3(+48f, -2f, 18f), qBank));
                leftWing = new Vector2(cx + lw.X * fov / lw.Z, cy - lw.Y * fov / lw.Z);
                rightWing = new Vector2(cx + rw.X * fov / rw.Z, cy - rw.Y * fov / rw.Z);
            }
            else
            {
                leftWing = new Vector2(viewport.X + viewport.Width * 0.16f, viewport.Y + viewport.Height * 0.96f);
                rightWing = new Vector2(viewport.X + viewport.Width * 0.84f, viewport.Y + viewport.Height * 0.96f);
            }
            Color glow = C64Palette.WithAlpha(PlayerLaserColor, 95);
            Raylib.DrawLineEx(leftWing, target, 6.5f, glow);
            Raylib.DrawLineEx(rightWing, target, 6.5f, glow);
            Raylib.DrawLineEx(leftWing, target, 2.2f, C64Palette.White);
            Raylib.DrawLineEx(rightWing, target, 2.2f, C64Palette.White);
        }

        // Inside the docking slot: the station's interior replaces the (back-face-culled) hull view
        bool inTunnel = ShadedGraphics && RenderDockingTunnel(viewport, cmd, cx, cy, fov);

        // Tactical Target Bracket
        if (bracketTarget != null && !IsDying && !inTunnel)
            RenderTargetBracket(bracketTarget, cx, cy, fov, viewport, font);
        if (!IsDying && !inTunnel) RenderMissionSiteMarkers(cx, cy, fov, viewport, font);
        if (!IsDying && !inTunnel) RenderRaceRings(cx, cy, fov, viewport, font);
        if (!IsDying && !inTunnel) RenderLandingSite(cx, cy, fov, viewport, font, cmd);

        // Docking Approach Corridor & Alignment HUD when in Safe Zone or Docking Sequence
        var stationNav = Entities.FirstOrDefault(e => e.IsStation);
        if (IsDockingInProgress)
        {
            RenderDockingBayOverlay(viewport, cx, cy, font);
        }
        else if (InSafeZone && stationNav != null && stationNav.Position.Length() < 2200f)
        {
            RenderDockingApproachGuide(stationNav, viewport, cx, cy, fov, font);
        }

        // Top-left orbital navigation telemetry (station distance/ETA & planetary altitude)
        if (!IsDockingInProgress)
        {
            float navY = viewport.Y + 8f;
            if (stationNav != null)
            {
                float sDist = stationNav.Position.Length();
                string sDistStr = sDist >= 1000f
                    ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{sDist / 1000f:F1}KM")
                    : $"{(int)sDist}M";
                float etaSpeed = Speed > 25f ? Speed : MaxPlayerSpeed;
                int etaSec = (int)MathF.Round(sDist / etaSpeed);
                string etaStr = etaSec >= 60 ? $"{etaSec / 60}:{etaSec % 60:D2}" : $"{etaSec}S";
                string zoneTag = InSafeZone ? " [SAFE]" : "";
                Color stCol = InSafeZone ? C64Palette.LightGreen : C64Palette.Cyan;
                font.DrawText($"STATION {sDistStr} (ETA {etaStr}){zoneTag}", viewport.X + 10f, navY, 1, stCol);
                navY += 13f;
            }
            if (InWitchspace)
            {
                bool clear = WitchspaceCleared;
                font.DrawText(clear ? "WITCHSPACE: CLEAR" : "WITCHSPACE: NO ROUTE", viewport.X + 10f, navY, 1, C64Palette.LightGreen);
                navY += 13f;
                if (clear && ((_frameTick / 20) & 1) == 0)
                    font.DrawText("[H] EMERGENCY JUMP READY", viewport.X + 10f, navY, 1, C64Palette.Yellow);
                _timeSkipButtonRect = default;
                goto navDone;
            }
            float pAlt = MathF.Max(0f, PlanetPos.Length() - PlanetRadius);
            string altStr = pAlt >= 1000f
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{pAlt / 1000f:F1}KM")
                : $"{(int)pAlt}M";
            font.DrawText($"ALT {altStr}", viewport.X + 10f, navY, 1, C64Palette.LightGrey);
            navY += 13f;

            float sunSurf = MathF.Max(0f, SunPos.Length() - SunRadius);
            string sunStr = sunSurf >= 1000f
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{sunSurf / 1000f:F1}KM")
                : $"{(int)sunSurf}M";
            string sunHint = cmd.TrumbleCount > 0
                ? " [AIM + J TO BURN TRUMBLES]"
                : (cmd.HasFuelScoops && cmd.FuelTenths < cmd.MaxFuelTenths ? " [AIM + J: SCOOP]" : "");
            Color sunCol = cmd.TrumbleCount > 0 ? C64Palette.Orange : C64Palette.Yellow;
            font.DrawText($"SUN {sunStr}{sunHint}", viewport.X + 10f, navY, 1, sunCol);

            // Contextual Sun Time-Skip Button when aiming at Sun with an active mission, Trumbles, or Fuel Scoops
            if (CanTimeSkipToSun(cmd))
            {
                string btnLbl = cmd.TrumbleCount > 0
                    ? "[Y / CLICK] TIME SKIP TO SUN (BURN TRUMBLES)"
                    : "[Y / CLICK] TIME SKIP TO SUN CORONA";
                int tsScale = font.MeasureText(btnLbl, 2) + 28f <= viewport.Width - 60f ? 2 : 1;
                float btnW = MathF.Max(340f, font.MeasureText(btnLbl, tsScale) + 28f);
                Rectangle tsBtn = new(cx - btnW * 0.5f, viewport.Y + 42f, btnW, tsScale == 2 ? 32f : 24f);
                _timeSkipButtonRect = tsBtn;
                Vector2 mPos = Raylib.GetMousePosition();
                bool tsHover = Raylib.CheckCollisionPointRec(mPos, tsBtn);
                bool pulse = ((_frameTick / 16) & 1) == 0;
                Color border = cmd.TrumbleCount > 0 ? C64Palette.Orange : C64Palette.Yellow;
                Color fill = tsHover
                    ? new Color((byte)90, (byte)45, (byte)12, (byte)235)
                    : new Color((byte)20, (byte)12, (byte)6, (byte)215);
                Raylib.DrawRectangleRec(tsBtn, fill);
                Raylib.DrawRectangleLinesEx(tsBtn, pulse || tsHover ? 2f : 1.2f, tsHover ? C64Palette.White : border);
                font.DrawTextCentered(btnLbl, tsBtn.X + tsBtn.Width * 0.5f, tsBtn.Y + (tsBtn.Height - 8f * tsScale) * 0.5f, tsScale, tsHover ? C64Palette.White : border);
                if (tsHover && Raylib.IsMouseButtonPressed(MouseButton.Left))
                {
                    TryTimeSkipToSun(cmd);
                }
            }
            else
            {
                _timeSkipButtonRect = default;
            }

        navDone:
            // Top-right compact Active Mission Tracker HUD
            if (cmd.ActiveMissions.Count > 0 || cmd.TrumbleCount > 0)
            {
                float mw = 310f;
                float mx = viewport.X + viewport.Width - mw - 10f;
                float my = viewport.Y + 8f;
                int lines = Math.Min(4, cmd.ActiveMissions.Count) + (cmd.TrumbleCount > 0 ? 1 : 0);
                float mh = 18f + lines * 14f;
                Raylib.DrawRectangle((int)mx, (int)my, (int)mw, (int)mh, C64Palette.WithAlpha(C64Palette.Black, 175));
                Raylib.DrawRectangleLines((int)mx, (int)my, (int)mw, (int)mh, C64Palette.PanelEdge);
                font.DrawText("ACTIVE MISSIONS [B]:", mx + 6f, my + 4f, 1, C64Palette.Cyan);
                float ty = my + 16f;
                int shown = 0;
                foreach (var m in cmd.ActiveMissions)
                {
                    if (shown >= 4) break;
                    Color mc = m.IsReadyToTurnIn ? C64Palette.LightGreen : (m.IsStory ? C64Palette.Yellow : C64Palette.White);
                    font.DrawText(m.GetShortHudStatus(cmd.CurrentSystemIndex), mx + 6f, ty, 1, mc);
                    ty += 14f;
                    shown++;
                }
                if (cmd.TrumbleCount > 0)
                {
                    font.DrawText($"TRUMBLES: {cmd.TrumbleCount} (SKIM SUN CT>=85)", mx + 6f, ty, 1, C64Palette.Orange);
                }
            }
        }

        // Close-range telemetry / anomaly scan bar
        if (ActiveScanProgress > 0f && !IsDockingInProgress)
        {
            float sw = 240f;
            float sx = cx - sw * 0.5f;
            float sy = cy + 46f;
            Raylib.DrawRectangle((int)sx, (int)sy, (int)sw, 22, C64Palette.WithAlpha(C64Palette.Black, 200));
            Raylib.DrawRectangle((int)sx + 2, (int)sy + 13, (int)((sw - 4f) * ActiveScanProgress), 6, C64Palette.LightGreen);
            Raylib.DrawRectangleLines((int)sx, (int)sy, (int)sw, 22, C64Palette.Cyan);
            font.DrawTextCentered($"SCANNING {ActiveScanTargetName} {(int)(ActiveScanProgress * 100)}%", cx, sy + 3f, 1, C64Palette.Yellow);
        }

        // Classic C64 Trumbles crawling along the viewport rim
        if (cmd.TrumbleCount > 0 && !IsDockingInProgress)
        {
            RenderTrumblesOverlay(viewport, cmd.TrumbleCount);
        }

        // Cockpit Canopy Frame (1st-person only) & Crosshair
        if (!IsThirdPerson)
            RenderCockpitStruts(viewport);
        if (IsDying)
        {
            RenderDeathOverlay(viewport, cmd, font);
            Raylib.EndScissorMode();
            return;
        }
        RenderCrosshair(cx, cy, cmd.Lasers[ActiveLaserMountIndex] > 0);

        if (MouseSteerEnabled)
        {
            Raylib.DrawCircleLines((int)cx, (int)cy, 38f, C64Palette.WithAlpha(C64Palette.Cyan, 85));
            Vector2 mp = Raylib.GetMousePosition();
            if (Raylib.CheckCollisionPointRec(mp, viewport))
            {
                Raylib.DrawLineEx(new Vector2(cx, cy), mp, 1.2f, C64Palette.WithAlpha(C64Palette.Cyan, 75));
                Raylib.DrawCircleLines((int)mp.X, (int)mp.Y, 6f, C64Palette.WithAlpha(C64Palette.Yellow, 185));
                Raylib.DrawCircle((int)mp.X, (int)mp.Y, 2f, C64Palette.Yellow);
            }
        }

        if (ShieldHitFlash > 0f)
        {
            byte alpha = (byte)Math.Clamp((int)(ShieldHitFlash * 240f), 0, 120);
            Raylib.DrawRectangleLinesEx(viewport, 6f, C64Palette.WithAlpha(C64Palette.Red, alpha));
        }

        // Off-screen / rear attacker direction cue when under fire
        if (_lastAttackerTimer > 0f)
        {
            Vector3 atkView = WorldToViewSpace(_lastAttackerPos);
            bool onScreen = atkView.Z > 30f &&
                MathF.Abs(atkView.X * fov / atkView.Z) < viewport.Width * 0.45f &&
                MathF.Abs(atkView.Y * fov / atkView.Z) < viewport.Height * 0.45f;
            if (!onScreen)
            {
                Vector2 dir2 = new(atkView.X, -atkView.Y);
                if (atkView.Z < 0f) dir2 = dir2.LengthSquared() > 1f ? dir2 : new Vector2(0f, 1f);
                if (dir2.LengthSquared() < 0.01f) dir2 = Vector2.UnitY;
                dir2 = Vector2.Normalize(dir2);
                float edgeR = MathF.Min(viewport.Width * 0.44f, viewport.Height * 0.42f);
                Vector2 ind = new(cx + dir2.X * edgeR, cy + dir2.Y * edgeR);
                Color warnCol = ((_frameTick / 8) & 1) == 0 ? C64Palette.LightRed : C64Palette.Orange;
                Vector2 perp = new(-dir2.Y, dir2.X);
                DrawTriangleSafe(ind + dir2 * 10f, ind - dir2 * 6f + perp * 7f, ind - dir2 * 6f - perp * 7f, warnCol);
                if (atkView.Z <= 0f)
                    font.DrawTextCentered("REAR THREAT", ind.X, ind.Y + 12f, 1, warnCol);
            }
        }

        if (IsHyperspaceCountingDown)
            RenderHyperspaceCountdown(viewport, font);

        RenderInSystemJump(viewport, cx, cy, font);

        if (ArrivalFlashTimer > 0f)
        {
            float af = Math.Clamp(ArrivalFlashTimer / 0.45f, 0f, 1f);
            byte alpha = (byte)Math.Clamp((int)(af * af * 110f), 0, 110);
            Raylib.DrawRectangleRec(viewport, C64Palette.WithAlpha(InWitchspace ? new Color(120, 255, 150, 255) : new Color(175, 220, 245, 255), alpha));
        }

        Raylib.EndScissorMode();
    }

    private void RenderHyperspaceCountdown(Rectangle viewport, BitmapFont font)
    {
        float progress = 1f - Math.Clamp(HyperspaceCountdown / HyperspaceCountdownDuration, 0f, 1f);
        int sec = Math.Max(1, (int)MathF.Ceiling(HyperspaceCountdown));
        float secFrac = HyperspaceCountdown - (sec - 1); // 1 -> 0 within each second
        float mx = viewport.X + viewport.Width * 0.5f;
        float my = viewport.Y + viewport.Height * 0.30f;
        Color accent = _pendingHyperGalactic ? C64Palette.LightGreen : C64Palette.Cyan;

        // Edge glow that intensifies as the drive charges
        byte glow = (byte)Math.Clamp((int)(18f + progress * 70f), 0, 255);
        int band = (int)(10f + progress * 26f);
        Color gc = C64Palette.WithAlpha(accent, glow);
        Raylib.DrawRectangle((int)viewport.X, (int)viewport.Y, (int)viewport.Width, band, gc);
        Raylib.DrawRectangle((int)viewport.X, (int)(viewport.Y + viewport.Height) - band, (int)viewport.Width, band, gc);

        // Pulsing ring around the digit, snapping outward on each tick
        float ringR = 46f + (1f - secFrac) * 34f;
        byte ringA = (byte)Math.Clamp((int)(secFrac * 220f), 0, 255);
        Raylib.DrawCircleLines((int)mx, (int)(my + 20f), ringR, C64Palette.WithAlpha(accent, ringA));
        Raylib.DrawCircleLines((int)mx, (int)(my + 20f), 42f, C64Palette.WithAlpha(C64Palette.White, 90));

        int digitScale = secFrac > 0.82f ? 7 : 6;
        float digitH = 8f * digitScale;
        font.DrawTextCentered(sec.ToString(), mx, my + 20f - digitH * 0.5f, digitScale, C64Palette.White);

        string hdr = _pendingHyperGalactic ? "GALACTIC JUMP IN" : "HYPERSPACE IN";
        font.DrawTextCentered(hdr, mx, my - 52f, 2, accent);
        font.DrawTextCentered($"-> {PendingHyperspaceDestName}", mx, my + 80f, 2, C64Palette.White);
        font.DrawTextCentered(_pendingHyperGalactic ? "[G] ABORT" : "[H] ABORT", mx, my + 102f, 1, C64Palette.LightGrey);

        // Charge bar
        float barW = Math.Min(260f, viewport.Width * 0.35f);
        float barX = mx - barW * 0.5f;
        float barY = my + 118f;
        Raylib.DrawRectangle((int)barX, (int)barY, (int)barW, 6, C64Palette.WithAlpha(C64Palette.Black, 170));
        Raylib.DrawRectangle((int)barX + 1, (int)barY + 1, (int)((barW - 2f) * progress), 4, accent);
        Raylib.DrawRectangleLines((int)barX, (int)barY, (int)barW, 6, C64Palette.LightBlue);
    }

    private void RenderNebulaBackdrop(Rectangle vp, float cx, float cy)
    {
        Vector3 n1Dir = Vector3.Normalize(new Vector3(((_systemSeed0 >> 4) & 15) - 7, ((_systemSeed1 >> 2) & 15) - 7, 10f));
        Vector3 n1View = WorldToViewSpace(n1Dir * 2000f);
        if (n1View.Z > 100f)
        {
            float sx = cx + n1View.X * (vp.Height * 0.6f) / n1View.Z;
            float sy = cy - n1View.Y * (vp.Height * 0.6f) / n1View.Z;
            Color nebCol = (_systemEconomy & 1) == 0 ? C64Palette.Blue : C64Palette.Purple;
            Raylib.DrawCircleGradient((int)sx, (int)sy, vp.Height * 0.55f, C64Palette.WithAlpha(nebCol, 34), new Color(0, 0, 0, 0));
        }
    }

    private void RenderPlayerShipThirdPerson(CommanderState cmd, float cx, float cy, float fov)
    {
        if (IsDying && DeathTimer > DeathHullVisibleSeconds) return;   // blown apart
        if (!_blueprints.TryGetValue(ShipType.CobraMk3, out var cobraBp)) return;

        Quaternion qBank = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _chaseBankRoll)
                         * Quaternion.CreateFromAxisAngle(Vector3.UnitX, _chaseBankPitch);
        Vector3 pSide = Vector3.Transform(Vector3.UnitX, qBank);
        Vector3 pRoof = Vector3.Transform(Vector3.UnitY, qBank);
        Vector3 pNose = Vector3.Transform(Vector3.UnitZ, qBank);

        Vector3 lightDir = SunPos.LengthSquared() > 1f
            ? Vector3.Normalize(SunPos)
            : Vector3.Normalize(new Vector3(0.5f, 0.7f, -0.5f));

        Color hullFill = VisualStyle == GraphicsStyle.Realistic
            ? new Color(82, 124, 152, 255)
            : new Color(74, 150, 178, 255);
        Color hullEdge = C64Palette.Cyan;

        float damageRatio = 1f - Math.Clamp(TotalEnergyFraction, 0f, 1f);
        float hitFlash = Math.Clamp(ShieldHitFlash / 0.35f, 0f, 1f);
        float throttle = Math.Clamp(Speed / MaxPlayerSpeed, 0.14f, 1.0f);

        RenderBlueprintInSpace(
            cobraBp,
            Vector3.Zero,
            pSide, pRoof, pNose,
            hullFill, hullEdge,
            lightDir,
            damageRatio, hitFlash,
            isHostile: false,
            isStation: false,
            drawThruster: Speed > 8f,
            cx, cy, fov,
            thickness: 1.4f,
            throttleScale: throttle);

        if (ShieldHitFlash > 0f && ShadedGraphics)
        {
            Vector3 cp = WorldToViewSpace(Vector3.Zero);
            if (cp.Z > 20f)
            {
                float sx = cx + cp.X * fov / cp.Z;
                float sy = cy - cp.Y * fov / cp.Z;
                float sr = cobraBp.BoundingRadius * fov / cp.Z;
                byte a = (byte)Math.Clamp((int)(ShieldHitFlash * 320f), 0, 130);
                Raylib.DrawCircleLines((int)sx, (int)sy, sr * 1.08f, C64Palette.WithAlpha(C64Palette.Cyan, a));
            }
        }
    }

    private void RenderDockingApproachGuide(
        SpaceEntity station,
        Rectangle vp,
        float cx,
        float cy,
        float fov,
        BitmapFont font)
    {
        float slotZ = GetStationSlotZ(station);
        float sDist = station.Position.Length();

        Vector3 localP = new(
            Vector3.Dot(-station.Position, station.Side),
            Vector3.Dot(-station.Position, station.Roof),
            Vector3.Dot(-station.Position, station.Nose)
        );
        float rollDot = MathF.Abs(Vector3.Dot(Vector3.UnitY, station.Roof));
        bool rollSynced = rollDot >= 0.55f || (MathF.Abs(localP.X) < 34f && MathF.Abs(localP.Y) < 28f);
        bool corridorAligned = localP.Z > slotZ && MathF.Abs(localP.X) < 48f && MathF.Abs(localP.Y) < 40f;
        bool speedSafe = Speed <= 280f;

        // 4 holographic 3D perspective gate frames extending out of the station mail-slot
        float[] gateOffsets = [70f, 195f, 340f, 500f];
        int activePulse = 3 - ((_frameTick / 10) & 3);
        for (int g = 0; g < gateOffsets.Length; g++)
        {
            float zOff = slotZ + gateOffsets[g];
            float halfW = 36f + g * 8f;
            float halfH = 18f + g * 5f;
            Vector3 center = station.Position + station.Nose * zOff;

            Vector3 c0 = WorldToViewSpace(center - station.Side * halfW - station.Roof * halfH);
            Vector3 c1 = WorldToViewSpace(center + station.Side * halfW - station.Roof * halfH);
            Vector3 c2 = WorldToViewSpace(center + station.Side * halfW + station.Roof * halfH);
            Vector3 c3 = WorldToViewSpace(center - station.Side * halfW + station.Roof * halfH);

            bool isPulse = g == activePulse;
            Color gateCol = (corridorAligned && rollSynced && speedSafe)
                ? (isPulse ? C64Palette.LightGreen : C64Palette.WithAlpha(C64Palette.LightGreen, 115))
                : (isPulse ? C64Palette.Cyan : C64Palette.WithAlpha(C64Palette.Cyan, 95));
            float th = isPulse ? 2.2f : 1.3f;

            DrawClipped3DLine(c0, c1, cx, cy, fov, gateCol, th);
            DrawClipped3DLine(c1, c2, cx, cy, fov, gateCol, th);
            DrawClipped3DLine(c2, c3, cx, cy, fov, gateCol, th);
            DrawClipped3DLine(c3, c0, cx, cy, fov, gateCol, th);
        }

        // Slot mouth marker
        Vector3 slotWorld = station.Position + station.Nose * slotZ;
        Vector3 sv = WorldToViewSpace(slotWorld);
        if (sv.Z > 30f)
        {
            float sx = cx + sv.X * fov / sv.Z;
            float sy = cy - sv.Y * fov / sv.Z;
            if (sx > vp.X && sx < vp.X + vp.Width && sy > vp.Y && sy < vp.Y + vp.Height)
            {
                Color mc = (corridorAligned && rollSynced && speedSafe) ? C64Palette.LightGreen : C64Palette.Cyan;
                Raylib.DrawCircleLines((int)sx, (int)sy, 11f, mc);
                font.DrawText("SLOT", sx + 14, sy - 6, 1, mc);
            }
        }

        // Close-range Docking Alignment HUD (< 1200m)
        if (sDist < 1200f && !DockingComputerActive)
        {
            float boxW = 290f;
            float boxH = 66f;
            float bx = vp.X + (vp.Width - boxW) * 0.5f;
            float by = vp.Y + 10f;
            Raylib.DrawRectangle((int)bx, (int)by, (int)boxW, (int)boxH, C64Palette.WithAlpha(C64Palette.Black, 185));
            Raylib.DrawRectangleLines((int)bx, (int)by, (int)boxW, (int)boxH, corridorAligned && rollSynced && speedSafe ? C64Palette.LightGreen : C64Palette.Cyan);

            Vector3 slotWorldPos = station.Position + station.Nose * slotZ;
            string alignCue = localP.Z < slotZ
                ? "FLY TO FRONT SLOT"
                : corridorAligned
                    ? "CORRIDOR: CENTERED"
                    : $"ALIGN: {(MathF.Abs(slotWorldPos.X) >= MathF.Abs(slotWorldPos.Y) ? (slotWorldPos.X > 0 ? "STEER RIGHT" : "STEER LEFT") : (slotWorldPos.Y > 0 ? "PITCH UP" : "PITCH DOWN"))}";
            font.DrawTextCentered(alignCue, bx + boxW * 0.5f, by + 6f, 1, corridorAligned ? C64Palette.LightGreen : C64Palette.Yellow);

            string rollCue = rollSynced ? "ROLL SYNC: OK" : "MATCH STATION ROLL [A/D]";
            font.DrawTextCentered(rollCue, bx + boxW * 0.5f, by + 22f, 1, rollSynced ? C64Palette.LightGreen : C64Palette.Yellow);

            string spdCue = $"SPD {(int)Speed} ({(speedSafe ? "SAFE" : "SLOW < 280")}) | SLOT {(int)MathF.Max(0f, sDist - slotZ)}M";
            font.DrawTextCentered(spdCue, bx + boxW * 0.5f, by + 38f, 1, speedSafe ? C64Palette.Cyan : C64Palette.LightRed);

            // Live mini rotating station-slot roll bar
            float rollAngle = ComputeStationRollError(station);
            float barCx = bx + boxW * 0.5f;
            float barCy = by + 56f;
            float dx = MathF.Cos(rollAngle) * 18f;
            float dy = MathF.Sin(rollAngle) * 18f;
            Raylib.DrawLineEx(new Vector2(barCx - 18f, barCy), new Vector2(barCx + 18f, barCy), 1.0f, C64Palette.DarkGrey);
            Raylib.DrawLineEx(new Vector2(barCx - dx, barCy - dy), new Vector2(barCx + dx, barCy + dy), 2.2f, rollSynced ? C64Palette.LightGreen : C64Palette.Yellow);
        }
    }

    private void RenderDockingBayOverlay(Rectangle vp, float cx, float cy, BitmapFont font)
    {
        float progress = 1f - Math.Clamp(DockingSequenceTimer / DockingSequenceDuration, 0f, 1f);
        float maxW = vp.Width * 0.72f;
        float maxH = vp.Height * 0.68f;
        bool realTunnel = ShadedGraphics && CameraInsideDockingSlot;
        for (int r = 0; r < (realTunnel ? 0 : 6); r++)
        {
            float t = ((r / 6f) + progress * 2.2f) % 1f;
            float scale = 0.08f + t * t * 0.92f;
            float rw = maxW * scale;
            float rh = maxH * scale * 0.52f;
            byte a = (byte)Math.Clamp((int)(t * 210f), 20, 210);
            Color rc = (r & 1) == 0 ? C64Palette.WithAlpha(C64Palette.Cyan, a) : C64Palette.WithAlpha(C64Palette.LightGreen, a);
            Raylib.DrawRectangleLinesEx(new Rectangle(cx - rw * 0.5f, cy - rh * 0.5f, rw, rh), 2.2f, rc);
        }

        Raylib.DrawRectangle((int)(cx - 185f), (int)(vp.Y + vp.Height - 54f), 370, 36, C64Palette.WithAlpha(C64Palette.Black, 200));
        Raylib.DrawRectangleLines((int)(cx - 185f), (int)(vp.Y + vp.Height - 54f), 370, 36, C64Palette.LightGreen);
        font.DrawTextCentered("DOCKING CLAMPS ENGAGED - PRESSURIZING BAY", cx, vp.Y + vp.Height - 45f, 1, C64Palette.LightGreen);
        Raylib.DrawRectangle((int)(cx - 150f), (int)(vp.Y + vp.Height - 28f), (int)(300f * progress), 5, C64Palette.Cyan);
    }

    private void RenderBlueprintInSpace(
        ShipBlueprint bp,
        Vector3 pos,
        Vector3 side,
        Vector3 roof,
        Vector3 nose,
        Color fillColor,
        Color edgeColor,
        Vector3 lightDir,
        float damageRatio,
        float hitFlash,
        bool isHostile,
        bool isStation,
        bool drawThruster,
        float cx,
        float cy,
        float fov,
        float thickness,
        float throttleScale = 1.0f,
        bool isCloaked = false)
    {
        bool cloakGhostFrame = isCloaked && ((_frameTick / 4) % 4 != 0);
        // Wireframe ship models: classic vector hulls (hidden-line by back-face) even when the rest of space is shaded
        bool shadedHull = ShadedGraphics && !HullRemaster.WireframeShips;
        GraphicsStyle hullStyle = HullRemaster.WireframeShips ? GraphicsStyle.Wireframe : VisualStyle;
        if (cloakGhostFrame && _frameTick % 12 < 6)
        {
            edgeColor = C64Palette.WithAlpha(C64Palette.Cyan, 75);
        }
        Vector3 camOffset = IsThirdPerson ? GetThirdPersonCameraOffset() : Vector3.Zero;
        bool[] visibleFaces = ComputeVisibleFaces(bp, pos - camOffset, side, roof, nose);
        bool hasFaces = bp.Faces.Length > 0;

        Span<Vector3> viewVerts = bp.Vertices.Length <= 64
            ? stackalloc Vector3[bp.Vertices.Length]
            : new Vector3[bp.Vertices.Length];

        for (int v = 0; v < bp.Vertices.Length; v++)
        {
            Vector3 lv = bp.Vertices[v].Position;
            Vector3 worldV = pos + side * lv.X + roof * lv.Y + nose * lv.Z;
            viewVerts[v] = WorldToViewSpace(worldV);
        }

        Vector3 centerView = WorldToViewSpace(pos);
        Vector3 noseView = Vector3.Normalize(WorldDirToViewSpace(nose));
        bool rearVisible = IsRearPropulsionVisible(noseView);
        float engineShift = shadedHull && _shaders?.IsReady == true ? HullRemaster.Get(bp.Type)?.EngineZShift ?? 0f : 0f;

        // When ship approaches head-on (!rearVisible), draw trailing wake before hull so nose occludes nozzles
        if (drawThruster && !rearVisible && bp.EngineMounts.Length > 0)
        {
            RenderEnginePlumesStatic(bp, pos, side, roof, nose, isHostile, cx, cy, fov, VisualStyle, _frameTick, inViewSpaceAlready: false, this, throttleScale, engineShift);
        }

        // Remastered high-polygon hull (render-only) when enabled and shaders are available
        DetailMesh? detail = shadedHull && _shaders?.IsReady == true ? HullRemaster.Get(bp.Type) : null;

        // Shaded 3D hull faces (skipped on cloaked shimmer frames)
        if (shadedHull && hasFaces && !cloakGhostFrame)
        {
            if (detail != null)
            {
                var (baseCol, accentCol, emissiveCol, matType) = GetShipMaterial(bp.Type, isHostile, VisualStyle);
                Vector3 sunView = Vector3.Normalize(WorldDirToViewSpace(lightDir));
                Vector3 viewDir = centerView.LengthSquared() > 1f ? Vector3.Normalize(-centerView) : -Vector3.UnitZ;
                _shaders!.BeginShipMaterial(sunView, viewDir, baseCol, accentCol, emissiveCol, matType, damageRatio, hitFlash, _simTime, VisualStyle);
                RenderDetailMesh(detail, centerView, WorldDirToViewSpace(side), WorldDirToViewSpace(roof), WorldDirToViewSpace(nose),
                    cx, cy, fov, _shaders, (int)bp.Type * 13f);
                _shaders.EndShipMaterial();
            }
            else if (_shaders?.IsReady == true)
            {
                var (baseCol, accentCol, emissiveCol, matType) = GetShipMaterial(bp.Type, isHostile, VisualStyle);
                Vector3 sunView = Vector3.Normalize(WorldDirToViewSpace(lightDir));
                Vector3 viewDir = centerView.LengthSquared() > 1f ? Vector3.Normalize(-centerView) : -Vector3.UnitZ;

                _shaders.BeginShipMaterial(sunView, viewDir, baseCol, accentCol, emissiveCol, matType, damageRatio, hitFlash, _simTime, VisualStyle);
                for (int f = 0; f < bp.Faces.Length; f++)
                {
                    if (!visibleFaces[f]) continue;
                    int[] loop = bp.FacePolygons[f];
                    if (loop.Length < 3) continue;

                    Vector3 n = bp.Faces[f].Normal;
                    Vector3 worldN = Vector3.Normalize(side * n.X + roof * n.Y + nose * n.Z);
                    Vector3 normalView = Vector3.Normalize(WorldDirToViewSpace(worldN));
                    DrawClippedTexturedPolygon(viewVerts, loop, bp.FaceUVs[f], cx, cy, fov, _shaders, normalView, f + (int)bp.Type * 13f);
                }
                _shaders.EndShipMaterial();
            }
            else
            {
                for (int f = 0; f < bp.Faces.Length; f++)
                {
                    if (!visibleFaces[f]) continue;
                    int[] loop = bp.FacePolygons[f];
                    if (loop.Length < 3) continue;

                    Vector3 n = bp.Faces[f].Normal;
                    Vector3 worldN = Vector3.Normalize(side * n.X + roof * n.Y + nose * n.Z);
                    float ndotl = Math.Clamp(Vector3.Dot(worldN, lightDir), 0f, 1f);
                    float shade = hitFlash > 0.05f ? 1.0f : (0.24f + 0.76f * ndotl);

                    Color shaded = ScaleColor(fillColor, shade);
                    DrawClippedFacePolygon(viewVerts, loop, cx, cy, fov, shaded);
                }
            }

            // Docking bay portal recess + approach guidance lights (Coriolis / Dodo Face 0)
            if (isStation && visibleFaces[0] && bp.FaceInsetQuads[0].Length >= 3)
            {
                Color portalCol = new(4, 8, 16, 255);
                DrawClippedFacePolygon(viewVerts, bp.FaceInsetQuads[0], cx, cy, fov, portalCol);
                RenderStationSlotBeacons(viewVerts, bp.FaceInsetQuads[0], cx, cy, fov, _frameTick);
            }
        }

        // Edge highlights: subtle aerospace bevel in Realistic, crisp glow in Vibrant, pure vector in Wireframe.
        // Remastered hulls carry their own geometric bevels, so Realistic skips the line overlay (except cloak shimmer).
        if (detail != null && hullStyle == GraphicsStyle.Realistic && !cloakGhostFrame)
        {
        }
        else if (hullStyle == GraphicsStyle.Realistic)
        {
            Color bevel = isStation
                ? new Color((byte)165, (byte)180, (byte)200, (byte)48)
                : C64Palette.WithAlpha(edgeColor, 85);
            for (int e = 0; e < bp.Edges.Length; e++)
            {
                var edge = bp.Edges[e];
                if (hasFaces)
                {
                    bool f1Vis = edge.Face1 == 15 || (edge.Face1 < visibleFaces.Length && visibleFaces[edge.Face1]);
                    bool f2Vis = edge.Face2 == 15 || (edge.Face2 < visibleFaces.Length && visibleFaces[edge.Face2]);
                    if (!f1Vis && !f2Vis) continue;
                }
                DrawClipped3DLine(viewVerts[edge.Vertex1], viewVerts[edge.Vertex2], cx, cy, fov, bevel, 1.0f);
            }
        }
        else
        {
            Color glowEdge = C64Palette.WithAlpha(edgeColor, 70);
            for (int e = 0; e < bp.Edges.Length; e++)
            {
                var edge = bp.Edges[e];
                if (hasFaces)
                {
                    bool f1Vis = edge.Face1 == 15 || (edge.Face1 < visibleFaces.Length && visibleFaces[edge.Face1]);
                    bool f2Vis = edge.Face2 == 15 || (edge.Face2 < visibleFaces.Length && visibleFaces[edge.Face2]);
                    if (!f1Vis && !f2Vis) continue;
                }

                if (ShadedGraphics)
                    DrawClipped3DLine(viewVerts[edge.Vertex1], viewVerts[edge.Vertex2], cx, cy, fov, glowEdge, thickness + 2.2f);
                DrawClipped3DLine(viewVerts[edge.Vertex1], viewVerts[edge.Vertex2], cx, cy, fov, edgeColor, thickness);
            }
        }

        // Glowing engine nozzles on the rear hull: always lit (idle glow when not thrusting)
        if (shadedHull && rearVisible && !cloakGhostFrame && bp.EngineMounts.Length > 0)
        {
            RenderEngineNozzlesStatic(bp, pos, side, roof, nose, isHostile, cx, cy, fov, _frameTick, inViewSpaceAlready: false, this,
                drawThruster ? Math.Max(0.55f, throttleScale) : 0.35f, engineShift);
        }

        // When rear/side of ship is visible, draw volumetric plasma cones AFTER hull so propulsion blazes clearly!
        if (drawThruster && rearVisible && bp.EngineMounts.Length > 0)
        {
            RenderEnginePlumesStatic(bp, pos, side, roof, nose, isHostile, cx, cy, fov, VisualStyle, _frameTick, inViewSpaceAlready: false, this, throttleScale, engineShift);
        }

        // Aviation wingtip navigation strobe lights
        if (ShadedGraphics && (bp.PortWingtip.HasValue || bp.StarboardWingtip.HasValue))
        {
            RenderWingtipNavLightsStatic(bp, pos, side, roof, nose, cx, cy, fov, _frameTick, inViewSpaceAlready: false, this);
        }
    }

    public static void RenderBlueprintPreview(
        ShipBlueprint bp,
        Rectangle viewport,
        float yaw,
        float pitch,
        float distance,
        bool backfaceCull,
        Color color,
        GraphicsStyle style = GraphicsStyle.Realistic,
        SpaceShaders? shaders = null,
        float time = 0f)
    {
        if (HullRemaster.WireframeShips) style = GraphicsStyle.Wireframe;   // the ship-model option applies to previews too
        bool shaded = style != GraphicsStyle.Wireframe;
        float cx = viewport.X + viewport.Width * 0.5f;
        float cy = viewport.Y + viewport.Height * 0.5f;
        float fov = viewport.Height * 1.15f;

        Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)
                     * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);

        Vector3 side = Vector3.Transform(Vector3.UnitX, q);
        Vector3 roof = Vector3.Transform(Vector3.UnitY, q);
        Vector3 nose = Vector3.Transform(Vector3.UnitZ, q);
        Vector3 pos = new(0f, 0f, distance);

        bool[] visibleFaces = backfaceCull
            ? ComputeVisibleFaces(bp, pos, side, roof, nose)
            : [];

        Span<Vector3> verts = bp.Vertices.Length <= 64
            ? stackalloc Vector3[bp.Vertices.Length]
            : new Vector3[bp.Vertices.Length];

        for (int v = 0; v < bp.Vertices.Length; v++)
        {
            Vector3 lv = bp.Vertices[v].Position;
            verts[v] = pos + side * lv.X + roof * lv.Y + nose * lv.Z;
        }

        int frameTick = (int)(time * 60f);
        bool isStation = ShipBlueprintLoader.IsStationType(bp.Type);
        bool rearVisible = IsRearPropulsionVisible(Vector3.Normalize(nose));
        float previewShift = shaded && shaders?.IsReady == true ? HullRemaster.Get(bp.Type)?.EngineZShift ?? 0f : 0f;

        if (shaded && !rearVisible && bp.EngineMounts.Length > 0)
        {
            RenderEnginePlumesStatic(bp, pos, side, roof, nose, false, cx, cy, fov, style, frameTick, inViewSpaceAlready: true, null, 1f, previewShift);
        }

        if (shaded && backfaceCull && bp.Faces.Length > 0)
        {
            Vector3 lightDir = Vector3.Normalize(new Vector3(0.55f, 0.72f, -0.45f));

            DetailMesh? previewDetail = shaders?.IsReady == true ? HullRemaster.Get(bp.Type) : null;
            if (previewDetail != null)
            {
                var (baseCol, accentCol, emissiveCol, matType) = GetShipMaterial(bp.Type, false, style);
                shaders!.BeginShipMaterial(lightDir, -Vector3.UnitZ, baseCol, accentCol, emissiveCol, matType, 0f, 0f, time, style);
                RenderDetailMesh(previewDetail, pos, side, roof, nose, cx, cy, fov, shaders, (int)bp.Type * 13f);
                shaders.EndShipMaterial();
            }
            else if (shaders?.IsReady == true)
            {
                var (baseCol, accentCol, emissiveCol, matType) = GetShipMaterial(bp.Type, false, style);
                shaders.BeginShipMaterial(lightDir, -Vector3.UnitZ, baseCol, accentCol, emissiveCol, matType, 0f, 0f, time, style);
                for (int f = 0; f < bp.Faces.Length; f++)
                {
                    if (!visibleFaces[f]) continue;
                    int[] loop = bp.FacePolygons[f];
                    if (loop.Length < 3) continue;

                    Vector3 n = bp.Faces[f].Normal;
                    Vector3 worldN = Vector3.Normalize(side * n.X + roof * n.Y + nose * n.Z);
                    DrawClippedTexturedPolygon(verts, loop, bp.FaceUVs[f], cx, cy, fov, shaders, worldN, f + (int)bp.Type * 13f);
                }
                shaders.EndShipMaterial();
            }
            else
            {
                Color baseHull = GetHullFillColorByType(bp.Type);
                for (int f = 0; f < bp.Faces.Length; f++)
                {
                    if (!visibleFaces[f]) continue;
                    int[] loop = bp.FacePolygons[f];
                    if (loop.Length < 3) continue;

                    Vector3 n = bp.Faces[f].Normal;
                    Vector3 worldN = Vector3.Normalize(side * n.X + roof * n.Y + nose * n.Z);
                    float ndotl = Math.Clamp(Vector3.Dot(worldN, lightDir), 0f, 1f);
                    Color shadedCol = ScaleColor(baseHull, 0.25f + 0.75f * ndotl);
                    DrawClippedFacePolygon(verts, loop, cx, cy, fov, shadedCol);
                }
            }

            if (isStation && visibleFaces[0] && bp.FaceInsetQuads[0].Length >= 3)
            {
                DrawClippedFacePolygon(verts, bp.FaceInsetQuads[0], cx, cy, fov, new Color(4, 8, 16, 255));
                RenderStationSlotBeacons(verts, bp.FaceInsetQuads[0], cx, cy, fov, frameTick);
            }
        }

        bool previewRemastered = shaded && backfaceCull && shaders?.IsReady == true && HullRemaster.Get(bp.Type) != null;
        if (previewRemastered && style == GraphicsStyle.Realistic)
        {
        }
        else if (style == GraphicsStyle.Realistic && backfaceCull)
        {
            Color bevel = C64Palette.WithAlpha(color, 90);
            for (int e = 0; e < bp.Edges.Length; e++)
            {
                var edge = bp.Edges[e];
                if (visibleFaces.Length > 0)
                {
                    bool f1Vis = edge.Face1 == 15 || (edge.Face1 < visibleFaces.Length && visibleFaces[edge.Face1]);
                    bool f2Vis = edge.Face2 == 15 || (edge.Face2 < visibleFaces.Length && visibleFaces[edge.Face2]);
                    if (!f1Vis && !f2Vis) continue;
                }
                DrawClipped3DLine(verts[edge.Vertex1], verts[edge.Vertex2], cx, cy, fov, bevel, 1.1f);
            }
        }
        else
        {
            Color glow = C64Palette.WithAlpha(color, 75);
            for (int e = 0; e < bp.Edges.Length; e++)
            {
                var edge = bp.Edges[e];
                if (backfaceCull && visibleFaces.Length > 0)
                {
                    bool f1Vis = edge.Face1 == 15 || (edge.Face1 < visibleFaces.Length && visibleFaces[edge.Face1]);
                    bool f2Vis = edge.Face2 == 15 || (edge.Face2 < visibleFaces.Length && visibleFaces[edge.Face2]);
                    if (!f1Vis && !f2Vis) continue;
                }

                if (shaded)
                    DrawClipped3DLine(verts[edge.Vertex1], verts[edge.Vertex2], cx, cy, fov, glow, 4.0f);
                DrawClipped3DLine(verts[edge.Vertex1], verts[edge.Vertex2], cx, cy, fov, color, 2.0f);
            }
        }

        if (shaded && rearVisible && bp.EngineMounts.Length > 0)
        {
            RenderEngineNozzlesStatic(bp, pos, side, roof, nose, false, cx, cy, fov, frameTick, inViewSpaceAlready: true, null, 1f, previewShift);
            RenderEnginePlumesStatic(bp, pos, side, roof, nose, false, cx, cy, fov, style, frameTick, inViewSpaceAlready: true, null, 1f, previewShift);
        }

        if (shaded && (bp.PortWingtip.HasValue || bp.StarboardWingtip.HasValue))
        {
            RenderWingtipNavLightsStatic(bp, pos, side, roof, nose, cx, cy, fov, frameTick, inViewSpaceAlready: true, null);
        }
    }

    public static bool IsRearPropulsionVisible(Vector3 noseView) => noseView.Z > -0.25f;

    private static Vector3[] _dmView = new Vector3[256];
    private static float[] _dmKeys = new float[512];
    private static int[] _dmOrder = new int[512];

    /// <summary>
    /// Draws a Remastered hull: transforms its vertices with a view-space basis (origin + local axes), culls
    /// back-facing polygons, sorts the rest back-to-front (painter's algorithm - the detail parts are not convex)
    /// and submits them in one batched draw with near-plane clipping and perspective-correct UVs.
    /// </summary>
    private static void RenderDetailMesh(DetailMesh m, Vector3 origin, Vector3 ax, Vector3 ay, Vector3 az,
        float cx, float cy, float fov, SpaceShaders shaders, float shipSeed)
    {
        if (_dmView.Length < m.Verts.Length) _dmView = new Vector3[m.Verts.Length * 2];
        if (_dmKeys.Length < m.PolyCount) { _dmKeys = new float[m.PolyCount * 2]; _dmOrder = new int[m.PolyCount * 2]; }

        for (int i = 0; i < m.Verts.Length; i++)
        {
            Vector3 p = m.Verts[i];
            _dmView[i] = origin + ax * p.X + ay * p.Y + az * p.Z;
        }

        int visible = 0;
        for (int f = 0; f < m.PolyCount; f++)
        {
            Vector3 c = m.Centers[f];
            Vector3 cView = origin + ax * c.X + ay * c.Y + az * c.Z;
            Vector3 n = m.Normals[f];
            Vector3 nView = ax * n.X + ay * n.Y + az * n.Z;
            if (Vector3.Dot(nView, cView) >= 0f) continue;   // facing away from the camera
            _dmKeys[visible] = -cView.Z;                       // far first
            _dmOrder[visible] = f;
            visible++;
        }
        if (visible == 0) return;
        Array.Sort(_dmKeys, _dmOrder, 0, visible);

        shaders.BeginShipMeshBatch(shipSeed);
        const float zNear = 12f;
        Span<Vector3> clip = stackalloc Vector3[32];
        Span<Vector2> clipUV = stackalloc Vector2[32];
        Span<Vector2> scr = stackalloc Vector2[32];
        Span<float> dep = stackalloc float[32];
        for (int o = 0; o < visible; o++)
        {
            int f = _dmOrder[o];
            int[] loop = m.Polys[f];
            Vector2[] uv = m.UVs[f];
            int cnt = 0;
            for (int i = 0; i < loop.Length && cnt < 30; i++)
            {
                int j = (i + 1) % loop.Length;
                Vector3 a = _dmView[loop[i]], b = _dmView[loop[j]];
                bool aIn = a.Z >= zNear, bIn = b.Z >= zNear;
                if (aIn) { clip[cnt] = a; clipUV[cnt] = uv[i]; cnt++; }
                if (aIn != bIn)
                {
                    float t = (zNear - a.Z) / (b.Z - a.Z);
                    clip[cnt] = Vector3.Lerp(a, b, t);
                    clipUV[cnt] = Vector2.Lerp(uv[i], uv[j], t);
                    cnt++;
                }
            }
            if (cnt < 3) continue;
            for (int i = 0; i < cnt; i++)
            {
                scr[i] = new Vector2(cx + clip[i].X * fov / clip[i].Z, cy - clip[i].Y * fov / clip[i].Z);
                dep[i] = clip[i].Z;
            }
            Vector3 nn = m.Normals[f];
            Vector3 nv = Vector3.Normalize(ax * nn.X + ay * nn.Y + az * nn.Z);
            shaders.AddShipMeshPolygon(scr[..cnt], clipUV[..cnt], dep[..cnt], nv, (byte)m.Surfaces[f]);
        }
        shaders.EndShipMeshBatch();
    }

    private static void DrawTriangleSafe(Vector2 a, Vector2 b, Vector2 c, Color col)
    {
        float cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (cross > 0f)
            Raylib.DrawTriangle(a, c, b, col);
        else
            Raylib.DrawTriangle(a, b, c, col);
    }

    private static void RenderEnginePlumesStatic(
        ShipBlueprint bp,
        Vector3 pos,
        Vector3 side,
        Vector3 roof,
        Vector3 nose,
        bool isHostile,
        float cx,
        float cy,
        float fov,
        GraphicsStyle style,
        int frameTick,
        bool inViewSpaceAlready,
        SpaceWorld? world,
        float throttleScale = 1.0f,
        float mountZShift = 0f)
    {
        Color jetCol = GetExhaustColor(bp.Type, isHostile);

        float flicker = 0.86f + MathF.Sin(frameTick * 0.85f) * 0.14f + (frameTick % 3) * 0.06f;
        float plumeLen = Math.Clamp(bp.MaxSpeed * 2.2f * throttleScale, 20f, MathF.Max(28f, MathF.Min(118f, bp.BoundingRadius * 1.3f))) * flicker;

        foreach (var mount in bp.EngineMounts)
        {
            Vector3 worldMount = pos + side * mount.X + roof * mount.Y + nose * (mount.Z + mountZShift);
            Vector3 worldTip = worldMount - nose * plumeLen;
            Vector3 engView = inViewSpaceAlready ? worldMount : world!.WorldToViewSpace(worldMount);
            Vector3 tipView = inViewSpaceAlready ? worldTip : world!.WorldToViewSpace(worldTip);

            if (engView.Z <= 14f) continue;

            // Clip tip against near plane if needed
            if (tipView.Z < 14f)
            {
                float t = (14f - engView.Z) / (tipView.Z - engView.Z);
                tipView = Vector3.Lerp(engView, tipView, Math.Clamp(t, 0f, 1f));
            }

            Vector2 base2D = new(cx + engView.X * fov / engView.Z, cy - engView.Y * fov / engView.Z);
            Vector2 tip2D = new(cx + tipView.X * fov / tipView.Z, cy - tipView.Y * fov / tipView.Z);

            float nozzleR = Math.Clamp(Math.Clamp(bp.BoundingRadius * 0.04f, 1.8f, 5f) * fov / engView.Z, 1.5f, 7f) * flicker;
            Vector2 axis = tip2D - base2D;
            float axisLen = axis.Length();

            if (axisLen > 3f)
            {
                Vector2 dir = axis / axisLen;
                Vector2 perp = new(-dir.Y, dir.X);

                // 3-layer tapered plasma cone (outer sheath, inner ion core, hot white spear)
                DrawTriangleSafe(base2D + perp * (nozzleR * 1.15f), base2D - perp * (nozzleR * 1.15f), tip2D,
                    C64Palette.WithAlpha(jetCol, style == GraphicsStyle.Realistic ? (byte)85 : (byte)110));
                DrawTriangleSafe(base2D + perp * (nozzleR * 0.65f), base2D - perp * (nozzleR * 0.65f), Vector2.Lerp(base2D, tip2D, 0.78f),
                    C64Palette.WithAlpha(jetCol, 185));
                DrawTriangleSafe(base2D + perp * (nozzleR * 0.30f), base2D - perp * (nozzleR * 0.30f), Vector2.Lerp(base2D, tip2D, 0.52f),
                    C64Palette.WithAlpha(C64Palette.White, 235));

                // Mach shock diamonds along exhaust plume
                for (int d = 1; d <= 2; d++)
                {
                    Vector2 dp = Vector2.Lerp(base2D, tip2D, d * 0.28f);
                    float dr = nozzleR * (0.48f - d * 0.12f);
                    Raylib.DrawCircle((int)dp.X, (int)dp.Y, dr, C64Palette.WithAlpha(C64Palette.White, 175));
                }
            }

            // Radial nozzle plasma bloom
            Raylib.DrawCircleGradient((int)base2D.X, (int)base2D.Y, nozzleR * 1.8f,
                C64Palette.WithAlpha(jetCol, style == GraphicsStyle.Realistic ? (byte)95 : (byte)120), new Color(0, 0, 0, 0));
            Raylib.DrawCircle((int)base2D.X, (int)base2D.Y, nozzleR * 0.4f, C64Palette.White);
        }
    }

    /// <summary>
    /// Exhaust colour by ship family: electric blue for military/Imperial/liners, hot orange-red for pirates,
    /// amber for haulers, crimson for Section Omega, green for Thargoids, gold for the Syndicate.
    /// </summary>
    public static Color GetExhaustColor(ShipType type, bool isHostile) => type switch
    {
        ShipType.Thargoid or ShipType.Thargon => new Color(90, 255, 120, 255),
        ShipType.OmegaWraith or ShipType.Cougar => new Color(255, 40, 70, 255),
        ShipType.VaultBarge => new Color(255, 180, 60, 255),
        ShipType.Missile => new Color(255, 200, 90, 255),
        ShipType.Viper or ShipType.FederalCorvette or ShipType.Lancer or ShipType.ImperialCourier or ShipType.ImperialClipper
            or ShipType.MantaLiner or ShipType.EagleMk2 => new Color(70, 170, 255, 255),
        _ when isHostile => new Color(255, 100, 35, 255),
        ShipType.Sidewinder or ShipType.Mamba or ShipType.Krait or ShipType.Adder or ShipType.Gecko or ShipType.Worm
            or ShipType.CobraMk3Pirate or ShipType.PythonPirate or ShipType.FerDeLance or ShipType.Vulture or ShipType.KraitMk2
            or ShipType.WaspInterceptor or ShipType.CorsairGunship or ShipType.Constrictor => new Color(255, 100, 35, 255),
        ShipType.MuleFreighter or ShipType.Boa or ShipType.Python or ShipType.Anaconda or ShipType.Transporter
            or ShipType.Shuttle => new Color(255, 205, 80, 255),
        _ => new Color(90, 220, 255, 255)
    };

    private static Color MixColor(Color a, Color b, float t, byte alpha) => new(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), alpha);

    /// <summary>
    /// Draws each engine as a projected nozzle disc on the rear hull: dark housing rim, coloured plasma ring,
    /// white-hot core and a soft bloom, so exhausts read as glowing engines rather than more hull plating.
    /// </summary>
    private static void RenderEngineNozzlesStatic(
        ShipBlueprint bp, Vector3 pos, Vector3 side, Vector3 roof, Vector3 nose, bool isHostile,
        float cx, float cy, float fov, int frameTick, bool inViewSpaceAlready, SpaceWorld? world, float intensity, float mountZShift = 0f)
    {
        Color col = GetExhaustColor(bp.Type, isHostile);
        // Alien hulls have no mechanical nozzles: just the plume glow
        if (bp.Type is ShipType.Thargoid or ShipType.Thargon) return;
        float rLocal = Math.Clamp(bp.BoundingRadius * 0.04f, 1.8f, 5f);
        if (bp.EngineMounts.Length > 2) rLocal *= 0.8f;
        float pulse = 0.9f + 0.1f * MathF.Sin(frameTick * 0.31f + bp.BoundingRadius);
        float k = Math.Clamp(intensity * pulse, 0f, 1f);
        const int Segs = 14;
        Span<Vector2> ring = stackalloc Vector2[Segs];

        foreach (var mount in bp.EngineMounts)
        {
            Vector3 c3 = pos + side * mount.X + roof * mount.Y + nose * (mount.Z + mountZShift + (mountZShift < 0f ? 0f : 1.5f));
            Vector3 cView = inViewSpaceAlready ? c3 : world!.WorldToViewSpace(c3);
            if (cView.Z <= 20f) continue;

            // Only draw when we are looking at the back of the nozzle
            Vector3 rearView = inViewSpaceAlready ? -nose : world!.WorldDirToViewSpace(-nose);
            float facing = Vector3.Dot(Vector3.Normalize(rearView), Vector3.Normalize(-cView));
            if (facing < 0.02f) continue;

            Vector2 center = new(cx + cView.X * fov / cView.Z, cy - cView.Y * fov / cView.Z);
            void Disc(float scale, Color fill, Span<Vector2> pts)
            {
                for (int i = 0; i < Segs; i++)
                {
                    float a = i * MathF.Tau / Segs;
                    Vector3 p = c3 + (side * MathF.Cos(a) + roof * MathF.Sin(a)) * (rLocal * scale);
                    Vector3 pv = inViewSpaceAlready ? p : world!.WorldToViewSpace(p);
                    if (pv.Z <= 14f) pv.Z = 14f;
                    pts[i] = new Vector2(cx + pv.X * fov / pv.Z, cy - pv.Y * fov / pv.Z);
                }
                for (int i = 0; i < Segs; i++)
                    DrawTriangleSafe(center, pts[i], pts[(i + 1) % Segs], fill);
            }

            byte fa = (byte)(255 * Math.Clamp(facing * 1.6f, 0.35f, 1f));
            Disc(1.15f, new Color((byte)28, (byte)30, (byte)36, fa), ring);                              // housing rim
            Disc(1.00f, MixColor(new Color(20, 20, 24, 255), col, 0.35f + 0.65f * k, fa), ring);         // plasma ring
            Disc(0.62f, MixColor(col, C64Palette.White, 0.25f + 0.35f * k, fa), ring);                   // hot inner
            Disc(0.30f, MixColor(col, C64Palette.White, 0.75f + 0.25f * k, fa), ring);                   // white core

            float pr = MathF.Max(2f, (ring[0] - center).Length() / 0.30f);
            Raylib.DrawCircleGradient((int)center.X, (int)center.Y, pr * (1.3f + 0.4f * k),
                C64Palette.WithAlpha(col, (byte)(45 + 60 * k)), new Color(0, 0, 0, 0));
        }
    }

    private static void RenderWingtipNavLightsStatic(
        ShipBlueprint bp,
        Vector3 pos,
        Vector3 side,
        Vector3 roof,
        Vector3 nose,
        float cx,
        float cy,
        float fov,
        int frameTick,
        bool inViewSpaceAlready,
        SpaceWorld? world)
    {
        bool strobeOn = (frameTick % 48) < 12;
        void DrawStrobe(Vector3? localPos, Color col)
        {
            if (!localPos.HasValue) return;
            Vector3 wp = pos + side * localPos.Value.X + roof * localPos.Value.Y + nose * localPos.Value.Z;
            Vector3 vp = inViewSpaceAlready ? wp : world!.WorldToViewSpace(wp);
            if (vp.Z <= 20f || vp.Z > 3600f) return;

            float sx = cx + vp.X * fov / vp.Z;
            float sy = cy - vp.Y * fov / vp.Z;
            float r = Math.Clamp(600f / vp.Z, 1.8f, 4.5f) * (strobeOn ? 1.45f : 0.8f);
            byte alpha = strobeOn ? (byte)220 : (byte)110;
            Raylib.DrawCircle((int)sx, (int)sy, r * 1.9f, C64Palette.WithAlpha(col, (byte)(alpha / 2)));
            Raylib.DrawCircle((int)sx, (int)sy, r * 0.7f, strobeOn ? C64Palette.White : col);
        }

        DrawStrobe(bp.PortWingtip, new Color(255, 65, 65, 255));
        DrawStrobe(bp.StarboardWingtip, new Color(70, 255, 115, 255));
    }

    private static void RenderStationSlotBeacons(
        Span<Vector3> viewVerts,
        int[] quadLoop,
        float cx,
        float cy,
        float fov,
        int frameTick)
    {
        bool pulse = (frameTick % 30) < 15;
        Color col = pulse ? C64Palette.LightGreen : C64Palette.Cyan;
        for (int i = 0; i < quadLoop.Length; i++)
        {
            Vector3 vp = viewVerts[quadLoop[i]];
            if (vp.Z <= 20f) continue;
            float sx = cx + vp.X * fov / vp.Z;
            float sy = cy - vp.Y * fov / vp.Z;
            float r = Math.Clamp(1200f / vp.Z, 2f, 5.5f);
            Raylib.DrawCircle((int)sx, (int)sy, r * 1.8f, C64Palette.WithAlpha(col, 95));
            Raylib.DrawCircle((int)sx, (int)sy, r * 0.7f, C64Palette.White);
        }
    }

    private static (Vector3 baseCol, Vector3 accentCol, Vector3 emissiveCol, int matType) GetShipMaterial(
        ShipType type,
        bool isHostile,
        GraphicsStyle style)
    {
        bool real = style == GraphicsStyle.Realistic;

        if (type == ShipType.Coriolis)
            return (
                real ? new Vector3(0.46f, 0.49f, 0.54f) : new Vector3(0.36f, 0.44f, 0.58f),
                real ? new Vector3(0.76f, 0.78f, 0.80f) : new Vector3(0.45f, 0.85f, 0.95f),
                new Vector3(0.62f, 0.92f, 1.00f),
                1);

        if (type == ShipType.Dodo)
            return (
                real ? new Vector3(0.44f, 0.50f, 0.58f) : new Vector3(0.34f, 0.48f, 0.66f),
                new Vector3(0.78f, 0.84f, 0.92f),
                new Vector3(0.50f, 0.94f, 1.00f),
                1);

        if (type == ShipType.Orbis)
            return (
                real ? new Vector3(0.56f, 0.55f, 0.51f) : new Vector3(0.48f, 0.52f, 0.54f),
                new Vector3(0.84f, 0.78f, 0.58f),
                new Vector3(0.55f, 0.96f, 0.86f),
                1);

        if (type == ShipType.Ocellus)
            return (
                real ? new Vector3(0.38f, 0.46f, 0.58f) : new Vector3(0.30f, 0.46f, 0.72f),
                new Vector3(0.82f, 0.88f, 0.96f),
                new Vector3(0.65f, 0.95f, 1.00f),
                1);

        if (type == ShipType.HexagonOutpost)
            return (
                real ? new Vector3(0.47f, 0.43f, 0.38f) : new Vector3(0.48f, 0.40f, 0.32f),
                new Vector3(0.78f, 0.62f, 0.36f),
                new Vector3(1.00f, 0.76f, 0.32f),
                1);

        if (type == ShipType.Bastion)
            return (
                real ? new Vector3(0.34f, 0.35f, 0.39f) : new Vector3(0.32f, 0.30f, 0.38f),
                new Vector3(0.66f, 0.40f, 0.34f),
                new Vector3(1.00f, 0.42f, 0.24f),
                1);

        if (type == ShipType.ThargoidHive)        // dark carapace, glowing green cell-light
            return (new Vector3(0.12f, 0.26f, 0.18f), new Vector3(0.30f, 0.72f, 0.46f), new Vector3(0.36f, 1.00f, 0.58f), 2);

        if (type is ShipType.Thargoid or ShipType.Thargon)
            return (
                new Vector3(0.16f, 0.34f, 0.24f),
                new Vector3(0.28f, 0.68f, 0.45f),
                new Vector3(0.30f, 1.00f, 0.55f),
                2);

        if (type == ShipType.HermitHollow)        // dusty rock lit by lantern-glow from the burrows
            return (new Vector3(0.40f, 0.33f, 0.27f), new Vector3(0.74f, 0.56f, 0.30f), new Vector3(1.00f, 0.72f, 0.32f), 3);
        if (type == ShipType.PalaceCrown)         // ivory and gold with warm window glow
            return (real ? new Vector3(0.82f, 0.78f, 0.68f) : new Vector3(0.90f, 0.82f, 0.62f), new Vector3(0.92f, 0.72f, 0.26f), new Vector3(1.00f, 0.86f, 0.50f), 1);
        if (type == ShipType.DerelictHauler)      // rust and scorched grey, a few dying emergency lights
            return (new Vector3(0.34f, 0.26f, 0.22f), new Vector3(0.52f, 0.34f, 0.22f), new Vector3(0.90f, 0.20f, 0.14f), 3);
        if (type == ShipType.CaravanBazaar)       // painted caravan: saffron hull, teal trim, lantern light
            return (real ? new Vector3(0.70f, 0.42f, 0.16f) : new Vector3(0.86f, 0.48f, 0.14f), new Vector3(0.16f, 0.62f, 0.60f), new Vector3(1.00f, 0.78f, 0.36f), 1);

        if (type is ShipType.Asteroid or ShipType.Boulder or ShipType.RockHermit or ShipType.Splinter)
            return (
                new Vector3(0.42f, 0.36f, 0.31f),
                new Vector3(0.68f, 0.52f, 0.32f),
                new Vector3(0.85f, 0.55f, 0.20f),
                3);

        if (type is ShipType.CargoCanister or ShipType.Missile or ShipType.EscapePod)
            return (
                type == ShipType.Missile ? new Vector3(0.64f, 0.24f, 0.24f) : new Vector3(0.62f, 0.48f, 0.22f),
                new Vector3(0.95f, 0.82f, 0.24f),
                new Vector3(1.00f, 0.60f, 0.20f),
                4);

        switch (type)
        {
            case ShipType.AlloyPlate:        // salvaged hull alloy: bright brushed metal with a hot cut edge
                return (new Vector3(0.52f, 0.54f, 0.58f), new Vector3(0.90f, 0.74f, 0.40f), new Vector3(1.00f, 0.65f, 0.30f), 0);
            case ShipType.OmegaWraith:       // matte black, blood-red running lights
                return (new Vector3(0.10f, 0.10f, 0.12f), new Vector3(0.55f, 0.08f, 0.10f), new Vector3(1.00f, 0.12f, 0.16f), 0);
            case ShipType.AstralMonolith:    // obsidian with a faint violet shimmer
                return (new Vector3(0.04f, 0.04f, 0.06f), new Vector3(0.30f, 0.18f, 0.55f), new Vector3(0.70f, 0.40f, 1.00f), 0);
            case ShipType.SeedSpire:         // living Thargoid crystal
                return (new Vector3(0.12f, 0.40f, 0.36f), new Vector3(0.40f, 0.95f, 0.80f), new Vector3(0.45f, 1.00f, 0.85f), 2);
            case ShipType.StarLeviathan:     // deep indigo hide with bioluminescent stripes
                return (new Vector3(0.18f, 0.20f, 0.42f), new Vector3(0.42f, 0.70f, 1.00f), new Vector3(0.55f, 0.85f, 1.00f), 2);
            case ShipType.PersephoneWreck:   // scorched, centuries-old hull plating
                return (new Vector3(0.36f, 0.30f, 0.26f), new Vector3(0.56f, 0.42f, 0.28f), new Vector3(0.30f, 0.55f, 0.70f), 3);
            case ShipType.VaultBarge:        // Crimson Syndicate red and gold
                return (real ? new Vector3(0.38f, 0.10f, 0.10f) : new Vector3(0.50f, 0.12f, 0.12f), new Vector3(0.92f, 0.74f, 0.30f), new Vector3(1.00f, 0.55f, 0.20f), 0);
            case ShipType.MuleFreighter:     // hazard-striped industrial yellow
                return (real ? new Vector3(0.52f, 0.44f, 0.20f) : new Vector3(0.66f, 0.54f, 0.20f), new Vector3(0.20f, 0.20f, 0.22f), new Vector3(1.00f, 0.80f, 0.40f), 0);
            case ShipType.MantaLiner:        // white liner with blue trim
                return (new Vector3(0.80f, 0.82f, 0.86f), new Vector3(0.20f, 0.44f, 0.82f), new Vector3(0.50f, 0.85f, 1.00f), 0);
            case ShipType.WaspInterceptor:   // yellow-and-black warning livery
                return (new Vector3(0.62f, 0.52f, 0.12f), new Vector3(0.10f, 0.10f, 0.10f), new Vector3(1.00f, 0.70f, 0.20f), 0);
            case ShipType.CorsairGunship:    // rust-red pirate plating
                return (new Vector3(0.40f, 0.18f, 0.14f), new Vector3(0.80f, 0.56f, 0.30f), new Vector3(1.00f, 0.40f, 0.18f), 0);
            case ShipType.Lancer:            // gunmetal blue hunter
                return (new Vector3(0.26f, 0.32f, 0.40f), new Vector3(0.80f, 0.84f, 0.90f), new Vector3(0.40f, 0.80f, 1.00f), 0);
        }

        if (type is ShipType.ImperialCourier or ShipType.ImperialClipper)
            return (
                real ? new Vector3(0.76f, 0.79f, 0.85f) : new Vector3(0.72f, 0.82f, 0.94f),
                new Vector3(0.22f, 0.56f, 0.96f),
                new Vector3(0.40f, 0.85f, 1.00f),
                0);

        if (type == ShipType.FederalCorvette)
            return (
                real ? new Vector3(0.24f, 0.27f, 0.33f) : new Vector3(0.22f, 0.30f, 0.42f),
                new Vector3(0.84f, 0.68f, 0.34f),
                new Vector3(0.35f, 0.88f, 1.00f),
                0);

        if (type == ShipType.EagleMk2 && !isHostile)
            return (
                real ? new Vector3(0.34f, 0.44f, 0.54f) : new Vector3(0.28f, 0.54f, 0.72f),
                new Vector3(0.38f, 0.88f, 1.00f),
                new Vector3(0.45f, 0.95f, 1.00f),
                0);

        if (type is ShipType.Vulture or ShipType.KraitMk2)
            return (
                real ? new Vector3(0.29f, 0.23f, 0.25f) : new Vector3(0.40f, 0.22f, 0.24f),
                new Vector3(0.94f, 0.36f, 0.20f),
                new Vector3(1.00f, 0.46f, 0.22f),
                0);

        if (type == ShipType.Viper)
            return (
                real ? new Vector3(0.24f, 0.34f, 0.52f) : new Vector3(0.20f, 0.44f, 0.72f),
                new Vector3(0.35f, 0.82f, 1.00f),
                new Vector3(0.30f, 0.85f, 1.00f),
                0);

        if (isHostile || type is ShipType.Sidewinder or ShipType.Mamba or ShipType.Krait or ShipType.Adder or ShipType.Gecko or ShipType.CobraMk3Pirate or ShipType.PythonPirate or ShipType.Constrictor)
            return (
                real ? new Vector3(0.38f, 0.22f, 0.22f) : new Vector3(0.56f, 0.22f, 0.20f),
                new Vector3(0.88f, 0.38f, 0.22f),
                new Vector3(1.00f, 0.48f, 0.22f),
                0);

        if (type is ShipType.Python or ShipType.Boa or ShipType.Anaconda or ShipType.Transporter or ShipType.Shuttle)
            return (
                real ? new Vector3(0.46f, 0.44f, 0.40f) : new Vector3(0.42f, 0.50f, 0.54f),
                new Vector3(0.82f, 0.68f, 0.34f),
                new Vector3(1.00f, 0.85f, 0.50f),
                0);

        // Cobra Mk III / Cobra Mk I / Asp / Fer-de-Lance / Moray / Cougar
        return (
            real ? new Vector3(0.36f, 0.44f, 0.50f) : new Vector3(0.28f, 0.52f, 0.60f),
            new Vector3(0.36f, 0.82f, 0.90f),
            new Vector3(0.48f, 0.94f, 1.00f),
            0);
    }

    private static void DrawClippedTexturedPolygon(
        Span<Vector3> viewVerts,
        int[] loop,
        Vector2[] uvs,
        float cx,
        float cy,
        float fov,
        SpaceShaders shaders,
        Vector3 normalView,
        float faceSeed)
    {
        const float zNear = 12f;
        Span<Vector3> clipped = stackalloc Vector3[24];
        Span<Vector2> clippedUV = stackalloc Vector2[24];
        int outCount = 0;

        for (int i = 0; i < loop.Length && outCount < 22; i++)
        {
            int idxA = loop[i];
            int idxB = loop[(i + 1) % loop.Length];
            Vector3 curr = viewVerts[idxA];
            Vector3 next = viewVerts[idxB];
            Vector2 uvCurr = i < uvs.Length ? uvs[i] : Vector2.Zero;
            Vector2 uvNext = ((i + 1) % loop.Length) < uvs.Length ? uvs[(i + 1) % loop.Length] : Vector2.Zero;

            bool currIn = curr.Z >= zNear;
            bool nextIn = next.Z >= zNear;

            if (currIn && nextIn)
            {
                clipped[outCount] = next;
                clippedUV[outCount] = uvNext;
                outCount++;
            }
            else if (currIn && !nextIn)
            {
                float t = (zNear - curr.Z) / (next.Z - curr.Z);
                clipped[outCount] = Vector3.Lerp(curr, next, t);
                clippedUV[outCount] = Vector2.Lerp(uvCurr, uvNext, t);
                outCount++;
            }
            else if (!currIn && nextIn)
            {
                float t = (zNear - curr.Z) / (next.Z - curr.Z);
                clipped[outCount] = Vector3.Lerp(curr, next, t);
                clippedUV[outCount] = Vector2.Lerp(uvCurr, uvNext, t);
                outCount++;
                clipped[outCount] = next;
                clippedUV[outCount] = uvNext;
                outCount++;
            }
        }

        if (outCount < 3) return;

        Span<Vector2> pts = stackalloc Vector2[outCount];
        Span<float> depth = stackalloc float[outCount];
        for (int i = 0; i < outCount; i++)
        {
            Vector3 p = clipped[i];
            pts[i] = new Vector2(cx + p.X * fov / p.Z, cy - p.Y * fov / p.Z);
            depth[i] = p.Z;
        }

        shaders.DrawShipFaceTriangles(normalView, faceSeed, pts, clippedUV[..outCount], depth);
    }

    private static void DrawClippedFacePolygon(
        Span<Vector3> viewVerts,
        int[] loop,
        float cx,
        float cy,
        float fov,
        Color color)
    {
        const float zNear = 12f;
        Span<Vector3> clipped = stackalloc Vector3[24];
        int outCount = 0;

        for (int i = 0; i < loop.Length && outCount < 22; i++)
        {
            Vector3 curr = viewVerts[loop[i]];
            Vector3 next = viewVerts[loop[(i + 1) % loop.Length]];
            bool currIn = curr.Z >= zNear;
            bool nextIn = next.Z >= zNear;

            if (currIn && nextIn)
            {
                clipped[outCount++] = next;
            }
            else if (currIn && !nextIn)
            {
                float t = (zNear - curr.Z) / (next.Z - curr.Z);
                clipped[outCount++] = Vector3.Lerp(curr, next, t);
            }
            else if (!currIn && nextIn)
            {
                float t = (zNear - curr.Z) / (next.Z - curr.Z);
                clipped[outCount++] = Vector3.Lerp(curr, next, t);
                clipped[outCount++] = next;
            }
        }

        if (outCount < 3) return;

        Span<Vector2> pts = stackalloc Vector2[outCount];
        for (int i = 0; i < outCount; i++)
        {
            Vector3 p = clipped[i];
            pts[i] = new Vector2(cx + p.X * fov / p.Z, cy - p.Y * fov / p.Z);
        }

        Vector2 v0 = pts[0];
        for (int i = 1; i < outCount - 1; i++)
        {
            Vector2 v1 = pts[i];
            Vector2 v2 = pts[i + 1];
            float cross = (v1.X - v0.X) * (v2.Y - v0.Y) - (v1.Y - v0.Y) * (v2.X - v0.X);
            if (cross > 0f)
                Raylib.DrawTriangle(v0, v2, v1, color);
            else
                Raylib.DrawTriangle(v0, v1, v2, color);
        }
    }

    private static void DrawClipped3DLine(Vector3 a, Vector3 b, float cx, float cy, float fov, Color color, float thickness)
    {
        const float zNear = 12f;
        if (a.Z < zNear && b.Z < zNear) return;

        if (a.Z < zNear)
        {
            float t = (zNear - a.Z) / (b.Z - a.Z);
            a = Vector3.Lerp(a, b, t);
        }
        else if (b.Z < zNear)
        {
            float t = (zNear - b.Z) / (a.Z - b.Z);
            b = Vector3.Lerp(b, a, t);
        }

        Vector2 p1 = new(cx + a.X * fov / a.Z, cy - a.Y * fov / a.Z);
        Vector2 p2 = new(cx + b.X * fov / b.Z, cy - b.Y * fov / b.Z);
        Raylib.DrawLineEx(p1, p2, thickness, color);
    }

    private void RenderPlanet(Vector3 viewPos, Vector3 sunViewPos, in SystemVisualProfile profile, float cx, float cy, float fov)
    {
        float dist = viewPos.Length();
        if (dist <= PlanetRadius * 1.002f || viewPos.Z <= 35f) return;
        float sx = cx + viewPos.X * fov / viewPos.Z;
        float sy = cy - viewPos.Y * fov / viewPos.Z;
        float horizDenom = MathF.Sqrt(MathF.Max(1f, dist * dist - PlanetRadius * PlanetRadius));
        float offAxisBoost = Math.Clamp(dist / viewPos.Z, 1f, 1.28f);
        float sr = (PlanetRadius * fov / horizDenom) * offAxisBoost;
        if (sr < 2f || sr > 12000f) return;

        if (!ShadedGraphics)
        {
            Raylib.DrawCircleLines((int)sx, (int)sy, sr, C64Palette.Cyan);
            Raylib.DrawCircleLines((int)sx, (int)sy, sr * 0.992f, C64Palette.Cyan);
            if (sr > 25f)
                Raylib.DrawEllipseLines((int)sx, (int)sy, sr * 0.68f, sr * 0.24f, C64Palette.WithAlpha(C64Palette.Cyan, 130));
            return;
        }

        if (_shaders?.IsReady == true)
        {
            Vector3 sunDelta = sunViewPos - viewPos;
            Vector3 sunDirView = sunDelta.LengthSquared() > 1f
                ? Vector3.Normalize(sunDelta)
                : Vector3.Normalize(new Vector3(0.6f, 0.5f, 0.5f));
            // Flip Z for ray-sphere camera convention (+Z toward viewer)
            Vector3 sunShaderDir = Vector3.Normalize(new Vector3(sunDirView.X, sunDirView.Y, -sunDirView.Z));
            Vector3 ringWorld = Vector3.Transform(profile.RingTilt, WorldToPlayerRotation);
            Vector3 ringView = WorldDirToViewSpace(ringWorld);
            Vector3 ringShaderTilt = Vector3.Normalize(new Vector3(ringView.X, ringView.Y, -ringView.Z));
            _shaders.DrawPlanet(sx, sy, sr, sunShaderDir, ringShaderTilt, in profile, _simTime, VisualStyle);
            return;
        }

        Color baseCol = (_systemEconomy >= 4) ? new Color(46, 130, 128, 255) : new Color(92, 108, 165, 255);
        Raylib.DrawCircleGradient((int)sx, (int)sy, sr * 1.14f, C64Palette.WithAlpha(C64Palette.Cyan, 65), new Color(0, 0, 0, 0));
        Raylib.DrawCircle((int)sx, (int)sy, sr, baseCol);
        Vector2 sun2D = new(sunViewPos.X - viewPos.X, -(sunViewPos.Y - viewPos.Y));
        Vector2 shadowOffset = sun2D.LengthSquared() > 1f ? -Vector2.Normalize(sun2D) * (sr * 0.34f) : new Vector2(-sr * 0.3f, sr * 0.2f);
        Raylib.DrawCircle((int)(sx + shadowOffset.X), (int)(sy + shadowOffset.Y), sr * 0.94f, C64Palette.WithAlpha(C64Palette.Black, 145));

        if (sr > 24f)
            Raylib.DrawEllipseLines((int)sx, (int)sy, sr * 0.88f, sr * 0.22f, C64Palette.WithAlpha(C64Palette.LightGreen, 90));
        Raylib.DrawCircleLines((int)sx, (int)sy, sr, C64Palette.Cyan);

        if ((_systemSeed0 & 3) == 0 && sr > 18f)
        {
            Raylib.DrawEllipseLines((int)sx, (int)sy, sr * 1.65f, sr * 0.36f, C64Palette.WithAlpha(C64Palette.LightGrey, 165));
            Raylib.DrawEllipseLines((int)sx, (int)sy, sr * 1.48f, sr * 0.31f, C64Palette.WithAlpha(C64Palette.Yellow, 110));
        }
    }

    private void RenderSun(Vector3 viewPos, in SystemVisualProfile profile, float cx, float cy, float fov)
    {
        float dist = viewPos.Length();
        if (dist <= SunRadius * 1.002f || viewPos.Z <= 35f) return;
        float sx = cx + viewPos.X * fov / viewPos.Z;
        float sy = cy - viewPos.Y * fov / viewPos.Z;
        float horizDenom = MathF.Sqrt(MathF.Max(1f, dist * dist - SunRadius * SunRadius));
        float offAxisBoost = Math.Clamp(dist / viewPos.Z, 1f, 1.25f);
        float sr = (SunRadius * fov / horizDenom) * offAxisBoost;
        if (sr < 2f || sr > 10000f) return;

        if (!ShadedGraphics)
        {
            Raylib.DrawCircle((int)sx, (int)sy, sr, C64Palette.WithAlpha(C64Palette.Yellow, 36));
            Raylib.DrawCircleLines((int)sx, (int)sy, sr, C64Palette.Yellow);
            return;
        }

        if (_shaders?.IsReady == true)
        {
            _shaders.DrawSun(sx, sy, sr, in profile, _simTime, VisualStyle);
            return;
        }

        Raylib.DrawCircleGradient((int)sx, (int)sy, sr * 2.1f, C64Palette.WithAlpha(C64Palette.Orange, 115), new Color(0, 0, 0, 0));
        Raylib.DrawCircle((int)sx, (int)sy, sr * 1.04f, C64Palette.Yellow);
        Raylib.DrawCircle((int)sx, (int)sy, sr * 0.78f, C64Palette.White);

        float rot = _frameTick * 0.01f;
        for (int r = 0; r < 12; r++)
        {
            float ang = rot + r * (MathF.PI / 6f);
            Vector2 p1 = new(sx + MathF.Cos(ang) * sr * 1.02f, sy + MathF.Sin(ang) * sr * 1.02f);
            Vector2 p2 = new(sx + MathF.Cos(ang) * sr * 1.38f, sy + MathF.Sin(ang) * sr * 1.38f);
            Raylib.DrawLineEx(p1, p2, 2.0f, C64Palette.WithAlpha(C64Palette.Yellow, 160));
        }
    }

    private void RenderLongRangeSensorMarker(SpaceEntity e, float sx, float sy, float projR, Color edgeCol, BitmapFont font)
    {
        float dist = e.Position.Length();
        string distTxt = dist >= 1000f
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{dist / 1000f:F1}K")
            : $"{(int)dist}M";

        if (e.IsStation)
        {
            float r = Math.Clamp(projR + 4f, 12f, 22f);
            Color stCol = C64Palette.Cyan;
            Raylib.DrawLineEx(new Vector2(sx, sy - r), new Vector2(sx + r, sy), 1.8f, stCol);
            Raylib.DrawLineEx(new Vector2(sx + r, sy), new Vector2(sx, sy + r), 1.8f, stCol);
            Raylib.DrawLineEx(new Vector2(sx, sy + r), new Vector2(sx - r, sy), 1.8f, stCol);
            Raylib.DrawLineEx(new Vector2(sx - r, sy), new Vector2(sx, sy - r), 1.8f, stCol);
            font.DrawTextCentered($"STATION {distTxt}", sx, sy + r + 4f, 1, stCol);
            return;
        }

        if (e.IsMissile)
        {
            float r = 10f + (_frameTick % 8 < 4 ? 2f : 0f);
            Raylib.DrawCircleLines((int)sx, (int)sy, r, C64Palette.LightRed);
            font.DrawTextCentered("MSL", sx, sy + r + 3f, 1, C64Palette.LightRed);
            return;
        }

        if (e.IsRock || e.IsCanister)
        {
            if (dist > 4500f) return;
            float r = Math.Clamp(projR + 3f, 7f, 13f);
            Raylib.DrawLineEx(new Vector2(sx, sy - r), new Vector2(sx + r, sy), 1.3f, edgeCol);
            Raylib.DrawLineEx(new Vector2(sx + r, sy), new Vector2(sx, sy + r), 1.3f, edgeCol);
            Raylib.DrawLineEx(new Vector2(sx, sy + r), new Vector2(sx - r, sy), 1.3f, edgeCol);
            Raylib.DrawLineEx(new Vector2(sx - r, sy), new Vector2(sx, sy - r), 1.3f, edgeCol);
            return;
        }

        // Ships (Pirates, Traders, Police Vipers, Thargoids)
        float maxLabelDist = e.Hostile ? 7500f : 7000f;
        float dr = Math.Clamp(projR + 5f, 9f, 18f);
        Color col = C64Palette.WithAlpha(edgeCol, 225);
        Raylib.DrawLineEx(new Vector2(sx, sy - dr), new Vector2(sx + dr, sy), 1.6f, col);
        Raylib.DrawLineEx(new Vector2(sx + dr, sy), new Vector2(sx, sy + dr), 1.6f, col);
        Raylib.DrawLineEx(new Vector2(sx, sy + dr), new Vector2(sx - dr, sy), 1.6f, col);
        Raylib.DrawLineEx(new Vector2(sx - dr, sy), new Vector2(sx, sy - dr), 1.6f, col);

        if (dist <= maxLabelDist)
        {
            string shortName = e.Blueprint.Name.ToUpperInvariant();
            if (shortName.Length > 10) shortName = shortName[..10];
            font.DrawTextCentered($"{shortName} {distTxt}", sx, sy + dr + 3f, 1, col);
        }
    }

    private void RenderTargetBracket(SpaceEntity target, float cx, float cy, float fov, Rectangle vp, BitmapFont font)
    {
        Vector3 v = WorldToViewSpace(target.Position);
        if (v.Z <= 20f) return;
        float sx = cx + v.X * fov / v.Z;
        float sy = cy - v.Y * fov / v.Z;
        if (sx < vp.X || sx > vp.X + vp.Width || sy < vp.Y || sy > vp.Y + vp.Height) return;

        float boxHalf = Math.Clamp((target.Blueprint.BoundingRadius * fov / v.Z) * 1.1f, 16f, 95f);
        Color col = (target.Id == LockedEntityId) ? C64Palette.LightRed : GetShipColor(target);
        float cLen = Math.Max(6f, boxHalf * 0.35f);

        // 4 corner brackets
        Raylib.DrawLineEx(new Vector2(sx - boxHalf, sy - boxHalf), new Vector2(sx - boxHalf + cLen, sy - boxHalf), 2f, col);
        Raylib.DrawLineEx(new Vector2(sx - boxHalf, sy - boxHalf), new Vector2(sx - boxHalf, sy - boxHalf + cLen), 2f, col);

        Raylib.DrawLineEx(new Vector2(sx + boxHalf, sy - boxHalf), new Vector2(sx + boxHalf - cLen, sy - boxHalf), 2f, col);
        Raylib.DrawLineEx(new Vector2(sx + boxHalf, sy - boxHalf), new Vector2(sx + boxHalf, sy - boxHalf + cLen), 2f, col);

        Raylib.DrawLineEx(new Vector2(sx - boxHalf, sy + boxHalf), new Vector2(sx - boxHalf + cLen, sy + boxHalf), 2f, col);
        Raylib.DrawLineEx(new Vector2(sx - boxHalf, sy + boxHalf), new Vector2(sx - boxHalf, sy + boxHalf - cLen), 2f, col);

        Raylib.DrawLineEx(new Vector2(sx + boxHalf, sy + boxHalf), new Vector2(sx + boxHalf - cLen, sy + boxHalf), 2f, col);
        Raylib.DrawLineEx(new Vector2(sx + boxHalf, sy + boxHalf), new Vector2(sx + boxHalf, sy + boxHalf - cLen), 2f, col);

        string shortLabel = !string.IsNullOrEmpty(target.Callsign)
            ? $"{target.Callsign} {(int)target.Position.Length()}M"
            : $"{target.Blueprint.Name.ToUpperInvariant()} {(int)target.Position.Length()}M";
        font.DrawTextCentered(shortLabel, sx, sy + boxHalf + 5, 1, target.IsMissionTarget ? C64Palette.Yellow : col);

        float eFrac = Math.Clamp(target.Energy / Math.Max(1f, target.Blueprint.MaxEnergy), 0f, 1f);
        float barW = boxHalf * 1.5f;
        Raylib.DrawRectangle((int)(sx - barW * 0.5f), (int)(sy - boxHalf - 8), (int)barW, 4, C64Palette.Black);
        Raylib.DrawRectangle((int)(sx - barW * 0.5f), (int)(sy - boxHalf - 8), (int)(barW * eFrac), 4, col);
    }

    private void RenderTrumblesOverlay(Rectangle vp, int count)
    {
        Color[] coats =
        [
            new(178, 122, 68, 255),
            new(150, 152, 162, 255),
            new(212, 184, 134, 255),
            new(168, 92, 64, 255)
        ];
        int visibleCount = Math.Min(24, count);
        for (int i = 0; i < visibleCount; i++)
        {
            float t = i / 24f;
            float wobble = MathF.Sin(_simTime * (2.2f + (i % 4) * 0.6f) + i * 1.9f);
            Vector2 center;
            int sideSlot = i % 4;
            if (sideSlot == 0 || sideSlot == 1)
            {
                float x = vp.X + 42f + ((i * 97) % Math.Max(120, (int)vp.Width - 84));
                float y = vp.Y + vp.Height - 16f - (i % 3) * 14f + wobble * 4f;
                center = new Vector2(x, y);
            }
            else if (sideSlot == 2)
            {
                float y = vp.Y + 45f + t * (vp.Height - 90f);
                float x = vp.X + 18f + ((i * 11) % 24) + wobble * 4f;
                center = new Vector2(x, y);
            }
            else
            {
                float y = vp.Y + 45f + t * (vp.Height - 90f);
                float x = vp.X + vp.Width - 18f - ((i * 13) % 24) + wobble * 4f;
                center = new Vector2(x, y);
            }

            float r = 11f + (i % 3) * 2f;
            Color coat = coats[i % coats.Length];
            Raylib.DrawCircle((int)center.X, (int)center.Y, r + 3f, C64Palette.WithAlpha(coat, 90));
            Raylib.DrawCircle((int)center.X, (int)center.Y, r, coat);
            Raylib.DrawCircleLines((int)center.X, (int)center.Y, r + 1f, C64Palette.WithAlpha(C64Palette.White, 80));

            bool blink = ((_frameTick + i * 23) % 150) < 7;
            if (!blink)
            {
                Raylib.DrawCircle((int)(center.X - r * 0.32f), (int)(center.Y - 2f), 2.2f, C64Palette.Black);
                Raylib.DrawCircle((int)(center.X + r * 0.32f), (int)(center.Y - 2f), 2.2f, C64Palette.Black);
                Raylib.DrawCircle((int)(center.X - r * 0.34f), (int)(center.Y - 2.6f), 0.8f, C64Palette.White);
                Raylib.DrawCircle((int)(center.X + r * 0.30f), (int)(center.Y - 2.6f), 0.8f, C64Palette.White);
            }
        }
    }

    private static void RenderCockpitStruts(Rectangle vp)
    {
        Color strut = C64Palette.WithAlpha(C64Palette.PanelEdge, 140);
        Raylib.DrawLineEx(new Vector2(vp.X, vp.Y + vp.Height * 0.16f), new Vector2(vp.X + vp.Width * 0.08f, vp.Y), 3f, strut);
        Raylib.DrawLineEx(new Vector2(vp.X + vp.Width, vp.Y + vp.Height * 0.16f), new Vector2(vp.X + vp.Width * 0.92f, vp.Y), 3f, strut);
        Raylib.DrawLineEx(new Vector2(vp.X, vp.Y + vp.Height * 0.85f), new Vector2(vp.X + vp.Width * 0.09f, vp.Y + vp.Height), 3f, strut);
        Raylib.DrawLineEx(new Vector2(vp.X + vp.Width, vp.Y + vp.Height * 0.85f), new Vector2(vp.X + vp.Width * 0.91f, vp.Y + vp.Height), 3f, strut);
    }

    private void RenderHyperspaceTunnel(float cx, float cy, Rectangle viewport, BitmapFont font)
    {
        float progress = 1f - Math.Clamp(HyperspaceTimer / HyperspaceDuration, 0f, 1f);

        if (ShadedGraphics && _shaders?.IsReady == true)
        {
            bool glitchFlicker = PendingMisjump && progress > MisjumpGlitchStart && ((_frameTick / 4) % 3 != 0);
            _shaders.DrawHyperspace(viewport, progress, _simTime, IsGalacticHyperspace || glitchFlicker);

            // Gentle foreground star-streaks gliding past the cockpit
            float maxR = MathF.Max(viewport.Width, viewport.Height) * 0.78f;
            Color streakCol = IsGalacticHyperspace ? C64Palette.Yellow : C64Palette.Cyan;
            for (int i = 0; i < 28; i++)
            {
                float ang = i * 2.39996f + _simTime * (i % 2 == 0 ? 0.18f : -0.14f);
                float phase = ((i / 28f) + _simTime * (0.65f + (i % 4) * 0.14f)) % 1f;
                float r0 = phase * phase * maxR + 22f;
                float r1 = r0 + (30f + phase * 115f) * (0.35f + progress * 0.65f);
                Vector2 p0 = new(cx + MathF.Cos(ang) * r0, cy + MathF.Sin(ang) * r0);
                Vector2 p1 = new(cx + MathF.Cos(ang) * r1, cy + MathF.Sin(ang) * r1);
                byte alpha = (byte)Math.Clamp((int)(phase * 125f), 16, 125);
                Raylib.DrawLineEx(p0, p1, 1.0f + phase * 0.9f, C64Palette.WithAlpha(streakCol, alpha));
            }
        }
        else
        {
            float maxR = MathF.Max(viewport.Width, viewport.Height) * 0.78f;
            for (int ring = 0; ring < 18; ring++)
            {
                float t = ((ring / 18f) + progress * 4.5f) % 1f;
                float r = t * t * maxR + 12f;
                Color c = (ring % 2 == 0) ? C64Palette.Cyan : C64Palette.LightBlue;
                Raylib.DrawCircleLines((int)cx, (int)cy, r, c);
            }
        }

        RenderMisjumpGlitch(viewport, progress, font);

        // Crisp Witchspace HUD telemetry & progress bar
        float barW = Math.Min(360f, viewport.Width * 0.45f);
        float barX = viewport.X + (viewport.Width - barW) * 0.5f;
        float barY = viewport.Y + viewport.Height - 44f;
        string hdr = IsGalacticHyperspace
            ? $"GALACTIC WORMHOLE -> {HyperspaceDestName}"
            : $"WITCHSPACE TUNNEL -> {HyperspaceDestName}";
        font.DrawTextCentered(hdr, viewport.X + viewport.Width * 0.5f, barY - 22f, 2, C64Palette.White);
        Raylib.DrawRectangle((int)barX, (int)barY, (int)barW, 10, C64Palette.WithAlpha(C64Palette.Black, 180));
        Raylib.DrawRectangle((int)barX + 2, (int)barY + 2, (int)((barW - 4f) * progress), 6, IsGalacticHyperspace ? C64Palette.LightGreen : C64Palette.Cyan);
        Raylib.DrawRectangleLines((int)barX, (int)barY, (int)barW, 10, C64Palette.LightBlue);
    }

    private static void RenderCrosshair(float cx, float cy, bool hasLaser)
    {
        Color c = hasLaser ? C64Palette.LightGreen : C64Palette.Grey;
        int gap = 7;
        int len = 18;
        Raylib.DrawLine((int)cx - len, (int)cy, (int)cx - gap, (int)cy, c);
        Raylib.DrawLine((int)cx + gap, (int)cy, (int)cx + len, (int)cy, c);
        Raylib.DrawLine((int)cx, (int)cy - len, (int)cx, (int)cy - gap, c);
        Raylib.DrawLine((int)cx, (int)cy + gap, (int)cx, (int)cy + len, c);
        Raylib.DrawCircleLines((int)cx, (int)cy, 3f, C64Palette.WithAlpha(c, 150));
    }

    public static Color GetShipColor(SpaceEntity e)
    {
        if (e.IsMissionTarget) return e.Hostile ? C64Palette.Yellow : C64Palette.LightGreen;
        if (e.IsStation) return C64Palette.LightGrey;
        if (e.IsMissile) return C64Palette.LightRed;
        if (e.IsCanister) return C64Palette.LightGreen;
        if (e.IsRock) return C64Palette.Orange;
        if (e.IsCop) return C64Palette.Cyan;
        if (e.Hostile || e.IsPirate) return C64Palette.Yellow;
        return C64Palette.White;
    }

    public static Color GetHullFillColor(SpaceEntity e, GraphicsStyle style = GraphicsStyle.Realistic)
    {
        if (style == GraphicsStyle.Realistic)
        {
            if (e.IsStation) return new Color(112, 122, 138, 255);      // Aerospace titanium
            if (e.IsMissile) return new Color(150, 72, 72, 255);
            if (e.IsCanister) return new Color(148, 122, 68, 255);
            if (e.IsRock) return new Color(102, 88, 76, 255);
            if (e.IsCop) return new Color(68, 108, 152, 255);
            if (e.Type == ShipType.Thargoid || e.Type == ShipType.Thargon) return new Color(64, 114, 86, 255);
            if (e.Hostile || e.IsPirate) return new Color(138, 66, 62, 255);
            return new Color(96, 118, 134, 255);
        }
        if (e.IsStation) return new Color(86, 108, 148, 255);
        if (e.IsMissile) return new Color(165, 62, 66, 255);
        if (e.IsCanister) return new Color(165, 130, 52, 255);
        if (e.IsRock) return new Color(116, 92, 68, 255);
        if (e.IsCop) return new Color(56, 118, 178, 255);
        if (e.Type == ShipType.Thargoid || e.Type == ShipType.Thargon) return new Color(68, 138, 92, 255);
        if (e.Hostile || e.IsPirate) return new Color(152, 66, 58, 255);
        return new Color(78, 134, 150, 255);
    }

    private static Color GetHullFillColorByType(ShipType type) => type switch
    {
        ShipType.Coriolis or ShipType.Dodo or ShipType.Orbis or ShipType.Ocellus or ShipType.HexagonOutpost or ShipType.Bastion
            => new Color(86, 108, 148, 255),
        ShipType.Viper => new Color(56, 118, 178, 255),
        ShipType.Thargoid or ShipType.Thargon => new Color(68, 138, 92, 255),
        ShipType.Asteroid or ShipType.Boulder or ShipType.RockHermit or ShipType.Splinter => new Color(116, 92, 68, 255),
        ShipType.Sidewinder or ShipType.Mamba or ShipType.Krait or ShipType.Adder or ShipType.Gecko or ShipType.CobraMk3Pirate or ShipType.PythonPirate or ShipType.Constrictor
            or ShipType.Vulture or ShipType.KraitMk2
            => new Color(152, 66, 58, 255),
        ShipType.ImperialCourier or ShipType.ImperialClipper => new Color(176, 186, 206, 255),
        ShipType.FederalCorvette => new Color(68, 76, 94, 255),
        ShipType.EagleMk2 => new Color(84, 118, 152, 255),
        ShipType.WaspInterceptor or ShipType.CorsairGunship => new Color(152, 66, 58, 255),
        ShipType.OmegaWraith or ShipType.AstralMonolith => new Color(46, 40, 60, 255),
        ShipType.SeedSpire => new Color(68, 150, 128, 255),
        ShipType.StarLeviathan => new Color(70, 86, 170, 255),
        ShipType.PersephoneWreck => new Color(116, 96, 78, 255),
        ShipType.VaultBarge => new Color(140, 40, 40, 255),
        ShipType.HermitHollow => new Color(112, 90, 70, 255),
        ShipType.ThargoidHive => new Color(52, 116, 80, 255),
        ShipType.PalaceCrown => new Color(214, 196, 150, 255),
        ShipType.DerelictHauler => new Color(96, 74, 62, 255),
        ShipType.CaravanBazaar => new Color(190, 116, 48, 255),
        ShipType.MuleFreighter => new Color(170, 140, 60, 255),
        ShipType.MantaLiner => new Color(190, 196, 210, 255),
        ShipType.Lancer => new Color(90, 110, 136, 255),
        ShipType.CargoCanister => new Color(165, 130, 52, 255),
        ShipType.AlloyPlate => new Color(190, 196, 206, 255),
        _ => new Color(78, 134, 150, 255)
    };

    private static Color ScaleColor(Color c, float factor)
    {
        return new Color(
            (byte)Math.Clamp((int)(c.R * factor), 0, 255),
            (byte)Math.Clamp((int)(c.G * factor), 0, 255),
            (byte)Math.Clamp((int)(c.B * factor), 0, 255),
            c.A
        );
    }

    public Vector3 GetCompassTarget()
    {
        var st = Entities.FirstOrDefault(e => e.IsStation);
        if (st != null)
        {
            return st.Position;
        }
        return PlanetPos;
    }
}

public enum SimulationOutcome
{
    None,
    Docked,
    Hyperspaced,
    Died
}

public delegate void GalaxyStepCallback(int targetSystemIndex, bool isGalactic);
