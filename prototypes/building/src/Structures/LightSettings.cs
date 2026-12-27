using System;
using System.Globalization;

namespace GalHack.Structures;

/// <summary>Where a glowing paint lights its face: all of it, a strip across the middle, an inset panel, or a border round the edge.</summary>
public enum LampShape : byte { None, Full, Strip, Panel, Border }

/// <summary>How a light moves: held, slowly breathing, failing, flashing, or drifting between two colours.</summary>
public enum LightAnim : byte { Steady, Pulse, Flicker, Strobe, Fade }

/// <summary>
/// A light's colour, animation and brightness, one small record for every light in the game: a player's light
/// block, a ceiling strip, a lamp in a POI. Colours are 0xRRGGBB. <see cref="Color2"/> is the
/// second colour a Fade drifts to. <see cref="Seed"/> offsets the animation so neighbours don't
/// move in step. <see cref="Step"/> is its brightness, steps from today's (0) up or down <see cref="Levels"/> (owner, 21 Dec, "A
/// lamp's brightness is set like its colour": "Yes please."), so a bedroom needn't be as bright as a hangar. The shader (see BlockMaterials) and <see cref="Intensity"/> / <see cref="ColorAt"/>
/// use one formula, so a light's glow and its real light stay together.
///
/// The record is stored in its quantised form (speed in eighths of a hertz, seed in 7 bits, the second
/// colour in 4 bits a channel) because that is what a mesh can carry; always make one with <see cref="Make"/>.
/// </summary>
public readonly record struct LightSettings(uint Color, uint Color2, LightAnim Anim, float Speed, byte Seed, sbyte Step = 0)
{
    /// <summary>How bright a light can be set, times today's: from a bedroom's glow to a hangar's flood. A new light is at today's (<see cref="Middle"/>). The last reaches the floor of a hall ten metres high (12 m; Planning, 22 Dec).</summary>
    public static readonly float[] Levels = { 0.25f, 0.5f, 1f, 1.5f, 2f, 3.4f };
    public static readonly string[] LevelNames = { "DIM", "LOW", "NORMAL", "HIGH", "BRIGHT", "MAX" };
    public const int Middle = 2;

    /// <summary>Its brightness, times today's (1 for a new light).</summary>
    public float Level => Levels[Math.Clamp(Step + Middle, 0, Levels.Length - 1)];

    /// <summary>The player's palette: values whose channels are multiples of 0x11, so a second colour survives the mesh exactly.</summary>
    public static readonly uint[] Palette =
    {
        0xffffff, 0xffddaa, 0xffaa44, 0xff3322, 0xff66aa, 0xaa55ff, 0x4477ff, 0x33ddff, 0x44ff88, 0xbbff44,
    };

    public static readonly float[] Speeds = { 0.25f, 0.5f, 1f };
    public static readonly string[] SpeedNames = { "SLOW", "MEDIUM", "FAST" };

    public static LightSettings Make(uint color, LightAnim anim = LightAnim.Steady, float speed = 0.5f, int seed = 0, uint? color2 = null, int step = 0)
    {
        uint c2 = anim == LightAnim.Fade ? color2 ?? color : color;
        // Squash the second colour to 4 bits a channel.
        uint q = ((c2 >> 20 & 15) << 20) | ((c2 >> 20 & 15) << 16) | ((c2 >> 12 & 15) << 12) | ((c2 >> 12 & 15) << 8) | ((c2 >> 4 & 15) << 4) | (c2 >> 4 & 15);
        return new LightSettings(color & 0xffffff, q, anim, SpeedFrom(SpeedQ(speed)), (byte)((seed & 127) << 1), (sbyte)Math.Clamp(step, -Middle, Levels.Length - 1 - Middle));
    }

    public static LightSettings Steady(uint color) => Make(color);

    static int SpeedQ(float speed) => Math.Clamp((int)MathF.Round(speed * 8f), 1, 31);
    static float SpeedFrom(int q) => q / 8f;

    float Phase => (Seed >> 1) / 128f;

    /// <summary>The same light with another animation.</summary>
    public LightSettings With(LightAnim anim) => Make(Color, anim, Speed, Seed >> 1, Color2, Step);
    public LightSettings WithSpeed(float speed) => Make(Color, Anim, speed, Seed >> 1, Color2, Step);
    public LightSettings WithColor(uint color) => Make(color, Anim, Speed, Seed >> 1, Anim == LightAnim.Fade ? Color2 : color, Step);
    public LightSettings WithColor2(uint color2) => Make(Color, Anim, Speed, Seed >> 1, color2, Step);
    public LightSettings WithSeed(int seed) => Make(Color, Anim, Speed, seed, Color2, Step);
    public LightSettings WithStep(int step) => Make(Color, Anim, Speed, Seed >> 1, Color2, step);

    /// <summary>How bright the light is at a time in seconds: 0 off to 1 full.</summary>
    public float Intensity(double seconds)
    {
        float x = (float)(seconds * Speed) + Phase;
        switch (Anim)
        {
            case LightAnim.Pulse:
                return 0.12f + 0.88f * (0.5f + 0.5f * MathF.Sin(MathF.Tau * x));
            case LightAnim.Flicker:
            {
                float v = Hash(MathF.Floor(x * 7f)) * 0.6f + Hash(MathF.Floor(x * 3.1f) + 31f) * 0.4f;
                return v < 0.28f ? 0.06f : 0.45f + 0.55f * v;
            }
            case LightAnim.Strobe:
                return Fract(x * 2f) < 0.14f ? 1f : 0.03f;
            default:
                return 1f;
        }
    }

    /// <summary>Where a Fade is between its two colours (0 = first, 1 = second); 0 for every other mode.</summary>
    public float Blend(double seconds) =>
        Anim == LightAnim.Fade ? 0.5f + 0.5f * MathF.Sin(MathF.Tau * ((float)(seconds * Speed) + Phase)) : 0f;

    /// <summary>The colour at a time, 0xRRGGBB.</summary>
    public uint ColorAt(double seconds)
    {
        float m = Blend(seconds);
        if (m <= 0f) return Color;
        static uint Ch(uint a, uint b, float m, int shift) => (uint)MathF.Round(((a >> shift & 255) * (1f - m)) + ((b >> shift & 255) * m)) << shift;
        return Ch(Color, Color2, m, 16) | Ch(Color, Color2, m, 8) | Ch(Color, Color2, m, 0);
    }

    // The shader's share, packed beside the glow bit: the second colour (12 bits), speed (5) and phase (7) in the
    // accent value, the mode in three spare flag bits.
    public const int AnimShift = 20;

    /// <summary>Its brightness for the shader, in a glowing face's stencil bits (a lamp face draws no stencil): the step, three bits two's complement (the fourth is <see cref="Warming"/>).</summary>
    public int PackStep() => Step & 7;

    /// <summary>The stencil bit of a steady lamp's face just switched on: its accent then holds when, and it warms up (<see cref="WarmUp"/>).</summary>
    public const int Warming = 8;

    /// <summary>
    /// Seconds a lamp switched on takes to come up to its brightness, easing out (owner, 21 Dec, on the animation study's question 6:
    /// "Sure, bit a short warm up."): glow and light together. Switched off it goes at once; a moving lamp keeps its own pattern.
    /// </summary>
    public const float WarmUp = 0.15f;

    /// <summary>How far up a lamp switched on <paramref name="seconds"/> ago has come: 0 to 1, easing out.</summary>
    public static float Warmed(double seconds) => seconds >= WarmUp || seconds < 0 ? 1f : 1f - (1f - (float)(seconds / WarmUp)) * (1f - (float)(seconds / WarmUp));


    public uint PackAccent()
    {
        uint c2 = ((Color2 >> 20 & 15) << 8) | ((Color2 >> 12 & 15) << 4) | (Color2 >> 4 & 15);
        return c2 | ((uint)SpeedQ(Speed) << 12) | ((uint)(Seed >> 1) << 17);
    }

    static float Fract(float v) => v - MathF.Floor(v);
    static float Hash(float p) => Fract(MathF.Sin(p * 127.1f) * 43758.5453f);

    // ---- Text (blueprints, saves) ------------------------------------------------------------

    /// <summary>
    /// "ff3322:pulse:0.5:12" or, for a fade, "ff3322+2244ff:fade:0.25:40": colour(s), mode, speed in hertz, seed; then its brightness
    /// step when it isn't today's ("ff3322:steady:0.5:0:-1"), so every light saved before reads as it was.
    /// </summary>
    public string ToText()
    {
        string col = Anim == LightAnim.Fade ? $"{Color:x6}+{Color2:x6}" : $"{Color:x6}";
        string step = Step != 0 ? string.Create(CultureInfo.InvariantCulture, $":{Step}") : "";
        return string.Create(CultureInfo.InvariantCulture, $"{col}:{Anim.ToString().ToLowerInvariant()}:{Speed:0.###}:{Seed >> 1}{step}");
    }

    public static bool TryParse(string text, out LightSettings s)
    {
        s = default;
        string[] p = text.Split(':');
        if (p.Length < 2 || p.Length > 5) return false;
        string[] cols = p[0].Split('+');
        if (!uint.TryParse(cols[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c1) || c1 > 0xffffff) return false;
        uint c2 = c1;
        if (cols.Length == 2 && (!uint.TryParse(cols[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out c2) || c2 > 0xffffff)) return false;
        if (cols.Length > 2 || !Enum.TryParse(p[1], true, out LightAnim anim)) return false;
        float speed = 0.5f;
        int seed = 0;
        if (p.Length > 2 && !float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out speed)) return false;
        if (p.Length > 3 && !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out seed)) return false;
        int step = 0;
        if (p.Length > 4 && (!int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out step) || step < -Middle || step > Levels.Length - 1 - Middle)) return false;
        s = Make(c1, anim, speed, seed, c2, step);
        return true;
    }
}
