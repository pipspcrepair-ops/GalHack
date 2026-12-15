using System;
using System.Collections.Generic;
using System.Linq;

namespace Planets.Gen;

/// <summary>
/// Tuning for one archetype variant. Heights are metres, wavelengths metres unless noted,
/// climate values 0-1. Each archetype differs from the others in terrain shape, palette, sky,
/// flora, hazard and resources; the shape half of that lives here, the look half in Look.
/// </summary>
public sealed record ArchetypeDef
{
    public Archetype Archetype { get; init; }
    public int Variant { get; init; }
    public string VariantName { get; init; } = "";

    // Large-scale shape
    public float ContinentScale { get; init; } = 0.45f;   // continent wavelength as a fraction of map width
    public float ContinentAmp { get; init; } = 240f;
    public float TerrainCeiling { get; init; } = 900f;     // metres: nothing stands higher. Clouds lie at 600-1,000, orbit starts at 1,060
    public float MountainHeight { get; init; } = 340f;     // most ranges top out about 500 m, base ground included
    public float SummitHeight { get; init; }               // the great peaks: added to crests only in the core of the biggest ranges
    public float MountainWavelength { get; init; } = 1600f; // short, so low ranges stay as steep as tall ones would be
    public float RidgeSharpness { get; init; } = 2f;
    public int MountainOctaves { get; init; } = 7;        // fewer octaves: massive faces instead of noisy bumps
    public float RangeCover { get; init; } = 0.5f;        // share of inland ground in mountain ranges; the rest is lowland
    public float HillHeight { get; init; } = 60f;
    public float HillWavelength { get; init; } = 900f;
    public int HillOctaves { get; init; } = 7;             // fewer: broad swells only, nothing rolling under a few hundred metres
    public float Billow { get; init; }                     // 0 = soft hills, 1 = rounded domes with creases
    public float Roughness { get; init; } = 2f;            // fine detail amplitude, only seen near the player

    // Landforms, all optional
    public float TerraceStep { get; init; }                // mesas, basalt steps, crystal plates
    public float TerraceCover { get; init; }               // how much of the land is terraced, 0-1
    public float DuneHeight { get; init; }
    public float DuneWavelength { get; init; } = 230f;
    public float CanyonDepth { get; init; }
    public float CanyonWavelength { get; init; } = 2600f;
    public float CanyonWidth { get; init; } = 0.075f;      // noise units: wider gives broad U valleys
    public int CanyonSteps { get; init; }                  // stepped walls (0 = one smooth wall)
    public float PlateauHeight { get; init; }              // escarpments, plateaus and tablelands (0 = none)
    public float PlateauCover { get; init; } = 0.35f;      // share of land raised onto the first tier
    public float PlateauWavelength { get; init; } = 1500f;
    public float VolcanoSpacing { get; init; }             // 0 = no volcanoes
    public float VolcanoHeight { get; init; }
    public float CraterSpacing { get; init; }              // the biggest craters' spacing, smaller ones down to metres under them; 0 = no craters
    public float CraterRelief { get; init; } = 1f;         // how deep and high-rimmed they are against a fresh crater on rock (soft ice and heavy worlds less)
    public float CraterCover { get; init; } = 0.05f;       // how thick craters lie at each size, 1 saturated (a barren body); a tidally heated moon's young surface keeps few
    public float MareBury { get; init; }                   // how much of the craters older lava or ice flows buried on the open plains (0 none .. 1 all but the youngest small ones)
    public float RilleDepth { get; init; }                 // winding lava channels, or straight cracks in an ice sheet (0 = none)
    public float RilleWidth { get; init; } = 90f;          // metres
    public float RilleWavelength { get; init; } = 3400f;
    public float RilleWarp { get; init; } = 0.5f;          // 0 ruled-straight cracks .. 1 meandering rilles
    public float WrinkleHeight { get; init; }              // low rounded ridges winding across the plains
    public float SpireHeight { get; init; }                // knife-edge crystal ridges
    public float ShelfHeight { get; init; }                // coastal ice cliffs
    public float HighlandLift { get; init; }

    // Climate
    /// <summary>
    /// The temperature words its kind's base may take (<see cref="ClimateWords"/>; its linked layer type's <c>temp</c>, world-layers.md):
    /// its orbit places it inside them (<see cref="ClimateField"/>). No default: every kind states them.
    /// </summary>
    public required string[] Temps { get; init; }
    /// <summary>
    /// The warmest and the coldest its land short of the caps may be, °C (<see cref="ClimateField.Reach"/>): open where its look names
    /// none. With its words and its air, its range: where it may be picked (<see cref="Archetypes.Pick"/>), never a clamp.
    /// </summary>
    public (double From, double To) Warmest { get; init; } = Open;
    public (double From, double To) Coldest { get; init; } = Open;
    public static readonly (double, double) Open = (double.NegativeInfinity, double.PositiveInfinity);
    /// <summary>The facts a pick reads (<see cref="Archetypes.Pick"/>): whether its world has air (a barren look's has none).</summary>
    public bool HasAir { get; init; } = true;
    /// <summary>Whether a moon may take it (DESIGN.md §4's moons: rock, ice, desert, lava, forest).</summary>
    public bool OnMoons { get; init; } = true;
    /// <summary>Its share of a pick beside the other looks that fit (an alien look's 8%); 0 shares what is left evenly with the rest.</summary>
    public double Share { get; init; }
    /// <summary>Whether only a heavy world takes it (metal).</summary>
    public bool NeedsHeavy { get; init; }
    /// <summary>Taken before any look of a higher rank that fits as well (an airless world: icy, then metal, then regolith).</summary>
    public int Rank { get; init; }
    /// <summary>The liquids its seas may be (<see cref="Liquids.Of"/>): its world's own, never set by the look.</summary>
    public required Liquid[] Seas { get; init; }
    /// <summary>The water words its world's water share may take (<see cref="ClimateWords.WaterOf"/>).</summary>
    public required string[] Waters { get; init; }
    /// <summary>The life its world may hold.</summary>
    public required Life[] Lives { get; init; }
    public Biome RiverbankBiome { get; init; } = Biome.Riverbank;

    // Gameplay hooks: shown in the debug label and the README, used later by survival systems
    public string Hazard { get; init; } = "";
    public string Resources { get; init; } = "";

    /// <summary>The resource this variant is known for, scattered on top of the common materials.</summary>
    public DepositKind Signature { get; init; } = DepositKind.Magnesium;
    /// <summary>The world type's deposits against the ore table's: more of them (above 1) or fewer, and bigger or smaller.</summary>
    public float DepositCount { get; init; } = 1f;
    public float DepositSize { get; init; } = 1f;

    // Landforms (see LANDFORMS.md): which this variant's worlds can roll and how likely each is,
    // which may make up a whole world on their own, and how often a world is one landform throughout.
    public LandformOdds[] Landforms { get; init; } = Array.Empty<LandformOdds>();
    public Landform[] SingleLandforms { get; init; } = Array.Empty<Landform>();
    public float SingleChance { get; init; } = 0.2f;

    /// <summary>The variant with this planet's terrain modifiers applied.</summary>
    public ArchetypeDef WithModifiers(Modifier mods)
    {
        ArchetypeDef d = this;
        if ((mods & Modifier.Highlands) != 0)
            d = d with { MountainHeight = d.MountainHeight * 1.25f, HillHeight = d.HillHeight * 1.25f, HighlandLift = 40f };
        // Natural craters only where they stay: a living world's weather and seas wore its old impacts away.
        if ((mods & Modifier.Cratered) != 0 && d.CraterSpacing == 0 && PlanetSpec.Craters(Archetype))
            d = d with { CraterSpacing = 650f };
        if ((mods & Modifier.Mesas) != 0)
            d = d with { TerraceStep = d.TerraceStep > 0 ? d.TerraceStep : 40f, TerraceCover = Math.Max(d.TerraceCover, 0.6f) };
        if ((mods & Modifier.Canyons) != 0)
            d = d with { CanyonDepth = Math.Max(d.CanyonDepth, 110f) };
        return d;
    }
}

public static class Archetypes
{
    public static readonly string[] Names = { "Temperate", "Arid", "Ice", "Lava", "Alien", "Barren" };

    /// <summary>How many variants a type has: two each, and three barren ones (regolith, icy, metal).</summary>
    public static int Variants(Archetype archetype) => archetype == Archetype.Barren ? 3 : PlanetSpec.VariantCount;

    public static ArchetypeDef Get(Archetype archetype, int variant) =>
        Table[(int)archetype * PlanetSpec.VariantCount + Math.Clamp(variant, 0, Variants(archetype) - 1)];

    /// <summary>The barren variants, by what the body is.</summary>
    public const int Regolith = 0, Icy = 1, Metal = 2;

    /// <summary>
    /// A temperate world's warmest land, at least, and its coldest short of the caps, at most, °C: the owner's "a temperate world runs
    /// from jungle to tundra" (decisions.md "Climate bands from physics"), jungle's year 24 °C and more, tundra's -5 and less.
    /// </summary>
    public const double JungleC = 24, TundraC = -5;

    /// <summary>
    /// How far a world's field is from a look's range, °C: 0 inside it. Its base off the look's words (<see cref="ClimateWords.Off"/>),
    /// its warmest and coldest land off the look's, summed; a look of the other air (barren for none, the rest for some) never fits.
    /// </summary>
    public static double Off(ArchetypeDef look, ClimateField.Reach reach, bool airless) =>
        look.HasAir == airless ? double.PositiveInfinity
            : ClimateWords.Off(reach.BaseC, look.Temps) + Outside(reach.WarmestC, look.Warmest) + Outside(reach.ColdestC, look.Coldest);

    static double Outside(double c, (double From, double To) range) => c < range.From ? range.From - c : c > range.To ? c - range.To : 0;

    /// <summary>
    /// How far a world is from a look's needs, °C: its field's (<see cref="Off(ArchetypeDef, ClimateField.Reach, bool)"/>), and
    /// <see cref="FactC"/> more for each fact of its own the look doesn't take: its sea's liquid, each water word between its share's and
    /// the look's nearest (<see cref="ClimateWords.WaterOf"/>), its life.
    /// </summary>
    public static double Off(ArchetypeDef look, ClimateField.Reach reach, bool airless, Facts facts)
    {
        double off = Off(look, reach, airless);
        if (double.IsPositiveInfinity(off)) return off;
        int water = ClimateWords.WaterIndex(ClimateWords.WaterOf(facts.Water));
        int steps = look.Waters.Min(w => Math.Abs(ClimateWords.WaterIndex(w) - water));
        return off + FactC * (steps + (look.Seas.Contains(facts.Liquid) ? 0 : 1) + (look.Lives.Contains(facts.Life) ? 0 : 1));
    }

    /// <summary>What one fact a look doesn't take counts against it, °C: more than any field's miss among looks that take it.</summary>
    public const double FactC = 50;

    /// <summary>Every look: each type's variants.</summary>
    public static IReadOnlyList<ArchetypeDef> Looks => Table;

    /// <summary>The looks a body may take: a moon's are DESIGN.md §4's moons (rock, ice, desert, lava, forest), so no alien one; a planet's, every one.</summary>
    public static IReadOnlyList<ArchetypeDef> LooksFor(bool moon) => moon ? Moons : Table;


    /// <summary>
    /// A world's look, picked to fit its field, its air, its sea, its water and its life (decisions.md "Temperature comes from the star's
    /// distance, the air and the shade; a world's type follows it, never sets it" and "All six archetypes retire into facts"): among the
    /// looks its body may take (<see cref="LooksFor"/>) whose needs hold it (<see cref="Off(ArchetypeDef, ClimateField.Reach, bool, Facts)"/>),
    /// or, where none does, the nearest, read off each look's own facts only (<see cref="ArchetypeDef.HasAir"/>, <see cref="ArchetypeDef.OnMoons"/>,
    /// <see cref="ArchetypeDef.NeedsHeavy"/>, <see cref="ArchetypeDef.Seas"/>, <see cref="ArchetypeDef.Waters"/>, <see cref="ArchetypeDef.Lives"/>,
    /// <see cref="ArchetypeDef.Rank"/>, <see cref="ArchetypeDef.Share"/>). Between those, the lowest rank: an alien world's alien look
    /// first; an airless body icy where that fits, metal on a heavy one, grey regolith otherwise (docs/world-themes.md 21-26); and among
    /// one rank, each alien look takes its share beside any other, the rest share what is left evenly.
    /// <paramref name="roll"/>: the world's own draw, 0 to 1. Its facts are never touched.
    /// </summary>
    public static ArchetypeDef Pick(ClimateField.Reach reach, bool airless, bool heavy, bool moon, Facts facts, float roll)
    {
        var looks = LooksFor(moon).Where(l => heavy || !l.NeedsHeavy).ToList();
        double least = looks.Min(l => Off(l, reach, airless, facts));
        var fit = looks.Where(l => Off(l, reach, airless, facts) == least).ToList();
        int rank = fit.Min(l => l.Rank);
        var near = fit.Where(l => l.Rank == rank).ToList();
        double set = near.Sum(l => l.Share);
        int rest = near.Count(l => l.Share == 0);
        double Weight(ArchetypeDef l) => rest == 0 ? l.Share / set : l.Share > 0 ? l.Share : Math.Max(0, 1 - set) / rest;
        double left = roll;
        foreach (ArchetypeDef l in near)
            if ((left -= Weight(l)) < 0) return l;
        return near[^1];
    }

    /// <summary>The alien looks' share of a pick beside any other (the sky's zone table's 8%).</summary>
    public const double AlienShare = 0.08;

    /// <summary>
    /// An orbit, h, for a look asked for ahead (a test's or a custom start, a world met alone), where its star's light, its air and its
    /// tilt give a field the look fits: a base drawn at <paramref name="place"/> (0 to 1) among its bases (<see cref="Bases"/>) that fit,
    /// or, where none do at this air and tilt, those that come nearest; of those, the ones whose liquid its seas take (<see cref="Liquids.Of"/>)
    /// where any do. The orbit alone is
    /// chosen; its temperature is the physics' (<see cref="ClimateField.HabitableFor"/>).
    /// </summary>
    public static double Place(ArchetypeDef look, double thickness, double tilt, float place)
    {
        ClimateField.Spread spread = ClimateField.SpreadOf(new Sunlight(1, tilt, false), thickness);
        // A look whose only sea is lava is asked for molten; any other, not (PlanetSpec.Fit sets the activity to suit).
        bool molten = look.Seas.All(l => l == Liquid.Lava);
        bool Sea(double c) => look.Seas.Contains(Liquids.Of(c, spread.At(c).WarmestC, thickness, molten));
        var off = Bases(look).Select(c => (C: c, Off: Off(look, spread.At(c), thickness == 0))).ToList();
        double least = off.Min(o => o.Off);
        var bases = off.Where(o => o.Off == least).Select(o => o.C).ToList();
        if (bases.Any(Sea)) bases = bases.Where(Sea).ToList();
        return ClimateField.HabitableFor(bases[Math.Min(bases.Count - 1, (int)(place * bases.Count))], thickness);
    }

    /// <summary>
    /// The bases an orbit is drawn among for a look, °C: every twentieth of a degree across its words' span (<see cref="ClimateWords.At"/>),
    /// each midway between two, so never on a band's edge.
    /// </summary>
    public static IEnumerable<double> Bases(ArchetypeDef look)
    {
        double from = Math.Ceiling(ClimateWords.At(0, look.Temps)), to = Math.Floor(ClimateWords.At(1, look.Temps));
        for (int i = 0; i < (to - from) * BaseSteps; i++) yield return from + (i + 0.5) / BaseSteps;
    }

    const int BaseSteps = 20;

    public static ArchetypeDef For(PlanetSpec spec) => Get(spec.Archetype, spec.Variant).WithModifiers(spec.Modifiers);

    static LandformOdds[] Odds(params (Landform l, float w)[] odds)
    {
        var result = new LandformOdds[odds.Length];
        for (int i = 0; i < odds.Length; i++) result[i] = new LandformOdds(odds[i].l, odds[i].w);
        return result;
    }

    static readonly ArchetypeDef[] Table =
    {
        new()
        {
            Archetype = Archetype.Temperate, Variant = 0, VariantName = "meadow", Temps = new[] { "mild" },
            Seas = new[] { Liquid.Water }, Waters = new[] { "dry", "some", "wet", "sea" }, Lives = new[] { Life.Native },
            Warmest = (JungleC, double.PositiveInfinity), Coldest = (double.NegativeInfinity, TundraC),
            ContinentScale = 0.5f, ContinentAmp = 260f, MountainHeight = 385f, SummitHeight = 350f, MountainWavelength = 1150f, RidgeSharpness = 1.1f, HillHeight = 70f,
            Roughness = 2.2f, PlateauHeight = 58f, PlateauCover = 0.3f, CanyonDepth = 70f, CanyonWidth = 0.05f, CanyonWavelength = 2800f,
            Hazard = "mild: thunderstorms, predators", Resources = "timber, iron, copper, fresh water", Signature = DepositKind.Iron,
            Landforms = Odds((Landform.Plains, 3.2f), (Landform.Hills, 1.8f), (Landform.Mountains, 2f), (Landform.Steppe, 1.6f),
                (Landform.RiverValleys, 1.2f), (Landform.LakeDistrict, 0.9f), (Landform.Delta, 0.9f), (Landform.Plateau, 0.7f),
                (Landform.CoastalCliffs, 0.8f), (Landform.Fjords, 0.6f), (Landform.Wetlands, 0.5f), (Landform.Archipelago, 0.4f),
                (Landform.Karst, 0.3f), (Landform.DuneSea, 0.25f), (Landform.RockyDesert, 0.2f), (Landform.Badlands, 0.2f)),
            SingleLandforms = new[] { Landform.Plains, Landform.Steppe, Landform.Archipelago }, SingleChance = 0.17f,
        },
        new()
        {
            Archetype = Archetype.Temperate, Variant = 1, VariantName = "rainforest", Temps = new[] { "mild", "hot" },
            Seas = new[] { Liquid.Water }, Waters = new[] { "some", "wet", "sea" }, Lives = new[] { Life.Native },
            Warmest = (JungleC, double.PositiveInfinity), Coldest = (double.NegativeInfinity, TundraC),
            ContinentScale = 0.4f, ContinentAmp = 220f, MountainHeight = 330f, SummitHeight = 280f, MountainWavelength = 1700f, RidgeSharpness = 1.6f,
            HillHeight = 95f, HillWavelength = 650f, Billow = 0.45f, Roughness = 2.8f,
            PlateauHeight = 40f, PlateauCover = 0.2f, PlateauWavelength = 1700f, CanyonDepth = 60f, CanyonWidth = 0.05f,
            Hazard = "humidity, aggressive fauna, flash floods", Resources = "timber, rubber resin, medicinal plants, water", Signature = DepositKind.Resin,
            Landforms = Odds((Landform.Hills, 2.5f), (Landform.Plains, 2f), (Landform.Wetlands, 2f), (Landform.RiverValleys, 1.5f),
                (Landform.Mountains, 1.5f), (Landform.Delta, 1.2f), (Landform.Karst, 1.2f), (Landform.Plateau, 0.7f),
                (Landform.LakeDistrict, 0.6f), (Landform.Archipelago, 0.6f), (Landform.CoastalCliffs, 0.5f)),
            SingleLandforms = new[] { Landform.Wetlands, Landform.Karst, Landform.Archipelago }, SingleChance = 0.18f,
        },
        new()
        {
            Archetype = Archetype.Arid, Variant = 0, VariantName = "dunes", Temps = new[] { "hot" },
            Seas = new[] { Liquid.Water, Liquid.Acid, Liquid.None }, Waters = new[] { "none", "dry", "some", "wet" }, Lives = new[] { Life.None, Life.Native, Life.Alien },
            ContinentScale = 0.38f, ContinentAmp = 150f, MountainHeight = 250f, SummitHeight = 200f, RidgeSharpness = 2.6f,
            HillHeight = 30f, Roughness = 1.2f,
            DuneHeight = 36f, DuneWavelength = 240f, TerraceStep = 28f, TerraceCover = 0.3f,
            PlateauHeight = 30f, PlateauCover = 0.2f, PlateauWavelength = 1800f,
            RiverbankBiome = Biome.Oasis,
            Hazard = "heat, sandstorms, dehydration", Resources = "silicon, salt, magnesium sand", Signature = DepositKind.Magnesium,
            Landforms = Odds((Landform.DuneSea, 4f), (Landform.RockyDesert, 2.5f), (Landform.Steppe, 1f), (Landform.Mesas, 1f),
                (Landform.Badlands, 0.8f), (Landform.Plateau, 0.8f), (Landform.Mountains, 0.8f), (Landform.Canyonlands, 0.4f),
                (Landform.CoastalCliffs, 0.4f), (Landform.Delta, 0.35f), (Landform.Plains, 0.4f)),
            SingleLandforms = new[] { Landform.DuneSea, Landform.DuneSea, Landform.RockyDesert }, SingleChance = 0.28f,
        },
        new()
        {
            Archetype = Archetype.Arid, Variant = 1, VariantName = "canyon", Temps = new[] { "hot", "mild" },
            Seas = new[] { Liquid.Water, Liquid.Acid, Liquid.None }, Waters = new[] { "none", "dry", "some", "wet", "sea" }, Lives = new[] { Life.None, Life.Native, Life.Alien },
            ContinentScale = 0.42f, ContinentAmp = 210f, MountainHeight = 210f, SummitHeight = 160f, HillHeight = 25f,
            Roughness = 1.8f, TerraceStep = 42f, TerraceCover = 0.85f,
            CanyonDepth = 220f, CanyonWavelength = 2400f, CanyonWidth = 0.07f, CanyonSteps = 3,
            PlateauHeight = 60f, PlateauCover = 0.4f,
            RiverbankBiome = Biome.Oasis,
            Hazard = "heat, rockfalls, flash floods", Resources = "copper, iron oxide, magnesium", Signature = DepositKind.Magnesium,
            Landforms = Odds((Landform.Canyonlands, 3f), (Landform.Mesas, 3f), (Landform.Plateau, 2f), (Landform.Badlands, 1.5f),
                (Landform.RockyDesert, 1.5f), (Landform.Steppe, 1.2f), (Landform.DuneSea, 0.8f), (Landform.Mountains, 0.8f),
                (Landform.CoastalCliffs, 0.6f), (Landform.RiverValleys, 0.5f), (Landform.Delta, 0.3f)),
            SingleLandforms = new[] { Landform.Mesas, Landform.Canyonlands }, SingleChance = 0.18f,
        },
        new()
        {
            Archetype = Archetype.Ice, Variant = 0, VariantName = "glacier", Temps = new[] { "frozen", "cold" },
            Seas = new[] { Liquid.Water, Liquid.Ammonia, Liquid.Methane }, Waters = new[] { "dry", "some", "wet", "sea" }, Lives = new[] { Life.None, Life.Native, Life.Alien },
            ContinentScale = 0.45f, ContinentAmp = 240f, MountainHeight = 425f, SummitHeight = 320f, MountainWavelength = 1250f, RidgeSharpness = 1.35f,
            HillHeight = 45f, Roughness = 0.9f, ShelfHeight = 32f,
            CanyonDepth = 110f, CanyonWidth = 0.11f, CanyonWavelength = 3200f, PlateauHeight = 40f, PlateauCover = 0.25f,
            RiverbankBiome = Biome.IceTundra,
            Hazard = "extreme cold, crevasses, whiteouts", Resources = "ice, cobalt, frozen gases", Signature = DepositKind.Cobalt,
            Landforms = Odds((Landform.IcePlain, 3.5f), (Landform.Mountains, 2.5f), (Landform.Fjords, 2f), (Landform.CoastalCliffs, 1.2f),
                (Landform.Hills, 1f), (Landform.Plateau, 1f), (Landform.LakeDistrict, 0.6f), (Landform.Steppe, 0.6f),
                (Landform.Plains, 0.6f), (Landform.Archipelago, 0.5f)),
            SingleLandforms = new[] { Landform.IcePlain }, SingleChance = 0.25f,
        },
        new()
        {
            Archetype = Archetype.Ice, Variant = 1, VariantName = "hot spring", Temps = new[] { "cold", "frozen" },
            Seas = new[] { Liquid.Water, Liquid.Ammonia, Liquid.Methane }, Waters = new[] { "dry", "some", "wet", "sea" }, Lives = new[] { Life.None, Life.Native, Life.Alien },
            ContinentScale = 0.4f, ContinentAmp = 220f, MountainHeight = 300f, SummitHeight = 270f, HillHeight = 80f,
            Billow = 0.35f, Roughness = 1.6f, TerraceStep = 5f, TerraceCover = 0.35f,
            PlateauHeight = 30f, PlateauCover = 0.3f, CanyonDepth = 60f, CanyonWidth = 0.06f,
            RiverbankBiome = Biome.IceTundra,
            Hazard = "cold, scalding geysers, steam", Resources = "geothermal energy, burnstone, minerals, ice", Signature = DepositKind.Burnstone,
            Landforms = Odds((Landform.IcePlain, 2f), (Landform.Hills, 2f), (Landform.VolcanicField, 2f), (Landform.Mountains, 1.5f),
                (Landform.LakeDistrict, 1.2f), (Landform.Plains, 1f), (Landform.Fjords, 1f), (Landform.Plateau, 0.8f),
                (Landform.Wetlands, 0.6f), (Landform.CoastalCliffs, 0.6f)),
            SingleLandforms = new[] { Landform.IcePlain, Landform.LakeDistrict }, SingleChance = 0.18f,
        },
        new()
        {
            Archetype = Archetype.Lava, Variant = 0, VariantName = "volcanic", Temps = new[] { "hot", "scorch" },
            Seas = new[] { Liquid.Lava, Liquid.Acid, Liquid.Water, Liquid.None }, Waters = new[] { "none", "dry", "some", "wet", "sea" }, Lives = new[] { Life.None, Life.Native },
            ContinentScale = 0.4f, ContinentAmp = 200f, MountainHeight = 250f, SummitHeight = 210f, RidgeSharpness = 3f,
            HillHeight = 45f, Roughness = 3f, TerraceStep = 22f, TerraceCover = 0.35f,
            VolcanoSpacing = 3200f, VolcanoHeight = 470f,
            PlateauHeight = 35f, PlateauCover = 0.3f, CanyonDepth = 50f, CanyonWidth = 0.04f, CanyonSteps = 2,
            RiverbankBiome = Biome.Obsidian,
            Hazard = "heat, eruptions, toxic air", Resources = "iron, burnstone, obsidian, gold", Signature = DepositKind.Gold,
            Landforms = Odds((Landform.VolcanicField, 4f), (Landform.BasaltPlains, 3f), (Landform.Mountains, 1f), (Landform.Badlands, 1f),
                (Landform.Plateau, 1f), (Landform.Canyonlands, 0.6f), (Landform.RockyDesert, 0.5f), (Landform.Mesas, 0.5f),
                (Landform.CoastalCliffs, 0.5f)),
            SingleLandforms = new[] { Landform.BasaltPlains, Landform.VolcanicField }, SingleChance = 0.2f,
        },
        new()
        {
            Archetype = Archetype.Lava, Variant = 1, VariantName = "lava ocean", Temps = new[] { "scorch" },
            Seas = new[] { Liquid.Lava }, Waters = new[] { "dry", "some", "wet", "sea" }, Lives = new[] { Life.None },
            ContinentScale = 0.28f, ContinentAmp = 180f, MountainHeight = 200f, SummitHeight = 140f, RidgeSharpness = 3f,
            HillHeight = 40f, Roughness = 2.6f,
            VolcanoSpacing = 2300f, VolcanoHeight = 400f, PlateauHeight = 25f, PlateauCover = 0.25f,
            RiverbankBiome = Biome.Obsidian,
            Hazard = "extreme heat, lava surges", Resources = "rare metals, obsidian, heat", Signature = DepositKind.Gold,
            Landforms = Odds((Landform.Archipelago, 3f), (Landform.VolcanicField, 3f), (Landform.BasaltPlains, 2f), (Landform.CoastalCliffs, 1.5f),
                (Landform.Plateau, 0.5f), (Landform.Badlands, 0.5f)),
            SingleLandforms = new[] { Landform.Archipelago }, SingleChance = 0.22f,
        },
        new()
        {
            Archetype = Archetype.Alien, Variant = 0, VariantName = "crystal", OnMoons = false, Share = AlienShare, Temps = new[] { "cold", "mild" },
            Seas = new[] { Liquid.Water, Liquid.Ammonia, Liquid.Methane, Liquid.Acid }, Waters = new[] { "dry", "some", "wet", "sea" }, Lives = new[] { Life.Alien }, Rank = -1,
            ContinentScale = 0.45f, ContinentAmp = 230f, MountainHeight = 350f, SummitHeight = 290f, MountainWavelength = 1700f, RidgeSharpness = 4f,
            HillHeight = 40f, Roughness = 1.4f, SpireHeight = 130f, TerraceStep = 18f, TerraceCover = 0.4f,
            PlateauHeight = 50f, PlateauCover = 0.35f, CanyonDepth = 80f, CanyonWidth = 0.05f, CanyonSteps = 2,
            RiverbankBiome = Biome.GlowMoss,
            Hazard = "radiation, resonant shard storms", Resources = "exotic crystals, quartzite, helium-3", Signature = DepositKind.Crystal,
            Landforms = Odds((Landform.ShardFields, 3f), (Landform.Plains, 2f), (Landform.Ringlands, 1.5f), (Landform.Mesas, 1.5f),
                (Landform.Canyonlands, 1.2f), (Landform.Mountains, 1.2f), (Landform.Plateau, 1f), (Landform.RockyDesert, 0.6f),
                (Landform.DuneSea, 0.4f), (Landform.CoastalCliffs, 0.4f)),
            SingleLandforms = new[] { Landform.ShardFields, Landform.Ringlands }, SingleChance = 0.2f,
        },
        new()
        {
            Archetype = Archetype.Alien, Variant = 1, VariantName = "fungal", OnMoons = false, Share = AlienShare, Temps = new[] { "mild", "hot" },
            Seas = new[] { Liquid.Water, Liquid.Ammonia, Liquid.Methane, Liquid.Acid }, Waters = new[] { "some", "wet", "sea" }, Lives = new[] { Life.Alien }, Rank = -1,
            ContinentScale = 0.42f, ContinentAmp = 280f, MountainHeight = 230f, SummitHeight = 200f, HillHeight = 65f,
            HillWavelength = 1100f, Billow = 0.85f, Roughness = 2f, TerraceStep = 9f, TerraceCover = 0.3f,
            PlateauHeight = 25f, PlateauCover = 0.25f, CanyonDepth = 45f, CanyonWidth = 0.06f,
            RiverbankBiome = Biome.SporeMarsh,
            Hazard = "toxic spores, hostile fauna", Resources = "biomass, luminous resin, nitrates", Signature = DepositKind.Resin,
            Landforms = Odds((Landform.DomeFields, 3.5f), (Landform.Wetlands, 2f), (Landform.Plains, 1.5f), (Landform.Karst, 1f),
                (Landform.Ringlands, 1f), (Landform.Hills, 1f), (Landform.LakeDistrict, 1f), (Landform.Delta, 0.6f),
                (Landform.Archipelago, 0.5f), (Landform.RiverValleys, 0.5f)),
            SingleLandforms = new[] { Landform.DomeFields, Landform.Wetlands }, SingleChance = 0.2f,
        },
        // Barren bodies: no air, no water, nothing ever wore them down. Craters at every size over everything
        // (the oldest softened and overprinted), dark lava plains low in the old basins with only young craters
        // left on them and bright highlands round them saturated with craters (the open plains and the hills
        // here), rilles winding over the plains and low wrinkle ridges. Its swells are broad and few: the ground's
        // relief under a few hundred metres is its craters (no billowed hills, which read as dunes). No dunes,
        // rivers, seas or terraces: only landforms without weather, and no rain.
        new()
        {
            Archetype = Archetype.Barren, Variant = Regolith, VariantName = "regolith", HasAir = false, Rank = 2, Temps = new[] { "hot", "mild", "cold", "frozen" },
            Seas = new[] { Liquid.None }, Waters = new[] { "none" }, Lives = new[] { Life.None },
            ContinentScale = 0.5f, ContinentAmp = 170f, MountainHeight = 190f, SummitHeight = 0f, MountainWavelength = 1900f, RidgeSharpness = 0.9f,
            HillHeight = 40f, HillWavelength = 1600f, HillOctaves = 3, Roughness = 0.45f,
            CraterSpacing = 3400f, CraterCover = 1f, MareBury = 0.9f, RilleDepth = 26f, RilleWidth = 110f, WrinkleHeight = 14f,
            RiverbankBiome = Biome.Regolith,
            Hazard = "vacuum, radiation, cold shadows", Resources = "iron, cobalt, polar ice", Signature = DepositKind.Iron,
            Landforms = Odds((Landform.Plains, 3f), (Landform.Hills, 3f), (Landform.Mountains, 0.8f)),
            SingleLandforms = new[] { Landform.Hills }, SingleChance = 0.15f,
        },
        new()
        {
            // An ice moon: frozen plains broken by long straight cracks, its craters fewer and slumped (ice flows, slowly).
            Archetype = Archetype.Barren, Variant = Icy, VariantName = "icy", HasAir = false, Temps = new[] { "frozen" },
            Seas = new[] { Liquid.None }, Waters = new[] { "none" }, Lives = new[] { Life.None },
            ContinentScale = 0.45f, ContinentAmp = 130f, MountainHeight = 140f, SummitHeight = 0f, MountainWavelength = 1700f, RidgeSharpness = 1.1f,
            HillHeight = 30f, HillWavelength = 1400f, HillOctaves = 3, Roughness = 0.3f,
            CraterSpacing = 2000f, CraterCover = 1f, CraterRelief = 0.65f, MareBury = 0.25f, RilleDepth = 9f, RilleWidth = 26f, RilleWavelength = 2800f, RilleWarp = 0.04f, WrinkleHeight = 6f,
            RiverbankBiome = Biome.Frost,
            Hazard = "vacuum, extreme cold, cracking ice", Resources = "water ice, ammonia, cobalt", Signature = DepositKind.Water,
            Landforms = Odds((Landform.IcePlain, 4f), (Landform.Plains, 1.5f), (Landform.Hills, 1.2f)),
            SingleLandforms = new[] { Landform.IcePlain }, SingleChance = 0.3f,
        },
        new()
        {
            // A heavy metal world: dark metallic plains and spires, its craters shallow under the pull.
            Archetype = Archetype.Barren, Variant = Metal, VariantName = "metal", HasAir = false, NeedsHeavy = true, Rank = 1, Temps = new[] { "hot", "cold", "frozen" },
            Seas = new[] { Liquid.None }, Waters = new[] { "none" }, Lives = new[] { Life.None },
            ContinentScale = 0.42f, ContinentAmp = 150f, MountainHeight = 170f, SummitHeight = 0f, MountainWavelength = 1500f, RidgeSharpness = 2f,
            HillHeight = 30f, HillWavelength = 1400f, HillOctaves = 3, Roughness = 0.6f, SpireHeight = 90f,
            CraterSpacing = 2400f, CraterCover = 1f, CraterRelief = 0.55f, MareBury = 0.5f, WrinkleHeight = 10f,
            RiverbankBiome = Biome.Ironstone,
            Hazard = "vacuum, high gravity", Resources = "gravium, iron, rare metals", Signature = DepositKind.Gravium,
            Landforms = Odds((Landform.Plains, 3f), (Landform.ShardFields, 2f), (Landform.Hills, 0.8f)),
            SingleLandforms = new[] { Landform.Plains }, SingleChance = 0.1f,
        },
    };

    /// <summary>A moon's looks (<see cref="LooksFor"/>): after the table, which it is made from.</summary>
    static readonly ArchetypeDef[] Moons = Table.Where(l => l.OnMoons).ToArray();
}
