using System.Numerics;
using System.Text;

namespace Alite;

/// <summary>
/// Repeatable, algorithmically generated contracts. Everything scales with Commander Standing (tier 1..5):
/// how many contracts the bar offers, which ship classes you face, how many of them, and how much it pays.
/// The local system shapes the mix (anarchies breed bounties and smuggling, farm worlds need medicine, corporate
/// hubs hire VIP pilots), and each briefing is composed from the patron's species, the destination's government,
/// economy and lore, and the threat on the lane.
/// </summary>
public static partial class MissionEngine
{
    // ───────────────────────────── Scaling tables ─────────────────────────────

    private static readonly float[] TierPayMultiplier = [1.0f, 1.6f, 2.5f, 4.0f, 6.0f];

    /// <summary>
    /// Global pay scale by standing: a Rookie earns a third of the old rates, a Legend earns them in full.
    /// Applied to procedural contracts (on top of <see cref="TierPayMultiplier"/>) and to story/arc/classic rewards.
    /// </summary>
    public static readonly float[] RewardScaleByTier = [1f / 3f, 0.45f, 0.6f, 0.8f, 1.0f];

    public static float RewardScaleForTier(int tier) => RewardScaleByTier[Math.Clamp(tier, 1, 5) - 1];

    /// <summary>Scales a fixed (story, arc or classic) offer's reward to the commander's standing.</summary>
    private static BarPatronOffer ScaleFixedOfferReward(CommanderState cmd, BarPatronOffer o)
    {
        var m = o.MissionTemplate;
        if (m == null || m.RewardCreditsTenths <= 0 || IsProceduralContract(m)) return o;
        long old = m.RewardCreditsTenths;
        long scaled = Math.Max(10, (long)Math.Round(old * RewardScaleForTier(cmd.StandingTier) * DifficultyRules.RewardMult(cmd.Difficulty) / 10.0) * 10);
        m.RewardCreditsTenths = scaled;
        return new BarPatronOffer
        {
            OfferId = o.OfferId, IsStory = o.IsStory, StoryAct = o.StoryAct, StoryArcId = o.StoryArcId, ArcChapter = o.ArcChapter,
            IsSpecial = o.IsSpecial, IsTrumbleOffer = o.IsTrumbleOffer, PatronName = o.PatronName, PatronSpecies = o.PatronSpecies,
            ArtKey = o.ArtKey, Headline = o.Headline,
            SummaryTag = o.SummaryTag.Replace(MarketDatabase.FormatCredits(old), MarketDatabase.FormatCredits(scaled)),
            DetailText = o.DetailText, TargetSystemIndex = o.TargetSystemIndex, TargetSystemName = o.TargetSystemName,
            DistanceLy = o.DistanceLy, CostTenths = o.CostTenths, RewardCreditsTenths = scaled, RewardKillPoints = o.RewardKillPoints,
            MissionTemplate = m, IsLocked = o.IsLocked, LockReason = o.LockReason
        };
    }

    private static readonly ShipType[][] TierRaiders =
    [
        [ShipType.Sidewinder, ShipType.Adder, ShipType.Gecko, ShipType.Worm, ShipType.WaspInterceptor],
        [ShipType.Mamba, ShipType.CobraMk1, ShipType.Krait, ShipType.Moray],
        [ShipType.CobraMk3Pirate, ShipType.FerDeLance, ShipType.AspMk2, ShipType.EagleMk2, ShipType.Lancer],
        [ShipType.Vulture, ShipType.KraitMk2, ShipType.AspMk2, ShipType.FerDeLance, ShipType.CorsairGunship],
        [ShipType.ImperialCourier, ShipType.Vulture, ShipType.KraitMk2, ShipType.ImperialClipper, ShipType.CorsairGunship]
    ];

    private static readonly ShipType[][] TierBosses =
    [
        [ShipType.Adder, ShipType.CobraMk1, ShipType.Gecko],
        [ShipType.CobraMk3Pirate, ShipType.Krait, ShipType.Mamba],
        [ShipType.FerDeLance, ShipType.AspMk2, ShipType.EagleMk2, ShipType.Lancer],
        [ShipType.Vulture, ShipType.KraitMk2, ShipType.PythonPirate, ShipType.CorsairGunship],
        [ShipType.ImperialClipper, ShipType.FederalCorvette, ShipType.KraitMk2]
    ];

    private static readonly ShipType[] ConvoyFreighters = [ShipType.Boa, ShipType.Python, ShipType.Anaconda, ShipType.MuleFreighter, ShipType.MantaLiner];

    private static readonly MissionCategory[] ProceduralCategories =
    [
        MissionCategory.CourierMessage, MissionCategory.FreightHaul, MissionCategory.Smuggling, MissionCategory.BountyHunt,
        MissionCategory.VipTransport, MissionCategory.BlackBoxSalvage, MissionCategory.TelemetryScan, MissionCategory.BlockadeRelief,
        MissionCategory.PassengerCharter, MissionCategory.MedicalRun, MissionCategory.Assassination, MissionCategory.PirateNest,
        MissionCategory.ProspectingSurvey, MissionCategory.SearchAndRescue, MissionCategory.ConvoyEscort,
        MissionCategory.SignalTrace, MissionCategory.RunnerBounty, MissionCategory.ConvoyShepherd, MissionCategory.RockAmbush,
        MissionCategory.PirateToll, MissionCategory.CustomsRun, MissionCategory.BeaconChain, MissionCategory.SalvageTow,
        MissionCategory.ReconSurvey, MissionCategory.OutpostDefense, MissionCategory.RingRace,
        MissionCategory.MiningContract, MissionCategory.DebrisRun, MissionCategory.CaptureAlive, MissionCategory.DecoyBounty,
        MissionCategory.TailCourier, MissionCategory.DoubleCross,
        MissionCategory.GroundRetrieval, MissionCategory.HostageRescue, MissionCategory.WarlordHit,
        MissionCategory.BugHunt, MissionCategory.GroundSabotage, MissionCategory.SitePurge
    ];

    public static bool IsProceduralContract(MissionInstance m) =>
        !m.IsStory && string.IsNullOrEmpty(m.StoryArcId) && Array.IndexOf(ProceduralCategories, m.Category) >= 0;

    /// <summary>Contracts offered in a bar per visit: 3 for rookies, 4 from Established, 5 from Veteran.</summary>
    public static int ContractSlotsForTier(int tier) => 3 + (tier >= 2 ? 1 : 0) + (tier >= 4 ? 1 : 0);

    // ───────────────────────────── Offer generation ─────────────────────────────

    public static List<BarPatronOffer> BuildContractOffers(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        int tier = Math.Clamp(cmd.StandingTier, 1, 5);
        int seed = (sys.Seed0 ^ (sys.Seed1 << 3) ^ (cmd.MarketFluctuation * 19) ^ (sys.Index * 41) ^ (cmd.GalaxyNumber * 7919)) & 0x7FFFFFFF;
        var rng = new Random(seed);
        var weights = BuildCategoryWeights(cmd, sys, tier);
        var result = new List<BarPatronOffer>();
        int slots = ContractSlotsForTier(tier);

        for (int slot = 0; slot < slots && weights.Count > 0; slot++)
        {
            var cat = PickWeighted(weights, rng);
            weights.Remove(cat);
            var offer = BuildContract(cmd, sys, systems, cat, tier, rng, slot);
            if (offer != null) result.Add(offer);
        }
        return result;
    }

    /// <summary>Generates one contract of a specific category (used by tests and by the bar).</summary>
    public static BarPatronOffer? BuildContractOfCategory(CommanderState cmd, StarSystem sys, StarSystem[] systems, MissionCategory cat, int seed = 1234)
        => BuildContract(cmd, sys, systems, cat, Math.Clamp(cmd.StandingTier, 1, 5), new Random(seed), 0);

    private static Dictionary<MissionCategory, float> BuildCategoryWeights(CommanderState cmd, StarSystem sys, int tier)
    {
        var w = new Dictionary<MissionCategory, float>
        {
            [MissionCategory.CourierMessage] = 1f,
            [MissionCategory.FreightHaul] = 1f,
            [MissionCategory.PassengerCharter] = 1f,
            [MissionCategory.BountyHunt] = 1f,
            [MissionCategory.BlackBoxSalvage] = 0.9f,
            [MissionCategory.TelemetryScan] = 0.8f,
            [MissionCategory.SearchAndRescue] = 0.9f,
            [MissionCategory.ProspectingSurvey] = 0.8f,
            [MissionCategory.MedicalRun] = 0.8f,
            [MissionCategory.BlockadeRelief] = 0.8f,
            [MissionCategory.VipTransport] = 0.8f,
            [MissionCategory.Smuggling] = 0.7f,
            // Mechanic contracts
            [MissionCategory.SignalTrace] = 0.8f,
            [MissionCategory.BeaconChain] = 0.7f,
            [MissionCategory.SalvageTow] = 0.7f,
            [MissionCategory.PirateToll] = 0.7f,
            [MissionCategory.RingRace] = 0.8f,
            [MissionCategory.MiningContract] = 0.8f,
            [MissionCategory.DebrisRun] = 0.7f,
            [MissionCategory.DoubleCross] = 0.6f,
            // On-foot ground contracts
            [MissionCategory.GroundRetrieval] = 0.8f,
            [MissionCategory.HostageRescue] = 0.7f,
            [MissionCategory.SitePurge] = 0.6f,
        };
        if (tier >= 2)
        {
            w[MissionCategory.RunnerBounty] = 0.8f;
            w[MissionCategory.RockAmbush] = 0.7f;
            w[MissionCategory.ReconSurvey] = 0.7f;
            w[MissionCategory.CustomsRun] = 0.6f;
            w[MissionCategory.ConvoyShepherd] = 0.7f;
            w[MissionCategory.CaptureAlive] = 0.7f;
            w[MissionCategory.DecoyBounty] = 0.7f;
            w[MissionCategory.TailCourier] = 0.6f;
            if (tier >= 3) w[MissionCategory.OutpostDefense] = 0.8f;
            w[MissionCategory.PirateNest] = 0.8f;
            w[MissionCategory.ConvoyEscort] = 0.9f;
            w[MissionCategory.WarlordHit] = 0.7f;
            w[MissionCategory.GroundSabotage] = 0.6f;
            if (tier >= 3) w[MissionCategory.BugHunt] = 0.7f;
            if (sys.Government <= 1 || cmd.Status != LegalStatus.Clean)
                w[MissionCategory.Assassination] = cmd.Status == LegalStatus.Fugitive ? 1.6f : 0.9f;
        }

        void Add(MissionCategory c, float v) { if (w.ContainsKey(c)) w[c] += v; }
        void Mul(MissionCategory c, float v) { if (w.ContainsKey(c)) w[c] *= v; }

        if (sys.Government <= 2) // Anarchy, Feudal, Multi-Government
        {
            Add(MissionCategory.Smuggling, 1.0f); Add(MissionCategory.BountyHunt, 0.6f); Add(MissionCategory.PirateNest, 0.7f);
            Add(MissionCategory.SearchAndRescue, 0.4f); Add(MissionCategory.Assassination, 0.5f); Mul(MissionCategory.VipTransport, 0.5f);
            Add(MissionCategory.PirateToll, 0.5f); Add(MissionCategory.RockAmbush, 0.4f); Add(MissionCategory.RunnerBounty, 0.4f);
            Add(MissionCategory.CaptureAlive, 0.4f); Add(MissionCategory.DoubleCross, 0.4f); Add(MissionCategory.DecoyBounty, 0.3f);
            Add(MissionCategory.HostageRescue, 0.4f); Add(MissionCategory.WarlordHit, 0.4f); Add(MissionCategory.SitePurge, 0.3f);
        }
        else if (sys.Government >= 5) // Confederacy, Democracy, Corporate State
        {
            Add(MissionCategory.VipTransport, 0.7f); Add(MissionCategory.CourierMessage, 0.5f);
            Add(MissionCategory.PassengerCharter, 0.5f); Add(MissionCategory.TelemetryScan, 0.3f); Add(MissionCategory.Smuggling, 0.3f);
        }
        if (sys.Economy >= 5) // agricultural worlds
        {
            Add(MissionCategory.MedicalRun, 0.8f); Add(MissionCategory.PassengerCharter, 0.3f); Add(MissionCategory.FreightHaul, 0.3f);
        }
        else if (sys.Economy <= 2) // industrial worlds
        {
            Add(MissionCategory.FreightHaul, 0.6f); Add(MissionCategory.ProspectingSurvey, 0.6f); Add(MissionCategory.ConvoyEscort, 0.5f);
            Add(MissionCategory.OutpostDefense, 0.5f); Add(MissionCategory.SalvageTow, 0.3f); Add(MissionCategory.ConvoyShepherd, 0.4f);
            Add(MissionCategory.MiningContract, 0.7f); Add(MissionCategory.DebrisRun, 0.3f);
        }
        if (sys.DisplayTechLevel >= 9)
        {
            Add(MissionCategory.TelemetryScan, 0.6f); Add(MissionCategory.VipTransport, 0.3f); Add(MissionCategory.ProspectingSurvey, 0.3f);
            Add(MissionCategory.SignalTrace, 0.4f); Add(MissionCategory.ReconSurvey, 0.3f); Add(MissionCategory.BeaconChain, 0.3f);
            Add(MissionCategory.RingRace, 0.4f);
        }
        if (cmd.Status == LegalStatus.Fugitive)
        {
            w.Remove(MissionCategory.VipTransport); w.Remove(MissionCategory.ConvoyEscort); w.Remove(MissionCategory.ConvoyShepherd);
            Add(MissionCategory.CustomsRun, 0.6f);
            Mul(MissionCategory.MedicalRun, 0.5f); Add(MissionCategory.Smuggling, 1.0f);
        }
        else if (cmd.Status == LegalStatus.Offender)
        {
            Mul(MissionCategory.VipTransport, 0.5f); Add(MissionCategory.Smuggling, 0.4f);
        }
        foreach (var k in w.Keys.ToList())
            if (w[k] <= 0.01f) w.Remove(k);
        return w;
    }

    private static MissionCategory PickWeighted(Dictionary<MissionCategory, float> w, Random rng)
    {
        float total = w.Values.Sum();
        float r = (float)rng.NextDouble() * total;
        foreach (var kv in w.OrderBy(k => (int)k.Key))
        {
            r -= kv.Value;
            if (r <= 0f) return kv.Key;
        }
        return w.Keys.First();
    }

    private static T Pick<T>(Random rng, IReadOnlyList<T> list) => list[rng.Next(list.Count)];

    private static int EscortsForTier(int tier, Random rng) => tier switch
    {
        1 => 0,
        2 => rng.Next(0, 2),
        3 => 1,
        4 => rng.Next(1, 3),
        _ => 2
    };

    private static string RiskLabel(int tier, int hostiles)
    {
        int score = tier + hostiles;
        return score switch
        {
            <= 2 => "LOW",
            <= 4 => "MODERATE",
            <= 6 => "HIGH",
            <= 8 => "EXTREME",
            _ => "LETHAL"
        };
    }

    public static int HostileCount(MissionInstance m)
    {
        int n = m.EscortCount;
        if (m.Objective is MissionObjectiveKind.DestroyTarget or MissionObjectiveKind.EscortOrClearZone)
            n += Math.Max(1, m.RequiredCount);
        return n;
    }

    /// <summary>One-line summary under the briefing header: standing tier, risk and expected hostiles.</summary>
    public static string ContractRiskLine(MissionInstance m)
    {
        int hostiles = HostileCount(m);
        return $"TIER {m.Tier} ({CommanderState.StandingName(m.Tier).ToUpperInvariant()}) | RISK: {RiskLabel(m.Tier, hostiles)} | HOSTILES: {(hostiles == 0 ? "NONE EXPECTED" : hostiles.ToString())}";
    }

    private static BarPatronOffer? BuildContract(CommanderState cmd, StarSystem sys, StarSystem[] systems, MissionCategory cat, int tier, Random rng, int slot)
    {
        int jitter = rng.Next(64);
        // Contracts reach 1-3 hyperspace jumps out; longer routes pay more and get more time
        int wantJumps = 1 + rng.Next(3);
        bool groundJob = IsGroundContract(cat);
        var dest = PickSystemAtJumps(sys, systems, wantJumps, s => (groundJob && !CanHostGroundOp(s) ? -100000 : 0) + cat switch
        {
            MissionCategory.Smuggling => s.Government * 100 + ((s.Seed0 ^ jitter) & 31),
            MissionCategory.BountyHunt or MissionCategory.PirateNest or MissionCategory.Assassination or MissionCategory.SearchAndRescue
                or MissionCategory.RunnerBounty or MissionCategory.RockAmbush or MissionCategory.PirateToll
                => (7 - s.Government) * 40 + ((s.Seed1 ^ jitter) & 31),
            MissionCategory.CustomsRun => s.Government * 100 + ((s.Seed0 ^ jitter) & 31),
            MissionCategory.OutpostDefense or MissionCategory.SalvageTow or MissionCategory.ConvoyShepherd
                => (7 - s.Economy) * 20 + ((s.Seed2 ^ jitter) & 31),
            MissionCategory.MedicalRun => s.Economy * 30 + ((s.Seed0 ^ jitter) & 31),
            MissionCategory.ProspectingSurvey or MissionCategory.ConvoyEscort or MissionCategory.FreightHaul
                => (7 - s.Economy) * 20 + ((s.Seed2 ^ jitter) & 31),
            MissionCategory.VipTransport or MissionCategory.PassengerCharter => s.DisplayTechLevel * 10 + s.Government * 8 + (jitter & 15),
            _ => (s.Seed0 ^ (jitter * 977)) & 127
        }, pickRank: slot % 3);
        if (dest == null || (groundJob && !CanHostGroundOp(dest))) return null;

        double ly = StarSystem.DistanceLightYears(sys, dest);
        int jumps = Math.Max(1, JumpsBetween(sys, dest, systems));
        int extraJumps = jumps - 1;
        float mult = TierPayMultiplier[tier - 1] * RewardScaleForTier(tier) * DifficultyRules.RewardMult(cmd.Difficulty);
        string species = Pick(rng, SideSpeciesPool);
        string first = Pick(rng, PatronFirstNames);
        var tok = new Dictionary<string, string>
        {
            ["dest"] = dest.Name,
            ["origin"] = sys.Name,
            ["gov"] = GovernmentPhrase(dest.Government),
            ["econ"] = EconomyPhrase(dest.Economy),
        };

        var m = new MissionInstance
        {
            Category = cat,
            Tier = tier,
            GiverSpecies = species,
            GalaxyNumber = cmd.GalaxyNumber,
            OriginSystemIndex = sys.Index,
            OriginSystemName = sys.Name,
            TargetSystemIndex = dest.Index,
            TargetSystemName = dest.Name,
            EscortCallsign = "INTERCEPTOR"
        };
        string code;
        string[] bodies;
        string[] successes;
        float basePay;

        ShipType raider = Pick(rng, TierRaiders[tier - 1]);
        ShipType boss = Pick(rng, TierBosses[tier - 1]);

        switch (cat)
        {
            case MissionCategory.CourierMessage:
            {
                code = "MSG";
                int mins = 6 + (int)Math.Round(ly * 1.4) + extraJumps * 5;
                tok["mins"] = mins.ToString();
                tok["client"] = Pick(rng, ["guild factor", "station magistrate", "harbourmaster", "shipping cartel's agent", "archive keeper"]);
                tok["relative"] = Pick(rng, ["grandmother", "estranged brother", "business partner", "oldest friend"]);
                m.Title = $"COURIER -> {dest.Name}";
                m.GiverName = first;
                m.MissionArtKey = "mission_courier";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.RemainingSeconds = mins * 60f;
                SetAmbush(m, rng, tier, raider, "DATA THIEF", minTier: 3);
                bodies =
                [
                    "I need a sealed slate carried to the {client} on {dest}, {gov}. It's light, it's urgent, and it must arrive within {mins} minutes or the deal it carries dies.",
                    "Encrypted bond papers for {dest}. Nobody needs to know what's in them - least of all you. Dock within {mins} minutes and the {client} pays on receipt.",
                    "An old-fashioned paper letter, would you believe. My {relative} on {dest} refuses anything digital. {mins} minutes, before the family council sits."
                ];
                successes =
                [
                    "The {client} broke the seal, read in silence, and pressed a credit chip into your hand without a word.",
                    "Delivered with minutes to spare. Somewhere on {dest}, a deal that was dying just came back to life."
                ];
                basePay = 220f;
                break;
            }
            case MissionCategory.FreightHaul:
            {
                code = "FRT";
                int tons = Math.Min(4 + tier * 2 + rng.Next(0, 5), Math.Max(2, cmd.CargoCapacityTonnes - 4));
                tok["tons"] = tons.ToString();
                tok["cargo"] = Pick(rng, ["Hydroponic Seed Stock", "Reactor Shielding Plates", "Pre-fab Hab Modules", "Atmospheric Scrubbers", "Mining Charges", "Terraforming Catalysts", "Agri-Drone Spares"]);
                m.Title = $"FREIGHT -> {dest.Name}";
                m.GiverName = $"Quartermaster {first}";
                m.MissionArtKey = "mission_freight";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = tons;
                m.QuestCargoLabel = tok["cargo"];
                SetAmbush(m, rng, tier, raider, "CARGO RAIDER", minTier: 2);
                bodies =
                [
                    "{tons} tonnes of {cargo} for the {econ} of {dest}. Bonded crates, so don't get clever at the market - the quartermaster counts every seal.",
                    "My hauler blew a drive coil and I've got {tons}t of {cargo} sitting in bay nine. Get it to {dest} and I'll still turn a profit.",
                    "{dest} is short of {cargo} and paying a premium. {tons} tonnes, sealed and bonded. Easy money - the kind I like."
                ];
                successes =
                [
                    "The quartermaster on {dest} counted every seal twice, grunted, and signed. Freight delivered.",
                    "Cargo lifters swarmed your hold the moment you docked. {dest} needed that {cargo} more than they let on."
                ];
                basePay = 200f + tons * 15f;
                break;
            }
            case MissionCategory.Smuggling:
            {
                code = "SMG";
                int tons = Math.Min(2 + tier + rng.Next(0, 3), Math.Max(2, cmd.CargoCapacityTonnes - 4));
                tok["tons"] = tons.ToString();
                tok["contraband"] = Pick(rng, ["Neural Stim Ampoules", "Unlicensed Battle Drones", "Kryll Bio-Relics", "Pirate Radio Transmitters", "Banned Sentience Cores", "Black-Lotus Spores"]);
                m.Title = $"SMUGGLE -> {dest.Name}";
                m.GiverName = $"{first} (Fixer)";
                m.MissionArtKey = "mission_smuggling";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = tons;
                m.QuestCargoLabel = tok["contraband"];
                m.EscortCount = 1 + tier / 3;
                m.EscortShipType = ShipType.Viper;
                m.EscortCallsign = "CUSTOMS PATROL";
                tok["ship"] = "Marshal";
                bodies =
                [
                    "{tons}t of {contraband}. {dest} banned the stuff last cycle, which means the price tripled. Customs there fly Marshal patrols, so don't linger.",
                    "You never met me. You're carrying {tons} tonnes of {contraband} to a buyer on {dest}, {gov}. Get past the patrol and dock fast.",
                    "The crates say 'agricultural sundries'. They are not. {tons}t of {contraband}, {dest}, cash on delivery."
                ];
                successes =
                [
                    "A dock worker with no name waved your crates through a service hatch. The money was already in your account.",
                    "Customs on {dest} never knew. Quiet work pays."
                ];
                basePay = 420f + tons * 20f;
                break;
            }
            case MissionCategory.BountyHunt:
            {
                code = "BNT";
                string target = $"{Pick(rng, BountyFirst)} '{Pick(rng, BountyEpithet)}' {Pick(rng, BountyLast)}";
                tok["target"] = target;
                tok["ship"] = ShipDisplayName(boss);
                m.Title = $"BOUNTY: {target.ToUpperInvariant()}";
                m.GiverName = $"{first} (Warrant Desk)";
                m.MissionArtKey = "mission_bounty";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = boss;
                m.TargetCallsign = target.ToUpperInvariant();
                m.RequiredCount = 1;
                m.EscortCount = EscortsForTier(tier, rng);
                m.EscortShipType = raider;
                m.EscortCallsign = "WINGMAN";
                m.RewardLegalRelief = 10;
                m.RewardKillPoints = 6 + tier * 2;
                bodies =
                [
                    "{target} has gutted three freighters in the {dest} lanes this month. Flies a {ship}. GalCop's paying, and so am I - I knew one of those crews.",
                    "Warrant's live on {target}, last seen over {dest}. {ship}, heavily modified. Bring back a kill confirmation and the money's yours.",
                    "They call {target} that for a reason. Hiding out near {dest}, {gov}. Put that {ship} down and the Warrant Desk pays in full."
                ];
                successes =
                [
                    "Kill confirmed: {target} is drifting debris over {dest}. The Warrant Desk paid without blinking.",
                    "The freighter crews on {dest} bought you drinks all night. {target} won't be ambushing anyone again."
                ];
                basePay = 450f;
                break;
            }
            case MissionCategory.VipTransport:
            {
                code = "VIP";
                string vip = $"{Pick(rng, ["Senator", "Archduchess", "Guild Factor", "Ambassador", "Arms Magnate", "Holo-star"])} {Pick(rng, PatronFirstNames)} {Pick(rng, BountyLast)}";
                tok["vip"] = vip;
                m.Title = $"VIP -> {dest.Name}";
                m.GiverName = $"Envoy {first}";
                m.MissionArtKey = "mission_vip";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                SetAmbush(m, rng, tier, raider, "HIRED ASSASSIN", minTier: 1, forced: true);
                bodies =
                [
                    "{vip} needs discreet passage to {dest}. Rivals want them silenced before the vote. Fly smooth, dock fast, and don't ask about the briefcase.",
                    "My employer, {vip}, refuses to travel by liner. Your Drifter will do. Destination {dest} - and yes, people may shoot at you.",
                    "{vip} is expected at a summit on {dest}. Their last pilot sold the flight plan. We're trusting you not to."
                ];
                successes =
                [
                    "{vip} stepped off your Drifter on {dest}, straightened their collar, and tipped generously.",
                    "The summit on {dest} went ahead. {vip} made a point of shaking your hand in front of the cameras."
                ];
                basePay = 360f;
                break;
            }
            case MissionCategory.BlackBoxSalvage:
            {
                code = "SLV";
                tok["wreck"] = Pick(rng, WreckNames);
                tok["ship"] = ShipDisplayName(raider);
                m.Title = $"SALVAGE @ {dest.Name}";
                m.GiverName = $"{first} (Recovery Guild)";
                m.MissionArtKey = "mission_salvage";
                m.Objective = MissionObjectiveKind.ScoopQuestCanister;
                m.QuestCargoTonnes = 1;
                m.QuestCargoLabel = "Recovered Flight Black Box";
                m.RequiredCount = 1;
                m.TargetShipType = raider;
                m.EscortCount = Math.Max(1, EscortsForTier(tier, rng));
                m.EscortShipType = raider;
                m.EscortCallsign = "WRECK SCAVENGER";
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "The {wreck} went dark near {dest}. Her black box is still pinging. Scoop it before the scavengers do - the magnetic grapple works without fuel scoops.",
                    "Insurance won't pay without the flight recorder from the {wreck}. It's drifting off {dest}. Watch for {ship} scavengers picking over the hull.",
                    "My brother flew the {wreck}. I need to know what happened out by {dest}. Bring me the black box. Please."
                ];
                successes =
                [
                    "The black box played back the {wreck}'s last minutes. Whatever the guild heard, they paid you double to forget it.",
                    "Flight recorder recovered. Somewhere a family finally knows what happened near {dest}."
                ];
                basePay = 330f;
                break;
            }
            case MissionCategory.TelemetryScan:
            {
                code = "SCN";
                m.Title = $"SCAN @ {dest.Name}";
                m.GiverName = $"Surveyor {first}";
                m.MissionArtKey = "mission_scan";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;
                m.TargetShipType = ShipType.ImperialCourier;
                m.TargetCallsign = "SURVEY ANOMALY BEACON";
                SetAmbush(m, rng, tier, raider, "SIGNAL JAMMER", minTier: 3);
                m.RewardKillPoints = 2;
                bodies =
                [
                    "Something on {dest}'s long-range array doesn't match any catalogue. Fly within 550m of the anomaly, hold for three seconds, and don't shoot it.",
                    "Colonial Survey needs a close-pass sweep of a beacon drifting off {dest}. Get close, stay steady, bring the data home.",
                    "Strange readings off {dest}, {gov}. Could be a lost probe, could be nothing. Scan it from under 550m and the Survey pays."
                ];
                successes =
                [
                    "Clean telemetry. The Survey's analysts went very quiet when they saw it - then paid in full.",
                    "Data uploaded. The anomaly off {dest} has a catalogue number now, and your name is on it."
                ];
                basePay = 280f;
                break;
            }
            case MissionCategory.BlockadeRelief:
            {
                code = "BLK";
                int count = 2 + (tier - 1) / 2;
                tok["count"] = NumberWord(count);
                tok["ship"] = ShipDisplayName(raider);
                m.Title = $"BREAK BLOCKADE @ {dest.Name}";
                m.GiverName = $"Quartermaster {first}";
                m.MissionArtKey = "mission_blockade";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = raider;
                m.TargetCallsign = "BLOCKADE RAIDER";
                m.RequiredCount = count;
                m.RewardLegalRelief = 5;
                m.RewardKillPoints = 4 + count * 2;
                bodies =
                [
                    "{count} raiders are choking the orbital lanes at {dest}. Food barges can't get in. Clear them out and dock for your pay.",
                    "{dest} station is under siege - {count} {ship}s picking off anything that tries to dock. The quartermaster is desperate.",
                    "Pirates have the {dest} lanes locked down. {count} ships, maybe more. Break the blockade and the {econ} will remember your name."
                ];
                successes =
                [
                    "The blockade over {dest} is broken. Barges streamed into the station behind you like a parade.",
                    "Lanes open again at {dest}. The station commander saluted you personally."
                ];
                basePay = 380f;
                break;
            }
            case MissionCategory.PassengerCharter:
            {
                code = "PAX";
                tok["pax"] = Pick(rng, PassengerGroups);
                m.Title = $"PASSAGE -> {dest.Name}";
                m.GiverName = $"{first} (Booking Agent)";
                m.MissionArtKey = "mission_vip";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                SetAmbush(m, rng, tier, raider, "PIRATE BOARDER", minTier: 3);
                bodies =
                [
                    "I've got {pax} who need passage to {dest}. They're paying well and asking few questions. Neither should you.",
                    "Passage for {pax} to {dest}, {gov}. They've missed every liner this week. Your Drifter is their last hope.",
                    "Can you take {pax} to {dest}? Keep the cabin warm and the flight smooth - the reviews matter in my business."
                ];
                successes =
                [
                    "Your passengers disembarked on {dest} with handshakes, hugs and one surprisingly generous tip.",
                    "Safe arrival at {dest}. Your passengers promised to recommend you to everyone they know."
                ];
                basePay = 260f;
                break;
            }
            case MissionCategory.MedicalRun:
            {
                code = "MED";
                int mins = 4 + (int)Math.Round(ly * 1.2) + extraJumps * 4;
                int tons = 1 + tier / 2;
                tok["mins"] = mins.ToString();
                tok["tons"] = tons.ToString();
                tok["cargo"] = Pick(rng, ["Neural Plague Vaccine", "Cryo-Blood Plasma", "Radiation Antitoxin", "Synth-Organ Cultures", "Fever Antivirals"]);
                m.Title = $"MEDICAL RUN -> {dest.Name}";
                m.GiverName = $"Dr. {first}";
                m.MissionArtKey = "mission_courier";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = tons;
                m.QuestCargoLabel = tok["cargo"];
                m.RemainingSeconds = mins * 60f;
                SetAmbush(m, rng, tier, raider, "DRUG RUNNER", minTier: 4);
                bodies =
                [
                    "Plague outbreak on {dest} - the {econ} can't cope. These {cargo} crates have {mins} minutes before the cryo-seals fail. Fly like lives depend on it. They do.",
                    "{dest}'s hospital ring has run out of {cargo}. I've got {tons}t in cold storage and {mins} minutes before it's useless.",
                    "Mining accident on {dest}. They need {cargo}, now. {mins} minutes, Commander. No detours, no trading stops."
                ];
                successes =
                [
                    "The cryo-seals held. Doctors on {dest} were unloading {cargo} before your engines cooled.",
                    "The outbreak on {dest} is contained. A ward full of patients will never know your name - but the doctors will."
                ];
                basePay = 300f;
                break;
            }
            case MissionCategory.Assassination:
            {
                code = "HIT";
                string target = Pick(rng, AssassinationTargets);
                ShipType mark = Pick(rng, [ShipType.Boa, ShipType.CobraMk3, ShipType.Python, ShipType.ImperialCourier]);
                tok["target"] = target;
                tok["ship"] = ShipDisplayName(mark);
                m.Title = $"WET WORK: {target.ToUpperInvariant()}";
                m.GiverName = "A voice behind a privacy screen";
                m.MissionArtKey = "mission_bounty";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = mark;
                m.TargetCallsign = target.ToUpperInvariant();
                m.RequiredCount = 1;
                m.EscortCount = Math.Max(1, EscortsForTier(tier, rng));
                m.EscortShipType = tier >= 3 ? ShipType.Viper : raider;
                m.EscortCallsign = "BODYGUARD";
                m.RewardLegalPenalty = 20 + tier * 5;
                m.RewardKillPoints = 6 + tier * 2;
                bodies =
                [
                    "{target} is a problem for people who pay me. They fly a {ship} out of {dest}. Make the problem go away. GalCop will call it murder - we call it business.",
                    "Quiet job. {target}, {dest}. Their bodyguards are paid less than you will be. Don't miss.",
                    "There's a name on this chip: {target}. They know too much and fly too slow. {dest}, {gov}. No witnesses."
                ];
                successes =
                [
                    "{target}'s {ship} lit up the sky over {dest}. The voice behind the screen sends its regards - and your fee.",
                    "It's done. The news feeds on {dest} are calling it a tragic reactor fault. You know better."
                ];
                basePay = 600f;
                break;
            }
            case MissionCategory.PirateNest:
            {
                code = "NST";
                int count = 3 + tier / 2;
                string gang = Pick(rng, PirateGangs);
                tok["gang"] = gang;
                tok["count"] = NumberWord(count);
                m.Title = $"RAID THE {gang.ToUpperInvariant()} NEST";
                m.GiverName = $"Councillor {first}";
                m.MissionArtKey = "mission_blockade";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = raider;
                m.TargetCallsign = $"{gang.ToUpperInvariant()} RAIDER";
                m.RequiredCount = count;
                m.RewardLegalRelief = 15;
                m.RewardKillPoints = 8 + tier * 3;
                bodies =
                [
                    "The {gang} have dug into the asteroid field off {dest}. {count} ships at least. Burn the nest out and the system council pays a fortune.",
                    "We traced the raids back to a rock nest near {dest} - the {gang}. {count} fighters. Go in hard and don't let them scatter.",
                    "{dest} is bleeding traders to the {gang}. Their nest hides among the rocks. Clear out all {count} ships."
                ];
                successes =
                [
                    "The {gang} nest off {dest} is a field of glowing slag. Traders are already toasting your name.",
                    "Not one {gang} ship escaped. The council on {dest} has declared a holiday in your honour."
                ];
                basePay = 520f;
                break;
            }
            case MissionCategory.ProspectingSurvey:
            {
                code = "PRO";
                m.Title = $"PROSPECT @ {dest.Name}";
                m.GiverName = $"{first} (Mining Guild)";
                m.MissionArtKey = "mission_scan";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;
                m.TargetShipType = ShipType.RockHermit;
                m.TargetCallsign = "ORE-RICH ASTEROID";
                SetAmbush(m, rng, tier, raider, "CLAIM JUMPER", minTier: 2);
                bodies =
                [
                    "Spectral readings off {dest} hint at a rich ore body inside a drifting asteroid. Get a close scan - under 550m - before the claim-jumpers do.",
                    "My survey drone died over {dest}. I need someone to scan the big rock it was circling. Don't blow it up - it's worth more whole.",
                    "Rumour says there's platinum in a rock off {dest}. Confirm it with a close-range scan and the Mining Guild pays a finder's fee."
                ];
                successes =
                [
                    "Assay confirmed: the rock off {dest} is laced with platinum. The Mining Guild filed the claim in your name - and paid.",
                    "Good ore, clean scan. Mining barges are already heading for {dest}."
                ];
                basePay = 300f;
                break;
            }
            case MissionCategory.SearchAndRescue:
            {
                code = "SAR";
                int pods = 2 + (tier >= 3 ? 1 : 0) + (tier >= 5 ? 1 : 0);
                tok["wreck"] = Pick(rng, WreckNames);
                tok["count"] = NumberWord(pods);
                m.Title = $"RESCUE @ {dest.Name}";
                m.GiverName = $"Rescue Coordinator {first}";
                m.MissionArtKey = "mission_salvage";
                m.Objective = MissionObjectiveKind.ScoopQuestCanister;
                m.RequiredCount = pods;
                m.PodsAreEscapePods = true;
                m.QuestCargoLabel = "Escape Pod Survivors";
                m.TargetShipType = raider;
                m.EscortCount = tier >= 2 ? EscortsForTier(tier, rng) : 0;
                m.EscortShipType = raider;
                m.EscortCallsign = "SLAVER";
                m.RewardLegalRelief = 5;
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "The {wreck} broke up near {dest}. {count} escape pods are still broadcasting. Scoop them all - the magnetic grapple works without fuel scoops.",
                    "{count} survivors from the {wreck}, adrift off {dest}. Their air won't last. Bring them home.",
                    "Pod beacons from the {wreck} at {dest}. {count} of them. Slavers sell survivors in places like that - get there first."
                ];
                successes =
                [
                    "All {count} pods recovered. The survivors of the {wreck} wept when your airlock opened.",
                    "Every survivor accounted for. The rescue service on {dest} has your name on the wall now."
                ];
                basePay = 360f;
                break;
            }
            case MissionCategory.ConvoyEscort:
            {
                code = "CNV";
                int count = 2 + (tier - 1) / 2;
                string freighterName = Pick(rng, ["Halcyon", "Kestrel", "Old Faithful", "Starlit Promise", "Iron Mule", "Lantern", "Second Chance"]);
                tok["protectee"] = freighterName;
                tok["count"] = NumberWord(count);
                m.Title = $"ESCORT THE {freighterName.ToUpperInvariant()}";
                m.GiverName = $"Captain {first}";
                m.MissionArtKey = "mission_freight";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = raider;
                m.TargetCallsign = "CONVOY RAIDER";
                m.RequiredCount = count;
                m.HasProtectee = true;
                m.ProtecteeShipType = Pick(rng, ConvoyFreighters);
                m.ProtecteeCallsign = freighterName.ToUpperInvariant();
                m.RewardLegalRelief = 5;
                m.RewardKillPoints = 5 + tier * 2;
                bodies =
                [
                    "The freighter {protectee} is limping into {dest} with raiders on her tail. Keep her alive and kill all {count} attackers.",
                    "My hauler {protectee} is carrying everything I own into {dest}. {count} raiders are waiting for her. Don't let them have her.",
                    "Escort job at {dest}: the {protectee} arrives under fire. {count} hostiles. If she dies, you don't get paid."
                ];
                successes =
                [
                    "The {protectee} docked at {dest} scorched but whole. Her crew lined up to shake your hand.",
                    "Every raider down and the {protectee} safe in {dest}'s bay. Her captain owes you a lifetime of drinks."
                ];
                basePay = 480f;
                break;
            }
            default:
                if (groundJob)
                {
                    if (!BuildGroundContract(cat, m, tok, rng, tier, first, dest, out code, out bodies, out successes, out basePay))
                        return null;
                    break;
                }
                if (!BuildMechanicContract(cmd, cat, m, tok, rng, tier, raider, boss, first, sys, dest, systems,
                        out code, out bodies, out successes, out basePay))
                    return null;
                break;
        }

        // Some existing contracts get an on-foot leg at the target world
        bool groundLeg = !groundJob && MaybeAttachContractGround(m, cat, sys, dest, slot, jitter, tok);

        // Pay: base x distance x standing multiplier, plus a danger premium per hostile ship (and for a ground leg)
        int hostiles = HostileCount(m);
        float pay = basePay * (1f + (float)ly * 0.15f) * (1f + extraJumps * 0.35f) * mult + hostiles * 120f * mult
            + (groundLeg ? 280f * mult : 0f);
        m.RewardCreditsTenths = (long)Math.Round(pay) * 10;
        if (m.RewardKillPoints <= 0) m.RewardKillPoints = 1 + (tier >= 3 ? 1 : 0);
        m.MissionId = $"SIDE_{code}_{cmd.GalaxyNumber}_{sys.Index}_{slot}_{dest.Index}";
        m.JumpsAway = jumps;

        // Briefing: patron mannerism + situation + threat on the lane + local colour
        string voice = Pick(rng, SpeciesVoice(species));
        string body = FillTokens(Pick(rng, bodies), tok);
        string threat = groundJob ? "" : ThreatLine(m, rng);
        m.BriefingText = $"*{voice}* \"{body}{(threat.Length > 0 ? " " + threat : "")}\"";
        string ground = (groundLeg ? " " + ContractGroundFlavour(m) : "") + (m.GroundTask != SurfaceTask.None ? " " + GroundBriefLine(m) : "");
        string lore = LocalLore(dest);
        if (lore.Length > 0 && m.BriefingText.Length + lore.Length + ground.Length < 470)
            m.BriefingText += " " + lore;
        m.BriefingText += ground;
        tok["target"] = tok.GetValueOrDefault("target", m.TargetCallsign);
        tok["cargo"] = tok.GetValueOrDefault("cargo", m.QuestCargoLabel);
        tok["vip"] = tok.GetValueOrDefault("vip", "your passenger");
        tok["ship"] = tok.GetValueOrDefault("ship", ShipDisplayName(m.TargetShipType));
        m.SuccessText = FillTokens(Pick(rng, successes), tok);

        var offer = BuildOfferFromMission(m, ly, "", $"REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}");
        return offer;
    }

    private static void SetAmbush(MissionInstance m, Random rng, int tier, ShipType raider, string callsign, int minTier, bool forced = false)
    {
        m.EscortCallsign = callsign;
        m.EscortShipType = raider;
        if (tier < minTier && !forced) { m.EscortCount = 0; return; }
        int n = EscortsForTier(tier, rng);
        if (forced) n = Math.Max(1, n);
        m.EscortCount = n;
        m.TargetShipType = raider;
    }

    private static string ThreatLine(MissionInstance m, Random rng)
    {
        int extra = m.EscortCount;
        if (m.Objective is MissionObjectiveKind.DestroyTarget && m.Category is MissionCategory.BountyHunt or MissionCategory.Assassination)
        {
            if (extra == 0) return Pick(rng, ["They fly alone - arrogant.", "No escorts, last we heard."]);
            return $"Expect {NumberWord(extra)} {ShipDisplayName(m.EscortShipType)}{(extra == 1 ? "" : "s")} flying cover.";
        }
        if (m.Objective is MissionObjectiveKind.DestroyTarget) return "";
        if (extra == 0)
            return Pick(rng, ["Should be a quiet run.", "Lanes have been calm lately - mostly.", "Nothing on the scanners. Yet."]);
        string what = extra == 1 ? $"a {ShipDisplayName(m.EscortShipType)}" : $"{NumberWord(extra)} {ShipDisplayName(m.EscortShipType)}s";
        string prowl = extra == 1 ? "prowls" : "prowl";
        return Pick(rng, [$"Word is {what} {prowl} that lane.", $"Expect company: {what}.", $"My contacts spotted {what} near the jump point."]);
    }

    private static string FillTokens(string template, Dictionary<string, string> tok)
    {
        var sb = new StringBuilder(template);
        foreach (var kv in tok) sb.Replace("{" + kv.Key + "}", kv.Value);
        // Number words ("four ships") may now open a sentence: capitalise sentence starts
        return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"(^|[.!?]\s+)([a-z])",
            mt => mt.Groups[1].Value + char.ToUpperInvariant(mt.Groups[2].Value[0]));
    }

    private static readonly string[] NumberWords =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    /// <summary>Small counts read better as words in dialogue: "two Vipers", not "2 Vipers".</summary>
    public static string NumberWord(int n) => n >= 0 && n < NumberWords.Length ? NumberWords[n] : n.ToString();

    // ───────────────────────────── Text pools ─────────────────────────────

    private static readonly string[] BountyFirst = ["Krell", "Maren", "Jak", "Thane", "Rourke", "Kell", "Vasha", "Doro", "Ilsa", "Grix", "Torvald", "Sinn"];
    private static readonly string[] BountyEpithet = ["the Butcher", "Red-Eye", "Gutshot", "the Widow", "Ninefingers", "Cold Iron", "the Smiler", "Blackbox", "Shrike", "Hollow"];
    private static readonly string[] BountyLast = ["Morrow", "Vex", "Drago", "Kain", "Sorrel", "Quill", "Harrow", "Lusk"];
    private static readonly string[] WreckNames = ["merchant vessel Halcyon", "ore-barge Kestrel", "liner Starlit Promise", "survey cutter Ptolemy", "pilgrim ship Lantern", "tanker Brightwater"];
    private static readonly string[] PirateGangs = ["Crimson Fangs", "Void Jackals", "Rust Eaters", "Black Comet Crew", "Sable Talons", "Iron Mice"];
    private static readonly string[] AssassinationTargets =
        ["Magistrate Oren Daal", "Customs Director Ilse Varn", "accountant Pell Quorn", "whistle-blower Mika Sund", "Port Governor Hask", "arms broker Tyrell Voss"];
    private static readonly string[] PassengerGroups =
    [
        "a family of refugees and one very old cat", "three pilgrims bound for the rock-shrines", "a nervous junior diplomat",
        "a touring zero-g dance troupe", "a geologist and her very expensive instruments", "two newlyweds who booked the wrong liner",
        "a retired navy gunner who won't stop talking"
    ];

    private static string[] SpeciesVoice(string species) => species switch
    {
        "Lizard" => ["blinks slowly, amber eyes unreadable", "tastes the air with a forked tongue", "scales shift from green to a wary grey"],
        "Feline" => ["tail flicks lazily as it purrs", "flexes its claws on the counter", "ears swivel toward the door before it speaks"],
        "Bird" => ["ruffles iridescent feathers", "clicks its beak twice - a sign of trust", "cocks its head, one bright eye fixed on you"],
        "Insect" => ["mandibles click in a rapid patter", "antennae twitch toward your credit chip", "its translator box buzzes into life"],
        "Frog" => ["throat sac pulses with a soft croak", "dabs its moist skin with a bar towel", "rolls its golden eyes toward the docks"],
        "Rodent" => ["whiskers twitch nervously", "nibbles a ration bar between words", "counts its credits twice under the table"],
        "Humanoid" => ["adjusts a tarnished data-monocle", "speaks in a flat, measured monotone", "augmented eyes flicker blue as it speaks"],
        "Lobster" => ["claws clack against the bar top", "bubbles gurgle through its breathing mask", "antennae wave in slow circles"],
        _ => ["leans across the bar, voice low", "taps a data-slate against the counter", "glances at the door before speaking"]
    };

    private static string GovernmentPhrase(int gov) => gov switch
    {
        0 => "where no law reaches the docks",
        1 => "where the local lords tax every hull that lands",
        2 => "where three councils argue over every permit",
        3 => "where the regime's eyes are everywhere",
        4 => "where the People's Port Authority checks every manifest twice",
        5 => "a sleepy confederate backwater",
        6 => "where the press will want a statement",
        _ => "where every berth is owned by someone richer than you"
    };

    private static string EconomyPhrase(int econ) => econ switch
    {
        0 => "smelter-stacks",
        1 => "foundry districts",
        2 => "assembly yards",
        3 => "mixed-industry rings",
        4 => "market towns",
        5 => "farm-domes",
        6 => "dusty agri-colonies",
        _ => "struggling frontier farms"
    };

    /// <summary>Short local colour from the system's procedurally generated description (Goat Soup).</summary>
    private static string LocalLore(StarSystem dest)
    {
        string d = dest.Description?.Trim() ?? "";
        if (d.Length < 12 || d.Length > 120) return "";
        foreach (string prefix in new[] { "This planet is ", "This world is ", $"The planet {dest.Name} is ", $"The world {dest.Name} is ", $"{dest.Name} is " })
        {
            if (d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                d = d[prefix.Length..];
                break;
            }
        }
        d = d.TrimEnd('.');
        if (d.Length == 0) return "";
        return $"(Spacer's guide: {dest.Name} is {d}.)";
    }

    public static string ShipDisplayName(ShipType t) => t switch
    {
        ShipType.CobraMk3 or ShipType.CobraMk3Pirate => "Drifter Mk III",
        ShipType.CobraMk1 => "Drifter Mk I",
        ShipType.PythonPirate => "Bison",
        ShipType.FerDeLance => "Stiletto",
        ShipType.AspMk2 => "Kestrel Mk II",
        ShipType.KraitMk2 => "Scorpion Mk II",
        ShipType.EagleMk2 => "Merlin Mk II",
        ShipType.ImperialCourier => "Royal Courier",
        ShipType.ImperialClipper => "Royal Clipper",
        ShipType.FederalCorvette => "Union Corvette",
        ShipType.RockHermit => "asteroid",
        ShipType.MuleFreighter => "Mule Freighter",
        ShipType.WaspInterceptor => "Wasp Interceptor",
        ShipType.CorsairGunship => "Corsair Gunship",
        ShipType.MantaLiner => "Manta Liner",
        ShipType.OmegaWraith => "Omega Wraith",
        ShipType.VaultBarge => "Syndicate Vault Barge",
        ShipType.HermitHollow => "Hermit's Hollow",
        ShipType.PalaceCrown => "Palace Crown",
        ShipType.DerelictHauler => "Derelict Hauler",
        ShipType.CaravanBazaar => "Caravan Bazaar",
        ShipType.ThargoidHive => "Kryll Hive",
        ShipType.StarLeviathan => "Star Leviathan",
        _ => t.ToString()
    };

    private static string ContractDebriefLine(MissionInstance m, StarSystem sys) => m.Category switch
    {
        MissionCategory.MedicalRun => $"Payment cleared at {sys.Name}. The medical guild has flagged your ship as a trusted fast courier.",
        MissionCategory.Assassination => $"Payment cleared through three shell accounts. GalCop has opened a file on the {m.TargetCallsign} incident - keep your head down.",
        MissionCategory.Smuggling => $"Payment cleared in untraceable credits. {sys.Name} customs never saw a thing.",
        MissionCategory.PirateNest or MissionCategory.BlockadeRelief or MissionCategory.ConvoyEscort
            => $"Payment cleared at {sys.Name}. Local traders are flying safer lanes thanks to you.",
        MissionCategory.SearchAndRescue => $"Payment cleared at {sys.Name}. The survivors' families sent their thanks along with it.",
        _ => $"Contract settled cleanly at {sys.Name} port authority. Check [B] Cantina or [F2] Market before your next launch."
    };

    // ───────────────────────────── In-space encounters ─────────────────────────────

    private static Vector3 SpreadPos(int k, int n, float radius, float z)
    {
        float a = (n <= 1 ? 0.6f : k * MathF.Tau / n) + 0.4f;
        return new Vector3(MathF.Cos(a) * radius, MathF.Sin(a) * radius * 0.45f, z + k * 160f);
    }

    /// <summary>Spawns everything a procedural contract needs when the commander arrives in its target system.</summary>
    private static void SpawnProceduralContractEncounter(CommanderState cmd, MissionInstance m, SpaceWorld world)
    {
        if (SpawnMechanicEncounter(cmd, m, world)) return;
        bool legacy = string.IsNullOrEmpty(m.EscortCallsign); // contracts accepted before scaling existed

        void SpawnGroup(ShipType type, int count, string callsign, Vector3 center, float radius, bool escort)
        {
            for (int k = 0; k < count; k++)
            {
                var e = SpawnMissionShip(world, type, m, center + SpreadPos(k, count, radius, 0f), hostile: true, callsign);
                e.IsMissionEscort = escort;
            }
        }

        switch (m.Objective)
        {
            case MissionObjectiveKind.DeliverAtTargetStation:
            case MissionObjectiveKind.TravelToSystem:
            {
                int n = m.EscortCount;
                ShipType t = m.EscortShipType;
                string call = m.EscortCallsign;
                if (legacy && m.Category == MissionCategory.Smuggling) { n = 1; t = ShipType.Viper; call = "CUSTOMS PATROL"; }
                else if (legacy && m.Category == MissionCategory.VipTransport) { n = 1; t = m.TargetShipType; call = "RIVAL INTERCEPTOR"; }
                if (n > 0)
                {
                    SpawnGroup(t, n, call, new Vector3(-600f, 220f, 3200f), 900f, escort: true);
                    world.SetMessage(m.Category == MissionCategory.Smuggling
                        ? $"{call} SCANNING INBOUND TRAFFIC - DOCK FAST!"
                        : $"{n} {call}{(n == 1 ? "" : "S")} ON INTERCEPT COURSE!", 3.4f);
                }
                m.IsReadyToTurnIn = true;
                break;
            }
            case MissionObjectiveKind.DestroyTarget:
            case MissionObjectiveKind.EscortOrClearZone:
            {
                Vector3 center = new(-300f, 200f, 3300f);
                if (m.HasProtectee)
                {
                    var station = world.Entities.FirstOrDefault(e => e.IsStation);
                    var prot = world.SpawnShip(m.ProtecteeShipType, new Vector3(380f, 40f, 1700f), hostile: false);
                    prot.MissionId = m.MissionId;
                    prot.IsMissionTarget = true;
                    prot.IsMissionProtectee = true;
                    prot.Callsign = m.ProtecteeCallsign;
                    prot.Speed = 70f;
                    Vector3 toSt = station != null ? station.Position - prot.Position : Vector3.UnitZ;
                    prot.Nose = toSt.LengthSquared() > 1f ? Vector3.Normalize(toSt) : Vector3.UnitZ;
                    prot.Side = Vector3.Normalize(Vector3.Cross(MathF.Abs(prot.Nose.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, prot.Nose));
                    prot.Roof = Vector3.Cross(prot.Nose, prot.Side);
                    m.ProtecteeHullPct = 100f;
                    center = prot.Position + new Vector3(0f, 150f, 1300f);
                }
                if (m.Category == MissionCategory.PirateNest)
                {
                    for (int r = 0; r < 4; r++)
                        world.SpawnShip(r % 2 == 0 ? ShipType.Asteroid : ShipType.Boulder, center + SpreadPos(r, 4, 700f, -200f), hostile: false);
                }

                int remaining = Math.Max(1, m.RequiredCount - m.CurrentCount);
                SpawnGroup(m.TargetShipType, remaining, m.TargetCallsign, center, remaining > 1 ? 900f : 0f, escort: false);
                if (m.EscortCount > 0)
                    SpawnGroup(m.EscortShipType, m.EscortCount, m.EscortCallsign, center + new Vector3(0f, 0f, 250f), 420f, escort: true);

                world.SetMessage(m.HasProtectee
                    ? $"{m.ProtecteeCallsign} UNDER ATTACK - DESTROY {remaining} RAIDERS!"
                    : $"MISSION TARGET DETECTED: {m.TargetCallsign}!", 3.4f);
                break;
            }
            case MissionObjectiveKind.ScoopQuestCanister:
            {
                int pods = Math.Max(1, m.RequiredCount - m.CurrentCount);
                for (int k = 0; k < pods; k++)
                {
                    var type = m.PodsAreEscapePods ? ShipType.EscapePod : ShipType.CargoCanister;
                    var pod = world.SpawnShip(type, new Vector3(220f, 110f, 2350f) + SpreadPos(k, pods, pods > 1 ? 520f : 0f, 0f), hostile: false, "MISSION SALVAGE");
                    pod.IsCanister = true;
                    pod.IsRock = false;
                    pod.IsMissionTarget = true;
                    pod.MissionId = m.MissionId;
                    pod.Callsign = m.PodsAreEscapePods ? $"SURVIVOR POD {k + 1}" : m.QuestCargoLabel.ToUpperInvariant();
                    pod.Speed = 6f + k * 2f;
                }
                if (legacy)
                    SpawnMissionShip(world, m.TargetShipType, m, new Vector3(-860f, 220f, 2850f), hostile: true, m.TargetCallsign);
                else if (m.EscortCount > 0)
                    SpawnGroup(m.EscortShipType, m.EscortCount, m.EscortCallsign, new Vector3(-900f, 240f, 3000f), 500f, escort: true);
                world.SetMessage(m.PodsAreEscapePods
                    ? $"{pods} SURVIVOR POD{(pods == 1 ? "" : "S")} ON SCANNER - SCOOP AT <120M!"
                    : "SALVAGE POD LOCATED - SCOOP AT <120M!", 3.4f);
                break;
            }
            case MissionObjectiveKind.ScanTargetCloseRange:
            {
                var beacon = SpawnMissionShip(world, m.TargetShipType, m, new Vector3(260f, 110f, 2750f), hostile: false, m.TargetCallsign);
                beacon.IsScanTarget = true;
                beacon.Speed = beacon.IsRock ? 6f : 18f;
                if (m.EscortCount > 0)
                    SpawnGroup(m.EscortShipType, m.EscortCount, m.EscortCallsign, new Vector3(-1000f, 260f, 3300f), 500f, escort: true);
                world.SetMessage($"SCAN TARGET AHEAD: HOLD <550M FROM {m.TargetCallsign}", 3.6f);
                break;
            }
        }
    }

    /// <summary>Convoy contracts: raiders near the protected freighter pour fire into it; if it dies, the contract fails.</summary>
    private static void UpdateConvoyProtection(float dt, CommanderState cmd, SpaceWorld world)
    {
        foreach (var m in cmd.ActiveMissions.ToList())
        {
            if (!m.HasProtectee || m.IsReadyToTurnIn) continue;
            var prot = world.Entities.FirstOrDefault(e => e.IsMissionProtectee && e.MissionId == m.MissionId);
            if (prot == null) continue;

            float before = m.ProtecteeHullPct;
            foreach (var r in world.Entities)
            {
                if (r.MissionId != m.MissionId || !r.Hostile || r.IsMissionProtectee) continue;
                if (Vector3.Distance(r.Position, prot.Position) > 2200f) continue;
                if (Random.Shared.NextSingle() < 0.35f * dt)
                {
                    world.LaserFlashes.Add(new LaserFlash
                    {
                        Start = r.Position + r.Nose * (r.Blueprint.BoundingRadius * 0.6f),
                        End = prot.Position,
                        Color = C64Palette.LightRed,
                        Timer = 0.14f
                    });
                    prot.Energy -= 3f + m.Tier;
                    prot.HitFlashTimer = 0.12f;
                }
            }
            m.ProtecteeHullPct = Math.Clamp(prot.Energy / Math.Max(1f, prot.Blueprint.MaxEnergy) * 100f, 0f, 100f);
            if (before > 50f && m.ProtecteeHullPct <= 50f)
                world.SetMessage($"{m.ProtecteeCallsign}: HULL AT 50% - GET THEM OFF US!", 3.0f);
            else if (before > 25f && m.ProtecteeHullPct <= 25f)
                world.SetMessage($"{m.ProtecteeCallsign}: HULL CRITICAL - MAYDAY!", 3.0f);

            if (prot.Energy <= 0f)
                world.DestroyMissionEntity(prot, cmd); // fires OnShipDestroyed -> contract fails
        }
    }
}
