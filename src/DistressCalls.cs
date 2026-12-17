using System.Numerics;

namespace Alite;

/// <summary>
/// Random in-flight encounter: a trader under pirate attack hails for help. Kill every attacker while the
/// trader is still alive and it pays a reward; let it die and the pirates come for you next.
/// </summary>
public sealed partial class SpaceWorld
{
    /// <summary>Chance a random encounter is a distress call (outside witchspace, one at a time).</summary>
    public const float DistressChance = 0.16f;

    private int _distressVictimId = -1;
    private readonly List<int> _distressAttackerIds = [];
    private long _distressRewardTenths;
    private string _distressCaptain = "";
    private string _distressShip = "";

    public bool DistressActive => _distressVictimId >= 0;
    public long DistressRewardTenths => _distressRewardTenths;
    public SpaceEntity? DistressVictim => _distressVictimId < 0 ? null : Entities.FirstOrDefault(e => e.Id == _distressVictimId);
    public IEnumerable<SpaceEntity> DistressAttackers => Entities.Where(e => _distressAttackerIds.Contains(e.Id));

    private static readonly ShipType[] DistressVictims =
    [
        ShipType.CobraMk3, ShipType.Python, ShipType.Boa, ShipType.Transporter, ShipType.ImperialCourier,
        ShipType.MuleFreighter, ShipType.MantaLiner, ShipType.Anaconda
    ];

    private static readonly ShipType[] DistressRaiders =
    [
        ShipType.Sidewinder, ShipType.Mamba, ShipType.Krait, ShipType.Adder, ShipType.Gecko, ShipType.CobraMk1, ShipType.EagleMk2
    ];

    private static readonly ShipType[] DistressHeavyRaiders =
    [
        ShipType.AspMk2, ShipType.FerDeLance, ShipType.Vulture, ShipType.KraitMk2
    ];

    private void ResetDistress()
    {
        _distressVictimId = -1;
        _distressAttackerIds.Clear();
        _distressRewardTenths = 0;
    }

    /// <summary>Spawns a trader being attacked by 1-3 pirates a few km ahead, and opens its MAYDAY hail.</summary>
    public SpaceEntity? SpawnDistressCall(StarSystem sys, CommanderState cmd)
    {
        if (DistressActive || InWitchspace) return null;
        Vector3 pos = PickFarApproachPosition(3600f, 4600f, preferFlank: true);
        var victim = SpawnShip(DistressVictims[_rng.Next(DistressVictims.Length)], pos, hostile: false);
        victim.Speed = 45f;
        var station = Entities.FirstOrDefault(e => e.IsStation);
        Vector3 toSafety = (station?.Position ?? PlanetPos) - pos;
        if (toSafety.LengthSquared() > 1f) { victim.Nose = Vector3.Normalize(toSafety); RebuildBasisFromNose(victim); }

        // Lawless systems send more and nastier pirates
        int count = 1 + _rng.Next(sys.Government <= 2 ? 3 : 2);
        int tier = Math.Clamp(cmd.StandingTier, 1, 5);
        for (int k = 0; k < count; k++)
        {
            bool heavy = tier >= 3 && _rng.NextSingle() < 0.35f;
            var type = heavy ? DistressHeavyRaiders[_rng.Next(DistressHeavyRaiders.Length)] : DistressRaiders[_rng.Next(DistressRaiders.Length)];
            float a = k * MathF.Tau / count + _rng.NextSingle();
            Vector3 off = victim.Side * (MathF.Cos(a) * 1000f) + victim.Roof * (MathF.Sin(a) * 600f) - victim.Nose * 500f;
            var r = SpawnShip(type, pos + off, hostile: true, "PIRATE RAID");
            r.Callsign = "RAIDER";
            SetRaidPrey(r, victim);
            _distressAttackerIds.Add(r.Id);
        }

        _distressVictimId = victim.Id;
        _distressShip = victim.Blueprint.Name.ToUpperInvariant();
        victim.Callsign = $"MAYDAY {_distressShip}";
        long baseTenths = (120 + count * 110) * 10L;
        float standing = MissionEngine.RewardScaleForTier(tier) * 2.2f;   // a rookie earns ~70%, a legend ~220%
        _distressRewardTenths = DifficultyRules.ScaleReward((long)Math.Round(baseTenths * standing / 10.0) * 10, cmd.Difficulty);

        if (OpenHail(HailKind.Distress, victim, cmd, sys) is { } hail) _distressCaptain = hail.Captain;
        else
        {
            _distressCaptain = _distressShip;
            SetMessage($"MAYDAY: {_distressShip} UNDER PIRATE ATTACK - {count} RAIDER{(count > 1 ? "S" : "")}! REWARD {MarketDatabase.FormatCredits(_distressRewardTenths)}", 4f);
        }
        _audio.PlayAlert();
        return victim;
    }

    /// <summary>Pays out once every attacker is gone and the trader survived; reports the loss otherwise.</summary>
    private void UpdateDistress(CommanderState cmd)
    {
        if (!DistressActive) return;
        var victim = DistressVictim;
        bool attackersLeft = Entities.Any(e => _distressAttackerIds.Contains(e.Id) && e.Hostile);
        if (victim == null)
        {
            SetMessage($"{_distressShip} IS LOST - THE DISTRESS CALL FALLS SILENT", 3.6f);
            if (Hail?.Kind == HailKind.Distress) ClearHail();
            ResetDistress();
            return;
        }
        if (attackersLeft) return;

        long pay = _distressRewardTenths;
        cmd.CashTenths += pay;
        cmd.KillPoints += 2 + _distressAttackerIds.Count;
        cmd.LegalScore = Math.Max(0, cmd.LegalScore - 3);
        SetMessage($"{_distressCaptain.ToUpperInvariant()}: \"YOU SAVED OUR LIVES, COMMANDER!\" +{MarketDatabase.FormatCredits(pay)}", 4.5f);
        _audio.PlayDockChime();
        if (Hail?.EntityId == victim.Id) ClearHail();
        victim.Callsign = "";
        SendAway(victim, 9f);
        ResetDistress();
    }

    private DialogueTree BuildDistressHail(CommanderState cmd, SpaceEntity ship, string captain)
    {
        int raiders = _distressAttackerIds.Count;
        string reward = MarketDatabase.FormatCredits(_distressRewardTenths);
        var t = new DialogueTree { Id = "hail_distress", Title = "MAYDAY" };
        t.Add("start", captain,
            $"MAYDAY, MAYDAY! This is the {ship.Blueprint.Name} - {raiders} pirate{(raiders > 1 ? "s are" : " is")} cutting us apart! Shields failing! Commander, help us and I'll pay {reward}!",
            DialogueTree.Go("\"Hold on - I'm coming in!\"", "coming", c => { c.Outcome = "KILL THE RAIDERS BEFORE THE TRADER DIES"; return null; }),
            DialogueTree.Go("\"What's in it for me?\"", "pay"),
            DialogueTree.Go("\"Sorry. You're on your own.\"", "refuse", c => { c.Outcome = "YOU IGNORE THE MAYDAY"; return null; }));
        t.Add("pay", captain,
            $"{reward}, every credit I have left - the moment the last raider is scrap! Please, hurry!",
            DialogueTree.Go("\"Deal. Hang on!\"", "coming", c => { c.Outcome = "KILL THE RAIDERS BEFORE THE TRADER DIES"; return null; }),
            DialogueTree.Go("\"Not worth it.\"", "refuse", c => { c.Outcome = "YOU IGNORE THE MAYDAY"; return null; }));
        t.Add("coming", captain, "Thank the stars! We'll keep jinking - just get them off us!");
        t.Add("refuse", captain, "Then may your own shields hold better than ours. Ship's log: nobody came.");
        return t;
    }
}
