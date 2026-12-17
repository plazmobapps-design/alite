using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>Conversation panels: cantina talks, story scenes and in-flight comms hails.</summary>
public sealed partial class HudRenderer
{
    private DialogueSession? _barTalk;
    private string _barTalkFor = "";     // "bt" for the bartender, or the offer id of a story scene
    private int _barTalkIndex = -1;

    public bool IsBarTalking => _barTalk != null;
    public DialogueSession? BarTalk => _barTalk;

    /// <summary>Opens a talk with the keeper on shift (smoke test / scripted use).</summary>
    public void StartBartenderTalk(CommanderState cmd, StarSystem sys, StarSystem[] systems)
    {
        var bt = MissionEngine.GetBartenderInfo(cmd, sys, systems);
        var ctx = new DialogueContext { Cmd = cmd, System = sys, Systems = systems };
        BarSelectedIndex = 0;
        StartBarTalk(new DialogueSession(MissionEngine.BuildBartenderConversation(cmd, sys, systems, bt), ctx), "bt");
    }
    public void EndBarTalk() { _barTalk = null; _barTalkFor = ""; _barTalkIndex = -1; }

    private void StartBarTalk(DialogueSession s, string forWhat)
    {
        _barTalk = s;
        _barTalkFor = forWhat;
        _barTalkIndex = BarSelectedIndex;
    }

    /// <summary>
    /// Draws a conversation inside <paramref name="area"/>: the commander's last line, the speaker's reply and numbered
    /// choices (keys 1-6 or click). Returns true when a choice was made or a closing line dismissed this frame.
    /// </summary>
    private bool DrawDialogue(Rectangle area, DialogueSession s, AudioSynth audio, Color accent, bool keysEnabled = true)
    {
        Vector2 mouse = Raylib.GetMousePosition();
        bool click = Raylib.IsMouseButtonPressed(MouseButton.Left);
        float x = area.X, y = area.Y, w = area.Width;
        float bottom = area.Y + area.Height;

        if (!string.IsNullOrEmpty(s.LastPlayerLine))
            y = DrawWrappedText($"YOU: {s.LastPlayerLine}", x, y, w, 1, 12f, C64Palette.Cyan, false) + 6f;

        _font.DrawText(s.Current.Speaker.ToUpperInvariant() + ":", x, y, 1, accent);
        y += 14f;

        var choices = s.VisibleChoices();
        float choiceH = 22f;
        float choicesH = Math.Max(1, choices.Count) * (choiceH + 4f);
        float textRoom = bottom - y - choicesH - 8f;
        string text = s.CurrentText;
        float est2 = MathF.Ceiling(_font.MeasureText(text, 2) * 1.12f / MathF.Max(1f, w)) * 20f;
        bool big = est2 <= textRoom;
        y = DrawWrappedText(text, x, y, w, big ? 2 : 1, big ? 20f : 12f, C64Palette.White, false) + 8f;
        y = MathF.Max(y, bottom - choicesH);

        if (choices.Count == 0)
        {
            Rectangle btn = new(x, y, MathF.Min(w, 260f), choiceH);
            bool hover = Raylib.CheckCollisionPointRec(mouse, btn);
            Raylib.DrawRectangleRec(btn, hover ? C64Palette.Blue : new Color((byte)10, (byte)16, (byte)32, (byte)230));
            Raylib.DrawRectangleLinesEx(btn, 1f, accent);
            _font.DrawText("[ENTER] CONTINUE", btn.X + 8f, btn.Y + 6f, 1, accent);
            if ((hover && click) || (keysEnabled && (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.One))))
            {
                s.Close();
                audio.PlayBeep(620f);
                return true;
            }
            return false;
        }

        for (int i = 0; i < choices.Count; i++)
        {
            var c = choices[i];
            string? why = s.DisabledReason(c);
            Rectangle btn = new(x, y, w, choiceH);
            bool hover = why == null && Raylib.CheckCollisionPointRec(mouse, btn);
            Raylib.DrawRectangleRec(btn, hover ? C64Palette.Blue : new Color((byte)10, (byte)16, (byte)32, (byte)230));
            Raylib.DrawRectangleLinesEx(btn, 1f, why == null ? accent : C64Palette.DarkGrey);
            string label = $"[{i + 1}] {c.Label}" + (why != null ? $" - {why}" : "");
            int sc = _font.MeasureText(label, 2) <= w - 14f ? 2 : 1;
            int maxChars = Math.Max(10, (int)((w - 14f) / (sc == 2 ? 16f : 8f)));
            if (label.Length > maxChars) label = label[..maxChars];
            _font.DrawText(label, btn.X + 7f, btn.Y + (sc == 2 ? 3f : 7f), sc, why == null ? C64Palette.Yellow : C64Palette.Grey);
            bool key = keysEnabled && i < 9 && Raylib.IsKeyPressed(KeyboardKey.One + i);
            if (why == null && ((hover && click) || key))
            {
                s.Choose(i);
                audio.PlayBeep(700f + i * 40f);
                return true;
            }
            y += choiceH + 4f;
        }
        return false;
    }

    /// <summary>Shows any outcome line from the bar conversation in the footer, and handles the end of a talk.</summary>
    private void PumpBarTalk(CommanderState cmd, BarPatronOffer? sceneOffer, StarSystem cur, AudioSynth audio)
    {
        if (_barTalk == null) return;
        var ctx = _barTalk.Ctx;
        if (!string.IsNullOrEmpty(ctx.Outcome))
        {
            SetBarFeedback(ctx.Outcome);
            ctx.Outcome = "";
        }
        if (!_barTalk.Ended) return;
        bool accepted = ctx.AcceptedJob;
        EndBarTalk();
        if (accepted && sceneOffer != null)
            AcceptBarOffer(cmd, sceneOffer, cur, audio);
    }

    private void AcceptBarOffer(CommanderState cmd, BarPatronOffer off, StarSystem cur, AudioSynth audio)
    {
        if (MissionEngine.AcceptOffer(cmd, off, out string resMsg))
        {
            SetBarFeedback(resMsg);
            audio.PlayDockChime();
            if (!off.IsTrumbleOffer) _cachedBarOffers.Remove(off);
            if (off.MissionTemplate != null && off.MissionTemplate.GalaxyNumber == cmd.GalaxyNumber && off.MissionTemplate.TargetSystemIndex != cur.Index)
                cmd.SelectedSystemIndex = off.MissionTemplate.TargetSystemIndex;
        }
        else
        {
            SetBarFeedback(resMsg);
            audio.PlayAlert();
        }
    }

    /// <summary>The comms panel for an open hail, drawn over the space view.</summary>
    public void RenderHailPanel(Rectangle vp, SpaceWorld world, AudioSynth audio)
    {
        var hail = world.Hail;
        if (hail == null) return;
        var s = hail.Session;
        Color accent = hail.Kind switch
        {
            HailKind.Pirate => C64Palette.LightRed,
            HailKind.Police => C64Palette.Cyan,
            HailKind.Warden => C64Palette.Green,
            HailKind.Distress => C64Palette.Yellow,
            HailKind.Intel => C64Palette.Cyan,
            HailKind.Broker => C64Palette.Purple,
            _ => C64Palette.LightGreen
        };

        float w = MathF.Min(MathF.Max(380f, vp.Width * 0.5f - 160f), vp.Width - 40f);   // stays clear of the centre docking readout
        int choiceCount = Math.Max(1, s.VisibleChoices().Count);
        float h = 176f + choiceCount * 26f;
        Rectangle box = new(vp.X + 16f, vp.Y + 52f, w, h);
        Raylib.DrawRectangleRec(box, new Color((byte)4, (byte)8, (byte)18, (byte)232));
        Raylib.DrawRectangleLinesEx(box, 2f, accent);

        string title = hail.Kind switch
        {
            HailKind.Pirate => "INCOMING HAIL - PIRATE",
            HailKind.Police => "INCOMING HAIL - GALCOP PATROL",
            HailKind.Warden => "SIGNAL - KRYLL WARDEN",
            HailKind.Distress => "MAYDAY - SHIP UNDER ATTACK",
            HailKind.Intel => "ENCRYPTED CHANNEL - GALCOP INTEL",
            HailKind.Broker => "PRIVATE CHANNEL - CARGO BROKER",
            _ => "INCOMING HAIL - TRADER"
        };
        _font.DrawText(title, box.X + 10f, box.Y + 8f, 2, accent);

        // Answer timer: a thin bar under the title
        if (hail.CloseTimer < 0f)
        {
            float frac = Math.Clamp(hail.TimeLeft / SpaceWorld.HailAnswerSeconds, 0f, 1f);
            Rectangle bar = new(box.X + 10f, box.Y + 28f, w - 20f, 3f);
            Raylib.DrawRectangleRec(bar, C64Palette.DarkGrey);
            Raylib.DrawRectangle((int)bar.X, (int)bar.Y, (int)(bar.Width * frac), (int)bar.Height, frac < 0.3f ? C64Palette.LightRed : accent);
        }

        float ps = 84f;
        Rectangle portrait = new(box.X + 10f, box.Y + 38f, ps, ps);
        if (_gallery != null && _gallery.TryGetRace(hail.Species, out Texture2D tex, hail.PortraitVariant))
            AssetGallery.DrawPortraitBezel(tex, portrait, accent);
        else
            Raylib.DrawRectangleLinesEx(portrait, 1.5f, accent);
        _font.DrawText(hail.ShipName.ToUpperInvariant(), portrait.X, portrait.Y + ps + 4f, 1, C64Palette.LightGrey);

        Rectangle talk = new(portrait.X + ps + 12f, box.Y + 38f, w - ps - 34f, h - 48f);
        if (DrawDialogue(talk, s, audio, accent))
            world.AfterHailUiChoice();
    }
}
