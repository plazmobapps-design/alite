using System.Numerics;

namespace Alite;

/// <summary>
/// Ground-mode combat: the four weapons (laser rifle, scatter gun, plasma launcher, rail gun) with ammo and pickups,
/// ten enemy types (drones, crawlers, sentry turrets, acid spitters, cloaked stalkers, swarmers, the Brute mech, and
/// three humanoid troopers: raiders, snipers and heavies), enemy projectiles (bolts, tracers, acid, rockets,
/// grenades, sniper rounds), splash damage, and the doors into the factory and the cave.
/// </summary>
public sealed partial class SurfaceExpedition
{
    public static readonly string[] WeaponNames = ["LASER RIFLE", "SCATTER GUN", "PLASMA LAUNCHER", "RAIL GUN"];
    public static readonly int[] MaxAmmo = [-1, 40, 16, 10];
    private static readonly float[] WeaponInterval = [FireInterval, 0.85f, 0.95f, 1.5f];

    public SurfaceWeapon Weapon { get; private set; } = SurfaceWeapon.Laser;
    /// <summary>Ammo per weapon (laser = -1: unlimited, limited by heat).</summary>
    public int[] Ammo { get; } = new int[4];
    /// <summary>Weapon lower/raise animation (seconds left).</summary>
    public float SwitchTimer;

    private void InitWeapons()
    {
        Ammo[0] = -1;
        Ammo[1] = 16;
        Ammo[2] = 6;
        Ammo[3] = 4;
    }

    // ---------------- world queries (surface or interior) ----------------

    public float FloorAt(float x, float z) => Interior?.FloorAt(x, z) ?? Terrain.WalkHeightAt(x, z);

    public Vector3 CollideWorld(Vector3 p, float r) => Interior != null ? Interior.Collide(p, r) : ResolvePropCollisions(p, r);

    private Vector3 ClampWorld(Vector3 p) => Interior != null ? p : ClampToBasin(p);

    /// <summary>First solid hit along a ray (terrain, the factory building, walls), or float.MaxValue.</summary>
    public float RayWorld(Vector3 o, Vector3 d, float range)
    {
        if (Interior != null) return Interior.Raycast(o, d, range);
        float t = Terrain.Raycast(o, d, range);
        float f = RayFactory(o, d);
        return MathF.Min(t, f);
    }

    private float RayFactory(Vector3 o, Vector3 d)
    {
        Vector3 fwd = FactoryFacing, side = new(fwd.Z, 0f, -fwd.X);
        Vector3 lo = o - FactoryPos;
        Vector3 lp = new(Vector3.Dot(lo, side), lo.Y, Vector3.Dot(lo, fwd));
        Vector3 ld = new(Vector3.Dot(d, side), d.Y, Vector3.Dot(d, fwd));
        Vector3 min = new(-13f, -2f, -9f), max = new(13f, 13f, 9f);
        float tmin = 0f, tmax = float.MaxValue;
        for (int a = 0; a < 3; a++)
        {
            float oo = a == 0 ? lp.X : a == 1 ? lp.Y : lp.Z, dd = a == 0 ? ld.X : a == 1 ? ld.Y : ld.Z;
            float mn = a == 0 ? min.X : a == 1 ? min.Y : min.Z, mx = a == 0 ? max.X : a == 1 ? max.Y : max.Z;
            if (MathF.Abs(dd) < 1e-6f) { if (oo < mn || oo > mx) return float.MaxValue; continue; }
            float t1 = (mn - oo) / dd, t2 = (mx - oo) / dd;
            if (t1 > t2) (t1, t2) = (t2, t1);
            tmin = MathF.Max(tmin, t1);
            tmax = MathF.Min(tmax, t2);
            if (tmin > tmax) return float.MaxValue;
        }
        return tmin;
    }

    public bool LineOfSightWorld(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float len = d.Length();
        if (len < 0.01f) return true;
        return RayWorld(a, d / len, len) >= len - 0.4f;
    }

    // ---------------- weapons ----------------

    private void UpdateWeapons(float dt, SurfaceInput input)
    {
        _fireCd -= dt;
        SwitchTimer = MathF.Max(0f, SwitchTimer - dt);
        Heat = MathF.Max(0f, Heat - dt * (Overheated ? 0.5f : 0.35f));
        if (Overheated && Heat <= 0.3f) Overheated = false;

        int want = input.SelectWeapon - 1;
        if (input.CycleWeapon != 0)
        {
            int w = (int)Weapon;
            for (int k = 0; k < 4; k++)
            {
                w = (w + input.CycleWeapon + 4) % 4;
                if (w == 0 || Ammo[w] > 0) break;
            }
            want = w;
        }
        if (want is >= 0 and <= 3 && want != (int)Weapon) SwitchWeapon((SurfaceWeapon)want);

        if (!input.Fire || _fireCd > 0f || SwitchTimer > 0.12f) return;
        if (Weapon == SurfaceWeapon.Laser)
        {
            if (Overheated)
            {
                _fireCd = 0.3f;
                Events.Add(new SurfaceEvent(SurfaceSfx.Overheat, 0f, 0f));
            }
            else FireLaser();
            return;
        }
        if (Ammo[(int)Weapon] <= 0)
        {
            _fireCd = 0.4f;
            SetMessage($"{WeaponNames[(int)Weapon]} EMPTY", 1.4f);
            Events.Add(new SurfaceEvent(SurfaceSfx.Denied, 0f, 0f));
            SwitchWeapon(SurfaceWeapon.Laser);
            return;
        }
        Ammo[(int)Weapon]--;
        _fireCd = WeaponInterval[(int)Weapon];
        switch (Weapon)
        {
            case SurfaceWeapon.Scatter: FireScatter(); break;
            case SurfaceWeapon.Plasma: FirePlasma(); break;
            case SurfaceWeapon.Rail: FireRail(); break;
        }
    }

    public void SwitchWeapon(SurfaceWeapon w)
    {
        if (w == Weapon) return;
        if (w != SurfaceWeapon.Laser && Ammo[(int)w] <= 0)
        {
            SetMessage($"NO AMMO FOR THE {WeaponNames[(int)w]}", 1.4f);
            Events.Add(new SurfaceEvent(SurfaceSfx.Denied, 0f, 0f));
            return;
        }
        Weapon = w;
        SwitchTimer = 0.35f;
        Events.Add(new SurfaceEvent(SurfaceSfx.Switch, 0f, 0f));
    }

    private Vector3 Muzzle(Vector3 dir) => Eye + Right * 0.26f - new Vector3(0f, 0.2f, 0f) + dir * 0.6f;

    /// <summary>Closest enemy (in this zone) hit along the ray before <paramref name="limit"/>.</summary>
    private SurfaceEnemy? FirstEnemyOnRay(Vector3 o, Vector3 dir, ref float limit)
    {
        SurfaceEnemy? hit = null;
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Zone != Zone) continue;
            float t = RaySphere(o, dir, e.Center, e.HitRadius);
            if (t > 0f && t < limit) { limit = t; hit = e; }
            if (e.Kind is SurfaceEnemyKind.Stalker or SurfaceEnemyKind.Raider or SurfaceEnemyKind.Sniper or SurfaceEnemyKind.Heavy or SurfaceEnemyKind.Brute or SurfaceEnemyKind.Mech)
            {
                // Tall bodies: a second sphere for the legs
                float t2 = RaySphere(o, dir, e.Center - new Vector3(0f, e.Kind == SurfaceEnemyKind.Brute ? 1.6f : 0.75f, 0f), e.HitRadius * 0.85f);
                if (t2 > 0f && t2 < limit) { limit = t2; hit = e; }
            }
        }
        return hit;
    }

    private float PropBlock(Vector3 o, Vector3 dir, float best)
    {
        if (Interior != null) return best;
        foreach (var prop in Props)
        {
            if (prop.Kind is not (SurfacePropKind.Rock or SurfacePropKind.Pillar or SurfacePropKind.Wreck)) continue;
            Vector3 c = prop.Pos + new Vector3(0f, prop.Size.Y * 0.45f, 0f);
            float r = MathF.Min(MathF.Max(prop.Radius, prop.Size.Y * 0.4f), prop.Radius * 1.15f);
            float t = RaySphere(o, dir, c, r);
            if (t > 0f && t < best) best = t;
        }
        return best;
    }

    private void FireLaser()
    {
        _fireCd = FireInterval;
        Heat += 0.1f;
        Recoil = 1f;
        if (Heat >= 1f)
        {
            Heat = 1f;
            Overheated = true;
            SetMessage("RIFLE OVERHEATED", 1.4f);
        }
        Events.Add(new SurfaceEvent(SurfaceSfx.Fire, 0f, 0f));
        Vector3 o = Eye, dir = Forward;
        float best = PropBlock(o, dir, RayWorld(o, dir, BeamRange));
        var hit = FirstEnemyOnRay(o, dir, ref best);
        float len = MathF.Min(best, BeamRange);
        Vector3 end = o + dir * len;
        Fx.Add(new SurfaceFx { Kind = 0, A = Muzzle(dir), B = end, Life = 0.07f, MaxLife = 0.07f });
        if (best < BeamRange) for (int i = 0; i < 5; i++) AddSpark(end, hit != null ? 1 : 0);
        if (hit != null) DamageEnemy(hit, BeamDamage);
    }

    private void FireScatter()
    {
        Recoil = 1.6f;
        ShakeTimer = MathF.Max(ShakeTimer, 0.08f);
        Events.Add(new SurfaceEvent(SurfaceSfx.Shotgun, 0f, 0f));
        Vector3 f = Forward;
        Vector3 r = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitY)), u = Vector3.Cross(r, f);
        var hits = new Dictionary<SurfaceEnemy, float>();
        for (int i = 0; i < 9; i++)
        {
            float a = (float)_rng.NextDouble() * MathF.Tau, s = (float)Math.Sqrt(_rng.NextDouble()) * 0.085f;
            Vector3 dir = Vector3.Normalize(f + r * MathF.Cos(a) * s + u * MathF.Sin(a) * s);
            float best = PropBlock(Eye, dir, RayWorld(Eye, dir, 55f));
            var hit = FirstEnemyOnRay(Eye, dir, ref best);
            float len = MathF.Min(best, 55f);
            Fx.Add(new SurfaceFx { Kind = 8, A = Muzzle(dir), B = Eye + dir * len, Life = 0.09f, MaxLife = 0.09f });
            if (len < 55f) AddSpark(Eye + dir * len, hit != null ? 1 : 2);
            if (hit != null) hits[hit] = hits.GetValueOrDefault(hit) + 11f;
        }
        foreach (var (e, dmg) in hits) if (e.Alive) DamageEnemy(e, dmg);
    }

    private void FirePlasma()
    {
        Recoil = 1.3f;
        Events.Add(new SurfaceEvent(SurfaceSfx.Plasma, 0f, 0f));
        Vector3 dir = Forward;
        Bolts.Add(new SurfaceBolt { Kind = 3, Pos = Muzzle(dir), Vel = dir * 40f, Life = 4f, Damage = 85f, Splash = 5f });
    }

    private void FireRail()
    {
        Recoil = 2f;
        ShakeTimer = MathF.Max(ShakeTimer, 0.12f);
        Events.Add(new SurfaceEvent(SurfaceSfx.Rail, 0f, 0f));
        Vector3 o = Eye, dir = Forward;
        float wall = PropBlock(o, dir, RayWorld(o, dir, 260f));
        // Pierces every body on the line up to the first wall
        var pierced = new List<SurfaceEnemy>();
        foreach (var e in Enemies)
        {
            if (!e.Alive || e.Zone != Zone) continue;
            float t = RaySphere(o, dir, e.Center, e.HitRadius * 1.1f);
            if (t > 0f && t < wall) pierced.Add(e);
        }
        float len = MathF.Min(wall, 260f);
        Fx.Add(new SurfaceFx { Kind = 7, A = Muzzle(dir), B = o + dir * len, Life = 0.45f, MaxLife = 0.45f });
        if (len < 260f) for (int i = 0; i < 10; i++) AddSpark(o + dir * len, 0);
        foreach (var e in pierced) DamageEnemy(e, 130f);
    }

    public void DamageEnemy(SurfaceEnemy e, float dmg)
    {
        if (!e.Alive) return;
        if (e.Kind is SurfaceEnemyKind.Heavy or SurfaceEnemyKind.Brute or SurfaceEnemyKind.Mech) dmg *= 0.85f;   // armour
        if (e.Kind == SurfaceEnemyKind.Thargoid) dmg *= 0.8f;   // bio-hull
        e.Hp -= dmg;
        e.HitFlash = 0.12f;
        e.AwareTimer = 8f;
        if (e.Kind == SurfaceEnemyKind.Stalker) e.Charge = 1.6f;   // shimmer drops for a moment
        HitMarker = 1f;
        Events.Add(new SurfaceEvent(SurfaceSfx.EnemyHit, 0f, 0f));
        if (e.Hp <= 0f) KillEnemy(e);
    }

    private static long BountyOf(SurfaceEnemyKind k) => k switch
    {
        SurfaceEnemyKind.Drone => 250,
        SurfaceEnemyKind.Crawler => 160,
        SurfaceEnemyKind.Turret => 400,
        SurfaceEnemyKind.Spitter => 280,
        SurfaceEnemyKind.Stalker => 350,
        SurfaceEnemyKind.Swarmer => 40,
        SurfaceEnemyKind.Brute => 1800,
        SurfaceEnemyKind.Raider => 300,
        SurfaceEnemyKind.Sniper => 380,
        SurfaceEnemyKind.Thargoid => 3000,
        SurfaceEnemyKind.Thargon => 150,
        SurfaceEnemyKind.Mech => 700,
        _ => 600
    };

    private void KillEnemy(SurfaceEnemy e)
    {
        e.Alive = false;
        e.Cloak = 0f;
        Kills++;
        long bounty = DifficultyRules.ScaleReward(BountyOf(e.Kind), Difficulty);
        BountyCashTenths += bounty;
        SetMessage($"{e.Label} DOWN +{MarketDatabase.FormatCredits(bounty)}", 1.8f);
        bool big = e.Kind is SurfaceEnemyKind.Brute or SurfaceEnemyKind.Mech or SurfaceEnemyKind.Heavy or SurfaceEnemyKind.Turret or SurfaceEnemyKind.Thargoid;
        float size = e.Kind switch
        {
            SurfaceEnemyKind.Brute => 2.2f,
            SurfaceEnemyKind.Thargoid => 2.6f,
            SurfaceEnemyKind.Swarmer => 0.35f,
            SurfaceEnemyKind.Thargon => 0.5f,
            SurfaceEnemyKind.Mech => 1.4f,
            _ => 1f
        };
        Events.Add(new SurfaceEvent(SurfaceSfx.EnemyDown, PanOf(e.Center), big ? 1f : 0.6f * size));
        Fx.Add(new SurfaceFx { Kind = 3, A = e.Center, Life = 0.35f * size, MaxLife = 0.35f * size, Vel = new Vector3(size, 0f, 0f) });
        bool organic = e.Kind is SurfaceEnemyKind.Crawler or SurfaceEnemyKind.Spitter or SurfaceEnemyKind.Stalker or SurfaceEnemyKind.Swarmer;
        if (organic)
            Fx.Add(new SurfaceFx { Kind = 6, A = e.Center, Life = 0.8f, MaxLife = 0.8f, Vel = new Vector3(size, 0f, 0f) });
        else
            Fx.Add(new SurfaceFx { Kind = 5, A = e.Center, Life = 0.6f * size, MaxLife = 0.6f * size, Vel = new Vector3(size, 0f, 0f) });
        int puffs = (int)(6 * size);
        for (int i = 0; i < puffs; i++)
        {
            Vector3 v = new((float)_rng.NextDouble() - 0.5f, 0.8f + (float)_rng.NextDouble(), (float)_rng.NextDouble() - 0.5f);
            Fx.Add(new SurfaceFx { Kind = 4, A = e.Center + v * 0.5f * size, Vel = v * 1.6f, Life = 2.2f + (float)_rng.NextDouble(), MaxLife = 3.2f });
        }
        if (Vector3.Distance(e.Center, Pos) < 25f * size) ShakeTimer = MathF.Max(ShakeTimer, 0.25f * size);
        for (int i = 0; i < (int)(14 * size); i++)
        {
            Vector3 v = new((float)_rng.NextDouble() * 2 - 1, (float)_rng.NextDouble() * 1.4f + 0.3f, (float)_rng.NextDouble() * 2 - 1);
            Fx.Add(new SurfaceFx { Kind = 2, A = e.Center, Vel = v * 7f, Life = 1.2f, MaxLife = 1.2f, B = new Vector3(organic ? 1f : 0f, 0f, 0f) });
        }
        // Loot: ammo cells, and the big ones drop a med kit
        Vector3 drop = new(e.Pos.X, FloorAt(e.Pos.X, e.Pos.Z), e.Pos.Z);
        if (e.Kind == SurfaceEnemyKind.Thargoid)
        {
            // The mothership's death silences its kryllings, and leaves an artefact behind
            foreach (var t in Enemies)
            {
                if (!t.Alive || t.Kind != SurfaceEnemyKind.Thargon || t.Zone != e.Zone) continue;
                t.Alive = false;
                Fx.Add(new SurfaceFx { Kind = 5, A = t.Center, Life = 0.4f, MaxLife = 0.4f, Vel = new Vector3(0.5f, 0f, 0f) });
            }
            Relics.Add(new SurfaceRelic { Zone = e.Zone, Kind = 3, Pos = drop, ValueTenths = DifficultyRules.ScaleReward(5000, Difficulty) });
            Pickups.Add(new SurfacePickup { Zone = e.Zone, Kind = 2, Pos = drop + new Vector3(2f, 0f, 0f) });
            SetMessage("KRYLL DESTROYED - ARTEFACT DROPPED!", 3f);
            ObjectiveKill(e);
            return;
        }
        if (e.Kind == SurfaceEnemyKind.Brute || e.Kind == SurfaceEnemyKind.Heavy)
        {
            Pickups.Add(new SurfacePickup { Zone = e.Zone, Kind = 2, Pos = drop + new Vector3(1.2f, 0f, 0f) });
            Pickups.Add(new SurfacePickup { Zone = e.Zone, Kind = 1, Pos = drop - new Vector3(1.2f, 0f, 0f) });
        }
        else if (e.Kind != SurfaceEnemyKind.Swarmer && _rng.NextDouble() < (e.IsHumanoid ? 0.6 : 0.25))
            Pickups.Add(new SurfacePickup { Zone = e.Zone, Kind = 1, Pos = drop });
        ObjectiveKill(e);
    }

    /// <summary>Blast at <paramref name="c"/>: damage falls off to 30% at the rim.</summary>
    private void Explode(Vector3 c, float radius, float dmg, bool fromPlayer, bool acid)
    {
        Fx.Add(new SurfaceFx { Kind = acid ? 6 : 5, A = c, Life = 0.55f, MaxLife = 0.55f, Vel = new Vector3(radius / 4f, 0f, 0f) });
        if (!acid)
        {
            Fx.Add(new SurfaceFx { Kind = 3, A = c, Life = 0.3f, MaxLife = 0.3f, Vel = new Vector3(radius / 4f, 0f, 0f) });
            for (int i = 0; i < 4; i++)
            {
                Vector3 v = new((float)_rng.NextDouble() - 0.5f, 0.7f + (float)_rng.NextDouble(), (float)_rng.NextDouble() - 0.5f);
                Fx.Add(new SurfaceFx { Kind = 4, A = c + v, Vel = v * 1.4f, Life = 2f, MaxLife = 3f });
            }
        }
        for (int i = 0; i < 8; i++) AddSpark(c, acid ? 3 : 2);
        Events.Add(new SurfaceEvent(acid ? SurfaceSfx.Spit : SurfaceSfx.Blast, PanOf(c), Math.Clamp(1f - Vector3.Distance(c, Pos) / 80f, 0.1f, 1f)));
        if (Vector3.Distance(c, Pos) < radius * 4f) ShakeTimer = MathF.Max(ShakeTimer, acid ? 0.05f : 0.2f);
        if (fromPlayer)
            foreach (var e in Enemies)
            {
                if (!e.Alive || e.Zone != Zone) continue;
                float d = Vector3.Distance(e.Center, c) - e.HitRadius * 0.5f;
                if (d < radius) DamageEnemy(e, dmg * (1f - 0.7f * MathF.Max(0f, d) / radius));
            }
        float pd = Vector3.Distance(Pos + new Vector3(0f, 1f, 0f), c);
        if (pd < radius) DamagePlayer(dmg * (fromPlayer ? 0.35f : 1f) * (1f - 0.7f * pd / radius), PanOf(c));
    }

    // ---------------- enemies ----------------

    private float SenseRange(SurfaceEnemy e) => e.Kind switch
    {
        SurfaceEnemyKind.Sniper => 120f,
        SurfaceEnemyKind.Turret => 70f,
        SurfaceEnemyKind.Swarmer => 40f,
        SurfaceEnemyKind.Stalker => 55f,
        SurfaceEnemyKind.Mech => Interior != null ? 40f : 55f,
        _ => Interior != null ? 50f : 95f
    };

    public SurfaceEnemy SpawnEnemy(SurfaceEnemyKind kind, float x, float z, SurfaceZone zone = SurfaceZone.Surface)
    {
        if (zone == SurfaceZone.Surface)
        {
            float lim = SurfaceTerrain.Half - 20f;
            x = Math.Clamp(x, -lim, lim);
            z = Math.Clamp(z, -lim, lim);
        }
        var inter = zone switch { SurfaceZone.Factory => Factory, SurfaceZone.Cave => Cave, _ => null };
        float ground = inter?.FloorAt(x, z) ?? Terrain.WalkHeightAt(x, z);
        float hp = kind switch
        {
            SurfaceEnemyKind.Drone => 34f,
            SurfaceEnemyKind.Crawler => 50f,
            SurfaceEnemyKind.Turret => 140f,
            SurfaceEnemyKind.Spitter => 70f,
            SurfaceEnemyKind.Stalker => 60f,
            SurfaceEnemyKind.Swarmer => 12f,
            SurfaceEnemyKind.Brute => 560f,
            SurfaceEnemyKind.Raider => 75f,
            SurfaceEnemyKind.Sniper => 55f,
            SurfaceEnemyKind.Thargoid => 320f,
            SurfaceEnemyKind.Thargon => 14f,
            SurfaceEnemyKind.Mech => 190f,
            _ => 230f
        } * DifficultyRules.EnemyHull(Difficulty);
        float lift = kind switch
        {
            SurfaceEnemyKind.Drone or SurfaceEnemyKind.Thargon => inter != null ? MathF.Min(3f, inter.CeilAt(x, z) - ground - 1.3f) : 4f,
            SurfaceEnemyKind.Thargoid => inter != null ? MathF.Min(4f, inter.CeilAt(x, z) - ground - 2.6f) : 14f,
            _ => 0f
        };
        var e = new SurfaceEnemy
        {
            Kind = kind, Zone = zone, Hp = hp, MaxHp = hp,
            Pos = new Vector3(x, ground + lift, z),
            FireCd = 1.5f + (float)_rng.NextDouble() * 2f,
            StrafeSign = _rng.Next(2) == 0 ? -1f : 1f,
            Anim = (float)_rng.NextDouble() * 10f,
            Yaw = (float)_rng.NextDouble() * MathF.Tau,
            Cloak = kind == SurfaceEnemyKind.Stalker ? 0.9f : 0f,
            LosTimer = (float)_rng.NextDouble() * 0.3f
        };
        e.Home = e.Pos;
        Enemies.Add(e);
        return e;
    }

    private SurfaceEnemyKind PickSurfaceKind(StarSystem system)
    {
        var pool = new List<SurfaceEnemyKind> { SurfaceEnemyKind.Drone, SurfaceEnemyKind.Drone, SurfaceEnemyKind.Crawler, SurfaceEnemyKind.Crawler,
            SurfaceEnemyKind.Raider, SurfaceEnemyKind.Raider, SurfaceEnemyKind.Raider, SurfaceEnemyKind.Spitter, SurfaceEnemyKind.Spitter, SurfaceEnemyKind.Sniper };
        if (Difficulty != Difficulty.Easy) pool.Add(SurfaceEnemyKind.Stalker);
        if (Difficulty == Difficulty.Hard || system.Government <= 2) pool.Add(SurfaceEnemyKind.Heavy);
        if (Difficulty == Difficulty.Hard || system.Government <= 1) pool.Add(SurfaceEnemyKind.Mech);
        return pool[_rng.Next(pool.Count)];
    }

    private void SpawnInitialEnemies(StarSystem system)
    {
        int extra = Difficulty == Difficulty.Hard ? 2 : Difficulty == Difficulty.Normal ? 1 : 0;
        int count = 5 + (7 - system.Government) / 2 + extra;
        // Every ruin cache has a guard; some get a sentry turret
        int g = 0;
        foreach (var relic in Relics.Where(r => r.Zone == SurfaceZone.Surface))
        {
            var kind = g % 2 == 0 ? SurfaceEnemyKind.Turret : (_rng.Next(2) == 0 ? SurfaceEnemyKind.Raider : SurfaceEnemyKind.Crawler);
            SpawnEnemy(kind, relic.Pos.X + _rng.Next(-9, 10), relic.Pos.Z + _rng.Next(-9, 10));
            g++;
        }
        for (int i = 0; i < count; i++)
        {
            var kind = PickSurfaceKind(system);
            float a = (float)_rng.NextDouble() * MathF.Tau, d = (kind == SurfaceEnemyKind.Sniper ? 130f : 70f) + (float)_rng.NextDouble() * 100f;
            if (kind == SurfaceEnemyKind.Swarmer) continue;
            SpawnEnemy(kind, MathF.Cos(a) * d, MathF.Sin(a) * d);
        }
        // Sentries flank the factory door
        Vector3 side = new(FactoryFacing.Z, 0f, -FactoryFacing.X);
        SpawnEnemy(SurfaceEnemyKind.Turret, FactoryDoor.X + side.X * 8f, FactoryDoor.Z + side.Z * 8f);
        if (Difficulty != Difficulty.Easy) SpawnEnemy(SurfaceEnemyKind.Turret, FactoryDoor.X - side.X * 8f, FactoryDoor.Z - side.Z * 8f);

        // Factory: sentries, raider squads, a heavy, drones, and the Brute guarding the reactor core
        var fs = Factory.SpawnSpots;
        for (int i = 0; i < fs.Count; i++)
        {
            Vector3 p = fs[i];
            var kind = (i % 4) switch { 0 => SurfaceEnemyKind.Turret, 1 => SurfaceEnemyKind.Raider, 2 => i % 8 == 6 ? SurfaceEnemyKind.Mech : SurfaceEnemyKind.Drone, _ => SurfaceEnemyKind.Raider };
            SpawnEnemy(kind, p.X, p.Z, SurfaceZone.Factory);
            if (i % 2 == 1) SpawnEnemy(SurfaceEnemyKind.Raider, p.X + 2.5f, p.Z + 2f, SurfaceZone.Factory);
        }
        if (fs.Count > 1) SpawnEnemy(SurfaceEnemyKind.Heavy, fs[fs.Count / 2].X - 2f, fs[fs.Count / 2].Z, SurfaceZone.Factory);
        SpawnEnemy(SurfaceEnemyKind.Brute, Factory.BossSpot.X, Factory.BossSpot.Z, SurfaceZone.Factory);

        // Cave: swarmer nests, spitters, stalkers, crawlers
        var cs = Cave.SpawnSpots;
        for (int i = 0; i < cs.Count; i++)
        {
            Vector3 p = cs[i];
            switch (i % 4)
            {
                case 0:
                    for (int k = 0; k < 5 + extra; k++) SpawnEnemy(SurfaceEnemyKind.Swarmer, p.X + (float)(_rng.NextDouble() - 0.5) * 3f, p.Z + (float)(_rng.NextDouble() - 0.5) * 3f, SurfaceZone.Cave);
                    break;
                case 1: SpawnEnemy(SurfaceEnemyKind.Spitter, p.X, p.Z, SurfaceZone.Cave); break;
                case 2: SpawnEnemy(SurfaceEnemyKind.Stalker, p.X, p.Z, SurfaceZone.Cave); break;
                default: SpawnEnemy(SurfaceEnemyKind.Crawler, p.X, p.Z, SurfaceZone.Cave); break;
            }
        }
        foreach (var e in Enemies) e.AwareTimer = 0f;

        // A Kryll may drop in out of witchspace partway through the expedition
        double chance = Difficulty switch { Difficulty.Easy => 0.4, Difficulty.Normal => 0.6, _ => 0.85 } + (system.Government == 0 ? 0.15 : 0.0);
        ThargoidAt = _rng.NextDouble() < chance ? 70f + (float)_rng.NextDouble() * 80f : -1f;
    }

    /// <summary>Seconds into the expedition when the Kryll incursion arrives (-1 = never).</summary>
    public float ThargoidAt = -1f;
    public bool ThargoidArrived;

    /// <summary>A Kryll mothership and its first kryllings materialise ~75 m from the player.</summary>
    public SurfaceEnemy SpawnThargoidIncursion()
    {
        ThargoidArrived = true;
        float a = (float)_rng.NextDouble() * MathF.Tau;
        float x = Pos.X + MathF.Cos(a) * 75f, z = Pos.Z + MathF.Sin(a) * 75f;
        var t = SpawnEnemy(SurfaceEnemyKind.Thargoid, x, z);
        t.AwareTimer = 30f;
        for (int k = 0; k < 2; k++)
        {
            var th = SpawnEnemy(SurfaceEnemyKind.Thargon, t.Pos.X + (k == 0 ? 3f : -3f), t.Pos.Z);
            th.AwareTimer = 30f;
        }
        Fx.Add(new SurfaceFx { Kind = 5, A = t.Pos, Life = 1.2f, MaxLife = 1.2f, Vel = new Vector3(3f, 0f, 0f) });
        SetMessage("WITCHSPACE RUPTURE - KRYLL INCURSION!", 3.5f);
        Events.Add(new SurfaceEvent(SurfaceSfx.ThargoidArrive, PanOf(t.Pos), 0f));
        return t;
    }

    private void MoveFly(SurfaceEnemy e, Vector3 want, float dt, float accel, float height, float radius)
    {
        e.Vel = Vector3.Lerp(e.Vel, want, MathF.Min(1f, dt * accel));
        Vector3 p = e.Pos + e.Vel * dt;
        p = CollideWorld(p, radius);
        float hover = Interior != null
            ? Interior.FloorAt(p.X, p.Z) + MathF.Max(0.8f, MathF.Min(height, Interior.CeilAt(p.X, p.Z) - Interior.FloorAt(p.X, p.Z) - radius - 0.4f))
            : MathF.Max(Terrain.HeightAt(p.X, p.Z), Terrain.LiquidLevel) + height;
        hover += MathF.Sin(e.Anim * 1.7f) * 0.35f;
        p.Y += (hover - p.Y) * MathF.Min(1f, dt * 2.5f);
        e.Pos = ClampWorld(p);
    }

    private Vector3 ChaseDir(SurfaceEnemy e, Vector3 direct)
    {
        if (Interior == null || e.HasLos) return direct;
        Vector3 f = Interior.FlowDir(e.Pos);
        return f == Vector3.Zero ? direct : f;
    }

    private void MoveGround(SurfaceEnemy e, Vector3 want, float dt, float radius, float accel)
    {
        e.Vel = Vector3.Lerp(e.Vel, want, MathF.Min(1f, dt * accel));
        Vector3 p = e.Pos + e.Vel * dt;
        p = CollideWorld(p, radius);
        if (Interior == null && InLiquid(p) && !InLiquid(e.Pos)) p = e.Pos;
        p.Y = FloorAt(p.X, p.Z);
        e.Pos = ClampWorld(p);
        e.Stride += new Vector2(e.Vel.X, e.Vel.Z).Length() * dt;
        if (new Vector2(e.Vel.X, e.Vel.Z).LengthSquared() > 0.3f) e.Yaw = TurnToward(e.Yaw, MathF.Atan2(e.Vel.X, e.Vel.Z), dt * 6f);
    }

    private static float TurnToward(float from, float to, float maxStep)
    {
        float d = to - from;
        while (d > MathF.PI) d -= MathF.Tau;
        while (d < -MathF.PI) d += MathF.Tau;
        return from + Math.Clamp(d, -maxStep, maxStep);
    }

    private void ShootAt(SurfaceEnemy e, Vector3 from, int kind, float speed, float dmg, float spread, float splash = 0f)
    {
        Vector3 target = Pos + new Vector3(0f, 1.1f, 0f);
        Vector3 aim = Vector3.Normalize(target - from);
        Vector3 r = Vector3.Normalize(Vector3.Cross(aim, Vector3.UnitY)), u = Vector3.Cross(r, aim);
        aim = Vector3.Normalize(aim + r * ((float)_rng.NextDouble() - 0.5f) * 2f * spread + u * ((float)_rng.NextDouble() - 0.5f) * 2f * spread);
        Bolts.Add(new SurfaceBolt { Kind = kind, Pos = from + aim * 0.6f, Vel = aim * speed, Life = 4f, Damage = dmg * EnemyDamageScale, Splash = splash });
        e.ShotFlash = 0.09f;
        float dist = Vector3.Distance(from, Pos);
        Events.Add(new SurfaceEvent(kind switch { 6 => SurfaceSfx.Gunshot, 2 => SurfaceSfx.Rocket, 7 => SurfaceSfx.ThargoidFire, _ => SurfaceSfx.EnemyFire }, PanOf(from), Math.Clamp(dist / 75f, 0f, 1f)));
    }

    private void Lob(SurfaceEnemy e, Vector3 from, int kind, float dmg, float splash)
    {
        Vector3 target = Pos + new Vector3(0f, 0.4f, 0f);
        float dist = Vector3.Distance(from, target);
        float t = Math.Clamp(dist / 17f, 0.6f, 2.3f);
        Vector3 v = (target - from) / t;
        v.Y += 0.5f * Gravity * t;
        Bolts.Add(new SurfaceBolt { Kind = kind, Pos = from, Vel = v, Life = 5f, Damage = dmg * EnemyDamageScale, Splash = splash });
        e.ShotFlash = 0.09f;
        Events.Add(new SurfaceEvent(kind == 1 ? SurfaceSfx.Spit : SurfaceSfx.Rocket, PanOf(from), Math.Clamp(dist / 75f, 0f, 1f)));
    }

    private void UpdateEnemies(float dt, bool playerActive)
    {
        float dmgScale = EnemyDamageScale;
        Interior?.UpdateFlow(Pos);
        foreach (var d in Enemies) if (!d.Alive) d.DeadTime += dt;
        // Index loop: a Kryll can launch kryllings (append to the list) mid-update
        for (int ei = 0; ei < Enemies.Count; ei++)
        {
            var e = Enemies[ei];
            if (!e.Alive || e.Zone != Zone) continue;
            e.Anim += dt;
            e.HitFlash = MathF.Max(0f, e.HitFlash - dt);
            e.ShotFlash = MathF.Max(0f, e.ShotFlash - dt);
            e.AwareTimer = MathF.Max(0f, e.AwareTimer - dt);
            Vector3 to = Pos - e.Pos;
            to.Y = 0f;
            float dist = to.Length();
            Vector3 dir = dist > 0.01f ? to / dist : Vector3.UnitZ;
            Vector3 side = new(dir.Z, 0f, -dir.X);

            e.LosTimer -= dt;
            if (e.LosTimer <= 0f)
            {
                e.LosTimer = 0.25f;
                e.HasLos = playerActive && dist < SenseRange(e) && LineOfSightWorld(e.Center, Eye);
            }
            if (playerActive && (e.HasLos || dist < 6f)) e.AwareTimer = MathF.Max(e.AwareTimer, 6f);
            bool aware = playerActive && e.Aware;
            float faceYaw = MathF.Atan2(dir.X, dir.Z);
            e.FireCd -= dt;
            e.AttackCd -= dt;

            switch (e.Kind)
            {
                case SurfaceEnemyKind.Drone:
                {
                    Vector3 want = Vector3.Zero;
                    if (aware)
                    {
                        Vector3 c = ChaseDir(e, dir);
                        if (dist > 22f || !e.HasLos) want += c * 7f;
                        else if (dist < 10f) want -= dir * 5f;
                        if (e.HasLos) want += side * e.StrafeSign * 4.5f;
                        if (_rng.NextDouble() < dt * 0.35) e.StrafeSign = -e.StrafeSign;
                    }
                    else want += new Vector3(MathF.Sin(e.Anim * 0.4f), 0f, MathF.Cos(e.Anim * 0.33f)) * 2f;
                    e.Vel = Vector3.Lerp(e.Vel, want, MathF.Min(1f, dt * 2f));
                    Vector3 p = e.Pos + e.Vel * dt;
                    p = CollideWorld(p, 0.9f);
                    float hover = Interior != null
                        ? Interior.FloorAt(p.X, p.Z) + MathF.Min(3f, Interior.CeilAt(p.X, p.Z) - Interior.FloorAt(p.X, p.Z) - 1.3f)
                        : MathF.Max(Terrain.HeightAt(p.X, p.Z), Terrain.LiquidLevel) + 3.6f;
                    hover += MathF.Sin(e.Anim * 2.1f) * 0.4f;
                    p.Y += (hover - p.Y) * MathF.Min(1f, dt * 3f);
                    e.Pos = ClampWorld(p);
                    e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 4f);
                    if (aware && e.HasLos && dist < 75f && e.FireCd <= 0f)
                    {
                        e.FireCd = (1.5f + (float)_rng.NextDouble() * 1.1f) * (Difficulty switch { Difficulty.Hard => 0.8f, Difficulty.Normal => 1f, _ => 1.2f });
                        ShootAt(e, e.Pos, 0, 34f, 9f, 0.03f);
                    }
                    break;
                }
                case SurfaceEnemyKind.Crawler:
                {
                    Vector3 want = aware ? ChaseDir(e, dir) * 7.6f : new Vector3(MathF.Sin(e.Anim * 0.3f), 0f, MathF.Cos(e.Anim * 0.27f)) * 1.5f;
                    if (aware && dist < 1.6f) want = Vector3.Zero;
                    MoveGround(e, want, dt, 0.8f, 4f);
                    if (aware && dist < 1.9f) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 8f);
                    if (aware && dist < 2.1f && MathF.Abs(Pos.Y - e.Pos.Y) < 2.5f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 0.9f;
                        DamagePlayer(11f * dmgScale, PanOf(e.Pos));
                    }
                    break;
                }
                case SurfaceEnemyKind.Turret:
                {
                    e.Yaw = TurnToward(e.Yaw, aware ? faceYaw : e.Yaw + 0.4f, dt * (aware ? 2.6f : 0.3f));
                    float off = MathF.Abs(TurnToward(e.Yaw, faceYaw, 10f) - e.Yaw);
                    if (aware && e.HasLos && dist < 65f && off < 0.2f && e.FireCd <= 0f)
                    {
                        if (e.BurstLeft <= 0) e.BurstLeft = 4;
                        Vector3 head = e.Pos + new Vector3(0f, 1.7f, 0f) + new Vector3(MathF.Sin(e.Yaw), 0f, MathF.Cos(e.Yaw)) * 1.1f;
                        ShootAt(e, head, 0, 42f, 7f, 0.025f);
                        e.BurstLeft--;
                        e.FireCd = e.BurstLeft > 0 ? 0.16f : 2.4f;
                    }
                    break;
                }
                case SurfaceEnemyKind.Spitter:
                {
                    Vector3 want;
                    if (!aware) want = new Vector3(MathF.Sin(e.Anim * 0.25f), 0f, MathF.Cos(e.Anim * 0.21f)) * 1.2f;
                    else if (dist > 26f || !e.HasLos) want = ChaseDir(e, dir) * 5f;
                    else if (dist < 13f) want = -dir * 4.5f;
                    else want = side * e.StrafeSign * 3f;
                    if (_rng.NextDouble() < dt * 0.3) e.StrafeSign = -e.StrafeSign;
                    MoveGround(e, want, dt, 0.9f, 3f);
                    if (aware && e.HasLos) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 5f);
                    if (aware && e.HasLos && dist < 38f && e.FireCd <= 0f)
                    {
                        e.FireCd = 2.6f + (float)_rng.NextDouble();
                        Lob(e, e.Pos + new Vector3(0f, 1.6f, 0f) + dir * 0.9f, 1, 14f, 2.6f);
                    }
                    break;
                }
                case SurfaceEnemyKind.Stalker:
                {
                    e.Charge = MathF.Max(0f, e.Charge - dt);
                    float cloakTarget = aware && dist > 8f && e.Charge <= 0f ? 0.92f : !aware ? 0.92f : 0f;
                    e.Cloak += (cloakTarget - e.Cloak) * MathF.Min(1f, dt * 3f);
                    Vector3 want = aware
                        ? ChaseDir(e, dir) * 10.5f + side * MathF.Sin(e.Anim * 3f) * (dist > 6f ? 4f : 0f)
                        : new Vector3(MathF.Sin(e.Anim * 0.3f), 0f, MathF.Cos(e.Anim * 0.25f)) * 1.5f;
                    if (aware && dist < 1.5f) want = Vector3.Zero;
                    MoveGround(e, want, dt, 0.6f, 5f);
                    if (aware && dist < 2.2f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 1.0f;
                        e.Charge = 1.2f;
                        e.Yaw = faceYaw;
                        DamagePlayer(17f * dmgScale, PanOf(e.Pos));
                    }
                    break;
                }
                case SurfaceEnemyKind.Swarmer:
                {
                    Vector3 jitter = new(MathF.Sin(e.Anim * 9f + e.StrafeSign * 3f), 0f, MathF.Cos(e.Anim * 7f));
                    Vector3 want = aware ? ChaseDir(e, dir) * 9f + jitter * 2.5f : jitter * 1.2f;
                    if (aware && dist < 1.1f) want = jitter;
                    MoveGround(e, want, dt, 0.35f, 6f);
                    if (aware && dist < 1.4f && MathF.Abs(Pos.Y - e.Pos.Y) < 1.8f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 0.6f;
                        DamagePlayer(4f * dmgScale, PanOf(e.Pos));
                    }
                    break;
                }
                case SurfaceEnemyKind.Brute:
                {
                    Vector3 want = aware && (dist > 14f || !e.HasLos) ? ChaseDir(e, dir) * 2.7f : Vector3.Zero;
                    MoveGround(e, want, dt, 1.8f, 1.5f);
                    if (aware) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 1.6f);
                    if (aware && dist < 4.8f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 2f;
                        ShakeTimer = MathF.Max(ShakeTimer, 0.35f);
                        Fx.Add(new SurfaceFx { Kind = 3, A = e.Pos + new Vector3(0f, 0.3f, 0f), Life = 0.3f, MaxLife = 0.3f, Vel = new Vector3(1.5f, 0f, 0f) });
                        Events.Add(new SurfaceEvent(SurfaceSfx.Blast, PanOf(e.Pos), 1f));
                        DamagePlayer(20f * dmgScale, PanOf(e.Pos));
                    }
                    if (aware && e.HasLos && dist < 55f && e.FireCd <= 0f)
                    {
                        if (e.BurstLeft <= 0) e.BurstLeft = 2;
                        Vector3 fwd = new(MathF.Sin(e.Yaw), 0f, MathF.Cos(e.Yaw)), sd = new(fwd.Z, 0f, -fwd.X);
                        Vector3 pod = e.Pos + new Vector3(0f, 4.1f, 0f) + sd * (e.BurstLeft == 2 ? 1.5f : -1.5f) + fwd * 0.6f;
                        ShootAt(e, pod, 2, 20f, 26f, 0.05f, 4f);
                        e.BurstLeft--;
                        e.FireCd = e.BurstLeft > 0 ? 0.45f : 3.4f;
                    }
                    break;
                }
                case SurfaceEnemyKind.Raider:
                {
                    Vector3 want;
                    if (!aware) want = new Vector3(MathF.Sin(e.Anim * 0.2f), 0f, MathF.Cos(e.Anim * 0.17f)) * 1.3f;
                    else if (dist > 30f || !e.HasLos) want = ChaseDir(e, dir) * 5.6f;
                    else if (dist < 9f) want = -dir * 4f + side * e.StrafeSign * 2f;
                    else want = side * e.StrafeSign * 3.6f;
                    if (_rng.NextDouble() < dt * 0.45) e.StrafeSign = -e.StrafeSign;
                    MoveGround(e, want, dt, 0.5f, 5f);
                    if (aware && e.HasLos) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 7f);
                    if (aware && e.HasLos && dist < 46f && e.FireCd <= 0f)
                    {
                        if (e.BurstLeft <= 0) e.BurstLeft = 4;
                        Vector3 gun = e.Pos + new Vector3(0f, 1.45f, 0f) + dir * 0.6f;
                        ShootAt(e, gun, 6, 55f, 5.5f, 0.045f + dist * 0.0009f);
                        e.BurstLeft--;
                        e.FireCd = e.BurstLeft > 0 ? 0.14f : 2.3f + (float)_rng.NextDouble() * 0.9f;
                    }
                    break;
                }
                case SurfaceEnemyKind.Mech:
                {
                    // Plods in to mid range, strafes, fires three-shot laser bursts; punches anything that gets close
                    Vector3 want;
                    if (!aware) want = new Vector3(MathF.Sin(e.Anim * 0.15f), 0f, MathF.Cos(e.Anim * 0.13f)) * 1.1f;
                    else if (dist > 20f || !e.HasLos) want = ChaseDir(e, dir) * 3.6f;
                    else if (dist < 3.2f) want = Vector3.Zero;
                    else if (dist < 8f) want = ChaseDir(e, dir) * 3.4f;
                    else want = side * e.StrafeSign * 2.4f;
                    if (_rng.NextDouble() < dt * 0.3) e.StrafeSign = -e.StrafeSign;
                    MoveGround(e, want, dt, 0.7f, 3.5f);
                    if (aware) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 4f);
                    if (aware && dist < 2.9f && MathF.Abs(Pos.Y - e.Pos.Y) < 2.2f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 1.9f;
                        e.FireCd = MathF.Max(e.FireCd, 0.8f);
                        ShakeTimer = MathF.Max(ShakeTimer, 0.2f);
                        DamagePlayer(12f * dmgScale, PanOf(e.Pos));
                    }
                    else if (aware && e.HasLos && dist > 3f && dist < 34f && e.FireCd <= 0f)
                    {
                        // Slow, visible bolts in short bursts: dodgeable, and only from where you can see it
                        if (e.BurstLeft <= 0) e.BurstLeft = 3;
                        Vector3 fwd = new(MathF.Sin(e.Yaw), 0f, MathF.Cos(e.Yaw));
                        ShootAt(e, e.Pos + new Vector3(0f, 1.6f, 0f) + fwd * 0.8f, 0, 30f, 5f, 0.045f + dist * 0.0008f);
                        e.BurstLeft--;
                        e.FireCd = e.BurstLeft > 0 ? 0.28f : 3.2f + (float)_rng.NextDouble() * 1.2f;
                    }
                    break;
                }
                case SurfaceEnemyKind.Sniper:
                {
                    Vector3 want = Vector3.Zero;
                    if (aware && dist < 18f) want = -dir * 5.5f + side * e.StrafeSign * 2f;
                    else if (aware && !e.HasLos) want = ChaseDir(e, dir) * 3.5f;
                    if (e.Charge > 0f) want = Vector3.Zero;
                    MoveGround(e, want, dt, 0.5f, 4f);
                    if (aware && e.HasLos) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 4f);
                    if (aware && e.HasLos && dist < 120f && e.FireCd <= 0f)
                    {
                        if (e.Charge <= 0f) Events.Add(new SurfaceEvent(SurfaceSfx.SniperCharge, PanOf(e.Pos), 0f));
                        e.Charge += dt / 1.9f;
                        if (e.Charge >= 1f)
                        {
                            e.Charge = 0f;
                            e.FireCd = 3.2f;
                            ShootAt(e, e.Pos + new Vector3(0f, 1.55f, 0f) + dir * 0.7f, 5, 150f, 22f, 0.008f);
                        }
                    }
                    else e.Charge = MathF.Max(0f, e.Charge - dt);
                    break;
                }
                case SurfaceEnemyKind.Thargoid:
                {
                    // Circles the player at a stand-off distance, spinning, firing green pulse bursts and launching kryllings
                    Vector3 want = Vector3.Zero;
                    if (aware)
                    {
                        if (dist > 38f || !e.HasLos) want = ChaseDir(e, dir) * 6f;
                        else if (dist < 20f) want = -dir * 4f;
                        want += side * e.StrafeSign * 5f;
                        if (_rng.NextDouble() < dt * 0.12) e.StrafeSign = -e.StrafeSign;
                    }
                    MoveFly(e, want, dt, 1.2f, 11f, 2.6f);
                    e.Yaw += dt * 0.9f;
                    if (aware && e.HasLos && dist < 80f && e.FireCd <= 0f)
                    {
                        if (e.BurstLeft <= 0) e.BurstLeft = 3;
                        ShootAt(e, e.Pos - new Vector3(0f, 0.6f, 0f), 7, 30f, 12f, 0.04f, 2.6f);
                        e.BurstLeft--;
                        e.FireCd = e.BurstLeft > 0 ? 0.3f : 2.6f;
                    }
                    if (aware && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 9f;
                        int alive = 0;
                        foreach (var o in Enemies) if (o.Alive && o.Kind == SurfaceEnemyKind.Thargon && o.Zone == e.Zone) alive++;
                        if (alive < 4)
                        {
                            var th = SpawnEnemy(SurfaceEnemyKind.Thargon, e.Pos.X, e.Pos.Z, e.Zone);
                            th.Pos = e.Pos - new Vector3(0f, 1.5f, 0f);
                            th.AwareTimer = 20f;
                            Events.Add(new SurfaceEvent(SurfaceSfx.ThargoidArrive, PanOf(e.Pos), 1f));
                        }
                    }
                    break;
                }
                case SurfaceEnemyKind.Thargon:
                {
                    // Fast darting drones: swoop in, ram, peel away
                    Vector3 want;
                    if (!aware) want = new Vector3(MathF.Sin(e.Anim * 0.8f), 0f, MathF.Cos(e.Anim * 0.7f)) * 3f;
                    else if (e.Charge > 0f) want = -dir * 9f + side * e.StrafeSign * 6f;
                    else want = ChaseDir(e, dir) * 12f + side * MathF.Sin(e.Anim * 2.3f) * 5f;
                    e.Charge = MathF.Max(0f, e.Charge - dt);
                    MoveFly(e, want, dt, 3.5f, dist < 8f ? 1.3f : 3.2f, 0.6f);
                    e.Yaw += dt * 4f;
                    if (aware && dist < 1.8f && MathF.Abs(Eye.Y - e.Pos.Y) < 2.2f && e.AttackCd <= 0f)
                    {
                        e.AttackCd = 1.2f;
                        e.Charge = 1.4f;
                        DamagePlayer(7f * dmgScale, PanOf(e.Pos));
                    }
                    if (aware && e.HasLos && dist > 8f && dist < 45f && e.FireCd <= 0f)
                    {
                        e.FireCd = 2.4f + (float)_rng.NextDouble();
                        ShootAt(e, e.Pos, 7, 36f, 5f, 0.05f);
                    }
                    break;
                }
                case SurfaceEnemyKind.Heavy:
                {
                    Vector3 want = !aware ? Vector3.Zero : dist > 12f || !e.HasLos ? ChaseDir(e, dir) * 3.2f : side * e.StrafeSign * 1.2f;
                    MoveGround(e, want, dt, 0.75f, 2.5f);
                    if (aware && e.HasLos) e.Yaw = TurnToward(e.Yaw, faceYaw, dt * 3f);
                    if (aware && e.HasLos && e.FireCd <= 0f)
                    {
                        Vector3 gun = e.Pos + new Vector3(0f, 1.5f, 0f) + dir * 0.8f;
                        if (dist < 17f)
                        {
                            for (int k = 0; k < 5; k++) ShootAt(e, gun, 6, 48f, 5f, 0.12f);
                            e.FireCd = 2.0f;
                        }
                        else if (dist < 38f)
                        {
                            Lob(e, gun + new Vector3(0f, 0.4f, 0f), 4, 22f, 4f);
                            e.FireCd = 3.8f;
                        }
                    }
                    break;
                }
            }
        }

        // Bodies of a size don't stack on top of each other
        for (int i = 0; i < Enemies.Count; i++)
        {
            var a = Enemies[i];
            if (!a.Alive || a.Zone != Zone || a.Kind == SurfaceEnemyKind.Turret) continue;
            for (int j = i + 1; j < Enemies.Count; j++)
            {
                var b = Enemies[j];
                if (!b.Alive || b.Zone != Zone || b.Kind == SurfaceEnemyKind.Turret || a.Flies != b.Flies) continue;
                float min = (a.HitRadius + b.HitRadius) * 1.05f;
                Vector3 d = a.Pos - b.Pos;
                d.Y = 0f;
                float l = d.Length();
                if (l < min && l > 1e-3f)
                {
                    Vector3 push = d / l * (min - l) * 0.5f;
                    a.Pos += push;
                    b.Pos -= push;
                }
            }
        }

        if (!playerActive || Zone != SurfaceZone.Surface) return;
        if (!ThargoidArrived && ThargoidAt >= 0f && Elapsed >= ThargoidAt) SpawnThargoidIncursion();
        _reinforceTimer -= dt;
        if (_reinforceTimer <= 0f)
        {
            _reinforceTimer = Difficulty == Difficulty.Hard ? 45f : 60f;
            if (AliveEnemies < MaxAlive)
            {
                float a = (float)_rng.NextDouble() * MathF.Tau;
                float x = Pos.X + MathF.Cos(a) * 90f, z = Pos.Z + MathF.Sin(a) * 90f;
                switch (_rng.Next(Difficulty == Difficulty.Easy ? 3 : 4))
                {
                    case 0:
                        SpawnEnemy(SurfaceEnemyKind.Drone, x, z);
                        SpawnEnemy(SurfaceEnemyKind.Crawler, x + 4f, z);
                        break;
                    case 1:
                        SpawnEnemy(SurfaceEnemyKind.Raider, x, z);
                        SpawnEnemy(SurfaceEnemyKind.Raider, x + 3f, z + 2f);
                        break;
                    case 2:
                        SpawnEnemy(SurfaceEnemyKind.Spitter, x, z);
                        for (int k = 0; k < 4; k++) SpawnEnemy(SurfaceEnemyKind.Swarmer, x + k, z - 2f);
                        break;
                    default:
                        SpawnEnemy(SurfaceEnemyKind.Stalker, x, z);
                        SpawnEnemy(SurfaceEnemyKind.Raider, x + 3f, z);
                        break;
                }
                SetMessage("MOTION DETECTED - HOSTILES INBOUND", 2.5f);
                Events.Add(new SurfaceEvent(SurfaceSfx.Alert, 0f, 0f));
            }
        }
    }

    // ---------------- projectiles ----------------

    private bool WorldBlocked(Vector3 p)
    {
        if (Interior != null) return Interior.Blocked(p);
        if (p.Y <= Terrain.WalkHeightAt(p.X, p.Z)) return true;
        Vector3 lo = p - FactoryPos;
        Vector3 side = new(FactoryFacing.Z, 0f, -FactoryFacing.X);
        return MathF.Abs(Vector3.Dot(lo, side)) < 13f && MathF.Abs(Vector3.Dot(lo, FactoryFacing)) < 9f && lo.Y < 12f && lo.Y > -2f;
    }

    private void UpdateBolts(float dt)
    {
        Vector3 body = Pos + new Vector3(0f, 1.0f, 0f);
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            var b = Bolts[i];
            Vector3 prev = b.Pos;
            if (b.Kind is 1 or 4) b.Vel.Y -= Gravity * dt;
            if (b.Kind == 2)
            {
                // Rockets home in, but turn slowly
                Vector3 want = Vector3.Normalize(body - b.Pos);
                float sp = b.Vel.Length();
                Vector3 cur = b.Vel / sp;
                b.Vel = Vector3.Normalize(Vector3.Lerp(cur, want, MathF.Min(1f, dt * 0.9f))) * sp;
                if (_rng.NextDouble() < dt * 25) Fx.Add(new SurfaceFx { Kind = 4, A = b.Pos, Vel = new Vector3(0f, 0.4f, 0f), Life = 1.1f, MaxLife = 1.6f });
            }
            b.Pos += b.Vel * dt;
            b.Life -= dt;
            bool remove = b.Life <= 0f;
            Vector3 seg = b.Pos - prev;
            float segLen = seg.Length();

            if (!remove && b.Kind == 3)
            {
                // Player plasma: detonate on the first body it touches
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Zone != Zone || segLen < 1e-4f) continue;
                    float t = Math.Clamp(Vector3.Dot(e.Center - prev, seg) / (segLen * segLen), 0f, 1f);
                    if (Vector3.Distance(prev + seg * t, e.Center) < e.HitRadius + 0.3f)
                    {
                        Explode(prev + seg * t, b.Splash, b.Damage, fromPlayer: true, acid: false);
                        remove = true;
                        break;
                    }
                }
            }
            else if (!remove && segLen > 1e-4f)
            {
                float t = Math.Clamp(Vector3.Dot(body - prev, seg) / (segLen * segLen), 0f, 1f);
                if (Vector3.Distance(prev + seg * t, body) < (b.Kind == 5 ? 0.75f : 0.95f))
                {
                    if (b.Splash > 0f) Explode(prev + seg * t, b.Splash, b.Damage, false, b.Kind == 1);
                    else DamagePlayer(b.Damage, PanOf(prev));
                    remove = true;
                }
            }
            if (!remove && WorldBlocked(b.Pos))
            {
                if (b.Splash > 0f) Explode(prev, b.Splash, b.Damage, b.Kind == 3, b.Kind == 1);
                else AddSpark(prev, 2);
                remove = true;
            }
            if (remove) Bolts.RemoveAt(i);
            else Bolts[i] = b;
        }
    }

    // ---------------- relics, pickups, doors ----------------

    private void UpdateRelics()
    {
        foreach (var r in Relics)
        {
            if (r.Taken || r.Zone != Zone) continue;
            Vector2 d = new(r.Pos.X - Pos.X, r.Pos.Z - Pos.Z);
            if (d.Length() < 2.6f && MathF.Abs(r.Pos.Y - Pos.Y) < 3f)
            {
                r.Taken = true;
                RelicsTaken++;
                RelicCashTenths += r.ValueTenths;
                int left = Relics.Count(x => !x.Taken);
                string what = r.Kind switch { 1 => "REACTOR CORE", 2 => "CRYSTAL HEART", 3 => "KRYLL ARTEFACT", _ => "RELIC" };
                SetMessage(left > 0
                    ? $"{what} SECURED +{MarketDatabase.FormatCredits(r.ValueTenths)} - {left} LEFT"
                    : $"ALL RELICS SECURED +{MarketDatabase.FormatCredits(r.ValueTenths)} - GET BACK TO THE PAD", 3f);
                Events.Add(new SurfaceEvent(SurfaceSfx.Pickup, 0f, 0f));
            }
        }
    }

    private void UpdatePickups()
    {
        foreach (var p in Pickups)
        {
            if (p.Taken || p.Zone != Zone) continue;
            Vector2 d = new(p.Pos.X - Pos.X, p.Pos.Z - Pos.Z);
            if (d.Length() > 1.9f || MathF.Abs(p.Pos.Y - Pos.Y) > 2.5f) continue;
            switch (p.Kind)
            {
                case 2:
                    if (Hp >= 99.5f) continue;
                    Hp = MathF.Min(100f, Hp + 45f);
                    SetMessage("MED KIT +45 HEALTH", 1.8f);
                    break;
                case 0:
                    AddAmmo(SurfaceWeapon.Scatter, 12);
                    AddAmmo(SurfaceWeapon.Plasma, 4);
                    AddAmmo(SurfaceWeapon.Rail, 3);
                    SetMessage("AMMO CRATE: SCATTER +12  PLASMA +4  RAIL +3", 2.2f);
                    break;
                default:
                    int w = 1 + _rng.Next(3);
                    int n = w == 1 ? 6 : w == 2 ? 2 : 1;
                    AddAmmo((SurfaceWeapon)w, n);
                    SetMessage($"{WeaponNames[w]} AMMO +{n}", 1.6f);
                    break;
            }
            p.Taken = true;
            Events.Add(new SurfaceEvent(SurfaceSfx.Ammo, 0f, 0f));
        }
    }

    public void AddAmmo(SurfaceWeapon w, int n) => Ammo[(int)w] = Math.Min(MaxAmmo[(int)w], Ammo[(int)w] + n);

    private void UpdateDoors(bool use)
    {
        if (Zone == SurfaceZone.Surface)
        {
            if (Vector2.Distance(new(Pos.X, Pos.Z), new(FactoryDoor.X, FactoryDoor.Z)) < 4.5f)
            {
                UsePrompt = "[E] ENTER THE FACTORY";
                if (use) EnterZone(SurfaceZone.Factory);
            }
            else if (Vector2.Distance(new(Pos.X, Pos.Z), new(CaveMouth.X, CaveMouth.Z)) < 4.5f)
            {
                UsePrompt = "[E] ENTER THE CAVE";
                if (use) EnterZone(SurfaceZone.Cave);
            }
            return;
        }
        var inter = Interior!;
        if (Vector2.Distance(new(Pos.X, Pos.Z), new(inter.ExitPos.X, inter.ExitPos.Z)) < 3.4f)
        {
            UsePrompt = "[E] GO BACK OUTSIDE";
            if (use) EnterZone(SurfaceZone.Surface);
        }
    }

    public void EnterZone(SurfaceZone zone)
    {
        var from = Zone;
        if (zone == from) return;
        Bolts.Clear();
        Fx.Clear();
        Zone = zone;
        VelY = 0f;
        Pitch = 0f;
        ZoneFade = 1f;
        Events.Add(new SurfaceEvent(SurfaceSfx.Door, 0f, 0f));
        if (zone == SurfaceZone.Surface)
        {
            Vector3 door = from == SurfaceZone.Factory ? FactoryDoor + FactoryFacing * 2.5f : CaveMouth + CaveFacing * 3f;
            Vector3 facing = from == SurfaceZone.Factory ? FactoryFacing : CaveFacing;
            Pos = new Vector3(door.X, Terrain.WalkHeightAt(door.X, door.Z), door.Z);
            Yaw = MathF.Atan2(facing.X, facing.Z);
            SetMessage("BACK ON THE SURFACE", 2f);
            return;
        }
        var inter = Interior!;
        Pos = inter.EntrancePos;
        Yaw = inter.EntranceYaw;
        int hostiles = Enemies.Count(e => e.Alive && e.Zone == zone);
        SetMessage(zone == SurfaceZone.Factory
            ? $"AUTOMATED FACTORY - {hostiles} HOSTILE SIGNATURES"
            : $"CAVE SYSTEM - {hostiles} LIFE SIGNS. FLASHLIGHT ON", 3f);
    }
}
