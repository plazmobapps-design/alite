using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// The in-system jump as a short sequence instead of a teleport: the drive spools up, the ship enters a warp
/// tunnel (the world is moved while the tunnel hides the view), then drops out with a flash. Raiders with
/// interdictors can rip the ship out of the tunnel early and attack.
/// </summary>
public sealed partial class SpaceWorld
{
    private enum JumpPhase { None, Spool, Transit, Interdicted }

    public const float JumpSpoolSeconds = 0.9f;
    public const float JumpTransitSeconds = 1.4f;
    public const float JumpShiftAt = 0.5f;            // fraction of the transit when the world is moved
    public const float JumpInterdictFlashSeconds = 0.9f;

    private JumpPhase _jumpPhase;
    private float _jumpTimer;
    private bool _jumpShifted;
    private bool _jumpWillInterdict;
    private float[] _streakAngle = [];
    private float[] _streakSeed = [];
    private float[] _streakSpeed = [];

    public bool InSystemJumpActive => _jumpPhase != JumpPhase.None;
    public bool InSystemJumpInterdicted => _jumpPhase == JumpPhase.Interdicted;

    /// <summary>Chance a jump gets interdicted: ~3% in the safest systems up to ~8% in anarchies.</summary>
    public static float InterdictionChance(StarSystem sys) => 0.03f + (7 - Math.Clamp((int)sys.Government, 0, 7)) * 0.007f;

    /// <summary>After an interdiction, this many clean jumps must pass before another can happen.</summary>
    public const int InterdictionCooldownJumps = 5;
    private int _cleanJumpsSinceInterdiction = InterdictionCooldownJumps;

    /// <summary>Starts the jump sequence (J). Pressing J again while spooling cancels it.</summary>
    public bool TryInSystemJump(CommanderState cmd, StarSystem? sys = null, bool? forceInterdict = null)
    {
        if (_jumpPhase == JumpPhase.Spool)
        {
            CancelInSystemJump(silent: false);
            return false;
        }
        if (InSystemJumpActive) return false;
        if (!PlanInSystemJump(cmd, out _)) return false;

        float chance = sys != null ? InterdictionChance(sys) : 0.04f;
        bool cooledDown = _cleanJumpsSinceInterdiction >= InterdictionCooldownJumps;
        _jumpWillInterdict = forceInterdict ?? (cooledDown && _rng.NextSingle() < chance);
        _jumpPhase = JumpPhase.Spool;
        _jumpTimer = 0f;
        _jumpShifted = false;
        BuildStreaks();
        _audio.PlayHyperdriveSpoolUp(JumpSpoolSeconds);
        SetMessage("JUMP DRIVE SPOOLING - [J] TO CANCEL", JumpSpoolSeconds + 0.2f);
        return true;
    }

    public void CancelInSystemJump(bool silent)
    {
        if (_jumpPhase == JumpPhase.None) return;
        _jumpPhase = JumpPhase.None;
        _jumpTimer = 0f;
        _audio.StopHyperdriveSpoolUp();
        if (!silent)
        {
            SetMessage("JUMP CANCELLED", 1.4f);
            _audio.PlayHyperspaceAbort();
        }
    }

    private void BuildStreaks()
    {
        const int n = 160;
        _streakAngle = new float[n];
        _streakSeed = new float[n];
        _streakSpeed = new float[n];
        for (int i = 0; i < n; i++)
        {
            _streakAngle[i] = _rng.NextSingle() * MathF.Tau;
            _streakSeed[i] = _rng.NextSingle();
            _streakSpeed[i] = 0.7f + _rng.NextSingle() * 0.9f;
        }
    }

    /// <summary>Advances the jump sequence. Safe to call every frame.</summary>
    public void UpdateInSystemJump(float dt, CommanderState cmd, StarSystem sys)
    {
        if (_jumpPhase == JumpPhase.None) return;
        if (IsDocked || HyperspaceTimer > 0f || IsHyperspaceCountingDown || IsDockingInProgress)
        {
            CancelInSystemJump(silent: true);
            return;
        }
        _jumpTimer += dt;

        switch (_jumpPhase)
        {
            case JumpPhase.Spool:
                // A ship closing in while the drive spools mass-locks it
                if (Entities.Any(e => !e.IsStation && !e.IsCanister && e.Position.Length() < 1600f))
                {
                    _audio.StopHyperdriveSpoolUp();
                    _jumpPhase = JumpPhase.None;
                    SetMessage("JUMP ABORTED - MASS LOCKED", 1.8f);
                    _audio.PlayHyperspaceAbort();
                    return;
                }
                if (_jumpTimer >= JumpSpoolSeconds)
                {
                    _jumpPhase = JumpPhase.Transit;
                    _jumpTimer = 0f;
                    _audio.StopHyperdriveSpoolUp();   // the whine is a sustained voice: it only ends when released
                    _audio.PlayMicroJump();
                    TriggerShake(0.25f, 3f);
                    SetMessage("JUMP DRIVE ENGAGED", JumpTransitSeconds);
                }
                break;

            case JumpPhase.Transit:
                if (!_jumpShifted && _jumpTimer >= JumpTransitSeconds * JumpShiftAt)
                {
                    _jumpShifted = true;
                    if (!PlanInSystemJump(cmd, out float dist))
                    {
                        CancelInSystemJump(silent: true);
                        return;
                    }
                    if (_jumpWillInterdict)
                    {
                        ShiftForJump(dist * (0.35f + _rng.NextSingle() * 0.3f));
                        Interdict(cmd, sys);
                        return;
                    }
                    ShiftForJump(dist);
                    _cleanJumpsSinceInterdiction++;
                }
                if (_jumpTimer >= JumpTransitSeconds)
                {
                    _jumpPhase = JumpPhase.None;
                    ArrivalFlashTimer = 0.45f;
                    SetMessage("IN-SYSTEM JUMP COMPLETE", 1.5f);
                }
                break;

            case JumpPhase.Interdicted:
                if (_jumpTimer >= JumpInterdictFlashSeconds) _jumpPhase = JumpPhase.None;
                break;
        }
    }

    private void Interdict(CommanderState cmd, StarSystem sys)
    {
        _jumpPhase = JumpPhase.Interdicted;
        _jumpTimer = 0f;
        _cleanJumpsSinceInterdiction = 0;
        _audio.StopHyperdriveSpoolUp();
        _audio.PlayInterdiction();
        TriggerShake(0.7f, 9f);
        DrainPlayerEnergy(6f);   // the hull takes the jolt

        ShipType[] light = [ShipType.Sidewinder, ShipType.Mamba, ShipType.Krait, ShipType.Gecko, ShipType.Adder];
        ShipType[] heavy = [ShipType.FerDeLance, ShipType.AspMk2, ShipType.CobraMk1, ShipType.Vulture, ShipType.CorsairGunship];
        int count = sys.Government <= 1 ? 2 : 1 + (_rng.NextSingle() < 0.35f ? 1 : 0);
        for (int i = 0; i < count; i++)
        {
            var pool = cmd.StandingTier >= 3 && _rng.NextSingle() < 0.5f ? heavy : light;
            // Close enough to mass-lock the drive: you fight or fly clear before jumping again
            float side = (i == 0 ? 1f : -1f) * (300f + _rng.NextSingle() * 400f);
            Vector3 pos = EnsureClearOfCelestials(new Vector3(side, (_rng.NextSingle() - 0.5f) * 300f, 900f + _rng.NextSingle() * 400f));
            var raider = SpawnShip(pool[_rng.Next(pool.Length)], pos, hostile: true, "INTERDICTION");
            SpawnHyperspaceFlash(pos, isCop: false);
            raider.FireCooldown = 1.2f;   // a beat to react
        }
        SetMessage(count > 1 ? "INTERDICTED! RAIDERS PULLED YOU OUT OF THE JUMP" : "INTERDICTED! A RAIDER PULLED YOU OUT OF THE JUMP", 3.2f);
    }

    // ───────────────────────────── visuals ─────────────────────────────

    private void RenderInSystemJump(Rectangle vp, float cx, float cy, BitmapFont font)
    {
        if (_jumpPhase == JumpPhase.None) return;
        float maxR = MathF.Sqrt(vp.Width * vp.Width + vp.Height * vp.Height) * 0.55f;

        if (_jumpPhase == JumpPhase.Spool)
        {
            float p = Math.Clamp(_jumpTimer / JumpSpoolSeconds, 0f, 1f);
            // Faint streaks begin to stretch toward the edges while the drive winds up
            DrawStreaks(cx, cy, maxR, p * 0.18f, p * 0.35f, new Color(170, 215, 255, 255), outward: true, t: _jumpTimer * 0.3f);
            // Edge glow
            byte a = (byte)(p * 70f);
            Raylib.DrawRectangleLinesEx(vp, 6f + p * 10f, new Color((byte)80, (byte)160, (byte)255, a));
            float barW = 220f;
            Rectangle bar = new(cx - barW * 0.5f, cy + 46f, barW, 6f);
            Raylib.DrawRectangleRec(bar, C64Palette.WithAlpha(C64Palette.DarkGrey, 200));
            Raylib.DrawRectangle((int)bar.X, (int)bar.Y, (int)(barW * p), (int)bar.Height, C64Palette.Cyan);
            font.DrawTextCentered("JUMP DRIVE SPOOLING", cx, cy + 58f, 1, C64Palette.Cyan);
            return;
        }

        if (_jumpPhase == JumpPhase.Transit)
        {
            float p = Math.Clamp(_jumpTimer / JumpTransitSeconds, 0f, 1f);
            float intensity = MathF.Pow(MathF.Sin(MathF.PI * p), 0.55f);   // 0 -> 1 at the shift -> 0

            // The tunnel hides the scene around the moment the world is moved
            Raylib.DrawRectangleRec(vp, new Color((byte)4, (byte)10, (byte)28, (byte)(intensity * 238f)));

            // Tunnel rings rushing outward
            for (int k = 0; k < 7; k++)
            {
                float f = (k / 7f + p * 2.4f) % 1f;
                float r = f * f * maxR;
                Raylib.DrawCircleLines((int)cx, (int)cy, r, new Color((byte)70, (byte)140, (byte)255, (byte)(intensity * 110f * f)));
            }

            DrawStreaks(cx, cy, maxR, intensity, intensity, new Color(225, 240, 255, 255), outward: true, t: p * 2.2f);

            // Central glow where the tunnel converges
            float glowR = 40f + intensity * 150f;
            Raylib.DrawCircleGradient((int)cx, (int)cy, glowR, new Color((byte)200, (byte)230, (byte)255, (byte)(intensity * 210f)), new Color((byte)60, (byte)120, (byte)255, (byte)0));

            // Entry flash
            if (p < 0.12f)
                Raylib.DrawRectangleRec(vp, new Color((byte)220, (byte)240, (byte)255, (byte)((1f - p / 0.12f) * 170f)));
            return;
        }

        // Interdicted: red flash, streaks collapsing inward, warning text
        {
            float p = Math.Clamp(_jumpTimer / JumpInterdictFlashSeconds, 0f, 1f);
            float fade = 1f - p;
            Raylib.DrawRectangleRec(vp, new Color((byte)120, (byte)10, (byte)8, (byte)(fade * 150f)));
            DrawStreaks(cx, cy, maxR, fade, fade, new Color(255, 120, 90, 255), outward: false, t: p * 1.5f);
            if (((_frameTick / 6) & 1) == 0 || p > 0.5f)
                font.DrawTextCentered("INTERDICTED!", cx, cy - 40f, 3, C64Palette.WithAlpha(C64Palette.LightRed, (byte)(255 * MathF.Max(0.35f, fade))));
        }
    }

    private void DrawStreaks(float cx, float cy, float maxR, float lengthScale, float alphaScale, Color col, bool outward, float t)
    {
        if (alphaScale <= 0.01f || _streakAngle.Length == 0) return;
        for (int i = 0; i < _streakAngle.Length; i++)
        {
            float f = (_streakSeed[i] + t * _streakSpeed[i]) % 1f;
            if (!outward) f = 1f - f;
            float r = 30f + f * f * maxR;
            float len = (12f + 260f * lengthScale) * (0.25f + f);
            Vector2 dir = new(MathF.Cos(_streakAngle[i]), MathF.Sin(_streakAngle[i]));
            Vector2 a = new(cx + dir.X * MathF.Max(20f, r - len), cy + dir.Y * MathF.Max(20f, r - len));
            Vector2 b = new(cx + dir.X * r, cy + dir.Y * r);
            byte alpha = (byte)Math.Clamp(alphaScale * 255f * (0.2f + f), 0f, 255f);
            Raylib.DrawLineEx(a, b, 1f + f * 2.2f, new Color(col.R, col.G, col.B, alpha));
        }
    }
}
