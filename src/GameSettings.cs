using System.Text.Json;

namespace Alite;

/// <summary>Player display preferences, saved to settings.json next to the executable.</summary>
public sealed class GameSettings
{
    public bool RemasteredShips { get; set; } = true;
    public bool WireframeShips { get; set; }
    public GraphicsStyle VisualStyle { get; set; } = GraphicsStyle.Realistic;
    /// <summary>Difficulty pre-selected for new commanders (each save keeps its own).</summary>
    public Difficulty DefaultDifficulty { get; set; } = Difficulty.Normal;
    public bool CrtScanlines { get; set; } = true;
    public bool Muted { get; set; }
    /// <summary>Start in exclusive fullscreen instead of a maximized window (Alt+Enter toggles and remembers).</summary>
    public bool StartFullscreen { get; set; }

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static GameSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(FilePath));
                if (s != null)
                {
                    if (!Enum.IsDefined(s.VisualStyle)) s.VisualStyle = GraphicsStyle.Realistic;
                    if (!Enum.IsDefined(s.DefaultDifficulty)) s.DefaultDifficulty = Difficulty.Normal;
                    return s;
                }
            }
        }
        catch (Exception)
        {
            // Corrupt or unreadable settings: fall back to defaults rather than refusing to start
        }
        return new GameSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Read-only install folder: preferences simply won't persist
        }
    }
}
