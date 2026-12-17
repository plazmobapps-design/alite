using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// The player's death: instead of cutting straight to the title, the camera swings out to a chase view and the
/// Cobra blows apart (flash, fireballs, secondary blasts, tumbling hull plates, smoke). After a few seconds the
/// screen fades to black and the game returns to the title as before.
/// </summary>
public sealed partial class SpaceWorld
{
    public const float DeathSequenceSeconds = 4.5f;
    private const float DeathHullVisibleSeconds = 0.12f;

    /// <summary>Seconds since the ship was destroyed, or -1 while alive.</summary>
    public float DeathTimer { get; private set; } = -1f;
    public bool IsDying => DeathTimer >= 0f;

    private void StartDeathSequence(CommanderState cmd)
    {
        if (IsDying) return;
        DeathTimer = 0f;
        View = CockpitView.ThirdPerson;
        if (IsHyperspaceCountingDown) { HyperspaceCountdown = 0f; _pendingHyperTarget = -1; _audio.StopHyperdriveSpoolUp(); }
        CancelInSystemJump(silent: true);
        Hail = null;
        PlayerLaserFlash = 0f;

        // The Cobra itself, as a throwaway entity, goes through the full layered ship explosion
        var wreck = CreateEntity(ShipType.CobraMk3, Vector3.Zero, isStation: false);
        wreck.Nose = Vector3.UnitZ;
        wreck.Speed = Speed;
        SpawnShipExplosion(wreck);

        // ...then a chain of extra blasts as the fuel and energy banks go up
        float r = wreck.Blueprint.BoundingRadius;
        Vector3 hot = new(1f, 0.75f, 0.3f), cool = new(0.8f, 0.14f, 0.04f);
        for (int i = 0; i < 6; i++)
        {
            Vector3 dir = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f) + new Vector3(0f, 0f, 0.001f));
            float delay = 0.25f + i * 0.22f + _rng.NextSingle() * 0.1f;
            SpawnMistCloud(dir * r * (0.4f + _rng.NextSingle()), r * (0.9f + 0.3f * (i % 3)), hot, life: 1.2f,
                intensity: 1.4f, expand: 2.6f, swirl: 0.8f, drift: dir * 30f, colorEnd: cool, delay: delay);
        }
        SpawnMistCloud(Vector3.Zero, r * 2.4f, new Vector3(0.45f, 0.12f, 0.05f), life: 7f, intensity: 0.6f, expand: 3.4f,
            swirl: 0.5f, colorEnd: new Vector3(0.1f, 0.03f, 0.02f), delay: 0.6f);

        // Hull plates tumbling away
        for (int i = 0; i < 8; i++)
        {
            Vector3 dir = Vector3.Normalize(new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f, _rng.NextSingle() - 0.5f) + new Vector3(0f, 0f, 0.001f));
            var plate = CreateEntity(ShipType.AlloyPlate, dir * r * 0.5f, isStation: false);
            plate.IsCanister = true;
            plate.Nose = dir;
            RebuildBasisFromNose(plate);
            plate.Speed = 70f + _rng.NextSingle() * 130f;
            plate.RollRate = (_rng.NextSingle() - 0.5f) * 6f;
            plate.PitchRate = (_rng.NextSingle() - 0.5f) * 6f;
            plate.DepartTimer = DeathSequenceSeconds + 1f;
            Entities.Add(plate);
        }

        _audio.PlayExplosion(0f, 1.6f);
        TriggerShake(0.9f, 11f);
        SetMessage("DRIFTER DESTROYED", DeathSequenceSeconds);
    }

    /// <summary>"Ship destroyed" card over the death cam, then a fade to black.</summary>
    private void RenderDeathOverlay(Rectangle vp, CommanderState cmd, BitmapFont font)
    {
        float t = DeathTimer;
        float cx = vp.X + vp.Width * 0.5f, cy = vp.Y + vp.Height * 0.42f;

        // Hit flash right at the moment of destruction
        if (t < 0.35f)
        {
            byte a = (byte)Math.Clamp((int)(230f * (1f - t / 0.35f)), 0, 230);
            Raylib.DrawRectangleRec(vp, new Color((byte)255, (byte)235, (byte)200, a));
        }

        // Fade to black for the hand-off to the title screen (the card stays readable on top)
        float fadeStart = DeathSequenceSeconds - 1.4f;
        if (t > fadeStart)
        {
            byte a = (byte)Math.Clamp((int)(255f * (t - fadeStart) / 1.4f), 0, 255);
            Raylib.DrawRectangleRec(vp, new Color((byte)0, (byte)0, (byte)0, a));
        }

        if (t > 1.1f)
        {
            float k = Math.Clamp((t - 1.1f) / 0.6f, 0f, 1f);
            byte a = (byte)(255 * k);
            font.DrawTextCentered("YOUR SHIP HAS BEEN DESTROYED", cx, cy, 3, C64Palette.WithAlpha(C64Palette.LightRed, a));
            font.DrawTextCentered($"COMMANDER {cmd.Name.ToUpperInvariant()} - {cmd.CombatRating.ToUpperInvariant()} ({cmd.DisplayKills} KILLS)",
                cx, cy + 40f, 2, C64Palette.WithAlpha(C64Palette.LightGrey, a));
        }
    }
}
