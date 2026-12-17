using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>A free-floating patch of glowing gas in world space (e.g. what a dead Thargoid leaves behind).</summary>
public struct MistCloud
{
    public Vector3 Pos;
    public Vector3 Vel;
    public float Radius;        // starting world radius
    public float Expand;        // radius multiplier reached at the end of its life (1 = no growth)
    public float Life;
    public float MaxLife;
    public Vector3 Color;       // linear RGB 0..1 at birth
    public Vector3 ColorEnd;    // colour it cools to by the end of its life
    public float Delay;         // seconds before it appears (secondary blasts)
    public float Intensity;
    public float Swirl;
    public float Seed;
}

/// <summary>
/// Volumetric glow-mist: a sickly green aura around Thargoid craft and lingering gas clouds where they die.
/// The look comes from SpaceShaders.DrawMist; this partial keeps the clouds in world space, moving them with the
/// player-centred frame like explosions, and decides which ships wear an aura.
/// </summary>
public sealed partial class SpaceWorld
{
    public static readonly Vector3 ThargoidMistColor = new(0.32f, 1.0f, 0.42f);

    public List<MistCloud> MistClouds { get; } = [];

    /// <summary>Spawn a glowing gas cloud anywhere (any colour). Returns nothing; clouds fade out on their own.</summary>
    public void SpawnMistCloud(Vector3 pos, float radius, Vector3 color, float life,
        float intensity = 0.85f, float expand = 1.6f, float swirl = 0.45f, Vector3? drift = null,
        Vector3? colorEnd = null, float delay = 0f)
    {
        MistClouds.Add(new MistCloud
        {
            Pos = pos,
            Vel = drift ?? Vector3.Zero,
            Radius = MathF.Max(1f, radius),
            Expand = MathF.Max(0.2f, expand),
            Life = MathF.Max(0.1f, life),
            MaxLife = MathF.Max(0.1f, life),
            Color = color,
            ColorEnd = colorEnd ?? color,
            Delay = MathF.Max(0f, delay),
            Intensity = intensity,
            Swirl = swirl,
            Seed = _rng.NextSingle()
        });
    }

    /// <summary>Thargoid-family craft that carry a mist aura (and leave a cloud when destroyed).</summary>
    public static bool HasThargoidMist(ShipType type) =>
        type is ShipType.Thargoid or ShipType.Thargon or ShipType.ThargoidHive or ShipType.SeedSpire;

    private void SpawnDeathMist(SpaceEntity victim)
    {
        if (!HasThargoidMist(victim.Type)) return;
        float r = victim.Blueprint.BoundingRadius;
        bool small = victim.Type == ShipType.Thargon;
        // The aura lingers and spreads where the ship died, drifting on with a little of its momentum.
        SpawnMistCloud(victim.Position, r * 2.2f, ThargoidMistColor,
            life: small ? 7f : 14f,
            intensity: small ? 0.7f : 1.0f,
            expand: 2.2f,
            swirl: 0.7f,
            drift: victim.Nose * MathF.Min(victim.Speed, 120f) * 0.15f);
    }

    private void UpdateMistClouds(float dt)
    {
        for (int i = MistClouds.Count - 1; i >= 0; i--)
        {
            var m = MistClouds[i];
            if (m.Delay > 0f) { m.Delay -= dt; MistClouds[i] = m; continue; }
            m.Life -= dt;
            if (m.Life <= 0f) { MistClouds.RemoveAt(i); continue; }
            m.Pos += m.Vel * dt;
            m.Vel *= MathF.Max(0f, 1f - dt * 0.25f);
            MistClouds[i] = m;
        }
    }

    private void RotateMistClouds(Quaternion qRot)
    {
        for (int i = 0; i < MistClouds.Count; i++)
        {
            var m = MistClouds[i];
            m.Pos = Vector3.Transform(m.Pos, qRot);
            m.Vel = Vector3.Transform(m.Vel, qRot);
            MistClouds[i] = m;
        }
    }

    private void ShiftMistClouds(float dz)
    {
        for (int i = 0; i < MistClouds.Count; i++)
        {
            var m = MistClouds[i];
            m.Pos.Z -= dz;
            MistClouds[i] = m;
        }
    }

    /// <summary>Current world radius and brightness of a cloud: fades in fast, spreads, then thins away.</summary>
    public static (float radius, float intensity) MistCloudState(in MistCloud m)
    {
        float age = 1f - Math.Clamp(m.Life / m.MaxLife, 0f, 1f);
        float grow = 1f - (1f - age) * (1f - age);                  // ease-out spread
        float radius = m.Radius * (0.55f + (m.Expand - 0.55f) * grow);
        float fadeIn = Math.Clamp(age / 0.06f, 0f, 1f);
        float fadeOut = Math.Clamp((1f - age) / 0.55f, 0f, 1f);
        return (radius, m.Intensity * fadeIn * fadeOut * fadeOut);
    }

    private void RenderMistClouds(Rectangle vp, float cx, float cy, float fov)
    {
        if (!ShadedGraphics || MistClouds.Count == 0) return;
        foreach (var m in MistClouds)
        {
            if (m.Delay > 0f) continue;
            var (radius, intensity) = MistCloudState(m);
            float age = 1f - Math.Clamp(m.Life / m.MaxLife, 0f, 1f);
            Vector3 col = Vector3.Lerp(m.Color, m.ColorEnd, MathF.Sqrt(age));
            DrawMistAt(WorldToViewSpace(m.Pos), radius, col, intensity, m.Seed, m.Swirl, vp, cx, cy, fov);
        }
    }

    /// <summary>
    /// The living aura of a Thargoid craft: a wide glow behind the hull (front = false) and a thin veil drawn over it
    /// (front = true) so the ship sits inside the mist. Brighter at full strength, flaring when hit.
    /// </summary>
    private void RenderShipMistAura(SpaceEntity e, Vector3 viewPos, float damageRatio, float hitFlash,
        Rectangle vp, float cx, float cy, float fov, bool front = false)
    {
        if (!ShadedGraphics || e.IsCloaked || !HasThargoidMist(e.Type)) return;
        bool big = e.Type is ShipType.ThargoidHive or ShipType.SeedSpire;
        float scale = big ? 1.75f : e.Type == ShipType.Thargon ? 3.0f : 2.7f;
        float strength = (big ? 0.7f : 0.85f) * (0.45f + 0.55f * (1f - damageRatio)) + hitFlash * 0.7f;
        float seed = (e.Id % 97) / 97f;
        if (front)
            DrawMistAt(viewPos, e.Blueprint.BoundingRadius * scale * 0.8f, ThargoidMistColor, strength * 0.28f, seed + 0.37f, 0.8f, vp, cx, cy, fov);
        else
            DrawMistAt(viewPos, e.Blueprint.BoundingRadius * scale, ThargoidMistColor, strength, seed, big ? 0.25f : 0.55f, vp, cx, cy, fov);
    }

    private void DrawMistAt(Vector3 viewPos, float worldRadius, Vector3 color, float intensity, float seed, float swirl,
        Rectangle vp, float cx, float cy, float fov)
    {
        if (intensity <= 0.01f || viewPos.Z <= 20f) return;
        float sx = cx + viewPos.X * fov / viewPos.Z;
        float sy = cy - viewPos.Y * fov / viewPos.Z;
        float sr = worldRadius * fov / viewPos.Z;
        if (sr < 3f) return;
        sr = MathF.Min(sr, MathF.Max(vp.Width, vp.Height) * 1.5f);
        if (sx + sr < vp.X || sx - sr > vp.X + vp.Width || sy + sr < vp.Y || sy - sr > vp.Y + vp.Height) return;

        // Up close the haze would cover the whole screen; thin it so the cockpit view stays readable.
        float nearFade = Math.Clamp((viewPos.Z - 20f) / MathF.Max(40f, worldRadius * 1.2f), 0.25f, 1f);
        intensity *= nearFade;

        if (_shaders?.MistReady == true)
        {
            _shaders.DrawMist(sx, sy, sr, color, intensity, seed, _simTime, swirl);
            return;
        }

        // No shader support: a plain additive gradient keeps the glow readable.
        byte a = (byte)Math.Clamp((int)(intensity * 90f), 0, 255);
        Color inner = new((byte)(color.X * 255f), (byte)(color.Y * 255f), (byte)(color.Z * 255f), a);
        Raylib.BeginBlendMode(BlendMode.Additive);
        Raylib.DrawCircleGradient((int)sx, (int)sy, sr * 0.9f, inner, new Color(0, 0, 0, 0));
        Raylib.EndBlendMode();
    }
}
