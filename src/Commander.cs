using System.Text.Json;
using System.Text.Json.Serialization;

namespace Alite;

public enum LegalStatus
{
    Clean = 0,
    Offender = 1,
    Fugitive = 2
}

public enum CommanderGender
{
    Male = 0,
    Female = 1
}

public sealed class CommanderState
{
    public string Name { get; set; } = "JASON";
    public CommanderGender Gender { get; set; } = CommanderGender.Male;
    public int GalaxyNumber { get; set; } = 0;
    public int CurrentSystemIndex { get; set; } = 7;     // Labe
    public int SelectedSystemIndex { get; set; } = 7;
    public long CashTenths { get; set; } = 1000;         // 100.0 Cr
    public int FuelTenths { get; set; } = 70;            // 7.0 LY
    public int MaxFuelTenths { get; } = 70;
    public int CargoCapacityTonnes { get; set; } = 20;   // +15 with Large Cargo Bay
    public int[] CargoHold { get; set; } = new int[17];
    public int Missiles { get; set; } = 3;
    public byte[] Lasers { get; set; } = [15, 0, 0, 0];  // Front, Rear, Left, Right (0=None, 15=Pulse, 20=Mining, 25=Beam, 40=Military)
    public bool HasLargeCargoBay { get; set; }
    public bool HasEcm { get; set; }
    public bool HasFuelScoops { get; set; }
    public bool HasEscapePod { get; set; }
    public bool HasEnergyBomb { get; set; }
    public bool HasEnergyUnit { get; set; }
    public bool HasDockingComputer { get; set; }
    public bool HasGalacticHyperdrive { get; set; }
    public bool HasNavalEnergyUnit { get; set; }
    /// <summary>Energy Shield Enhancer fitted: incoming damage x0.7.</summary>
    public bool HasShieldEnhancer { get; set; }
    /// <summary>Human Teleport Unit fitted: [Z] near a planet's surface site beams the commander down on foot.</summary>
    public bool HasHumanTeleport { get; set; }
    /// <summary>Surface site key "galaxy:system" -> JumpsMade at which its relics are back (one haul per planet visit).</summary>
    public Dictionary<string, int> SurfaceRelicsReadyAtJump { get; set; } = new();
    /// <summary>Completed ground expeditions (stats).</summary>
    public int SurfaceExpeditions { get; set; }
    /// <summary>Double-cross: enforcer squads still hunting you (one squad per system arrival).</summary>
    public int BetrayalHunterWaves { get; set; }
    public int LegalScore { get; set; } = 0;             // 0=Clean, 1..49=Offender, 50+=Fugitive
    public double KillPoints { get; set; } = 0;          // Fractional tally from KWL%/KWH%
    public byte MarketFluctuation { get; set; } = 0x1A;

    // Station Bar, Mission Engine, Trumbles & Main Story Progression
    public int TrumbleCount { get; set; }
    public bool TrumbleBought { get; set; }
    public int StoryAct { get; set; } = 1;               // 1..8 (8 = Epilogue / Campaign Complete)
    public string StoryEnding { get; set; } = "";        // "", "BRIDGE", "PURGE", "SYNDICATE"
    public bool PendingEndingChoice { get; set; }

    // Side-Story Arcs & Unlockable Perks
    public int RomanceAct { get; set; } = 1;             // 1..3 chapters, 4 = complete
    public string RomancePartner { get; set; } = "";     // "", "LYRA VANCE", "JULIAN VANCE"
    public bool HasRomancePerk { get; set; }             // Co-Pilot Bond (+30% shield recharge)
    public int MetaphysicalAct { get; set; } = 1;        // 1..3 chapters, 4 = complete
    public bool HasAstralPerk { get; set; }              // Astral Sight (-15% jump fuel cost)
    public int DerelictAct { get; set; } = 1;            // 1..3 chapters, 4 = complete
    public bool HasDerelictRelic { get; set; }           // Station Zero Alloy Relic (-12% collision dmg)
    public int HeistAct { get; set; } = 1;               // 1..3 chapters, 4 = complete
    public bool HasCrimsonVaultLoot { get; set; }
    public int LeviathanAct { get; set; } = 1;           // 1..3 chapters, 4 = complete
    public bool HasVoidHarmonyPerk { get; set; }         // Void Harmony (+50% scoop speed, -25% heat rise)

    public List<string> StoryFlags { get; set; } = [];
    public List<MissionInstance> ActiveMissions { get; set; } = [];
    public int MissionsCompleted { get; set; }
    public int MissionsFailed { get; set; }

    // Progression pacing: hyperspace jumps made, and the jump count at which each arc's next chapter opens
    public int JumpsMade { get; set; }
    /// <summary>Witchspace misjumps survived (cleared or talked through).</summary>
    public int WitchspaceSurvived { get; set; }
    /// <summary>Chosen at the start or while docked. Saves without it load as Easy (the original balance).</summary>
    public Difficulty Difficulty { get; set; } = Difficulty.Easy;
    public Dictionary<string, int> ArcReadyAtJump { get; set; } = new();
    /// <summary>MissionsCompleted value needed before the next Main Story act is offered (freelance work between acts).</summary>
    public int MainActReadyAtMissions { get; set; }
    /// <summary>Per side-arc: MissionsCompleted value needed before its next chapter is offered.</summary>
    public Dictionary<string, int> ArcReadyAtMissions { get; set; } = new();
    /// <summary>Special-dock activities on cooldown: "{galaxy}:{system}:{activity}" -> jump count when available again.</summary>
    public Dictionary<string, int> PoiCooldownUntilJump { get; set; } = new();
    /// <summary>Conversation memory: who you've met, what you talked about, favours earned ("favour:*" = uses left).</summary>
    public Dictionary<string, int> DialogueMemory { get; set; } = new();

    /// <summary>Reputation points: every completed contract counts, and so does combat experience.</summary>
    [JsonIgnore] public int Reputation => MissionsCompleted * 5 + DisplayKills;

    /// <summary>Reputation needed to reach standing tiers 1..5.</summary>
    public static readonly int[] StandingThresholds = [0, 20, 60, 150, 400];

    /// <summary>Commander standing tier 1..5 — gates story arcs and scales contract danger & pay.</summary>
    [JsonIgnore] public int StandingTier
    {
        get
        {
            int rep = Reputation;
            int tier = 1;
            for (int i = 1; i < StandingThresholds.Length; i++)
                if (rep >= StandingThresholds[i]) tier = i + 1;
            return tier;
        }
    }

    public static string StandingName(int tier) => tier switch
    {
        <= 1 => "Rookie",
        2 => "Established",
        3 => "Seasoned",
        4 => "Veteran",
        _ => "Legend"
    };

    [JsonIgnore] public string Standing => StandingName(StandingTier);

    /// <summary>Reputation needed for the next tier, or -1 at the top tier.</summary>
    [JsonIgnore] public int NextStandingReputation => StandingTier < StandingThresholds.Length ? StandingThresholds[StandingTier] : -1;

    public LegalStatus Status => LegalScore == 0
        ? LegalStatus.Clean
        : LegalScore < 50 ? LegalStatus.Offender : LegalStatus.Fugitive;

    public string LegalStatusText => Status switch
    {
        LegalStatus.Clean => "Clean",
        LegalStatus.Offender => "Offender",
        LegalStatus.Fugitive => "Fugitive",
        _ => "Clean"
    };

    public int DisplayKills => (int)Math.Floor(KillPoints);

    public string CombatRating
    {
        get
        {
            int k = DisplayKills;
            return k switch
            {
                < 8 => "Harmless",
                < 16 => "Mostly Harmless",
                < 32 => "Poor",
                < 64 => "Average",
                < 128 => "Above Average",
                < 512 => "Competent",
                < 2560 => "Dangerous",
                < 6400 => "Deadly",
                _ => "--- A L I T E ---"
            };
        }
    }

    public void DecayLegalScoreOnHyperspace()
    {
        if (LegalScore <= 0) return;
        LegalScore = LegalScore <= 4 ? 0 : LegalScore / 2;
    }

    public int UsedCargoTonnes
    {
        get
        {
            int used = 0;
            for (int i = 0; i < CargoHold.Length; i++)
            {
                if (MarketDatabase.Commodities[i].Unit == CargoUnit.Tonnes)
                    used += CargoHold[i];
            }
            if (ActiveMissions != null)
            {
                foreach (var m in ActiveMissions)
                {
                    if (!m.IsReadyToTurnIn)
                        used += Math.Max(0, m.QuestCargoTonnes);
                }
            }
            return used;
        }
    }

    public int FreeCargoTonnes => Math.Max(0, CargoCapacityTonnes - UsedCargoTonnes);

    public static string LaserName(byte power) => power switch
    {
        0 => "None",
        15 => "Pulse Laser",
        20 => "Mining Laser",
        25 => "Beam Laser",
        40 => "Military Laser",
        _ => $"Laser ({power})"
    };

    public static CommanderState CreateDefault(string name = "JASON", CommanderGender gender = CommanderGender.Male)
    {
        string cleanName = string.IsNullOrWhiteSpace(name)
            ? (gender == CommanderGender.Female ? "NOVA" : "JASON")
            : name.Trim().ToUpperInvariant();
        if (cleanName.Length > 14) cleanName = cleanName[..14];

        return new CommanderState
        {
            Name = cleanName,
            Gender = gender
        };
    }

    /// <summary>File name of the automatic save written on every dock ("jameson_autosave.json"), apart from the manual save.</summary>
    public static string AutosaveFileName(string commanderName)
    {
        string safe = string.Concat((string.IsNullOrWhiteSpace(commanderName) ? "commander" : commanderName)
            .ToLowerInvariant().Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        return $"{safe}_autosave.json";
    }

    public void SaveToFile(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    public static CommanderState LoadFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var state = JsonSerializer.Deserialize<CommanderState>(json)
            ?? throw new InvalidDataException("Invalid commander save file.");
        if (state.CargoHold.Length != 17)
        {
            var cargo = state.CargoHold;
            Array.Resize(ref cargo, 17);
            state.CargoHold = cargo;
        }
        if (state.Lasers.Length != 4)
        {
            var lasers = state.Lasers;
            Array.Resize(ref lasers, 4);
            state.Lasers = lasers;
        }
        state.StoryFlags ??= [];
        state.ActiveMissions ??= [];
        state.RomancePartner ??= "";
        state.ArcReadyAtJump ??= new();
        state.ArcReadyAtMissions ??= new();
        state.PoiCooldownUntilJump ??= new();
        state.SurfaceRelicsReadyAtJump ??= new();
        state.DialogueMemory ??= new();
        if (state.JumpsMade < 0) state.JumpsMade = 0;
        if (!Enum.IsDefined(state.Difficulty)) state.Difficulty = Difficulty.Easy;
        if (state.MainActReadyAtMissions < 0) state.MainActReadyAtMissions = 0;
        if (state.StoryAct < 1) state.StoryAct = 1;
        if (state.RomanceAct < 1) state.RomanceAct = 1;
        if (state.MetaphysicalAct < 1) state.MetaphysicalAct = 1;
        if (state.DerelictAct < 1) state.DerelictAct = 1;
        if (state.HeistAct < 1) state.HeistAct = 1;
        if (state.LeviathanAct < 1) state.LeviathanAct = 1;
        return state;
    }
}
