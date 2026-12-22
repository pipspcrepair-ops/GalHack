using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Planets.Gen;
using PlanetSurface.Infra;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using GalHack.Stars;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Every world's one temperature field (F11 slice a, <see cref="ClimateField"/>), over the worlds of fresh systems round the run's
/// world (no seed is ever pinned): each world's type, size, orbit, air, tilt, base, equator and pole, swing, bands and narrowest band
/// printed, and the field's rules held on every one of them. The nearer world is never the colder; thicker air never swings wider; at
/// a low tilt the poles are the coldest and a steep one flattens or reverses the belts; a temperate world spans 2 to 3 steps; no band
/// is narrower than the floor; a locked world is hottest under its star, coldest on its night face, its twilight ring between. A fall
/// moves it either way, a cooling, a warming and one that made it better (planted on each world's record): the old world's places read
/// its climate before and the living today's, on the ground too. Its type's words are its layer type's; its rolled climate is its own.
/// Each world's look is picked to fit its field and air (the nearest where none fits; a temperate one runs from jungle to tundra), no
/// look moves its temperature, the fields no look covers are listed, and a world under two stars takes the light of both.
///   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ClimateFieldTest.tscn
/// </summary>
public partial class ClimateFieldTest : Node
{
    const int Systems = 300, Printed = 48, Rolled = 160, Mapped = 3, SkySystems = 600;
    const double Degree = Math.PI / 180;

    public override void _Ready()
    {
        Backstop.Limit(10);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Fail($"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        var bodies = new List<(Orbiter Body, StartPlace Place)>();
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(Systems))
        {
            StartPlace place = Starts.Of(world);
            bodies.AddRange(place.System.Bodies.Where(b => b.Spec != null).Select(b => (b, place)));
        }
        List<PlanetSpec> specs = bodies.Select(b => b.Body.Spec).ToList();
        GD.Print($"({specs.Count} worlds in {Systems} systems)");
        foreach (PlanetSpec s in specs.Take(Printed)) GD.Print("  " + Line(s));
        Kinds(specs);
        Handbook(specs);

        Nearer(specs);
        Air(specs);
        Tilt(specs);
        Temperate(bodies);
        Looks(bodies);
        WorldFacts(bodies);
        Uncovered();
        Unmoved(specs);
        Binary(specs);
        Floor(specs);
        Locked(specs);
        Falls(specs);
        Words();
        Layers();
        Climates(bodies.Take(Rolled));
        Ground(specs);
    }

    static string Name(PlanetSpec s) => $"{s.Archetype}/{Archetypes.For(s).VariantName}";

    static string Line(PlanetSpec s)
    {
        ClimateField f = ClimateField.Of(s);
        Sunlight sun = s.Sunlight;
        return $"{Name(s),-22} {s.WidthKm,2} km  h {sun.Habitable:F2}  air {s.Air.Thickness:F2}  tilt {sun.Tilt / Degree,4:F1}°  base {f.BaseC,5:F0} °C"
            + $" (warmest {ClimateField.ReachOf(sun, s.Air.Thickness).WarmestC:F0}, coldest {ClimateField.ReachOf(sun, s.Air.Thickness).ColdestC:F0})  equator {f.EquatorC(),5:F0}  pole {f.PoleC(),5:F0}  swing {f.Swing,4:F0}  {f.Bands} band(s) of {f.Steps} step(s), {f.BandStepC:F1} °C each, narrowest {f.NarrowestBandKm:F1} km";
    }

    /// <summary>Each kind and size: how many, and the range of its bases, swings and bands.</summary>
    static void Kinds(List<PlanetSpec> specs)
    {
        GD.Print("-- by kind and size: worlds, base °C, swing °C, bands --");
        foreach (var g in specs.GroupBy(s => (Name(s), s.WidthKm)).OrderBy(g => g.Key))
        {
            var f = g.Select(s => ClimateField.Of(s)).ToList();
            GD.Print($"  {g.Key.Item1,-22} {g.Key.WidthKm,2} km  {f.Count,4}  base {f.Min(x => x.BaseC),4:F0} to {f.Max(x => x.BaseC),4:F0}  swing {f.Min(x => x.Swing),3:F0} to {f.Max(x => x.Swing),3:F0}  bands {f.Min(x => x.Bands)} to {f.Max(x => x.Bands)}");
        }
    }

    /// <summary>
    /// The field against the World Builder's Handbook's numbers (research/world-builders-handbook.md findings 1 and 3): 15 °C at h = 1
    /// with a normal world's air, and its swing growing with size, 30 °C on the smallest to 80 on the largest; with each size's freezing
    /// line (the latitude where the sea-level field falls under 0 °C) on its temperate worlds.
    /// </summary>
    static void Handbook(List<PlanetSpec> specs)
    {
        PlanetSpec earth = specs.First(s => s.Air.Present) with { Air = new Air(AirKind.Breathable, 1f), Sunlight = new Sunlight(1, 23.4 * Degree, false) };
        ClimateField e = ClimateField.Of(earth);
        GD.Print($"-- against the handbook: a world with air made an Earth (h 1, air 1, tilt 23.4°) {e.BaseC:F1} °C (the book refitted: 15), swing {e.Swing:F0} °C --");
        // Earth's yearly zonal means, northern hemisphere (Hartmann, Global Physical Climatology; NOAA), as offsets from its mean, 15 °C, against the field's from its base.
        var real = new[] { (0, 26), (30, 20), (45, 10), (60, -1), (72, -10), (90, -18) };
        GD.Print("  Earth by latitude, real offset against the field's: " + string.Join(", ", real.Select(r => $"{r.Item1}° {r.Item2 - 15:+0;-0} / {e.SeaLevelC(earth.WidthMeters / 2, earth.HeightMeters / 2 * (1 - r.Item1 / 90.0)) - e.BaseC:+0;-0}")) + " °C");
        foreach (var g in specs.GroupBy(s => s.WidthKm).OrderBy(g => g.Key))
        {
            var f = g.Select(s => ClimateField.Of(s)).ToList();
            var temperate = g.Where(s => s.Archetype == Archetype.Temperate).Select(s => ClimateField.Of(s)).ToList();
            string freezing = temperate.Count == 0 ? "no temperate world" : $"freezing line on its temperate worlds at {temperate.Average(Freezing):F0}° on average (of {temperate.Count})";
            GD.Print($"  {g.Key,2} km: swing {f.Average(x => x.Swing):F0} °C on average ({f.Min(x => x.Swing):F0} to {f.Max(x => x.Swing):F0}), the book's 30 smallest to 80 largest; {freezing}");
        }
    }

    /// <summary>The latitude, degrees, from which a world's sea-level field is under 0 °C (90 where it never is, 0 where all of it is).</summary>
    static double Freezing(ClimateField f)
    {
        PlanetSpec s = f.Spec;
        for (int k = 0; k <= 90; k++)
            if (f.SeaLevelC(s.WidthMeters / 2, s.HeightMeters / 2 * (1 - k / 90.0)) < 0) return k;
        return 90;
    }

    /// <summary>Points from its warmest to its far end: the equator to the pole along the middle meridian, and round the equator too.</summary>
    static IEnumerable<(double X, double Y)> Points(PlanetSpec s)
    {
        for (int k = 0; k <= 18; k++) yield return (s.WidthMeters / 2, s.HeightMeters / 2 * (1 - k / 18.0));
        for (int k = 0; k <= 18; k++) yield return (s.WidthMeters / 2 * (1 - k / 18.0), s.HeightMeters / 2);
    }

    static PlanetSpec With(PlanetSpec s, double? h = null, double? tilt = null, bool? locked = null) =>
        s with { Sunlight = new Sunlight(h ?? s.Sunlight.Habitable, tilt ?? s.Sunlight.Tilt, locked ?? s.Sunlight.Locked) };

    /// <summary>The same world a quarter farther out, and locked too: nowhere warmer than it was nearer.</summary>
    static void Nearer(List<PlanetSpec> specs)
    {
        int pairs = 0, colder = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
            foreach (bool locked in new[] { false, true })
            {
                PlanetSpec near = With(s, locked: locked), far = With(near, h: s.Sunlight.Habitable * 1.25);
                ClimateField a = ClimateField.Of(near), b = ClimateField.Of(far);
                pairs++;
                foreach (var (x, y) in Points(s))
                    if (a.SeaLevelC(x, y) < b.SeaLevelC(x, y) - 1e-9)
                    {
                        colder++;
                        first ??= $"{Name(s)} (seed {s.Seed}, locked {locked}) at ({x:F0}, {y:F0}): {a.SeaLevelC(x, y):F1} °C at h {near.Sunlight.Habitable:F2}, {b.SeaLevelC(x, y):F1} at h {far.Sunlight.Habitable:F2}";
                        break;
                    }
            }
        Check(pairs > 0 && colder == 0, $"climate field: of two worlds of a type, the nearer to its star is never colder at a point: {colder} colder of {pairs} pairs{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>The same world with half again as much air, and an airless one given air: never a wider swing.</summary>
    static void Air(List<PlanetSpec> specs)
    {
        int pairs = 0, wider = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
        {
            Air thin = s.Air, thick = s.Air with { Thickness = s.Air.Present ? s.Air.Thickness * 1.5f : 1f }; // only its thickness warms or evens it
            ClimateField a = ClimateField.Of(s with { Air = thin }), b = ClimateField.Of(s with { Air = thick });
            pairs++;
            if (Math.Abs(b.Swing) > Math.Abs(a.Swing) + 1e-9)
            {
                wider++;
                first ??= $"{Name(s)} (seed {s.Seed}): {a.Swing:F1} °C at {thin.Thickness:F2}, {b.Swing:F1} at {thick.Thickness:F2}";
            }
        }
        Check(pairs > 0 && wider == 0, $"climate field: thicker air never swings wider than thinner on the same world: {wider} wider of {pairs}{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>Its own low tilt: the pole is its coldest. At 60°: flatter than its own. At 85°: reversed, the pole the warmer.</summary>
    static void Tilt(List<PlanetSpec> specs)
    {
        int low = 0, poleWarmer = 0, notFlatter = 0, notReversed = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
        {
            PlanetSpec own = With(s, tilt: Math.Min(s.Sunlight.Tilt, 30 * Degree));
            ClimateField f = ClimateField.Of(own), steep = ClimateField.Of(With(s, tilt: 60 * Degree)), over = ClimateField.Of(With(s, tilt: 85 * Degree));
            low++;
            double pole = f.PoleSeaLevelC(), coldest = Points(s).Take(19).Min(p => f.SeaLevelC(p.X, p.Y));
            if (pole > coldest + 1e-9) poleWarmer++;
            if (Math.Abs(steep.Swing) >= Math.Abs(f.Swing)) notFlatter++;
            if (over.Swing >= 0) notReversed++;
            if (pole > coldest + 1e-9 || Math.Abs(steep.Swing) >= Math.Abs(f.Swing) || over.Swing >= 0)
                first ??= $"{Name(s)} (seed {s.Seed}): at {own.Sunlight.Tilt / Degree:F0}° pole {pole:F1} °C, coldest {coldest:F1}, swing {f.Swing:F1}; at 60° {steep.Swing:F1}; at 85° {over.Swing:F1}";
        }
        Check(low > 0 && poleWarmer + notFlatter + notReversed == 0,
            $"climate field: at a low tilt the poles are coldest, at a steep one the belts flatten or reverse: {low} worlds, pole not the coldest on {poleWarmer}, 60° not flatter on {notFlatter}, 85° not reversed on {notReversed}{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// Its warmest at sea level anywhere short of the caps, and its coldest there, °C, read off its own field point by point: every half
    /// degree from the equator to the caps' edge, on its day face and its night (a locked world's, to its far pole, as its land runs).
    /// </summary>
    static (double Warmest, double Coldest) Sampled(ClimateField f)
    {
        PlanetSpec s = f.Spec;
        double edge = s.Sunlight.Locked ? 1 : ClimateField.CapEdge;
        var land = Enumerable.Range(0, 181).Where(k => k <= edge * 180 + 1e-9)
            .SelectMany(k => new[] { s.WidthMeters / 2, 0.0 }.Select(x => f.SeaLevelC(x, s.HeightMeters / 2 * (1 - k / 180.0)))).ToList();
        return (land.Max(), land.Min());
    }

    /// <summary>How near a field read point by point need come to a look's figure, °C: the reading's own rounding, nothing of the world's.</summary>
    const double ReadTolerance = 0.01;

    /// <summary>A body whose look a set fixed: its system's anchor, under a set that names its kind.</summary>
    static bool Asked(Orbiter b, StartPlace place) => b == place.System.Home && place.Set.Archetype != null;

    /// <summary>Whether any orbit, at a world's own air and tilt, gives a field its look fits, among the bases an orbit is drawn from (<see cref="Archetypes.Bases"/>).</summary>
    static bool Could(PlanetSpec s)
    {
        ClimateField.Spread spread = ClimateField.SpreadOf(s.Sunlight, s.Air.Thickness);
        return Archetypes.Bases(Archetypes.For(s)).Any(c => Archetypes.Off(Archetypes.For(s), spread.At(c), s.Airless) == 0);
    }

    /// <summary>
    /// Every world picked temperate, read off its own field point by point: its warmest land at least jungle's 24 °C, its coldest short
    /// of the caps at most tundra's -5 (the owner's "a temperate world runs from jungle to tundra"). The sky's, and a temperate world of
    /// each variant met alone (<see cref="Sunlight.Home"/>) on each world's seed, size and air where any orbit could make one (else it
    /// takes the nearest, counted with the asked looks).
    /// </summary>
    static void Temperate(List<(Orbiter Body, StartPlace Place)> bodies)
    {
        var alone = bodies.Where(x => x.Body.Spec.Air.Present).Take(Rolled).SelectMany(x => Archetypes.Looks.Where(l => l.Archetype == Archetype.Temperate)
            .Select(l => PlanetSpec.Roll(x.Body.Spec.Seed, l.Archetype, l.Variant, x.Body.Spec.WidthKm, false, x.Body.Spec.Star, thickness: x.Body.Spec.Air.Thickness))).Where(Could);
        var temperate = bodies.Where(x => x.Body.Spec.Archetype == Archetype.Temperate && !StarSystem.TidallyHeated(x.Body)).Select(x => x.Body.Spec).Concat(alone).Select(s => ClimateField.Of(s)).ToList();
        var off = temperate.Where(f => Sampled(f) is var r && (r.Warmest < Archetypes.JungleC - ReadTolerance || r.Coldest > Archetypes.TundraC + ReadTolerance)).ToList();
        GD.Print($"-- temperate worlds: {temperate.Count}, base {temperate.DefaultIfEmpty().Min(f => f?.BaseC ?? 0):F0} to {temperate.DefaultIfEmpty().Max(f => f?.BaseC ?? 0):F0} °C, swing {temperate.DefaultIfEmpty().Min(f => f?.Swing ?? 0):F0} to {temperate.DefaultIfEmpty().Max(f => f?.Swing ?? 0):F0} --");
        Check(temperate.Count > 0 && off.Count == 0,
            $"climate field: every world picked temperate runs from jungle ({Archetypes.JungleC} °C) to tundra ({Archetypes.TundraC} °C short of the caps) on its own field: {off.Count} of {temperate.Count} not{(off.Count > 0 ? $"; first {Line(off[0].Spec)}, read {Sampled(off[0]).Warmest:F3} to {Sampled(off[0]).Coldest:F3}" : "")}");
    }

    /// <summary>
    /// Each world's look against its field (<see cref="Archetypes.Off"/>), by look: how many outside their look's range, and by how much. A
    /// giant's tidally heated moon keeps its lava or warmed ice (its tides not yet in its field), counted apart. Every other pick fits its
    /// look's range where any look fits, else takes the nearest; a look a set asked for fits where any orbit at its air and tilt does.
    /// </summary>
    static void Looks(List<(Orbiter Body, StartPlace Place)> bodies)
    {
        var stars = Rolls.Of(nameof(Looks));
        Galaxy galaxy = bodies[0].Place.Galaxy;
        Picked(Enumerable.Range(0, SkySystems).Select(_ => stars.Next(galaxy.Stars.Length)).Distinct()
            .SelectMany(id => StarSystem.Of(galaxy, id, Requirements.None).Bodies).Where(b => b.Spec != null).ToList());
        GD.Print("-- looks against their fields: worlds outside their look's range (words, warmest and coldest land, air), by how much, °C --");
        int misfit = 0, uncovered = 0, asked = 0, askedNoOrbit = 0;
        string first = null;
        var tidal = bodies.Where(x => StarSystem.TidallyHeated(x.Body)).ToList();
        var rest = bodies.Where(x => !StarSystem.TidallyHeated(x.Body)).ToList();
        foreach (var g in rest.GroupBy(x => Name(x.Body.Spec)).OrderBy(g => g.Key))
        {
            var outs = g.Select(x => Archetypes.Off(Archetypes.For(x.Body.Spec), ClimateField.ReachOf(x.Body.Spec.Sunlight, x.Body.Spec.Air.Thickness), x.Body.Spec.Airless, x.Body.Spec.Facts)).Where(d => d > 0).ToList();
            GD.Print($"  {g.Key,-22} {outs.Count} of {g.Count()} outside{(outs.Count > 0 ? $", by up to {outs.Max():F0}" : "")}");
        }
        foreach (var (b, place) in rest)
        {
            PlanetSpec s = b.Spec;
            ClimateField.Reach reach = ClimateField.ReachOf(s.Sunlight, s.Air.Thickness);
            // A picked look is judged on all its world's facts (field, air, sea, water, life); an asked one on its field, the facts being fitted to it.
            double own = Archetypes.Off(Archetypes.For(s), reach, s.Airless, s.Facts), least = Archetypes.LooksFor(b.Kind == OrbiterKind.Moon)
                .Where(l => s.HighGravity || !l.NeedsHeavy).Min(l => Archetypes.Off(l, reach, s.Airless, s.Facts));
            bool wrong;
            if (Asked(b, place))
            {
                asked++;
                bool could = Could(s);
                if (!could) askedNoOrbit++;
                wrong = could && Archetypes.Off(Archetypes.For(s), reach, s.Airless) > 0;
            }
            else
            {
                if (least > 0) uncovered++;
                wrong = own > least;
            }
            if (!wrong) continue;
            misfit++;
            first ??= $"{Line(s)}, {own:F1} °C off its look, {least:F1} off the nearest";
        }
        GD.Print($"  tidally heated moons (tides not yet in the field): {tidal.Count}, " + string.Join(", ", tidal.GroupBy(x => Name(x.Body.Spec)).Select(g => $"{g.Count()} {g.Key}")));
        GD.Print($"  {uncovered} worlds fit no look and took the nearest; {asked} looks asked for, {askedNoOrbit} with no orbit at their air and tilt that fits");
        Check(rest.Count > 0 && misfit == 0,
            $"climate field: every world's look is picked to fit its field and air, the nearest where none fits, an asked look where an orbit fits it: {misfit} of {rest.Count} not{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// Every look the sky picks on its own (owner: retiring the types "doesn't rule out existing types"): each look's count over the
    /// bodies of systems with nothing asked, anchors and tidal moons too, every one on some world; the alien looks' share of the worlds with air; an alien world the sky made hot
    /// and a barren one it made frozen, by their words (<see cref="ClimateWords.TempOf"/>), or how many hot worlds an alien look fits.
    /// </summary>
    static void Picked(List<Orbiter> sky)
    {
        var counts = Archetypes.Looks.ToDictionary(l => l, l => 0);
        foreach (Orbiter b in sky) counts[Archetypes.Get(b.Spec.Archetype, b.Spec.Variant)]++;
        int withAir = sky.Count(b => b.Spec.Air.Present), alien = sky.Count(b => b.Spec.Air.Present && !Archetypes.For(b.Spec).OnMoons && Archetypes.For(b.Spec).Share > 0);
        string Temp(Orbiter b) => ClimateWords.TempOf(ClimateField.Of(b.Spec).BaseC);
        Orbiter hotAlien = sky.FirstOrDefault(b => Archetypes.For(b.Spec).Share > 0 && Temp(b) is "hot" or "scorch"), frozenBarren = sky.FirstOrDefault(b => !Archetypes.For(b.Spec).HasAir && Temp(b) == "frozen");
        GD.Print($"-- the sky's own picks, {sky.Count} bodies of systems with nothing asked: {string.Join(", ", counts.Select(kv => $"{kv.Key.VariantName} {kv.Value}"))}; alien {alien} of {withAir} with air ({alien / (double)Math.Max(1, withAir):P1}) --");
        int hotFits = sky.Count(b => Temp(b) is "hot" or "scorch" && Archetypes.LooksFor(b.Kind == OrbiterKind.Moon).Any(l => l.Share > 0
            && Archetypes.Off(l, ClimateField.ReachOf(b.Spec.Sunlight, b.Spec.Air.Thickness), b.Spec.Airless) == 0));
        GD.Print($"   an alien world made hot: {(hotAlien != null ? Line(hotAlien.Spec) : "none")} ({hotFits} hot worlds an alien look fits)");
        GD.Print($"   a barren world made frozen: {(frozenBarren != null ? Line(frozenBarren.Spec) : "none")}");
        var never = counts.Where(kv => kv.Value == 0).Select(kv => kv.Key.VariantName).ToList();
        Check(sky.Count > 1000 && never.Count == 0,
            $"climate field: the sky picks every look on some world of its own, no type ruled out: {never.Count} never picked{(never.Count > 0 ? $" ({string.Join(", ", never)})" : "")}, of {sky.Count} bodies");
    }

    /// <summary>
    /// The fields no look covers, for the type list (a missing type, for PLANNING to place; never a range stretched): bases from -150 to
    /// 600 °C at each air, none, thin to thick, and a low and a steep tilt, the runs where no look's range holds the world.
    /// </summary>
    static void Uncovered()
    {
        GD.Print("-- fields no look covers (base °C, by air and tilt) --");
        foreach (float air in new[] { 0f, 0.4f, 1f, 1.7f, 2.4f })
            foreach (double tilt in new[] { 5.0, 30.0 })
            {
                ClimateField.Spread spread = ClimateField.SpreadOf(new Sunlight(1, tilt * Degree, false), air);
                var runs = new List<string>();
                int? start = null;
                for (int c = -150; c <= 601; c++)
                {
                    bool none = c <= 600 && Archetypes.Looks.All(l => Archetypes.Off(l, spread.At(c), air == 0) > 0);
                    if (none && start == null) start = c;
                    if (!none && start is int from)
                    {
                        ClimateField.Reach r0 = spread.At(from), r1 = spread.At(c - 1);
                        runs.Add($"{from} to {c - 1} (warmest {r0.WarmestC:F0} to {r1.WarmestC:F0}, coldest {r0.ColdestC:F0} to {r1.ColdestC:F0}){(c > 600 ? " and on" : "")}");
                        start = null;
                    }
                }
                GD.Print($"  air {(air == 0 ? "none" : air.ToString("F1"))}, tilt {tilt:F0}°: {(runs.Count == 0 ? "all covered" : string.Join("; ", runs))}");
            }
    }

    /// <summary>
    /// The pick changes no world's temperature: each world made as every other look of its air, on the same facts (seed, size, air's
    /// thickness, star, sunlight), has the same base and swing.
    /// </summary>
    static void Unmoved(List<PlanetSpec> specs)
    {
        int made = 0, moved = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
        {
            ClimateField own = ClimateField.Of(s);
            foreach (ArchetypeDef l in Archetypes.Looks.Where(l => l.HasAir != s.Airless))
            {
                ClimateField other = ClimateField.Of(PlanetSpec.Roll(s.Seed, l.Archetype, l.Variant, s.WidthKm, s.Airless, s.Star, s.Sunlight, s.Air.Thickness));
                made++;
                if (other.BaseC != own.BaseC || other.Swing != own.Swing)
                {
                    moved++;
                    first ??= $"{Name(s)} (seed {s.Seed}) as {l.Archetype}/{l.VariantName}: base {own.BaseC:F2} against {other.BaseC:F2}, swing {own.Swing:F2} against {other.Swing:F2}";
                }
            }
        }
        Check(made > 0 && moved == 0, $"climate field: no look changes a world's temperature: {moved} of {made} worlds made as another look moved{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// A world under two stars (planted: the sky's systems have one star each today) takes the light of both: its sunlight is the summed
    /// light (<see cref="Sunlight.Summed"/>), so with no air its base's fourth power, in kelvin, is the two stars' alone added.
    /// </summary>
    static void Binary(List<PlanetSpec> specs)
    {
        PlanetSpec s = specs.First(x => x.Air.Present);
        double near = s.Sunlight.Habitable, far = near * 1.6;
        PlanetSpec Under(double h) => s with { Sunlight = s.Sunlight with { Habitable = h } };
        double both = ClimateField.Of(Under(Sunlight.Summed(new[] { near, far }))).BaseC, one = ClimateField.Of(Under(near)).BaseC, two = ClimateField.Of(Under(far)).BaseC;
        double bare(double h) => ClimateField.BaseKelvin(h, 0);
        double sum = Math.Pow(bare(near), 4) + Math.Pow(bare(far), 4), got = Math.Pow(bare(Sunlight.Summed(new[] { near, far })), 4);
        GD.Print($"-- a binary world: {Name(s)} (seed {s.Seed}), air {s.Air.Thickness:F2}, its stars at h {near:F2} and {far:F2}: base {both:F1} °C under both, {one:F1} under the near alone, {two:F1} under the far alone --");
        Check(both > one && one > two && Math.Abs(got / sum - 1) < 1e-9,
            $"climate field: a world under two stars takes the light of both: base {both:F1} °C against {one:F1} and {two:F1} alone; airless, T⁴ {got:G6} against the two alone added {sum:G6}");
    }

    /// <summary>Every world, locked or not: each band at least the floor wide.</summary>
    static void Floor(List<PlanetSpec> specs)
    {
        int narrow = 0, banded = 0, unfloored = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
            foreach (bool locked in new[] { false, true })
            {
                ClimateField f = ClimateField.Of(With(s, locked: locked));
                if (f.Bands > 1) banded++;
                if (f.NarrowestKm(f.Steps) < ClimateField.FloorKm) unfloored++;
                if (f.NarrowestBandKm < ClimateField.FloorKm && f.Bands > 1)
                {
                    narrow++;
                    first ??= Line(f.Spec);
                }
            }
        Check(banded > 0 && narrow == 0,
            $"climate field: no band is narrower than the floor, {ClimateField.FloorKm} km: {narrow} narrower of {banded} worlds with bands ({unfloored} would have had one under the floor without it){(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>Each world locked: hottest under its star, coldest at the middle of its night, its twilight ring between.</summary>
    static void Locked(List<PlanetSpec> specs)
    {
        int worlds = 0, wrong = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
        {
            ClimateField f = ClimateField.Of(With(s, locked: true));
            double w = s.WidthMeters, h = s.HeightMeters;
            double star = f.SeaLevelC(w / 2, h / 2), night = f.SeaLevelC(0, h / 2), dusk = f.SeaLevelC(w / 4, h / 2), dawn = f.SeaLevelC(w * 3 / 4, h / 2), pole = f.SeaLevelC(w / 2, 0);
            double hottest = double.MinValue, coldest = double.MaxValue;
            for (int i = 0; i < 24; i++)
                for (int j = 0; j <= 12; j++)
                {
                    double c = f.SeaLevelC(w * i / 24, h / 2 * j / 12);
                    hottest = Math.Max(hottest, c);
                    coldest = Math.Min(coldest, c);
                }
            worlds++;
            bool ok = star >= hottest - 1e-9 && night <= coldest + 1e-9 && star > dusk && dusk > night && star > dawn && dawn > night && star > pole && pole > night;
            if (!ok)
            {
                wrong++;
                first ??= $"{Name(s)} (seed {s.Seed}): under its star {star:F1} °C (hottest {hottest:F1}), ring {dusk:F1}/{dawn:F1}/{pole:F1}, night {night:F1} (coldest {coldest:F1})";
            }
        }
        Check(worlds > 0 && wrong == 0, $"climate field: a locked world is hottest under its star and coldest on its night face, its twilight ring between: {wrong} of {worlds} not{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// Every world's fall to every other temperature word (a cooling, a warming, one that made it better), on its record: its base before
    /// the fall is its own word's, today's the fall's word, its water moved by the fall's water. A word missing is the same as today.
    /// </summary>
    static void Falls(List<PlanetSpec> specs)
    {
        int falls = 0, cooled = 0, warmed = 0, wrong = 0;
        string first = null;
        foreach (PlanetSpec s in specs)
        {
            ClimateField was = ClimateField.Of(s);
            string w0 = was.TempBefore;
            foreach (string w in ClimateWords.Temps.Where(t => t != w0))
            {
                ClimateShift shift = ClimateShift.Of(was.BaseBeforeC, w0, w, "some", "wet");
                ClimateField now = was.With(shift);
                falls++;
                if (shift.Degrees < 0) cooled++;
                else warmed++;
                if (now.TempBefore != w0 || ClimateWords.TempOf(now.BaseC) != w || Math.Abs(shift.Water - ClimateShift.WaterStep) > 1e-6)
                {
                    wrong++;
                    first ??= $"{Name(s)} (seed {s.Seed}) {w0} to {w}: before {now.BaseBeforeC:F1} °C, today {now.BaseC:F1}, water {shift.Water:F2}";
                }
            }
        }
        Check(falls > 0 && cooled > 0 && warmed > 0 && wrong == 0,
            $"climate field: a fall moves a world's climate either way, before its own word and today the fall's: {wrong} wrong of {falls} falls ({cooled} cooling, {warmed} warming){(first != null ? $"; first {first}" : "")}");
        ClimateShift none = ClimateShift.Of(10, null, "cold", null, "dry"), same = ClimateShift.Of(10, "mild", "mild", "dry", "dry");
        Check(none == ClimateShift.None && same == ClimateShift.None, $"climate field: a world whose layers name no climate before its fall is as it is today: {none}, {same}");
    }

    /// <summary>Each kind's temperature words are its layer type's temp (world-layers.md), one source.</summary>
    static void Words()
    {
        int kinds = 0;
        var off = new List<string>();
        foreach (Archetype a in Enum.GetValues<Archetype>())
            foreach (ArchetypeDef def in Enumerable.Range(0, Archetypes.Variants(a)).Select(v => Archetypes.Get(a, v)))
            {
                kinds++;
                WorldLayer type = WorldChoice.Library.Layers.FirstOrDefault(l => l.Kind == LayerKind.Type && l.Arch == $"{a.ToString().ToLowerInvariant()}.{def.VariantName.Replace(' ', '_')}");
                List<string> allows = type?.Allows.GetValueOrDefault("temp");
                if (allows == null || !allows.OrderBy(t => t).SequenceEqual(def.Temps.OrderBy(t => t))) off.Add($"{a}/{def.VariantName}: {string.Join(" ", def.Temps)} against {(allows == null ? "no type" : string.Join(" ", allows))}");
            }
        Check(kinds > 0 && off.Count == 0, $"climate field: each kind's temperature words are its layer type's: {off.Count} of {kinds} differ{(off.Count > 0 ? ": " + string.Join("; ", off) : "")}");
    }

    /// <summary>The layers' records with and without the words before the fall: both read, a world fitting by its climate before the fall.</summary>
    static void Layers()
    {
        List<WorldLayer> read = LayerParser.Parse("climate thawed | sets temp0=cold temp=mild water0=some water=some\nclimate mild_dry | sets temp=mild water=dry\nfall thaw | req temp0=frozen,cold | sets temp=mild", "planted");
        var given = new WorldRoll.Given();
        given.Facts["temp"] = "cold";
        Check(read.Count == 3 && given.Fits(read[0]) && !given.Fits(read[1]) && read[2].Sets.Contains(("temp", "mild")),
            $"climate field: the layers read a climate's words before its fall, or none: {read.Count} records, thawed (cold before, mild today) fits a world cold before {given.Fits(read[0])}, mild_dry {given.Fits(read[1])}");
    }

    /// <summary>Worlds rolled as the game rolls them: the climate value of a world whose type its kind links to names its own temperature word.</summary>
    static void Climates(IEnumerable<(Orbiter Body, StartPlace Place)> bodies)
    {
        PoiLibrary lib = WorldChoice.Library;
        int rolled = 0, wrong = 0;
        string first = null;
        foreach (var (b, place) in bodies)
        {
            PlanetSpec spec = b.Spec;
            WorldLayer type = PoiSiting.LinkedType(lib, spec, Archetypes.For(spec).VariantName);
            // Its type allowing its air and its temperature (one it doesn't is a look mismatch, listed in Zones).
            if (type == null || !type.Allowing("air", BreathingRule.Shared.AirWord(spec)) || !type.Allowing("temp", ClimateField.Of(spec).TempBefore)) continue;
            var context = new BuildContext { Share = place.Share(b) };
            WorldRoll roll = PoiSiting.LayersOf(lib, spec, PlanetWorld.ProfileOf(spec, context), context, context.Share.Depth);
            string own = ClimateField.Of(spec).TempBefore;
            string named = roll.One(LayerKind.Climate)?.Sets.FirstOrDefault(x => x.Fact == "temp").Value;
            rolled++;
            if (named != own)
            {
                wrong++;
                first ??= $"{Name(spec)} (seed {spec.Seed}): its field's word {own}, its climate {roll.One(LayerKind.Climate)?.Id}";
            }
        }
        Check(rolled > 0 && wrong == 0, $"climate field: a rolled world's climate names its own field's word before any fall: {wrong} of {rolled} not{(first != null ? $"; first {first}" : "")}");
    }

    /// <summary>
    /// A few worlds with air made three times at a coarse cell, as they were and after a cooling and a warming fall: the old world's
    /// places read the climate before (its temperature and humidity, and the climate its houses were built for), the living today's
    /// (the map's temperature, the world's range, its creatures' warmth).
    /// </summary>
    void Ground(List<PlanetSpec> specs)
    {
        var mapped = specs.Where(s => s.Air.Present).GroupBy(s => s.Archetype).Select(g => g.First()).Take(Mapped).ToList();
        int cells = 0, oldWrong = 0, liveWrong = 0, homesWrong = 0, homes = 0;
        string first = null;
        foreach (PlanetSpec s in mapped)
        {
            WorldMap plain = PlanetGenerator.Generate(s, 128f);
            double b = plain.Climate.BaseBeforeC;
            string w0 = plain.Climate.TempBefore;
            int i0 = Array.IndexOf(ClimateWords.Temps, w0);
            foreach (int step in new[] { -1, 1 })
            {
                int i = i0 + step < 0 || i0 + step >= ClimateWords.Temps.Length ? i0 - step : i0 + step; // a world at an end of the words falls the other way
                string w = ClimateWords.Temps[i];
                ClimateShift shift = ClimateShift.Of(b, w0, w, "some", step < 0 ? "dry" : "wet");
                WorldMap fallen = PlanetGenerator.Generate(s, 128f, shift: shift);
                for (int k = 0; k < plain.Count; k++)
                {
                    cells++;
                    if (Math.Abs(fallen.TemperatureBefore(k) - plain.Temperature[k]) > 1e-3 || fallen.HumidityBefore[k] != plain.Humidity[k]) oldWrong++;
                    if (Math.Abs(fallen.Temperature[k] - plain.Temperature[k] - shift.Degrees) > 1e-3) liveWrong++;
                }
                for (int k = 0; k < 64; k++)
                {
                    double x = s.WidthMeters * ((k * 37) % 64) / 64, z = s.HeightMeters * k / 64;
                    homes++;
                    if (FlavourRuins.ClimateAt(fallen, x, z) != FlavourRuins.ClimateAt(plain, x, z)) homesWrong++;
                }
                var rules = BreathingRule.Shared.Climate;
                var (was, now) = (new WorldRules(s, rules, plain.Climate), new WorldRules(s, rules, fallen.Climate));
                float creatures = Wildlife.WorldConditions.Of(s, climate: fallen.Climate).TempC;
                bool live = Math.Abs(now.ColdestC - was.ColdestC - shift.Degrees) < 1e-6 && Math.Abs(creatures - fallen.Climate.BaseC) < 1e-3 && ClimateWords.TempOf(fallen.Climate.BaseC) == w;
                if (!live) liveWrong++;
                GD.Print($"  ({Name(s)} {s.WidthKm} km (seed {s.Seed}), {w0} to {w}: base {b:F0} °C before, {fallen.Climate.BaseC:F0} today; its range {was.ColdestC:F0} to {was.HottestC:F0} before, {now.ColdestC:F0} to {now.HottestC:F0} today; creatures {creatures:F0} °C)");
                first ??= live ? null : $"{Name(s)} {w0} to {w}: range {now.ColdestC:F1} against {was.ColdestC:F1} + {shift.Degrees:F1}, creatures {creatures:F1} against {fallen.Climate.BaseC:F1}";
            }
        }
        Check(mapped.Count > 0 && cells > 0 && oldWrong + homesWrong == 0,
            $"climate field: the old world's places read its climate before the fall: {oldWrong} of {cells} cells and {homesWrong} of {homes} houses' climates not the world's before it, on {mapped.Count} worlds");
        Check(mapped.Count > 0 && cells > 0 && liveWrong == 0,
            $"climate field: the living read today's climate after a fall: {liveWrong} cells or worlds not today's of {cells} cells on {mapped.Count} worlds{(first != null ? $"; first {first}" : "")}");
    }
}
