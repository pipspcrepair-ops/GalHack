using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using PlanetSurface.Poi;
using CapitalHull = PoiGenerator.Gen.CapitalHull;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using Weather.Model;
using GalHack.Testing;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// What lives in a world joins it, moves between worlds and leaves it by one handle, its <c>Attach(world)</c> undone by the
/// handle's Detach (root-fix task T1.2; structure audit C-B1 to C-B3). After the game's own travel to the thruster moon
/// (<see cref="Harness.Travel"/>): a lightning strike on the moon reaches the handler of the ship that flew there, and the start
/// world's weather no longer reaches it; shots in flight on the moon stay on their line across the moon's frame shift; and a
/// freed hulk, at its crash site on the start world, on the moon's ground and in orbit, is gone from every list (its world's, its
/// site's record of its hulks, the wrecks' fades). Fresh worlds every run.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/AttachTest.tscn
/// </summary>
public partial class AttachTest : Node
{
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;

    public override void _Ready()
    {
        Backstop.Limit(14);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        WorldChoice world = WorldChoice.FromArgs(OS.GetCmdlineUserArgs(), WorldChoice.Fresh());
        GD.Print($"-- {world}, then to the thruster moon --");
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
        AddChild(_game);
        var drive = new Driver(_game);
        foreach (int x in drive.UntilPlaying(300)) yield return x;
        SurfaceZone start = _game.Zone;
        foreach (int x in drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = _game.Zone;
        if (!Check(moon != start && moon is not OrbitZone && moon.Planet != null, $"the harness reached the moon's ground ({moon.Name})")) yield break;
        Vector3 feet = _game.Survivor.WorldFeet;
        Vessel ship = moon.Vessels.Where(v => v.Flight != null && v.Structure.Core != null).OrderBy(v => v.Body.Position.ToGodot().DistanceTo(feet)).FirstOrDefault();
        if (!Check(ship != null, $"the ship that flew there stands on {moon.Name}")) yield break;

        Lightning(start, moon, ship);
        Shots(moon);
        foreach (int x in FreedOnGround(moon, drive)) yield return x;
        FreedInOrbit();
        foreach (int x in FreedHulks(start, drive)) yield return x;
    }

    /// <summary>The ship flown to the moon hears the moon's weather, and none of the start world's lists holds it.</summary>
    void Lightning(SurfaceZone start, SurfaceZone moon, Vessel ship)
    {
        ship.Power.ShieldsOn = false;
        GD.Print("  (setup: the ship's shields off, so a strike reaches its blocks)");
        int before = ship.Hits.Queued;
        moon.Weather.Raise(new WeatherEvent(WeatherEventKind.LightningStrike, 0, ship.Body.Position.ToGodot(), default, 1f, 4f));
        Check(ship.Hits.Queued > before, $"a lightning strike on {moon.Name} reaches the handler of the ship there ({ship.Hits.Queued - before} hit(s) queued)");
        var held = new List<string>();
        if (start.Weather.Hears(ship.Hits)) held.Add("weather events");
        if (start.Vessels.Contains(ship)) held.Add("vessels");
        if (start.VesselOf(ship.Body) != null) held.Add("vessel lookup");
        if (start.Physics.StuckFields.Contains(ship.Field)) held.Add("stuck fields");
        if (start.Weather.Bridge?.Tracks(ship.Body) == true) held.Add("weather forces");
        Check(held.Count == 0, $"none of the start world's lists holds the ship flown away ({(held.Count == 0 ? "none" : "still in its " + string.Join(", ", held))})");
        Check(moon.Weather.Hears(ship.Hits) && moon.Vessels.Contains(ship) && moon.VesselOf(ship.Body) == ship && moon.Physics.StuckFields.Contains(ship.Field) && ship.Zone == moon,
            $"the moon's lists hold it (weather events {moon.Weather.Hears(ship.Hits)}, vessels {moon.Vessels.Contains(ship)}, stuck fields {moon.Physics.StuckFields.Contains(ship.Field)}, its world {ship.Zone.Name})");
    }

    /// <summary>A round in flight high over the moon moves with everything else when the moon's frame shifts by a whole world.</summary>
    void Shots(SurfaceZone moon)
    {
        Slice.Arms.ArmsHost arms = _game.Arms;
        WeaponDef d = arms.Table.All.First(w => w.Delivery == Delivery.Bolt && w.Item != null);
        Vector3 feet = _game.Survivor.WorldFeet;
        Vector3 at = feet + new Vector3(0f, 600f, 0f); // high over everything: nothing there for it to meet
        int slot = arms.Pool.Spawn(d, 0, at.ToNumerics(), N.Vector3.UnitX * d.Speed, 0f);
        if (!Check(slot >= 0, "a round set flying over the moon")) return;
        N.Vector3 was = _game.Survivor.Body.Position;
        int wraps = moon.Wraps;
        // The sleeper over the moon map's east edge, past its slack: they go round it, alone, and the round they fired with them.
        _game.Survivor.Body.Position = was with { X = moon.Planet.Terrain.Width + 9f };
        N.Vector3 off = arms.Pool.Shots[slot].Pos - _game.Survivor.Body.Position;
        moon.Wrap();
        N.Vector3 now = arms.Pool.Shots[slot].Pos - _game.Survivor.Body.Position;
        Check(moon.Wraps == wraps + 1 && N.Vector3.Distance(now, off) < 0.01f,
            $"a round in flight on {moon.Name} stays on its line as the sleeper goes round the moon's map ({N.Vector3.Distance(now, off):F2} m off it, the map {moon.Planet.Terrain.Width} m across)");
        _game.Survivor.Body.Position = was;
        _game.Survivor.Binding.Teleport();
    }

    /// <summary>
    /// A crashed capital hulk set down at its site on the start world (left behind, parked), then every hulk piece set down there
    /// freed: neither the world's lists nor any site's record of its hulks holds one.
    /// </summary>
    IEnumerable<int> FreedHulks(SurfaceZone start, Driver drive)
    {
        var wanted = new Wanted("crashed capital hulk on the start world");
        PoiSite site = start.Planet.Pois.FirstOrDefault(s => s.Layout != null && CapitalHull.Of(s.Layout) != null);
        if (site == null)
        {
            wanted.Lacked(_game.World.ToString());
            yield break;
        }
        wanted.Have();
        List<Vessel> down = _game.Hulks.SetDown(site);
        if (!Check(down.Count > 0, $"the {site.Family.Name}'s hulk set down at its site ({down.Count} piece(s))")) yield break;
        foreach (int x in drive.Wait(3)) yield return x;
        List<Vessel> all = _game.Hulks.Down.Values.SelectMany(l => l).ToList();
        foreach (Vessel hulk in all) start.Remove(hulk);
        foreach (Vessel hulk in all) Gone(start, hulk, $"a freed hulk piece ({hulk.Name})");
        Check(_game.Hulks.Down.Values.All(l => l.Count == 0), $"every site's record of its hulks is empty once they are freed ({all.Count} freed)");
    }

    /// <summary>A small coreless wreck set down on the moon's ground as a hulk is, then freed: no list of the moon's holds it.</summary>
    IEnumerable<int> FreedOnGround(SurfaceZone moon, Driver drive)
    {
        var s = new Structure(moon.Data.Catalogue) { Name = "Freed hulk" };
        for (int x = 0; x < 3; x++) s.Set(new Int3(x, 0, 0), Building.Make(s, moon.Data.Catalogue.Type("steel")));
        s.DirtyChunks.Clear();
        Vector3 at = _game.Survivor.WorldFeet + new Vector3(12f, 0f, 12f);
        at.Y = moon.GroundAt(at.X, at.Z).Y + 0.5f;
        Vessel hulk = Vessel.SpawnGroundWreck(moon, s, at.ToNumerics(), N.Quaternion.Identity);
        foreach (int x in drive.Wait(3)) yield return x;
        Check(moon.Vessels.Contains(hulk) && moon.Weather.Hears(hulk.Hits), "a hulk set down on the moon joins its lists");
        moon.Remove(hulk);
        Gone(moon, hulk, $"a freed hulk on {moon.Name}");
    }

    /// <summary>A wreck adrift in an orbit the ship passed through, taken out as its last block going does: no list of the orbit's holds it.</summary>
    void FreedInOrbit()
    {
        var wanted = new Wanted("orbit with a wreck adrift");
        OrbitZone orbit = _game.Spaceflight.AllZones().OfType<OrbitZone>().FirstOrDefault(o => o.Wrecks.Any());
        if (orbit == null)
        {
            wanted.Lacked(_game.World.ToString());
            return;
        }
        wanted.Have();
        Vessel wreck = orbit.Wrecks.First();
        Check(_game.Spaceflight.Fades(wreck), "a wreck adrift has its fade kept, the ship having climbed through its orbit");
        orbit.Remove(wreck);
        Gone(orbit, wreck, $"a freed wreck in {orbit.Name}");
    }

    void Gone(SurfaceZone w, Vessel v, string what)
    {
        var held = new List<string>();
        if (w.Vessels.Contains(v)) held.Add("vessels");
        if (w.VesselOf(v.Body) != null) held.Add("vessel lookup");
        if (w.Physics.Bodies.Contains(v.Body)) held.Add("physics bodies");
        if (w.Host.BindingOf(v.Body) != null) held.Add("physics host");
        if (w.Physics.StuckFields.Contains(v.Field)) held.Add("stuck fields");
        if (w.Weather.Hears(v.Hits)) held.Add("weather events");
        if (w.Weather.Bridge?.Tracks(v.Body) == true) held.Add("weather forces");
        if (w is OrbitZone o && o.Wrecks.Contains(v)) held.Add("orbit's wrecks");
        if (_game.Spaceflight.Fades(v)) held.Add("wreck fades");
        if (_game.Hulks.Down.Values.Any(list => list.Contains(v))) held.Add("crash site's hulks");
        Check(held.Count == 0, $"{what} is gone from every list ({(held.Count == 0 ? "none holds it" : "still in its " + string.Join(", ", held))})");
    }
}
