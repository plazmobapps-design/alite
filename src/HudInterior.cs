using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>Interior screen for the special docks: scene art, host, menu, and the four minigames.</summary>
public sealed partial class HudRenderer
{
    private PoiVisit? _poiVisit;
    private int _btnHotkey;

    /// <summary>Call when docking at a special dock so the visit starts fresh.</summary>
    public void ResetPoiVisit() => _poiVisit = null;

    public PoiVisit? CurrentPoiVisit => _poiVisit;

    private static readonly string[] AudienceLines =
    [
        "\"YOUR GRACE'S WISDOM IS SPOKEN OF IN EVERY PORT.\"",
        "\"PLAINLY? THE TRUTH IS NOT ALWAYS FLATTERING.\"",
        "A QUICK QUIP THAT SETS THE COURTIERS GIGGLING."
    ];

    private bool InteriorButton(Rectangle r, string label, string detail, bool enabled, Color accent)
    {
        _btnHotkey++;
        Vector2 m = Raylib.GetMousePosition();
        bool hover = enabled && Raylib.CheckCollisionPointRec(m, r);
        Raylib.DrawRectangleRec(r, hover ? new Color((byte)28, (byte)48, (byte)70, (byte)235) : new Color((byte)12, (byte)16, (byte)28, (byte)225));
        Raylib.DrawRectangleLinesEx(r, hover ? 2f : 1.2f, enabled ? accent : C64Palette.DarkGrey);
        string key = _btnHotkey <= 9 ? $"[{_btnHotkey}] " : "";
        string text = key + label;
        int scale = _font.MeasureText(text, 2) + 16 <= r.Width ? 2 : 1;
        Color fg = enabled ? C64Palette.White : C64Palette.Grey;
        float ty = string.IsNullOrEmpty(detail) ? r.Y + (r.Height - 8f * scale) * 0.5f : r.Y + 5f;
        _font.DrawText(text, r.X + 8f, ty, scale, fg);
        if (!string.IsNullOrEmpty(detail) && r.Height >= 34f)
        {
            string d = detail;
            while (d.Length > 4 && _font.MeasureText(d, 1) > r.Width - 16f) d = d[..^4] + "...";
            _font.DrawText(d.ToUpperInvariant(), r.X + 8f, r.Y + r.Height - 13f, 1, enabled ? C64Palette.LightGrey : C64Palette.DarkGrey);
        }
        bool keyHit = enabled && _btnHotkey <= 9 && Raylib.IsKeyPressed(KeyboardKey.One + (_btnHotkey - 1));
        return keyHit || (hover && Raylib.IsMouseButtonPressed(MouseButton.Left));
    }

    private void DrawDie(Rectangle r, int value, bool held, Color col)
    {
        Raylib.DrawRectangleRounded(r, 0.18f, 6, held ? new Color((byte)70, (byte)60, (byte)20, (byte)255) : new Color((byte)230, (byte)226, (byte)210, (byte)255));
        Raylib.DrawRectangleRoundedLinesEx(r, 0.18f, 6, held ? 3f : 1.5f, held ? C64Palette.Yellow : col);
        Color pip = held ? C64Palette.Yellow : new Color((byte)30, (byte)24, (byte)20, (byte)255);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, o = r.Width * 0.27f, pr = r.Width * 0.08f;
        void P(float dx, float dy) => Raylib.DrawCircle((int)(cx + dx), (int)(cy + dy), pr, pip);
        if (value is 1 or 3 or 5) P(0, 0);
        if (value >= 2) { P(-o, -o); P(o, o); }
        if (value >= 4) { P(o, -o); P(-o, o); }
        if (value == 6) { P(-o, 0); P(o, 0); }
    }

    public void RenderInteriorScreen(Rectangle vp, CommanderState cmd, StarSystem sys, StarSystem[] systems, SpaceWorld world, AudioSynth audio)
    {
        if (_poiVisit == null || _poiVisit.Sys.Index != sys.Index || _poiVisit.Kind != world.DockedPoi)
            _poiVisit = PoiEngine.Begin(cmd, sys, systems, world.DockedPoi);
        var v = _poiVisit;
        _btnHotkey = 0;

        Raylib.DrawRectangleRec(vp, C64Palette.DeepSpace);

        // Scene art (left)
        Rectangle art = new(vp.X + 10f, vp.Y + 10f, MathF.Floor(vp.Width * 0.52f), vp.Height - 20f);
        if (_gallery != null && _gallery.TryGetInterior(PointsOfInterest.InteriorKey(v.Kind), out Texture2D sceneTex, PointsOfInterest.Hash(sys)))
            AssetGallery.DrawBackgroundCover(sceneTex, art, 20);
        Raylib.DrawRectangleLinesEx(art, 2f, SpaceWorld.PoiColor);
        Raylib.DrawRectangle((int)art.X, (int)art.Y, (int)art.Width, 46, new Color((byte)0, (byte)0, (byte)0, (byte)170));
        _font.DrawText(PointsOfInterest.KindLabel(v.Kind), art.X + 10f, art.Y + 6f, 1, SpaceWorld.PoiColor);
        _font.DrawText(v.Title, art.X + 10f, art.Y + 20f, _font.MeasureText(v.Title, 2) + 20 < art.Width ? 2 : 1, C64Palette.Yellow);
        Raylib.DrawRectangle((int)art.X, (int)(art.Y + art.Height - 24), (int)art.Width, 24, new Color((byte)0, (byte)0, (byte)0, (byte)170));
        _font.DrawText($"{sys.Name.ToUpperInvariant()} SYSTEM  |  [F1] OR [SPACE] TO LAUNCH", art.X + 10f, art.Y + art.Height - 17f, 1, C64Palette.LightGrey);

        // Host + menu (right)
        float rx = art.X + art.Width + 14f;
        float rw = vp.X + vp.Width - rx - 10f;
        float ry = vp.Y + 12f;
        if (!string.IsNullOrEmpty(v.HostKey) && _gallery != null && _gallery.TryGetInterior(v.HostKey, out Texture2D hostTex))
        {
            float ps = Math.Clamp(vp.Height * 0.22f, 90f, 140f);
            AssetGallery.DrawPortraitBezel(hostTex, new Rectangle(rx, ry, ps, ps), SpaceWorld.PoiColor);
            _font.DrawText(v.HostName.ToUpperInvariant(), rx + ps + 10f, ry + 4f, 2, C64Palette.LightGreen);
            _font.DrawText(MarketDatabase.FormatCredits(cmd.CashTenths), rx + ps + 10f, ry + 28f, 2, C64Palette.Yellow);
            _font.DrawText($"HOLD {cmd.UsedCargoTonnes}/{cmd.CargoCapacityTonnes}T  FUEL {(cmd.FuelTenths / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} LY", rx + ps + 10f, ry + 52f, 1, C64Palette.LightGrey);
            DrawWrappedText(v.Greeting, rx + ps + 10f, ry + 70f, rw - ps - 10f, 1, 12f, C64Palette.White, false);
            ry += ps + 12f;
        }
        else
        {
            _font.DrawText(MarketDatabase.FormatCredits(cmd.CashTenths), rx, ry, 2, C64Palette.Yellow);
            _font.DrawText($"HOLD {cmd.UsedCargoTonnes}/{cmd.CargoCapacityTonnes}T", rx + rw - _font.MeasureText($"HOLD {cmd.UsedCargoTonnes}/{cmd.CargoCapacityTonnes}T", 2), ry, 2, C64Palette.LightGrey);
            ry = DrawWrappedText(v.Greeting, rx, ry + 28f, rw, 1, 12f, C64Palette.White, false) + 10f;
        }

        float resultH = 64f;
        Rectangle area = new(rx, ry, rw, vp.Y + vp.Height - 10f - resultH - 8f - ry);
        bool acted = false;

        if (v.ChoosingStake) acted = RenderStakePicker(v, cmd, area);
        else if (v.Bones != null) acted = RenderBones(v, cmd, area);
        else if (v.Audience != null) acted = RenderAudience(v, cmd, area);
        else if (v.Crawl != null) acted = RenderCrawl(v, cmd, area);
        else if (v.Haggle != null) acted = RenderHaggle(v, cmd, area);
        else if (v.Resonance != null) acted = RenderResonance(v, cmd, area);
        else
        {
            var opts = PoiEngine.Options(v, cmd);
            float bh = Math.Clamp((area.Height - 6f * opts.Count) / Math.Max(1, opts.Count), 34f, 52f);
            float by = area.Y;
            foreach (var o in opts)
            {
                if (InteriorButton(new Rectangle(rx, by, rw, bh), o.Label, o.Detail, o.Enabled, SpaceWorld.PoiColor))
                {
                    PoiEngine.Choose(v, cmd, o.Id);
                    acted = true;
                }
                by += bh + 6f;
            }
        }
        if (acted) audio.PlayBeep(700f);

        // Result box
        Rectangle res = new(rx, vp.Y + vp.Height - 10f - resultH, rw, resultH);
        Raylib.DrawRectangleRec(res, new Color((byte)6, (byte)10, (byte)18, (byte)235));
        Raylib.DrawRectangleLinesEx(res, 1f, C64Palette.PanelEdge);
        if (!string.IsNullOrEmpty(v.LastResult))
            DrawWrappedText(v.LastResult, res.X + 8f, res.Y + 6f, res.Width - 16f, 1, 12f, C64Palette.Yellow, false);
    }

    private bool RenderStakePicker(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        _font.DrawText("HERMIT'S BONES - CHOOSE A STAKE", a.X, a.Y, 2, C64Palette.Yellow);
        float y = a.Y + 30f;
        foreach (long cr in new long[] { 10, 50, 200 })
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width, 40f), $"STAKE {cr} CR", "", cmd.CashTenths >= cr * 10, SpaceWorld.PoiColor))
            { PoiEngine.StartBones(v, cmd, cr * 10); return true; }
            y += 46f;
        }
        if (InteriorButton(new Rectangle(a.X, y, a.Width, 40f), "BACK", "", true, C64Palette.Grey))
        { v.ChoosingStake = false; v.LastResult = ""; return true; }
        return false;
    }

    private bool RenderBones(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        var g = v.Bones!;
        _font.DrawText($"STAKE {MarketDatabase.FormatCredits(g.StakeTenths)}", a.X, a.Y, 2, C64Palette.Yellow);
        float ds = Math.Clamp(a.Width / 6f, 44f, 64f);
        float y = a.Y + 28f;
        _font.DrawText("YOU", a.X, y + ds * 0.4f, 2, C64Palette.LightGreen);
        Vector2 mouse = Raylib.GetMousePosition();
        for (int i = 0; i < 3; i++)
        {
            Rectangle d = new(a.X + 60f + i * (ds + 12f), y, ds, ds);
            DrawDie(d, g.Player[i], g.Hold[i] && !g.Done, C64Palette.LightGreen);
            if (!g.Done && !g.Rerolled && Raylib.IsMouseButtonPressed(MouseButton.Left) && Raylib.CheckCollisionPointRec(mouse, d))
                g.Hold[i] = !g.Hold[i];
        }
        _font.DrawText(BonesLabel(g.Player), a.X + 60f + 3 * (ds + 12f), y + ds * 0.4f, 1, C64Palette.LightGreen);
        y += ds + 14f;
        if (g.Done)
        {
            _font.DrawText("HOST", a.X, y + ds * 0.4f, 2, C64Palette.Orange);
            for (int i = 0; i < 3; i++)
                DrawDie(new Rectangle(a.X + 60f + i * (ds + 12f), y, ds, ds), g.Host[i], false, C64Palette.Orange);
            _font.DrawText(BonesLabel(g.Host), a.X + 60f + 3 * (ds + 12f), y + ds * 0.4f, 1, C64Palette.Orange);
        }
        else
            _font.DrawText(g.Rerolled ? "NO MORE RE-ROLLS. STAND TO SEE THE HOST'S BONES." : "CLICK DICE TO HOLD, THEN RE-ROLL THE REST ONCE.", a.X, y + 10f, 1, C64Palette.LightGrey);
        y += ds + 16f;

        if (!g.Done)
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width * 0.48f, 40f), "RE-ROLL", "", !g.Rerolled, SpaceWorld.PoiColor)) { g.Reroll(); return true; }
            if (InteriorButton(new Rectangle(a.X + a.Width * 0.52f, y, a.Width * 0.48f, 40f), "STAND", "", true, C64Palette.Yellow)) { PoiEngine.StandBones(v, cmd); return true; }
        }
        else
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width * 0.48f, 40f), "PLAY AGAIN", "", cmd.CashTenths >= 100, SpaceWorld.PoiColor)) { v.Bones = null; v.ChoosingStake = true; return true; }
            if (InteriorButton(new Rectangle(a.X + a.Width * 0.52f, y, a.Width * 0.48f, 40f), "LEAVE THE TABLE", "", true, C64Palette.Grey)) { v.Bones = null; return true; }
        }
        return false;
    }

    private static string BonesLabel(int[] d)
    {
        int s = BonesGame.Score(d);
        return s >= 300 ? "TRIPLE!" : s >= 200 ? "PAIR" : $"TOTAL {s}";
    }

    private bool RenderAudience(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        var g = v.Audience!;
        _font.DrawText($"ROYAL AUDIENCE - EXCHANGE {Math.Min(g.Round + 1, AudienceGame.Rounds)}/{AudienceGame.Rounds}   FAVOUR {g.Score}", a.X, a.Y, 1, C64Palette.Yellow);
        float y = a.Y + 18f;
        if (!string.IsNullOrEmpty(g.LastReaction))
            y = DrawWrappedText(g.LastReaction, a.X, y, a.Width, 1, 12f, C64Palette.LightGreen, false) + 4f;
        if (g.Done)
        {
            y = DrawWrappedText("THE NOBLE CONSIDERS YOU IN SILENCE...", a.X, y + 6f, a.Width, 2, 20f, C64Palette.White, false) + 10f;
            if (InteriorButton(new Rectangle(a.X, y, a.Width, 44f), "AWAIT THE VERDICT", "", true, C64Palette.Yellow)) { PoiEngine.FinishAudience(v, cmd); return true; }
            return false;
        }
        y = DrawWrappedText(g.MoodHint, a.X, y, a.Width, 1, 12f, C64Palette.Cyan, false) + 4f;
        y = DrawWrappedText(g.Prompt, a.X, y, a.Width, 2, 20f, C64Palette.White, false) + 8f;
        float bh = Math.Clamp((a.Y + a.Height - y - 12f) / 3f, 36f, 50f);
        for (int i = 0; i < 3; i++)
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width, bh), AudienceGame.Answers[i], AudienceLines[i], true, SpaceWorld.PoiColor)) { g.Answer(i); return true; }
            y += bh + 6f;
        }
        return false;
    }

    private bool RenderCrawl(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        var g = v.Crawl!;
        float y = a.Y;
        _font.DrawText($"DECK {g.Depth}   LOOT {g.LootTotalTonnes}T{(g.LootCreditsTenths > 0 ? " + " + MarketDatabase.FormatCredits(g.LootCreditsTenths) : "")}", a.X, y, 1, C64Palette.Yellow);
        y += 14f;
        // Oxygen bar
        Rectangle bar = new(a.X, y, a.Width, 14f);
        Raylib.DrawRectangleRec(bar, C64Palette.Black);
        Color o2c = g.Oxygen > 50f ? C64Palette.LightGreen : g.Oxygen > 25f ? C64Palette.Yellow : C64Palette.LightRed;
        Raylib.DrawRectangle((int)bar.X, (int)bar.Y, (int)(bar.Width * g.Oxygen / 100f), (int)bar.Height, o2c);
        Raylib.DrawRectangleLinesEx(bar, 1f, C64Palette.PanelEdge);
        _font.DrawText($"O2 {(int)g.Oxygen}%", bar.X + 6f, bar.Y + 3f, 1, C64Palette.Black);
        y += 20f;
        foreach (var line in g.Log.TakeLast(3))
        {
            _font.DrawText(line.Length > 60 ? line[..60] : line, a.X, y, 1, C64Palette.LightGrey);
            y += 12f;
        }
        y += 6f;
        if (g.Done)
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width, 44f), "BACK TO YOUR SHIP", "", true, C64Palette.Yellow)) { PoiEngine.FinishCrawl(v, cmd); return true; }
            return false;
        }
        float bh = Math.Clamp((a.Y + a.Height - y - 56f) / 3f, 34f, 48f);
        for (int i = 0; i < 3; i++)
        {
            if (InteriorButton(new Rectangle(a.X, y, a.Width, bh), CrawlGame.DoorHint(g.Doors[i]), $"COSTS {(int)g.MoveCost} O2", true, SpaceWorld.PoiColor)) { g.Enter(i); return true; }
            y += bh + 6f;
        }
        if (InteriorButton(new Rectangle(a.X, y, a.Width, 44f), "HEAD BACK TO THE AIRLOCK", $"COSTS {(int)g.ReturnCost} O2 - KEEPS YOUR LOOT", true, C64Palette.Yellow)) { g.Return(); return true; }
        return false;
    }

    private static readonly Color[] GlyphColors =
    [
        new(90, 255, 140, 255), new(170, 120, 255, 255), new(255, 200, 80, 255), new(80, 200, 255, 255)
    ];
    private static readonly string[] GlyphNames = ["LIFE", "MEMORY", "SUN", "VOID"];

    private void DrawGlyph(Rectangle r, int g, bool lit)
    {
        Color c = GlyphColors[g];
        Vector2 ctr = new(r.X + r.Width / 2f, r.Y + r.Height / 2f);
        float rad = MathF.Min(r.Width, r.Height) * 0.36f;
        if (lit) Raylib.DrawPoly(ctr, 8, rad * 1.25f, 22.5f, C64Palette.WithAlpha(c, 90));
        Raylib.DrawPoly(ctr, 8, rad, 22.5f, lit ? c : C64Palette.WithAlpha(c, 70));
        Raylib.DrawPolyLinesEx(ctr, 8, rad, 22.5f, 2f, c);
        // inner sign per glyph
        Color ink = lit ? C64Palette.Black : c;
        switch (g)
        {
            case 0: Raylib.DrawCircleLines((int)ctr.X, (int)ctr.Y, rad * 0.45f, ink); break;
            case 1: Raylib.DrawPolyLines(ctr, 3, rad * 0.55f, -90f, ink); break;
            case 2: Raylib.DrawPolyLines(ctr, 4, rad * 0.5f, 45f, ink); break;
            default: Raylib.DrawLineEx(ctr - new Vector2(rad * 0.45f, 0f), ctr + new Vector2(rad * 0.45f, 0f), 2f, ink);
                     Raylib.DrawLineEx(ctr - new Vector2(0f, rad * 0.45f), ctr + new Vector2(0f, rad * 0.45f), 2f, ink); break;
        }
    }

    private bool RenderResonance(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        var g = v.Resonance!;
        g.Update(Raylib.GetFrameTime());
        float y = a.Y;
        _font.DrawText($"RESONANCE - VERSE {g.RoundsCleared + 1}/{ResonanceGame.MaxRounds}   NOTES {g.Sequence.Count}", a.X, y, 1, C64Palette.Yellow);
        y += 16f;
        string status = g.Done
            ? (g.Failed ? "A WRONG NOTE - THE SONG BREAKS." : "THE WHOLE CHORUS SINGS WITH YOU!")
            : g.Showing ? "LISTEN... THE HIVE IS SINGING." : $"YOUR TURN: NOTE {g.InputPos + 1} OF {g.Sequence.Count}";
        _font.DrawText(status, a.X, y, 2, g.Showing ? C64Palette.Cyan : C64Palette.LightGreen);
        y += 30f;

        float gs = Math.Clamp((a.Width - 30f) / 4f, 60f, 110f);
        int sounding = g.SoundingGlyph;
        bool clicked = false;
        Vector2 mouse = Raylib.GetMousePosition();
        for (int i = 0; i < ResonanceGame.Glyphs; i++)
        {
            Rectangle r = new(a.X + i * (gs + 10f), y, gs, gs);
            bool hover = !g.Showing && !g.Done && Raylib.CheckCollisionPointRec(mouse, r);
            DrawGlyph(r, i, sounding == i || hover);
            _font.DrawTextCentered($"[{i + 1}] {GlyphNames[i]}", r.X + r.Width / 2f, r.Y + r.Height + 4f, 1, GlyphColors[i]);
            bool press = !g.Showing && !g.Done
                && ((hover && Raylib.IsMouseButtonPressed(MouseButton.Left)) || Raylib.IsKeyPressed(KeyboardKey.One + i));
            if (press) { g.Press(i); clicked = true; }
        }
        y += gs + 24f;
        // progress pips for the current song
        for (int i = 0; i < g.Sequence.Count; i++)
        {
            Color pc = i < g.InputPos ? GlyphColors[g.Sequence[i]] : C64Palette.DarkGrey;
            Raylib.DrawPoly(new Vector2(a.X + 8f + i * 18f, y + 6f), 8, 6f, 22.5f, pc);
        }
        y += 22f;
        if (g.Done)
        {
            _btnHotkey = 4;   // keep glyph keys 1-4 free; the button uses [5]
            if (InteriorButton(new Rectangle(a.X, y, a.Width, 44f), "RECEIVE THE CHORUS'S GIFT", "", true, C64Palette.Yellow)) { PoiEngine.FinishResonance(v, cmd); return true; }
        }
        else if (g.Showing)
        {
            _btnHotkey = 4;
            if (InteriorButton(new Rectangle(a.X, y, a.Width * 0.5f, 34f), "I HAVE IT - LET ME SING", "", true, C64Palette.Grey)) { g.SkipShow(); return true; }
        }
        return clicked;
    }

    private bool RenderHaggle(PoiVisit v, CommanderState cmd, Rectangle a)
    {
        var g = v.Haggle!;
        float y = a.Y;
        for (int i = 0; i < g.Items.Count; i++)
        {
            var it = g.Items[i];
            string state = it.Sold ? "SOLD TO YOU" : it.Refused ? "WON'T SELL" : $"ASKS {MarketDatabase.FormatCredits(it.AskTenths)}  PATIENCE {new string('*', it.Patience)}";
            bool sel = g.Selected == i;
            if (InteriorButton(new Rectangle(a.X, y, a.Width, 38f), (sel ? "> " : "") + it.Label, state, !it.Sold && !it.Refused, sel ? C64Palette.Yellow : SpaceWorld.PoiColor))
            { g.Selected = i; return true; }
            y += 44f;
        }
        y += 4f;
        if (!string.IsNullOrEmpty(g.LastLine))
            y = DrawWrappedText(g.LastLine, a.X, y, a.Width, 1, 12f, C64Palette.LightGreen, false) + 6f;
        var cur = g.Items[Math.Clamp(g.Selected, 0, g.Items.Count - 1)];
        bool open = !cur.Sold && !cur.Refused;
        float bw = (a.Width - 18f) / 4f;
        string[] labels = ["50%", "70%", "85%", "ASK"];
        for (int k = 0; k < 4; k++)
        {
            long price = (long)(cur.AskTenths * HaggleGame.OfferFractions[k]);
            if (InteriorButton(new Rectangle(a.X + k * (bw + 6f), y, bw, 40f), labels[k], MarketDatabase.FormatCredits(price), open, k == 3 ? C64Palette.Yellow : SpaceWorld.PoiColor))
            { PoiEngine.HaggleOffer(v, cmd, g.Selected, HaggleGame.OfferFractions[k]); return true; }
        }
        y += 48f;
        if (InteriorButton(new Rectangle(a.X, y, a.Width, 36f), "LEAVE THE STALLS", "", true, C64Palette.Grey)) { v.Haggle = null; return true; }
        return false;
    }
}
