using System.Numerics;

namespace Alite;

/// <summary>
/// Six more mechanic contracts:
/// mining claims (shoot rocks apart, pull the ore in), debris-field runs (thread a tumbling wreck field to a
/// flight recorder), capture-alive bounties (disable, accept the surrender, tow it in), decoy bounties (three
/// identical ships - scan to find the real one), tailing a courier (stay 1.5-5.5 km behind it) and double-cross
/// deliveries (a broker offers more for your cargo - betray the client and enforcers hunt you).
/// </summary>
public static partial class MissionEngine
{
    public const float CaptureSurrenderFraction = 0.3f;
    public const float TailMinRange = 1500f, TailMaxRange = 5500f, TailDistance = 9000f, TailCourierSpeed = 110f;
    public const float TailSpotSeconds = 3f, TailLoseSeconds = 8f;
    public const float DoubleCrossOfferMult = 1.7f;
    public const float TailBlackmailMult = 1.8f;
    public const int DoubleCrossHunterWaves = 2;
    private const string DecoyLetters = "ABC";

    private static readonly string[] OreNames = ["rare-earth ore", "cobalt-iridium ore", "raw platinum matrix", "helium-ice cores", "palladium sand"];
    private static readonly string[] CourierNames = ["NIGHT LANTERN", "QUIET MERCY", "GREY SPARROW", "LOW TIDE", "PALE COURIER"];
    private static readonly string[] SealedCargo = ["Sealed Reactor Cores", "Encrypted Data Vaults", "Prototype Drive Coils", "Diplomatic Pouches", "Bonded Gem Caskets"];
    private static readonly string[] BrokerNames = ["Silk Varo", "Madame Oket", "Dex Halloran", "The Lantern Broker", "Jory Fane"];
    private static readonly ShipType[] DecoyHulls = [ShipType.CobraMk3, ShipType.Python, ShipType.AspMk2, ShipType.CobraMk1];

    // ───────────────────────────── Generation ─────────────────────────────

    private static bool BuildPlusContract(MissionCategory cat, MissionInstance m, Dictionary<string, string> tok, Random rng,
        int tier, ShipType raider, ShipType boss, string first, StarSystem dest,
        out string code, out string[] bodies, out string[] successes, out float basePay)
    {
        code = ""; bodies = []; successes = []; basePay = 0f;
        switch (cat)
        {
            case MissionCategory.MiningContract:
            {
                code = "MIN";
                int tons = 4 + tier;
                tok["tons"] = tons.ToString();
                tok["ore"] = Pick(rng, OreNames);
                m.Title = $"MINING CLAIM @ {dest.Name}";
                m.GiverName = $"Foreman {first}";
                m.MissionArtKey = "mission_mining";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;   // completed by the ore quota
                m.TargetCallsign = NoKillCallsign;
                m.RequiredCount = tons;
                m.EscortShipType = raider;
                m.EscortCount = 1 + tier / 2;
                m.EscortCallsign = "CLAIM JUMPER";
                m.RewardKillPoints = 2 + tier;
                bodies =
                [
                    "Our claim at {dest} is a field of {ore} rocks. Shoot them apart - a mining laser works best - and fly through the fragments: your hull magnet pulls them into the ore hopper. {tons} tonnes fills the quota.",
                    "I need {tons} tonnes of {ore} from the claim at {dest}. Break the rocks, sweep up the fragments. Claim jumpers watch that field, so don't take all day.",
                    "Honest work, Commander: {tons} tonnes of {ore} out of the {dest} claim. Crack the asteroids, catch the pieces. When you're half full, expect company."
                ];
                successes =
                [
                    "{tons} tonnes of {ore} in the hopper and the claim jumpers sent packing. The foreman paid in full.",
                    "The assay came back rich. The {dest} claim made money for once, and so did you."
                ];
                basePay = 300f + tons * 25f;
                return true;
            }
            case MissionCategory.DebrisRun:
            {
                code = "DBR";
                tok["ship"] = Pick(rng, ["liner Aurelia", "ore barge Kestrel-9", "frigate Covenant", "yacht Silver Hush"]);
                m.Title = $"DEBRIS FIELD RUN @ {dest.Name}";
                m.GiverName = $"Salvage Master {first}";
                m.MissionArtKey = "mission_debris";
                m.Objective = MissionObjectiveKind.ScoopQuestCanister;
                m.TargetShipType = ShipType.CargoCanister;
                m.TargetCallsign = "FLIGHT RECORDER";
                m.QuestCargoLabel = "Flight Recorder";
                m.RequiredCount = 1;
                SetAmbush(m, rng, tier, raider, "WRECK PICKER", minTier: 3);
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "The {ship} broke up off {dest}. Its flight recorder is sitting in the middle of the debris - and the debris is still tumbling. Fly in slow, don't hit anything, scoop the recorder.",
                    "Nobody else will go into the {ship}'s debris field at {dest}. Rocks and wreckage everywhere, all moving. The flight recorder is in the heart of it.",
                    "I need the {ship}'s flight recorder from the wreck field off {dest}. Thread the debris; every hit costs you shields."
                ];
                successes =
                [
                    "You threaded the {ship}'s debris field and came out with the recorder. The inquiry board is grateful.",
                    "Recorder recovered, hull mostly intact. Nice flying through that mess."
                ];
                basePay = 380f;
                return true;
            }
            case MissionCategory.CaptureAlive:
            {
                code = "CAP";
                string name = $"{Pick(rng, BountyFirst)} {Pick(rng, BountyLast)}";
                tok["target"] = name;
                tok["ship"] = ShipDisplayName(boss);
                m.Title = $"TAKE ALIVE: {name.ToUpperInvariant()}";
                m.GiverName = $"{first} (Warrant Desk)";
                m.MissionArtKey = "mission_capture";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;   // completed by towing the prisoner in
                m.TargetShipType = boss;
                m.TargetCallsign = NoKillCallsign;
                m.ProtecteeCallsign = name.ToUpperInvariant();
                m.ProtecteeShipType = boss;
                m.RequiredCount = 1;
                m.WaveCount = tier >= 3 ? 1 : 0;   // bodyguards
                m.EscortShipType = raider;
                m.EscortCallsign = "BODYGUARD";
                m.RewardLegalRelief = 10;
                m.RewardKillPoints = 8 + tier * 2;
                bodies =
                [
                    "{target} knows things the court needs - so we need {target} ALIVE. The {ship} is near {dest}. Shoot it down below a third of its hull and it will surrender. Then stop shooting, come alongside slowly and tow it in.",
                    "Dead is worth nothing on this warrant. Knock {target}'s {ship} near {dest} down until it gives up, then tow it to the station. Kill it and you're paid nothing.",
                    "Capture contract: {target}, flying a {ship} at {dest}. Disable, accept the surrender, tow. One shot too many and the warrant burns with the ship."
                ];
                successes =
                [
                    "{target} is in a cell and talking. The Warrant Desk paid the live-capture premium.",
                    "Towed in alive. {target} looked almost relieved to see the station brig."
                ];
                basePay = 560f;
                return true;
            }
            case MissionCategory.DecoyBounty:
            {
                code = "DCY";
                string name = $"{Pick(rng, BountyFirst)} {Pick(rng, BountyLast)}";
                var hull = Pick(rng, DecoyHulls);
                tok["target"] = name;
                tok["ship"] = ShipDisplayName(hull);
                m.Title = $"WHICH ONE? {name.ToUpperInvariant()}";
                m.GiverName = $"Inspector {first}";
                m.MissionArtKey = "mission_decoy";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = hull;
                m.TargetCallsign = $"WANTED: {name.ToUpperInvariant()}";
                m.RequiredCount = 1;
                m.WaveCount = rng.Next(3);   // which suspect is real
                m.RewardLegalRelief = 5;
                m.RewardKillPoints = 6 + tier * 2;
                bodies =
                [
                    "{target} is hiding in plain sight near {dest}: three identical {ship}s flying together, and only one is the real thing. Get within 550 m and scan them. Shoot an innocent and it's on your record.",
                    "Three {ship}s, one {target}. The other two are paid decoys - real, innocent pilots. Scan them up close near {dest}, find the right one, then take it down.",
                    "Tricky one: {target} flies with two lookalike {ship}s at {dest}. Scan, don't guess. Murdering a decoy makes you the criminal."
                ];
                successes =
                [
                    "You found {target} among the decoys and nobody innocent got hurt. Clean work.",
                    "The scan never lies. {target} is finished; the decoys flew home shaken but alive."
                ];
                basePay = 480f;
                return true;
            }
            case MissionCategory.TailCourier:
            {
                code = "TAIL";
                tok["courier"] = Pick(rng, CourierNames);
                m.Title = $"TAIL THE {tok["courier"]}";
                m.GiverName = $"Agent {first} (GalCop Intel)";
                m.MissionArtKey = "mission_tail";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;   // completed by the meeting
                m.TargetShipType = ShipType.ImperialCourier;
                m.TargetCallsign = NoKillCallsign;
                m.ProtecteeCallsign = tok["courier"];
                m.ProtecteeShipType = ShipType.ImperialCourier;
                m.EscortShipType = boss;   // the contact it meets
                m.EscortCallsign = "CONTACT";
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "A courier, the {courier}, is carrying something to a meeting near {dest}. Follow it - not closer than 1.5 km or it spots you, not further than 5.5 km or you lose it. When the meeting happens, call it in. Or don't. Your choice.",
                    "Tail job at {dest}: the {courier} is going to meet someone. Keep 1.5 to 5.5 km behind and watch. Who it meets is worth money - to us, or to them.",
                    "Shadow the {courier} out of {dest}. Too close and it bolts, too far and it's gone. Find out who it meets."
                ];
                successes =
                [
                    "You stayed on the {courier}'s tail all the way to the meeting. GalCop Intel has names now.",
                    "Perfect shadow work. The {courier} never knew you were there."
                ];
                basePay = 450f;
                return true;
            }
            case MissionCategory.DoubleCross:
            {
                code = "DBL";
                string cargo = Pick(rng, SealedCargo);
                tok["cargo"] = cargo;
                tok["client"] = Pick(rng, ["the Halcyon Guild", "Station Magistrate Orr", "the Vasquez Combine", "House Delmar"]);
                m.Title = $"SEALED CARGO -> {dest.Name}";
                m.GiverName = first;
                m.MissionArtKey = "mission_doublecross";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = 2;
                m.QuestCargoLabel = cargo;
                m.TargetCallsign = NoKillCallsign;
                m.ProtecteeCallsign = Pick(rng, BrokerNames).ToUpperInvariant();
                m.ProtecteeShipType = ShipType.Python;
                m.EscortShipType = raider;
                m.EscortCallsign = "BROKER'S GUARD";
                m.RewardKillPoints = 2 + tier;
                bodies =
                [
                    "Two tonnes of {cargo} for {client} at {dest}. Sealed, bonded, no questions. People will offer you more for it on the way. Don't listen to them.",
                    "{client} is waiting for these {cargo} at {dest}. You'd be amazed what some brokers would pay to get their hands on them. Deliver as agreed and we stay friends.",
                    "Simple delivery: {cargo}, sealed, to {client} at {dest}. If anyone tries to buy them off you, remember who has a long memory."
                ];
                successes =
                [
                    "The {cargo} reached {client} with the seals unbroken. Loyalty pays, eventually.",
                    "Delivered as agreed. {client} noticed the broker's guns didn't change your mind."
                ];
                basePay = 340f;
                return true;
            }
        }
        return false;
    }

    // ───────────────────────────── Encounters ─────────────────────────────

    private static void SpawnPlusEncounter(MissionInstance m, SpaceWorld world, Vector3 c)
    {
        var rng = new Random(StableHash(m.MissionId));
        switch (m.Category)
        {
            case MissionCategory.MiningContract:
            {
                for (int r = 0; r < 7; r++)
                {
                    float a = r * 2.399f;
                    float rad = 350f + (r % 3) * 380f;
                    var rock = world.SpawnShip(ShipType.Asteroid, c + new Vector3(MathF.Cos(a) * rad, (r % 3 - 1) * 180f, MathF.Sin(a) * rad), hostile: false);
                    rock.Speed = 3f;
                }
                world.SetMessage("MINING CLAIM: SHOOT THE ROCKS APART, FLY THROUGH THE ORE", 3.8f);
                break;
            }
            case MissionCategory.DebrisRun:
            {
                var pod = SpawnMissionShip(world, ShipType.CargoCanister, m, c, hostile: false, m.TargetCallsign);
                pod.IsCanister = true;
                pod.Speed = 0f;
                for (int k = 0; k < 34; k++)
                {
                    float r = 260f + MathF.Pow(rng.NextSingle(), 0.7f) * 1500f;
                    var type = rng.NextSingle() < 0.8f ? ShipType.Boulder : ShipType.Asteroid;
                    var d = world.SpawnShip(type, c + RandomUnit(rng) * r, hostile: false);
                    SetNose(d, RandomUnit(rng));
                    d.Speed = 4f + rng.NextSingle() * 12f;
                }
                for (int k = 0; k < m.EscortCount; k++)
                    SpawnMissionShip(world, m.EscortShipType, m, c + new Vector3(2000f, 200f, 300f) + SpreadPos(k, m.EscortCount, 400f, 0f), hostile: true, m.EscortCallsign).IsMissionEscort = true;
                world.SetMessage("DEBRIS FIELD AHEAD - THE FLIGHT RECORDER IS IN THE MIDDLE. FLY SLOW", 3.8f);
                break;
            }
            case MissionCategory.CaptureAlive:
            {
                SpawnMissionShip(world, m.TargetShipType, m, c, hostile: true, m.ProtecteeCallsign);
                for (int k = 0; k < m.WaveCount; k++)
                    SpawnMissionShip(world, m.EscortShipType, m, c + SpreadPos(k, m.WaveCount, 600f, 300f), hostile: true, m.EscortCallsign).IsMissionEscort = true;
                world.SetMessage($"TAKE {m.ProtecteeCallsign} ALIVE: DISABLE BELOW 30% HULL, THEN TOW", 3.8f);
                break;
            }
            case MissionCategory.DecoyBounty:
            {
                Vector3 nose = Vector3.Normalize(new Vector3(0.4f, 0.05f, 1f));
                for (int k = 0; k < 3; k++)
                {
                    var s = SpawnMissionShip(world, m.TargetShipType, m, c + new Vector3((k - 1) * 450f, (k % 2) * 120f, k * 90f), hostile: false, $"SUSPECT {DecoyLetters[k]}");
                    s.IsScanTarget = true;
                    s.Speed = 70f;
                    SetNose(s, nose);
                }
                world.SetMessage("THREE IDENTICAL SUSPECTS - SCAN THEM WITHIN 550 M. DON'T SHOOT THE INNOCENT", 3.8f);
                break;
            }
            case MissionCategory.TailCourier:
            {
                var courier = SpawnMissionShip(world, m.ProtecteeShipType, m, c, hostile: false, m.ProtecteeCallsign);
                courier.Speed = 0f;   // sets off once the site wakes
                SetNose(courier, Vector3.Normalize(new Vector3(0.35f, 0.1f, 1f)));
                world.SetMessage($"TARGET {m.ProtecteeCallsign}: STAY {TailMinRange / 1000f:0.0}-{TailMaxRange / 1000f:0.0} KM BEHIND IT", 3.8f);
                break;
            }
            case MissionCategory.DoubleCross:
            {
                var broker = SpawnMissionShip(world, m.ProtecteeShipType, m, c, hostile: false, m.ProtecteeCallsign);
                broker.Speed = 0f;
                for (int k = 0; k < 2; k++)
                {
                    var g = SpawnMissionShip(world, m.EscortShipType, m, c + SpreadPos(k, 2, 350f, 150f), hostile: false, m.EscortCallsign);
                    g.IsMissionEscort = true;
                    g.Speed = 0f;
                }
                break;
            }
        }
    }

    private static string? PlusSiteLabel(MissionInstance m) => m.Category switch
    {
        MissionCategory.MiningContract => "MINING CLAIM",
        MissionCategory.DebrisRun => "DEBRIS FIELD",
        MissionCategory.CaptureAlive => "FUGITIVE",
        MissionCategory.DecoyBounty => "SUSPECTS",
        MissionCategory.TailCourier => "COURIER",
        MissionCategory.DoubleCross => "BROKER",
        _ => null
    };

    // ───────────────────────────── Per-frame ─────────────────────────────

    private static void UpdatePlusMechanic(float dt, CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        switch (m.Category)
        {
            case MissionCategory.MiningContract: UpdateMining(m, st, world); break;
            case MissionCategory.CaptureAlive: UpdateCapture(dt, m, st, world); break;
            case MissionCategory.TailCourier: UpdateTail(dt, cmd, m, st, world); break;
            case MissionCategory.DoubleCross: UpdateDoubleCross(cmd, m, st, world); break;
        }
    }

    /// <summary>True while a mining contract in this system still needs ore (ore fragments get magnetised).</summary>
    public static bool WantsMissionOre(CommanderState cmd) =>
        cmd.ActiveMissions.Any(m => m.Category == MissionCategory.MiningContract && !m.IsReadyToTurnIn
                                    && m.GalaxyNumber == cmd.GalaxyNumber && m.TargetSystemIndex == cmd.CurrentSystemIndex);

    public static void OnOreScooped(CommanderState cmd, SpaceWorld world)
    {
        var m = cmd.ActiveMissions.FirstOrDefault(x => x.Category == MissionCategory.MiningContract && !x.IsReadyToTurnIn
                                                         && x.GalaxyNumber == cmd.GalaxyNumber && x.TargetSystemIndex == cmd.CurrentSystemIndex);
        if (m == null) return;
        m.CurrentCount++;
        if (m.CurrentCount >= m.RequiredCount)
        {
            m.IsReadyToTurnIn = true;
            world.SetMessage($"ORE QUOTA FILLED ({m.RequiredCount}T) - DOCK FOR PAYMENT", 4f);
        }
        else world.SetMessage($"ORE {m.CurrentCount}/{m.RequiredCount}T IN THE HOPPER", 1.6f);
    }

    private static void UpdateMining(MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || st.Flag || world.IsMissionSiteDormant(m.MissionId)) return;
        if (m.CurrentCount * 2 < m.RequiredCount) return;
        st.Flag = true;
        for (int k = 0; k < m.EscortCount; k++)
            SpawnMissionShip(world, m.EscortShipType, m, new Vector3(-900f + k * 900f, 250f, -2000f), hostile: true, m.EscortCallsign);
        world.SetMessage("CLAIM JUMPERS! THEY WANT YOUR ORE - DRIVE THEM OFF", 3.6f);
    }

    private static void UpdateCapture(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn) return;
        var target = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.ProtecteeCallsign);
        if (target == null) return;
        if (!target.IsMissionProtectee)
        {
            if (target.Energy < target.Blueprint.MaxEnergy * CaptureSurrenderFraction) Surrender(target, m, world);
            return;
        }
        UpdateTow(dt, m, st, world);
    }

    private static void Surrender(SpaceEntity e, MissionInstance m, SpaceWorld world)
    {
        e.Hostile = false;
        e.HoldFire = true;
        e.Speed = 0f;
        e.PreyEntityId = -1;
        e.IsMissionProtectee = true;
        e.Energy = MathF.Max(e.Energy, 1f);
        world.SetMessage($"{m.ProtecteeCallsign} SURRENDERS! CEASE FIRE - COME ALONGSIDE BELOW 90 M/S TO TOW", 4.2f);
    }

    /// <summary>A capture target the player's laser would destroy surrenders instead (the first time).</summary>
    public static bool TrySpareCaptureTarget(CommanderState cmd, SpaceEntity e, SpaceWorld world)
    {
        if (string.IsNullOrEmpty(e.MissionId) || e.IsMissionProtectee) return false;
        var m = cmd.ActiveMissions.FirstOrDefault(x => x.MissionId == e.MissionId);
        if (m == null || m.Category != MissionCategory.CaptureAlive || m.IsReadyToTurnIn || e.Callsign != m.ProtecteeCallsign) return false;
        e.Energy = e.Blueprint.MaxEnergy * 0.15f;
        Surrender(e, m, world);
        return true;
    }

    private static bool OnDecoyScanned(MissionInstance m, SpaceWorld world, SpaceEntity scanned)
    {
        string realCall = $"SUSPECT {DecoyLetters[Math.Clamp(m.WaveCount, 0, 2)]}";
        scanned.IsScanTarget = false;
        if (scanned.Callsign == realCall)
        {
            foreach (var other in world.Entities.Where(e => e.MissionId == m.MissionId && e.IsScanTarget))
            {
                other.IsScanTarget = false;
                other.Callsign = "CLEARED CIVILIAN";
            }
            world.SetMessage($"MATCH! {realCall} IS {m.TargetCallsign.Replace("WANTED: ", "")} - TAKE IT DOWN!", 4f);
            scanned.Callsign = m.TargetCallsign;
            scanned.Hostile = true;
            scanned.AttackReason = m.Title;
        }
        else
        {
            world.SetMessage($"{scanned.Callsign} IS CLEAN - AN INNOCENT PILOT. SCAN ANOTHER", 3.4f);
            scanned.Callsign = "CLEARED CIVILIAN";
        }
        return true;
    }

    private static void UpdateTail(float dt, CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || world.IsMissionSiteDormant(m.MissionId)) return;
        var courier = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.ProtecteeCallsign);
        if (courier == null) return;
        float dist = courier.Position.Length();
        st.Dist = dist;

        if (st.Flag)
        {
            // The meeting: GalCop Intel calls - report it, or squeeze the contact yourself
            var contact = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.EscortCallsign);
            if (!st.Flag3)
            {
                if (world.OpenScriptedHail(HailKind.Intel, courier, cmd, BuildTailChoice(cmd, m, st, world, courier, contact), m.GiverName) != null)
                    st.Flag3 = true;
                else if ((st.Timer2 += dt) > 10f) { st.Flag3 = true; ResolveTail(cmd, m, st, world, courier, contact, blackmail: false); }
            }
            else if (!st.Flag2 && world.Hail?.EntityId != courier.Id)
                ResolveTail(cmd, m, st, world, courier, contact, blackmail: false);   // channel closed unanswered: Intel files it
            return;
        }

        courier.Speed = TailCourierSpeed;
        st.Meter += courier.Speed * dt;
        if (dist < TailMinRange)
        {
            st.Timer += dt;
            if (Throttle(st, dt, 1f)) world.SetMessage($"TOO CLOSE - {m.ProtecteeCallsign} WILL SPOT YOU! DROP BACK ({(int)MathF.Ceiling(TailSpotSeconds - st.Timer)}S)", 1.2f);
            if (st.Timer >= TailSpotSeconds) { FailTail(cmd, m, world, courier, "SPOTTED YOU AND BOLTED"); return; }
        }
        else st.Timer = MathF.Max(0f, st.Timer - dt * 0.5f);

        if (dist > TailMaxRange)
        {
            st.Timer2 += dt;
            if (Throttle(st, dt, 1f)) world.SetMessage($"LOSING {m.ProtecteeCallsign} - CLOSE IN ({(int)MathF.Ceiling(TailLoseSeconds - st.Timer2)}S)", 1.2f);
            if (st.Timer2 >= TailLoseSeconds) { FailTail(cmd, m, world, courier, "SLIPPED AWAY - CONTACT LOST"); return; }
        }
        else st.Timer2 = 0f;

        if (st.Meter >= TailDistance)
        {
            st.Flag = true;
            st.Timer2 = 0f;
            courier.Speed = 0f;
            var contact = SpawnMissionShip(world, m.EscortShipType, m, courier.Position + courier.Side * 260f + courier.Nose * 120f, hostile: false, m.EscortCallsign);
            contact.Speed = 0f;
            world.SetMessage($"{m.ProtecteeCallsign} HAS MET ITS CONTACT - STAND BY", 3f);
        }
    }

    private static void FailTail(CommanderState cmd, MissionInstance m, SpaceWorld world, SpaceEntity courier, string why)
    {
        world.RemoveWithJumpFlash(courier);
        cmd.ActiveMissions.Remove(m);
        cmd.MissionsFailed++;
        world.SetMessage($"{m.ProtecteeCallsign} {why}. CONTRACT FAILED", 4f);
    }

    private static DialogueTree BuildTailChoice(CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world, SpaceEntity courier, SpaceEntity? contact)
    {
        string normal = MarketDatabase.FormatCredits(m.RewardCreditsTenths);
        string black = MarketDatabase.FormatCredits((long)(m.RewardCreditsTenths * TailBlackmailMult));
        var t = new DialogueTree { Id = "tail_choice", Title = "MEETING" };
        t.Add("start", m.GiverName,
            $"We see it too: the {m.ProtecteeCallsign} handing a package to a {contact?.Blueprint.Name ?? "ship"}. Report it and we move in - {normal}, and it helps your record. Or... those two would pay a lot to keep this quiet. We never had this talk.",
            DialogueTree.Go($"\"Report it. Move in.\" ({normal})", "report", c => { ResolveTail(cmd, m, st, world, courier, contact, blackmail: false); return null; }),
            DialogueTree.Go($"\"I'll squeeze them myself.\" ({black}, crime)", "black", c => { ResolveTail(cmd, m, st, world, courier, contact, blackmail: true); return null; }));
        t.Add("report", m.GiverName, "Good. Patrols are inbound - they'll jump before we arrive, but we have their faces now. Dock for your fee.");
        t.Add("black", m.GiverName, "...I didn't hear that. And Commander - they paid, but they sent their guard after you.");
        return t;
    }

    private static void ResolveTail(CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world, SpaceEntity courier, SpaceEntity? contact, bool blackmail)
    {
        if (st.Flag2) return;
        st.Flag2 = true;
        m.IsReadyToTurnIn = true;
        m.CurrentCount = 1;
        if (blackmail)
        {
            m.RewardCreditsTenths = (long)Math.Round(m.RewardCreditsTenths * TailBlackmailMult / 10.0) * 10;
            m.RewardLegalRelief = 0;
            cmd.LegalScore += 20;
            world.SendShipAway(courier, 6f);
            if (contact != null) { contact.Hostile = true; contact.HoldFire = false; contact.AttackReason = "BLACKMAIL"; }
            world.SetMessage("BLACKMAIL PAID - BUT THE CONTACT IS COMING FOR YOU. DOCK TO COLLECT", 4.2f);
        }
        else
        {
            m.RewardLegalRelief = Math.Max(m.RewardLegalRelief, 8);
            world.SendShipAway(courier, 5f);
            if (contact != null) world.SendShipAway(contact, 5f);
            world.SetMessage("MEETING REPORTED TO GALCOP INTEL - DOCK FOR YOUR FEE", 4.2f);
        }
    }

    private static void UpdateDoubleCross(CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || st.Flag2 || world.IsMissionSiteDormant(m.MissionId)) return;
        var broker = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.ProtecteeCallsign);
        if (broker == null) return;
        if (!st.Flag3)
        {
            if (broker.Position.Length() > 5000f) return;
            if (world.OpenScriptedHail(HailKind.Broker, broker, cmd, BuildBrokerOffer(cmd, m, st, world), m.ProtecteeCallsign) != null)
                st.Flag3 = true;
            return;
        }
        if (world.Hail?.EntityId != broker.Id) ResolveDoubleCross(cmd, m, st, world, sell: false);   // walked away from the offer
    }

    public static long DoubleCrossOfferTenths(MissionInstance m) => (long)Math.Round(m.RewardCreditsTenths * DoubleCrossOfferMult / 10.0) * 10;

    private static DialogueTree BuildBrokerOffer(CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        string offer = MarketDatabase.FormatCredits(DoubleCrossOfferTenths(m));
        string fee = MarketDatabase.FormatCredits(m.RewardCreditsTenths);
        var t = new DialogueTree { Id = "broker_offer", Title = "OFFER" };
        t.Add("start", m.ProtecteeCallsign,
            $"Commander. Those {m.QuestCargoLabel} in your hold - your client pays you {fee}. I pay {offer}, right here, right now. Your client will be... disappointed. But disappointment is cheap.",
            DialogueTree.Go($"\"Sold.\" (+{offer} now, the client's enforcers hunt you)", "sold", c => { ResolveDoubleCross(cmd, m, st, world, sell: true); return null; }),
            DialogueTree.Go("\"My client gets the cargo.\"", "refused", c => { ResolveDoubleCross(cmd, m, st, world, sell: false); return null; }));
        t.Add("sold", m.ProtecteeCallsign, "A pleasure. Watch your back for a while - your former client has friends with guns.");
        t.Add("refused", m.ProtecteeCallsign, "Loyal. How touching. Then nobody gets it - guards, open fire!");
        return t;
    }

    private static void ResolveDoubleCross(CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world, bool sell)
    {
        if (st.Flag2) return;
        st.Flag2 = true;
        var crew = world.Entities.Where(e => e.MissionId == m.MissionId).ToList();
        if (sell)
        {
            long offer = DoubleCrossOfferTenths(m);
            cmd.CashTenths += offer;
            cmd.ActiveMissions.Remove(m);
            cmd.BetrayalHunterWaves += DoubleCrossHunterWaves;
            foreach (var e in crew) { e.MissionId = ""; world.SendShipAway(e, 6f); }
            world.SetMessage($"CARGO SOLD FOR {MarketDatabase.FormatCredits(offer)} - YOUR CLIENT WILL SEND ENFORCERS", 4.5f);
        }
        else
        {
            foreach (var e in crew) { e.Hostile = true; e.HoldFire = false; e.AttackReason = "BROKER'S GUNS"; }
            world.SetMessage("THE BROKER OPENS FIRE - FIGHT OR RUN FOR THE STATION!", 3.8f);
        }
    }

    /// <summary>After a double-cross, enforcer squads wait for you on the next system arrivals.</summary>
    private static void SpawnBetrayalHunters(CommanderState cmd, SpaceWorld world)
    {
        if (cmd.BetrayalHunterWaves <= 0) return;
        cmd.BetrayalHunterWaves--;
        int tier = Math.Clamp(cmd.StandingTier, 1, 5);
        var types = TierRaiders[tier - 1];
        for (int k = 0; k < 2; k++)
        {
            var e = world.SpawnShip(types[k % types.Length], new Vector3(-700f + k * 1400f, 200f, 2600f + k * 300f), hostile: true, "CONTRACT ENFORCER");
            e.Callsign = "ENFORCER";
        }
        world.SetMessage("ENFORCERS FROM THE CLIENT YOU BETRAYED ARE WAITING FOR YOU!", 4f);
    }

    // ───────────────────────────── Kills & HUD ─────────────────────────────

    private static bool OnPlusShipDestroyed(CommanderState cmd, MissionInstance m, SpaceEntity victim, SpaceWorld world)
    {
        switch (m.Category)
        {
            case MissionCategory.CaptureAlive when victim.Callsign == m.ProtecteeCallsign && !m.IsReadyToTurnIn:
                cmd.ActiveMissions.Remove(m);
                cmd.MissionsFailed++;
                world.TowSpeedCap = 0f;
                world.SetMessage($"{m.ProtecteeCallsign} IS DEAD - THE WARRANT WANTED THEM ALIVE. CONTRACT FAILED", 4.2f);
                return true;
            case MissionCategory.CaptureAlive:
                return true;   // bodyguards don't count for anything
            case MissionCategory.DecoyBounty when victim.Callsign.StartsWith("SUSPECT") || victim.Callsign == "CLEARED CIVILIAN":
            {
                string realCall = $"SUSPECT {DecoyLetters[Math.Clamp(m.WaveCount, 0, 2)]}";
                if (victim.Callsign == realCall && !m.IsReadyToTurnIn)
                {
                    m.CurrentCount = m.RequiredCount;
                    m.IsReadyToTurnIn = true;
                    world.SetMessage("LUCKY SHOT - THAT WAS THE REAL ONE. DOCK FOR THE BOUNTY", 4f);
                }
                else
                {
                    cmd.LegalScore += 25;
                    world.SetMessage("YOU KILLED AN INNOCENT DECOY PILOT - CRIME RECORDED!", 4f);
                }
                return true;
            }
            case MissionCategory.TailCourier when victim.Callsign == m.ProtecteeCallsign && !m.IsReadyToTurnIn:
                cmd.ActiveMissions.Remove(m);
                cmd.MissionsFailed++;
                world.SetMessage("YOU DESTROYED THE COURIER - SO MUCH FOR A QUIET TAIL. CONTRACT FAILED", 4.2f);
                return true;
            case MissionCategory.TailCourier or MissionCategory.DoubleCross or MissionCategory.MiningContract:
                return true;
        }
        return false;
    }

    private static string PlusHudStatus(MissionInstance m, MechState? st) => m.Category switch
    {
        MissionCategory.MiningContract => $"{m.Title}: ORE {m.CurrentCount}/{m.RequiredCount}T - SHOOT ROCKS, SWEEP FRAGMENTS",
        MissionCategory.DebrisRun => $"{m.Title}: SCOOP THE FLIGHT RECORDER - MIND THE DEBRIS",
        MissionCategory.CaptureAlive => st?.Flag == true
            ? $"{m.Title}: TOW LOCKED - HAUL TO THE STATION"
            : $"{m.Title}: DISABLE (<30% HULL), THEN TOW BELOW 90 M/S",
        MissionCategory.DecoyBounty => $"{m.Title}: SCAN SUSPECTS (<550 M) - DON'T SHOOT CIVILIANS",
        MissionCategory.TailCourier => st?.Flag == true
            ? $"{m.Title}: MEETING UNDER WAY"
            : $"{m.Title}: {((st?.Dist ?? 0f) / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM (KEEP 1.5-5.5) | ROUTE {Pct((st?.Meter ?? 0f) / TailDistance)}",
        MissionCategory.DoubleCross => $"{m.Title}: DELIVER {m.QuestCargoLabel.ToUpperInvariant()} - DOCK",
        _ => m.Title
    };
}
