namespace Alite;

/// <summary>
/// Ground operations: on-foot jobs at a planet's landing site, done through the Human Teleport Unit
/// (<see cref="SurfaceExpedition"/>). New ground contracts are built around them, and several existing
/// contracts and story chapters gain a ground leg that has to be finished before the mission can be turned in.
/// </summary>
public static partial class MissionEngine
{
    public static readonly MissionCategory[] GroundCategories =
    [
        MissionCategory.GroundRetrieval, MissionCategory.HostageRescue, MissionCategory.WarlordHit,
        MissionCategory.BugHunt, MissionCategory.GroundSabotage, MissionCategory.SitePurge
    ];

    public static bool IsGroundContract(MissionCategory c) => Array.IndexOf(GroundCategories, c) >= 0;

    public static bool GroundPending(MissionInstance m) => m.GroundTask != SurfaceTask.None && !m.GroundDone;

    /// <summary>The active mission (if any) with an unfinished ground job in this system - it puts a landing site there.</summary>
    public static MissionInstance? GroundTaskIn(CommanderState cmd, int systemIndex) =>
        cmd.ActiveMissions.FirstOrDefault(m => GroundPending(m) && m.GalaxyNumber == cmd.GalaxyNumber && m.GroundSystemIndex == systemIndex);

    /// <summary>Rocky worlds only: gas giants have nothing to stand on.</summary>
    public static bool CanHostGroundOp(StarSystem s) => SpaceWorld.PlanetBiome(s) != 1;

    public static void CompleteGroundTask(MissionInstance m)
    {
        m.GroundDone = true;
        if (m.GroundIsPrimary) m.IsReadyToTurnIn = true;
    }

    public static string GroundTaskText(MissionInstance m)
    {
        string where = m.GroundZone switch { SurfaceZone.Factory => " INSIDE THE FACTORY", SurfaceZone.Cave => " IN THE CAVES", _ => "" };
        return m.GroundTask switch
        {
            SurfaceTask.Retrieve => $"RECOVER THE {m.GroundLabel}{where}",
            SurfaceTask.Rescue => $"FREE {CountWord(m.GroundCount)} {m.GroundLabel}{where}",
            SurfaceTask.Eliminate => $"ELIMINATE {m.GroundLabel}{where}",
            SurfaceTask.Sabotage => $"PLANT {CountWord(m.GroundCount)} {m.GroundLabel}{where}",
            SurfaceTask.BugHunt => $"DESTROY THE {m.GroundLabel}",
            SurfaceTask.Purge => $"KILL {m.GroundCount} HOSTILES AT THE SITE",
            _ => ""
        };
    }

    private static string CountWord(int n) => NumberWord(n).ToUpperInvariant();

    /// <summary>HUD line while the ground leg is what's left to do (null otherwise).</summary>
    public static string? GroundHudStatus(MissionInstance m, int currentSystemIndex)
    {
        if (!GroundPending(m)) return null;
        bool spaceDone = m.IsReadyToTurnIn || m.GroundIsPrimary
            || m.Objective is MissionObjectiveKind.DeliverAtTargetStation or MissionObjectiveKind.TravelToSystem;
        if (!spaceDone) return null;
        return m.GroundSystemIndex == currentSystemIndex
            ? $"{m.Title}: TELEPORT DOWN [Z] - {GroundTaskText(m)}"
            : $"{m.Title}: GROUND OP @ {m.GroundSystemName}";
    }

    public static string GroundBriefLine(MissionInstance m) =>
        $"[GROUND OP @ {m.GroundSystemName.ToUpperInvariant()}: {GroundTaskText(m)}. Teleport down with [Z] near the landing site"
        + (m.GroundTask == SurfaceTask.Retrieve ? " and beam it back up." : ".") + "]";

    /// <summary>Gives a mission a ground leg at <paramref name="site"/>. False (nothing changed) on a gas giant.</summary>
    public static bool AttachGroundTask(MissionInstance m, StarSystem site, SurfaceTask task, SurfaceZone zone, string label, int count = 1, bool primary = false)
    {
        if (!CanHostGroundOp(site)) return false;
        m.GroundTask = task;
        m.GroundSystemIndex = site.Index;
        m.GroundSystemName = site.Name;
        m.GroundZone = task == SurfaceTask.BugHunt ? SurfaceZone.Surface : zone;
        m.GroundLabel = label.ToUpperInvariant();
        m.GroundCount = Math.Max(1, count);
        m.GroundIsPrimary = primary;
        m.GroundDone = false;
        return true;
    }

    /// <summary>Story chapters and classic specials that now include a ground leg in their target system.</summary>
    private static void AttachStoryGround(MissionInstance m, StarSystem[] systems)
    {
        if (m.TargetSystemIndex < 0 || m.TargetSystemIndex >= systems.Length) return;
        var site = systems[m.TargetSystemIndex];
        (SurfaceTask task, SurfaceZone zone, string label, int count)? g = (m.StoryArcId, m.ArcChapter, m.Category) switch
        {
            ("MAIN", 2, _) => (SurfaceTask.Retrieve, SurfaceZone.Cave, "PERSEPHONE FLIGHT LOG", 1),
            ("MAIN", 4, _) => (SurfaceTask.Sabotage, SurfaceZone.Factory, "WARHEAD LAB CHARGES", 3),
            ("MAIN", 6, _) => (SurfaceTask.BugHunt, SurfaceZone.Surface, "REAPER MOTHERSHIP", 1),
            ("DERELICT", 3, _) => (SurfaceTask.Rescue, SurfaceZone.Factory, "CRYO SLEEPERS", 2),
            ("HEIST", 2, _) => (SurfaceTask.Retrieve, SurfaceZone.Factory, "VAULT KEYCARDS", 1),
            ("LEVIATHAN", 2, _) => (SurfaceTask.Eliminate, SurfaceZone.Surface, "RIFT HUNTER CHIEF", 1),
            (_, _, MissionCategory.ClassicThargoidPlans) => (SurfaceTask.Retrieve, SurfaceZone.Factory, "KRYLL CIPHER KEY", 1),
            _ => null
        };
        if (g == null) return;
        var (task, zone, label, count) = g.Value;
        if (!AttachGroundTask(m, site, task, zone, label, count)) return;
        string story = (m.StoryArcId, m.ArcChapter, m.Category) switch
        {
            ("MAIN", 2, _) => $" The Persephone's lifeboat came down on {site.Name}; its FLIGHT LOG is somewhere in the caves.",
            ("MAIN", 4, _) => $" Omega built the warhead in a ground factory on {site.Name} - wire the lab with three charges.",
            ("MAIN", 6, _) => $" A Reaper mothership is tearing through the surface of {site.Name}. It must not leave.",
            ("DERELICT", 3, _) => $" Two cryo sleepers were moved to a factory on {site.Name} - get them out.",
            ("HEIST", 2, _) => $" The vault keycards sit in a guarded factory on {site.Name}.",
            ("LEVIATHAN", 2, _) => $" The hunters' chief runs the cull from the ground on {site.Name}. End it.",
            _ => $" A downed Kryll scout's CIPHER KEY was hauled into a factory on {site.Name}. The plans are useless without it."
        };
        m.BriefingText += story + " " + GroundBriefLine(m);
    }

    /// <summary>Some existing contracts get a ground leg (about one in two, when the target world can host it).</summary>
    private static bool MaybeAttachContractGround(MissionInstance m, MissionCategory cat, StarSystem sys, StarSystem dest, int slot, int jitter, Dictionary<string, string> tok)
    {
        int h = (dest.Seed0 * 7 + sys.Index * 13 + slot * 5 + (int)cat * 3 + jitter * 11) & 0xFFFF;
        if (h % 2 != 0) return false;
        return cat switch
        {
            MissionCategory.BlackBoxSalvage => AttachGroundTask(m, dest, SurfaceTask.Retrieve, SurfaceZone.Surface, "COCKPIT VOICE RECORDER"),
            MissionCategory.SearchAndRescue => AttachGroundTask(m, dest, SurfaceTask.Rescue, (h & 4) == 0 ? SurfaceZone.Cave : SurfaceZone.Surface, "CRASH SURVIVORS", 2),
            MissionCategory.PirateNest => AttachGroundTask(m, dest, SurfaceTask.Eliminate, SurfaceZone.Factory, $"{tok.GetValueOrDefault("gang", "PIRATE")} WARLORD"),
            MissionCategory.ProspectingSurvey => AttachGroundTask(m, dest, SurfaceTask.Sabotage, SurfaceZone.Cave, "SURVEY BEACONS", 3),
            MissionCategory.Assassination => AttachGroundTask(m, dest, SurfaceTask.Eliminate, SurfaceZone.Surface, $"{m.TargetCallsign}'S FIXER"),
            _ => false
        };
    }

    private static string ContractGroundFlavour(MissionInstance m) => m.Category switch
    {
        MissionCategory.BlackBoxSalvage => "The forward section crashed planetside - the cockpit voice recorder is in the wreck field.",
        MissionCategory.SearchAndRescue => "Some of the crew rode a lifeboat down to the surface - and the locals took them.",
        MissionCategory.PirateNest => "Their warlord runs the gang from a fortified factory on the ground.",
        MissionCategory.ProspectingSurvey => "The guild also wants survey beacons planted in the planet's cave system.",
        MissionCategory.Assassination => "Their fixer hides at the planet's landing site. Clean that up too.",
        _ => ""
    };

    /// <summary>The six on-foot contracts. Fills the briefing pieces like the other contract builders.</summary>
    private static bool BuildGroundContract(MissionCategory cat, MissionInstance m, Dictionary<string, string> tok, Random rng, int tier,
        string first, StarSystem dest, out string code, out string[] bodies, out string[] successes, out float basePay)
    {
        code = "GND"; bodies = []; successes = []; basePay = 0f;
        m.Objective = MissionObjectiveKind.TravelToSystem;
        m.EscortCount = 0;
        m.RewardKillPoints = 4 + tier * 2;
        bool ok;
        switch (cat)
        {
            case MissionCategory.GroundRetrieval:
            {
                code = "GRT";
                string item = Pick(rng, ["NAVY DATA CORE", "PROTOTYPE REACTOR KEY", "BLACK-MARKET GENOME VAULT", "ENCRYPTED LEDGER", "ALIEN STAR MAP"]);
                var zone = rng.Next(3) == 0 ? SurfaceZone.Cave : SurfaceZone.Factory;
                tok["item"] = item.ToLowerInvariant();
                ok = AttachGroundTask(m, dest, SurfaceTask.Retrieve, zone, item, 1, primary: true);
                m.Title = $"GROUND RAID @ {dest.Name}";
                m.GiverName = $"{first} (Acquisitions)";
                m.MissionArtKey = "mission_salvage";
                bodies =
                [
                    "A {item} is sitting in a guarded {where} on {dest}. Teleport down, take it, and beam it out. Die down there and it stays there.",
                    "My client lost a {item} to the raiders on {dest}. They keep it {where2}. Get in, grab it, get out.",
                    "The {item} on {dest} is worth more than your ship. It's {where2}, with company. Bring it back up in one piece."
                ];
                tok["where"] = zone == SurfaceZone.Cave ? "cave system" : "automated factory";
                tok["where2"] = zone == SurfaceZone.Cave ? "deep in the caves" : "inside the old factory";
                successes = ["The {item} changed hands in a quiet corner of the station. Nobody asked how you got it.", "Item delivered. On {dest} the raiders are still arguing about who left the door open."];
                basePay = 520f;
                break;
            }
            case MissionCategory.HostageRescue:
            {
                code = "HST";
                int n = 2 + (tier >= 3 ? 1 : 0);
                var zone = Pick(rng, [SurfaceZone.Surface, SurfaceZone.Factory, SurfaceZone.Cave]);
                tok["count"] = NumberWord(n);
                ok = AttachGroundTask(m, dest, SurfaceTask.Rescue, zone, "HOSTAGES", n, primary: true);
                m.Title = $"HOSTAGE RESCUE @ {dest.Name}";
                m.GiverName = $"Negotiator {first}";
                m.MissionArtKey = "mission_salvage";
                m.RewardLegalRelief = 8;
                bodies =
                [
                    "Raiders on {dest} are holding {count} survey crew for ransom. We're not paying. You are going down there to get them.",
                    "{count} hostages, {dest}, landing site. Get close, cut them loose, and your teleporter pulls them out one by one.",
                    "My people were taken on {dest}. {count} of them. The ransom deadline is tomorrow. Please - bring them home."
                ];
                successes = ["Every hostage beamed aboard alive. Their families met you at the docking bay.", "The hostages are safe and the raiders on {dest} are short one payday."];
                basePay = 560f;
                break;
            }
            case MissionCategory.WarlordHit:
            {
                code = "WLD";
                string name = Pick(rng, ["KESS THE BUTCHER", "IRON MAGDA", "OLD SCAR", "BARON VOSK", "THE TALLYMAN", "RED JONAH"]);
                var zone = rng.Next(2) == 0 ? SurfaceZone.Factory : SurfaceZone.Surface;
                tok["target"] = name;
                ok = AttachGroundTask(m, dest, SurfaceTask.Eliminate, zone, name, 1, primary: true);
                m.Title = $"GROUND HIT: {name}";
                m.GiverName = $"Marshal {first}";
                m.MissionArtKey = "mission_bounty";
                m.TargetCallsign = name;
                bodies =
                [
                    "{target} runs every raid on {dest} from the ground. Armoured suit, bodyguards, a temper. Put them down.",
                    "Bounty: {target}, {dest}, dead. Heavy armour, so bring something that bites.",
                    "{target} has been bleeding {dest} dry for years. The council wants it over. Teleport down and end it."
                ];
                successes = ["{target} went down hard on {dest}. The bounty office paid without a single question.", "With {target} gone, the raiders on {dest} are already fighting over the scraps."];
                basePay = 600f;
                break;
            }
            case MissionCategory.BugHunt:
            {
                code = "BUG";
                ok = AttachGroundTask(m, dest, SurfaceTask.BugHunt, SurfaceZone.Surface, "KRYLL", 1, primary: true);
                m.Title = $"BUG HUNT @ {dest.Name}";
                m.GiverName = $"Lt. {first} (GalCop Navy)";
                m.MissionArtKey = "mission_thargoid_plans";
                m.RewardKillPoints = 10 + tier * 3;
                bodies =
                [
                    "Witchspace readings on {dest} are off the scale. A Kryll is coming down at the landing site. Be there, and kill it.",
                    "Navy intel: a Kryll mothership will breach over {dest}'s surface. Ground troops won't stop it. You might.",
                    "Something's tearing holes in space above {dest}. When the Kryll lands, be waiting with every gun you own."
                ];
                successes = ["The Kryll on {dest} is a smoking crater. The Navy wants your boots in its museum.", "Confirmed kill on {dest}. The Navy has quietly added your name to a very short list."];
                basePay = 700f;
                break;
            }
            case MissionCategory.GroundSabotage:
            {
                code = "SAB";
                int n = 3 + (tier >= 4 ? 1 : 0);
                tok["count"] = NumberWord(n);
                ok = AttachGroundTask(m, dest, SurfaceTask.Sabotage, SurfaceZone.Factory, "DEMOLITION CHARGES", n, primary: true);
                m.Title = $"SABOTAGE @ {dest.Name}";
                m.GiverName = $"{first} (no surname)";
                m.MissionArtKey = "mission_blockade";
                m.RewardLegalPenalty = 5 + tier * 2;
                bodies =
                [
                    "There's a weapons factory on {dest} that shouldn't exist. Plant {count} charges inside and leave before they go off.",
                    "Simple job: {count} charges, one factory, {dest}. The machines inside won't like it.",
                    "Someone on {dest} is building drones for the pirates. Wire their factory with {count} charges."
                ];
                successes = ["The factory on {dest} lit up the night side. Nobody is building drones there anymore.", "Charges blew on schedule. {dest}'s pirate armoury is a hole in the ground."];
                basePay = 540f;
                break;
            }
            default:
            {
                code = "PRG";
                int n = 10 + tier * 2;
                tok["count"] = n.ToString();
                ok = AttachGroundTask(m, dest, SurfaceTask.Purge, SurfaceZone.Surface, "HOSTILES", n, primary: true);
                m.Title = $"CLEAR THE SITE @ {dest.Name}";
                m.GiverName = $"Colony Warden {first}";
                m.MissionArtKey = "mission_blockade";
                bodies =
                [
                    "The landing site on {dest} is overrun. Kill {count} of whatever's down there in one trip and our settlers can move in.",
                    "Pest control, the expensive kind: {count} hostiles at the {dest} landing site. Go down and thin them out.",
                    "{dest}'s survey camp went quiet. Something's down there. Kill {count} of them and let's find out what."
                ];
                successes = ["The {dest} landing site is quiet at last. The first settlers landed the next morning.", "Site cleared. The settlers on {dest} named the main road after you."];
                basePay = 480f;
                break;
            }
        }
        if (!ok) return false;
        m.BriefingText = "";
        return true;
    }
}
