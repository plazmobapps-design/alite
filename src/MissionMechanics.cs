using System.Numerics;

namespace Alite;

/// <summary>
/// Ten contract types built around a distinct in-flight mechanic instead of "fly in, shoot, dock":
/// signal triangulation, runners that jump away, moving convoys, rock ambushes, pirate tolls,
/// silent running past customs, beacon chains, salvage towing, covert recon and outpost defence.
/// Persistent progress lives on <see cref="MissionInstance"/>; per-flight state (timers, meters)
/// lives in <see cref="MechState"/> and resets on every system entry or launch.
/// </summary>
public static partial class MissionEngine
{
    public static readonly MissionCategory[] MechanicCategories =
    [
        MissionCategory.SignalTrace, MissionCategory.RunnerBounty, MissionCategory.ConvoyShepherd, MissionCategory.RockAmbush,
        MissionCategory.PirateToll, MissionCategory.CustomsRun, MissionCategory.BeaconChain, MissionCategory.SalvageTow,
        MissionCategory.ReconSurvey, MissionCategory.OutpostDefense, MissionCategory.RingRace,
        MissionCategory.MiningContract, MissionCategory.DebrisRun, MissionCategory.CaptureAlive, MissionCategory.DecoyBounty,
        MissionCategory.TailCourier, MissionCategory.DoubleCross
    ];

    public static bool IsMechanicContract(MissionInstance m) => Array.IndexOf(MechanicCategories, m.Category) >= 0;

    // Never matches a ship: for contracts whose completion is not "kill N"
    private const string NoKillCallsign = "~";

    public const float SignalStartUncertainty = 8500f;
    public const float SignalFixSpeed = 120f;
    public const float SignalFixSeconds = 2.5f;
    public const float SignalFixMoveMetres = 2000f;
    public const float TowAttachRange = 260f;
    public const float TowSpeedCap = 180f;
    public const float ReconMinRange = 1200f, ReconMaxRange = 4000f, ReconSpotRange = 900f, ReconSeconds = 12f;
    public const float CustomsDetectBase = 900f, CustomsDetectPerSpeed = 7f;

    private sealed class MechState
    {
        public float Timer, Timer2, Meter, MsgTimer;
        public int Wave;
        public bool Flag, Flag2, Flag3;
        public float Dist;
        public Vector3 LastFixWorld;
        public bool HasFix;
    }

    private static readonly Dictionary<string, MechState> _mech = new();
    private static MechState Mech(string id) => _mech.TryGetValue(id, out var s) ? s : (_mech[id] = new MechState());
    public static void ResetMechanicState() => _mech.Clear();

    private static bool Throttle(MechState st, float dt, float every)
    {
        st.MsgTimer -= dt;
        if (st.MsgTimer > 0f) return false;
        st.MsgTimer = every;
        return true;
    }

    private static string Pct(float f) => $"{(int)(Math.Clamp(f, 0f, 1f) * 100f)}%";

    // ───────────────────────────── Contract generation ─────────────────────────────

    private static bool BuildMechanicContract(CommanderState cmd, MissionCategory cat, MissionInstance m, Dictionary<string, string> tok, Random rng,
        int tier, ShipType raider, ShipType boss, string first, StarSystem sys, StarSystem dest, StarSystem[] systems,
        out string code, out string[] bodies, out string[] successes, out float basePay)
    {
        switch (cat)
        {
            case MissionCategory.SignalTrace:
            {
                code = "SIG";
                tok["probe"] = Pick(rng, ["survey probe Ptolemy-4", "deep-space relay Lantern", "lost pilgrim skiff", "mapping drone K-77"]);
                m.Title = $"SIGNAL TRACE @ {dest.Name}";
                m.GiverName = $"Signals Officer {first}";
                m.MissionArtKey = "mission_signal";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;
                m.TargetShipType = ShipType.Shuttle;
                m.TargetCallsign = "FAINT DISTRESS SIGNAL";
                SetAmbush(m, rng, tier, raider, "SIGNAL PIRATE", minTier: 3);
                m.RewardKillPoints = 2 + tier;
                bodies =
                [
                    "The {probe} went silent near {dest}. Its beacon is too weak to fix from here - you'll have to triangulate it: slow down, take a bearing, move, take another. Then scan it.",
                    "Faint pings from the {probe}, somewhere off {dest}. Our array only gives a rough search area. Fly it, slow to a crawl for each bearing and close in.",
                    "Find the {probe}. All we know is roughly where it fell silent near {dest}. Every bearing you take from a new position shrinks the search."
                ];
                successes =
                [
                    "Triangulated, found and scanned. The {probe}'s data core is safe and the signals office is buying.",
                    "The search circle closed to nothing and there it was. The {probe} is catalogued and you are paid."
                ];
                basePay = 320f;
                return true;
            }
            case MissionCategory.RunnerBounty:
            {
                code = "RUN";
                string target = $"{Pick(rng, BountyFirst)} '{Pick(rng, ["the Hare", "Quickstep", "Ghostwake", "Slipjump", "the Eel"])}' {Pick(rng, BountyLast)}";
                tok["target"] = target;
                tok["ship"] = ShipDisplayName(boss);
                m.Title = $"RUNNER: {target.ToUpperInvariant()}";
                m.GiverName = $"{first} (Warrant Desk)";
                m.MissionArtKey = "mission_runner";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = boss;
                m.TargetCallsign = target.ToUpperInvariant();
                m.RequiredCount = 1;
                m.EscortCount = tier >= 3 ? 1 : 0;
                m.EscortShipType = raider;
                m.EscortCallsign = "RUNNER'S WING";
                m.RewardLegalRelief = 10;
                m.RewardKillPoints = 8 + tier * 2;
                foreach (var hop in PickTrail(dest, sys, systems, rng, tier >= 3 ? 2 : 1))
                {
                    m.TrailSystemIndices.Add(hop.Index);
                    m.TrailSystemNames.Add(hop.Name);
                }
                bodies =
                [
                    "{target} never fights fair - spools a hyperdrive the moment it goes wrong. Last seen near {dest} in a {ship}. Kill fast, or follow the wake.",
                    "A runner, Commander. {target} has jumped out of three traps. Corner the {ship} near {dest}, and if it jumps, chase it - the wake leads to the next system.",
                    "{target}'s {ship} is near {dest}. It will run. When it does, read its jump wake and follow it until it has nowhere left to go."
                ];
                successes =
                [
                    "{target} ran out of places to run. The Warrant Desk paid the chase premium too.",
                    "The wake went cold over a burning {ship}. {target} is finished."
                ];
                basePay = 520f;
                return true;
            }
            case MissionCategory.ConvoyShepherd:
            {
                code = "SHP";
                string freighter = Pick(rng, ["Patient Ox", "Long Haul", "Morning Star", "Granary Nine", "Slow Mercy", "Old Reliable"]);
                tok["protectee"] = freighter;
                m.Title = $"ESCORT THE {freighter.ToUpperInvariant()}";
                m.GiverName = $"Captain {first}";
                m.MissionArtKey = "mission_shepherd";
                m.Objective = MissionObjectiveKind.EscortOrClearZone;
                m.TargetShipType = raider;
                m.TargetCallsign = NoKillCallsign;
                m.RequiredCount = 1;
                m.HasProtectee = true;
                m.ProtecteeShipType = Pick(rng, ConvoyFreighters);
                m.ProtecteeCallsign = freighter.ToUpperInvariant();
                m.EscortShipType = raider;
                m.EscortCallsign = "LANE RAIDER";
                m.EscortCount = 1 + tier / 2;   // per wave
                m.WaveCount = 1 + rng.Next(3);  // 1-3 raider waves before she reaches safe space
                tok["waves"] = m.WaveCount == 1 ? "a raider wave" : $"{m.WaveCount} raider waves";
                m.RewardLegalRelief = 5;
                m.RewardKillPoints = 6 + tier * 2;
                bodies =
                [
                    "The {protectee} is crawling the last leg into {dest} and intel says {waves} will hit her. Fly with her and keep the raiders off until she reaches the station's safe space.",
                    "My freighter {protectee} is slow and fat and everyone knows it. Meet her on the {dest} station lane and escort her in - expect {waves}. They'll shoot at her AND at you.",
                    "Escort job at {dest}: the {protectee} has to reach safe space by the station alive. Expect {waves}. Don't chase raiders too far - she can't defend herself."
                ];
                successes =
                [
                    "The {protectee} slid into {dest}'s bay with you on her wing. Her captain cried a little. So did the accountant.",
                    "Every wave beaten back and the {protectee} safely docked. That was real escort work."
                ];
                basePay = 360f + m.WaveCount * 140f;
                return true;
            }
            case MissionCategory.RockAmbush:
            {
                code = "ROK";
                string gang = Pick(rng, PirateGangs);
                tok["gang"] = gang;
                tok["ship"] = ShipDisplayName(boss);
                m.Title = $"FLUSH OUT THE {gang.ToUpperInvariant()}";
                m.GiverName = $"Prospector {first}";
                m.MissionArtKey = "mission_rockambush";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = boss;
                m.TargetCallsign = $"{gang.ToUpperInvariant()} AMBUSHER";
                m.RequiredCount = 1 + (tier >= 4 ? 1 : 0);
                m.EscortCount = 0;
                m.EscortShipType = raider;
                m.RewardLegalRelief = 8;
                m.RewardKillPoints = 6 + tier * 2;
                bodies =
                [
                    "The {gang} hide cloaked among the rocks off {dest} and jump miners who come close. The scanner can't see them. Fly into the field - they'll show themselves inside a kilometre.",
                    "My ore barge was cut apart by a {ship} that came out of nowhere in the {dest} rock field. It's still in there, cloaked. Go and find it.",
                    "There is a field of drifting boulders near {dest} where ships vanish. Something is waiting in there. Flush it out."
                ];
                successes =
                [
                    "The rocks off {dest} are quiet now. The miners are already moving back in.",
                    "You flew into the field, they came out of hiding, and they lost. Simple."
                ];
                basePay = 470f;
                return true;
            }
            case MissionCategory.PirateToll:
            {
                code = "TOL";
                int tons = Math.Min(3 + tier, Math.Max(2, cmd.CargoCapacityTonnes - 4));
                tok["cargo"] = Pick(rng, ["Rare Spice Casks", "Bonded Gem Crates", "Antique Robotics", "Fine Wines", "Ceremonial Silverware"]);
                tok["tons"] = tons.ToString();
                m.Title = $"VALUABLES -> {dest.Name}";
                m.GiverName = $"{first} (Merchant House)";
                m.MissionArtKey = "mission_toll";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = tons;
                m.QuestCargoLabel = tok["cargo"];
                m.EscortCount = 2 + (tier >= 3 ? 1 : 0);
                m.EscortShipType = raider;
                m.EscortCallsign = "TOLL COLLECTOR";
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "{tons}t of {cargo} for {dest}. A pirate crew 'collects tolls' on the station lane there. Pay them - cut your throttle - and they take a slice of your fee. Or don't.",
                    "The {dest} lane has a toll gate run by pirates. Stop dead and they let you pass for forty percent of your pay. Fight, and keep all of it - if you live.",
                    "Carry {tons} tonnes of {cargo} to {dest}. You'll meet the toll collectors. How you deal with them is your business."
                ];
                successes =
                [
                    "The {cargo} reached {dest}. The merchant house counted every crate and paid what was left of your fee.",
                    "Delivered. The toll collectors on the {dest} lane will remember you, one way or another."
                ];
                basePay = 380f + tons * 15f;
                return true;
            }
            case MissionCategory.CustomsRun:
            {
                code = "CUS";
                int tons = 2 + tier;
                tok["contraband"] = Pick(rng, ["Dream-Weaver Chips", "Unregistered AI Cores", "Fire-Moss Resin", "Stolen Navy Codes", "Ghost-Pepper Narcotics"]);
                tok["tons"] = tons.ToString();
                m.Title = $"SILENT RUN -> {dest.Name}";
                m.GiverName = $"{first} (Fixer)";
                m.MissionArtKey = "mission_silent";
                m.Objective = MissionObjectiveKind.DeliverAtTargetStation;
                m.QuestCargoTonnes = tons;
                m.QuestCargoLabel = tok["contraband"];
                m.EscortCount = 2 + (tier >= 3 ? 1 : 0);
                m.EscortShipType = ShipType.Viper;
                m.EscortCallsign = "CUSTOMS PICKET";
                m.RewardKillPoints = 2;
                bodies =
                [
                    "{tons}t of {contraband} for {dest}. Customs pickets sweep the station lane with scan cones. Fly slow and they barely see you - fast and loud, and they will.",
                    "The trick at {dest} is silent running: throttle down near the Marshal pickets, stay out of their noses, and slip past. Get scanned and the deal is half-burned.",
                    "Silent run to {dest}. Keep your speed down near the pickets and nobody needs to know about the {contraband}."
                ];
                successes =
                [
                    "Not one picket saw you. The buyer on {dest} paid in full and in cash.",
                    "You ghosted past customs at {dest}. That's how it's done."
                ];
                basePay = 460f + tons * 20f;
                return true;
            }
            case MissionCategory.BeaconChain:
            {
                code = "BCN";
                int beacons = tier >= 3 ? 4 : 3;
                tok["count"] = NumberWord(beacons);
                m.Title = $"BEACON CHAIN @ {dest.Name}";
                m.GiverName = $"Archivist {first}";
                m.MissionArtKey = "mission_beacons";
                m.Objective = MissionObjectiveKind.ScanTargetCloseRange;
                m.TargetShipType = ShipType.Transporter;
                m.TargetCallsign = "NAV BEACON 1";
                m.RequiredCount = beacons;
                SetAmbush(m, rng, tier, raider, "CACHE RAIDER", minTier: 2);
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "An old smuggler's trail near {dest}: {count} beacons, each holding the coordinates of the next. Scan them in order and the last one opens the cache.",
                    "Someone hid something off {dest} behind a chain of {count} navigation beacons. Scan one and it gives you the next. Follow the chain to the end.",
                    "The archive found a cipher route at {dest}. {count} beacons. Each scan reveals the next waypoint. Others are looking too."
                ];
                successes =
                [
                    "All {count} beacons decoded. The archive opened the cache data and paid a finder's share.",
                    "Beacon by beacon, you followed the chain to its end. The archivist was delighted."
                ];
                basePay = 340f + beacons * 40f;
                return true;
            }
            case MissionCategory.SalvageTow:
            {
                code = "TOW";
                string wreck = Pick(rng, ["cutter Ptolemy", "skiff Lantern", "life-pod cluster Halcyon", "survey sled Brightwater"]);
                tok["wreck"] = wreck;
                m.Title = $"TOW THE {wreck.ToUpperInvariant()}";
                m.GiverName = $"{first} (Recovery Guild)";
                m.MissionArtKey = "mission_tow";
                m.Objective = MissionObjectiveKind.EscortOrClearZone;
                m.TargetShipType = raider;
                m.TargetCallsign = NoKillCallsign;
                m.RequiredCount = 1;
                m.HasProtectee = true;
                m.ProtecteeShipType = ShipType.Shuttle;
                m.ProtecteeCallsign = $"DERELICT {wreck.ToUpperInvariant()}";
                m.EscortCount = tier >= 2 ? 1 + tier / 3 : 0;
                m.EscortShipType = raider;
                m.EscortCallsign = "SCAVENGER";
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "The {wreck} is drifting dead off {dest}. Come alongside slowly, lock the tow cable and haul it to the station. You'll be slow and the jump drive won't work with a tow.",
                    "Salvage tow at {dest}: get within a few hundred metres of the {wreck} at low speed, the cable locks, then drag it home. Scavengers will smell it.",
                    "Bring the {wreck} into {dest} station. Towing caps your speed, so plan your route - and watch your six."
                ];
                successes =
                [
                    "Station tugs took the {wreck} off your cable. The Recovery Guild paid full salvage rights.",
                    "A long, slow haul - but the {wreck} is home. Good tow work."
                ];
                basePay = 400f;
                return true;
            }
            case MissionCategory.ReconSurvey:
            {
                code = "REC";
                ShipType mark = Pick(rng, [ShipType.ImperialClipper, ShipType.FederalCorvette, ShipType.Anaconda, ShipType.CorsairGunship]);
                tok["ship"] = ShipDisplayName(mark);
                m.Title = $"RECON @ {dest.Name}";
                m.GiverName = "An intelligence broker";
                m.MissionArtKey = "mission_recon";
                m.Objective = MissionObjectiveKind.EscortOrClearZone;
                m.TargetShipType = mark;
                m.TargetCallsign = $"UNMARKED {ShipDisplayName(mark).ToUpperInvariant()}";
                m.RequiredCount = 1;
                m.EscortCount = 1 + tier / 3;
                m.EscortShipType = raider;
                m.EscortCallsign = "PICKET";
                m.RewardKillPoints = 3 + tier;
                bodies =
                [
                    "An unmarked {ship} loiters near {dest}. I want footage. Keep it in your forward view between 1.2 and 4 km for twelve seconds. Closer than 900 metres and they'll see you.",
                    "Recon job: film the {ship} cruising off {dest}. Hold it in your sights at range - don't shoot, don't crowd it. If you're spotted, finish the recording anyway.",
                    "There's a {ship} near {dest} that officially doesn't exist. Twelve seconds of clean footage from 1.2 to 4 km. Don't destroy it - dead ships tell no tales."
                ];
                successes =
                [
                    "The footage is crisp. The broker smiled for the first time and paid in full.",
                    "Recon complete. Somebody important is going to be very unhappy when that footage surfaces."
                ];
                basePay = 420f;
                return true;
            }
            case MissionCategory.OutpostDefense:
            {
                code = "OUT";
                int waves = 2 + (tier >= 4 ? 1 : 0);
                int perWave = 1 + tier / 2;
                string outpost = Pick(rng, ["Deepcut", "Hollow Rock", "Vein Nine", "Greywater", "Last Light"]);
                tok["outpost"] = outpost;
                tok["waves"] = NumberWord(waves);
                m.Title = $"DEFEND {outpost.ToUpperInvariant()} OUTPOST";
                m.GiverName = $"Foreman {first}";
                m.MissionArtKey = "mission_outpost";
                m.Objective = MissionObjectiveKind.DestroyTarget;
                m.TargetShipType = raider;
                m.TargetCallsign = "OUTPOST RAIDER";
                m.RequiredCount = waves * perWave;
                m.WaveCount = waves;
                m.HasProtectee = true;
                m.ProtecteeShipType = ShipType.HexagonOutpost;
                m.ProtecteeCallsign = $"{outpost.ToUpperInvariant()} OUTPOST";
                m.RewardLegalRelief = 8;
                m.RewardKillPoints = 6 + tier * 3;
                bodies =
                [
                    "{outpost} is a mining outpost off {dest} and raiders hit it in waves - {waves} of them, my sensors say. Hold them off. If the outpost falls, so does your fee.",
                    "We can't evacuate {outpost} in time. Defend it, Commander: {waves} attack waves near {dest}. Kill everything that comes.",
                    "Raiders want {outpost}'s ore stockpile. {waves} waves are inbound. Stand between them and my miners."
                ];
                successes =
                [
                    "{outpost} still stands. The miners sent you a crate of rock-cut ale with the payment.",
                    "Every wave broken. The {outpost} foreman will speak your name in every bar near {dest}."
                ];
                basePay = 520f;
                return true;
            }
        }
        if (BuildPlusContract(cat, m, tok, rng, tier, raider, boss, first, dest, out code, out bodies, out successes, out basePay))
            return true;
        if (cat == MissionCategory.RingRace)
        {
            code = "RCE";
            int rings = 8 + tier;
            tok["rings"] = rings.ToString();
            tok["league"] = Pick(rng, ["Lattice Cup", "Witchspace Sprint", "Labe Lightning League", "Ring-Runner Open", "Kestrel Owners' Gauntlet"]);
            m.Title = $"RING RACE @ {dest.Name}";
            m.GiverName = $"Race Marshal {first}";
            m.MissionArtKey = "mission_race";
            m.Objective = MissionObjectiveKind.ScanTargetCloseRange;   // completed only by the race itself
            m.TargetShipType = ShipType.Shuttle;
            m.TargetCallsign = NoKillCallsign;
            m.RequiredCount = rings;
            m.RewardKillPoints = 2 + tier;
            bodies =
            [
                "The {league} needs a pilot at {dest}: {rings} checkpoint rings out past the station lane, against the clock. The clock starts at ring one. Miss one and you turn back for it.",
                "Fancy yourself a pilot? There's a ring course laid out at {dest} - {rings} gates, one time limit. Thread them all in order and the purse is yours.",
                "My racer broke her arm. Fly the {league} course at {dest} in her place: {rings} rings, tight turns, no second places. Beat the clock with time to spare and there's a bonus."
            ];
            successes =
            [
                "You threaded all {rings} rings at {dest}. The {league} stewards are still arguing about how you took that last turn.",
                "Clean run through every gate. The {league} paid the purse and asked if you'd race again."
            ];
            basePay = 360f;
            return true;
        }
        code = ""; bodies = []; successes = []; basePay = 0f;
        return false;
    }

    private static List<StarSystem> PickTrail(StarSystem dest, StarSystem origin, StarSystem[] systems, Random rng, int hops)
    {
        var trail = new List<StarSystem>();
        var cur = dest;
        for (int h = 0; h < hops; h++)
        {
            var options = systems.Where(s => s.Index != cur.Index && s.Index != origin.Index && s.Index != dest.Index
                                             && !trail.Any(t => t.Index == s.Index)
                                             && StarSystem.DistanceLightYears(cur, s) <= 7.0).ToList();
            if (options.Count == 0) break;
            var next = options[rng.Next(options.Count)];
            trail.Add(next);
            cur = next;
        }
        return trail;
    }

    // ───────────────────────────── Encounters ─────────────────────────────

    /// <summary>Spawns the encounter layout (around the arrival frame; the site system parks it out in space).</summary>
    private static bool SpawnMechanicEncounter(CommanderState cmd, MissionInstance m, SpaceWorld world)
    {
        if (!IsMechanicContract(m)) return false;
        Vector3 c = new(0f, 150f, 3000f);
        var station = world.Entities.FirstOrDefault(e => e.IsStation);

        SpaceEntity Ship(ShipType t, Vector3 p, bool hostile, string call)
        {
            var e = SpawnMissionShip(world, t, m, p, hostile, call);
            return e;
        }
        void FaceStation(SpaceEntity e)
        {
            Vector3 to = station != null ? station.Position - e.Position : Vector3.UnitZ;
            if (to.LengthSquared() < 1f) to = Vector3.UnitZ;
            SetNose(e, Vector3.Normalize(to));
        }

        switch (m.Category)
        {
            case MissionCategory.SignalTrace:
            {
                var probe = Ship(m.TargetShipType, c, hostile: false, m.TargetCallsign);
                probe.IsScanTarget = true;
                probe.Speed = 0f;
                for (int k = 0; k < m.EscortCount; k++)
                    Ship(m.EscortShipType, c + SpreadPos(k, m.EscortCount, 700f, 400f), hostile: true, m.EscortCallsign).IsMissionEscort = true;
                break;
            }
            case MissionCategory.RunnerBounty:
            {
                var runner = Ship(m.TargetShipType, c, hostile: true, m.TargetCallsign);
                runner.Speed *= 0.9f;
                for (int k = 0; k < m.EscortCount; k++)
                    Ship(m.EscortShipType, c + SpreadPos(k, m.EscortCount, 500f, 200f), hostile: true, m.EscortCallsign).IsMissionEscort = true;
                world.SetMessage(m.TrailStep < m.TrailSystemIndices.Count
                    ? $"RUNNER {m.TargetCallsign} DETECTED - KILL IT BEFORE IT SPOOLS A JUMP!"
                    : $"{m.TargetCallsign} IS CORNERED - NOWHERE LEFT TO RUN!", 3.6f);
                break;
            }
            case MissionCategory.ConvoyShepherd:
            {
                var f = world.SpawnShip(m.ProtecteeShipType, c, hostile: false);
                f.MissionId = m.MissionId;
                f.IsMissionTarget = true;
                f.IsMissionProtectee = true;
                f.Callsign = m.ProtecteeCallsign;
                f.Speed = 0f;   // starts moving when the site wakes
                FaceStation(f);
                m.ProtecteeHullPct = 100f;
                world.SetMessage($"{m.ProtecteeCallsign}: ESCORT, FORM UP ON US - WE'RE STARTING OUR RUN IN", 3.6f);
                break;
            }
            case MissionCategory.RockAmbush:
            {
                for (int r = 0; r < 12; r++)
                {
                    float a = r * 2.399f;
                    float rad = 300f + (r % 4) * 260f;
                    world.SpawnShip(r % 3 == 0 ? ShipType.Asteroid : ShipType.Boulder,
                        c + new Vector3(MathF.Cos(a) * rad, (r % 5 - 2) * 140f, MathF.Sin(a) * rad), hostile: false).Speed = 4f;
                }
                int left = Math.Max(1, m.RequiredCount - m.CurrentCount);
                for (int k = 0; k < left; k++)
                {
                    var amb = Ship(m.TargetShipType, c + SpreadPos(k, left, 650f, 0f), hostile: false, m.TargetCallsign);
                    amb.IsCloaked = true;
                    amb.HiddenFromScanner = true;
                    amb.Speed = 0f;
                }
                world.SetMessage("ENTERING THE ROCK FIELD - SCANNER SHOWS NOTHING. STAY SHARP.", 3.6f);
                break;
            }
            case MissionCategory.PirateToll:
            {
                for (int k = 0; k < m.EscortCount; k++)
                {
                    var p = Ship(m.EscortShipType, c + SpreadPos(k, m.EscortCount, 600f, 0f), hostile: false, m.EscortCallsign);
                    p.Speed = 0f;
                    p.IsMissionEscort = true;
                    SetNose(p, Vector3.Normalize(-p.Position));
                }
                world.SetMessage("TOLL COLLECTORS: \"CUT YOUR THROTTLE TO ZERO AND PAY - OR WE CUT YOU APART.\"", 4.2f);
                break;
            }
            case MissionCategory.CustomsRun:
            {
                for (int k = 0; k < m.EscortCount; k++)
                {
                    float a = k * MathF.Tau / m.EscortCount;
                    var v = Ship(ShipType.Viper, c + new Vector3(MathF.Cos(a) * 1300f, 0f, MathF.Sin(a) * 1300f), hostile: false, m.EscortCallsign);
                    v.IsMissionEscort = true;
                    v.Speed = 110f;
                    SetNose(v, Vector3.Normalize(new Vector3(-MathF.Sin(a), 0f, MathF.Cos(a))));
                }
                world.SetMessage("CUSTOMS PICKETS AHEAD - THROTTLE DOWN AND STAY OUT OF THEIR NOSES", 3.8f);
                break;
            }
            case MissionCategory.BeaconChain:
            {
                SpawnChainBeacon(m, world, c);
                break;
            }
            case MissionCategory.SalvageTow:
            {
                var w = world.SpawnShip(m.ProtecteeShipType, c, hostile: false);
                w.MissionId = m.MissionId;
                w.IsMissionTarget = true;
                w.IsMissionProtectee = true;
                w.Callsign = m.ProtecteeCallsign;
                w.Speed = 0f;
                m.ProtecteeHullPct = 100f;
                world.SetMessage($"{m.ProtecteeCallsign}: COME ALONGSIDE BELOW 90 M/S TO LOCK THE TOW", 3.6f);
                break;
            }
            case MissionCategory.ReconSurvey:
            {
                var t = Ship(m.TargetShipType, c, hostile: false, m.TargetCallsign);
                t.Speed = 70f;
                for (int k = 0; k < m.EscortCount; k++)
                {
                    var p = Ship(m.EscortShipType, c + SpreadPos(k, m.EscortCount, 450f, -200f), hostile: false, m.EscortCallsign);
                    p.IsMissionEscort = true;
                    p.Speed = 70f;
                }
                world.SetMessage($"RECON: HOLD THE {m.TargetCallsign} IN YOUR FORWARD VIEW AT 1.2-4 KM", 3.8f);
                break;
            }
            case MissionCategory.MiningContract or MissionCategory.DebrisRun or MissionCategory.CaptureAlive
                or MissionCategory.DecoyBounty or MissionCategory.TailCourier or MissionCategory.DoubleCross:
                SpawnPlusEncounter(m, world, c);
                break;
            case MissionCategory.OutpostDefense:
            {
                var o = world.SpawnShip(ShipType.HexagonOutpost, c, hostile: false);
                o.MissionId = m.MissionId;
                o.IsMissionTarget = true;
                o.IsMissionProtectee = true;
                o.Callsign = m.ProtecteeCallsign;
                o.Speed = 0f;
                m.ProtecteeHullPct = 100f;
                int perWave = Math.Max(1, m.RequiredCount / Math.Max(1, m.WaveCount));
                int already = m.CurrentCount;
                int n = Math.Min(perWave, m.RequiredCount - already);
                for (int k = 0; k < n; k++)
                    Ship(m.TargetShipType, c + SpreadPos(k, n, 900f, 1400f), hostile: true, m.TargetCallsign);
                world.SetMessage($"{m.ProtecteeCallsign}: RAIDERS INBOUND - WAVE {1 + already / perWave} OF {m.WaveCount}!", 3.6f);
                break;
            }
        }
        return true;
    }

    private static void SetNose(SpaceEntity e, Vector3 nose)
    {
        e.Nose = nose;
        e.Side = Vector3.Normalize(Vector3.Cross(MathF.Abs(nose.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, nose));
        e.Roof = Vector3.Cross(nose, e.Side);
    }

    private static SpaceEntity SpawnChainBeacon(MissionInstance m, SpaceWorld world, Vector3 pos)
    {
        int idx = m.CurrentCount + 1;
        bool last = idx >= m.RequiredCount;
        var b = SpawnMissionShip(world, m.TargetShipType, m, pos, hostile: false, last ? "CACHE BEACON" : $"NAV BEACON {idx}/{m.RequiredCount}");
        b.IsScanTarget = true;
        b.Speed = 0f;
        if (last)
            for (int k = 0; k < m.EscortCount; k++)
                SpawnMissionShip(world, m.EscortShipType, m, pos + SpreadPos(k, m.EscortCount, 700f, 500f), hostile: true, m.EscortCallsign).IsMissionEscort = true;
        return b;
    }

    /// <summary>Per-category site tuning after the encounter has been parked.</summary>
    private static void ConfigureMechanicSite(MissionInstance m, MissionSite site, SpaceWorld world, Random rng)
    {
        if (m.Category == MissionCategory.SignalTrace)
        {
            site.Uncertainty = SignalStartUncertainty;
            site.EstimateOffset = RandomUnit(rng) * (SignalStartUncertainty * 0.7f);
            site.RevealRange = 3500f;
            site.Label = "SIGNAL";
        }
        else if (m.Category == MissionCategory.RockAmbush)
            site.Label = "ROCK FIELD";
        else if (m.Category == MissionCategory.PirateToll)
            site.Label = "TOLL GATE";
        else if (m.Category == MissionCategory.CustomsRun)
            site.Label = "CUSTOMS PICKET";
        else if (m.Category == MissionCategory.BeaconChain)
            site.Label = $"BEACON {m.CurrentCount + 1}";
        else if (m.Category == MissionCategory.SalvageTow)
            site.Label = "DERELICT";
        else if (m.Category == MissionCategory.ReconSurvey)
            site.Label = "RECON TARGET";
        else if (m.Category == MissionCategory.OutpostDefense)
            site.Label = "OUTPOST";
        else if (m.Category == MissionCategory.ConvoyShepherd)
            site.Label = "CONVOY RENDEZVOUS";
        else if (m.Category == MissionCategory.RunnerBounty)
            site.Label = "RUNNER";
        else if (PlusSiteLabel(m) is { } plusLabel)
            site.Label = plusLabel;
    }

    private static Vector3 RandomUnit(Random rng)
    {
        float z = rng.NextSingle() * 2f - 1f, a = rng.NextSingle() * MathF.Tau;
        float r = MathF.Sqrt(1f - z * z);
        return new Vector3(MathF.Cos(a) * r, z * 0.5f, MathF.Sin(a) * r);
    }

    private static string MarkedMessage(MissionInstance m, MissionSite site, float km)
    {
        string kmTxt = km.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        if (m.Category == MissionCategory.SignalTrace)
            return $"DISTRESS SIGNAL: SEARCH AREA +/-{(site.Uncertainty / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM - SLOW BELOW {(int)SignalFixSpeed} FOR A BEARING";
        if (m.Category == MissionCategory.RunnerBounty && m.TrailStep > 0)
            return $"JUMP WAKE RESOLVED: RUNNER {kmTxt} KM - MARKED ON SCANNER";
        return "";
    }

    // ───────────────────────────── Per-frame mechanics ─────────────────────────────

    private static void UpdateMissionMechanics(float dt, CommanderState cmd, SpaceWorld world)
    {
        // A race course whose contract is gone (abandoned, failed, finished) is taken down
        if (world.RaceMissionId.Length > 0 && !cmd.ActiveMissions.Any(x => x.MissionId == world.RaceMissionId && !x.IsReadyToTurnIn))
            world.ClearRace();
        foreach (var m in cmd.ActiveMissions.ToList())
        {
            if (!IsMechanicContract(m) || m.GalaxyNumber != cmd.GalaxyNumber || m.TargetSystemIndex != cmd.CurrentSystemIndex) continue;
            var st = Mech(m.MissionId);
            switch (m.Category)
            {
                case MissionCategory.SignalTrace: UpdateSignalTrace(dt, m, st, world); break;
                case MissionCategory.RunnerBounty: UpdateRunner(dt, m, st, world); break;
                case MissionCategory.ConvoyShepherd: UpdateShepherd(dt, cmd, m, st, world); break;
                case MissionCategory.RockAmbush: UpdateRockAmbush(m, world); break;
                case MissionCategory.PirateToll: UpdateToll(dt, m, st, world); break;
                case MissionCategory.CustomsRun: UpdateCustoms(dt, cmd, m, st, world); break;
                case MissionCategory.SalvageTow: UpdateTow(dt, m, st, world); break;
                case MissionCategory.ReconSurvey: UpdateRecon(dt, m, st, world); break;
                case MissionCategory.OutpostDefense: UpdateOutpost(dt, m, st, world); break;
                case MissionCategory.RingRace: UpdateRingRace(dt, cmd, m, st, world); break;
                default: UpdatePlusMechanic(dt, cmd, m, st, world); break;
            }
        }
    }

    private static void UpdateSignalTrace(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        var site = world.MissionSites.FirstOrDefault(s => s.MissionId == m.MissionId && !s.Activated);
        if (site == null || site.Uncertainty <= 0f) return;
        Vector3 here = world.PlayerWorldOffsetFromPlanet();
        bool moved = !st.HasFix || Vector3.Distance(here, st.LastFixWorld) >= SignalFixMoveMetres;
        if (world.Speed <= SignalFixSpeed)
        {
            if (!moved)
            {
                if (Throttle(st, dt, 3f)) world.SetMessage($"SAME BEARING - MOVE {SignalFixMoveMetres / 1000f:0} KM BEFORE THE NEXT FIX", 2.4f);
                return;
            }
            st.Timer += dt;
            if (Throttle(st, dt, 0.5f)) world.SetMessage($"TAKING BEARING... {Pct(st.Timer / SignalFixSeconds)}", 0.8f);
            if (st.Timer >= SignalFixSeconds)
            {
                st.Timer = 0f;
                st.HasFix = true;
                st.LastFixWorld = here;
                st.Wave++;
                site.Uncertainty *= 0.45f;
                var rng = new Random(StableHash(m.MissionId) + st.Wave * 131);
                site.EstimateOffset = RandomUnit(rng) * (site.Uncertainty * 0.7f);
                if (site.Uncertainty < 900f) { site.Uncertainty = 0f; site.EstimateOffset = Vector3.Zero; site.Label = "SIGNAL SOURCE"; }
                world.SetMessage(site.Uncertainty <= 0f
                    ? $"BEARING {st.Wave}: SIGNAL SOURCE PINPOINTED!"
                    : $"BEARING {st.Wave}: SEARCH AREA +/-{(site.Uncertainty / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM - MOVE AND TAKE ANOTHER", 3.4f);
            }
        }
        else st.Timer = MathF.Max(0f, st.Timer - dt);
    }

    private static void UpdateRunner(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || m.TrailStep >= m.TrailSystemIndices.Count) return;
        var runner = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.TargetCallsign);
        if (runner == null) return;
        float hull = runner.Energy / Math.Max(1f, runner.Blueprint.MaxEnergy);
        if (!st.Flag && (hull < 0.7f || runner.Position.Length() < 1600f))
        {
            st.Flag = true;
            st.Timer = 15f - Math.Min(5f, m.Tier);
            runner.Ai = AiState.Flee;
            world.SetMessage($"{m.TargetCallsign} IS SPOOLING A HYPERDRIVE - {(int)st.Timer}S!", 2.0f);
        }
        if (!st.Flag) return;
        st.Timer -= dt;
        runner.Ai = AiState.Flee;
        if (Throttle(st, dt, 1f) && st.Timer > 0f)
            world.SetMessage($"RUNNER JUMP IN {(int)MathF.Ceiling(st.Timer)}S - KILL IT NOW!", 1.1f);
        if (st.Timer > 0f) return;

        // It got away: follow the wake
        int next = m.TrailSystemIndices[m.TrailStep];
        string name = m.TrailSystemNames.Count > m.TrailStep ? m.TrailSystemNames[m.TrailStep] : "?";
        m.TrailStep++;
        m.TargetSystemIndex = next;
        m.TargetSystemName = name;
        foreach (var e in world.Entities.Where(e => e.MissionId == m.MissionId).ToList())
            world.RemoveWithJumpFlash(e);
        world.SetMessage($"{m.TargetCallsign} JUMPED! WAKE TRACED TO {name.ToUpperInvariant()} - FOLLOW IT", 5f);
        st.Flag = false;
    }

    /// <summary>Distance from the station where an escorted freighter counts as in safe space.</summary>
    public const float EscortSafeDistance = 2600f;
    public const string StoryEscortBossCallsign = "OMEGA INQUISITOR";

    private static void UpdateShepherd(float dt, CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || world.IsMissionSiteDormant(m.MissionId)) return;
        var f = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.IsMissionProtectee);
        var station = world.Entities.FirstOrDefault(e => e.IsStation);
        if (f == null || station == null) return;

        Vector3 to = station.Position - f.Position;
        float dist = to.Length();
        if (dist > 1f) SetNose(f, Vector3.Normalize(to));
        var raiders = world.Entities.Where(e => e.MissionId == m.MissionId && e.Hostile).ToList();
        bool raidersAlive = raiders.Count > 0;
        f.Speed = raidersAlive ? 60f : 85f;   // she slows to evade while under attack

        float before = m.ProtecteeHullPct;
        m.ProtecteeHullPct = Math.Clamp(f.Energy / Math.Max(1f, f.Blueprint.MaxEnergy) * 100f, 0f, 100f);
        if (before > 50f && m.ProtecteeHullPct <= 50f)
            world.SetMessage($"{m.ProtecteeCallsign}: HULL AT 50% - GET THEM OFF US!", 3.0f);
        else if (before > 25f && m.ProtecteeHullPct <= 25f)
            world.SetMessage($"{m.ProtecteeCallsign}: HULL CRITICAL - MAYDAY!", 3.0f);

        if (dist < EscortSafeDistance)
        {
            // Station guns cover her now: whoever is left breaks off
            foreach (var r in raiders) world.RemoveWithJumpFlash(r);
            world.Entities.Remove(f);
            m.IsReadyToTurnIn = true;
            world.SetMessage($"{m.ProtecteeCallsign} REACHED SAFE SPACE - DOCK FOR PAYMENT", 4.2f);
            return;
        }

        int maxWaves = EscortWaves(m);
        st.Timer += dt;
        if (st.Wave < maxWaves && (st.Wave == 0 ? st.Timer > 6f : st.Timer > 8f && !raidersAlive))
        {
            st.Timer = 0f;
            st.Wave++;
            Vector3 side = f.Side * (st.Wave % 2 == 0 ? 1f : -1f);
            for (int k = 0; k < m.EscortCount; k++)
            {
                var r = SpawnMissionShip(world, m.EscortShipType, m, f.Position + side * 2400f + f.Nose * (900f + k * 300f) + f.Roof * (k * 200f), hostile: true, m.EscortCallsign);
                // Half the wave goes for the freighter, the rest for her escort
                if ((k + st.Wave) % 2 == 1) SpaceWorld.SetRaidPrey(r, f);
            }
            if (m.StoryArcId == "MAIN" && st.Wave == maxWaves)
            {
                // Act V finale: the Omega Corvette itself goes for the defector, its wing for you
                var boss = SpawnMissionShip(world, m.TargetShipType, m, f.Position - side * 2600f + f.Nose * 600f, hostile: true, StoryEscortBossCallsign);
                SpaceWorld.SetRaidPrey(boss, f);
                SpawnStoryWing(m, world, f.Position - side * 2200f + f.Nose * 1200f, f.Roof * 300f);
                world.SetMessage($"{m.ProtecteeCallsign}: THE OMEGA CORVETTE IS HERE - FINAL WAVE!", 3.8f);
            }
            else
                world.SetMessage($"{m.ProtecteeCallsign}: RAIDER WAVE {st.Wave} OF {maxWaves} - DEFEND US!", 3.4f);
        }
        else if (st.Wave >= maxWaves && !raidersAlive && !st.Flag)
        {
            st.Flag = true;
            world.SetMessage($"{m.ProtecteeCallsign}: LAST WAVE BEATEN - STAY WITH US INTO SAFE SPACE", 3.4f);
        }
    }

    /// <summary>Raider waves on an escort job (old saves without a wave count keep the old 2-4).</summary>
    public static int EscortWaves(MissionInstance m) => m.WaveCount > 0 ? m.WaveCount : 2 + m.Tier / 2;

    /// <summary>Ring gate radius: wide for rookies, tight for legends.</summary>
    public static float RaceRingRadius(int tier) => 170f - Math.Clamp(tier, 1, 5) * 15f;
    /// <summary>Finishing within this share of the time limit pays the gold bonus.</summary>
    public const float RaceGoldFraction = 0.8f;
    public const float RaceGoldBonus = 1.3f;

    private static void UpdateRingRace(float dt, CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || world.IsDocked) return;
        if (world.RaceMissionId != m.MissionId)
        {
            if (world.RaceMissionId.Length > 0) return;   // another race is laid out
            float timeFactor = cmd.Difficulty switch { Difficulty.Hard => 1.0f, Difficulty.Normal => 1.12f, _ => 1.3f };
            float limit = world.BuildRaceCourse(m.MissionId, m.RequiredCount, RaceRingRadius(m.Tier), timeFactor, StableHash(m.MissionId) ^ (cmd.JumpsMade * 31));
            world.SetMessage($"RACE COURSE AHEAD: {m.RequiredCount} RINGS, {SpaceWorld.FormatRaceTime(limit)} - FLY THROUGH RING 1 TO START", 4.5f);
            return;
        }
        m.CurrentCount = world.RaceNextRing;
        if (m.StoryArcId == "MAIN" && world.RaceRunning && !st.Flag2)
        {
            // The Warden's trial: Omega hunters drop in behind you once the clock starts
            st.Flag2 = true;
            SpawnStoryWing(m, world, new Vector3(0f, 200f, -2200f), new Vector3(450f, 0f, 0f));
            world.SetMessage("OMEGA HUNTERS ON YOUR TAIL - KEEP THREADING THE RINGS!", 3.4f);
        }
        st.Timer = world.RaceElapsed;
        st.Timer2 = world.RaceTimeLimit;
        st.Flag = world.RaceRunning;
        if (world.RaceFinishTime is not float t) return;

        m.CurrentCount = m.RequiredCount;
        m.IsReadyToTurnIn = true;
        bool gold = t <= world.RaceTimeLimit * RaceGoldFraction;
        if (gold) m.RewardCreditsTenths = (long)Math.Round(m.RewardCreditsTenths * RaceGoldBonus / 10.0) * 10;
        world.SetMessage(gold
            ? $"FINISH! {SpaceWorld.FormatRaceTime(t)} - GOLD TIME, +30% PURSE. DOCK FOR PAYMENT"
            : $"FINISH! {SpaceWorld.FormatRaceTime(t)} OF {SpaceWorld.FormatRaceTime(world.RaceTimeLimit)} - DOCK FOR PAYMENT", 5f);
        world.ClearRace();
    }

    private static void UpdateRockAmbush(MissionInstance m, SpaceWorld world)
    {
        foreach (var e in world.Entities)
        {
            if (e.MissionId != m.MissionId || !e.IsCloaked || e.Hostile) continue;
            bool hit = e.Energy < e.Blueprint.MaxEnergy - 0.5f;
            if (e.Position.Length() < 1000f || hit)
            {
                e.IsCloaked = false;
                e.HiddenFromScanner = false;
                e.Hostile = true;
                e.Speed = e.Blueprint.MaxSpeed * 6.5f;
                world.SetMessage($"AMBUSH! {e.Callsign} DECLOAKS FROM THE ROCKS!", 3.4f);
            }
        }
    }

    private static void UpdateToll(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (st.Flag2 || world.IsMissionSiteDormant(m.MissionId)) return;   // resolved
        var crew = world.Entities.Where(e => e.MissionId == m.MissionId).ToList();
        if (crew.Count == 0)
        {
            if (st.Flag)
            {
                // The fight was on and nobody is left: the toll gate is gone
                st.Flag2 = true;
                m.RewardCreditsTenths = (long)(m.RewardCreditsTenths * 1.3);
                m.RewardKillPoints += 2 + m.Tier;
                world.SetMessage("TOLL GATE DESTROYED - +30% FEE FROM A GRATEFUL MERCHANT HOUSE", 4f);
            }
            return;
        }
        bool fight = crew.Any(e => e.Hostile || e.Energy < e.Blueprint.MaxEnergy - 0.5f);
        st.Timer += dt;
        float nearest = crew.Min(e => e.Position.Length());

        if (!fight && world.Speed < 15f && nearest < 5000f)
        {
            st.Timer2 += dt;
            if (Throttle(st, dt, 0.5f)) world.SetMessage($"TRANSFERRING TOLL... {Pct(st.Timer2 / 3f)}", 0.8f);
            if (st.Timer2 >= 3f)
            {
                st.Flag2 = true;
                m.TollPaid = true;
                m.RewardCreditsTenths = (long)(m.RewardCreditsTenths * 0.6);
                foreach (var e in crew) { e.Speed = 320f; SetNose(e, Vector3.Normalize(e.Position + new Vector3(0f, 600f, 0f))); }
                world.SetMessage("TOLL PAID (-40% FEE) - THE COLLECTORS PEEL AWAY", 4f);
            }
            return;
        }
        if (!fight && st.Timer < 25f)
        {
            if (Throttle(st, dt, 5f)) world.SetMessage($"TOLL DEMAND: STOP DEAD TO PAY - {(int)(25f - st.Timer)}S BEFORE THEY OPEN FIRE", 3f);
            return;
        }
        // Fight: everyone turns hostile; killing them all earns a bonus
        if (!st.Flag)
        {
            st.Flag = true;
            foreach (var e in crew) { e.Hostile = true; e.Speed = e.Blueprint.MaxSpeed * 6.5f; }
            world.SetMessage("TOLL REFUSED - THE COLLECTORS ATTACK!", 3.2f);
        }
    }

    private static void UpdateCustoms(float dt, CommanderState cmd, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (st.Flag || world.IsMissionSiteDormant(m.MissionId)) return;
        var pickets = world.Entities.Where(e => e.MissionId == m.MissionId && !e.Hostile).ToList();
        if (pickets.Count == 0) return;
        float detectRange = CustomsDetectBase + world.Speed * CustomsDetectPerSpeed;
        float gain = 0f;
        foreach (var v in pickets)
        {
            // patrol: slow turn around the picket line
            Quaternion turn = Quaternion.CreateFromAxisAngle(v.Roof, 0.09f * dt);
            SetNose(v, Vector3.Normalize(Vector3.Transform(v.Nose, turn)));
            Vector3 toPlayer = -v.Position;
            float d = toPlayer.Length();
            if (d > detectRange || d < 1f) continue;
            float cone = Vector3.Dot(v.Nose, toPlayer / d);
            if (cone < 0.5f) continue;
            gain += (1f - d / detectRange) * (0.5f + cone) * 0.55f;
        }
        st.Meter = gain > 0f ? MathF.Min(1f, st.Meter + gain * dt) : MathF.Max(0f, st.Meter - 0.12f * dt);
        if (st.Meter > 0.02f && Throttle(st, dt, 0.6f))
            world.SetMessage($"CUSTOMS SCAN {Pct(st.Meter)} - {(world.Speed > 140f ? "SLOW DOWN! SILENT RUNNING" : "KEEP OUT OF THEIR NOSES")}", 0.9f);
        if (st.Meter >= 1f)
        {
            st.Flag = true;
            m.CustomsBusted = true;
            m.RewardCreditsTenths /= 2;
            cmd.LegalScore += 10 + m.Tier * 2;
            foreach (var v in pickets) { v.Hostile = true; v.Speed = v.Blueprint.MaxSpeed * 6.5f; }
            world.SetMessage("SCANNED! CONTRABAND FLAGGED - PICKETS ENGAGING, BUYER WILL PAY HALF", 4.2f);
        }
    }

    private static void UpdateTow(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn) return;
        var wreck = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.IsMissionProtectee);
        if (wreck == null) { world.TowSpeedCap = 0f; return; }
        var station = world.Entities.FirstOrDefault(e => e.IsStation);

        if (!st.Flag)
        {
            if (wreck.Position.Length() < TowAttachRange && world.Speed < 90f)
            {
                st.Timer += dt;
                if (Throttle(st, dt, 0.4f)) world.SetMessage($"LOCKING TOW CABLE... {Pct(st.Timer / 1.5f)}", 0.7f);
                if (st.Timer >= 1.5f)
                {
                    st.Flag = true;
                    world.TowSpeedCap = TowSpeedCap;
                    world.SetMessage($"TOW LOCKED - MAX {(int)TowSpeedCap} M/S, JUMP DRIVE OFFLINE. HAUL IT TO THE STATION", 4.2f);
                }
            }
            else st.Timer = 0f;
            return;
        }

        world.TowSpeedCap = TowSpeedCap;
        if (world.Speed > TowSpeedCap) world.Speed = TowSpeedCap;
        Vector3 slot = new(0f, -35f, -280f);
        wreck.Position = Vector3.Lerp(wreck.Position, slot, Math.Min(1f, dt * 2.5f));
        wreck.PrevPosition = wreck.Position;
        SetNose(wreck, Vector3.UnitZ);
        wreck.Speed = 0f;

        st.Timer2 += dt;
        if (!st.Flag2 && m.EscortCount > 0 && st.Timer2 > 9f)
        {
            st.Flag2 = true;
            for (int k = 0; k < m.EscortCount; k++)
                SpawnMissionShip(world, m.EscortShipType, m, new Vector3(-900f + k * 1200f, 300f, -2600f), hostile: true, m.EscortCallsign);
            world.SetMessage("SCAVENGERS BEHIND YOU - THEY WANT THE WRECK!", 3.4f);
        }

        if (station != null && station.Position.Length() < 4000f)
        {
            world.Entities.Remove(wreck);
            world.TowSpeedCap = 0f;
            m.IsReadyToTurnIn = true;
            world.SetMessage(m.Category == MissionCategory.CaptureAlive
                ? $"STATION SECURITY TAKES {m.ProtecteeCallsign} INTO CUSTODY - DOCK FOR THE BOUNTY"
                : "STATION TUGS TAKE THE TOW - DOCK FOR YOUR SALVAGE FEE", 4.2f);
        }
    }

    private static void UpdateRecon(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || world.IsMissionSiteDormant(m.MissionId)) return;
        var t = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Callsign == m.TargetCallsign);
        if (t == null) return;

        if (!st.Flag)
        {
            // cruise a slow circle
            Quaternion turn = Quaternion.CreateFromAxisAngle(t.Roof, 0.05f * dt);
            SetNose(t, Vector3.Normalize(Vector3.Transform(t.Nose, turn)));
            foreach (var p in world.Entities.Where(e => e.MissionId == m.MissionId && e.IsMissionEscort && !e.Hostile))
            {
                p.Nose = t.Nose; p.Side = t.Side; p.Roof = t.Roof; p.Speed = t.Speed;
            }
        }

        float d = t.Position.Length();
        if (!st.Flag && d < ReconSpotRange)
        {
            st.Flag = true;
            foreach (var e in world.Entities.Where(e => e.MissionId == m.MissionId))
            {
                e.Hostile = e.IsMissionEscort;
                if (e.IsMissionEscort) e.Speed = e.Blueprint.MaxSpeed * 6.5f;
            }
            t.Speed = 150f;
            world.SetMessage("SPOTTED! PICKETS ENGAGING - FINISH THE RECORDING ANYWAY", 3.6f);
        }

        bool forward = world.View is CockpitView.Front or CockpitView.ThirdPerson;
        bool inBand = d >= ReconMinRange && d <= ReconMaxRange;
        bool centred = d > 1f && Vector3.Dot(t.Position / d, Vector3.UnitZ) > 0.985f;
        if (forward && inBand && centred)
        {
            st.Meter += dt / ReconSeconds;
            if (Throttle(st, dt, 0.5f)) world.SetMessage($"RECORDING {Pct(st.Meter)}", 0.8f);
            if (st.Meter >= 1f)
            {
                m.CurrentCount = m.RequiredCount;
                m.IsReadyToTurnIn = true;
                world.SetMessage("RECON FOOTAGE CAPTURED - DOCK TO DELIVER IT", 4.2f);
            }
        }
        else if (st.Meter > 0f && Throttle(st, dt, 2.5f))
        {
            string why = !forward ? "USE THE FRONT VIEW" : d < ReconMinRange ? "TOO CLOSE" : d > ReconMaxRange ? "TOO FAR" : "CENTRE THE TARGET";
            world.SetMessage($"RECORDING PAUSED {Pct(st.Meter)} - {why}", 2f);
        }
    }

    private static void UpdateOutpost(float dt, MissionInstance m, MechState st, SpaceWorld world)
    {
        if (m.IsReadyToTurnIn || world.IsMissionSiteDormant(m.MissionId)) return;
        var o = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.IsMissionProtectee);
        if (o == null) return;
        int perWave = Math.Max(1, m.RequiredCount / Math.Max(1, m.WaveCount));
        int spawnedTotal = m.CurrentCount + world.Entities.Count(e => e.MissionId == m.MissionId && e.Hostile);
        if (world.Entities.Any(e => e.MissionId == m.MissionId && e.Hostile) || spawnedTotal >= m.RequiredCount) { st.Timer = 0f; return; }
        st.Timer += dt;
        if (st.Timer < 6f) return;
        st.Timer = 0f;
        int n = Math.Min(perWave, m.RequiredCount - spawnedTotal);
        int wave = 1 + m.CurrentCount / perWave;
        Vector3 dir = Vector3.Normalize(new Vector3(MathF.Sin(wave * 2.1f), 0.2f, MathF.Cos(wave * 2.1f)));
        for (int k = 0; k < n; k++)
            SpawnMissionShip(world, m.TargetShipType, m, o.Position + dir * 3000f + SpreadPos(k, n, 500f, 0f), hostile: true, m.TargetCallsign);
        world.SetMessage($"{m.ProtecteeCallsign}: WAVE {wave} OF {m.WaveCount} INBOUND!", 3.4f);
    }

    /// <summary>Beacon chain: each completed scan reveals the next beacon's site.</summary>
    private static bool OnMechanicScanComplete(MissionInstance m, SpaceWorld world, SpaceEntity scanned)
    {
        if (m.Category == MissionCategory.DecoyBounty) return OnDecoyScanned(m, world, scanned);
        if (m.Category != MissionCategory.BeaconChain) return false;
        if (m.CurrentCount + 1 >= m.RequiredCount) return false;   // last beacon: normal completion
        m.CurrentCount++;
        var rng = new Random(StableHash(m.MissionId) + m.CurrentCount * 977);
        Vector3 pos = ChooseSiteNearPlayer(world, rng, 9000f, 16000f);
        int before = world.Entities.Count;
        SpawnChainBeacon(m, world, new Vector3(0f, 0f, 3000f));
        var spawned = world.Entities.Skip(before).ToList();
        var site = world.CreateMissionSite(m.MissionId, $"BEACON {m.CurrentCount + 1}", MissionSiteKind.Remote, pos, spawned,
            new Vector3(0f, 0f, 3000f), m.CurrentCount + 1 >= m.RequiredCount ? "CACHE BEACON AHEAD - EXPECT COMPANY" : $"NAV BEACON {m.CurrentCount + 1} AHEAD - SCAN IT");
        world.SetMessage($"BEACON {m.CurrentCount}/{m.RequiredCount} DECODED - NEXT WAYPOINT {(pos.Length() / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} KM", 4.2f);
        return true;
    }

    private static Vector3 ChooseSiteNearPlayer(SpaceWorld world, Random rng, float min, float max)
    {
        var station = world.Entities.FirstOrDefault(e => e.IsStation);
        Vector3 best = new(min, 0f, min);
        for (int i = 0; i < 20; i++)
        {
            Vector3 p = RandomUnit(rng) * (min + rng.NextSingle() * (max - min));
            if (Vector3.Distance(p, world.PlanetPos) < world.PlanetRadius + 8000f) continue;
            if (Vector3.Distance(p, world.SunPos) < world.SunRadius + 12000f) continue;
            if (station != null && Vector3.Distance(p, station.Position) < 9000f) continue;
            return p;
        }
        return best;
    }

    /// <summary>Recon targets must survive; everything else falls through to the normal rules.</summary>
    private static bool OnMechanicShipDestroyed(CommanderState cmd, MissionInstance m, SpaceEntity victim, SpaceWorld world)
    {
        if (OnPlusShipDestroyed(cmd, m, victim, world)) return true;
        if (m.Category == MissionCategory.ReconSurvey && victim.Callsign == m.TargetCallsign && !m.IsReadyToTurnIn)
        {
            cmd.ActiveMissions.Remove(m);
            cmd.MissionsFailed++;
            world.SetMessage("RECON TARGET DESTROYED - THE BROKER WANTED FOOTAGE, NOT WRECKAGE. CONTRACT FAILED", 4f);
            return true;
        }
        if (m.Category == MissionCategory.SalvageTow && victim.IsMissionProtectee)
            world.TowSpeedCap = 0f;
        return false;
    }

    /// <summary>Extra HUD status line text for the mechanic contracts.</summary>
    public static string? MechanicHudStatus(MissionInstance m, int currentSystemIndex)
    {
        if (!IsMechanicContract(m) || m.IsReadyToTurnIn || m.TargetSystemIndex != currentSystemIndex) return null;
        _mech.TryGetValue(m.MissionId, out var st);
        return m.Category switch
        {
            MissionCategory.SignalTrace => $"{m.Title}: TRIANGULATE (SLOW <{(int)SignalFixSpeed}), THEN SCAN",
            MissionCategory.RunnerBounty => st?.Flag == true ? $"{m.Title}: JUMP IN {(int)MathF.Ceiling(MathF.Max(0f, st.Timer))}S!" : $"{m.Title}: CORNER THE RUNNER",
            MissionCategory.MiningContract or MissionCategory.DebrisRun or MissionCategory.CaptureAlive
                or MissionCategory.DecoyBounty or MissionCategory.TailCourier or MissionCategory.DoubleCross => PlusHudStatus(m, st),
            MissionCategory.RingRace => st?.Flag == true
                ? $"{m.Title}: RING {m.CurrentCount + 1}/{m.RequiredCount} | {SpaceWorld.FormatRaceTime(st.Timer)} / {SpaceWorld.FormatRaceTime(st.Timer2)}"
                : $"{m.Title}: FLY THROUGH RING 1 TO START ({m.RequiredCount} RINGS)",
            MissionCategory.ConvoyShepherd => $"{m.Title}: WAVE {Math.Min(st?.Wave ?? 0, EscortWaves(m))}/{EscortWaves(m)} | HULL {Math.Max(0, (int)m.ProtecteeHullPct)}%",
            MissionCategory.RockAmbush => $"{m.Title}: SEARCH THE ROCK FIELD {m.CurrentCount}/{m.RequiredCount}",
            MissionCategory.PirateToll => st?.Flag2 == true ? $"{m.Title}: DOCK AT {m.TargetSystemName}" : $"{m.Title}: STOP TO PAY OR FIGHT",
            MissionCategory.CustomsRun => st?.Flag == true ? $"{m.Title}: BUSTED - DOCK FAST" : $"{m.Title}: SCAN RISK {Pct(st?.Meter ?? 0f)}",
            MissionCategory.BeaconChain => $"{m.Title}: BEACON {m.CurrentCount + 1}/{m.RequiredCount}",
            MissionCategory.SalvageTow => st?.Flag == true ? $"{m.Title}: HAUL TO STATION ({m.ProtecteeHullPct:0}%)" : $"{m.Title}: LOCK THE TOW (<90 M/S)",
            MissionCategory.ReconSurvey => $"{m.Title}: RECORDING {Pct(st?.Meter ?? 0f)}",
            MissionCategory.OutpostDefense => $"{m.Title}: RAIDERS {m.CurrentCount}/{m.RequiredCount} | OUTPOST {Math.Max(0, (int)m.ProtecteeHullPct)}%",
            _ => null
        };
    }
}
