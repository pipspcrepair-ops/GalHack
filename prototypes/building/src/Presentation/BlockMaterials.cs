using System;
using System.Linq;
using Godot;

namespace GalHack.Structures.Presentation;

/// <summary>
/// The shaders that draw structures. Every block face in a chunk shares one material: the
/// mesher packs each face's paint into vertex data (base colour in COLOR, accent colour and
/// pattern/stencil/texture/grime/damage flags in UV2), and the shader draws the livery from that.
/// UV holds the face's position in block units, so stripes and checks run on across merged faces.
/// </summary>
public static class BlockMaterials
{
    // Bit layout of the flags in UV2.y. Kept below 2^24 so a float carries it exactly.
    public const int PatternShift = 0, StencilShift = 3, TextureShift = 7, DamageShift = 9,
        GlowShift = 11, MetalShift = 12, GrimeShift = 14, PaintedShift = 16, WearShift = 17, HoledShift = 19, DarkShift = 23;

    /// <summary>
    /// A device's own lights and screens show its state: dim while the structure has no power (the
    /// <c>powered</c> instance uniform, which StructureMesh sets per chunk). They are marked by the
    /// polish a glow never otherwise has (metal 3), not by a flag bit of their own: a bit 23 would
    /// push the flags past what the vertex data carries exactly through the rasteriser.
    /// </summary>
    public const int StatusMetal = 3;

    /// <summary>The lamp number, past the animations' (<see cref="LightAnim"/>), of a status light with one colour with power and another, its accent, without (<see cref="PartFinish.Unpowered"/>).</summary>
    public const int TwoStateLamp = 5;

    /// <summary>The lamp number of a bar lit as far as a reading of its structure's goes (<see cref="Gauge"/>): the reading is its accent, the share each point stands for its UV.</summary>
    public const int GaugeLamp = 6;

    /// <summary>The lamp number of a status light with another colour, its accent, while its turret holds its fire (<see cref="PartFinish.Holding"/>; the <c>holds</c> instance uniform, which StructureMesh sets).</summary>
    public const int HoldLamp = 7;

    /// <summary>A bar where its reading doesn't reach, and where the charge is low.</summary>
    public const uint GaugeEmpty = 0x1a2130, GaugeLow = 0xff2a1c;

    /// <summary>Whether a face is a gauge's bar.</summary>
    public static bool IsGauge(int flags) =>
        (flags >> GlowShift & 1) == 1 && (flags >> PaintedShift & 1) == 0 && (flags >> MetalShift & 3) == StatusMetal && (flags >> LightSettings.AnimShift & 7) == GaugeLamp;

    /// <summary>What the gauges in a drawing read: values handed to it, nothing rebuilt.</summary>
    public static void SetReadouts(GeometryInstance3D g, in Readouts r)
    {
        g.SetInstanceShaderParameter("readouts", new Vector4(r.Charge, r.Output, r.Air, r.Shield));
        g.SetInstanceShaderParameter("readouts2", new Vector4(r.Warp, r.Fold, r.Low ? 1f : 0f, 0f));
    }

    /// <summary>Whether a face is a steady lamp's light (not a status light, a symbol or a moving lamp): one that warms up when switched on (<see cref="LightSettings.WarmUp"/>).</summary>
    public static bool IsSteadyLamp(int flags) =>
        (flags >> GlowShift & 1) == 1 && (flags >> MetalShift & 3) != StatusMetal && (flags >> PatternShift & 7) != DetailPattern.Symbol && (flags >> LightSettings.AnimShift & 7) == 0;

    /// <summary>Whether a face's lamp moves in its device's own time, neighbours out of step: a status light with an animation (its place in the time is its accent's bits 17 to 23: <see cref="MeshBuffers.AddStanding"/>).</summary>
    public static bool KeepsOwnTime(int flags) =>
        (flags >> GlowShift & 1) == 1 && (flags >> PaintedShift & 1) == 0 && (flags >> MetalShift & 3) == StatusMetal && (flags >> LightSettings.AnimShift & 7) is > 0 and < TwoStateLamp;

    /// <summary>The grip on a covered floor's field: the holed bit, which a face otherwise has only at its last damage step, where a covering no longer shows.</summary>
    public const int Grip = 1 << HoledShift;

    /// <summary>Carpet's pile, and the plain bound edge it ends in: the grip's bit with a polish, which a covering never otherwise has.</summary>
    public const int Pile = Grip | 1 << MetalShift, Binding = Grip | 2 << MetalShift;

    /// <summary>
    /// The pattern and stencil bits of a polygon that shows a sign (<see cref="Sign"/>): a symbol past every device symbol. Its UV is its
    /// place on the picture and its accent the picture's layer in the material's <c>signs</c>.
    /// </summary>
    public const int SignMark = DetailPattern.Symbol << PatternShift | 15 << StencilShift;

    /// <summary>
    /// A painted face's look with one of <see cref="Stencils"/> on it, by its place in the sheet and its quarter turns. The stencil bits hold
    /// a digit or, from this on, two bits of that number; the three an unlit face leaves of its lamp's (<see cref="LightSettings.AnimShift"/>)
    /// and the two lowest of each of the accent's colours, too fine to see, hold the rest.
    /// </summary>
    const int SetStencil = 12;
    const uint AccentLows = 0x030303;

    public static FaceLook Stencilled(FaceLook look, int place, int turn)
    {
        int code = place | turn << 9;
        uint rest = (uint)(code >> 5);
        return look with
        {
            Flags = look.Flags & ~(15 << StencilShift | 7 << LightSettings.AnimShift) | SetStencil + (code & 3) << StencilShift | (code >> 2 & 7) << LightSettings.AnimShift,
            Accent = look.Accent & ~AccentLows | (rest >> 4 & 3) << 16 | (rest >> 2 & 3) << 8 | rest & 3,
        };
    }

    /// <summary>Which of <see cref="Stencils"/> a face shows, by its place in the sheet and its quarter turns, or −1: as the shader reads it.</summary>
    public static (int Place, int Turn) StencilOf(int flags, uint accent)
    {
        if ((flags >> PaintedShift & 1) == 0 || (flags >> GlowShift & 1) == 1 || (flags & 7) == DetailPattern.Symbol || (flags >> StencilShift & 15) < SetStencil) return (-1, 0);
        int code = (flags >> StencilShift & 3) | (flags >> LightSettings.AnimShift & 7) << 2 | (int)(accent & 3 | (accent >> 8 & 3) << 2 | (accent >> 16 & 3) << 4) << 5;
        return (code & 511, code >> 9);
    }

    /// <summary>Another accent for a look, what its accent holds of a stencil kept.</summary>
    public static uint Recoloured(FaceLook look, uint accent) =>
        StencilOf(look.Flags, look.Accent).Place < 0 ? accent : accent & ~AccentLows | look.Accent & AccentLows;

    static ShaderMaterial _opaque, _glass;
    static readonly object Painting = new();
    static int _signs;

    /// <summary>The one opaque material, holding the picture of every sign the looks name (they are drawn with the catalogue, before any block is).</summary>
    public static ShaderMaterial Opaque
    {
        get
        {
            lock (Painting)
            {
                if (_opaque == null)
                {
                    _opaque = new ShaderMaterial { Shader = new Shader { Code = OpaqueCode() } };
                    _opaque.SetShaderParameter("stencils", StencilSheet);
                }
                string[] named = Sign.Named;
                if (named.Length == _signs) return _opaque;
                _signs = named.Length;
                _opaque.SetShaderParameter("signs", SignSet.Layers(named));
                return _opaque;
            }
        }
    }

    /// <summary>Seconds on the shader's TIME clock (it wraps each hour), so a lamp's real light stays in step with its glow.</summary>
    public static double LampClock => (Godot.Time.GetTicksMsec() / 1000.0) % 3600.0;

    /// <summary>An opaque material of a structure's own, for the light in it (<c>dark_field</c>), else the same as every structure's.</summary>
    public static ShaderMaterial OwnOpaque() => (ShaderMaterial)Opaque.Duplicate();

    // After the sky's bodies and rings (priorities 2 to 10 in the slice's SpaceSky and Globe), which draw into the
    // same transparent queue and write the depth glass doesn't: a lower number puts a planet over the window.
    public static ShaderMaterial Glass
    {
        get
        {
            lock (Painting)
            {
                _glass ??= new ShaderMaterial { Shader = new Shader { Code = GlassCode }, RenderPriority = 20 };
                // (signs printed in a pane: the one set of every sign's picture, the opaque material's, shared)
                GodotObject set = Opaque.GetShaderParameter("signs").AsGodotObject();
                if (_glass.GetShaderParameter("signs").AsGodotObject() != set) _glass.SetShaderParameter("signs", set);
                return _glass;
            }
        }
    }

    /// <summary>A translucent hologram for the ghost preview, tinted per use. Fill 0 draws only the edges.</summary>
    public static ShaderMaterial Ghost(Color tint, float fill = 0.3f)
    {
        var m = new ShaderMaterial { Shader = _ghostShader ??= new Shader { Code = GhostCode } };
        m.SetShaderParameter("tint", tint);
        m.SetShaderParameter("fill", fill);
        return m;
    }

    static Shader _ghostShader;

    // Stencil numerals, 5×7, drawn as chunky paint-mask digits.
    static readonly string[] Digits =
    {
        ".###. #...# #..## #.#.# ##..# #...# .###.",
        "..#.. .##.. ..#.. ..#.. ..#.. ..#.. .###.",
        ".###. #...# ....# ...#. ..#.. .#... #####",
        "####. ....# ....# .###. ....# ....# ####.",
        "...#. ..##. .#.#. #..#. ##### ...#. ...#.",
        "##### #.... ####. ....# ....# #...# .###.",
        ".###. #.... #.... ####. #...# #...# .###.",
        "##### ....# ...#. ..#.. .#... .#... .#...",
        ".###. #...# #...# .###. #...# #...# .###.",
        ".###. #...# #...# .#### ....# ....# .###.",
    };

    // Device symbols, 7×7, in DeviceSymbol's order (None first): pictures for screens and stencils, never letters.
    static readonly string[] Symbols =
    {
        "....... ....... ....... ....... ....... ....... .......",
        "..#.#.. .#####. ##...## .#...#. ##...## .#####. ..#.#..", // gear
        "...##.. ..##... .##.... ####### ....##. ...##.. ..##...", // bolt
        "...#... ...#... ..###.. .#####. .#####. .#####. ..###..", // drop
        ".#####. #.....# #.###.# #.###.# #.###.# #.....# .#####.", // ring
        "...#... ..###.. .##.##. ##...## ...#... ..###.. .##.##.", // chevron
        "####### #..#..# #..#..# ####### #..#..# #..#..# #######", // grid
        "...#... .##.##. .#...#. ##.#.## .#...#. .##.##. ...#...", // crosshair
        "..###.. .#...#. #.....# ####### #.....# .#...#. ..###..", // gimbal
        ".....#. .....#. ...#.#. ...#.#. .#.#.#. .#.#.#. #######", // bars
        "...#... ..#.#.. .#...#. #.....# .#...#. ..#.#.. ...#...", // crystal
        "##...## .##.##. ..###.. ...#... ##...## .##.##. ..###..", // down
        "...#... ..#.#.. ..#.#.. .#.#.#. .#...#. #..#..# #######", // warning
        "....... ..#.#.. .##.##. ###.### .##.##. ..#.#.. .......", // arrows
    };

    /// <summary>Rows 0-3 of each symbol packed 7 bits per row into one int, rows 4-6 into another.</summary>
    static (string a, string b) SymbolTables()
    {
        var a = new int[Symbols.Length];
        var b = new int[Symbols.Length];
        for (int d = 0; d < Symbols.Length; d++)
        {
            string[] rows = Symbols[d].Split(' ');
            int Row(int r) => rows[r].Aggregate(0, (acc, c) => (acc << 1) | (c == '#' ? 1 : 0));
            a[d] = (Row(0) << 21) | (Row(1) << 14) | (Row(2) << 7) | Row(3);
            b[d] = (Row(4) << 14) | (Row(5) << 7) | Row(6);
        }
        return (string.Join(", ", a), string.Join(", ", b));
    }

    /// <summary>
    /// What a coat of paint draws on a face, for every shader that shows one (a block's, a deco piece's): the livery patterns, the numerals
    /// and the stencils. Its shader brings <c>aastep</c>.
    /// </summary>
    public static readonly string Livery = LiveryCode();

    static string LiveryCode()
    {
        var (a, b) = GlyphTables();
        return @"
// The masks of what can be stencilled on a face (Stencils), a layer each.
uniform sampler2DArray stencils : filter_linear_mipmap_anisotropic, repeat_disable;
const int GLYPH_A[10] = { " + a + @" };
const int GLYPH_B[10] = { " + b + @" };
float glyph(int digit, vec2 g) {
    if (g.x < 0.0 || g.x >= 1.0 || g.y < 0.0 || g.y >= 1.0) return 0.0;
    int col = int(g.x * 5.0);
    int row = 6 - int(g.y * 7.0);
    int bits = row < 4 ? (GLYPH_A[digit] >> ((3 - row) * 5)) : (GLYPH_B[digit] >> ((6 - row) * 5));
    return float((bits >> (4 - col)) & 1);
}

// A numeral on a face (f: 0 to 1 across it and up it).
float digit(int d, vec2 f) { return glyph(d, (f - vec2(0.2, 0.14)) / vec2(0.6, 0.72)); }
// How much of the second colour a livery pattern puts here.
float livery(int pattern, vec2 uv) {
    vec2 f = fract(uv);
    if (pattern == 1) return aastep(0.16, f.y) * (1.0 - aastep(0.56, f.y)) + aastep(0.68, f.y) * (1.0 - aastep(0.8, f.y)); // stripes: a bold band and a pinstripe per block
    if (pattern == 2) return aastep(0.5, fract(uv.x - abs(f.y - 0.5) * 1.1)); // chevrons pointing along the face
    if (pattern == 3) return abs(aastep(0.5, f.x) - aastep(0.5, f.y));        // checkerboard, 2×2 per block
    if (pattern == 4) return aastep(0.5, fract((uv.x + uv.y) * 1.5));         // hazard stripes
    return 0.0;
}
// One of the set's stencils: its place in the sheet, and its quarter turns from bit 9. (across, down: how f runs over the screen; px: faces a pixel.)
float stencilled(int code, vec2 f, vec2 across, vec2 down, float px) {
    vec2 sf = vec2(f.x, 1.0 - f.y), sx = across * vec2(1.0, -1.0), sy = down * vec2(1.0, -1.0);
    for (int i = 0; i < code >> 9; i++) { sf = vec2(sf.y, 1.0 - sf.x); sx = vec2(sx.y, -sx.x); sy = vec2(sy.y, -sy.x); }
    float cover = textureGrad(stencils, vec3(sf, float(code & 511)), sx, sy).r;
    // Close by, where a texel is wider than a pixel, its edge is as crisp as a mask's.
    return clamp((cover - 0.5) * max(1.0, 0.008 / px) + 0.5, 0.0, 1.0);
}
";
    }

    static readonly Lazy<Texture2DArray> Sheet = new(() => SignSet.Masks(Stencils.Names.Count));

    /// <summary>The stencils' masks, as every shader that draws a coat takes them.</summary>
    public static Texture2DArray StencilSheet => Sheet.Value;

    /// <summary>Rows 0-3 of each digit packed 5 bits per row into one int, rows 4-6 into another.</summary>
    static (string a, string b) GlyphTables()
    {
        var a = new int[10];
        var b = new int[10];
        for (int d = 0; d < 10; d++)
        {
            string[] rows = Digits[d].Split(' ');
            int Row(int r) => rows[r].Aggregate(0, (acc, c) => (acc << 1) | (c == '#' ? 1 : 0));
            a[d] = (Row(0) << 15) | (Row(1) << 10) | (Row(2) << 5) | Row(3);
            b[d] = (Row(4) << 10) | (Row(5) << 5) | Row(6);
        }
        return (string.Join(", ", a), string.Join(", ", b));
    }

    // A part's own state, in the block and the glass shader alike (a door's leaf has surfaces of both): the same two first, as an
    // instance uniform goes by its place among its shader's.
    static readonly string OwnState = @"
instance uniform float powered = 1.0;
// A part's own clock for its pieces that spin up and down (StructureMesh sets it per part from Spooling.Clock): 0, still. A door's
// leaf: how far open it stands, 0 shut to 1.
instance uniform float spool_clock = 0.0;
// 1 on a door's leaf: the game's SkyLit then reads the daylight there with the doors' own cells as they are shut, however they stand.
varying flat float v_leaf;
const float LEAF_MARK = " + LeafMark.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + @";
// Half a door's leaf, slid into its jamb as it is, as far as its door stands open: what has passed the jamb is drawn no further than
// it, a plane across its way (its faces are rectangles along it, so that is a clean cut, here and in its shadow). Its pattern slides with it.
vec3 slide_leaf(inout vec3 p, vec3 n, inout vec2 uv, vec3 jamb, vec4 reach) {
    vec3 to = normalize(reach.xyz), by = reach.xyz * spool_clock;
    vec3 cut = to * max(dot(p + by - jamb, to), 0.0);
    vec3 above = abs(n.y) > 0.7 ? vec3(0.0, 0.0, -1.0) : vec3(0.0, 1.0, 0.0);
    uv -= vec2(dot(cut, cross(above, n)), dot(cut, above)) / reach.w;
    p += by - cut;
    return cut;
}
const float LID_MARK = " + LidMark.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + @";
// A lid, as far as it stands open: the first half a quarter turn out about the box axis reach.w names through its hinge, eased; the
// second a slide by reach.xyz, eased. Its pattern and pictures go with it.
void swing_lid(inout vec3 p, inout vec3 n, vec3 hinge, vec4 reach) {
    int k = int(reach.w + 0.5);
    float s = (k & 1) == 0 ? 1.0 : -1.0;
    vec3 axis = vec3(k / 2 == 0 ? s : 0.0, k / 2 == 1 ? s : 0.0, k / 2 == 2 ? s : 0.0);
    float a = 1.5707963 * smoothstep(0.0, 1.0, clamp(spool_clock * 2.0, 0.0, 1.0));
    float c = cos(a), sn = sin(a);
    vec3 q = p - hinge;
    p = hinge + q * c + cross(axis, q) * sn + axis * dot(axis, q) * (1.0 - c) + reach.xyz * smoothstep(0.0, 1.0, clamp(spool_clock * 2.0 - 1.0, 0.0, 1.0));
    n = n * c + cross(axis, n) * sn + axis * dot(axis, n) * (1.0 - c);
}
";

    const string Common = @"
vec3 to_linear(vec3 c) { c = clamp(c, 0.0, 1.0); return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); } // total: clamped, or MSAA's extrapolated colour gives NaN
vec3 unpack_rgb(int c) { return vec3(float((c >> 16) & 255), float((c >> 8) & 255), float(c & 255)) / 255.0; }
float lamp_hash(float p) { return fract(sin(p * 127.1) * 43758.5453); }
float aastep(float edge, float x) { float w = max(fwidth(x) * 0.7, 1e-4); return smoothstep(edge - w, edge + w, x); }
float hash3(vec3 p) { p = fract(p * 0.3183099 + 0.1); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float noise3(vec3 x) {
    vec3 i = floor(x); vec3 f = fract(x); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1,0,0)), f.x), mix(hash3(i + vec3(0,1,0)), hash3(i + vec3(1,1,0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0,0,1)), hash3(i + vec3(1,0,1)), f.x), mix(hash3(i + vec3(0,1,1)), hash3(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float fbm3(vec3 p) { return 0.55 * noise3(p) + 0.3 * noise3(p * 2.03 + 3.1) + 0.15 * noise3(p * 4.07 + 7.7); }
vec2 hash2(vec2 p) { float a = hash3(vec3(p, 1.7)); return vec2(a, hash3(vec3(p, a * 13.1 + 4.3))); }
// One block's seed: the mesher's, in the colour's alpha, or (merged faces, where that reads 1) from
// which block of which plane this is. Either way it depends only on the block, so remeshing can't change it.
// The seed is snapped to the mesher's 1/128 steps: interpolation jitters it a hair, and the hashes would turn that into speckle.
float block_seed(float alpha, vec2 uv, float plane) { return alpha > 0.998 ? hash3(vec3(floor(uv), floor(plane * 3.0 + 0.5))) : floor(alpha * 128.0 + 0.5) / 128.0; }
// Worley borders: 1 on a line between cells. Thin lines that branch and meet, as real cracks do.
float crack_lines(vec2 p, float seed, float width) {
    vec2 ip = floor(p); vec2 fp = fract(p); float d1 = 9.0; float d2 = 9.0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
        vec2 g = vec2(float(x), float(y));
        float d = length(g + hash2(ip + g + seed * 37.0) - fp);
        if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) { d2 = d; }
    }
    return 1.0 - aastep(width, d2 - d1);
}
// Worley cells: 1 inside round pits scattered over the face.
float pits(vec2 p, float seed, float radius) {
    vec2 ip = floor(p); vec2 fp = fract(p); float d1 = 9.0;
    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
        vec2 g = vec2(float(x), float(y));
        d1 = min(d1, length(g + hash2(ip + g + seed * 53.0) - fp));
    }
    return 1.0 - aastep(radius, d1);
}
// Scuffs: a few short straight scratches across a block, each at its own angle.
float scratches(vec2 f, float seed) {
    float m = 0.0;
    for (int i = 0; i < 6; i++) {
        float k = float(i) + seed * 17.0;
        float a = hash3(vec3(k, 1.0, 2.0)) * 3.1416;
        vec2 c = vec2(hash3(vec3(k, 3.0, 4.0)), hash3(vec3(k, 5.0, 6.0))) * 0.8 + 0.1;
        vec2 dir = vec2(cos(a), sin(a));
        vec2 q = f - c;
        float len = 0.12 + 0.22 * hash3(vec3(k, 7.0, 8.0));
        m = max(m, (1.0 - aastep(0.007, abs(dot(q, vec2(-dir.y, dir.x))))) * (1.0 - aastep(len, abs(dot(q, dir)))));
    }
    return m;
}
";

    /// <summary>Added to a moving piece's rate (Move1.w) when it runs on its part's own clock (<see cref="Spool"/>): rates stay far below it.</summary>
    public const float SpoolMark = 1000f;

    /// <summary>
    /// Added to a moving piece's rate (Move1.w) once if its block's aim yaws it, twice if it pitches it too (<see cref="PartMotion.AimedBy"/>),
    /// past every spin and spool: turned by the aim after its own motion.
    /// </summary>
    public const float AimMark = 10000f;

    /// <summary>A door's leaf (<see cref="MotionKind.Leaf"/>) has minus this for its rate (Move1.w), far past every slide's.</summary>
    public const float LeafMark = 100000f;

    /// <summary>A lid (<see cref="MotionKind.Lid"/>) has minus this for its rate, past a leaf's.</summary>
    public const float LidMark = 3 * LeafMark;

    /// <summary>A landing leg's limb (<see cref="MotionKind.Leg"/>) has minus this for its rate, and which limb it is with it, past a lid's.</summary>
    public const float LegMark = 10 * LeafMark;

    /// <summary>
    /// How a landing leg's own instance stands. A gear never aims or spins, so its leg is told by what those use: the thigh's, the shin's and the ram's turns
    /// as aim_pivot, the shoe's two as aim_yaw and aim_pitch, how far its ankle is down as spool_clock; aim_axis and pitch_axis are the ways up and across it.
    /// </summary>
    public static void SetLeg(GeometryInstance3D g, in LegPose at)
    {
        g.SetInstanceShaderParameter("aim_pivot", new Vector3(at.Thigh, at.Shin, at.Ram));
        g.SetInstanceShaderParameter("aim_yaw", at.Along);
        g.SetInstanceShaderParameter("aim_pitch", at.Aside);
        g.SetInstanceShaderParameter("spool_clock", at.Down);
    }

    /// <summary>An aimed block's own instance (<see cref="MeshBuffers.Aim"/>): the pivot and axes its aim turns its pieces about.</summary>
    public static void SetAim(GeometryInstance3D g, (Vector3, Vector3, Vector3)? aim)
    {
        if (aim is not var (pivot, up, across)) return;
        g.SetInstanceShaderParameter("aim_pivot", pivot);
        g.SetInstanceShaderParameter("aim_axis", up);
        g.SetInstanceShaderParameter("pitch_axis", across);
    }

    static string OpaqueCode()
    {
        var (a, b) = GlyphTables();
        var (sa, sb) = SymbolTables();
        return @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// 1 while the structure has power: without it its devices' status lights and screens go dim.
" + OwnState + @"
// A turret's aim (StructureMesh sets it per block from Structure.AimOf): its pitch about pitch_axis, then its yaw about its up
// (aim_axis), both through aim_pivot (the mesh's frame; SetAim sets these three from the mesher's MeshBuffers.Aim).
instance uniform float aim_yaw = 0.0;
instance uniform float aim_pitch = 0.0;
instance uniform vec3 aim_pivot = vec3(0.0);
instance uniform vec3 aim_axis = vec3(0.0, 1.0, 0.0);
instance uniform vec3 pitch_axis = vec3(-1.0, 0.0, 0.0);
// 1 while the turret holds its fire for a block of our own (StructureMesh, from Turrets.Holding).
instance uniform float holds = 0.0;
// What the structure's gauges read (SetReadouts): Reading's figures in its order, four then two, then whether the charge is low. All full till it is set.
instance uniform vec4 readouts = vec4(1.0);
instance uniform vec4 readouts2 = vec4(1.0, 1.0, 0.0, 0.0);
bool is_gauge(int flags) { return ((flags >> 11) & 1) == 1 && ((flags >> 16) & 1) == 0 && ((flags >> 12) & 3) == 3 && ((flags >> 20) & 7) == " + GaugeLamp + @"; }
// The daylight in the structure's cells (the game's StructureSky, DayFlood.Shown): how lit each is and from which way; what it was
// before it last changed (dark_was, on that one's own cells); whether each is air (dark_air); and how far it has turned from then to now.
// dark_alone: whether each of the two, then and now, was worked out from the world round it, and so is all there is to say (the game's SkyLit reads it).
// All open till it is set (dark_on).
uniform sampler3D dark_field : hint_default_white, filter_linear, repeat_disable;
uniform sampler3D dark_was : hint_default_white, filter_linear, repeat_disable;
uniform sampler3D dark_air : hint_default_white, filter_linear, repeat_disable;
uniform sampler3D dark_was_air : hint_default_white, filter_linear, repeat_disable;
uniform float dark_on = 0.0;
uniform float dark_turn = 1.0;
uniform vec3 dark_min = vec3(0.0);
uniform vec3 dark_size = vec3(1.0);
uniform vec3 dark_was_min = vec3(0.0);
uniform vec3 dark_was_size = vec3(1.0);
uniform vec2 dark_alone = vec2(0.0);
uniform float dark_cell = 1.0;
// Which of the structure's lamps each of its cells sees (the game's LampSight), in a grid of their own from lamp_min: a bit a lamp's number, the last
// one for air; the same before it last changed (lamp_saw), and how far it has turned from that (lamp_turn). lamp_own is the structure's number, 0 till it has lamps to tell apart.
uniform sampler3D lamp_sees : hint_default_white, filter_nearest, repeat_disable;
uniform sampler3D lamp_saw : hint_default_white, filter_nearest, repeat_disable;
uniform float lamp_own = 0.0;
uniform vec3 lamp_min = vec3(0.0);
uniform float lamp_turn = 1.0;
const float SPOOL_MARK = " + SpoolMark.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + @";
const float AIM_MARK = " + AimMark.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + @";

// The pictures of the signs the looks name, a layer each.
uniform sampler2DArray signs : source_color, filter_linear_mipmap_anisotropic, repeat_disable;

varying flat vec2 v_paint;
varying vec2 v_sign;
varying vec3 v_local;
varying float v_plane;
// Where a face's daylight is read, half a cell out from it in the structure's own grid, and which way it faces (day_at, in the fragment: a
// big face drawn as one piece reads it all across, not only at its corners).
varying vec3 v_dark_at;
varying vec3 v_dark_n;
varying float v_wall;
varying vec3 v_right;
varying vec3 v_up;

const int SYMBOL_A[" + Symbols.Length + @"] = { " + sa + @" };
const int SYMBOL_B[" + Symbols.Length + @"] = { " + sb + @" };
" + Common + @"
// How open to the day a surface facing n is at a spot in the structure, 0 cut off to 1: by the daylight coming at it in the air round
// the spot, solid cells left out (they hold none, from no way).
// (at: half a cell out from the surface; back: that half cell. Where it is in a wall as close as that, the surface's own spot, one fading into the other.)
float day_at(sampler3D field, sampler3D air, vec3 at, vec3 back, vec3 n) {
    float a = textureLod(air, at, 0.0).r;
    vec4 l = textureLod(field, at, 0.0);
    float lit = a > 0.002 ? clamp((l.r + dot(l.gba - 128.0 / 255.0, n)) / a, 0.0, 1.0) : 0.0;
    if (a < 0.5) {
        float b = textureLod(air, at - back, 0.0).r;
        vec4 k = textureLod(field, at - back, 0.0);
        float there = l.r + dot(l.gba - 128.0 / 255.0, n), here = k.r + dot(k.gba - 128.0 / 255.0, n);
        // (A spot with no air in it knows nothing: what little there is at both is gone by, and with next to none at either, what is half a cell out alone.)
        float own = mix(a + b > 0.02 ? clamp((there + here) / (a + b), 0.0, 1.0) : lit, b > 0.02 ? clamp(here / b, 0.0, 1.0) : 0.0, smoothstep(0.02, 0.06, b));
        lit = mix(own, lit, smoothstep(0.02, 0.5, a));
    }
    return lit * lit;
}
// The eight cells round the spot being lit, read once for all its lamps: each one's lamps as bits (LampSight), and how near each cell is.
varying flat uvec4 lamp_a;
varying flat uvec4 lamp_b;
varying flat uvec4 lamp_was_a;
varying flat uvec4 lamp_was_b;
varying vec3 lamp_part;
uint lamp_cell(sampler3D of, ivec3 c) {
    uvec4 b = uvec4(texelFetch(of, clamp(c, ivec3(0), textureSize(of, 0) - 1), 0) * 255.0 + 0.5);
    return b.r | (b.g << 8u) | (b.b << 16u) | (b.a << 24u);
}
uvec4 lamp_cells(sampler3D of, ivec3 c) {
    return uvec4(lamp_cell(of, c), lamp_cell(of, c + ivec3(1, 0, 0)), lamp_cell(of, c + ivec3(0, 1, 0)), lamp_cell(of, c + ivec3(1, 1, 0)));
}
// How much of one lamp's light gets to the spot, by the share of the air round it the lamp is seen from (a cell's last bit: it holds air).
float lamp_share(uint bit, uvec4 a, uvec4 b) {
    vec4 near = vec4((1.0 - lamp_part.x) * (1.0 - lamp_part.y), lamp_part.x * (1.0 - lamp_part.y), (1.0 - lamp_part.x) * lamp_part.y, lamp_part.x * lamp_part.y);
    vec4 wa = near * (1.0 - lamp_part.z) * vec4(a >> uvec4(31u)), wb = near * lamp_part.z * vec4(b >> uvec4(31u));
    float air = dot(wa + wb, vec4(1.0));
    return air > 0.002 ? (dot(wa, vec4((a >> uvec4(bit)) & uvec4(1u))) + dot(wb, vec4((b >> uvec4(bit)) & uvec4(1u)))) / air : 0.0;
}
// How much of a light gets here, known by its shine (LampSight.Shine): all of any that isn't one of the structure's own lamps.
float own_lamp(float shine) {
    float k = floor((shine * 0.5 - 0.5) * 4194304.0 + 0.5), n = k - 32.0 * lamp_own;
    if (lamp_own < 0.5 || n < 1.0 || n > 31.0) return 1.0;
    uint bit = uint(n) - 1u;
    float now = lamp_share(bit, lamp_a, lamp_b);
    return lamp_turn >= 1.0 ? now : mix(lamp_share(bit, lamp_was_a, lamp_was_b), now, lamp_turn);
}
" + Livery + @"
float symbol(int s, vec2 g) {
    if (s <= 0 || s >= " + Symbols.Length + @" || g.x < 0.0 || g.x >= 1.0 || g.y < 0.0 || g.y >= 1.0) return 0.0;
    int col = int(g.x * 7.0);
    int row = 6 - int(g.y * 7.0);
    int bits = row < 4 ? (SYMBOL_A[s] >> ((3 - row) * 7)) : (SYMBOL_B[s] >> ((6 - row) * 7));
    return float((bits >> (6 - col)) & 1);
}

// p turned by a radians about the unit axis k (Rodrigues).
vec3 turn_about(vec3 p, vec3 k, float a) {
    float c = cos(a), s = sin(a);
    return p * c + cross(k, p) * s + k * dot(k, p) * (1.0 - c);
}

// A landing leg's limb, from where it lies folded, as its leg stands (SetLeg; LandingLeg.Moved is the same): turned about its pivot, which the thigh
// carries at arm from the hip, all about the way across the leg; the shoe, and the hub it hangs by, come straight down with the ankle. 0 the thigh, 1 the
// shin, 2 and 3 the ram's barrel and rod, 4 the ankle's hub, 5 the shoe, turned to its side as well.
const float LEG_MARK = " + LegMark.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + @";
void stand_leg(inout vec3 p, inout vec3 n, vec3 pivot, vec3 arm, int limb) {
    vec3 to = turn_about(arm, pitch_axis, aim_pivot.x) - arm, q = p - pivot;
    if (limb == 5) {
        vec3 along = cross(pitch_axis, aim_axis);
        q = turn_about(q, along, aim_pitch);
        n = turn_about(n, along, aim_pitch);
    }
    if (limb > 3) to -= aim_axis * spool_clock;
    float a = limb == 0 ? aim_pivot.x : limb == 1 ? aim_pivot.y : limb < 4 ? aim_pivot.z : aim_yaw;
    p = pivot + to + turn_about(q, pitch_axis, a);
    n = turn_about(n, pitch_axis, a);
}

void vertex() {
    v_paint = UV2;
    v_local = VERTEX;
    v_plane = dot(VERTEX, NORMAL);
    v_dark_at = VERTEX + NORMAL * dark_cell * 0.5;
    v_dark_n = NORMAL;
    // A sign's polygon brings its place on its picture, a gauge's the share of its reading: its face's own UV, which its surface, grime and damage go by, is worked out here as the mesher lays it.
    v_sign = UV;
    if ((int(round(UV2.y)) & " + SignMark + @") == " + SignMark + @" || is_gauge(int(round(UV2.y)))) {
        vec3 rise = abs(NORMAL.y) > 0.7 ? vec3(0.0, 0.0, -1.0) : vec3(0.0, 1.0, 0.0);
        UV = vec2(dot(VERTEX + 0.5, cross(rise, NORMAL)), dot(VERTEX + 0.5, rise));
    }
    // A device's moving piece (the mesher's Move1, Move2): turned about its pivot, or slid to and fro; its pattern stays on it.
    // A rate past the spool mark runs on the part's own clock (spool_clock) rather than the shader's; past the aim marks it is
    // then aimed by its block: pitched about the barrels' axis (twice past), then yawed about the block's up.
    float rate = CUSTOM1.w, clock = TIME;
    v_leaf = rate < -LEAF_MARK * 0.5 ? 1.0 : 0.0;
    if (rate < -LEG_MARK * 0.5) {
        v_leaf = 0.0;
        stand_leg(VERTEX, NORMAL, CUSTOM1.xyz, CUSTOM2.xyz, int(-rate - LEG_MARK + 0.5));
        v_dark_at = VERTEX + NORMAL * dark_cell * 0.5; // (it stands out of its block: lit as where it is)
        v_dark_n = NORMAL;
        rate = 0.0;
    } else if (rate < -LID_MARK * 0.5) {
        swing_lid(VERTEX, NORMAL, CUSTOM1.xyz, CUSTOM2);
        rate = 0.0;
    } else if (v_leaf > 0.5) {
        vec3 cut = slide_leaf(VERTEX, NORMAL, UV, CUSTOM1.xyz, CUSTOM2);
        v_local -= cut;
        rate = 0.0;
    }
    float aimed = rate > 0.0 ? floor(rate / AIM_MARK + 0.5) : 0.0;
    rate -= aimed * AIM_MARK;
    if (abs(rate) > SPOOL_MARK * 0.5) { rate -= sign(rate) * SPOOL_MARK; clock = spool_clock; }
    if (rate > 0.0) {
        float a = rate * clock + CUSTOM2.w;
        VERTEX = CUSTOM1.xyz + turn_about(VERTEX - CUSTOM1.xyz, CUSTOM2.xyz, a);
        NORMAL = turn_about(NORMAL, CUSTOM2.xyz, a);
    } else if (rate < 0.0) {
        VERTEX += CUSTOM2.xyz * sin(-rate * clock + CUSTOM2.w);
    }
    if (aimed > 1.5) { VERTEX = aim_pivot + turn_about(VERTEX - aim_pivot, pitch_axis, aim_pitch); NORMAL = turn_about(NORMAL, pitch_axis, aim_pitch); }
    if (aimed > 0.5) { VERTEX = aim_pivot + turn_about(VERTEX - aim_pivot, aim_axis, aim_yaw); NORMAL = turn_about(NORMAL, aim_axis, aim_yaw); }
    v_wall = 1.0 - abs(NORMAL.y);
    // The face's across and up as the mesher lays out its UV (up is +Y on walls, -Z on floors and roofs), in view space for the normal.
    vec3 up = abs(NORMAL.y) > 0.7 ? vec3(0.0, 0.0, -1.0) : vec3(0.0, 1.0, 0.0);
    v_right = (MODELVIEW_MATRIX * vec4(normalize(cross(up, NORMAL)), 0.0)).xyz;
    v_up = (MODELVIEW_MATRIX * vec4(up, 0.0)).xyz;
}

// ---- Material detail ----------------------------------------------------------------------
// Each feature darkens or lightens a shade (albedo) and tips a slope (which way the surface's
// normal leans across the face). 'fine' work (rivets, grain, grit) fades out as a block shrinks on screen. A plate's lines and bevels
// go by 'wide', how much of the face a pixel covers along each of its axes: on a floor seen low, the lines that run away from the eye
// stay as long as there is room for them, and those that cross it thin out into the plates' own tone, none of them stopping dead.

// How much of a pixel a line fills: it lies 'reach' to each side of a joint this far away, joints 1 apart, and the pixel is 'wide' across it.
// Many joints to a pixel give their share of it, so far plates are as dark, all over, as their lines made them near.
float joint(float away, float reach, float wide) {
    float soft = 1.8 * wide; // a little more than a pixel, so a thin line doesn't crawl from one to the next as the eye moves
    float part = clamp((min(away + 0.5 * soft, reach) - max(away - 0.5 * soft, -reach)) / soft, 0.0, 1.0);
    return mix(part, 2.0 * reach, smoothstep(0.1, 0.3, wide));
}
// The joints round a plate, both ways.
float joints(vec2 f, float reach, vec2 wide) {
    vec2 b = 0.5 - abs(f - 0.5);
    return 1.0 - (1.0 - joint(b.x, reach, wide.x)) * (1.0 - joint(b.y, reach, wide.y));
}
// Whether something this size across still has room on screen, along each axis.
vec2 room(float size, vec2 wide) { return 1.0 - smoothstep(0.3, 0.8, wide / size); }

// A bevel round a plate of this size: the surface leans out towards each edge over its last w.
void bevel(vec2 q, vec2 size, float w, vec2 k, inout vec2 slope) {
    vec2 d = min(q, size - q);
    vec2 toward = vec2(q.x < size.x * 0.5 ? -1.0 : 1.0, q.y < size.y * 0.5 ? -1.0 : 1.0);
    if (d.x < d.y) slope.x += toward.x * k.x * (1.0 - smoothstep(0.0, w, d.x));
    else slope.y += toward.y * k.y * (1.0 - smoothstep(0.0, w, d.y));
}

// A domed rivet or bolt at c: a dark rim, a lighter crown, leaning away from its middle.
void rivet(vec2 p, vec2 c, float r, float k, inout float shade, inout vec2 slope) {
    vec2 rel = p - c;
    float d = length(rel);
    float inside = 1.0 - aastep(r, d);
    float rim = (1.0 - aastep(r + 0.007, d)) * aastep(r * 0.7, d);
    shade *= mix(1.0, mix(1.0, 0.74, rim) * mix(1.0, 1.08, inside * (1.0 - rim)), k);
    slope += inside * rel / max(r, 1e-4) * 0.9 * k;
}

// ---- Platings -----------------------------------------------------------------------------
// Each plating has its own surface, bare or under paint, told apart by the shape of its plates:
// polymer is soft and moulded, iron small riveted plates, hardened large plates raised over their seams,
// combat big flat plates, a key let in across each joint, concrete cast panels, precursor alloy has no seams at all. Machines'
// own panels (metal 0) are the plain seam and screws.

// A machine's panel: a seam and soft bevel round each block, its own tone, a faint brushed grain, a screw in each corner.
void machine_detail(vec2 uv, vec2 f, float seed, float fine, float tone, vec2 wide, inout float shade, inout vec2 slope) {
    shade *= 1.0 - 0.45 * joints(f, 0.016, wide);
    bevel(f, vec2(1.0), 0.05, 0.45 * room(0.05, wide), slope);
    shade *= 1.0 + (seed - 0.5) * 0.07 * tone;
    shade *= 1.0 + (noise3(vec3(uv.x * 3.0, uv.y * 110.0, seed * 17.0)) - 0.5) * 0.08 * fine;
    rivet(f, vec2(f.x < 0.5 ? 0.055 : 0.945, f.y < 0.5 ? 0.055 : 0.945), 0.014, fine, shade, slope);
}

// Polymer: one moulded piece, a soft rounded edge, a faint mould line, an ejector-pin dimple, fine stipple. No plates.
void polymer_detail(vec2 uv, vec2 f, float seed, float fine, vec2 wide, inout float shade, inout vec2 slope) {
    shade *= 1.0 - 0.18 * joints(f, 0.01, wide);
    bevel(f, vec2(1.0), 0.17, 0.4 * room(0.17, wide), slope);
    vec2 h = f - 0.5;
    float pin = 1.0 - aastep(0.035, length(h));
    shade *= mix(1.0, 0.8, pin * fine);
    slope -= pin * h / 0.035 * 0.35 * fine;
    shade *= 1.0 + (noise3(vec3(uv * 40.0, seed * 9.0)) - 0.5) * 0.07 * fine;
}

// Iron: small plates, a quarter block each, in straight rows, a rivet at each plate's corners.
void iron_detail(vec2 uv, float seed, float fine, vec2 wide, inout float shade, inout vec2 slope) {
    vec2 p = uv * 4.0, q = fract(p);
    // So many small plates read as tiles from further off, so their lines go even there, to the tone they have on the whole.
    shade *= 1.0 - 0.5 * mix(0.078, joints(q, 0.02, wide * 4.0), fine);
    bevel(q, vec2(1.0), 0.16, 0.5 * fine * room(0.04, wide), slope);
    shade *= 1.0 + (hash3(vec3(floor(p), seed * 9.0)) - 0.5) * 0.12 * fine;
    rivet(q, vec2(q.x < 0.5 ? 0.17 : 0.83, q.y < 0.5 ? 0.17 : 0.83), 0.075, fine, shade, slope);
}

// Hardened: one big thick plate a block, raised over a lower rim with a dark seam down its middle, no fixings.
void hardened_detail(vec2 uv, vec2 f, float seed, float fine, float tone, vec2 wide, inout float shade, inout vec2 slope) {
    vec2 b = 0.5 - abs(f - 0.5), to = sign(f - 0.5), lip = room(0.04, wide);
    shade *= 1.0 - 0.65 * joints(f, 0.012, wide);
    // The rim lies lower than the plate: a little darker, the step up to it catching the light.
    float rim = 1.0 - aastep(0.10, min(b.x, b.y));
    shade *= 1.0 - 0.24 * mix(0.36, rim, min(lip.x, lip.y));
    vec2 on = smoothstep(0.085, 0.10, b) * (1.0 - smoothstep(0.10, 0.115, b)) * lip;
    if (b.x < b.y) slope.x += to.x * on.x * 1.6; else slope.y += to.y * on.y * 1.6;
    shade *= 1.0 + (hash3(vec3(floor(uv), seed * 9.0)) - 0.5) * 0.1 * tone;
    shade *= 1.0 + (noise3(vec3(uv * 11.0, seed * 5.0)) - 0.5) * 0.08 * fine;
}

// Combat: a big flat plate a block, framed by a straight dark seam, with one long square key let in across the joint in the middle of each
// side, half in each plate: somewhat darker than the plate, and with no line round it, as a closed line makes it a loose bar. It is the same
// from either side of the joint, so a face needn't know what stands beside it: at a rim a plate keeps its whole frame, and round a corner or
// a slope's edge the two halves meet.
void combat_detail(vec2 f, float seed, float tone, vec2 wide, inout float shade, inout vec2 slope) {
    // Each axis: b, how far the block line is; r, below 0 in that side's key; n, below 0 in the seam or the key.
    vec2 h = f - 0.5, a = abs(h), b = 0.5 - a, r = max(b - 0.07, a.yx - 0.25), n = min(b - 0.024, r);
    float seam = 1.0 - (1.0 - joint(b.x, 0.024, wide.x)) * (1.0 - joint(b.y, 0.024, wide.y));
    vec2 ends = mix(clamp((0.25 - a.yx) / wide.yx + 0.5, 0.0, 1.0), vec2(0.5), smoothstep(0.1, 0.3, wide.yx)); // a key goes half way along its side
    float key = 1.0 - (1.0 - joint(b.x, 0.07, wide.x) * ends.x) * (1.0 - joint(b.y, 0.07, wide.y) * ends.y);
    bool turned = n.y < n.x; // the nearer side's, laid along x
    if (turned) { h = h.yx; a = a.yx; b = b.yx; r = r.yx; n = n.yx; wide = wide.yx; }
    vec2 way = r.x < b.x - 0.024 && a.y - 0.25 > b.x - 0.07 ? vec2(0.0, -sign(h.y)) : vec2(sign(h.x), 0.0);
    float across = dot(abs(way), wide);
    slope += (turned ? way.yx : way) * aastep(0.0, n.x) * (1.0 - smoothstep(0.022, 0.036, n.x)) * 1.3 * (1.0 - smoothstep(0.009, 0.03, across));
    float plate = mix(0.96, mix(0.8, 1.0, smoothstep(0.0, 0.076, n.x)), 1.0 - smoothstep(0.02, 0.08, across));
    shade *= mix(mix(plate, 0.22, seam), 0.62, key);
    shade *= 1.0 + (seed - 0.5) * 0.12 * tone;
}

// Concrete: cast panels a block square, a chamfered joint, pour lines along walls, form-tie holes, aggregate speckle over a soft mottle.
void concrete_detail(vec2 uv, vec2 f, float wall, float fine, vec2 wide, inout float shade, inout vec2 slope) {
    shade *= 1.0 - 0.3 * joints(f, 0.01, wide);
    bevel(f, vec2(1.0), 0.06, 0.9 * room(0.06, wide), slope);
    shade *= 1.0 + (noise3(vec3(uv * 1.3, 4.1)) - 0.5) * 0.12;
    float lift = uv.y * 3.0 + (noise3(vec3(uv.x * 2.0, 0.0, 7.3)) - 0.5) * 0.14;
    shade *= 1.0 - 0.16 * wall * joint(0.5 - abs(fract(lift) - 0.5), 0.0175, wide.y * 3.0);
    vec2 h = fract(f * 2.0) - 0.5;
    float hole = 1.0 - aastep(0.026, length(h));
    shade *= mix(1.0, 0.42, hole * fine);
    slope -= hole * h / 0.026 * 0.6 * fine;
    float g = hash3(vec3(floor(uv * 72.0), 2.7));
    shade *= 1.0 + (g > 0.9 ? 0.09 : g < 0.08 ? -0.09 : 0.0) * fine;
}

// Precursor alloy: no seams, no fixings. Flowing contour ridges that never repeat, leaning the surface and tinting it cold.
float flow_ridge(vec2 uv, float plane) {
    vec3 q = vec3(uv * 0.8, plane * 0.37);
    return 0.5 + 0.5 * sin((0.6 * noise3(q) + 0.4 * noise3(q * 2.03 + 3.1)) * 26.0);
}
void alien_detail(vec2 uv, float plane, float coarse, inout float shade, inout vec2 slope, inout vec3 tint) {
    float h = flow_ridge(uv, plane);
    float e = 0.03;
    slope += vec2(flow_ridge(uv + vec2(e, 0.0), plane) - h, flow_ridge(uv + vec2(0.0, e), plane) - h) / e * 0.22 * coarse;
    shade *= mix(1.0, 0.8 + 0.3 * h, coarse);
    tint = mix(vec3(1.0), vec3(0.9, 1.05, 1.08), h * coarse);
}

// Carpet: a short dense pile of tufts 5 mm across that stand anyhow, each its own tone, in flecks and soft patches. It goes by the place on
// the floor alone, never by the block, so it has no joints and no repeat. Each size is gone before it nears a pixel (wide: how much floor a
// pixel covers), and each averages out to nothing, so what is left far off is the same colour, even.
float pile_seen(float wide, float a_metre) { return 1.0 - smoothstep(0.35, 0.75, wide * a_metre); }
void carpet_detail(vec2 uv, float wide, inout float shade, inout vec2 slope) {
    float tufts = pile_seen(wide, 185.0);
    if (tufts > 0.0) {
        vec2 t = uv * 185.0, ip = floor(t), fp = fract(t), off = vec2(0.0);
        float near = 9.0, own = 0.0;
        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) {
            vec2 g = vec2(float(x), float(y)), h = hash2(ip + g);
            vec2 to = g + 0.1 + 0.8 * h - fp;
            float d = dot(to, to);
            if (d < near) { near = d; off = to; own = fract(h.x * 7.0 + h.y * 3.0); }
        }
        shade *= 1.0 + ((0.2 - min(near, 0.45)) * 0.75 + (own - 0.5) * 0.6) * tufts;
        slope -= off * 0.6 * tufts;
    }
    shade *= 1.0 + (noise3(vec3(uv * 64.0, 3.7)) - 0.5) * 0.42 * pile_seen(wide, 64.0);
    shade *= 1.0 + (noise3(vec3(uv * 23.0, 2.2)) - 0.5) * 0.24 * pile_seen(wide, 23.0);
    shade *= 1.0 + (noise3(vec3(uv * 6.0, 6.1)) - 0.5) * 0.14 * pile_seen(wide, 6.0);
    shade *= 1.0 + (noise3(vec3(uv * 1.3, 9.4)) - 0.5) * 0.14;
}

// Metal dents and scorches: scratches through the paint, then bare metal and cracks, then soot and hot tears.
void wear_metal(int damage, vec2 uv, vec2 f, float edge, float seed, float n, bool holed, inout vec3 col, inout vec3 emission, inout float grit) {
    float scorch = smoothstep(0.66 - float(damage) * 0.1, 0.72 - float(damage) * 0.09, n);
    float s = scratches(f, seed);
    col = mix(col, max(col * 1.5, vec3(0.34, 0.33, 0.32)), s * 0.85);
    if (damage >= 2) {
        float peel = smoothstep(0.5, 0.56, fbm3(vec3(uv * 3.1, seed * 9.0)));
        col = mix(col, vec3(0.2, 0.2, 0.21), peel * 0.8);
        float broken = 1.0 - aastep(0.03 + 0.07 * noise3(vec3(uv * 9.0, seed * 5.0)), edge);
        float crack = crack_lines(uv * 2.6, seed, 0.035);
        col = mix(col, vec3(0.012, 0.011, 0.01), max(broken, crack) * 0.95);
        grit = max(grit, peel * 0.5);
    }
    col = mix(col, vec3(0.018, 0.016, 0.014), scorch * (damage == 1 ? 0.75 : 0.92));
    if (damage == 3) {
        col = mix(col, vec3(0.02, 0.018, 0.016), 0.72);
        float tear = crack_lines(uv * 3.4, seed + 0.31, 0.03);
        col = mix(col, vec3(0.006), tear);
        // Only the odd seam still glows: a burned plate, not a lava tile.
        emission += vec3(1.0, 0.3, 0.04) * tear * smoothstep(0.6, 0.72, n) * 1.5;
        grit = 1.0;
        // Shapes that can't be torn open in the mesh are burned through instead.
        if (!holed) col = mix(col, vec3(0.004), smoothstep(0.6, 0.66, fbm3(vec3(uv * 2.0, seed * 3.0 + 2.0))));
    }
}

// Concrete chips: pale pits and dust, wide cracks with broken corners, then rubble and rusty rebar.
void wear_concrete(int damage, vec2 uv, vec2 f, float edge, float seed, float n, inout vec3 col, inout float grit) {
    float chip = pits(uv * (damage == 1 ? 4.0 : 6.0), seed, damage == 1 ? 0.17 : 0.3);
    col = mix(col, col * 0.42, chip);
    col = mix(col, col * 1.18 + vec3(0.03), (1.0 - chip) * smoothstep(0.5, 0.7, n) * 0.5);
    grit = 1.0;
    if (damage >= 2) {
        float crack = crack_lines(uv * 2.2, seed, damage == 2 ? 0.05 : 0.09);
        float corner = 1.0 - aastep(0.05 + 0.13 * noise3(vec3(uv * 7.0, seed * 5.0)), edge);
        col = mix(col, col * 0.16, max(crack, corner));
    }
    if (damage == 3) {
        col = mix(col, col * 0.45, smoothstep(0.4, 0.55, n));
        float pit = pits(uv * 2.0, seed + 0.5, 0.36);
        float bar = 1.0 - aastep(0.035, abs(fract(uv.x * 3.0 + 0.5 * seed) - 0.5));
        col = mix(col, vec3(0.012), pit * 0.9);
        col = mix(col, vec3(0.2, 0.07, 0.02), pit * bar);
    }
}

// Alien alloy bruises and bleeds light: dark blooms, then glowing veins, then a burned shell over a bright wound.
void wear_alien(int damage, vec2 uv, float seed, float n, inout vec3 col, inout vec3 emission, inout float grit) {
    vec3 glow = mix(vec3(0.1, 0.95, 0.75), vec3(0.75, 0.2, 1.0), seed);
    float bruise = smoothstep(0.55 - float(damage) * 0.08, 0.68 - float(damage) * 0.08, n);
    col = mix(col, vec3(0.05, 0.02, 0.07), bruise * 0.85);
    emission += glow * bruise * 0.025 * float(damage);
    if (damage >= 2) {
        float vein = crack_lines(uv * 2.4, seed, 0.03);
        col = mix(col, vec3(0.01), vein);
        emission += glow * vein * (damage == 2 ? 0.8 : 1.6);
        grit = max(grit, 0.6);
    }
    if (damage == 3) {
        float wound = smoothstep(0.64, 0.7, fbm3(vec3(uv * 2.0, seed * 3.0 + 2.0)));
        col = mix(col, vec3(0.012, 0.01, 0.016), 0.85);
        emission += glow * wound * 0.9;
        grit = 1.0;
    }
}

float luma(vec3 c) { return dot(c, vec3(0.3, 0.59, 0.11)); }

void fragment() {
    // (Rounded, never + 0.5: past 8388608 a float holds no halves, and an odd number would go up by one.)
    int accent_rgb = int(round(v_paint.x));
    int flags = int(round(v_paint.y));
    int pattern = flags & 7;
    int stencil = (flags >> 3) & 15;
    int tex = (flags >> 7) & 3;
    int damage = (flags >> 9) & 3;
    int glow = (flags >> 11) & 1;
    int metal = (flags >> 12) & 3;
    int grime = (flags >> 14) & 3;
    int painted = (flags >> 16) & 1;
    int wear = (flags >> 17) & 3;
    bool holed = ((flags >> 19) & 1) == 1;
    int carpet = holed && damage < 2 && tex == 1 && glow == 0 ? metal : 0; // (Pile, Binding)
    int lamp = (flags >> 20) & 7;
    bool status = glow == 1 && painted == 0 && metal == 3;
    bool lampPaint = glow == 1 && painted == 1;
    int lampShape = pattern;
    // A lamp's brightness step (LightSettings.PackStep) rides in its stencil bits, which a glowing face never draws: not a status light's, not a symbol's.
    bool lampFace = glow == 1 && !status && pattern != 7;
    int step = lampFace ? ((stencil & 7) >= 4 ? (stencil & 7) - 8 : (stencil & 7)) : 0;
    float level = step <= -2 ? 0.25 : step == -1 ? 0.5 : step == 1 ? 1.5 : step == 2 ? 2.0 : step >= 3 ? 3.4 : 1.0;
    // A steady lamp just switched on (LightSettings.Warming): its accent says when, in hundredths of the lamp clock's hour, and it warms up.
    if (lampFace && lamp == 0 && (stencil & 8) != 0) {
        float since = mod(TIME - float(accent_rgb & 524287) / 100.0 + 3600.0, 3600.0);
        float x = clamp(since / 0.15, 0.0, 1.0);
        level *= 1.0 - (1.0 - x) * (1.0 - x);
    }
    if (lampPaint) { pattern = 0; stencil = 0; }
    else if (glow == 1 && !status && pattern != 7) stencil = 0;
    // A part's symbol: its place on the face and its size ride in the accent instead of a colour.
    bool symbolic = pattern == 7;

    vec3 base = COLOR.rgb;
    vec3 accent = unpack_rgb(accent_rgb);
    bool two_state = status && lamp == " + TwoStateLamp + @";
    if (two_state) base = mix(accent, base, clamp(powered, 0.0, 1.0));
    if (status && lamp == " + HoldLamp + @") base = mix(base, accent, clamp(holds, 0.0, 1.0));
    // A gauge's bar: lit up to its reading, empty past it, and all of it without power.
    float filled = 1.0;
    if (is_gauge(flags)) {
        float reading = accent_rgb < 4 ? readouts[accent_rgb] : readouts2[accent_rgb - 4];
        filled = (1.0 - aastep(mix(-0.01, 1.01, reading), v_sign.x)) * clamp(powered, 0.0, 1.0);
        if (accent_rgb == 0 && readouts2.z > 0.5) base = unpack_rgb(" + GaugeLow + @");
        base = mix(unpack_rgb(" + GaugeEmpty + @"), base, filled);
    }
    vec2 uv = UV;
    vec2 f = fract(uv);

    // How small a block is on screen, in blocks per pixel: detail fades as it shrinks.
    float px = max(length(fwidth(uv)), 1e-5);
    float fine = 1.0 - smoothstep(0.007, 0.02, px);
    float coarse = 1.0 - smoothstep(0.03, 0.08, px);
    vec2 wide = max(vec2(length(vec2(dFdx(uv.x), dFdy(uv.x))), length(vec2(dFdx(uv.y), dFdy(uv.y)))), 1e-4); // and along each axis alone
    float tone = 1.0 - smoothstep(0.02, 0.07, max(wide.x, wide.y)); // a plate's own tone beside the next one's

    // Livery patterns, continuous across neighbouring blocks; then the parts' own.
    float m = livery(pattern, uv);
    if (pattern == 5) {        // fine hazard trim, for a part's narrow bands
        m = aastep(0.5, fract((uv.x + uv.y) * 6.0));
    } else if (pattern == 6) { // a grille's slots
        m = 1.0 - aastep(0.5, abs(fract(uv.y * 14.0) - 0.5) * 2.0);
    }
    vec3 col = mix(base, accent, m);
    float mark = 0.0;
    if (symbolic) {
        vec2 sc = vec2(float((accent_rgb >> 16) & 255), float((accent_rgb >> 8) & 255)) / 255.0;
        float ss = max(float(accent_rgb & 255) / 255.0 * 0.8, 1e-3);
        mark = symbol(stencil, (f - sc) / ss + 0.5);
        col = mix(base, base * (glow == 1 ? 0.04 : 0.14), mark);
    } else if (stencil >= " + SetStencil + @" && painted == 1) {
        // One of the set's (BlockMaterials.Stencilled): its number, its turn, and its mask in the accent's colour.
        int code = (stencil & 3) | (lamp << 2) | (((accent_rgb & 3) | ((accent_rgb >> 6) & 12) | ((accent_rgb >> 12) & 48)) << 5);
        col = mix(col, accent, stencilled(code, f, dFdx(uv), dFdy(uv), px));
    } else if (stencil > 0) {
        col = mix(col, accent, digit(stencil - 1, f));
    }
    col = to_linear(col);
    // A sign: its picture painted on the face, under everything the face's own surface does to it.
    vec2 across = dFdx(v_sign), down = dFdy(v_sign);
    vec4 ink = (flags & " + SignMark + @") == " + SignMark + @" ? textureGrad(signs, vec3(v_sign, float(accent_rgb)), across, down) : vec4(0.0);
    col = mix(col, ink.rgb, ink.a);

    // Surface: the plating's own detail, bare or under paint (a part's finish may pick another).
    float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
    float shade = 1.0;
    vec2 slope = vec2(0.0);
    float seed0 = hash3(vec3(floor(uv), floor(v_plane * 3.0 + 0.5)));
    vec3 tint = vec3(1.0);
    if (tex == 0) {
        if (wear == 1) concrete_detail(uv, f, v_wall, fine, wide, shade, slope);
        else if (wear == 2) alien_detail(uv, v_plane, coarse, shade, slope, tint);
        else if (wear == 3) polymer_detail(uv, f, seed0, fine, wide, shade, slope);
        else if (metal == 2) hardened_detail(uv, f, seed0, fine, tone, wide, shade, slope);
        else if (metal == 3) combat_detail(f, seed0, tone, wide, shade, slope);
        else if (metal == 1) iron_detail(uv, seed0, fine, wide, shade, slope);
        else machine_detail(uv, f, seed0, fine, tone, wide, shade, slope);
    } else if (tex == 2) {     // plates: half-block plates with rivets
        vec2 h = fract(uv * 2.0);
        shade *= 1.0 - 0.45 * joints(h, 0.03, wide * 2.0);
        bevel(h, vec2(1.0), 0.07, 0.45 * room(0.035, wide), slope);
        rivet(h, vec2(h.x < 0.5 ? 0.13 : 0.87, h.y < 0.5 ? 0.13 : 0.87), 0.045, fine, shade, slope);
    } else if (carpet == 1) {
        carpet_detail(uv, max(length(dFdx(uv)), length(dFdy(uv))), shade, slope);
    } else if (carpet == 2) {  // its bound edge, plain
        shade = 0.72;
    } else if (holed && damage < 2) { // a covered floor's grip: short low bars, turned one way and the other
        vec2 g = uv * 8.0, cell = floor(g), c = fract(g) - 0.5;
        if (mod(cell.x + cell.y, 2.0) > 0.5) c = c.yx;
        vec2 q = vec2(max(abs(c.x) - 0.24, 0.0), c.y);
        float out_of = length(q);
        float bar = 1.0 - aastep(0.10, out_of);
        shade *= 1.0 + (0.10 * bar - 0.16 * (aastep(0.10, out_of) - aastep(0.15, out_of))) * (1.0 - smoothstep(0.02, 0.055, max(wide.x, wide.y)));
        vec2 lean = bar * smoothstep(0.03, 0.10, out_of) * normalize(vec2(sign(c.x) * q.x, c.y) + 1e-5);
        if (mod(cell.x + cell.y, 2.0) > 0.5) lean = lean.yx;
        slope += lean * 0.5 * fine;
    } else if (tex == 3) {     // ribbed: vertical corrugation
        float ribs = room(0.12, wide).x;
        shade *= 0.9 + 0.2 * (smoothstep(0.1, 0.9, abs(fract(uv.x * 4.0) - 0.5) * 2.0) - 0.5) * ribs;
        slope.x += sin(uv.x * 25.1327) * 0.35 * ribs;
        shade *= 1.0 - 0.5 * joints(f, 0.022, wide);
    }
    // A coat over the plating: the plates' relief shades it. A dark coat lets a little of the plating's tone through (a lift
    // that seams cut into), and the bevels catch the light, so the plates read at any colour.
    float dark = 1.0 - smoothstep(0.02, 0.3, luma(col));
    col *= shade * tint;
    if (painted == 1 && glow == 0) col += dark * (0.012 * shade + (carpet > 0 ? 0.0 : 0.05) * clamp(length(slope), 0.0, 1.0));
    float gm = 1.0;
    if (lampPaint) {
        // Glowing paint: the whole face, a strip across it, an inset panel or a border; the rest is dark housing.
        if (lampShape == 2) gm = aastep(0.4, f.y) * (1.0 - aastep(0.6, f.y));
        else if (lampShape == 3) gm = aastep(0.18, f.x) * (1.0 - aastep(0.82, f.x)) * aastep(0.18, f.y) * (1.0 - aastep(0.82, f.y));
        else if (lampShape == 4) gm = (1.0 - aastep(0.14, edge)) * aastep(0.05, edge);
        col = mix(vec3(0.012), col * 0.4, gm);
    } else if (glow == 1) {
        if (pattern == 6) gm = m;                  // light through a grille's slots
        else if (symbolic) gm = 1.0 - mark * 0.95; // a screen: the symbol dark on the light
    }
    vec3 clean = col;

    // Grime: blotches and streaks that gather low on each block.
    if (grime > 0) {
        float g = float(grime) / 3.0;
        float n = fbm3(v_local * 0.9);
        float streak = noise3(vec3(uv.x * 7.0, uv.y * 0.5, 1.7));
        float low = 1.0 - smoothstep(0.0, 0.7, f.y);
        float dirt = clamp((n - 0.35) * 1.6 + low * 0.45 * streak, 0.0, 1.0) * g;
        col = mix(col, col * vec3(0.3, 0.25, 0.2), dirt);
    }

    // Damage, drawn per block and per material: the worse the block, the more of it shows.
    vec3 emission = vec3(0.0);
    float grit = 0.0;
    float seed = block_seed(COLOR.a, uv, v_plane);
    if (damage > 0) {
        float n = fbm3(vec3(uv * 2.3, seed * 7.0 + v_plane * 0.7));
        if (carpet > 0) col = mix(col, vec3(0.018, 0.016, 0.014), smoothstep(0.56, 0.63, n) * 0.75); // singed: no metal of its own to show
        else if (wear == 1) wear_concrete(damage, uv, f, edge, seed, n, col, grit);
        else if (wear == 2) wear_alien(damage, uv, seed, n, col, emission, grit);
        else wear_metal(damage, uv, f, edge, seed, n, holed, col, emission, grit);
    }

    ALBEDO = col;
    ROUGHNESS = mix(painted == 1 ? mix(0.64, 0.5, float(metal) / 3.0) : mix(0.72, 0.38, float(metal) / 3.0), 0.95, grit);
    METALLIC = (painted == 1 || glow == 1 ? 0.04 : float(metal) * 0.17) * (1.0 - grit);
    ROUGHNESS = mix(ROUGHNESS, max(ROUGHNESS, 0.6), ink.a); // a sign is paint, whatever it is painted on
    METALLIC = mix(METALLIC, min(METALLIC, 0.04), ink.a);
    SPECULAR = 0.5;
    if (carpet > 0) { ROUGHNESS = 1.0; METALLIC = 0.0; SPECULAR = 0.0; } // yarn: matt
    if (glow == 0 && (slope.x != 0.0 || slope.y != 0.0))
        NORMAL = normalize(NORMAL + (v_right * slope.x + v_up * slope.y) * (painted == 1 ? 0.42 : 0.3));
    if (glow == 1) {
        vec3 lit = base;
        float k = 1.0;
        if (lamp > 0) {
            // A lamp that moves: the same formulas as LightSettings.Intensity and Blend, on the shared TIME.
            float x = TIME * float((accent_rgb >> 12) & 31) / 8.0 + float((accent_rgb >> 17) & 127) / 128.0;
            if (lamp == 1) k = 0.12 + 0.88 * (0.5 + 0.5 * sin(6.2831853 * x));
            else if (lamp == 2) {
                float v = lamp_hash(floor(x * 7.0)) * 0.6 + lamp_hash(floor(x * 3.1) + 31.0) * 0.4;
                k = v < 0.28 ? 0.06 : 0.45 + 0.55 * v;
            }
            else if (lamp == 3) k = fract(x * 2.0) < 0.14 ? 1.0 : 0.03;
            else if (lamp == 4) lit = mix(base, vec3(float((accent_rgb >> 8) & 15), float((accent_rgb >> 4) & 15), float(accent_rgb & 15)) / 15.0, 0.5 + 0.5 * sin(6.2831853 * x));
        }
        if (damage > 0) {
            // A damaged light flickers: now and then it drops out, more often the worse the block.
            float x = TIME * (damage == 1 ? 2.3 : 6.0) + seed * 19.0;
            float v = lamp_hash(floor(x) + seed * 7.0);
            k *= v < (damage == 1 ? 0.14 : 0.45) ? 0.05 : 0.8 + 0.2 * lamp_hash(floor(x * 3.7) + 3.0);
        }
        // A status light dims with no power, but for one that shows another colour then; a dark one (PartFinish.Dark: the grav lift's LEDs) goes out, its glass dark grey with no hue.
        float on = status && !two_state ? clamp(powered, 0.0, 1.0) : 1.0;
        bool dark = ((flags >> 23) & 1) == 1;
        k *= dark ? on : mix(0.05, 1.0, on);
        k *= filled * level;
        float energy = symbolic ? 1.6 : (pattern == 6 && !lampPaint) ? 1.3 : 3.2;
        // Scorches, cracks and grime dim the glow under them, so the marks still show.
        float kept = clamp(luma(col) / max(luma(clean), 1e-4), 0.0, 1.0);
        emission += to_linear(lit) * energy * k * gm * mix(0.1, 1.0, kept);
        ALBEDO = lampPaint ? col : dark ? mix(vec3(luma(col) * 0.15), col * 0.4, on) : col * 0.4;
    }
    EMISSION = emission;
    float day_is = 1.0, day_was = 1.0;
    if (dark_on > 0.5) {
        vec3 at = v_dark_at / dark_cell + 0.5, n = normalize(v_dark_n);
        day_is = day_was = day_at(dark_field, dark_air, ((at - dark_min) / dark_size).xzy, (n * 0.5 / dark_size).xzy, n);
        if (dark_turn < 1.0) day_was = day_at(dark_was, dark_was_air, ((at - dark_was_min) / dark_was_size).xzy, (n * 0.5 / dark_was_size).xzy, n);
    }
    AO = mix(day_was, day_is, dark_turn);
    if (lamp_own > 0.5) {
        vec3 at = v_dark_at / dark_cell - lamp_min, first = floor(at);
        lamp_part = (at - first).xzy;
        lamp_a = lamp_cells(lamp_sees, ivec3(first.xzy));
        lamp_b = lamp_cells(lamp_sees, ivec3(first.xzy) + ivec3(0, 0, 1));
        if (lamp_turn < 1.0) {
            lamp_was_a = lamp_cells(lamp_saw, ivec3(first.xzy));
            lamp_was_b = lamp_cells(lamp_saw, ivec3(first.xzy) + ivec3(0, 0, 1));
        }
    }
}
";
    }

    static readonly string GlassCode = @"
shader_type spatial;
render_mode blend_mix, cull_back, depth_draw_opaque, specular_schlick_ggx;
varying flat float v_flags;
varying flat vec2 v_paint;
varying float v_plane;
uniform sampler2DArray signs : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D behind : hint_screen_texture, filter_linear, repeat_disable;
" + OwnState + Common + @"
void vertex() {
    v_flags = UV2.y;
    v_plane = dot(VERTEX, NORMAL);
    v_paint = UV2;
    v_leaf = CUSTOM1.w < -LEAF_MARK * 0.5 ? 1.0 : 0.0;
    if (CUSTOM1.w < -LID_MARK * 0.5) swing_lid(VERTEX, NORMAL, CUSTOM1.xyz, CUSTOM2);
    else if (v_leaf > 0.5) slide_leaf(VERTEX, NORMAL, UV, CUSTOM1.xyz, CUSTOM2);
}

void fragment() {
    vec2 f = fract(UV);
    // A pane's surface: panel or smooth, a window's glass; plates, a clear lid (a cryopod's); ribbed, a frosted sheet (a dead
    // cryopod's lid), its own pale colour, nearly opaque, matt. Every one is one sheet: what frames it is geometry of its own.
    int surface = (int(round(v_flags)) >> " + TextureShift + @") & 3;
    bool window = surface < " + (int)FaceTexture.Plates + @", frosted = surface == " + (int)FaceTexture.Ribbed + @";
    // A window shows it is there (owner, 22 Dec) by a cool tint, a stronger rim at a slant, soft diagonal streaks and faint smudges in
    // its shine, laid in the face's own plane, so they run on unbroken from one block to the next.
    float streak = 0.0, smudge = 0.0;
    if (window) {
        float across = (UV.x * 0.6 + UV.y) / 3.1;
        streak = (1.0 - smoothstep(0.0, 0.08, abs(fract(across) - 0.5))) * 0.55 + (1.0 - smoothstep(0.0, 0.025, abs(fract(across + 0.37) - 0.5)));
        smudge = smoothstep(0.55, 0.85, noise3(vec3(UV * 1.3, v_plane * 0.37)));
    }
    float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
    vec3 tint = to_linear(COLOR.rgb);

    // Glass cracks from a strike point, more spokes and rings as it weakens, then whole shards are gone.
    int damage = (int(round(v_flags)) >> 9) & 3;
    float crazed = 0.0;
    if (damage > 0) {
        float seed = block_seed(COLOR.a, UV, v_plane);
        vec2 q = f - (hash2(floor(UV) + seed * 11.0) * 0.5 + 0.25);
        float r = length(q);
        float reach = damage == 1 ? 0.24 : damage == 2 ? 0.6 : 1.1;
        float wobble = noise3(vec3(q * 5.0, seed * 9.0)) * 0.9;
        float spokes = float(4 + damage * 3);
        float a = (atan(q.y, q.x) / 6.2832 + seed + wobble * 0.08) * spokes;
        float spoke = (1.0 - aastep(0.006, abs(fract(a) - 0.5) / spokes * 6.2832 * r)) * (1.0 - aastep(reach, r));
        float ring = 0.0;
        if (damage >= 2) ring = (1.0 - aastep(0.005, abs(fract(r * 4.0 + wobble) - 0.5) * 0.25)) * (1.0 - aastep(reach, r));
        crazed = max(spoke, ring);
        if (damage == 3) {
            // Shards: sectors between the spokes and rings, about half of them fallen out.
            float shard = hash3(vec3(floor(a), floor(r * 4.0 + wobble), seed * 31.0));
            if (shard < 0.5 && crazed < 0.5) discard;
        }
    }

    vec3 pane = window ? mix(mix(tint * 0.3, vec3(0.16, 0.24, 0.27), 0.5), vec3(0.8, 0.88, 0.95), streak * 0.5) : frosted ? tint : tint * 0.25;
    // A sign printed in the pane (a cryopod's lid): its picture in the glass itself, under its cracks. A print on glass is a filter,
    // as stained glass is: what is seen through it is the light behind it in the print's own colour, never mixed with the pane's tint
    // or the room's, so its red stays red, lit or dark (decisions.md, 14 Dec: no pink on signs), and what lies behind shows through.
    vec4 ink = (int(round(v_flags)) & " + SignMark + @") == " + SignMark + @" ? textureGrad(signs, vec3(UV, v_paint.x), dFdx(UV), dFdy(UV)) : vec4(0.0);
    vec3 through = ink.a > 0.0 ? textureLod(behind, SCREEN_UV, 0.0).rgb * ink.rgb : vec3(0.0);
    ALBEDO = mix(mix(pane, ink.rgb * 0.45, ink.a), vec3(0.8, 0.86, 0.9), crazed);
    EMISSION = through * ink.a * (1.0 - crazed);
    float body = window ? 0.17 + fres * 0.65 + streak * 0.1 + smudge * 0.05 : frosted ? 0.7 : 0.22 + fres * 0.55;
    ALPHA = max(mix(body, 1.0, ink.a), crazed * 0.92);
    ROUGHNESS = mix(mix(window ? 0.03 + smudge * 0.15 : frosted ? 0.8 : 0.04, 0.5, ink.a), 0.6, crazed);
    METALLIC = mix(frosted ? 0.0 : 0.3, 0.0, ink.a);
    SPECULAR = mix(frosted ? 0.5 : 0.9, 0.3, ink.a);
}
";

    const string GhostCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, cull_back, depth_draw_never;
uniform vec4 tint : source_color = vec4(0.4, 1.0, 0.9, 1.0);
uniform float fill = 0.16;
void fragment() {
    vec2 f = fract(UV);
    float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
    float wire = 1.0 - smoothstep(0.02, 0.05, edge);
    float fres = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0);
    float scan = 0.5 + 0.5 * sin(UV.y * 18.0 - TIME * 5.0);
    ALBEDO = tint.rgb;
    ALPHA = clamp(fill + fres * fill * 1.8 + wire * 0.8 + scan * fill * 0.4, 0.0, 1.0) * tint.a;
}
";
}
