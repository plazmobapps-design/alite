namespace Alite;

/// <summary>A generated cantina keeper: who is behind the bar tonight, what they look like, and how they talk.</summary>
public sealed class BartenderProfile
{
    public string Name { get; init; } = "";
    public string Species { get; init; } = "Human Colonials";   // full species string (drives the portrait)
    public bool IsFemale { get; init; }
    /// <summary>Gallery key for the generated portrait: "{race}_{personality}_{m|f}" or "thargoids_warden".</summary>
    public string PortraitKey { get; init; } = "";
    public string SpeciesLabel { get; init; } = "Human";        // singular, for display
    public string Personality { get; init; } = "";
    public string Appearance { get; init; } = "";
    public string Gesture { get; init; } = "";
    public string Backstory { get; init; } = "";
    public string SignatureDrink { get; init; } = "";
    public string Farewell { get; init; } = "";
    public int PortraitVariant { get; init; }
    public int ShiftIndex { get; init; }
    public int ShiftCount { get; init; }
    public bool IsOffworlder { get; init; }

    // Personality-specific greetings
    public string GreetClean { get; init; } = "";
    public string GreetOffender { get; init; } = "";
    public string GreetFugitive { get; init; } = "";
}

/// <summary>
/// Procedural bartender roster for every species in the galaxy. Each station keeps a small crew that works in
/// shifts (rotating as the commander makes hyperspace jumps), so returning to a port can mean a different face
/// behind the bar. Names follow each species' naming style; personality, looks, drink and backstory vary per keeper.
/// </summary>
public static class BartenderRoster
{
    private enum Kind { Human, Humanoid, Rodent, Frog, Lizard, Lobster, Bird, Feline, Insect, Thargoid }

    private static Kind KindOf(string species)
    {
        string s = species.ToLowerInvariant();
        if (s.Contains("kryll") || s.Contains("thargoid")) return Kind.Thargoid;
        if (s.Contains("humanoid")) return Kind.Humanoid;
        if (s.Contains("human")) return Kind.Human;
        if (s.Contains("rodent")) return Kind.Rodent;
        if (s.Contains("frog")) return Kind.Frog;
        if (s.Contains("lizard")) return Kind.Lizard;
        if (s.Contains("lobster")) return Kind.Lobster;
        if (s.Contains("bird")) return Kind.Bird;
        if (s.Contains("feline")) return Kind.Feline;
        if (s.Contains("insect")) return Kind.Insect;
        return Kind.Human;
    }

    private static readonly string[] OffworldSpecies =
    [
        "Human Colonials", "Small Furry Rodents", "Large Green Slimy Frogs", "Fierce Horned Lizards", "Large Blue Lobsters",
        "Small Yellow Birds", "Black Furry Felines", "Bug-Eyed Insects", "Bony Humanoids"
    ];

    // ───────────────────────────── names ─────────────────────────────

    private static string MakeName(Kind k, Random r, bool female) => k switch
    {
        Kind.Human => $"{(female ? Pick(r, ["Rosa", "Amara", "Yuki", "Priya", "Nadia", "Ingrid", "Leila", "Mei", "Sofia", "Zara", "Freya", "Imani"]) : Pick(r, ["Dmitri", "Jonas", "Tomas", "Elias", "Marcus", "Kofi", "Bastian", "Callum", "Rafael", "Hiro", "Anders", "Tariq"]))} " +
                      $"{Pick(r, ["Okafor", "Reyes", "Lindqvist", "Varga", "Tanaka", "Moreau", "Haddad", "Kowalski", "Byrne", "Achebe", "Novak", "Castellano"])}",
        Kind.Humanoid => Pick(r, ["Unit", "Archivist", "Custodian", "Steward"]) + " " +
                         $"{Pick(r, ["TALOS", "VENN", "ORRIX", "KAEL", "MIRA", "SOLACE", "DEX", "HALCYON", "IOTA", "CASSIUS"])}-{r.Next(2, 99)}",
        Kind.Rodent => $"{(female ? Pick(r, ["Tamsin", "Bramble", "Fennel", "Hazel", "Clover", "Pippa", "Nutmeg"]) : Pick(r, ["Nibs", "Pip", "Squeaks", "Whisk", "Crumb", "Tibbit", "Rook"]))} " +
                       $"{Pick(r, ["Whiskerton", "Quickpaw", "Burrowell", "Seedsworth", "Longtail", "Gnawley", "Tunnelby", "Hoardwell"])}",
        Kind.Frog => $"{(female ? Pick(r, ["Mother", "Sister", "Granny", "Auntie", "Madam"]) : Pick(r, ["Old", "Big", "Uncle", "Brother", "Grandpa"]))} " +
                     $"{Pick(r, ["Glub", "Rrrbit", "Mossback", "Plinth", "Bogwater", "Lilly", "Croak", "Murk", "Puddle", "Gloam"])}",
        Kind.Lizard => $"{Pick(r, ["Sss'kara", "Vesh", "Kh'ziss", "Ssolan", "Tirrak", "Zhess", "Ka'thiss", "Ossk", "Rhessa", "Ix'sal"])} " +
                       $"{Pick(r, ["of the Sunstone Clutch", "Coldblood", "Ninth-Hatched", "Dune-Walker", "Scale-Sworn", "the Patient"])}",
        Kind.Lobster => $"{(female ? Pick(r, ["Brine-Mother", "Deep-Sister", "Reef-Matron", "Shell-Elder"]) : Pick(r, ["Tide-Father", "Reef-Warden", "Deep-Brother", "Shell-Elder"]))} " +
                        $"{Pick(r, ["Kh'aal", "Ckrr'ush", "Thul", "Vosh'kk", "Mmrek", "Qa'lun", "Krrish", "Oolvash"])}",
        Kind.Bird => $"{Pick(r, ["Kree", "Tal", "Ssyrr", "Wren", "Corvo", "Lark", "Ikki", "Taraal", "Peep", "Shrike"])}-" +
                     $"{Pick(r, ["Tal", "Vee", "Ka", "Rill", "Oon", "Sha", "Kit", "Lio"])} {Pick(r, ["Highperch", "Of-the-Updraft", "Brightwing", "Stormcrest", "Seed-Keeper", "Far-Singer"])}",
        Kind.Feline => $"{(female ? Pick(r, ["Mira", "Sashka", "Nyx", "Velvet", "Cassia", "Sable", "Bastet"]) : Pick(r, ["Tobias", "Rajah", "Oren", "Mau", "Leo", "Kazimir", "Shere"]))} " +
                       $"{Pick(r, ["Velvetpaw", "Silvermane", "Nightwhisker", "Goldclaw", "Emberfur", "of Clan Saar", "Softstep", "Moonpelt"])}",
        Kind.Insect => $"{Pick(r, ["Kix", "Zzrit", "Tchk", "Vrrn", "Klik", "Ssaa", "Ttik", "Zzaar"])}-{r.Next(1, 40)} " +
                       $"{(female ? Pick(r, ["of the Amber Hive", "Brood-Matron", "of Brood Seven", "Queen's Steward", "Nectar-Keeper"]) : Pick(r, ["Drone-Steward", "of the Waxen Spire", "Hive-Host", "Swarm-Brother", "of Brood Seven"]))}",
        _ => Pick(r, ["The Listener", "Warden Echo", "Resonance-Who-Pours", "The Quiet Octagon"])
    };

    private static string SpeciesLabel(Kind k) => k switch
    {
        Kind.Human => "Human", Kind.Humanoid => "Humanoid", Kind.Rodent => "Rodent", Kind.Frog => "Frog",
        Kind.Lizard => "Lizard", Kind.Lobster => "Lobster", Kind.Bird => "Bird", Kind.Feline => "Feline",
        Kind.Insect => "Insect", _ => "Kryll Warden"
    };

    // ───────────────────────────── looks ─────────────────────────────

    private static string[] Features(Kind k) => k switch
    {
        Kind.Human => ["a laser-scarred forearm", "grey-streaked braids and a navy tattoo", "a cybernetic left eye that whirs when it focuses",
                       "an apron covered in burn marks", "a pilot's jacket three sizes too big", "gold teeth and a slow smile"],
        Kind.Humanoid => ["a porcelain face-plate with a painted smile", "six slender fingers that never spill a drop", "a chrome skull etched with trade routes",
                          "glowing sigils that pulse with each word", "a perfectly still posture", "a cracked visor patched with tape"],
        Kind.Rodent => ["twitching whiskers and a waistcoat full of pockets", "a notched ear and a gold earring", "spectacles perched on a long snout",
                        "cheek pouches stuffed with something", "a tail wrapped around the till", "a tiny stool to reach the counter"],
        Kind.Frog => ["a throat sac that glows faintly when it speaks", "glistening skin under a mist-sprayer", "enormous golden eyes",
                      "a lily-leaf hat", "webbed hands that grip four glasses at once", "warts it is clearly proud of"],
        Kind.Lizard => ["scales that shift colour with {his} mood", "a frill that flares at bad news", "a forked tongue that tastes your order before you say it",
                        "a heat-lamp collar humming around {his} neck", "one clouded eye from an old duel", "claws polished like obsidian"],
        Kind.Lobster => ["a water-filled helmet trailing bubbles", "one oversized claw used as a bottle opener", "antennae draped over the bar like a curtain",
                         "a shell carved with family sigils", "barnacles it refuses to scrape off", "eight legs and very good balance"],
        Kind.Bird => ["iridescent plumage that catches the bar lights", "a beak capped in silver", "a crest that rises when it laughs",
                      "talons wrapped around a perch behind the bar", "feathers dyed in the colours of {his} flock", "a voice like wind chimes"],
        Kind.Feline => ["a long tail that sweeps the counter clean", "ears pierced with tiny rings", "eyes that glow in the dim light",
                        "a mane braided with credit chips", "a purr you feel through the bar top", "a torn ear and an unbothered stare"],
        Kind.Insect => ["mandibles that click out a rhythm", "compound eyes reflecting a hundred tiny you's", "four arms working four taps at once",
                        "wings folded under a bartender's vest", "antennae that twitch toward the door", "a carapace polished to amber"],
        _ => ["an octagonal hull-shell humming at the edge of hearing", "a single green light that pulses as it listens",
              "manipulators that pour with eerie precision", "a voice that arrives slightly before the words"]
    };

    private static string[] Gestures(Kind k) => k switch
    {
        Kind.Human => ["wipes a glass that was already clean", "leans on the bar with both elbows", "flips a credit chip across {his} knuckles"],
        Kind.Humanoid => ["inclines {his} head precisely fifteen degrees", "scans you with a soft blue light", "folds {his} hands with mechanical grace"],
        Kind.Rodent => ["whiskers twitch as it sniffs your cargo manifest", "counts the till twice before looking up", "nibbles the edge of a bar napkin"],
        Kind.Frog => ["throat sac swells with a low croak", "blinks one golden eye, then the other", "dabs {his} skin with a damp towel"],
        Kind.Lizard => ["tastes the air with a flick of {his} tongue", "frill rises, then settles", "taps a claw slowly on the counter"],
        Kind.Lobster => ["clacks {his} claws in greeting", "gurgles through {his} breathing mask", "waves both antennae in slow circles"],
        Kind.Bird => ["clicks {his} beak twice - a sign of welcome", "cocks {his} head, one bright eye fixed on you", "ruffles {his} feathers and settles"],
        Kind.Feline => ["flicks {his} tail lazily", "stretches across the bar with a yawn", "ears swivel toward you before it speaks"],
        Kind.Insect => ["mandibles click in rapid greeting", "translator box crackles into life", "antennae sweep toward your credit chip"],
        _ => ["the green light pulses twice", "a low harmonic hum fills the booth", "the hull-shell turns slowly to face you"]
    };

    private static string[] Drinks(Kind k) => k switch
    {
        Kind.Human => ["Labe Sunrise", "Old Navy Rum (synthetic, mostly)", "Drifter Pilot's Black Coffee", "Ryedkuat Rotgut"],
        Kind.Humanoid => ["Distilled Coolant Spritz", "Ionised Silver Tonic", "Binary Sour (two layers, never mixed)", "Archive Vintage No. 7"],
        Kind.Rodent => ["Fermented Seedwine", "Cheese-Brandy Fizz", "Burrow Bitters", "Hoarder's Reserve"],
        Kind.Frog => ["Swamp Moss Mead", "Bog Lily Cordial", "Tadpole Tea (no tadpoles, allegedly)", "Rain-Season Ale"],
        Kind.Lizard => ["Sunstone Mezcal", "Hot Sand Toddy", "Venom-Mint Julep", "Basking Gin"],
        Kind.Lobster => ["Brine Bloom", "Deep Trench Stout", "Coral Reef Nectar", "Kelp & Tonic"],
        Kind.Bird => ["Nectar Sky-Wine", "Updraft Fizz", "Seed Liqueur", "Cloudberry Cordial"],
        Kind.Feline => ["Cream Nebula", "Catnip Absinthe", "Midnight Milk Punch", "Velvet Claw"],
        Kind.Insect => ["Royal Jelly Shot", "Amber Hive Mead", "Pollen Spritz", "Nectar of the Queen (do not ask)"],
        _ => ["Witchspace Static (served in a vacuum flask)", "Resonance Tea", "Something green that hums"]
    };

    // ───────────────────────────── personalities ─────────────────────────────

    private sealed record Persona(string Name, string Clean, string Offender, string Fugitive, string Farewell, string[] Backstories);

    /// <summary>Portrait file keys, in the same order as <see cref="Personas"/>.</summary>
    public static readonly string[] PersonaKeys = ["veteran", "gossip", "paranoid", "philosopher", "pirate", "navy", "merchant", "romantic"];

    private static readonly Persona[] Personas =
    [
        new("Gruff Veteran",
            "Sit. Drink. Don't touch the jukebox, Commander {name}.",
            "Seen worse than you come through that airlock, {name}. Pay up front.",
            "You've got a price on your head, {name}. Drink fast and use the back exit.",
            "Fly straight. Or don't. Just don't die owing me.",
            ["flew Marshals for GalCop until a Kryll took the ship and two fingers", "survived the Ryedkuat Siege and won't talk about it", "ran convoy escort for twenty years and kept the logbooks"]),
        new("Cheerful Gossip",
            "Commander {name}! Oh, have I got stories for you tonight!",
            "Ooh, a little trouble with the law, {name}? Don't worry, everyone in here has a past!",
            "Psst, {name} - three customs officers asked about you. I said you look nothing like your poster!",
            "Come back soon - and bring me news from the lanes!",
            ["knows the name of every pilot who ever docked here", "runs an unofficial betting pool on pirate raids", "used to read the news on station radio"]),
        new("Paranoid Lookout",
            "Close the hatch behind you, {name}. Who followed you in?",
            "Your transponder's flagged, {name}. Sit facing the door.",
            "They're watching, {name}. Scanners, informants, the walls. Drink and go.",
            "Check your hull for trackers before you jump.",
            ["swears the station AI listens to every conversation", "keeps a loaded laser pistol under the tap", "was once a Section Omega informant - or so it hints"]),
        new("Wandering Philosopher",
            "Ah, {name}. Every pilot who docks here is searching for something. What is it tonight?",
            "Law is just the shape a society draws around its fears, {name}. Sit.",
            "To be hunted is to be remembered, {name}. A drink, for the road ahead?",
            "The stars do not care, Commander. That is their kindness.",
            ["spent a decade staring into witchspace from a broken escape pod", "writes poems on the back of cargo manifests", "claims to have met a Kryll that could sing"]),
        new("Retired Pirate",
            "Heh. Another young Drifter jockey. Welcome aboard, {name}.",
            "Bit of a rogue, are we, {name}? Reminds me of me, back in the day.",
            "A fugitive! Now there's a proper customer, {name}. First one's on the house.",
            "Keep your shields up and your cargo bay locked.",
            ["raided Colossus convoys under the name Red Maren", "lost a Bison, a fortune and a leg in that order", "still has a bounty in Galaxy 3 - a small one"]),
        new("Ex-Navy Officer",
            "At ease, Commander {name}. Galley's open, drinks are cold.",
            "Your record's a disgrace, {name}. But credits are credits.",
            "I should report you, {name}. I won't. I've seen what GalCop does to pilots.",
            "Dismissed, Commander. Fly safe.",
            ["commanded a Union Corvette before a court-martial", "trained half the pilots in this sector", "keeps a framed medal behind the bar and won't say what for"]),
        new("Shrewd Merchant",
            "Commander {name}. Thirsty, or here for business?",
            "A tarnished record lowers prices for a lot of things, {name}. Not drinks, though.",
            "Fugitives tip well, {name}. Make sure you're no exception.",
            "Buy low, sell high, tip your bartender.",
            ["owns a share in half the cargo holds on this station", "made a fortune in computers before the market crashed", "keeps every customer's trade history in a little black ledger"]),
        new("Hopeless Romantic",
            "Welcome, {name}! Every pilot's story is a love story, you know.",
            "Running from the law, {name}? How dashing. How tragic.",
            "A fugitive among the stars! Oh, {name}, I could write songs about you.",
            "May you find what your heart is chasing out there.",
            ["is still waiting for a courier pilot who promised to come back", "plays an old synth-harp when the bar is empty", "officiates spacer weddings in the back booth"])
    ];

    // ───────────────────────────── generation ─────────────────────────────

    /// <summary>
    /// The keeper on duty at this system's cantina. The station crew (2-3 keepers) is fixed per system; who is on
    /// shift advances with every two hyperspace jumps the commander makes.
    /// </summary>
    public static BartenderProfile ForStation(StarSystem sys, int galaxy, int jumpsMade)
    {
        int crewSeed = Hash(sys.Index, galaxy, sys.Seed0, sys.Seed1);
        int crewSize = 2 + (crewSeed & 1) + (sys.DisplayTechLevel >= 10 ? 1 : 0);
        int shift = (jumpsMade / 2 + (crewSeed >> 3)) % crewSize;
        return Generate(sys, Hash(crewSeed, shift * 7919, 17, 3), shift, crewSize);
    }

    /// <summary>Deterministic keeper for a given seed (used for station crews and tests).</summary>
    public static BartenderProfile Generate(StarSystem sys, int seed, int shift = 0, int shiftCount = 1)
    {
        var r = new Random(seed);
        string species = sys.Species;
        bool cosmopolitan = sys.DisplayTechLevel >= 9 || sys.Government >= 6 || sys.Government == 0;
        bool offworld = cosmopolitan && r.Next(100) < 28;
        if (offworld) species = OffworldSpecies[r.Next(OffworldSpecies.Length)];
        Kind k = KindOf(species);

        int personaIndex = r.Next(Personas.Length);
        var persona = Personas[personaIndex];
        bool female = r.Next(2) == 0;
        string feature = Pick(r, Features(k)).Replace("{his}", female ? "her" : "his");
        string traits = TraitPrefix(species);
        string label = SpeciesLabel(k);
        string appearance = traits.Length > 0
            ? $"A {traits.ToLowerInvariant()} {(female ? "female" : "male")} {label.ToLowerInvariant()} with {feature}."
            : k == Kind.Human ? $"A {(female ? "woman" : "man")} with {feature}." : $"A {(female ? "female" : "male")} {label.ToLowerInvariant()} with {feature}.";
        if (offworld) appearance += $" Not from {Cap(sys.Name)} - and proud of it.";

        string drink = Pick(r, Drinks(k));
        if (r.Next(3) == 0) drink = $"{Cap(sys.Name)} {Pick(r, ["Special", "Sling", "Reserve", "Smash", "Fizz"])}";

        return new BartenderProfile
        {
            Name = MakeName(k, r, female),
            Species = species,
            IsFemale = female,
            PortraitKey = $"{AssetGallery.ResolveRaceKey(species)}_{PersonaKeys[personaIndex]}_{(female ? "f" : "m")}",
            SpeciesLabel = label,
            Personality = persona.Name,
            Appearance = appearance,
            Gesture = Pick(r, Gestures(k)).Replace("{his}", female ? "her" : "his"),
            Backstory = $"Behind the bar they say {(female ? "she" : "he")} {Pick(r, persona.Backstories)}.",
            SignatureDrink = drink,
            Farewell = persona.Farewell,
            GreetClean = persona.Clean,
            GreetOffender = persona.Offender,
            GreetFugitive = persona.Fugitive,
            PortraitVariant = r.Next(1000),
            ShiftIndex = shift,
            ShiftCount = shiftCount,
            IsOffworlder = offworld
        };
    }

    /// <summary>Peaceful post-Bridge galaxy: now and then a Thargoid Warden keeps bar in lawless space.</summary>
    public static BartenderProfile WardenKeeper(StarSystem sys, int seed)
    {
        var r = new Random(seed);
        var persona = Personas[3];
        return new BartenderProfile
        {
            Name = MakeName(Kind.Thargoid, r, false),
            Species = "Kryll",
            PortraitKey = "thargoids_warden",
            SpeciesLabel = SpeciesLabel(Kind.Thargoid),
            Personality = "Witchspace Envoy",
            Appearance = $"A Kryll Warden with {Pick(r, Features(Kind.Thargoid))}. The regulars have stopped staring.",
            Gesture = Pick(r, Gestures(Kind.Thargoid)).Replace("{his}", "its"),
            Backstory = "Since the Witchspace Peace, a few Wardens learned that humans speak most freely over a drink.",
            SignatureDrink = Pick(r, Drinks(Kind.Thargoid)),
            Farewell = "The Seed remembers you, Commander.",
            GreetClean = "You carry the Harmonic Core, {name}. Sit. We have been expecting you.",
            GreetOffender = "Human law is a strange current, {name}. Here, it does not reach.",
            GreetFugitive = "They hunt you, {name}. We were hunted too. Drink.",
            PortraitVariant = r.Next(1000)
        };
    }

    // ───────────────────────────── helpers ─────────────────────────────

    /// <summary>Species adjectives without the noun: "Large Green Slimy Frogs" -> "Large Green Slimy".</summary>
    private static string TraitPrefix(string species)
    {
        if (species.StartsWith("Human", StringComparison.OrdinalIgnoreCase)) return "";
        int lastSpace = species.LastIndexOf(' ');
        return lastSpace > 0 ? species[..lastSpace] : "";
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    private static T Pick<T>(Random r, T[] arr) => arr[r.Next(arr.Length)];

    private static int Hash(int a, int b, int c, int d)
    {
        unchecked
        {
            uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791) ^ (uint)(d * 2654435761u);
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return (int)(h & 0x7FFFFFFF);
        }
    }
}
