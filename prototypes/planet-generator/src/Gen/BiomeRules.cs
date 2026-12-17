using System;
using System.Collections.Generic;
using System.Linq;

namespace Planets.Gen;

/// <summary>
/// Every cell's biome from its world's facts, never its look (F11 climate (b); decisions.md "Climate bands from physics" and "Snow needs
/// water"): the cell's temperature (its world's field at its height, today's, <see cref="WorldMap.Temperature"/>), its world's liquid and
/// water share, and its life. Biomes change only where the temperature crosses a line: a world with life or a liquid that rises and falls
/// has a cold, a mild and a hot band (<see cref="LadderOf"/>), each grown as its water and life let it, and its liquid's snow where colder
/// than its snow line and the air brings it; any other world (molten, boiled dry, airless) is one ground, frosted where it is coldest.
/// Each band is at least <see cref="ClimateField.FloorKm"/> wide along the world's line from its warmest point to its coldest; a band
/// narrower goes into its wider neighbour, so a small world shows fewer. Steep ground is the world's rock, a low shore its beach, a
/// river's banks its riverbank.
/// </summary>
static class BiomeRules
{
    /// <summary>
    /// Snow lies only where the air brings it (owner, 15 Dec: "Where a frozen planet has snow or not depends on its hydrography"): its
    /// cell's humidity of its world's liquid (<see cref="WorldMap.Humidity"/>: its seas, lakes and rivers near, its water share) at least
    /// this. Under it, cold ground is bare (<see cref="Biome.Frost"/>), a polar desert as the Dry Valleys and Mars are: a desert is a place
    /// with under about 250 mm of snow and rain a year.
    /// </summary>
    const float SnowH = 0.2f;

    /// <summary>
    /// The year's mean under which water's snow lasts, °C: glaciers' lines sit near a −6 to −10 °C year, so a world's high peaks keep their
    /// snow on the scaled lapse (<see cref="ClimateField.LapseC"/>) away from its equator, as real 4 to 5 km ranges do. A liquid freezing
    /// colder lasts under its own freezing point.
    /// </summary>
    const double SnowC = -10;

    /// <summary>Where frost lies on a world with no liquid in its air and no life, °C: its coldest ground (Mars' caps, the Moon's polar cold traps).</summary>
    const double FrostC = -36;

    /// <summary>
    /// Where living ground changes, °C: tundra under the owner's "jungle to tundra" line (<see cref="Archetypes.TundraC"/>), jungle over
    /// its other end (<see cref="Archetypes.JungleC"/>), the mild band between.
    /// </summary>
    static readonly double[] LifeLines = { Archetypes.TundraC, Archetypes.JungleC };

    /// <summary>
    /// The yearly mean under which a forest is pine, °C: boreal forest stands where it is −5 to 5 °C (en.wikipedia.org/wiki/Taiga), tundra
    /// past its cold end (<see cref="Archetypes.TundraC"/>), broadleaf past its warm one.
    /// </summary>
    const double PineC = 5;

    /// <summary>Ground steeper than this is the world's rock.</summary>
    const float SteepSlope = 0.75f;

    /// <summary>A world's lines, °C ascending, and the biome of each band between them, the coldest first.</summary>
    readonly record struct Ladder(double[] Lines, Biome[] Bands);

    public static void Run(WorldMap map)
    {
        PlanetSpec spec = map.Spec;
        Liquid liquid = spec.Sea.Liquid;
        LiquidKind kind = Liquids.Get(liquid);
        Ladder ladder = Pined(map.Climate, Floored(map.Climate, LadderOf(map.Climate)));
        // Snow where the world's liquid falls and freezes: its own snow, a dead world's snowfield.
        double snowLine = kind.Falls ? Math.Min(SnowC, kind.FreezeC) : double.NegativeInfinity;
        Biome snow = spec.Life == Life.None ? Biome.Snowfield : Biome.Snow;
        Biome rock = RockOf(spec), shore = liquid == Liquid.Lava ? Biome.Obsidian : kind.Falls ? Biome.Beach : Biome.SaltFlat;
        for (int k = 0; k < map.Count; k++)
        {
            byte flags = map.Flags[k];
            float c = map.Temperature[k];
            Biome biome;
            if ((flags & CellFlags.Water) != 0) biome = Sea(liquid, map.Elevation[k], c);
            else
            {
                bool frozen = c < snowLine;
                int band = 0;
                while (band < ladder.Lines.Length && c >= ladder.Lines[band]) band++;
                biome = frozen ? map.Humidity[k] >= SnowH ? snow : Biome.Frost : ladder.Bands[band];
                if (map.Slope[k] > SteepSlope) biome = frozen ? Biome.BlueIce : rock;
                else if (!frozen && (flags & CellFlags.Coast) != 0 && map.AboveSea(k) < 3.5f) biome = shore;
                else if (!frozen && Waterlogged(map, k)) biome = Wetland(map, k, biome);
            }
            map.Land[k] = (byte)biome;
            if ((flags & (CellFlags.River | CellFlags.Riparian)) != 0 && BankOf(map, k) is Biome bank) biome = bank;
            map.Biome[k] = (byte)biome;
        }
    }

    /// <summary>Ground this wet (<see cref="WorldMap.Wetness"/>) and no steeper than this stands waterlogged.</summary>
    const float LoggedWet = 0.5f, LoggedSlope = 0.06f;

    static bool Waterlogged(WorldMap map, int k) => map.Wetness[k] >= LoggedWet && map.Slope[k] < LoggedSlope;

    /// <summary>
    /// What waterlogged ground is, by its facts (owner, 16 Dec: "This should permit marsh, bogs and swamps to form naturally due to an
    /// intersection between systems"): bare mud with no life, spore marsh under alien life; under native life bog where too cold for
    /// broadleaf trees, swamp where its own ground grows a forest, else open marsh.
    /// </summary>
    static Biome Wetland(WorldMap map, int k, Biome ground) => map.Spec.Life switch
    {
        Life.None => Biome.Mud,
        Life.Alien => Biome.SporeMarsh,
        _ => map.Temperature[k] < PineC ? Biome.Bog : ground is Biome.Forest or Biome.Rainforest or Biome.Jungle ? Biome.Swamp : Biome.Marsh,
    };

    /// <summary>
    /// The bank a river or lake has where it runs by this cell, or null where nothing stands by it: the land's own ground (dead worlds,
    /// frozen and steep ground). Asked of any cell, as a drawn river wanders off the cells it was traced on.
    /// </summary>
    public static Biome? BankOf(WorldMap map, int k)
    {
        LiquidKind kind = Liquids.Get(map.Spec.Sea.Liquid);
        if ((kind.Falls && map.Temperature[k] < Math.Min(SnowC, kind.FreezeC)) || map.Slope[k] >= 0.6f) return null;
        if (map.Spec.Sea.Liquid == Liquid.Lava) return Biome.Obsidian;
        if (map.Spec.Life == Life.None) return null;
        if (Waterlogged(map, k)) return Wetland(map, k, (Biome)map.Land[k]);
        return map.Spec.Life == Life.Alien ? Biome.GlowMoss : Biome.Riverbank;
    }

    /// <summary>
    /// A world's bands from its facts: with life, its cold, mild and hot ground as its water share lets it grow (dry, some, wet or sea);
    /// alien life its own growths; dead with a liquid that falls, frozen ground and bare; dead with none, one ground (molten basalt,
    /// a heavy airless world's ironstone or, frozen through, its ice; a light airless one's regolith, frosted where coldest; a boiled-dry one's sand).
    /// </summary>
    static Ladder LadderOf(ClimateField field)
    {
        PlanetSpec spec = field.Spec;
        static Ladder One(Biome ground) => new(System.Array.Empty<double>(), new[] { ground });
        Liquid liquid = spec.Sea.Liquid;
        int water = Math.Max(1, ClimateWords.WaterIndex(ClimateWords.WaterOf(spec.Water)));
        Biome By(Biome dry, Biome some, Biome wet, Biome sea) => water switch { 1 => dry, 2 => some, 3 => wet, _ => sea };
        if (spec.Life == Life.Native)
            return new(LifeLines, new[]
            {
                Biome.Tundra,
                By(Biome.Scrub, Biome.Grassland, Biome.Forest, Biome.Forest),
                By(Biome.Dunes, Biome.Scrub, Biome.Rainforest, Biome.Jungle),
            });
        if (spec.Life == Life.Alien)
            return new(LifeLines, new[]
            {
                Biome.CrystalPlain,
                By(Biome.CrystalPlain, Biome.GlowMoss, Biome.GlowMoss, Biome.FungalForest),
                By(Biome.Mycelium, Biome.Mycelium, Biome.FungalForest, Biome.FungalForest),
            });
        // Dead ground changes only where its liquid freezes: frozen ground under it, bare over it (sand where dry).
        if (Liquids.Get(liquid).Falls)
            return new(new[] { Liquids.Get(liquid).FreezeC }, new[] { Biome.IceTundra, water == 1 ? Biome.Dunes : Biome.Badlands });
        // Frost only where there is something to freeze: a light airless body's regolith holds ices in its cold traps, frosted where colder
        // than the frost line; a heavy one is iron through, its ironstone holding nothing to freeze, unless the whole world is frozen (its
        // base the frozen word's, under -40 °C), when the ice it was made with lies over all of it. Molten ground and boiled-dry sand: none.
        if (liquid == Liquid.Lava || !spec.Airless) return One(liquid == Liquid.Lava ? Biome.Basalt : Biome.Dunes);
        if (spec.HighGravity) return One(ClimateWords.LabelOf(field.BaseC) == "frozen" ? Biome.Frost : Biome.Ironstone);
        return new(new[] { FrostC }, new[] { Biome.Frost, Biome.Regolith });
    }

    /// <summary>A world's rock on steep ground: obsidian where molten, crystal spires under alien life, regolith with no air, red rock where boiled dry, else cliff.</summary>
    static Biome RockOf(PlanetSpec spec) =>
        spec.Sea.Liquid == Liquid.Lava ? Biome.Obsidian : spec.Life == Life.Alien ? Biome.CrystalSpires : spec.Airless ? Biome.Regolith
            : spec.Sea.Liquid == Liquid.None ? Biome.RedRock : Biome.Cliff;

    /// <summary>
    /// A world's ladder with each band at least <see cref="ClimateField.FloorKm"/> wide along its field's line at sea level
    /// (<see cref="ClimateField.BandsKm"/>): while a band is narrower, the line between it and the wider of its two neighbours moves into
    /// that neighbour, a quarter of a degree at a time, as far as the neighbour can give without falling under the floor itself; where that
    /// is not far enough the line goes, the joined band taking the wider one's biome. So a small world keeps what bands it has room for.
    /// Bands met only on high ground (none wide at sea level) stay: height takes a cell to them. A line between two bands of one biome is no line.
    /// </summary>
    static Ladder Floored(ClimateField field, Ladder ladder)
    {
        var lines = ladder.Lines.ToList();
        var bands = ladder.Bands.ToList();
        while (true)
        {
            for (int b = bands.Count - 1; b > 0; b--)
                if (bands[b] == bands[b - 1]) { bands.RemoveAt(b); lines.RemoveAt(b - 1); }
            if (lines.Count == 0) break;
            var (width, narrow, least) = field.BandsKm(lines);
            if (least >= ClimateField.FloorKm) break;
            int other = narrow == 0 ? 1 : narrow == bands.Count - 1 ? narrow - 1 : width[narrow - 1] >= width[narrow + 1] ? narrow - 1 : narrow + 1;
            int low = Math.Min(narrow, other), kept = width[narrow] > width[other] ? narrow : other;
            if (Widen(field, lines, low, narrow, other)) continue;
            bands[low] = bands[kept];
            bands.RemoveAt(low + 1);
            lines.RemoveAt(low);
        }
        return new(lines.ToArray(), bands.ToArray());
    }

    /// <summary>
    /// Moves the line between a narrow band and its neighbour into the neighbour until the narrow band is <see cref="ClimateField.FloorKm"/>
    /// wide, stopping short of taking the neighbour under it; whether it got there (if not, the line is back where it was).
    /// </summary>
    static bool Widen(ClimateField field, List<double> lines, int line, int narrow, int other)
    {
        double start = lines[line], step = other > narrow ? StepC : -StepC;
        for (int k = 0; k < MaxSteps; k++)
        {
            lines[line] += step;
            double[] km = field.BandsKm(lines).Km;
            if (km[other] < ClimateField.FloorKm) break;
            if (km[narrow] >= ClimateField.FloorKm) return true;
        }
        lines[line] = start;
        return false;
    }

    /// <summary>
    /// A forest's cold part is pine (<see cref="PineC"/>): the settled ladder's forest band parted there, its other bands untouched. Where
    /// one part would lie narrower than <see cref="ClimateField.FloorKm"/> at sea level the forest stays one, of the wider part's trees.
    /// </summary>
    static Ladder Pined(ClimateField field, Ladder ladder)
    {
        int forest = System.Array.IndexOf(ladder.Bands, Biome.Forest);
        if (forest < 0 || forest > 0 && PineC <= ladder.Lines[forest - 1]) return ladder;
        Ladder Whole() => ladder with { Bands = ladder.Bands.Select(b => b == Biome.Forest ? Biome.PineForest : b).ToArray() };
        if (forest < ladder.Lines.Length && PineC >= ladder.Lines[forest]) return Whole();
        var (lines, bands) = (ladder.Lines.ToList(), ladder.Bands.ToList());
        lines.Insert(forest, PineC);
        bands.Insert(forest, Biome.PineForest);
        var (width, _, least) = field.BandsKm(lines);
        return least >= ClimateField.FloorKm ? new(lines.ToArray(), bands.ToArray()) : width[forest] > width[forest + 1] ? Whole() : ladder;
    }

    /// <summary>How far a line moves at a time while a band is widened to the floor, °C, and how far it may go at most (60 °C).</summary>
    const double StepC = 0.25;
    const int MaxSteps = 240;

    /// <summary>A world's bands at sea level after its floor, the coldest first, and the narrowest's width, km (the proof reads them).</summary>
    public static (Biome[] Bands, double NarrowestKm) BandsOf(ClimateField field)
    {
        Ladder ladder = Pined(field, Floored(field, LadderOf(field)));
        var (width, _, least) = field.BandsKm(ladder.Lines);
        return (ladder.Bands.Where((_, b) => width[b] > 0).ToArray(), least);
    }

    /// <summary>Its sea, ice where the cell is colder than its liquid's freezing point (lava never: its crust is the land's).</summary>
    static Biome Sea(Liquid liquid, float e, float c)
    {
        if (c < Liquids.Get(liquid).FreezeC && liquid != Liquid.Lava) return Biome.FrozenSea;
        return e < -30f ? Biome.DeepSea : Biome.ShallowSea;
    }
}
