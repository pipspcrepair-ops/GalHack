using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Skies;
using GalHack.Stars;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Biomes from the field, water and life (climate (b) slice 2; decisions.md "Climate bands from physics"), over the sky's own worlds:
/// every band at least the floor wide where a world shows more than one; a temperate living world two to four bands (pine the fourth, where wet) where its sea level
/// crosses a line between them; an extreme or dry
/// dead world one, with frost or frozen ground where it is coldest; and a world of each climate label mapped small, medium and large,
/// every cell with a biome, its picture coloured by biome (not height) to --maps=DIR.
/// </summary>
public partial class ClimateFieldTest
{
    /// <summary>The sizes each label's world is mapped at, km: small, medium and large.</summary>
    static readonly int[] MapKm = { 8, 16, 64 };
    const int SheetW = 800;

    static void BiomeBands(List<Orbiter> sky)
    {
        var worlds = sky.Where(b => !StarSystem.TidallyHeated(b)).Select(b => b.Spec).ToList();
        string Label(PlanetSpec s) => ClimateWords.LabelOf(ClimateField.Of(s).BaseC);
        string Water(PlanetSpec s) => ClimateWords.WaterOf(s.Water);
        var bands = worlds.Select(s => (Spec: s, Of: BiomeRules.BandsOf(ClimateField.Of(s)))).ToList();

        var thin = bands.Where(w => w.Of.Bands.Length > 1 && w.Of.NarrowestKm < ClimateField.FloorKm).ToList();
        Check(thin.Count == 0, $"biomes: no band at sea level narrower than the floor ({ClimateField.FloorKm} km) on any of {worlds.Count} worlds, "
            + $"the narrowest {bands.Where(w => w.Of.Bands.Length > 1).Select(w => w.Of.NarrowestKm).DefaultIfEmpty(0).Min():F2} km{(thin.Count > 0 ? $"; {thin.Count} under, first {Line(thin[0].Spec)}" : "")}");

        // A temperate living world whose sea level crosses a line between its bands (tundra's or jungle's) keeps two to four after the
        // floor; one whose whole range lies between them (thick air's even warmth) is one band, as it should be.
        var temperate = bands.Where(w => w.Spec.Life == Life.Native && Label(w.Spec) == "temperate").ToList();
        var living = temperate.Where(w => ClimateField.Of(w.Spec).BandsKm(new[] { Archetypes.TundraC, Archetypes.JungleC }).Km.Count(k => k > 0) >= 2).ToList();
        GD.Print("-- temperate living worlds by bands: " + string.Join(", ", living.GroupBy(w => w.Of.Bands.Length).OrderBy(g => g.Key).Select(g => $"{g.Key} bands {g.Count()}"))
            + "; their bands: " + string.Join(", ", living.GroupBy(w => string.Join("/", w.Of.Bands)).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key} {g.Count()}")) + " --");
        var off = living.Where(w => w.Of.Bands.Length is < 2 or > 4).ToList();
        Check(living.Count > 0 && off.Count == 0, $"biomes: every temperate world with life whose sea level crosses a line shows two to four bands at sea level after the floor: {living.Count - off.Count} of {living.Count} ({temperate.Count - living.Count} more inside one band){(off.Count > 0 ? $"; first not {Line(off[0].Spec)} ({string.Join("/", off[0].Of.Bands)})" : "")}");

        var dead = bands.Where(w => w.Spec.Life == Life.None && (Label(w.Spec) is "frozen" or "scorched" || ClimateWords.WaterIndex(Water(w.Spec)) <= 1)).ToList();
        bool One((Biome[] Bands, double) b) => b.Bands.Length == 1 || b.Bands.Length == 2 && b.Bands[0] is Biome.Frost or Biome.IceTundra;
        var many = dead.Where(w => !One(w.Of)).ToList();
        Check(dead.Count > 0 && many.Count == 0, $"biomes: every extreme or dry dead world is one biome, frosted or frozen where coldest: {dead.Count - many.Count} of {dead.Count}{(many.Count > 0 ? $"; first not {Line(many[0].Spec)} ({string.Join("/", many[0].Of.Bands)})" : "")}");

        // Frost only where there is something to freeze (PLANNING, 16 Dec), the rule read off the facts and proved on the looks they pick:
        // a metal world (heavy, airless, not frozen) is all ironstone; an icy one all frosted or frosted where colder than -36 °C; a light
        // regolith one frosted there too wherever that cold reaches over at least the floor at sea level. A heavy one the pick calls regolith
        // (mild: the metal look takes no mild world) is iron ground all the same, so ironstone: printed, for the looks' table to settle.
        var airless = bands.Where(w => w.Spec.Life == Life.None && w.Spec.Airless && w.Spec.Sea.Liquid != Liquid.Lava)
            .Select(w => (w.Spec, w.Of, Look: Archetypes.For(w.Spec).VariantName, Cold: ClimateField.Of(w.Spec).BandsKm(new[] { -36.0 }).Km[0])).ToList();
        string Labels(IEnumerable<PlanetSpec> of) => string.Join(", ", of.GroupBy(Label).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));
        var metal = airless.Where(w => w.Look == "metal").ToList();
        var frosty = airless.Where(w => w.Look == "icy" || w.Look == "regolith" && !w.Spec.HighGravity && w.Cold >= ClimateField.FloorKm).ToList();
        var heavyRegolith = airless.Where(w => w.Look == "regolith" && w.Spec.HighGravity).ToList();
        GD.Print($"-- heavy airless worlds the pick calls regolith: {heavyRegolith.Count} ({Labels(heavyRegolith.Select(w => w.Spec))}), their ground "
            + string.Join(", ", heavyRegolith.GroupBy(w => string.Join("/", w.Of.Bands)).Select(g => $"{g.Key} {g.Count()}")) + " --");
        var metalOff = metal.Where(w => !w.Of.Bands.SequenceEqual(new[] { Biome.Ironstone })).ToList();
        var frostOff = frosty.Where(w => !w.Of.Bands.Contains(Biome.Frost)).ToList();
        Check(metal.Count > 0 && frosty.Count > 0 && metalOff.Count == 0 && frostOff.Count == 0,
            $"biomes: frost only where there is something to freeze: {metal.Count - metalOff.Count} of {metal.Count} metal worlds all ironstone ({Labels(metal.Select(w => w.Spec))}); "
            + $"{frosty.Count - frostOff.Count} of {frosty.Count} icy worlds and light regolith ones colder than -36 °C over the floor frosted "
            + $"(icy {frosty.Count(w => w.Look == "icy")}, regolith {frosty.Count(w => w.Look == "regolith")})"
            + (metalOff.Count > 0 ? $"; first metal not {Line(metalOff[0].Spec)} ({string.Join("/", metalOff[0].Of.Bands)})" : "")
            + (frostOff.Count > 0 ? $"; first not frosted {Line(frostOff[0].Spec)} as {frostOff[0].Look} ({string.Join("/", frostOff[0].Of.Bands)})" : ""));

        Maps(worlds.Where(s => s.Air.Present).ToList(), Label);
    }

    /// <summary>
    /// One world of each label (one with water or life where the sky has one), mapped at each of <see cref="MapKm"/>: every cell with a biome
    /// (land a land biome, sea a sea one), its biomes' shares printed, and with --maps=DIR a sheet per label of its maps coloured by biome.
    /// </summary>
    static void Maps(List<PlanetSpec> aired, Func<PlanetSpec, string> label)
    {
        string dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--maps="))?[7..];
        if (dir != null) Directory.CreateDirectory(dir);
        int maps = 0, wrong = 0;
        string first = null;
        foreach (string l in ClimateWords.Labels)
        {
            PlanetSpec pick = aired.Where(s => label(s) == l).OrderByDescending(s => (s.Life != Life.None ? 2 : 0) + (Liquids.Get(s.Sea.Liquid).Falls ? 1 : 0)).FirstOrDefault();
            if (pick == null) { GD.Print($"   {l}: no world with air among the sky's"); continue; }
            var sheet = Image.CreateEmpty(SheetW, SheetW / 2 * MapKm.Length, false, Image.Format.Rgb8);
            for (int m = 0; m < MapKm.Length; m++)
            {
                PlanetSpec spec = pick with { WidthKm = MapKm[m] };
                WorldMap map = PlanetGenerator.Generate(spec);
                maps++;
                var picture = new byte[map.Count * 3];
                for (int k = 0; k < map.Count; k++)
                {
                    var b = (Biome)map.Biome[k];
                    bool sea = b is Biome.DeepSea or Biome.ShallowSea or Biome.FrozenSea, water = (map.Flags[k] & CellFlags.Water) != 0;
                    if (!Enum.IsDefined(b) || sea != water) { wrong++; first ??= $"{Line(spec)} cell {k}: {b} on {(water ? "sea" : "land")}"; }
                    Color c = Colour(b);
                    (picture[k * 3], picture[k * 3 + 1], picture[k * 3 + 2]) = ((byte)c.R8, (byte)c.G8, (byte)c.B8);
                }
                var land = Enumerable.Range(0, map.Count).Where(k => (map.Flags[k] & CellFlags.Water) == 0).ToList();
                var (bandsAt, narrowest) = BiomeRules.BandsOf(map.Climate);
                GD.Print($"   {l} {MapKm[m]} km {Line(spec)}, {spec.Sea.Liquid} {ClimateWords.WaterOf(spec.Water)} {spec.Life}: bands {string.Join("/", bandsAt)} (narrowest {narrowest:F1} km); land "
                    + string.Join(", ", land.GroupBy(k => (Biome)map.Biome[k]).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} {100.0 * g.Count() / Math.Max(1, land.Count):F0}%")));
                if (dir == null) continue;
                var image = Image.CreateFromData(map.Width, map.Height, false, Image.Format.Rgb8, picture);
                image.Resize(SheetW, SheetW / 2, Image.Interpolation.Nearest);
                sheet.BlitRect(image, new Rect2I(0, 0, SheetW, SheetW / 2), new Vector2I(0, m * SheetW / 2));
            }
            if (dir != null) GD.Print(sheet.SavePng(Path.Combine(dir, $"biomes-{l}.png")) == Error.Ok ? $"   saved {dir}/biomes-{l}.png (8, 16 and 64 km, top to bottom)" : $"   could not save biomes-{l}.png");
        }
        Check(maps > 0 && wrong == 0, $"biomes: every cell of {maps} maps has a biome, land a land one and sea a sea one: {wrong} wrong{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>A biome's colour on the proof's maps: its own, fixed, so a band reads as one colour on every world.</summary>
    static Color Colour(Biome b) => b switch
    {
        Biome.DeepSea => new Color(0.05f, 0.1f, 0.35f),
        Biome.ShallowSea => new Color(0.15f, 0.35f, 0.7f),
        Biome.FrozenSea => new Color(0.7f, 0.85f, 0.95f),
        Biome.Snow or Biome.Snowfield => new Color(1f, 1f, 1f),
        Biome.Frost => new Color(0.78f, 0.8f, 0.86f),
        Biome.BlueIce => new Color(0.55f, 0.75f, 1f),
        Biome.Tundra => new Color(0.55f, 0.58f, 0.45f),
        Biome.IceTundra => new Color(0.6f, 0.68f, 0.75f),
        Biome.Scrub => new Color(0.72f, 0.65f, 0.4f),
        Biome.Grassland => new Color(0.55f, 0.78f, 0.3f),
        Biome.Forest => new Color(0.15f, 0.55f, 0.15f),
        Biome.PineForest => new Color(0.1f, 0.38f, 0.25f),
        Biome.Rainforest => new Color(0.0f, 0.45f, 0.3f),
        Biome.Jungle => new Color(0.05f, 0.7f, 0.1f),
        Biome.Dunes => new Color(0.93f, 0.8f, 0.45f),
        Biome.Badlands => new Color(0.75f, 0.45f, 0.25f),
        Biome.RedRock => new Color(0.6f, 0.22f, 0.12f),
        Biome.Cliff => new Color(0.45f, 0.45f, 0.45f),
        Biome.Beach => new Color(0.95f, 0.9f, 0.7f),
        Biome.SaltFlat => new Color(0.95f, 0.88f, 0.9f),
        Biome.Riverbank => new Color(0.3f, 0.85f, 0.75f),
        Biome.Basalt => new Color(0.2f, 0.2f, 0.22f),
        Biome.Obsidian => new Color(0.15f, 0.05f, 0.2f),
        Biome.Regolith => new Color(0.6f, 0.6f, 0.58f),
        Biome.Ironstone => new Color(0.45f, 0.18f, 0.15f),
        Biome.CrystalPlain => new Color(0.9f, 0.3f, 0.9f),
        Biome.CrystalSpires => new Color(1f, 0.6f, 1f),
        Biome.GlowMoss => new Color(0.2f, 0.95f, 0.85f),
        Biome.FungalForest => new Color(0.5f, 0.15f, 0.6f),
        Biome.Mycelium => new Color(0.9f, 0.55f, 0.65f),
        Biome.SporeMarsh => new Color(0.4f, 0.3f, 0.9f),
        _ => Color.FromHsv((int)b * 0.618f % 1f, 0.8f, 0.8f),
    };
}
