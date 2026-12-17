using System.Numerics;

namespace Alite;

public enum SurfaceEnemyKind { Drone, Crawler, Turret, Spitter, Stalker, Swarmer, Brute, Raider, Sniper, Heavy, Thargoid, Thargon, Mech }

public enum SurfaceWeapon { Laser, Scatter, Plasma, Rail }

public enum SurfacePropKind { Rock, Pillar, Crystal, Wreck, Flora, Factory, CaveMouth }

/// <summary>Why the expedition ended.</summary>
public enum SurfaceEnd { None, TimeUp, Recalled, Died, Aborted }

public enum SurfaceSfx { Fire, EnemyFire, PlayerHit, EnemyHit, EnemyDown, Pickup, Tick, Alert, Teleport, Overheat, Denied, Shotgun, Plasma, Rail, Blast, Spit, Rocket, Switch, Ammo, Door, Gunshot, SniperCharge, ThargoidFire, ThargoidArrive, Objective, Plant }

public readonly record struct SurfaceEvent(SurfaceSfx Sfx, float Pan, float Value);

/// <summary>One frame of player input on foot (built from the keyboard and mouse by the game loop).</summary>
public struct SurfaceInput
{
    public Vector2 Move;      // x = strafe right, y = forward
    public Vector2 Look;      // radians: x = yaw right, y = pitch up
    public bool Sprint, Jump, Fire, Recall, Use;
    /// <summary>1..4 picks a weapon (keys 1-4), 0 = no change.</summary>
    public int SelectWeapon;
    /// <summary>+1 / -1 cycles weapons (mouse wheel).</summary>
    public int CycleWeapon;
    public static SurfaceInput None => new();
}

public sealed class SurfaceEnemy
{
    public SurfaceEnemyKind Kind;
    public SurfaceZone Zone;
    public Vector3 Pos;
    public Vector3 Vel;
    public Vector3 Home;
    public float Hp, MaxHp;
    public float FireCd;
    public float Anim;
    public float HitFlash;
    public float StrafeSign = 1f;
    public float Yaw;
    public bool Alive = true;
    public float AttackCd;
    /// <summary>Seconds of alertness left (refreshed by sight or by being shot).</summary>
    public float AwareTimer;
    public int BurstLeft;
    /// <summary>Stalker cloak: 1 = nearly invisible, 0 = fully visible.</summary>
    public float Cloak;
    /// <summary>Sniper aim charge 0..1 (draws the laser sight).</summary>
    public float Charge;
    public float Stride;
    public float LosTimer;
    public bool HasLos;
    /// <summary>Seconds since death (drives the fall animation of troopers).</summary>
    public float DeadTime;
    /// <summary>Muzzle flash / recoil timer, set when this enemy fires.</summary>
    public float ShotFlash;
    /// <summary>A mission's named target (tougher, red-trimmed, marked on the HUD).</summary>
    public bool MissionTarget;
    public string TargetName = "";
    /// <summary>Model variant for kinds with several looks (war mechs); -1 = picked from the spawn point.</summary>
    public int Variant = -1;
    public bool Aware => AwareTimer > 0f;
    public bool IsHumanoid => Kind is SurfaceEnemyKind.Raider or SurfaceEnemyKind.Sniper or SurfaceEnemyKind.Heavy;
    public bool Flies => Kind is SurfaceEnemyKind.Drone or SurfaceEnemyKind.Thargoid or SurfaceEnemyKind.Thargon;
    public bool IsAlien => Kind is SurfaceEnemyKind.Thargoid or SurfaceEnemyKind.Thargon;

    /// <summary>Centre of the body (what shots have to hit).</summary>
    public Vector3 Center => Pos + new Vector3(0f, Kind switch
    {
        SurfaceEnemyKind.Drone or SurfaceEnemyKind.Thargoid or SurfaceEnemyKind.Thargon => 0f,
        SurfaceEnemyKind.Crawler => 0.85f,
        SurfaceEnemyKind.Turret => 1.6f,
        SurfaceEnemyKind.Spitter => 1.0f,
        SurfaceEnemyKind.Stalker => 1.35f,
        SurfaceEnemyKind.Swarmer => 0.3f,
        SurfaceEnemyKind.Brute => 2.7f,
        SurfaceEnemyKind.Heavy => 1.25f,
        SurfaceEnemyKind.Mech => 1.45f,
        _ => 1.15f
    }, 0f);

    public float HitRadius => Kind switch
    {
        SurfaceEnemyKind.Drone => 0.85f,
        SurfaceEnemyKind.Crawler => 1.05f,
        SurfaceEnemyKind.Turret => 0.95f,
        SurfaceEnemyKind.Spitter => 1.05f,
        SurfaceEnemyKind.Stalker => 0.75f,
        SurfaceEnemyKind.Swarmer => 0.42f,
        SurfaceEnemyKind.Brute => 1.9f,
        SurfaceEnemyKind.Heavy => 0.95f,
        SurfaceEnemyKind.Thargoid => 2.6f,
        SurfaceEnemyKind.Thargon => 0.6f,
        SurfaceEnemyKind.Mech => 1.0f,
        _ => 0.75f
    };

    public string Label => MissionTarget ? TargetName : Kind switch
    {
        SurfaceEnemyKind.Drone => "DRONE",
        SurfaceEnemyKind.Crawler => "CRAWLER",
        SurfaceEnemyKind.Turret => "SENTRY TURRET",
        SurfaceEnemyKind.Spitter => "SPITTER",
        SurfaceEnemyKind.Stalker => "STALKER",
        SurfaceEnemyKind.Swarmer => "SWARMER",
        SurfaceEnemyKind.Brute => "BRUTE MECH",
        SurfaceEnemyKind.Raider => "RAIDER",
        SurfaceEnemyKind.Sniper => "SNIPER",
        SurfaceEnemyKind.Thargoid => "KRYLL",
        SurfaceEnemyKind.Thargon => "KRYLLING",
        SurfaceEnemyKind.Mech => "WAR MECH",
        _ => "HEAVY TROOPER"
    };
}

public sealed class SurfaceRelic
{
    public SurfaceZone Zone;
    /// <summary>0 = ruin cache, 1 = factory reactor core, 2 = cave crystal heart, 3 = Kryll artefact.</summary>
    public int Kind;
    public Vector3 Pos;
    public long ValueTenths;
    public bool Taken;
}

public struct SurfaceBolt
{
    public Vector3 Pos, Vel;
    public float Life;
    /// <summary>0 laser bolt, 1 acid glob, 2 rocket, 3 player plasma, 4 grenade, 5 sniper round, 6 raider tracer</summary>
    public int Kind;
    public float Damage;
    public float Splash;
}

/// <summary>Ammo crate, dropped ammo cell or med kit.</summary>
public sealed class SurfacePickup
{
    public SurfaceZone Zone;
    /// <summary>0 ammo crate, 1 small ammo cell, 2 med kit</summary>
    public int Kind;
    public Vector3 Pos;
    public bool Taken;
}

public struct SurfaceProp
{
    public SurfacePropKind Kind;
    public Vector3 Pos;     // base on the ground
    public Vector3 Size;    // full extents
    public float Yaw;
    public float Radius;    // collision radius on the ground plane
    public int Variant;     // model variation (flora: tree / cactus / mushroom ... per biome)
}

/// <summary>Short-lived visual effects (beam traces, sparks, debris).</summary>
public struct SurfaceFx
{
    public Vector3 A, B, Vel;
    public float Life, MaxLife;
    public int Kind;        // 0 = player beam, 1 = spark, 2 = debris, 3 = flash, 4 = smoke puff, 5 = fireball, 6 = acid splash, 7 = rail beam, 8 = shot tracer
}

/// <summary>
/// Heightfield for a ground site: a square basin ringed by mountains, flattened around the teleport pad, shaped by
/// the planet's biome (dunes and mesas, ridged lava fields, glacier valleys, alien spires). The GPU mesh is built
/// from the same float grid with the same triangle split, so feet and terrain always agree.
/// </summary>
public sealed class SurfaceTerrain
{
    public const int N = 257;
    public const float Size = 640f;
    public const float Half = Size * 0.5f;
    public const float Cell = Size / (N - 1);
    public const float PadHeightFrac = 0.24f;
    public readonly float HeightScale;
    /// <summary>Grid heights in metres, row-major [gz * N + gx].</summary>
    public readonly float[] Heights = new float[N * N];
    public readonly int Biome;
    public readonly int Seed;
    /// <summary>0 none, 1 water, 2 lava, 3 acid, 4 frozen lake (walkable).</summary>
    public readonly int LiquidKind;
    public readonly float LiquidLevel = -1000f;

    public SurfaceTerrain(int seed, int biome)
    {
        Seed = seed;
        Biome = biome;
        HeightScale = biome switch { 4 => 64f, 3 => 44f, 2 => 46f, 5 => 58f, _ => 54f };
        float padH = PadHeightFrac;
        for (int gz = 0; gz < N; gz++)
        {
            for (int gx = 0; gx < N; gx++)
            {
                float wx = -Half + gx * Cell, wz = -Half + gz * Cell;
                // Domain warp for organic shapes
                float qx = wx + (Fbm(wx * 0.006f + 3.1f, wz * 0.006f, 3) - 0.5f) * 70f;
                float qz = wz + (Fbm(wx * 0.006f, wz * 0.006f + 7.7f, 3) - 0.5f) * 70f;
                float h;
                switch (biome)
                {
                    case 2: // desert: rolling dunes with flat-topped mesas
                    {
                        float dune = 0.5f + 0.5f * MathF.Sin(qx * 0.05f + Fbm(qx * 0.01f, qz * 0.01f, 2) * 5f);
                        float base0 = Fbm(qx * 0.007f, qz * 0.007f, 4);
                        float mesa = SmoothStep(0.58f, 0.64f, Fbm(qx * 0.005f + 11f, qz * 0.005f, 3));
                        h = 0.17f + base0 * 0.16f + dune * 0.05f + mesa * 0.22f;
                        break;
                    }
                    case 3: // ice: smooth glacier swells with sharp pressure ridges
                    {
                        float b = Fbm(qx * 0.006f, qz * 0.006f, 4);
                        float ridge = 1f - MathF.Abs(Fbm(qx * 0.012f + 5f, qz * 0.012f, 3) * 2f - 1f);
                        h = 0.14f + b * 0.2f + MathF.Pow(ridge, 6f) * 0.12f;
                        break;
                    }
                    case 4: // volcanic: ridged basalt with a caldera rim
                    {
                        float r = 1f - MathF.Abs(Fbm(qx * 0.011f, qz * 0.011f, 5) * 2f - 1f);
                        float caldera = MathF.Exp(-MathF.Pow((MathF.Sqrt((qx - 150f) * (qx - 150f) + (qz + 120f) * (qz + 120f)) - 70f) / 25f, 2f));
                        h = 0.13f + r * r * 0.34f + caldera * 0.25f;
                        break;
                    }
                    case 5: // exotic: alien ridges and needle spires
                    {
                        float b = Fbm(qx * 0.009f, qz * 0.009f, 5);
                        float sp = MathF.Pow(SmoothStep(0.72f, 0.9f, Fbm(wx * 0.03f + 2f, wz * 0.03f, 2)), 2f);
                        h = 0.15f + b * 0.3f + sp * 0.3f;
                        break;
                    }
                    default: // earth-like: hills and valleys that hold lakes
                    {
                        float b = Fbm(qx * 0.008f, qz * 0.008f, 5);
                        float valley = MathF.Abs(Fbm(qx * 0.004f + 9f, qz * 0.004f, 3) * 2f - 1f);
                        h = 0.12f + b * 0.32f * (0.4f + 0.6f * SmoothStep(0.05f, 0.35f, valley));
                        break;
                    }
                }
                float edge = SmoothStep(0.68f, 0.97f, MathF.Max(MathF.Abs(wx), MathF.Abs(wz)) / Half);
                float crag = Fbm(wx * 0.02f, wz * 0.02f, 4);
                h += edge * (0.45f + 0.35f * crag);
                float d = MathF.Sqrt(wx * wx + wz * wz);
                h = Lerp(padH, h, SmoothStep(12f, 34f, d));
                Heights[gz * N + gx] = Math.Clamp(h, 0f, 1.2f) * HeightScale;
            }
        }

        LiquidKind = biome switch { 0 => 1, 4 => 2, 5 => 3, 3 => 4, _ => 0 };
        if (LiquidKind != 0)
        {
            // Fill the lowest fifth of the inner basin, always staying under the pad
            var inner = new List<float>();
            for (int gz = N / 6; gz < N * 5 / 6; gz += 2)
                for (int gx = N / 6; gx < N * 5 / 6; gx += 2) inner.Add(Heights[gz * N + gx]);
            inner.Sort();
            float level = inner[(int)(inner.Count * (LiquidKind == 2 ? 0.14f : 0.2f))];
            LiquidLevel = MathF.Min(level, padH * HeightScale - 1.2f);
        }
    }

    public bool HasLiquid => LiquidKind != 0;

    /// <summary>Levels a round area to <paramref name="height"/> (building plots, cave ledges), blending out at the rim.</summary>
    public void Flatten(float cx, float cz, float radius, float height, float blend = 10f)
    {
        for (int gz = 0; gz < N; gz++)
            for (int gx = 0; gx < N; gx++)
            {
                float wx = -Half + gx * Cell, wz = -Half + gz * Cell;
                float d = MathF.Sqrt((wx - cx) * (wx - cx) + (wz - cz) * (wz - cz));
                if (d > radius + blend) continue;
                float k = 1f - SmoothStep(radius, radius + blend, d);
                Heights[gz * N + gx] = Lerp(Heights[gz * N + gx], height, k);
            }
    }
    /// <summary>Lava and acid hurt; water slows; the frozen lake is solid ground.</summary>
    public bool LiquidHurts => LiquidKind is 2 or 3;

    private float GridH(int gx, int gz)
    {
        gx = Math.Clamp(gx, 0, N - 1);
        gz = Math.Clamp(gz, 0, N - 1);
        return Heights[gz * N + gx];
    }

    /// <summary>Ground height at a world (x, z), matching the mesh triangles.</summary>
    public float HeightAt(float x, float z)
    {
        float fxg = Math.Clamp((x + Half) / Cell, 0f, N - 1.001f);
        float fzg = Math.Clamp((z + Half) / Cell, 0f, N - 1.001f);
        int gx = (int)fxg, gz = (int)fzg;
        float fx = fxg - gx, fz = fzg - gz;
        float h00 = GridH(gx, gz), h10 = GridH(gx + 1, gz), h01 = GridH(gx, gz + 1), h11 = GridH(gx + 1, gz + 1);
        if (fx + fz <= 1f) return h00 + (h10 - h00) * fx + (h01 - h00) * fz;
        return h11 + (h01 - h11) * (1f - fx) + (h10 - h11) * (1f - fz);
    }

    /// <summary>What you stand on: terrain, or the frozen lake's surface.</summary>
    public float WalkHeightAt(float x, float z)
    {
        float h = HeightAt(x, z);
        return LiquidKind == 4 ? MathF.Max(h, LiquidLevel) : h;
    }

    /// <summary>Smooth vertex normal of grid point (gx, gz).</summary>
    public Vector3 GridNormal(int gx, int gz)
    {
        float hx = GridH(gx + 1, gz) - GridH(gx - 1, gz);
        float hz = GridH(gx, gz + 1) - GridH(gx, gz - 1);
        return Vector3.Normalize(new Vector3(-hx, 2f * Cell, -hz));
    }

    public Vector3 NormalAt(float x, float z)
    {
        const float e = 1.5f;
        float hx = HeightAt(x + e, z) - HeightAt(x - e, z);
        float hz = HeightAt(x, z + e) - HeightAt(x, z - e);
        return Vector3.Normalize(new Vector3(-hx, 2f * e, -hz));
    }

    /// <summary>Distance along the ray to the ground, or float.MaxValue within <paramref name="range"/>.</summary>
    public float Raycast(Vector3 origin, Vector3 dir, float range)
    {
        const float step = 1.0f;
        float prevT = 0f;
        for (float t = step; t <= range; t += step)
        {
            Vector3 p = origin + dir * t;
            if (p.Y <= WalkHeightAt(p.X, p.Z))
            {
                float lo = prevT, hi = t;
                for (int i = 0; i < 6; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 m = origin + dir * mid;
                    if (m.Y <= WalkHeightAt(m.X, m.Z)) hi = mid; else lo = mid;
                }
                return hi;
            }
            prevT = t;
        }
        return float.MaxValue;
    }

    private float Hash(int x, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + z * 668265263 + Seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    private float ValueNoise(float x, float z)
    {
        int ix = (int)MathF.Floor(x), iz = (int)MathF.Floor(z);
        float fx = x - ix, fz = z - iz;
        float ux = fx * fx * (3f - 2f * fx), uz = fz * fz * (3f - 2f * fz);
        float a = Hash(ix, iz), b = Hash(ix + 1, iz), c = Hash(ix, iz + 1), d = Hash(ix + 1, iz + 1);
        return Lerp(Lerp(a, b, ux), Lerp(c, d, ux), uz);
    }

    public float Fbm(float x, float z, int octaves)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += ValueNoise(x, z) * amp;
            norm += amp;
            x = x * 2.03f + 17.1f;
            z = z * 2.03f - 9.7f;
            amp *= 0.5f;
        }
        return sum / norm;
    }

    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>
/// A first-person ground expedition beamed down by the Human Teleport Unit: up to ten minutes on foot to grab
/// the site's relic caches and fight off its drones and crawlers, then beam back up at the pad (or get recalled
/// when the clock runs out). Pure simulation: the game loop feeds <see cref="SurfaceInput"/> and draws it with
/// <see cref="SurfaceRenderer"/>, so the verification suite can run it headless.
/// </summary>
public sealed partial class SurfaceExpedition
{
    public const float MaxTime = 600f;
    public const float EyeHeight = 1.7f;
    public const float PadRadius = 4f;
    public const float WalkSpeed = 6.2f;
    public const float SprintSpeed = 10.5f;
    public const float BeamRange = 220f;
    public const float BeamDamage = 19f;
    public const float FireInterval = 0.15f;
    public const int MaxAlive = 12;

    public readonly SurfaceTerrain Terrain;
    public readonly string SiteName;
    public readonly string SystemName;
    public readonly int Biome;
    public readonly float Gravity;
    public readonly Difficulty Difficulty;
    public readonly bool RelicsAvailable;
    public readonly Vector3 SunDir;

    public Vector3 Pos;          // feet
    public float Yaw;            // 0 = looking along +Z
    public float Pitch;
    public float VelY;
    public bool OnGround = true;
    public float Hp = 100f;
    public float Heat;
    public bool Overheated;
    public float TimeLeft = MaxTime;
    public float Elapsed;
    public float DamageFlash;
    public float HitMarker;
    public float Recoil;
    /// <summary>Camera shake (seconds left) from nearby blasts and hits.</summary>
    public float ShakeTimer;
    public float BobPhase;
    public float BeamInTimer = 1.1f;
    public float BeamOutTimer;
    public bool Paused;

    public SurfaceEnd End { get; private set; } = SurfaceEnd.None;
    public bool Finished { get; private set; }
    public string Message { get; private set; } = "";
    public float MessageTimer { get; private set; }

    public int Kills { get; private set; }
    public int RelicsTaken { get; private set; }
    public long RelicCashTenths { get; private set; }
    public long BountyCashTenths { get; private set; }

    public List<SurfaceEnemy> Enemies { get; } = [];
    public List<SurfaceRelic> Relics { get; } = [];
    public List<SurfaceBolt> Bolts { get; } = [];
    public List<SurfaceProp> Props { get; } = [];
    public List<SurfaceFx> Fx { get; } = [];
    public List<SurfaceEvent> Events { get; } = [];
    public List<SurfacePickup> Pickups { get; } = [];

    /// <summary>Walk-in interiors: an automated factory and a cave in the basin wall.</summary>
    public readonly SurfaceInterior Factory;
    public readonly SurfaceInterior Cave;
    public SurfaceZone Zone { get; private set; } = SurfaceZone.Surface;
    public SurfaceInterior? Interior => Zone switch { SurfaceZone.Factory => Factory, SurfaceZone.Cave => Cave, _ => null };
    /// <summary>Factory building centre on the surface; the door faces <see cref="FactoryFacing"/>.</summary>
    public Vector3 FactoryPos { get; private set; }
    public Vector3 FactoryFacing { get; private set; }
    public Vector3 FactoryDoor => FactoryPos + FactoryFacing * 11f;
    public Vector3 CaveMouth { get; private set; }
    public Vector3 CaveFacing { get; private set; }
    /// <summary>Fade-in after walking through a door.</summary>
    public float ZoneFade;
    /// <summary>Context prompt ("[E] ENTER FACTORY") or empty.</summary>
    public string UsePrompt { get; private set; } = "";

    private readonly Random _rng;
    private float _fireCd;
    private float _reinforceTimer = 55f;
    private float _sinceDamage = 99f;
    private int _lastTick = -1;
    private bool _warned60, _warned30;
    private float _recallDeniedCd;
    private float _deathTimer = -1f;

    public Vector3 Eye => Pos + new Vector3(0f, EyeHeight, 0f);
    /// <summary>Feet below the surface of a non-frozen lake.</summary>
    public bool InLiquid(Vector3 p) => Zone == SurfaceZone.Surface && Terrain.HasLiquid && Terrain.LiquidKind != 4 && Terrain.HeightAt(p.X, p.Z) < Terrain.LiquidLevel - 0.15f;
    public Vector3 Forward => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), MathF.Cos(Yaw) * MathF.Cos(Pitch));
    public Vector3 FlatForward => new(MathF.Sin(Yaw), 0f, MathF.Cos(Yaw));
    /// <summary>Screen-right on the ground plane (Raylib is right-handed: forward x up).</summary>
    public Vector3 Right => new(-MathF.Cos(Yaw), 0f, MathF.Sin(Yaw));
    public Vector3 PadPos => new(0f, Terrain.HeightAt(0f, 0f), 0f);
    public bool AtPad => Zone == SurfaceZone.Surface && new Vector2(Pos.X, Pos.Z).Length() <= PadRadius;
    public int AliveEnemies => Enemies.Count(e => e.Alive && e.Zone == Zone);
    public long TotalCashTenths => RelicCashTenths + BountyCashTenths;

    public static string SiteKey(int galaxy, int systemIndex) => $"{galaxy}:{systemIndex}";

    public static bool RelicsReady(CommanderState cmd, int systemIndex) =>
        !cmd.SurfaceRelicsReadyAtJump.TryGetValue(SiteKey(cmd.GalaxyNumber, systemIndex), out int at) || cmd.JumpsMade >= at;

    public SurfaceExpedition(StarSystem system, CommanderState cmd, int? seedOverride = null)
    {
        SystemName = system.Name.ToUpperInvariant();
        SiteName = SpaceWorld.LandingSiteNameFor(system);
        Biome = SpaceWorld.PlanetBiome(system);
        Difficulty = cmd.Difficulty;
        int siteSeed = system.Seed0 * 31 + system.Seed1 * 7 + system.Seed2 + cmd.GalaxyNumber * 977;
        Terrain = new SurfaceTerrain(siteSeed, Biome);
        Gravity = 9.8f * Math.Clamp(system.RadiusKm / 6000f, 0.55f, 1.25f);
        _rng = new Random(seedOverride ?? Environment.TickCount);
        RelicsAvailable = RelicsReady(cmd, system.Index);
        float sa = (system.Seed2 & 63) / 63f * MathF.Tau;
        SunDir = Vector3.Normalize(new Vector3(MathF.Cos(sa), 0.34f + (system.Seed1 & 7) * 0.035f, MathF.Sin(sa)));   // low sun: long shadows

        var siteRng = new Random(siteSeed);
        PlaceEntrances(siteRng);
        Pos = PadPos;
        Factory = new SurfaceInterior(SurfaceZone.Factory, siteSeed + 1, Biome);
        Cave = new SurfaceInterior(SurfaceZone.Cave, siteSeed + 2, Biome);
        BuildProps(siteRng);
        if (RelicsAvailable)
        {
            PlaceRelics(siteRng, system);
            Relics.Add(new SurfaceRelic { Zone = SurfaceZone.Factory, Kind = 1, Pos = Factory.RelicPos, ValueTenths = DifficultyRules.ScaleReward(4000 + siteRng.Next(2000), Difficulty) });
            Relics.Add(new SurfaceRelic { Zone = SurfaceZone.Cave, Kind = 2, Pos = Cave.RelicPos, ValueTenths = DifficultyRules.ScaleReward(3000 + siteRng.Next(1500), Difficulty) });
        }
        PlacePickups(siteRng);
        InitWeapons();
        SpawnInitialEnemies(system);
        BuildObjectives(cmd, system);
        SetMessage(HasObjectives
            ? $"GROUND OP: {Objectives[0].HudLine}"
            : RelicsAvailable
                ? $"{SiteName} - {Relics.Count} RELIC CACHES DETECTED"
                : "SITE ALREADY PICKED CLEAN - BOUNTIES ONLY", 4f);
    }

    private void SetMessage(string text, float seconds)
    {
        Message = text;
        MessageTimer = seconds;
    }

    private float EnemyDamageScale => Difficulty switch { Difficulty.Hard => 1.35f, Difficulty.Normal => 1f, _ => 0.7f };

    private Vector3 GroundPoint(float x, float z) => new(x, Terrain.HeightAt(x, z), z);

    /// <summary>Dry land with room to stand (not under a lake, not on the basin walls).</summary>
    private bool GoodGround(float x, float z, float maxSlope = 0.45f)
    {
        if (Terrain.HasLiquid && Terrain.LiquidKind != 4 && Terrain.HeightAt(x, z) < Terrain.LiquidLevel + 0.4f) return false;
        return 1f - Terrain.NormalAt(x, z).Y < maxSlope;
    }

    private bool NearEntrance(float x, float z) =>
        new Vector2(x - FactoryPos.X, z - FactoryPos.Z).Length() < 30f || new Vector2(x - CaveMouth.X, z - CaveMouth.Z).Length() < 12f;

    /// <summary>Levels a plot for the factory (toward the pad, mid-basin) and cuts a ledge for the cave mouth in the basin wall.</summary>
    private void PlaceEntrances(Random r)
    {
        float af = (float)r.NextDouble() * MathF.Tau;
        float h = 0f;
        Vector3 c = Vector3.Zero;
        for (int tries = 0; tries < 24; tries++)
        {
            float a = af + tries * 0.55f, d = 150f + (float)r.NextDouble() * 30f;
            c = new Vector3(MathF.Cos(a) * d, 0f, MathF.Sin(a) * d);
            h = Terrain.HeightAt(c.X, c.Z);
            if (!Terrain.HasLiquid || h > Terrain.LiquidLevel + 1.5f) { af = a; break; }
        }
        h = MathF.Max(h, Terrain.LiquidLevel + 1.5f);
        Terrain.Flatten(c.X, c.Z, 21f, h, 12f);
        FactoryPos = c with { Y = h };
        FactoryFacing = Vector3.Normalize(new Vector3(-c.X, 0f, -c.Z));
        Terrain.Flatten(FactoryDoor.X, FactoryDoor.Z, 6f, h, 6f);

        // Cave: walk out from the pad on the far side until the ground climbs into the basin wall
        float ac = af + MathF.PI + ((float)r.NextDouble() - 0.5f) * 1.2f;
        Vector2 dir = new(MathF.Cos(ac), MathF.Sin(ac));
        float padH = Terrain.HeightAt(0f, 0f);
        float dm = 230f;
        for (float d = 140f; d < 290f; d += 2f)
            if (Terrain.HeightAt(dir.X * d, dir.Y * d) > padH + 16f) { dm = d - 7f; break; }
        Vector3 m = new(dir.X * dm, 0f, dir.Y * dm);
        float mh = MathF.Max(Terrain.HeightAt(m.X, m.Z), Terrain.LiquidLevel + 1f);
        Terrain.Flatten(m.X, m.Z, 6f, mh, 6f);
        CaveMouth = m with { Y = mh };
        CaveFacing = Vector3.Normalize(new Vector3(-dir.X, 0f, -dir.Y));
        Props.Add(new SurfaceProp { Kind = SurfacePropKind.Factory, Pos = FactoryPos, Size = new Vector3(26f, 12f, 18f), Yaw = MathF.Atan2(FactoryFacing.X, FactoryFacing.Z), Radius = 0f });
        Props.Add(new SurfaceProp { Kind = SurfacePropKind.CaveMouth, Pos = CaveMouth, Size = new Vector3(9f, 7f, 6f), Yaw = MathF.Atan2(CaveFacing.X, CaveFacing.Z), Radius = 0f });
    }

    private void PlacePickups(Random r)
    {
        for (int i = 0; i < 3; i++)
        {
            var (x, z) = RandomSpot(r, 60f, 25f);
            Pickups.Add(new SurfacePickup { Zone = SurfaceZone.Surface, Kind = 0, Pos = GroundPoint(x, z) });
        }
        Pickups.Add(new SurfacePickup { Zone = SurfaceZone.Surface, Kind = 0, Pos = GroundPoint(FactoryDoor.X + FactoryFacing.Z * 6f, FactoryDoor.Z - FactoryFacing.X * 6f) });
        int k = 0;
        foreach (var c in Factory.CrateSpots)
            Pickups.Add(new SurfacePickup { Zone = SurfaceZone.Factory, Kind = k++ % 3 == 2 ? 2 : 0, Pos = c });
        foreach (var c in Cave.CrateSpots)
            Pickups.Add(new SurfacePickup { Zone = SurfaceZone.Cave, Kind = k++ % 2 == 0 ? 0 : 2, Pos = c });
    }

    private (float x, float z) RandomSpot(Random r, float margin, float clearPad)
    {
        for (int tries = 0; ; tries++)
        {
            float x = (float)(r.NextDouble() * 2 - 1) * (SurfaceTerrain.Half - margin);
            float z = (float)(r.NextDouble() * 2 - 1) * (SurfaceTerrain.Half - margin);
            if (x * x + z * z < clearPad * clearPad) continue;
            if (NearEntrance(x, z) && tries < 60) continue;
            if (GoodGround(x, z) || tries > 30) return (x, z);
        }
    }

    private void BuildProps(Random r)
    {
        // Boulders everywhere
        for (int i = 0; i < 80; i++)
        {
            var (x, z) = RandomSpot(r, 40f, 18f);
            float s = 0.8f + (float)r.NextDouble() * 3.4f;
            Props.Add(new SurfaceProp
            {
                Kind = SurfacePropKind.Rock, Pos = GroundPoint(x, z) - new Vector3(0f, s * 0.12f, 0f),
                Size = new Vector3(s * (0.8f + (float)r.NextDouble() * 0.6f), s * (0.5f + (float)r.NextDouble() * 0.5f), s),
                Yaw = (float)r.NextDouble() * MathF.Tau, Radius = s * 0.5f, Variant = r.Next(1000)
            });
        }
        // Crystal clusters on ice, volcanic (obsidian) and exotic worlds
        if (Biome is 3 or 5 or 4)
        {
            for (int i = 0; i < 30; i++)
            {
                var (x, z) = RandomSpot(r, 50f, 22f);
                float h = 2f + (float)r.NextDouble() * 5.5f;
                Props.Add(new SurfaceProp { Kind = SurfacePropKind.Crystal, Pos = GroundPoint(x, z), Size = new Vector3(h * 0.22f, h, h * 0.22f), Yaw = (float)r.NextDouble() * 6f, Radius = h * 0.18f, Variant = r.Next(1000) });
            }
        }
        // Vegetation (or what passes for it)
        int flora = Biome switch { 0 => 170, 5 => 140, 2 => 70, 4 => 55, _ => 45 };
        for (int i = 0; i < flora; i++)
        {
            var (x, z) = RandomSpot(r, 34f, 16f);
            int v = r.Next(3);
            float h = Biome switch
            {
                0 => v == 0 ? 7f + (float)r.NextDouble() * 6f : v == 1 ? 5f + (float)r.NextDouble() * 4f : 1f + (float)r.NextDouble(),
                2 => v == 0 ? 3f + (float)r.NextDouble() * 3.5f : v == 1 ? 0.8f + (float)r.NextDouble() * 0.6f : 3f + (float)r.NextDouble() * 2f,
                5 => v == 0 ? 4f + (float)r.NextDouble() * 6f : v == 1 ? 2f + (float)r.NextDouble() * 3f : 1.2f + (float)r.NextDouble(),
                _ => 3f + (float)r.NextDouble() * 4f
            };
            bool solid = !(v == 2 && Biome is 0 or 5) && !(v == 1 && Biome == 2);
            Props.Add(new SurfaceProp
            {
                Kind = SurfacePropKind.Flora, Pos = GroundPoint(x, z), Size = new Vector3(h * 0.45f, h, h * 0.45f),
                Yaw = (float)r.NextDouble() * MathF.Tau, Radius = solid ? 0.45f : 0f, Variant = v + 3 * r.Next(100)
            });
        }
        for (int i = 0; i < 2; i++)
        {
            float a = (float)r.NextDouble() * MathF.Tau, d = 60f + (float)r.NextDouble() * 150f;
            float x = MathF.Cos(a) * d, z = MathF.Sin(a) * d;
            if (!GoodGround(x, z, 0.6f)) (x, z) = RandomSpot(r, 60f, 40f);
            Props.Add(new SurfaceProp { Kind = SurfacePropKind.Wreck, Pos = GroundPoint(x, z) - new Vector3(0f, 0.6f, 0f), Size = new Vector3(9f, 3f, 16f), Yaw = (float)r.NextDouble() * 6f, Radius = 5f, Variant = r.Next(1000) });
        }
    }

    private void PlaceRelics(Random r, StarSystem system)
    {
        int count = 3 + (system.Government <= 2 ? 1 : 0) + (r.Next(3) == 0 ? 1 : 0);
        float a0 = (float)r.NextDouble() * MathF.Tau;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = Vector3.Zero;
            for (int tries = 0; tries < 25; tries++)
            {
                float a = a0 + i * MathF.Tau / count + (float)(r.NextDouble() - 0.5) * (0.6f + tries * 0.05f);
                float d = 70f + (float)r.NextDouble() * 170f;
                p = GroundPoint(MathF.Cos(a) * d, MathF.Sin(a) * d);
                if (GoodGround(p.X, p.Z, 0.3f) && !NearEntrance(p.X, p.Z)) break;
            }
            // Clear vegetation and boulders off the cache
            Vector3 cache = p;
            Props.RemoveAll(pp => pp.Kind is SurfacePropKind.Flora or SurfacePropKind.Rock or SurfacePropKind.Crystal
                && new Vector2(pp.Pos.X - cache.X, pp.Pos.Z - cache.Z).Length() < 13f);
            long value = DifficultyRules.ScaleReward(900 + r.Next(1500), Difficulty);
            Relics.Add(new SurfaceRelic { Pos = p, ValueTenths = value });
            // A ring of ruined pillars around every cache
            int pillars = 4 + r.Next(3);
            for (int k = 0; k < pillars; k++)
            {
                float pa = k * MathF.Tau / pillars + (float)r.NextDouble() * 0.4f;
                float pd = 6f + (float)r.NextDouble() * 4f;
                float h = 2.5f + (float)r.NextDouble() * 5.5f;
                Props.Add(new SurfaceProp
                {
                    Kind = SurfacePropKind.Pillar, Pos = GroundPoint(p.X + MathF.Cos(pa) * pd, p.Z + MathF.Sin(pa) * pd) - new Vector3(0f, 0.4f, 0f),
                    Size = new Vector3(1.3f, h, 1.3f), Yaw = pa, Radius = 0.9f, Variant = r.Next(1000)
                });
            }
        }
    }

    public void Update(float dt, SurfaceInput input)
    {
        Events.Clear();
        if (Finished || Paused) return;
        dt = MathF.Min(dt, 0.05f);
        Elapsed += dt;
        if (MessageTimer > 0f) MessageTimer -= dt;
        DamageFlash = MathF.Max(0f, DamageFlash - dt * 1.6f);
        HitMarker = MathF.Max(0f, HitMarker - dt * 5f);
        Recoil = MathF.Max(0f, Recoil - dt * 9f);
        _recallDeniedCd = MathF.Max(0f, _recallDeniedCd - dt);
        if (BeamInTimer > 0f) BeamInTimer = MathF.Max(0f, BeamInTimer - dt);
        UpdateFx(dt);

        if (End != SurfaceEnd.None)
        {
            // Beam-out (or death) sequence, then hand back to the ship
            if (_deathTimer > 0f) _deathTimer -= dt;
            else
            {
                BeamOutTimer += dt;
                if (BeamOutTimer >= 1.2f) Finished = true;
            }
            UpdateEnemies(dt, playerActive: false);
            return;
        }

        ZoneFade = MathF.Max(0f, ZoneFade - dt * 1.6f);
        UpdatePlayer(dt, input);
        UpdateEnemies(dt, playerActive: true);
        UpdateBolts(dt);
        UpdateRelics();
        UpdatePickups();
        UsePrompt = "";
        bool usedE = UpdateObjectives(input.Use);
        UpdateDoors(input.Use && !usedE);
        UpdateClock(dt);

        if (Hp <= 0f)
        {
            Hp = 0f;
            End = SurfaceEnd.Died;
            _deathTimer = 1.6f;
            SetMessage("VITAL SIGNS CRITICAL - EMERGENCY RECALL", 3f);
            Events.Add(new SurfaceEvent(SurfaceSfx.Alert, 0f, 1f));
            return;
        }
        if (input.Recall)
        {
            if (AtPad) BeginRecall(SurfaceEnd.Recalled, "BEAMING UP");
            else if (_recallDeniedCd <= 0f)
            {
                _recallDeniedCd = 1.5f;
                SetMessage(Interior != null ? "NO TELEPORT LOCK UNDERGROUND - GET OUTSIDE TO THE PAD" : "RETURN TO THE TELEPORT PAD TO BEAM UP", 2.5f);
                Events.Add(new SurfaceEvent(SurfaceSfx.Denied, 0f, 0f));
            }
        }
    }

    /// <summary>Emergency abort from the pause menu: beam up at once, leaving this trip's haul behind.</summary>
    public void Abort()
    {
        if (End != SurfaceEnd.None) return;
        Paused = false;
        BeginRecall(SurfaceEnd.Aborted, "EMERGENCY RECALL - HAUL ABANDONED");
    }

    private void BeginRecall(SurfaceEnd end, string msg)
    {
        End = end;
        BeamOutTimer = 0f;
        SetMessage(msg, 3f);
        Events.Add(new SurfaceEvent(SurfaceSfx.Teleport, 0f, 0f));
    }

    private void UpdatePlayer(float dt, SurfaceInput input)
    {
        Yaw -= input.Look.X;   // look right = turn toward Right
        Pitch = Math.Clamp(Pitch + input.Look.Y, -1.35f, 1.35f);

        Vector2 mv = input.Move;
        if (mv.LengthSquared() > 1f) mv = Vector2.Normalize(mv);
        float speed = input.Sprint ? SprintSpeed : WalkSpeed;
        bool wading = InLiquid(Pos);
        if (wading) speed *= 0.55f;
        Vector3 wish = (Right * mv.X + FlatForward * mv.Y) * speed;
        if (!OnGround) wish *= 0.85f;
        Vector3 next = Pos + wish * dt;

        // Steep slopes push back: you can't walk up the basin walls
        float hNow = FloorAt(Pos.X, Pos.Z), hNext = FloorAt(next.X, next.Z);
        float run = MathF.Max(0.001f, new Vector2(next.X - Pos.X, next.Z - Pos.Z).Length());
        if (OnGround && (hNext - hNow) / run > 1.25f) next = new Vector3(Pos.X, next.Y, Pos.Z);

        if (Interior == null)
        {
            float lim = SurfaceTerrain.Half - 14f;
            next.X = Math.Clamp(next.X, -lim, lim);
            next.Z = Math.Clamp(next.Z, -lim, lim);
        }
        next = CollideWorld(next, 0.45f);

        if (mv.LengthSquared() > 0.01f && OnGround) BobPhase += dt * (input.Sprint ? 13f : 9f);

        if (input.Jump && OnGround)
        {
            VelY = 5.4f;
            OnGround = false;
        }
        VelY -= Gravity * dt;
        next.Y = Pos.Y + VelY * dt;
        float ground = FloorAt(next.X, next.Z);
        if (Interior != null && next.Y + 1.9f > Interior.CeilAt(next.X, next.Z) && VelY > 0f) { VelY = 0f; next.Y = Pos.Y; }
        if (next.Y <= ground)
        {
            next.Y = ground;
            VelY = 0f;
            OnGround = true;
        }
        else if (next.Y - ground > 0.25f) OnGround = false;
        else if (VelY <= 0f) { next.Y = ground; OnGround = true; VelY = 0f; }
        Pos = next;

        UpdateWeapons(dt, input);

        if (wading && Terrain.LiquidHurts)
        {
            Hp -= 16f * dt;
            _sinceDamage = 0f;
            DamageFlash = MathF.Max(DamageFlash, 0.5f);
            if (MessageTimer <= 0.5f) SetMessage(Terrain.LiquidKind == 2 ? "LAVA! GET OUT!" : "ACID! GET OUT!", 1.2f);
        }
        ShakeTimer = MathF.Max(0f, ShakeTimer - dt);

        // Health trickles back after a few quiet seconds
        _sinceDamage += dt;
        if (_sinceDamage > 5f) Hp = MathF.Min(100f, Hp + 3f * dt);
    }

    private Vector3 ResolvePropCollisions(Vector3 p, float radius)
    {
        foreach (var prop in Props)
        {
            if (prop.Kind == SurfacePropKind.Factory)
            {
                // Oriented box around the building
                Vector3 fwd = new(MathF.Sin(prop.Yaw), 0f, MathF.Cos(prop.Yaw)), side = new(fwd.Z, 0f, -fwd.X);
                Vector3 rel = p - prop.Pos;
                float lx = Vector3.Dot(rel, side), lz = Vector3.Dot(rel, fwd);
                float hx = prop.Size.X * 0.5f + radius, hz = prop.Size.Z * 0.5f + radius;
                if (MathF.Abs(lx) < hx && MathF.Abs(lz) < hz)
                {
                    float px = hx - MathF.Abs(lx), pz = hz - MathF.Abs(lz);
                    if (px < pz) lx = MathF.Sign(lx) * hx; else lz = MathF.Sign(lz) * hz;
                    Vector3 q = prop.Pos + side * lx + fwd * lz;
                    p.X = q.X;
                    p.Z = q.Z;
                }
                continue;
            }
            if (prop.Kind == SurfacePropKind.CaveMouth)
            {
                // The rock arch sits behind the mouth point
                Vector3 fwd = new(MathF.Sin(prop.Yaw), 0f, MathF.Cos(prop.Yaw));
                foreach (float off in new[] { -4.5f, 4.5f })
                {
                    Vector3 c = prop.Pos - fwd * 2.5f + new Vector3(fwd.Z, 0f, -fwd.X) * off;
                    Vector2 dd = new(p.X - c.X, p.Z - c.Z);
                    float l = dd.Length(), m = 2.2f + radius;
                    if (l < m && l > 1e-3f) { p.X = c.X + dd.X / l * m; p.Z = c.Z + dd.Y / l * m; }
                }
                Vector3 back = prop.Pos - fwd * 5.5f;
                Vector2 db = new(p.X - back.X, p.Z - back.Z);
                float lb = db.Length(), mb = 3.2f + radius;
                if (lb < mb && lb > 1e-3f) { p.X = back.X + db.X / lb * mb; p.Z = back.Z + db.Y / lb * mb; }
                continue;
            }
            if (prop.Kind == SurfacePropKind.Crystal && prop.Size.Y < 2.5f) continue;
            if (prop.Radius <= 0f) continue;
            Vector2 d = new(p.X - prop.Pos.X, p.Z - prop.Pos.Z);
            float minD = prop.Radius + radius;
            float len = d.Length();
            if (len < minD && p.Y < prop.Pos.Y + prop.Size.Y * 0.9f)
            {
                Vector2 n = len > 1e-3f ? d / len : new Vector2(1f, 0f);
                p.X = prop.Pos.X + n.X * minD;
                p.Z = prop.Pos.Z + n.Y * minD;
            }
        }
        return p;
    }

    private void AddSpark(Vector3 at, int kind)
    {
        Vector3 v = new((float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 1.5f, (float)_rng.NextDouble() * 2 - 1);
        Fx.Add(new SurfaceFx { Kind = 1, A = at, Vel = v * 5f, Life = 0.35f, MaxLife = 0.35f, B = new Vector3(kind, 0f, 0f) });
    }

    public static float RaySphere(Vector3 o, Vector3 d, Vector3 c, float r)
    {
        Vector3 oc = o - c;
        float b = Vector3.Dot(oc, d);
        float cc = Vector3.Dot(oc, oc) - r * r;
        float disc = b * b - cc;
        if (disc < 0f) return -1f;
        float s = MathF.Sqrt(disc);
        float t = -b - s;
        if (t < 0f) t = -b + s;
        return t;
    }

    /// <summary>-1 (left) .. 1 (right) relative to where the player is looking.</summary>
    private float PanOf(Vector3 p)
    {
        Vector3 d = p - Pos;
        d.Y = 0f;
        if (d.LengthSquared() < 1e-3f) return 0f;
        return Math.Clamp(Vector3.Dot(Vector3.Normalize(d), Right), -1f, 1f);
    }

    private static Vector3 ClampToBasin(Vector3 p)
    {
        float lim = SurfaceTerrain.Half - 16f;
        p.X = Math.Clamp(p.X, -lim, lim);
        p.Z = Math.Clamp(p.Z, -lim, lim);
        return p;
    }

    private void DamagePlayer(float amount, float pan)
    {
        if (End != SurfaceEnd.None || BeamInTimer > 0.4f) return;
        Hp -= amount;
        DamageFlash = 1f;
        ShakeTimer = MathF.Max(ShakeTimer, 0.18f);
        _sinceDamage = 0f;
        Events.Add(new SurfaceEvent(SurfaceSfx.PlayerHit, pan, amount));
    }

    private void UpdateClock(float dt)
    {
        TimeLeft -= dt;
        if (!_warned60 && TimeLeft <= 60f)
        {
            _warned60 = true;
            SetMessage("ONE MINUTE OF TELEPORT LOCK LEFT", 3f);
            Events.Add(new SurfaceEvent(SurfaceSfx.Alert, 0f, 0f));
        }
        if (!_warned30 && TimeLeft <= 30f)
        {
            _warned30 = true;
            SetMessage("30 SECONDS - AUTO-RECALL IMMINENT", 3f);
            Events.Add(new SurfaceEvent(SurfaceSfx.Alert, 0f, 0f));
        }
        int sec = (int)MathF.Ceiling(TimeLeft);
        if (sec <= 10 && sec >= 1 && sec != _lastTick)
        {
            _lastTick = sec;
            Events.Add(new SurfaceEvent(SurfaceSfx.Tick, 0f, sec));
        }
        if (TimeLeft <= 0f)
        {
            TimeLeft = 0f;
            BeginRecall(SurfaceEnd.TimeUp, "TELEPORT LOCK EXPIRED - AUTO-RECALL");
        }
    }

    private void UpdateFx(float dt)
    {
        for (int i = Fx.Count - 1; i >= 0; i--)
        {
            var f = Fx[i];
            f.Life -= dt;
            if (f.Life <= 0f) { Fx.RemoveAt(i); continue; }
            if (f.Kind == 4)
            {
                f.A += f.Vel * dt;
                f.Vel *= 1f - dt * 0.6f;
            }
            if (f.Kind is 1 or 2)
            {
                f.Vel.Y -= Gravity * dt;
                f.A += f.Vel * dt;
                float g = FloorAt(f.A.X, f.A.Z);
                if (f.A.Y < g) { f.A.Y = g; f.Vel *= new Vector3(0.5f, -0.3f, 0.5f); }
            }
            Fx[i] = f;
        }
    }

    /// <summary>Banks the trip's haul. Dying or aborting leaves it on the planet (and a death costs a medical fee).</summary>
    public string ApplyResult(CommanderState cmd, int systemIndex)
    {
        cmd.SurfaceExpeditions++;
        string key = SiteKey(cmd.GalaxyNumber, systemIndex);
        if (End is SurfaceEnd.Died or SurfaceEnd.Aborted)
        {
            long fee = End == SurfaceEnd.Died ? Math.Min(cmd.CashTenths, 500L) : 0L;
            cmd.CashTenths -= fee;
            return (End == SurfaceEnd.Died
                ? $"RECALLED NEAR DEATH - HAUL LOST, MEDICAL FEE {MarketDatabase.FormatCredits(fee)}"
                : "EMERGENCY RECALL - HAUL LEFT ON THE SURFACE") + ApplyObjectiveResults(cmd);
        }
        cmd.CashTenths += TotalCashTenths;
        cmd.KillPoints += Kills * 0.25;
        if (RelicsTaken > 0) cmd.SurfaceRelicsReadyAtJump[key] = cmd.JumpsMade + 5;
        return $"EXPEDITION COMPLETE: {RelicsTaken} RELICS, {Kills} KILLS, +{MarketDatabase.FormatCredits(TotalCashTenths)}" + ApplyObjectiveResults(cmd);
    }
}
