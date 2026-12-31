using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Surface;
using Wildlife;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A streamed solid whose build faults (T1.11, ARCHITECTURE.md 8 and 10): on a fresh world the builds of the roads' tiles round a ruin
/// the sleeper is set down by, and then of the far chunks round a fresh spot, are made to fault for a while (the world's SolidQueue.FaultBuild, a
/// planted fault: heard, not failed). Each fault is reported once and the solid passed over on its tick and asked for again; nothing
/// else waits behind it; nothing is ever half live (every live column and tile is one body in the space, a column held back whole
/// while a far chunk it reads can't be known); and once the faults stop, everything round the sleeper goes live. And what is asked for
/// round places left again at once leaves the line with them (T4.10): the last place's ground waits for no other's, nor is any other's kept.
///
/// Run: .\tools\test.ps1 -Scene res://tests/SolidFaultTest.tscn
/// </summary>
public partial class SolidFaultTest : Node
{
    const int WatchdogMinutes = 15;

    const string Injected = "injected build fault";

    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;

    public override void _Ready()
    {
        Backstop.Limit(WatchdogMinutes);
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
        if (_game?.Zone?.Streamer != null) _game.Zone.Streamer.Arrivals.FaultBuild = null;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        Plant(Injected);
        _game = new Game.Game { Interactive = false, World = WorldChoice.Tested, SkipIntro = true };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"world: {_game.World}");
        SurfaceZone zone = _game.Zone;
        TerrainStreamer streamer = zone.Streamer;
        // What else of the streamer's is a static body (none today), counted once, so only the columns are told apart.
        int Bodies() => streamer.GetChildren().Count(n => n is StaticBody3D);
        int otherBodies = Bodies() - streamer.LiveColumnCount;
        int TileBodies() => zone.Infra.GetChildren().Count(n => n is StaticBody3D b && b.Name.ToString().StartsWith("Infra solid"));

        // ---- The roads' tiles round a ruin fault: each passed over, reported, asked for again, and live after ----
        Vector3 at = _game.Survivor.WorldFeet;
        var planet = zone.Planet;
        var ruins = (planet.Infra?.Ruins ?? new()).Select(r => planet.NearestCopy(new Vector3((float)r.Center.X, 0f, (float)r.Center.Z), at))
            .Where(c => new Vector2(c.X - at.X, c.Z - at.Z).Length() > 1200f).OrderBy(c => new Vector2(c.X - at.X, c.Z - at.Z).Length()).ToList();
        if (ruins.Count == 0) GD.Print("SKIP  the roads' tiles' faults: this world has no ruin over 1.2 km off");
        else
        {
            var tileFaults = new List<string>();
            foreach (int x in Faulting(zone, "infra tile", 300, ruins[0] + new Vector3(20f, 0f, 0f), streamer, tileFaults)) yield return x;
            int heard = Planted.Count(l => l.Contains("infra tile"));
            Check(tileFaults.Count > 0 && heard == tileFaults.Count,
                $"the roads' tiles' builds made to fault round a ruin are each reported once, not thrown ({tileFaults.Count} faulted, among them {string.Join(", ", tileFaults.Take(3))}; {heard} heard)");
            var live = zone.Infra.LiveSolids().Select(s => s.What).ToList();
            var back = tileFaults.Where(f => live.Any(l => l.StartsWith(f.Replace("infra tile", "infra") + " ("))).ToList();
            Check(tileFaults.Count > 0 && back.Count == tileFaults.Count && TileBodies() == zone.Infra.LiveTileCount,
                $"a tile whose build faulted is asked for again and goes live once the faults stop, nothing of it ever half live ({back.Count} of {tileFaults.Count} back{(back.Count < tileFaults.Count ? ", not " + string.Join(", ", tileFaults.Except(back).Take(4)) : "")}; {zone.Infra.LiveTileCount} tiles live, {TileBodies()} bodies)");
        }

        // ---- The far chunks round a fresh spot fault: the columns that read them wait, whole ----
        Vector3 spot = _game.Survivor.WorldFeet + new Vector3(700f, 0f, 0f);
        var farFaults = new List<string>();
        foreach (int x in Faulting(zone, "far chunk", 120, spot, streamer, farFaults)) yield return x;
        int farHeard = Planted.Count(l => l.Contains("far chunk"));
        Check(farFaults.Count > 0 && farHeard == farFaults.Count,
            $"far chunks' builds made to fault round a fresh spot are each reported once, not thrown ({farFaults.Count} faulted, among them {string.Join(", ", farFaults.Take(3))}; {farHeard} heard)");
        Check(Bodies() - otherBodies == streamer.LiveColumnCount,
            $"a far chunk that can't be known leaves no column half live: every live column is one body in the space ({streamer.LiveColumnCount} live, {Bodies() - otherBodies} bodies)");
        at = _game.Survivor.WorldFeet;
        Check(streamer.CollisionAround(at, 1), $"once the far chunks' builds stop faulting, the ground round the sleeper goes live (at {at})");
        foreach (int x in Left(zone, streamer)) yield return x;
    }

    /// <summary>
    /// The sleeper set down at one spot, and then at a row of spots out of each other's reach, a few ticks each, the last of them the first
    /// one again, forgotten since: the line holds what that spot asks for and no more, and its ground is live as soon as it was the first time.
    /// </summary>
    IEnumerable<int> Left(SurfaceZone zone, TerrainStreamer streamer)
    {
        const int Places = 12, Stay = 4;
        const float Apart = 2500f;
        Vector3 from = _game.Survivor.WorldFeet + new Vector3(0f, 0f, Apart);
        int asked = 0, ticks = 0;
        void Set(int place)
        {
            Vector3 spot = from + new Vector3(0f, 0f, place * Apart);
            spot.Y = zone.Grounds.Natural(spot.X, spot.Z) + 0.2f;
            _game.Survivor.PlaceOutside(spot.ToNumerics());
        }
        IEnumerable<int> Live()
        {
            for (int i = 0; i < Stay; i++) yield return 0;
            asked = streamer.Arrivals.Pending;
            for (ticks = Stay; ticks < 3600 && !(streamer.CollisionAround(_game.Survivor.WorldFeet, 1) && streamer.Arrivals.Pending == 0); ticks++) yield return 0;
        }
        Set(0);
        foreach (int x in Live()) yield return x;
        var (askedOnce, ticksOnce) = (asked, ticks);
        for (int place = 1; place <= Places; place++)
        {
            Set(place);
            for (int i = 0; i < Stay; i++) yield return 0;
        }
        int held = streamer.Arrivals.Pending;
        Set(0);
        foreach (int x in Live()) yield return x;
        GD.Print($"  (one spot asks for {askedOnce} solids, all live {ticksOnce} ticks after; {held} in the line after {Places} spots of {Stay} ticks each; back at the first {asked}, all live {ticks} ticks after)");
        Check(askedOnce > 0 && asked <= askedOnce + 2, $"what was asked for round places left at once leaves the line with them ({asked} solids in it back at the first spot, {askedOnce} the first time there)");
        float under = 0f;
        for (int i = 0; i < 120; i++)
        {
            Vector3 feet = _game.Survivor.WorldFeet;
            under = Mathf.Max(under, zone.Grounds.Natural(feet.X, feet.Z) - feet.Y);
            yield return 0;
        }
        bool free = _game.Survivor.HeldAt == null;
        Check(ticks <= ticksOnce + 10 && free && under < 0.5f, $"the ground of the last of {Places + 1} spots comes as soon as if it were the only one, and the sleeper stands on it ({ticks} ticks, {ticksOnce} the first time there; {(free ? "let go" : "still held")}, {under:F2} m under it at the most in 2 s)");
    }

    /// <summary>
    /// The sleeper set down at a spot (held there, as any set-down is) while the builds of one kind of solid fault for some ticks; then
    /// the faults stop, and it waits (up to 15 s) for everything round the spot to come live.
    /// </summary>
    IEnumerable<int> Faulting(SurfaceZone zone, string kind, int ticks, Vector3 spot, TerrainStreamer streamer, List<string> list)
    {
        {
            long until = streamer.Arrivals.Tick + ticks;
            streamer.Arrivals.FaultBuild = item =>
            {
                string name = item.ToString();
                if (!name.StartsWith(kind) || streamer.Arrivals.Tick >= until) return false;
                if (!list.Contains(name)) list.Add(name);
                return true;
            };
            spot.Y = zone.Grounds.Natural(spot.X, spot.Z) + 0.2f;
            _game.Survivor.PlaceOutside(spot.ToNumerics());
            for (int i = 0; i < ticks; i++) yield return 0;
            streamer.Arrivals.FaultBuild = null;
            int waited = 0;
            for (; waited < 900 && !(streamer.CollisionAround(_game.Survivor.WorldFeet, 1) && streamer.Arrivals.Pending == 0); waited++) yield return 0;
            GD.Print($"  ({kind}s' builds faulted for {ticks} ticks; everything round the spot live {waited} ticks after)");
        }
    }
}
