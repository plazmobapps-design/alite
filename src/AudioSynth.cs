using Raylib_cs;

namespace Alite;

/// <summary>Which scanner voice to use: ordinary ships, Thargoid / alien life, or structures and objects.</summary>
public enum ScanSoundKind { Ship, Alien, Structure }

public enum MusicTrack
{
    None,
    EliteTheme,
    BlueDanube
}

/// <summary>
/// Real-time 44.1 kHz stereo software synthesizer (SID-inspired, but richer): layered SFX voices with
/// exponential pitch sweeps, per-voice low-pass filters, ADSR-style envelopes and stereo panning, a throttle-driven
/// engine hum, a small stereo reverb for a sense of space, and a multi-voice music arrangement.
/// All synthesis runs on the main thread inside <see cref="Update"/>.
/// </summary>
public sealed class AudioSynth : IDisposable
{
    private const int SampleRate = 44100;
    private const int ChunkFrames = 1024;
    private const float Dt = 1.0f / SampleRate;
    private const float TwoPi = MathF.PI * 2f;

    private AudioStream _stream;
    private bool _audioReady;
    private readonly short[] _mixBuffer = new short[ChunkFrames * 2];

    private enum WaveShape { Pulse, Saw, Triangle, Noise, Sine }

    private struct Voice
    {
        public bool Active;
        public WaveShape Shape;
        public float F0, LogRatio;       // exponential sweep: f = F0 * exp(LogRatio * t)
        public float Duration, Elapsed, Delay;
        public float Volume;
        public float Phase, Phase2, Detune; // optional detuned second oscillator (ratio offset, 0 = off)
        public float Duty;
        public float Attack;
        public int Curve;                // decay shape exponent: 1 = linear, 2-4 = increasingly percussive
        public float PanStart, PanEnd;
        public float Cut0, CutLogRatio;  // low-pass cutoff sweep (0 = bypass)
        public float Lp1, Lp2;           // 2-pole low-pass state
        public float VibRate, VibDepth;
        public float Send;               // reverb send
        public bool Sustain;             // hold at full level until released
        public bool Releasing;
        public float ReleaseTime, ReleaseElapsed;
        public int Group;
        public float NoiseHold;
    }

    private readonly Voice[] _voices = new Voice[28];
    private uint _rngState = 0x9E3779B9u;

    // Groups for sustained / stoppable sounds
    private const int GroupSpoolUp = 1;

    // ── Engine hum ──
    private float _engineTarget, _engineLevel, _engineActiveTarget, _engineActive;
    private float _engPhaseA, _engPhaseB, _engLpA, _engLpN, _engLpN2, _engLfo;

    // ── Music ──
    private MusicTrack _track = MusicTrack.None;
    private int _noteIndex;
    private float _noteTimer;
    private float _beatTimer;
    private int _beatCount;
    private float _musLeadPhase, _musLeadPhase2, _musBassPhase, _musPadPhaseA, _musPadPhaseB, _musPwmLfo;
    private float _musLeadLp, _musHatEnv, _musHatLp, _musBassEnv, _musFade;

    // ── Reverb (Freeverb-lite) ──
    private readonly Comb[] _combL, _combR;
    private readonly Allpass[] _apL, _apR;
    private float _dcL, _dcR, _dcPrevL, _dcPrevR;

    public bool Muted { get; set; }
    public float MasterVolume { get; set; } = 0.9f;

    // (midiNote, beats) - C64 Elite Title Theme (Aidan Bell) inspired arpeggio & melody
    private static readonly (int note, float beats)[] EliteThemeNotes =
    [
        (57, 1.0f), (60, 0.5f), (64, 0.5f), (69, 1.0f), (67, 0.5f), (64, 0.5f),
        (60, 1.0f), (62, 0.5f), (64, 0.5f), (65, 1.0f), (64, 0.5f), (62, 0.5f),
        (57, 1.0f), (60, 0.5f), (64, 0.5f), (72, 1.0f), (71, 0.5f), (69, 0.5f),
        (67, 1.5f), (64, 0.5f), (62, 1.0f), (64, 1.0f),
        (57, 1.0f), (60, 0.5f), (64, 0.5f), (69, 1.0f), (71, 0.5f), (72, 0.5f),
        (74, 1.0f), (72, 0.5f), (71, 0.5f), (69, 1.0f), (67, 0.5f), (64, 0.5f),
        (65, 1.0f), (64, 0.5f), (62, 0.5f), (60, 1.0f), (59, 0.5f), (57, 0.5f),
        (57, 2.0f), (0, 0.5f), (52, 0.5f), (55, 0.5f), (59, 0.5f)
    ];

    // Johann Strauss II - The Blue Danube (Docking Computer theme)
    private static readonly (int note, float beats)[] BlueDanubeNotes =
    [
        (62, 0.75f), (62, 0.75f), (66, 0.75f), (69, 0.75f), (69, 1.5f),
        (0, 0.5f), (78, 0.5f), (78, 0.5f), (0, 0.5f), (74, 0.5f), (74, 0.5f),
        (62, 0.75f), (62, 0.75f), (66, 0.75f), (69, 0.75f), (69, 1.5f),
        (0, 0.5f), (76, 0.5f), (76, 0.5f), (0, 0.5f), (73, 0.5f), (73, 0.5f),
        (61, 0.75f), (64, 0.75f), (67, 0.75f), (71, 0.75f), (71, 1.5f),
        (0, 0.5f), (79, 0.5f), (79, 0.5f), (0, 0.5f), (76, 0.5f), (76, 0.5f),
        (61, 0.75f), (64, 0.75f), (67, 0.75f), (73, 0.75f), (73, 1.5f),
        (0, 0.5f), (81, 0.5f), (81, 0.5f), (0, 0.5f), (78, 0.5f), (78, 0.5f)
    ];

    // Waltz accompaniment roots (one per bar of 3 beats) for The Blue Danube: D D A A
    private static readonly int[] DanubeBassRoots = [50, 50, 45, 45];
    // Theme accompaniment roots per 2 beats: Am Am F G
    private static readonly int[] ThemeBassRoots = [45, 45, 41, 43];

    public AudioSynth()
    {
        int[] combLens = [1116, 1188, 1277, 1356];
        int[] apLens = [556, 441];
        const int spread = 23;
        _combL = combLens.Select(l => new Comb(l, 0.80f, 0.35f)).ToArray();
        _combR = combLens.Select(l => new Comb(l + spread, 0.80f, 0.35f)).ToArray();
        _apL = apLens.Select(l => new Allpass(l)).ToArray();
        _apR = apLens.Select(l => new Allpass(l + spread)).ToArray();
    }

    public void Initialize()
    {
        try
        {
            Raylib.InitAudioDevice();
            if (!Raylib.IsAudioDeviceReady())
                return;

            Raylib.SetAudioStreamBufferSizeDefault(ChunkFrames);
            _stream = Raylib.LoadAudioStream(SampleRate, 16, 2);
            Raylib.PlayAudioStream(_stream);
            _audioReady = true;
        }
        catch
        {
            _audioReady = false;
        }
    }

    public void SetMusic(MusicTrack track)
    {
        if (_track == track) return;
        _track = track;
        _noteIndex = 0;
        _noteTimer = 0f;
        _beatTimer = 0f;
        _beatCount = 0;
        _musFade = 0f;
    }

    /// <summary>Throttle-driven engine hum. <paramref name="throttle"/> 0..1; <paramref name="active"/> false fades it out (docked, tunnel).</summary>
    public void SetEngine(float throttle, bool active)
    {
        _engineTarget = Math.Clamp(throttle, 0f, 1f);
        _engineActiveTarget = active ? 1f : 0f;
    }

    public void Update()
    {
        if (!_audioReady) return;

        while (Raylib.IsAudioStreamProcessed(_stream))
        {
            FillBuffer(_mixBuffer);
            unsafe
            {
                fixed (short* ptr = _mixBuffer)
                {
                    Raylib.UpdateAudioStream(_stream, ptr, ChunkFrames);
                }
            }
        }
    }

    // ───────────────────────────── Sound effects ─────────────────────────────

    public void PlayLaser(byte laserPower)
    {
        // Pulse < Beam < Military < Mining: heavier lasers are lower, thicker and longer
        (float f, float dur, WaveShape body) = laserPower switch
        {
            >= 40 => (1350f, 0.20f, WaveShape.Saw),
            >= 25 => (1050f, 0.18f, WaveShape.Saw),
            >= 20 => (720f, 0.22f, WaveShape.Pulse),
            _ => (900f, 0.15f, WaveShape.Pulse)
        };
        Trigger(body, f, f * 0.22f, dur, 0.20f, duty: 0.3f, detune: 0.012f, curve: 2, cut0: 9000f, cut1: 1400f, send: 0.18f);
        Trigger(WaveShape.Sine, f * 0.5f, f * 0.12f, dur * 0.9f, 0.10f, curve: 2, send: 0.1f);
        Trigger(WaveShape.Noise, 9000f, 3000f, 0.035f, 0.07f, curve: 3, cut0: 8000f, cut1: 2000f);
    }

    /// <summary>Enemy laser bolt: darker and quieter with distance, panned to where it came from.</summary>
    public void PlayEnemyLaser(float pan, float distance01)
    {
        float dist = Math.Clamp(distance01, 0f, 1f);
        float vol = 0.14f * (1f - 0.6f * dist);
        float cut = 7000f - 5000f * dist;
        Trigger(WaveShape.Saw, 1500f, 300f, 0.20f, vol, detune: -0.01f, curve: 2, pan: pan, cut0: cut, cut1: cut * 0.25f, send: 0.35f);
        Trigger(WaveShape.Pulse, 760f, 190f, 0.16f, vol * 0.5f, duty: 0.2f, curve: 2, pan: pan, cut0: cut * 0.7f, cut1: 600f, send: 0.3f);
    }

    public void PlayHit()
    {
        Trigger(WaveShape.Noise, 7000f, 900f, 0.14f, 0.22f, curve: 2, cut0: 5000f, cut1: 700f, send: 0.25f);
        Trigger(WaveShape.Sine, 190f, 60f, 0.16f, 0.22f, curve: 2, send: 0.15f);
    }

    public void PlayShieldHit()
    {
        // Electrical crackle + low thud + metallic ring (inharmonic partials)
        Trigger(WaveShape.Noise, 6000f, 1200f, 0.09f, 0.18f, curve: 3, cut0: 7000f, cut1: 1500f, send: 0.2f);
        Trigger(WaveShape.Saw, 240f, 80f, 0.22f, 0.20f, detune: 0.02f, curve: 2, cut0: 2400f, cut1: 300f, send: 0.2f);
        Trigger(WaveShape.Sine, 930f, 880f, 0.32f, 0.07f, curve: 3, send: 0.5f);
        Trigger(WaveShape.Sine, 1397f, 1300f, 0.24f, 0.05f, curve: 3, send: 0.5f);
    }

    public void PlayExplosion() => PlayExplosion(0f, 1f);

    /// <summary>Layered explosion: sub thump, rolling rumble, crackle; size 0..1.5 scales weight and length.</summary>
    public void PlayExplosion(float pan, float size)
    {
        size = Math.Clamp(size, 0.4f, 1.6f);
        Trigger(WaveShape.Sine, 95f, 28f, 0.55f * size, 0.42f, curve: 2, pan: pan * 0.5f, send: 0.3f);
        Trigger(WaveShape.Noise, 4200f, 260f, 1.15f * size, 0.34f, curve: 2, pan: pan, cut0: 2600f, cut1: 140f, send: 0.55f);
        Trigger(WaveShape.Noise, 9000f, 2000f, 0.28f, 0.16f, curve: 3, pan: pan, cut0: 9000f, cut1: 3000f, send: 0.4f);
        Trigger(WaveShape.Saw, 120f, 35f, 0.50f * size, 0.14f, detune: 0.03f, curve: 2, pan: pan, cut0: 900f, cut1: 120f, send: 0.4f);
        // Secondary debris pops
        Trigger(WaveShape.Noise, 5000f, 800f, 0.18f, 0.12f, delay: 0.16f * size, curve: 3, pan: -pan * 0.6f, cut0: 4000f, cut1: 600f, send: 0.5f);
        Trigger(WaveShape.Noise, 4000f, 600f, 0.22f, 0.10f, delay: 0.33f * size, curve: 3, pan: pan * 0.8f, cut0: 3000f, cut1: 400f, send: 0.6f);
    }

    public void PlayMissileLaunch()
    {
        Trigger(WaveShape.Noise, 3000f, 9000f, 0.45f, 0.22f, curve: 1, attack: 0.04f, cut0: 500f, cut1: 4500f, send: 0.4f);
        Trigger(WaveShape.Pulse, 520f, 200f, 0.30f, 0.12f, duty: 0.35f, detune: 0.01f, curve: 2, cut0: 3000f, cut1: 600f, send: 0.3f);
        Trigger(WaveShape.Sine, 70f, 40f, 0.35f, 0.25f, curve: 2);
    }

    public void PlayEcm()
    {
        Trigger(WaveShape.Triangle, 420f, 1260f, 0.45f, 0.18f, curve: 1, vibRate: 22f, vibDepth: 0.06f, send: 0.4f);
        Trigger(WaveShape.Pulse, 630f, 1890f, 0.40f, 0.07f, duty: 0.25f, curve: 1, vibRate: 17f, vibDepth: 0.05f, cut0: 4000f, cut1: 6000f, send: 0.4f);
    }

    public void PlayHyperspace()
    {
        Trigger(WaveShape.Sine, 42f, 130f, 3.4f, 0.26f, curve: 1, attack: 0.2f);                                       // sub swell
        Trigger(WaveShape.Saw, 65f, 150f, 3.2f, 0.12f, detune: 0.015f, curve: 1, attack: 0.1f, cut0: 300f, cut1: 2600f, send: 0.4f);
        Trigger(WaveShape.Triangle, 190f, 780f, 2.9f, 0.09f, curve: 1, vibRate: 5f, vibDepth: 0.01f, send: 0.5f);
        Trigger(WaveShape.Noise, 9000f, 9000f, 3.3f, 0.10f, curve: 1, attack: 0.5f, cut0: 400f, cut1: 4200f, send: 0.6f); // witchspace wind
        Trigger(WaveShape.Pulse, 320f, 110f, 2.4f, 0.04f, duty: 0.3f, curve: 1, cut0: 1500f, cut1: 500f, send: 0.5f);
    }

    public void PlayHyperspaceArrival()
    {
        Trigger(WaveShape.Sine, 140f, 32f, 0.75f, 0.38f, curve: 2, send: 0.4f);
        Trigger(WaveShape.Noise, 6000f, 300f, 0.85f, 0.22f, curve: 2, cut0: 3500f, cut1: 200f, send: 0.7f);
        Trigger(WaveShape.Saw, 220f, 55f, 0.5f, 0.10f, detune: 0.02f, curve: 2, cut0: 1800f, cut1: 200f, send: 0.5f);
    }

    public void PlayCountdownTick(int secondsLeft)
    {
        float f = secondsLeft switch { >= 3 => 660f, 2 => 784f, _ => 988f };
        float v = secondsLeft <= 1 ? 0.22f : 0.17f;
        Trigger(WaveShape.Sine, f, f, 0.45f, v, curve: 3, send: 0.55f);          // bell body
        Trigger(WaveShape.Sine, f * 2.76f, f * 2.7f, 0.18f, v * 0.35f, curve: 3, send: 0.5f); // inharmonic shimmer
        Trigger(WaveShape.Pulse, f * 0.5f, f * 0.5f, 0.06f, v * 0.4f, duty: 0.25f, curve: 2, cut0: 3000f, cut1: 1500f);
    }

    /// <summary>Rising hyperdrive charge whine that lasts <paramref name="seconds"/>; cancel with <see cref="StopHyperdriveSpoolUp"/>.</summary>
    public void PlayHyperdriveSpoolUp(float seconds)
    {
        StopGroup(GroupSpoolUp, 0.01f);
        IsSpoolSounding = true;
        Trigger(WaveShape.Saw, 48f, 190f, seconds + 0.15f, 0.13f, detune: 0.02f, attack: 0.3f, cut0: 180f, cut1: 2600f, send: 0.3f, sustain: true, group: GroupSpoolUp);
        Trigger(WaveShape.Sine, 280f, 1900f, seconds + 0.15f, 0.06f, attack: 0.5f, vibRate: 7f, vibDepth: 0.008f, send: 0.4f, sustain: true, group: GroupSpoolUp);
        Trigger(WaveShape.Noise, 9000f, 9000f, seconds + 0.15f, 0.06f, attack: 1.2f, cut0: 300f, cut1: 3500f, send: 0.5f, sustain: true, group: GroupSpoolUp);
    }

    public void StopHyperdriveSpoolUp()
    {
        IsSpoolSounding = false;
        StopGroup(GroupSpoolUp, 0.08f);
    }

    /// <summary>True between a spool-up request and its stop (tracked even without an audio device, for tests).</summary>
    public bool IsSpoolSounding { get; private set; }

    /// <summary>Short in-system jump: a punch of sub bass and a rushing whoosh.</summary>
    public void PlayMicroJump()
    {
        Trigger(WaveShape.Sine, 90f, 30f, 0.9f, 0.30f, curve: 2, send: 0.4f);
        Trigger(WaveShape.Noise, 1200f, 7000f, 1.1f, 0.12f, curve: 1, attack: 0.15f, cut0: 500f, cut1: 5200f, send: 0.6f);
        Trigger(WaveShape.Triangle, 260f, 1400f, 0.8f, 0.06f, curve: 1, send: 0.5f);
    }

    /// <summary>Being ripped out of a jump: a falling metallic screech and a hull thump.</summary>
    public void PlayInterdiction()
    {
        Trigger(WaveShape.Saw, 1800f, 90f, 0.9f, 0.14f, detune: 0.03f, curve: 2, cut0: 4000f, cut1: 300f, send: 0.5f);
        Trigger(WaveShape.Noise, 5000f, 200f, 0.7f, 0.20f, curve: 2, cut0: 4000f, cut1: 200f, send: 0.4f);
        Trigger(WaveShape.Sine, 70f, 28f, 0.6f, 0.35f, curve: 2);
    }

    public void PlayHyperspaceAbort()
    {
        Trigger(WaveShape.Saw, 220f, 38f, 0.7f, 0.15f, detune: 0.02f, curve: 2, cut0: 2200f, cut1: 120f, send: 0.4f);
        Trigger(WaveShape.Sine, 1100f, 110f, 0.55f, 0.07f, curve: 2, send: 0.5f);
        Trigger(WaveShape.Pulse, 440f, 440f, 0.08f, 0.10f, duty: 0.4f, curve: 2, cut0: 2500f, cut1: 2000f);
        Trigger(WaveShape.Pulse, 330f, 330f, 0.10f, 0.10f, delay: 0.11f, duty: 0.4f, curve: 2, cut0: 2500f, cut1: 2000f);
    }

    /// <summary>Doppler whoosh as a ship streaks past; pan sweeps across, intensity 0..1.</summary>
    public void PlayFlyby(float pan, float intensity)
    {
        float v = 0.06f + 0.14f * Math.Clamp(intensity, 0f, 1f);
        Trigger(WaveShape.Noise, 9000f, 9000f, 0.75f, v, attack: 0.12f, curve: 2, pan: -pan * 0.4f, panEnd: pan, cut0: 2800f, cut1: 450f, send: 0.4f);
        Trigger(WaveShape.Saw, 175f, 85f, 0.6f, v * 0.6f, detune: 0.03f, attack: 0.08f, curve: 2, pan: -pan * 0.4f, panEnd: pan, cut0: 1400f, cut1: 300f, send: 0.3f);
    }

    public void PlayDockChime()
    {
        PlayBell(523.25f, 0f, 0.20f);
        PlayBell(783.99f, 0.12f, 0.18f);
    }

    public void PlayScoop()
    {
        Trigger(WaveShape.Triangle, 440f, 440f, 0.16f, 0.14f, curve: 2, send: 0.35f);
        Trigger(WaveShape.Triangle, 554.37f, 554.37f, 0.16f, 0.14f, delay: 0.05f, curve: 2, send: 0.35f);
        Trigger(WaveShape.Triangle, 659.25f, 659.25f, 0.26f, 0.15f, delay: 0.10f, curve: 2, send: 0.45f);
        Trigger(WaveShape.Noise, 3000f, 6000f, 0.18f, 0.05f, curve: 2, cut0: 1500f, cut1: 5000f);
    }

    // ───────────────────────────── Ground-mode weapons and creatures ─────────────────────────────

    /// <summary>Scatter gun: a hard noise crack, low punch, and the pump racking after it.</summary>
    public void PlayShotgun()
    {
        Trigger(WaveShape.Noise, 6000f, 600f, 0.32f, 0.34f, curve: 2, cut0: 7000f, cut1: 500f, send: 0.45f);
        Trigger(WaveShape.Sine, 140f, 40f, 0.26f, 0.38f, curve: 2, send: 0.3f);
        Trigger(WaveShape.Noise, 3000f, 2500f, 0.05f, 0.1f, delay: 0.38f, curve: 3, cut0: 3500f, cut1: 2000f, send: 0.2f);
        Trigger(WaveShape.Noise, 2600f, 2200f, 0.05f, 0.1f, delay: 0.5f, curve: 3, cut0: 3000f, cut1: 1800f, send: 0.2f);
    }

    /// <summary>Plasma launcher: a rising wobbly charge into a deep whoomp.</summary>
    public void PlayPlasma()
    {
        Trigger(WaveShape.Saw, 180f, 520f, 0.12f, 0.16f, detune: 0.02f, curve: 1, cut0: 1500f, cut1: 4000f, send: 0.3f);
        Trigger(WaveShape.Sine, 320f, 70f, 0.45f, 0.3f, delay: 0.08f, curve: 2, vibRate: 22f, vibDepth: 0.06f, send: 0.45f);
        Trigger(WaveShape.Noise, 2000f, 300f, 0.3f, 0.12f, delay: 0.08f, curve: 2, cut0: 2500f, cut1: 300f, send: 0.4f);
    }

    /// <summary>Rail gun: an electric whine up, then a supersonic snap and a long ringing tail.</summary>
    public void PlayRail()
    {
        Trigger(WaveShape.Sine, 600f, 3800f, 0.09f, 0.1f, curve: 1, send: 0.2f);
        Trigger(WaveShape.Noise, 12000f, 1500f, 0.16f, 0.3f, delay: 0.08f, curve: 3, cut0: 12000f, cut1: 1800f, send: 0.5f);
        Trigger(WaveShape.Saw, 900f, 120f, 0.5f, 0.16f, delay: 0.08f, detune: 0.03f, curve: 2, cut0: 6000f, cut1: 300f, send: 0.6f);
        Trigger(WaveShape.Sine, 1760f, 1700f, 0.9f, 0.05f, delay: 0.1f, curve: 3, send: 0.8f);
    }

    public void PlayBlast(float pan)
    {
        Trigger(WaveShape.Sine, 70f, 25f, 0.6f, 0.45f, curve: 2, pan: pan * 0.5f, send: 0.4f);
        Trigger(WaveShape.Noise, 2500f, 120f, 0.7f, 0.3f, curve: 2, pan: pan, cut0: 1800f, cut1: 100f, send: 0.6f);
    }

    public void PlaySpit(float pan, float distance01)
    {
        float v = 0.16f * (1f - 0.6f * Math.Clamp(distance01, 0f, 1f));
        Trigger(WaveShape.Noise, 1800f, 600f, 0.18f, v, curve: 2, pan: pan, cut0: 2200f, cut1: 500f, send: 0.3f);
        Trigger(WaveShape.Sine, 420f, 160f, 0.16f, v * 0.8f, curve: 2, pan: pan, vibRate: 30f, vibDepth: 0.1f, send: 0.3f);
    }

    public void PlayRocket(float pan, float distance01)
    {
        float v = 0.2f * (1f - 0.6f * Math.Clamp(distance01, 0f, 1f));
        Trigger(WaveShape.Noise, 1500f, 5000f, 0.6f, v, curve: 1, attack: 0.02f, pan: pan, cut0: 800f, cut1: 3500f, send: 0.45f);
        Trigger(WaveShape.Saw, 110f, 60f, 0.4f, v * 0.5f, curve: 2, pan: pan, cut0: 800f, cut1: 200f, send: 0.3f);
    }

    public void PlayGunshot(float pan, float distance01)
    {
        float d = Math.Clamp(distance01, 0f, 1f);
        float v = 0.2f * (1f - 0.65f * d);
        Trigger(WaveShape.Noise, 8000f - 5000f * d, 900f, 0.1f, v, curve: 3, pan: pan, cut0: 8000f - 5000f * d, cut1: 900f, send: 0.35f + 0.3f * d);
        Trigger(WaveShape.Sine, 180f, 70f, 0.08f, v * 0.7f, curve: 2, pan: pan, send: 0.3f);
    }

    public void PlaySniperCharge(float pan)
    {
        Trigger(WaveShape.Sine, 500f, 2400f, 1.5f, 0.07f, curve: 1, attack: 0.05f, pan: pan, vibRate: 9f, vibDepth: 0.02f, send: 0.3f);
    }

    public void PlayDoor()
    {
        Trigger(WaveShape.Noise, 900f, 300f, 0.7f, 0.18f, curve: 1, attack: 0.05f, cut0: 900f, cut1: 300f, send: 0.5f);
        Trigger(WaveShape.Sine, 90f, 60f, 0.5f, 0.25f, delay: 0.55f, curve: 2, send: 0.5f);
        Trigger(WaveShape.Pulse, 220f, 220f, 0.12f, 0.06f, duty: 0.3f, delay: 0.1f, curve: 2, send: 0.3f);
    }

    public void PlaySwitch()
    {
        Trigger(WaveShape.Noise, 4000f, 3000f, 0.04f, 0.1f, curve: 3, cut0: 5000f, cut1: 3000f, send: 0.1f);
        Trigger(WaveShape.Noise, 2500f, 2000f, 0.05f, 0.1f, delay: 0.12f, curve: 3, cut0: 3000f, cut1: 2000f, send: 0.1f);
    }

    /// <summary>Kryll pulse bolt: a warbling, ring-modulated chirp.</summary>
    public void PlayThargoidFire(float pan, float distance01)
    {
        float v = 0.16f * (1f - 0.55f * Math.Clamp(distance01, 0f, 1f));
        Trigger(WaveShape.Sine, 1200f, 300f, 0.3f, v, curve: 2, pan: pan, vibRate: 40f, vibDepth: 0.25f, send: 0.5f);
        Trigger(WaveShape.Pulse, 600f, 140f, 0.25f, v * 0.5f, duty: 0.15f, curve: 2, pan: pan, cut0: 3000f, cut1: 400f, send: 0.5f);
    }

    /// <summary>A Kryll tearing out of witchspace: a deep, wavering alien chord.</summary>
    public void PlayThargoidArrive(float pan)
    {
        Trigger(WaveShape.Saw, 55f, 82f, 2.2f, 0.18f, detune: 0.04f, curve: 1, attack: 0.3f, pan: pan, cut0: 400f, cut1: 1600f, vibRate: 3f, vibDepth: 0.05f, send: 0.7f);
        Trigger(WaveShape.Sine, 330f, 247f, 2.0f, 0.09f, curve: 1, attack: 0.4f, pan: pan, vibRate: 7f, vibDepth: 0.08f, send: 0.8f);
        Trigger(WaveShape.Sine, 466f, 349f, 1.8f, 0.06f, delay: 0.3f, curve: 1, attack: 0.3f, pan: -pan, vibRate: 5f, vibDepth: 0.1f, send: 0.8f);
    }

    public void PlayBeep(float freq = 660f)
    {
        Trigger(WaveShape.Sine, freq, freq, 0.09f, 0.14f, curve: 2, send: 0.2f);
        Trigger(WaveShape.Pulse, freq, freq, 0.05f, 0.05f, duty: 0.3f, curve: 2, cut0: 3500f, cut1: 2500f, send: 0.1f);
    }

    public void PlayAlert()
    {
        Trigger(WaveShape.Pulse, 880f, 440f, 0.24f, 0.13f, duty: 0.45f, detune: 0.008f, curve: 1, cut0: 4000f, cut1: 1800f, send: 0.3f);
        Trigger(WaveShape.Saw, 440f, 220f, 0.24f, 0.07f, curve: 1, cut0: 2500f, cut1: 900f, send: 0.3f);
    }

    // ───────────────────────────── Scanner ─────────────────────────────

    /// <summary>One pulse of the close-range scanner. Pitch and urgency rise with progress (0..1).</summary>
    public void PlayScanPulse(ScanSoundKind kind, float progress, bool jammed)
    {
        float p = Math.Clamp(progress, 0f, 1f);
        switch (kind)
        {
            case ScanSoundKind.Alien:
            {
                // Warbling, breathing two-voice tone with a whisper of noise - something alive answers back
                float f = 260f + 320f * p;
                Trigger(WaveShape.Triangle, f, f * 1.06f, 0.34f, 0.10f, attack: 0.06f, curve: 2, vibRate: 7.5f, vibDepth: 0.025f, send: 0.6f);
                Trigger(WaveShape.Sine, f * 1.498f, f * 1.43f, 0.30f, 0.06f, attack: 0.08f, delay: 0.05f, curve: 2, vibRate: 5.3f, vibDepth: 0.03f, send: 0.65f);
                Trigger(WaveShape.Noise, 4000f, 2500f, 0.28f, 0.018f, attack: 0.08f, curve: 2, cut0: 1800f, cut1: 900f, send: 0.5f);
                break;
            }
            case ScanSoundKind.Structure:
            {
                // Data chirps: a quick run of square blips, like a handshake with an old computer
                float baseF = 900f + 900f * p;
                for (int k = 0; k < 3; k++)
                {
                    float f = baseF * (1f + 0.25f * ((k * 7 + (int)(p * 10f)) % 4));
                    Trigger(WaveShape.Pulse, f, f, 0.035f, 0.045f, duty: 0.25f, delay: k * 0.045f, curve: 1, cut0: 5000f, cut1: 4000f, send: 0.15f);
                }
                break;
            }
            default:
            {
                // Sonar ping with a short tail, climbing as the lock firms up
                float f = 720f + 760f * p;
                Trigger(WaveShape.Sine, f, f * 0.985f, 0.20f, 0.11f, curve: 3, send: 0.55f);
                Trigger(WaveShape.Triangle, f * 2f, f * 2f, 0.04f, 0.035f, curve: 2, send: 0.2f);
                break;
            }
        }
        if (jammed)
            Trigger(WaveShape.Noise, 2500f, 1200f, 0.12f, 0.05f, curve: 2, cut0: 3000f, cut1: 1200f, send: 0.1f);
    }

    /// <summary>Scan finished: a short signature per kind of target.</summary>
    public void PlayScanComplete(ScanSoundKind kind)
    {
        switch (kind)
        {
            case ScanSoundKind.Alien:
                Trigger(WaveShape.Triangle, 587f, 440f, 0.9f, 0.10f, attack: 0.05f, curve: 2, vibRate: 6f, vibDepth: 0.03f, send: 0.75f);
                Trigger(WaveShape.Triangle, 740f, 554f, 0.9f, 0.07f, attack: 0.08f, delay: 0.08f, curve: 2, vibRate: 4.5f, vibDepth: 0.03f, send: 0.75f);
                Trigger(WaveShape.Sine, 1175f, 880f, 1.1f, 0.05f, attack: 0.1f, delay: 0.16f, curve: 3, send: 0.8f);
                break;
            case ScanSoundKind.Structure:
                float[] run = [784f, 988f, 1175f, 1568f, 1976f];
                for (int k = 0; k < run.Length; k++)
                    Trigger(WaveShape.Pulse, run[k], run[k], 0.06f, 0.05f, duty: 0.3f, delay: k * 0.05f, curve: 1, cut0: 6000f, cut1: 5000f, send: 0.25f);
                PlayBell(1568f, 0.27f, 0.08f);
                break;
            default:
                PlayBell(880f, 0f, 0.14f);
                PlayBell(1318.5f, 0.11f, 0.13f);
                break;
        }
    }

    private void PlayBell(float f, float delay, float vol)
    {
        Trigger(WaveShape.Sine, f, f, 0.9f, vol, delay: delay, curve: 3, send: 0.55f);
        Trigger(WaveShape.Sine, f * 2.0f, f * 2.0f, 0.5f, vol * 0.3f, delay: delay, curve: 3, send: 0.5f);
        Trigger(WaveShape.Sine, f * 3.01f, f * 3.0f, 0.25f, vol * 0.18f, delay: delay, curve: 4, send: 0.5f);
    }

    // ───────────────────────────── Voice management ─────────────────────────────

    private void Trigger(WaveShape shape, float f0, float f1, float dur, float vol,
        float duty = 0.5f, float detune = 0f, int curve = 1, float attack = 0.004f, float delay = 0f,
        float pan = 0f, float? panEnd = null, float cut0 = 0f, float cut1 = 0f,
        float vibRate = 0f, float vibDepth = 0f, float send = 0.2f, bool sustain = false, int group = 0)
    {
        if (!_audioReady || Muted) return;

        int slot = -1;
        float oldest = -1f;
        for (int i = 0; i < _voices.Length; i++)
        {
            if (!_voices[i].Active) { slot = i; break; }
            float age = _voices[i].Sustain ? 0f : _voices[i].Elapsed / MathF.Max(0.001f, _voices[i].Duration);
            if (age > oldest) { oldest = age; slot = i; }
        }
        if (slot < 0) slot = 0;

        f0 = MathF.Max(1f, f0);
        f1 = MathF.Max(1f, f1);
        _voices[slot] = new Voice
        {
            Active = true,
            Shape = shape,
            F0 = f0,
            LogRatio = MathF.Log(f1 / f0),
            Duration = MathF.Max(0.01f, dur),
            Elapsed = 0f,
            Delay = MathF.Max(0f, delay),
            Volume = vol,
            Detune = detune,
            Duty = duty,
            Attack = MathF.Max(0.001f, attack),
            Curve = Math.Clamp(curve, 1, 4),
            PanStart = Math.Clamp(pan, -1f, 1f),
            PanEnd = Math.Clamp(panEnd ?? pan, -1f, 1f),
            Cut0 = cut0,
            CutLogRatio = cut0 > 0f && cut1 > 0f ? MathF.Log(cut1 / cut0) : 0f,
            VibRate = vibRate,
            VibDepth = vibDepth,
            Send = send,
            Sustain = sustain,
            Group = group,
            Phase = NextRandom01(),
            Phase2 = NextRandom01()
        };
    }

    private void StopGroup(int group, float release)
    {
        for (int i = 0; i < _voices.Length; i++)
        {
            if (_voices[i].Active && _voices[i].Group == group && !_voices[i].Releasing)
            {
                _voices[i].Releasing = true;
                _voices[i].ReleaseTime = MathF.Max(0.005f, release);
                _voices[i].ReleaseElapsed = 0f;
            }
        }
    }

    private float NextRandom01()
    {
        _rngState ^= _rngState << 13;
        _rngState ^= _rngState >> 17;
        _rngState ^= _rngState << 5;
        return (_rngState & 0xFFFFFF) / 16777216f;
    }

    private float NextNoise() => NextRandom01() * 2f - 1f;

    private static float Osc(WaveShape shape, float phase, float duty) => shape switch
    {
        WaveShape.Pulse => phase < duty ? 1f : -1f,
        WaveShape.Saw => phase * 2f - 1f,
        WaveShape.Triangle => 1f - 4f * MathF.Abs(phase - 0.5f),
        WaveShape.Sine => MathF.Sin(phase * TwoPi),
        _ => 0f
    };

    private static float LpCoef(float cutoff)
    {
        float w = TwoPi * cutoff * Dt;
        return w / (1f + w);
    }

    private static float MidiToFreq(int note) => 440f * MathF.Pow(2f, (note - 69) / 12f);

    // ───────────────────────────── Mixer ─────────────────────────────

    private void FillBuffer(short[] buffer)
    {
        if (Muted)
        {
            Array.Clear(buffer, 0, buffer.Length);
            for (int v = 0; v < _voices.Length; v++) _voices[v].Active = false;
            return;
        }

        for (int s = 0; s < ChunkFrames; s++)
        {
            float dryL = 0f, dryR = 0f, send = 0f;

            RenderMusic(ref dryL, ref dryR, ref send);
            RenderEngine(ref dryL, ref dryR, ref send);

            for (int v = 0; v < _voices.Length; v++)
            {
                if (!_voices[v].Active) continue;
                ref var vo = ref _voices[v];

                if (vo.Delay > 0f)
                {
                    vo.Delay -= Dt;
                    continue;
                }

                float t = vo.Elapsed / vo.Duration;
                if (!vo.Sustain && t >= 1f)
                {
                    vo.Active = false;
                    continue;
                }
                float tc = MathF.Min(t, 1f);

                // Envelope
                float env = MathF.Min(1f, vo.Elapsed / vo.Attack);
                if (!vo.Sustain)
                {
                    float rem = 1f - tc;
                    float shape = rem;
                    for (int c = 1; c < vo.Curve; c++) shape *= rem;
                    env *= shape;
                }
                if (vo.Releasing)
                {
                    float r = 1f - vo.ReleaseElapsed / vo.ReleaseTime;
                    if (r <= 0f) { vo.Active = false; continue; }
                    env *= r;
                    vo.ReleaseElapsed += Dt;
                }

                // Pitch (exponential sweep + vibrato)
                float freq = vo.F0 * MathF.Exp(vo.LogRatio * tc);
                if (vo.VibDepth > 0f) freq *= 1f + vo.VibDepth * MathF.Sin(vo.Elapsed * vo.VibRate * TwoPi);

                float sample;
                if (vo.Shape == WaveShape.Noise)
                {
                    // SID-style sample-and-hold noise clocked at freq
                    vo.Phase += freq * Dt;
                    if (vo.Phase >= 1f)
                    {
                        vo.Phase -= MathF.Floor(vo.Phase);
                        vo.NoiseHold = NextNoise();
                    }
                    sample = vo.NoiseHold;
                }
                else
                {
                    vo.Phase += freq * Dt;
                    vo.Phase -= MathF.Floor(vo.Phase);
                    sample = Osc(vo.Shape, vo.Phase, vo.Duty);
                    if (vo.Detune != 0f)
                    {
                        vo.Phase2 += freq * (1f + vo.Detune) * Dt;
                        vo.Phase2 -= MathF.Floor(vo.Phase2);
                        sample = (sample + Osc(vo.Shape, vo.Phase2, vo.Duty)) * 0.6f;
                    }
                }

                if (vo.Cut0 > 0f)
                {
                    float cut = vo.Cut0 * MathF.Exp(vo.CutLogRatio * tc);
                    float a = LpCoef(MathF.Min(cut, 18000f));
                    vo.Lp1 += a * (sample - vo.Lp1);
                    vo.Lp2 += a * (vo.Lp1 - vo.Lp2);
                    sample = vo.Lp2;
                }

                float outS = sample * vo.Volume * env;
                float pan = vo.PanStart + (vo.PanEnd - vo.PanStart) * tc;
                // Constant-power-ish pan
                float gl = MathF.Sqrt(0.5f * (1f - pan));
                float gr = MathF.Sqrt(0.5f * (1f + pan));
                dryL += outS * gl * 1.41f;
                dryR += outS * gr * 1.41f;
                send += outS * vo.Send;

                vo.Elapsed += Dt;
            }

            // Reverb
            float rin = send * 0.10f;
            float wetL = 0f, wetR = 0f;
            for (int c = 0; c < _combL.Length; c++)
            {
                wetL += _combL[c].Process(rin);
                wetR += _combR[c].Process(rin);
            }
            for (int a = 0; a < _apL.Length; a++)
            {
                wetL = _apL[a].Process(wetL);
                wetR = _apR[a].Process(wetR);
            }

            float l = (dryL + wetL * 0.9f) * MasterVolume;
            float r2 = (dryR + wetR * 0.9f) * MasterVolume;

            // DC blocker
            float hpL = l - _dcPrevL + 0.995f * _dcL; _dcPrevL = l; _dcL = hpL;
            float hpR = r2 - _dcPrevR + 0.995f * _dcR; _dcPrevR = r2; _dcR = hpR;

            buffer[s * 2] = (short)(SoftClip(hpL) * 32000f);
            buffer[s * 2 + 1] = (short)(SoftClip(hpR) * 32000f);
        }
    }

    private static float SoftClip(float x)
    {
        x = Math.Clamp(x, -3f, 3f);
        return x * (27f + x * x) / (27f + 9f * x * x); // tanh approximation
    }

    private void RenderEngine(ref float l, ref float r, ref float send)
    {
        // Parameter smoothing
        _engineLevel += (_engineTarget - _engineLevel) * 0.00012f;
        _engineActive += (_engineActiveTarget - _engineActive) * 0.00008f;
        if (_engineActive < 0.0005f) return;

        float lvl = _engineLevel;
        _engLfo += 0.35f * Dt;
        if (_engLfo > 1f) _engLfo -= 1f;
        float wobble = 1f + 0.015f * MathF.Sin(_engLfo * TwoPi);

        float fA = (34f + lvl * 46f) * wobble;
        _engPhaseA += fA * Dt; _engPhaseA -= MathF.Floor(_engPhaseA);
        _engPhaseB += fA * 1.503f * Dt; _engPhaseB -= MathF.Floor(_engPhaseB);
        float body = (_engPhaseA * 2f - 1f) * 0.6f + (1f - 4f * MathF.Abs(_engPhaseB - 0.5f)) * 0.4f;
        _engLpA += LpCoef(110f + lvl * 520f) * (body - _engLpA);

        float n = NextNoise();
        _engLpN += LpCoef(160f + lvl * 1400f) * (n - _engLpN);
        _engLpN2 += LpCoef(160f + lvl * 1400f) * (_engLpN - _engLpN2);

        float s = (_engLpA * (0.065f + lvl * 0.035f) + _engLpN2 * (0.03f + lvl * 0.09f)) * _engineActive;
        l += s;
        r += s;
        send += s * 0.08f;
    }

    private void RenderMusic(ref float l, ref float r, ref float send)
    {
        if (_track == MusicTrack.None) return;

        bool danube = _track == MusicTrack.BlueDanube;
        var notes = danube ? BlueDanubeNotes : EliteThemeNotes;
        float beatSec = danube ? 0.34f : 0.26f;
        _musFade = MathF.Min(1f, _musFade + Dt / 0.4f);

        var current = notes[_noteIndex % notes.Length];
        float noteDur = current.beats * beatSec;

        float mix = 0f;
        float lead = 0f;
        if (current.note > 0)
        {
            float freq = MidiToFreq(current.note);
            // Delayed vibrato for sustained notes
            float vibAmt = Math.Clamp((_noteTimer - 0.12f) / 0.2f, 0f, 1f) * 0.005f;
            freq *= 1f + vibAmt * MathF.Sin(_noteTimer * 5.6f * TwoPi);

            float attack = Math.Clamp(_noteTimer / 0.008f, 0f, 1f);
            float decay = Math.Clamp(1f - (_noteTimer / noteDur) * 0.55f, 0.25f, 1f);
            float release = Math.Clamp((noteDur - _noteTimer) / 0.025f, 0f, 1f);
            float env = attack * decay * release;

            _musPwmLfo += 0.45f * Dt; if (_musPwmLfo > 1f) _musPwmLfo -= 1f;
            float duty = 0.30f + 0.15f * MathF.Sin(_musPwmLfo * TwoPi);
            _musLeadPhase += freq * Dt; _musLeadPhase -= MathF.Floor(_musLeadPhase);
            _musLeadPhase2 += freq * 1.004f * Dt; _musLeadPhase2 -= MathF.Floor(_musLeadPhase2);
            float raw = (_musLeadPhase < duty ? 0.7f : -0.7f) + (_musLeadPhase2 * 2f - 1f) * 0.25f;
            // Filter opens on the attack and closes over the note
            float cutoff = 1300f + 2600f * MathF.Exp(-_noteTimer * 9f);
            _musLeadLp += LpCoef(cutoff) * (raw - _musLeadLp);
            lead = _musLeadLp * 0.11f * env;
        }

        // Accompaniment: rhythmic bass + soft pad, on a beat grid
        float barBeats = danube ? 3f : 2f;
        int[] roots = danube ? DanubeBassRoots : ThemeBassRoots;
        int bar = (int)(_beatCount / barBeats) % roots.Length;
        int beatInBar = (int)(_beatCount % barBeats);
        int root = roots[bar];

        // Waltz "oom-pah-pah": root on 1, fifth an octave up on 2 & 3. Theme: root / octave pulse.
        int bassNote = beatInBar == 0 ? root : (danube ? root + 19 : root + 12);
        float bassFreq = MidiToFreq(bassNote);
        _musBassPhase += bassFreq * Dt; _musBassPhase -= MathF.Floor(_musBassPhase);
        float bass = (1f - 4f * MathF.Abs(_musBassPhase - 0.5f)) * _musBassEnv * (beatInBar == 0 ? 0.13f : 0.07f);
        _musBassEnv *= 1f - Dt * (danube ? 5f : 7f);

        // Pad: root + fifth, very soft, slow beating
        float padF = MidiToFreq(root + 12);
        _musPadPhaseA += padF * Dt; _musPadPhaseA -= MathF.Floor(_musPadPhaseA);
        _musPadPhaseB += padF * 1.4983f * 1.002f * Dt; _musPadPhaseB -= MathF.Floor(_musPadPhaseB);
        float pad = (MathF.Sin(_musPadPhaseA * TwoPi) + MathF.Sin(_musPadPhaseB * TwoPi) * 0.7f) * 0.022f;

        // Hi-hat on off-beats (theme only)
        float hat = 0f;
        if (!danube)
        {
            float n = NextNoise();
            _musHatLp += 0.35f * (n - _musHatLp);
            hat = (n - _musHatLp) * _musHatEnv * 0.05f;
            _musHatEnv *= 1f - Dt * 28f;
        }

        mix = lead + bass + pad + hat;
        float fade = _musFade;
        l += (lead * 1.1f + bass + pad * 1.2f + hat * 0.6f) * fade;
        r += (lead * 0.9f + bass + pad * 0.8f + hat * 1.4f) * fade;
        send += (lead * 0.45f + pad * 0.6f + bass * 0.1f) * fade;

        _noteTimer += Dt;
        if (_noteTimer >= noteDur)
        {
            _noteTimer -= noteDur;
            _noteIndex = (_noteIndex + 1) % notes.Length;
        }

        _beatTimer += Dt;
        float halfBeat = beatSec * 0.5f;
        if (!danube && _beatTimer >= halfBeat && _beatTimer - Dt < halfBeat)
            _musHatEnv = 1f;
        if (_beatTimer >= beatSec)
        {
            _beatTimer -= beatSec;
            _beatCount++;
            _musBassEnv = 1f;
        }
        _ = mix;
    }

    /// <summary>
    /// Renders a scripted showcase of every sound to a 16-bit stereo WAV without an audio device.
    /// Returns (peak, rms, clippedFraction, hasNaN) for automated level checks.
    /// </summary>
    public static (float Peak, float Rms, float Clipped, bool NaN) RenderDemoWav(string path)
    {
        var synth = new AudioSynth { _audioReady = true };
        var events = new List<(float t, Action<AudioSynth> act, string label)>
        {
            (0.0f, a => a.SetMusic(MusicTrack.EliteTheme), "title theme"),
            (6.0f, a => a.SetMusic(MusicTrack.None), ""),
            (6.2f, a => a.SetEngine(0.35f, true), "engine idle"),
            (7.5f, a => a.SetEngine(1.0f, true), "engine full throttle"),
            (8.5f, a => a.PlayLaser(15), "pulse laser"),
            (8.8f, a => a.PlayLaser(15), ""),
            (9.1f, a => a.PlayLaser(30), "beam laser"),
            (9.4f, a => a.PlayLaser(45), "military laser"),
            (9.8f, a => a.PlayHit(), "laser hit"),
            (10.3f, a => a.PlayEnemyLaser(-0.8f, 0.2f), "enemy laser left, close"),
            (10.7f, a => a.PlayEnemyLaser(0.8f, 0.9f), "enemy laser right, far"),
            (11.0f, a => a.PlayShieldHit(), "shield hit"),
            (11.6f, a => a.PlayFlyby(0.9f, 1f), "fly-by"),
            (12.6f, a => a.PlayExplosion(-0.5f, 0.6f), "small explosion"),
            (13.8f, a => a.PlayExplosion(0.4f, 1.4f), "big explosion"),
            (15.4f, a => a.PlayMissileLaunch(), "missile"),
            (16.2f, a => a.PlayEcm(), "ECM"),
            (17.0f, a => a.PlayAlert(), "alert"),
            (17.5f, a => a.PlayBeep(), "beep"),
            (17.8f, a => a.PlayScoop(), "scoop"),
            (18.4f, a => a.PlayDockChime(), "dock chime"),
            (19.5f, a => { a.PlayCountdownTick(3); a.PlayHyperdriveSpoolUp(3f); }, "hyperspace countdown 3"),
            (20.5f, a => a.PlayCountdownTick(2), "2"),
            (21.5f, a => a.PlayCountdownTick(1), "1"),
            (22.5f, a => { a.StopHyperdriveSpoolUp(); a.PlayHyperspace(); a.SetEngine(0f, false); }, "tunnel"),
            (26.1f, a => a.PlayHyperspaceArrival(), "arrival"),
            (27.2f, a => a.SetEngine(0.5f, true), ""),
            (27.5f, a => { a.PlayCountdownTick(3); a.PlayHyperdriveSpoolUp(3f); }, "countdown then abort"),
            (28.6f, a => { a.StopHyperdriveSpoolUp(); a.PlayHyperspaceAbort(); }, ""),
            (30.0f, a => { a.SetEngine(0f, false); a.SetMusic(MusicTrack.BlueDanube); }, "Blue Danube"),
            (38.0f, a => a.SetMusic(MusicTrack.None), "")
        };
        // Scanner: a full scan of each voice (pulses speed up and rise, then the completion signature)
        float st0 = 38.6f;
        foreach (var kind in new[] { ScanSoundKind.Ship, ScanSoundKind.Alien, ScanSoundKind.Structure })
        {
            float t = st0, p = 0f;
            var k = kind;
            while (p < 1f)
            {
                float pp = p;
                events.Add((t, a => a.PlayScanPulse(k, pp, jammed: false), p == 0f ? $"scan {k}" : ""));
                float gap = k == ScanSoundKind.Alien ? 0.75f - 0.4f * p : 0.6f - 0.42f * p;
                t += gap;
                p += gap / 3f;
            }
            events.Add((t + 0.1f, a => a.PlayScanComplete(k), ""));
            st0 = t + 1.6f;
        }
        events.Add((st0, a => a.PlayScanPulse(ScanSoundKind.Ship, 0.5f, jammed: true), "jammed scan"));
        events.Add((st0 + 0.5f, a => a.PlayScanPulse(ScanSoundKind.Ship, 0.6f, jammed: true), ""));
        events.Sort((x, y) => x.t.CompareTo(y.t));
        float total = st0 + 1.5f;
        int frames = (int)(total * SampleRate);
        var pcm = new short[frames * 2];
        var chunk = new short[ChunkFrames * 2];
        int ev = 0;
        double sumSq = 0;
        float peak = 0f;
        long clipped = 0;
        bool nan = false;
        for (int f = 0; f < frames; f += ChunkFrames)
        {
            float t = (float)f / SampleRate;
            while (ev < events.Count && events[ev].t <= t) events[ev++].act(synth);
            synth.FillBuffer(chunk);
            int n = Math.Min(ChunkFrames, frames - f);
            for (int i = 0; i < n * 2; i++)
            {
                short v = chunk[i];
                pcm[f * 2 + i] = v;
                float fv = v / 32768f;
                if (float.IsNaN(fv)) nan = true;
                float av = MathF.Abs(fv);
                peak = MathF.Max(peak, av);
                if (av > 0.97f) clipped++;
                sumSq += fv * fv;
            }
        }
        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            int dataBytes = pcm.Length * 2;
            bw.Write("RIFF"u8); bw.Write(36 + dataBytes); bw.Write("WAVE"u8);
            bw.Write("fmt "u8); bw.Write(16); bw.Write((short)1); bw.Write((short)2);
            bw.Write(SampleRate); bw.Write(SampleRate * 4); bw.Write((short)4); bw.Write((short)16);
            bw.Write("data"u8); bw.Write(dataBytes);
            foreach (short v in pcm) bw.Write(v);
        }
        return (peak, (float)Math.Sqrt(sumSq / pcm.Length), (float)clipped / pcm.Length, nan);
    }

    public void Dispose()
    {
        if (_audioReady)
        {
            Raylib.StopAudioStream(_stream);
            Raylib.UnloadAudioStream(_stream);
            Raylib.CloseAudioDevice();
            _audioReady = false;
        }
    }

    // ───────────────────────────── Reverb building blocks ─────────────────────────────

    private sealed class Comb
    {
        private readonly float[] _buf;
        private int _idx;
        private float _store;
        private readonly float _feedback;
        private readonly float _damp;

        public Comb(int length, float feedback, float damp)
        {
            _buf = new float[length];
            _feedback = feedback;
            _damp = damp;
        }

        public float Process(float input)
        {
            float y = _buf[_idx];
            _store = y * (1f - _damp) + _store * _damp;
            _buf[_idx] = input + _store * _feedback;
            if (++_idx >= _buf.Length) _idx = 0;
            return y;
        }
    }

    private sealed class Allpass
    {
        private readonly float[] _buf;
        private int _idx;

        public Allpass(int length) => _buf = new float[length];

        public float Process(float input)
        {
            float b = _buf[_idx];
            float y = -input + b;
            _buf[_idx] = input + b * 0.5f;
            if (++_idx >= _buf.Length) _idx = 0;
            return y;
        }
    }
}
