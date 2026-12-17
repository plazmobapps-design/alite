namespace Alite;

/// <summary>
/// Pure-fun chatter: jokes, rumours that may or may not be true, and the galaxy's least reliable news feed.
/// Lines cycle per commander so the same one doesn't come up twice in a row. {sys} = current system,
/// {name} = commander, {other} = another system name.
/// </summary>
public static class Banter
{
    public static readonly string[] Jokes =
    [
        "How many Kryll does it take to change a light bulb? None. They just wait in witchspace until you do it wrong.",
        "A Drifter pilot walks into a bar. The bar wins. Docking computers were invented the next day.",
        "Why don't Lobsters share their cargo? Because they're shellfish. ...I'll see myself out.",
        "What's the difference between a Bison and a brick? The brick has better roll rate.",
        "My cousin bought a Trumble 'just to keep the hold company'. He now owns four thousand of them and no food.",
        "GalCop says crime is down forty percent. The other sixty percent were too busy to answer the survey.",
        "Why did the Colossus captain fail the exam? She kept docking at the planet.",
        "A Frog, a Bird and a Feline walk into a station. The Feline eats the Bird, the Frog files a complaint. Classic Tuesday.",
        "I asked a Humanoid if it dreams of electric sheep. It said only on weekends, and they're tax-deductible.",
        "Why do Insect pilots make great traders? They always know which way the market's going to buzz.",
        "What do you call a pirate with a full hold? A merchant with a story.",
        "The Labe Sunrise is named after the drink, not the other way round. Ask anyone. Well, don't.",
        "Station AI told me my landing was 'statistically survivable'. I've framed it.",
        "Why did the Marshal pilot bring a ladder? He heard the fines were going up.",
        "I tried to sell ice to a Frog world. They used it to make cocktails and then invoiced ME for the umbrellas.",
        "A Rodent told me he hoards credits 'for winter'. I said there's no winter in space. He said: exactly. Infinite hoarding season.",
        "What's a Kryll's favourite music? Anything with a lot of static. And a drop. Into witchspace.",
        "Knock knock. Who's there? GalCop. GalCop who? GalCop, you're under arrest for this joke.",
        "My last escort contract paid in exposure. I was exposed to three missiles and a lawsuit.",
        "Why do Lizards love hyperspace? It's the only place warm enough for their opinions.",
        "Never play cards with a Bird. Not because they cheat - because they keep stealing the shiny ones.",
        "The galaxy's most dangerous weapon isn't the military laser. It's a docking queue at rush hour.",
        "I named my Drifter 'Insurance'. Now every time I crash, I get to say I've got Insurance.",
        "Why don't Felines fly Beetles? They prefer ships they can knock off a shelf.",
        "How do you know a pilot has a Stiletto? Don't worry. They'll tell you.",
        "What's the fastest thing in the galaxy? A pilot leaving the bar when the tab arrives.",
        "I bought a used Drifter. The seller said it had one careful owner. He didn't say the other nine were reckless.",
        "Why did the Kryll cross witchspace? To get to the other side. Then it got lost. Witchspace has no sides.",
        "A Bison walks into a docking bay. Most of it, anyway.",
        "My navigation computer has two settings: 'almost there' and 'where are we?'",
        "Why are Frog pilots so calm? Nothing ruffles them. They don't have feathers.",
        "I asked GalCop for directions. They gave me a fine for asking.",
        "How do Rodents settle arguments? Whoever has the most cheese in their cheeks wins.",
        "What did the asteroid say to the miner? 'Leave me alone, I'm going through a rough patch.'",
        "I tried speed-dating at the station. Every pilot left at hyperspace speed.",
        "Why don't Birds fly Boas? Too much legroom, not enough perch.",
        "My ex said I loved my ship more than her. I said that's not fair - I also love my fuel scoop.",
        "Doctor says I have space-anxiety. I said that's just the coffee. He said he's a bartender. Long night.",
        "What's a Lobster's favourite planet? Any one with a decent butter supply. They don't like to talk about it.",
        "Why did the Humanoid get kicked out of the casino? It kept counting cards. And chairs. And people. Very thorough.",
        "I told my Drifter a joke once. The shields went down from laughing. Never again.",
        "What do Insects call a traffic jam? A Tuesday hive meeting.",
        "Why did the trader carry a ladder into the market? Prices were going up.",
        "The Feline at the end of the bar has been asleep for six hours. Highest-paid patron I've got.",
        "I asked a Lizard how old he was. He said 'warm'. I'll never understand them.",
        "My hyperdrive makes a funny noise. It sounds like 'please service me'.",
        "What's worse than finding a Trumble in your cargo hold? Finding its family reunion.",
        "A pirate, a smuggler and a GalCop officer walk into a bar. Only one of them pays. Guess which. Wrong - it was the bar.",
        "Why do Kryll never win at hide and seek? They always show up on the scanner in octagons.",
        "The station gym has a new machine. It simulates docking. Nobody has survived it yet."
    ];

    public static readonly string[] Rumours =
    [
        "They say there's a Kryll on {other} who runs a perfectly legal flower shop. Nobody buys anything. Everybody's too polite to leave.",
        "Word is the Labe station cat has been promoted to Deputy Harbourmaster. It still won't approve my docking slot.",
        "Somebody's been painting moustaches on the Lattice station lights over {other}. GalCop calls it 'art terrorism'.",
        "A Lobster in {other} claims she invented the hyperdrive. She also claims she invented Tuesdays.",
        "I heard a trader got rich selling 'genuine Witchspace Air' in jars. They're empty. That's the point.",
        "There's a rumour that the Colossus isn't a ship at all - just three Bisons in a trench coat.",
        "Apparently the planet {other} has a law against whistling on a Thursday. Nobody remembers why, so they enforce it extra hard.",
        "A pilot swore she saw a space whale wearing a GalCop transponder. Probably on contract.",
        "They say the Alite combat rating was designed by a Feline who just wanted a nap between tests.",
        "Someone's running a betting ring on how long new pilots take to dock. The current record is four days.",
        "Heard a Frog duchess in {other} keeps a pet asteroid. Walks it on a tractor beam every morning.",
        "Pirates near {other} have unionised. Rates are up, but the dental plan is excellent.",
        "The Navy denies the existence of the 'Golden Drifter'. Which, of course, is what they'd say.",
        "Supposedly a whole Insect hive moved to {other} because they liked the 'acoustics' of the asteroid belt.",
        "A rich Humanoid bought every jukebox on this station and set them all to the same song. Some say it's still playing. In the walls.",
        "Rumour has it you can hear music if you scoop fuel from a blue star. It's mostly jazz.",
        "There's a smuggler who only carries rubber ducks. Nobody knows why. He's never been caught. Respect.",
        "They say a Bird captain navigates purely by humming. She's never been late. She's never been on key, either.",
        "Somebody saw a Kryll at the Market buying Food. Just one crate. Looked at it for an hour. Put it back.",
        "Heard GalCop installed a suggestion box on the station. It's guarded by two Marshals.",
        "Somewhere in {other} there's a restaurant at the end of the docking bay that only serves soup. The soup is apparently life-changing.",
        "Apparently a pilot tried to pay his fine in Trumbles. GalCop accepted. GalCop regrets it.",
        "Someone on {sys} keeps sending love letters to the station AI. It has started writing back.",
        "They say the oldest Drifter still flying is held together entirely by stickers and stubbornness.",
        "A Rodent trader claims to have a map to the lost Galaxy 9. It's a napkin. With a cheese stain on it.",
        "There's a pilot on {other} who claims he's been to every system. He has a scrapbook. Every page is a picture of the same bar.",
        "Somebody keeps leaving tiny hats on the canisters floating around {other}. Customs is baffled.",
        "Word is the Lattice stations are getting a new feature: a second entrance. Old pilots are furious.",
        "A Bird choir in {other} sang so well a Kryll stopped attacking to listen. Then it requested an encore. Then it attacked.",
        "Rumour says there's a secret menu at this bar. You have to ask for it in Lobster.",
        "Apparently {other} has a statue of a pilot who docked perfectly on her first try. It's very small. Nobody believes it.",
        "They say a Rodent smuggler has a hidden compartment in his hidden compartment.",
        "I heard the GalCop academy failed its own inspection. They fined themselves. Twice.",
        "Somebody tried to sell me a map to 'the edge of the galaxy'. It was a picture of a ruler.",
        "A Feline in {other} has been elected mayor three times. Nobody remembers voting. Nobody dares ask.",
        "There's a ghost ship near {other} that only appears to pilots who haven't paid their bar tab. Pay your tab.",
        "Word is the Navy uses Trumbles to test new weapons. The Trumbles are winning.",
        "A Frog on {other} opened a spa in a gas giant. The reviews are great. The survivors are fewer.",
        "Supposedly someone found a Kryll's diary. Every entry just says 'hmmm'.",
        "Heard a merchant got stuck in a docking queue for so long he started a small business in it.",
        "Rumour has it the Labe station AI is writing a novel. It's 900 pages about docking procedure. Critics say 'gripping'.",
        "There's a pilot in {other} who names every asteroid she shoots. She's on number four thousand. They all have backstories.",
        "Somebody's been smuggling music into {other}. It's illegal there on Wednesdays. Only on Wednesdays.",
        "They say a Humanoid tried to retire to a beach world but kept rusting. Now it sells umbrellas.",
        "Apparently an Colossus captain got lost inside her own ship. Search party took two days.",
        "Word is an Insect queen in {other} collects pilots' autographs. She has yours. You haven't signed anything yet.",
        "There's a bar on {other} where the bartender is a hologram of the bartender who used to work there. Tips are still expected.",
        "Somebody spotted a Lobster in a tiny spacesuit doing laps around the station. Morning exercise, apparently.",
        "They say if you whisper your fuel level to a Bird it'll tell everyone. That's not a rumour. That's just Birds.",
        "Heard there's a cult on {other} that worships the docking computer. Their prayers are mostly beeping."
    ];

    public static readonly string[] FakeNews =
    [
        "GALNET: {other} declares independence from Mondays. GalCop 'monitoring the situation'.",
        "GALNET: Scientists confirm space is 'very big'. Funding for follow-up study approved.",
        "GALNET: Labe station cafeteria wins 'Least Bad Soup' award for third year running.",
        "GALNET: Kryll ambassador attends trade summit, eats the centrepiece. Diplomats call it 'a good start'.",
        "GALNET: Record number of pilots report 'it wasn't my fault' after docking incidents.",
        "GALNET: {other} bans pineapple on space-pizza. Riots in three sectors.",
        "GALNET: Local Frog wins lottery, spends it all on a slightly bigger puddle. 'Worth it', says Frog.",
        "GALNET: Pirate guild launches loyalty card. Tenth raid free.",
        "GALNET: Trumble population of {other} now exceeds human population. Trumbles 'not available for comment', just purring.",
        "GALNET: GalCop introduces speed limit in hyperspace. Enforcement 'challenging'.",
        "GALNET: Feline senator naps through entire budget debate. Budget passes. Economists stunned.",
        "GALNET: Insect hive on {other} elects new Queen. Old Queen 'not thrilled', moves to the suburbs.",
        "GALNET: Survey finds nine out of ten pilots think they're above-average at docking.",
        "GALNET: Commander {name} spotted in {sys} cantina. Bartender 'not impressed but polite'.",
        "GALNET: New luxury liner 'Unsinkable II' launched. Insurers refuse to comment.",
        "GALNET: Study shows 'space madness' mostly just boredom. Pilots urged to take up knitting.",
        "GALNET: Lizard poet's new collection 'Cold Blood, Warm Heart' tops the charts. Critics 'shed a tear, then a skin'.",
        "GALNET: Bird racing league scandal - champion accused of 'having wings'. Investigation ongoing.",
        "GALNET: Asteroid named after celebrity Lobster. Lobster demands a bigger asteroid.",
        "GALNET: Station on {other} runs out of coffee. Productivity drops 300%. Emergency convoy dispatched.",
        "GALNET: GalCop admits 'we have no idea what Kryll actually want'. Kryll reportedly 'also unsure'.",
        "GALNET: Humanoid wins 'Most Human' contest. Humans demand recount.",
        "GALNET: Mysterious signal from deep space decoded. It says 'please stop sending us adverts'.",
        "GALNET: Rodent banker caught hiding the galaxy's gold reserve in his cheeks. 'It was for safekeeping.'",
        "GALNET: Local pilot finally reads the Drifter Mk III manual. 'Turns out there's a reverse,' she says.",
        "GALNET: Pilot completes jump without a single 'are we there yet'. Medical experts baffled.",
        "GALNET: {other} unveils world's largest space-sandwich. Visible from orbit. Mustard shortage feared.",
        "GALNET: GalCop launches new campaign: 'Please Stop Shooting the Station'. Early results mixed.",
        "GALNET: Feline cabinet minister knocks treaty off desk. Treaty 'possibly ratified'.",
        "GALNET: Local Rodent opens bank. Interest rates 'hidden in his cheeks'.",
        "GALNET: Kryll issue first-ever press release. It's eight minutes of static. Experts call it 'surprisingly moving'.",
        "GALNET: Lobster sues restaurant chain over menu. Settlement includes 'a lot of butter, ironically'.",
        "GALNET: Insect hive on {other} goes on strike. Demands include 'more nectar' and 'fewer humans asking about the queen'.",
        "GALNET: New study finds 100% of exploded ships 'should have bought shields'.",
        "GALNET: Commander {name} named 'Pilot Most Likely To Be Mentioned In This Headline'.",
        "GALNET: {other} replaces its national anthem with a hyperdrive startup sound. 'Much more stirring.'",
        "GALNET: Bird astronomers discover new star. Immediately try to perch on it.",
        "GALNET: Navy recalls 10,000 missiles after discovering they were 'pointed the wrong way'.",
        "GALNET: Frog wins galactic long-jump record. Judges 'not sure that counts as jumping'.",
        "GALNET: Humanoid robot passes Turing test, then fails it on purpose 'to fit in'.",
        "GALNET: Pirates hold charity raid. All proceeds go to 'pirates'.",
        "GALNET: Labe declares itself 'Most Classic System'. Nobody argues. Nobody remembers why.",
        "GALNET: Survey: 43% of pilots talk to their ships. 12% say their ships talk back. 2% 'won't discuss it'.",
        "GALNET: Trumbles named 'Cutest Galactic Threat' for fifth consecutive year.",
        "GALNET: {other} space traffic control replaced by a single Bird shouting directions. Accidents down 20%.",
        "GALNET: Lizard chef's new restaurant serves everything 'just a little too hot'. Lizards ecstatic, humans hospitalised.",
        "GALNET: Smuggler caught with 400 tonnes of rubber ducks. Motive still unclear. Ducks 'unharmed'.",
        "GALNET: GalCop admits Marshal patrol was 'mostly sightseeing'. Photos 'very nice', says Admiral.",
        "GALNET: Station on {sys} reports zero docking accidents this week. Station 'closed for maintenance'.",
        "GALNET: Historians confirm the Drifter Mk III was 'just a really good idea'. Debate officially over."
    ];

    private static readonly Dictionary<string, string[]> SmallTalk = new()
    {
        ["veteran"] = ["Back in my day we docked by hand. Uphill. Both ways.", "See this scar? Neither do I, the medics were good. Point stands.", "Quiet tonight. I don't trust quiet.", "Shields are like friends. You only notice them when they're gone.", "I don't do hugs. I did one once. Lost a shield generator.", "Kids these days with their docking computers. Back then we had a stopwatch and prayers.", "The trick to living long out there? Run from fights you can't win. And most you can.", "My old wingman used to sing during dogfights. Terrible voice. I miss it."],
        ["gossip"] = ["Did you hear? The harbourmaster's dating a Lobster! Or a very tall rodent. The lighting was bad.", "Table four has been arguing about the best ship in the sky for six hours. It's the Drifter. Obviously.", "Don't look now, but that Feline has stolen three drinks while I've been talking to you.", "I've been told I talk too much. By everyone. Constantly. Anyway!", "Oh, the pilot in booth three? Owes money to four different Rodents. FOUR.", "Guess who just got engaged? The station janitor and the vending machine repair Insect! I cried.", "Don't tell anyone, but the harbourmaster can't actually dock. Has a Bird do it for him.", "I heard YOU were the one who scared that Bison off last week. Or was it a different Drifter? All Drifters look alike."],
        ["paranoid"] = ["The jukebox has been playing the same song for a week. Coincidence? It's never a coincidence.", "Don't drink the blue one. Don't ask. Just don't.", "That plant in the corner has been watching me. It's new. Plants aren't new.", "I counted the exits. There are four. Yesterday there were five.", "You blinked twice. Is that a signal? Who are you signalling?", "The station clock is three seconds fast. Who benefits from that? Think about it.", "I don't use the station toilets. The toilets know too much.", "See that Bird by the window? It's been there since Tuesday. Birds don't sit still that long."],
        ["philosopher"] = ["If a ship explodes in space and nobody hears it, did the insurance pay out?", "We are all just cargo, Commander, hauled from birth to the last station.", "I tried to meditate in witchspace once. The Kryll found it rude.", "Every drink is a small universe. This one is mostly ice.", "Is a Trumble happy? It purrs. But perhaps it purrs in despair.", "Every ship is a small planet with a very bad atmosphere.", "I asked the void a question once. It answered with silence. Rude, but honest.", "The best drinks, like the best ideas, should be finished before they get warm."],
        ["pirate"] = ["Arr. Sorry. Old habit. We don't actually say that.", "I once stole a whole Colossus. Gave it back. The parking was impossible.", "Retirement's fine. I miss the yelling, though.", "The secret to piracy? Confidence. And a much bigger ship than the other person.", "I had a parrot once. It was a Bird, actually. Captain of her own ship now. Still owes me money.", "Best loot I ever got? A crate of fancy hats. Wore one for a year. Very dashing.", "Never trust a pirate who says 'trust me'. I'd know.", "My old crew still send me postcards. Mostly from prison."],
        ["navy"] = ["Your posture's terrible, pilot. Sit up.", "In the Navy we had a saying: 'check your six.' We also had a saying: 'who took my six?' Long story.", "The food in this bar is better than Navy rations. Low bar. Ha.", "I polish this medal every night. It's for 'Most Polished Medal'.", "We had a rule in the fleet: never salute with your coffee hand. Learned that the hard way.", "I once saw an Admiral trip over his own medals. Nobody laughed. Out loud.", "Discipline, Commander. That and a good pair of boots.", "The Navy taught me three things: aim, duck and file the paperwork."],
        ["merchant"] = ["Everything's for sale. Even this napkin. Two credits. No? Fine, one.", "Prices are up, quality is down. The eternal law of trade.", "A pilot tried to pay me in compliments once. I accepted. They were very good compliments.", "Buy one drink, get the second at full price. Best deal in the sector.", "Why do I smile at every customer? Because a smile costs nothing and sells everything.", "My grandfather said never sell your last crate. He died owning a lot of single crates.", "I'd sell you my secrets, but then they wouldn't be worth anything.", "Prices are like weather. Unpredictable, and somehow always my fault."],
        ["romantic"] = ["See that couple by the window? Met at a docking queue. Sixteen hours. True love.", "Every hyperspace jump is a little like falling in love - scary, blue and over too quickly.", "I write a poem for every pilot who docks here. Yours rhymes with 'Drifter'. Nothing rhymes with Drifter.", "Space is lonely. That's why bars exist. And songs. And me.", "Do you believe in love at first sight? I do. Usually at the bar. Usually around midnight.", "I keep a box of letters from pilots who never came back. Some came back. They wanted the letters back.", "The stars are just distant hearts, burning for somebody. Sorry. Third drink.", "If you ever fall in love out there, bring them here. I'll make a special drink. It's pink."],
        ["warden"] = ["Your music is... interesting. We hum along. The patrons leave. We do not understand why.", "We tried your 'karaoke'. It is now banned in four systems.", "Humans blink so often. Are you all signalling to each other? It is very rude.", "The hive asks: why do your drinks have little umbrellas? We have voted. We approve.", "We find your 'tipping' custom fascinating. You pay more for the same thing. Brave.", "A patron asked us to 'lighten up'. We increased our luminosity by twelve percent. He left.", "We tried your 'small talk'. It is very small. We will try medium talk next.", "The hive asks whether your 'Tuesday' is a holiday. We have decided it is. Drinks are not cheaper."]
    };

    private static string Fill(string line, CommanderState cmd, StarSystem? sys, StarSystem[]? systems, Random rng)
    {
        string other = "Ryedkuat";
        if (systems != null && systems.Length > 1)
        {
            var o = systems[rng.Next(systems.Length)];
            if (sys != null && o.Index == sys.Index) o = systems[(o.Index + 1) % systems.Length];
            other = o.Name;
        }
        return line.Replace("{sys}", sys?.Name ?? "Labe").Replace("{name}", cmd.Name).Replace("{other}", other);
    }

    /// <summary>Next line from a pool, cycling per commander so lines don't repeat until the pool runs out.</summary>
    public static string Next(string pool, string[] lines, CommanderState cmd, StarSystem? sys, StarSystem[]? systems, Random rng)
    {
        int start = Math.Abs(cmd.Name.GetHashCode() % lines.Length);
        int n = DialogueMemory.Bump(cmd, "banter:" + pool) - 1;
        return Fill(lines[(start + n * 7) % lines.Length], cmd, sys, systems, rng);
    }

    public static string Joke(DialogueContext c) => Next("joke", Jokes, c.Cmd, c.System, c.Systems, c.Rng);
    public static string Rumour(DialogueContext c) => Next("rumour", Rumours, c.Cmd, c.System, c.Systems, c.Rng);
    public static string News(DialogueContext c) => Next("news", FakeNews, c.Cmd, c.System, c.Systems, c.Rng);

    public static string Chat(string persona, DialogueContext c)
    {
        var lines = SmallTalk.TryGetValue(persona, out var l) ? l : SmallTalk["veteran"];
        return Next("chat:" + persona, lines, c.Cmd, c.System, c.Systems, c.Rng);
    }

    public static IEnumerable<string> AllPersonas => SmallTalk.Keys;
}
