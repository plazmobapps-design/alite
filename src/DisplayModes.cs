using Raylib_cs;

namespace Alite;

/// <summary>How the game window is shown (SETTINGS > DISPLAY MODE, Alt+Enter).</summary>
public enum DisplayMode
{
    /// <summary>A normal window with its title bar, maximized to fill the screen.</summary>
    Window,
    /// <summary>A borderless window covering the whole monitor (fast Alt+Tab).</summary>
    Borderless,
    /// <summary>Exclusive fullscreen at the monitor's native resolution.</summary>
    Fullscreen
}

/// <summary>Switches the raylib window between the three display modes.</summary>
public static class DisplayModes
{
    private const int DefaultWidth = 1280, DefaultHeight = 800;

    public static DisplayMode Current =>
        Raylib.IsWindowFullscreen() ? DisplayMode.Fullscreen
        : Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode) ? DisplayMode.Borderless
        : DisplayMode.Window;

    public static void Apply(DisplayMode mode)
    {
        // Leave whatever mode the window is in first, so every switch starts from a plain window
        if (Raylib.IsWindowFullscreen()) Raylib.ToggleFullscreen();
        if (Raylib.IsWindowState(ConfigFlags.BorderlessWindowMode)) Raylib.ToggleBorderlessWindowed();
        if (Raylib.IsWindowMaximized()) Raylib.RestoreWindow();

        int mon = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
        switch (mode)
        {
            case DisplayMode.Fullscreen:
                if (mw > 0 && mh > 0) Raylib.SetWindowSize(mw, mh);
                Raylib.ToggleFullscreen();
                break;
            case DisplayMode.Borderless:
                Raylib.ToggleBorderlessWindowed();
                break;
            default:
                Raylib.SetWindowSize(DefaultWidth, DefaultHeight);
                CenterOnMonitor();
                FitWindowToMonitor();
                Raylib.MaximizeWindow();
                break;
        }
    }

    /// <summary>Shrinks and centres the window if it is bigger than the monitor's work area.</summary>
    public static void FitWindowToMonitor()
    {
        int mon = Raylib.GetCurrentMonitor();
        int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
        if (mw <= 0 || mh <= 0) return;
        int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
        int maxW = mw * 9 / 10, maxH = mh * 85 / 100;
        if (w <= maxW && h <= maxH) return;
        float k = MathF.Min((float)maxW / w, (float)maxH / h);
        Raylib.SetWindowSize((int)(w * k), (int)(h * k));
        CenterOnMonitor();
    }

    private static void CenterOnMonitor()
    {
        int mon = Raylib.GetCurrentMonitor();
        var mp = Raylib.GetMonitorPosition(mon);
        int mw = Raylib.GetMonitorWidth(mon), mh = Raylib.GetMonitorHeight(mon);
        int w = Raylib.GetScreenWidth(), h = Raylib.GetScreenHeight();
        Raylib.SetWindowPosition((int)mp.X + Math.Max(0, (mw - w) / 2), (int)mp.Y + Math.Max(30, (mh - h) / 2));
    }
}
