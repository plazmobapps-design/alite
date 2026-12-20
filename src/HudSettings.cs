using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// The SETTINGS screen (top-bar SET tab, or SETTINGS on the title menu): difficulty, ship models, graphics/shaders,
/// CRT scanlines, sound and display mode (window / borderless / fullscreen). Mouse or keyboard (Up/Down picks a row, Left/Right changes it, Esc goes back).
/// Difficulty can be changed from the title screen (for new commanders) or while docked, never in flight.
/// </summary>
public sealed partial class HudRenderer
{
    public Difficulty SelectedStartDifficulty { get; set; } = Difficulty.Normal;
    /// <summary>Set when the title-screen difficulty buttons changed the choice (the caller saves and clears it).</summary>
    public bool TitleDifficultyChanged { get; set; }
    private int _settingsRow;

    private sealed record SettingsRow(string Label, string[] Options, int Current, Action<int> Apply, string? LockedReason = null);

    /// <summary>Draws and runs the settings screen. Returns true when the player asks to go back.</summary>
    public bool RenderSettingsScreen(Rectangle area, GameSettings settings, CommanderState? cmd, SpaceWorld world,
        AudioSynth audio, bool fromTitle, Action save)
    {
        Raylib.DrawRectangleRec(area, C64Palette.DeepSpace);

        bool canChangeDifficulty = fromTitle || world.IsDocked;
        Difficulty diff = fromTitle || cmd == null ? SelectedStartDifficulty : cmd.Difficulty;

        SettingsRow[] rows =
        [
            new(fromTitle ? "NEW GAME DIFFICULTY" : "DIFFICULTY", ["EASY", "NORMAL", "HARD"], (int)diff, i =>
            {
                var d = (Difficulty)i;
                SelectedStartDifficulty = d;
                settings.DefaultDifficulty = d;
                if (!fromTitle && cmd != null) cmd.Difficulty = d;
            }, canChangeDifficulty ? null : "DOCK AT A STATION TO CHANGE DIFFICULTY"),
            new("SPACESHIP MODELS", ["REMASTERED", "CLASSIC", "WIREFRAME"], HullRemaster.ModelChoice, i =>
            {
                HullRemaster.ModelChoice = i;
                settings.RemasteredShips = HullRemaster.UseRemastered;
                settings.WireframeShips = HullRemaster.WireframeShips;
            }),
            new("GRAPHICS / SHADERS", ["REALISTIC", "VIBRANT", "WIREFRAME"], (int)world.VisualStyle, i =>
            {
                world.VisualStyle = (GraphicsStyle)i;
                settings.VisualStyle = world.VisualStyle;
            }),
            new("CRT SCANLINES", ["ON", "OFF"], ShowScanlines ? 0 : 1, i =>
            {
                ShowScanlines = i == 0;
                settings.CrtScanlines = ShowScanlines;
            }),
            new("SOUND", ["ON", "MUTED"], audio.Muted ? 1 : 0, i =>
            {
                audio.Muted = i == 1;
                settings.Muted = audio.Muted;
            }),
            new("DISPLAY MODE", ["WINDOW", "BORDERLESS", "FULLSCREEN"], (int)DisplayModes.Current, i =>
            {
                settings.Display = (DisplayMode)i;
                DisplayModes.Apply(settings.Display);
            })
        ];

        float w = MathF.Min(900f, area.Width - 40f);
        float x0 = area.X + (area.Width - w) * 0.5f;
        float y = area.Y + 18f;
        _font.DrawTextCentered("SETTINGS", area.X + area.Width * 0.5f, y, 3, C64Palette.Yellow);
        y += 40f;

        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool changed = false;

        // Keyboard navigation
        if (Raylib.IsKeyPressed(KeyboardKey.Down)) { _settingsRow = (_settingsRow + 1) % rows.Length; audio.PlayBeep(520f); }
        if (Raylib.IsKeyPressed(KeyboardKey.Up)) { _settingsRow = (_settingsRow + rows.Length - 1) % rows.Length; audio.PlayBeep(520f); }
        int keyStep = Raylib.IsKeyPressed(KeyboardKey.Right) ? 1 : Raylib.IsKeyPressed(KeyboardKey.Left) ? -1 : 0;

        float labelW = 330f;
        for (int r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            bool focused = r == _settingsRow;
            bool locked = row.LockedReason != null;
            Rectangle rowRect = new(x0, y, w, r == 0 ? 92f : 52f);
            Raylib.DrawRectangleRec(rowRect, focused ? new Color((byte)14, (byte)26, (byte)50, (byte)235) : C64Palette.PanelBg);
            Raylib.DrawRectangleLinesEx(rowRect, focused ? 2f : 1f, focused ? C64Palette.Yellow : C64Palette.PanelEdge);
            if (click && Raylib.CheckCollisionPointRec(mouse, rowRect)) _settingsRow = r;

            _font.DrawText(row.Label, x0 + 14f, y + 16f, 2, locked ? C64Palette.Grey : C64Palette.Cyan);

            float optX = x0 + labelW;
            float optW = (w - labelW - 14f - (row.Options.Length - 1) * 8f) / row.Options.Length;
            for (int o = 0; o < row.Options.Length; o++)
            {
                Rectangle btn = new(optX + o * (optW + 8f), y + 9f, optW, 32f);
                bool sel = o == row.Current;
                bool hover = !locked && Raylib.CheckCollisionPointRec(mouse, btn);
                Color bg = sel ? (locked ? C64Palette.DarkGrey : C64Palette.Blue) : (hover ? C64Palette.DarkGrey : C64Palette.Black);
                Color fg = sel ? (locked ? C64Palette.LightGrey : C64Palette.Yellow) : (locked ? C64Palette.Grey : C64Palette.White);
                Raylib.DrawRectangleRec(btn, bg);
                Raylib.DrawRectangleLinesEx(btn, sel ? 2f : 1f, sel ? fg : C64Palette.PanelEdge);
                int scale = _font.MeasureText(row.Options[o], 2) <= optW - 10f ? 2 : 1;
                _font.DrawTextCentered(row.Options[o], btn.X + btn.Width * 0.5f, btn.Y + (scale == 2 ? 9f : 12f), scale, fg);
                if (click && hover && !sel) { row.Apply(o); changed = true; }
            }

            if (focused && keyStep != 0 && !locked)
            {
                int next = Math.Clamp(row.Current + keyStep, 0, row.Options.Length - 1);
                if (next != row.Current) { row.Apply(next); changed = true; }
            }

            if (r == 0)
            {
                Difficulty shown = fromTitle || cmd == null ? SelectedStartDifficulty : cmd.Difficulty;
                string note = locked ? row.LockedReason! : DifficultyRules.Summary(shown).ToUpperInvariant();
                _font.DrawText(note, x0 + 14f, y + 52f, 1, locked ? C64Palette.LightRed : C64Palette.LightGrey);
                if (!locked)
                    _font.DrawText(fromTitle ? "APPLIES TO NEW COMMANDERS. LOADED SAVES KEEP THEIR OWN DIFFICULTY - CHANGE IT WHEN DOCKED."
                                             : "SAVED WITH THIS COMMANDER. OFFERS ALREADY IN THE CANTINA KEEP THEIR PAY.",
                        x0 + 14f, y + 68f, 1, C64Palette.Grey);
            }
            y += rowRect.Height + 10f;
        }

        // Back button
        Rectangle back = new(x0 + w * 0.5f - 130f, y + 8f, 260f, 34f);
        bool backHover = Raylib.CheckCollisionPointRec(mouse, back);
        Raylib.DrawRectangleRec(back, backHover ? C64Palette.Blue : C64Palette.PanelBg);
        Raylib.DrawRectangleLinesEx(back, 2f, backHover ? C64Palette.Yellow : C64Palette.LightBlue);
        _font.DrawTextCentered("[ESC] BACK", back.X + back.Width * 0.5f, back.Y + 9f, 2, backHover ? C64Palette.Yellow : C64Palette.White);
        _font.DrawTextCentered("UP/DOWN: CHOOSE   LEFT/RIGHT: CHANGE   SHORTCUTS IN FLIGHT: [I] MODELS  [O] GRAPHICS  [F10] SOUND  [F11] CRT  [ALT+ENTER] FULLSCREEN",
            area.X + area.Width * 0.5f, back.Y + 48f, 1, C64Palette.Grey);

        if (changed)
        {
            audio.PlayBeep(760f);
            save();
        }
        return backHover && click;
    }
}
