namespace Alite;

/// <summary>
/// Scanner sounds: pulses while a close-range scan builds (faster and higher as it nears completion) and a
/// signature when it finishes. Three voices: ordinary ships (sonar pings), Thargoid / alien life (a warbling
/// answer) and structures or objects (data chirps). Jamming adds static.
/// </summary>
public sealed partial class SpaceWorld
{
    public ScanSoundKind ActiveScanKind { get; set; }
    public bool ActiveScanJammed { get; set; }
    public int ScanPulsesPlayed { get; private set; }

    private float _scanPulseTimer;
    private float _lastScanProgress;

    public static ScanSoundKind ScanSoundKindFor(SpaceEntity e)
    {
        if (HasThargoidMist(e.Type) || e.Type is ShipType.AstralMonolith or ShipType.StarLeviathan)
            return ScanSoundKind.Alien;
        if (e.Callsign.Contains("BEACON") || e.IsStation || e.IsDerelictStation || e.IsCanister || e.IsRock
            || e.Type is ShipType.Shuttle or ShipType.EscapePod or ShipType.PersephoneWreck or ShipType.VaultBarge
                or ShipType.DerelictHauler or ShipType.HexagonOutpost)
            return ScanSoundKind.Structure;
        return ScanSoundKind.Ship;
    }

    private void UpdateScanAudio(float dt)
    {
        bool rising = ActiveScanProgress > _lastScanProgress + 1e-5f;
        _lastScanProgress = ActiveScanProgress;
        if (!rising || IsDying) { _scanPulseTimer = 0f; return; }
        _scanPulseTimer -= dt;
        if (_scanPulseTimer > 0f) return;
        float p = Math.Clamp(ActiveScanProgress, 0f, 1f);
        _audio.PlayScanPulse(ActiveScanKind, p, ActiveScanJammed);
        ScanPulsesPlayed++;
        _scanPulseTimer = ActiveScanKind == ScanSoundKind.Alien
            ? 0.75f - 0.4f * p
            : 0.6f - 0.42f * p;
    }

    /// <summary>Called by the mission engine when a scan completes.</summary>
    public void NotifyScanComplete()
    {
        _audio.PlayScanComplete(ActiveScanKind);
        _lastScanProgress = 0f;
        _scanPulseTimer = 0f;
    }
}
