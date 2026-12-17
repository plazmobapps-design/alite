using System.Numerics;

namespace Alite;

/// <summary>Special dockable places that are not GalCop stations.</summary>
public enum PoiKind
{
    None,
    HermitCave,
    NoblePalace,
    AbandonedHulk,
    NomadBazaar,
    /// <summary>Peaceful Thargoid hive; only exists once the commander chose the Bridge ending.</summary>
    WardenHive
}

/// <summary>Which systems have which special dock, where it floats, and what it is called. All deterministic per system.</summary>
public static class PointsOfInterest
{
    /// <summary>After the Bridge ending, about a third of lawless systems host a Warden hive instead.</summary>
    public static PoiKind ForSystem(StarSystem s, string storyEnding)
    {
        if (storyEnding == "BRIDGE" && s.Government <= 1 && (Hash(s) >> 11) % 3 == 0
            && !string.Equals(s.Name, "Labe", StringComparison.OrdinalIgnoreCase))
            return PoiKind.WardenHive;
        return ForSystem(s);
    }

    public static PoiKind ForSystem(StarSystem s)
    {
        if (string.Equals(s.Name, "Labe", StringComparison.OrdinalIgnoreCase)) return PoiKind.None;   // the classic start stays classic
        int h = Hash(s);
        if (h % 100 >= 50) return PoiKind.None;

        float hermit = 1f + (s.DisplayTechLevel <= 6 ? 0.8f : 0f) + (s.Government == 0 ? 0.6f : 0f);
        float palace = (s.Government is 1 or 3 or 7 ? 1.8f : 0.3f) + (s.DisplayTechLevel >= 9 ? 0.4f : 0f);
        float hulk = 0.8f + (s.Government <= 2 ? 0.9f : 0f);
        float bazaar = 0.7f + (s.Economy >= 5 ? 0.8f : 0f) + (s.Government is 2 or 4 ? 0.5f : 0f);
        float total = hermit + palace + hulk + bazaar;
        float r = ((h >> 8) & 0x3FF) / 1024f * total;
        if ((r -= hermit) < 0f) return PoiKind.HermitCave;
        if ((r -= palace) < 0f) return PoiKind.NoblePalace;
        if ((r -= hulk) < 0f) return PoiKind.AbandonedHulk;
        return PoiKind.NomadBazaar;
    }

    public static int Hash(StarSystem s)
    {
        unchecked
        {
            int h = s.Seed0 * 7919 ^ s.Seed1 * 104729 ^ s.Seed2 * 1299709 ^ s.Index * 2654435;
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return h & 0x7FFFFFFF;
        }
    }

    public static ShipType Hull(PoiKind k) => k switch
    {
        PoiKind.HermitCave => ShipType.HermitHollow,
        PoiKind.NoblePalace => ShipType.PalaceCrown,
        PoiKind.AbandonedHulk => ShipType.DerelictHauler,
        PoiKind.WardenHive => ShipType.ThargoidHive,
        _ => ShipType.CaravanBazaar
    };

    private static readonly string[] HermitNamesM = ["Old Brannoc", "Grizzled Tavo", "Hollow Jem", "Mad Oskar", "Quiet Pell"];
    private static readonly string[] HermitNamesF = ["Old Magda", "Granny Rook", "Iron Sela", "Mother Quill", "Dusty Ferra"];
    private static readonly string[] NobleNamesM = ["Duke Aurelian", "Margrave Tolliver", "Prince Casimir", "Lord Regent Vauss"];
    private static readonly string[] NobleNamesF = ["Duchess Seraphine", "Margravine Ilse", "Princess Oriel", "Lady Regent Vasha"];
    private static readonly string[] MerchantNamesM = ["Hakim the Lucky", "Old Zoltan", "Brass-Ring Omar", "Teodor Sixpockets"];
    private static readonly string[] MerchantNamesF = ["Amara Silvertongue", "Mother Zeyna", "Lira of the Thousand Bags", "Kesh the Bargainer"];
    private static readonly string[] WardenNames = ["Warden Ah'Vael", "Warden Sss'Torin", "The Ninth Listener", "Warden Kol'Ia", "Elder Chorus-Of-Seven"];
    private static readonly string[] ChorusNames = ["Quiet", "Ninth", "Amber", "Deep", "Returning"];
    private static readonly string[] HulkNames = ["Cassiopeia's Lament", "Iron Pilgrim", "Saint Ondine", "Long Silence", "Morning Glory", "Vigilant Nine"];
    private static readonly string[] CaravanNames = ["Saffron Wind", "Hundred Lanterns", "Wandering Star", "Brass Camel", "Silk Road"];

    public static bool HostIsFemale(StarSystem s) => (Hash(s) >> 3 & 1) == 1;

    public static string HostName(PoiKind k, StarSystem s)
    {
        int h = Hash(s) >> 5;
        bool f = HostIsFemale(s);
        return k switch
        {
            PoiKind.HermitCave => (f ? HermitNamesF : HermitNamesM)[h % 5],
            PoiKind.NoblePalace => (f ? NobleNamesF : NobleNamesM)[h % 4],
            PoiKind.NomadBazaar => (f ? MerchantNamesF : MerchantNamesM)[h % 4],
            PoiKind.WardenHive => WardenNames[h % WardenNames.Length],
            _ => ""
        };
    }

    /// <summary>Portrait key in Assets/Interiors ("host_hermit_f"...), empty for the hulk.</summary>
    public static string HostPortraitKey(PoiKind k, StarSystem s)
    {
        string g = HostIsFemale(s) ? "f" : "m";
        return k switch
        {
            PoiKind.HermitCave => $"host_hermit_{g}",
            PoiKind.NoblePalace => $"host_noble_{g}",
            PoiKind.NomadBazaar => $"host_merchant_{g}",
            PoiKind.WardenHive => "host_warden",
            _ => ""
        };
    }

    public static string Title(PoiKind k, StarSystem s)
    {
        int h = Hash(s) >> 9;
        return k switch
        {
            PoiKind.HermitCave => $"{HostName(k, s).Split(' ').Last().ToUpperInvariant()}'S ROCK",
            PoiKind.NoblePalace => $"PALACE OF {s.Name.ToUpperInvariant()}",
            PoiKind.AbandonedHulk => $"WRECK OF THE {HulkNames[h % HulkNames.Length].ToUpperInvariant()}",
            PoiKind.NomadBazaar => $"{CaravanNames[h % CaravanNames.Length].ToUpperInvariant()} BAZAAR",
            PoiKind.WardenHive => $"HIVE OF THE {ChorusNames[h % ChorusNames.Length].ToUpperInvariant()} CHORUS",
            _ => ""
        };
    }

    public static string KindLabel(PoiKind k) => k switch
    {
        PoiKind.HermitCave => "HOLLOW ROCK",
        PoiKind.NoblePalace => "NOBLE PALACE",
        PoiKind.AbandonedHulk => "ABANDONED HULK",
        PoiKind.NomadBazaar => "NOMAD BAZAAR",
        PoiKind.WardenHive => "WARDEN HIVE",
        _ => ""
    };

    public static string TabLabel(PoiKind k) => k switch
    {
        PoiKind.HermitCave => "B:CAVE",
        PoiKind.NoblePalace => "B:COURT",
        PoiKind.AbandonedHulk => "B:HULK",
        PoiKind.NomadBazaar => "B:BAZAAR",
        PoiKind.WardenHive => "B:HIVE",
        _ => "B:BAR"
    };

    public static string InteriorKey(PoiKind k) => k switch
    {
        PoiKind.HermitCave => "interior_cave",
        PoiKind.NoblePalace => "interior_palace",
        PoiKind.AbandonedHulk => "interior_derelict",
        PoiKind.WardenHive => "interior_hive",
        _ => "interior_bazaar"
    };

    /// <summary>World-frame offset from the planet centre; <paramref name="attempt"/> picks alternatives if the first is crowded.</summary>
    public static Vector3 OffsetFromPlanet(StarSystem s, float planetRadius, int attempt = 0)
    {
        int h = Hash(s) + attempt * 977;
        float a = (h & 0x3FF) / 1024f * MathF.Tau;
        float y = (((h >> 10) & 0xFF) / 255f - 0.5f) * 0.5f;
        var dir = Vector3.Normalize(new Vector3(MathF.Cos(a), y, MathF.Sin(a)));
        float dist = planetRadius + 16000f + ((h >> 18) & 0xFF) / 255f * 14000f;
        return dir * dist;
    }

    /// <summary>Nearest other system (within <paramref name="maxLy"/>) that has a special dock, for rumours.</summary>
    public static (StarSystem Sys, PoiKind Kind, double Ly)? NearestOther(StarSystem from, StarSystem[] systems, double maxLy = 20.0)
    {
        (StarSystem, PoiKind, double)? best = null;
        foreach (var s in systems)
        {
            if (s.Index == from.Index) continue;
            var k = ForSystem(s);
            if (k == PoiKind.None) continue;
            double d = StarSystem.DistanceLightYears(from, s);
            if (d > maxLy) continue;
            if (best == null || d < best.Value.Item3) best = (s, k, d);
        }
        return best;
    }
}

// ───────────────────────────── Visits & minigames ─────────────────────────────

public sealed record PoiOption(string Id, string Label, string Detail, bool Enabled);

public enum NobleMood { Vain, Stern, Playful }

/// <summary>Hermit's Bones: three dice each, you may hold some and re-roll once. Triples beat pairs beat totals.</summary>
public sealed class BonesGame
{
    public long StakeTenths;
    public int[] Player = new int[3];
    public int[] Host = new int[3];
    public bool[] Hold = new bool[3];
    public bool Rerolled, Done;
    public int Outcome;   // +n won n stakes, 0 push, -1 lost
    private readonly Random _rng;
    public BonesGame(long stakeTenths, Random rng) { StakeTenths = stakeTenths; _rng = rng; for (int i = 0; i < 3; i++) Player[i] = _rng.Next(1, 7); }

    public static int Score(int[] d)
    {
        var s = d.OrderByDescending(x => x).ToArray();
        if (s[0] == s[1] && s[1] == s[2]) return 300 + s[0];
        if (s[0] == s[1]) return 200 + s[0] * 10 + s[2];
        if (s[1] == s[2]) return 200 + s[1] * 10 + s[0];
        return s[0] + s[1] + s[2];
    }

    public void Reroll()
    {
        if (Rerolled || Done) return;
        Rerolled = true;
        for (int i = 0; i < 3; i++) if (!Hold[i]) Player[i] = _rng.Next(1, 7);
    }

    /// <summary>Host rolls (re-rolling once if it has nothing), then settles the stake. Returns credits change in tenths.</summary>
    public long Stand()
    {
        if (Done) return 0;
        Done = true;
        for (int i = 0; i < 3; i++) Host[i] = _rng.Next(1, 7);
        if (Score(Host) < 200)
        {
            // keep the highest die, roll the others
            int keep = Array.IndexOf(Host, Host.Max());
            for (int i = 0; i < 3; i++) if (i != keep) Host[i] = _rng.Next(1, 7);
        }
        int ps = Score(Player), hs = Score(Host);
        if (ps > hs) Outcome = ps >= 300 ? 3 : 1;
        else if (ps == hs) Outcome = 0;
        else Outcome = -1;
        return Outcome > 0 ? StakeTenths * Outcome : Outcome < 0 ? -StakeTenths : 0;
    }
}

/// <summary>Royal Audience: three exchanges; answer in the way the noble's current mood wants.</summary>
public sealed class AudienceGame
{
    public const int Rounds = 3;
    public int Round;
    public int Score;
    public NobleMood Mood;
    public bool Done;
    public string Prompt = "";
    public string MoodHint = "";
    public string LastReaction = "";
    private readonly Random _rng;
    private readonly string _noble;
    private readonly bool _female;

    private static readonly string[] Situations =
    [
        "\"So, pilot. What brings a common trader to my court?\"",
        "\"My astronomers say your ship is ugly. Is it?\"",
        "\"A rival house offers you twice my coin. Would you take it?\"",
        "\"What do you think of my new portrait in the grand hall?\"",
        "\"The lanes near my world are infested with pirates. Whose fault is that?\"",
        "\"Tell me something about the galaxy I do not know.\""
    ];

    public static readonly string[] Answers = ["FLATTER", "BE HONEST", "BE WITTY"];

    public AudienceGame(NobleMood mood, string nobleName, bool female, Random rng)
    {
        Mood = mood; _noble = nobleName; _female = female; _rng = rng;
        NextPrompt(first: true);
    }

    public static string HintFor(NobleMood m, string noble, bool female)
    {
        string his = female ? "her" : "his";
        return m switch
        {
            NobleMood.Vain => $"{noble} admires {his} reflection in a golden mirror.",
            NobleMood.Stern => $"{noble} drums {his} fingers on the throne, impatient.",
            _ => $"{noble} is still laughing at a courtier's joke."
        };
    }

    private static int Right(NobleMood m) => m switch { NobleMood.Vain => 0, NobleMood.Stern => 1, _ => 2 };

    private void NextPrompt(bool first)
    {
        if (!first && _rng.NextDouble() < 0.35)
            Mood = (NobleMood)(((int)Mood + 1 + _rng.Next(2)) % 3);   // moods shift - read the room again
        MoodHint = HintFor(Mood, _noble, _female);
        Prompt = Situations[_rng.Next(Situations.Length)];
    }

    public void Answer(int choice)
    {
        if (Done) return;
        bool good = choice == Right(Mood);
        if (good) Score++;
        LastReaction = good
            ? Pick(["The court murmurs approval.", "A thin, satisfied smile.", "\"Ha! I like this one.\""])
            : Pick(["A cold silence falls over the hall.", "Courtiers exchange glances.", "\"...How very disappointing.\""]);
        Round++;
        if (Round >= Rounds) Done = true;
        else NextPrompt(first: false);
    }

    private string Pick(string[] a) => a[_rng.Next(a.Length)];
}

public enum CrawlRoom { Cargo, Medbay, Bridge, Reactor, Sealed }

/// <summary>Salvage Crawl: pick doors deeper into a dead ship; oxygen runs down; get back out with what you carry.</summary>
public sealed class CrawlGame
{
    public float Oxygen = 100f;
    public int Depth;
    public readonly int[] LootTonnes = new int[17];
    public long LootCreditsTenths;
    public readonly List<string> Log = new();
    public CrawlRoom[] Doors = new CrawlRoom[3];
    public bool Done, Lost;
    private readonly Random _rng;

    public CrawlGame(Random rng) { _rng = rng; RollDoors(); }

    public static string DoorHint(CrawlRoom r) => r switch
    {
        CrawlRoom.Cargo => "A SCRATCHED CARGO HATCH",
        CrawlRoom.Medbay => "A HATCH WITH A FADED GREEN CROSS",
        CrawlRoom.Bridge => "STAIRS UP TO A DARK BRIDGE",
        CrawlRoom.Reactor => "A WARM DOOR HUMMING WITH RADIATION",
        _ => "A SEALED BULKHEAD, NO MARKINGS"
    };

    public float MoveCost => 8f + Depth;
    public float ReturnCost => Depth * 3f;
    public int LootTotalTonnes => LootTonnes.Sum();

    private void RollDoors()
    {
        // three different doors each deck
        var kinds = Enumerable.Range(0, 5).OrderBy(_ => _rng.Next()).Take(3).ToArray();
        for (int i = 0; i < 3; i++) Doors[i] = (CrawlRoom)kinds[i];
    }

    private void Loot(int idx, int t, string what)
    {
        LootTonnes[idx] += t;
        Log.Add($"{what}: {t}T {MarketDatabase.Commodities[idx].Name.ToUpperInvariant()}");
    }

    public void Enter(int door)
    {
        if (Done) return;
        var room = Doors[Math.Clamp(door, 0, 2)];
        Oxygen -= MoveCost;
        Depth++;
        double r = _rng.NextDouble();
        switch (room)
        {
            case CrawlRoom.Cargo:
                if (r < 0.7) Loot(new[] { 0, 7, 9, 5, 10, 16 }[_rng.Next(6)], 1 + _rng.Next(3), "CARGO");
                else Log.Add("EMPTY RACKS. SOMEONE GOT HERE FIRST.");
                break;
            case CrawlRoom.Medbay:
                if (r < 0.6) { Oxygen = MathF.Min(100f, Oxygen + 25f); Log.Add("OXYGEN CANISTERS: +25 O2"); }
                else Log.Add("A MEDBAY. THE LAST PATIENT NEVER LEFT.");
                break;
            case CrawlRoom.Bridge:
                if (r < 0.5) { long c = (20 + _rng.Next(61)) * 10L; LootCreditsTenths += c; Log.Add($"CAPTAIN'S SAFE: {c / 10} CR"); }
                else Log.Add(Pick(["LOG: 'DRIVE FAILURE. LIFE SUPPORT ON RESERVE. WE WAIT.'", "LOG: 'THEY CAME FROM THE DARK SIDE OF THE MOON.'", "LOG: 'CARGO MANIFEST DOES NOT MATCH. SOMEONE LIED.'"]));
                break;
            case CrawlRoom.Reactor:
                if (r < 0.5) Loot(_rng.Next(2) == 0 ? 2 : 16, 2 + _rng.Next(3), "REACTOR STORE");
                else { Oxygen -= 25f; Log.Add("RADIATION SPIKE! SUIT SEALS STRAIN: -25 O2"); }
                break;
            default:
                if (r < 0.34) Loot(new[] { 16, 7, 5 }[_rng.Next(3)], 3 + _rng.Next(3), "SEALED VAULT");
                else if (r < 0.67) { Oxygen -= 30f; Log.Add("BOOBY TRAP! DECOMPRESSION: -30 O2"); }
                else { Oxygen = MathF.Min(100f, Oxygen + 15f); Log.Add("EMERGENCY LOCKER: +15 O2"); }
                break;
        }
        if (Oxygen <= 0f)
        {
            Oxygen = 0f;
            Done = true;
            Lost = true;
            Array.Clear(LootTonnes);
            LootCreditsTenths = 0;
            Log.Add("OXYGEN GONE - YOU DROP EVERYTHING AND STAGGER BACK TO THE AIRLOCK.");
            return;
        }
        RollDoors();
    }

    /// <summary>Head back to the airlock. Fails (losing the loot) if the oxygen won't cover the walk.</summary>
    public void Return()
    {
        if (Done) return;
        Done = true;
        if (Oxygen < ReturnCost)
        {
            Lost = true;
            Array.Clear(LootTonnes);
            LootCreditsTenths = 0;
            Log.Add("NOT ENOUGH AIR FOR THE WAY BACK - YOU DUMP THE LOOT TO MAKE IT.");
        }
        else
        {
            Oxygen -= ReturnCost;
            Log.Add("BACK AT THE AIRLOCK WITH YOUR HAUL.");
        }
    }

    private string Pick(string[] a) => a[_rng.Next(a.Length)];
}

/// <summary>Bazaar haggling: each stall has a hidden lowest price and limited patience.</summary>
public sealed class HaggleGame
{
    public sealed class Item
    {
        public int Commodity;
        public int Tonnes;
        public long AskTenths;
        public long MinTenths;
        public int Patience = 3;
        public bool Sold, Refused;
        public string Label => $"{Tonnes}T {MarketDatabase.Commodities[Commodity].Name.ToUpperInvariant()}";
    }

    public readonly List<Item> Items = new();
    public int Selected;
    public string LastLine = "";
    private readonly Random _rng;

    public static readonly float[] OfferFractions = [0.5f, 0.7f, 0.85f, 1f];

    public HaggleGame(StarSystem sys, byte fluct, Random rng)
    {
        _rng = rng;
        var market = MarketDatabase.GenerateMarket(sys, fluct);
        int[] pool = [5, 11, 16, 7, 4, 14];
        foreach (int c in pool.OrderBy(_ => _rng.Next()).Take(3))
        {
            int t = 1 + _rng.Next(3);
            long list = Math.Max(10, market[c].PriceTenths) * t;
            var it = new Item { Commodity = c, Tonnes = t, AskTenths = (long)(list * 1.35) };
            it.MinTenths = (long)(it.AskTenths * (0.55 + _rng.NextDouble() * 0.25));
            Items.Add(it);
        }
    }

    /// <summary>Offer a fraction of the current ask. Returns the price paid (tenths) if the merchant accepts, else 0.</summary>
    public long Offer(int itemIndex, float fraction)
    {
        var it = Items[Math.Clamp(itemIndex, 0, Items.Count - 1)];
        if (it.Sold || it.Refused) return 0;
        long offer = (long)(it.AskTenths * fraction);
        if (offer >= it.MinTenths)
        {
            it.Sold = true;
            LastLine = fraction >= 1f ? "\"A pleasure doing business!\"" : Pick(["\"Ach, you rob me - but done!\"", "\"Fine, fine. Take it before I change my mind.\"", "\"You drive a hard bargain. Sold!\""]);
            return offer;
        }
        it.Patience--;
        if (it.Patience <= 0)
        {
            it.Refused = true;
            LastLine = Pick(["\"Enough! Go insult someone else.\"", "\"I will not sell to you at all now.\""]);
            return 0;
        }
        it.AskTenths = Math.Max(it.MinTenths, (long)(it.AskTenths * 0.9));
        LastLine = Pick(["\"You wound me. Here, a better price.\"", "\"Hmm. For you, a little less.\"", "\"My children will starve - but I can come down.\""]);
        return 0;
    }

    private string Pick(string[] a) => a[_rng.Next(a.Length)];
}

/// <summary>
/// Resonance: the hive sings a sequence of glyph-tones; repeat it back. Each round adds a note; one wrong note ends it.
/// </summary>
public sealed class ResonanceGame
{
    public const int Glyphs = 4;
    public const int MaxRounds = 6;
    public const float NoteSeconds = 0.7f;
    public readonly List<int> Sequence = new();
    public int RoundsCleared;
    public int InputPos;
    public bool Showing;
    public float ShowTimer;
    public bool Done, Failed;
    private readonly Random _rng;

    public ResonanceGame(Random rng)
    {
        _rng = rng;
        for (int i = 0; i < 3; i++) Sequence.Add(_rng.Next(Glyphs));
        BeginShow();
    }

    private void BeginShow() { Showing = true; ShowTimer = 0f; InputPos = 0; }

    /// <summary>Index of the glyph currently sounding while the hive sings, or -1.</summary>
    public int SoundingGlyph
    {
        get
        {
            if (!Showing) return -1;
            int i = (int)(ShowTimer / NoteSeconds);
            float within = ShowTimer - i * NoteSeconds;
            return i < Sequence.Count && within < NoteSeconds * 0.75f ? Sequence[i] : -1;
        }
    }

    public void Update(float dt)
    {
        if (!Showing || Done) return;
        ShowTimer += dt;
        if (ShowTimer >= Sequence.Count * NoteSeconds + 0.3f) Showing = false;
    }

    /// <summary>Skip the song (used by tests and impatient pilots who memorised it).</summary>
    public void SkipShow() => Showing = false;

    public void Press(int glyph)
    {
        if (Showing || Done) return;
        if (glyph != Sequence[InputPos])
        {
            Done = true;
            Failed = true;
            return;
        }
        InputPos++;
        if (InputPos < Sequence.Count) return;
        RoundsCleared++;
        if (RoundsCleared >= MaxRounds) { Done = true; return; }
        Sequence.Add(_rng.Next(Glyphs));
        BeginShow();
    }
}

/// <summary>One visit to a special dock: the host, the menu, and whatever minigame is running.</summary>
public sealed class PoiVisit
{
    public PoiKind Kind;
    public StarSystem Sys = null!;
    public StarSystem[] Systems = [];
    public string Title = "", HostName = "", HostKey = "", Greeting = "";
    public bool HostFemale;
    public NobleMood Mood;
    public string LastResult = "";
    public BonesGame? Bones;
    public AudienceGame? Audience;
    public CrawlGame? Crawl;
    public HaggleGame? Haggle;
    public ResonanceGame? Resonance;
    public bool ChoosingStake;
    public Random Rng = new();

    public bool InMinigame => ChoosingStake || Bones != null || Audience != null || Crawl != null || Haggle != null || Resonance != null;
}

/// <summary>The menu and rules behind each special dock. UI-free so it can be verified headless.</summary>
public static class PoiEngine
{
    public static PoiVisit Begin(CommanderState cmd, StarSystem sys, StarSystem[] systems, PoiKind kind, int? seed = null)
    {
        var v = new PoiVisit
        {
            Kind = kind,
            Sys = sys,
            Systems = systems,
            Title = PointsOfInterest.Title(kind, sys),
            HostName = PointsOfInterest.HostName(kind, sys),
            HostKey = PointsOfInterest.HostPortraitKey(kind, sys),
            HostFemale = PointsOfInterest.HostIsFemale(sys),
            Mood = (NobleMood)(PointsOfInterest.Hash(sys) % 3),
            Rng = seed.HasValue ? new Random(seed.Value) : new Random()
        };
        string his = v.HostFemale ? "her" : "his";
        v.Greeting = kind switch
        {
            PoiKind.HermitCave => $"{v.HostName} squints at you over a steaming mug. \"Visitors! Mind the ore. Fancy a game of bones, or are you buying?\"",
            PoiKind.NoblePalace => $"A herald announces you. {AudienceGame.HintFor(v.Mood, v.HostName, v.HostFemale)} The court waits to see if you are worth {his} time.",
            PoiKind.AbandonedHulk => "Your airlock mates with a dead ship. Frost on the walls, no power, no sound. Your suit shows 100% oxygen.",
            PoiKind.WardenHive => $"Green light pulses along the walls. {v.HostName}'s translator box clicks: \"THE BRIDGE-MAKER. THE CHORUS REMEMBERS YOU. SING WITH US, IF YOU WISH.\"",
            _ => $"{v.HostName} spreads {his} arms wide. \"Welcome, welcome! Everything has a price, friend - and every price can move.\""
        };
        return v;
    }

    public static string CooldownKey(CommanderState cmd, StarSystem sys, string what) => $"{cmd.GalaxyNumber}:{sys.Index}:{what}";

    public static int CooldownLeft(CommanderState cmd, StarSystem sys, string what) =>
        cmd.PoiCooldownUntilJump.TryGetValue(CooldownKey(cmd, sys, what), out int until) ? Math.Max(0, until - cmd.JumpsMade) : 0;

    public static void SetCooldown(CommanderState cmd, StarSystem sys, string what, int jumps) =>
        cmd.PoiCooldownUntilJump[CooldownKey(cmd, sys, what)] = cmd.JumpsMade + jumps;

    private static int Price(StarSystem sys, CommanderState cmd, int commodity) =>
        Math.Max(1, MarketDatabase.GenerateMarket(sys, cmd.MarketFluctuation)[commodity].PriceTenths);

    public static List<PoiOption> Options(PoiVisit v, CommanderState cmd)
    {
        var o = new List<PoiOption>();
        string Wait(string what) { int n = CooldownLeft(cmd, v.Sys, what); return n > 0 ? $" (BACK IN {n} JUMP{(n == 1 ? "" : "S")})" : ""; }
        switch (v.Kind)
        {
            case PoiKind.HermitCave:
                o.Add(new("bones", "PLAY HERMIT'S BONES", "Dice for credits: hold, re-roll once, beat the hermit. Triples pay 3x.", cmd.CashTenths >= 100));
                o.Add(new("ore", "BUY ROCK ORE (MINERALS 40% OFF)", "Up to 5t of minerals hacked straight out of the rock.", cmd.FreeCargoTonnes > 0));
                o.Add(new("fence", "FENCE CONTRABAND - NO QUESTIONS", "Narcotics, slaves and firearms at 115% of local price, and GalCop never hears.", cmd.CargoHold[6] + cmd.CargoHold[3] + cmd.CargoHold[10] > 0));
                o.Add(new("ice", "REFUEL FROM THE ICE MINE (HALF PRICE)", "Cracked ice, distilled to drive fuel.", cmd.FuelTenths < cmd.MaxFuelTenths));
                o.Add(new("tale", "LISTEN TO THE HERMIT", "Hermits see a lot of traffic, and talk a lot about it.", true));
                break;
            case PoiKind.NoblePalace:
                o.Add(new("audience", "REQUEST A ROYAL AUDIENCE" + Wait("audience"), "Three exchanges with the noble. Read the mood, answer to match. Good audiences pay - and can earn a pardon.", CooldownLeft(cmd, v.Sys, "audience") == 0));
                o.Add(new("pardon", "PAY TRIBUTE FOR A PARDON", cmd.LegalScore > 0 ? $"Clears your record for {cmd.LegalScore * 25} CR." : "Your record is clean.", cmd.LegalScore > 0 && cmd.CashTenths >= cmd.LegalScore * 250L));
                o.Add(new("luxury", "SELL LUXURIES TO THE COURT (+50%)", "Luxuries, furs, wines and gems fetch court prices here.", cmd.CargoHold[5] + cmd.CargoHold[11] + cmd.CargoHold[4] + cmd.CargoHold[15] > 0));
                o.Add(new("gardens", "WALK THE ZERO-G GARDENS", "Courtiers gossip among the floating fountains.", true));
                break;
            case PoiKind.AbandonedHulk:
                o.Add(new("crawl", "EXPLORE THE DECKS" + Wait("crawl"), "Pick doors deeper into the wreck. Oxygen runs down; get back with what you carry.", CooldownLeft(cmd, v.Sys, "crawl") == 0));
                o.Add(new("strip", "STRIP THE AIRLOCK (SAFE)" + Wait("strip"), "A tonne or two of hull alloy from right by the door.", CooldownLeft(cmd, v.Sys, "strip") == 0 && cmd.FreeCargoTonnes > 0));
                o.Add(new("logs", "READ THE CAPTAIN'S LOG", "Find out what happened here.", true));
                break;
            case PoiKind.WardenHive:
                o.Add(new("resonance", "SING WITH THE CHORUS (RESONANCE)" + Wait("resonance"), "The hive sings a sequence of tones; sing it back. Each round adds a note. Longer songs, richer gifts.", CooldownLeft(cmd, v.Sys, "resonance") == 0));
                o.Add(new("alien", "TRADE ALIEN ITEMS", "The Wardens buy alien items at double the local price - or sell you up to 3t at a discount.", true));
                o.Add(new("glow", "REST IN THE WITCHSPACE GLOW (FREE FUEL)", "The hive tops up your drive from its own witchspace field.", cmd.FuelTenths < cmd.MaxFuelTenths));
                o.Add(new("lore", "ASK ABOUT THE WAR", "The Wardens remember the long war with the Reapers.", true));
                break;
            default:
                o.Add(new("haggle", "BROWSE THE STALLS (HAGGLE)", "Three rare lots. Make offers - every merchant has a lowest price and limited patience.", true));
                o.Add(new("fortune", "HAVE YOUR FORTUNE TOLD (5 CR)", "An old seer reads the jump-lanes in a bowl of oil.", cmd.CashTenths >= 50));
                o.Add(new("sellall", "SELL ALL CARGO (80% OF LOCAL PRICE)", "No tax, no paperwork, no market needed.", cmd.UsedCargoTonnes > 0));
                break;
        }
        return o;
    }

    public static void Choose(PoiVisit v, CommanderState cmd, string id)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        switch (id)
        {
            case "bones":
                v.ChoosingStake = true;
                v.LastResult = "PICK YOUR STAKE.";
                break;
            case "ore":
            {
                int t = Math.Min(5, cmd.FreeCargoTonnes);
                long unit = (long)(Price(v.Sys, cmd, 12) * 0.6);
                t = (int)Math.Min(t, unit > 0 ? cmd.CashTenths / unit : t);
                if (t <= 0) { v.LastResult = "\"NO CREDITS, NO ROCK.\""; break; }
                cmd.CargoHold[12] += t;
                cmd.CashTenths -= unit * t;
                v.LastResult = $"BOUGHT {t}T MINERALS FOR {MarketDatabase.FormatCredits(unit * t)}.";
                break;
            }
            case "fence":
            {
                long total = 0;
                foreach (int c in new[] { 6, 3, 10 })
                {
                    int n = cmd.CargoHold[c];
                    if (n <= 0) continue;
                    total += (long)(Price(v.Sys, cmd, c) * 1.15) * n;
                    cmd.CargoHold[c] = 0;
                }
                cmd.CashTenths += total;
                v.LastResult = $"THE HERMIT COUNTS OUT {MarketDatabase.FormatCredits(total)}. \"NEVER SAW YOU.\"";
                break;
            }
            case "ice":
            {
                int need = cmd.MaxFuelTenths - cmd.FuelTenths;
                long cost = need;   // 0.1 CR per 0.1 LY - half the usual
                if (cmd.CashTenths < cost) { need = (int)cmd.CashTenths; cost = need; }
                cmd.FuelTenths += need;
                cmd.CashTenths -= cost;
                v.LastResult = $"TANKS FILLED WITH {(need / 10f).ToString("0.0", inv)} LY OF ICE-FUEL FOR {MarketDatabase.FormatCredits(cost)}.";
                break;
            }
            case "tale":
            {
                var near = PointsOfInterest.NearestOther(v.Sys, v.Systems);
                v.LastResult = near.HasValue
                    ? $"\"THERE'S A {PointsOfInterest.KindLabel(near.Value.Kind)} OUT AT {near.Value.Sys.Name.ToUpperInvariant()}, {near.Value.Ly.ToString("0.0", inv)} LIGHT YEARS. {TaleFor(near.Value.Kind)}\""
                    : "\"NOTHING OUT HERE BUT ROCK AND ME. AND THAT'S HOW I LIKE IT.\"";
                break;
            }
            case "audience":
                v.Audience = new AudienceGame(v.Mood, v.HostName, v.HostFemale, v.Rng);
                v.LastResult = "";
                break;
            case "pardon":
            {
                long cost = cmd.LegalScore * 250L;
                cmd.CashTenths -= cost;
                cmd.LegalScore = 0;
                v.LastResult = $"TRIBUTE OF {MarketDatabase.FormatCredits(cost)} PAID. A ROYAL SEAL WIPES YOUR RECORD CLEAN.";
                break;
            }
            case "luxury":
            {
                long total = 0;
                foreach (int c in new[] { 5, 11, 4, 15 })
                {
                    int n = cmd.CargoHold[c];
                    if (n <= 0) continue;
                    total += (long)(Price(v.Sys, cmd, c) * 1.5) * n;
                    cmd.CargoHold[c] = 0;
                }
                cmd.CashTenths += total;
                v.LastResult = $"THE STEWARD PAYS {MarketDatabase.FormatCredits(total)} WITHOUT HAGGLING. NOBLES NEVER DO.";
                break;
            }
            case "gardens":
                v.LastResult = v.Rng.Next(3) switch
                {
                    0 => $"A COURTIER WHISPERS: \"{v.HostName.ToUpperInvariant()} HATES BEING CONTRADICTED... UNLESS IN A STERN MOOD.\"",
                    1 => "FLOATING FISH DRIFT PAST. SOMEONE MENTIONS THE PALACE PAYS WELL FOR FURS.",
                    _ => $"YOU HEAR THAT {v.Sys.Name.ToUpperInvariant()}'S LORDS FORGIVE ANY CRIME - FOR A PRICE."
                };
                break;
            case "crawl":
                v.Crawl = new CrawlGame(v.Rng);
                v.LastResult = "";
                break;
            case "strip":
            {
                int t = Math.Min(1 + v.Rng.Next(2), cmd.FreeCargoTonnes);
                cmd.CargoHold[9] += t;
                SetCooldown(cmd, v.Sys, "strip", 10);
                v.LastResult = $"YOU CUT {t}T OF ALLOY PLATING FROM AROUND THE AIRLOCK.";
                break;
            }
            case "logs":
                v.LastResult = HulkLog(v.Sys);
                break;
            case "haggle":
                v.Haggle = new HaggleGame(v.Sys, cmd.MarketFluctuation, v.Rng);
                v.LastResult = "";
                break;
            case "fortune":
            {
                cmd.CashTenths -= 50;
                var near = PointsOfInterest.NearestOther(v.Sys, v.Systems, 30.0);
                v.LastResult = v.Rng.Next(3) switch
                {
                    0 when near.HasValue => $"THE OIL SWIRLS: \"I SEE {(near.Value.Kind == PoiKind.AbandonedHulk ? "A DEAD SHIP" : near.Value.Kind == PoiKind.NoblePalace ? "A CROWN" : near.Value.Kind == PoiKind.HermitCave ? "A LONELY ROCK" : "MANY LANTERNS")} NEAR {near.Value.Sys.Name.ToUpperInvariant()}.\"",
                    1 => "\"A STRANGER WILL OFFER YOU WORK. SAY YES - BUT COUNT YOUR MISSILES.\"",
                    _ => "\"YOUR LUCK TURNS AT THE NEXT RED STAR. OR THE ONE AFTER.\""
                };
                break;
            }
            case "resonance":
                v.Resonance = new ResonanceGame(v.Rng);
                v.LastResult = "LISTEN... THEN SING IT BACK.";
                break;
            case "alien":
            {
                int held = cmd.CargoHold[16];
                long unit = Price(v.Sys, cmd, 16);
                if (held > 0)
                {
                    long total = unit * 2 * held;
                    cmd.CargoHold[16] = 0;
                    cmd.CashTenths += total;
                    v.LastResult = $"THE WARDENS TAKE {held}T OF ALIEN ITEMS FOR {MarketDatabase.FormatCredits(total)}. \"THESE WERE OURS ONCE.\"";
                }
                else
                {
                    long cost = (long)(unit * 0.8);
                    int t = (int)Math.Min(Math.Min(3, cmd.FreeCargoTonnes), cost > 0 ? cmd.CashTenths / cost : 0);
                    if (t <= 0) { v.LastResult = "\"YOU HAVE NO ROOM, OR NO CREDITS. THE CHORUS IS PATIENT.\""; break; }
                    cmd.CargoHold[16] += t;
                    cmd.CashTenths -= cost * t;
                    v.LastResult = $"BOUGHT {t}T ALIEN ITEMS FOR {MarketDatabase.FormatCredits(cost * t)}.";
                }
                break;
            }
            case "glow":
                cmd.FuelTenths = cmd.MaxFuelTenths;
                v.LastResult = "THE HIVE'S FIELD WASHES OVER YOUR SHIP. YOUR TANKS ARE FULL - THE WARDENS ASK NOTHING.";
                break;
            case "lore":
                v.LastResult = v.Rng.Next(4) switch
                {
                    0 => "\"THE REAPERS FORGOT HOW TO LISTEN. THEY HEAR ONLY THEIR OWN SONG, AND CALL EVERYTHING ELSE NOISE.\"",
                    1 => "\"YOUR GALCOP CALLED US ALL INVADERS. MOST OF US WERE REFUGEES FROM THE REAPER HIVES.\"",
                    2 => "\"A HIVE IS NOT A NEST. IT IS A CHOIR. EVERY CELL HOLDS A VOICE.\"",
                    _ => "\"THE SEED SPIRES WERE MEANT TO GROW BRIDGES. THE REAPERS TURNED THEM INTO WEAPONS.\""
                };
                break;
            case "sellall":
            {
                long total = 0;
                var market = MarketDatabase.GenerateMarket(v.Sys, cmd.MarketFluctuation);
                for (int c = 0; c < cmd.CargoHold.Length && c < market.Length; c++)
                {
                    int n = cmd.CargoHold[c];
                    if (n <= 0) continue;
                    total += (long)(Math.Max(1, market[c].PriceTenths) * 0.8) * n;
                    cmd.CargoHold[c] = 0;
                }
                cmd.CashTenths += total;
                v.LastResult = $"THE CARAVAN BUYS EVERYTHING FOR {MarketDatabase.FormatCredits(total)}.";
                break;
            }
        }
    }

    private static string TaleFor(PoiKind k) => k switch
    {
        PoiKind.NoblePalace => "GILDED NONSENSE, BUT THEY PAY FOR GOOD MANNERS.",
        PoiKind.AbandonedHulk => "DEAD SHIP. PLENTY OF LOOT IF YOU WATCH YOUR AIR.",
        PoiKind.NomadBazaar => "BAZAAR FOLK. HAGGLE HARD OR THEY'LL SKIN YOU.",
        _ => "ANOTHER OLD FOOL LIKE ME. BEATS ME AT BONES."
    };

    private static string HulkLog(StarSystem s) => ((PointsOfInterest.Hash(s) >> 4) % 4) switch
    {
        0 => "\"DAY 41. THE DRIVE IS DEAD AND THE RESCUE BEACON IS ANSWERED ONLY BY STATIC. RATIONING AIR. THE CREW HAS STOPPED TALKING.\"",
        1 => "\"WE TOOK THE CARGO FROM A KRYLL WRECK. SINCE THEN THE LIGHTS FLICKER AND THE SCANNERS SHOW THINGS THAT AREN'T THERE.\"",
        2 => "\"MUTINY ON DECK THREE. I HAVE SEALED THE BRIDGE. IF ANYONE READS THIS - THE VAULT CODE IS IN THE MEDBAY.\"",
        _ => "\"PIRATES CRIPPLED US AND LEFT US TO DRIFT. THEY MISSED THE SEALED HOLD. GOOD LUCK TO WHOEVER FINDS IT.\""
    };

    // ───── Minigame actions (called by the interior screen) ─────

    public static void StartBones(PoiVisit v, CommanderState cmd, long stakeTenths)
    {
        v.ChoosingStake = false;
        stakeTenths = Math.Min(stakeTenths, cmd.CashTenths);
        if (stakeTenths <= 0) { v.LastResult = "YOU CAN'T AFFORD A STAKE."; return; }
        v.Bones = new BonesGame(stakeTenths, v.Rng);
        v.LastResult = "CLICK DICE TO HOLD THEM, THEN RE-ROLL ONCE - OR STAND.";
    }

    public static void StandBones(PoiVisit v, CommanderState cmd)
    {
        if (v.Bones == null || v.Bones.Done) return;
        long delta = v.Bones.Stand();
        cmd.CashTenths = Math.Max(0, cmd.CashTenths + delta);
        v.LastResult = v.Bones.Outcome switch
        {
            3 => $"TRIPLES! THE HERMIT SWEARS AND PAYS {MarketDatabase.FormatCredits(delta)}.",
            1 => $"YOU WIN {MarketDatabase.FormatCredits(delta)}. \"BEGINNER'S LUCK.\"",
            0 => "A TIE. STAKES RETURNED.",
            _ => $"THE HERMIT CACKLES AND POCKETS {MarketDatabase.FormatCredits(-delta)}."
        };
    }

    public static void FinishAudience(PoiVisit v, CommanderState cmd)
    {
        var a = v.Audience;
        if (a == null || !a.Done) return;
        int tier = Math.Clamp(cmd.StandingTier, 1, 5);
        if (a.Score >= 3)
        {
            long gift = 400L * tier * 10;
            cmd.CashTenths += gift;
            cmd.LegalScore = 0;
            v.LastResult = $"\"DELIGHTFUL!\" THE NOBLE GRANTS YOU {MarketDatabase.FormatCredits(gift)} AND A FULL ROYAL PARDON.";
            SetCooldown(cmd, v.Sys, "audience", 8);
        }
        else if (a.Score == 2)
        {
            long gift = 150L * tier * 10;
            cmd.CashTenths += gift;
            v.LastResult = $"\"ADEQUATE.\" A PURSE OF {MarketDatabase.FormatCredits(gift)} IS PRESSED INTO YOUR HAND.";
            SetCooldown(cmd, v.Sys, "audience", 8);
        }
        else
        {
            v.LastResult = "GUARDS ESCORT YOU OUT. YOU ARE NOT WELCOME AT COURT FOR A WHILE.";
            SetCooldown(cmd, v.Sys, "audience", 15);
        }
        v.Audience = null;
    }

    /// <summary>Banks what the crawl carried out (cargo space permitting) and closes the game.</summary>
    public static void FinishCrawl(PoiVisit v, CommanderState cmd)
    {
        var g = v.Crawl;
        if (g == null || !g.Done) return;
        int stored = 0, dumped = 0;
        for (int c = 0; c < g.LootTonnes.Length && c < cmd.CargoHold.Length; c++)
        {
            int n = g.LootTonnes[c];
            if (n <= 0) continue;
            int fit = Math.Min(n, cmd.FreeCargoTonnes);
            cmd.CargoHold[c] += fit;
            stored += fit;
            dumped += n - fit;
        }
        cmd.CashTenths += g.LootCreditsTenths;
        SetCooldown(cmd, v.Sys, "crawl", 12);
        v.LastResult = g.Lost
            ? "YOU MADE IT OUT ALIVE - WITH NOTHING."
            : $"SALVAGE STOWED: {stored}T{(dumped > 0 ? $" ({dumped}T LEFT BEHIND - HOLD FULL)" : "")}{(g.LootCreditsTenths > 0 ? $", {MarketDatabase.FormatCredits(g.LootCreditsTenths)}" : "")}.";
        v.Crawl = null;
    }

    /// <summary>Settles a finished Resonance game: credits per round, alien items for long songs.</summary>
    public static void FinishResonance(PoiVisit v, CommanderState cmd)
    {
        var g = v.Resonance;
        if (g == null || !g.Done) return;
        int tier = Math.Clamp(cmd.StandingTier, 1, 5);
        long gift = g.RoundsCleared * 80L * tier * 10;
        int alien = g.RoundsCleared >= 4 ? Math.Min(g.RoundsCleared - 2, cmd.FreeCargoTonnes) : 0;
        cmd.CashTenths += gift;
        cmd.CargoHold[16] += alien;
        SetCooldown(cmd, v.Sys, "resonance", 6);
        v.LastResult = g.RoundsCleared == 0
            ? "THE SONG FALTERS AT ONCE. THE WARDEN CLICKS KINDLY: \"AGAIN, ANOTHER TIME.\""
            : $"{g.RoundsCleared} VERSE{(g.RoundsCleared == 1 ? "" : "S")} SUNG{(g.RoundsCleared >= ResonanceGame.MaxRounds ? " - THE WHOLE CHORUS JOINS IN!" : "")}. GIFT: {MarketDatabase.FormatCredits(gift)}{(alien > 0 ? $" AND {alien}T ALIEN ITEMS" : "")}.";
        v.Resonance = null;
    }

    public static void HaggleOffer(PoiVisit v, CommanderState cmd, int item, float fraction)
    {
        var h = v.Haggle;
        if (h == null || item < 0 || item >= h.Items.Count) return;
        var it = h.Items[item];
        if (it.Sold || it.Refused) return;
        long offer = (long)(it.AskTenths * fraction);
        if (offer > cmd.CashTenths) { h.LastLine = "\"YOU DON'T HAVE THAT KIND OF MONEY, FRIEND.\""; return; }
        if (it.Tonnes > cmd.FreeCargoTonnes) { h.LastLine = "\"WHERE WILL YOU PUT IT? YOUR HOLD IS FULL!\""; return; }
        long paid = h.Offer(item, fraction);
        if (paid > 0)
        {
            cmd.CashTenths -= paid;
            cmd.CargoHold[it.Commodity] += it.Tonnes;
            v.LastResult = $"BOUGHT {it.Label} FOR {MarketDatabase.FormatCredits(paid)}.";
        }
    }
}
