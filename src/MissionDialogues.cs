namespace Alite;

/// <summary>
/// Branching conversations in the cantina: every bartender personality talks differently, remembers you
/// (visits, drinks bought, rapport), trades in hints, and can grant favours that pay off in space hails.
/// Also hosts the Act I meeting with Dr. Mara Vance as a proper scene.
/// </summary>
public static partial class MissionEngine
{
    public const long BarDrinkCostTenths = 50;          // 5 CR
    public const long MerchantTipCostTenths = 100;      // 10 CR
    public const long NavyFixCostTenths = 1000;         // 100 CR for -5 legal record
    public const int NavyFixAmount = 5;
    public const long ScramblerCostTenths = 400;        // 40 CR
    public const int SecretRapport = 2;                 // drinks needed before a keeper shares a secret

    /// <summary>The keeper's personality key (veteran, gossip, paranoid, philosopher, pirate, navy, merchant, romantic, warden).</summary>
    public static string PersonaKeyOf(BartenderInfo bt)
    {
        if (bt.PortraitKey.StartsWith("thargoids_warden", StringComparison.Ordinal)) return "warden";
        var parts = bt.PortraitKey.Split('_');
        // "{race}_{persona}_{m|f}" where the race key itself may contain underscores
        return parts.Length >= 3 && Array.IndexOf(BartenderRoster.PersonaKeys, parts[^2]) >= 0 ? parts[^2] : "veteran";
    }

    public static string BartenderMemoryKey(CommanderState cmd, StarSystem sys, BartenderInfo bt) =>
        $"bt:{cmd.GalaxyNumber}:{sys.Index}:{bt.BartenderName}";

    /// <summary>A trade lead from this system: where to sell and what.</summary>
    public static (StarSystem? Target, string Text) TradeLead(StarSystem sys, StarSystem[] systems)
    {
        var n = PickReachableNeighbor(sys, systems, 7.0, s => Math.Abs(s.Economy - sys.Economy) * 10 + s.DisplayTechLevel);
        if (n == null) return (null, "Check the market carefully - tech level gaps make easy profit.");
        string goods = n.Economy <= 3 ? "Food, Furs or Luxuries" : "Computers, Machinery or Firearms";
        return (n, $"Haul {goods} to {n.Name} ({StarSystem.DistanceLightYears(sys, n).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} LY). The margins there are fat right now.");
    }

    public static DialogueTree BuildBartenderConversation(CommanderState cmd, StarSystem sys, StarSystem[] systems, BartenderInfo bt)
    {
        string persona = PersonaKeyOf(bt);
        string key = BartenderMemoryKey(cmd, sys, bt);
        string who = bt.BartenderName;
        int met = DialogueMemory.Recall(cmd, key + ":met");
        DialogueMemory.Bump(cmd, key + ":met");
        int rapport() => DialogueMemory.Recall(cmd, key + ":rapport");
        bool drankThisVisit() => DialogueMemory.Recall(cmd, key + ":drink") == cmd.JumpsMade + 1;

        var t = new DialogueTree
        {
            Id = "bartender:" + persona,
            Title = $"TALKING TO {who.ToUpperInvariant()}",
            PortraitKey = bt.PortraitKey,
            Species = bt.BartenderSpecies,
            PortraitVariant = bt.PortraitVariant
        };

        string name = cmd.Name;
        string opener = met == 0 ? FirstMeeting(persona, name, sys) : rapport() >= 3 ? OldFriend(persona, name) : ReturnVisit(persona, name, met);
        int philo = DialogueMemory.Recall(cmd, "philo_answer");
        if (persona == "philosopher" && philo > 0 && met > 0)
            opener += philo switch { 1 => " Still chasing credits?", 2 => " Found your truth yet?", _ => " Still flying free?" };

        var back = DialogueTree.Go("Back.", "start");

        // ── Root ──
        t.Add("start", who, _ => opener,
            DialogueTree.Go($"Buy a {bt.SignatureDrink} ({MarketDatabase.FormatCredits(BarDrinkCostTenths)}).", "drink",
                c =>
                {
                    c.Cmd.CashTenths -= BarDrinkCostTenths;
                    DialogueMemory.Remember(c.Cmd, key + ":drink", c.Cmd.JumpsMade + 1);
                    DialogueMemory.Bump(c.Cmd, key + ":rapport");
                    c.Outcome = $"{who.ToUpperInvariant()} WARMS TO YOU (RAPPORT {rapport()})";
                    return null;
                },
                disabled: c => drankThisVisit() ? "ALREADY POURED" : c.Cmd.CashTenths < BarDrinkCostTenths ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("Heard anything useful?", "intel"),
            DialogueTree.Go("Where's the money right now?", "trade"),
            DialogueTree.Go("Tell me about yourself.", "about"),
            DialogueTree.Go("Just chat.", "chat"),
            DialogueTree.Go(SpecialLabel(persona), "special"),
            DialogueTree.Go("Anything you don't tell everyone?", "secret", visible: _ => rapport() >= SecretRapport),
            DialogueTree.End("Goodbye.", c => { c.Outcome = $"{who.ToUpperInvariant()}: \"{bt.Farewell}\""; return null; }));

        t.Add("drink", who, _ => DrinkLine(persona, bt.SignatureDrink, rapport()), back,
            DialogueTree.End("Goodbye.", c => { c.Outcome = $"{who.ToUpperInvariant()}: \"{bt.Farewell}\""; return null; }));

        // ── Intel: story first, then rumours ──
        StarSystem? storyTarget = null;
        var story = cmd.ActiveMissions.FirstOrDefault(m => m.IsStory && !m.IsReadyToTurnIn);
        string intel;
        if (story != null)
        {
            if (story.GalaxyNumber == cmd.GalaxyNumber)
            {
                storyTarget = systems.FirstOrDefault(s => s.Index == story.TargetSystemIndex);
                intel = $"That business of yours - {story.Title} - people are talking. Whoever you're meant to meet is waiting at {story.TargetSystemName}. Watch your tail on the way.";
            }
            else
                intel = $"That business of yours - {story.Title} - it's not in this galaxy. Light your Galactic Hyperdrive [G]; {story.TargetSystemName} is one jump past the rift.";
        }
        else if (cmd.StoryAct == 1 && !IsMainActOneReady(cmd, sys, out string why))
            intel = $"There's a woman from the old Labe Archive asking about Drifter pilots with strange drive cores. She won't talk to a fresh face - fly a little first ({why}).";
        else
            intel = bt.RumorText;
        t.Add("intel", who, intel,
            DialogueTree.Go("Mark it on my chart.", "marked", c =>
            {
                if (storyTarget != null) c.Cmd.SelectedSystemIndex = storyTarget.Index;
                c.Outcome = $"COURSE PLOTTED: {storyTarget?.Name}";
                return null;
            }, visible: _ => storyTarget != null && storyTarget.Index != sys.Index),
            back);
        t.Add("marked", who, "Done. Don't tell anyone where you heard it.", back);

        // ── Trade lead (free from most keepers, the merchant sells a better one) ──
        var lead = TradeLead(sys, systems);
        string tradeText = persona switch
        {
            "merchant" => "Information is a commodity, Commander. The cheap version: buy what's cheap here, sell where it's dear. The good version costs ten credits.",
            "philosopher" => "Money flows like water - toward the lowest place. " + lead.Text,
            "pirate" => "Honest money? Ha. Fine: " + lead.Text,
            _ => lead.Text
        };
        t.Add("trade", who, tradeText,
            DialogueTree.Go($"Pay for the good version ({MarketDatabase.FormatCredits(MerchantTipCostTenths)}).", "tradepaid", c =>
            {
                c.Cmd.CashTenths -= MerchantTipCostTenths;
                if (lead.Target != null) c.Cmd.SelectedSystemIndex = lead.Target.Index;
                c.Outcome = lead.Target != null ? $"TRADE LEAD: {lead.Target.Name} - COURSE PLOTTED" : "TRADE LEAD BOUGHT";
                return null;
            }, visible: _ => persona == "merchant", disabled: c => c.Cmd.CashTenths < MerchantTipCostTenths ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("Mark it on my chart.", "marked", c =>
            {
                c.Cmd.SelectedSystemIndex = lead.Target!.Index;
                c.Outcome = $"COURSE PLOTTED: {lead.Target.Name}";
                return null;
            }, visible: _ => persona != "merchant" && lead.Target != null),
            back);
        t.Add("tradepaid", who, "Pleasure doing business. " + lead.Text, back);

        // ── Small talk: jokes, wild rumours and the galaxy's least reliable news feed (pure fun) ──
        var chatMenu = new[]
        {
            DialogueTree.Go("Tell me a joke.", "joke"),
            DialogueTree.Go("Any wild rumours?", "rumour"),
            DialogueTree.Go("What's on the news feed?", "news"),
            back
        };
        t.Add("chat", who, c => Banter.Chat(persona, c), chatMenu);
        // Each keeper has one joke, one rumour and one headline per visit - come back after a jump for new ones
        Func<DialogueContext, string> once(string what, Func<DialogueContext, string> gen, string spent) => c =>
        {
            string k = key + ":told:" + what;
            if (DialogueMemory.Recall(c.Cmd, k) == c.Cmd.JumpsMade + 1) return spent;
            DialogueMemory.Remember(c.Cmd, k, c.Cmd.JumpsMade + 1);
            return gen(c);
        };
        var afterChat = new[] { DialogueTree.Go("Something else.", "chat"), back };
        t.Add("joke", who, once("joke", Banter.Joke,
            "That's my one joke for tonight, Commander. Jump somewhere and come back - I'll have thought of another."), afterChat);
        t.Add("rumour", who, once("rumour", c => (persona == "paranoid" ? "You didn't hear this from me. " : "") + Banter.Rumour(c),
            "That's all I've heard tonight. Ask me again after your next jump."), afterChat);
        t.Add("news", who, once("news", c => (persona == "philosopher" ? "The feed says... " : "") + Banter.News(c),
            "The feed hasn't updated since you last asked. Come back after a jump."), afterChat);

        // ── About ──
        t.Add("about", who, AboutLine(persona, bt), back);

        // ── Persona special topic and secret ──
        AddPersonaTopics(t, persona, who, key, cmd, sys, systems, back);
        return t;
    }

    private static string FirstMeeting(string persona, string name, StarSystem sys) => persona switch
    {
        "veteran" => $"New face. I don't do small talk, {name}, but I'll make an exception if you're buying.",
        "gossip" => $"Oh! A new pilot! I'm going to remember everything you say, {name}, fair warning.",
        "paranoid" => $"I don't know you. That's either very good or very bad, {name}. Talk quietly.",
        "philosopher" => $"A stranger is just a conversation that hasn't happened yet. Sit, {name}.",
        "pirate" => $"Fresh off the lanes, eh? I can smell the station disinfectant on you, {name}.",
        "navy" => $"Name and ship, pilot. ...{name}. Drifter. Very well. What can I do for you?",
        "merchant" => $"Welcome to {sys.Name}, {name}. Everything here has a price, including conversation.",
        "romantic" => $"A new traveller! Every new face at this bar is the start of a story, {name}.",
        "warden" => "The resonance of your hull is... unfamiliar. Speak, small pilot. We are listening.",
        _ => $"What'll it be, {name}?"
    };

    private static string ReturnVisit(string persona, string name, int met) => persona switch
    {
        "veteran" => $"You again. Still alive. Good for you, {name}.",
        "gossip" => $"{name}! Back already? Visit number {met + 1} - I'm keeping count, you know.",
        "paranoid" => $"You came back. Were you followed this time, {name}?",
        "philosopher" => $"The river brings the same stone back, {name}. But the stone has changed.",
        "pirate" => $"Ha! Still flying that Drifter, {name}? Thought someone would've blown it up by now.",
        "navy" => $"Commander {name}. Back for another debrief?",
        "merchant" => $"A returning customer. My favourite kind, {name}.",
        "romantic" => $"You came back! I knew you would, {name}.",
        "warden" => "Your resonance returns. We remember its shape.",
        _ => $"Back again, {name}."
    };

    private static string OldFriend(string persona, string name) => persona switch
    {
        "veteran" => $"{name}. Your stool's been empty. Sit.",
        "gossip" => $"My favourite pilot! {name}, you won't BELIEVE what happened while you were gone.",
        "paranoid" => $"{name}. You're one of the few I trust. Don't make me regret it.",
        "philosopher" => $"Old friend. Shall we talk about nothing until it becomes something, {name}?",
        "pirate" => $"There's my favourite rogue! First round's mine, {name}.",
        "navy" => $"At ease, {name}. You've earned a quiet drink.",
        "merchant" => $"{name}, my best client. I saved something special for you.",
        "romantic" => $"{name}! Tell me everything - the lanes, the people, the heartbreak!",
        "warden" => "Friend-who-returns. The hive sings your name, softly.",
        _ => $"Good to see you, {name}."
    };

    private static string DrinkLine(string persona, string drink, int rapport) => persona switch
    {
        "veteran" => $"*slides the {drink} over without a word* ...Good choice. Rapport is earned, pilot.",
        "gossip" => $"One {drink}! You know, the last pilot who ordered that ended up marrying a Lobster princess.",
        "paranoid" => $"{drink}. Sealed bottle. I opened it in front of you - you saw, right?",
        "philosopher" => $"A {drink}. Taste is the only honest sense, Commander.",
        "pirate" => $"*pours a generous {drink}* That's how we poured them on the Black Kell. To absent friends!",
        "navy" => $"One {drink}, regulation measure. Mostly.",
        "merchant" => $"A {drink}. Excellent margin on that one. I mean - excellent taste.",
        "romantic" => $"A {drink}, the colour of a sunset over Labe. Drink it slowly.",
        "warden" => $"The {drink} hums as it pours. Drink. It will not harm your kind. Probably.",
        _ => $"One {drink}."
    } + (rapport == SecretRapport ? " ...You know, you're alright. Ask me what I don't tell everyone." : "");

    private static string AboutLine(string persona, BartenderInfo bt)
    {
        string story = string.IsNullOrEmpty(bt.Backstory) ? "" : " " + bt.Backstory;
        return persona switch
        {
            "veteran" => "Not much to tell. Flew, fought, stopped." + story,
            "gossip" => "Me? Oh, I'm the least interesting person on this station - which is why I collect everyone else's stories!" + story,
            "paranoid" => "The less you know, the safer we both are." + story,
            "philosopher" => "I am a question that pours drinks." + story,
            "pirate" => "Let's say I retired before the bounty hunters retired me." + story,
            "navy" => "Twenty years of service. I don't talk about the last one." + story,
            "merchant" => "I buy, I sell, I pour. Mostly in that order." + story,
            "romantic" => "I came here for someone. I stayed for everyone." + story,
            "warden" => "We are the ones who listen at the edge of witchspace. Your kind once fought us. Some of us chose to pour drinks instead." + story,
            _ => story.Trim()
        };
    }

    private static string SpecialLabel(string persona) => persona switch
    {
        "veteran" => "Any advice for a fight?",
        "gossip" => "Has anyone been asking about me?",
        "paranoid" => "Who's watching this place?",
        "philosopher" => "What do you think I'm looking for?",
        "pirate" => "Teach me how pirates talk.",
        "navy" => "Can you put in a word with GalCop?",
        "merchant" => "What sells best around here?",
        "romantic" => "Tell me a love story.",
        "warden" => "What are you, really?",
        _ => "What's new?"
    };

    private static void AddPersonaTopics(DialogueTree t, string persona, string who, string key, CommanderState cmd,
        StarSystem sys, StarSystem[] systems, DialogueChoice back)
    {
        string secretKey = key + ":secret";
        bool secretTold() => DialogueMemory.Has(cmd, secretKey);
        Func<DialogueContext, string?> markSecret = c => { DialogueMemory.Remember(c.Cmd, secretKey, 1); return null; };

        switch (persona)
        {
            case "veteran":
                t.Add("special", who, c =>
                    !c.Cmd.HasEcm ? "Get an ECM before you get a missile up the exhaust. Then: shields front when you charge, rear when you run. Never fly straight for more than three seconds."
                    : c.Cmd.Lasers[0] < 25 ? "Pulse lasers tickle. Save up for a beam laser. Until then, fight close and fight short."
                    : "You've got the kit. Now get the nerve. Break off when their shields hold - come back when they're turning.", back);
                t.Add("secret", who, c =>
                {
                    if (secretTold()) return "I already gave you my last missile. Don't waste it.";
                    if (c.Cmd.Missiles >= 4) return "I'd give you my old missile, but your racks are full. Come back when you've used one.";
                    c.Cmd.Missiles++;
                    DialogueMemory.Remember(c.Cmd, secretKey, 1);
                    c.Outcome = "+1 MISSILE (A GIFT FROM AN OLD PILOT)";
                    return "*pulls a dented missile from under the bar* Kept this for twenty years. I'm done fighting. You're not.";
                }, back);
                break;

            case "gossip":
                t.Add("special", who, c => c.Cmd.Status switch
                {
                    LegalStatus.Fugitive => "Asking? Honey, there are BOUNTY HUNTERS asking. Two of them. One had a scar. You should go.",
                    LegalStatus.Offender => "A GalCop clerk was asking about Drifters with flagged transponders. I said I hadn't seen any. Was I lying?",
                    _ => c.Cmd.MissionsCompleted > 3 ? $"Everyone! You're getting a name, {c.Cmd.Name}. Contract brokers ask if you're in town." : "Nobody yet. Do something exciting and I'll make sure they do!"
                }, back);
                {
                    var poi = PointsOfInterest.NearestOther(sys, systems);
                    t.Add("secret", who, poi == null
                        ? "My best secret? There's nothing strange anywhere near here. Which is strange, if you think about it."
                        : $"Pilots whisper about a {PointsOfInterest.KindLabel(poi.Value.Kind).ToLowerInvariant()} out at {poi.Value.Sys.Name} - not a GalCop station at all. You can dock there if you find it near the planet.",
                        DialogueTree.Go("Mark it on my chart.", "marked", c =>
                        {
                            c.Cmd.SelectedSystemIndex = poi!.Value.Sys.Index;
                            c.Outcome = $"SPECIAL DOCK RUMOUR: {poi.Value.Sys.Name} - COURSE PLOTTED";
                            return markSecret(c);
                        }, visible: _ => poi != null),
                        back);
                }
                break;

            case "paranoid":
                t.Add("special", who, sys.Government <= 2
                    ? "Here? Pirates own the lanes, and the station AI sells your flight plans. Trust nobody who hails you first."
                    : "GalCop, obviously. Every hail you answer is logged. Every bribe you pay is remembered.", back);
                t.Add("secret", who, "I have a little box. Plug it into your transponder and the next GalCop patrol that hails you sees a ghost. One use. Forty credits.",
                    DialogueTree.Go($"Buy the scrambler ({MarketDatabase.FormatCredits(ScramblerCostTenths)}).", "scrambler", c =>
                    {
                        c.Cmd.CashTenths -= ScramblerCostTenths;
                        DialogueMemory.Bump(c.Cmd, DialogueMemory.Scrambler);
                        c.Outcome = "TRANSPONDER SCRAMBLER ACQUIRED (1 USE IN A POLICE HAIL)";
                        return null;
                    }, disabled: c => c.Cmd.CashTenths < ScramblerCostTenths ? "NOT ENOUGH CREDITS" : DialogueMemory.Has(c.Cmd, DialogueMemory.Scrambler) ? "YOU HAVE ONE" : null),
                    back);
                t.Add("scrambler", who, "You never saw me. I never saw you. That's the point.", back);
                break;

            case "philosopher":
                t.Add("special", who, "Every pilot searches for one of three things. Which is yours?",
                    DialogueTree.Go("Wealth.", "philo1", c => { DialogueMemory.Remember(c.Cmd, "philo_answer", 1); return null; }),
                    DialogueTree.Go("The truth.", "philo2", c => { DialogueMemory.Remember(c.Cmd, "philo_answer", 2); return null; }),
                    DialogueTree.Go("Freedom.", "philo3", c => { DialogueMemory.Remember(c.Cmd, "philo_answer", 3); return null; }));
                t.Add("philo1", who, "Honest, at least. Remember: a full hold is a heavy ship.", back);
                t.Add("philo2", who, "Then listen to the hum in your drive core. Old ships remember things their pilots never knew.", back);
                t.Add("philo3", who, "Freedom is the space between two jumps. Enjoy it - it never lasts.", back);
                t.Add("secret", who, c => c.Cmd.StoryAct >= 3
                    ? "The octagonal ships in witchspace are not hunting. They are listening for something. Perhaps for you."
                    : "I once met a Kryll that could sing. I did not imagine it. One day you will hear it too.", back);
                break;

            case "pirate":
                t.Add("special", who, c => rapport(c) < 1
                    ? "Teach you? I don't even know you. Buy a drink first."
                    : "Listen close. When a raider hails you, you say: 'The black flag flies for the Kell.' Old code. Most of them still honour it. Works twice, then word gets around.",
                    DialogueTree.Go("Repeat it back. (Learn the pirate code)", "code", c =>
                    {
                        DialogueMemory.Remember(c.Cmd, DialogueMemory.PirateCode, 2);
                        c.Outcome = "PIRATE CODE LEARNED (2 USES IN PIRATE HAILS)";
                        return null;
                    }, visible: c => rapport(c) >= 1 && DialogueMemory.Recall(c.Cmd, DialogueMemory.PirateCode) == 0),
                    back);
                t.Add("code", who, "Ha! You'd make a fine raider. Don't tell GalCop who taught you.", back);
                t.Add("secret", who, "There's a hulk drifting in the next anarchy system that nobody's stripped yet. Or there was. Pirates are bad at keeping secrets - except that one about my bounty.", back);
                break;

            case "navy":
                t.Add("special", who, c => c.Cmd.Status switch
                {
                    LegalStatus.Clean => "Your record's clean. Keep it that way, pilot.",
                    LegalStatus.Fugitive => "A fugitive? No. I won't stake my name on you.",
                    _ => $"I still have friends in the records office. A hundred credits and your file gets a little lighter."
                },
                    DialogueTree.Go($"Pay for the favour ({MarketDatabase.FormatCredits(NavyFixCostTenths)}).", "navyfix", c =>
                    {
                        c.Cmd.CashTenths -= NavyFixCostTenths;
                        c.Cmd.LegalScore = Math.Max(0, c.Cmd.LegalScore - NavyFixAmount);
                        c.Outcome = $"RECORD ADJUSTED -> {c.Cmd.LegalStatusText.ToUpperInvariant()}";
                        return null;
                    }, visible: c => c.Cmd.Status == LegalStatus.Offender, disabled: c => c.Cmd.CashTenths < NavyFixCostTenths ? "NOT ENOUGH CREDITS" : null),
                    back);
                t.Add("navyfix", who, "Done. This conversation didn't happen.", back);
                t.Add("secret", who, c =>
                {
                    if (!secretTold())
                    {
                        DialogueMemory.Bump(c.Cmd, DialogueMemory.PatrolPass);
                        DialogueMemory.Remember(c.Cmd, secretKey, 1);
                        c.Outcome = "PATROL CAPTAIN'S NAME LEARNED (1 USE IN A POLICE HAIL)";
                    }
                    return "If a Marshal ever hails you, tell them Captain Ostrava vouches for you. She owes me. Once.";
                }, back);
                break;

            case "merchant":
                t.Add("special", who, c =>
                {
                    var lead = TradeLead(sys, systems);
                    return $"Right here? {(sys.Economy <= 3 ? "Machinery and computers come in, food goes out." : "Food and furs come in, machinery goes out.")} Further out: {lead.Text}";
                }, back);
                t.Add("secret", who, c =>
                {
                    if (secretTold()) return "I've already given you my spare crates. I'm generous, not stupid.";
                    if (c.Cmd.FreeCargoTonnes < 2) return "I have two spare crates of food for you - but your hold is full. Make room.";
                    c.Cmd.CargoHold[0] += 2;
                    DialogueMemory.Remember(c.Cmd, secretKey, 1);
                    c.Outcome = "+2T FOOD (FROM THE MERCHANT'S BACK ROOM)";
                    return "Two crates of food that fell off a freighter. Free. Consider it an investment in our friendship.";
                }, back);
                break;

            case "romantic":
                t.Add("special", who, c => c.Cmd.HasRomancePerk
                    ? $"I don't need to tell you one - you're living one with {ResolvePartnerName(c.Cmd)}! Tell me how you met again?"
                    : "Once there was a courier pilot who promised to come back after one last run. The bar still keeps her stool. Some love stories are just waiting.", back);
                t.Add("secret", who, c => c.Cmd.HasRomancePerk
                    ? "Between us? I officiate weddings in the back booth. Just saying."
                    : $"Someone named {ResolvePartnerName(c.Cmd)} asked if you'd been through here. Twice. Make of that what you will.", back);
                break;

            default: // warden
                t.Add("special", who, "We are what your kind called Kryll. The Bridge you chose let some of us listen instead of fight. We pour drinks to understand you. It is... slow.", back);
                t.Add("secret", who, "In the hives, a chord of four tones opens the old doors. Listen well, and remember the order.", back);
                break;
        }

        int rapport(DialogueContext c) => DialogueMemory.Recall(c.Cmd, key + ":rapport");
    }

    /// <summary>True when this bar offer opens as a conversation scene instead of a plain accept button.</summary>
    public static bool HasStoryScene(BarPatronOffer off) =>
        !off.IsLocked && off.IsStory && off.MissionTemplate != null && off.MissionTemplate.Category == MissionCategory.MainStory && off.MissionTemplate.StoryAct == 1;

    /// <summary>Act I as a real meeting: Dr. Mara Vance sizes you up before handing over the cipher shard.</summary>
    public static DialogueTree BuildStoryScene(CommanderState cmd, BarPatronOffer off)
    {
        var m = off.MissionTemplate!;
        string mara = m.GiverName;
        string name = cmd.Name;
        string reward = MarketDatabase.FormatCredits(m.RewardCreditsTenths);
        var t = new DialogueTree { Id = "story:act1", Title = "A STRANGER SLIDES INTO YOUR BOOTH", Species = m.GiverSpecies, PortraitVariant = 3 };
        var take = DialogueTree.End("I'll carry the shard.", c => { c.AcceptedJob = true; return null; });
        var later = DialogueTree.End("Let me think about it.", c => { c.Outcome = $"{mara.ToUpperInvariant()}: \"Don't think too long. They won't.\""; return null; });

        t.Add("start", mara, $"*A woman in a frayed archive coat sits down without asking.* That hum in your Drifter's drive... you hear it too, don't you? Where did you get that core, {name}?",
            DialogueTree.Go("It came with the ship.", "core"),
            DialogueTree.Go("Who's asking?", "who"),
            DialogueTree.End("I'm not interested.", c => { c.Outcome = $"{mara.ToUpperInvariant()}: \"Then keep one ear on the dark band.\""; return null; }));
        t.Add("core", mara, "No. Cores like that haven't been built in eight hundred years. Someone flagged your hull signature on the dark band - black-ops hounds are already sniffing the lanes.",
            DialogueTree.Go("Black-ops? Whose?", "who"),
            DialogueTree.Go("What do you need from me?", "job"));
        t.Add("who", mara, $"{mara}. Labe Archive - formerly. They burned my records for asking the wrong questions about the PERSEPHONE.",
            DialogueTree.Go("What's the Persephone?", "persephone"),
            DialogueTree.Go("What do you need from me?", "job"));
        t.Add("persephone", mara, "A pioneer ship. Vanished in witchspace in the 29th century. Your drive core sings at the same frequency as her last distress call.",
            DialogueTree.Go("That's impossible.", "impossible"),
            DialogueTree.Go("What do you need from me?", "job"));
        t.Add("impossible", mara, "So is a dead ship still calling for help. And yet.",
            DialogueTree.Go("What do you need from me?", "job"));
        t.Add("job", mara, $"Carry this cipher shard to {m.TargetSystemName}. My contact can decode it there. You'll have company - a black-ops hound. Shake it before you dock. {reward} when it's done.",
            take, later);
        return t;
    }
}
