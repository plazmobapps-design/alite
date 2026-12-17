namespace Alite;

public sealed class StarSystem
{
    public int Index { get; init; }
    public string Name { get; init; } = "";
    public byte X { get; init; }
    public byte Y { get; init; }
    public byte Economy { get; init; }     // 0..7
    public byte Government { get; init; }  // 0..7
    public byte TechLevel { get; init; }   // 0..14 (displayed as +1)
    public byte Population { get; init; }  // tenths of a billion
    public uint Productivity { get; init; }
    public ushort RadiusKm { get; init; }
    public string Species { get; init; } = "";
    public string Description { get; init; } = "";

    public ushort Seed0 { get; init; }
    public ushort Seed1 { get; init; }
    public ushort Seed2 { get; init; }

    public int DisplayTechLevel => TechLevel + 1;

    public string EconomyName => Economy switch
    {
        0 => "Rich Industrial",
        1 => "Average Industrial",
        2 => "Poor Industrial",
        3 => "Mainly Industrial",
        4 => "Mainly Agricultural",
        5 => "Rich Agricultural",
        6 => "Average Agricultural",
        7 => "Poor Agricultural",
        _ => "Unknown"
    };

    public string GovernmentName => Government switch
    {
        0 => "Anarchy",
        1 => "Feudal",
        2 => "Multi-Government",
        3 => "Dictatorship",
        4 => "Communist",
        5 => "Confederacy",
        6 => "Democracy",
        7 => "Corporate State",
        _ => "Unknown"
    };

    public static double DistanceLightYears(StarSystem a, StarSystem b)
    {
        int dx = a.X - b.X;
        int dy = (a.Y - b.Y) / 2;
        int dist = (int)Math.Sqrt(dx * dx + dy * dy);
        return dist * 0.4;
    }
}

/// <summary>
/// 8-galaxy procedural universe generator. It follows the seed logic of the original Elite (TT24, TT54, GHYP)
/// but Alite uses its own name digram table, so every system gets a similar-sounding new name (Lave -> Labe).
/// </summary>
public static class GalaxyGenerator
{
    private const string Digrams = "..LIXAGAZOKEVISAUZESARMAYNDIREA.ERATEMBERALABETYEDURKUANTAISRYON";

    // Authentic Elite "goat soup" planet descriptions (Bell & Braben). Row N is selected by token 0x81 + N;
    // each token picks one of five options. Special tokens: 0xB0 = planet name, 0xB1 = planet name + "-ian",
    // 0xB2 = random alien word.
    private static readonly string[][] GoatSoup =
    [
        ["fabled", "notable", "well known", "famous", "noted"],                                       // 81
        ["very", "mildly", "most", "reasonably", ""],                                                  // 82
        ["ancient", "\x95", "great", "vast", "pink"],                                                   // 83
        ["\x9E \x9D plantations", "mountains", "\x9C", "\x94 forests", "oceans"],                      // 84
        ["shyness", "silliness", "mating traditions", "loathing of \x86", "love for \x86"],           // 85
        ["food blenders", "tourists", "poetry", "discos", "\x8E"],                                     // 86
        ["talking tree", "crab", "bat", "lobst", "\xB2"],                                              // 87
        ["beset", "plagued", "ravaged", "cursed", "scourged"],                                         // 88
        ["\x96 civil war", "\x9B \x98 \x99s", "a \x9B disease", "\x96 earthquakes", "\x96 solar activity"], // 89
        ["its \x83 \x84", "the \xB1 \x98 \x99", "its inhabitants' \x9A \x85", "\xA1", "its \x8D \x8E"], // 8A
        ["juice", "brandy", "water", "brew", "gargle blasters"],                                       // 8B
        ["\xB2", "\xB1 \x99", "\xB1 \xB2", "\xB1 \x9B", "\x9B \xB2"],                                   // 8C
        ["fabulous", "exotic", "hoopy", "unusual", "exciting"],                                        // 8D
        ["cuisine", "night life", "casinos", "sit coms", " \xA1 "],                                    // 8E
        ["\xB0", "The planet \xB0", "The world \xB0", "This planet", "This world"],                    // 8F
        ["n unremarkable", " boring", " dull", " tedious", " revolting"],                              // 90
        ["planet", "world", "place", "little planet", "dump"],                                         // 91
        ["wasp", "moth", "grub", "ant", "\xB2"],                                                       // 92
        ["poet", "arts graduate", "yak", "snail", "slug"],                                             // 93
        ["tropical", "dense", "rain", "impenetrable", "exuberant"],                                    // 94
        ["funny", "weird", "unusual", "strange", "peculiar"],                                          // 95
        ["frequent", "occasional", "unpredictable", "dreadful", "deadly"],                             // 96
        ["\x82 \x81 for \x8A", "\x82 \x81 for \x8A and \x8A", "\x88 by \x89", "\x82 \x81 for \x8A but \x88 by \x89", "a\x90 \x91"], // 97
        ["\x9B", "mountain", "edible", "tree", "spotted"],                                             // 98
        ["\x9F", "\xA0", "\x87oid", "\x93", "\x92"],                                                   // 99
        ["ancient", "exceptional", "eccentric", "ingrained", "\x95"],                                  // 9A
        ["killer", "deadly", "evil", "lethal", "vicious"],                                             // 9B
        ["parking meters", "dust clouds", "ice bergs", "rock formations", "volcanoes"],                // 9C
        ["plant", "tulip", "banana", "corn", "\xB2weed"],                                              // 9D
        ["\xB2", "\xB1 \xB2", "\xB1 \x9B", "inhabitant", "\xB1 \xB2"],                                  // 9E
        ["shrew", "beast", "bison", "snake", "wolf"],                                                  // 9F
        ["leopard", "cat", "monkey", "goat", "fish"],                                                  // A0
        ["\x8C \x8B", "\xB1 \x9F \xA2", "its \x8D \xA0 \xA2", "\xA3 \xA4", "\x8C \x8B"],               // A1
        ["meat", "cutlet", "steak", "burgers", "soup"],                                                // A2
        ["ice", "mud", "Zero-G", "vacuum", "\xB1 ultra"],                                              // A3
        ["hockey", "cricket", "karate", "polo", "tennis"]                                              // A4
    ];

    private const string GoatPairs = "ABOUSEITILETSTONLONUTHNOALLIXAGAZOKEVISAUZESARMAYNDIREA.ERATEMBERALABETYEDURKUANTAISRYON";

    public static (ushort s0, ushort s1, ushort s2) GetGalaxyStartSeed(int galaxyNumber)
    {
        ushort s0 = 0x5A4A;
        ushort s1 = 0x0248;
        ushort s2 = 0xB753;

        int g = ((galaxyNumber % 8) + 8) % 8;
        for (int i = 0; i < g; i++)
        {
            s0 = RotateSeedBytesLeft(s0);
            s1 = RotateSeedBytesLeft(s1);
            s2 = RotateSeedBytesLeft(s2);
        }
        return (s0, s1, s2);
    }

    private static ushort RotateSeedBytesLeft(ushort val)
    {
        byte lo = (byte)(val & 0xFF);
        byte hi = (byte)(val >> 8);
        lo = (byte)((lo << 1) | (lo >> 7));
        hi = (byte)((hi << 1) | (hi >> 7));
        return (ushort)(lo | (hi << 8));
    }

    public static void Twist(ref ushort s0, ref ushort s1, ref ushort s2)
    {
        ushort tmp = (ushort)(s0 + s1);
        s0 = s1;
        s1 = s2;
        s2 = (ushort)(tmp + s1);
    }

    public static StarSystem[] GenerateGalaxy(int galaxyNumber)
    {
        var (s0, s1, s2) = GetGalaxyStartSeed(galaxyNumber);
        var systems = new StarSystem[256];

        for (int i = 0; i < 256; i++)
        {
            systems[i] = BuildSystem(i, s0, s1, s2);
            for (int t = 0; t < 4; t++)
                Twist(ref s0, ref s1, ref s2);
        }

        return systems;
    }

    private static StarSystem BuildSystem(int index, ushort origS0, ushort origS1, ushort origS2)
    {
        ushort a = origS0, b = origS1, c = origS2;

        byte x = (byte)(b >> 8);
        byte y = (byte)(a >> 8);

        byte economy = (byte)((a >> 8) & 7);
        byte government = (byte)(((b & 0xFF) >> 3) & 7);
        if (government <= 1)
            economy |= 2;

        byte techLevel = (byte)((economy ^ 7) + ((b >> 8) & 3) + ((government + 1) / 2));
        byte population = (byte)(techLevel * 4 + economy + government + 1);
        uint productivity = (uint)(((economy ^ 7) + 3) * (government + 4) * population * 8);
        ushort radiusKm = (ushort)((((c >> 8) & 0x0F) + 11) * 256 + x);

        bool longName = (a & 0x40) != 0;
        int pairsCount = longName ? 4 : 3;
        var nameChars = new List<char>(8);

        for (int p = 0; p < pairsCount; p++)
        {
            int d = (c >> 8) & 31;
            if (d > 0)
            {
                char c1 = Digrams[d * 2];
                char c2 = Digrams[d * 2 + 1];
                if (c1 != '.') nameChars.Add(c1);
                if (c2 != '.') nameChars.Add(c2);
            }
            Twist(ref a, ref b, ref c);
        }

        string name = nameChars.Count > 0 ? new string(nameChars.ToArray()) : "UNKNOWN";
        string species = BuildSpecies(origS1, origS2);
        string description = BuildDescription(name, origS0, origS1, origS2);

        return new StarSystem
        {
            Index = index,
            Name = name,
            X = x,
            Y = y,
            Economy = economy,
            Government = government,
            TechLevel = techLevel,
            Population = population,
            Productivity = productivity,
            RadiusKm = radiusKm,
            Species = species,
            Description = description,
            Seed0 = origS0,
            Seed1 = origS1,
            Seed2 = origS2
        };
    }

    private static string BuildSpecies(ushort s1, ushort s2)
    {
        if ((s2 & 0x80) == 0)
            return "Human Colonials";

        string[] adj1 = ["Large", "Fierce", "Small"];
        string[] adj2 = ["Green", "Red", "Yellow", "Blue", "Black", "Harmless"];
        string[] adj3 = ["Slimy", "Bug-Eyed", "Horned", "Bony", "Fat", "Furry"];
        string[] nouns = ["Rodents", "Frogs", "Lizards", "Lobsters", "Birds", "Humanoids", "Felines", "Insects"];

        int i1 = (s2 >> 10) & 7;
        int i2 = (s2 >> 13) & 7;
        int i3 = ((s2 >> 8) ^ (s1 >> 8)) & 7;
        int i4 = (i3 + ((s2 >> 8) & 3)) & 7;

        var parts = new List<string>(4);
        if (i1 < adj1.Length) parts.Add(adj1[i1]);
        if (i2 < adj2.Length) parts.Add(adj2[i2]);
        if (i3 < adj3.Length) parts.Add(adj3[i3]);
        parts.Add(nouns[i4]);

        return string.Join(' ', parts);
    }

    private static string BuildDescription(string systemName, ushort s0, ushort s1, ushort s2)
    {
        // Goat-soup RNG seeded from seed words 1 and 2, exactly as in the original game
        int ra = s1 & 0xFF, rb = s1 >> 8, rc = s2 & 0xFF, rd = s2 >> 8;
        int Rnd()
        {
            int x = (ra * 2) & 0xFF;
            int a = x + rc;
            if (ra > 127) a++;
            ra = a & 0xFF;
            rc = x;
            a /= 256;
            x = rb;
            a = (a + x + rd) & 0xFF;
            rb = a;
            rd = x;
            return a;
        }

        string name = Capitalize(systemName);
        string Ian()
        {
            string n = name;
            if (n.Length > 1 && (n[^1] == 'e' || n[^1] == 'i')) n = n[..^1];
            return n + "ian";
        }

        var sb = new System.Text.StringBuilder();
        void Expand(string s, int depth)
        {
            if (depth > 12) return;
            foreach (char ch in s)
            {
                int c = ch;
                if (c < 0x80) { sb.Append(ch); continue; }
                if (c == 0xB0) { sb.Append(name); continue; }
                if (c == 0xB1) { sb.Append(Ian()); continue; }
                if (c == 0xB2)
                {
                    int len = Rnd() & 3;
                    for (int i = 0; i <= len; i++)
                    {
                        int x = Rnd() & 0x3E;
                        char p0 = GoatPairs[x], p1 = GoatPairs[x + 1];
                        if (p0 != '.') sb.Append(i == 0 ? p0 : char.ToLowerInvariant(p0));
                        if (p1 != '.') sb.Append(char.ToLowerInvariant(p1));
                    }
                    continue;
                }
                int row = c - 0x81;
                if (row < 0 || row >= GoatSoup.Length) continue;
                int r = Rnd();
                int option = (r >= 0x33 ? 1 : 0) + (r >= 0x66 ? 1 : 0) + (r >= 0x99 ? 1 : 0) + (r >= 0xCC ? 1 : 0);
                Expand(GoatSoup[row][option], depth + 1);
            }
        }

        Expand("\x8F is \x97.", 0);
        string raw = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        raw = raw.Replace(" .", ".");
        return raw.Length > 0 ? char.ToUpperInvariant(raw[0]) + raw[1..] : "";
    }

    private static string Capitalize(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        return char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    }
}
