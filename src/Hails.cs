using System.Numerics;

namespace Alite;

public enum HailKind { Pirate, Police, Trader, Warden, Distress, Intel, Broker }

/// <summary>An open comms channel with a ship in flight: a short conversation answered with keys 1-5.</summary>
public sealed class ActiveHail
{
    public HailKind Kind { get; init; }
    public int EntityId { get; init; }
    public string ShipName { get; init; } = "";
    public string Captain { get; init; } = "";
    public string Species { get; init; } = "Human Colonist";
    public int PortraitVariant { get; init; }
    public DialogueSession Session { get; init; } = null!;
    public float TimeLeft { get; set; }
    public float CloseTimer { get; set; } = -1f;   // counts down once a closing line is showing
    public float EnergyAtOpen { get; init; }
}

public sealed partial class SpaceWorld
{
    public const float HailAnswerSeconds = 20f;
    public const float HailCloseSeconds = 4.5f;
    public const float HailPirateChance = 0.75f;
    public const float HailTraderChance = 0.35f;

    public ActiveHail? Hail { get; private set; }

    private static readonly string[] HailCaptains =
    [
        "Dread Krell", "Marshal Vex", "Iron Jak", "Red Maren", "Gorgon Thane", "Ash Rourke", "Black Kell",
        "Sable Orin", "Cade Varga", "Nira Haddad", "Bram Okafor", "Talia Byrne", "Korath Moreau", "Soren Achebe"
    ];

    private static readonly string[] HailSpecies =
    [
        "Human Colonist", "Lizard", "Feline", "Bird", "Insect", "Frog", "Rodent", "Humanoid", "Lobster"
    ];

    /// <summary>Total tonnes of trade cargo (not quest cargo) in the hold.</summary>
    public static int TradeCargoTonnes(CommanderState cmd)
    {
        int t = 0;
        for (int i = 0; i < cmd.CargoHold.Length; i++)
            if (MarketDatabase.Commodities[i].Unit == CargoUnit.Tonnes) t += cmd.CargoHold[i];
        return t;
    }

    public static long PirateTollTenths(CommanderState cmd) => Math.Clamp(cmd.CashTenths / 8, 150, 3000);
    public static long PoliceFineTenths(CommanderState cmd) => 200 + cmd.LegalScore * 80;
    public static long PoliceBribeTenths(CommanderState cmd) => cmd.Status == LegalStatus.Fugitive ? 2000 + cmd.LegalScore * 40 : PoliceFineTenths(cmd) / 2;
    public const long TraderFuelCostTenths = 80;
    public const int TraderFuelTenths = 20;

    /// <summary>Opens a hail from a freshly spawned ship. Hostile ships hold fire until answered.</summary>
    public ActiveHail? OpenHail(HailKind kind, SpaceEntity ship, CommanderState cmd, StarSystem sys)
    {
        if (Hail != null) return null;
        string captain = HailCaptains[_rng.Next(HailCaptains.Length)];
        string species = HailSpecies[_rng.Next(HailSpecies.Length)];
        var ctx = new DialogueContext { Cmd = cmd, System = sys, World = this, Rng = _rng };
        var tree = kind switch
        {
            HailKind.Pirate => BuildPirateHail(cmd, ship, captain),
            HailKind.Police => BuildPoliceHail(cmd, ship),
            HailKind.Distress => BuildDistressHail(cmd, ship, captain),
            _ => BuildTraderHail(cmd, ship, captain, sys)
        };
        if (kind == HailKind.Police) { captain = $"GalCop {ship.Blueprint.Name}"; species = "Human Colonist"; }
        if (ship.Hostile) ship.HoldFire = true;
        Hail = new ActiveHail
        {
            Kind = kind,
            EntityId = ship.Id,
            ShipName = ship.Blueprint.Name,
            Captain = captain,
            Species = species,
            PortraitVariant = _rng.Next(4),
            Session = new DialogueSession(tree, ctx),
            TimeLeft = HailAnswerSeconds,
            EnergyAtOpen = ship.Energy
        };
        _audio.PlayBeep(1180f);
        SetMessage($"INCOMING HAIL: {Hail.Captain.ToUpperInvariant()} [1-{Math.Max(1, Hail.Session.VisibleChoices().Count)}] TO ANSWER", 3f);
        return Hail;
    }

    /// <summary>Opens a hail with a conversation written by a mission (tail jobs, double-cross offers).</summary>
    public ActiveHail? OpenScriptedHail(HailKind kind, SpaceEntity ship, CommanderState cmd, DialogueTree tree, string captain, string species = "Human Colonist")
    {
        if (Hail != null) return null;
        var ctx = new DialogueContext { Cmd = cmd, World = this, Rng = _rng };
        if (ship.Hostile) ship.HoldFire = true;
        Hail = new ActiveHail
        {
            Kind = kind,
            EntityId = ship.Id,
            ShipName = ship.Blueprint.Name,
            Captain = captain,
            Species = species,
            PortraitVariant = _rng.Next(4),
            Session = new DialogueSession(tree, ctx),
            TimeLeft = HailAnswerSeconds,
            EnergyAtOpen = ship.Energy
        };
        _audio.PlayBeep(1180f);
        SetMessage($"INCOMING HAIL: {captain.ToUpperInvariant()} [1-{Math.Max(1, Hail.Session.VisibleChoices().Count)}] TO ANSWER", 3f);
        return Hail;
    }

    /// <summary>Makes a ship stand down and leave the system (missions use this too).</summary>
    public void SendShipAway(SpaceEntity ship, float seconds = 7f) => SendAway(ship, seconds);

    /// <summary>Answers the open hail with choice <paramref name="index"/> (0-based). UI-free so tests can drive it.</summary>
    public bool AnswerHail(int index)
    {
        if (Hail == null || Hail.CloseTimer >= 0f) return false;
        if (!Hail.Session.Choose(index)) return false;
        AfterHailStep();
        return true;
    }

    /// <summary>Called by the HUD after it advanced the hail conversation directly.</summary>
    public void AfterHailUiChoice() => AfterHailStep();

    private void AfterHailStep()
    {
        if (Hail == null) return;
        if (!string.IsNullOrEmpty(Hail.Session.Ctx.Outcome))
        {
            SetMessage(Hail.Session.Ctx.Outcome, 3.2f);
            Hail.Session.Ctx.Outcome = "";
        }
        if (Hail.Session.Ended) { CloseHail(); return; }
        if (Hail.Session.VisibleChoices().Count == 0) Hail.CloseTimer = HailCloseSeconds;
        else Hail.TimeLeft = HailAnswerSeconds;
    }

    private void CloseHail()
    {
        if (Hail == null) return;
        var e = Entities.FirstOrDefault(x => x.Id == Hail.EntityId);
        if (e != null) e.HoldFire = false;   // whatever was decided, nobody holds fire forever
        Hail = null;
    }

    public void ClearHail() => Hail = null;

    /// <summary>Ticks the open hail (timeouts, the hailer being shot or lost) and ships leaving after a deal.</summary>
    public void UpdateHails(float dt)
    {
        for (int i = Entities.Count - 1; i >= 0; i--)
        {
            var d = Entities[i];
            if (d.DepartTimer <= 0f) continue;
            d.DepartTimer -= dt;
            if (d.DepartTimer <= 0f)
            {
                if (d.IsCanister) Entities.RemoveAt(i);
                else RemoveWithJumpFlash(d);
            }
        }

        if (Hail == null) return;
        var ship = Entities.FirstOrDefault(x => x.Id == Hail.EntityId);
        if (ship == null) { Hail = null; return; }

        if (Hail.CloseTimer >= 0f)
        {
            Hail.CloseTimer -= dt;
            if (Hail.CloseTimer <= 0f) CloseHail();
            return;
        }

        // Opening fire on the caller ends the talk (a ship calling MAYDAY is already being shot at)
        if (Hail.Kind != HailKind.Distress && ship.Energy < Hail.EnergyAtOpen - 0.5f)
        {
            ship.Hostile = true;
            SetMessage($"{Hail.Captain.ToUpperInvariant()}: \"YOU'LL REGRET THAT!\"", 2.5f);
            CloseHail();
            return;
        }

        Hail.TimeLeft -= dt;
        if (Hail.TimeLeft <= 0f)
        {
            string line = Hail.Kind switch
            {
                HailKind.Pirate => "SILENCE IT IS. WEAPONS FREE!",
                HailKind.Police => "NO RESPONSE. WEAPONS FREE!",
                HailKind.Warden => "THE BETWEEN-PLACE IS PATIENT. SO ARE WE.",
                HailKind.Distress => "NO ANSWER... ANYONE... PLEASE!",
                HailKind.Intel => "NO ANSWER. WE'LL FILE IT OURSELVES.",
                HailKind.Broker => "SILENCE IS AN ANSWER TOO. A BAD ONE.",
                _ => "GUESS YOU'RE BUSY. FLY SAFE."
            };
            if (Hail.Kind is HailKind.Pirate or HailKind.Police) ship.Hostile = true;
            SetMessage($"{Hail.Captain.ToUpperInvariant()}: \"{line}\"", 2.8f);
            CloseHail();
        }
    }

    /// <summary>Makes a ship stand down and leave the system shortly afterwards.</summary>
    private void SendAway(SpaceEntity ship, float seconds = 7f)
    {
        ship.Hostile = false;
        ship.HoldFire = false;
        Vector3 away = ship.Position.LengthSquared() > 1f ? Vector3.Normalize(ship.Position) : Vector3.UnitZ;
        ship.Nose = away;
        RebuildBasisFromNose(ship);
        ship.Speed = MathF.Max(ship.Speed, ship.Blueprint.MaxSpeed * 6.5f);
        ship.DepartTimer = seconds;
    }

    private void Engage(SpaceEntity ship)
    {
        ship.Hostile = true;
        ship.HoldFire = false;
    }

    /// <summary>Drops a few canisters next to a ship (cargo handed over); they vanish with it.</summary>
    private void DropCanistersNear(SpaceEntity ship, int count, int commodity, float vanishAfter)
    {
        for (int c = 0; c < count; c++)
        {
            var can = CreateEntity(ShipType.CargoCanister, ship.Position + new Vector3((c - 0.5f) * 40f, (_rng.NextSingle() - 0.5f) * 30f, 30f), isStation: false);
            can.IsCanister = true;
            can.CommodityIndex = commodity;
            can.Speed = 20f;
            can.Nose = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f));
            RebuildBasisFromNose(can);
            can.DepartTimer = vanishAfter;
            Entities.Add(can);
        }
    }

    // ───────────────────────────── conversations ─────────────────────────────

    private DialogueTree BuildPirateHail(CommanderState cmd, SpaceEntity ship, string captain)
    {
        int cargo = TradeCargoTonnes(cmd);
        long toll = PirateTollTenths(cmd);
        var t = new DialogueTree { Id = "hail:pirate", Title = "PIRATE HAIL" };
        string open = cargo > 0
            ? $"This is {captain} of the {ship.Blueprint.Name}. Nice Drifter. Dump half your cargo and you get to keep flying it."
            : $"This is {captain}. Empty hold, eh? Then it's {MarketDatabase.FormatCredits(toll)} toll - or we take it out of your hull.";
        t.Add("start", captain, open,
            DialogueTree.Go("Jettison half the cargo.", "paid", c =>
            {
                int give = Math.Max(1, (TradeCargoTonnes(c.Cmd) + 1) / 2);
                int firstGood = -1;
                for (int i = c.Cmd.CargoHold.Length - 1; i >= 0 && give > 0; i--)
                {
                    if (MarketDatabase.Commodities[i].Unit != CargoUnit.Tonnes || c.Cmd.CargoHold[i] <= 0) continue;
                    int take = Math.Min(give, c.Cmd.CargoHold[i]);
                    c.Cmd.CargoHold[i] -= take;
                    give -= take;
                    if (firstGood < 0) firstGood = i;
                }
                DropCanistersNear(ship, 2, Math.Max(0, firstGood), 6f);
                SendAway(ship);
                c.Outcome = "CARGO JETTISONED - THE PIRATES TAKE IT AND LEAVE";
                return null;
            }, visible: c => TradeCargoTonnes(c.Cmd) > 0),
            DialogueTree.Go($"Pay the {MarketDatabase.FormatCredits(toll)} toll.", "paid", c =>
            {
                c.Cmd.CashTenths -= toll;
                SendAway(ship);
                c.Outcome = $"TOLL PAID: -{MarketDatabase.FormatCredits(toll)}";
                return null;
            }, disabled: c => c.Cmd.CashTenths < toll ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("\"The black flag flies for the Kell.\"", "code", c =>
            {
                DialogueMemory.Bump(c.Cmd, DialogueMemory.PirateCode, -1);
                SendAway(ship);
                c.Outcome = "THE OLD PIRATE CODE WORKS - THEY STAND DOWN";
                return null;
            }, visible: c => DialogueMemory.Has(c.Cmd, DialogueMemory.PirateCode)),
            DialogueTree.Go("Bluff: \"Navy convoy escort.\"", null, c =>
            {
                float chance = Math.Clamp(0.2f + c.Cmd.DisplayKills / 100f, 0.2f, 0.75f);
                if (c.Rng.NextSingle() < chance) { SendAway(ship); return "bluffok"; }
                Engage(ship);
                return "bluffbad";
            }),
            DialogueTree.Go("Tell them a joke.", null, c =>
            {
                c.Outcome = "";
                if (c.Rng.NextSingle() < 0.2f) { SendAway(ship); c.Outcome = "THEY LAUGHED SO HARD THEY FORGOT TO ROB YOU"; return "laughok"; }
                Engage(ship);
                return "laughbad";
            }),
            DialogueTree.Go("Come and take it.", "fight", c => { Engage(ship); return null; }));
        t.Add("laughok", captain, c => $"\"{Banter.Joke(c)}\" ...*long silence* ...HA! That's awful. Go on, get out of here before I change my mind.");
        t.Add("laughbad", captain, "...Was that supposed to be funny? Weapons free. For comedy.");
        t.Add("paid", captain, "Pleasure doing business. Fly safe, Drifter - for now.");
        t.Add("code", captain, "...Where'd you learn that? Fine, sibling of the flag. Stay off our lanes.");
        t.Add("bluffok", captain, "A Navy convoy? ...Not worth it. Break off, break off!");
        t.Add("bluffbad", captain, "Navy convoy? I don't see any Navy. I see a lonely Drifter. Weapons free!");
        t.Add("fight", captain, "Brave. Stupid, but brave. Weapons free!");
        return t;
    }

    private DialogueTree BuildPoliceHail(CommanderState cmd, SpaceEntity ship)
    {
        string officer = $"GalCop {ship.Blueprint.Name}";
        bool fugitive = cmd.Status == LegalStatus.Fugitive;
        long fine = PoliceFineTenths(cmd);
        long bribe = PoliceBribeTenths(cmd);
        var t = new DialogueTree { Id = "hail:police", Title = "GALCOP HAIL" };
        string open = fugitive
            ? $"Drifter Mk III, Commander {cmd.Name}: you are a registered FUGITIVE. Cut your engines and prepare to be boarded."
            : $"Drifter Mk III, your transponder is flagged OFFENDER. Pay a {MarketDatabase.FormatCredits(fine)} fine now and we log it as settled.";
        t.Add("start", officer, open,
            DialogueTree.Go($"Pay the {MarketDatabase.FormatCredits(fine)} fine.", "settled", c =>
            {
                c.Cmd.CashTenths -= fine;
                c.Cmd.LegalScore = 0;
                SendAway(ship);
                c.Outcome = "FINE PAID - RECORD CLEAN";
                return null;
            }, visible: _ => !fugitive, disabled: c => c.Cmd.CashTenths < fine ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("Spoof the transponder (scrambler).", "ghost", c =>
            {
                DialogueMemory.Bump(c.Cmd, DialogueMemory.Scrambler, -1);
                SendAway(ship);
                c.Outcome = "TRANSPONDER SPOOFED - THE PATROL LOSES INTEREST";
                return null;
            }, visible: c => DialogueMemory.Has(c.Cmd, DialogueMemory.Scrambler)),
            DialogueTree.Go("\"Captain Ostrava vouches for me.\"", "ostrava", c =>
            {
                DialogueMemory.Bump(c.Cmd, DialogueMemory.PatrolPass, -1);
                SendAway(ship);
                c.Outcome = "THE CAPTAIN'S NAME OPENS THE WAY";
                return null;
            }, visible: c => DialogueMemory.Has(c.Cmd, DialogueMemory.PatrolPass)),
            DialogueTree.Go($"Offer a bribe ({MarketDatabase.FormatCredits(bribe)}).", null, c =>
            {
                float chance = fugitive ? 0.3f : 0.55f;
                if (c.Rng.NextSingle() < chance)
                {
                    c.Cmd.CashTenths -= bribe;
                    SendAway(ship);
                    c.Outcome = $"BRIBE TAKEN: -{MarketDatabase.FormatCredits(bribe)}";
                    return "bribeok";
                }
                c.Cmd.LegalScore += 5;
                Engage(ship);
                c.Outcome = "ATTEMPTED BRIBERY: +5 LEGAL RECORD";
                return "bribebad";
            }, disabled: c => c.Cmd.CashTenths < bribe ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("Run for it.", "run", c => { Engage(ship); return null; }));
        t.Add("settled", officer, "Payment logged. Your record is clear, Commander. Fly lawfully.");
        t.Add("ghost", officer, "...Transponder reads as a Walrus freighter? Must be a sensor ghost. Carry on.");
        t.Add("ostrava", officer, "Ostrava? ...Understood. We never had this conversation, Commander.");
        t.Add("bribeok", officer, "...I didn't see anything. Neither did you. Move along.");
        t.Add("bribebad", officer, "Attempted bribery of a GalCop officer. That's going on your record. Weapons free!");
        t.Add("run", officer, "Target is fleeing. All units, weapons free!");
        return t;
    }

    private DialogueTree BuildTraderHail(CommanderState cmd, SpaceEntity ship, string captain, StarSystem sys)
    {
        var t = new DialogueTree { Id = "hail:trader", Title = "TRADER HAIL" };
        string news = SystemPoi != PoiKind.None
            ? $"Did you know there's a {PointsOfInterest.KindLabel(SystemPoi).ToLowerInvariant()} out near the planet? Not a GalCop port - but they'll let you dock."
            : sys.Government <= 2
                ? "Watch the station lane - raiders have been picking off freighters all week."
                : "Quiet lanes, fair prices. GalCop patrols keep the raiders away. Boring, honestly.";
        t.Add("start", captain, $"Drifter, this is {captain} of the {ship.Blueprint.Name}, inbound for {sys.Name} station. Any news from the lanes?",
            DialogueTree.Go("Share route news.", "news"),
            DialogueTree.Go($"Sell me some fuel? ({MarketDatabase.FormatCredits(TraderFuelCostTenths)} for {TraderFuelTenths / 10} LY)", "fuel", c =>
            {
                c.Cmd.CashTenths -= TraderFuelCostTenths;
                c.Cmd.FuelTenths = Math.Min(c.Cmd.MaxFuelTenths, c.Cmd.FuelTenths + TraderFuelTenths);
                c.Outcome = $"FUEL TRANSFERRED: {(c.Cmd.FuelTenths / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} LY";
                return null;
            }, visible: c => c.Cmd.FuelTenths < c.Cmd.MaxFuelTenths, disabled: c => c.Cmd.CashTenths < TraderFuelCostTenths ? "NOT ENOUGH CREDITS" : null),
            DialogueTree.Go("Drop your cargo or else. (piracy)", null, c =>
            {
                c.Cmd.LegalScore += 5;
                if (c.Rng.NextSingle() < 0.6f)
                {
                    DropCanistersNear(ship, 1 + c.Rng.Next(2), c.Rng.Next(0, 12), 0f);
                    SendAway(ship, 5f);
                    c.Outcome = "THE TRADER DUMPS CARGO AND RUNS (+5 LEGAL RECORD)";
                    return "robbed";
                }
                SendAway(ship, 5f);
                c.Outcome = "THE TRADER RUNS AND CALLS GALCOP (+5 LEGAL RECORD)";
                return "fled";
            }),
            DialogueTree.Go("Heard any good gossip?", "gossip"),
            DialogueTree.Go("Fly safe.", "bye"));
        t.Add("gossip", captain, c => c.Rng.Next(3) switch
        {
            0 => "Ha, plenty. " + Banter.Rumour(c),
            1 => "Caught this on the feed: " + Banter.News(c),
            _ => "Only a joke. " + Banter.Joke(c)
        });
        t.Add("news", captain, $"Thanks, Drifter. Here's one back: {news}");
        t.Add("fuel", captain, "Transferring now. Pay it forward some day.");
        t.Add("robbed", captain, "All right, all right! Take it! Just let us go!");
        t.Add("fled", captain, "Not today, pirate! Mayday, mayday - GalCop, we're under attack!");
        t.Add("bye", captain, "You too. Clear skies, Commander.");
        return t;
    }
}
