using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using SurvivalVitals.Model;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

public partial class PlacesRollTest
{
    /// <summary>
    /// What the one breathing rule says of a world's air at sea level (sealed-places-spec 1: the rule decides, not the kind's word): its
    /// mix's breathable share at its thickness there (never above the figure) and whether it is toxic, at its most breathable sea-level
    /// temperature: none hard to breathe where its range meets the body's ambient comfort, else the easier of its two ends (Director,
    /// 14 Dec: people live and build where they can breathe). Freely breathable open, short of breath thin, no breath foul, no air at all none.
    /// </summary>
    static string Ruled(PlanetSpec spec)
    {
        if (!spec.Air.Present) return "none";
        BreathingRule rule = BreathingRule.Shared;
        var world = new WorldRules(spec, rule.Climate);
        TemperatureRules heat = rule.Body.Temperature;
        double hard = world.HottestC >= heat.AmbientComfort.Low && world.ColdestC <= heat.AmbientComfort.High ? 0
            : Math.Min(heat.HardToBreathe(world.ColdestC), heat.HardToBreathe(world.HottestC));
        double shortness = rule.Body.Oxygen.Shortness(world.Oxygen * Math.Min(1, spec.Air.Thickness), world.Toxic, hard);
        return shortness == 0 ? "open" : shortness < 1 ? "thin" : "foul";
    }

    /// <summary>Whether a world's rolled air0 is what the breathing rule says of it: no breath reads foul, or none with no air at all.</summary>
    static bool AirMatches(PlanetSpec spec, WorldRoll roll) => roll.Fact("air0") == Ruled(spec);

    /// <summary>
    /// Every world's air0 is what the one breathing rule says at its sea level, sought on other systems' bodies: an exotic-air world
    /// reads foul, and a world whose kind of air was named open but isn't freely breathable there reads thin or foul. A thin-kind world
    /// breathed freely, or short of breath, is sought only where the thin kind's own figure lets it be breathed at all. Each found case
    /// is rolled as the game rolls it. The first 50 bodies' words are printed by their kind of air ("air words |").
    /// </summary>
    IEnumerable<int> AirWords(PoiLibrary lib)
    {
        const int Systems = 100; // an exotic-air body came up about one system in 17; every kind's start in turn, so no run's kind keeps a kind of world away
        BreathingRule rule = BreathingRule.Shared;
        OxygenRules breath = rule.Body.Oxygen;
        double thinFigure = rule.Climate.OxygenByAir[AirKind.Thin];
        bool thinToxic = rule.Climate.ToxicByAir[AirKind.Thin];
        var cases = new List<(Wanted Want, Func<PlanetSpec, bool> Is, string[] Reads)>
        {
            (new Wanted("exotic-air world", tries: Systems), s => s.Air.Kind == AirKind.Exotic, new[] { "foul" }),
            (new Wanted("world whose kind of air reads open but isn't freely breathable at sea level", tries: Systems),
                s => s.Air.Kind is AirKind.Breathable or AirKind.Humid or AirKind.Dusty && Ruled(s) != "open", new[] { "thin", "foul" }),
        };
        if (breath.FreelyBreathable(thinFigure, thinToxic, 0))
            cases.Add((new Wanted("thin-kind world breathed freely at its thickness", tries: Systems), s => s.Air.Kind == AirKind.Thin && Ruled(s) == "open", new[] { "open" }));
        else GD.Print($"  (thin-kind air is never breathed freely: its {thinFigure}% at the most against the free {breath.BreathablePercent}%; not sought)");
        if (breath.Breathable(thinFigure, thinToxic, 0))
            cases.Add((new Wanted("thin-kind world short of breath", tries: Systems), s => s.Air.Kind == AirKind.Thin && Ruled(s) == "thin", new[] { "thin" }));
        else GD.Print($"  (thin-kind air is never breathed at all: its {thinFigure}% at the most against the floor {breath.FloorPercent}%; not sought)");

        // Temperate worlds (meadow and the humid variant) whose mix is freely breathable at their sea-level thickness: each reads open
        // and is livable; the first of each variant is rolled too, and its air0 is open.
        var temperate = new[] { 0, 1 }.ToDictionary(v => v, v => new Wanted($"temperate variant {v} world with freely breathable air at its sea-level thickness", tries: Systems));
        bool FreeMix(PlanetSpec s)
        {
            if (s.Archetype != Archetype.Temperate || !s.Air.Present) return false;
            var world = new WorldRules(s, rule.Climate);
            return breath.FreelyBreathable(world.Oxygen * Math.Min(1, s.Air.Thickness), world.Toxic, hardAir: 0);
        }
        int temperateSeen = 0, temperateWrong = 0;
        string firstTemperate = null;

        int rolled = 0, wrong = 0, tallied = 0;
        string firstWrong = null;
        var words = new Dictionary<string, int>();
        foreach (WorldChoice other in WorldChoice.Tested.EveryKind().Take(Systems))
        {
            if (tallied >= 50 && cases.All(c => !c.Want.Again) && temperate.Values.All(w => !w.Again)) break;
            StartPlace sys = other.Place();
            var bodies = sys.System.Bodies.Where(b => b.Spec != null && b.Kind is OrbiterKind.Planet or OrbiterKind.Moon).ToList();
            foreach (Orbiter b in bodies.Where(_ => tallied < 50))
            {
                tallied++;
                string key = $"{b.Spec.Air.Kind} -> {Ruled(b.Spec)}";
                words[key] = words.GetValueOrDefault(key) + 1;
            }
            foreach (Orbiter b in bodies.Where(b => FreeMix(b.Spec)))
            {
                temperateSeen++;
                PlanetSpec spec = b.Spec;
                string word = rule.AirWord(spec), air0 = null;
                if (temperate.TryGetValue(spec.Variant, out Wanted first) && first.Again)
                {
                    first.Have();
                    var context = new BuildContext { Share = sys.Share(b) };
                    air0 = PoiSiting.LayersOf(lib, PlanetGenerator.Generate(spec), PlanetWorld.ProfileOf(spec, context), context, context.Share.Depth).Fact("air0");
                    GD.Print($"  (temperate case: variant {spec.Variant}, {spec.Air.Kind} air {spec.Air.Thickness:F2} thick, {spec.WidthKm} km (seed {spec.Seed}): {word}, air0 {air0})");
                    yield return 0;
                }
                if (word != "open" || !rule.Livable(spec) || air0 is not (null or "open"))
                {
                    temperateWrong++;
                    firstTemperate ??= $"variant {spec.Variant}, {spec.Air.Kind} air {spec.Air.Thickness:F2} thick (seed {spec.Seed}): {word}, livable {rule.Livable(spec)}, air0 {air0 ?? "not rolled"}";
                }
            }
            foreach (Wanted want in temperate.Values.Where(w => w.Again)) want.Lacked($"system of seed {other.Seed}");
            foreach (var (want, isCase, reads) in cases.Where(c => c.Want.Again))
            {
                string where = $"system of seed {other.Seed}";
                if (bodies.FirstOrDefault(b => isCase(b.Spec)) is not { } found)
                {
                    want.Lacked(where);
                    continue;
                }
                want.Have();
                PlanetSpec spec = found.Spec;
                var context = new BuildContext { Share = sys.Share(found) };
                WorldRoll roll = PoiSiting.LayersOf(lib, PlanetGenerator.Generate(spec), PlanetWorld.ProfileOf(spec, context), context, context.Share.Depth);
                rolled++;
                string air0 = roll.Fact("air0");
                GD.Print($"  (air case: {spec.Air.Kind} air, {spec.Air.Thickness:F2} thick, {spec.WidthKm} km {spec.Archetype} (seed {spec.Seed}): the rule says {Ruled(spec)}, air0 {air0})");
                if (!(reads.Contains(air0) && AirMatches(spec, roll)))
                {
                    wrong++;
                    firstWrong ??= $"{spec.Air.Kind} air, {spec.Air.Thickness:F2} thick on a {spec.WidthKm} km {spec.Archetype} (seed {spec.Seed}): air0 {air0}, the rule says {Ruled(spec)}";
                }
                yield return 0;
            }
            yield return 0;
        }
        GD.Print($"air words | {tallied} bodies | {string.Join(", ", words.OrderBy(w => w.Key, StringComparer.Ordinal).Select(w => $"{w.Key} {w.Value}"))}");
        Check(temperate.Values.All(w => w.Found > 0) && temperateWrong == 0, $"every fresh temperate world whose air is freely breathable at its sea-level thickness reads open and is livable: {temperateSeen} worlds, meadow and the humid variant rolled, {temperateWrong} not{(firstTemperate != null ? ", first " + firstTemperate : "")}");
        Check(cases.All(c => c.Want.Found > 0) && wrong == 0, $"every sought world's air0 is what the breathing rule says at its sea level (exotic foul; open by kind but not freely breathable, thin or foul): {rolled} of {cases.Count} cases rolled, {wrong} wrong{(firstWrong != null ? ", first " + firstWrong : "")}");
    }
}
