using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Witchspace incidents. A normal hyperspace jump sometimes misjumps: the tunnel glitches green, the ship drops out
/// in the dark between the stars (green sky, drifting glow-mist, no planet or sun) and Thargoids attack. Killing them
/// leaves alien items to scoop, a GalCop bonus once the area is clear, and a free emergency jump [H] onward to the
/// intended system. After the Bridge ending, Thargoid Wardens may hail you there instead of attacking.
/// </summary>
public sealed partial class SpaceWorld
{
    public const float MisjumpChance = 0.04f;
    public const float WardenChanceAfterBridge = 0.6f;
    public const long WitchspaceBonusTenths = 5000;          // scaled by standing like mission pay
    public const int AlienItemsIndex = 16;
    public const float MisjumpGlitchStart = 0.55f;          // tunnel progress where a misjump starts to show

    /// <summary>True while stranded in witchspace after a misjump.</summary>
    public bool InWitchspace { get; private set; }
    /// <summary>The current hyperspace jump will misjump (rolled when the tunnel engages).</summary>
    public bool PendingMisjump { get; private set; }
    /// <summary>Tests / smoke: force (true) or forbid (false) a misjump on the next tunnel; null = random.</summary>
    public bool? ForceNextMisjump { get; set; }
    /// <summary>Tests / smoke: force Wardens (true) or raiders (false) in the next witchspace; null = random.</summary>
    public bool? ForceWardens { get; set; }
    /// <summary>All hostile Thargoids are gone: the free emergency jump is available.</summary>
    public bool WitchspaceCleared { get; private set; }
    public bool WitchspaceWardens { get; private set; }

    private bool _misjumpGlitchPlayed;
    private bool _witchspaceHadHostiles;
    private int _pendingWardenHailId = -1;
    private float _witchspaceSettle;   // short grace after arrival before checking "cleared"

    private void ResetWitchspaceState()
    {
        PendingMisjump = false;
        InWitchspace = false;
        WitchspaceCleared = false;
        WitchspaceWardens = false;
        _witchspaceHadHostiles = false;
        _pendingWardenHailId = -1;
    }

    private void RollMisjump(bool galactic)
    {
        PendingMisjump = !galactic && (ForceNextMisjump ?? _rng.NextSingle() < MisjumpChance);
        ForceNextMisjump = null;
        _misjumpGlitchPlayed = false;
    }

    /// <summary>Tunnel tick: a doomed jump starts to shake, alarm and warn past the glitch point.</summary>
    private void UpdateMisjumpTunnel(float progress)
    {
        if (!PendingMisjump || progress < MisjumpGlitchStart) return;
        float g = (progress - MisjumpGlitchStart) / (1f - MisjumpGlitchStart);
        ScreenShakeIntensity = MathF.Max(ScreenShakeIntensity, 1.4f + g * 2.6f);
        if (_misjumpGlitchPlayed) return;
        _misjumpGlitchPlayed = true;
        _audio.PlayInterdiction();
        SetMessage("WARNING: WITCHSPACE TUNNEL UNSTABLE!", 2.5f);
    }

    /// <summary>Called from EnterSystemAfterHyperspace when the jump misjumped.</summary>
    private void SetupWitchspace()
    {
        PendingMisjump = false;
        InWitchspace = true;
        WitchspaceCleared = false;
        _witchspaceSettle = 1.5f;
        PlanetPos = new Vector3(0f, 0f, 999999f);
        SunPos = new Vector3(0f, 0f, -999999f);
        ArrivalFlashTimer = 0.45f;
        TriggerShake(0.6f, 6f);

        // The between-place: slow green and teal gas banks all around
        for (int i = 0; i < 14; i++)
        {
            float a = i * 2.39996f, el = (_rng.NextSingle() - 0.5f) * 1.6f;
            float d = 1800f + _rng.NextSingle() * 6500f;
            Vector3 at = new Vector3(MathF.Cos(a) * MathF.Cos(el), MathF.Sin(el), MathF.Sin(a) * MathF.Cos(el)) * d;
            Vector3 col = i % 3 == 0 ? new Vector3(0.15f, 0.75f, 0.7f) : ThargoidMistColor * 0.8f;
            SpawnMistCloud(at, 700f + _rng.NextSingle() * 1100f, col, life: 1e6f, intensity: 0.28f + _rng.NextSingle() * 0.2f,
                expand: 1.0f, swirl: 0.3f + _rng.NextSingle() * 0.4f);
        }

        bool wardens = StoryEndingForPoi == "BRIDGE" && (ForceWardens ?? _rng.NextSingle() < WardenChanceAfterBridge);
        ForceWardens = null;
        WitchspaceWardens = wardens;
        if (wardens)
        {
            var w1 = SpawnShip(ShipType.Thargoid, new Vector3(-520f, 160f, 1900f), hostile: false, "WARDEN");
            SpawnShip(ShipType.Thargoid, new Vector3(640f, -120f, 2300f), hostile: false, "WARDEN");
            foreach (var e in Entities) e.Speed = 30f;
            _pendingWardenHailId = w1.Id;
            _witchspaceHadHostiles = false;
            SetMessage("MISJUMP! WITCHSPACE - KRYLL SIGNALS... THEY ARE NOT ATTACKING", 5.0f);
            _audio.PlayAlert();
            return;
        }

        SpawnShip(ShipType.Thargoid, new Vector3(-860f, 280f, 2400f), hostile: true, "KRYLL AMBUSH");
        SpawnShip(ShipType.Thargoid, new Vector3(940f, -240f, 2850f), hostile: true, "KRYLL AMBUSH");
        SpawnShip(ShipType.Thargon, new Vector3(180f, 420f, 2250f), hostile: true, "KRYLL AMBUSH");
        _witchspaceHadHostiles = true;
        SetMessage("MISJUMP! TRAPPED IN WITCHSPACE - KRYLL AMBUSH!", 5.0f);
        _audio.PlayAlert();
    }

    private void UpdateWitchspace(float dt, CommanderState cmd, StarSystem sys)
    {
        if (!InWitchspace) return;
        if (_pendingWardenHailId >= 0 && Hail == null)
        {
            var w = Entities.FirstOrDefault(e => e.Id == _pendingWardenHailId);
            _pendingWardenHailId = -1;
            if (w != null) OpenWardenHail(w, cmd, sys);
        }
        if (_witchspaceSettle > 0f) { _witchspaceSettle -= dt; return; }
        if (WitchspaceCleared) return;

        bool hostiles = Entities.Any(e => HasThargoidMist(e.Type) && e.Hostile);
        if (hostiles) { _witchspaceHadHostiles = true; return; }
        if (WitchspaceWardens && Hail != null) return;   // still talking to the Wardens

        WitchspaceCleared = true;
        cmd.WitchspaceSurvived++;
        if (_witchspaceHadHostiles)
        {
            long bonus = DifficultyRules.ScaleReward(Math.Max(100, (long)Math.Round(WitchspaceBonusTenths * MissionEngine.RewardScaleForTier(cmd.StandingTier) / 10.0) * 10), cmd.Difficulty);
            cmd.CashTenths += bonus;
            SetMessage($"WITCHSPACE CLEAR! GALCOP BONUS {MarketDatabase.FormatCredits(bonus)} - [H] EMERGENCY JUMP TO {sys.Name.ToUpperInvariant()}", 6f);
        }
        else
        {
            SetMessage($"THE WAY IS OPEN - [H] EMERGENCY JUMP TO {sys.Name.ToUpperInvariant()}", 6f);
        }
        _audio.PlayBeep(880f);
    }

    /// <summary>
    /// H in witchspace: once clear, the drive recharges for a free jump on to the intended system. Returns false
    /// (with a message) while Thargoids are still around, so the normal fuel jump stays available as a last resort.
    /// </summary>
    public bool TryEmergencyJump(StarSystem intended)
    {
        if (!InWitchspace || !WitchspaceCleared) return false;
        ForceNextMisjump = false;
        return BeginHyperspaceCountdown(intended.Index, galactic: false, intended, intended, fuelCost: 0);
    }

    /// <summary>Ships that get the difficulty hull bonus: real ships, not rocks, cargo, missiles or stations.</summary>
    private static bool IsHardenedByDifficulty(ShipType type) =>
        type is not (ShipType.Missile or ShipType.CargoCanister or ShipType.AlloyPlate or ShipType.Splinter
            or ShipType.Asteroid or ShipType.Boulder or ShipType.RockHermit);

    /// <summary>Tests: destroy as if the player shot it (bounty, loot).</summary>
    internal void KillForTest(SpaceEntity v, CommanderState cmd)
    {
        int idx = Entities.IndexOf(v);
        if (idx >= 0) DestroyEntity(v, idx, cmd, awardCredit: true);
    }

    /// <summary>Alien items canisters from a destroyed Thargoid craft (more in witchspace).</summary>
    private void DropAlienItems(SpaceEntity victim)
    {
        if (victim.Type is not (ShipType.Thargoid or ShipType.Thargon)) return;
        int count = victim.Type == ShipType.Thargoid ? (InWitchspace ? 2 : 1) : (InWitchspace || _rng.Next(2) == 0 ? 1 : 0);
        for (int c = 0; c < count; c++)
        {
            var can = CreateEntity(ShipType.CargoCanister, victim.Position + new Vector3((c - 0.5f) * 40f, (_rng.NextSingle() - 0.5f) * 25f, 10f), isStation: false);
            can.IsCanister = true;
            can.CommodityIndex = AlienItemsIndex;
            can.Speed = 18f;
            can.Nose = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f));
            RebuildBasisFromNose(can);
            Entities.Add(can);
        }
    }

    /// <summary>Witchspace sky: the system's sky re-tinted to a sickly green void.</summary>
    private static SystemVisualProfile WitchspaceProfile(in SystemVisualProfile p) => p with
    {
        SkyColorA = new Vector3(0.01f, 0.05f, 0.03f),
        SkyColorB = new Vector3(0.05f, 0.26f, 0.14f),
        SkyColorC = new Vector3(0.18f, 0.55f, 0.42f)
    };

    /// <summary>The last stretch of a doomed tunnel: green interference bars, colour flicker and an alarm banner.</summary>
    private void RenderMisjumpGlitch(Rectangle vp, float progress, BitmapFont font)
    {
        if (!PendingMisjump || progress < MisjumpGlitchStart) return;
        float g = (progress - MisjumpGlitchStart) / (1f - MisjumpGlitchStart);
        int seed = _frameTick / 3;
        var r = new Random(seed);

        Raylib.BeginBlendMode(BlendMode.Additive);
        Raylib.DrawRectangleRec(vp, new Color((byte)20, (byte)120, (byte)50, (byte)(20 + g * 70 * (0.6f + 0.4f * r.NextSingle()))));
        int bars = 3 + (int)(g * 9);
        for (int i = 0; i < bars; i++)
        {
            float y = vp.Y + r.NextSingle() * vp.Height;
            float h = 2f + r.NextSingle() * (6f + g * 22f);
            float x = vp.X + (r.NextSingle() - 0.5f) * 80f * g;
            byte a = (byte)(40 + r.Next(90));
            Raylib.DrawRectangle((int)x, (int)y, (int)vp.Width, (int)h, new Color((byte)90, (byte)255, (byte)140, a));
        }
        Raylib.EndBlendMode();

        // Torn scanlines: dark gaps that jump around
        for (int i = 0; i < 2 + (int)(g * 4); i++)
        {
            float y = vp.Y + r.NextSingle() * vp.Height;
            Raylib.DrawRectangle((int)vp.X, (int)y, (int)vp.Width, 1 + r.Next(4), new Color((byte)0, (byte)0, (byte)0, (byte)170));
        }

        if (((_frameTick / 10) & 1) == 0)
            font.DrawTextCentered("!! TUNNEL COLLAPSE - MISJUMP !!", vp.X + vp.Width * 0.5f, vp.Y + vp.Height * 0.22f, 3, C64Palette.LightRed);
    }

    // ───────────────────────────── the Warden hail ─────────────────────────────

    private void OpenWardenHail(SpaceEntity warden, CommanderState cmd, StarSystem sys)
    {
        var tree = BuildWardenHail(sys);
        var ctx = new DialogueContext { Cmd = cmd, System = sys, World = this, Rng = _rng };
        Hail = new ActiveHail
        {
            Kind = HailKind.Warden,
            EntityId = warden.Id,
            ShipName = "Warden Vessel",
            Captain = "Warden of the Between",
            Species = "Kryll",
            PortraitVariant = _rng.Next(7),
            Session = new DialogueSession(tree, ctx),
            TimeLeft = HailAnswerSeconds,
            EnergyAtOpen = warden.Energy
        };
        _audio.PlayBeep(520f);
    }

    private void SendWardensAway()
    {
        foreach (var e in Entities.Where(e => HasThargoidMist(e.Type)).ToList())
            SendAway(e, 6f);
    }

    private DialogueTree BuildWardenHail(StarSystem sys)
    {
        const string who = "Warden";
        bool gifted = false;
        var t = new DialogueTree { Id = "hail:warden", Title = "WARDEN SIGNAL" };
        DialogueChoice[] Main() =>
        [
            DialogueTree.Go("Can you guide me out?", "guide", c => { SendWardensAway(); return null; }),
            DialogueTree.Go("What is this place?", "place"),
            DialogueTree.Go("Any gift for an old friend?", "gift", c =>
            {
                gifted = true;
                var w = Entities.FirstOrDefault(e => Hail != null && e.Id == Hail.EntityId);
                if (w != null) DropCanistersNear(w, 1, AlienItemsIndex, 0f);
                c.Outcome = "A CANISTER DRIFTS OVER - ALIEN ITEMS";
                return null;
            }, visible: _ => !gifted),
            DialogueTree.Go("Farewell.", "bye", c => { SendWardensAway(); return null; })
        ];
        t.Add("start", who, "Small one. The currents of the between-place pulled you from your path. We felt you fall. Do not be afraid.", Main());
        t.Add("place", who, "The space between the stars, where your drives cut their corners. Once it was ours alone. Now it is shared, as was promised at the Bridge.", Main());
        t.Add("gift", who, "A seed-crystal from the hive. Your traders call it 'alien items'. We call it a lullaby. Sell it well.", Main());
        t.Add("guide", who, $"Follow the hum. When you sing your drive, it will find the shore of {sys.Name}. Go gently.");
        t.Add("bye", who, "Go gently, small one. The Bridge holds.");
        return t;
    }
}
