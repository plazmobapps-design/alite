using System.Numerics;

namespace Alite;

public enum MissionCategory
{
    MainStory,
    RomanceStory,
    MetaphysicalStory,
    DerelictStationStory,
    HeistStory,
    LeviathanStory,
    CourierMessage,
    FreightHaul,
    Smuggling,
    BountyHunt,
    VipTransport,
    BlackBoxSalvage,
    TelemetryScan,
    BlockadeRelief,
    ClassicTrumble,
    ClassicThargoidPlans,
    ClassicSupernova,
    // Repeatable procedural contracts (appended: enum values are persisted in saves)
    PassengerCharter,
    MedicalRun,
    Assassination,
    PirateNest,
    ProspectingSurvey,
    SearchAndRescue,
    ConvoyEscort,
    // Mechanic contracts (appended: enum values are persisted in saves)
    SignalTrace,
    RunnerBounty,
    ConvoyShepherd,
    RockAmbush,
    PirateToll,
    CustomsRun,
    BeaconChain,
    SalvageTow,
    ReconSurvey,
    OutpostDefense,
    // Appended later (persisted)
    RingRace,
    MiningContract,
    DebrisRun,
    CaptureAlive,
    DecoyBounty,
    TailCourier,
    DoubleCross,
    // Ground (on-foot) contracts - appended, persisted
    GroundRetrieval,
    HostageRescue,
    WarlordHit,
    BugHunt,
    GroundSabotage,
    SitePurge
}

public enum MissionObjectiveKind
{
    TravelToSystem,
    DeliverAtTargetStation,
    DestroyTarget,
    EscortOrClearZone,
    ScoopQuestCanister,
    ScanTargetCloseRange
}

public sealed class MissionInstance
{
    public string MissionId { get; set; } = "";
    public MissionCategory Category { get; set; }
    public bool IsStory { get; set; }
    /// <summary>Main Story Act I: hostile hounds spawned in the target system must be destroyed before docking counts.</summary>
    public bool MustShakeTail { get; set; }
    public int StoryAct { get; set; }
    public string StoryArcId { get; set; } = "";
    public int ArcChapter { get; set; }
    public string Title { get; set; } = "";
    public string GiverName { get; set; } = "";
    public string GiverSpecies { get; set; } = "";
    public string MissionArtKey { get; set; } = "mission_courier";
    public string CompletionArtKey { get; set; } = "";
    public string BriefingText { get; set; } = "";
    public string SuccessText { get; set; } = "";
    public int GalaxyNumber { get; set; }
    public int OriginSystemIndex { get; set; }
    public string OriginSystemName { get; set; } = "";
    public int TargetSystemIndex { get; set; }
    public string TargetSystemName { get; set; } = "";
    public bool ReturnToOrigin { get; set; }
    /// <summary>Hyperspace jumps from the giver's system to the target (0 = unknown / same system, -1 = in the next galaxy).</summary>
    public int JumpsAway { get; set; }
    public MissionObjectiveKind Objective { get; set; }
    public ShipType TargetShipType { get; set; } = ShipType.Sidewinder;
    public string TargetCallsign { get; set; } = "";
    public int RequiredCount { get; set; } = 1;
    public int CurrentCount { get; set; }
    public int QuestCargoTonnes { get; set; }
    public string QuestCargoLabel { get; set; } = "";
    public float? RemainingSeconds { get; set; }
    public long RewardCreditsTenths { get; set; }
    public double RewardKillPoints { get; set; }
    public int RewardLegalRelief { get; set; }
    public bool GrantsNavalEnergyUnit { get; set; }
    /// <summary>Accepting fits a free Galactic Hyperdrive (Main Story finale lies in the next galaxy).</summary>
    public bool GrantsGalacticHyperdrive { get; set; }
    public bool IsReadyToTurnIn { get; set; }

    // Scaling & extra encounter mechanics for procedural contracts
    public int Tier { get; set; } = 1;
    public ShipType EscortShipType { get; set; } = ShipType.Sidewinder;
    public int EscortCount { get; set; }
    public string EscortCallsign { get; set; } = "";
    public bool HasProtectee { get; set; }
    public ShipType ProtecteeShipType { get; set; } = ShipType.Boa;
    public string ProtecteeCallsign { get; set; } = "";
    public float ProtecteeHullPct { get; set; } = 100f;
    public bool PodsAreEscapePods { get; set; }
    public int RewardLegalPenalty { get; set; }

    // Mechanic contracts
    /// <summary>Runner bounty: systems the target jumps to, in order, and how far along the chase is.</summary>
    public List<int> TrailSystemIndices { get; set; } = new();
    public List<string> TrailSystemNames { get; set; } = new();
    public int TrailStep { get; set; }
    public int WaveCount { get; set; }
    public bool TollPaid { get; set; }
    public bool CustomsBusted { get; set; }

    // Ground operation: an on-foot job at the landing site of GroundSystemIndex (Human Teleport Unit, [Z] from orbit)
    public SurfaceTask GroundTask { get; set; }
    public int GroundSystemIndex { get; set; } = -1;
    public string GroundSystemName { get; set; } = "";
    public SurfaceZone GroundZone { get; set; }
    public int GroundCount { get; set; } = 1;
    public string GroundLabel { get; set; } = "";
    public bool GroundDone { get; set; }
    /// <summary>The ground job IS the contract: finishing it makes the mission ready to turn in.</summary>
    public bool GroundIsPrimary { get; set; }

    public int TurnInSystemIndex => ReturnToOrigin ? OriginSystemIndex : TargetSystemIndex;
    public string TurnInSystemName => ReturnToOrigin ? OriginSystemName : TargetSystemName;

    public string GetShortHudStatus(int currentSystemIndex)
    {
        string? ground = MissionEngine.GroundHudStatus(this, currentSystemIndex);
        if (ground != null) return ground;
        if (IsReadyToTurnIn)
        {
            string dest = TurnInSystemIndex == currentSystemIndex ? "DOCK HERE" : $"DOCK @ {TurnInSystemName}";
            return $"{Title}: {dest}";
        }

        string timer = RemainingSeconds.HasValue
            ? $" [{Math.Max(0, (int)RemainingSeconds.Value / 60)}:{Math.Max(0, (int)RemainingSeconds.Value % 60):D2}]"
            : "";

        string? mech = MissionEngine.MechanicHudStatus(this, currentSystemIndex);
        if (mech != null) return mech + timer;

        return Objective switch
        {
            MissionObjectiveKind.DeliverAtTargetStation or MissionObjectiveKind.TravelToSystem
                => $"{Title}: {TargetSystemName}{timer}",
            MissionObjectiveKind.DestroyTarget or MissionObjectiveKind.EscortOrClearZone
                => (TargetSystemIndex != currentSystemIndex
                    ? $"{Title}: FLY TO {TargetSystemName}{timer}"
                    : HasProtectee
                        ? $"{Title}: RAIDERS {CurrentCount}/{RequiredCount} | {ProtecteeCallsign} HULL {Math.Max(0, (int)ProtecteeHullPct)}%{timer}"
                        : $"{Title}: DESTROY {CurrentCount}/{RequiredCount}{timer}"),
            MissionObjectiveKind.ScoopQuestCanister
                => (TargetSystemIndex != currentSystemIndex
                    ? $"{Title}: FLY TO {TargetSystemName}{timer}"
                    : $"{Title}: SCOOP CARGO ({CurrentCount}/{RequiredCount}){timer}"),
            MissionObjectiveKind.ScanTargetCloseRange
                => (TargetSystemIndex != currentSystemIndex
                    ? $"{Title}: FLY TO {TargetSystemName}{timer}"
                    : $"{Title}: SCAN TARGET <550M{timer}"),
            _ => Title
        };
    }
}

public sealed class BarPatronOffer
{
    public string OfferId { get; init; } = "";
    public bool IsStory { get; init; }
    public int StoryAct { get; init; }
    public string StoryArcId { get; init; } = "";
    public int ArcChapter { get; init; }
    public bool IsSpecial { get; init; }
    public bool IsTrumbleOffer { get; init; }
    public string PatronName { get; init; } = "";
    public string PatronSpecies { get; init; } = "Human Colonist";
    public string ArtKey { get; init; } = "mission_courier";
    public string Headline { get; init; } = "";
    public string SummaryTag { get; init; } = "";
    public string DetailText { get; init; } = "";
    public int TargetSystemIndex { get; init; }
    public string TargetSystemName { get; init; } = "";
    public double DistanceLy { get; init; }
    public long CostTenths { get; init; }
    public long RewardCreditsTenths { get; init; }
    public double RewardKillPoints { get; init; }
    public MissionInstance? MissionTemplate { get; init; }
    /// <summary>Visible but not yet available (standing too low, or the story needs time to breathe).</summary>
    public bool IsLocked { get; init; }
    public string LockReason { get; init; } = "";
}

public sealed class MissionCompletionRecord
{
    public string Title { get; init; } = "";
    public string CategoryTag { get; init; } = "";
    public string StoryArcId { get; init; } = "";
    public bool IsStory { get; init; }
    public string ArtKey { get; init; } = "mission_courier";
    public int ArtVariantSeed { get; init; }
    public string WhatHappened { get; init; } = "";
    public string Explanation { get; init; } = "";
    public List<string> RewardLines { get; init; } = [];
    public bool ReturnToClosestStationOnAccept { get; init; }
    public string AcceptButtonLabel { get; init; } = "[ OK - CONTINUE ]";
}

public sealed class BartenderInfo
{
    public string BarName { get; init; } = "";
    public string BartenderName { get; init; } = "";
    public string BartenderSpecies { get; init; } = "Human Colonist";
    public string SpeciesLabel { get; init; } = "Human";
    public string Personality { get; init; } = "";
    public string Appearance { get; init; } = "";
    public string Backstory { get; init; } = "";
    public string SignatureDrink { get; init; } = "";
    public string Farewell { get; init; } = "";
    public int PortraitVariant { get; init; }
    public string PortraitKey { get; init; } = "";
    public int ShiftIndex { get; init; }
    public int ShiftCount { get; init; } = 1;
    public string Greeting { get; init; } = "";
    public string RumorText { get; init; } = "";
    public bool CanEraseRecord { get; init; }
    public long EraseCostTenths { get; init; } = 4000;
    public int EraseAmount { get; init; } = 15;
    public bool CanFlushTrumbles { get; init; }
    public long FlushCostTenths { get; init; } = 2500;
}

/// <summary>
/// Unified event-driven Mission Engine powering the Station Bar, 8 procedural contract types,
/// Classic C64 Elite missions (Constrictor, Thargoid Plans, Trumbles, Cougar, Supernova),
/// and the 8-Act Main Story Campaign "Echoes of the Witchspace Seed".
/// </summary>
public static partial class MissionEngine
{
    public const int MaxSideMissions = 5;

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    public static string ResolvePartnerName(CommanderState cmd)
    {
        if (!string.IsNullOrWhiteSpace(cmd.RomancePartner))
            return cmd.RomancePartner;
        return cmd.Gender == CommanderGender.Female ? "JULIAN VANCE" : "LYRA VANCE";
    }

    public static void ToggleRomancePartner(CommanderState cmd)
    {
        string cur = ResolvePartnerName(cmd);
        cmd.RomancePartner = cur.StartsWith("JULIAN", StringComparison.OrdinalIgnoreCase)
            ? "LYRA VANCE"
            : "JULIAN VANCE";
    }

    private static readonly string[] PatronFirstNames =
    [
        "Vance", "Kaelen", "Roric", "Sable", "Dax", "Talia", "Maren", "Korath",
        "Zorath", "Orin", "Lyra", "Bram", "Vex", "Nira", "Cade", "Soren"
    ];

    private static readonly string[] PirateNames =
    [
        "Dread Krell", "Marshal Vex", "Iron Jak", "Red Maren", "Gorgon Thane", "Ash Rourke", "Black Kell"
    ];

    private static readonly string[] SideSpeciesPool =
    [
        "Human Colonist", "Lizard", "Feline", "Bird", "Insect", "Frog", "Rodent", "Humanoid", "Lobster"
    ];

    public static string GetBarName(StarSystem sys, ShipType stationType)
    {
        string barKey = AssetGallery.ResolveBarKey(sys, stationType);
        switch (barKey)
        {
            case "bar_alien_bio":
            {
                string[] names = ["THE LUMINOUS HIVE", "SPORE & CHITIN LOUNGE", "AMBER NECTAR DEN", "THE XENO CANOPY"];
                return names[(sys.Seed0 + sys.Seed1) & 3];
            }
            case "bar_alien_aquatic":
            {
                string[] names = ["THE ABYSSAL BUBBLE", "TIDAL CORAL CANTINA", "PEARL DOME LOUNGE", "THE JELLYFISH ATRIUM"];
                return names[(sys.Seed0 ^ sys.Seed2) & 3];
            }
            case "bar_alien_crystal":
            {
                string[] names = ["PRISM PARADOX LOUNGE", "THE FLOATING OCTAHEDRON", "ASTRAL MIRAGE CLUB", "THE ESCHER SPIRE"];
                return names[(sys.Seed1 + sys.Index) & 3];
            }
            case "bar_anarchy":
            {
                string[] anarchyNames = ["THE BROKEN AIRLOCK", "KRYLLING'S TEETH", "BLACK CORE CANTINA", "THE VOID ANCHORAGE"];
                return anarchyNames[(sys.Seed0 ^ sys.Seed1) & 3];
            }
            case "bar_hightech":
            {
                string[] techNames = ["CHRONO OBSERVATION DECK", "QUASAR SKY-LOUNGE", "AETHER NEBULA CLUB", "THE ZENITH ATRIUM"];
                return techNames[(sys.Seed0 + sys.Seed1) & 3];
            }
            case "bar_corporate":
            {
                string[] corpNames = ["THE MERIDIAN SKY-LOUNGE", "GILDED CORE CLUB", "STARLINE EXCHANGE BAR", "ADMIRALTY LOUNGE"];
                return corpNames[(sys.Seed0 ^ sys.Economy) & 3];
            }
            case "bar_industrial":
            {
                string[] indNames = ["PISTON & PLASMA", "SMELTER'S REST", "THE ORE BIN TAPROOM", "REACTOR ALLEY"];
                return indNames[(sys.Seed1 + sys.Economy) & 3];
            }
            default:
            {
                string[] corNames = ["OLD SPACER'S ANCHOR", "THE GREENBELT TAPROOM", "THE ORBITAL HARBOR", "DRIFTER PILOT'S REST"];
                return corNames[(sys.Seed0 + sys.Index) & 3];
            }
        }
    }

    public static BartenderInfo GetBartenderInfo(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        ShipType stType = SpaceWorld.GetStationTypeForSystem(sys);
        string barName = GetBarName(sys, stType);
        // The keeper on shift tonight (a post-Bridge galaxy sometimes has a Thargoid Warden pouring in lawless space)
        var keeper = cmd.StoryEnding == "BRIDGE" && sys.Government <= 1 && (sys.Seed1 + sys.Index) % 3 == 0
            ? BartenderRoster.WardenKeeper(sys, sys.Seed0 ^ sys.Index)
            : BartenderRoster.ForStation(sys, cmd.GalaxyNumber, cmd.JumpsMade);
        string btName = keeper.Name;
        string personaGreeting = (cmd.Status switch
        {
            LegalStatus.Fugitive => keeper.GreetFugitive,
            LegalStatus.Offender => keeper.GreetOffender,
            _ => keeper.GreetClean
        }).Replace("{name}", cmd.Name);

        string greeting = cmd.StoryEnding switch
        {
            "BRIDGE" => $"Welcome back, {cmd.Name} — word of the Witchspace Peace reaches even {sys.Name}.",
            "PURGE" => $"GalCop's hero Commander {cmd.Name}! Drinks are on the house tonight.",
            "SYNDICATE" => $"Keep your lasers holstered, Void Baron {cmd.Name}. Credits talk in {barName}.",
            _ => personaGreeting
        };
        greeting = $"*{Cap(keeper.Gesture)}* \"{greeting}\"";

        if (cmd.HasRomancePerk)
            greeting = $"*{Cap(keeper.Gesture)}* \"Always a quiet corner booth waiting for you and {ResolvePartnerName(cmd)}, {cmd.Name}.\"";

        string rumor = cmd.StoryAct switch
        {
            1 => "Rumor has it an old archive courier near Labe or Liesty has been asking about Drifter Harmonic Cores.",
            2 => "Scavengers in Anarchy space near Ryedkuat pulled ancient Persephone wreckage from a grav-eddy.",
            3 => "Pilots whisper about non-hostile octagonal ships holding position in Witchspace, scanning old hulls.",
            4 => "Naval chatter says an experimental black Garrotte prototype vanished — someone staged the theft.",
            5 => "Word from high-tech Iris hubs: a GalCop Section Omega scientist is trying to defect.",
            6 => "Deep-fold beacons around high-tech worlds chime when an Origin Crystal passes within scanner range.",
            7 => "Every band in Witchspace is howling. Section Omega's cloaked Lynx is moving on the Nexus.",
            _ => FindBestTradeTip(sys, systems)
        };
        if (cmd.HasDerelictRelic)
            rumor += " Station Zero salvage crews still toast your name here.";
        else if (cmd.HasAstralPerk)
            rumor += " Astral Cartographers say your hyperspace trace barely bends Witchspace anymore.";
        else if (cmd.HasVoidHarmonyPerk)
            rumor += " Long-haul pilots swear they heard a star-whale singing along the rift lanes.";

        if (cmd.StoryAct == 1 && !cmd.ActiveMissions.Any(m => m.IsStory) && !IsMainActOneReady(cmd, sys, out string actOneWhy))
            rumor += $" Someone wants to see new Drifter pilots fly first ({actOneWhy}).";

        string arcHint = GetLockedArcRumor(cmd, sys);
        if (!string.IsNullOrEmpty(arcHint))
            rumor += " " + arcHint;

        bool canErase = cmd.LegalScore > 0 && sys.Government <= 2;
        bool canFlush = cmd.TrumbleCount > 0 && sys.Government <= 2;

        return new BartenderInfo
        {
            BarName = barName,
            BartenderName = btName,
            BartenderSpecies = keeper.Species,
            SpeciesLabel = keeper.SpeciesLabel,
            Personality = keeper.Personality,
            Appearance = keeper.Appearance,
            Backstory = keeper.Backstory,
            SignatureDrink = keeper.SignatureDrink,
            Farewell = keeper.Farewell,
            PortraitVariant = keeper.PortraitVariant,
            PortraitKey = keeper.PortraitKey,
            ShiftIndex = keeper.ShiftIndex,
            ShiftCount = keeper.ShiftCount,
            Greeting = greeting,
            RumorText = rumor,
            CanEraseRecord = canErase,
            EraseCostTenths = 4000,
            EraseAmount = 15,
            CanFlushTrumbles = canFlush,
            FlushCostTenths = 2500
        };
    }

    private static string FindBestTradeTip(StarSystem sys, StarSystem[] systems)
    {
        var neighbor = PickReachableNeighbor(sys, systems, 7.0, s => Math.Abs(s.Economy - sys.Economy) * 10 + s.DisplayTechLevel);
        if (neighbor == null)
            return "Check local Market prices carefully — Tech Level gaps make easy profit.";
        string goodHint = neighbor.Economy <= 3 ? "Food, Furs, or Luxuries" : "Computers, Machinery, or Firearms";
        return $"Traders heading to {neighbor.Name} ({StarSystem.DistanceLightYears(sys, neighbor):F1} LY) report strong margins on {goodHint}.";
    }

    public static List<BarPatronOffer> GenerateBarOffers(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        _offerJumpMap = JumpDistances(sys, systems);
        _offerGalaxy = cmd.GalaxyNumber;
        _offerSystems = systems;
        try { return GenerateBarOffersCore(cmd, sys, systems); }
        finally { _offerJumpMap = null; _offerSystems = null; }
    }

    /// <summary>Side-arc chapters: chapter 1 is one jump out, chapter 2 two, later chapters three.</summary>
    public static int ArcChapterJumps(int chapter) => Math.Clamp(chapter, 1, 3);

    // Jump counts from the bar's system while offers are being built (labels each offer with "N JUMPS")
    [ThreadStatic] private static int[]? _offerJumpMap;
    [ThreadStatic] private static int _offerGalaxy;
    [ThreadStatic] private static StarSystem[]? _offerSystems;

    private static List<BarPatronOffer> GenerateBarOffersCore(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        var offers = new List<BarPatronOffer>(6);

        // 1. Main Story Campaign Offer (Acts 1..7) - each act gated by standing and paced by jumps
        bool hasActiveStory = cmd.ActiveMissions.Any(m => m.IsStory);
        // Act I stays completely hidden (bartender hints only) until the commander has flown a little, away from home
        bool actOneHidden = cmd.StoryAct == 1 && !IsMainActOneReady(cmd, sys, out _);
        if (!hasActiveStory && cmd.StoryAct >= 1 && cmd.StoryAct <= 7 && !actOneHidden)
        {
            if (IsChapterUnlocked(cmd, "MAIN", cmd.StoryAct, out string mainWhy))
            {
                var storyOffer = BuildStoryOffer(cmd, sys, systems);
                if (storyOffer != null) offers.Add(storyOffer);
            }
            else
            {
                offers.Add(BuildLockedTeaser(cmd, "MAIN", cmd.StoryAct, mainWhy, sys));
            }
        }

        // 1B. Multi-Stage Side-Story Arcs - hidden until the commander qualifies for chapter 1 (the bartender
        // drops hints instead); once an arc is under way, a locked next chapter shows as a teaser with its reason.
        void TryArc(string arcId, int act, int maxCh, Func<BarPatronOffer?> build)
        {
            if (act < 1 || act > maxCh || cmd.ActiveMissions.Any(m => m.StoryArcId == arcId)) return;
            if (IsChapterUnlocked(cmd, arcId, act, out string why))
            {
                var o = build();
                if (o != null) offers.Add(o);
            }
            else if (act > 1)
            {
                offers.Add(BuildLockedTeaser(cmd, arcId, act, why, sys));
            }
        }
        TryArc("ROMANCE", cmd.RomanceAct, 5, () => BuildRomanceOffer(cmd, sys, systems));
        TryArc("METAPHYSICAL", cmd.MetaphysicalAct, 3, () => BuildMetaphysicalOffer(cmd, sys, systems));
        TryArc("DERELICT", cmd.DerelictAct, 3, () => BuildDerelictOffer(cmd, sys, systems));
        TryArc("HEIST", cmd.HeistAct, 3, () => BuildHeistOffer(cmd, sys, systems));
        TryArc("LEVIATHAN", cmd.LeviathanAct, 3, () => BuildLeviathanOffer(cmd, sys, systems));

        // 2. Classic C64 Exclusive: Trumbles Bar Offer (once wealthy >= 3,500 Cr / iconic >= 6,553.5 Cr)
        if (!cmd.TrumbleBought && cmd.TrumbleCount == 0 && cmd.CashTenths >= 35000 && ((sys.Seed0 + sys.Index) % 2 == 0 || cmd.CashTenths >= 65535))
        {
            offers.Add(new BarPatronOffer
            {
                OfferId = $"TRUMBLE_{cmd.GalaxyNumber}_{sys.Index}",
                IsSpecial = true,
                IsTrumbleOffer = true,
                PatronName = "Sly Whiskers Trader",
                PatronSpecies = "Rodent",
                ArtKey = "mission_trumble",
                Headline = "[CLASSIC] A CUTE LITTLE TRUMBLE",
                SummaryTag = "SPECIAL OFFER | COST: 30.0 CR",
                DetailText =
                    "\"Hey Commander... spare 30 credits? Genuine Rigelian fur-sprite! Harmless little companion for lonely cargo runs. Just keep it away from your Food canisters... maybe?\"",
                TargetSystemIndex = sys.Index,
                TargetSystemName = sys.Name,
                DistanceLy = 0.0,
                CostTenths = 300,
                RewardCreditsTenths = 0
            });
        }

        // 3. Classic C64 Special: Thargoid Plans -> Naval Energy Unit (Keerdi->Virera in Galaxy 3 OR Naval Attaché at >=128 kills)
        bool plansAvailable = !cmd.HasNavalEnergyUnit
            && !cmd.ActiveMissions.Any(m => m.Category == MissionCategory.ClassicThargoidPlans)
            && (cmd.DisplayKills >= 128 || cmd.GalaxyNumber == 2);
        if (plansAvailable && (sys.DisplayTechLevel >= 8 || sys.Government >= 5 || sys.Name == "KEERDI"))
        {
            var dest = PickClassicThargoidPlansDest(sys, systems);
            if (dest != null)
            {
                double ly = StarSystem.DistanceLightYears(sys, dest);
                var m = new MissionInstance
                {
                    MissionId = $"PLANS_{cmd.GalaxyNumber}_{sys.Index}_{dest.Index}",
                    Category = MissionCategory.ClassicThargoidPlans,
                    Title = "NAVAL KRYLL PLANS",
                    GiverName = "Admiral Brent (GalCop Navy)",
                    GiverSpecies = "Human Colonist",
                    MissionArtKey = "mission_thargoid_plans",
                    BriefingText = $"Carry captured Reaper fleet blueprints from {sys.Name} to Naval Sector HQ at {dest.Name}. Heavy Kryll hunter-killer squads will try to intercept your hyperspace lane!",
                    SuccessText = $"Naval Command secured the fleet schematics! Your ship has been retrofitted with the prototype NAVAL ENERGY UNIT.",
                    GalaxyNumber = cmd.GalaxyNumber,
                    OriginSystemIndex = sys.Index,
                    OriginSystemName = sys.Name,
                    TargetSystemIndex = dest.Index,
                    TargetSystemName = dest.Name,
                    Objective = MissionObjectiveKind.DeliverAtTargetStation,
                    QuestCargoTonnes = 1,
                    QuestCargoLabel = "Encoded Kryll Fleet Schematics",
                    RewardCreditsTenths = 45000,
                    RewardKillPoints = 32,
                    GrantsNavalEnergyUnit = true
                };
                offers.Add(BuildOfferFromMission(m, ly, "[CLASSIC] ", $"REWARD: NAVAL ENERGY UNIT + {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}"));
            }
        }

        // 4. Classic Legacy Special: Urgent Supernova Evacuation
        if (!cmd.ActiveMissions.Any(m => m.Category == MissionCategory.ClassicSupernova)
            && cmd.StandingTier >= 2
            && ((sys.Seed1 + sys.Index + cmd.MissionsCompleted) % 7 == 0))
        {
            var evacDest = PickReachableNeighbor(sys, systems, 7.0, s => s.Government * 10 + s.DisplayTechLevel);
            if (evacDest != null)
            {
                double ly = StarSystem.DistanceLightYears(sys, evacDest);
                var m = new MissionInstance
                {
                    MissionId = $"SUPERNOVA_{cmd.GalaxyNumber}_{sys.Index}_{evacDest.Index}",
                    Category = MissionCategory.ClassicSupernova,
                    Title = "SUPERNOVA EVACUATION",
                    GiverName = "Governor Helga",
                    GiverSpecies = "Humanoid",
                    MissionArtKey = "mission_supernova",
                    BriefingText = $"Solar instability in {evacDest.Name} is triggering a runaway corona eruption! Fly there immediately, dock before heat overwhelms the port, and evacuate orbital refugees.",
                    SuccessText = $"You rescued the doomed orbital crew from {evacDest.Name}'s flaring star! Admiralty pays in pure Gem Stones.",
                    GalaxyNumber = cmd.GalaxyNumber,
                    OriginSystemIndex = sys.Index,
                    OriginSystemName = sys.Name,
                    TargetSystemIndex = evacDest.Index,
                    TargetSystemName = evacDest.Name,
                    Objective = MissionObjectiveKind.DeliverAtTargetStation,
                    RemainingSeconds = 540f,
                    RewardCreditsTenths = 35000,
                    RewardKillPoints = 10
                };
                offers.Add(BuildOfferFromMission(m, ly, "[EMERGENCY] ", $"REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)} + GEM BOUNTY"));
            }
        }

        // 5. Repeatable procedural contracts: count, danger and pay scale with standing; mix depends on the local system
        foreach (var side in BuildContractOffers(cmd, sys, systems))
        {
            if (!cmd.ActiveMissions.Any(a => a.MissionId == side.OfferId))
                offers.Add(side);
        }

        return offers.Select(o => ScaleFixedOfferReward(cmd, o)).ToList();
    }

    internal static BarPatronOffer? BuildStoryOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int act = cmd.StoryAct;
        // Each act lies one jump further out than the last (act N = N jumps from the giver);
        // the finale is across the galactic rift, in the next galaxy.
        bool finale = act >= 7;
        int targetGalaxy = finale ? (cmd.GalaxyNumber + 1) % 8 : cmd.GalaxyNumber;
        StarSystem[] targetSystems = finale ? GalaxyGenerator.GenerateGalaxy(targetGalaxy) : systems;
        StarSystem from = finale ? targetSystems[0] : sys;   // a galactic jump arrives at system 0
        int jumps = finale ? 1 : Math.Clamp(act, 1, 6);
        StarSystem? target = act switch
        {
            2 => PickSystemAtJumps(from, targetSystems, jumps, s => (s.Name == "RYEDKUAT" ? 500 : 0) + (7 - s.Government) * 20),
            3 => PickSystemAtJumps(from, targetSystems, jumps, s => (s.Name is "ZOONKE" or "DISA" ? 400 : 0) + s.DisplayTechLevel * 5),
            4 => PickSystemAtJumps(from, targetSystems, jumps, s => s.Economy * 10 + (s.Index != sys.Index ? 20 : 0), pickRank: 1),
            5 => PickSystemAtJumps(from, targetSystems, jumps, s => s.DisplayTechLevel * 15 + s.Government * 10),
            6 or 7 => PickSystemAtJumps(from, targetSystems, jumps, s => s.DisplayTechLevel * 10 + (7 - s.Government) * 5, pickRank: 2),
            _ => PickSystemAtJumps(from, targetSystems, jumps, s => (s.Name == "LIESTY" ? 500 : 0) + s.DisplayTechLevel * 10)
        };
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(from, target);

        MissionInstance m = act switch
        {
            1 => new MissionInstance
            {
                MissionId = $"STORY_ACT_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MainStory,
                IsStory = true,
                StoryAct = 1,
                Title = "ACT I: GHOST IN THE STATIC",
                GiverName = "Dr. Mara Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_main_act1_static",
                BriefingText = $"\"Wait — that harmonic hum in your Drifter Mk III... where did you get that drive core, {cmd.Name}? Someone flagged your hull signature on the dark band. Carry this cipher shard to {target.Name} before black-ops interceptors catch you.\"",
                SuccessText = "Encrypted resonance verified! The shard decoded an ancient ship manifest: CSVS PERSEPHONE. Meet your next contact in any Cantina.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DeliverAtTargetStation,
                TargetShipType = ShipType.EagleMk2,
                TargetCallsign = "BLACK-OPS HOUND",
                RewardCreditsTenths = 6000,
                RewardKillPoints = 6
            },
            2 => new MissionInstance
            {
                MissionId = $"STORY_ACT_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MainStory,
                IsStory = true,
                StoryAct = 2,
                Title = "ACT II: WRECK OF THE PERSEPHONE",
                GiverName = "Archivist Orin",
                GiverSpecies = "Humanoid",
                MissionArtKey = "mission_story_persephone",
                BriefingText = $"\"Your Drifter's stabilizer came from the 29th-century pioneer ship PERSEPHONE. Its wreckage surfaced inside {target.Name}. Jump there, fight off scavengers, and scoop the PERSEPHONE ORIGIN CRYSTAL!\"",
                SuccessText = "Logs recovered! Shocking truth: the Persephone tore open a living Witchspace Seed — spawning the first Kryll from your ancestor's neural imprint!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                ReturnToOrigin = true,
                Objective = MissionObjectiveKind.ScoopQuestCanister,
                TargetShipType = ShipType.KraitMk2,
                TargetCallsign = "SCAVENGER RAIDER",
                QuestCargoTonnes = 1,
                QuestCargoLabel = "Persephone Origin Crystal",
                RewardCreditsTenths = 12000,
                RewardKillPoints = 14
            },
            3 => new MissionInstance
            {
                MissionId = $"STORY_ACT_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RingRace,   // the Warden's trial: a ring race
                IsStory = true,
                StoryAct = 3,
                Title = "ACT III: THE SHIP THAT WATCHES",
                GiverName = "Dr. Mara Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_main_act3_warden",
                BriefingText = $"\"Your Origin Crystal is echoing in Witchspace! Not all Kryll are Reapers — a Warden scout waits in {target.Name}, and it will not speak to just anyone. It has strung a chain of harmonic resonance rings across the void: THE WARDEN'S TRIAL. Thread every ring in order before the resonance fades, and it will open a channel to you.\"",
                SuccessText = "Harmonic handshake complete! The Warden transmitted coordinates to the Witchspace Nexus — and exposed GalCop's covert Section Omega!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,   // completed only by the race
                TargetShipType = ShipType.Thargoid,
                TargetCallsign = NoKillCallsign,
                RequiredCount = 11,
                Tier = 3,
                RewardCreditsTenths = 18000,
                RewardKillPoints = 24
            },
            4 => new MissionInstance
            {
                MissionId = $"STORY_ACT_4_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MainStory,
                IsStory = true,
                StoryAct = 4,
                Title = "ACT IV: THE GARROTTE CIPHER",
                GiverName = "Commander Blake (GalCop Int)",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "mission_constrictor",
                BriefingText = $"\"Section Omega stole our missile-immune black-ops prototype GARROTTE and loaded a Mycoid biological warhead aboard it! Track and destroy the Garrotte last seen in {target.Name}!\"",
                SuccessText = "The stolen Garrotte has been vaporized! Its telemetry reveals Omega already shipped the master warhead toward an Iris stronghold.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DestroyTarget,
                TargetShipType = ShipType.Constrictor,
                TargetCallsign = "OMEGA GARROTTE",
                RequiredCount = 1,
                RewardCreditsTenths = 50000,
                RewardKillPoints = 256
            },
            5 => new MissionInstance
            {
                MissionId = $"STORY_ACT_5_G{cmd.GalaxyNumber}",
                Category = MissionCategory.ConvoyShepherd,   // escort the defector's ship to safe space
                IsStory = true,
                StoryAct = 5,
                Title = "ACT V: THE MYCOID CONSPIRACY",
                GiverName = "Technician Kaelen (Defector)",
                GiverSpecies = "Feline",
                MissionArtKey = "story_main_act5_mycoid",
                BriefingText = $"\"Section Omega will weaponize YOUR Origin Key to trigger Mycoid xenocide across Witchspace! My Bison will meet you on the station lane at {target.Name} - escort me into the station's safe space. Omega will throw three waves of hunters at us, and the last one brings their UNION CORVETTE!\"",
                SuccessText = "Defector safe! The Warden Seed Spire key-codes are unlocked — and the Admiralty grant covers the final Nexus expedition.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.EscortOrClearZone,
                TargetShipType = ShipType.FederalCorvette,   // joins the last wave as the OMEGA INQUISITOR
                TargetCallsign = NoKillCallsign,
                RequiredCount = 1,
                HasProtectee = true,
                ProtecteeShipType = ShipType.Python,
                ProtecteeCallsign = "KAELEN'S BISON",
                EscortShipType = ShipType.Vulture,
                EscortCallsign = "OMEGA HUNTER",
                EscortCount = 2,
                WaveCount = 3,
                Tier = 4,
                RewardCreditsTenths = 50000,
                RewardKillPoints = 64
            },
            6 => new MissionInstance
            {
                MissionId = $"STORY_ACT_6_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MainStory,
                IsStory = true,
                StoryAct = 6,
                Title = "ACT VI: THE ORIGIN KEY",
                GiverName = "Warden Resonance Relay",
                GiverSpecies = "Kryll",
                MissionArtKey = "mission_story_nexus",
                BriefingText = $"\"The Witchspace Seed spire is fracturing over {target.Name}. Break through Reaper drone patrols, fly within 550m of the SEED RESONANCE BEACON to align your Drifter's Harmonic Core, and dock to lock coordinates!\"",
                SuccessText = "Origin Core synchronized! Only Section Omega's black-ops strike flagship stands between you and the final Nexus Choice.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.SeedSpire,
                TargetCallsign = "WITCHSPACE NEXUS SPIRE",
                RewardCreditsTenths = 75000,
                RewardKillPoints = 80
            },
            _ => new MissionInstance
            {
                MissionId = $"STORY_ACT_7_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MainStory,
                IsStory = true,
                StoryAct = 7,
                Title = "ACT VII: THE NEXUS CHOICE",
                GiverName = "Echoes Finale Command",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_main_act7_cougar",
                BriefingText = $"\"Section Omega's radar-cloaked stealth flagship — the legendary LYNX — is descending on {target.Name}! Defeat the Cloaked Lynx, dock inside any Cantina, and decide the fate of Humans and Kryll forever!\"",
                SuccessText = "The Cloaked Lynx is defeated! Return to the Cantina briefing terminal to choose the fate of Witchspace.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DestroyTarget,
                TargetShipType = ShipType.Cougar,
                TargetCallsign = "OMEGA CLOAKED LYNX",
                RequiredCount = 1,
                RewardCreditsTenths = 100000,
                RewardKillPoints = 150
            }
        };
        m.StoryArcId = "MAIN";
        m.ArcChapter = act;
        if (finale)
        {
            m.GalaxyNumber = targetGalaxy;
            m.JumpsAway = -1;
            m.GrantsGalacticHyperdrive = true;
            m.BriefingText += $" [GALAXY {targetGalaxy + 1}: the Admiralty fits a GALACTIC HYPERDRIVE - press [G] in flight to cross, then one jump to {target.Name}.]";
        }
        else
        {
            m.JumpsAway = JumpsBetween(sys, target, systems);
            if (m.JumpsAway > 1)
                m.BriefingText += $" [{m.JumpsAway} HYPERSPACE JUMPS - plot your route on the chart and keep fuel for every hop.]";
        }
        m.BriefingText += MainActDemandLine(act);

        return BuildOfferFromMission(m, ly, "[MAIN STORY] ", $"ACT {act}/7 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer? BuildRomanceOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int ch = cmd.RomanceAct;
        string partner = ResolvePartnerName(cmd);
        bool isLyra = !partner.StartsWith("JULIAN", StringComparison.OrdinalIgnoreCase);
        string portraitKey = isLyra ? "story_romance_lyra" : "story_romance_julian";
        string shortPartner = isLyra ? "Lyra" : "Julian";

        var target = PickSystemAtJumps(sys, systems, ArcChapterJumps(ch), s => s.Economy * 8 + s.DisplayTechLevel, pickRank: ch + 1);
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(sys, target);

        MissionInstance m = ch switch
        {
            1 => new MissionInstance
            {
                MissionId = $"ARC_ROMANCE_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RomanceStory,
                StoryArcId = "ROMANCE",
                ArcChapter = 1,
                Title = $"ROMANCE I: CAPTAIN {shortPartner.ToUpperInvariant()}",
                GiverName = $"Capt. {shortPartner} Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = portraitKey,
                BriefingText = $"\"Buy me a drink, {cmd.Name}? Look — I'm Captain {shortPartner} Vance, flying an Royal Courier two bays down. Two syndicate Condors tagged my tail out of {target.Name}. Fly escort with me there and clear my pursuers — maybe we'll see what else sparks between jumps.\"",
                SuccessText = $"\"{cmd.Name}, you handled those Condors like a poet! Meet me back at any Cantina bar when you're ready for a quieter sky.\"",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.EscortOrClearZone,
                TargetShipType = ShipType.Vulture,
                TargetCallsign = "SYNDICATE PURSUER",
                RequiredCount = 1,
                RewardCreditsTenths = 50000,
                RewardKillPoints = 12
            },
            2 => new MissionInstance
            {
                MissionId = $"ARC_ROMANCE_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RomanceStory,
                StoryArcId = "ROMANCE",
                ArcChapter = 2,
                Title = "ROMANCE II: ROSE NEBULA RENDEZVOUS",
                GiverName = $"Capt. {shortPartner} Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_romance_nebula",
                BriefingText = $"\"I reserved an orbital observation lane over {target.Name} — rose-gold dust clouds, zero Admiralty traffic. Bring a crate of Starlight Vintage (1t) with you, shake off an obsessed ex-corsair trying to ruin our evening, and drift within 550m of my Courier's beacon.\"",
                SuccessText = $"Side by side in silence above the Rose Nebula... {shortPartner} transmitted an encrypted private call-sign: just for you, {cmd.Name}.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.ImperialCourier,
                TargetCallsign = "STARLIGHT BEACON",
                QuestCargoTonnes = 1,
                QuestCargoLabel = "Starlight Vintage",
                RewardCreditsTenths = 85000,
                RewardKillPoints = 14
            },
            3 => new MissionInstance
            {
                MissionId = $"ARC_ROMANCE_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RomanceStory,
                StoryArcId = "ROMANCE",
                ArcChapter = 3,
                Title = "ROMANCE III: VOW AMONG THE STARS",
                GiverName = $"Capt. {shortPartner} Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_romance_vow",
                BriefingText = $"\"Baron Vex took my courier contract as a blood insult — his armored Royal Clipper is closing on {target.Name} to silence me for good! Stand beside me, destroy Vex's Clipper, and no shadow in space will ever come between us again.\"",
                SuccessText = $"Baron Vex's Clipper is stardust! With the bounty lifted forever, {shortPartner} whispered: 'Meet me at the Cantina — I booked somewhere quiet, far from lasers and GalCop.'",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DestroyTarget,
                TargetShipType = ShipType.ImperialClipper,
                TargetCallsign = "BARON VEX'S CLIPPER",
                RequiredCount = 1,
                RewardCreditsTenths = 150000,
                RewardKillPoints = 40
            },
            4 => new MissionInstance
            {
                MissionId = $"ARC_ROMANCE_4_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RomanceStory,
                StoryArcId = "ROMANCE",
                ArcChapter = 4,
                Title = "ROMANCE IV: THE AURORA SUITE",
                GiverName = $"Capt. {shortPartner} Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_romance_aurora",
                BriefingText = $"\"No syndicates, no warrants — just one evening beneath the emerald glass aurora dome over {target.Name}. Bring 1t of Silk & Star-Orchids, shake off one stubborn rival scout spying on our lane, and dock beside my private suite.\"",
                SuccessText = $"Candlelight reflected in rose-gold aurorae across the glass dome. Hours slipped past like light-years — and {shortPartner} asked for one last quiet midnight flight together before dawn.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DeliverAtTargetStation,
                TargetShipType = ShipType.EagleMk2,
                TargetCallsign = "JEALOUS RIVAL",
                QuestCargoTonnes = 1,
                QuestCargoLabel = "Silk & Star-Orchids",
                RewardCreditsTenths = 120000,
                RewardKillPoints = 10
            },
            _ => new MissionInstance
            {
                MissionId = $"ARC_ROMANCE_5_G{cmd.GalaxyNumber}",
                Category = MissionCategory.RomanceStory,
                StoryArcId = "ROMANCE",
                ArcChapter = 5,
                Title = "ROMANCE V: DAWN ABOVE THE STARS",
                GiverName = $"Capt. {shortPartner} Vance",
                GiverSpecies = "Human Colonist",
                MissionArtKey = "story_romance_nebula",
                CompletionArtKey = isLyra ? "story_romance_finale_lyra" : "story_romance_finale_julian",
                BriefingText = $"\"Meet me in the silent twilight ring over {target.Name}, {cmd.Name}. Drift gently within 550m of my Courier so our canopies share the same starlight — then dock into my private orbital hangar for the night.\"",
                SuccessText = $"Dawn broke warm and golden across the panoramic suite viewport — two half-finished champagne flutes, soft nebula glow, and {shortPartner}'s warm, knowing smile over a bare shoulder. Everything went better than either of you ever dreamed.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.ImperialCourier,
                TargetCallsign = $"{shortPartner.ToUpperInvariant()}'S COURIER",
                RewardCreditsTenths = 200000,
                RewardKillPoints = 25
            }
        };

        return BuildOfferFromMission(m, ly, "[ROMANCE] ", $"CH {ch}/5 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer? BuildMetaphysicalOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int ch = cmd.MetaphysicalAct;
        var target = PickSystemAtJumps(sys, systems, ArcChapterJumps(ch), s => s.DisplayTechLevel * 12 + (s.Seed0 & 15), pickRank: ch);
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(sys, target);

        MissionInstance m = ch switch
        {
            1 => new MissionInstance
            {
                MissionId = $"ARC_META_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MetaphysicalStory,
                StoryArcId = "METAPHYSICAL",
                ArcChapter = 1,
                Title = "MYSTERY I: THE BLIND CARTOGRAPHER",
                GiverName = "The Cartographer",
                GiverSpecies = "Humanoid",
                MissionArtKey = "story_meta_seer",
                BriefingText = $"\"Eight galaxies? No, traveler {cmd.Name} — there is a Ninth, folded inside the pauses between your hyperspace jumps. I have watched you fly this exact route a thousand times. Carry this brass astrolabe shard to {target.Name} if you wish to remember why.\"",
                SuccessText = "Upon docking, the astrolabe rings chime with impossible harmonics — painting a duplicate transponder echo with YOUR own Drifter's serial number!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DeliverAtTargetStation,
                RewardCreditsTenths = 55000,
                RewardKillPoints = 4
            },
            2 => new MissionInstance
            {
                MissionId = $"ARC_META_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MetaphysicalStory,
                StoryArcId = "METAPHYSICAL",
                ArcChapter = 2,
                Title = "MYSTERY II: MIRROR OF THE SELF",
                GiverName = "The Cartographer",
                GiverSpecies = "Humanoid",
                MissionArtKey = "story_meta_mirror",
                BriefingText = $"\"Your own transponder just arrived ahead of you in {target.Name}. Jump there, approach the luminous phantom Drifter Mk III shimmering in the void, and hold within 550m WITHOUT firing. Listen to the log you have not recorded yet.\"",
                SuccessText = $"As the scan completes, the phantom Drifter dissolves into golden equations — revealing an unmapped Astral Monolith waiting outside normal time.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.CobraMk3,
                TargetCallsign = $"ECHO OF {cmd.Name}",
                RewardCreditsTenths = 100000,
                RewardKillPoints = 8
            },
            _ => new MissionInstance
            {
                MissionId = $"ARC_META_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.MetaphysicalStory,
                StoryArcId = "METAPHYSICAL",
                ArcChapter = 3,
                Title = "MYSTERY III: THE ASTRAL MONOLITH",
                GiverName = "The Cartographer",
                GiverSpecies = "Humanoid",
                MissionArtKey = "story_meta_monolith",
                BriefingText = $"\"The impossible stands open over {target.Name}: an ancient ASTRAL MONOLITH weaving starlight into geometry. Push past the sentinel drones, approach the towering luminous structure within 680m to synchronize your Witchspace compass, and wake from the loop.\"",
                SuccessText = $"Time unfolds gently around your canopy. You unlocked ASTRAL SIGHT (-15% Hyperspace Fuel Cost permanently)!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.AstralMonolith,
                TargetCallsign = "ASTRAL MONOLITH",
                RewardCreditsTenths = 180000,
                RewardKillPoints = 35
            }
        };

        return BuildOfferFromMission(m, ly, "[METAPHYSICAL] ", $"CH {ch}/3 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer? BuildDerelictOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int ch = cmd.DerelictAct;
        var target = PickSystemAtJumps(sys, systems, ArcChapterJumps(ch), s => (7 - s.Government) * 15 + s.Economy * 5, pickRank: ch + 2);
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(sys, target);

        MissionInstance m = ch switch
        {
            1 => new MissionInstance
            {
                MissionId = $"ARC_DERELICT_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.DerelictStationStory,
                StoryArcId = "DERELICT",
                ArcChapter = 1,
                Title = "STATION ZERO I: THE GHOST SIGNAL",
                GiverName = "Diver Bram",
                GiverSpecies = "Rodent",
                MissionArtKey = "story_derelict_station",
                BriefingText = $"\"Ninety years dark, Commander. No lights, no docking chimes — just one dead amber distress pulse repeating from an uncharted Bastion hulk near {target.Name}. Deliver these hydro-scanner codes to my salvage contact at {target.Name}'s port before rival wreckers lock the sector.\"",
                SuccessText = "Codes verified! Your nav-computer now carries the exact deep-space drift vector for dead STATION ZERO.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DeliverAtTargetStation,
                RewardCreditsTenths = 60000,
                RewardKillPoints = 6
            },
            2 => new MissionInstance
            {
                MissionId = $"ARC_DERELICT_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.DerelictStationStory,
                StoryArcId = "DERELICT",
                ArcChapter = 2,
                Title = "STATION ZERO II: SILENT HULL BREACH",
                GiverName = "Diver Bram",
                GiverSpecies = "Rodent",
                MissionArtKey = "story_derelict_corridor",
                BriefingText = $"\"STATION ZERO is tumbling off-grid in {target.Name}! Its reactors died decades ago, yet rogue automated defense drones still fire on sight. Approach the giant dark derelict station itself within 680m to scan its sealed airlock telemetry — watch for collisions — then dock!\"",
                SuccessText = "Spine-chilling corridors mapped! The final crew log reads: 'Reactor poisoned — ejected the Cryo-Vault before sealing all bays.'",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.Bastion,
                TargetCallsign = "STATION ZERO [DERELICT]",
                RewardCreditsTenths = 120000,
                RewardKillPoints = 22
            },
            _ => new MissionInstance
            {
                MissionId = $"ARC_DERELICT_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.DerelictStationStory,
                StoryArcId = "DERELICT",
                ArcChapter = 3,
                Title = "STATION ZERO III: THE CRYO-VAULT",
                GiverName = "Diver Bram",
                GiverSpecies = "Rodent",
                MissionArtKey = "story_derelict_vault",
                BriefingText = $"\"Rival wreckers traced our ping to STATION ZERO over {target.Name}! Jump back beside the dead station hulk, fight past the scavenger Scorpion guarding it, and magnetic-scoop the glowing STATION ZERO CRYO-VAULT pod (<120m) before they crack it open!\"",
                SuccessText = $"Cryo-Vault recovered intact! Ancient Star-Forge alloys retrofit your Drifter — unlocking STATION ZERO RELIC (-12% Collision Damage) + 22,000 Cr!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScoopQuestCanister,
                TargetShipType = ShipType.KraitMk2,
                TargetCallsign = "WRECK CONDOR",
                QuestCargoTonnes = 1,
                QuestCargoLabel = "Station Zero Cryo-Vault",
                RewardCreditsTenths = 220000,
                RewardKillPoints = 35
            }
        };

        return BuildOfferFromMission(m, ly, "[DERELICT] ", $"CH {ch}/3 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer? BuildHeistOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int ch = cmd.HeistAct;
        var target = PickSystemAtJumps(sys, systems, ArcChapterJumps(ch), s => s.Government * 15 + s.DisplayTechLevel, pickRank: ch + 3);
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(sys, target);

        MissionInstance m = ch switch
        {
            1 => new MissionInstance
            {
                MissionId = $"ARC_HEIST_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.HeistStory,
                StoryArcId = "HEIST",
                ArcChapter = 1,
                Title = "CRIMSON VAULT I: CASING THE LANE",
                GiverName = "Sable (Master Thief)",
                GiverSpecies = "Feline",
                MissionArtKey = "story_heist_convoy",
                BriefingText = $"\"GalBank is moving unminted Crimson Bullion through {target.Name}, {cmd.Name}. Fly there, skim within 550m of the armored WALRUS bullion carrier to skim its security ciphers cleanly, then dock without turning the lane into a warzone.\"",
                SuccessText = "Clean frequency skim! Sable's crew has cracked the first two vault locks.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.Boa,
                TargetCallsign = "GALBANK CONVOY",
                RewardCreditsTenths = 75000,
                RewardKillPoints = 6
            },
            2 => new MissionInstance
            {
                MissionId = $"ARC_HEIST_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.HeistStory,
                StoryArcId = "HEIST",
                ArcChapter = 2,
                Title = "CRIMSON VAULT II: RED LASER BREACH",
                GiverName = "Sable (Master Thief)",
                GiverSpecies = "Feline",
                MissionArtKey = "story_heist_breach",
                BriefingText = $"\"Phase two: slip 2t of Vault Decoy Cores inside {target.Name}'s corporate port to scramble their orbital vault beacons. Expect GalCop Customs Marshals at the perimeter — fly cool and dock clean!\"",
                SuccessText = "Decoys planted! The next bullion train is jumping blind without backup!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DeliverAtTargetStation,
                TargetShipType = ShipType.Viper,
                TargetCallsign = "CUSTOMS INTERCEPTOR",
                QuestCargoTonnes = 2,
                QuestCargoLabel = "Vault Decoy Cores",
                RewardCreditsTenths = 110000,
                RewardKillPoints = 10
            },
            _ => new MissionInstance
            {
                MissionId = $"ARC_HEIST_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.HeistStory,
                StoryArcId = "HEIST",
                ArcChapter = 3,
                Title = "CRIMSON VAULT III: THE BIG SCORE",
                GiverName = "Sable (Master Thief)",
                GiverSpecies = "Feline",
                MissionArtKey = "story_heist_vault",
                BriefingText = $"\"Showtime, partner! Our malware just dumped the CRIMSON BULLION POD into {target.Name} space — but a heavy UNION CORVETTE VAULT DREADNOUGHT is guarding the prize! Outgun or evade the dreadnought, scoop the pod (<120m), and dock for 30,000 Cr!\"",
                SuccessText = $"LEGENDARY HEIST COMPLETE! 30,000 Cr in laundered bullion wired straight to your Commander ledger!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScoopQuestCanister,
                TargetShipType = ShipType.VaultBarge,
                TargetCallsign = "VAULT DREADNOUGHT",
                QuestCargoTonnes = 2,
                QuestCargoLabel = "Crimson Bullion Pod",
                RewardCreditsTenths = 300000,
                RewardKillPoints = 60
            }
        };

        return BuildOfferFromMission(m, ly, "[HEIST] ", $"CH {ch}/3 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer? BuildLeviathanOffer(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int ch = cmd.LeviathanAct;
        var target = PickSystemAtJumps(sys, systems, ArcChapterJumps(ch), s => s.Economy * 10 + (s.Seed1 & 15), pickRank: ch + 4);
        if (target == null) return null;
        double ly = StarSystem.DistanceLightYears(sys, target);

        MissionInstance m = ch switch
        {
            1 => new MissionInstance
            {
                MissionId = $"ARC_LEV_1_G{cmd.GalaxyNumber}",
                Category = MissionCategory.LeviathanStory,
                StoryArcId = "LEVIATHAN",
                ArcChapter = 1,
                Title = "LEVIATHAN I: SONG IN THE STATIC",
                GiverName = "Naturalist Talia",
                GiverSpecies = "Bird",
                MissionArtKey = "story_leviathan_nebula",
                BriefingText = $"\"Every acoustic sensor in {target.Name} is humming like whale-song in vacuum! A mythical living NEBULA LEVIATHAN — older than GalCop — is migrating there. Approach within 550m to record its harmonic bio-aura WITHOUT harming it.\"",
                SuccessText = "Bio-song recorded! The ancient creature pulsed warm teal bioluminescence back at your cockpit canopy!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScanTargetCloseRange,
                TargetShipType = ShipType.StarLeviathan,
                TargetCallsign = "NEBULA LEVIATHAN",
                RewardCreditsTenths = 70000,
                RewardKillPoints = 6
            },
            2 => new MissionInstance
            {
                MissionId = $"ARC_LEV_2_G{cmd.GalaxyNumber}",
                Category = MissionCategory.LeviathanStory,
                StoryArcId = "LEVIATHAN",
                ArcChapter = 2,
                Title = "LEVIATHAN II: HUNTERS OF THE RIFT",
                GiverName = "Naturalist Talia",
                GiverSpecies = "Bird",
                MissionArtKey = "story_leviathan_poachers",
                BriefingText = $"\"Void-poachers tracked our whale-song to {target.Name}! Two heavily armed Corsair harpoon gunships are closing to harvest its core. Jump there now and destroy BOTH poachers before the gentle giant is wounded!\"",
                SuccessText = "Poachers routed! Safe inside the nebula nursery, the Leviathan begins weaving a rare star-crystal in gratitude.",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.DestroyTarget,
                TargetShipType = ShipType.CorsairGunship,
                TargetCallsign = "IVORY POACHER",
                RequiredCount = 2,
                RewardCreditsTenths = 140000,
                RewardKillPoints = 28
            },
            _ => new MissionInstance
            {
                MissionId = $"ARC_LEV_3_G{cmd.GalaxyNumber}",
                Category = MissionCategory.LeviathanStory,
                StoryArcId = "LEVIATHAN",
                ArcChapter = 3,
                Title = "LEVIATHAN III: GIFT OF THE STAR-PEARL",
                GiverName = "Naturalist Talia",
                GiverSpecies = "Bird",
                MissionArtKey = "story_leviathan_crystal",
                BriefingText = $"\"The Leviathan has shed a luminous HARMONIC STAR-PEARL into deep space near {target.Name}! Drive off one greedy corsair trying to steal it, scoop the Star-Pearl (<120m), and dock to harmonize your ship's thermal scoops forever!\"",
                SuccessText = $"The Star-Pearl resonates into your Drifter's hull — unlocking VOID HARMONY (+50% Fuel Scoop Speed & -25% Sun Overheating)!",
                GalaxyNumber = cmd.GalaxyNumber,
                OriginSystemIndex = sys.Index,
                OriginSystemName = sys.Name,
                TargetSystemIndex = target.Index,
                TargetSystemName = target.Name,
                Objective = MissionObjectiveKind.ScoopQuestCanister,
                TargetShipType = ShipType.CorsairGunship,
                TargetCallsign = "RIFT CORSAIR",
                QuestCargoTonnes = 1,
                QuestCargoLabel = "Harmonic Star-Pearl",
                RewardCreditsTenths = 160000,
                RewardKillPoints = 20
            }
        };

        return BuildOfferFromMission(m, ly, "[LEVIATHAN] ", $"CH {ch}/3 | REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
    }

    private static BarPatronOffer BuildOfferFromMission(MissionInstance m, double ly, string headlinePrefix, string summaryTag)
    {
        if (_offerSystems != null && m.GalaxyNumber == _offerGalaxy && m.GroundTask == SurfaceTask.None)
            AttachStoryGround(m, _offerSystems);
        if (m.JumpsAway == 0 && _offerJumpMap != null && m.GalaxyNumber == _offerGalaxy
            && m.TargetSystemIndex >= 0 && m.TargetSystemIndex < _offerJumpMap.Length)
            m.JumpsAway = Math.Max(0, _offerJumpMap[m.TargetSystemIndex]);
        return new BarPatronOffer
        {
            OfferId = m.MissionId,
            IsStory = m.IsStory,
            StoryAct = m.StoryAct,
            StoryArcId = m.StoryArcId,
            ArcChapter = m.ArcChapter,
            IsSpecial = m.Category is MissionCategory.ClassicThargoidPlans or MissionCategory.ClassicSupernova
                || (!m.IsStory && !string.IsNullOrEmpty(m.StoryArcId)),
            PatronName = m.GiverName,
            PatronSpecies = m.GiverSpecies,
            ArtKey = m.MissionArtKey,
            Headline = headlinePrefix + m.Title,
            SummaryTag = m.JumpsAway != 0
                ? (m.JumpsAway < 0 ? $"{summaryTag} | {JumpsLabel(m.JumpsAway)}" : $"{summaryTag} | {JumpsLabel(m.JumpsAway)} | {ly:F1} LY")
                : $"{summaryTag} | {ly:F1} LY",
            DetailText = m.BriefingText,
            TargetSystemIndex = m.TargetSystemIndex,
            TargetSystemName = m.TargetSystemName,
            DistanceLy = ly,
            RewardCreditsTenths = m.RewardCreditsTenths,
            RewardKillPoints = m.RewardKillPoints,
            MissionTemplate = m
        };
    }

    public static bool AcceptOffer(CommanderState cmd, BarPatronOffer offer, out string message)
    {
        if (offer.IsTrumbleOffer)
        {
            if (cmd.CashTenths < offer.CostTenths)
            {
                message = "NOT ENOUGH CREDITS FOR A TRUMBLE!";
                return false;
            }
            if (cmd.TrumbleBought || cmd.TrumbleCount > 0)
            {
                message = "YOU ALREADY OWN A TRUMBLE!";
                return false;
            }
            cmd.CashTenths -= offer.CostTenths;
            cmd.TrumbleBought = true;
            cmd.TrumbleCount = 1;
            message = "PURCHASED 1 ADORABLE TRUMBLE FOR 30.0 CR!";
            return true;
        }

        if (offer.IsLocked)
        {
            message = string.IsNullOrEmpty(offer.LockReason) ? "NOT AVAILABLE YET" : offer.LockReason;
            return false;
        }

        if (offer.MissionTemplate == null)
        {
            message = "INVALID CONTRACT";
            return false;
        }

        var tmpl = offer.MissionTemplate;
        if (cmd.ActiveMissions.Any(m => m.MissionId == tmpl.MissionId))
        {
            message = "CONTRACT ALREADY ACTIVE";
            return false;
        }
        if (tmpl.IsStory && cmd.ActiveMissions.Any(m => m.IsStory))
        {
            message = "ACTIVE STORY MISSION ALREADY IN PROGRESS";
            return false;
        }
        if (!string.IsNullOrEmpty(tmpl.StoryArcId) && cmd.ActiveMissions.Any(m => m.StoryArcId == tmpl.StoryArcId))
        {
            message = "CHAPTER FROM THIS STORY ARC ALREADY ACTIVE";
            return false;
        }
        if (!tmpl.IsStory && cmd.ActiveMissions.Count(m => !m.IsStory) >= MaxSideMissions)
        {
            message = $"MAX {MaxSideMissions} SIDE MISSIONS FULL!";
            return false;
        }
        if (tmpl.QuestCargoTonnes > 0 && tmpl.Objective != MissionObjectiveKind.ScoopQuestCanister && cmd.FreeCargoTonnes < tmpl.QuestCargoTonnes)
        {
            message = $"NEED {tmpl.QuestCargoTonnes}T FREE CARGO HOLD SPACE!";
            return false;
        }

        if (tmpl.StoryArcId == "ROMANCE" && string.IsNullOrEmpty(cmd.RomancePartner))
        {
            cmd.RomancePartner = ResolvePartnerName(cmd);
        }

        cmd.ActiveMissions.Add(tmpl);
        message = $"ACCEPTED: {tmpl.Title}";
        if (tmpl.GrantsGalacticHyperdrive && !cmd.HasGalacticHyperdrive)
        {
            cmd.HasGalacticHyperdrive = true;
            message += " | GALACTIC HYPERDRIVE FITTED";
        }
        if (tmpl.GroundTask != SurfaceTask.None && !cmd.HasHumanTeleport)
        {
            cmd.HasHumanTeleport = true;
            message += " | HUMAN TELEPORT UNIT FITTED";
        }
        return true;
    }

    public static bool AbandonMission(CommanderState cmd, string missionId, out string message)
    {
        int idx = cmd.ActiveMissions.FindIndex(m => m.MissionId == missionId);
        if (idx < 0)
        {
            message = "MISSION NOT FOUND";
            return false;
        }
        var m = cmd.ActiveMissions[idx];
        if (m.IsStory)
        {
            message = "MAIN STORY MISSION CANNOT BE ABANDONED";
            return false;
        }
        cmd.ActiveMissions.RemoveAt(idx);
        cmd.MissionsFailed++;
        message = $"ABANDONED: {m.Title}";
        return true;
    }

    public static void ApplyEndingChoice(CommanderState cmd, string endingKey, out string message)
        => ApplyEndingChoice(cmd, endingKey, out message, out _);

    public static void ApplyEndingChoice(CommanderState cmd, string endingKey, out string message, out MissionCompletionRecord endingRecord)
    {
        cmd.PendingEndingChoice = false;
        cmd.StoryAct = 8;
        cmd.StoryEnding = endingKey;
        if (!cmd.StoryFlags.Contains($"ENDING_{endingKey}"))
            cmd.StoryFlags.Add($"ENDING_{endingKey}");

        switch (endingKey)
        {
            case "BRIDGE":
                cmd.HasNavalEnergyUnit = true;
                cmd.HasEnergyUnit = true;
                cmd.CashTenths += 200000;
                cmd.KillPoints += 250;
                message = "ENDING A: THE BRIDGE - WITCHSPACE SEALED & NAVAL CORE ALIGNED!";
                endingRecord = new MissionCompletionRecord
                {
                    Title = "FINALE: THE WITCHSPACE BRIDGE",
                    CategoryTag = "[MAIN STORY FINALE]",
                    StoryArcId = "MAIN",
                    IsStory = true,
                    ArtKey = "story_ending_bridge",
                    WhatHappened = "You harmonized your Drifter Mk III's Origin Key with the Warden spires. Calm emerald resonance rippled across the Eight Galaxies, silencing Reaper hostility and opening peaceful co-existence.",
                    Explanation = "The Campaign Epilogue (Act VIII) is now active across the universe. Bartenders and starports will remember your peacekeeper legend while you keep flying freely.",
                    RewardLines =
                    [
                        "+20,000.0 CR PEACEKEEPER GRANT",
                        "+250 COMBAT RATING POINTS",
                        "UNLOCKED: PROTOTYPE NAVAL ENERGY UNIT (MAX SHIELD & ENERGY REGEN)"
                    ]
                };
                break;
            case "PURGE":
                cmd.LegalScore = 0;
                cmd.CashTenths += 250000;
                cmd.KillPoints += 500;
                message = "ENDING B: THE PURGE - GALCOP ADMIRALTY SALUTES YOUR VICTORY (+25,000 CR)!";
                endingRecord = new MissionCompletionRecord
                {
                    Title = "FINALE: THE MYCOID PURGE",
                    CategoryTag = "[MAIN STORY FINALE]",
                    StoryArcId = "MAIN",
                    IsStory = true,
                    ArtKey = "story_ending_purge",
                    WhatHappened = "GalCop's Mycoid containment wave swept through the Nexus spire, shattering hostile Reaper dreadnoughts before another armada could cross into human space.",
                    Explanation = "GalCop Command declared you a fleet hero and cleared your criminal transponder record cleanly across all systems.",
                    RewardLines =
                    [
                        "+25,000.0 CR ADMIRALTY BOUNTY",
                        "+500 COMBAT RATING POINTS",
                        "FULL GALACTIC LEGAL PARDON (CLEAN)"
                    ]
                };
                break;
            default:
                cmd.StoryEnding = "SYNDICATE";
                cmd.CashTenths += 400000;
                cmd.KillPoints += 200;
                message = "ENDING C: VOID BARON - OUTLAW FORTUNE SECURED (+40,000 CR)!";
                endingRecord = new MissionCompletionRecord
                {
                    Title = "FINALE: REIGN OF THE VOID BARON",
                    CategoryTag = "[MAIN STORY FINALE]",
                    StoryArcId = "MAIN",
                    IsStory = true,
                    ArtKey = "story_ending_syndicate",
                    WhatHappened = "You seized Section Omega's black-ops Nexus vault keys and auctioned ancient Witchspace navigation ciphers to the highest Anarchy syndicates in the frontier.",
                    Explanation = "The Eight Galaxies now whisper your name in every smuggler den from Ryedkuat to Labe. Your outlaw fortune awaits!",
                    RewardLines =
                    [
                        "+40,000.0 CR SYNDICATE FORTUNE",
                        "+200 COMBAT RATING POINTS",
                        "TITLE UNLOCKED: VOID BARON"
                    ]
                };
                break;
        }
    }

    public static void OnSystemEntered(
        CommanderState cmd,
        StarSystem sys,
        StarSystem[] systems,
        SpaceWorld world,
        bool isWitchspace)
    {
        world.IsSupernovaSystem = false;
        world.ActiveScanProgress = 0f;
        world.ActiveScanTargetName = "";
        cmd.JumpsMade++;
        ResetMechanicState();
        if (!isWitchspace) SpawnBetrayalHunters(cmd, world);

        // Classic C64 Trumbles multiplication on hyperspace jump!
        if (cmd.TrumbleCount > 0 && !isWitchspace)
        {
            int eaten = 0;
            if (cmd.CargoHold[0] > 0) // Food commodity index 0
            {
                eaten = Math.Min(cmd.CargoHold[0], Math.Max(1, cmd.TrumbleCount / 3));
                cmd.CargoHold[0] -= eaten;
            }
            int bonus = cmd.CargoHold[0] > 0 || eaten > 0 ? 2 : 1;
            cmd.TrumbleCount = Math.Min(24, cmd.TrumbleCount * bonus + 1);
            world.SetMessage(eaten > 0
                ? $"TRUMBLES ATE {eaten}T FOOD & MULTIPLIED ({cmd.TrumbleCount})!"
                : $"TRUMBLES MULTIPLIED IN HYPERSPACE ({cmd.TrumbleCount})!", 3.6f);
        }

        foreach (var m in cmd.ActiveMissions)
        {
            if (m.GalaxyNumber != cmd.GalaxyNumber) continue;

            if (m.Category == MissionCategory.ClassicSupernova && m.TargetSystemIndex == sys.Index)
            {
                world.IsSupernovaSystem = true;
                world.SetMessage("WARNING: SUPERNOVA CORONA EXPANDING - DOCK FAST!", 4.0f);
            }

            if (m.IsReadyToTurnIn || m.TargetSystemIndex != sys.Index) continue;
            SpawnEncounterIntoSite(cmd, m, world, allowSite: !isWitchspace, fromLaunch: false);
        }
    }

    /// <summary>Launching inside a mission's target system: its unfinished encounter is still out there.</summary>
    public static void OnLaunched(CommanderState cmd, StarSystem sys, SpaceWorld world)
    {
        ResetMechanicState();
        foreach (var m in cmd.ActiveMissions)
        {
            if (m.GalaxyNumber != cmd.GalaxyNumber || m.IsReadyToTurnIn || m.TargetSystemIndex != sys.Index) continue;
            // Deliveries are done at the dock - except Act I, whose hounds are still waiting outside
            if (m.Objective is MissionObjectiveKind.DeliverAtTargetStation or MissionObjectiveKind.TravelToSystem && !m.MustShakeTail
                && m.Category != MissionCategory.DoubleCross) continue; // deliveries happen at the dock (the broker still waits outside)
            SpawnEncounterIntoSite(cmd, m, world, allowSite: true, fromLaunch: true);
        }
    }

    /// <summary>Spawns a mission's encounter, then parks it at a site out in the system (unless it belongs on the commander's tail).</summary>
    private static void SpawnEncounterIntoSite(CommanderState cmd, MissionInstance m, SpaceWorld world, bool allowSite, bool fromLaunch)
    {
        int before = world.Entities.Count;
        string msgBefore = world.StatusMessage;
        SpawnMissionEncounter(cmd, m, world);
        var spawned = world.Entities.Skip(before).ToList();
        if (!allowSite || spawned.Count == 0 || m.MustShakeTail) return;

        MissionSiteKind kind = m.Objective is MissionObjectiveKind.DeliverAtTargetStation or MissionObjectiveKind.TravelToSystem
            ? MissionSiteKind.Route : MissionSiteKind.Remote;
        var station = world.Entities.FirstOrDefault(e => e.IsStation);
        if (station == null) return;

        var rng = new Random(StableHash(m.MissionId) ^ (cmd.JumpsMade * 7919) ^ (fromLaunch ? 0x5A5A : 0));
        Vector3 sitePos = ChooseMissionSitePosition(world, station.Position, kind, fromLaunch, rng);
        if (m.Category == MissionCategory.ConvoyShepherd)
        {
            // The convoy meets you on the last stretch of the lane, ~12 km out from the station
            Vector3 back = station.Position.LengthSquared() > 1f ? -Vector3.Normalize(station.Position) : -Vector3.UnitZ;
            if (fromLaunch) back = Vector3.Normalize(world.PlanetPos - station.Position);
            Vector3 lat = Vector3.Normalize(Vector3.Cross(MathF.Abs(back.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, back));
            sitePos = station.Position + back * 12000f + lat * 1500f;
            kind = MissionSiteKind.Route;
        }
        Vector3 centre = Vector3.Zero;
        foreach (var e in spawned) centre += e.Position;
        centre /= spawned.Count;

        string reveal = world.StatusMessage != msgBefore ? world.StatusMessage : $"ARRIVED AT {MissionSiteLabel(m)}";
        string label = MissionSiteLabel(m);
        var site = world.CreateMissionSite(m.MissionId, label, kind, sitePos, spawned, centre, reveal);
        ConfigureMechanicSite(m, site, world, rng);
        string mechMsg = MarkedMessage(m, site, sitePos.Length() / 1000f);
        if (mechMsg.Length > 0) { world.SetMessage(mechMsg, 4.6f); return; }
        world.SetMessage(kind == MissionSiteKind.Route
            ? $"{label} ON THE STATION LANE - {(sitePos.Length() / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM"
            : $"{label} MARKED ON SCANNER - {(sitePos.Length() / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM", 4.2f);
    }

    private static int StableHash(string s)
    {
        unchecked
        {
            int h = 17;
            foreach (char c in s) h = h * 31 + c;
            return h & 0x7FFFFFFF;
        }
    }

    private static string MissionSiteLabel(MissionInstance m) => m.Objective switch
    {
        MissionObjectiveKind.ScanTargetCloseRange => "SCAN SITE",
        MissionObjectiveKind.ScoopQuestCanister => "SALVAGE FIELD",
        MissionObjectiveKind.EscortOrClearZone => m.HasProtectee ? "CONVOY" : "COMBAT ZONE",
        MissionObjectiveKind.DestroyTarget => "TARGET",
        _ => "INTERCEPT POINT"
    };

    /// <summary>
    /// Route sites sit on the lane to the station; remote sites are well off it, so the commander has to turn away
    /// and go looking. Both keep clear of planet, sun and station.
    /// </summary>
    private static Vector3 ChooseMissionSitePosition(SpaceWorld world, Vector3 stationPos, MissionSiteKind kind, bool fromLaunch, Random rng)
    {
        Vector3 lane = fromLaunch ? Vector3.Normalize(world.PlanetPos) : Vector3.Normalize(stationPos);
        float laneLen = fromLaunch ? 40000f : stationPos.Length();
        Vector3 u = Vector3.Normalize(Vector3.Cross(MathF.Abs(lane.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, lane));
        Vector3 v = Vector3.Cross(lane, u);
        Vector3 origin = fromLaunch ? stationPos : Vector3.Zero;

        Vector3 best = origin + lane * laneLen * 0.5f + u * 15000f;
        for (int tries = 0; tries < 16; tries++)
        {
            float ang = rng.NextSingle() * MathF.Tau;
            Vector3 lateral = u * MathF.Cos(ang) + v * MathF.Sin(ang) * 0.6f;
            Vector3 p = kind == MissionSiteKind.Route
                ? origin + lane * laneLen * (0.35f + rng.NextSingle() * 0.25f) + lateral * (600f + rng.NextSingle() * 1800f)
                : origin + lane * laneLen * (0.15f + rng.NextSingle() * 0.6f) + lateral * (11000f + rng.NextSingle() * 17000f);

            if (Vector3.Distance(p, world.PlanetPos) < world.PlanetRadius + 8000f) continue;
            if (Vector3.Distance(p, world.SunPos) < world.SunRadius + 12000f) continue;
            if (Vector3.Distance(p, stationPos) < 9000f) continue;
            if (p.Length() < SpaceWorld.MissionSiteRevealRange + 3000f) continue;
            return p;
        }
        return best;
    }

    private static void SpawnMissionEncounter(CommanderState cmd, MissionInstance m, SpaceWorld world)
    {
        if (IsProceduralContract(m) || IsMechanicContract(m))   // Main Story acts can use contract mechanics too
        {
            SpawnProceduralContractEncounter(cmd, m, world);
            return;
        }

        if (m.Objective == MissionObjectiveKind.DeliverAtTargetStation)
        {
            if (m.Category == MissionCategory.ClassicThargoidPlans)
            {
                SpawnMissionShip(world, ShipType.Thargoid, m, new Vector3(-950f, 340f, 3100f), hostile: true, "REAPER INTERCEPTOR");
                SpawnMissionShip(world, ShipType.Thargon, m, new Vector3(820f, -260f, 2900f), hostile: true, "REAPER DRONE");
            }
            else if (m.Category == MissionCategory.Smuggling)
            {
                SpawnMissionShip(world, ShipType.Viper, m, new Vector3(1100f, 320f, 3200f), hostile: true, "CUSTOMS PATROL");
            }
            else if (m.Category is MissionCategory.VipTransport or MissionCategory.MainStory or MissionCategory.HeistStory or MissionCategory.RomanceStory)
            {
                SpawnMissionShip(world, m.TargetShipType, m, new Vector3(-980f, 250f, 3300f), hostile: true, m.TargetCallsign);
            }
            m.IsReadyToTurnIn = true;
        }
        else if (m.Objective is MissionObjectiveKind.DestroyTarget or MissionObjectiveKind.EscortOrClearZone)
        {
            if (m.StoryArcId == "ROMANCE")
            {
                var wingman = SpawnMissionShip(world, ShipType.ImperialCourier, m, new Vector3(420f, 110f, 2050f), hostile: false, ResolvePartnerName(cmd));
                wingman.Speed = 160f;
            }

            int remaining = Math.Max(1, m.RequiredCount - m.CurrentCount);
            for (int k = 0; k < remaining; k++)
            {
                Vector3 pos = new(-1100f + k * 1450f, (k % 2 == 0 ? 280f : -260f), 3200f + k * 420f);
                var boss = SpawnMissionShip(world, m.TargetShipType, m, pos, hostile: true, m.TargetCallsign);
                if (m.TargetShipType == ShipType.Cougar)
                {
                    boss.IsCloaked = true;
                    SpawnMissionShip(world, ShipType.ImperialClipper, m, pos + new Vector3(450f, 180f, 320f), hostile: true, "OMEGA ESCORT");
                }
                else if (m.Objective == MissionObjectiveKind.EscortOrClearZone)
                {
                    string wingCall = m.StoryArcId == "ROMANCE" ? "SYNDICATE RAIDER" : "OMEGA STRIKER";
                    SpawnMissionShip(world, ShipType.Vulture, m, pos + new Vector3(520f, -220f, 350f), hostile: true, wingCall);
                }
            }
            world.SetMessage($"MISSION TARGET DETECTED: {m.TargetCallsign}!", 3.2f);
        }
        else if (m.Objective == MissionObjectiveKind.ScoopQuestCanister)
        {
            if (m.StoryArcId == "DERELICT")
            {
                var hulk = SpawnMissionShip(world, ShipType.Bastion, m, new Vector3(520f, 180f, 2650f), hostile: false, "STATION ZERO [DERELICT]");
                hulk.IsDerelictStation = true;
                hulk.IsStation = false;
                hulk.Speed = 0f;
                hulk.RollRate = 0.055f;
            }
            else if (m.StoryArcId == "LEVIATHAN")
            {
                var giant = SpawnMissionShip(world, ShipType.StarLeviathan, m, new Vector3(-900f, 260f, 3200f), hostile: false, "NEBULA LEVIATHAN");
                giant.IsCloaked = true;
                giant.Speed = 24f;
            }

            var pod = world.SpawnShip(ShipType.CargoCanister, new Vector3(220f, 110f, 2350f), hostile: false, "MISSION SALVAGE");
            pod.IsCanister = true;
            pod.IsMissionTarget = true;
            pod.MissionId = m.MissionId;
            pod.Callsign = m.QuestCargoLabel.ToUpperInvariant();
            pod.Speed = 8f;

            SpawnMissionShip(world, m.TargetShipType, m, new Vector3(-860f, 220f, 2850f), hostile: true, m.TargetCallsign);
            world.SetMessage($"SALVAGE POD LOCATED - SCOOP AT <120M!", 3.2f);
        }
        else if (m.Objective == MissionObjectiveKind.ScanTargetCloseRange)
        {
            var beacon = SpawnMissionShip(world, m.TargetShipType, m, new Vector3(260f, 110f, 2750f), hostile: false, m.TargetCallsign);
            beacon.IsScanTarget = true;
            beacon.Speed = 18f;

            if (m.StoryArcId == "DERELICT")
            {
                beacon.IsDerelictStation = true;
                beacon.IsStation = false;
                beacon.Speed = 0f;
                beacon.RollRate = 0.065f;
                SpawnMissionShip(world, ShipType.Sidewinder, m, new Vector3(-820f, 240f, 3050f), hostile: true, "ROGUE DEFENSE DRONE");
                SpawnMissionShip(world, ShipType.EagleMk2, m, new Vector3(880f, -210f, 3150f), hostile: true, "ROGUE DEFENSE DRONE");
            }
            else if (m.StoryArcId == "METAPHYSICAL" && m.ArcChapter == 3)
            {
                beacon.IsDerelictStation = true;
                beacon.IsStation = false;
                beacon.IsCloaked = true;
                beacon.Speed = 0f;
                beacon.RollRate = 0.045f;
                SpawnMissionShip(world, ShipType.Thargon, m, new Vector3(-920f, 280f, 3100f), hostile: true, "MONOLITH SENTINEL");
                SpawnMissionShip(world, ShipType.Thargon, m, new Vector3(860f, -240f, 3150f), hostile: true, "MONOLITH SENTINEL");
            }
            else if (m.StoryArcId == "METAPHYSICAL" && m.ArcChapter == 2)
            {
                beacon.IsCloaked = true;
                beacon.Speed = 28f;
            }
            else if (m.StoryArcId == "LEVIATHAN")
            {
                beacon.IsCloaked = true;
                beacon.Speed = 24f;
            }
            else if (m.StoryArcId == "ROMANCE" && m.ArcChapter == 2)
            {
                SpawnMissionShip(world, ShipType.KraitMk2, m, new Vector3(-980f, 250f, 3250f), hostile: true, "CORSAIR RIVAL");
            }
            else if (m.IsStory)
            {
                ShipType amb = m.StoryAct == 6 ? ShipType.Thargoid : ShipType.Vulture;
                SpawnMissionShip(world, amb, m, new Vector3(-1150f, 320f, 3400f), hostile: true, m.StoryAct == 6 ? "REAPER GUARD" : "OMEGA CONDOR");
            }

            string rangeLabel = beacon.IsDerelictStation ? "680M" : "550M";
            world.SetMessage($"SCAN TARGET AHEAD: HOLD <{rangeLabel} FROM {m.TargetCallsign}", 3.6f);
        }

        if (m.StoryArcId == "MAIN")
            SpawnMainStoryReinforcements(m, world);
    }

    private static SpaceEntity SpawnMissionShip(
        SpaceWorld world,
        ShipType type,
        MissionInstance m,
        Vector3 pos,
        bool hostile,
        string callsign)
    {
        var e = world.SpawnShip(type, pos, hostile, hostile ? m.Title : "");
        e.MissionId = m.MissionId;
        e.IsMissionTarget = true;
        e.Callsign = callsign;
        return e;
    }

    public static void OnShipDestroyed(CommanderState cmd, SpaceEntity victim, SpaceWorld world)
    {
        if (string.IsNullOrEmpty(victim.MissionId)) return;
        var m = cmd.ActiveMissions.FirstOrDefault(x => x.MissionId == victim.MissionId);
        if (m == null) return;
        if (OnMechanicShipDestroyed(cmd, m, victim, world)) return;

        if (victim.IsMissionProtectee)
        {
            if (!m.IsReadyToTurnIn)
            {
                cmd.ActiveMissions.Remove(m);
                cmd.MissionsFailed++;
                world.SetMessage(m.IsStory
                    ? $"{m.ProtecteeCallsign} DESTROYED - {m.Title.Split(':')[0]} FAILED. THE CONTACT WILL TRY AGAIN IN A CANTINA"
                    : $"{m.ProtecteeCallsign} DESTROYED - CONVOY CONTRACT FAILED!", 4f);
            }
            return;
        }

        if (victim.IsMissionEscort && m.Objective is MissionObjectiveKind.DestroyTarget or MissionObjectiveKind.EscortOrClearZone)
            return; // wingmen and bodyguards don't count toward the contract

        if (victim.IsScanTarget && !m.IsReadyToTurnIn)
        {
            // Rescue safeguard: if story/arc scan target destroyed early, extract telemetry cleanly
            if (m.IsStory || !string.IsNullOrEmpty(m.StoryArcId))
            {
                m.IsReadyToTurnIn = true;
                world.SetMessage($"EMERGENCY TELEMETRY EXTRACTED - DOCK AT {m.TurnInSystemName}!", 3.5f);
            }
            else
            {
                cmd.ActiveMissions.Remove(m);
                cmd.MissionsFailed++;
                world.SetMessage("SCAN TARGET DESTROYED - CONTRACT FAILED!", 3.0f);
            }
            return;
        }

        if (m.Objective is MissionObjectiveKind.DestroyTarget or MissionObjectiveKind.EscortOrClearZone)
        {
            if (victim.Callsign == m.TargetCallsign || m.Objective == MissionObjectiveKind.DestroyTarget)
            {
                m.CurrentCount++;
                if (m.CurrentCount >= m.RequiredCount)
                {
                    m.IsReadyToTurnIn = true;
                    world.SetMessage($"OBJECTIVE COMPLETE! DOCK AT {m.TurnInSystemName}", 3.5f);
                }
            }
        }
    }

    public static void OnCanisterScooped(CommanderState cmd, SpaceEntity canister, SpaceWorld world)
    {
        if (string.IsNullOrEmpty(canister.MissionId)) return;
        var m = cmd.ActiveMissions.FirstOrDefault(x => x.MissionId == canister.MissionId);
        if (m == null || m.Objective != MissionObjectiveKind.ScoopQuestCanister) return;

        m.CurrentCount++;
        if (m.CurrentCount >= m.RequiredCount)
        {
            m.IsReadyToTurnIn = true;
            world.SetMessage($"RECOVERED {m.QuestCargoLabel.ToUpperInvariant()}! DOCK AT {m.TurnInSystemName}", 3.5f);
        }
    }

    public static void OnSpaceUpdate(float dt, CommanderState cmd, SpaceWorld world)
    {
        // Classic C64 Trumbles cure: skim close to Sun until Cabin Temp >= 85!
        if (cmd.TrumbleCount > 0 && world.CabinTemp >= 85f)
        {
            int cleared = cmd.TrumbleCount;
            cmd.TrumbleCount = 0;
            world.PendingEventDebriefs.Add(new MissionCompletionRecord
            {
                Title = "TRUMBLES INFESTATION CLEARED!",
                CategoryTag = "[CLASSIC EVENT]",
                ArtKey = "mission_trumble",
                WhatHappened = $"Intense solar corona heat flushed all {cleared} Trumbles out of your Drifter Mk III's vents and cargo bay. Your hull and Food canisters are clean again!",
                Explanation = "Press OK / ACCEPT below to vent cabin heat and automatically jump straight to the closest Orbital Station's Safe Zone approach.",
                RewardLines =
                [
                    $"CLEARED ALL {cleared} TRUMBLES FROM SHIP",
                    "CABIN TEMPERATURE RESTORED TO SAFE LEVELS",
                    "AUTO-JUMP TO CLOSEST ORBITAL STATION APPROACH"
                ],
                ReturnToClosestStationOnAccept = true,
                AcceptButtonLabel = "[ OK - RETURN TO STATION ]"
            });
            world.SetMessage("SOLAR HEAT CLEARED TRUMBLES FROM HULL!", 4.0f);
        }

        world.UpdateMissionSites();
        UpdateMissionMechanics(dt, cmd, world);
        UpdateConvoyProtection(dt, cmd, world);
        UpdateMainStoryDemands(cmd, world);
        UpdateReaperHive(dt, cmd, world);

        // Countdown timers
        for (int i = cmd.ActiveMissions.Count - 1; i >= 0; i--)
        {
            var m = cmd.ActiveMissions[i];
            if (m.IsReadyToTurnIn || !m.RemainingSeconds.HasValue) continue;
            m.RemainingSeconds -= dt;
            if (m.RemainingSeconds <= 0f)
            {
                cmd.ActiveMissions.RemoveAt(i);
                cmd.MissionsFailed++;
                world.SetMessage($"CONTRACT EXPIRED: {m.Title}", 3.2f);
            }
        }

        // Close-range scan progress (< 550m for ships, < 680m for giant derelict/monolith stations)
        SpaceEntity? scanTarget = null;
        foreach (var e in world.Entities)
        {
            float maxScanDist = e.IsDerelictStation ? 680f : 550f;
            if (e.IsScanTarget && e.Position.Length() <= maxScanDist)
            {
                scanTarget = e;
                break;
            }
        }

        if (scanTarget != null)
        {
            world.ActiveScanTargetName = string.IsNullOrEmpty(scanTarget.Callsign)
                ? scanTarget.Blueprint.Name.ToUpperInvariant()
                : scanTarget.Callsign;
            var scanMission = cmd.ActiveMissions.FirstOrDefault(x => x.MissionId == scanTarget.MissionId);
            float scanRate = 1f / ScanSecondsFor(scanMission);
            world.ActiveScanKind = SpaceWorld.ScanSoundKindFor(scanTarget);
            world.ActiveScanJammed = false;
            if (scanMission?.StoryArcId == "MAIN" && IsScanJammed(scanTarget, world))
            {
                world.ActiveScanJammed = true;
                scanRate *= 0.5f;
                world.ActiveScanTargetName += " [JAMMED]";
            }
            world.ActiveScanProgress = MathF.Min(1f, world.ActiveScanProgress + dt * scanRate);

            if (world.ActiveScanProgress >= 1f)
            {
                var m = scanMission;
                world.NotifyScanComplete();
                if (m != null && !m.IsReadyToTurnIn && OnMechanicScanComplete(m, world, scanTarget))
                {
                    scanTarget.IsScanTarget = false;
                    world.ActiveScanProgress = 0f;
                    return;
                }
                if (m != null && !m.IsReadyToTurnIn)
                {
                    m.CurrentCount = m.RequiredCount;
                    m.IsReadyToTurnIn = true;
                    world.SetMessage($"SCAN COMPLETE! DOCK TO COMPLETE {m.Title}", 4.0f);
                }
                scanTarget.IsScanTarget = false;
                world.ActiveScanProgress = 0f;
            }
        }
        else
        {
            world.ActiveScanProgress = MathF.Max(0f, world.ActiveScanProgress - dt * 0.6f);
            if (world.ActiveScanProgress <= 0f) world.ActiveScanTargetName = "";
        }
    }

    public static string OnDocked(
        CommanderState cmd,
        StarSystem sys,
        SpaceWorld world,
        List<MissionCompletionRecord>? completedOut = null)
    {
        var messages = new List<string>();
        for (int i = cmd.ActiveMissions.Count - 1; i >= 0; i--)
        {
            var m = cmd.ActiveMissions[i];
            if (GroundPending(m)) continue;   // the on-foot part still has to be done
            bool turnInHere = m.IsReadyToTurnIn && (m.TurnInSystemIndex == sys.Index || !string.IsNullOrEmpty(m.StoryArcId));
            bool directDelivery = !m.IsReadyToTurnIn
                && m.Objective is MissionObjectiveKind.DeliverAtTargetStation or MissionObjectiveKind.TravelToSystem
                && m.GalaxyNumber == cmd.GalaxyNumber
                && m.TargetSystemIndex == sys.Index;

            if (!turnInHere && !directDelivery) continue;

            int tierBefore = cmd.StandingTier;
            cmd.CashTenths += m.RewardCreditsTenths;
            cmd.KillPoints += m.RewardKillPoints;
            if (m.RewardLegalRelief > 0)
                cmd.LegalScore = Math.Max(0, cmd.LegalScore - m.RewardLegalRelief);
            if (m.RewardLegalPenalty > 0)
                cmd.LegalScore += m.RewardLegalPenalty;
            if (m.GrantsNavalEnergyUnit)
            {
                cmd.HasNavalEnergyUnit = true;
                cmd.HasEnergyUnit = true;
            }
            if (m.Category == MissionCategory.ClassicSupernova)
                cmd.CargoHold[15] += 2; // +2g Gem Stones bonus

            cmd.MissionsCompleted++;
            cmd.ActiveMissions.RemoveAt(i);

            var rewardLines = new List<string>
            {
                $"+{MarketDatabase.FormatCredits(m.RewardCreditsTenths)} CREDITS"
            };
            if (m.RewardKillPoints > 0)
                rewardLines.Add($"+{m.RewardKillPoints:0.#} COMBAT RATING POINTS");
            if (m.RewardLegalRelief > 0)
                rewardLines.Add($"-{m.RewardLegalRelief} LEGAL RECORD PENALTY");
            if (m.GrantsNavalEnergyUnit)
                rewardLines.Add("UNLOCKED: PROTOTYPE NAVAL ENERGY UNIT");
            if (m.Category == MissionCategory.ClassicSupernova)
                rewardLines.Add("+2G GEM STONES LOADED IN HOLD");
            if (m.RewardLegalPenalty > 0)
                rewardLines.Add($"+{m.RewardLegalPenalty} LEGAL RECORD (GALCOP WANTS A WORD)");
            rewardLines.Add(cmd.NextStandingReputation > 0
                ? $"REPUTATION {cmd.Reputation}/{cmd.NextStandingReputation} - STANDING: {cmd.Standing.ToUpperInvariant()}"
                : $"REPUTATION {cmd.Reputation} - STANDING: {cmd.Standing.ToUpperInvariant()}");
            if (cmd.StandingTier > tierBefore)
                rewardLines.Add($"STANDING UP: {cmd.Standing.ToUpperInvariant()} - NEW CONTACTS & HARDER, RICHER WORK");

            string explanation;
            string catTag = m.IsStory
                ? "[MAIN STORY]"
                : m.StoryArcId switch
                {
                    "ROMANCE" => "[ROMANCE ARC]",
                    "METAPHYSICAL" => "[METAPHYSICAL ARC]",
                    "DERELICT" => "[STATION ZERO ARC]",
                    "HEIST" => "[CRIMSON HEIST ARC]",
                    "LEVIATHAN" => "[LEVIATHAN ARC]",
                    _ => m.Category is MissionCategory.ClassicThargoidPlans or MissionCategory.ClassicSupernova
                        ? "[CLASSIC]"
                        : "[CONTRACT COMPLETE]"
                };

            if (m.IsStory)
            {
                if (!cmd.StoryFlags.Contains($"ACT_{m.StoryAct}_DONE"))
                    cmd.StoryFlags.Add($"ACT_{m.StoryAct}_DONE");

                if (m.StoryAct == 7)
                {
                    cmd.PendingEndingChoice = true;
                    explanation = "Main Story climax reached! Open ANY Station Cantina [B] now to make the final 3-way choice deciding the fate of Humans and Kryll.";
                    messages.Add($"ACT VII COMPLETE! VISIT CANTINA [B] FOR FINAL CHOICE");
                }
                else
                {
                    cmd.StoryAct = Math.Min(8, m.StoryAct + 1);
                    MarkChapterCompleted(cmd, "MAIN", m.StoryAct);
                    explanation = $"Main Story Act {cmd.StoryAct} is next. Dr. Vance will reach out after {MainActCooldownJumps(m.StoryAct)} hyperspace jumps and {MainActContractsBetween(m.StoryAct)} more completed contracts - live the trader's life in between."
                        + (RequiredTier("MAIN", cmd.StoryAct) > cmd.StandingTier ? $" It also requires {CommanderState.StandingName(RequiredTier("MAIN", cmd.StoryAct)).ToUpperInvariant()} standing." : "");
                    messages.Add($"{m.Title} COMPLETE (+{MarketDatabase.FormatCredits(m.RewardCreditsTenths)})");
                }
            }
            else if (!string.IsNullOrEmpty(m.StoryArcId))
            {
                string flag = $"{m.StoryArcId}_CH{m.ArcChapter}_DONE";
                if (!cmd.StoryFlags.Contains(flag)) cmd.StoryFlags.Add(flag);
                MarkChapterCompleted(cmd, m.StoryArcId);

                string perkMsg = "";
                explanation = m.ArcChapter < 3
                    ? $"Chapter {m.ArcChapter + 1} of this storyline continues in any Station Cantina [B] once you've made {ArcChapterCooldownJumps} more hyperspace jumps (and if your standing allows)."
                    : $"Storyline Complete! All rewards have been permanently applied to your Commander profile.";

                switch (m.StoryArcId)
                {
                    case "ROMANCE":
                        cmd.RomanceAct = Math.Min(6, m.ArcChapter + 1);
                        if (m.ArcChapter < 5)
                        {
                            explanation = $"Chapter {m.ArcChapter + 1}/5 of your romance with {ResolvePartnerName(cmd)} continues in a Station Cantina [B] after {ArcChapterCooldownJumps} more hyperspace jumps - absence makes the heart grow fonder.";
                        }
                        else
                        {
                            cmd.HasRomancePerk = true;
                            perkMsg = " | UNLOCKED: CO-PILOT SHIELD BOND!";
                            rewardLines.Add($"PERK: CO-PILOT {ResolvePartnerName(cmd)} (+30% SHIELD RECHARGE)");
                            explanation = $"Romance Complete! Everything went wonderfully — {ResolvePartnerName(cmd)} is now your lifelong partner & co-pilot, boosting shield recharge by +30% in flight and greeting you warmly in every Cantina!";
                        }
                        break;
                    case "METAPHYSICAL":
                        cmd.MetaphysicalAct = Math.Min(4, m.ArcChapter + 1);
                        if (m.ArcChapter >= 3)
                        {
                            cmd.HasAstralPerk = true;
                            perkMsg = " | UNLOCKED: ASTRAL SIGHT (-15% JUMP FUEL)!";
                            rewardLines.Add("PERK: ASTRAL SIGHT (-15% HYPERSPACE FUEL COST)");
                            explanation = "Arc Complete! Your Drifter now slips smoothly between Witchspace currents, cutting hyperspace jump fuel usage by 15% permanently.";
                        }
                        break;
                    case "DERELICT":
                        cmd.DerelictAct = Math.Min(4, m.ArcChapter + 1);
                        if (m.ArcChapter >= 3)
                        {
                            cmd.HasDerelictRelic = true;
                            perkMsg = " | UNLOCKED: STATION ZERO RELIC (-12% COLLISION DMG)!";
                            rewardLines.Add("PERK: STATION ZERO ALLOY (-12% IMPACT & COLLISION DMG)");
                            explanation = "Arc Complete! Ancient Cryo-Vault alloys fortify your Drifter hull, reducing incoming hull & shield impact damage by 12% permanently.";
                        }
                        break;
                    case "HEIST":
                        cmd.HeistAct = Math.Min(4, m.ArcChapter + 1);
                        if (m.ArcChapter >= 3)
                        {
                            cmd.HasCrimsonVaultLoot = true;
                            perkMsg = " | VAULT JACKPOT SECURED!";
                            rewardLines.Add("TITLE: CRIMSON VAULT MASTER THIEF");
                            explanation = "Arc Complete! All 30,000 Cr in laundered Crimson Bullion has cleared onto your Commander disk ledger cleanly.";
                        }
                        break;
                    case "LEVIATHAN":
                        cmd.LeviathanAct = Math.Min(4, m.ArcChapter + 1);
                        if (m.ArcChapter >= 3)
                        {
                            cmd.HasVoidHarmonyPerk = true;
                            perkMsg = " | UNLOCKED: VOID HARMONY (+50% SCOOP / COOLER)!";
                            rewardLines.Add("PERK: VOID HARMONY (+50% FUEL SCOOP SPEED & -25% SUN HEAT)");
                            explanation = "Arc Complete! The Star-Pearl resonance cools your ship 25% near suns and speeds up solar Fuel Scooping by 50% permanently.";
                        }
                        break;
                }
                messages.Add($"{m.Title} COMPLETE (+{MarketDatabase.FormatCredits(m.RewardCreditsTenths)}){perkMsg}");
            }
            else
            {
                explanation = m.Category == MissionCategory.ClassicThargoidPlans
                    ? "Your Drifter now runs GalCop Navy's prototype Naval Energy Unit — massively boosting all 4 energy banks and shields in combat!"
                    : m.Category == MissionCategory.ClassicSupernova
                        ? "You escaped the flaring star in time! Admiralty Gem Stones have been stowed directly in your Cargo Hold [F2]."
                        : ContractDebriefLine(m, sys);
                messages.Add($"COMPLETED: {m.Title} (+{MarketDatabase.FormatCredits(m.RewardCreditsTenths)})");
            }

            completedOut?.Add(new MissionCompletionRecord
            {
                Title = m.Title,
                CategoryTag = catTag,
                StoryArcId = m.StoryArcId,
                IsStory = m.IsStory,
                ArtKey = string.IsNullOrEmpty(m.CompletionArtKey) ? m.MissionArtKey : m.CompletionArtKey,
                ArtVariantSeed = AssetGallery.ResolveMissionVariantIndex(m.MissionId),
                WhatHappened = m.SuccessText,
                Explanation = explanation,
                RewardLines = rewardLines
            });
        }

        string joined = string.Join(" | ", messages);
        if (!string.IsNullOrEmpty(joined))
            world.SetMessage(joined, 5.0f);
        return joined;
    }

    public static StarSystem? PickReachableNeighbor(
        StarSystem origin,
        StarSystem[] systems,
        double maxLy,
        Func<StarSystem, int>? scoreFn = null,
        int pickRank = 0)
    {
        var candidates = new List<(StarSystem sys, int score, double dist)>();
        foreach (var s in systems)
        {
            if (s.Index == origin.Index) continue;
            double d = StarSystem.DistanceLightYears(origin, s);
            if (d > 0.05 && d <= maxLy)
            {
                int sc = scoreFn != null ? scoreFn(s) : 0;
                candidates.Add((s, sc, d));
            }
        }
        if (candidates.Count == 0)
        {
            // Fallback: pick closest system in sparse region
            StarSystem? closest = null;
            double bestD = double.MaxValue;
            foreach (var s in systems)
            {
                if (s.Index == origin.Index) continue;
                double d = StarSystem.DistanceLightYears(origin, s);
                if (d < bestD) { bestD = d; closest = s; }
            }
            return closest;
        }

        candidates.Sort((a, b) =>
        {
            int cmp = b.score.CompareTo(a.score);
            return cmp != 0 ? cmp : a.dist.CompareTo(b.dist);
        });
        return candidates[pickRank % candidates.Count].sys;
    }

    /// <summary>One full tank: the longest single hyperspace jump.</summary>
    public const double JumpRangeLy = 7.0;

    /// <summary>Fewest hyperspace jumps (each &lt;= JumpRangeLy) from origin to every system; -1 = unreachable.</summary>
    public static int[] JumpDistances(StarSystem origin, StarSystem[] systems)
    {
        var hops = new int[systems.Length];
        Array.Fill(hops, -1);
        int start = Array.FindIndex(systems, s => s.Index == origin.Index);
        if (start < 0) return hops;
        hops[start] = 0;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            for (int j = 0; j < systems.Length; j++)
            {
                if (hops[j] >= 0) continue;
                if (StarSystem.DistanceLightYears(systems[i], systems[j]) <= JumpRangeLy)
                {
                    hops[j] = hops[i] + 1;
                    queue.Enqueue(j);
                }
            }
        }
        return hops;
    }

    /// <summary>Jumps needed from origin to target (-1 if unreachable).</summary>
    public static int JumpsBetween(StarSystem origin, StarSystem target, StarSystem[] systems)
    {
        int idx = Array.FindIndex(systems, s => s.Index == target.Index);
        return idx < 0 ? -1 : JumpDistances(origin, systems)[idx];
    }

    /// <summary>
    /// A destination exactly <paramref name="jumps"/> hyperspace jumps away (shortest route), best score first.
    /// In a sparse region with no system that far, the farthest reachable ring is used instead.
    /// </summary>
    public static StarSystem? PickSystemAtJumps(
        StarSystem origin,
        StarSystem[] systems,
        int jumps,
        Func<StarSystem, int>? scoreFn = null,
        int pickRank = 0)
    {
        jumps = Math.Max(1, jumps);
        if (jumps == 1) return PickReachableNeighbor(origin, systems, JumpRangeLy, scoreFn, pickRank);
        var hops = JumpDistances(origin, systems);
        for (int ring = jumps; ring >= 1; ring--)
        {
            var candidates = new List<(StarSystem sys, int score, double dist)>();
            for (int i = 0; i < systems.Length; i++)
            {
                if (hops[i] != ring) continue;
                candidates.Add((systems[i], scoreFn != null ? scoreFn(systems[i]) : 0, StarSystem.DistanceLightYears(origin, systems[i])));
            }
            if (candidates.Count == 0) continue;
            candidates.Sort((a, b) =>
            {
                int cmp = b.score.CompareTo(a.score);
                return cmp != 0 ? cmp : a.dist.CompareTo(b.dist);
            });
            return candidates[pickRank % candidates.Count].sys;
        }
        return PickReachableNeighbor(origin, systems, JumpRangeLy, scoreFn, pickRank);
    }

    /// <summary>"2 JUMPS" style label for offers and briefings.</summary>
    public static string JumpsLabel(int jumps) => jumps switch
    {
        < 0 => "NEXT GALAXY",
        0 => "IN SYSTEM",
        1 => "1 JUMP",
        _ => $"{jumps} JUMPS"
    };

    private static StarSystem? PickClassicThargoidPlansDest(StarSystem origin, StarSystem[] systems)
    {
        foreach (var s in systems)
        {
            if (s.Index != origin.Index && s.Name == "VIRERA" && StarSystem.DistanceLightYears(origin, s) <= 7.0)
                return s;
        }
        return PickReachableNeighbor(origin, systems, 7.0, s => s.Government * 10 + s.DisplayTechLevel);
    }
}
