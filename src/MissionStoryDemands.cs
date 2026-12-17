using System.Numerics;

namespace Alite;

/// <summary>
/// Extra demands layered onto the Main Story acts so each step is a real set-piece rather than a single
/// fly-in: bodyguard wings around every target, a "shake your tail" condition on the Act I delivery,
/// and longer story scans that are jammed while hostile mission ships are close.
/// </summary>
public static partial class MissionEngine
{
    /// <summary>Seconds of uninterrupted close-range scanning a scan objective needs.</summary>
    public static float ScanSecondsFor(MissionInstance? m) =>
        m != null && m.StoryArcId == "MAIN" ? 5f + m.StoryAct * 0.5f : 3f;

    /// <summary>Hostile mission ships within this range jam story scans to half speed.</summary>
    public const float StoryScanJamRange = 1500f;

    private static readonly (ShipType Type, string Call, int Count)[][] MainActWings =
    [
        [],
        [(ShipType.EagleMk2, "BLACK-OPS HOUND", 1)],                                         // Act I: a pair of hounds
        [(ShipType.Sidewinder, "SCAVENGER WING", 2)],                                        // Act II
        [(ShipType.Vulture, "OMEGA CONDOR", 1), (ShipType.OmegaWraith, "OMEGA WRAITH", 1)], // Act III
        [(ShipType.AspMk2, "OMEGA OUTRIDER", 2)],                                            // Act IV
        [(ShipType.Vulture, "OMEGA STRIKER", 1), (ShipType.OmegaWraith, "OMEGA WRAITH", 1)], // Act V
        [(ShipType.Thargon, "REAPER DRONE", 3)],                                             // Act VI
        [(ShipType.ImperialClipper, "OMEGA ESCORT", 1), (ShipType.OmegaWraith, "OMEGA ACE", 2)] // Act VII
    ];

    /// <summary>One line appended to each Main Story briefing describing the extra demand.</summary>
    private static string MainActDemandLine(int act) => act switch
    {
        1 => " Two hounds are on your tail - destroy them before you dock, or you lead Omega straight to the contact.",
        2 => " The Persephone's hull still drifts there, dark for six centuries - and a scavenger wing is picking it clean.",
        3 => " Omega knows: once the clock starts, an Omega Condor and a Wraith stealth fighter will hunt you through the course. Don't stop to fight.",
        4 => " The Garrotte flies with two Kestrel outriders.",
        5 => " An Omega Wraith - Section Omega's black-ops stealth fighter - rides with the Corvette. If my Bison dies, it's over.",
        6 => " The Seed Spire is a living crystal three hundred metres tall, grown out of a Reaper hive that never stops launching drones. The resonance takes a long, steady scan.",
        _ => " The Lynx flies with a Clipper and two Omega Wraith aces."
    };

    /// <summary>The Main Story wing for an act (chasers in the Act III race, Corvette escorts in Act V).</summary>
    private static void SpawnStoryWing(MissionInstance m, SpaceWorld world, Vector3 centre, Vector3 spread)
    {
        int n = 0;
        foreach (var (type, call, count) in MainActWings[Math.Clamp(m.StoryAct, 1, 7)])
            for (int i = 0; i < count; i++, n++)
                SpawnMissionShip(world, type, m, centre + spread * (n % 2 == 0 ? 1f : -1f) * (1f + n * 0.5f), hostile: true, call).IsMissionEscort = true;
    }

    private static void SpawnMainStoryReinforcements(MissionInstance m, SpaceWorld world)
    {
        int act = Math.Clamp(m.StoryAct, 1, 7);
        int n = 0;
        foreach (var (type, call, count) in MainActWings[act])
        {
            for (int i = 0; i < count; i++, n++)
            {
                float side = n % 2 == 0 ? 1f : -1f;
                var pos = new Vector3(side * (700f + 260f * n), (n % 3 - 1) * 240f, 3000f + 380f * n);
                var e = SpawnMissionShip(world, type, m, pos, hostile: true, call);
                // Act I hounds are what you must kill; everywhere else they are bodyguards that don't count.
                e.IsMissionEscort = act != 1;
            }
        }

        if (act == 2)
        {
            // The Persephone itself: a dark six-century-old ark hull drifting near the crystal
            var wreck = world.SpawnShip(ShipType.PersephoneWreck, new Vector3(1100f, -320f, 3900f), hostile: false, "");
            wreck.Callsign = "CSVS PERSEPHONE [WRECK]";
            wreck.Speed = 0f;
            wreck.RollRate = 0.03f;
        }
        else if (act == 6)
        {
            // The Seed Spire does not fly: it stands, slowly turning
            var spire = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.IsScanTarget);
            if (spire != null) { spire.Speed = 0f; spire.RollRate = 0.08f; spire.Position = new Vector3(260f, 110f, 3200f); }
            // ...grown out of a Reaper hive that keeps launching drones while you scan
            var hive = world.SpawnShip(ShipType.ThargoidHive, new Vector3(-1500f, 420f, 4300f), hostile: false);
            hive.MissionId = m.MissionId;
            hive.IsMissionTarget = true;
            hive.Callsign = "REAPER HIVE";
            hive.Speed = 0f;
            hive.Energy = 1e7f;
        }

        if (act == 1)
        {
            m.IsReadyToTurnIn = false;
            m.MustShakeTail = true;
            world.SetMessage("BLACK-OPS HOUNDS ON YOUR TAIL - SHAKE THEM BEFORE DOCKING!", 3.6f);
        }
    }

    /// <summary>Act I: the delivery only counts once no hounds remain in the system.</summary>
    public const float ReaperHiveWaveSeconds = 22f;
    private static float _reaperWaveTimer;

    /// <summary>Act VI: the Reaper hive guarding the Seed Spire keeps launching Thargon drones while you scan.</summary>
    private static void UpdateReaperHive(float dt, CommanderState cmd, SpaceWorld world)
    {
        var m = cmd.ActiveMissions.FirstOrDefault(x => x.StoryArcId == "MAIN" && x.StoryAct == 6 && !x.IsReadyToTurnIn
                                                       && x.TargetSystemIndex == cmd.CurrentSystemIndex);
        if (m == null || world.IsMissionSiteDormant(m.MissionId)) { _reaperWaveTimer = 0f; return; }
        var hive = world.Entities.FirstOrDefault(e => e.MissionId == m.MissionId && e.Type == ShipType.ThargoidHive);
        if (hive == null) return;
        _reaperWaveTimer += dt;
        if (_reaperWaveTimer < ReaperHiveWaveSeconds) return;
        _reaperWaveTimer = 0f;
        int alive = world.Entities.Count(e => e.MissionId == m.MissionId && e.Hostile);
        if (alive >= 5) return;
        Vector3 mouth = hive.Position - hive.Roof * (hive.Blueprint.BoundingRadius * 0.9f);
        for (int k = 0; k < 2; k++)
        {
            var d = SpawnMissionShip(world, ShipType.Thargon, m, mouth + new Vector3(k == 0 ? -140f : 140f, -60f, 80f), hostile: true, "REAPER DRONE");
            d.IsMissionEscort = true;
        }
        world.SetMessage("THE REAPER HIVE LAUNCHES MORE DRONES!", 2.8f);
    }

    private static void UpdateMainStoryDemands(CommanderState cmd, SpaceWorld world)
    {
        foreach (var m in cmd.ActiveMissions)
        {
            if (m.StoryArcId != "MAIN" || m.StoryAct != 1 || m.IsReadyToTurnIn) continue;
            if (m.Objective != MissionObjectiveKind.DeliverAtTargetStation) continue;
            if (cmd.CurrentSystemIndex != m.TargetSystemIndex || !m.MustShakeTail) continue;
            if (world.Entities.Any(e => e.MissionId == m.MissionId && e.Hostile)) continue;
            m.IsReadyToTurnIn = true;
            world.SetMessage("TAIL SHAKEN - DOCK TO DELIVER THE CIPHER SHARD", 3.6f);
        }
    }

    private static bool IsScanJammed(SpaceEntity scanTarget, SpaceWorld world) =>
        world.Entities.Any(e => e.Hostile && e.MissionId == scanTarget.MissionId
                                && e.Position.Length() < StoryScanJamRange);
}
