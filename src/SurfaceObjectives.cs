using System.Numerics;

namespace Alite;

/// <summary>What a mission asks the commander to do on foot at a landing site.</summary>
public enum SurfaceTask
{
    None,
    /// <summary>Pick up a mission item and beam it up (lost if you die or abort).</summary>
    Retrieve,
    /// <summary>Free kneeling captives ([E]); each one is teleported to the ship at once.</summary>
    Rescue,
    /// <summary>Kill a named, armoured commander and their guards.</summary>
    Eliminate,
    /// <summary>Plant demolition charges ([E]) at the marked points.</summary>
    Sabotage,
    /// <summary>A Kryll is guaranteed to arrive: destroy it.</summary>
    BugHunt,
    /// <summary>Kill a number of hostiles at the site in one trip.</summary>
    Purge
}

/// <summary>One mission objective at this site (built from the commander's active missions).</summary>
public sealed class SurfaceObjective
{
    public string MissionId = "";
    public string MissionTitle = "";
    public SurfaceTask Task;
    public string Label = "";
    public SurfaceZone Zone;
    public int Need = 1;
    public int Have;
    public SurfaceEnemy? Target;
    public bool Complete => Have >= Need;
    /// <summary>Retrieve objectives only count once the item is beamed up.</summary>
    public bool NeedsExtraction => Task == SurfaceTask.Retrieve;

    public string Verb => Task switch
    {
        SurfaceTask.Retrieve => "RECOVER",
        SurfaceTask.Rescue => "FREE",
        SurfaceTask.Eliminate => "ELIMINATE",
        SurfaceTask.Sabotage => "PLANT",
        SurfaceTask.BugHunt => "DESTROY",
        SurfaceTask.Purge => "KILL",
        _ => ""
    };

    public string HudLine
    {
        get
        {
            string where = Zone switch { SurfaceZone.Factory => " (FACTORY)", SurfaceZone.Cave => " (CAVE)", _ => "" };
            string count = Need > 1 ? $" {Math.Min(Have, Need)}/{Need}" : "";
            string lbl = Task == SurfaceTask.Purge ? "HOSTILES" : Label;
            if (Complete && NeedsExtraction) return $"BEAM UP THE {Label}";
            if (Complete) return $"DONE: {Verb} {lbl}{count}";
            return $"{Verb} {lbl}{count}{where}";
        }
    }
}

/// <summary>A marked spot that belongs to an objective: the item, a captive, or a charge point.</summary>
public sealed class SurfaceObjectivePoint
{
    public SurfaceObjective Owner = null!;
    public SurfaceZone Zone;
    public Vector3 Pos;
    public float Yaw;
    public bool Done;
    /// <summary>Expedition time when it was done (beam-out / charge arming effects).</summary>
    public float DoneAt = -1f;
    public int Seed;
}

public sealed partial class SurfaceExpedition
{
    public List<SurfaceObjective> Objectives { get; } = [];
    public List<SurfaceObjectivePoint> ObjectivePoints { get; } = [];
    public bool HasObjectives => Objectives.Count > 0;
    public int ObjectivesComplete => Objectives.Count(o => o.Complete);

    /// <summary>Turns each active mission with a pending ground task in this system into objectives, items and guards.</summary>
    private void BuildObjectives(CommanderState cmd, StarSystem system)
    {
        foreach (var m in cmd.ActiveMissions)
        {
            if (!MissionEngine.GroundPending(m) || m.GalaxyNumber != cmd.GalaxyNumber || m.GroundSystemIndex != system.Index) continue;
            AddObjective(m.MissionId, m.Title, m.GroundTask, m.GroundZone, m.GroundLabel, m.GroundCount);
        }
    }

    /// <summary>Adds one objective and populates the site for it (public for tests and the shots tool).</summary>
    public SurfaceObjective AddObjective(string missionId, string title, SurfaceTask task, SurfaceZone zone, string label, int count)
    {
        if (task is SurfaceTask.BugHunt) zone = SurfaceZone.Surface;   // Kryll only drop in under open sky
        var o = new SurfaceObjective
        {
            MissionId = missionId, MissionTitle = title, Task = task, Zone = zone,
            Label = string.IsNullOrEmpty(label) ? DefaultLabel(task) : label.ToUpperInvariant()
        };
        switch (task)
        {
            case SurfaceTask.Retrieve:
            {
                var p = AddPoint(o, ObjectiveSpots(zone, 1)[0]);
                GuardSpot(zone, p.Pos, 2);
                break;
            }
            case SurfaceTask.Rescue:
            {
                o.Need = Math.Clamp(count, 1, 4);
                foreach (var s in ObjectiveSpots(zone, o.Need))
                {
                    var p = AddPoint(o, s);
                    GuardSpot(zone, p.Pos, 1);
                }
                break;
            }
            case SurfaceTask.Sabotage:
            {
                o.Need = Math.Clamp(count, 1, 5);
                foreach (var s in ObjectiveSpots(zone, o.Need)) AddPoint(o, s);
                break;
            }
            case SurfaceTask.Eliminate:
            {
                Vector3 s = ObjectiveSpots(zone, 1)[0];
                var t = SpawnEnemy(SurfaceEnemyKind.Heavy, s.X, s.Z, zone);
                t.MissionTarget = true;
                t.TargetName = o.Label;
                t.Hp = t.MaxHp = t.MaxHp * 3.2f;
                o.Target = t;
                GuardSpot(zone, s, zone == SurfaceZone.Surface ? 3 : 2);
                break;
            }
            case SurfaceTask.BugHunt:
                ThargoidAt = ThargoidArrived ? ThargoidAt : 25f + (float)_rng.NextDouble() * 20f;
                break;
            case SurfaceTask.Purge:
                o.Need = Math.Max(4, count);
                break;
        }
        Objectives.Add(o);
        return o;
    }

    private static string DefaultLabel(SurfaceTask t) => t switch
    {
        SurfaceTask.Retrieve => "DATA CORE",
        SurfaceTask.Rescue => "HOSTAGES",
        SurfaceTask.Eliminate => "WARLORD",
        SurfaceTask.Sabotage => "CHARGES",
        SurfaceTask.BugHunt => "KRYLL",
        _ => "HOSTILES"
    };

    private SurfaceObjectivePoint AddPoint(SurfaceObjective o, Vector3 at)
    {
        Vector3 away = (o.Zone == SurfaceZone.Surface ? PadPos : (o.Zone == SurfaceZone.Factory ? Factory : Cave).EntrancePos) - at;
        var p = new SurfaceObjectivePoint
        {
            Owner = o, Zone = o.Zone, Pos = at, Seed = _rng.Next(1000),
            Yaw = MathF.Atan2(away.X, away.Z) + ((float)_rng.NextDouble() - 0.5f) * 0.8f
        };
        ObjectivePoints.Add(p);
        return p;
    }

    /// <summary>Free floor spots for objectives: deep inside an interior, or out in the basin on dry ground.</summary>
    private List<Vector3> ObjectiveSpots(SurfaceZone zone, int n)
    {
        var used = ObjectivePoints.Where(p => p.Zone == zone).Select(p => p.Pos)
            .Concat(Relics.Where(r => r.Zone == zone).Select(r => r.Pos)).ToList();
        var result = new List<Vector3>();
        if (zone != SurfaceZone.Surface)
        {
            var inter = zone == SurfaceZone.Factory ? Factory : Cave;
            var cands = inter.SpawnSpots.Append(inter.BossSpot).Concat(inter.CrateSpots)
                .Where(c => !inter.SolidAt(c.X, c.Z))
                .OrderByDescending(c => Vector3.Distance(c, inter.EntrancePos) + (float)_rng.NextDouble() * 12f).ToList();
            foreach (var c in cands)
            {
                if (result.Count >= n) break;
                if (used.Concat(result).Any(u => Vector3.Distance(u, c) < 5f)) continue;
                if (Vector3.Distance(c, inter.EntrancePos) < inter.Cell * 1.5f) continue;
                result.Add(c with { Y = inter.FloorAt(c.X, c.Z) });
            }
            // Tiny interiors: double up next to spots already taken
            if (cands.Count == 0) cands.Add(inter.RelicPos);
            for (int k = 0; result.Count < n; k++)
            {
                Vector3 c = cands[k % cands.Count] + new Vector3(k % 2 == 0 ? 1.1f : -1.1f, 0f, 0.8f);
                if (inter.SolidAt(c.X, c.Z)) c = cands[k % cands.Count];
                result.Add(c with { Y = inter.FloorAt(c.X, c.Z) });
            }
            return result;
        }
        for (int tries = 0; result.Count < n && tries < 400; tries++)
        {
            var (x, z) = RandomSpot(_rng, 60f, 55f);
            if (!GoodGround(x, z, 0.3f) && tries < 300) continue;
            Vector3 c = GroundPoint(x, z);
            if (used.Concat(result).Any(u => Vector3.Distance(u, c) < (n > 1 ? 14f : 30f)) && tries < 300) continue;
            // Keep multi-point jobs (charges, captives) in one neighbourhood
            if (result.Count > 0 && Vector3.Distance(result[0], c) > 70f && tries < 300) continue;
            result.Add(c);
            Props.RemoveAll(pp => pp.Kind is SurfacePropKind.Flora or SurfacePropKind.Rock or SurfacePropKind.Crystal
                && new Vector2(pp.Pos.X - c.X, pp.Pos.Z - c.Z).Length() < 6f);
        }
        while (result.Count < n) result.Add(GroundPoint(30f + result.Count * 4f, 30f));
        return result;
    }

    private void GuardSpot(SurfaceZone zone, Vector3 at, int n)
    {
        for (int k = 0; k < n; k++)
        {
            float a = k * MathF.Tau / Math.Max(1, n) + (float)_rng.NextDouble();
            float d = zone == SurfaceZone.Surface ? 7f + (float)_rng.NextDouble() * 5f : 2.2f;
            float x = at.X + MathF.Cos(a) * d, z = at.Z + MathF.Sin(a) * d;
            if (zone != SurfaceZone.Surface && (zone == SurfaceZone.Factory ? Factory : Cave).SolidAt(x, z)) { x = at.X; z = at.Z; }
            var kind = zone switch
            {
                SurfaceZone.Cave => k % 2 == 0 ? SurfaceEnemyKind.Spitter : SurfaceEnemyKind.Stalker,
                SurfaceZone.Factory => k % 3 == 2 ? SurfaceEnemyKind.Heavy : SurfaceEnemyKind.Raider,
                _ => k % 3 == 2 ? SurfaceEnemyKind.Sniper : SurfaceEnemyKind.Raider
            };
            var e = SpawnEnemy(kind, x, z, zone);
            e.AwareTimer = 0f;
        }
    }

    /// <summary>Pick-ups and [E] interactions for objective points. Returns true when it used the [E] press.</summary>
    private bool UpdateObjectives(bool use)
    {
        if (Objectives.Count == 0) return false;
        bool usedKey = false;
        foreach (var p in ObjectivePoints)
        {
            if (p.Done || p.Zone != Zone) continue;
            float d = new Vector2(p.Pos.X - Pos.X, p.Pos.Z - Pos.Z).Length();
            if (MathF.Abs(p.Pos.Y - Pos.Y) > 3f) continue;
            var o = p.Owner;
            switch (o.Task)
            {
                case SurfaceTask.Retrieve when d < 2.6f:
                    MarkPoint(p);
                    SetMessage($"{o.Label} SECURED - BEAM IT UP FROM THE PAD", 3.5f);
                    Events.Add(new SurfaceEvent(SurfaceSfx.Objective, 0f, 0f));
                    break;
                case SurfaceTask.Rescue when d < 2.4f:
                    UsePrompt = "[E] FREE THE CAPTIVE";
                    if (use && !usedKey)
                    {
                        usedKey = true;
                        MarkPoint(p);
                        int left = o.Need - o.Have;
                        SetMessage(left > 0 ? $"CAPTIVE TELEPORTED TO THE SHIP - {left} LEFT" : $"ALL {o.Label} SAFE ABOARD!", 3f);
                        Events.Add(new SurfaceEvent(SurfaceSfx.Teleport, 0f, 0f));
                        if (left == 0) Events.Add(new SurfaceEvent(SurfaceSfx.Objective, 0f, 0f));
                    }
                    break;
                case SurfaceTask.Sabotage when d < 2.4f:
                    UsePrompt = "[E] PLANT CHARGE";
                    if (use && !usedKey)
                    {
                        usedKey = true;
                        MarkPoint(p);
                        int left = o.Need - o.Have;
                        SetMessage(left > 0 ? $"CHARGE ARMED - {left} TO GO" : "ALL CHARGES ARMED - THEY BLOW WHEN YOU BEAM UP", 3f);
                        Events.Add(new SurfaceEvent(left > 0 ? SurfaceSfx.Plant : SurfaceSfx.Objective, 0f, 0f));
                    }
                    break;
            }
        }
        foreach (var o in Objectives)
            if (o.Task == SurfaceTask.Purge && !o.Complete)
            {
                o.Have = Kills;
                if (o.Complete)
                {
                    SetMessage($"SITE PURGED: {o.Need} HOSTILES DOWN", 3f);
                    Events.Add(new SurfaceEvent(SurfaceSfx.Objective, 0f, 0f));
                }
            }
        return usedKey;
    }

    private void MarkPoint(SurfaceObjectivePoint p)
    {
        p.Done = true;
        p.DoneAt = Elapsed;
        p.Owner.Have++;
    }

    /// <summary>Called from <see cref="KillEnemy"/>: named targets and the Kryll mothership.</summary>
    private void ObjectiveKill(SurfaceEnemy e)
    {
        foreach (var o in Objectives)
        {
            if (o.Complete) continue;
            if ((o.Task == SurfaceTask.Eliminate && o.Target == e) || (o.Task == SurfaceTask.BugHunt && e.Kind == SurfaceEnemyKind.Thargoid))
            {
                o.Have = o.Need;
                SetMessage(o.Task == SurfaceTask.Eliminate ? $"TARGET DOWN: {o.Label}" : "KRYLL PURGED - OBJECTIVE COMPLETE", 3.5f);
                Events.Add(new SurfaceEvent(SurfaceSfx.Objective, 0f, 0f));
            }
        }
    }

    /// <summary>Marks finished ground tasks on the missions. Items need a clean beam-up; the rest count however you leave.</summary>
    private string ApplyObjectiveResults(CommanderState cmd)
    {
        if (Objectives.Count == 0) return "";
        bool clean = End is SurfaceEnd.Recalled or SurfaceEnd.TimeUp;
        var parts = new List<string>();
        foreach (var o in Objectives)
        {
            var m = cmd.ActiveMissions.FirstOrDefault(x => x.MissionId == o.MissionId);
            if (m == null) continue;
            if (!o.Complete || (o.NeedsExtraction && !clean))
            {
                if (o.Complete) parts.Add($"{o.Label} LOST");
                continue;
            }
            MissionEngine.CompleteGroundTask(m);
            parts.Add($"GROUND OP DONE: {m.Title}");
        }
        return parts.Count == 0 ? "" : " | " + string.Join(" | ", parts);
    }
}
