using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Manages generated 512x512 race portraits, planetary/station backgrounds
/// (including per-race and per-biome variations), and 128x128 item icons for
/// Market Goods and Ship Equipment. Gracefully falls back when files are missing.
/// </summary>
public sealed class AssetGallery : IDisposable
{
    public static readonly string[] ExpectedRaceKeys =
    [
        "human_colonials", "rodents", "frogs", "lizards", "lobsters",
        "birds", "humanoids", "felines", "insects", "thargoids"
    ];

    public static readonly string[] ExpectedBiomeKeys =
    [
        "biome_lush", "biome_gas_giant", "biome_desert",
        "biome_ice", "biome_volcanic", "biome_exotic"
    ];

    public static readonly string[] ExpectedStationBackgroundKeys =
    [
        "market_agricultural", "market_industrial", "market_anarchy",
        "equip_hangar", "equip_hightech"
    ];

    public static readonly string[] ExpectedBackgroundKeys =
    [
        ..ExpectedBiomeKeys,
        ..ExpectedStationBackgroundKeys
    ];

    public static readonly string[] ExpectedGoodKeys =
    [
        "good_00_food", "good_01_textiles", "good_02_radioactives", "good_03_slaves",
        "good_04_liquor_wines", "good_05_luxuries", "good_06_narcotics", "good_07_computers",
        "good_08_machinery", "good_09_alloys", "good_10_firearms", "good_11_furs",
        "good_12_minerals", "good_13_gold", "good_14_platinum", "good_15_gem_stones",
        "good_16_alien_items"
    ];

    public static readonly string[] ExpectedEquipKeys =
    [
        "equip_00_fuel", "equip_01_missile", "equip_02_large_cargo_bay", "equip_03_ecm_system",
        "equip_04_pulse_laser", "equip_05_beam_laser", "equip_06_fuel_scoops", "equip_07_escape_pod",
        "equip_08_energy_bomb", "equip_09_energy_unit", "equip_10_docking_computer", "equip_11_galactic_hyperdrive",
        "equip_12_military_laser", "equip_13_mining_laser", "equip_14_shield_enhancer", "equip_15_human_teleport"
    ];

    public static readonly string[] ExpectedCommanderKeys =
    [
        "male_rookie", "male_trader", "male_veteran", "male_elite",
        "male_offender_rookie", "male_offender", "male_offender_veteran", "male_offender_elite",
        "male_fugitive_rookie", "male_fugitive_trader", "male_fugitive", "male_fugitive_elite",
        "female_rookie", "female_trader", "female_veteran", "female_elite",
        "female_offender_rookie", "female_offender", "female_offender_veteran", "female_offender_elite",
        "female_fugitive_rookie", "female_fugitive_trader", "female_fugitive", "female_fugitive_elite"
    ];

    public static readonly string[] ExpectedClassicBarKeys =
    [
        "bar_corporate", "bar_coriolis", "bar_industrial", "bar_anarchy", "bar_hightech"
    ];

    public static readonly string[] ExpectedAlienBarKeys =
    [
        "bar_alien_bio", "bar_alien_aquatic", "bar_alien_crystal"
    ];

    public static readonly string[] ExpectedBarKeys =
    [
        ..ExpectedClassicBarKeys,
        ..ExpectedAlienBarKeys
    ];

    public static readonly string[] ExpectedGenericMissionKeys =
    [
        "mission_courier", "mission_freight", "mission_smuggling", "mission_bounty",
        "mission_vip", "mission_salvage", "mission_scan", "mission_blockade"
    ];

    /// <summary>Mechanic contracts: two variants each (key, key_2).</summary>
    public static readonly string[] ExpectedMechanicMissionKeys =
    [
        "mission_signal", "mission_runner", "mission_shepherd", "mission_rockambush", "mission_toll",
        "mission_silent", "mission_beacons", "mission_tow", "mission_recon", "mission_outpost", "mission_race",
        "mission_mining", "mission_debris", "mission_capture", "mission_decoy", "mission_tail", "mission_doublecross"
    ];

    public static readonly string[] ExpectedUniqueMissionKeys =
    [
        "mission_trumble", "mission_constrictor", "mission_thargoid_plans", "mission_supernova",
        "mission_story_persephone", "mission_story_nexus",
        "story_main_act1_static", "story_main_act3_warden", "story_main_act5_mycoid", "story_main_act7_cougar",
        "story_romance_lyra", "story_romance_julian", "story_romance_nebula", "story_romance_vow",
        "story_romance_aurora", "story_romance_finale_lyra", "story_romance_finale_julian",
        "story_meta_seer", "story_meta_mirror", "story_meta_monolith",
        "story_derelict_station", "story_derelict_corridor", "story_derelict_vault",
        "story_heist_convoy", "story_heist_breach", "story_heist_vault",
        "story_leviathan_nebula", "story_leviathan_poachers", "story_leviathan_crystal",
        "story_ending_bridge", "story_ending_purge", "story_ending_syndicate"
    ];

    public static readonly string[] ExpectedMissionKeys =
    [
        ..ExpectedGenericMissionKeys,
        ..ExpectedMechanicMissionKeys,
        ..ExpectedUniqueMissionKeys
    ];

    private readonly Dictionary<string, List<Texture2D>> _races = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Texture2D>> _backgrounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> _goods = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> _equips = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Texture2D> _commanders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Texture2D>> _bars = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Texture2D>> _bartenders = new(StringComparer.OrdinalIgnoreCase);
    public int BartenderCount { get; private set; }
    private readonly Dictionary<string, List<Texture2D>> _missions = new(StringComparer.OrdinalIgnoreCase);

    public int RaceCount { get; private set; }
    public int BackgroundCount { get; private set; }
    public int GoodCount => _goods.Count;
    public int EquipCount => _equips.Count;
    public int CommanderCount => _commanders.Count;
    public int BarCount { get; private set; }
    public int MissionCount { get; private set; }
    private readonly Dictionary<string, List<Texture2D>> _interiors = new(StringComparer.OrdinalIgnoreCase);
    public int InteriorCount { get; private set; }

    public static readonly string[] ExpectedInteriorKeys =
        ["interior_cave", "interior_palace", "interior_derelict", "interior_bazaar", "interior_hive"];
    public static readonly string[] ExpectedHostKeys =
        ["host_hermit_m", "host_hermit_f", "host_noble_m", "host_noble_f", "host_merchant_m", "host_merchant_f", "host_warden"];

    /// <summary>Special-dock interiors ("interior_cave", variants _2) and host portraits ("host_hermit_f").</summary>
    public bool TryGetInterior(string key, out Texture2D tex, int variantIndex = 0)
    {
        if (_interiors.TryGetValue(key, out var list) && list.Count > 0)
        {
            tex = list[Math.Abs(variantIndex) % list.Count];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public void Initialize(string assetsDir)
    {
        RaceCount = LoadGroupedFolder(Path.Combine(assetsDir, "Races"), _races);
        BackgroundCount = LoadGroupedFolder(Path.Combine(assetsDir, "Backgrounds"), _backgrounds);
        LoadFlatFolder(Path.Combine(assetsDir, "Goods"), _goods);
        LoadFlatFolder(Path.Combine(assetsDir, "Equip"), _equips);
        LoadFlatFolder(Path.Combine(assetsDir, "Commanders"), _commanders);
        BarCount = LoadGroupedFolder(Path.Combine(assetsDir, "Bars"), _bars);
        MissionCount = LoadGroupedFolder(Path.Combine(assetsDir, "Missions"), _missions);
        BartenderCount = LoadGroupedFolder(Path.Combine(assetsDir, "Bartenders"), _bartenders);
        InteriorCount = LoadGroupedFolder(Path.Combine(assetsDir, "Interiors"), _interiors);
    }

    /// <summary>Bartender portrait by key "{race}_{personality}_{m|f}" (or "thargoids_warden"), any variant.</summary>
    public bool TryGetBartender(string key, out Texture2D tex, int variantIndex = 0)
    {
        if (_bartenders.TryGetValue(key, out var list) && list.Count > 0)
        {
            tex = list[Math.Abs(variantIndex) % list.Count];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public static string NormalizeBaseKey(string fileNameWithoutExt)
    {
        int lastUnderscore = fileNameWithoutExt.LastIndexOf('_');
        if (lastUnderscore > 0 && lastUnderscore < fileNameWithoutExt.Length - 1)
        {
            bool allDigits = true;
            for (int i = lastUnderscore + 1; i < fileNameWithoutExt.Length; i++)
            {
                if (!char.IsAsciiDigit(fileNameWithoutExt[i]))
                {
                    allDigits = false;
                    break;
                }
            }
            if (allDigits)
            {
                return fileNameWithoutExt[..lastUnderscore];
            }
        }
        return fileNameWithoutExt;
    }

    private static int LoadGroupedFolder(string folder, Dictionary<string, List<Texture2D>> target)
    {
        if (!Directory.Exists(folder)) return 0;

        string[] files = Directory.GetFiles(folder, "*.jpg", SearchOption.TopDirectoryOnly);
        Array.Sort(files, (a, b) => string.Compare(
            Path.GetFileNameWithoutExtension(a),
            Path.GetFileNameWithoutExtension(b),
            StringComparison.OrdinalIgnoreCase));

        int loaded = 0;
        foreach (string file in files)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            string baseKey = NormalizeBaseKey(stem);

            Texture2D tex = Raylib.LoadTexture(file);
            if (tex.Id != 0)
            {
                Raylib.SetTextureFilter(tex, TextureFilter.Bilinear);
                if (!target.TryGetValue(baseKey, out var list))
                {
                    list = new List<Texture2D>(3);
                    target[baseKey] = list;
                }
                list.Add(tex);
                loaded++;
            }
        }
        return loaded;
    }

    private static void LoadFlatFolder(string folder, Dictionary<string, Texture2D> target)
    {
        if (!Directory.Exists(folder)) return;

        foreach (string file in Directory.GetFiles(folder, "*.jpg", SearchOption.TopDirectoryOnly))
        {
            string key = Path.GetFileNameWithoutExtension(file);
            if (target.ContainsKey(key)) continue;

            Texture2D tex = Raylib.LoadTexture(file);
            if (tex.Id != 0)
            {
                Raylib.SetTextureFilter(tex, TextureFilter.Bilinear);
                target[key] = tex;
            }
        }
    }

    public bool TryGetRace(string species, out Texture2D tex, int variantIndex = 0)
    {
        string key = ResolveRaceKey(species);
        if (_races.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = Math.Abs(variantIndex) % list.Count;
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetRace(StarSystem sys, out Texture2D tex)
    {
        string key = ResolveRaceKey(sys.Species);
        if (_races.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = ResolveRaceVariantIndex(sys, list.Count);
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetBackground(string key, out Texture2D tex, int variantIndex = 0)
    {
        if (_backgrounds.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = Math.Abs(variantIndex) % list.Count;
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetBiomeBackground(StarSystem sys, out Texture2D tex)
    {
        string key = ResolveBiomeBackgroundKey(sys);
        if (_backgrounds.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = ResolveBiomeVariantIndex(sys, list.Count);
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetGood(int commodityId, out Texture2D tex)
    {
        if (commodityId >= 0 && commodityId < ExpectedGoodKeys.Length)
        {
            return _goods.TryGetValue(ExpectedGoodKeys[commodityId], out tex) && tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetEquip(EquipmentId id, out Texture2D tex)
    {
        int idx = (int)id;
        if (idx >= 0 && idx < ExpectedEquipKeys.Length)
        {
            return _equips.TryGetValue(ExpectedEquipKeys[idx], out tex) && tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public static string ResolveBarKey(StarSystem sys, ShipType stationType)
    {
        string race = ResolveRaceKey(sys.Species);
        if (race is "frogs" or "lobsters")
            return "bar_alien_aquatic";
        if (race is "insects" or "lizards" or "thargoids")
            return "bar_alien_bio";
        if (race is "birds" or "humanoids" or "felines")
        {
            if ((sys.Seed0 & 1) == 1 || ResolveBiomeBackgroundKey(sys) == "biome_exotic")
                return "bar_alien_crystal";
        }

        if (sys.Government <= 1 || stationType == ShipType.Bastion) return "bar_anarchy";
        if (stationType == ShipType.Ocellus || sys.DisplayTechLevel >= 12) return "bar_hightech";
        if (sys.Government >= 6 || stationType == ShipType.Orbis) return "bar_corporate";
        if (sys.Economy <= 3 || stationType == ShipType.HexagonOutpost) return "bar_industrial";
        return "bar_coriolis";
    }

    public static int ResolveBarVariantIndex(StarSystem sys, int variantCount)
    {
        if (variantCount <= 1) return 0;
        return ((sys.Seed0 ^ (sys.Seed2 << 1) ^ (sys.Index * 13)) & 0x7FFFFFFF) % variantCount;
    }

    public bool TryGetBar(string key, out Texture2D tex, int variantIndex = 0)
    {
        if (_bars.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = Math.Abs(variantIndex) % list.Count;
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public bool TryGetBar(StarSystem sys, ShipType stationType, out Texture2D tex)
    {
        string key = ResolveBarKey(sys, stationType);
        if (_bars.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = ResolveBarVariantIndex(sys, list.Count);
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    public static int ResolveMissionVariantIndex(string? missionId)
    {
        if (string.IsNullOrEmpty(missionId)) return 0;
        unchecked
        {
            int h = 23;
            foreach (char ch in missionId) h = h * 31 + ch;
            return h & 0x7FFFFFFF;
        }
    }

    public bool TryGetMission(string key, out Texture2D tex, int variantIndex = 0)
    {
        if (_missions.TryGetValue(key, out var list) && list.Count > 0)
        {
            int idx = Math.Abs(variantIndex) % list.Count;
            tex = list[idx];
            return tex.Id != 0;
        }
        tex = default;
        return false;
    }

    private static int ResolveRatingTier(CommanderState cmd)
    {
        if (cmd.DisplayKills >= 6400) return 3;
        if (cmd.DisplayKills >= 512) return 2;
        if (cmd.DisplayKills >= 32) return 1;
        return 0;
    }

    public static string ResolveCommanderKey(CommanderState cmd)
    {
        string prefix = cmd.Gender == CommanderGender.Female ? "female_" : "male_";
        int tier = ResolveRatingTier(cmd);
        string suffix = cmd.Status switch
        {
            LegalStatus.Offender => tier switch
            {
                0 => "offender_rookie",
                1 => "offender",
                2 => "offender_veteran",
                _ => "offender_elite"
            },
            LegalStatus.Fugitive => tier switch
            {
                0 => "fugitive_rookie",
                1 => "fugitive_trader",
                2 => "fugitive",
                _ => "fugitive_elite"
            },
            _ => tier switch
            {
                0 => "rookie",
                1 => "trader",
                2 => "veteran",
                _ => "elite"
            }
        };
        return prefix + suffix;
    }

    public static string ResolveCommanderStatusTitle(CommanderState cmd)
    {
        int tier = ResolveRatingTier(cmd);
        return cmd.Status switch
        {
            LegalStatus.Offender => tier switch
            {
                0 => "ROOKIE SMUGGLER",
                1 => "WANTED TRADER",
                2 => "ROGUE ACE",
                _ => "NOTORIOUS ALITE"
            },
            LegalStatus.Fugitive => tier switch
            {
                0 => "DESPERATE FUGITIVE",
                1 => "WANTED CORSAIR",
                2 => "GALACTIC OUTLAW",
                _ => "INFAMOUS WARLORD"
            },
            _ => tier switch
            {
                0 => "ROOKIE PILOT",
                1 => "SEASONED CAPTAIN",
                2 => "COMBAT ACE",
                _ => "ALITE LEGEND"
            }
        };
    }

    public bool TryGetCommander(CommanderState cmd, out Texture2D tex)
    {
        return TryGetCommanderByKey(ResolveCommanderKey(cmd), out tex);
    }

    public bool TryGetCommanderByKey(string key, out Texture2D tex)
    {
        return _commanders.TryGetValue(key, out tex) && tex.Id != 0;
    }

    public static int ResolveRaceVariantIndex(StarSystem sys, int variantCount)
    {
        if (variantCount <= 1) return 0;
        return ((sys.Seed0 ^ (sys.Seed1 >> 2) ^ (sys.Index * 7)) & 0x7FFFFFFF) % variantCount;
    }

    public static int ResolveBiomeVariantIndex(StarSystem sys, int variantCount)
    {
        if (variantCount <= 1) return 0;
        return ((sys.Seed1 ^ (sys.Seed2 >> 3) ^ (sys.Index * 11)) & 0x7FFFFFFF) % variantCount;
    }

    public static string ResolveRaceKey(string? species)
    {
        if (string.IsNullOrWhiteSpace(species)) return "human_colonials";
        string s = species.ToLowerInvariant();
        if (s.Contains("kryll") || s.Contains("thargoid")) return "thargoids";
        if (s.Contains("humanoid")) return "humanoids";
        if (s.Contains("human colonial")) return "human_colonials";
        if (s.Contains("rodent")) return "rodents";
        if (s.Contains("frog")) return "frogs";
        if (s.Contains("lizard")) return "lizards";
        if (s.Contains("lobster")) return "lobsters";
        if (s.Contains("bird")) return "birds";
        if (s.Contains("feline")) return "felines";
        if (s.Contains("insect")) return "insects";
        return "human_colonials";
    }

    public static string ResolveBiomeBackgroundKey(StarSystem sys)
    {
        var profile = SpaceShaders.GetSystemVisualProfile(
            sys.Seed0, sys.Seed1, sys.Economy, sys.TechLevel, sys.Population);

        return profile.Biome switch
        {
            0 => "biome_lush",
            1 => "biome_gas_giant",
            2 => "biome_desert",
            3 => "biome_ice",
            4 => "biome_volcanic",
            5 => "biome_exotic",
            _ => "biome_lush"
        };
    }

    public static string ResolveMarketBackgroundKey(StarSystem sys)
    {
        if (sys.Government <= 1) return "market_anarchy";
        if (sys.Economy >= 4) return "market_agricultural";
        return "market_industrial";
    }

    public static string ResolveEquipBackgroundKey(StarSystem sys)
    {
        return sys.DisplayTechLevel >= 10 ? "equip_hightech" : "equip_hangar";
    }

    /// <summary>
    /// Draws a square/aspect image filling dest via centered crop, with a dark readability scrim.
    /// </summary>
    public static void DrawBackgroundCover(Texture2D tex, Rectangle dest, byte scrimAlpha = 180)
    {
        if (tex.Id == 0 || tex.Width <= 0 || tex.Height <= 0) return;

        float srcW = tex.Width;
        float srcH = tex.Height;
        float srcAspect = srcW / srcH;
        float dstAspect = dest.Width / MathF.Max(1f, dest.Height);

        Rectangle src;
        if (dstAspect > srcAspect)
        {
            float cropH = srcW / dstAspect;
            src = new Rectangle(0f, (srcH - cropH) * 0.5f, srcW, cropH);
        }
        else
        {
            float cropW = srcH * dstAspect;
            src = new Rectangle((srcW - cropW) * 0.5f, 0f, cropW, srcH);
        }

        Raylib.DrawTexturePro(tex, src, dest, Vector2.Zero, 0f, Color.White);
        if (scrimAlpha > 0)
        {
            Raylib.DrawRectangleRec(dest, new Color((byte)6, (byte)10, (byte)18, scrimAlpha));
        }
    }

    /// <summary>
    /// Draws a compact square item thumbnail with a crisp 1px border (no drop shadow clutter).
    /// </summary>
    public static void DrawIconThumb(Texture2D tex, Rectangle box, Color borderColor)
    {
        if (tex.Id == 0 || tex.Width <= 0 || tex.Height <= 0) return;
        Raylib.DrawRectangleRec(box, C64Palette.Black);
        Rectangle src = new(0f, 0f, tex.Width, tex.Height);
        Raylib.DrawTexturePro(tex, src, box, Vector2.Zero, 0f, Color.White);
        Raylib.DrawRectangleLinesEx(box, 1f, borderColor);
    }

    /// <summary>
    /// Draws a framed cockpit bezel around a square portrait texture with corner ticks.
    /// </summary>
    public static void DrawPortraitBezel(Texture2D tex, Rectangle box, Color borderColor)
    {
        if (tex.Id == 0 || tex.Width <= 0 || tex.Height <= 0) return;

        Raylib.DrawRectangle((int)box.X + 4, (int)box.Y + 4, (int)box.Width, (int)box.Height, new Color((byte)0, (byte)0, (byte)0, (byte)160));
        Raylib.DrawRectangleRec(box, C64Palette.Black);

        Rectangle src = new(0f, 0f, tex.Width, tex.Height);
        Raylib.DrawTexturePro(tex, src, box, Vector2.Zero, 0f, Color.White);
        Raylib.DrawRectangleLinesEx(box, 2f, borderColor);

        float t = MathF.Min(10f, box.Width * 0.08f);
        Color accent = C64Palette.Yellow;
        float x0 = box.X, y0 = box.Y, x1 = box.X + box.Width, y1 = box.Y + box.Height;
        Raylib.DrawLineEx(new Vector2(x0, y0), new Vector2(x0 + t, y0), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x0, y0), new Vector2(x0, y0 + t), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x1 - t, y0), new Vector2(x1, y0), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x1, y0), new Vector2(x1, y0 + t), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x0, y1), new Vector2(x0 + t, y1), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x0, y1 - t), new Vector2(x0, y1), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x1 - t, y1), new Vector2(x1, y1), 2f, accent);
        Raylib.DrawLineEx(new Vector2(x1, y1 - t), new Vector2(x1, y1), 2f, accent);
    }

    public void Dispose()
    {
        foreach (var list in _interiors.Values)
            foreach (var tex in list)
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
        _interiors.Clear();
        foreach (var list in _bartenders.Values)
            foreach (var tex in list)
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
        foreach (var list in _races.Values)
        {
            foreach (var tex in list)
            {
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
            }
        }
        foreach (var list in _backgrounds.Values)
        {
            foreach (var tex in list)
            {
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
            }
        }
        foreach (var tex in _goods.Values)
        {
            if (tex.Id != 0) Raylib.UnloadTexture(tex);
        }
        foreach (var tex in _equips.Values)
        {
            if (tex.Id != 0) Raylib.UnloadTexture(tex);
        }
        foreach (var tex in _commanders.Values)
        {
            if (tex.Id != 0) Raylib.UnloadTexture(tex);
        }
        foreach (var list in _bars.Values)
        {
            foreach (var tex in list)
            {
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
            }
        }
        foreach (var list in _missions.Values)
        {
            foreach (var tex in list)
            {
                if (tex.Id != 0) Raylib.UnloadTexture(tex);
            }
        }
        _races.Clear();
        _backgrounds.Clear();
        _goods.Clear();
        _equips.Clear();
        _commanders.Clear();
        _bars.Clear();
        _missions.Clear();
        RaceCount = 0;
        BackgroundCount = 0;
        BarCount = 0;
        MissionCount = 0;
    }
}
