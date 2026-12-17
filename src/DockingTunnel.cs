using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// The inside of a station's docking slot. Station hulls are drawn as outward-facing faces, so once the camera
/// crosses the slot plane the whole station used to vanish and open space showed through. Instead, as soon as the
/// camera is in (or right at) the slot, an opaque docking tunnel is drawn in the station's own frame: lit walls and
/// ribs sliding past, hazard-striped entry rim, guidance lights, and the bright hangar at the far end.
/// </summary>
public sealed partial class SpaceWorld
{
    private const float TunnelNearZ = 6f;          // view-space near plane for tunnel geometry
    private const float TunnelEnterSlack = 22f;    // start drawing a little before the slot plane (hull faces near-clip first)
    /// <summary>Where the docking run stops, as a fraction of the slot depth measured from the station centre.</summary>
    public const float HangarDepthFraction = 0.25f;

    /// <summary>Camera position in world space (the player sits at the origin; the chase cam is offset).</summary>
    private Vector3 CameraWorldPos => IsThirdPerson ? GetThirdPersonCameraOffset() : Vector3.Zero;

    /// <summary>True when the camera is inside (or about to enter) a station's docking slot.</summary>
    public bool CameraInsideDockingSlot => TryGetDockingTunnel(out _, out _, out _, out _);

    private bool TryGetDockingTunnel(out SpaceEntity station, out float slotZ, out Vector2 halfSize, out float depthInside)
    {
        station = null!;
        slotZ = 0f;
        halfSize = Vector2.Zero;
        depthInside = 0f;
        var st = Entities.FirstOrDefault(e => e.IsStation);
        if (st == null || st.Blueprint.FaceInsetQuads.Length == 0 || st.Blueprint.FaceInsetQuads[0].Length < 3) return false;

        Vector3 rel = CameraWorldPos - st.Position;
        if (rel.LengthSquared() > st.Blueprint.BoundingRadius * st.Blueprint.BoundingRadius * 4f) return false;
        Vector3 local = new(Vector3.Dot(rel, st.Side), Vector3.Dot(rel, st.Roof), Vector3.Dot(rel, st.Nose));

        // Slot opening size from the inset quad on the front face
        float hw = 0f, hh = 0f;
        foreach (int vi in st.Blueprint.FaceInsetQuads[0])
        {
            Vector3 p = st.Blueprint.Vertices[vi].Position;
            hw = MathF.Max(hw, MathF.Abs(p.X));
            hh = MathF.Max(hh, MathF.Abs(p.Y));
        }
        if (hw < 4f || hh < 2f) return false;

        float sz = GetStationSlotZ(st);
        float inside = sz - local.Z;
        if (inside < -TunnelEnterSlack) return false;                         // still outside the slot
        if (inside > sz * 2.2f) return false;                                  // past the station (shouldn't happen)
        if (MathF.Abs(local.X) > hw * 1.6f + 20f || MathF.Abs(local.Y) > hh * 1.6f + 20f) return false;

        station = st;
        slotZ = sz;
        halfSize = new Vector2(hw, hh);
        depthInside = inside;
        return true;
    }

    /// <summary>Tests / smoke: park the ship <paramref name="standOff"/> m in front of the slot, aligned, and start the docking run.</summary>
    internal bool BeginDockingRunForTest(float standOff = 30f)
    {
        var st = Entities.FirstOrDefault(e => e.IsStation);
        if (st == null) return false;
        st.Nose = -Vector3.UnitZ;
        RebuildBasisFromNose(st);
        st.RollRate = 0f;
        st.Position = new Vector3(0f, 0f, GetStationSlotZ(st) + standOff);
        st.PrevPosition = st.Position;
        Speed = 100f;
        StartDockingSequence(st);
        return true;
    }

    internal float DebugSlotZ(SpaceEntity st) => GetStationSlotZ(st);

    /// <summary>How deep the docking tunnel looks, whatever the station's real slot depth (stretched while inside).</summary>
    private const float TunnelVisualLength = 260f;

    /// <summary>Draws the docking tunnel over the whole viewport when the camera is in the slot. Returns true if drawn.</summary>
    private bool RenderDockingTunnel(Rectangle vp, CommanderState cmd, float cx, float cy, float fov)
    {
        if (!TryGetDockingTunnel(out var st, out float slotZ, out Vector2 half, out float depthInside)) return false;

        float hw = half.X, hh = half.Y;
        Vector3 rel = CameraWorldPos - st.Position;
        float camX = Vector3.Dot(rel, st.Side), camY = Vector3.Dot(rel, st.Roof);

        // Real slots are shallow; inside the hull nothing else is visible, so stretch depth for a proper run
        float length = TunnelVisualLength;
        float stretch = MathF.Max(1f, (length - 45f) / MathF.Max(10f, slotZ * (1f - HangarDepthFraction)));
        float camD = depthInside < 0f ? depthInside : depthInside * stretch;
        float ribSpacing = length / 10f;

        Vector3 inV = WorldDirToViewSpace(-st.Nose), sV = WorldDirToViewSpace(st.Side), rV = WorldDirToViewSpace(st.Roof);
        Vector3 Corner(float x, float y, float d) => inV * (d - camD) + sV * (x - camX) + rV * (y - camY);
        Vector2 Proj(Vector3 v) => new(cx + v.X * fov / v.Z, cy - v.Y * fov / v.Z);

        // Opaque base: nothing of open space may show through
        Raylib.DrawRectangleRec(vp, new Color((byte)14, (byte)17, (byte)24, (byte)255));

        // The hangar at the far end: a warm-lit bay with light banks, framed by the tunnel mouth
        float distToEnd = length - camD;
        Vector3[] endRing = [Corner(-hw, -hh, length), Corner(hw, -hh, length), Corner(hw, hh, length), Corner(-hw, hh, length)];
        if (endRing.All(v => v.Z > TunnelNearZ))
        {
            Vector2 a = Proj(endRing[0]), b = Proj(endRing[1]), c = Proj(endRing[2]), d = Proj(endRing[3]);
            Color bay = new((byte)96, (byte)90, (byte)76, (byte)255);
            DrawTriangleSafe(a, b, c, bay);
            DrawTriangleSafe(a, c, d, bay);
            float minX = MathF.Min(MathF.Min(a.X, b.X), MathF.Min(c.X, d.X)), maxX = MathF.Max(MathF.Max(a.X, b.X), MathF.Max(c.X, d.X));
            float top = MathF.Min(MathF.Min(a.Y, b.Y), MathF.Min(c.Y, d.Y)), bot = MathF.Max(MathF.Max(a.Y, b.Y), MathF.Max(c.Y, d.Y));
            float w = maxX - minX, h = bot - top;
            // deck floor and back wall shading
            Raylib.DrawRectangle((int)minX, (int)(top + h * 0.72f), (int)w, (int)(h * 0.28f), new Color((byte)70, (byte)66, (byte)58, (byte)255));
            // ceiling light banks
            for (int k = 0; k < 4; k++)
            {
                float lx = minX + w * (0.12f + k * 0.21f);
                Raylib.DrawRectangle((int)lx, (int)(top + h * 0.08f), (int)(w * 0.14f), Math.Max(2, (int)(h * 0.05f)), new Color((byte)250, (byte)244, (byte)220, (byte)255));
            }
            // a docked ship silhouette and deck stripes for scale
            Raylib.DrawRectangle((int)(minX + w * 0.08f), (int)(top + h * 0.78f), (int)(w * 0.84f), Math.Max(1, (int)(h * 0.015f)), C64Palette.Yellow);
            Raylib.DrawTriangle(new Vector2(minX + w * 0.62f, top + h * 0.70f), new Vector2(minX + w * 0.86f, top + h * 0.72f), new Vector2(minX + w * 0.74f, top + h * 0.60f), new Color((byte)40, (byte)42, (byte)48, (byte)255));
            float glowR = MathF.Max(w, h) * 0.9f;
            Raylib.BeginBlendMode(BlendMode.Additive);
            Raylib.DrawCircleGradient((int)((minX + maxX) * 0.5f), (int)(top + h * 0.3f), glowR,
                new Color((byte)90, (byte)82, (byte)60, (byte)90), new Color((byte)0, (byte)0, (byte)0, (byte)0));
            Raylib.EndBlendMode();
        }

        // Walls, far to near, rib by rib. Ribs are fixed along the tunnel so they slide past as you move.
        int ribs = (int)MathF.Ceiling(length / ribSpacing);
        for (int i = ribs - 1; i >= 0; i--)
        {
            float d0 = i * ribSpacing;                              // nearer ring (depth from the slot mouth)
            float d1 = MathF.Min(length, (i + 1) * ribSpacing);     // farther ring
            Vector3[] r0 = [Corner(-hw, -hh, d0), Corner(hw, -hh, d0), Corner(hw, hh, d0), Corner(-hw, hh, d0)];
            Vector3[] r1 = [Corner(-hw, -hh, d1), Corner(hw, -hh, d1), Corner(hw, hh, d1), Corner(-hw, hh, d1)];
            float far = (d1 - camD) / length;
            float lightK = 1f - Math.Clamp(far, 0f, 1f) * 0.55f;
            bool alt = (i & 1) == 0;

            // floor (0-1), right wall (1-2), ceiling (2-3), left wall (3-0)
            Color[] wallCols =
            [
                Shade(alt ? new Color(58, 62, 72, 255) : new Color(50, 54, 63, 255), lightK),
                Shade(alt ? new Color(40, 45, 56, 255) : new Color(35, 40, 50, 255), lightK),
                Shade(alt ? new Color(28, 31, 40, 255) : new Color(24, 27, 35, 255), lightK),
                Shade(alt ? new Color(40, 45, 56, 255) : new Color(35, 40, 50, 255), lightK)
            ];
            for (int w = 0; w < 4; w++)
            {
                int n = (w + 1) % 4;
                DrawTunnelQuad(r0[w], r0[n], r1[n], r1[w], wallCols[w], cx, cy, fov);
            }

            // Rib: the structural ring at d0, with guidance lights at the wall centres
            if (r0.All(v => v.Z > TunnelNearZ))
            {
                Vector2[] p = r0.Select(Proj).ToArray();
                Color ribCol = i == 0 ? C64Palette.Yellow : Shade(new Color(92, 100, 118, 255), lightK);
                float ribW = Math.Clamp(5f * fov / MathF.Max(TunnelNearZ, r0[0].Z) / 10f, 1f, 9f);
                for (int w = 0; w < 4; w++) Raylib.DrawLineEx(p[w], p[(w + 1) % 4], ribW, ribCol);
                if (i == 0) // hazard chevrons on the entry rim
                {
                    for (int k = 0; k < 8; k++)
                    {
                        float t0 = k / 8f, t1 = (k + 0.5f) / 8f;
                        Raylib.DrawLineEx(Vector2.Lerp(p[0], p[1], t0), Vector2.Lerp(p[0], p[1], t1), ribW * 1.6f, C64Palette.Black);
                        Raylib.DrawLineEx(Vector2.Lerp(p[2], p[3], t0), Vector2.Lerp(p[2], p[3], t1), ribW * 1.6f, C64Palette.Black);
                    }
                }
                bool blink = ((_frameTick / 8 + i) % 6) == 0;
                Color lamp = blink ? C64Palette.White : new Color((byte)120, (byte)255, (byte)150, (byte)255);
                float lr = Math.Clamp(3f * fov / r0[0].Z / 6f, 1.2f, 6f);
                Raylib.DrawCircleV(Vector2.Lerp(p[1], p[2], 0.5f), lr, lamp);   // right wall
                Raylib.DrawCircleV(Vector2.Lerp(p[3], p[0], 0.5f), lr, lamp);   // left wall
                Raylib.DrawCircleV(Vector2.Lerp(p[0], p[1], 0.5f), lr * 0.8f, new Color((byte)255, (byte)150, (byte)50, (byte)255)); // floor centreline
            }
        }

        // Soft light wash as the hangar fills the view at the end of the run
        float wash = Math.Clamp(1f - distToEnd / 80f, 0f, 1f) * 0.45f;
        if (wash > 0f)
            Raylib.DrawRectangleRec(vp, new Color((byte)240, (byte)232, (byte)205, (byte)(wash * 255)));

        if (IsThirdPerson) RenderPlayerShipThirdPerson(cmd, cx, cy, fov);
        return true;

        static Color Shade(Color c, float k) => new((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), c.A);
    }

    /// <summary>A wall quad between two rings, clipped against the near plane so close walls still fill the frame.</summary>
    private static void DrawTunnelQuad(Vector3 a0, Vector3 b0, Vector3 b1, Vector3 a1, Color col, float cx, float cy, float fov)
    {
        // a0/b0 = near ring edge, a1/b1 = far ring edge. Pull near points forward onto the near plane if behind it.
        if (a1.Z <= TunnelNearZ && b1.Z <= TunnelNearZ) return;
        static Vector3 Clip(Vector3 near, Vector3 far)
        {
            if (near.Z >= TunnelNearZ) return near;
            if (far.Z <= TunnelNearZ) return far;
            float t = (TunnelNearZ - near.Z) / (far.Z - near.Z);
            return Vector3.Lerp(near, far, t);
        }
        Vector3 na = Clip(a0, a1), nb = Clip(b0, b1);
        Vector3 fa = a1.Z > TunnelNearZ ? a1 : Clip(a1, a0), fb = b1.Z > TunnelNearZ ? b1 : Clip(b1, b0);
        Vector2 P(Vector3 v) => new(cx + v.X * fov / v.Z, cy - v.Y * fov / v.Z);
        Vector2 pa = P(na), pb = P(nb), pfb = P(fb), pfa = P(fa);
        DrawTriangleSafe(pa, pb, pfb, col);
        DrawTriangleSafe(pa, pfb, pfa, col);
    }
}
