using System.Numerics;
using Raylib_cs;

namespace Alite;

public enum GameScreen
{
    Title,
    Space,
    Bar,
    Market,
    Equip,
    ShipViewer,
    GalacticChart,
    ShortRangeChart,
    PlanetData,
    Status,
    CargoSave,
    Settings
}

/// <summary>
/// Renders the authentic C64 Elite bottom dashboard and all classic game screens.
/// </summary>
public sealed partial class HudRenderer
{
    private readonly BitmapFont _font;
    private readonly IReadOnlyDictionary<ShipType, ShipBlueprint> _blueprints;
    private readonly SpaceShaders? _shaders;
    private readonly AssetGallery? _gallery;

    public bool ShowScanlines { get; set; } = true;
    public bool ShowHelpOverlay { get; set; }

    // Interactive screen state
    public int MarketSelectedIndex { get; set; }
    public int EquipSelectedIndex { get; set; }
    public LaserMount SelectedLaserMount { get; set; } = LaserMount.Front;

    // Ship Viewer state
    public int ViewerShipIndex { get; set; } = 10; // Cobra Mk III (0-based into 1..33)
    public float ViewerYaw { get; set; } = 0.5f;
    public float ViewerPitch { get; set; } = 0.35f;
    public float ViewerZoom { get; set; } = 360f;
    public bool ViewerBackfaceCull { get; set; } = true;
    public bool ViewerAutoRotate { get; set; } = true;
    public GraphicsStyle ViewerStyle { get; set; } = GraphicsStyle.Realistic;

    // Title / Pilot profile & search state
    public bool ChartSearchActive { get; set; }
    public string ChartSearchQuery { get; set; } = "";
    public float ShortChartZoom { get; set; } = 1.0f;
    public CommanderGender SelectedStartGender { get; set; } = CommanderGender.Male;
    public string CustomCommanderName { get; set; } = "JASON";
    public bool NameEditActive { get; set; }
    public bool StatusRenameActive { get; set; }
    public bool IsTextInputActive => ChartSearchActive || NameEditActive || StatusRenameActive;

    // Station Bar / Cantina & Mission log state
    public int BarSelectedIndex { get; set; }
    public bool BarLookAroundMode { get; set; }
    private int _barScrollOffset;
    private string _barFeedback = "";
    private float _barFeedbackTimer;
    private int _cachedBarSysIdx = -1;
    private int _cachedBarGalaxy = -1;
    private byte _cachedBarFluct = 255;
    private string _cachedBarStateSig = "";
    private List<BarPatronOffer> _cachedBarOffers = [];
    private readonly Queue<MissionCompletionRecord> _completionQueue = new();

    public bool HasMissionCompletionModal => _completionQueue.Count > 0;

    public void EnqueueMissionCompletions(IEnumerable<MissionCompletionRecord> records)
    {
        foreach (var rec in records)
            _completionQueue.Enqueue(rec);
    }

    // Save/Load state
    public int SaveSlotIndex { get; set; }
    private int _saveScrollOffset;
    public string SaveStatusBanner { get; set; } = "";
    private float _saveBannerTimer;

    // Title screen showcase
    private float _titleTime;
    private readonly ShipType[] _titleShowcase =
    [
        ShipType.CobraMk3, ShipType.ImperialClipper, ShipType.Coriolis, ShipType.FederalCorvette,
        ShipType.Viper, ShipType.Orbis, ShipType.KraitMk2, ShipType.Thargoid,
        ShipType.ImperialCourier, ShipType.Ocellus, ShipType.EagleMk2, ShipType.Vulture,
        ShipType.Python, ShipType.HexagonOutpost, ShipType.FerDeLance, ShipType.Bastion,
        ShipType.OmegaWraith, ShipType.MantaLiner, ShipType.CorsairGunship, ShipType.StarLeviathan,
        ShipType.MuleFreighter, ShipType.Lancer, ShipType.VaultBarge, ShipType.WaspInterceptor
    ];

    public HudRenderer(BitmapFont font, IReadOnlyDictionary<ShipType, ShipBlueprint> blueprints, SpaceShaders? shaders = null, AssetGallery? gallery = null)
    {
        _font = font;
        _blueprints = blueprints;
        _shaders = shaders;
        _gallery = gallery;
    }

    public void Tick(float dt)
    {
        _titleTime += dt;
        if (_saveBannerTimer > 0f)
        {
            _saveBannerTimer -= dt;
            if (_saveBannerTimer <= 0f) SaveStatusBanner = "";
        }
        if (_barFeedbackTimer > 0f)
        {
            _barFeedbackTimer -= dt;
            if (_barFeedbackTimer <= 0f) _barFeedback = "";
        }
    }

    public void SetSaveBanner(string msg)
    {
        SaveStatusBanner = msg;
        _saveBannerTimer = 3.0f;
    }

    public void GetLayout(int screenW, int screenH, out Rectangle topBar, out Rectangle viewport, out Rectangle dashboard)
    {
        int topH = 34;
        int dashH = Math.Clamp((int)(screenH * 0.28f), 190, 250);
        topBar = new Rectangle(0, 0, screenW, topH);
        viewport = new Rectangle(0, topH, screenW, Math.Max(100, screenH - topH - dashH));
        dashboard = new Rectangle(0, screenH - dashH, screenW, dashH);
    }

    public GameScreen? RenderTopBar(Rectangle topBar, GameScreen current, SpaceWorld world, bool muted)
    {
        Raylib.DrawRectangleRec(topBar, C64Palette.PanelBg);
        Raylib.DrawLine(0, (int)topBar.Height - 1, (int)topBar.Width, (int)topBar.Height - 1, C64Palette.LightBlue);

        (string label, GameScreen screen)[] tabs =
        [
            (world.IsDocked ? "F1:FLY" : "F1:SPC", GameScreen.Space),
            (world.IsDocked && world.DockedPoi != PoiKind.None ? PointsOfInterest.TabLabel(world.DockedPoi) : "B:BAR", GameScreen.Bar),
            ("F2:MKT", GameScreen.Market),
            ("F3:EQP", GameScreen.Equip),
            ("F4:SHP", GameScreen.ShipViewer),
            ("F5:GAL", GameScreen.GalacticChart),
            ("F6:CHT", GameScreen.ShortRangeChart),
            ("F7:DAT", GameScreen.PlanetData),
            ("F8:STS", GameScreen.Status),
            ("F9:SAV", GameScreen.CargoSave),
            ("SET", GameScreen.Settings)
        ];

        GameScreen? clicked = null;
        float x = 8f;
        Vector2 mouse = Raylib.GetMousePosition();
        bool leftClick = Raylib.IsMouseButtonPressed(MouseButton.Left);

        foreach (var (label, scr) in tabs)
        {
            int textW = _font.MeasureText(label, 2);
            Rectangle btn = new(x, 4, textW + 8, topBar.Height - 8);
            bool active = current == scr;
            bool hover = Raylib.CheckCollisionPointRec(mouse, btn);

            Color bg = active ? C64Palette.Blue : (hover ? C64Palette.DarkGrey : C64Palette.Black);
            Color fg = active ? C64Palette.Yellow : (scr == GameScreen.Bar ? C64Palette.LightGreen : C64Palette.Cyan);
            Raylib.DrawRectangleRec(btn, bg);
            Raylib.DrawRectangleLinesEx(btn, 1f, active ? C64Palette.Yellow : C64Palette.PanelEdge);
            _font.DrawText(label, btn.X + 4, btn.Y + 5, 2, fg);

            if (leftClick && hover) clicked = scr;
            x += btn.Width + 3;
        }

        string rightHint = x < topBar.Width - 230f ? $"[F10:{(muted ? "UNMUTE" : "MUTE")}] [F11:CRT] [F12:?]" : "[F12:HELP]";
        _font.DrawTextRight(rightHint, topBar.Width - 8, 13, 1, C64Palette.LightGrey);
        return clicked;
    }

    public void RenderDashboard(Rectangle dash, SpaceWorld world, CommanderState cmd, StarSystem currentSystem)
    {
        Raylib.DrawRectangleRec(dash, C64Palette.PanelBg);
        Raylib.DrawRectangleLinesEx(dash, 2f, C64Palette.LightBlue);

        float pad = 12f;
        float leftW = dash.Width * 0.29f;
        float rightW = dash.Width * 0.29f;
        float centerW = dash.Width - leftW - rightW;

        Rectangle leftArea = new(dash.X + pad, dash.Y + pad, leftW - pad * 1.5f, dash.Height - pad * 2);
        Rectangle centerArea = new(dash.X + leftW, dash.Y + 6, centerW, dash.Height - 12);
        Rectangle rightArea = new(dash.X + leftW + centerW + pad * 0.5f, dash.Y + pad, rightW - pad * 1.5f, dash.Height - pad * 2);

        // Left gauges
        float rowH = leftArea.Height / 7f;
        bool pulseRed = ((int)(_titleTime * 6f) & 1) == 0;
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 0, leftArea.Width, rowH - 3, "FS", world.FrontShield / 100f,
            world.FrontShield < 25f && pulseRed ? C64Palette.LightRed : C64Palette.Cyan);
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 1, leftArea.Width, rowH - 3, "AS", world.AftShield / 100f,
            world.AftShield < 25f && pulseRed ? C64Palette.LightRed : C64Palette.Cyan);
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 2, leftArea.Width, rowH - 3, "FU", cmd.FuelTenths / (float)cmd.MaxFuelTenths, C64Palette.Yellow);
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 3, leftArea.Width, rowH - 3, "CT", world.CabinTemp / 100f,
            world.CabinTemp > 80f ? (pulseRed ? C64Palette.LightRed : C64Palette.Red) : C64Palette.Orange);
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 4, leftArea.Width, rowH - 3, "LT", world.LaserTemp / 100f,
            world.LaserOverheated ? C64Palette.LightRed : C64Palette.Yellow);
        DrawBarGauge(leftArea.X, leftArea.Y + rowH * 5, leftArea.Width, rowH - 3, "AL", world.AltitudeRatio,
            world.AltitudeRatio < 0.055f && !world.IsDocked && pulseRed ? C64Palette.LightRed : C64Palette.LightGreen);

        // Missile slots + clickable Mouse Steering toggle button
        float my = leftArea.Y + rowH * 6;
        _font.DrawText("MI", leftArea.X, my + 2, 2, C64Palette.LightGrey);
        for (int m = 0; m < 4; m++)
        {
            float mx = leftArea.X + 46 + m * 24;
            bool hasM = m < cmd.Missiles;
            Color mc = !hasM ? C64Palette.DarkGrey :
                (m == cmd.Missiles - 1 && world.MissileState == MissileLockState.Locked) ? C64Palette.LightRed :
                (m == cmd.Missiles - 1 && world.MissileState == MissileLockState.Searching) ? C64Palette.Yellow :
                C64Palette.LightGreen;
            Raylib.DrawRectangle((int)mx, (int)my + 2, 16, 14, mc);
            Raylib.DrawRectangleLines((int)mx, (int)my + 2, 16, 14, C64Palette.White);
        }

        float mBtnX = leftArea.X + 148f;
        float mBtnW = MathF.Max(88f, leftArea.X + leftArea.Width - mBtnX);
        Rectangle mouseBtn = new(mBtnX, my, mBtnW, MathF.Max(18f, rowH - 2f));
        Vector2 dashMouse = Raylib.GetMousePosition();
        bool mouseHover = Raylib.CheckCollisionPointRec(dashMouse, mouseBtn);
        if (mouseHover && Raylib.IsMouseButtonPressed(MouseButton.Left))
        {
            world.ToggleMouseSteer();
        }
        bool mouseOn = world.MouseSteerEnabled;
        Color mBg = mouseOn
            ? (mouseHover ? C64Palette.Green : new Color((byte)20, (byte)70, (byte)36, (byte)255))
            : (mouseHover ? C64Palette.DarkGrey : C64Palette.Black);
        Color mBorder = mouseOn ? C64Palette.LightGreen : (mouseHover ? C64Palette.Cyan : C64Palette.PanelEdge);
        Color mFg = mouseOn ? C64Palette.Yellow : C64Palette.LightGrey;
        Raylib.DrawRectangleRec(mouseBtn, mBg);
        Raylib.DrawRectangleLinesEx(mouseBtn, 1.5f, mBorder);
        string mLabel = mouseOn ? "[V] MOUSE ON" : "[V] MOUSE OFF";
        int mScale = _font.MeasureText(mLabel, 2) + 8 <= mouseBtn.Width ? 2 : 1;
        _font.DrawTextCentered(mLabel, mouseBtn.X + mouseBtn.Width * 0.5f, mouseBtn.Y + (mouseBtn.Height - 8f * mScale) * 0.5f, mScale, mFg);

        // Center Scanner + Compass + Badges
        RenderScanner(centerArea, world, cmd, currentSystem);

        // Right gauges
        float rRowH = rightArea.Height / 7f;
        DrawBarGauge(rightArea.X, rightArea.Y + rRowH * 0, rightArea.Width, rRowH - 3, "SP", world.Speed / world.MaxPlayerSpeed, C64Palette.LightGreen);
        DrawCenterBarGauge(rightArea.X, rightArea.Y + rRowH * 1, rightArea.Width, rRowH - 3, "RL", -world.RollRate / 2.35f, C64Palette.Yellow);
        DrawCenterBarGauge(rightArea.X, rightArea.Y + rRowH * 2, rightArea.Width, rRowH - 3, "DC", world.PitchRate / 1.35f, C64Palette.Yellow);

        for (int b = 0; b < 4; b++)
        {
            float eFrac = world.EnergyBanks[b] / 100f;
            Color ec = eFrac < 0.3f ? C64Palette.LightRed : C64Palette.LightBlue;
            DrawBarGauge(rightArea.X, rightArea.Y + rRowH * (3 + b), rightArea.Width, rRowH - 3, $"E{b + 1}", eFrac, ec);
        }
    }

    private void DrawBarGauge(float x, float y, float w, float h, string label, float fraction, Color fill)
    {
        fraction = Math.Clamp(fraction, 0f, 1f);
        _font.DrawText(label, x, y + (h - 14) * 0.5f, 2, C64Palette.LightGrey);
        float bx = x + 44;
        float bw = Math.Max(40, w - 48);
        float bh = Math.Max(10, h - 2);
        Raylib.DrawRectangle((int)bx, (int)y + 1, (int)bw, (int)bh, C64Palette.Black);

        const int segments = 16;
        int lit = (int)MathF.Round(fraction * segments);
        float segW = (bw - 4f) / segments;
        for (int s = 0; s < segments; s++)
        {
            float sx = bx + 2f + s * segW;
            Color cell = s < lit ? fill : C64Palette.WithAlpha(C64Palette.PanelEdge, 60);
            Raylib.DrawRectangle((int)sx, (int)y + 3, Math.Max(2, (int)segW - 2), (int)bh - 4, cell);
        }

        Raylib.DrawRectangleLines((int)bx, (int)y + 1, (int)bw, (int)bh, C64Palette.PanelEdge);
    }

    private void DrawCenterBarGauge(float x, float y, float w, float h, string label, float signedVal, Color fill)
    {
        signedVal = Math.Clamp(signedVal, -1f, 1f);
        _font.DrawText(label, x, y + (h - 14) * 0.5f, 2, C64Palette.LightGrey);
        float bx = x + 44;
        float bw = Math.Max(40, w - 48);
        float bh = Math.Max(10, h - 2);
        Raylib.DrawRectangle((int)bx, (int)y + 1, (int)bw, (int)bh, C64Palette.Black);
        float mid = bx + bw * 0.5f;
        float barX = mid + signedVal * (bw * 0.45f) - 3;
        Raylib.DrawLine((int)mid, (int)y + 2, (int)mid, (int)(y + bh), C64Palette.DarkGrey);
        Raylib.DrawRectangle((int)barX, (int)y + 2, 6, (int)bh - 2, fill);
        Raylib.DrawRectangleLines((int)bx, (int)y + 1, (int)bw, (int)bh, C64Palette.PanelEdge);
    }

    private void RenderScanner(Rectangle area, SpaceWorld world, CommanderState cmd, StarSystem sys)
    {
        float cx = area.X + area.Width * 0.5f;
        float cy = area.Y + area.Height * 0.54f;
        float rx = area.Width * 0.40f;
        float ry = area.Height * 0.36f;

        Raylib.DrawRectangleRec(area, C64Palette.Black);
        Raylib.DrawRectangleLinesEx(area, 2f, C64Palette.LightBlue);

        // Scanner ellipse & cross lines
        Raylib.DrawEllipseLines((int)cx, (int)cy, rx, ry, C64Palette.Blue);
        Raylib.DrawEllipseLines((int)cx, (int)cy, rx * 0.5f, ry * 0.5f, C64Palette.WithAlpha(C64Palette.Blue, 130));
        Raylib.DrawLine((int)(cx - rx), (int)cy, (int)(cx + rx), (int)cy, C64Palette.WithAlpha(C64Palette.Blue, 140));
        Raylib.DrawLine((int)cx, (int)(cy - ry), (int)cx, (int)(cy + ry), C64Palette.WithAlpha(C64Palette.Blue, 140));

        // FOV V-lines
        Raylib.DrawLine((int)cx, (int)cy, (int)(cx - rx * 0.55f), (int)(cy - ry * 0.85f), C64Palette.WithAlpha(C64Palette.Cyan, 120));
        Raylib.DrawLine((int)cx, (int)cy, (int)(cx + rx * 0.55f), (int)(cy - ry * 0.85f), C64Palette.WithAlpha(C64Palette.Cyan, 120));

        // Lollipops for ships in scanner range (always show Station rim-blip even when > 7000m)
        const float scannerRange = 7000f;
        foreach (var e in world.Entities)
        {
            if (e.HiddenFromScanner) continue;
            Vector3 p = e.Position;
            float dist = p.Length();
            if (dist > scannerRange)
            {
                if (e.IsStation)
                {
                    float horizLen = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
                    float nx = horizLen > 1f ? p.X / horizLen : 0f;
                    float nz = horizLen > 1f ? p.Z / horizLen : 1f;
                    float rsx = cx + nx * (rx - 4f);
                    float rsz = cy - nz * (ry - 4f);
                    float yTick = Math.Clamp(p.Y / MathF.Max(1f, dist), -1f, 1f) * 10f;
                    Color sCol = ((int)(_titleTime * 4f) & 1) == 0 ? C64Palette.Cyan : C64Palette.LightGreen;
                    Raylib.DrawLine((int)rsx, (int)rsz, (int)rsx, (int)(rsz - yTick), sCol);
                    Raylib.DrawPoly(new Vector2(rsx, rsz - yTick), 4, 5.5f, 45f, sCol);
                    _font.DrawText("S", rsx + 6f, rsz - yTick - 4f, 1, C64Palette.White);
                }
                continue;
            }

            float sx = cx + (p.X / scannerRange) * rx;
            float sz = cy - (p.Z / scannerRange) * ry;
            float syOffset = (p.Y / scannerRange) * (ry * 0.85f);
            float blipY = sz - syOffset;

            Color c = SpaceWorld.GetShipColor(e);
            Raylib.DrawLine((int)sx, (int)sz, (int)sx, (int)blipY, c);
            Raylib.DrawRectangle((int)sx - 2, (int)blipY - 2, e.IsStation ? 6 : 4, 4, c);
            if (e.Id == world.LockedEntityId && ((int)(_titleTime * 6f) & 1) == 0)
            {
                Raylib.DrawCircleLines((int)sx, (int)blipY, 6f, C64Palette.LightRed);
            }
        }

        // Station Compass (top-right inside scanner)
        float compR = 19f;
        float compX = area.X + area.Width - compR - 14f;
        float compY = area.Y + compR + 10f;
        Raylib.DrawCircleLines((int)compX, (int)compY, compR, C64Palette.LightBlue);
        Vector3 ct = world.GetCompassTarget();
        if (ct.LengthSquared() > 1f)
        {
            Vector3 dir = Vector3.Normalize(ct);
            float dotX = compX + dir.X * (compR - 4f);
            float dotY = compY - dir.Y * (compR - 4f);
            if (dir.Z >= 0f)
                Raylib.DrawCircle((int)dotX, (int)dotY, 3.5f, C64Palette.Yellow);
            else
                Raylib.DrawCircleLines((int)dotX, (int)dotY, 3.5f, C64Palette.LightRed);
        }
        _font.DrawTextCentered("STN", compX, compY + compR + 3f, 1, C64Palette.Cyan);

        // Mission compass + scanner rim marker for the nearest waiting mission site
        var site = world.NearestDormantMissionSite();
        if (site != null)
        {
            Vector3 sp = world.GetMissionSiteDisplayPosition(site);
            float mX = compX - compR * 2f - 12f;
            Raylib.DrawCircleLines((int)mX, (int)compY, compR, SpaceWorld.MissionSiteColor);
            if (sp.LengthSquared() > 1f)
            {
                Vector3 dir = Vector3.Normalize(sp);
                float dX = mX + dir.X * (compR - 4f);
                float dY = compY - dir.Y * (compR - 4f);
                if (dir.Z >= 0f) Raylib.DrawCircle((int)dX, (int)dY, 3.5f, SpaceWorld.MissionSiteColor);
                else Raylib.DrawCircleLines((int)dX, (int)dY, 3.5f, SpaceWorld.MissionSiteColor);
            }
            _font.DrawTextCentered("MSN", mX, compY + compR + 3f, 1, SpaceWorld.MissionSiteColor);
        }
        foreach (var s in world.DormantMissionSites)
        {
            Vector3 p = world.GetMissionSiteDisplayPosition(s);
            float dist = p.Length();
            float msx, msz;
            if (dist > scannerRange)
            {
                float horizLen = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
                float nx = horizLen > 1f ? p.X / horizLen : 0f;
                float nz = horizLen > 1f ? p.Z / horizLen : 1f;
                msx = cx + nx * (rx - 4f);
                msz = cy - nz * (ry - 4f);
            }
            else
            {
                msx = cx + (p.X / scannerRange) * rx;
                msz = cy - (p.Z / scannerRange) * ry;
            }
            float yTick = Math.Clamp(p.Y / MathF.Max(1f, dist), -1f, 1f) * 10f;
            Color mCol = s.IsPoi ? SpaceWorld.PoiColor
                : ((int)(_titleTime * 3f) & 1) == 0 ? SpaceWorld.MissionSiteColor : C64Palette.Yellow;
            Raylib.DrawLine((int)msx, (int)msz, (int)msx, (int)(msz - yTick), mCol);
            Raylib.DrawPolyLines(new Vector2(msx, msz - yTick), 4, 6.5f, 0f, mCol);
            _font.DrawText(s.IsPoi ? "P" : "M", msx + 7f, msz - yTick - 4f, 1, C64Palette.White);
        }

        // Safe zone 'S', ECM 'E', DOCK, and Legal status badges
        if (world.InSafeZone)
            _font.DrawText("S", area.X + 10, area.Y + 8, 2, C64Palette.LightGreen);
        if (world.EcmActive)
            _font.DrawText("E", area.X + 30, area.Y + 8, 2, C64Palette.Cyan);
        if (world.DockingComputerActive)
            _font.DrawText("DOCK", area.X + 52, area.Y + 8, 2, C64Palette.Yellow);
        if (cmd.Status != LegalStatus.Clean)
        {
            Color legCol = cmd.Status == LegalStatus.Fugitive ? C64Palette.LightRed : C64Palette.Orange;
            _font.DrawText(cmd.LegalStatusText.ToUpperInvariant(), area.X + 10, area.Y + 26, 1, legCol);
        }

        // Condition & View label
        AlertCondition cond = world.GetCondition();
        Color condColor = cond switch
        {
            AlertCondition.Red => C64Palette.LightRed,
            AlertCondition.Yellow => C64Palette.Yellow,
            AlertCondition.Green => C64Palette.LightGreen,
            _ => C64Palette.Cyan
        };
        string topLabel = world.InWitchspace
            ? $"WITCHSPACE | {cond.ToString().ToUpperInvariant()}"
            : $"{sys.Name} | {cond.ToString().ToUpperInvariant()}";
        _font.DrawTextCentered(topLabel, cx, area.Y + 8, 2, condColor);

        if (!world.IsDocked)
        {
            string viewStr = world.IsThirdPerson ? "3RD PERSON [K]" : $"{world.View.ToString().ToUpperInvariant()} VIEW [5]";
            Rectangle camBtn = new(area.X + 6, area.Y + area.Height - 25, _font.MeasureText(viewStr, 2) + 10, 20);
            bool camHover = Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), camBtn);
            if (camHover && Raylib.IsMouseButtonPressed(MouseButton.Left))
            {
                world.ToggleThirdPerson();
            }
            if (camHover || world.IsThirdPerson)
            {
                Raylib.DrawRectangleRec(camBtn, world.IsThirdPerson ? new Color((byte)20, (byte)55, (byte)78, (byte)220) : C64Palette.DarkGrey);
                Raylib.DrawRectangleLinesEx(camBtn, 1f, world.IsThirdPerson ? C64Palette.Cyan : C64Palette.PanelEdge);
            }
            _font.DrawText(viewStr, camBtn.X + 5, camBtn.Y + 3, 2, world.IsThirdPerson ? C64Palette.Cyan : C64Palette.LightGrey);
        }
        _font.DrawTextRight(MarketDatabase.FormatCredits(cmd.CashTenths), area.X + area.Width - 10, area.Y + area.Height - 22, 2, C64Palette.Yellow);
    }

    public int RenderTitleScreen(int screenW, int screenH, GraphicsStyle style = GraphicsStyle.Realistic)
    {
        Raylib.DrawRectangle(0, 0, screenW, screenH, C64Palette.DeepSpace);

        if (_shaders?.IsReady == true && style != GraphicsStyle.Wireframe)
        {
            var profile = SpaceShaders.GetSystemVisualProfile(0x5A4A, 0x0248, 5, 4, 25, style);
            float yaw = _titleTime * 0.08f;
            Vector3 fwd = Vector3.Normalize(new Vector3(MathF.Sin(yaw), 0.12f, MathF.Cos(yaw)));
            Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, fwd));
            Vector3 up = Vector3.Cross(fwd, right);
            _shaders.DrawSkybox(new Rectangle(0, 0, screenW, screenH), right, up, fwd, in profile, _titleTime, style);
        }

        float cx = screenW * 0.5f;
        _font.DrawTextCentered("--- A L I T E ---", cx, 28, 4, C64Palette.Yellow);
        _font.DrawTextCentered("AN OPEN SOURCE SPACE TRADER (C# / RAYLIB)", cx, 72, 2, C64Palette.Cyan);
        _font.DrawTextCentered("A NON-PROFIT FAN HOMAGE TO ELITE (1984) BY IAN BELL & DAVID BRABEN - WITH THANKS", cx, 96, 1, C64Palette.LightGrey);

        int idx = ((int)(_titleTime / 6.0f)) % _titleShowcase.Length;
        ShipType st = _titleShowcase[idx];
        var bp = _blueprints[st];

        Rectangle preview = new(screenW * 0.15f, 110, screenW * 0.70f, MathF.Max(120f, screenH - 462f));
        SpaceWorld.RenderBlueprintPreview(bp, preview, _titleTime * 0.7f, 0.35f, 340f, backfaceCull: true, C64Palette.Cyan, style, _shaders, _titleTime);
        _font.DrawTextCentered($"SHOWCASE: {bp.Name.ToUpperInvariant()}", cx, preview.Y + preview.Height - 22, 2, C64Palette.LightGreen);

        Vector2 mouse = Raylib.GetMousePosition();
        bool clicked = Raylib.IsMouseButtonPressed(MouseButton.Left);

        // Two starting commander profile cards (Male Jason / Female Nova) + editable Callsign bar
        float btnW = 540f;
        float profY = screenH - 342f;
        float cardW = (btnW - 14f) * 0.5f;
        float cardH = 52f;
        (CommanderGender g, string defName, string title, string texKey)[] profiles =
        [
            (CommanderGender.Male,   "JASON", "MALE PILOT",   "male_rookie"),
            (CommanderGender.Female, "NOVA",    "FEMALE PILOT", "female_rookie")
        ];

        for (int p = 0; p < profiles.Length; p++)
        {
            var pr = profiles[p];
            Rectangle card = new(cx - btnW * 0.5f + p * (cardW + 14f), profY, cardW, cardH);
            bool selected = SelectedStartGender == pr.g;
            bool hover = Raylib.CheckCollisionPointRec(mouse, card);
            Color cBg = selected ? new Color((byte)20, (byte)52, (byte)92, (byte)230) : (hover ? C64Palette.DarkGrey : C64Palette.PanelBg);
            Color cBorder = selected ? C64Palette.Yellow : (hover ? C64Palette.Cyan : C64Palette.PanelEdge);
            Raylib.DrawRectangleRec(card, cBg);
            Raylib.DrawRectangleLinesEx(card, selected ? 2f : 1.5f, cBorder);

            Rectangle thumb = new(card.X + 4f, card.Y + 4f, 44f, 44f);
            if (_gallery != null && _gallery.TryGetCommanderByKey(pr.texKey, out Texture2D pTex))
            {
                AssetGallery.DrawIconThumb(pTex, thumb, selected ? C64Palette.Yellow : C64Palette.LightBlue);
            }
            else
            {
                Raylib.DrawRectangleRec(thumb, C64Palette.Black);
                Raylib.DrawRectangleLinesEx(thumb, 1f, C64Palette.PanelEdge);
            }

            _font.DrawText(pr.title, thumb.X + 52f, card.Y + 8f, 1, C64Palette.Cyan);
            _font.DrawText(pr.defName, thumb.X + 52f, card.Y + 24f, 2, selected ? C64Palette.Yellow : C64Palette.White);

            if (clicked && hover)
            {
                SelectedStartGender = pr.g;
                if (string.IsNullOrWhiteSpace(CustomCommanderName) || CustomCommanderName is "JASON" or "NOVA")
                {
                    CustomCommanderName = pr.defName;
                }
            }
        }

        // Editable custom Callsign bar
        Rectangle nameBox = new(cx - btnW * 0.5f, screenH - 282f, btnW, 30f);
        bool nameHover = Raylib.CheckCollisionPointRec(mouse, nameBox);
        if (clicked)
        {
            NameEditActive = nameHover;
        }
        bool justFinishedTyping = false;
        if (NameEditActive)
        {
            string buf = CustomCommanderName;
            string fallback = SelectedStartGender == CommanderGender.Female ? "NOVA" : "JASON";
            if (ProcessCallsignTyping(ref buf, fallback))
            {
                NameEditActive = false;
                justFinishedTyping = true;
            }
            CustomCommanderName = buf;
        }

        Raylib.DrawRectangleRec(nameBox, NameEditActive ? new Color((byte)14, (byte)28, (byte)54, (byte)240) : C64Palette.PanelBg);
        Raylib.DrawRectangleLinesEx(nameBox, NameEditActive ? 2f : 1.5f, NameEditActive ? C64Palette.Yellow : (nameHover ? C64Palette.Cyan : C64Palette.PanelEdge));
        string cursor = NameEditActive ? "_" : "";
        _font.DrawText($"CALLSIGN: {CustomCommanderName}{cursor}", nameBox.X + 12f, nameBox.Y + 7f, 2, NameEditActive ? C64Palette.Yellow : C64Palette.White);
        _font.DrawTextRight(NameEditActive ? "[ENTER: DONE]" : "[CLICK TO RENAME]", nameBox.X + nameBox.Width - 10f, nameBox.Y + 11f, 1, C64Palette.Cyan);

        string displayCallsign = string.IsNullOrWhiteSpace(CustomCommanderName)
            ? (SelectedStartGender == CommanderGender.Female ? "NOVA" : "JASON")
            : CustomCommanderName;

        // Difficulty for the new commander (also on the SETTINGS screen)
        float diffY = screenH - 244f;
        _font.DrawText("DIFFICULTY:", cx - btnW * 0.5f, diffY + 9f, 2, C64Palette.Cyan);
        float dLabelW = _font.MeasureText("DIFFICULTY:", 2) + 12f;
        float dW = (btnW - dLabelW - 16f) / 3f;
        for (int d = 0; d < 3; d++)
        {
            var dv = (Difficulty)d;
            Rectangle db = new(cx - btnW * 0.5f + dLabelW + d * (dW + 8f), diffY, dW, 30f);
            bool sel = SelectedStartDifficulty == dv;
            bool dh = Raylib.CheckCollisionPointRec(mouse, db);
            Color dc = dv switch { Difficulty.Hard => C64Palette.LightRed, Difficulty.Normal => C64Palette.Yellow, _ => C64Palette.LightGreen };
            Raylib.DrawRectangleRec(db, sel ? new Color((byte)20, (byte)52, (byte)92, (byte)230) : (dh ? C64Palette.DarkGrey : C64Palette.PanelBg));
            Raylib.DrawRectangleLinesEx(db, sel ? 2f : 1.2f, sel ? dc : C64Palette.PanelEdge);
            _font.DrawTextCentered(DifficultyRules.Label(dv), db.X + db.Width * 0.5f, db.Y + 8f, 2, sel ? dc : C64Palette.LightGrey);
            if (clicked && dh && !sel)
            {
                SelectedStartDifficulty = dv;
                TitleDifficultyChanged = true;
            }
        }

        // Menu buttons: 0 = New Game, 1 = Load Commander, 2 = Ship & Station Viewer, 3 = Settings, 4 = Quit
        string[] items =
        [
            $"LAUNCH COMMANDER {displayCallsign}",
            "LOAD SAVED COMMANDER",
            "43-SHIP & STATION BLUEPRINT VIEWER",
            "SETTINGS",
            "EXIT TO DESKTOP"
        ];

        int chosen = -1;
        float btnH = 30f;
        float startY = screenH - 200f;
        for (int i = 0; i < items.Length; i++)
        {
            Rectangle r = new(cx - btnW * 0.5f, startY + i * 38f, btnW, btnH);
            bool hover = Raylib.CheckCollisionPointRec(mouse, r);
            Raylib.DrawRectangleRec(r, hover ? C64Palette.Blue : C64Palette.PanelBg);
            Raylib.DrawRectangleLinesEx(r, 2f, hover ? C64Palette.Yellow : C64Palette.LightBlue);
            _font.DrawTextCentered(items[i], cx, r.Y + 7, 2, hover ? C64Palette.Yellow : C64Palette.White);

            if (clicked && hover) chosen = i;
        }

        if (!NameEditActive && !justFinishedTyping && (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.Space)))
            chosen = 0;

        return chosen;
    }

    public void RenderDockedStationView(Rectangle vp, CommanderState cmd, StarSystem sys, GraphicsStyle style = GraphicsStyle.Realistic, Action? onOpenBar = null)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        if (_shaders?.IsReady == true && style != GraphicsStyle.Wireframe)
        {
            var profile = SpaceShaders.GetSystemVisualProfile(sys.Seed0, sys.Seed1, sys.Economy, sys.TechLevel, sys.Population, style);
            float yaw = _titleTime * 0.05f;
            Vector3 fwd = Vector3.Normalize(new Vector3(MathF.Sin(yaw), 0.08f, MathF.Cos(yaw)));
            Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, fwd));
            Vector3 up = Vector3.Cross(fwd, right);
            _shaders.DrawSkybox(vp, right, up, fwd, in profile, _titleTime, style);
        }
        float cx = vp.X + vp.Width * 0.5f;

        ShipType stType = SpaceWorld.GetStationTypeForSystem(sys);
        string stName = _blueprints[stType].Name.ToUpperInvariant();
        _font.DrawTextCentered($"DOCKED AT {sys.Name} - {stName}", cx, vp.Y + 24, 3, C64Palette.Yellow);
        _font.DrawTextCentered($"{sys.EconomyName.ToUpperInvariant()}  |  {sys.GovernmentName.ToUpperInvariant()}  |  TECH LEVEL {sys.DisplayTechLevel}", cx, vp.Y + 58, 2, C64Palette.Cyan);

        Rectangle shipBox = new(vp.X + vp.Width * 0.25f, vp.Y + 86, vp.Width * 0.50f, vp.Height - 205);
        SpaceWorld.RenderBlueprintPreview(_blueprints[ShipType.CobraMk3], shipBox, _titleTime * 0.65f, 0.28f, 300f, true, C64Palette.LightGreen, style, _shaders, _titleTime);

        // Prominent Cantina / Mission Board entrance button
        float barBtnW = MathF.Min(480f, vp.Width * 0.55f);
        Rectangle barBtn = new(cx - barBtnW * 0.5f, vp.Y + vp.Height - 114f, barBtnW, 32f);
        bool barHover = Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), barBtn);
        string barLabel = cmd.PendingEndingChoice
            ? "[B] RETURN TO CANTINA FOR FINAL ACT VII CHOICE!"
            : $"[B] VISIT {MissionEngine.GetBarName(sys, stType)} (CANTINA & MISSIONS)";
        Color bBorder = cmd.PendingEndingChoice ? C64Palette.Yellow : (barHover ? C64Palette.LightGreen : C64Palette.Cyan);
        Raylib.DrawRectangleRec(barBtn, barHover ? C64Palette.Blue : new Color((byte)14, (byte)28, (byte)52, (byte)225));
        Raylib.DrawRectangleLinesEx(barBtn, 2f, bBorder);
        _font.DrawTextCentered(barLabel, cx, barBtn.Y + 8f, barBtn.Width < _font.MeasureText(barLabel, 2) + 12 ? 1 : 2, bBorder);
        if (barHover && Raylib.IsMouseButtonPressed(MouseButton.Left))
            onOpenBar?.Invoke();

        _font.DrawTextCentered("COMMANDER " + cmd.Name + $" - STORY ACT {Math.Min(8, cmd.StoryAct)}/8 - DRIFTER MK III", cx, vp.Y + vp.Height - 72, 2, C64Palette.White);
        _font.DrawTextCentered("PRESS [F1]/[SPACE] LAUNCH  |  [B] CANTINA  |  [F2] MARKET  |  [F3] EQUIP  |  [F5] GALAXY", cx, vp.Y + vp.Height - 42, 2, C64Palette.Yellow);
    }

    public void RenderBarScreen(Rectangle vp, CommanderState cmd, StarSystem[] systems, SpaceWorld world, AudioSynth audio)
    {
        var cur = systems[cmd.CurrentSystemIndex];
        var stType = SpaceWorld.GetStationTypeForSystem(cur);

        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        Texture2D barTex = default;
        bool hasBarTex = _gallery != null && _gallery.TryGetBar(cur, stType, out barTex);
        if (hasBarTex)
        {
            AssetGallery.DrawBackgroundCover(barTex, vp, BarLookAroundMode ? (byte)20 : (byte)128);
        }

        float cx = vp.X + vp.Width * 0.5f;
        var bt = MissionEngine.GetBartenderInfo(cmd, cur, systems);

        if (!world.IsDocked) BarLookAroundMode = false;

        if (BarLookAroundMode && world.IsDocked)
        {
            float boxSide = MathF.Min(vp.Width - 60f, vp.Height - 86f);
            Rectangle showcase = new(cx - boxSide * 0.5f, vp.Y + 14f, boxSide, boxSide);
            if (hasBarTex) AssetGallery.DrawPortraitBezel(barTex, showcase, C64Palette.Yellow);
            Rectangle cap = new(vp.X + 40f, vp.Y + vp.Height - 44f, vp.Width - 80f, 30f);
            Raylib.DrawRectangleRec(cap, new Color((byte)6, (byte)10, (byte)20, (byte)225));
            Raylib.DrawRectangleLinesEx(cap, 1.5f, C64Palette.Yellow);
            _font.DrawTextCentered($"{bt.BarName} — {cur.Name} ({cur.Species.ToUpperInvariant()}) | [L / CLICK / ESC] BACK TO PATRONS", cx, cap.Y + 8f, 2, C64Palette.Yellow);

            if (Raylib.IsKeyPressed(KeyboardKey.L) || Raylib.IsKeyPressed(KeyboardKey.Escape) || Raylib.IsMouseButtonPressed(MouseButton.Left))
            {
                BarLookAroundMode = false;
                audio.PlayBeep(580f);
            }
            return;
        }

        string hdr = world.IsDocked
            ? $"{cur.Name} CANTINA — \"{bt.BarName}\""
            : $"IN-FLIGHT MISSION LOG ({cur.Name})";
        {
            // Keep the title clear of the [L] VIEW CANTINA button on the right
            float btnRoom = world.IsDocked ? _font.MeasureText("[L] VIEW CANTINA", 2) + 52f : 20f;
            float maxHdrW = (vp.Width * 0.5f - btnRoom) * 2f;
            int hdrScale = _font.MeasureText(hdr, 3) <= maxHdrW ? 3 : 2;
            _font.DrawTextCentered(hdr, cx, vp.Y + (hdrScale == 3 ? 12f : 16f), hdrScale, C64Palette.Yellow);
        }

        if (world.IsDocked && !cmd.PendingEndingChoice)
        {
            const string lookLbl = "[L] VIEW CANTINA";
            float lookW = _font.MeasureText(lookLbl, 2) + 24f;   // sized to its label so the text never spills out
            Rectangle lookBtn = new(vp.X + vp.Width - lookW - 14f, vp.Y + 10f, lookW, 28f);
            bool lHover = Raylib.CheckCollisionPointRec(Raylib.GetMousePosition(), lookBtn);
            Raylib.DrawRectangleRec(lookBtn, lHover ? C64Palette.Blue : new Color((byte)10, (byte)16, (byte)32, (byte)230));
            Raylib.DrawRectangleLinesEx(lookBtn, 1.5f, C64Palette.Cyan);
            _font.DrawTextCentered(lookLbl, lookBtn.X + lookBtn.Width * 0.5f, lookBtn.Y + 6f, 2, C64Palette.Cyan);
            if ((lHover && Raylib.IsMouseButtonPressed(MouseButton.Left)) || Raylib.IsKeyPressed(KeyboardKey.L))
            {
                BarLookAroundMode = true;
                audio.PlayBeep(720f);
                return;
            }
        }

        // Dramatic Act VII 3-Way Branching Ending Terminal
        if (cmd.PendingEndingChoice && world.IsDocked)
        {
            RenderEndingChoiceModal(vp, cmd, audio);
            return;
        }

        // Cache deterministic patron offers per visit/fluctuation/arc state
        string barStateSig = $"{cmd.Name}_{cmd.StoryAct}_{cmd.RomanceAct}_{cmd.MetaphysicalAct}_{cmd.DerelictAct}_{cmd.HeistAct}_{cmd.LeviathanAct}_{cmd.MissionsCompleted}_{cmd.RomancePartner}_{cmd.ActiveMissions.Count}_{cmd.PendingEndingChoice}_{cmd.JumpsMade}_{cmd.StandingTier}_{cmd.Status}_{cmd.HasFuelScoops}";
        if (world.IsDocked && (_cachedBarSysIdx != cur.Index || _cachedBarGalaxy != cmd.GalaxyNumber || _cachedBarFluct != cmd.MarketFluctuation || _cachedBarStateSig != barStateSig))
        {
            _cachedBarOffers = MissionEngine.GenerateBarOffers(cmd, cur, systems);
            _cachedBarSysIdx = cur.Index;
            _cachedBarGalaxy = cmd.GalaxyNumber;
            _cachedBarFluct = cmd.MarketFluctuation;
            _cachedBarStateSig = barStateSig;
        }

        float pad = 22f;
        float gap = 14f;
        float leftW = (vp.Width - pad * 2f - gap) * 0.37f;
        float rightW = (vp.Width - pad * 2f - gap) * 0.63f;
        Rectangle listRect = new(vp.X + pad, vp.Y + 48f, leftW, vp.Height - 84f);
        Rectangle detailRect = new(listRect.X + leftW + gap, listRect.Y, rightW, listRect.Height);

        Color panelBg = new((byte)8, (byte)12, (byte)24, (byte)215);
        Raylib.DrawRectangleRec(listRect, panelBg);
        Raylib.DrawRectangleLinesEx(listRect, 1.5f, C64Palette.PanelEdge);
        Raylib.DrawRectangleRec(detailRect, panelBg);
        Raylib.DrawRectangleLinesEx(detailRect, 1.5f, C64Palette.PanelEdge);

        // Build selectable list: [Bartender (if docked)] + [Patron Offers (if docked)] + [Active Missions]
        var items = new List<(bool isBartender, BarPatronOffer? offer, MissionInstance? active)>();
        if (world.IsDocked)
        {
            items.Add((true, null, null));
            foreach (var off in _cachedBarOffers)
                items.Add((false, off, null));
        }
        foreach (var act in cmd.ActiveMissions)
            items.Add((false, null, act));

        if (items.Count == 0)
        {
            _font.DrawTextCentered("NO ACTIVE MISSIONS — DOCK AT A STATION BAR [B]", cx, vp.Y + vp.Height * 0.45f, 2, C64Palette.Cyan);
            return;
        }

        if (BarSelectedIndex < 0 || BarSelectedIndex >= items.Count) BarSelectedIndex = 0;
        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);

        float rowH = 34f;
        int maxVisibleRows = Math.Max(4, (int)((listRect.Height - 44f) / rowH));

        if (Raylib.CheckCollisionPointRec(mouse, listRect))
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (MathF.Abs(wheel) > 0.01f)
                _barScrollOffset -= Math.Sign(wheel);
        }
        bool navMoved = false;
        if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.W))
        {
            BarSelectedIndex = (BarSelectedIndex - 1 + items.Count) % items.Count;
            navMoved = true;
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressed(KeyboardKey.S))
        {
            BarSelectedIndex = (BarSelectedIndex + 1) % items.Count;
            navMoved = true;
        }
        if (navMoved)
        {
            if (BarSelectedIndex < _barScrollOffset) _barScrollOffset = BarSelectedIndex;
            if (BarSelectedIndex >= _barScrollOffset + maxVisibleRows) _barScrollOffset = BarSelectedIndex - maxVisibleRows + 1;
        }
        int maxScroll = Math.Max(0, items.Count - maxVisibleRows);
        _barScrollOffset = Math.Clamp(_barScrollOffset, 0, maxScroll);

        // Left scrollable list rows
        float ly = listRect.Y + 10f;
        string listHdr = items.Count > maxVisibleRows
            ? (world.IsDocked ? $"PATRONS ({BarSelectedIndex + 1}/{items.Count}):" : $"ACTIVE ({BarSelectedIndex + 1}/{items.Count}):")
            : (world.IsDocked ? "PATRONS & ACTIVE LOG:" : "ACTIVE CONTRACTS:");
        _font.DrawText(listHdr, listRect.X + 10f, ly, 2, C64Palette.Cyan);
        ly += 26f;

        bool hasScrollbar = items.Count > maxVisibleRows;
        float rowW = listRect.Width - (hasScrollbar ? 24f : 16f);
        int endIdx = Math.Min(items.Count, _barScrollOffset + maxVisibleRows);
        for (int i = _barScrollOffset; i < endIdx; i++)
        {
            Rectangle row = new(listRect.X + 8f, ly, rowW, rowH - 4f);
            bool hover = Raylib.CheckCollisionPointRec(mouse, row);
            if (hover && click) BarSelectedIndex = i;
            bool sel = BarSelectedIndex == i;

            var item = items[i];
            Color accent = item.isBartender
                ? C64Palette.LightGreen
                : item.offer != null
                    ? (item.offer.IsLocked ? C64Palette.Grey : GetBarArcColor(item.offer.StoryArcId, item.offer.IsStory, item.offer.IsSpecial, readyToTurnIn: false))
                    : GetBarArcColor(item.active!.StoryArcId, item.active.IsStory, !string.IsNullOrEmpty(item.active.StoryArcId), item.active.IsReadyToTurnIn);

            Raylib.DrawRectangleRec(row, sel ? C64Palette.Blue : (hover ? C64Palette.DarkGrey : new Color((byte)12, (byte)18, (byte)32, (byte)200)));
            Raylib.DrawRectangleLinesEx(row, 1f, sel ? accent : C64Palette.PanelEdge);

            string rowTitle = item.isBartender
                ? $"BARTENDER: {bt.BartenderName}"
                : item.offer != null
                    ? (item.offer.IsLocked ? "[LOCKED] " + item.offer.Headline : item.offer.Headline)
                    : $"[ACTIVE] {item.active!.GetShortHudStatus(cur.Index)}";
            int maxChars = Math.Max(14, (int)((row.Width - 12f) / 8f));
            if (rowTitle.Length > maxChars) rowTitle = rowTitle[..maxChars];
            _font.DrawText(rowTitle, row.X + 6f, row.Y + 10f, 1, accent);
            ly += rowH;
        }
        if (hasScrollbar)
        {
            float trackX = listRect.X + listRect.Width - 10f;
            float trackY = listRect.Y + 36f;
            float trackH = Math.Max(40f, listRect.Height - 46f);
            Raylib.DrawRectangle((int)trackX, (int)trackY, 4, (int)trackH, C64Palette.DarkGrey);
            float thumbH = MathF.Max(18f, trackH * (maxVisibleRows / (float)items.Count));
            float thumbY = trackY + (maxScroll > 0 ? (_barScrollOffset / (float)maxScroll) * (trackH - thumbH) : 0f);
            Raylib.DrawRectangle((int)trackX, (int)thumbY, 4, (int)thumbH, C64Palette.Cyan);
        }

        // A conversation belongs to the row it was started on
        if (_barTalk != null && (_barTalkIndex != BarSelectedIndex || !world.IsDocked)) EndBarTalk();
        if (_barTalk != null && Raylib.IsKeyPressed(KeyboardKey.Escape)) EndBarTalk();

        // Right Briefing / Conversation Card
        var chosen = items[BarSelectedIndex];
        float rx = detailRect.X + 14f;
        float ry = detailRect.Y + 12f;
        float rw = detailRect.Width - 28f;

        if (chosen.isBartender)
        {
            // Dual showcases: Bartender race portrait + crisp Cantina interior preview
            float btSize = Math.Clamp(detailRect.Height * 0.36f, 110f, 176f);
            Rectangle btBox = new(rx, ry, btSize, btSize);
            Texture2D btTex = default;
            bool hasBtTex = _gallery != null && (_gallery.TryGetBartender(bt.PortraitKey, out btTex, bt.PortraitVariant)
                                                 || _gallery.TryGetRace(bt.BartenderSpecies, out btTex, bt.PortraitVariant));
            if (hasBtTex)
                AssetGallery.DrawPortraitBezel(btTex, btBox, C64Palette.LightGreen);
            else
                Raylib.DrawRectangleLinesEx(btBox, 1.5f, C64Palette.LightGreen);

            float previewSize = MathF.Min(172f, detailRect.Height * 0.38f);
            Rectangle barPrevBox = new(detailRect.X + detailRect.Width - previewSize - 14f, ry, previewSize, previewSize);
            if (hasBarTex)
            {
                AssetGallery.DrawPortraitBezel(barTex, barPrevBox, C64Palette.Cyan);
                Raylib.DrawRectangle((int)barPrevBox.X + 2, (int)(barPrevBox.Y + barPrevBox.Height - 18f), (int)barPrevBox.Width - 4, 16, new Color((byte)6, (byte)10, (byte)20, (byte)215));
                _font.DrawTextCentered("[CLICK / L] ZOOM BAR", barPrevBox.X + barPrevBox.Width * 0.5f, barPrevBox.Y + barPrevBox.Height - 14f, 1, C64Palette.Cyan);
                if (click && Raylib.CheckCollisionPointRec(mouse, barPrevBox))
                {
                    BarLookAroundMode = true;
                    audio.PlayBeep(720f);
                }
            }

            float btTextX = btBox.X + btSize + 12f;
            float btTextW = MathF.Max(150f, barPrevBox.X - btTextX - 10f);
            // Lines shrink to the small font when the larger one would run into the cantina preview
            void FitLine(string txt, float y, Color col)
            {
                int sc = _font.MeasureText(txt, 2) <= btTextW ? 2 : 1;
                _font.DrawText(txt, btTextX, y + (sc == 1 ? 4f : 0f), sc, col);
            }
            FitLine(bt.BartenderName.ToUpperInvariant(), ry + 4f, C64Palette.LightGreen);
            FitLine($"{bt.SpeciesLabel.ToUpperInvariant()} - {bt.Personality.ToUpperInvariant()}", ry + 28f, C64Palette.Cyan);
            string shiftTxt = bt.ShiftCount > 1 ? $"SHIFT {bt.ShiftIndex + 1}/{bt.ShiftCount} - " : "";
            float specialEnd = DrawWrappedText($"{shiftTxt}HOUSE SPECIAL: {bt.SignatureDrink.ToUpperInvariant()}", btTextX, ry + 54f, btTextW, 1, 12f, C64Palette.Yellow, false);
            string standTxt = cmd.NextStandingReputation > 0
                ? $"YOUR STANDING: {cmd.Standing.ToUpperInvariant()} (REP {cmd.Reputation}/{cmd.NextStandingReputation})"
                : $"YOUR STANDING: {cmd.Standing.ToUpperInvariant()} (REP {cmd.Reputation})";
            float standEnd = DrawWrappedText(standTxt, btTextX, MathF.Max(specialEnd + 6f, ry + 76f), btTextW, 1, 12f, C64Palette.LightGreen, false);
            bool talkingToKeeper = _barTalk != null && _barTalkFor == "bt";
            {
                string talkLbl = talkingToKeeper ? "[ESC] END TALK" : "[T] TALK";
                int tScale = _font.MeasureText(talkLbl, 2) + 20f <= btTextW ? 2 : 1;
                float tW = MathF.Min(btTextW, _font.MeasureText(talkLbl, tScale) + 20f);
                Rectangle talkBtn = new(btTextX, MathF.Max(standEnd + 6f, btBox.Y + btSize - 28f), tW, 26f);
                bool tHover = Raylib.CheckCollisionPointRec(mouse, talkBtn);
                Raylib.DrawRectangleRec(talkBtn, tHover ? C64Palette.Green : (talkingToKeeper ? C64Palette.Blue : C64Palette.Black));
                Raylib.DrawRectangleLinesEx(talkBtn, 1.5f, C64Palette.LightGreen);
                _font.DrawTextCentered(talkLbl, talkBtn.X + talkBtn.Width * 0.5f, talkBtn.Y + (tScale == 2 ? 5f : 9f), tScale, C64Palette.LightGreen);
                if ((tHover && click) || (!talkingToKeeper && Raylib.IsKeyPressed(KeyboardKey.T)))
                {
                    if (talkingToKeeper) EndBarTalk();
                    else
                    {
                        var ctx = new DialogueContext { Cmd = cmd, System = cur, Systems = systems };
                        StartBarTalk(new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, cur, systems, bt), ctx), "bt");
                    }
                    talkingToKeeper = _barTalk != null;
                    audio.PlayBeep(760f);
                }
            }
            ry += btSize + 10f;

            if (talkingToKeeper && _barTalk != null)
            {
                Rectangle talkArea = new(rx, MathF.Max(ry, barPrevBox.Y + barPrevBox.Height + 8f), rw, detailRect.Y + detailRect.Height - MathF.Max(ry, barPrevBox.Y + barPrevBox.Height + 8f) - 10f);
                DrawDialogue(talkArea, _barTalk, audio, C64Palette.LightGreen);
                PumpBarTalk(cmd, null, cur, audio);
            }
            else
            {

            // Below the portrait row the cantina preview may already be passed: use the full card width then
            float textWrapW = ry >= barPrevBox.Y + barPrevBox.Height ? rw : MathF.Max(220f, barPrevBox.X - rx - 14f);
            ry = DrawWrappedText(bt.Greeting, rx, ry, textWrapW, 2, 20f, C64Palette.White, false) + 6f;
            ry = DrawWrappedText($"{bt.Appearance} {bt.Backstory}", rx, ry, textWrapW, 1, 12f, C64Palette.LightGrey, false) + 10f;
            float rumorY = MathF.Max(ry, barPrevBox.Y + barPrevBox.Height + 10f);
            _font.DrawText("CANTINA RUMORS & INTEL:", rx, rumorY, 2, C64Palette.Cyan);
            ry = rumorY + 22f;
            // Long rumour sets drop to the small font so they never spill past the panel
            float rumorRoom = detailRect.Y + detailRect.Height - ry - (bt.CanEraseRecord ? 70f : 16f);
            float estLines2 = MathF.Ceiling(_font.MeasureText(bt.RumorText, 2) * 1.12f / MathF.Max(1f, rw));
            bool smallRumor = estLines2 * 20f > rumorRoom;
            ry = DrawWrappedText(bt.RumorText, rx, ry, rw, smallRumor ? 1 : 2, smallRumor ? 12f : 20f, C64Palette.LightGrey, false) + 12f;

            // Optional Bartender black-market services
            if (bt.CanEraseRecord)
            {
                Rectangle eBtn = new(rx, ry, MathF.Min(380f, rw), 30f);
                bool eHover = Raylib.CheckCollisionPointRec(mouse, eBtn);
                Raylib.DrawRectangleRec(eBtn, eHover ? C64Palette.Blue : C64Palette.Black);
                Raylib.DrawRectangleLinesEx(eBtn, 1.5f, C64Palette.Orange);
                _font.DrawTextCentered($"WIPE -{bt.EraseAmount} LEGAL SCORE ({MarketDatabase.FormatCredits(bt.EraseCostTenths)})", eBtn.X + eBtn.Width * 0.5f, eBtn.Y + 7f, 2, C64Palette.Orange);
                if (eHover && click)
                {
                    if (cmd.CashTenths >= bt.EraseCostTenths)
                    {
                        cmd.CashTenths -= bt.EraseCostTenths;
                        cmd.LegalScore = Math.Max(0, cmd.LegalScore - bt.EraseAmount);
                        SetBarFeedback($"CRIMINAL RECORD REDUCED -> {cmd.LegalStatusText.ToUpperInvariant()}!");
                        audio.PlayDockChime();
                    }
                    else
                    {
                        SetBarFeedback("NOT ENOUGH CREDITS FOR BRIBE!");
                        audio.PlayAlert();
                    }
                }
                ry += 38f;
            }
            if (bt.CanFlushTrumbles)
            {
                Rectangle fBtn = new(rx, ry, MathF.Min(380f, rw), 30f);
                bool fHover = Raylib.CheckCollisionPointRec(mouse, fBtn);
                Raylib.DrawRectangleRec(fBtn, fHover ? C64Palette.Blue : C64Palette.Black);
                Raylib.DrawRectangleLinesEx(fBtn, 1.5f, C64Palette.Yellow);
                _font.DrawTextCentered($"SHADY BIO-FLUSH TRUMBLES ({MarketDatabase.FormatCredits(bt.FlushCostTenths)})", fBtn.X + fBtn.Width * 0.5f, fBtn.Y + 7f, 2, C64Palette.Yellow);
                if (fHover && click)
                {
                    if (cmd.CashTenths >= bt.FlushCostTenths)
                    {
                        cmd.CashTenths -= bt.FlushCostTenths;
                        cmd.TrumbleCount = 0;
                        SetBarFeedback("HULL BIO-FLUSHED! ALL TRUMBLES REMOVED.");
                        audio.PlayDockChime();
                    }
                    else
                    {
                        SetBarFeedback("NOT ENOUGH CREDITS!");
                        audio.PlayAlert();
                    }
                }
            }
            }
        }
        else if (chosen.offer != null)
        {
            var off = chosen.offer;
            Color offCol = off.IsLocked ? C64Palette.Grey : GetBarArcColor(off.StoryArcId, off.IsStory, off.IsSpecial, readyToTurnIn: false);
            Rectangle patronBox = new(rx, ry, 88f, 88f);
            Rectangle artBox = new(detailRect.X + detailRect.Width - 154f, ry, 140f, 140f);
            int artVariant = AssetGallery.ResolveMissionVariantIndex(off.OfferId);
            if (_gallery != null && _gallery.TryGetRace(off.PatronSpecies, out Texture2D pTex, off.PatronName.Length))
                AssetGallery.DrawPortraitBezel(pTex, patronBox, offCol);
            if (_gallery != null && _gallery.TryGetMission(off.ArtKey, out Texture2D artTex, artVariant))
                AssetGallery.DrawPortraitBezel(artTex, artBox, offCol);

            float tx = patronBox.X + patronBox.Width + 12f;
            float headW = MathF.Max(140f, artBox.X - tx - 10f);
            float tyHead = DrawWrappedText(off.Headline, tx, ry + 2f, headW, 2, 20f, offCol, false);
            _font.DrawText($"FROM: {off.PatronName.ToUpperInvariant()} ({off.PatronSpecies.ToUpperInvariant()})", tx, tyHead + 2f, 1, C64Palette.LightGrey);
            _font.DrawText(off.SummaryTag, tx, tyHead + 18f, 2, C64Palette.LightGreen);
            float infoY = tyHead + 42f;
            if (off.MissionTemplate != null && off.MissionTemplate.QuestCargoTonnes > 0)
            {
                _font.DrawText($"LOCKED CARGO: {off.MissionTemplate.QuestCargoTonnes}T {off.MissionTemplate.QuestCargoLabel.ToUpperInvariant()}", tx, infoY, 1, C64Palette.Orange);
                infoY += 14f;
            }
            if (off.MissionTemplate != null && MissionEngine.IsProceduralContract(off.MissionTemplate))
            {
                var mt = off.MissionTemplate;
                int hostiles = MissionEngine.HostileCount(mt);
                Color riskCol = hostiles == 0 ? C64Palette.LightGreen : (hostiles + mt.Tier >= 7 ? C64Palette.LightRed : C64Palette.Yellow);
                _font.DrawText(MissionEngine.ContractRiskLine(mt), tx, infoY, 1, riskCol);
                if (mt.RemainingSeconds.HasValue)
                    _font.DrawText($"TIME LIMIT: {(int)mt.RemainingSeconds.Value / 60} MIN (FLIGHT TIME ONLY)", tx, infoY + 14f, 1, C64Palette.Orange);
                else if (mt.RewardLegalPenalty > 0)
                    _font.DrawText($"ILLEGAL: +{mt.RewardLegalPenalty} LEGAL RECORD ON COMPLETION", tx, infoY + 14f, 1, C64Palette.LightRed);
            }

            ry = MathF.Max(ry + 148f, MathF.Max(patronBox.Y + 98f, tyHead + 60f));
            bool scene = MissionEngine.HasStoryScene(off);
            if (scene && _barTalk != null && _barTalkFor == off.OfferId)
            {
                Rectangle sceneArea = new(rx, ry, rw, detailRect.Y + detailRect.Height - ry - 10f);
                DrawDialogue(sceneArea, _barTalk, audio, offCol);
                PumpBarTalk(cmd, off, cur, audio);
                goto barFooter;
            }
            ry = DrawWrappedText(off.DetailText, rx, ry, rw, 2, 20f, off.IsLocked ? C64Palette.LightGrey : C64Palette.White, false) + 14f;
            if (off.IsLocked)
            {
                _font.DrawText("NOT AVAILABLE YET:", rx, ry, 2, C64Palette.Orange);
                ry = DrawWrappedText(off.LockReason, rx, ry + 22f, rw, 2, 20f, C64Palette.Orange, false) + 14f;
            }

            string accTxt = off.IsLocked ? "LOCKED" : off.IsTrumbleOffer ? "[ENTER] BUY TRUMBLE (30 CR)"
                : scene ? $"[ENTER] TALK TO {off.PatronName.ToUpperInvariant()}" : "[ENTER] ACCEPT CONTRACT";
            float accW = MathF.Min(rw, MathF.Max(260f, _font.MeasureText(accTxt, 2) + 32f));
            Rectangle accBtn = new(rx, detailRect.Y + detailRect.Height - 44f, accW, 32f);
            bool aHover = Raylib.CheckCollisionPointRec(mouse, accBtn);
            Raylib.DrawRectangleRec(accBtn, aHover ? C64Palette.Green : C64Palette.Blue);
            Raylib.DrawRectangleLinesEx(accBtn, 2f, C64Palette.Yellow);
            _font.DrawTextCentered(accTxt, accBtn.X + accBtn.Width * 0.5f, accBtn.Y + 8f, 2, C64Palette.Yellow);
            if ((aHover && click) || Raylib.IsKeyPressed(KeyboardKey.Enter))
            {
                if (scene)
                {
                    var ctx = new DialogueContext { Cmd = cmd, System = cur, Systems = systems };
                    StartBarTalk(new DialogueSession(MissionEngine.BuildStoryScene(cmd, off), ctx), off.OfferId);
                    audio.PlayBeep(760f);
                }
                else
                    AcceptBarOffer(cmd, off, cur, audio);
            }

            if (off.StoryArcId == "ROMANCE" && off.ArcChapter == 1)
            {
                string nextName = MissionEngine.ResolvePartnerName(cmd).StartsWith("JULIAN", StringComparison.OrdinalIgnoreCase)
                    ? "MEET LYRA"
                    : "MEET JULIAN";
                Rectangle swapBtn = new(accBtn.X + accBtn.Width + 14f, accBtn.Y, 170f, 32f);
                bool sHover = Raylib.CheckCollisionPointRec(mouse, swapBtn);
                Raylib.DrawRectangleRec(swapBtn, sHover ? C64Palette.Purple : C64Palette.Black);
                Raylib.DrawRectangleLinesEx(swapBtn, 1.5f, offCol);
                _font.DrawTextCentered(nextName, swapBtn.X + swapBtn.Width * 0.5f, swapBtn.Y + 8f, 2, offCol);
                if (sHover && click)
                {
                    MissionEngine.ToggleRomancePartner(cmd);
                    SetBarFeedback($"PARTNER SET: CAPT. {MissionEngine.ResolvePartnerName(cmd)}");
                    audio.PlayBeep(720f);
                }
            }
        }
        else if (chosen.active != null)
        {
            var m = chosen.active;
            Color mCol = GetBarArcColor(m.StoryArcId, m.IsStory, !string.IsNullOrEmpty(m.StoryArcId), m.IsReadyToTurnIn);
            Rectangle artBox = new(detailRect.X + detailRect.Width - 154f, ry, 140f, 140f);
            int mArtVariant = AssetGallery.ResolveMissionVariantIndex(m.MissionId);
            if (_gallery != null && _gallery.TryGetMission(m.MissionArtKey, out Texture2D artTex, mArtVariant))
                AssetGallery.DrawPortraitBezel(artTex, artBox, mCol);

            float mw = rw - 152f;
            float titleEndY = DrawWrappedText(m.Title, rx, ry + 2f, mw, 2, 20f, mCol, false);
            _font.DrawText($"STATUS: {m.GetShortHudStatus(cur.Index)}", rx, titleEndY + 4f, 2, m.IsReadyToTurnIn ? C64Palette.LightGreen : C64Palette.White);
            _font.DrawText($"REWARD: {MarketDatabase.FormatCredits(m.RewardCreditsTenths)}", rx, titleEndY + 28f, 2, C64Palette.Yellow);
            ry = MathF.Max(ry + 150f, titleEndY + 56f);
            string body = m.IsReadyToTurnIn ? m.SuccessText : m.BriefingText;
            DrawWrappedText(body, rx, ry, rw, 2, 20f, C64Palette.LightGrey, false);

            if (!m.IsStory)
            {
                Rectangle abBtn = new(rx, detailRect.Y + detailRect.Height - 44f, 220f, 32f);
                bool abHover = Raylib.CheckCollisionPointRec(mouse, abBtn);
                Raylib.DrawRectangleRec(abBtn, abHover ? C64Palette.Red : C64Palette.Black);
                Raylib.DrawRectangleLinesEx(abBtn, 1.5f, C64Palette.LightRed);
                _font.DrawTextCentered("ABANDON CONTRACT", abBtn.X + abBtn.Width * 0.5f, abBtn.Y + 8f, 2, C64Palette.LightRed);
                if (abHover && click)
                {
                    MissionEngine.AbandonMission(cmd, m.MissionId, out string abMsg);
                    SetBarFeedback(abMsg);
                    audio.PlayAlert();
                }
            }
        }

        barFooter:
        string footer = !string.IsNullOrEmpty(_barFeedback)
            ? _barFeedback
            : $"CARGO FREE: {cmd.FreeCargoTonnes}T   |   MISSIONS COMPLETED: {cmd.MissionsCompleted}   |   [F1] RETURN TO BAY";
        _font.DrawTextCentered(footer, cx, vp.Y + vp.Height - 24f, 2, !string.IsNullOrEmpty(_barFeedback) ? C64Palette.LightGreen : C64Palette.LightGrey);
    }

    private static Color GetBarArcColor(string storyArcId, bool isStory, bool isSpecial, bool readyToTurnIn)
    {
        if (readyToTurnIn) return C64Palette.LightGreen;
        if (isStory || storyArcId == "MAIN") return C64Palette.Yellow;
        return storyArcId switch
        {
            "ROMANCE" => new Color((byte)255, (byte)130, (byte)185, (byte)255),
            "METAPHYSICAL" => new Color((byte)195, (byte)145, (byte)255, (byte)255),
            "DERELICT" => new Color((byte)255, (byte)125, (byte)75, (byte)255),
            "HEIST" => C64Palette.Orange,
            "LEVIATHAN" => new Color((byte)90, (byte)245, (byte)195, (byte)255),
            _ => isSpecial ? C64Palette.Cyan : C64Palette.White
        };
    }

    private void SetBarFeedback(string msg)
    {
        _barFeedback = msg;
        _barFeedbackTimer = 3.5f;
    }

    private void RenderEndingChoiceModal(Rectangle vp, CommanderState cmd, AudioSynth audio)
    {
        float cx = vp.X + vp.Width * 0.5f;
        _font.DrawTextCentered("FINAL CHOICE: THE WITCHSPACE SEED NEXUS", cx, vp.Y + 50f, 2, C64Palette.Cyan);
        _font.DrawTextCentered("The Cloaked Lynx is destroyed. Your Drifter's Origin Key awaits command:", cx, vp.Y + 74f, 2, C64Palette.White);

        float pad = 28f;
        float gap = 16f;
        float colW = (vp.Width - pad * 2f - gap * 2f) / 3f;
        float y = vp.Y + 112f;
        float h = vp.Height - 148f;

        (string key, string title, string artKey, string desc, string bonus, Color col)[] choices =
        [
            ("BRIDGE", "A: THE BRIDGE", "story_ending_bridge", "Resonate your Origin Key with the Wardens to seal Witchspace peacefully between Humans & Kryll.", "+20,000 Cr + NAVAL UNIT", C64Palette.LightGreen),
            ("PURGE", "B: THE PURGE", "story_ending_purge", "Detonate GalCop's Mycoid warhead, shattering hostile Reaper swarms across the Eight Galaxies.", "+25,000 Cr + CLEAN PARDON", C64Palette.Cyan),
            ("SYNDICATE", "C: VOID BARON", "story_ending_syndicate", "Seize the Nexus telemetry & auction Witchspace keys to Anarchy Warlords as a galactic legend.", "+40,000 Cr FORTUNE", C64Palette.Yellow)
        ];

        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        for (int i = 0; i < choices.Length; i++)
        {
            var ch = choices[i];
            Rectangle box = new(vp.X + pad + i * (colW + gap), y, colW, h);
            bool hover = Raylib.CheckCollisionPointRec(mouse, box);
            Raylib.DrawRectangleRec(box, hover ? new Color((byte)18, (byte)36, (byte)64, (byte)235) : new Color((byte)8, (byte)12, (byte)22, (byte)220));
            Raylib.DrawRectangleLinesEx(box, 2f, ch.col);

            _font.DrawTextCentered(ch.title, box.X + box.Width * 0.5f, box.Y + 12f, 2, ch.col);
            float imgSz = MathF.Min(116f, box.Height * 0.34f);
            Rectangle endImgBox = new(box.X + (box.Width - imgSz) * 0.5f, box.Y + 36f, imgSz, imgSz);
            if (_gallery != null && _gallery.TryGetMission(ch.artKey, out Texture2D endTex))
                AssetGallery.DrawPortraitBezel(endTex, endImgBox, ch.col);
            DrawWrappedText(ch.desc, box.X + 14f, endImgBox.Y + imgSz + 10f, box.Width - 28f, 2, 18f, C64Palette.White, false);
            _font.DrawTextCentered(ch.bonus, box.X + box.Width * 0.5f, box.Y + box.Height - 58f, 2, ch.col);

            Rectangle btn = new(box.X + 18f, box.Y + box.Height - 36f, box.Width - 36f, 28f);
            Raylib.DrawRectangleRec(btn, hover ? ch.col : C64Palette.Black);
            Raylib.DrawRectangleLinesEx(btn, 1.5f, ch.col);
            _font.DrawTextCentered("SELECT ENDING", btn.X + btn.Width * 0.5f, btn.Y + 6f, 2, hover ? C64Palette.Black : ch.col);

            if (click && hover)
            {
                MissionEngine.ApplyEndingChoice(cmd, ch.key, out string endMsg, out MissionCompletionRecord endRec);
                _completionQueue.Enqueue(endRec);
                SetBarFeedback(endMsg);
                audio.PlayDockChime();
                break;
            }
        }
    }

    public void RenderMarketScreen(Rectangle vp, CommanderState cmd, StarSystem sys, MarketEntry[] market, AudioSynth audio)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        if (_gallery != null && _gallery.TryGetBackground(AssetGallery.ResolveMarketBackgroundKey(sys), out Texture2D bg))
        {
            AssetGallery.DrawBackgroundCover(bg, vp, 185);
        }

        float cx = vp.X + vp.Width * 0.5f;
        float pad = 26f;
        float gap = 18f;
        float tableW = (vp.Width - pad * 2f - gap) * 0.72f;
        float sideW = (vp.Width - pad * 2f - gap) * 0.28f;
        Rectangle tableRect = new(vp.X + pad, vp.Y + 74f, tableW, vp.Height - 108f);
        Rectangle sideRect = new(tableRect.X + tableW + gap, tableRect.Y, sideW, tableRect.Height);

        _font.DrawTextCentered($"{sys.Name} COMMODITY MARKET", cx, vp.Y + 14, 3, C64Palette.Yellow);
        string sub = $"CASH: {MarketDatabase.FormatCredits(cmd.CashTenths)}   CARGO SPACE: {cmd.UsedCargoTonnes}/{cmd.CargoCapacityTonnes}t   {(cmd.HasLargeCargoBay ? "[LARGE BAY]" : "")}";
        _font.DrawTextCentered(sub, cx, vp.Y + 46, 2, C64Palette.Cyan);

        // Left commodity table panel
        Color panelBg = new((byte)8, (byte)12, (byte)22, (byte)195);
        Raylib.DrawRectangleRec(tableRect, panelBg);
        Raylib.DrawRectangleLinesEx(tableRect, 1.5f, C64Palette.PanelEdge);

        float x0 = tableRect.X + 10f;
        float w = tableRect.Width - 20f;
        float headerY = tableRect.Y + 8f;
        float rowH = Math.Clamp((tableRect.Height - 36f) / 17f, 16f, 26f);
        float iconSize = MathF.Max(14f, rowH - 3f);
        float nameX = x0 + 4f + iconSize + 8f;

        _font.DrawText("COMMODITY", nameX, headerY, 2, C64Palette.LightGrey);
        _font.DrawText("UNIT", x0 + w * 0.38f, headerY, 2, C64Palette.LightGrey);
        _font.DrawText("PRICE", x0 + w * 0.50f, headerY, 2, C64Palette.LightGrey);
        _font.DrawText("AVAIL", x0 + w * 0.67f, headerY, 2, C64Palette.LightGrey);
        _font.DrawText("IN HOLD", x0 + w * 0.82f, headerY, 2, C64Palette.LightGrey);

        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool rightClick = Raylib.IsMouseButtonPressed(MouseButton.Right);

        for (int i = 0; i < market.Length; i++)
        {
            float ry = headerY + 24 + i * rowH;
            Rectangle rowRect = new(x0, ry - 2, w, rowH);
            bool hover = Raylib.CheckCollisionPointRec(mouse, rowRect);
            if (hover) MarketSelectedIndex = i;

            bool sel = MarketSelectedIndex == i;
            if (sel) Raylib.DrawRectangleRec(rowRect, C64Palette.Blue);

            var entry = market[i];
            int held = cmd.CargoHold[i];
            Color rowCol = sel ? C64Palette.Yellow : C64Palette.White;

            Rectangle iconBox = new(x0 + 4f, ry + (rowH - 4f - iconSize) * 0.5f, iconSize, iconSize);
            if (_gallery != null && _gallery.TryGetGood(entry.Spec.Id, out Texture2D goodTex))
            {
                AssetGallery.DrawIconThumb(goodTex, iconBox, sel ? C64Palette.Yellow : C64Palette.PanelEdge);
            }
            else
            {
                Raylib.DrawRectangleRec(iconBox, C64Palette.Black);
                Raylib.DrawRectangleLinesEx(iconBox, 1f, C64Palette.PanelEdge);
            }

            _font.DrawText(entry.Spec.Name, nameX, ry + 2, 2, rowCol);
            _font.DrawText(entry.Spec.UnitSuffix, x0 + w * 0.38f, ry + 2, 2, C64Palette.Cyan);
            _font.DrawText(MarketDatabase.FormatCredits(entry.PriceTenths), x0 + w * 0.50f, ry + 2, 2, rowCol);
            _font.DrawText($"{entry.Available}{entry.Spec.UnitSuffix}", x0 + w * 0.67f, ry + 2, 2, entry.Available > 0 ? C64Palette.LightGreen : C64Palette.Grey);
            _font.DrawText($"{held}{entry.Spec.UnitSuffix}", x0 + w * 0.82f, ry + 2, 2, held > 0 ? C64Palette.Yellow : C64Palette.DarkGrey);

            if (sel && hover && click) TryBuyCargo(cmd, market, i, audio);
            if (sel && hover && rightClick) TrySellCargo(cmd, market, i, audio);
        }

        // Right trader, selected good preview & planetary panel
        Raylib.DrawRectangleRec(sideRect, panelBg);
        Raylib.DrawRectangleLinesEx(sideRect, 1.5f, C64Palette.PanelEdge);
        float sideCx = sideRect.X + sideRect.Width * 0.5f;
        float sy = sideRect.Y + 8f;
        _font.DrawTextCentered("LOCAL TRADER", sideCx, sy, 2, C64Palette.Cyan);
        sy += 20f;

        float portraitSize = MathF.Min(sideRect.Width - 28f, MathF.Min(140f, sideRect.Height * 0.34f));
        Rectangle portraitBox = new(sideCx - portraitSize * 0.5f, sy, portraitSize, portraitSize);
        if (_gallery != null && _gallery.TryGetRace(sys, out Texture2D raceTex))
        {
            AssetGallery.DrawPortraitBezel(raceTex, portraitBox, C64Palette.LightBlue);
        }
        else
        {
            Raylib.DrawRectangleRec(portraitBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(portraitBox, 1.5f, C64Palette.PanelEdge);
        }
        sy += portraitSize + 6f;
        sy = DrawWrappedText(sys.Species.ToUpperInvariant(), sideCx, sy, sideRect.Width - 18f, 2, 19f, C64Palette.Yellow, centered: true);
        sy += 6f;

        // Selected good preview strip
        var selGood = market[MarketSelectedIndex];
        Rectangle goodStrip = new(sideRect.X + 10f, sy, sideRect.Width - 20f, 56f);
        Raylib.DrawRectangleRec(goodStrip, new Color((byte)4, (byte)8, (byte)16, (byte)220));
        Raylib.DrawRectangleLinesEx(goodStrip, 1f, C64Palette.LightBlue);
        Rectangle selIconBox = new(goodStrip.X + 4f, goodStrip.Y + 4f, 48f, 48f);
        if (_gallery != null && _gallery.TryGetGood(selGood.Spec.Id, out Texture2D selGoodTex))
        {
            AssetGallery.DrawIconThumb(selGoodTex, selIconBox, C64Palette.Yellow);
        }
        else
        {
            Raylib.DrawRectangleRec(selIconBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(selIconBox, 1f, C64Palette.PanelEdge);
        }
        float sgTextX = selIconBox.X + selIconBox.Width + 8f;
        _font.DrawText(selGood.Spec.Name.ToUpperInvariant(), sgTextX, goodStrip.Y + 6f, 2, C64Palette.Yellow);
        _font.DrawText($"{MarketDatabase.FormatCredits(selGood.PriceTenths)}  AVAIL {selGood.Available}{selGood.Spec.UnitSuffix}", sgTextX, goodStrip.Y + 28f, 2, C64Palette.Cyan);
        sy += 64f;

        float thumbW = sideRect.Width - 24f;
        float thumbH = MathF.Min(64f, sideRect.Y + sideRect.Height - sy - 64f);
        if (thumbH >= 38f)
        {
            Rectangle biomeBox = new(sideRect.X + 12f, sy, thumbW, thumbH);
            if (_gallery != null && _gallery.TryGetBiomeBackground(sys, out Texture2D biomeTex))
            {
                AssetGallery.DrawBackgroundCover(biomeTex, biomeBox, 35);
            }
            else
            {
                Raylib.DrawRectangleRec(biomeBox, C64Palette.Black);
            }
            Raylib.DrawRectangleLinesEx(biomeBox, 1.5f, C64Palette.PanelEdge);
            sy += thumbH + 6f;
        }

        _font.DrawText(sys.EconomyName.ToUpperInvariant(), sideRect.X + 12f, sy, 2, C64Palette.White);
        _font.DrawText(sys.GovernmentName.ToUpperInvariant(), sideRect.X + 12f, sy + 18f, 2, C64Palette.LightGrey);
        _font.DrawText($"TECH LEVEL {sys.DisplayTechLevel}", sideRect.X + 12f, sy + 36f, 2, C64Palette.LightGreen);

        if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.W))
            MarketSelectedIndex = (MarketSelectedIndex + market.Length - 1) % market.Length;
        if (Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressed(KeyboardKey.S))
            MarketSelectedIndex = (MarketSelectedIndex + 1) % market.Length;
        if (Raylib.IsKeyPressed(KeyboardKey.Right) || Raylib.IsKeyPressed(KeyboardKey.Equal) || Raylib.IsKeyPressed(KeyboardKey.Enter))
            TryBuyCargo(cmd, market, MarketSelectedIndex, audio);
        if (Raylib.IsKeyPressed(KeyboardKey.Left) || Raylib.IsKeyPressed(KeyboardKey.Minus))
            TrySellCargo(cmd, market, MarketSelectedIndex, audio);

        _font.DrawTextCentered("[UP/DOWN] SELECT   [RIGHT / + / LEFT-CLICK] BUY   [LEFT / - / RIGHT-CLICK] SELL", cx, vp.Y + vp.Height - 24, 2, C64Palette.LightGrey);
    }

    private static void TryBuyCargo(CommanderState cmd, MarketEntry[] market, int idx, AudioSynth audio)
    {
        var entry = market[idx];
        if (entry.Available <= 0) { audio.PlayAlert(); return; }
        if (cmd.CashTenths < entry.PriceTenths) { audio.PlayAlert(); return; }
        if (entry.Spec.Unit == CargoUnit.Tonnes && cmd.FreeCargoTonnes <= 0) { audio.PlayAlert(); return; }

        cmd.CashTenths -= entry.PriceTenths;
        cmd.CargoHold[idx]++;
        market[idx] = entry with { Available = entry.Available - 1 };
        audio.PlayBeep(740f);
    }

    private static void TrySellCargo(CommanderState cmd, MarketEntry[] market, int idx, AudioSynth audio)
    {
        if (cmd.CargoHold[idx] <= 0) { audio.PlayAlert(); return; }
        var entry = market[idx];
        cmd.CargoHold[idx]--;
        cmd.CashTenths += entry.PriceTenths;
        market[idx] = entry with { Available = entry.Available + 1 };
        audio.PlayBeep(580f);
    }

    public void RenderEquipScreen(Rectangle vp, CommanderState cmd, StarSystem sys, bool isDocked, AudioSynth audio)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        if (_gallery != null && _gallery.TryGetBackground(AssetGallery.ResolveEquipBackgroundKey(sys), out Texture2D bg))
        {
            AssetGallery.DrawBackgroundCover(bg, vp, 180);
        }

        float cx = vp.X + vp.Width * 0.5f;

        _font.DrawTextCentered("EQUIP SHIP", cx, vp.Y + 14, 3, C64Palette.Yellow);
        string hdr = $"CASH: {MarketDatabase.FormatCredits(cmd.CashTenths)}   TECH LEVEL: {sys.DisplayTechLevel}   MOUNT: {SelectedLaserMount.ToString().ToUpperInvariant()} [1-4]";
        _font.DrawTextCentered(hdr, cx, vp.Y + 46, 2, C64Palette.Cyan);

        if (!isDocked)
        {
            Rectangle warnBox = new(cx - 380f, vp.Y + vp.Height * 0.41f, 760f, 52f);
            Raylib.DrawRectangleRec(warnBox, new Color((byte)8, (byte)12, (byte)22, (byte)205));
            Raylib.DrawRectangleLinesEx(warnBox, 1.5f, C64Palette.LightRed);
            _font.DrawTextCentered("MUST BE DOCKED AT A STATION TO PURCHASE EQUIPMENT", cx, warnBox.Y + 18f, 2, C64Palette.LightRed);
            return;
        }

        float pad = 26f;
        float gap = 18f;
        float tableW = (vp.Width - pad * 2f - gap) * 0.72f;
        float sideW = (vp.Width - pad * 2f - gap) * 0.28f;
        Rectangle tableRect = new(vp.X + pad, vp.Y + 74f, tableW, vp.Height - 108f);
        Rectangle sideRect = new(tableRect.X + tableW + gap, tableRect.Y, sideW, tableRect.Height);

        Color panelBg = new((byte)8, (byte)12, (byte)22, (byte)195);
        Raylib.DrawRectangleRec(tableRect, panelBg);
        Raylib.DrawRectangleLinesEx(tableRect, 1.5f, C64Palette.PanelEdge);

        float x0 = tableRect.X + 10f;
        float w = tableRect.Width - 20f;
        var items = MarketDatabase.Equipment;
        float rowH = Math.Clamp((tableRect.Height - 18f) / items.Length, 18f, 28f);
        float iconSize = MathF.Max(16f, rowH - 3f);
        float nameX = x0 + 4f + iconSize + 8f;
        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);

        for (int i = 0; i < items.Length; i++)
        {
            var eq = items[i];
            float ry = tableRect.Y + 10f + i * rowH;
            Rectangle rowRect = new(x0, ry - 2, w, rowH);
            bool hover = Raylib.CheckCollisionPointRec(mouse, rowRect);
            if (hover) EquipSelectedIndex = i;

            bool sel = EquipSelectedIndex == i;
            if (sel) Raylib.DrawRectangleRec(rowRect, C64Palette.Blue);

            bool available = sys.DisplayTechLevel >= eq.MinTechLevel;
            bool owned = IsEquipmentOwned(cmd, eq);
            string priceStr = eq.Id == EquipmentId.Fuel
                ? $"{MarketDatabase.FormatCredits((cmd.MaxFuelTenths - cmd.FuelTenths) * 2)} (FULL)"
                : MarketDatabase.FormatCredits(eq.PriceTenths);

            Rectangle iconBox = new(x0 + 4f, ry + (rowH - 4f - iconSize) * 0.5f, iconSize, iconSize);
            if (_gallery != null && _gallery.TryGetEquip(eq.Id, out Texture2D equipTex))
            {
                AssetGallery.DrawIconThumb(equipTex, iconBox, sel ? C64Palette.Yellow : C64Palette.PanelEdge);
            }
            else
            {
                Raylib.DrawRectangleRec(iconBox, C64Palette.Black);
                Raylib.DrawRectangleLinesEx(iconBox, 1f, C64Palette.PanelEdge);
            }

            Color c = !available ? C64Palette.DarkGrey : (owned ? C64Palette.LightGreen : (sel ? C64Palette.Yellow : C64Palette.White));
            _font.DrawText(eq.Name, nameX, ry + 3, 2, c);
            _font.DrawText($"TL {eq.MinTechLevel}", x0 + w * 0.48f, ry + 3, 2, C64Palette.Grey);
            _font.DrawText(priceStr, x0 + w * 0.58f, ry + 3, 2, c);
            _font.DrawText(owned ? "FITTED" : (available ? "BUY" : "UNAVAIL"), x0 + w * 0.85f, ry + 3, 2, owned ? C64Palette.LightGreen : c);

            if (sel && hover && click) TryBuyEquipment(cmd, sys, eq, audio);
        }

        // Right Cobra Mk III outfitting bay & selected item panel
        Raylib.DrawRectangleRec(sideRect, panelBg);
        Raylib.DrawRectangleLinesEx(sideRect, 1.5f, C64Palette.PanelEdge);
        float sideCx = sideRect.X + sideRect.Width * 0.5f;
        float sy = sideRect.Y + 8f;
        ShipType stType = SpaceWorld.GetStationTypeForSystem(sys);
        string bayLabel = $"{_blueprints[stType].Name.ToUpperInvariant()} BAY";
        _font.DrawTextCentered(bayLabel, sideCx, sy, 2, C64Palette.Cyan);
        sy += 22f;

        float previewSize = MathF.Min(sideRect.Width - 28f, MathF.Min(150f, sideRect.Height * 0.34f));
        Rectangle shipBox = new(sideCx - previewSize * 0.5f, sy, previewSize, previewSize);
        Raylib.DrawRectangleRec(shipBox, new Color((byte)4, (byte)7, (byte)14, (byte)220));
        Raylib.DrawRectangleLinesEx(shipBox, 1.5f, C64Palette.LightBlue);
        SpaceWorld.RenderBlueprintPreview(_blueprints[ShipType.CobraMk3], shipBox, _titleTime * 0.65f, 0.25f, 280f, true, C64Palette.LightGreen, GraphicsStyle.Realistic, _shaders, _titleTime);
        sy += previewSize + 8f;

        // Selected equipment preview strip
        var selEq = items[EquipSelectedIndex];
        bool selAvail = sys.DisplayTechLevel >= selEq.MinTechLevel;
        bool selOwned = IsEquipmentOwned(cmd, selEq);
        string selPrice = selEq.Id == EquipmentId.Fuel
            ? $"{MarketDatabase.FormatCredits((cmd.MaxFuelTenths - cmd.FuelTenths) * 2)}"
            : MarketDatabase.FormatCredits(selEq.PriceTenths);
        Rectangle eqStrip = new(sideRect.X + 10f, sy, sideRect.Width - 20f, 56f);
        Raylib.DrawRectangleRec(eqStrip, new Color((byte)4, (byte)8, (byte)16, (byte)220));
        Raylib.DrawRectangleLinesEx(eqStrip, 1f, C64Palette.LightBlue);
        Rectangle selEqBox = new(eqStrip.X + 4f, eqStrip.Y + 4f, 48f, 48f);
        if (_gallery != null && _gallery.TryGetEquip(selEq.Id, out Texture2D selEqTex))
        {
            AssetGallery.DrawIconThumb(selEqTex, selEqBox, C64Palette.Yellow);
        }
        else
        {
            Raylib.DrawRectangleRec(selEqBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(selEqBox, 1f, C64Palette.PanelEdge);
        }
        float eqTextX = selEqBox.X + selEqBox.Width + 8f;
        _font.DrawText(selEq.Name.ToUpperInvariant(), eqTextX, eqStrip.Y + 6f, 2, C64Palette.Yellow);
        string eqSub = $"TL {selEq.MinTechLevel}  {(selOwned ? "FITTED" : (selAvail ? selPrice : "UNAVAIL"))}";
        _font.DrawText(eqSub, eqTextX, eqStrip.Y + 28f, 2, selOwned ? C64Palette.LightGreen : (selAvail ? C64Palette.Cyan : C64Palette.Grey));
        sy += 64f;

        _font.DrawText($"TECH LEVEL: {sys.DisplayTechLevel}", sideRect.X + 12f, sy, 2, C64Palette.Yellow);
        sy += 20f;
        _font.DrawText($"FUEL: {cmd.FuelTenths / 10.0:F1}/{cmd.MaxFuelTenths / 10.0:F1} LY", sideRect.X + 12f, sy, 2, C64Palette.White);
        sy += 18f;
        Rectangle fuelOuter = new(sideRect.X + 12f, sy, sideRect.Width - 24f, 11f);
        Raylib.DrawRectangleRec(fuelOuter, C64Palette.Black);
        float fuelFrac = Math.Clamp(cmd.FuelTenths / (float)Math.Max(1, cmd.MaxFuelTenths), 0f, 1f);
        Raylib.DrawRectangle((int)fuelOuter.X + 1, (int)fuelOuter.Y + 1, (int)((fuelOuter.Width - 2f) * fuelFrac), (int)fuelOuter.Height - 2, C64Palette.LightGreen);
        Raylib.DrawRectangleLinesEx(fuelOuter, 1f, C64Palette.PanelEdge);
        sy += 18f;

        _font.DrawText("LASER MOUNTS:", sideRect.X + 12f, sy, 2, C64Palette.Cyan);
        sy += 20f;
        (string lbl, LaserMount mount)[] mounts = [("F", LaserMount.Front), ("R", LaserMount.Rear), ("L", LaserMount.Left), ("R", LaserMount.Right)];
        for (int m = 0; m < mounts.Length; m++)
        {
            bool activeMount = SelectedLaserMount == mounts[m].mount;
            string mName = CommanderState.LaserName(cmd.Lasers[(int)mounts[m].mount]).ToUpperInvariant();
            _font.DrawText($"{mounts[m].lbl}: {mName}", sideRect.X + 12f, sy + m * 19f, 2, activeMount ? C64Palette.Yellow : C64Palette.LightGrey);
        }

        if (Raylib.IsKeyPressed(KeyboardKey.One)) SelectedLaserMount = LaserMount.Front;
        if (Raylib.IsKeyPressed(KeyboardKey.Two)) SelectedLaserMount = LaserMount.Rear;
        if (Raylib.IsKeyPressed(KeyboardKey.Three)) SelectedLaserMount = LaserMount.Left;
        if (Raylib.IsKeyPressed(KeyboardKey.Four)) SelectedLaserMount = LaserMount.Right;

        if (Raylib.IsKeyPressed(KeyboardKey.Up) || Raylib.IsKeyPressed(KeyboardKey.W))
            EquipSelectedIndex = (EquipSelectedIndex + items.Length - 1) % items.Length;
        if (Raylib.IsKeyPressed(KeyboardKey.Down) || Raylib.IsKeyPressed(KeyboardKey.S))
            EquipSelectedIndex = (EquipSelectedIndex + 1) % items.Length;
        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.Space))
            TryBuyEquipment(cmd, sys, items[EquipSelectedIndex], audio);

        _font.DrawTextCentered("[UP/DOWN] SELECT   [ENTER/CLICK] BUY   [1-4] LASER MOUNT (F/R/L/R)", cx, vp.Y + vp.Height - 24, 2, C64Palette.LightGrey);
    }

    private bool IsEquipmentOwned(CommanderState cmd, EquipmentSpec eq) => eq.Id switch
    {
        EquipmentId.Fuel => cmd.FuelTenths >= cmd.MaxFuelTenths,
        EquipmentId.Missile => cmd.Missiles >= 4,
        EquipmentId.LargeCargoBay => cmd.HasLargeCargoBay,
        EquipmentId.EcmSystem => cmd.HasEcm,
        EquipmentId.FuelScoops => cmd.HasFuelScoops,
        EquipmentId.EscapePod => cmd.HasEscapePod,
        EquipmentId.EnergyBomb => cmd.HasEnergyBomb,
        EquipmentId.EnergyUnit => cmd.HasEnergyUnit,
        EquipmentId.DockingComputer => cmd.HasDockingComputer,
        EquipmentId.GalacticHyperdrive => cmd.HasGalacticHyperdrive,
        EquipmentId.ShieldEnhancer => cmd.HasShieldEnhancer,
        EquipmentId.HumanTeleport => cmd.HasHumanTeleport,
        EquipmentId.PulseLaser or EquipmentId.BeamLaser or EquipmentId.MilitaryLaser or EquipmentId.MiningLaser
            => cmd.Lasers[(int)SelectedLaserMount] == eq.LaserPower,
        _ => false
    };

    private void TryBuyEquipment(CommanderState cmd, StarSystem sys, EquipmentSpec eq, AudioSynth audio)
    {
        if (sys.DisplayTechLevel < eq.MinTechLevel) { audio.PlayAlert(); return; }

        if (eq.Id == EquipmentId.Fuel)
        {
            int needed = cmd.MaxFuelTenths - cmd.FuelTenths;
            if (needed <= 0) return;
            int cost = needed * 2;
            if (cmd.CashTenths < cost) { audio.PlayAlert(); return; }
            cmd.CashTenths -= cost;
            cmd.FuelTenths = cmd.MaxFuelTenths;
            audio.PlayDockChime();
            return;
        }

        if (IsEquipmentOwned(cmd, eq) || cmd.CashTenths < eq.PriceTenths)
        {
            audio.PlayAlert();
            return;
        }

        cmd.CashTenths -= eq.PriceTenths;
        switch (eq.Id)
        {
            case EquipmentId.Missile: cmd.Missiles++; break;
            case EquipmentId.LargeCargoBay: cmd.HasLargeCargoBay = true; cmd.CargoCapacityTonnes = 35; break;
            case EquipmentId.EcmSystem: cmd.HasEcm = true; break;
            case EquipmentId.FuelScoops: cmd.HasFuelScoops = true; break;
            case EquipmentId.EscapePod: cmd.HasEscapePod = true; break;
            case EquipmentId.EnergyBomb: cmd.HasEnergyBomb = true; break;
            case EquipmentId.EnergyUnit: cmd.HasEnergyUnit = true; break;
            case EquipmentId.DockingComputer: cmd.HasDockingComputer = true; break;
            case EquipmentId.GalacticHyperdrive: cmd.HasGalacticHyperdrive = true; break;
            case EquipmentId.ShieldEnhancer: cmd.HasShieldEnhancer = true; break;
            case EquipmentId.HumanTeleport: cmd.HasHumanTeleport = true; break;
            case EquipmentId.PulseLaser:
            case EquipmentId.BeamLaser:
            case EquipmentId.MilitaryLaser:
            case EquipmentId.MiningLaser:
                cmd.Lasers[(int)SelectedLaserMount] = eq.LaserPower;
                break;
        }
        audio.PlayDockChime();
    }

    public void RenderShipViewer(Rectangle vp, float dt)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        float cx = vp.X + vp.Width * 0.5f;

        int count = _blueprints.Count;
        if (Raylib.IsKeyPressed(KeyboardKey.Left) || Raylib.IsKeyPressed(KeyboardKey.A))
            ViewerShipIndex = (ViewerShipIndex + count - 1) % count;
        if (Raylib.IsKeyPressed(KeyboardKey.Right) || Raylib.IsKeyPressed(KeyboardKey.D))
            ViewerShipIndex = (ViewerShipIndex + 1) % count;
        if (Raylib.IsKeyPressed(KeyboardKey.B))
            ViewerBackfaceCull = !ViewerBackfaceCull;
        if (Raylib.IsKeyPressed(KeyboardKey.R))
            ViewerAutoRotate = !ViewerAutoRotate;
        if (Raylib.IsKeyPressed(KeyboardKey.O))
            ViewerStyle = (GraphicsStyle)(((int)ViewerStyle + 1) % 3);

        if (Raylib.IsMouseButtonDown(MouseButton.Left))
        {
            Vector2 delta = Raylib.GetMouseDelta();
            ViewerYaw += delta.X * 0.01f;
            ViewerPitch += delta.Y * 0.01f;
            ViewerAutoRotate = false;
        }
        float wheel = Raylib.GetMouseWheelMove();
        if (MathF.Abs(wheel) > 0.01f)
            ViewerZoom = Math.Clamp(ViewerZoom - wheel * 30f, 140f, 950f);

        if (ViewerAutoRotate) ViewerYaw += dt * 0.85f;

        var type = (ShipType)(ViewerShipIndex + 1);
        var bp = _blueprints[type];

        _font.DrawTextCentered($"SHIP & STATION VIEWER  ({ViewerShipIndex + 1}/{count}): {bp.Name.ToUpperInvariant()}", cx, vp.Y + 14, 3, C64Palette.Yellow);

        Rectangle modelArea = new(vp.X + 40, vp.Y + 50, vp.Width - 360, vp.Height - 95);
        Raylib.DrawRectangleLinesEx(modelArea, 1f, C64Palette.PanelEdge);
        SpaceWorld.RenderBlueprintPreview(bp, modelArea, ViewerYaw, ViewerPitch, ViewerZoom, ViewerBackfaceCull, C64Palette.Cyan, ViewerStyle, _shaders, _titleTime);

        // Spec panel
        float sx = modelArea.X + modelArea.Width + 18;
        float sy = vp.Y + 56;
        string styleLabel = ViewerStyle switch
        {
            GraphicsStyle.Realistic => "REAL [O]",
            GraphicsStyle.Vibrant   => "VIBR [O]",
            _ => "WIRE [O]"
        };
        string[] specs =
        [
            $"VERTICES:   {bp.Vertices.Length}",
            $"EDGES:      {bp.Edges.Length}",
            HullRemaster.Get(bp.Type) is { } dm ? $"POLYGONS:   {dm.PolyCount} (CLASSIC {bp.Faces.Length})" : $"FACES:      {bp.Faces.Length}",
            $"MAX ENERGY: {bp.MaxEnergy}",
            $"MAX SPEED:  {bp.MaxSpeed}",
            $"LASER PWR:  {bp.LaserPower}",
            $"MISSILES:   {bp.Missiles}",
            $"BOUNTY:     {MarketDatabase.FormatCredits(bp.BountyTenths)}",
            $"KILL PTS:   {bp.KillPoints:F2}",
            $"CANISTERS:  {bp.MaxCanisters}",
            $"CULLING:    {(ViewerBackfaceCull ? "ON [B]" : "OFF [B]")}",
            $"STYLE:      {styleLabel}",
            $"MODEL:      {(HullRemaster.WireframeShips ? "WIREFRAME [I]" : HullRemaster.UseRemastered ? "REMASTERED [I]" : "CLASSIC [I]")}",
            $"ROTATE:     {(ViewerAutoRotate ? "AUTO [R]" : "MANUAL [R]")}"
        ];
        for (int i = 0; i < specs.Length; i++)
        {
            _font.DrawText(specs[i], sx, sy + i * 24, 2, i < 3 ? C64Palette.LightGreen : C64Palette.White);
        }

        _font.DrawTextCentered("[LEFT/RIGHT] SHIP   [DRAG] ORBIT   [WHEEL] ZOOM   [B] CULL   [O] SHADED/WIRE", cx, vp.Y + vp.Height - 24, 2, C64Palette.LightGrey);
    }

    public void RenderGalacticChart(Rectangle vp, CommanderState cmd, StarSystem[] systems, AudioSynth audio)
    {
        var cur = systems[cmd.CurrentSystemIndex];
        DrawChartBackdrop(vp, cur);
        float cx = vp.X + vp.Width * 0.5f;

        _font.DrawTextCentered($"GALACTIC CHART  (GALAXY {cmd.GalaxyNumber + 1})", cx, vp.Y + 12, 3, C64Palette.Yellow);

        float pad = 22f;
        float gap = 16f;
        float mapW = (vp.Width - pad * 2f - gap) * 0.71f;
        float sideW = (vp.Width - pad * 2f - gap) * 0.29f;
        Rectangle map = new(vp.X + pad, vp.Y + 46f, mapW, vp.Height - 80f);
        Rectangle sideRect = new(map.X + mapW + gap, map.Y, sideW, map.Height);

        float scaleX = map.Width / 256f;
        float scaleY = map.Height / 256f;

        // Handle search input
        if (Raylib.IsKeyPressed(KeyboardKey.Slash) || Raylib.IsKeyPressed(KeyboardKey.S))
        {
            ChartSearchActive = true;
            ChartSearchQuery = "";
        }
        if (ChartSearchActive)
        {
            int key = Raylib.GetCharPressed();
            while (key > 0)
            {
                char ch = char.ToUpperInvariant((char)key);
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                    ChartSearchQuery += ch;
                key = Raylib.GetCharPressed();
            }
            if (Raylib.IsKeyPressed(KeyboardKey.Backspace) && ChartSearchQuery.Length > 0)
                ChartSearchQuery = ChartSearchQuery[..^1];
            if (Raylib.IsKeyPressed(KeyboardKey.Enter))
            {
                var found = Array.FindIndex(systems, s => s.Name.StartsWith(ChartSearchQuery, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) { cmd.SelectedSystemIndex = found; audio.PlayBeep(840f); }
                else audio.PlayAlert();
                ChartSearchActive = false;
            }
            if (Raylib.IsKeyPressed(KeyboardKey.Escape)) ChartSearchActive = false;
        }

        Vector2 mouse = Raylib.GetMousePosition();
        bool mouseInMap = Raylib.CheckCollisionPointRec(mouse, map);
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);

        Raylib.BeginScissorMode((int)map.X, (int)map.Y, (int)map.Width, (int)map.Height);
        Raylib.DrawRectangleRec(map, new Color((byte)4, (byte)8, (byte)18, (byte)225));

        // Subtle deterministic galactic nebula clouds
        for (int n = 0; n < 4; n++)
        {
            uint h = (uint)((cmd.GalaxyNumber * 73 + n * 197 + 31) * 2654435761u);
            float nx = map.X + map.Width * (0.14f + (h % 72) / 100f);
            float ny = map.Y + map.Height * (0.18f + ((h >> 8) % 64) / 100f);
            float nr = map.Width * (0.24f + ((h >> 16) % 16) / 100f);
            Color neb = n switch
            {
                0 => new Color((byte)26, (byte)58, (byte)128, (byte)32),
                1 => new Color((byte)78, (byte)34, (byte)112, (byte)26),
                2 => new Color((byte)18, (byte)82, (byte)96, (byte)26),
                _ => new Color((byte)96, (byte)54, (byte)32, (byte)20)
            };
            Raylib.DrawCircleGradient((int)nx, (int)ny, nr, neb, new Color((byte)0, (byte)0, (byte)0, (byte)0));
        }

        // Subtle astrogation coordinate grid (8x4 sectors)
        Color gridCol = new((byte)30, (byte)56, (byte)96, (byte)75);
        for (int gx = 1; gx < 8; gx++)
        {
            float xLine = map.X + map.Width * (gx / 8f);
            Raylib.DrawLine((int)xLine, (int)map.Y, (int)xLine, (int)(map.Y + map.Height), gridCol);
            _font.DrawText($"{gx * 32}", xLine + 3f, map.Y + 4f, 1, new Color((byte)70, (byte)110, (byte)160, (byte)130));
        }
        for (int gy = 1; gy < 4; gy++)
        {
            float yLine = map.Y + map.Height * (gy / 4f);
            Raylib.DrawLine((int)map.X, (int)yLine, (int)(map.X + map.Width), (int)yLine, gridCol);
            _font.DrawText($"{gy * 64}", map.X + 4f, yLine + 3f, 1, new Color((byte)70, (byte)110, (byte)160, (byte)130));
        }

        float fuelLy = cmd.FuelTenths / 10.0f;
        float curX = map.X + cur.X * scaleX;
        float curY = map.Y + cur.Y * scaleY;
        float fuelUnitsX = (fuelLy / 0.4f) * scaleX;
        float fuelUnitsY = (fuelLy / 0.4f) * 2f * scaleY;
        float maxUnitsX = (7.0f / 0.4f) * scaleX;
        float maxUnitsY = (7.0f / 0.4f) * 2f * scaleY;

        Raylib.DrawEllipseLines((int)curX, (int)curY, maxUnitsX, maxUnitsY, new Color((byte)60, (byte)130, (byte)170, (byte)70));
        Raylib.DrawEllipse((int)curX, (int)curY, fuelUnitsX, fuelUnitsY, new Color((byte)32, (byte)160, (byte)95, (byte)24));
        Raylib.DrawEllipseLines((int)curX, (int)curY, fuelUnitsX, fuelUnitsY, C64Palette.LightGreen);

        var sel = systems[cmd.SelectedSystemIndex];
        float selX = map.X + sel.X * scaleX;
        float selY = map.Y + sel.Y * scaleY;
        double ly = StarSystem.DistanceLightYears(cur, sel);
        bool selReachable = ly <= fuelLy + 0.001 && sel.Index != cur.Index;

        if (sel.Index != cur.Index)
        {
            Color routeCol = selReachable ? C64Palette.Cyan : C64Palette.Orange;
            Raylib.DrawLineEx(new Vector2(curX, curY), new Vector2(selX, selY), 3.6f, C64Palette.WithAlpha(routeCol, 55));
            Raylib.DrawLineEx(new Vector2(curX, curY), new Vector2(selX, selY), 1.4f, C64Palette.WithAlpha(routeCol, 210));
        }

        // Draw all 256 glowing stars
        int nearestHover = -1;
        float bestDist = 16f;
        for (int i = 0; i < systems.Length; i++)
        {
            var s = systems[i];
            float sx = map.X + s.X * scaleX;
            float sy = map.Y + (s.Y / 2f) * (map.Height / 128f);

            Color starCol = GetStarChartColor(s);
            bool major = i == cmd.CurrentSystemIndex || i == cmd.SelectedSystemIndex || s.DisplayTechLevel >= 11;
            float coreR = major ? 2.6f : 1.8f;
            DrawGlowingStar(sx, sy, coreR, starCol, major);

            if (mouseInMap)
            {
                float md = Vector2.Distance(mouse, new Vector2(sx, sy));
                if (md < bestDist)
                {
                    bestDist = md;
                    nearestHover = i;
                }
            }
        }

        if (click && nearestHover >= 0 && mouseInMap)
        {
            cmd.SelectedSystemIndex = nearestHover;
            audio.PlayBeep(720f);
            sel = systems[cmd.SelectedSystemIndex];
            selX = map.X + sel.X * scaleX;
            selY = map.Y + sel.Y * scaleY;
            ly = StarSystem.DistanceLightYears(cur, sel);
            selReachable = ly <= fuelLy + 0.001 && sel.Index != cur.Index;
        }

        // Current system pulsing emerald beacon + Active Mission target rings
        float curPulse = 7f + MathF.Sin(_titleTime * 4f) * 2f;
        Raylib.DrawCircleLines((int)curX, (int)curY, curPulse, C64Palette.LightGreen);
        foreach (var m in cmd.ActiveMissions)
        {
            if (m.GalaxyNumber != cmd.GalaxyNumber) continue;
            int mSysIdx = m.IsReadyToTurnIn ? m.TurnInSystemIndex : m.TargetSystemIndex;
            if (mSysIdx >= 0 && mSysIdx < systems.Length)
            {
                var ms = systems[mSysIdx];
                float mx = map.X + ms.X * scaleX;
                float my = map.Y + ms.Y * scaleY;
                float mr = 9f + MathF.Sin(_titleTime * 5f) * 2f;
                Raylib.DrawCircleLines((int)mx, (int)my, mr, m.IsStory ? C64Palette.Yellow : C64Palette.LightRed);
            }
        }

        // Selected system pulsing target reticle + name tag
        DrawTargetReticle(selX, selY, 12f, C64Palette.Yellow, _titleTime);
        string selTag = sel.Name;
        int tagW = _font.MeasureText(selTag, 1) + 8;
        float tagX = Math.Clamp(selX - tagW * 0.5f, map.X + 4f, map.X + map.Width - tagW - 4f);
        float tagY = selY > map.Y + 28f ? selY - 24f : selY + 14f;
        Raylib.DrawRectangle((int)tagX, (int)tagY, tagW, 13, new Color((byte)6, (byte)10, (byte)20, (byte)215));
        Raylib.DrawRectangleLines((int)tagX, (int)tagY, tagW, 13, C64Palette.Yellow);
        _font.DrawText(selTag, tagX + 4f, tagY + 3f, 1, C64Palette.Yellow);

        // Hover tooltip
        if (nearestHover >= 0 && nearestHover != cmd.SelectedSystemIndex)
        {
            var hs = systems[nearestHover];
            float hx = map.X + hs.X * scaleX;
            float hy = map.Y + hs.Y * scaleY;
            Raylib.DrawCircleLines((int)hx, (int)hy, 8f, C64Palette.Cyan);
            double hd = StarSystem.DistanceLightYears(cur, hs);
            string tip = $"{hs.Name}  {hd:F1} LY";
            int tipW = _font.MeasureText(tip, 1) + 10;
            float tx = Math.Clamp(hx + 10f, map.X + 4f, map.X + map.Width - tipW - 4f);
            float ty = Math.Clamp(hy - 18f, map.Y + 4f, map.Y + map.Height - 38f);
            Raylib.DrawRectangle((int)tx, (int)ty, tipW, 14, new Color((byte)8, (byte)14, (byte)26, (byte)225));
            Raylib.DrawRectangleLines((int)tx, (int)ty, tipW, 14, C64Palette.Cyan);
            _font.DrawText(tip, tx + 5f, ty + 3f, 1, C64Palette.Cyan);
        }

        DrawChartLegend(map.X + 8f, map.Y + map.Height - 20f);
        Raylib.EndScissorMode();

        DrawChartMapFrame(map);
        DrawSystemDossierCard(sideRect, cmd, cur, sel, ly, fuelLy);

        if (ChartSearchActive)
        {
            Rectangle sBox = new(cx - 260f, vp.Y + vp.Height - 30f, 520f, 22f);
            Raylib.DrawRectangleRec(sBox, new Color((byte)14, (byte)22, (byte)42, (byte)235));
            Raylib.DrawRectangleLinesEx(sBox, 1.5f, C64Palette.Yellow);
            _font.DrawTextCentered($"FIND SYSTEM: {ChartSearchQuery}_   [ENTER] JUMP CURSOR   [ESC] CANCEL", cx, sBox.Y + 4f, 2, C64Palette.Yellow);
        }
        else
        {
            _font.DrawTextCentered("[CLICK] SELECT   [S] SEARCH   [H] HYPERSPACE   [G] GALACTIC JUMP   [F7] DATA", cx, vp.Y + vp.Height - 24f, 2, C64Palette.LightGrey);
        }
    }

    public void RenderShortRangeChart(Rectangle vp, CommanderState cmd, StarSystem[] systems, AudioSynth audio)
    {
        var cur = systems[cmd.CurrentSystemIndex];
        DrawChartBackdrop(vp, cur);
        float cx = vp.X + vp.Width * 0.5f;

        _font.DrawTextCentered($"SHORT RANGE ASTROGATION ({cur.Name})", cx, vp.Y + 12, 3, C64Palette.Yellow);

        float pad = 22f;
        float gap = 16f;
        float mapW = (vp.Width - pad * 2f - gap) * 0.71f;
        float sideW = (vp.Width - pad * 2f - gap) * 0.29f;
        Rectangle map = new(vp.X + pad, vp.Y + 46f, mapW, vp.Height - 80f);
        Rectangle sideRect = new(map.X + mapW + gap, map.Y, sideW, map.Height);

        Vector2 mouse = Raylib.GetMousePosition();
        bool mouseInMap = Raylib.CheckCollisionPointRec(mouse, map);
        float wheel = Raylib.GetMouseWheelMove();
        if (mouseInMap && MathF.Abs(wheel) > 0.01f)
            ShortChartZoom = Math.Clamp(ShortChartZoom + wheel * 0.12f, 0.65f, 1.80f);

        float mapCx = map.X + map.Width * 0.5f;
        float mapCy = map.Y + map.Height * 0.5f;
        float zoom = (MathF.Min(map.Width, map.Height) / 44f) * ShortChartZoom;

        float fuelLy = cmd.FuelTenths / 10.0f;
        float fuelR = (fuelLy / 0.4f) * zoom;
        float max7R = (7.0f / 0.4f) * zoom;
        float mid35R = (3.5f / 0.4f) * zoom;

        Raylib.BeginScissorMode((int)map.X, (int)map.Y, (int)map.Width, (int)map.Height);
        Raylib.DrawRectangleRec(map, new Color((byte)4, (byte)8, (byte)18, (byte)225));

        // Local sector nebula glow
        Color locNeb = (cur.Economy & 1) == 0
            ? new Color((byte)22, (byte)64, (byte)118, (byte)34)
            : new Color((byte)72, (byte)40, (byte)108, (byte)30);
        Raylib.DrawCircleGradient((int)mapCx, (int)mapCy, MathF.Max(map.Width, map.Height) * 0.55f, locNeb, new Color((byte)0, (byte)0, (byte)0, (byte)0));

        // Polar astrogation grid & range rings
        Color gridCol = new((byte)34, (byte)64, (byte)108, (byte)80);
        Raylib.DrawLine((int)map.X, (int)mapCy, (int)(map.X + map.Width), (int)mapCy, gridCol);
        Raylib.DrawLine((int)mapCx, (int)map.Y, (int)mapCx, (int)(map.Y + map.Height), gridCol);
        Raylib.DrawCircleLines((int)mapCx, (int)mapCy, mid35R, gridCol);
        Raylib.DrawCircleLines((int)mapCx, (int)mapCy, max7R, new Color((byte)64, (byte)128, (byte)176, (byte)95));
        _font.DrawText("3.5 LY", mapCx + mid35R + 4f, mapCy + 3f, 1, new Color((byte)90, (byte)135, (byte)185, (byte)170));
        _font.DrawText("7.0 LY", mapCx + max7R + 4f, mapCy + 3f, 1, new Color((byte)110, (byte)175, (byte)220, (byte)190));

        // Fuel range disc
        Raylib.DrawCircle((int)mapCx, (int)mapCy, fuelR, new Color((byte)30, (byte)155, (byte)90, (byte)22));
        Raylib.DrawCircleLines((int)mapCx, (int)mapCy, fuelR, C64Palette.LightGreen);

        // Collect local systems visible in map
        var localSystems = new List<(StarSystem sys, float sx, float sy, double dLy, bool inRange)>(48);
        for (int i = 0; i < systems.Length; i++)
        {
            var s = systems[i];
            float dx = s.X - cur.X;
            float dy = (s.Y - cur.Y) * 0.5f;
            float sx = mapCx + dx * zoom;
            float sy = mapCy + dy * zoom;
            if (sx < map.X - 18f || sx > map.X + map.Width + 18f || sy < map.Y - 14f || sy > map.Y + map.Height + 14f)
                continue;

            double dLy = StarSystem.DistanceLightYears(cur, s);
            bool inRange = dLy <= fuelLy + 0.001;
            localSystems.Add((s, sx, sy, dLy, inRange));
        }

        // Local 7.0 LY jump-lane network between neighboring systems
        Color laneCol = new((byte)72, (byte)146, (byte)188, (byte)42);
        for (int a = 0; a < localSystems.Count; a++)
        {
            for (int b = a + 1; b < localSystems.Count; b++)
            {
                if (StarSystem.DistanceLightYears(localSystems[a].sys, localSystems[b].sys) <= 7.001)
                {
                    Raylib.DrawLine((int)localSystems[a].sx, (int)localSystems[a].sy, (int)localSystems[b].sx, (int)localSystems[b].sy, laneCol);
                }
            }
        }

        var sel = systems[cmd.SelectedSystemIndex];
        float selX = mapCx + (sel.X - cur.X) * zoom;
        float selY = mapCy + (sel.Y - cur.Y) * 0.5f * zoom;
        double selDist = StarSystem.DistanceLightYears(cur, sel);
        bool reachable = selDist <= fuelLy + 0.001 && sel.Index != cur.Index;

        // Active jump trajectory vector
        if (sel.Index != cur.Index)
        {
            Color trajCol = reachable ? C64Palette.LightGreen : C64Palette.LightRed;
            Raylib.DrawLineEx(new Vector2(mapCx, mapCy), new Vector2(selX, selY), 4.2f, C64Palette.WithAlpha(trajCol, 60));
            Raylib.DrawLineEx(new Vector2(mapCx, mapCy), new Vector2(selX, selY), 1.6f, trajCol);

            float mx = (mapCx + selX) * 0.5f;
            float my = (mapCy + selY) * 0.5f;
            if (Raylib.CheckCollisionPointRec(new Vector2(mx, my), map))
            {
                string dTxt = $"{selDist:F1} LY";
                int dw = _font.MeasureText(dTxt, 1) + 8;
                Raylib.DrawRectangle((int)(mx - dw * 0.5f), (int)(my - 7f), dw, 13, new Color((byte)6, (byte)12, (byte)22, (byte)220));
                Raylib.DrawRectangleLines((int)(mx - dw * 0.5f), (int)(my - 7f), dw, 13, trajCol);
                _font.DrawTextCentered(dTxt, mx, my - 4f, 1, trajCol);
            }
        }

        // Local stars & name pills + hover pick
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        int hoverIdx = -1;
        float bestMd = 22f;

        foreach (var item in localSystems)
        {
            if (!Raylib.CheckCollisionPointRec(new Vector2(item.sx, item.sy), map)) continue;

            Color baseCol = GetStarChartColor(item.sys);
            Color starCol = (item.inRange || item.sys.Index == cmd.SelectedSystemIndex)
                ? baseCol
                : C64Palette.WithAlpha(baseCol, 135);
            bool major = item.sys.Index == cmd.CurrentSystemIndex || item.sys.Index == cmd.SelectedSystemIndex || item.sys.DisplayTechLevel >= 11;
            DrawGlowingStar(item.sx, item.sy, item.inRange ? 4.0f : 2.9f, starCol, major);

            int lblW = _font.MeasureText(item.sys.Name, 1) + 6;
            float lx = item.sx + 8f;
            float ly = item.sy - 6f;
            if (lx + lblW > map.X + map.Width - 4f) lx = item.sx - lblW - 8f;
            Raylib.DrawRectangle((int)lx, (int)ly, lblW, 12, new Color((byte)4, (byte)8, (byte)18, (byte)185));
            Color txtCol = item.sys.Index == cmd.CurrentSystemIndex
                ? C64Palette.Yellow
                : (item.inRange ? C64Palette.White : C64Palette.Grey);
            _font.DrawText(item.sys.Name, lx + 3f, ly + 2f, 1, txtCol);

            if (mouseInMap)
            {
                float md = Vector2.Distance(mouse, new Vector2(item.sx, item.sy));
                if (md < bestMd) { bestMd = md; hoverIdx = item.sys.Index; }
            }
        }

        if (click && hoverIdx >= 0 && mouseInMap)
        {
            cmd.SelectedSystemIndex = hoverIdx;
            audio.PlayBeep(720f);
            sel = systems[cmd.SelectedSystemIndex];
            selX = mapCx + (sel.X - cur.X) * zoom;
            selY = mapCy + (sel.Y - cur.Y) * 0.5f * zoom;
            selDist = StarSystem.DistanceLightYears(cur, sel);
            reachable = selDist <= fuelLy + 0.001 && sel.Index != cur.Index;
        }

        // Current system beacon + Mission target rings
        float curPulse = 9f + MathF.Sin(_titleTime * 4f) * 2f;
        Raylib.DrawCircleLines((int)mapCx, (int)mapCy, curPulse, C64Palette.LightGreen);
        foreach (var m in cmd.ActiveMissions)
        {
            if (m.GalaxyNumber != cmd.GalaxyNumber) continue;
            int mSysIdx = m.IsReadyToTurnIn ? m.TurnInSystemIndex : m.TargetSystemIndex;
            if (mSysIdx >= 0 && mSysIdx < systems.Length)
            {
                var ms = systems[mSysIdx];
                float mx = mapCx + (ms.X - cur.X) * zoom;
                float my = mapCy + (ms.Y - cur.Y) * 0.5f * zoom;
                if (Raylib.CheckCollisionPointRec(new Vector2(mx, my), map))
                {
                    float mr = 14f + MathF.Sin(_titleTime * 5f) * 2f;
                    Raylib.DrawCircleLines((int)mx, (int)my, mr, m.IsStory ? C64Palette.Yellow : C64Palette.LightRed);
                }
            }
        }

        // Selected target reticle & hover ring
        if (Raylib.CheckCollisionPointRec(new Vector2(selX, selY), map))
        {
            DrawTargetReticle(selX, selY, 13f, C64Palette.Yellow, _titleTime);
        }
        if (hoverIdx >= 0 && hoverIdx != cmd.SelectedSystemIndex)
        {
            var hs = systems[hoverIdx];
            float hx = mapCx + (hs.X - cur.X) * zoom;
            float hy = mapCy + (hs.Y - cur.Y) * 0.5f * zoom;
            Raylib.DrawCircleLines((int)hx, (int)hy, 10f, C64Palette.Cyan);
        }

        DrawChartLegend(map.X + 8f, map.Y + map.Height - 20f);
        Raylib.EndScissorMode();

        DrawChartMapFrame(map);
        DrawSystemDossierCard(sideRect, cmd, cur, sel, selDist, fuelLy);

        _font.DrawTextCentered("[CLICK] SELECT TARGET   [WHEEL] ZOOM   [H] HYPERSPACE   [F7] FULL DATA", cx, vp.Y + vp.Height - 24f, 2, C64Palette.LightGrey);
    }

    private void DrawChartBackdrop(Rectangle vp, StarSystem refSys)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        if (_shaders?.IsReady == true)
        {
            var profile = SpaceShaders.GetSystemVisualProfile(refSys.Seed0, refSys.Seed1, refSys.Economy, refSys.TechLevel, refSys.Population, GraphicsStyle.Realistic);
            float yaw = _titleTime * 0.03f;
            Vector3 fwd = Vector3.Normalize(new Vector3(MathF.Sin(yaw), 0.12f, MathF.Cos(yaw)));
            Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, fwd));
            Vector3 up = Vector3.Cross(fwd, right);
            _shaders.DrawSkybox(vp, right, up, fwd, in profile, _titleTime, GraphicsStyle.Realistic);
            Raylib.DrawRectangleRec(vp, new Color((byte)6, (byte)10, (byte)20, (byte)195));
        }
    }

    private static Color GetStarChartColor(StarSystem s)
    {
        if (s.Government <= 1) return C64Palette.LightRed;
        if (s.Economy <= 1 || s.DisplayTechLevel >= 11) return C64Palette.Cyan;
        if (s.Economy >= 4) return C64Palette.LightGreen;
        return new Color((byte)235, (byte)222, (byte)165, (byte)255);
    }

    private static Color GetGovernmentColor(byte gov) => gov <= 1
        ? C64Palette.LightRed
        : (gov >= 6 ? C64Palette.LightGreen : C64Palette.White);

    private static void DrawGlowingStar(float sx, float sy, float coreR, Color col, bool major)
    {
        Raylib.DrawCircleGradient((int)sx, (int)sy, coreR * 3.1f, C64Palette.WithAlpha(col, major ? (byte)115 : (byte)80), new Color((byte)0, (byte)0, (byte)0, (byte)0));
        if (major)
        {
            float arm = coreR * 2.2f;
            Color flare = C64Palette.WithAlpha(col, 145);
            Raylib.DrawLineEx(new Vector2(sx - arm, sy), new Vector2(sx + arm, sy), 1.0f, flare);
            Raylib.DrawLineEx(new Vector2(sx, sy - arm), new Vector2(sx, sy + arm), 1.0f, flare);
        }
        Raylib.DrawCircle((int)sx, (int)sy, coreR, col);
        Raylib.DrawCircle((int)sx, (int)sy, MathF.Max(1f, coreR * 0.52f), C64Palette.WithAlpha(C64Palette.White, col.A));
    }

    private static void DrawTargetReticle(float sx, float sy, float radius, Color col, float time)
    {
        float pulse = radius + MathF.Sin(time * 5.2f) * 1.8f;
        Raylib.DrawCircleLines((int)sx, (int)sy, pulse * 0.72f, C64Palette.WithAlpha(col, 150));

        float r = pulse;
        float b = MathF.Max(4f, r * 0.42f);
        Raylib.DrawLineEx(new Vector2(sx - r, sy - r), new Vector2(sx - r + b, sy - r), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx - r, sy - r), new Vector2(sx - r, sy - r + b), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx + r - b, sy - r), new Vector2(sx + r, sy - r), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx + r, sy - r), new Vector2(sx + r, sy - r + b), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx - r, sy + r), new Vector2(sx - r + b, sy + r), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx - r, sy + r - b), new Vector2(sx - r, sy + r), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx + r - b, sy + r), new Vector2(sx + r, sy + r), 1.8f, col);
        Raylib.DrawLineEx(new Vector2(sx + r, sy + r - b), new Vector2(sx + r, sy + r), 1.8f, col);
    }

    private static void DrawChartMapFrame(Rectangle map)
    {
        Raylib.DrawRectangleLinesEx(map, 2f, C64Palette.LightBlue);
        float t = 12f;
        float x0 = map.X, y0 = map.Y, x1 = map.X + map.Width, y1 = map.Y + map.Height;
        Raylib.DrawLineEx(new Vector2(x0, y0), new Vector2(x0 + t, y0), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x0, y0), new Vector2(x0, y0 + t), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x1 - t, y0), new Vector2(x1, y0), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x1, y0), new Vector2(x1, y0 + t), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x0, y1), new Vector2(x0 + t, y1), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x0, y1 - t), new Vector2(x0, y1), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x1 - t, y1), new Vector2(x1, y1), 2.5f, C64Palette.Yellow);
        Raylib.DrawLineEx(new Vector2(x1, y1 - t), new Vector2(x1, y1), 2.5f, C64Palette.Yellow);
    }

    private void DrawChartLegend(float x, float y)
    {
        (string lbl, Color col)[] entries =
        [
            ("ANARCHY", C64Palette.LightRed),
            ("HI-TECH", C64Palette.Cyan),
            ("AGRI",    C64Palette.LightGreen),
            ("IND",     new Color((byte)235, (byte)222, (byte)165, (byte)255))
        ];

        float totalW = 12f;
        foreach (var (lbl, _) in entries)
            totalW += 12f + _font.MeasureText(lbl, 1) + 10f;

        Raylib.DrawRectangle((int)x, (int)y, (int)totalW, 15, new Color((byte)6, (byte)10, (byte)20, (byte)200));
        Raylib.DrawRectangleLines((int)x, (int)y, (int)totalW, 15, C64Palette.PanelEdge);

        float cx = x + 8f;
        foreach (var (lbl, col) in entries)
        {
            Raylib.DrawCircle((int)cx + 2, (int)y + 7, 3f, col);
            cx += 9f;
            _font.DrawText(lbl, cx, y + 4f, 1, C64Palette.LightGrey);
            cx += _font.MeasureText(lbl, 1) + 11f;
        }
    }

    private void DrawSystemDossierCard(Rectangle sideRect, CommanderState cmd, StarSystem cur, StarSystem sel, double distLy, float fuelLy)
    {
        Color cardBg = new((byte)8, (byte)12, (byte)22, (byte)208);
        Raylib.DrawRectangleRec(sideRect, cardBg);
        Raylib.DrawRectangleLinesEx(sideRect, 1.5f, C64Palette.PanelEdge);

        float cx = sideRect.X + sideRect.Width * 0.5f;
        float sy = sideRect.Y + 10f;
        _font.DrawTextCentered(sel.Name, cx, sy, 3, C64Palette.Yellow);
        sy += 28f;

        bool isCurrent = sel.Index == cur.Index;
        bool reachable = !isCurrent && distLy <= fuelLy + 0.001;
        string statusTxt = isCurrent
            ? "CURRENT SYSTEM"
            : (reachable ? "IN RANGE - [H] JUMP" : "OUT OF FUEL RANGE");
        Color statusCol = isCurrent ? C64Palette.Cyan : (reachable ? C64Palette.LightGreen : C64Palette.LightRed);

        Rectangle pill = new(sideRect.X + 12f, sy, sideRect.Width - 24f, 22f);
        Raylib.DrawRectangleRec(pill, C64Palette.WithAlpha(statusCol, 28));
        Raylib.DrawRectangleLinesEx(pill, 1f, statusCol);
        _font.DrawTextCentered(statusTxt, cx, pill.Y + 4f, 2, statusCol);
        sy += 30f;

        // Planetary Biome Strip
        Rectangle biomeStrip = new(sideRect.X + 10f, sy, sideRect.Width - 20f, 76f);
        if (_gallery != null && _gallery.TryGetBiomeBackground(sel, out Texture2D biomeTex))
        {
            AssetGallery.DrawBackgroundCover(biomeTex, biomeStrip, 25);
        }
        else
        {
            Raylib.DrawRectangleRec(biomeStrip, C64Palette.Black);
        }
        Raylib.DrawRectangleLinesEx(biomeStrip, 1.5f, C64Palette.LightBlue);
        sy += 84f;

        // Inhabitants Portrait + Species Row
        float portSize = 74f;
        Rectangle portBox = new(sideRect.X + 10f, sy, portSize, portSize);
        if (_gallery != null && _gallery.TryGetRace(sel, out Texture2D raceTex))
        {
            AssetGallery.DrawPortraitBezel(raceTex, portBox, C64Palette.LightBlue);
        }
        else
        {
            Raylib.DrawRectangleRec(portBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(portBox, 1f, C64Palette.PanelEdge);
        }
        float spX = portBox.X + portBox.Width + 10f;
        float spW = sideRect.X + sideRect.Width - 10f - spX;
        float spY = DrawWrappedText(sel.Species.ToUpperInvariant(), spX, sy + 2f, spW, 2, 18f, C64Palette.Yellow, centered: false);
        _font.DrawText($"POP {sel.Population / 10.0:F1}B", spX, MathF.Max(spY + 2f, sy + 48f), 2, C64Palette.LightGrey);
        sy += portSize + 12f;

        // System telemetry lines
        float tx = sideRect.X + 12f;
        _font.DrawText($"DIST: {distLy:F1} LY  (FUEL {fuelLy:F1})", tx, sy, 2, reachable ? C64Palette.LightGreen : C64Palette.Cyan);
        sy += 22f;
        _font.DrawText($"ECON: {sel.EconomyName.ToUpperInvariant()}", tx, sy, 2, C64Palette.White);
        sy += 22f;
        _font.DrawText($"GOV:  {sel.GovernmentName.ToUpperInvariant()}", tx, sy, 2, GetGovernmentColor(sel.Government));
        sy += 22f;
        _font.DrawText($"TECH LEVEL: {sel.DisplayTechLevel}", tx, sy, 2, C64Palette.LightGreen);
        sy += 22f;
        _font.DrawText($"PROD: {sel.Productivity} M CR", tx, sy, 2, C64Palette.LightGrey);
        sy += 24f;
        foreach (var m in cmd.ActiveMissions)
        {
            if (m.GalaxyNumber != cmd.GalaxyNumber) continue;
            int mIdx = m.IsReadyToTurnIn ? m.TurnInSystemIndex : m.TargetSystemIndex;
            if (mIdx == sel.Index)
            {
                _font.DrawText($"MISSION: {m.Title}", tx, sy, 1, m.IsStory ? C64Palette.Yellow : C64Palette.LightGreen);
                break;
            }
        }

        _font.DrawTextCentered("[F7] FULL PLANETARY DATA", cx, sideRect.Y + sideRect.Height - 20f, 1, C64Palette.Cyan);
    }

    public void RenderPlanetDataScreen(Rectangle vp, CommanderState cmd, StarSystem[] systems)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        float cx = vp.X + vp.Width * 0.5f;
        var cur = systems[cmd.CurrentSystemIndex];
        var sel = systems[cmd.SelectedSystemIndex];
        double ly = StarSystem.DistanceLightYears(cur, sel);

        if (_gallery != null && _gallery.TryGetBiomeBackground(sel, out Texture2D bg))
        {
            AssetGallery.DrawBackgroundCover(bg, vp, 170);
        }

        _font.DrawTextCentered($"DATA ON {sel.Name}", cx, vp.Y + 18, 3, C64Palette.Yellow);

        float pad = 30f;
        float gap = 20f;
        float infoW = (vp.Width - pad * 2f - gap) * 0.69f;
        float portW = (vp.Width - pad * 2f - gap) * 0.31f;
        Rectangle infoRect = new(vp.X + pad, vp.Y + 62f, infoW, vp.Height - 90f);
        Rectangle portraitPanel = new(infoRect.X + infoW + gap, infoRect.Y, portW, infoRect.Height);

        Color cardBg = new((byte)8, (byte)12, (byte)22, (byte)195);
        Raylib.DrawRectangleRec(infoRect, cardBg);
        Raylib.DrawRectangleLinesEx(infoRect, 1.5f, C64Palette.PanelEdge);

        float x0 = infoRect.X + 18f;
        float y = infoRect.Y + 18f;
        float valOffset = MathF.Min(295f, infoRect.Width * 0.40f);
        (string k, string v, Color c)[] rows =
        [
            ("DISTANCE:",           $"{ly:F1} LIGHT YEARS", C64Palette.Cyan),
            ("ECONOMY:",            sel.EconomyName.ToUpperInvariant(), C64Palette.White),
            ("GOVERNMENT:",         sel.GovernmentName.ToUpperInvariant(), C64Palette.White),
            ("TECH. LEVEL:",        $"{sel.DisplayTechLevel}", C64Palette.LightGreen),
            ("POPULATION:",         $"{sel.Population / 10.0:F1} BILLION", C64Palette.White),
            ("GROSS PRODUCTIVITY:", $"{sel.Productivity} M CR", C64Palette.White),
            ("AVERAGE RADIUS:",     $"{sel.RadiusKm} KM", C64Palette.White),
            ("SPECIAL DOCK:",       PointsOfInterest.ForSystem(sel, cmd.StoryEnding) is var pk && pk != PoiKind.None
                                        ? PointsOfInterest.KindLabel(pk) : "NONE KNOWN", SpaceWorld.PoiColor),
            ("SURFACE SITE:",       SpaceWorld.SystemHasLandingSite(sel) ? SpaceWorld.LandingSiteNameFor(sel)
                                        : SpaceWorld.PlanetBiome(sel) == 1 ? "NONE (GAS GIANT)" : "NONE KNOWN",
                                    SpaceWorld.SystemHasLandingSite(sel) ? C64Palette.LightGreen : C64Palette.Grey)
        ];

        for (int i = 0; i < rows.Length; i++)
        {
            _font.DrawText(rows[i].k, x0, y + i * 32f, 2, C64Palette.Yellow);
            _font.DrawText(rows[i].v, x0 + valOffset, y + i * 32f, 2, rows[i].c);
        }

        float profY = y + rows.Length * 32f + 16f;
        _font.DrawText("PLANETARY PROFILE:", x0, profY, 2, C64Palette.LightGreen);
        DrawWrappedText(sel.Description.ToUpperInvariant(), x0, profY + 28f, infoRect.Width - 36f, 2, 24f, C64Palette.Cyan, centered: false);

        // Right inhabitants portrait card
        Raylib.DrawRectangleRec(portraitPanel, cardBg);
        Raylib.DrawRectangleLinesEx(portraitPanel, 1.5f, C64Palette.PanelEdge);
        float pCx = portraitPanel.X + portraitPanel.Width * 0.5f;
        float py = portraitPanel.Y + 16f;
        _font.DrawTextCentered("INHABITANTS", pCx, py, 2, C64Palette.Cyan);
        py += 26f;

        float boxSize = MathF.Min(240f, MathF.Min(portraitPanel.Width - 30f, portraitPanel.Height - 130f));
        Rectangle portraitBox = new(pCx - boxSize * 0.5f, py, boxSize, boxSize);
        if (_gallery != null && _gallery.TryGetRace(sel, out Texture2D raceTex))
        {
            AssetGallery.DrawPortraitBezel(raceTex, portraitBox, C64Palette.LightBlue);
        }
        else
        {
            Raylib.DrawRectangleRec(portraitBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(portraitBox, 1.5f, C64Palette.PanelEdge);
        }

        py += boxSize + 14f;
        DrawWrappedText(sel.Species.ToUpperInvariant(), pCx, py, portraitPanel.Width - 20f, 2, 22f, C64Palette.Yellow, centered: true);
    }

    private float DrawWrappedText(string text, float xOrCx, float y, float maxWidth, int scale, float lineHeight, Color color, bool centered = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return y;

        void EmitLine(string s, float ly)
        {
            if (centered) _font.DrawTextCentered(s, xOrCx, ly, scale, color);
            else _font.DrawText(s, xOrCx, ly, scale, color);
        }

        string line = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && _font.MeasureText(candidate, scale) > maxWidth)
            {
                EmitLine(line, y);
                y += lineHeight;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }
        if (line.Length > 0)
        {
            EmitLine(line, y);
            y += lineHeight;
        }
        return y;
    }

    public void RenderStatusScreen(Rectangle vp, CommanderState cmd, StarSystem cur, SpaceWorld world)
    {
        DrawChartBackdrop(vp, cur);
        float cx = vp.X + vp.Width * 0.5f;

        _font.DrawTextCentered($"COMMANDER {cmd.Name}", cx, vp.Y + 14, 3, C64Palette.Yellow);

        float pad = 26f;
        float gap = 18f;
        float infoW = (vp.Width - pad * 2f - gap) * 0.67f;
        float portW = (vp.Width - pad * 2f - gap) * 0.33f;
        Rectangle infoCard = new(vp.X + pad, vp.Y + 50f, infoW, vp.Height - 72f);
        Rectangle portCard = new(infoCard.X + infoW + gap, infoCard.Y, portW, infoCard.Height);

        Color cardBg = new((byte)8, (byte)12, (byte)22, (byte)208);
        Raylib.DrawRectangleRec(infoCard, cardBg);
        Raylib.DrawRectangleLinesEx(infoCard, 1.5f, C64Palette.PanelEdge);

        float x0 = infoCard.X + 16f;
        float y = infoCard.Y + 12f;
        float colW = (infoCard.Width - 36f) * 0.5f;
        var stType = SpaceWorld.GetStationTypeForSystem(cur);
        string stName = _blueprints[stType].Name.ToUpperInvariant();
        if (stName.Length > 15) stName = stName[..15];
        string storyVal = string.IsNullOrEmpty(cmd.StoryEnding)
            ? $"ACT {Math.Min(8, cmd.StoryAct)}/8 ({cmd.MissionsCompleted})"
            : $"{cmd.StoryEnding} ({cmd.MissionsCompleted})";
        (string k, string v, Color c)[] telemetry =
        [
            ("SYSTEM:", cur.Name, C64Palette.Cyan),
            ("STATION:", stName, C64Palette.LightGrey),
            ("GALAXY:", $"{cmd.GalaxyNumber + 1} | {world.GetCondition().ToString().ToUpperInvariant()}", C64Palette.LightGreen),
            ("FUEL:", $"{cmd.FuelTenths / 10.0:F1}/{cmd.MaxFuelTenths / 10.0:F1} LY", C64Palette.White),
            ("CASH:", MarketDatabase.FormatCredits(cmd.CashTenths), C64Palette.Yellow),
            ("LEGAL:", cmd.LegalStatusText.ToUpperInvariant(), cmd.Status == LegalStatus.Clean ? C64Palette.LightGreen : C64Palette.LightRed),
            ("RATING:", $"{cmd.CombatRating.ToUpperInvariant()} ({cmd.DisplayKills})", C64Palette.Yellow),
            ("CAMPAIGN:", storyVal, C64Palette.Cyan),
            ("MODE:", DifficultyRules.Label(cmd.Difficulty), cmd.Difficulty switch { Difficulty.Hard => C64Palette.LightRed, Difficulty.Normal => C64Palette.Yellow, _ => C64Palette.LightGreen }),
            ("JUMPS:", cmd.WitchspaceSurvived > 0 ? $"{cmd.JumpsMade} ({cmd.WitchspaceSurvived} MISJUMP)" : $"{cmd.JumpsMade}", C64Palette.LightGrey),
            ("STANDING:", cmd.NextStandingReputation > 0
                ? $"{cmd.Standing.ToUpperInvariant()} ({cmd.Reputation}/{cmd.NextStandingReputation})"
                : $"{cmd.Standing.ToUpperInvariant()} ({cmd.Reputation})", C64Palette.LightGreen)
        ];

        // Value column starts after the widest label so long labels (STANDING:, CAMPAIGN:) never overlap.
        float labelW = telemetry.Max(t => _font.MeasureText(t.k, 2)) + 12f;
        for (int i = 0; i < telemetry.Length; i++)
        {
            float tx = x0 + (i % 2) * (colW + 10f);
            float ty = y + (i / 2) * 22f;
            _font.DrawText(telemetry[i].k, tx, ty, 2, C64Palette.LightGrey);
            int valScale = _font.MeasureText(telemetry[i].v, 2) <= colW - labelW ? 2 : 1;
            _font.DrawText(telemetry[i].v, tx + labelW, ty + (valScale == 1 ? 4f : 0f), valScale, telemetry[i].c);
        }

        // Active Accepted Missions Box
        float missY = y + ((telemetry.Length + 1) / 2) * 22f + 10f;
        float missH = Math.Clamp(infoCard.Height * 0.34f, 118f, 165f);
        Rectangle missBox = new(x0, missY, infoCard.Width - 32f, missH);
        Raylib.DrawRectangleRec(missBox, new Color((byte)6, (byte)11, (byte)22, (byte)225));
        Raylib.DrawRectangleLinesEx(missBox, 1.2f, C64Palette.LightBlue);
        _font.DrawText($"ACTIVE ACCEPTED MISSIONS ({cmd.ActiveMissions.Count})   [B: CANTINA LOG]", missBox.X + 8f, missBox.Y + 6f, 2, C64Palette.Yellow);

        if (cmd.ActiveMissions.Count == 0)
        {
            _font.DrawText("NO ACTIVE MISSIONS — VISIT ANY STATION CANTINA [B] TO ACCEPT WORK", missBox.X + 10f, missBox.Y + 34f, 1, C64Palette.Grey);
        }
        else
        {
            float myRow = missBox.Y + 28f;
            int maxRows = Math.Max(3, (int)((missBox.Height - 32f) / 21f));
            for (int i = 0; i < Math.Min(cmd.ActiveMissions.Count, maxRows); i++)
            {
                var am = cmd.ActiveMissions[i];
                Color mc = GetBarArcColor(am.StoryArcId, am.IsStory, !string.IsNullOrEmpty(am.StoryArcId), am.IsReadyToTurnIn);
                string statusTxt = am.GetShortHudStatus(cur.Index);
                string payTxt = MarketDatabase.FormatCredits(am.RewardCreditsTenths);
                int maxLineChars = Math.Max(30, (int)((missBox.Width - 115f) / 8f));
                if (statusTxt.Length > maxLineChars) statusTxt = statusTxt[..maxLineChars];
                _font.DrawText($"* {statusTxt}", missBox.X + 10f, myRow, 1, mc);
                _font.DrawTextRight(payTxt, missBox.X + missBox.Width - 10f, myRow, 1, C64Palette.Yellow);
                myRow += 20f;
            }
            if (cmd.ActiveMissions.Count > maxRows)
                _font.DrawText($"+{cmd.ActiveMissions.Count - maxRows} MORE ACTIVE — PRESS [B] TO INSPECT ALL", missBox.X + 10f, missBox.Y + missBox.Height - 14f, 1, C64Palette.Cyan);
        }

        float eqY = missBox.Y + missBox.Height + 10f;
        _font.DrawText("EQUIPMENT & STORY PERKS:", x0, eqY, 2, C64Palette.Cyan);
        var eqList = new List<string>
        {
            $"FRONT: {CommanderState.LaserName(cmd.Lasers[0]).ToUpperInvariant()}",
            $"REAR:  {CommanderState.LaserName(cmd.Lasers[1]).ToUpperInvariant()}",
            $"LEFT:  {CommanderState.LaserName(cmd.Lasers[2]).ToUpperInvariant()}",
            $"RIGHT: {CommanderState.LaserName(cmd.Lasers[3]).ToUpperInvariant()}"
        };
        if (cmd.HasLargeCargoBay) eqList.Add("LARGE CARGO BAY");
        if (cmd.HasEcm) eqList.Add("E.C.M. SYSTEM");
        if (cmd.HasFuelScoops) eqList.Add("FUEL SCOOPS");
        if (cmd.HasEscapePod) eqList.Add("ESCAPE POD");
        if (cmd.HasEnergyBomb) eqList.Add("ENERGY BOMB");
        if (cmd.HasNavalEnergyUnit) eqList.Add("NAVAL ENERGY UNIT");
        else if (cmd.HasEnergyUnit) eqList.Add("ENERGY UNIT");
        if (cmd.HasDockingComputer) eqList.Add("DOCKING COMPUTER");
        if (cmd.HasShieldEnhancer) eqList.Add("SHIELD ENHANCER (-30% DAMAGE)");
        if (cmd.HasHumanTeleport) eqList.Add($"HUMAN TELEPORT UNIT ({cmd.SurfaceExpeditions} EXPEDITIONS)");
        if (cmd.HasGalacticHyperdrive) eqList.Add("GALACTIC HYPERDRIVE");
        if (cmd.HasRomancePerk) eqList.Add($"CO-PILOT: {MissionEngine.ResolvePartnerName(cmd)} (+SHIELD)");
        if (cmd.HasAstralPerk) eqList.Add("ASTRAL SIGHT (-15% JUMP FUEL)");
        if (cmd.HasDerelictRelic) eqList.Add("STATION ZERO ALLOY (-12% IMPACT)");
        if (cmd.HasVoidHarmonyPerk) eqList.Add("VOID HARMONY (+SCOOP/COOLER)");
        if (cmd.HasCrimsonVaultLoot) eqList.Add("CRIMSON VAULT LEGEND");
        if (cmd.TrumbleCount > 0) eqList.Add($"TRUMBLES: {cmd.TrumbleCount} (HOT SUN CURE)");

        float availEqH = Math.Max(40f, infoCard.Y + infoCard.Height - (eqY + 24f) - 6f);
        int eqScale = eqList.Count <= 10 ? 2 : 1;
        float eqStepY = eqScale == 2 ? 20f : 15f;
        int rowsPerCol = Math.Max(3, (int)(availEqH / eqStepY));
        float colSpacing = MathF.Max(200f, (infoCard.Width - 36f) / Math.Max(2, (eqList.Count + rowsPerCol - 1) / rowsPerCol));
        for (int i = 0; i < eqList.Count; i++)
        {
            float colX = x0 + (i / rowsPerCol) * colSpacing;
            float rowY = eqY + 24f + (i % rowsPerCol) * eqStepY;
            if (colX + 90f <= infoCard.X + infoCard.Width - 6f && rowY + 12f <= infoCard.Y + infoCard.Height - 4f)
                _font.DrawText(eqList[i], colX, rowY, eqScale, C64Palette.White);
        }

        // Right Dynamic Commander Portrait Card
        Raylib.DrawRectangleRec(portCard, cardBg);
        Raylib.DrawRectangleLinesEx(portCard, 1.5f, C64Palette.PanelEdge);
        float pCx = portCard.X + portCard.Width * 0.5f;
        float py = portCard.Y + 12f;
        _font.DrawTextCentered("PILOT RECORD", pCx, py, 2, C64Palette.Cyan);
        py += 24f;

        Color bezelCol = cmd.Status switch
        {
            LegalStatus.Fugitive => C64Palette.LightRed,
            LegalStatus.Offender => C64Palette.Orange,
            _ => cmd.DisplayKills >= 6400 ? C64Palette.Yellow : C64Palette.LightBlue
        };

        float boxSize = MathF.Min(215f, MathF.Min(portCard.Width - 34f, portCard.Height - 170f));
        Rectangle portraitBox = new(pCx - boxSize * 0.5f, py, boxSize, boxSize);
        if (_gallery != null && _gallery.TryGetCommander(cmd, out Texture2D cmdTex))
        {
            AssetGallery.DrawPortraitBezel(cmdTex, portraitBox, bezelCol);
        }
        else
        {
            Raylib.DrawRectangleRec(portraitBox, C64Palette.Black);
            Raylib.DrawRectangleLinesEx(portraitBox, 1.5f, bezelCol);
        }
        py += boxSize + 12f;

        string statusTitle = AssetGallery.ResolveCommanderStatusTitle(cmd);
        Rectangle badge = new(portCard.X + 16f, py, portCard.Width - 32f, 24f);
        Raylib.DrawRectangleRec(badge, C64Palette.WithAlpha(bezelCol, 32));
        Raylib.DrawRectangleLinesEx(badge, 1f, bezelCol);
        _font.DrawTextCentered(statusTitle, pCx, badge.Y + 5f, 2, bezelCol);
        py += 32f;

        string genderTag = cmd.Gender == CommanderGender.Female ? "FEMALE" : "MALE";
        _font.DrawTextCentered($"{cmd.Name} ({genderTag})", pCx, py, 2, C64Palette.White);
        py += 28f;

        Rectangle renameBtn = new(portCard.X + 16f, py, portCard.Width - 32f, 28f);
        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool hover = Raylib.CheckCollisionPointRec(mouse, renameBtn);

        if (!StatusRenameActive && ((click && hover) || Raylib.IsKeyPressed(KeyboardKey.N)))
        {
            StatusRenameActive = true;
            while (Raylib.GetCharPressed() > 0) { } // Flush hotkey 'n' before typing
        }
        else if (StatusRenameActive)
        {
            string buf = cmd.Name;
            string fallback = cmd.Gender == CommanderGender.Female ? "NOVA" : "JASON";
            if (ProcessCallsignTyping(ref buf, fallback))
            {
                StatusRenameActive = false;
            }
            cmd.Name = buf;
        }

        Raylib.DrawRectangleRec(renameBtn, StatusRenameActive ? C64Palette.Blue : (hover ? C64Palette.DarkGrey : C64Palette.Black));
        Raylib.DrawRectangleLinesEx(renameBtn, 1.5f, StatusRenameActive ? C64Palette.Yellow : C64Palette.PanelEdge);
        string rTxt = StatusRenameActive ? $"NAME: {cmd.Name}_" : "[N] RENAME PILOT";
        _font.DrawTextCentered(rTxt, pCx, renameBtn.Y + 6f, 2, StatusRenameActive ? C64Palette.Yellow : C64Palette.Cyan);
    }

    private static bool ProcessCallsignTyping(ref string nameBuffer, string fallbackDefault)
    {
        int key = Raylib.GetCharPressed();
        while (key > 0)
        {
            char ch = char.ToUpperInvariant((char)key);
            if (((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '-') && nameBuffer.Length < 14)
                nameBuffer += ch;
            key = Raylib.GetCharPressed();
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Backspace) && nameBuffer.Length > 0)
            nameBuffer = nameBuffer[..^1];

        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.Escape))
        {
            nameBuffer = string.IsNullOrWhiteSpace(nameBuffer) ? fallbackDefault : nameBuffer.Trim();
            return true;
        }
        return false;
    }

    public void RenderCargoAndSaveScreen(Rectangle vp, CommanderState cmd, string savesDir, Action<CommanderState> onLoadCommander, AudioSynth audio)
    {
        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);
        float cx = vp.X + vp.Width * 0.5f;
        float x0 = vp.X + 48;

        _font.DrawTextCentered("CARGO HOLD & COMMANDER DISK", cx, vp.Y + 14, 3, C64Palette.Yellow);
        _font.DrawText($"HOLD: {cmd.UsedCargoTonnes}/{cmd.CargoCapacityTonnes}t   FUEL: {cmd.FuelTenths / 10.0:F1} LY   CASH: {MarketDatabase.FormatCredits(cmd.CashTenths)}",
            x0, vp.Y + 52, 2, C64Palette.Cyan);

        // Cargo list on left
        float cy = vp.Y + 86;
        int shown = 0;
        for (int i = 0; i < cmd.CargoHold.Length; i++)
        {
            if (cmd.CargoHold[i] <= 0) continue;
            var spec = MarketDatabase.Commodities[i];
            _font.DrawText($"{spec.Name.ToUpperInvariant(),-16} {cmd.CargoHold[i]}{spec.UnitSuffix}", x0, cy + shown * 22, 2, C64Palette.White);
            shown++;
        }
        if (shown == 0)
            _font.DrawText("CARGO HOLD IS EMPTY", x0, cy, 2, C64Palette.Grey);

        // Save / Load Panel on right
        float sx = vp.X + vp.Width * 0.52f;
        _font.DrawText("SAVE / LOAD COMMANDER:", sx, vp.Y + 86, 2, C64Palette.LightGreen);

        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);

        Rectangle saveBtn = new(sx, vp.Y + 120, 320, 32);
        bool saveHover = Raylib.CheckCollisionPointRec(mouse, saveBtn);
        Raylib.DrawRectangleRec(saveBtn, saveHover ? C64Palette.Blue : C64Palette.PanelBg);
        Raylib.DrawRectangleLinesEx(saveBtn, 2f, C64Palette.Yellow);
        _font.DrawText($"SAVE '{cmd.Name}' [S]", saveBtn.X + 14, saveBtn.Y + 8, 2, C64Palette.Yellow);
        if ((click && saveHover) || Raylib.IsKeyPressed(KeyboardKey.S))
        {
            string path = Path.Combine(savesDir, $"{cmd.Name.ToLowerInvariant()}.json");
            cmd.SaveToFile(path);
            SetSaveBanner($"SAVED TO {Path.GetFileName(path).ToUpperInvariant()}");
            audio.PlayDockChime();
        }

        Directory.CreateDirectory(savesDir);
        string[] files = Directory.GetFiles(savesDir, "*.json");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        float listTop = vp.Y + 198f;
        float listBottom = vp.Y + vp.Height - 44f;
        float rowH = 30f;
        int maxVisible = Math.Max(4, (int)((listBottom - listTop) / rowH));
        int maxScroll = Math.Max(0, files.Length - maxVisible);
        float panelW = MathF.Min(500f, vp.X + vp.Width - sx - 28f);

        if (mouse.X >= sx - 8f)
        {
            float wheel = Raylib.GetMouseWheelMove();
            if (MathF.Abs(wheel) > 0.01f)
                _saveScrollOffset -= Math.Sign(wheel) * 2;
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Up)) _saveScrollOffset--;
        if (Raylib.IsKeyPressed(KeyboardKey.Down)) _saveScrollOffset++;
        if (Raylib.IsKeyPressed(KeyboardKey.PageUp)) _saveScrollOffset -= maxVisible;
        if (Raylib.IsKeyPressed(KeyboardKey.PageDown)) _saveScrollOffset += maxVisible;
        _saveScrollOffset = Math.Clamp(_saveScrollOffset, 0, maxScroll);

        int firstIdx = files.Length == 0 ? 0 : _saveScrollOffset + 1;
        int lastIdx = Math.Min(files.Length, _saveScrollOffset + maxVisible);
        string listHdr = files.Length > maxVisible
            ? $"SAVED COMMANDERS ({firstIdx}-{lastIdx} OF {files.Length} | WHEEL/UP/DOWN):"
            : $"SAVED COMMANDERS ({files.Length} FILES - CLICK TO LOAD):";
        _font.DrawText(listHdr, sx, vp.Y + 172, 2, C64Palette.LightGrey);

        float btnW = files.Length > maxVisible ? panelW - 14f : panelW;
        for (int row = 0; row < maxVisible && _saveScrollOffset + row < files.Length; row++)
        {
            int idx = _saveScrollOffset + row;
            Rectangle fBtn = new(sx, listTop + row * rowH, btnW, rowH - 3f);
            bool fHover = Raylib.CheckCollisionPointRec(mouse, fBtn);
            Raylib.DrawRectangleRec(fBtn, fHover ? C64Palette.Blue : C64Palette.PanelBg);
            Raylib.DrawRectangleLinesEx(fBtn, 1f, fHover ? C64Palette.Yellow : C64Palette.PanelEdge);
            string label = Path.GetFileNameWithoutExtension(files[idx]).ToUpperInvariant();
            int fScale = _font.MeasureText(label, 2) + 18 <= fBtn.Width ? 2 : 1;
            _font.DrawText(label, fBtn.X + 10, fBtn.Y + (fBtn.Height - 8f * fScale) * 0.5f, fScale, fHover ? C64Palette.Yellow : C64Palette.Cyan);
            if (click && fHover)
            {
                var loaded = CommanderState.LoadFromFile(files[idx]);
                onLoadCommander(loaded);
                SetSaveBanner($"LOADED {label}");
                audio.PlayDockChime();
            }
        }
        if (files.Length > maxVisible)
        {
            float trackX = sx + btnW + 6f;
            float trackH = Math.Max(40f, maxVisible * rowH - 4f);
            Raylib.DrawRectangle((int)trackX, (int)listTop, 5, (int)trackH, C64Palette.DarkGrey);
            float thumbH = MathF.Max(18f, trackH * (maxVisible / (float)files.Length));
            float thumbY = listTop + (maxScroll > 0 ? (_saveScrollOffset / (float)maxScroll) * (trackH - thumbH) : 0f);
            Raylib.DrawRectangle((int)trackX, (int)thumbY, 5, (int)thumbH, C64Palette.Cyan);
        }

        if (!string.IsNullOrEmpty(SaveStatusBanner))
            _font.DrawTextCentered(SaveStatusBanner, cx, vp.Y + vp.Height - 30, 2, C64Palette.LightGreen);
    }

    public void RenderHelpOverlay(int w, int h)
    {
        if (!ShowHelpOverlay) return;
        Rectangle box = new(w * 0.14f, h * 0.12f, w * 0.72f, h * 0.76f);
        Raylib.DrawRectangleRec(box, C64Palette.WithAlpha(C64Palette.Black, 240));
        Raylib.DrawRectangleLinesEx(box, 3f, C64Palette.Yellow);

        float cx = w * 0.5f;
        _font.DrawTextCentered("ALITE - FLIGHT & TRADING CONTROLS", cx, box.Y + 18, 2, C64Palette.Yellow);

        string[] lines =
        [
            "W / S or UP / DOWN    : PITCH DIVE / CLIMB",
            "A / D or LEFT / RIGHT : ROLL LEFT / RIGHT",
            "SPACE / SHIFT / WHEEL : THROTTLE UP / DOWN",
            "CTRL / F / L-CLICK    : FIRE LASER",
            "1 - 4 / 5 / K         : COCKPIT VIEWS / 3RD-PERSON CHASE CAM",
            "V / R-CLICK / BTN     : TOGGLE MOUSE STEERING ON / OFF",
            "O                     : CYCLE STYLE (REALISTIC-VIBRANT-WIRE)",
            "I                     : SHIP MODELS (REMASTERED / CLASSIC)",
            "T / M / U             : TARGET / FIRE / UNARM MISSILE",
            "E                     : ACTIVATE E.C.M. SYSTEM",
            "TAB                   : DETONATE ENERGY BOMB",
            "C                     : DOCKING COMPUTER (IN SAFE ZONE)",
            "J                     : IN-SYSTEM FAST JUMP",
            "H / G                 : HYPERSPACE / GALACTIC HYPERSPACE",
            "B / F1 - F9           : CANTINA MISSIONS, LAUNCH, MARKET, EQUIP, CHARTS, SAVE",
            "F10 / F11 / F12       : MUTE AUDIO / CRT SCANLINES / THIS HELP",
            "ALT + ENTER           : FULLSCREEN / WINDOW"
        ];
        for (int i = 0; i < lines.Length; i++)
            _font.DrawText(lines[i], box.X + 34, box.Y + 60 + i * 26, 2, i % 2 == 0 ? C64Palette.Cyan : C64Palette.White);

        _font.DrawTextCentered("PRESS [F12] OR [ESC] TO CLOSE", cx, box.Y + box.Height - 34, 2, C64Palette.LightGreen);
    }

    public void RenderMissionCompletionModal(int w, int h, AudioSynth audio, Action<MissionCompletionRecord>? onAccepted = null)
    {
        if (_completionQueue.Count == 0) return;
        var rec = _completionQueue.Peek();

        Raylib.DrawRectangle(0, 0, w, h, new Color((byte)2, (byte)4, (byte)10, (byte)215));

        float boxW = MathF.Min(980f, w * 0.80f);
        float boxH = MathF.Min(560f, h * 0.74f);
        Rectangle box = new((w - boxW) * 0.5f, (h - boxH) * 0.5f, boxW, boxH);
        Color accent = GetBarArcColor(rec.StoryArcId, rec.IsStory, !string.IsNullOrEmpty(rec.StoryArcId), readyToTurnIn: false);

        Raylib.DrawRectangleRec(box, new Color((byte)9, (byte)14, (byte)28, (byte)250));
        Raylib.DrawRectangleLinesEx(box, 3f, accent);

        float cx = box.X + box.Width * 0.5f;
        string hdr = _completionQueue.Count > 1
            ? $"MISSION DEBRIEF  (1 OF {_completionQueue.Count})"
            : "MISSION ACCOMPLISHED!";
        _font.DrawTextCentered(hdr, cx, box.Y + 14f, 3, C64Palette.Yellow);
        _font.DrawTextCentered($"{rec.CategoryTag}  {rec.Title}", cx, box.Y + 46f, 2, accent);

        float pad = 24f;
        float artSize = MathF.Min(245f, boxH - 165f);
        Rectangle artBox = new(box.X + pad, box.Y + 80f, artSize, artSize);
        if (_gallery != null && _gallery.TryGetMission(rec.ArtKey, out Texture2D artTex, rec.ArtVariantSeed))
            AssetGallery.DrawPortraitBezel(artTex, artBox, accent);
        else
            Raylib.DrawRectangleLinesEx(artBox, 2f, accent);

        float tx = artBox.X + artBox.Width + 22f;
        float tw = box.X + box.Width - pad - tx;
        float ty = box.Y + 80f;

        _font.DrawText("WHAT HAPPENED:", tx, ty, 2, C64Palette.Cyan);
        ty += 22f;
        ty = DrawWrappedText(rec.WhatHappened, tx, ty, tw, 2, 20f, C64Palette.White, false) + 12f;

        _font.DrawText("MISSION EXPLANATION & NEXT STEP:", tx, ty, 2, C64Palette.LightGreen);
        ty += 22f;
        ty = DrawWrappedText(rec.Explanation, tx, ty, tw, 2, 20f, C64Palette.LightGrey, false) + 14f;

        float rwBoxH = MathF.Max(64f, (box.Y + box.Height - 66f) - ty);
        Rectangle rwBox = new(tx, ty, tw, MathF.Min(rwBoxH, 24f + rec.RewardLines.Count * 20f));
        Raylib.DrawRectangleRec(rwBox, new Color((byte)12, (byte)24, (byte)46, (byte)230));
        Raylib.DrawRectangleLinesEx(rwBox, 1.5f, C64Palette.Yellow);
        _font.DrawText("REWARDS & UNLOCKS:", rwBox.X + 10f, rwBox.Y + 6f, 1, C64Palette.Yellow);
        for (int i = 0; i < rec.RewardLines.Count; i++)
        {
            float ly = rwBox.Y + 22f + i * 19f;
            if (ly + 14f <= rwBox.Y + rwBox.Height - 4f)
                _font.DrawText($"+ {rec.RewardLines[i]}", rwBox.X + 12f, ly, 1, C64Palette.LightGreen);
        }

        string okLabel = string.IsNullOrWhiteSpace(rec.AcceptButtonLabel) ? "[ OK - CONTINUE ]" : rec.AcceptButtonLabel;
        float btnW = MathF.Min(boxW - 60f, MathF.Max(270f, _font.MeasureText(okLabel, 2) + 36f));
        Rectangle okBtn = new(cx - btnW * 0.5f, box.Y + box.Height - 50f, btnW, 36f);
        Vector2 mouse = Raylib.GetMousePosition();
        bool hover = Raylib.CheckCollisionPointRec(mouse, okBtn);
        Raylib.DrawRectangleRec(okBtn, hover ? C64Palette.Green : C64Palette.Blue);
        Raylib.DrawRectangleLinesEx(okBtn, 2f, C64Palette.Yellow);
        _font.DrawTextCentered(okLabel, cx, okBtn.Y + 10f, 2, C64Palette.Yellow);

        if ((hover && Raylib.IsMouseButtonPressed(MouseButton.Left))
            || Raylib.IsKeyPressed(KeyboardKey.Enter)
            || Raylib.IsKeyPressed(KeyboardKey.Space))
        {
            var accepted = _completionQueue.Dequeue();
            audio.PlayDockChime();
            onAccepted?.Invoke(accepted);
        }
    }

    public void RenderScanlines(int w, int h)
    {
        if (!ShowScanlines) return;
        for (int y = 0; y < h; y += 3)
        {
            Raylib.DrawLine(0, y, w, y, C64Palette.Scanline);
        }
    }
}
