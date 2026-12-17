using System;

namespace Planets.Gen;

/// <summary>
/// What fills a world's seas and rivers and falls as its rain and snow (decisions.md "What falls is the world's own liquid"): its kind comes
/// from the world's temperature, air and activity (<see cref="Liquids.Of"/>), never its look. <see cref="None"/> on a body where nothing
/// stays: no air, or all of it boiled away (its basins are dry).
/// </summary>
public enum Liquid { Water, Methane, Ammonia, Acid, Lava, None }

/// <summary>Whether a liquid is acid, alkaline or neither: the kind's own, read here by its look and, later, its danger (acid harm is left out for now, owner 15 Dec).</summary>
public enum Ph { Neutral, Acid, Alkaline }

/// <summary>
/// One liquid's facts (floorplan-refs/15-spaceengine-lessons.md rule 4): where it freezes and boils at a normal world's air (1 atm), K, its
/// heat of boiling over the gas constant, K (how far its boiling point climbs under thicker air), whether it is acid or alkaline, whether
/// it rises as damp and falls as rain and snow, and how brightly it glows of itself.
/// </summary>
public readonly record struct LiquidKind(double FreezeK, double BoilK, double Latent, Ph Ph, bool Falls, float Glow)
{
    /// <summary>Its boiling point under air this thick against a normal world's, K (Clausius–Clapeyron: 1/T = 1/T₀ − ln P / (L/R)).</summary>
    public double BoilAt(double thickness) => Latent <= 0 ? BoilK : 1 / (1 / BoilK - Math.Log(Math.Max(thickness, 1e-3)) / Latent);

    public double FreezeC => FreezeK - 273.15;
}

/// <summary>The liquid kinds' one table (decisions.md "What falls is the world's own liquid"), and a world's kind and damp from its facts.</summary>
public static class Liquids
{
    static readonly LiquidKind[] Table =
    {
        // Water: 273 to 373 K, L/R 4,900 K (40.7 kJ/mol), so 394 K under twice a normal world's air.
        new(273.15, 373.15, 4900, Ph.Neutral, true, 0f),
        // Methane with the ethane Titan's seas are mostly of (C2H6 76%, CH4 10%, at 93 K): liquid from 91 K to ethane's 184 K, L/R 1,770 K (14.7 kJ/mol).
        new(91, 184, 1770, Ph.Neutral, true, 0f),
        // Ammonia: 195 to 240 K, L/R 2,810 K (23.4 kJ/mol); alkaline.
        new(195, 240, 2810, Ph.Alkaline, true, 0f),
        // Sulphuric acid: 283 to 610 K, L/R 6,000 K; acid.
        new(283, 610, 6000, Ph.Acid, true, 0f),
        // Molten rock: basalt melts from about 1,100 K; it never rises as damp; it glows.
        new(1100, double.PositiveInfinity, 0, Ph.Neutral, false, 2.2f),
        // Nothing.
        new(double.PositiveInfinity, double.PositiveInfinity, 0, Ph.Neutral, false, 0f),
    };

    public static LiquidKind Get(Liquid liquid) => Table[(int)liquid];

    /// <summary>How brightly alien life in a sea, lake or river makes it glow, against lava's 2.2 (owner, 16 Dec: "The properties of it, inluding the glow").</summary>
    public const float LifeGlow = 0.25f;

    /// <summary>How brightly a world's seas, lakes and rivers glow: their liquid's own fire, or the alien life in them.</summary>
    public static float GlowOf(PlanetSpec spec)
    {
        LiquidKind kind = Get(spec.Sea.Liquid);
        return kind.Falls && spec.Life == Life.Alien ? LifeGlow : kind.Glow;
    }

    /// <summary>Where a runaway greenhouse starts, K (lessons 15 rule 1: 330 K), and the air at least that thick: a world past both has turned its water to sulphuric acid, as Venus.</summary>
    public const double RunawayK = 330, ThickAir = 1.4;

    /// <summary>
    /// A world's liquid from its facts: none with no air; lava where its ground is molten (<see cref="Molten"/>); sulphuric acid past the
    /// runaway line under thick air; else the first of water, ammonia and methane that is liquid at its warmest point and boils nowhere,
    /// its warmest with the weather's noise on it (<see cref="Climate.NoiseC"/>) short of its boiling point under its air; and where none
    /// is, water where even its warmest is under water's freezing point, its seas all ice, else nothing (all of it boiled away).
    /// </summary>
    /// <param name="baseC">its mean at sea level, °C</param>
    /// <param name="warmestC">its warmest land's, °C</param>
    /// <param name="thickness">its air's, against a normal world's 1 (0: none)</param>
    public static Liquid Of(double baseC, double warmestC, double thickness, bool molten)
    {
        if (thickness <= 0) return Liquid.None;
        if (molten) return Liquid.Lava;
        double baseK = baseC + 273.15, warmestK = warmestC + 273.15;
        if (baseK >= RunawayK && thickness >= ThickAir) return baseK < Get(Liquid.Acid).BoilAt(thickness) ? Liquid.Acid : Liquid.None;
        foreach (Liquid l in Coldest)
            if (warmestK >= Get(l).FreezeK && warmestK + Climate.NoiseC < Get(l).BoilAt(thickness)) return l;
        return warmestK < Get(Liquid.Water).FreezeK ? Liquid.Water : Liquid.None;
    }

    static readonly Liquid[] Coldest = { Liquid.Water, Liquid.Ammonia, Liquid.Methane };

    /// <summary>
    /// Whether a world's ground is molten, from its activity (0 to 1; a giant's close moon's tides 1) and its base, °C: the activity number
    /// stands for the young crust and the tides (lessons 15 rule 5), on today's volcanic odds by base (<see cref="VolcanicOdds"/>) until the
    /// faults job gives the number its causes.
    /// </summary>
    public static bool Molten(float activity, double baseC) => activity >= 1 - VolcanicOdds(baseC);

    /// <summary>
    /// The share of worlds of a base, °C, whose ground is molten: today's sky made volcanic and lava-ocean worlds only of hot and scorched
    /// ones, none at a mild 28 °C or colder, rising to <see cref="MoltenMost"/> at a scorched 100 °C and past it, leaving the rest of the
    /// hottest worlds to their acid or their dry ground.
    /// </summary>
    public static double VolcanicOdds(double baseC) => Math.Clamp((baseC - 28) / (100 - 28), 0, 1) * MoltenMost;

    public const double MoltenMost = 0.6;

    /// <summary>
    /// A world's damp, 0 to 1, before its seas and rivers add theirs: its liquid's share of it where that rises and falls (<see cref="LiquidKind.Falls"/>),
    /// warm air holding more of it than cold (about 1% a degree from Earth's mean, half as much at −30 °C, a third more at 60).
    /// </summary>
    public static float Damp(Liquid liquid, float water, double baseC) =>
        Get(liquid).Falls ? Math.Clamp(water * (float)Math.Clamp(0.8 + 0.01 * baseC, 0.35, 1.4), 0f, 0.9f) : 0f;

    /// <summary>
    /// How much of a world's damp falls and runs off, against a normal world's 1: the square of its damp (wet worlds' rivers many, dry worlds'
    /// few), and on a molten world its lava's runs, from its activity.
    /// </summary>
    public static float Rain(Liquid liquid, float damp, float activity) =>
        liquid == Liquid.Lava ? 0.3f + 0.4f * activity : Math.Min(2f, 4f * damp * damp);

    /// <summary>The catchment, km², a stream drains before it counts as a river on a world whose rain is 1: its landform scales it.</summary>
    public const float RiverArea = 0.25f;
}
