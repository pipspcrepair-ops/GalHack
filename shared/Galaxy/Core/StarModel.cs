using System;
using Planets.Look;

namespace GalHack.Stars;

/// <summary>
/// The one star model (ARCHITECTURE.md 2): what a star of each kind is, in the Sun's units, and everything it lights reads it,
/// the far galaxy's point of light, its system's layout, its disc in the sky, its light's colour and strength. From the star
/// table in docs/solar-systems.md section 4 step 1 (brightness, radius, outer slots and giant chance for the M, K, G, F and B rows; a brown
/// dwarf's, a red giant's and a white dwarf's brightness from its special stars); the temperatures of M to F are the ones the
/// palette always lit those worlds by; the rest, and the giant chances of a brown dwarf and the special stars, are proposals for
/// the owner (T2.9). Subclasses and the spread within a kind are F7.
/// </summary>
/// <param name="Kelvin">its light's temperature: its colour by Planck's law</param>
/// <param name="Radius">suns</param>
/// <param name="Mass">suns (main sequence: brightness = mass^3.5); nothing reads it yet (F1)</param>
/// <param name="Brightness">suns</param>
/// <param name="OuterMost">the most slots its system has past the frost line</param>
/// <param name="GiantChance">the chance its system's first slot past the frost line is a giant (step 5): step 1's table for M to B,
/// a brown dwarf "nearly always no giant", the special stars' "low"</param>
public readonly record struct StarModel(float Kelvin, float Radius, float Mass, float Brightness, int OuterMost, float GiantChance)
{
    /// <summary>Its numbers, by kind (in <see cref="StarKind"/>'s order).</summary>
    public static StarModel Of(StarKind kind) => Table[(int)kind];

    static readonly StarModel[] Table =
    {
        new(1500f, 0.10f, 0.05f, 0.0008f, 1, 0.05f),     // BrownDwarf: step 1's brightness
        new(3300f, 0.40f, 0.37f, 0.03f, 3, 0.45f),       // RedDwarf: M
        new(4400f, 0.72f, 0.67f, 0.25f, 3, 0.8f),        // OrangeDwarf: K
        new(5800f, 1.0f, 1.0f, 1f, 3, 0.9f),             // YellowDwarf: G
        new(7000f, 1.35f, 1.37f, 3f, 2, 0.9f),           // WhiteStar: F
        new(15000f, 3.5f, 5.9f, 500f, 1, 0.6f),          // BlueGiant: B
        new(4500f, 2.5f, 1.0f, 4f, 1, 0.2f),             // Protostar: a young star, laid out as any
        new(3800f, 30f, 1.1f, 300f, 1, 0.2f),            // RedGiant: brightness inside step 1's 100 to 1,000
        new(12000f, 0.012f, 0.6f, 0.005f, 1, 0.2f),      // WhiteDwarf: step 1's brightness
        new(20000f, 0.00002f, 1.4f, 0.001f, 1, 0.2f),    // Pulsar: a neutron star, a dim blue-white point
        new(20000f, 0.00002f, 1.4f, 0.001f, 1, 0.2f),    // Magnetar: the same
        new(4000f, 0.00005f, 10f, 0.1f, 1, 0.2f),        // BlackHole: its disc's warm light until F1 draws it
    };

    /// <summary>
    /// How far one star's brightness lies from its kind's (docs/solar-systems.md step 1: "vary L by about ×0.6 to ×1.6 within a
    /// class"): the far sky's per-star scatter. Its system is laid out from the kind's own number until F7.
    /// </summary>
    public const float Least = 0.6f, Most = 1.6f;

    /// <summary>The colour of its light at its brightest channel 1 (sRGB): Planck's law at its temperature, as its disc is on arrival.</summary>
    public static Rgb Colour(StarKind kind) => Colours[(int)kind];

    static readonly Rgb[] Colours = Array.ConvertAll(Table, m => Spectrum.Blackbody(m.Kelvin).Hue());

    /// <summary>The kind in words: "yellow dwarf", "red giant", "black hole".</summary>
    public static string Name(StarKind kind)
    {
        string s = kind.ToString();
        var b = new System.Text.StringBuilder(s.Length + 4);
        for (int i = 0; i < s.Length; i++)
        {
            if (i > 0 && char.IsUpper(s[i])) b.Append(' ');
            b.Append(char.ToLowerInvariant(s[i]));
        }
        return b.ToString();
    }
}
