namespace Alite;

/// <summary>
/// Progression gating for the Main Story and the five side-story arcs: each chapter needs a minimum
/// Commander Standing tier, some arcs have themed entry requirements, and consecutive chapters are paced by
/// hyperspace jumps so stories unfold over a career instead of all at once.
/// </summary>
public static partial class MissionEngine
{
    public const int ArcChapterCooldownJumps = 3;
    /// <summary>Other missions to complete between side-arc chapters.</summary>
    public const int ArcChapterContractsBetween = 1;

    // Act I is never offered in the commander's home port, and only once they have proven themselves a little
    public const int MainActOneMinJumps = 3;
    public const int MainActOneMinMissions = 2;
    public const int HomeSystemIndex = 7;   // Labe, Galaxy 1
    /// <summary>Hyperspace jumps that must pass after Main Story act N before act N+1 is offered.</summary>
    public static int MainActCooldownJumps(int completedAct) => 4 + completedAct / 2;
    /// <summary>Other missions (contracts / side arcs) to complete after act N before act N+1 is offered.</summary>
    public static int MainActContractsBetween(int completedAct) => 3 + completedAct / 2;

    public static readonly string[] SideArcIds = ["ROMANCE", "DERELICT", "HEIST", "METAPHYSICAL", "LEVIATHAN"];

    /// <summary>Minimum standing tier (1..5) for a chapter. "MAIN" uses the act number as chapter.</summary>
    public static int RequiredTier(string arcId, int chapter) => arcId switch
    {
        "MAIN" => chapter switch { 1 => 1, <= 3 => 2, <= 5 => 3, _ => 4 },
        "ROMANCE" => chapter <= 2 ? 2 : 3,
        "DERELICT" => chapter <= 2 ? 2 : 3,
        "HEIST" => chapter switch { 1 => 2, 2 => 3, _ => 4 },
        "METAPHYSICAL" => chapter <= 2 ? 3 : 4,
        "LEVIATHAN" => chapter <= 2 ? 3 : 4,
        _ => 1
    };

    /// <summary>Act I needs a little flying first, and never starts in the home port.</summary>
    public static bool IsMainActOneReady(CommanderState cmd, StarSystem sys, out string reason)
    {
        if (cmd.JumpsMade < MainActOneMinJumps || cmd.MissionsCompleted < MainActOneMinMissions)
        {
            int j = Math.Max(0, MainActOneMinJumps - cmd.JumpsMade), m = Math.Max(0, MainActOneMinMissions - cmd.MissionsCompleted);
            var parts = new List<string>();
            if (j > 0) parts.Add($"{j} more hyperspace jump{(j == 1 ? "" : "s")}");
            if (m > 0) parts.Add($"{m} more contract{(m == 1 ? "" : "s")}");
            reason = string.Join(" and ", parts);
            return false;
        }
        if (cmd.GalaxyNumber == 0 && sys.Index == HomeSystemIndex)
        {
            reason = "a port away from home";
            return false;
        }
        reason = "";
        return true;
    }

    public static bool IsChapterUnlocked(CommanderState cmd, string arcId, int chapter, out string reason)
    {
        int need = RequiredTier(arcId, chapter);
        if (cmd.StandingTier < need)
        {
            int repNeed = CommanderState.StandingThresholds[Math.Clamp(need - 1, 0, CommanderState.StandingThresholds.Length - 1)];
            reason = $"REQUIRES {CommanderState.StandingName(need).ToUpperInvariant()} STANDING (REP {cmd.Reputation}/{repNeed})";
            return false;
        }
        if (arcId == "HEIST" && chapter == 1 && cmd.Status == LegalStatus.Clean && cmd.StandingTier < 3)
        {
            reason = "UNDERWORLD FIXERS ONLY TRUST PILOTS WITH A CRIMINAL RECORD - OR A SEASONED NAME";
            return false;
        }
        if (arcId == "LEVIATHAN" && chapter == 1 && !cmd.HasFuelScoops)
        {
            reason = "REQUIRES FUEL SCOOPS - THE HUNT SKIMS STELLAR CORONAS";
            return false;
        }
        if (cmd.ArcReadyAtJump.TryGetValue(arcId, out int readyAt) && cmd.JumpsMade < readyAt)
        {
            int left = readyAt - cmd.JumpsMade;
            reason = $"THE STORY NEEDS TIME - MAKE {left} MORE HYPERSPACE JUMP{(left == 1 ? "" : "S")}";
            return false;
        }
        if (arcId != "MAIN" && cmd.ArcReadyAtMissions.TryGetValue(arcId, out int readyAtM) && cmd.MissionsCompleted < readyAtM)
        {
            int left = readyAtM - cmd.MissionsCompleted;
            reason = $"THE STORY NEEDS TIME - COMPLETE {left} MORE CONTRACT{(left == 1 ? "" : "S")}";
            return false;
        }
        if (arcId == "MAIN" && cmd.MissionsCompleted < cmd.MainActReadyAtMissions)
        {
            int left = cmd.MainActReadyAtMissions - cmd.MissionsCompleted;
            reason = $"THE STORY NEEDS TIME - COMPLETE {left} MORE CONTRACT{(left == 1 ? "" : "S")}";
            return false;
        }
        reason = "";
        return true;
    }

    private static void MarkChapterCompleted(CommanderState cmd, string arcId, int completedChapter = 0)
    {
        if (arcId == "MAIN")
        {
            cmd.ArcReadyAtJump[arcId] = cmd.JumpsMade + MainActCooldownJumps(completedChapter);
            cmd.MainActReadyAtMissions = cmd.MissionsCompleted + MainActContractsBetween(completedChapter);
        }
        else
        {
            cmd.ArcReadyAtJump[arcId] = cmd.JumpsMade + ArcChapterCooldownJumps;
            cmd.ArcReadyAtMissions[arcId] = cmd.MissionsCompleted + ArcChapterContractsBetween;
        }
    }

    /// <summary>A visible-but-locked card for an arc already in progress, so the player knows what is waiting and why.</summary>
    private static BarPatronOffer BuildLockedTeaser(CommanderState cmd, string arcId, int chapter, string reason, StarSystem sys)
    {
        bool cooldown = reason.StartsWith("THE STORY NEEDS TIME", StringComparison.Ordinal);
        string partner = ResolvePartnerName(cmd);
        string shortPartner = partner.StartsWith("JULIAN", StringComparison.OrdinalIgnoreCase) ? "Julian" : "Lyra";

        (string headline, string patron, string species, string art, string line) = arcId switch
        {
            "MAIN" => ($"[MAIN STORY] ACT {ToRoman(chapter)} - WAITING", "Dr. Mara Vance", "Human Colonist", "story_main_act1_static",
                cooldown
                    ? "An encrypted ping flickers on your slate: \"Section Omega is sweeping the lanes after our last move. Lie low - fly some honest contracts, make a few jumps, look like any other trader. I'll find you.\""
                    : "Mara's message is short: \"What comes next would get a rookie killed. Build your name out there first - then we talk.\""),
            "ROMANCE" => ($"[ROMANCE] CAPT. {shortPartner.ToUpperInvariant()} - CH {chapter}/5", $"Capt. {shortPartner} Vance", "Human Colonist",
                shortPartner == "Lyra" ? "story_romance_lyra" : "story_romance_julian",
                cooldown
                    ? $"{shortPartner} raises a glass from across the cantina and mouths: \"Not tonight - I'm on a run. Find me after a few jumps.\""
                    : $"{shortPartner} smiles, but shakes their head: \"The people hunting me fly warships. I need a partner who can survive them. Come back with a bigger name.\""),
            "DERELICT" => ($"[STATION ZERO] CHAPTER {chapter}/3 - WAITING", "Salvage Broker Orin", "Humanoid", "story_derelict_station",
                cooldown
                    ? "\"The signal from Station Zero drifts with the galactic tide. It won't repeat for a few jumps. Patience, Commander.\""
                    : "\"What's waiting deeper inside that hulk eats rookie crews. I've buried enough of them. Come back seasoned.\""),
            "HEIST" => ($"[CRIMSON HEIST] CHAPTER {chapter}/3 - WAITING", "The Fixer", "Rodent", "story_heist_breach",
                cooldown
                    ? "\"Heat's still high after the last job. We wait for the patrol rota to change. A few jumps, no more.\""
                    : "\"This next step needs a crew with a real reputation. Right now you're a rumour, not a name.\""),
            "METAPHYSICAL" => ($"[METAPHYSICAL] CHAPTER {chapter}/3 - WAITING", "The Cartographer", "Bird", "story_meta_seer",
                cooldown
                    ? "\"The witchspace currents have not yet realigned. Travel. Let the stars turn. Then return to me.\""
                    : "\"Your mind is not yet tempered for what lies past the Mirror. Fly further. Fight harder. Then return.\""),
            _ => ($"[LEVIATHAN] CHAPTER {chapter}/3 - WAITING", "Xenobiologist Nira", "Frog", "story_leviathan_nebula",
                cooldown
                    ? "\"The star-whale migrates between jumps. We must wait for its song to rise again.\""
                    : "\"The poachers near the Pearl fly heavy hardware. I can't send you in there yet.\"")
        };

        return new BarPatronOffer
        {
            OfferId = $"LOCKED_{arcId}_{chapter}_{sys.Index}",
            IsStory = arcId == "MAIN",
            StoryAct = arcId == "MAIN" ? chapter : 0,
            StoryArcId = arcId == "MAIN" ? "" : arcId,
            ArcChapter = arcId == "MAIN" ? 0 : chapter,
            IsSpecial = arcId != "MAIN",
            PatronName = patron,
            PatronSpecies = species,
            ArtKey = art,
            Headline = headline,
            SummaryTag = "NOT YET AVAILABLE",
            DetailText = line,
            TargetSystemIndex = sys.Index,
            TargetSystemName = sys.Name,
            IsLocked = true,
            LockReason = reason
        };
    }

    /// <summary>Bartender gossip hinting at an arc the commander hasn't discovered yet, and what it takes to be noticed.</summary>
    public static string GetLockedArcRumor(CommanderState cmd, StarSystem sys)
    {
        var candidates = new List<string>();
        void Consider(string arcId, int act, string hint)
        {
            if (act != 1 || cmd.StoryFlags.Contains($"{arcId}_CH1_DONE") || cmd.ActiveMissions.Any(m => m.StoryArcId == arcId)) return;
            if (!IsChapterUnlocked(cmd, arcId, 1, out string why))
                candidates.Add($"{hint} ({why}.)");
        }

        Consider("ROMANCE", cmd.RomanceAct,
            $"A Courier captain called {ResolvePartnerName(cmd).Split(' ')[0][..1]}{ResolvePartnerName(cmd).Split(' ')[0][1..].ToLowerInvariant()} Vance drinks in bars like this one - but only shares a booth with pilots who have made a name.");
        Consider("DERELICT", cmd.DerelictAct,
            "Salvagers mutter about a dead station broadcasting a distress call that's two centuries old. They only cut experienced crews in.");
        Consider("HEIST", cmd.HeistAct,
            "Somebody is quietly recruiting for a job on a Crimson Syndicate vault. Clean pilots need not apply.");
        Consider("METAPHYSICAL", cmd.MetaphysicalAct,
            "A blind bird-seer at the high-tech docks claims to map witchspace by dreaming it. She ignores rookies.");
        Consider("LEVIATHAN", cmd.LeviathanAct,
            "Long-haul pilots swear something enormous sings in the nebula rifts. The xenobiologists hunting it want scoop-fitted ships.");

        if (candidates.Count == 0) return "";
        return candidates[(sys.Seed0 + sys.Index + cmd.JumpsMade) % candidates.Count];
    }

    private static string ToRoman(int n) => n switch
    {
        1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", 8 => "VIII", _ => n.ToString()
    };
}
