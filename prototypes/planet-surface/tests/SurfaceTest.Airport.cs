using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PlanetSurface.World;
using PoiGenerator.Gen;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PlanetSurface;

public partial class SurfaceTest
{
    /// <summary>
    /// A typed place (the airfield, the spaceport) on real worlds, fresh seeds, a world each of its types in turn: sited from its sketch with no layout made while the world
    /// loads; graded level across all of it and eased out to the land with no wall or pit at its edge; the world's road
    /// at its gate; then every part built as the builder builds it, measured on its blocks against its type's real ranges,
    /// nothing of one part in another or on the laid ground, and what the builder spends on it.
    /// </summary>
    async Task TypedChecks(string family, params string[] types)
    {
        var rand = Rolls.Of(nameof(TypedChecks));
        int worlds = 0, rolled = 0, sited = 0, loadLayouts = 0, roads = 0, shared = 0, onGround = 0, walks = 0, walked = 0, junctions = 0, joined = 0;
        float worstOff = 0f, worstGrade = 0f;
        string worstAt = "", firstOn = "", offAt = "";
        var bad = new List<string>();
        var builder = new List<double>();
        var notes = new List<string>();
        try
        {
            for (int k = 0; k < 3; k++)
            {
                // (The first an arid world, where the biggest of a type finds dry ground.)
                // (On a world someone lived on: nobody built one anywhere else.)
                // (Each its type, wanted by its world's set.)
                // (A world with no ground for the type asked fails its build by name: the next world of its kind is tried, four at most.)
                var want = new PlaceWant(family) { Type = types[k % types.Length] };
                // (The first world's airport with its second runway, so the junction is always looked at.)
                if (k == 0) PlaceTypes.Always.Add("crosswind"); else PlaceTypes.Always.Remove("crosswind");
                worlds++;
                PlanetWorld w = null;
                foreach (var (s, c) in Wanting(rand, k == 0 ? Archetype.Arid : Archetype.Temperate, 0, want).Where(x => PlanetWorld.ProfileFor(x.Spec).Inhabited).Take(4))
                {
                    rolled++;
                    try { w = await Task.Run(() => PlanetWorld.Build(s, Main.Catalog, c)); break; }
                    catch (InvalidOperationException e) { notes.Add(e.Message); }
                }
                if (w == null) continue;
                PlanetSpec spec = w.Spec;
                loadLayouts += w.Pois.Count(p => p.Whole != null && p.Layout != null);
                TypedPlace place = w.Pois.Select(p => p.Whole).FirstOrDefault(t => t != null);
                sited++;
                notes.Add($"{spec} ({w.Map.WidthMeters / 1000:F0} x {w.Map.HeightMeters / 1000:F0} km): {place.Why}; {PoiSiting.LastTyped} typed places on the world sited in {PoiSiting.LastTypedMs:F0} ms (the last: {PoiSiting.LastTypedRejects}); {place.Parts.Count} parts, {place.Parts.Count(p => p.Pending)} not laid out at load");
                if (w.Infra.Routes.Any(r => r.From == place.Anchor || r.To == place.Anchor)) roads++;
                else notes.Add($"{spec}: no road to the gate ({w.Infra.Routes.Count} routes on the world, {w.Infra.Places.Count} places served, {w.Infra.Unrouted} links unrouted)");
                // Level across it; eased out past its edge, never steeper than a bank you could drive up.
                SketchBox fb = PlaceTypes.Turn(place.Sketch.Footprint, place.Turn);
                PlanetTerrainSource g = w.Source;
                double W = w.Map.WidthMeters;
                // (But in a recessed pad's pit and down its ramp.)
                var pits = place.Parts.Select(p => p.Stamp).Where(t => t.Shape == StampShape.Pit).ToList();
                for (int i = 0; i <= 40; i++)
                    for (int j = 0; j <= 10; j++)
                    {
                        double x = Mathx.WrapX(place.X + fb.X0 + fb.W * i / 40.0, W), z = place.Z + fb.Z0 + fb.D * j / 10.0;
                        if (pits.Any(t => Math.Abs(Mathx.WrapDelta(x - t.CenterX, W)) < t.Radius + t.Length + t.Width && Math.Abs(z - t.CenterZ) < t.Radius + t.Length + t.Width)) continue;
                        // (Nor where a war's strike cratered it after.)
                        if (g.StampsAt(x, z).Any(k => g.Stamps[k].Shape == StampShape.Bowl && g.Stamps[k].Weight(x, z) > 0f)) continue;
                        float off = MathF.Abs(g.SurfaceHeight(x, z) - place.PadY);
                        if (off > worstOff) (worstOff, offAt) = (off, $"{x:F0},{z:F0} ({string.Join(", ", g.StampsAt(x, z).Select(k => g.Stamps[k]).Where(t => t.Weight(x, z) > 0).Select(t => $"{t.Name} {t.Shape}"))})");
                    }
                // The grading alone (the world's road to the gate has banks of its own).
                var graded = new PlanetTerrainSource(w.Map, place.Parts.SelectMany(p => p.Stamps).Distinct().ToList());
                var land = new PlanetTerrainSource(w.Map, bare: true);
                float reach = place.Stamp.Blend + 20f;
                for (int a = 0; a < 96; a++)
                {
                    // Straight out from every side, 24 lines a side, from just past its apron.
                    double t = (a % 24) / 23.0;
                    var (ux, uz, ex, ez) = (a / 24) switch
                    {
                        0 => (0.0, -1.0, fb.X0 + fb.W * t, fb.Z0 - 4.0), 1 => (0.0, 1.0, fb.X0 + fb.W * t, fb.Z1 + 4.0),
                        2 => (-1.0, 0.0, fb.X0 - 4.0, fb.Z0 + fb.D * t), _ => (1.0, 0.0, fb.X1 + 4.0, fb.Z0 + fb.D * t),
                    };
                    (ex, ez) = (place.X + ex, place.Z + ez);
                    // (Measured against the land's own fall there, banks and all: a canyon or a river past it is the land's, not the grading's.)
                    float last = graded.SurfaceHeight(Mathx.WrapX(ex, W), ez), lastNatural = land.SurfaceHeight(Mathx.WrapX(ex, W), ez);
                    for (float d = 4f; d <= reach; d += 4f)
                    {
                        double px = Mathx.WrapX(ex + ux * d, W), pz = ez + uz * d;
                        if (pz < 320 || pz > w.Map.HeightMeters - 320 || px < 320 || px > W - 320) break; // (a seam's ghost band is the seam's)
                        float h = graded.SurfaceHeight(px, pz), n = land.SurfaceHeight(px, pz);
                        float over = MathF.Abs(h - last) / 4f - MathF.Abs(n - lastNatural) / 4f;
                        if (over > worstGrade) (worstGrade, worstAt) = (over, $"{px:F0},{pz:F0} {d:F0} m out, in {string.Join(", ", graded.StampsAt(px, pz).Select(k => graded.Stamps[k]).Where(s => s.Weight(px, pz) > 0).Select(s => s.Name))}");
                        (last, lastNatural) = (h, n);
                    }
                }
                // Built as the builder builds them, one by one on a worker.
                var clock = Stopwatch.StartNew();
                await Task.Run(() => { foreach (PoiSite p in place.Parts) p.Build(); });
                builder.Add(clock.Elapsed.TotalMilliseconds);
                var ground = place.Grounds(0f).ToList();
                var owner = new Dictionary<(int, int, int), PoiSite>();
                var pieces = PlaceTypes.Pieces(place.Sketch, place.Turn);
                foreach (PoiSite p in place.Parts)
                {
                    PoiInstance inst = p.Built;
                    if (inst == null) { bad.Add($"{p.Name}: not built"); continue; }
                    // (Measured and walked as planned: a ruin's state may have brought its roof and its ladders down since.)
                    var cells = inst.Layout.Blocks.Blocks().Where(b => b.Cell.Y >= 0 && BlockInfo.Collides(b.Block.Type) && b.Block.Role is not (Role.Debris or Role.Prop or Role.Growth)).Select(b => (X: p.Origin.X + b.Cell.X, Y: b.Cell.Y, Z: p.Origin.Z + b.Cell.Z)).ToList();
                    if (cells.Count == 0) continue;
                    int top = cells.Max(c => c.Y) + 1;
                    int sx = cells.Max(c => c.X) - cells.Min(c => c.X) + 1, sz = cells.Max(c => c.Z) - cells.Min(c => c.Z) + 1;
                    TypePiece piece = pieces[place.Parts.IndexOf(p)];
                    string kind = piece.Plan.Parts[0].Arg("what");
                    // Walked as a body walks it: from the way in to the apron through the terminal, onto a hangar's floor, up the tower to its cab.
                    string goal = kind switch { "terminal" => "gate stand", "hangar" => "hangar floor", "tower" or "hub" => "control cab", "authority" => "flight operations", _ => null };
                    if (goal != null && inst.Layout.Modules.FirstOrDefault(md => md.Purpose == goal || kind == "terminal" && md.Purpose == "stand") is { } target)
                    {
                        var reachable = new NavGrid(inst.Layout.Blocks, inst.Layout.Occupied, inst.Layout.Extras.Lifts, inst.Layout.Extras.InSpace).Reachable(inst.Layout.EntranceCell);
                        walks++;
                        if (target.Cells.Any(reachable.Contains)) walked++;
                        else bad.Add($"{kind}: no way from its way in to its {goal}");
                    }
                    // A ship's hall: wider than its craft (a hub's freight hall a Small-class one) and 12 m high at least.
                    if (kind == "hangar" && place.Sketch.Type.Plan != "airport" && piece.Item.Part.Id != "airhangar")
                    {
                        float craft = place.Sketch.Type.Plan == "hub" ? 30f : place.Sketch.Type.Craft;
                        if (Math.Max(sx, sz) < craft || top < 12) bad.Add($"{place.Sketch.Type.Id} {piece.Item.Part.Id} {sx} x {sz} m, {top} m high, for {craft:F0} m craft");
                    }
                    if (place.Sketch.Type.Id == "airport")
                    {
                        int along = Math.Max(sx, sz);
                        if (kind == "terminal" && !(along is >= 60 and <= 112 && top is >= 12 and <= 22)) bad.Add($"terminal {sx} x {sz} m, {top} m high");
                        if (kind == "tower" && top is < 18 or > 36) bad.Add($"tower {top} m high");
                        if (piece.Item.Part.Id == "hangar" && !(Math.Min(sx, sz) >= 30 && top >= 16)) bad.Add($"hangar {sx} x {sz} m, {top} m high");
                        if (piece.Item.Part.Id == "gahangar" && !(Math.Min(sx, sz) >= 16 && top >= 8)) bad.Add($"GA hangar {sx} x {sz} m, {top} m high");
                    }
                    foreach (var c in cells)
                    {
                        if (owner.TryGetValue(c, out PoiSite o) && o != p) shared++;
                        owner[c] = p;
                        if (kind is "fence" or "lights" or "pad" or "siding" || c.Y > 2) continue;
                        if (ground.FirstOrDefault(q => Math.Abs(Mathx.WrapDelta(c.X + 0.5 - q.X, W) * q.UX + (c.Z + 0.5 - q.Z) * q.UZ) < q.HalfU - 1
                                         && Math.Abs(-Mathx.WrapDelta(c.X + 0.5 - q.X, W) * q.UZ + (c.Z + 0.5 - q.Z) * q.UX) < q.HalfV - 1) is { } on)
                        {
                            onGround++;
                            if (firstOn == "") firstOn = $" (first: {kind} at {c}, its stamp {p.Stamp.MinX}..{p.Stamp.MaxX} x {p.Stamp.MinZ}..{p.Stamp.MaxZ}, on the {on.Cover} {on.Pattern} layer {on.Layer} patch at {on.X:F0},{on.Z:F0} half {on.HalfU:F0} x {on.HalfV:F0})";
                        }
                    }
                }
                // The laid ground at its real sizes.
                var runway = ground.Where(q => q.Pattern == GroundPattern.Runway).MaxBy(q => q.Layer);
                if (place.Sketch.Type.Id == "airport" && runway != null && !(runway.HalfU * 2 is >= 400 and <= 601 && runway.HalfV * 2 is >= 29 and <= 31))
                    bad.Add($"runway {runway.HalfU * 2:F0} x {runway.HalfV * 2:F0} m");
                // The runways' junction on the ground, along the second runway's centre line through the main's laid width: one
                // level (no step), runway all the way (no shoulder or grass across it: no gap), and the main's own markings on
                // top at the crossing itself (unbroken through it).
                var second = ground.FirstOrDefault(q => q.Pattern == GroundPattern.Runway && q != runway);
                if (runway != null && second != null)
                {
                    junctions++;
                    GroundPatch Top(double x, double z) => ground.Where(q => Math.Abs(Mathx.WrapDelta(x - q.X, W) * q.UX + (z - q.Z) * q.UZ) < q.HalfU && Math.Abs(-Mathx.WrapDelta(x - q.X, W) * q.UZ + (z - q.Z) * q.UX) < q.HalfV).MaxBy(q => q.Layer);
                    float lo = float.MaxValue, hi = float.MinValue;
                    int gaps = 0;
                    double t = ((runway.X - second.X) * runway.UZ - (runway.Z - second.Z) * runway.UX) / (second.UX * runway.UZ - second.UZ * runway.UX);
                    for (double d = Math.Max(-30, -second.HalfU - t + 0.5); d <= Math.Min(30, second.HalfU - t - 0.5); d += 1)
                    {
                        double x = second.X + second.UX * (t + d), z = second.Z + second.UZ * (t + d);
                        float h = g.SurfaceHeight(Mathx.WrapX(x, W), z);
                        (lo, hi) = (MathF.Min(lo, h), MathF.Max(hi, h));
                        if (Top(x, z)?.Pattern != GroundPattern.Runway) gaps++;
                    }
                    bool marked = Top(second.X + second.UX * t, second.Z + second.UZ * t) == runway;
                    if (hi - lo > 0.1f || gaps > 0 || !marked) bad.Add($"junction: {hi - lo:F2} m of step, {gaps} m of something else across the second runway, the main's markings {(marked ? "on top" : "under")} at the crossing");
                    else joined++;
                }
            }
        }
        finally { PlaceTypes.Always.Remove("crosswind"); }
        foreach (string n in notes) GD.Print($"      {n}");
        foreach (string b in bad.Distinct().Take(8)) GD.Print($"      {b}");
        Check(sited == worlds, $"a {family} sited on {sited} of {worlds} fresh worlds, as asked ({rolled} rolled)");
        Check(loadLayouts == 0, $"its share of a new world's load is no layouts: {loadLayouts} made while the worlds loaded");
        Check(roads == sited, $"the world's road comes to its gate on {roads} of {sited}");
        Check(worstOff < 1.01f && worstGrade < 0.35f, $"graded: the ground across it within {worstOff:F2} m of its level{(worstOff >= 1.01f ? $" (at {offAt})" : "")}, the run out to the land at most {worstGrade:P0} steeper than the land's own ({worstAt})");
        if (junctions > 0) Check(joined == junctions, $"runways joined: on {joined} of {junctions} airports with two, the second laid and level all through the main's laid width (no gap, no step) and the main's markings unbroken over the crossing");
        Check(walks > 0 && walked == walks, $"walked: from the landside way in through the terminal to the apron, onto each hangar's floor, up each tower to its cab: {walked} of {walks}");
        Check(bad.Count == 0 && shared == 0 && onGround == 0, $"built on its world at real sizes ({bad.Count} out), {shared} cells of one part in another, {onGround} built on its laid ground{firstOn}; the builder spent {(builder.Count > 0 ? builder.Average() : 0):F0} ms on all of an airfield's parts (worst {(builder.Count > 0 ? builder.Max() : 0):F0})");
    }
}
