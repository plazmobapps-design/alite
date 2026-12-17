using System.Numerics;
using Raylib_cs;

namespace Alite;

/// <summary>
/// CPU-side mesh assembly for the ground mode: flat- or smooth-shaded triangles with per-vertex colour
/// (vertex alpha below 255 marks emissive parts) and a texcoord.y used for wind sway. Uploaded as a
/// non-indexed Raylib mesh so any size works.
/// </summary>
public sealed class MeshBuilder
{
    private readonly List<Vector3> _p = [];
    private readonly List<Vector3> _n = [];
    private readonly List<Color> _c = [];
    private readonly List<Vector2> _t = [];

    public int VertexCount => _p.Count;

    /// <summary>Surface material written to texcoord.x for the lit shader: 0 plain, 1 rock, 2 bark/organic, 3 metal, 4 dressed stone.</summary>
    public int Material;

    public void Vertex(Vector3 p, Vector3 n, Color c, float sway = 0f)
    {
        _p.Add(p);
        _n.Add(n);
        _c.Add(c);
        _t.Add(new Vector2(Material, sway));
    }

    public void VertexUv(Vector3 p, Vector3 n, Color c, Vector2 uv)
    {
        _p.Add(p);
        _n.Add(n);
        _c.Add(c);
        _t.Add(uv);
    }

    /// <summary>Flat triangle, wound and lit facing away from <paramref name="inside"/>.</summary>
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 inside)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.LengthSquared() < 1e-12f) return;
        n = Vector3.Normalize(n);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { (b, c) = (c, b); n = -n; }
        Vertex(a, n, col); Vertex(b, n, col); Vertex(c, n, col);
    }

    /// <summary>Flat triangle with an explicit facing direction.</summary>
    public void TriFacing(Vector3 a, Vector3 b, Vector3 c, Color col, Vector3 facing) => Tri(a, b, c, col, (a + b + c) / 3f - facing);

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, Vector3 inside)
    {
        Tri(a, b, c, col, inside);
        Tri(a, c, d, col, inside);
    }

    /// <summary>Oriented box: <paramref name="m"/> maps the unit cube (-0.5..0.5) into place.</summary>
    public void Box(Matrix4x4 m, Color col, Color? top = null)
    {
        Vector3 P(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), m);
        Vector3 c = P(0, 0, 0);
        Vector3[] v = [P(-.5f, -.5f, -.5f), P(.5f, -.5f, -.5f), P(.5f, .5f, -.5f), P(-.5f, .5f, -.5f),
                       P(-.5f, -.5f, .5f), P(.5f, -.5f, .5f), P(.5f, .5f, .5f), P(-.5f, .5f, .5f)];
        Quad(v[0], v[1], v[2], v[3], col, c);
        Quad(v[4], v[5], v[6], v[7], col, c);
        Quad(v[0], v[4], v[7], v[3], col, c);
        Quad(v[1], v[5], v[6], v[2], col, c);
        Quad(v[3], v[2], v[6], v[7], top ?? col, c);
        Quad(v[0], v[1], v[5], v[4], col, c);
    }

    public void Box(Vector3 center, Vector3 size, float yaw, Color col, Color? top = null) =>
        Box(Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(center), col, top);

    /// <summary>Tapered cylinder / cone from <paramref name="a"/> to <paramref name="b"/>, smooth sides.</summary>
    public void Cylinder(Vector3 a, Vector3 b, float ra, float rb, int sides, Color col, bool caps = true, Color? tipCol = null, float sway0 = 0f, float sway1 = 0f)
    {
        Vector3 axis = b - a;
        float len = axis.Length();
        if (len < 1e-5f) return;
        Vector3 dir = axis / len;
        Vector3 u = Vector3.Normalize(Vector3.Cross(MathF.Abs(dir.Y) < 0.95f ? Vector3.UnitY : Vector3.UnitX, dir));
        Vector3 w = Vector3.Cross(dir, u);
        Color ct = tipCol ?? col;
        float slope = (ra - rb) / len;
        for (int i = 0; i < sides; i++)
        {
            float a0 = i * MathF.Tau / sides, a1 = (i + 1) * MathF.Tau / sides;
            Vector3 d0 = u * MathF.Cos(a0) + w * MathF.Sin(a0), d1 = u * MathF.Cos(a1) + w * MathF.Sin(a1);
            Vector3 n0 = Vector3.Normalize(d0 + dir * slope), n1 = Vector3.Normalize(d1 + dir * slope);
            Vector3 p00 = a + d0 * ra, p01 = a + d1 * ra, p10 = b + d0 * rb, p11 = b + d1 * rb;
            // Counter-clockwise seen from outside (u -> w turns right-handed about the axis)
            Vertex(p00, n0, col, sway0); Vertex(p01, n1, col, sway0); Vertex(p11, n1, ct, sway1);
            if (rb > 1e-4f) { Vertex(p00, n0, col, sway0); Vertex(p11, n1, ct, sway1); Vertex(p10, n0, ct, sway1); }
            if (caps)
            {
                if (ra > 1e-4f) Tri(a, p01, p00, col, a + dir);
                if (rb > 1e-4f) Tri(b, p10, p11, ct, b - dir);
            }
        }
    }

    /// <summary>Ellipsoid; <paramref name="jitter"/> roughens it into a rock, <paramref name="flat"/> gives facets.</summary>
    public void Sphere(Vector3 c, Vector3 radii, int rings, int slices, Color col, float jitter = 0f, int seed = 0, bool flat = false,
        Func<Vector3, Color>? shade = null, Matrix4x4? rot = null)
    {
        var pts = new Vector3[(rings + 1) * slices];
        var rand = new Random(seed);
        for (int r = 0; r <= rings; r++)
        {
            float phi = MathF.PI * r / rings;
            for (int s = 0; s < slices; s++)
            {
                float th = MathF.Tau * s / slices;
                Vector3 d = new(MathF.Sin(phi) * MathF.Cos(th), MathF.Cos(phi), MathF.Sin(phi) * MathF.Sin(th));
                float j = (r == 0 || r == rings) ? 1f : 1f + ((float)rand.NextDouble() - 0.5f) * jitter;
                Vector3 local = d * radii * j;
                if (rot.HasValue) local = Vector3.TransformNormal(local, rot.Value);
                pts[r * slices + s] = c + local;
            }
        }
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < slices; s++)
            {
                int s1 = (s + 1) % slices;
                Vector3 a = pts[r * slices + s], b = pts[r * slices + s1], d = pts[(r + 1) * slices + s], e = pts[(r + 1) * slices + s1];
                if (flat)
                {
                    Color cc = shade?.Invoke(Vector3.Normalize((a + b + d + e) * 0.25f - c)) ?? col;
                    if (r > 0) Tri(a, b, e, cc, c);
                    if (r < rings - 1) Tri(a, e, d, cc, c);
                }
                else
                {
                    Vector3 na = Vector3.Normalize(a - c), nb = Vector3.Normalize(b - c), nd = Vector3.Normalize(d - c), ne = Vector3.Normalize(e - c);
                    Color ca = shade?.Invoke(na) ?? col, cb = shade?.Invoke(nb) ?? col, cd = shade?.Invoke(nd) ?? col, ce = shade?.Invoke(ne) ?? col;
                    if (r > 0) { SmoothTri(a, na, ca, b, nb, cb, e, ne, ce, c); }
                    if (r < rings - 1) { SmoothTri(a, na, ca, e, ne, ce, d, nd, cd, c); }
                }
            }
        }
    }

    private void SmoothTri(Vector3 a, Vector3 na, Color ca, Vector3 b, Vector3 nb, Color cb, Vector3 c, Vector3 nc, Color cc, Vector3 inside)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { (b, c) = (c, b); (nb, nc) = (nc, nb); (cb, cc) = (cc, cb); }
        Vertex(a, na, ca); Vertex(b, nb, cb); Vertex(c, nc, cc);
    }

    /// <summary>Double-sided blade (grass, fronds) with sway rising to the tip.</summary>
    public void Blade(Vector3 baseL, Vector3 baseR, Vector3 tip, Color root, Color tipCol)
    {
        Vector3 up = Vector3.UnitY;
        Vertex(baseL, up, root, 0f); Vertex(baseR, up, root, 0f); Vertex(tip, up, tipCol, 1f);
        Vertex(baseL, up, root, 0f); Vertex(tip, up, tipCol, 1f); Vertex(baseR, up, root, 0f);
    }

    public unsafe Mesh Upload()
    {
        var mesh = new Mesh { VertexCount = _p.Count, TriangleCount = _p.Count / 3 };
        if (_p.Count == 0) return mesh;
        mesh.Vertices = (float*)Raylib.MemAlloc((uint)(_p.Count * 3 * sizeof(float)));
        mesh.Normals = (float*)Raylib.MemAlloc((uint)(_p.Count * 3 * sizeof(float)));
        mesh.TexCoords = (float*)Raylib.MemAlloc((uint)(_p.Count * 2 * sizeof(float)));
        mesh.Colors = (byte*)Raylib.MemAlloc((uint)(_p.Count * 4));
        for (int i = 0; i < _p.Count; i++)
        {
            mesh.Vertices[i * 3] = _p[i].X; mesh.Vertices[i * 3 + 1] = _p[i].Y; mesh.Vertices[i * 3 + 2] = _p[i].Z;
            mesh.Normals[i * 3] = _n[i].X; mesh.Normals[i * 3 + 1] = _n[i].Y; mesh.Normals[i * 3 + 2] = _n[i].Z;
            mesh.TexCoords[i * 2] = _t[i].X; mesh.TexCoords[i * 2 + 1] = _t[i].Y;
            mesh.Colors[i * 4] = _c[i].R; mesh.Colors[i * 4 + 1] = _c[i].G; mesh.Colors[i * 4 + 2] = _c[i].B; mesh.Colors[i * 4 + 3] = _c[i].A;
        }
        Raylib.UploadMesh(ref mesh, false);
        return mesh;
    }

    public static Color Col(float r, float g, float b, float emissive = 0f) =>
        new((byte)Math.Clamp((int)(r * 255f), 0, 255), (byte)Math.Clamp((int)(g * 255f), 0, 255), (byte)Math.Clamp((int)(b * 255f), 0, 255),
            (byte)Math.Clamp((int)((1f - emissive) * 255f), 0, 255));

    public static Color Shade(Color c, float f, float emissive = -1f) =>
        new((byte)Math.Clamp((int)(c.R * f), 0, 255), (byte)Math.Clamp((int)(c.G * f), 0, 255), (byte)Math.Clamp((int)(c.B * f), 0, 255),
            emissive < 0f ? c.A : (byte)Math.Clamp((int)((1f - emissive) * 255f), 0, 255));
}

/// <summary>GLSL 3.30 shaders for the ground mode: lit world, procedural sky, and post-processing.</summary>
public static class SurfaceShaders
{
    public const string LitVs = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
uniform mat4 matModel;
uniform mat4 matNormal;
uniform mat4 matView;
uniform mat4 matProjection;
uniform float time;
uniform float wind;
out vec3 fragPos;
out vec3 fragNormal;
out vec4 fragColor;
out vec2 fragTexCoord;
void main() {
    vec4 wp = matModel * vec4(vertexPosition, 1.0);
    if (wind > 0.0) {
        float k = vertexTexCoord.y;
        wp.x += sin(time * 1.9 + wp.z * 0.35 + wp.x * 0.21) * 0.16 * k * wind;
        wp.z += cos(time * 1.4 + wp.x * 0.31) * 0.11 * k * wind;
    }
    fragPos = wp.xyz;
    fragNormal = normalize((matNormal * vec4(vertexNormal, 0.0)).xyz);
    fragColor = vertexColor;
    fragTexCoord = vertexTexCoord;
    gl_Position = matProjection * matView * wp;
}";

    public const string LitFs = @"#version 330
in vec3 fragPos;
in vec3 fragNormal;
in vec4 fragColor;
in vec2 fragTexCoord;
uniform sampler2D texture0;
uniform sampler2D texture1;
uniform vec4 colDiffuse;
uniform int mode;
uniform vec3 camPos;
uniform vec3 sunDir;
uniform vec3 sunColor;
uniform vec3 skyAmb;
uniform vec3 groundAmb;
uniform vec3 fogColor;
uniform vec3 skyZenith;
uniform float fogDensity;
uniform float time;
uniform float terrainSize;
uniform int liquidKind;
uniform float lavaGlow;
uniform float detailAmt;
uniform float flash;
uniform vec3 lightPos[8];
uniform vec3 lightColor[8];
uniform float lightFalloff;
uniform float sunScale;
uniform float useMap;
uniform float spotOn;
uniform vec3 spotPos;
uniform vec3 spotDir;
uniform float alphaMul;
uniform int interiorKind;
uniform sampler2D shadowMap;
uniform sampler2D terrainShadow;
uniform sampler2D groundAlb;
uniform sampler2D groundNrm;
uniform sampler2D rockAlb;
uniform sampler2D rockNrm;
uniform sampler2D metalAlb;
uniform sampler2D metalNrm;
uniform sampler2D barkAlb;
uniform mat4 lightVP;
uniform float shadowOn;
uniform float shadowTexel;
uniform float matScale;
uniform sampler2D skinNrm;
uniform sampler2D skinOrm;
uniform sampler2D skinEmi;
uniform float skinGlow;
uniform vec3 skinGlowCol;
out vec4 finalColor;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Triplanar sampling (p already scaled), weights from the normal
vec3 Tri(sampler2D t, vec3 p, vec3 w) { return texture(t, p.zy).rgb * w.x + texture(t, p.xz).rgb * w.y + texture(t, p.xy).rgb * w.z; }
vec3 TriN(sampler2D t, vec3 p, vec3 w, vec3 n, float k, out float rough) {
    vec4 a = texture(t, p.zy), b = texture(t, p.xz), c = texture(t, p.xy);
    vec3 ta = a.xyz * 2.0 - 1.0, tb = b.xyz * 2.0 - 1.0, tc = c.xyz * 2.0 - 1.0;
    rough = a.w * w.x + b.w * w.y + c.w * w.z;
    vec3 d = vec3(0.0, ta.y, ta.x) * w.x + vec3(tb.x, 0.0, tb.y) * w.y + vec3(tc.x, tc.y, 0.0) * w.z;
    return normalize(n + d * k);
}
// Normal map without stored tangents: cotangent frame from screen-space derivatives
vec3 PerturbN(vec3 n, vec3 p, vec2 uv, vec3 tn) {
    vec3 dp1 = dFdx(p), dp2 = dFdy(p);
    vec2 duv1 = dFdx(uv), duv2 = dFdy(uv);
    vec3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
    vec3 T = dp2perp * duv1.x + dp1perp * duv2.x;
    vec3 B = dp2perp * duv1.y + dp1perp * duv2.y;
    float im = inversesqrt(max(max(dot(T, T), dot(B, B)), 1e-12));
    return normalize(mat3(T * im, -B * im, n) * tn);
}
vec3 TriW(vec3 n) { vec3 a = abs(n); a = a * a; a = a * a; return a / max(a.x + a.y + a.z, 1e-4); }

const vec2 poisson[12] = vec2[](vec2(-0.326, -0.406), vec2(-0.840, -0.074), vec2(-0.696, 0.457), vec2(-0.203, 0.621),
    vec2(0.962, -0.195), vec2(0.473, -0.480), vec2(0.519, 0.767), vec2(0.185, -0.893), vec2(0.507, 0.064),
    vec2(0.896, 0.412), vec2(-0.322, -0.933), vec2(-0.792, -0.598));

// Real-time sun shadow: Poisson PCF over the depth map, fading out (w -> 0) toward the edge of the box
float SunShadow(vec3 p, vec3 n, out float w) {
    w = 0.0;
    if (shadowOn < 0.5) return 1.0;
    vec4 ls = lightVP * vec4(p + n * 0.1 + sunDir * 0.05, 1.0);
    vec3 c = ls.xyz / ls.w * 0.5 + 0.5;
    float e = max(abs(c.x - 0.5), abs(c.y - 0.5)) * 2.0;
    w = 1.0 - smoothstep(0.8, 0.97, e);
    if (w <= 0.0 || c.z >= 1.0) { w = 0.0; return 1.0; }
    float a = hash(p.xz * 3.7) * 6.2832;
    mat2 rot = mat2(cos(a), sin(a), -sin(a), cos(a));
    float lit = 0.0;
    for (int i = 0; i < 12; i++) {
        float d = texture(shadowMap, c.xy + rot * poisson[i] * shadowTexel * 1.8).r;
        lit += (c.z - 0.00012 > d) ? 0.0 : 1.0;
    }
    return lit / 12.0;
}

void main() {
    vec3 n = normalize(fragNormal);
    vec3 toCam = camPos - fragPos;
    float dist = length(toCam);
    vec3 V = toCam / max(dist, 1e-4);
    vec2 tuv = (fragPos.xz + terrainSize * 0.5) / terrainSize;
    vec4 tmap = useMap > 0.5 ? texture(texture1, tuv) : vec4(fragColor.rgb, 1.0);
    float shadow = tmap.a;
    if (useMap > 0.5 && shadowOn > 0.5) {
        // Near the commander: real shadows (plus the terrain's own long shadows); farther out the baked map
        float sw;
        float ss = SunShadow(fragPos, n, sw);
        if (sw > 0.0) shadow = mix(shadow, min(texture(terrainShadow, tuv).r, ss), sw);
    }
    vec3 albedo;
    float emis = 0.0;
    float alpha = 1.0;
    float specAmt = 0.0;
    vec3 emAdd = vec3(0.0);
    vec3 col;

    if (mode == 3) {
        // Liquids
        vec2 p = fragPos.xz;
        if (liquidKind == 2) {
            float f = vnoise(p * 0.12 + vec2(time * 0.05, time * 0.03)) * 0.6 + vnoise(p * 0.5 - time * 0.12) * 0.4;
            vec3 lava = mix(vec3(0.35, 0.03, 0.0), vec3(1.0, 0.42, 0.05), smoothstep(0.35, 0.72, f));
            lava += vec3(1.0, 0.85, 0.35) * pow(f, 5.0) * 1.4;
            col = lava;
        } else {
            float sp = liquidKind == 4 ? 0.0 : 1.0;
            vec2 g = vec2(vnoise(p * 0.45 + time * 0.35 * sp) - vnoise(p * 0.45 + vec2(3.1) - time * 0.31 * sp),
                          vnoise(p * 0.6 + vec2(7.0) + time * 0.28 * sp) - vnoise(p * 0.6 - time * 0.33 * sp));
            vec3 nn = normalize(vec3(g.x * (liquidKind == 4 ? 0.06 : 0.3), 1.0, g.y * (liquidKind == 4 ? 0.06 : 0.3)));
            vec3 R = reflect(-V, nn);
            float fres = pow(1.0 - max(dot(nn, V), 0.0), 4.0) * 0.75 + 0.12;
            vec3 skyc = mix(fogColor, skyZenith, clamp(R.y * 1.5, 0.0, 1.0));
            vec3 deep = liquidKind == 1 ? vec3(0.02, 0.10, 0.14) : liquidKind == 3 ? vec3(0.20, 0.55, 0.06) : vec3(0.62, 0.78, 0.9);
            float lit = max(dot(nn, sunDir), 0.0) * shadow;
            vec3 body = deep * (skyAmb + sunColor * lit * 0.6);
            if (liquidKind == 3) body += vec3(0.15, 0.45, 0.04) * (0.5 + 0.5 * vnoise(p * 0.3 + time * 0.2));
            if (liquidKind == 4) {
                float crack = smoothstep(0.03, 0.0, abs(vnoise(p * 0.25) - 0.5)) * 0.35;
                body = mix(body, vec3(0.95, 0.98, 1.0), crack);
            }
            col = mix(body, skyc, fres);
            col += sunColor * pow(max(dot(R, sunDir), 0.0), liquidKind == 4 ? 40.0 : 160.0) * 1.6 * shadow;
            alpha = liquidKind == 4 ? 1.0 : (liquidKind == 1 ? 0.84 : 0.9);
        }
    } else {
        if (mode == 1) {
            albedo = texture(texture0, fragTexCoord).rgb;
            float d3 = vnoise(fragPos.xz * 0.31);
            float near = clamp(1.0 - dist / 170.0, 0.0, 1.0);
            near *= near * (3.0 - 2.0 * near);
            // Ground material (two scales against tiling) and triplanar rock on the slopes
            vec2 gp = fragPos.xz * 0.33 * matScale;
            vec4 g1 = texture(groundAlb, gp), g2 = texture(groundAlb, gp * 0.27 + vec2(0.37, 0.11));
            vec3 w3 = TriW(n);
            vec3 rp = fragPos * 0.16;
            float rockW = smoothstep(0.86, 0.64, n.y);
            vec3 mtex = mix(mix(g1.rgb, g2.rgb, 0.35), Tri(rockAlb, rp, w3), rockW) * 2.0;
            albedo *= mix(vec3(1.0), mtex, near * mix(0.7, 1.0, detailAmt)) * (0.92 + 0.16 * d3);
            if (near > 0.0) {
                vec4 gn = texture(groundNrm, gp);
                vec3 tg = gn.xyz * 2.0 - 1.0;
                vec3 ng = normalize(n + vec3(tg.x, 0.0, tg.y) * 0.9);
                float rr;
                vec3 nr = TriN(rockNrm, rp, w3, n, 0.9, rr);
                n = normalize(mix(n, normalize(mix(ng, nr, rockW)), near));
                specAmt = (1.0 - mix(gn.a, rr, rockW)) * 0.55 * near;
            }
            if (lavaGlow > 0.0) {
                float m = smoothstep(0.35, 0.6, albedo.r - albedo.g);
                emis = m * lavaGlow * (0.75 + 0.25 * sin(time * 2.0 + fragPos.x * 0.2));
            }
        } else if (mode == 5) {
            // Rigged models: base colour, tangent-space normal map, ORM (occlusion, roughness, metal), emissive
            vec4 bc = texture(texture0, fragTexCoord);
            vec3 orm = texture(skinOrm, fragTexCoord).rgb;
            vec3 tn = texture(skinNrm, fragTexCoord).xyz * 2.0 - 1.0;
            n = PerturbN(n, fragPos, fragTexCoord, tn);
            albedo = bc.rgb * colDiffuse.rgb * mix(1.0, 0.7, orm.b) * mix(0.55, 1.0, orm.r);
            specAmt = (1.0 - orm.g) * mix(0.45, 1.5, orm.b);
            emAdd = texture(skinEmi, fragTexCoord).rgb * skinGlowCol * skinGlow * 2.4;
        } else if (mode == 2) {
            // Grass picks up the ground colour underneath it
            albedo = mix(tmap.rgb * 1.15, fragColor.rgb, 0.55) * (0.75 + 0.5 * fragTexCoord.y);
        } else if (mode == 4) {
            // Interior surfaces: triplanar grime / rock detail, factory panel seams
            albedo = fragColor.rgb;
            emis = 1.0 - fragColor.a;
            vec3 w3 = TriW(n);
            vec3 q = fragPos;
            float big = vnoise(q.yz * 0.7) * w3.x + vnoise(q.xz * 0.7) * w3.y + vnoise(q.xy * 0.7) * w3.z;
            float near = clamp(1.0 - dist / 60.0, 0.0, 1.0);
            float rr;
            if (emis < 0.5) {
                if (interiorKind == 1) {
                    // Riveted wall and floor plates (2 m texture), with grime
                    vec3 mp = q * 0.5;
                    albedo *= (0.82 + 0.25 * big) * mix(vec3(1.0), Tri(metalAlb, mp, w3) * 2.0, 0.35 + 0.65 * near);
                    n = TriN(metalNrm, mp, w3, n, 0.8 * near, rr);
                    specAmt = (1.0 - rr) * 0.95;
                } else {
                    vec3 rp = q * 0.2;
                    albedo *= (0.7 + 0.5 * big) * mix(vec3(1.0), Tri(rockAlb, rp, w3) * 2.0, 0.4 + 0.6 * near);
                    n = TriN(rockNrm, rp, w3, n, 1.1 * near, rr);
                    // Wet floors glint under the flashlight
                    specAmt = (1.0 - rr) * 0.35 + 0.35 * step(0.6, w3.y) * smoothstep(0.55, 0.8, vnoise(q.xz * 1.3));
                }
            }
        } else {
            albedo = texture(texture0, fragTexCoord).rgb * fragColor.rgb * colDiffuse.rgb;
            emis = 1.0 - fragColor.a;
            specAmt = 0.35;
            int mat = int(fragTexCoord.x + 0.5);
            if (mat > 0 && emis < 0.5) {
                // World-mapped materials on the static props
                vec3 w3 = TriW(n);
                float nearO = clamp(1.0 - dist / 110.0, 0.0, 1.0);
                float rr;
                if (mat == 1 || mat == 4) {
                    vec3 rp = fragPos * (mat == 1 ? 0.33 : 0.24);
                    albedo *= mix(vec3(1.0), Tri(rockAlb, rp, w3) * 2.0, 0.3 + 0.7 * nearO);
                    n = TriN(rockNrm, rp, w3, n, 0.9 * nearO, rr);
                    specAmt = (1.0 - rr) * 0.45;
                } else if (mat == 2) {
                    vec3 bp = fragPos * vec3(0.8, 0.22, 0.8);
                    vec3 bt = texture(barkAlb, bp.zy).rgb * w3.x + texture(barkAlb, fragPos.xz * 0.8).rgb * w3.y + texture(barkAlb, bp.xy).rgb * w3.z;
                    albedo *= mix(vec3(1.0), bt * 2.0, 0.3 + 0.7 * nearO);
                    specAmt = 0.08;
                } else {
                    vec3 mp = fragPos * 0.5;
                    albedo *= mix(vec3(1.0), Tri(metalAlb, mp, w3) * 2.0, 0.3 + 0.7 * nearO);
                    n = TriN(metalNrm, mp, w3, n, 0.7 * nearO, rr);
                    specAmt = (1.0 - rr) * 0.9;
                }
            }
        }
        float ndl = max(dot(n, sunDir), 0.0);
        if (mode == 2) ndl = 0.35 + 0.65 * max(sunDir.y, 0.0);
        vec3 amb = mix(groundAmb, skyAmb, n.y * 0.5 + 0.5);
        col = albedo * (sunColor * ndl * shadow * sunScale + amb);
        vec3 H = normalize(sunDir + V);
        col += sunColor * pow(max(dot(n, H), 0.0), 40.0) * specAmt * shadow * sunScale;
        for (int i = 0; i < 8; i++) {
            vec3 L = lightPos[i] - fragPos;
            float d = length(L);
            vec3 Ld = L / max(d, 1e-3);
            float lam = mode == 2 ? 0.6 : max(dot(n, Ld), 0.0);
            vec3 lc = lightColor[i] / (1.0 + lightFalloff * d * d);
            col += albedo * lc * lam;
            col += lc * pow(max(dot(n, normalize(Ld + V)), 0.0), 32.0) * specAmt * 0.6;
        }
        if (spotOn > 0.0) {
            // Helmet flashlight
            vec3 L = spotPos - fragPos;
            float d = length(L);
            vec3 Ld = L / max(d, 1e-3);
            float cone = smoothstep(0.80, 0.95, dot(-Ld, spotDir));
            float wide = smoothstep(0.55, 0.85, dot(-Ld, spotDir)) * 0.22;
            float att = spotOn * (cone + wide) * 3.2 / (1.0 + 0.05 * d * d);
            vec3 sc = vec3(1.0, 0.95, 0.84);
            col += albedo * sc * att * max(dot(n, Ld), 0.0);
            col += sc * att * pow(max(dot(n, normalize(Ld + V)), 0.0), 40.0) * specAmt;
        }
        col += emAdd;
        if (mode == 0 || mode == 5) col += fogColor * pow(1.0 - max(dot(n, V), 0.0), 4.0) * 0.28;
        col = mix(col, (mode == 1 ? albedo : fragColor.rgb * colDiffuse.rgb) * 1.8, clamp(emis, 0.0, 1.0));
        col = mix(col, vec3(1.0), flash);
    }

    // Fog: denser low down, warm toward the sun
    float fogAmt = 1.0 - exp(-pow(dist * fogDensity, 1.5));
    fogAmt *= mix(0.6, 1.0, exp(-max(fragPos.y - 6.0, 0.0) * 0.025));
    float sunAmt = pow(max(dot(-V, sunDir), 0.0), 6.0);
    vec3 fc = mix(fogColor, sunColor, sunAmt * 0.4 * sunScale);
    if (mode == 3 && liquidKind == 2) fogAmt *= 0.6;
    col = mix(col, fc, clamp(fogAmt, 0.0, 1.0));
    finalColor = vec4(col, alpha * alphaMul);
}";

    public const string SkyFs = @"#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
uniform vec2 resolution;
uniform vec3 camF;
uniform vec3 camR;
uniform vec3 camU;
uniform float tanHalf;
uniform vec3 sunDir;
uniform vec3 sunColor;
uniform vec3 zenith;
uniform vec3 horizon;
uniform float time;
uniform float cloudCover;
uniform vec3 cloudTint;
uniform float starAmt;
uniform vec3 moonDir;
uniform vec3 moonColor;
uniform float moonSize;
uniform float moonBands;
uniform float moonRing;
out vec4 finalColor;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float hash3(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
float vnoise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}
float fbm(vec2 p) {
    float s = 0.0, a = 0.5;
    for (int i = 0; i < 5; i++) { s += vnoise(p) * a; p = p * 2.03 + vec2(17.1, -9.7); a *= 0.5; }
    return s;
}

void main() {
    vec2 uv = gl_FragCoord.xy / resolution * 2.0 - 1.0;
    vec3 rd = normalize(camF + camR * uv.x * tanHalf * resolution.x / resolution.y + camU * uv.y * tanHalf);
    float e = rd.y;
    vec3 col = mix(horizon, zenith, pow(clamp(e, 0.0, 1.0), 0.45));
    if (e < 0.0) col = horizon * 0.9;
    float sd = max(dot(rd, sunDir), 0.0);

    // Stars on thin-atmosphere worlds
    if (starAmt > 0.0 && e > 0.0) {
        vec3 sp = floor(rd * 260.0);
        float h = hash3(sp);
        col += vec3(smoothstep(0.9975, 1.0, h)) * starAmt * smoothstep(0.0, 0.35, e) * (0.6 + 0.4 * sin(time * 3.0 + h * 50.0));
    }

    // A moon / neighbouring planet hanging in the sky
    if (moonSize > 0.0) {
        vec3 mr = normalize(cross(moonDir, vec3(0.0, 1.0, 0.0)));
        vec3 mu = cross(mr, moonDir);
        float s = sin(moonSize);
        vec2 q = vec2(dot(rd, mr), dot(rd, mu)) / s;
        float md = dot(rd, moonDir);
        float r2 = dot(q, q);
        float haze = mix(0.55, 0.05, smoothstep(0.0, 0.35, e));
        if (moonRing > 0.0) {
            float rr = length(vec2(q.x, q.y / 0.22));
            float band = smoothstep(1.35, 1.45, rr) * smoothstep(2.25, 2.05, rr) * (0.55 + 0.45 * vnoise(vec2(rr * 18.0, 0.0)));
            bool behind = q.y > 0.0 && r2 < 1.0;
            if (!behind && md > 0.0) col = mix(col, moonColor * 0.9 * (0.4 + 0.6 * max(dot(sunDir, mu), 0.2)), band * moonRing * (1.0 - haze));
        }
        if (md > 0.0 && r2 < 1.0) {
            float z = sqrt(1.0 - r2);
            vec3 nrm = normalize(mr * q.x + mu * q.y - moonDir * z);
            float lit = max(dot(nrm, sunDir), 0.0);
            float tex = moonBands > 0.0
                ? 0.65 + 0.35 * sin(q.y * 22.0 + fbm(q * 3.0) * 4.0)
                : 0.7 + 0.3 * fbm(q * 5.0 + 3.0) - 0.25 * smoothstep(0.55, 0.6, fbm(q * 9.0));
            vec3 mc = moonColor * tex * (lit * 1.15 + 0.05);
            float edge = smoothstep(1.0, 0.97, sqrt(r2));
            col = mix(col, mix(mc, col, haze), edge);
            col += moonColor * pow(1.0 - z, 3.0) * 0.25 * edge;
        }
        if (moonRing > 0.0) {
            float rr = length(vec2(q.x, q.y / 0.22));
            float band = smoothstep(1.35, 1.45, rr) * smoothstep(2.25, 2.05, rr);
            if (q.y <= 0.0 && md > 0.0) col = mix(col, moonColor * 0.85 * (0.4 + 0.6 * max(dot(sunDir, mu), 0.2)), band * moonRing * 0.7 * (1.0 - haze));
        }
    }

    // Sun: disc, halo and wide glow
    col += sunColor * (pow(sd, 5.0) * 0.28 + pow(sd, 80.0) * 0.6);
    col = mix(col, sunColor * 1.4, smoothstep(0.9993, 0.9997, sd));

    // Clouds on a curved layer
    if (e > 0.0 && cloudCover > 0.0) {
        float t = 1.0 / (e + 0.09);
        vec2 cp = rd.xz * t * 1.4 + vec2(time * 0.018, time * 0.009);
        float c = fbm(cp);
        float c2 = fbm(cp + sunDir.xz * 0.12);
        float cov = smoothstep(1.0 - cloudCover, 1.0 - cloudCover + 0.32, c);
        float light = clamp(0.55 + (c - c2) * 3.0, 0.2, 1.2);
        vec3 cc = cloudTint * mix(vec3(0.75), sunColor * 1.1, light) + sunColor * pow(sd, 8.0) * 0.4;
        col = mix(col, cc, cov * smoothstep(0.0, 0.18, e) * 0.92);
    }
    finalColor = vec4(col, 1.0);
}";

    public const string PostFs = @"#version 330
in vec2 fragTexCoord;
in vec4 fragColor;
uniform sampler2D texture0;
uniform vec2 resolution;
uniform float time;
uniform float damage;
uniform vec3 grade;
out vec4 finalColor;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
void main() {
    vec2 uv = fragTexCoord;
    vec2 dc = uv - 0.5;
    float ca = (0.0012 + damage * 0.007) * length(dc) * 2.0;
    vec3 col;
    col.r = texture(texture0, uv + dc * ca).r;
    col.g = texture(texture0, uv).g;
    col.b = texture(texture0, uv - dc * ca).b;

    // Cheap bloom: golden-angle taps over bright pixels
    vec3 bloom = vec3(0.0);
    vec2 asp = vec2(resolution.y / resolution.x, 1.0);
    for (int i = 0; i < 24; i++) {
        float a = float(i) * 2.39996;
        float r = 0.003 + 0.028 * fract(float(i) * 0.618034);
        vec3 s = texture(texture0, uv + vec2(cos(a), sin(a)) * r * asp).rgb;
        bloom += max(s - 0.8, 0.0) * (1.0 - r * 20.0);
    }
    col += bloom / 24.0 * 3.6;

    // Grade: gentle filmic curve, saturation, biome tint
    col = clamp(col * grade, 0.0, 1.0);
    col = mix(col, col * col * (3.0 - 2.0 * col), 0.32);
    float l = dot(col, vec3(0.299, 0.587, 0.114));
    col = mix(vec3(l), col, 1.06);
    col *= 1.0 - dot(dc, dc) * 1.1;
    col += (hash(uv * resolution + fract(time) * 91.0) - 0.5) * 0.028;
    col = mix(col, vec3(0.5, 0.0, 0.0), damage * 0.15 * smoothstep(0.2, 0.8, length(dc) * 2.0));
    finalColor = vec4(col, 1.0);
}";
}
