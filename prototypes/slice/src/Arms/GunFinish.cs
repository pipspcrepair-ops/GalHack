using Godot;

namespace Slice.Arms;

/// <summary>
/// The drawn guns' surface (<see cref="GunMesher"/>): each corner says what its part is made of, so every gun there is shares one
/// material and one shader. Two tones by a soft noise, worn rims in a lighter one, a fine grain that takes the light, a sheen on
/// metal where it faces up, veins in flesh, and lamps that shine. The hung guns' finish leaves out the grain and half the noise.
/// </summary>
public static class GunFinish
{
    const string Code = @"
shader_type spatial;

uniform float glow = 1.0;       // how brightly its lamps shine (a charge's stages: dim until reached)

// Its varyings have names of their own: the light every surface is given in play (SkyLit) works its own functions in beside them.
varying vec3 gun_at;                // in tenths of a metre in the gun's frame, as it is drawn
varying vec3 gun_up;
varying float gun_worn;
varying flat vec3 gun_base;
varying flat vec3 gun_dark;
varying flat vec3 gun_edge;
varying flat vec4 gun_lie;          // streaked, veined, lit, rough to the touch
varying flat vec2 gun_of;           // metal, how rough it shines
varying flat vec2 gun_grain;        // how fine, and where its noise begins

vec3 gun_linear(vec3 c) { return mix(pow((c + 0.055) / 1.055, vec3(2.4)), c / 12.92, lessThan(c, vec3(0.04045))); }

void vertex() {
    gun_at = VERTEX * 10.0;
    gun_up = NORMAL;
    gun_base = gun_linear(CUSTOM0.rgb);
    gun_worn = CUSTOM0.a;
    gun_dark = gun_linear(CUSTOM1.rgb);
    gun_edge = gun_linear(CUSTOM2.rgb);
    gun_of = vec2(CUSTOM1.a, CUSTOM2.a);
    gun_lie = CUSTOM3;
    gun_grain = UV;
}

float gun_cell(vec3 q) { q = fract(q * 0.3183099 + vec3(0.71, 0.113, 0.419)); q *= 17.0; return fract(q.x * q.y * q.z * (q.x + q.y + q.z)); }

// A soft noise (x) and which way it climbs (yzw).
vec4 gun_noise(vec3 q) {
    vec3 i = floor(q), f = fract(q), u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
    float a = gun_cell(i), b = gun_cell(i + vec3(1, 0, 0)), c = gun_cell(i + vec3(0, 1, 0)), d = gun_cell(i + vec3(1, 1, 0)),
          e = gun_cell(i + vec3(0, 0, 1)), g = gun_cell(i + vec3(1, 0, 1)), h = gun_cell(i + vec3(0, 1, 1)), k = gun_cell(i + vec3(1, 1, 1));
    float x = b - a, y = c - a, z = e - a, xy = a - b - c + d, yz = a - c - e + h, zx = a - b - e + g, xyz = -a + b + c - d + e - g - h + k;
    return vec4(a + x * u.x + y * u.y + z * u.z + xy * u.x * u.y + yz * u.y * u.z + zx * u.z * u.x + xyz * u.x * u.y * u.z,
        du * (vec3(x, y, z) + u.yzx * vec3(xy, yz, zx) + u.zxy * vec3(zx, xy, yz) + u.yzx * u.zxy * xyz));
}

void fragment() {
    vec3 lies = vec3(mix(1.0, 0.08, gun_lie.x), 1.0, 1.0) * gun_grain.x, q = gun_at * lies + gun_grain.y;
    float fine = length(fwidth(q));  // a noise finer than the picture's dots is let go, not left to crawl
    vec4 one = gun_noise(q), two = gun_noise(q * 2.03 + 7.1);
    float m = 0.5 + (one.x - 0.5) * WIDE * (1.0 - smoothstep(0.5, 1.0, fine)) + (two.x - 0.5) * 0.28 * (1.0 - smoothstep(0.25, 0.5, fine));
    vec3 facing = normalize(gun_up);
#ifdef NEAR
    vec4 three = gun_noise(q * 4.1 + 3.7), four = gun_noise(q * 8.3 + 1.9);
    m += (three.x - 0.5) * 0.15 + (four.x - 0.5) * 0.08;
    vec3 slope = lies * (two.yzw * 0.9 + three.yzw + four.yzw * 0.9 * (1.0 - smoothstep(0.06, 0.14, fine)));
    facing = normalize(facing - gun_lie.w * 0.35 * (slope - dot(slope, facing) * facing));
#endif
    vec3 c = mix(gun_dark, gun_base, smoothstep(0.3, 0.6, m));
    if (gun_lie.y > 0.0) {
        vec3 r = gun_at * 1.2 + gun_grain.y + 9.0;
        float line = abs((gun_noise(r).x * 0.65 + gun_noise(r * 2.03 + 7.1).x * 0.35) * 2.0 - 1.0), wide = gun_lie.y * 0.16 * (0.4 + 1.2 * one.x);
        c = mix(c, gun_dark * 0.7, (1.0 - smoothstep(wide * 0.75, wide, line)) * smoothstep(0.36, 0.42, two.x));
    }
    c = mix(c, gun_edge, gun_worn * (0.3 + 0.4 * smoothstep(0.35, 0.6, m)));
    vec3 seen = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(facing, 0.0)).xyz);
    if (!FRONT_FACING) seen = -seen;
    // (Edge on to the eye the weave lies flat: its far sides, tipped past the lamp, would speckle black in the dark.)
    vec3 smooth_up = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(normalize(gun_up), 0.0)).xyz);
    if (!FRONT_FACING) smooth_up = -smooth_up;
    seen = normalize(mix(smooth_up, seen, smoothstep(0.15, 0.6, dot(smooth_up, VIEW))));
    NORMAL = seen;
    // A metal gives back what is round it: a bright band where it faces up and to the light, dark under it.
    float up = seen.y * 0.75 - seen.x * 0.35 + 0.1 * (m - 0.5);
    float band = smoothstep(0.35, 0.62, up) * (1.0 - 0.6 * smoothstep(0.7, 0.95, up)), under = smoothstep(0.1, -0.5, up);
    float rim = pow(1.0 - clamp(dot(seen, VIEW), 0.0, 1.0), 3.0);
    ALBEDO = c * (1.0 - 0.45 * gun_of.x * under) + mix(c, vec3(1.0), 0.35) * gun_of.x * band * 0.45 + mix(c, vec3(0.8, 0.9, 1.0), 0.5) * rim * 0.12;
    ALBEDO *= 1.0 - 0.6 * gun_lie.z;
    METALLIC = 0.15 * gun_of.x;
    ROUGHNESS = gun_of.y;
    EMISSION = c * gun_lie.z * 1.3 * glow;
}
";

    /// <summary>The held surface's code for lamps that take a colour: what they are drawn in, times the colour given.</summary>
    static readonly Shader LensShader = new()
    {
        Code = Code.Replace("shader_type spatial;", "shader_type spatial;\n#define NEAR").Replace("WIDE", "0.5")
            .Replace("uniform float glow", "uniform vec3 tint : source_color = vec3(0.18, 0.77, 0.71);\nuniform float glow")
            .Replace("gun_linear(CUSTOM0.rgb)", "gun_linear(CUSTOM0.rgb) * tint").Replace("gun_linear(CUSTOM1.rgb)", "gun_linear(CUSTOM1.rgb) * tint").Replace("gun_linear(CUSTOM2.rgb)", "gun_linear(CUSTOM2.rgb) * tint"),
    };

    static readonly Shader HeldShader = new() { Code = Code.Replace("shader_type spatial;", "shader_type spatial;\n#define NEAR").Replace("WIDE", "0.5") }, HungShader = new() { Code = Code.Replace("WIDE", "0.6") };

    /// <summary>The surface of a gun in the sleeper's own hand, and of one in anyone else's.</summary>
    public static readonly ShaderMaterial Held = new() { Shader = HeldShader }, Hung = new() { Shader = HungShader };

    /// <summary>The held surface with its lamps on their own: a charge's stage, lit by its "glow".</summary>
    public static ShaderMaterial Stage() => new() { Shader = HeldShader };

    /// <summary>A held tool's lamps, lit in the colour of what it is set to, by their "tint" (<see cref="Slice.Items.ItemModel.Lenses"/>); teal until one is given.</summary>
    public static ShaderMaterial Lens() => new() { Shader = LensShader };
}
