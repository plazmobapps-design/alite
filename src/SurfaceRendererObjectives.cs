using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// Ground-mission visuals: the secure case to recover, kneeling captives (hands on head, orange coveralls) that
/// beam out when freed, demolition charges and their arming points, the red-trimmed named target, plus the
/// objective panel, world markers and radar blips.
/// </summary>
public sealed partial class SurfaceRenderer
{
    private Mesh _caseMesh, _chargeMesh;
    private static readonly Color ObjColor = new(90, 235, 255, 255);

    private void BuildObjectiveModels()
    {
        _caseMesh = Keep(BuildCase());
        _chargeMesh = Keep(BuildCharge());
    }

    private static Mesh BuildCase()
    {
        var mb = new MeshBuilder();
        Color shell = MeshBuilder.Col(0.62f, 0.66f, 0.7f), dark = MeshBuilder.Col(0.12f, 0.13f, 0.15f), glow = MeshBuilder.Col(0.3f, 0.95f, 1f, 0.9f);
        mb.Box(new Vector3(0f, 0f, 0f), new Vector3(0.62f, 0.42f, 0.24f), 0f, shell);
        mb.Box(new Vector3(0f, 0f, 0f), new Vector3(0.64f, 0.06f, 0.26f), 0f, glow);                 // seam light
        foreach (float x in new[] { -0.24f, 0.24f })
            mb.Box(new Vector3(x, 0f, 0f), new Vector3(0.05f, 0.44f, 0.27f), 0f, dark);                // corner guards
        mb.Box(new Vector3(0f, 0.26f, 0f), new Vector3(0.22f, 0.04f, 0.05f), 0f, dark);               // handle
        foreach (float x in new[] { -0.1f, 0.1f })
            mb.Box(new Vector3(x, 0.23f, 0f), new Vector3(0.03f, 0.06f, 0.04f), 0f, dark);
        mb.Box(new Vector3(0.12f, 0.08f, 0.125f), new Vector3(0.1f, 0.07f, 0.01f), 0f, glow);         // status panel
        return mb.Upload();
    }

    private static Mesh BuildCharge()
    {
        var mb = new MeshBuilder();
        Color body = MeshBuilder.Col(0.2f, 0.22f, 0.18f), stripe = MeshBuilder.Col(0.85f, 0.7f, 0.1f), dark = MeshBuilder.Col(0.08f, 0.08f, 0.09f);
        mb.Box(new Vector3(0f, 0.11f, 0f), new Vector3(0.42f, 0.22f, 0.28f), 0f, body);
        mb.Box(new Vector3(0f, 0.11f, 0f), new Vector3(0.44f, 0.05f, 0.3f), 0f, stripe);
        mb.Box(new Vector3(0.08f, 0.24f, 0.02f), new Vector3(0.16f, 0.04f, 0.12f), 0f, dark);         // timer pad
        mb.Box(new Vector3(0.08f, 0.262f, 0.02f), new Vector3(0.1f, 0.01f, 0.06f), 0f, MeshBuilder.Col(1f, 0.2f, 0.1f, 0.9f));
        mb.Cylinder(new Vector3(-0.13f, 0.22f, -0.08f), new Vector3(-0.13f, 0.62f, -0.08f), 0.012f, 0.008f, 4, dark);   // antenna
        foreach (float x in new[] { -0.1f, 0.0f, 0.1f })
            mb.Cylinder(new Vector3(x, 0.05f, 0.15f), new Vector3(x, 0.05f, 0.3f), 0.012f, 0.012f, 4, MeshBuilder.Col(0.7f, 0.15f, 0.1f));   // wires
        return mb.Upload();
    }

    /// <summary>Lit pass: cases, captives, armed charges.</summary>
    private void DrawObjectiveProps(SurfaceExpedition ex, float time)
    {
        foreach (var p in ex.ObjectivePoints)
        {
            if (p.Zone != ex.Zone) continue;
            switch (p.Owner.Task)
            {
                case SurfaceTask.Retrieve when !p.Done:
                {
                    Vector3 c = p.Pos + new Vector3(0f, 1.05f + MathF.Sin(time * 2.2f) * 0.12f, 0f);
                    DrawLit(_caseMesh, _objMat, 0, Rl(Matrix4x4.CreateRotationZ(MathF.Sin(time * 1.3f) * 0.12f) * Matrix4x4.CreateRotationY(time * 0.9f) * Matrix4x4.CreateTranslation(c)), 0f);
                    DrawLit(_relicRingMesh, _objMat, 0, Rl(Matrix4x4.CreateScale(0.9f) * Matrix4x4.CreateRotationY(-time * 1.4f) * Matrix4x4.CreateTranslation(p.Pos + new Vector3(0f, 0.2f, 0f))), 0f);
                    break;
                }
                case SurfaceTask.Rescue when !p.Done:
                    DrawCaptive(ex, p, time);
                    break;
                case SurfaceTask.Sabotage when p.Done:
                    DrawLit(_chargeMesh, _objMat, 0, Xf(p.Pos, p.Yaw), 0f);
                    break;
            }
        }
    }

    /// <summary>A captive kneeling with hands on the head, rocking slightly and glancing about.</summary>
    private unsafe void DrawCaptive(SurfaceExpedition ex, SurfaceObjectivePoint p, float time)
    {
        var sp = SpecOf(0);
        var m = _hum[0];
        float H = sp.Height, b = sp.Bulk;
        Vector3 U = Vector3.UnitY, F = Vector3.UnitZ, rT = -Vector3.UnitX;
        float sway = MathF.Sin(time * 2.1f + p.Seed) * 0.035f;
        bool near = Vector3.Distance(ex.Pos, p.Pos) < 9f;
        float lean = 0.12f + sway + (near ? -0.05f : 0f);
        Vector3 S = new(MathF.Sin(sway * 0.6f), MathF.Cos(lean), MathF.Sin(lean));
        float hipH = sp.Thigh * H * 0.9f + 0.1f;
        Vector3 P = new(0f, hipH, -0.04f);
        Vector3 waist = P + new Vector3(0f, 0.1f, 0f);
        Vector3 neck = waist + Vector3.Normalize(S) * sp.Spine * H;
        Vector3 shR = neck - S * 0.07f + rT * 0.21f * b, shL = neck - S * 0.07f - rT * 0.21f * b;

        // Look at the commander when close, otherwise down and about
        Vector3 look = Vector3.Normalize(F - U * 0.55f + rT * MathF.Sin(time * 0.7f + p.Seed) * 0.4f);
        if (near)
        {
            Vector3 to = Vector3.Transform(ex.Eye - p.Pos, Matrix4x4.CreateRotationY(-p.Yaw)) - neck;
            if (to.Z > 0f) look = Vector3.Normalize(to);
        }
        Vector3 headUp = Vector3.Normalize(S * 0.6f + U * 0.4f);
        Vector3 handR = neck + U * 0.24f - F * 0.06f + rT * 0.07f, handL = neck + U * 0.24f - F * 0.06f - rT * 0.07f;
        Vector3 elR = Ik(shR, handR, sp.UpperArm * H, sp.Forearm * H, rT + U * 0.3f + F * 0.3f, out handR);
        Vector3 elL = Ik(shL, handL, sp.UpperArm * H, sp.Forearm * H, -rT + U * 0.3f + F * 0.3f, out handL);

        Matrix4x4 world = Matrix4x4.CreateRotationY(p.Yaw) * Matrix4x4.CreateTranslation(p.Pos);
        Color prevTint = _objMat.Maps[0].Color;
        _objMat.Maps[0].Color = C(1.75f, 0.72f, 0.3f);   // orange prisoner coveralls
        void Part(Mesh mesh, Matrix4x4 local) => DrawLit(mesh, _objMat, 0, Rl(local * world), 0f);

        Part(m[0], BoneM(P, P + U, F));
        Part(m[1], BoneM(waist, waist + S, F));
        Part(m[2], BoneM(neck, neck + headUp, look));
        Part(m[4], BoneM(shR, elR, F));
        Part(m[5], BoneM(elR, handR, -F));
        Part(m[4], BoneM(shL, elL, F));
        Part(m[5], BoneM(elL, handL, -F));
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            Vector3 hipJ = P - rT * -s * 0.1f * b - new Vector3(0f, 0.06f, 0f);
            Vector3 ankle = new(hipJ.X, 0.1f, hipJ.Z - sp.Shin * H * 0.92f + 0.12f);
            Vector3 knee = Ik(hipJ, ankle, sp.Thigh * H, sp.Shin * H, F, out ankle);
            Part(m[6], BoneM(hipJ, knee, F));
            Part(m[7], BoneM(knee, ankle, F));
            Part(m[8], BoneM(ankle - new Vector3(0f, 0.08f, 0f), ankle + new Vector3(0f, 0.9f, 0f), -F));
        }
        _objMat.Maps[0].Color = prevTint;
    }

    /// <summary>Additive pass: case beacon, charge points and arming lights, captives' beam-out.</summary>
    private void DrawObjectiveGlow(SurfaceExpedition ex, float time)
    {
        foreach (var p in ex.ObjectivePoints)
        {
            if (p.Zone != ex.Zone) continue;
            float pulse = 0.5f + 0.5f * MathF.Sin(time * 3f + p.Seed);
            bool outdoors = ex.Zone == SurfaceZone.Surface;
            switch (p.Owner.Task)
            {
                case SurfaceTask.Retrieve when !p.Done:
                    Raylib.DrawSphereEx(p.Pos + new Vector3(0f, 1.05f, 0f), 0.9f + pulse * 0.15f, 6, 8, new Color(60, 200, 255, 45));
                    if (outdoors) Raylib.DrawCylinder(p.Pos, 0.3f, 0.12f, 140f, 8, new Color(60, 200, 255, 38));
                    break;
                case SurfaceTask.Rescue when !p.Done:
                    Raylib.DrawCircle3D(p.Pos + new Vector3(0f, 0.05f, 0f), 1.3f + pulse * 0.15f, Vector3.UnitX, 90f, new Color(90, 235, 255, (int)(90 + 80 * pulse)));
                    if (outdoors) Raylib.DrawCylinder(p.Pos, 0.2f, 0.1f, 90f, 6, new Color(90, 235, 255, 22));
                    break;
                case SurfaceTask.Rescue when p.Done && ex.Elapsed - p.DoneAt < 1.4f:
                {
                    float k = 1f - (ex.Elapsed - p.DoneAt) / 1.4f;
                    Raylib.DrawCylinder(p.Pos, 0.7f * k + 0.2f, 0.5f * k, 6f, 12, new Color(140, 240, 255, (int)(160 * k)));
                    Raylib.DrawSphereEx(p.Pos + new Vector3(0f, 1f, 0f), 0.9f * k, 6, 8, new Color(200, 250, 255, (int)(140 * k)));
                    break;
                }
                case SurfaceTask.Sabotage when !p.Done:
                {
                    float y = (time * 1.2f + p.Seed * 0.01f) % 1.6f;
                    Raylib.DrawCircle3D(p.Pos + new Vector3(0f, 0.06f, 0f), 1.1f, Vector3.UnitX, 90f, new Color(255, 190, 60, (int)(110 + 90 * pulse)));
                    Raylib.DrawCircle3D(p.Pos + new Vector3(0f, 0.1f + y, 0f), 0.8f - y * 0.3f, Vector3.UnitX, 90f, new Color(255, 170, 50, (int)(140 * (1f - y / 1.6f))));
                    Raylib.DrawCube(p.Pos + new Vector3(0f, 0.11f, 0f), 0.42f, 0.22f, 0.28f, new Color(255, 180, 60, 30));
                    break;
                }
                case SurfaceTask.Sabotage when p.Done:
                {
                    bool on = ((int)((ex.Elapsed - p.DoneAt) * 2.5f) & 1) == 0;
                    Vector3 lamp = p.Pos + Vector3.Transform(new Vector3(0.08f, 0.27f, 0.02f), Matrix4x4.CreateRotationY(p.Yaw));
                    if (on) Raylib.DrawSphereEx(lamp, 0.12f, 5, 6, new Color(255, 40, 30, 200));
                    Raylib.DrawSphereEx(lamp, 0.35f, 5, 6, new Color(255, 40, 30, on ? 60 : 15));
                    break;
                }
            }
        }
        foreach (var o in ex.Objectives)
        {
            if (o.Target is not { Alive: true } t || t.Zone != ex.Zone) continue;
            Raylib.DrawCircle3D(t.Pos + new Vector3(0f, 0.06f, 0f), 1.2f, Vector3.UnitX, 90f, new Color(255, 60, 50, 120));
        }
    }

    /// <summary>Objective panel (under the haul panel), markers for this zone, and a pointer to doors with work behind them.</summary>
    private void DrawObjectiveHud(SurfaceExpedition ex, Rectangle area, BitmapFont font, Camera3D cam, int w, int h)
    {
        if (!ex.HasObjectives) return;
        float x = area.X + 10, y = area.Y + 80;
        int lines = ex.Objectives.Count;
        Raylib.DrawRectangle((int)x, (int)y, 330, 22 + lines * 16, new Color(0, 0, 0, 130));
        font.DrawText("GROUND OP", x + 8, y + 5, 1, ObjColor);
        for (int i = 0; i < lines; i++)
        {
            var o = ex.Objectives[i];
            bool done = o.Complete;
            Color c = done ? (o.NeedsExtraction ? C64Palette.Yellow : C64Palette.LightGreen) : C64Palette.White;
            font.DrawText((done ? "+ " : "- ") + o.HudLine, x + 8, y + 21 + i * 16, 1, c);
        }

        foreach (var p in ex.ObjectivePoints)
        {
            if (p.Done || p.Zone != ex.Zone) continue;
            string label = p.Owner.Task switch
            {
                SurfaceTask.Retrieve => p.Owner.Label,
                SurfaceTask.Rescue => "CAPTIVE",
                _ => p.Owner.Label.Contains("BEACON") ? "BEACON" : "CHARGE"
            };
            DrawMarker(p.Pos + new Vector3(0f, 2.3f, 0f), $"{label} {Dist(ex, p.Pos)}M", ObjColor, area, font, cam, w, h, clampToEdge: true);
        }
        foreach (var o in ex.Objectives)
            if (o.Target is { Alive: true } t && t.Zone == ex.Zone)
                DrawMarker(t.Pos + new Vector3(0f, 3f, 0f), $"TARGET {Dist(ex, t.Pos)}M", new Color(255, 90, 80, 255), area, font, cam, w, h, clampToEdge: true);

        if (ex.Zone == SurfaceZone.Surface)
        {
            foreach (var zone in new[] { SurfaceZone.Factory, SurfaceZone.Cave })
            {
                bool work = ex.Objectives.Any(o => !o.Complete && o.Zone == zone);
                if (!work) continue;
                Vector3 door = zone == SurfaceZone.Factory ? ex.FactoryDoor + new Vector3(0f, 11f, 0f) : ex.CaveMouth + new Vector3(0f, 10f, 0f);
                DrawMarker(door, $"OBJECTIVE INSIDE {Dist(ex, door)}M", ObjColor, area, font, cam, w, h, clampToEdge: true);
            }
        }
        if (ex.Objectives.Any(o => o.Complete && o.NeedsExtraction) && ex.Zone == SurfaceZone.Surface && !ex.AtPad)
            font.DrawTextCentered("ITEM SECURED - BEAM UP AT THE PAD [Z]", area.X + w * 0.5f, area.Y + 74, 1, C64Palette.Yellow);
    }

    private static void ObjectiveBlips(SurfaceExpedition ex, Action<Vector3, Color, float> blip)
    {
        foreach (var p in ex.ObjectivePoints)
            if (!p.Done && p.Zone == ex.Zone) blip(p.Pos, ObjColor, 6f);
        foreach (var o in ex.Objectives)
            if (o.Target is { Alive: true } t && t.Zone == ex.Zone) blip(t.Pos, new Color(255, 70, 60, 255), 8f);
    }
}
