using System;
using System.Diagnostics;
using System.Linq;
using GalHack.Stars;
using Godot;
using PlanetSurface.Skies;
using Planets.Gen;
using Slice.Game;
using Slice.Orbit;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The map levels' logic, no engine in play: marks appear when discovered and not before, a point
/// picked on the world map round-trips the wrap both ways, and the system and star listings hold
/// what they should.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ChartTest.tscn
/// </summary>
public partial class ChartTest : Node
{
    const double W = 16000, H = 8000;

    public override void _Ready()
    {
        var clock = Stopwatch.StartNew();
        try
        {
            Discovery();
            Wrap();
            Listings();
            Routes();
            GalaxyView();
            Profiles();
        }
        catch (Exception e) { Check(false, $"threw: {e}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        GalHack.Testing.Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Discovery()
    {
        var charts = new Charts();
        Anchor world = Anchor.Root(1).Child(AnchorKind.Star, Slot.Star).Child(AnchorKind.Planet, Slot.Inner, 3);
        WorldKey here = WorldKey.At(1, world, Layer.Surface), moon = WorldKey.At(1, world.Child(AnchorKind.Moon, Slot.Moon), Layer.Surface);
        var places = new[] { ("ruin", "Ruined Mill", 1000.0, 1000.0), ("seam", "Seam Camp", 15900.0, 7900.0) };
        charts.LookAround(here, places, 3000, 3000, W, H);
        Check(!charts.Marks.Any(), "from far off, no place is on the chart");
        charts.LookAround(here, places, 1100, 1200, W, H);
        Check(charts.OfKind("place", here).Count() == 1 && charts.Marks.First().Label == "Ruined Mill", "going near one puts it on the chart, and only that one");
        charts.LookAround(here, places, 100, 50, W, H);
        Check(charts.OfKind("place", here).Count() == 2, "and a place just across the torus's corner counts as near: distance wraps both ways");
        Check(!charts.Find(here, "ruin", "Ruined Mill", 1000, 1000, "place"), "a place is only found once");
        Check(charts.Find(here, "iron-1", "iron", 400, 400, "deposit") && charts.OfKind("deposit", here).Count() == 1, "a deposit the compass found is marked");
        ChartMark m = charts.Mark(here, 5000, 2000, 1);
        Check(charts.OfKind("mark", here).Single() == m && m.Label == "MARK 1", "your own mark stands on the chart");
        ChartMark there = charts.Mark(moon, 5000, 2000, 2);
        Check(charts.On(moon).SequenceEqual(new[] { there }) && !charts.On(here).Contains(there) && charts.OfKind("mark", here).SequenceEqual(new[] { m }),
            "a mark made on another world is on that world's chart only, the same spot on this one unmarked");
        Check(charts.Unmark(there) && !charts.On(moon).Any() && charts.OfKind("mark", here).SequenceEqual(new[] { m }), "taking it down there leaves this world's mark");
        Check(!charts.SeeWreck(7, "w1", "Freighter", 9000, 0.4f, 1f, "wreck", "world") && charts.WreckCount == 0, "a wreck out of sight isn't known");
        Check(charts.SeeWreck(7, "w1", "Freighter", 2000, 0.4f, 1f, "wreck", "world") && charts.WrecksAt(7).Count == 1 && charts.WrecksAt(3).Count == 0, "in sight it comes onto the system map of its own star");
        Check(!charts.SeeWreck(7, "w1", "Freighter", 100, 0.4f, 1f, "wreck", "world") && charts.WreckCount == 1, "once");
        Check(charts.SeeWreck(3, "w1", "Freighter", 100, 0.4f, 1f, "wreck", "world") && charts.WrecksAt(3).Count == 1 && charts.WrecksAt(7).Count == 1, "the same id at another star is another wreck");
    }

    void Wrap()
    {
        var view = new WorldMapView(W, H, 10);
        var rng = new Random(11);
        double worst = 0;
        for (int i = 0; i < 300; i++)
        {
            view.CentreX = rng.NextDouble() * W;
            view.CentreZ = rng.NextDouble() * H;
            double x = rng.NextDouble() * W, z = rng.NextDouble() * H;
            var (px, py) = view.ToView(x, z);
            var (bx, bz) = view.FromView(px, py);
            double dx = Math.Abs(bx - x), dz = Math.Abs(bz - z);
            dx = Math.Min(dx, W - dx);
            dz = Math.Min(dz, H - dz);
            worst = Math.Max(worst, Math.Max(dx, dz));
        }
        Check(worst < 1e-6, $"a point picked anywhere on the world map comes back to itself through the wrap (worst {worst:E1} m)");
        view.PanelHeight = 400;
        view.CentreX = W - 10;
        view.CentreZ = H / 2;
        var (sx, sy) = view.ToView(10, H / 2);
        Check(Math.Abs(sx - 2) < 1e-6 && Math.Abs(sy) < 1e-6, $"a point just across the east-west seam shows just across it ({sx:F1}) px");
        view.Drag(-400, -3000);
        Check(Math.Abs(view.CentreX - ((W - 10 + 4000) % W)) < 1e-6 && Math.Abs(view.CentreZ - (H - 2000)) < 1e-6, $"dragging east-west wraps but north-south stops at the pole ({view.CentreX:F0}, {view.CentreZ:F0})");
        view.Drag(0, 9000);
        Check(Math.Abs(view.CentreZ - 2000) < 1e-6, "and at the other pole");
        view.MetresPerPixel = H / 100;
        view.Settle();
        Check(Math.Abs(view.CentreZ - H / 2) < 1e-6, "a map shorter than the panel sits with the equator across the middle");
        view.MetresPerPixel = 10;
        double wide = view.MetresPerPixel;
        view.Zoom(-3);
        Check(view.MetresPerPixel < wide, "the wheel zooms in");
        view.Zoom(100);
        Check(view.MetresPerPixel == wide, "and out no further than the whole map");
        view.Zoom(-100);
        Check(view.MetresPerPixel == WorldMapView.Closest, "and in no closer than its closest");
    }

    /// <summary>The galaxy view zooms out to the whole disc and slides along its plane, whatever the turn.</summary>
    void GalaxyView()
    {
        var view = new GalaxyMapView { Focus = System.Numerics.Vector3.Zero, Distance = 96, Yaw = 0.9, Pitch = 0.6 };
        view.Zoom(100);
        Check(view.Distance == GalaxyMapView.Widest && GalaxyMapView.Widest >= 3 * Galaxy.DiscRadius, "the wheel zooms all the way out to the whole galaxy");
        view.Slide(100, 0, 900);
        Check(Math.Abs(view.Focus.Y) < 1e-6 && view.Focus.Length() > 1f, "middle drag slides along the galaxy's plane");
        view.Slide(100000, 0, 900);
        Check(new System.Numerics.Vector2(view.Focus.X, view.Focus.Z).Length() <= 561f, "and stays over the galaxy");
    }

    /// <summary>Any star's summary: built on demand from its own seed, cached, with bodies.</summary>
    void Profiles()
    {
        var rng = Rolls.Of(nameof(Profiles));
        Galaxy galaxy = Galaxy.Make((ulong)rng.NextInt64());
        var profile = new StarProfile(galaxy);
        int withBodies = 0;
        for (int i = 0; i < 12; i++)
        {
            int id = rng.Next(galaxy.Stars.Length);
            var system = profile.System(id);
            if (system != null && system.Bodies.Count > 2 && profile.Lines(id).Length > 1) withBodies++;
            Check(ReferenceEquals(profile.System(id), system) && ReferenceEquals(profile.Lines(id), profile.Lines(id)), "a star's summary is built once and kept");
        }
        Check(withBodies >= 10, $"stars anywhere in the catalogue have a system to read ({withBodies} of 12)");
    }

    /// <summary>The route planner: a route uses only legal jumps, and no shorter chain of lanes exists.</summary>
    void Routes()
    {
        var rng = Rolls.Of(nameof(Routes));
        Galaxy galaxy = Galaxy.Make((ulong)rng.NextInt64());
        float range = Lanes.Range;
        int checkedRoutes = 0, bad = 0, notShortest = 0, longest = 0;
        for (int t = 0; t < 12; t++)
        {
            int from = rng.Next(galaxy.Stars.Length);
            var near = galaxy.Within(galaxy.Stars[from].Position, range * 3.5f);
            if (near.Count < 4) continue;
            int to = near[rng.Next(near.Count)];
            var route = Lanes.Route(galaxy, from, to, range);
            if (route == null) continue;
            checkedRoutes++;
            longest = Math.Max(longest, route.Count - 1);
            bool legal = route[0] == from && route[^1] == to;
            for (int i = 1; i < route.Count; i++) legal &= System.Numerics.Vector3.Distance(galaxy.Stars[route[i - 1]].Position, galaxy.Stars[route[i]].Position) <= range;
            if (!legal) bad++;
            // Every star on a shortest chain lies within its length of the start: an independent search over just those.
            float total = Lanes.Length(galaxy, route);
            var pool = galaxy.Within(galaxy.Stars[from].Position, total + 0.01f);
            pool.Add(from);
            pool = pool.Distinct().ToList();
            var d = pool.ToDictionary(id => id, _ => float.MaxValue);
            d[from] = 0;
            var left = new System.Collections.Generic.HashSet<int>(pool);
            while (left.Count > 0)
            {
                int u = left.OrderBy(id => d[id]).First();
                left.Remove(u);
                if (d[u] == float.MaxValue) break;
                foreach (int v in left)
                {
                    float w = System.Numerics.Vector3.Distance(galaxy.Stars[u].Position, galaxy.Stars[v].Position);
                    if (w <= range && d[u] + w < d[v]) d[v] = d[u] + w;
                }
            }
            if (!d.TryGetValue(to, out float best) || total > best + 0.01f) notShortest++;
        }
        Check(checkedRoutes >= 3, $"the planner found routes to check ({checkedRoutes}, up to {longest} jumps)");
        Check(bad == 0, "every route runs between its two stars by legal jumps only");
        Check(notShortest == 0, "and none is beaten by another chain of lanes: it is the shortest");
    }

    static bool Listable(PlanetSurface.World.StartPlace place)
    {
        var bodies = Charts.Bodies(place.System, 3.25);
        return bodies.Count(b => b.Kind is "planet" or "giant" or "world" or "moon") >= 8 && bodies.Any(b => b.Kind == "belt")
            && Charts.Stars(place.Galaxy, SkyView.From(place.Galaxy, place.Star), place.Star).Count >= 2;
    }

    void Listings()
    {
        // (no start is made to have a big system, a belt and a neighbour: a start with all three, else the set-up miss, failed by name)
        if (WorldChoice.Tested.Having("system of 8+ bodies with a belt and a star within a jump", Listable).FirstOrDefault() is not { } world) return;
        PlanetSurface.World.StartPlace start = world.Place();
        StarSystem system = start.System;
        var bodies = Charts.Bodies(system, 3.25);
        Check(bodies[0].Kind == "star" && bodies.Count(b => b.Kind == "world") == 1 && bodies.Count(b => b.Kind is "planet" or "giant" or "world" or "moon") >= 8 && bodies.Any(b => b.Kind == "belt"),
            $"the system map lists the star, the world and the rest of its system: {string.Join(", ", bodies.Select(b => b.Label))}");
        Check(bodies.Single(b => b.Kind == "world").Label == Charts.Tidy(system.Home.Name), $"the system map names the orbit world by its own name, as every view of it does: {bodies.Single(b => b.Kind == "world").Label}");
        var later = Charts.Bodies(system, 13.25);
        Check(bodies.Zip(later).Any(p => p.First.Bearing != p.Second.Bearing), "the system map reads the moment: its worlds move on along their orbits");
        // The stars are the galaxy's own: GalaxyTest holds the map to the sky.
        Galaxy galaxy = start.Galaxy;
        int home = start.Star;
        SkyView view = SkyView.From(galaxy, home);
        var one = Charts.Stars(galaxy, view, home);
        Check(one.Select(s => s.Id).SequenceEqual(Charts.Stars(galaxy, view, home).Select(s => s.Id)), "the star map is the same every time for a world");
        Check(one.Count(s => s.Home) == 1 && one.Count >= 2 && one.Where(s => !s.Home).All(s => s.Light is > 0f and <= 30f),
            $"home and {one.Count - 1} neighbours, each within a jump (30 LY)");
        var charts = new Charts();
        charts.Visited.Add(Anchor.Root(galaxy, home).Key);
        Check(charts.Charted(galaxy, one[1].Id) && !charts.Charted(galaxy, 0), "the neighbours are charted; the far core isn't");
    }

}
