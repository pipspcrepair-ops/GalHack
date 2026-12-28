using System;
using System.Collections.Generic;
using GalHack.Stars;
using Planets.Gen;
using Planets.Look;

namespace PlanetSurface.Skies;

/// <summary>
/// A world's place in its system, as far as the sky is concerned: the star it circles, the air it
/// breathes, and what else hangs overhead. Derived deterministically from the planet spec, so
/// every player sees the same sky, and the sky follows the place:
/// - <b>Star</b>: its kind's numbers (<see cref="StarModel"/>) set the sunlight's colour (Planck's law at its temperature) and how
///   big and bright the sun is. A red dwarf's world has orange light under a grey-gold sky.
/// - <b>Air</b>: its kind and thickness, through the world's palette (<see cref="WorldPalette"/>):
///   Rayleigh scattering of that starlight gives the clear sky (blue under a yellow star), its trace
///   gas, dust, ash and sulfur colour and thicken it, and the art direction makes it bold.
/// Everything round it (its moons, a neighbouring giant) is its system's (<see cref="StarSystem"/>), and so is its clock.
/// </summary>
public sealed record SkySystem
{
    public StarKind Star { get; init; }
    public Rgb StarColor { get; init; }
    public float SunEnergy { get; init; }
    /// <summary>Its world's air, as its record has it (<see cref="PlanetSpec.Air"/>): none, or its kind and thickness.</summary>
    public Air Air { get; init; }
    /// <summary>Its air kind's own density at that thickness: haze, horizon brightness, sunset strength, the air shell seen from space.</summary>
    public float Density { get; init; }
    public Rgb Zenith { get; init; }             // clear midday sky straight up
    public Rgb Horizon { get; init; }            // clear midday sky at the horizon
    public Rgb Sunset { get; init; }             // the glow toward a low sun
    public Rgb Haze { get; init; }               // aerosol colour: what fog and distance fade to
    public Rgb NightZenith { get; init; }
    public Rgb CloudTint { get; init; } = new(1f, 1f, 1f);   // what the clouds are made of: water white, ash brown, spores olive
    /// <summary>What lights the ground in shadow: the sky's own colour, or with no air a deep colour opposite its star's.</summary>
    public Rgb Shade { get; init; }
    public float StarsByDay { get; init; }       // thin air shows stars even in daylight
    /// <summary>The world's natural colours: this sky's are read from it, and so are the ground's, the water's, the plants' and the globe's.</summary>
    public WorldPalette Palette { get; init; }
    /// <summary>A full day-night cycle, real minutes: its system's (<see cref="StarSystem.DayMinutes"/>) where it has one.</summary>
    public float DayMinutes { get; init; } = 24f;
    public string Summary { get; init; } = "";

    /// <summary>The real skies: every world's palette in the game is its sky's, made with its own star and air (a generator alone has none).</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void UseRealSkies() => WorldPalette.Of = spec => For(spec).Palette;

    /// <summary>A world's sky, from its record: its star's light (<see cref="PlanetSpec.Star"/>) through its air (<see cref="PlanetSpec.Air"/>), black space where it has none.</summary>
    public static SkySystem For(PlanetSpec spec)
    {
        var rng = new Rng(Hash.Of(spec.Seed, 0x534B59, (long)spec.Archetype, spec.Variant));
        StarKind sun = spec.Star;
        AirKind air = spec.Air.Kind;
        float density = DensityOf(spec.Air);

        // Every natural colour from one model: this star's light through this air onto this ground (WorldPalette).
        // The gas column is the air's density; its particles by kind, thicker in thicker air: clean air's sea salt
        // and sulfate, humid air's water haze, the ground's own dust in dry and thin air (Mars), ash over lava,
        // sulfuric acid and sulfur gas in sulfurous air (Venus).
        (Particles particles, float aerosol) = air switch
        {
            AirKind.Humid => (Particles.Haze, 0.12f), AirKind.Dusty => (Particles.Dust, 0.25f), AirKind.Thin => (Particles.Dust, 0.3f),
            AirKind.Ash => (Particles.Ash, 2.5f), AirKind.Sulfurous => (Particles.Sulfate, 1.2f),
            AirKind.Exotic when spec.Variant == 1 => (Particles.Haze, 0.15f), // a fungal world's spores
            _ => (Particles.Clean, 0.04f),
        };
        AirMix mix = spec.Airless ? AirMix.None : new AirMix(density, particles, aerosol * spec.Air.Thickness, air is AirKind.Breathable or AirKind.Humid);
        WorldPalette palette = WorldPalette.Make(spec, StarModel.Of(sun).Kelvin, mix);
        float hue = rng.Float(); // a dusty or exotic sky's own shade in today's look
        if (palette.Today) palette = TodaySky(palette, sun, air, hue, spec.Variant);
        Rgb starColor = palette.Star;
        Rgb zenith = palette.Zenith, horizon = palette.Horizon, haze = palette.Haze, sunset = palette.Sunset, cloudTint = palette.CloudTint;
        float energy = SunEnergyOf(sun);
        if (air == AirKind.Ash) energy *= 0.75f;

        var sky = new SkySystem
        {
            Star = sun, StarColor = starColor, SunEnergy = energy, Palette = palette, // its disc's size is the system's (StarSystem.SunAngular)
            Air = spec.Air, Density = density, Zenith = zenith, Horizon = horizon, Sunset = sunset, Haze = haze,
            NightZenith = Rgb.Lerp(new Rgb(0.01f, 0.012f, 0.025f), zenith * 0.05f, 0.5f),
            CloudTint = cloudTint, Shade = palette.Shade,
            StarsByDay = air == AirKind.Thin ? 0.35f : 0f,
            Summary = $"{StarModel.Name(sun)} · {AirName(air)} air",
        };
        return spec.Airless ? Vacuum(sky) : sky;
    }

    /// <summary>The share of shade's light that is the sky's own radiance, the rest being <see cref="Shade"/> at full strength: half, so shadows are coloured, never grey; all of it in today's look.</summary>
    public float SkyShare => Palette?.Today ?? false ? 1f : 0.5f;

    /// <summary>
    /// How strongly its shade is coloured, whatever the hue: the Oklab chroma of a grey plate in shade at midday under the plain rule
    /// (<see cref="SkyShare"/>), its brightest channel at 1. The sky's radiance is taken as its zenith's and its horizon's together.
    /// </summary>
    public float ShadeStrength
    {
        get
        {
            float Lit(float own, float zenith, float horizon) => (1f - SkyShare) * Oklab.Linear(own) + SkyShare * 0.5f * (Oklab.Linear(zenith) + Oklab.Linear(horizon));
            float r = Lit(Shade.R, Zenith.R, Horizon.R), g = Lit(Shade.G, Zenith.G, Horizon.G), b = Lit(Shade.B, Zenith.B, Horizon.B);
            float most = MathF.Max(1e-5f, MathF.Max(r, MathF.Max(g, b)));
            return Oklab.FromLinear(r / most, g / most, b / most).Chroma;
        }
    }

    /// <summary>
    /// Where shade starts to soften and where it is as soft as it gets (owner, 28 Dec: "Go with B"), as <see cref="ShadeStrength"/>:
    /// no earthy sky and none of today's look reaches the first (0.202 the most of 30,000 rolled); the magenta worlds B was chosen on are past the second.
    /// </summary>
    public const float SoftFrom = 0.21f, SoftFull = 0.25f;

    /// <summary>How much softer than the plain rule its shade is by day, 0 to 1: 0 on every ordinary world, and with no air.</summary>
    public float ShadeSoftness => Air.Present ? SoftnessAt(ShadeStrength) : 0f;

    /// <summary>How much softer shade of this strength is, 0 to 1: nothing at all up to <see cref="SoftFrom"/>, then smoothly to 1 at <see cref="SoftFull"/>.</summary>
    public static float SoftnessAt(float strength)
    {
        float t = Math.Clamp((strength - SoftFrom) / (SoftFull - SoftFrom), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>An air's own density at its thickness: its kind's (thin air the least, ash the most) times how thick it is; none with no air.</summary>
    public static float DensityOf(Air air) => air.Kind switch
    {
        AirKind.Thin => 0.45f, AirKind.Breathable => 1f, AirKind.Humid => 1.35f, AirKind.Dusty => 1.1f,
        AirKind.Ash => 1.7f, AirKind.Sulfurous => 1.5f, _ => 1.2f,
    } * air.Thickness;

    /// <summary>The most a sun's light is ever worth on the ground: a blue-white star's (no world lights brighter than one did before the star model).</summary>
    public const float MostSunEnergy = 1.6f;

    /// <summary>
    /// How strong a star's light is on the ground, from its temperature (<see cref="StarModel.Kelvin"/>): 1.35 under the Sun's, the
    /// fit through what the five classes gave before the star model (1.1 at 3,300 K, 1.6 at 9,000 K), capped at <see cref="MostSunEnergy"/>.
    /// </summary>
    public static float SunEnergyOf(StarKind star) => MathF.Min(MostSunEnergy, 1.35f * MathF.Pow(StarModel.Of(star).Kelvin / 5800f, 0.365f));

    /// <summary>
    /// A body with no air under a system's star: nothing scatters the light, so the sky is black by
    /// day as by night, the stars out in daylight, no haze, no clouds, no sunset glow. Its grey rock
    /// takes its colour from its light: the starlight's own on the sunlit faces, and in shadow a deep
    /// colour across the hue circle from it, held to blue, violet and magenta, the stronger the further the star is from white (a grey lit by a warm light
    /// reads cool in its shadows, the simultaneous contrast painters exaggerate; owner, 23 Nov: "deep grey
    /// moons, but saturated").
    /// </summary>
    static SkySystem Vacuum(SkySystem star)
    {
        var black = new Rgb(0.004f, 0.004f, 0.006f);
        Oklab light = Oklab.Of(star.StarColor);
        float hue = light.Hue + MathF.PI, low = 250f * MathF.PI / 180f, high = 330f * MathF.PI / 180f;
        hue = (hue % MathF.Tau + MathF.Tau) % MathF.Tau;
        if (hue < low || hue > high) hue = Oklab.HueGap(hue, low) < Oklab.HueGap(hue, high) ? low : high;
        return star with
        {
            Air = Air.None, Density = 0.02f, Zenith = black, Horizon = black, Haze = black, Sunset = black,
            NightZenith = black, StarsByDay = 1f, Shade = Oklab.Lch(0.55f, Math.Clamp(0.06f + 2f * light.Chroma, 0.06f, 0.17f), hue).ToRgb(),
            Summary = $"{StarModel.Name(star.Star)} · no air",
        };
    }


    /// <summary>
    /// Today's look (<see cref="WorldPalette.IsToday"/>): the hand-made sky the game had before the palette. The starlight's colour
    /// is its star's own (<see cref="StarModel.Colour"/>, as its disc is in every look and its point in the far galaxy); the clear sky
    /// its Rayleigh scattering (1/lambda^4 at 680, 550 and 440 nm); then each kind of air's own colours: thin air's dark zenith,
    /// humid air's paler horizon, a dusty world's ochre, ash's brown-grey lid, sulfur's gold, exotic air's fluorescing or spore-hazed families.
    /// </summary>
    static WorldPalette TodaySky(WorldPalette p, StarKind star, AirKind air, float hue, int variant)
    {
        Rgb starColor = StarModel.Colour(star);
        Rgb rayleigh = starColor * new Rgb(0.21f, 0.5f, 1f);
        rayleigh *= 1f / MathF.Max(rayleigh.R, MathF.Max(rayleigh.G, rayleigh.B));
        Rgb zenith = rayleigh * 0.62f, horizon = Rgb.Lerp(rayleigh, starColor, 0.55f) * 0.95f;
        Rgb haze = Rgb.Lerp(horizon, starColor, 0.3f);
        Rgb sunset = Rgb.Lerp(starColor, new Rgb(1f, 0.42f, 0.16f), 0.65f);
        switch (air)
        {
            case AirKind.Thin:
                zenith = zenith * 0.45f;
                horizon = Rgb.Lerp(horizon, starColor, 0.35f) * 0.85f;
                break;
            case AirKind.Humid:
                zenith = Rgb.Lerp(zenith, horizon, 0.3f);
                horizon = Rgb.Lerp(horizon, new Rgb(0.9f, 0.92f, 0.9f), 0.45f);
                haze = Rgb.Lerp(haze, new Rgb(0.82f, 0.86f, 0.84f), 0.6f);
                break;
            case AirKind.Dusty:
                Rgb dust = Rgb.Lerp(new Rgb(0.86f, 0.62f, 0.38f), new Rgb(0.8f, 0.5f, 0.3f), hue);
                zenith = Rgb.Lerp(zenith, dust * 0.55f, 0.35f);
                horizon = Rgb.Lerp(horizon, dust, 0.75f);
                haze = dust;
                sunset = Rgb.Lerp(sunset, new Rgb(0.95f, 0.45f, 0.2f), 0.5f);
                break;
            case AirKind.Ash:
                (zenith, horizon, haze, sunset) = (new Rgb(0.16f, 0.13f, 0.13f), new Rgb(0.44f, 0.27f, 0.2f), new Rgb(0.32f, 0.22f, 0.19f), new Rgb(1f, 0.35f, 0.1f));
                break;
            case AirKind.Sulfurous:
                (zenith, horizon, haze, sunset) = (new Rgb(0.42f, 0.36f, 0.2f), new Rgb(0.92f, 0.66f, 0.3f), new Rgb(0.8f, 0.58f, 0.3f), new Rgb(1f, 0.38f, 0.12f));
                break;
            case AirKind.Exotic when variant == 0: // crystal worlds: a fluorescing upper air, deep violet to teal and rose
                (zenith, horizon) = (Rgb.Lerp(Rgb.Hex("2a1a5e"), Rgb.Hex("1a2c66"), hue), Rgb.Lerp(Rgb.Hex("7fd8c8"), Rgb.Hex("e0a0d0"), hue));
                (haze, sunset) = (Rgb.Lerp(horizon, Rgb.Hex("b0a0d0"), 0.4f), Rgb.Hex("ff70b0"));
                break;
            case AirKind.Exotic: // fungal worlds: spore haze, olive and lime over a warm amber horizon
                (zenith, horizon) = (Rgb.Lerp(Rgb.Hex("3a4a2a"), Rgb.Hex("2a3c3a"), hue), Rgb.Lerp(Rgb.Hex("cfd88a"), Rgb.Hex("e0c070"), hue));
                (haze, sunset) = (Rgb.Lerp(horizon, Rgb.Hex("a0a070"), 0.4f), Rgb.Hex("ff9a40"));
                break;
        }
        Rgb cloud = air switch
        {
            AirKind.Dusty => Rgb.Hex("e8d8c0"), AirKind.Ash => Rgb.Hex("5a4e4a"), AirKind.Sulfurous => Rgb.Hex("d8c890"),
            AirKind.Exotic => Rgb.Lerp(Rgb.Hex("f0f0f0"), horizon, 0.35f), _ => Rgb.Hex("ffffff"),
        };
        return p with { Star = starColor, Disc = starColor, Zenith = zenith, Horizon = horizon, Band = horizon, Haze = haze, Sunset = sunset, CloudTint = cloud, Shade = zenith };
    }

    /// <summary>
    /// A giant's cloud tops and its darker belts, by what colours them (<paramref name="tone"/> 0..1 picks): ammonia ice
    /// (cream), tholins (orange), the red chromophores of Jupiter's Great Red Spot (crimson), sulfur (gold), ammonium
    /// hydrosulfide (brown); an ice giant's methane drinking the red (azure, teal, deep blue, aquamarine, violet-blue under a
    /// high haze). The belts are another of the same kind, deeper: cream and brown giants as well as crimson and azure ones.
    /// </summary>
    public static (Rgb Color, Rgb Band) Giant(float tone, bool ice)
    {
        string[] tops = ice ? new[] { "3a9ae8", "2ab8b0", "2a50d0", "60d0c0", "6a60e0" } : new[] { "f2dca0", "e07a3a", "c83a3a", "e8b83a", "a8683a" };
        int i = Math.Clamp((int)(tone * tops.Length), 0, tops.Length - 1);
        return (Rgb.Hex(tops[i]), Oklab.Vivid(Rgb.Hex(tops[(i + 2) % tops.Length]), 1f, 0f, 0.72f));
    }

    static string AirName(AirKind a) => a switch
    {
        AirKind.Thin => "thin", AirKind.Breathable => "breathable", AirKind.Humid => "humid", AirKind.Dusty => "dusty",
        AirKind.Ash => "ash-laden", AirKind.Sulfurous => "sulfurous", _ => "exotic",
    };
}
