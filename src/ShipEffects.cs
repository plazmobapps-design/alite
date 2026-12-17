using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Damage smoke and layered explosions, built on the glow-mist clouds (MistClouds.cs) plus the spark particles:
/// a badly hurt ship trails red-ember smoke, and a kill becomes a white flash, a rolling fireball with secondary
/// blasts, flying spark streaks, two shockwaves and a slow smoke cloud that cools from red to soot.
/// </summary>
public sealed partial class SpaceWorld
{
    /// <summary>Hull damage (0..1) above which a ship starts to smoke.</summary>
    public const float SmokeDamageThreshold = 0.45f;
    private const int MaxSmokeClouds = 140;       // explosions may exceed this, damage smoke never does

    private static readonly Color EmberOrange = new(255, 150, 50, 255);
    public static readonly Vector3 SmokeHot = new(1.0f, 0.34f, 0.10f);
    private static readonly Vector3 SmokeCool = new(0.42f, 0.05f, 0.03f);

    private static float HullDamage(SpaceEntity e) =>
        1f - Math.Clamp(e.Energy / Math.Max(1f, e.Blueprint.MaxEnergy), 0f, 1f);

    private static bool CanSmoke(SpaceEntity e) =>
        !e.IsStation && !e.IsDerelictStation && !e.IsMissile && !e.IsCanister && !e.IsRock && !e.IsCloaked
        && !HasThargoidMist(e.Type);

    private void UpdateDamageSmoke(float dt)
    {
        foreach (var e in Entities)
        {
            if (!CanSmoke(e)) continue;
            float dmg = HullDamage(e);
            if (dmg < SmokeDamageThreshold || e.Position.LengthSquared() > 7000f * 7000f) { e.SmokeTimer = 0f; continue; }

            e.SmokeTimer -= dt;
            if (e.SmokeTimer > 0f) continue;
            float severity = Math.Clamp((dmg - SmokeDamageThreshold) / (1f - SmokeDamageThreshold), 0f, 1f);
            e.SmokeTimer = 0.32f - 0.22f * severity + _rng.NextSingle() * 0.06f;
            if (MistClouds.Count >= MaxSmokeClouds) continue;

            float r = e.Blueprint.BoundingRadius;
            Vector3 jitter = new(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f);
            Vector3 at = e.Position - e.Nose * r * 0.55f + jitter * r * 0.5f;
            // Puffs stay where they were emitted, so a moving ship draws a trail; they drift slowly apart.
            SpawnMistCloud(at, r * (0.32f + 0.18f * severity), SmokeHot,
                life: 1.3f + 0.9f * severity + _rng.NextSingle() * 0.4f,
                intensity: 0.5f + 0.45f * severity,
                expand: 2.6f,
                swirl: 0.6f,
                drift: jitter * 30f - e.Nose * 12f,
                colorEnd: SmokeCool);

            // Near death: sparks spit out of the wound.
            if (severity > 0.55f && _rng.NextSingle() < severity * 0.6f)
                SpawnExplosion(at, EmberOrange, 2 + (int)(severity * 3f), speedScale: 0.45f);
        }
    }

    /// <summary>A layered explosion for a destroyed entity, sized by its hull and coloured by what it was.</summary>
    private void SpawnShipExplosion(SpaceEntity v)
    {
        Vector3 pos = v.Position;
        float r = MathF.Max(8f, v.Blueprint.BoundingRadius);
        bool thargoid = HasThargoidMist(v.Type);
        bool rock = v.IsRock;
        bool small = v.IsMissile || v.IsCanister;
        bool big = r > 140f;

        // Palettes: flash -> fireball -> smoke, each cooling over its life.
        Vector3 flashA, flashB, fireA, fireB, smokeA, smokeB;
        Color sparkCol, ringA, ringB;
        if (thargoid)
        {
            flashA = new(0.85f, 1f, 0.85f); flashB = new(0.35f, 1f, 0.45f);
            fireA = new(0.45f, 1f, 0.5f); fireB = new(0.05f, 0.45f, 0.18f);
            smokeA = new(0.15f, 0.5f, 0.2f); smokeB = new(0.03f, 0.12f, 0.05f);
            sparkCol = C64Palette.LightGreen; ringA = C64Palette.LightGreen; ringB = C64Palette.Green;
        }
        else if (rock)
        {
            flashA = new(1f, 0.9f, 0.7f); flashB = new(0.9f, 0.55f, 0.3f);
            fireA = new(0.85f, 0.6f, 0.4f); fireB = new(0.35f, 0.22f, 0.15f);
            smokeA = new(0.35f, 0.28f, 0.22f); smokeB = new(0.1f, 0.08f, 0.07f);
            sparkCol = EmberOrange; ringA = C64Palette.LightGrey; ringB = C64Palette.Grey;
        }
        else
        {
            flashA = new(1f, 0.97f, 0.82f); flashB = new(1f, 0.62f, 0.2f);
            fireA = new(1f, 0.72f, 0.28f); fireB = new(0.75f, 0.12f, 0.03f);
            smokeA = new(0.5f, 0.13f, 0.05f); smokeB = new(0.12f, 0.03f, 0.02f);
            sparkCol = C64Palette.Yellow; ringA = C64Palette.Yellow; ringB = C64Palette.White;
        }

        Vector3 RandDir()
        {
            Vector3 d = new(_rng.NextSingle() * 2f - 1f, _rng.NextSingle() * 2f - 1f, _rng.NextSingle() * 2f - 1f);
            return d.LengthSquared() < 1e-4f ? Vector3.UnitY : Vector3.Normalize(d);
        }
        Vector3 momentum = v.Nose * MathF.Min(v.Speed, 200f) * 0.25f;

        // 1. White-hot flash
        SpawnMistCloud(pos, r * (small ? 1.4f : 1.8f), flashA, life: 0.32f, intensity: 2.2f, expand: 1.9f,
            swirl: 0.15f, colorEnd: flashB);

        // 2. Rolling fireball lobes, plus delayed secondary blasts around the hull
        int lobes = small ? 1 : big ? 5 : 3;
        for (int i = 0; i < lobes; i++)
        {
            SpawnMistCloud(pos + RandDir() * r * 0.45f, r * (small ? 0.9f : 1.15f), fireA,
                life: 1.0f + _rng.NextSingle() * 0.6f, intensity: 1.35f, expand: 2.5f + _rng.NextSingle(),
                swirl: 0.85f, drift: momentum + RandDir() * r * 0.35f, colorEnd: fireB);
        }
        int secondaries = small ? 0 : big ? 4 : 2;
        for (int i = 0; i < secondaries; i++)
        {
            Vector3 at = pos + RandDir() * r * (0.6f + _rng.NextSingle() * 0.5f);
            float delay = 0.18f + i * 0.17f + _rng.NextSingle() * 0.12f;
            SpawnMistCloud(at, r * 0.55f, flashA, life: 0.25f, intensity: 1.8f, expand: 1.7f, swirl: 0.2f,
                colorEnd: flashB, delay: delay);
            SpawnMistCloud(at, r * 0.7f, fireA, life: 0.9f + _rng.NextSingle() * 0.4f, intensity: 1.2f, expand: 2.2f,
                swirl: 0.8f, drift: momentum + RandDir() * r * 0.4f, colorEnd: fireB, delay: delay);
        }

        // 3. Slow smoke that outlives the fire
        if (!small)
        {
            for (int i = 0; i < (big ? 3 : 2); i++)
            {
                SpawnMistCloud(pos + RandDir() * r * 0.3f, r * 1.3f, smokeA,
                    life: 4.5f + _rng.NextSingle() * 2f, intensity: 0.55f, expand: 3.2f, swirl: 0.5f,
                    drift: momentum * 0.6f + RandDir() * r * 0.15f, colorEnd: smokeB, delay: 0.15f);
            }
        }

        // 4. Spark streaks and hull fragments
        int sparks = small ? 14 : Math.Clamp((int)v.Blueprint.ExplosionCount * 2, 36, 90);
        SpawnExplosion(pos, sparkCol, sparks, speedScale: small ? 0.8f : 1.35f);
        SpawnExplosion(pos, C64Palette.White, small ? 4 : 12, speedScale: 2.2f);

        // 5. Shockwaves: a fast bright ring and a wide slow one
        Shockwaves.Add(new ShockwaveRing { Pos = pos, Radius = 8f, MaxRadius = r * 2.6f, Life = 0.45f, MaxLife = 0.45f, Color = ringA });
        if (!small)
            Shockwaves.Add(new ShockwaveRing { Pos = pos, Radius = 8f, MaxRadius = r * 5.0f, Life = 1.1f, MaxLife = 1.1f, Color = ringB });

        // 6. Close kills rattle the cockpit
        float dist = pos.Length();
        float shakeRange = 1200f + r * 8f;
        if (dist < shakeRange && !small)
            TriggerShake(0.25f + (big ? 0.25f : 0f), (big ? 9f : 5f) * (1f - dist / shakeRange));
    }

    /// <summary>Spark particles as glowing streaks along their velocity (additive), instead of flat dots.</summary>
    private void RenderExplosionSparks(float cx, float cy, float fov)
    {
        if (Explosions.Count == 0) return;
        Raylib.BeginBlendMode(BlendMode.Additive);
        foreach (var p in Explosions)
        {
            Vector3 head = WorldToViewSpace(p.Pos);
            if (head.Z <= 12f) continue;
            float frac = Math.Clamp(p.Life / p.MaxLife, 0f, 1f);
            Vector3 tail = WorldToViewSpace(p.Pos - p.Vel * (0.035f + 0.05f * frac));
            if (tail.Z <= 12f) tail = head;
            Vector2 h = new(cx + head.X * fov / head.Z, cy - head.Y * fov / head.Z);
            Vector2 t = new(cx + tail.X * fov / tail.Z, cy - tail.Y * fov / tail.Z);
            float w = Math.Clamp(p.Size * (420f / head.Z), 1f, 5f);
            byte a = (byte)Math.Clamp((int)(255f * frac), 30, 255);
            Raylib.DrawLineEx(t, h, w * 1.8f, C64Palette.WithAlpha(p.Color, (byte)(a / 3)));
            Raylib.DrawLineEx(t, h, w * 0.7f, C64Palette.WithAlpha(p.Color, a));
            Raylib.DrawCircleV(h, w * 0.6f, C64Palette.WithAlpha(C64Palette.White, a));
        }
        Raylib.EndBlendMode();
    }
}
