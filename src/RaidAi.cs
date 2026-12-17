using System.Numerics;

namespace Alite;

/// <summary>
/// Raiders that attack another ship instead of the player (escorted freighters, traders calling for help).
/// A raider with <see cref="SpaceEntity.PreyEntityId"/> set makes gun runs on that ship until the player
/// hurts it (or flies right into its face): then it turns on the player with the normal dogfight AI.
/// </summary>
public sealed partial class SpaceWorld
{
    /// <summary>Range at which a raider's lasers can hit its prey.</summary>
    public const float RaidGunRange = 1500f;

    private readonly List<SpaceEntity> _preyKilled = [];

    /// <summary>Damage per raider hit on a non-player ship, by difficulty.</summary>
    public float RaidDamagePerHit(SpaceEntity raider)
    {
        float diff = Difficulty switch { Difficulty.Hard => 1.3f, Difficulty.Normal => 1.0f, _ => 0.75f };
        return (3f + raider.Blueprint.LaserPower * 0.3f) * diff;
    }

    /// <summary>Points a raider at a ship to attack (pass null to send it back at the player).</summary>
    public static void SetRaidPrey(SpaceEntity raider, SpaceEntity? prey)
    {
        raider.PreyEntityId = prey?.Id ?? -1;
        raider.Ai = AiState.Approach;
        raider.AiTimer = 0f;
    }

    /// <summary>Flies one frame of a raid on the raider's prey. False = no prey (use the player dogfight AI).</summary>
    private bool TryRaidPrey(SpaceEntity e, float dt)
    {
        if (e.PreyEntityId < 0) return false;
        var prey = Entities.FirstOrDefault(x => x.Id == e.PreyEntityId);
        bool hitByPlayer = e.AiLastEnergy >= 0f && e.Energy < e.AiLastEnergy - 0.5f;
        e.AiLastEnergy = e.Energy;
        bool playerInFace = e.Position.Length() < 650f && _rng.NextSingle() < 0.5f * dt;
        if (prey == null || prey.Energy <= 0f || hitByPlayer || playerInFace)
        {
            e.PreyEntityId = -1;
            e.Ai = AiState.Attack;
            e.AiTimer = 0f;
            if (hitByPlayer && prey != null && string.IsNullOrEmpty(StatusMessage))
                SetMessage($"{e.Blueprint.Name.ToUpperInvariant()} BREAKS OFF ITS RAID AND TURNS ON YOU!", 2.2f);
            return false;
        }

        var bp = e.Blueprint;
        float topSpeed = bp.MaxSpeed * 6.5f;
        float turn = Math.Clamp(0.9f + bp.MaxSpeed * 0.035f - bp.BoundingRadius * 0.003f, 0.7f, 2.4f);
        Vector3 to = prey.Position - e.Position;
        float d = MathF.Max(1f, to.Length());
        Vector3 dir = to / d;
        float gap = d - bp.BoundingRadius - prey.Blueprint.BoundingRadius;
        e.AiTimer += dt;

        Vector3 desired;
        float targetSpeed;
        if (e.Ai == AiState.BreakOff)
        {
            desired = e.AiManeuverDir;
            targetSpeed = topSpeed;
            if (e.AiTimer > 2.6f || gap > 1300f) { e.Ai = AiState.Attack; e.AiTimer = 0f; }
        }
        else
        {
            e.Ai = AiState.Attack;
            // Lead the prey a little and close in for a gun run
            Vector3 lead = prey.Position + prey.Nose * prey.Speed * MathF.Min(1.5f, d / 900f);
            desired = Vector3.Normalize(lead - e.Position);
            targetSpeed = gap > 900f ? topSpeed : topSpeed * 0.8f;
            if (gap < 220f)
            {
                e.Ai = AiState.BreakOff;
                e.AiTimer = 0f;
                e.AiManeuverDir = Vector3.Normalize(RandomPerpendicular(dir, e) * 1.3f + e.Nose * 0.4f);
            }
        }

        // Don't ram the prey, the station or the planet
        if (gap < 120f) desired = Vector3.Normalize(desired - dir * 3f);
        Vector3 fromPlanet = e.Position - PlanetPos;
        float pd = fromPlanet.Length();
        if (pd > 1f && pd < PlanetRadius + 1500f && Vector3.Dot(e.Nose, fromPlanet) < 0f)
            desired = Vector3.Normalize(desired + fromPlanet / pd * 3f);

        SteerEntity(e, desired, turn, dt);
        e.Speed += (targetSpeed - e.Speed) * Math.Min(1f, dt * 1.6f);
        e.Position += e.Nose * e.Speed * dt;

        // Gun run
        float aim = Vector3.Dot(e.Nose, dir);
        if (!e.HoldFire && aim > 0.94f && d < RaidGunRange && e.FireCooldown <= 0f && bp.LaserPower > 0)
        {
            e.FireCooldown = (1.2f + _rng.NextSingle() * 1.2f) * DifficultyRules.EnemyFireInterval(Difficulty);
            Vector3 jitter = new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f) * prey.Blueprint.BoundingRadius;
            Vector3 hitPos = prey.Position + jitter;
            LaserFlashes.Add(new LaserFlash
            {
                Start = e.Position + e.Nose * (bp.BoundingRadius * 0.6f),
                End = hitPos,
                Color = C64Palette.LightRed,
                Timer = 0.14f
            });
            _audio.PlayEnemyLaser(PanFor(e.Position), Math.Clamp(e.Position.Length() / 2500f, 0f, 1f));
            if (_rng.NextSingle() < 0.6f)
            {
                prey.Energy -= RaidDamagePerHit(e);
                prey.HitFlashTimer = 0.15f;
                SpawnExplosion(hitPos, C64Palette.Orange, 3, speedScale: 0.5f);
                if (prey.Energy <= 0f && !_preyKilled.Contains(prey)) _preyKilled.Add(prey);
            }
        }
        return true;
    }

    /// <summary>Destroys ships the raiders killed this frame (after the entity loop, so indices stay valid).</summary>
    private void ResolveRaidCasualties(CommanderState cmd)
    {
        if (_preyKilled.Count == 0) return;
        foreach (var v in _preyKilled)
        {
            int idx = Entities.IndexOf(v);
            if (idx >= 0) DestroyEntity(v, idx, cmd, awardCredit: false);
        }
        _preyKilled.Clear();
    }
}
