using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Phase 2 played through, headless, by the game's own controls: the sleeper builds the Skiff,
/// flies it straight up out of the atmosphere into orbit, flies to a derelict, steps out and
/// floats across, forces its dead hull door, goes in (dark, no gravity), takes what is in its hold,
/// salvages a block, claims it with a core on the way out, floats back to the Skiff, flies over
/// a chosen point on the globe, turns to a chosen heading, descends through the crossing there, and
/// is set down on its gear (the harness's shortcut: the landing is LandingTest's). Every tick
/// it checks that the sleeper and the Skiff are in exactly one zone; it checks the crossings'
/// mapping (the map point under you and your heading), the ledger, that everything on the surface
/// waited exactly as it was left, and the frame cost in orbit.
///
/// Setting up is the one shortcut, printed when it happens: the Skiff's parts and the core
/// are handed over and the tech tree opened (the real-player test earns all of that). From there
/// on, only the game's inputs: no teleports, no grants.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/OrbitTest.tscn
/// </summary>
public partial class OrbitTest : Node
{
    const int WatchdogMinutes = 14;
    Game.Game _game;
    Driver _drive;
    Pilot _pilot;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Vessel _skiff;
    int _zoneViolations;
    string _firstViolation;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100; // checks after the game has stepped
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        // Set-up: the sleeper's health kept full on the ground, where they build the Skiff by hand for minutes, in a blizzard too: this is about the flight.
        if (_game is { InOrbit: false, Suit: { Dead: false } suit }) suit.Vitals.Health = suit.Sim.Data.Vitals.Health.Max;
        bool more;
        try
        {
            more = _run.MoveNext();
            if (_game?.Survivor != null && DisplayServer.GetName() != "headless") _game.ThirdPerson = _game.Survivor.Seated != null; // piloting in a window: the chase view, as the owner flies (owner, 24 Nov)
            if (more)
            {
                WatchZones();
                WatchSkyClouds();
                WatchCloudHandOver();
            }
        }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    int _skyBandTicks, _cloudsOver;
    string _firstCloudsOver;

    /// <summary>
    /// In the band, above the clouds' tops (their base and thickness, as the surface's sky has them): the sky marches its clouds from
    /// the eye's true height, so none is drawn over you (the owner, 23 Nov: clouds overhead at 1,179 m, coming down to a world).
    /// </summary>
    void WatchSkyClouds()
    {
        if (_game?.InOrbit != true || _game.Spaceflight.Band >= 1f || _game.Spaceflight.Here is not { } here) return;
        if (_game.Spaceflight.Below?.Sky?.Environment?.Sky?.SkyMaterial is not ShaderMaterial sky) return;
        Vector3 eye = _game.Camera.GlobalPosition;
        float height = here.Height(eye), top = (float)sky.GetShaderParameter("cloud_base") + (float)sky.GetShaderParameter("cloud_thick");
        if (height < top + 1f) return;
        _skyBandTicks++;
        float seenFrom = eye.Y + (float)sky.GetShaderParameter("eye_lift");
        if (seenFrom >= top) return;
        _cloudsOver++;
        _firstCloudsOver ??= $"at {height:F0} m the clouds were seen from {seenFrom:F0} m, their tops at {top:F0} m";
    }


    /// <summary>
    /// Every tick: the sleeper and the Skiff are each registered in exactly one zone's world, the
    /// zone the game says they are in, and the sleeper's body node is under that zone (or in a
    /// cabin inside it). Never in both, never in neither.
    /// </summary>
    void WatchZones()
    {
        if (_game?.Survivor == null) return;
        WatchSky();
        SurfaceZone surface = _game.Surface, orbit = _game.Orbit;
        void Look(Body b, SurfaceZone said, string what)
        {
            int n = Handover.WorldsHolding(b, surface, orbit);
            bool ok = n == 1 && said.Physics.Bodies.Contains(b) && said.IsInsideTree() && said == _game.Zone;
            if (ok) return;
            _zoneViolations++;
            _firstViolation ??= $"{what}: in {n} worlds at {_clock.Elapsed.TotalSeconds:F1} s";
        }
        Look(_game.Survivor.Body, _game.Survivor.Zone, "the sleeper");
        if (_skiff != null && (_game.Survivor.Seated == _skiff || _skiff.Zone == _game.Zone)) Look(_skiff.Body, _skiff.Zone, "the Skiff");
        Node n = _game.Survivor.Node;
        while (n != null && n is not SurfaceZone) n = n.GetParent();
        if (n != _game.Zone)
        {
            _zoneViolations++;
            _firstViolation ??= $"the sleeper's node is under {n?.Name ?? "nothing"}, not the zone they are in, at {_clock.Elapsed.TotalSeconds:F1} s";
        }
    }

    /// <summary>
    /// This scenario boards a derelict hull with a door (rooms, hold): a ship's, or a station's, and a system may hold none
    /// among its fields and pods (a pick of its weighted sites, none promised). So a run takes the first of its world and the worlds of its kind rolled from it
    /// that has one (64 rolls); none fails below.
    /// </summary>
    internal static WorldChoice WorldWithAShip()
    {
        static bool HasAShip(WorldChoice w) => w.Place() is var start && Derelicts.Over(SurfaceZone.PoiCatalog.Library, OrbitRules.Shared, start.System, start.Body)
            .Any(p => p.Overhead && Boardable(p.Site));
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(64))
        {
            if (HasAShip(world)) return world;
            GD.Print($"  (no derelict hull to board in the system of {world}: on to another world of its kind)");
        }
        return WorldChoice.Tested;
    }

    /// <summary>A derelict hull with a door to float in by: a ship's or a station's (a field's fragments and pods are pieces).</summary>
    // (Not the broken stations: their rooms are a metre high and their tubes a metre square, laid out in 2 m cells, so nobody fits in.)
    internal static bool Boardable(PoiGenerator.Gen.SpaceSiteDef site) => site.Kind == "wreck";

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldWithAShip(), LedgerFolder = System.IO.Path.Combine(OS.GetUserDataDir(), "orbit-test-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        _pilot = new Pilot(_game, _drive);
        _game.Said += (text, _) => _said = text;
        foreach (int x in _drive.UntilPlaying()) yield return x;
        SurfaceZone zone = _game.Zone;
        GD.Print($"world: {_game.World}");

        foreach (int x in BuildSkiff()) yield return x;
        if (_skiff == null) yield break;
        foreach (int x in ClimbOut()) yield return x;
        if (!_game.InOrbit) yield break;
        if (_keep != null)
        {
            // The clouds' pictures: flight alone, seated at the controls in the chase view the whole way, up past 1,300 m and down again.
            foreach (int x in Descent()) yield return x;
            TheCloudsHandedOver();
            yield break;
        }
        foreach (int x in ToTheDerelict()) yield return x;
        if (_wreck != null)
        {
            foreach (int x in Boarding()) yield return x;
            foreach (int x in BackToTheSkiff()) yield return x;
        }
        foreach (int x in Descent()) yield return x;
        foreach (int x in Persistence()) yield return x;
        foreach (int x in Handovers()) yield return x;
        Check(_skyBandTicks > 0 && _cloudsOver == 0, $"over the cloud tops in the band, up and down, the sky's clouds are seen from the true height, none over you: {_cloudsOver} of {_skyBandTicks} ticks wrong{(_firstCloudsOver != null ? ": " + _firstCloudsOver : "")}");
        TheCloudsHandedOver();
        Check(_zoneViolations == 0, $"every tick the sleeper and the Skiff were in exactly one zone, the one the game says ({_zoneViolations} ticks wrong{(_firstViolation != null ? ": " + _firstViolation : "")})");
    }

    // ---- Setting up ----------------------------------------------------------------------------

    IEnumerable<int> BuildSkiff()
    {
        GD.Print("-- the Skiff, built by hand --");
        _game.Pack.Add("core", 1); // for claiming a wreck
        Vessel skiff = null;
        foreach (int x in _pilot.BuildSkiff(s => skiff = s)) yield return x;
        if (skiff == null)
        {
            Fail($"the blueprint projector set nothing down (the tool says: {_game.Builder.Verdict})");
            yield break;
        }
        var left = _game.Builder.Underway == skiff ? _game.Builder.Remaining
            .Select(r => $"{skiff.Structure.TypeOf(r.block).Id} at {r.cell} ({Building.Check(skiff.Structure, r.cell, r.block)}"
                + string.Concat(skiff.Structure.CellsOf(r.cell, r.block).Where(c => skiff.Structure.TryGetBlock(c, out _, out _))
                    .Select(c => skiff.Structure.TryGetBlock(c, out Int3 a, out Block b) ? $"; {c} holds {skiff.Structure.TypeOf(b).Id} at {a}" : ""))
                + ")").ToList() : new List<string>();
        // Not whole, nothing after it can be flown: it stops here, saying what wouldn't go on and why.
        if (!Check(skiff.Structure.Count == _game.StarterPlan.Count, $"the Skiff is built block by block: {skiff.Structure.Count} of {_game.StarterPlan.Count}"
                + (left.Count > 0 ? $" (left: {string.Join(", ", left)}; the tool last said '{_said}')" : ""))) yield break;
        _skiff = skiff;
    }

    // ---- Up ------------------------------------------------------------------------------------

    IEnumerable<int> ClimbOut()
    {
        GD.Print("-- straight up, out of the atmosphere --");
        Vessel v = _skiff;
        foreach (int x in _pilot.Board(v)) yield return x;
        Check(_game.Survivor.Seated == v, "F at the seat: at the Skiff's controls");
        HoldSkyForTheClimb();
        _left = _game.Worlds.Holders().ToList();
        float ceiling = _game.Surface.Physics.Zone.Ceiling;
        Vector3 start = v.Body.InParentPosition.ToGodot();
        double heading = GlobeMap.HeadingDegrees(v.Body.InParentRotation);
        _game.Controls.Hold(Key.Space);
        bool preloaded = false, sheetFromTheGround = true;
        int ticks = 0;
        float lastAir = 0f, airStep = 0f, highestFlying = 0f;
        Check(ceiling == 1060f, $"orbit starts at the cap on this world: {ceiling:F0} m (its highest ground {_game.Spaceflight.Highest:F0} m)");
        var watch = new ClimbStall(_game, v);
        while (!_game.InOrbit && ticks++ < 60 * 150)
        {
            watch.Tick();
            preloaded |= _game.Orbit != null && v.Body.InParentPosition.Y < ceiling;
            sheetFromTheGround &= _game.InOrbit || (_game.Orbit?.Ready == true && _game.Orbit.Globe.Visible && _game.Surface.SeaRim == _game.Surface.Streamer.HorizonRim);
            highestFlying = MathF.Max(highestFlying, v.Body.InParentPosition.Y);
            airStep = MathF.Max(airStep, MathF.Abs(_game.Spaceflight.AirGone - lastAir));
            lastAir = _game.Spaceflight.AirGone;
            yield return 0;
        }
        if (!_game.InOrbit) foreach (int x in watch.End()) yield return x;
        float airAtCrossing = lastAir;
        // The land is hidden a little a frame, the sheet before it the while: how long that takes is the land's size, so it is waited for, and the sheet asked for at every step.
        int hiding = 0;
        bool sheetBefore = true;
        for (int i = 0; i < 10 || _game.Spaceflight.GroundTurning && i < 600; i++)
        {
            airStep = MathF.Max(airStep, MathF.Abs(_game.Spaceflight.AirGone - lastAir));
            lastAir = _game.Spaceflight.AirGone;
            if (_game.Spaceflight.GroundTurning) hiding = i + 1;
            if (_game.Surface.Streamer.Visible || _game.Surface.Sea.Visible) sheetBefore &= _game.Orbit?.Globe is { Visible: true };
            yield return 0;
        }
        Check(highestFlying <= 1060f + 0.01f && _game.Spaceflight.HighestInAir <= 1060f + 0.01f,
            $"nothing flew over the cap in the atmosphere: {highestFlying:F2} m at the most before the crossing, 1,060 m the limit");
        Check(_game.Spaceflight.TicksHeldAtCap == 0, $"the orbit was ready before the ship got there: it waited {_game.Spaceflight.TicksHeldAtCap} ticks at the cap");
        Check(_game.InOrbit && !_game.Surface.Streamer.Visible && !_game.Surface.Sea.Visible, $"the land and the sea are gone from over the cap: the sheet is all the ground there is (hidden over {hiding} frames)");
        Check(sheetBefore, "and the sheet stands before what is left of them till they are");
        Check(airAtCrossing is > 0.05f and < 0.5f && airStep < 0.02f,
            $"the atmosphere fades with height alone, through the crossing with no step: {airAtCrossing:P0} gone at the crossing, at most {airStep:P1} a tick");
        _game.Controls.ReleaseAll();
        Check(_game.InOrbit, $"the climb crossed into orbit after {ticks / 60f:F0} s ({_game.Spaceflight.Crossings.Count} crossing)"
            + (_game.InOrbit ? "" : $"; the Skiff {v.Body.InParentPosition.Y - start.Y:F1} m up at {v.Body.InParentVelocity}, {v.Body.Mass / 1000f:F1} t, lift {v.Stats?.LiftMargin:F0} kN, "
                + $"can lift {v.Stats?.CanLiftOff}, frozen {v.Controller?.Frozen}, gear attached {v.Controller?.Gear?.Attached}, parked on {v.Body.DockedTo?.Kind.ToString() ?? "nothing"}, "
                + $"up {MathX.Up(v.Body.InParentRotation)}, seated {_game.Survivor.Seated == v}, asleep {v.Body.Asleep}, motion {v.Body.Motion}, on floor {v.Body.OnFloor}, "
                + $"in the zone's world {_game.Zone.Physics.Bodies.Contains(v.Body)}, said '{_said}'"));
        if (!_game.InOrbit) yield break;
        Check(preloaded, "orbit started loading below the atmosphere's top, before the crossing (the seam is hidden)");
        Check(sheetFromTheGround, "the far land stood behind the land all the way up, the sea ending with the land's own mesh: no ring of water past the land, and the sea never met the sky");
        Check(PlanetSurface.Terrain.TerrainStreamer.HorizonReach - 600f - 1200f >= 5800f, "the land's mesh thins away only where the sheet behind it is solid, however far off its centre you are");
        Crossing up = _game.Spaceflight.Crossings[0];
        OrbitZone orbit = _game.Orbit;
        GD.Print($"  crossed at map ({up.MapX:F0}, {up.MapZ:F0}) heading {up.HeadingDegrees:F1}°, in {up.Ms:F1} ms; orbit was made in {orbit.PrepareMs:F0} ms off the main thread");
        // Nothing about the Skiff changes at the crossing but the frame it is in: carried from the map's frame at the place under it to the globe's there.
        float upAfter = orbit.Home.Height(up.PositionAfter.ToGodot());
        Check(MathF.Abs(upAfter - up.PositionBefore.Y) < 0.01f && N.Vector3.Distance(N.Vector3.Transform(up.VelocityBefore, up.Frame), up.VelocityAfter) < 0.001f
              && MathF.Abs(up.VelocityAfter.Length() - up.VelocityBefore.Length()) < 0.001f,
            $"its height over the ground and its velocity carried across through the map's frame: {up.PositionBefore.Y:F2} m up before, {upAfter:F2} m after, {up.VelocityAfter.Length():F1} m/s");
        // And the globe agrees: the place under the Skiff there is the map point it left from.
        var (mx, mz) = orbit.Under(up.PositionAfter.ToGodot());
        double dx = Math.Abs(mx - up.MapX);
        dx = Math.Min(dx, orbit.Map.Width - dx);
        double off = Math.Sqrt(dx * dx + (mz - up.MapZ) * (mz - up.MapZ));
        Check(off < 2.0 && v.Zone == orbit && _game.Survivor.Seated == v,
            $"the globe has the Skiff over the map point it left from ({off:F2} m off), with the sleeper still in its seat");
        N.Quaternion inGlobe = N.Quaternion.Normalize(N.Quaternion.Conjugate(orbit.Turn) * up.RotationAfter);
        var (_, local) = orbit.Map.ToSurface(orbit.ToGlobe(up.PositionAfter), inGlobe);
        double after = GlobeMap.HeadingDegrees(local);
        Check(HeadingError(after, heading) < 1.0, $"its heading over the globe is the heading it climbed with: {after:F1}° (was {heading:F1}°; north stays north)");
        Check(up.Audit.Count == 0, $"the crossing lost and doubled nothing: the ledger's totals and zones match the game's ({string.Join("; ", up.Audit)})");
        // On disk the Skiff is in orbit and the sleeper in its cabin, under their worlds' keys: AnchorTest, after the same climb.
        // A zone is parked whole by one call (its world paused: OwnWorld.Park).
        Check(Driver.Parked(_game.Surface) && _game.Surface.Vessels.Contains(_game.Bunker.Ruin),
            "the surface waits, frozen, everything on it as it was left (the bunker among it)");
    }

    // ---- Out to a derelict -----------------------------------------------------------------------

    Vessel _wreck;
    Int3 _door;
    N.Vector3 _doorMiddle;
    /// <summary>The middle of its hull door's opening (it spans several cells).</summary>
    Vector3 Door => _wreck.ToWorld(_doorMiddle);
    Vector3 Outward => MathX.Rotate(_wreck.Body.InParentRotation, N.Vector3.UnitX * Math.Sign(_door.X)).ToGodot();
    Vector3 CellAt(int x, int y, int z) => _wreck.ToWorld(StructureBridge.CellCenter(_wreck.Structure, new Int3(x, y, z)));
    /// <summary>From the middle of the body to the eye: a suit floats at any tilt to a drifting hull, and only its middle fits a door's.</summary>
    Vector3 HalfUp => (_game.Survivor.WorldEye() - _game.Survivor.WorldFeet) * 0.5f;
    /// <summary>Where the eye goes to bring the middle of the body into a cell and the one over it (a person's height), or to the middle of the door there.</summary>
    Vector3 BodyAt(int x, int y, int z)
    {
        Structure s = _wreck.Structure;
        N.Vector3 middle = s.TryGetBlock(new Int3(x, y, z), out Int3 at, out Block b) && s.TypeOf(b).IsDoor ? StructureBridge.BlockCenter(s, at, b)
            : StructureBridge.CellCenter(s, new Int3(x, y, z)) + N.Vector3.UnitY * (s.Grid.CellSize * 0.5f);
        return _wreck.ToWorld(middle) + HalfUp;
    }
    /// <summary>Half a metre up the hull's own axis: the suit's eye over a door's middle, so the legs clear its sill.</summary>
    Vector3 Lift => MathX.Rotate(_wreck.Body.InParentRotation, N.Vector3.UnitY * 0.5f).ToGodot();

    static readonly Int3[] Sides = { new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1) };

    /// <summary>
    /// The shortest way from a cell inside the hull, through its empty cells and its doors (open or
    /// shut), to a cell beside a cargo box; and that box. Never back out by the hull door taken in.
    /// A cell of the way has room for a person: it and the one over it are both clear.
    /// </summary>
    (List<Int3> route, Int3 box) HoldRoute(Structure ship, Int3 from)
    {
        var (min, max) = ship.Bounds();
        bool Inside(Int3 c) => c.X >= min.X - 1 && c.X <= max.X + 1 && c.Y >= min.Y - 1 && c.Y <= max.Y + 1 && c.Z >= min.Z - 1 && c.Z <= max.Z + 1;
        bool Clear(Int3 c) => !ship.TryGetBlock(c, out Int3 at, out Block b) || at != _door && ship.TypeOf(b).IsDoor;
        bool Passable(Int3 c) => Clear(c) && Clear(new Int3(c.X, c.Y + 1, c.Z));
        var came = new Dictionary<Int3, Int3> { [from] = from };
        var queue = new Queue<Int3>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            Int3 c = queue.Dequeue();
            foreach (Int3 d in Sides)
            {
                var n = new Int3(c.X + d.X, c.Y + d.Y, c.Z + d.Z);
                if (ship.TryGet(n, out Block nb) && ship.TypeOf(nb).IsContainer && !ship.TypeOf(nb).IsDoor && !(ship.TryGet(c, out Block cb) && ship.TypeOf(cb).IsDoor))
                {
                    var route = new List<Int3>();
                    for (Int3 at = c; at != from; at = came[at]) route.Add(at);
                    route.Add(from);
                    route.Reverse();
                    return (route, n);
                }
            }
            foreach (Int3 d in Sides)
            {
                var n = new Int3(c.X + d.X, c.Y + d.Y, c.Z + d.Z);
                if (!Inside(n) || came.ContainsKey(n) || !Passable(n)) continue;
                came[n] = c;
                queue.Enqueue(n);
            }
        }
        return (null, default);
    }

    /// <summary>Floats a route cell by cell (only where it turns, and either side of a door), forcing a shut door met on it by hand.</summary>
    IEnumerable<int> Along(Structure ship, List<Int3> route)
    {
        bool IsDoor(Int3 c) => ship.TryGet(c, out Block b) && ship.TypeOf(b).IsDoor;
        for (int i = 1; i < route.Count; i++)
        {
            Int3 c = route[i];
            bool last = i == route.Count - 1, turn = !last && (route[i + 1].X - c.X, route[i + 1].Y - c.Y, route[i + 1].Z - c.Z) != (c.X - route[i - 1].X, c.Y - route[i - 1].Y, c.Z - route[i - 1].Z);
            bool doorNext = !last && IsDoor(route[i + 1]);
            if (!(last || turn || doorNext || IsDoor(c) || IsDoor(route[i - 1]))) continue;
            foreach (int x in _pilot.FloatTo(() => BodyAt(c.X, c.Y, c.Z), 0.5f, 20f)) yield return x;
            float off = _game.Survivor.WorldEye().DistanceTo(BodyAt(c.X, c.Y, c.Z));
            if (off > 2f) // (the straight way there is through something: it won't get to the next cell either, at 20 s a cell)
            {
                GD.Print($"  (held on the way, {off:F1} m from cell {c}, {i} of {route.Count - 1})");
                break;
            }
            if (doorNext && !ship.Get(route[i + 1]).Open)
            {
                Int3 d = route[i + 1];
                foreach (int x in _drive.LookAt(CellAt(d.X, d.Y, d.Z), 6)) yield return x;
                foreach (int x in _drive.Tap(Key.E)) yield return x;
            }
        }
        foreach (int x in _pilot.Stop()) yield return x;
    }

    IEnumerable<int> ToTheDerelict()
    {
        GD.Print("-- across space to a derelict --");
        OrbitZone orbit = _game.Orbit;
        Vessel v = _skiff;
        Check(orbit.Wrecks.All(w => w.IsDerelict && w.Structure.Core == null && w.Body.Core == null), "none of them has a core or any gravity");
        PlanetSurface.Skies.StarSystem system = _game.Worlds.HomeSystem;
        var planned = Derelicts.Plan(SurfaceZone.PoiCatalog.Library, Derelicts.Over(SurfaceZone.PoiCatalog.Library, OrbitRules.Shared, system, system.Home), orbit.Map, orbit.ShellRadius, OrbitRules.Shared, _game.Zone.Data.Catalogue, _game.Zone.Data.Items, Slice.Places.Decor.Shared);
        Check(planned.Select(p => (p.SiteKey, p.Piece)).SequenceEqual(orbit.Plans.Select(p => (p.SiteKey, p.Piece))), $"the start world's orbit holds the wrecks a world's orbit gets from its own seed, its system's and its body's ({orbit.Plans.Count} pieces, {planned.Count} from that seed)");
        Vector3 from = v.Body.InParentPosition.ToGodot();
        _wreck = orbit.Wrecks.Where(w => Boardable(w.Derelict.Site) && w.Derelict.Door != null).OrderBy(w => w.Body.InParentPosition.ToGodot().DistanceTo(from)).FirstOrDefault();
        if (_wreck == null)
        {
            Fail("no derelict hull with a door in this system");
            yield break;
        }
        _door = _wreck.Derelict.Door.Value;
        _doorMiddle = StructureBridge.BlockCenter(_wreck.Structure, _door, _wreck.Structure.Get(_door));
        GD.Print($"  flying to {_wreck.Name} ({Slice.Game.Seeds.Record(_wreck.Id)}, {_wreck.Structure.Count} blocks, {from.DistanceTo(_wreck.Body.InParentPosition.ToGodot()):F0} m off; its door faces {Mathf.RadToDeg(Outward.AngleTo(from - Door)):F0} degrees from the Skiff's side)");
        double oxygen = _game.Suit.Vitals.Oxygen;
        foreach (Vector3 way in RoundTheGlobe(orbit.Home, v.Body.InParentPosition.ToGodot(), InFront()))
            foreach (int x in _pilot.FlyTo(v, () => way, 200f, 120f)) yield return x;
        // Round the hull to its door's side, stopping in front of it, then straight in: any other line to the door goes through the hull.
        foreach (Vector3 way in RoundTheHull(v.Body.InParentPosition.ToGodot(), InFront()))
            foreach (int x in _pilot.FlyTo(v, () => way, 10f, 120f)) yield return x;
        foreach (int x in _pilot.FlyTo(v, InFront, 6f, 150f)) yield return x;
        float room = RoomAtTheDoor();
        Vector3 Beside() => Door + Outward * room;
        foreach (int x in _pilot.FlyTo(v, Beside, 4f, 150f)) yield return x;
        float off = v.Body.InParentPosition.ToGodot().DistanceTo(Beside());
        Check(off < 8f && v.Body.InParentVelocity.Length() < 1.5f, $"the Skiff flew there and stopped {Door.DistanceTo(v.Body.InParentPosition.ToGodot()):F0} m off its door, {v.Body.InParentVelocity.Length():F1} m/s");
        Check(v.Stats.TopSpeed > 100f, $"out here it flies by the space rules: top speed {v.Stats.TopSpeed:F0} m/s");
        Check(_game.Spaceflight.Band >= 1f && !_game.Surface.Visible && _game.Spaceflight.AirGone >= 1f, "the surface has gone from the view out here, whichever way it flew: the globe and space are all there is");
        Check(_game.Suit.Vitals.Oxygen < oxygen, $"an open hull is vacuum: the suit's oxygen runs down ({oxygen:F0} to {_game.Suit.Vitals.Oxygen:F0})");
    }

    /// <summary>From the derelict's middle: nearer than this the Skiff can touch it.</summary>
    float ClearOfTheHull => _wreck.Field.Reach + _skiff.Field.Reach;

    /// <summary>Straight out from the derelict's door, clear of all of the hull.</summary>
    Vector3 InFront() => Door + Outward * (ClearOfTheHull + 20f);

    /// <summary>How far out from the door the Skiff has room, its nose to it: past whatever of the hull stands out about the door, which can lie in a recess.</summary>
    float RoomAtTheDoor()
    {
        float reach = _skiff.Field.Reach, edge = 0f;
        foreach (var (cell, _) in _wreck.Structure.Cells())
        {
            N.Vector3 from = StructureBridge.CellCenter(_wreck.Structure, cell) - _doorMiddle;
            if (new N.Vector2(from.Y, from.Z).Length() < reach + 4f) edge = MathF.Max(edge, from.X * Math.Sign(_door.X));
        }
        return edge + reach + 5f; // (it stops within 4 m of the point)
    }

    /// <summary>Points to fly by to go from one place to another clear of the derelict; none if the straight line is.</summary>
    List<Vector3> RoundTheHull(Vector3 from, Vector3 to)
    {
        Vector3 hull = _wreck.Body.InParentPosition.ToGodot();
        float clear = ClearOfTheHull, off = clear + 20f;
        if (RoundAbout(hull, clear, off, from, to).Count == 0) return new();
        Vector3 a = hull + (from - hull).Normalized() * off, b = hull + (to - hull).Normalized() * off;
        var ways = RoundAbout(hull, clear, off, a, b);
        ways.Insert(0, a);
        ways.Add(b);
        return ways;
    }

    /// <summary>Points to fly by when a straight line would go through a body's globe (the far side of it): an arc over the limb at the height of the higher end. None if the line is clear.</summary>
    internal static List<Vector3> RoundTheGlobe(Celestial orbit, Vector3 from, Vector3 to) =>
        RoundAbout(orbit.ToWorld(N.Vector3.Zero).ToGodot(), orbit.ShellRadius + 100f, orbit.ShellRadius + 400f, from, to);

    /// <summary>
    /// Points to fly by when a straight line would pass within <paramref name="clear"/> of a centre (a globe, a hull): an arc
    /// round it at the higher end's distance, and at least <paramref name="least"/>. None if the line is clear.
    /// </summary>
    internal static List<Vector3> RoundAbout(Vector3 centre, float clear, float least, Vector3 from, Vector3 to)
    {
        N.Vector3 a = (from - centre).ToNumerics(), b = (to - centre).ToNumerics();
        float along = Math.Clamp(N.Vector3.Dot(-a, b - a) / (b - a).LengthSquared(), 0f, 1f);
        var ways = new List<Vector3>();
        if ((a + (b - a) * along).Length() > clear) return ways;
        float angle = MathF.Acos(Math.Clamp(N.Vector3.Dot(N.Vector3.Normalize(a), N.Vector3.Normalize(b)), -1f, 1f));
        float height = MathF.Max(MathF.Max(a.Length(), b.Length()), least);
        int legs = (int)MathF.Ceiling(angle / (20f * MathF.PI / 180f)) + 1;
        N.Vector3 side = N.Vector3.Normalize(N.Vector3.Normalize(b) - N.Vector3.Normalize(a) * MathF.Cos(angle)), start = N.Vector3.Normalize(a);
        for (int k = 1; k < legs; k++)
        {
            float t = angle * k / legs;
            ways.Add(centre + ((start * MathF.Cos(t) + side * MathF.Sin(t)) * height).ToGodot());
        }
        return ways;
    }

    /// <summary>What the sleeper has before them, looking to a point of the wreck: how far off it is, what is on the straight line to it, how fast they drift by it, and what E offers.</summary>
    string Before(Vector3 at)
    {
        Structure ship = _wreck.Structure;
        Vector3 seen = _game.Survivor.WorldEye(), way = (at - seen).Normalized();
        var met = _game.Survivor.Zone.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(seen, at + way, GalHack.Physics.Layers.World | GalHack.Physics.Layers.Hull | GalHack.Physics.Layers.Props));
        string what = "nothing, and nothing a metre past it";
        if (met.Count > 0)
        {
            Int3 cell = StructureBridge.CellAt(ship, _wreck.Body.InParentToLocal(((Vector3)met["position"] + way * 0.05f).ToNumerics()));
            what = $"{(ship.TryGet(cell, out Block mb) ? $"{ship.TypeOf(mb).Id}{(mb.Open ? " (open)" : "")}" : "no block")} at {cell}, {seen.DistanceTo((Vector3)met["position"]):F2} m on";
        }
        return $"the eye at cell {_wreck.Body.InParentToLocal(seen.ToNumerics()) / ship.Grid.CellSize:F2}, {seen.DistanceTo(at):F2} m off, the crosshair {Mathf.RadToDeg(_game.Survivor.WorldLook().AngleTo(way)):F1} degrees off it, on the way to it: {what}; "
            + $"drifting {(_game.Survivor.Body.WorldVelocity - _wreck.Body.WorldVelocity).Length():F2} m/s by it; '{_game.UsePrompt()}'";
    }

    IEnumerable<int> Boarding()
    {
        GD.Print("-- stepping out, across, and in --");
        Harness.Spare(_game, "its air was seen to run down on the way; from here on it is the wreck, its doors and what the tool does aboard");
        Vessel v = _skiff;
        Structure ship = _wreck.Structure;
        int blocks = ship.Count;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        Check(_game.Survivor.Seated == null && _game.Survivor.Body.Frame == v.Body && !_game.Survivor.Binding.Floating,
            "up from the seat, on the Skiff's deck: held by its own core's gravity");
        // A hop comes down on the deck again: up off it on the jetpack, till its pull lets go over the top of it.
        _game.Controls.Hold(Key.Space);
        for (int t = 0; t < 240 && _game.Survivor.Body.Frame != null; t++) yield return 0;
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.Wait(40)) yield return x;
        Check(_game.Survivor.Body.Frame == null && _game.Survivor.Binding.Floating, $"up off the deck on the jetpack and floating: nothing holds you ({v.Body.FromWorld(_game.Survivor.Body.WorldPosition):F1} m from its middle, held by {_game.Survivor.Body.Frame?.Label ?? "nothing"})");
        // Round to the front of it first, then straight in: a hull's door can stand in a recess, its plates out past it on the way over from the Skiff.
        Vector3 Front() => Door + Outward * 2.4f + Lift;
        foreach (int x in _pilot.FloatRound(() => Door + Outward * 6f + Lift, 1f, 40f)) yield return x;
        foreach (int x in _pilot.FloatTo(Front, 0.7f, 40f)) yield return x;
        Check(_game.Survivor.WorldEye().DistanceTo(Front()) < 1.2f, $"floated across on the suit's thrusters to its hull door ({_game.Survivor.WorldEye().DistanceTo(Door):F1} m off)");
        bool shut = !ship.Get(_door).Open;
        _game.Builder.Project(); // a blueprint in hand: E reaches the door and the box all the same (what is held never takes E)
        foreach (int x in _drive.LookAt(Door, 6)) yield return x;
        GD.Print($"  (a blueprint in hand: projecting {_game.Builder.Projecting})");
        GD.Print($"  (before the door {_door}: {Before(Door)})");
        Check(_game.UsePrompt() == "E  Force the door", $"the crosshair offers the door: '{_game.UsePrompt()}'");
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        Check(shut && ship.Get(_door).Open, "E forces its dead door open by hand");
        _game.Builder.StopProjecting();
        int sx = Math.Sign(_door.X);
        // Lined up square on the opening first: a suit has a tenth of a metre to spare in a hull door, and thrusters only push it where it looks.
        foreach (int x in _pilot.FloatTo(() => Door + Outward * 2f + HalfUp, 0.25f, 15f)) yield return x;
        foreach (int x in _pilot.FloatTo(() => Door - Outward * 2f + HalfUp, 0.5f, 25f)) yield return x;
        // In cells, the middle of the body: past the door's inner face, and not out by the far side.
        Vector3 inside = _wreck.Body.InParentToLocal((_game.Survivor.WorldFeet + HalfUp).ToNumerics()).ToGodot() / ship.Grid.CellSize;
        var (min, max) = ship.Bounds();
        bool within = (_door.X - inside.X) * sx > 0.5f && inside.X > min.X && inside.X < max.X;
        Check(within && _game.Survivor.Binding.Floating && _game.Surface.Physics != null,
            $"in through the door and floating: no core, no gravity in a dead hull (at cell {inside}, hull x {min.X}..{max.X}, door {_door}, floating {_game.Survivor.Binding.Floating}, in space {_game.Surface.Physics != null})");
        foreach (int x in _drive.Tap(Key.L)) yield return x;
        Check(_game.Torch.Visible, "dark in there: the head torch on");

        // Through the hull to its nearest cargo box. A capital hull is many rooms on several decks, so
        // the way is found through its open cells and doors, forcing any shut door met on it.
        Int3 inside0 = new Int3(_door.X - 2 * sx, _door.Y, _door.Z);
        var (route, box) = HoldRoute(ship, inside0);
        if (route == null)
        {
            Fail($"no way through {_wreck.Name}'s open cells and doors from its hull door to a cargo box");
            yield break;
        }
        GD.Print($"  to the cargo box at {box}: {route.Count} cells from inside the door");
        foreach (int x in Along(ship, route)) yield return x;

        // A block of the bulkhead, cut free with the Sleeper tool (the hull's own plating: a warship's is hardened, most others' iron), first: on the way to the box.
        foreach (int x in _drive.Tap(Key.Key1)) yield return x;
        _game.Tool.Mode = Slice.Player.ToolMode.Gather;
        foreach (int x in _pilot.Stop()) yield return x;
        Vector3 eye = _game.Survivor.WorldEye();
        // The nearest the tool can be put on from here: the nearest of all may stand behind another, and the beam would work that one.
        bool Meets(Int3 p) => _game.Survivor.Zone.Look(eye, (CellAt(p.X, p.Y, p.Z) - eye).Normalized(), 7f, GalHack.Physics.Engine.Mask.Work, out LookHit on, _game.Survivor.Aboard) && on.Vessel == _wreck && on.Cell == p;
        var plates = ship.Blocks().Where(b => ship.TypeOf(b.block) is { IsPlated: true, Id: not "glass-plated" }).Select(b => b.pos).OrderBy(p => CellAt(p.X, p.Y, p.Z).DistanceTo(eye)).Take(400).Where(Meets).Take(1).ToList();
        if (plates.Count == 0) throw new InvalidOperationException($"SET-UP MISS: no plated block of {_wreck.Name} within reach is in sight from {eye}");
        Int3 wall = plates[0];
        GD.Print($"  (the tool put on the plating at {wall}, {CellAt(wall.X, wall.Y, wall.Z).DistanceTo(eye):F1} m off, {ship.Get(wall).Hp:F0} health)");
        Bill bag = _game.Pack.Storage.Contents;
        // Held for half as long again as the tool's pace takes with the health the block has left (adrift the beam is off it part of the time), and 3 s over.
        float takes = ship.Get(wall).Hp / _game.Zone.Data.Rules.Tool.Lightning.BlockPerSecond * 1.5f + 3f;
        // In bouts of 3 s, back to where they were between them: adrift at a hand's breadth a second they are metres off it before it gives.
        Vector3 off = eye - CellAt(wall.X, wall.Y, wall.Z);
        float drifted = 0f;
        for (float worked = 0f; worked < takes && ship.Count == blocks; worked += 3f)
        {
            foreach (int x in _drive.HoldPrimary(CellAt(wall.X, wall.Y, wall.Z), 180, () => ship.Count < blocks)) yield return x;
            drifted = MathF.Max(drifted, _game.Survivor.WorldEye().DistanceTo(CellAt(wall.X, wall.Y, wall.Z) + off));
            if (ship.Count == blocks) foreach (int x in _pilot.FloatTo(() => CellAt(wall.X, wall.Y, wall.Z) + off, 0.3f, 6f)) yield return x;
        }
        GD.Print($"  (worked in bouts of 3 s, {drifted:F2} m adrift at the most, {_wreck.Hits.Worked.GetValueOrDefault(wall):F0} worked off it)");
        foreach (int x in _drive.Wait(4)) yield return x;
        Check(ship.Count < blocks && _game.Pack.Storage.Contents.Total > bag.Total,
            $"held on a wreck's block in orbit, the Sleeper tool's blast takes it away into the bag, as on the ground: {ship.Count} of {blocks} blocks left (what it held up breaks away with it), {_game.Pack.Storage.Contents.Total - bag.Total} items more in the bag");
        _salvagedTo = ship.Count;
        // Out of the bag again, so the hold's TAKE ALL has the room it had.
        foreach (var (id, n) in _game.Pack.Storage.Contents.ToList()) if (n > bag[id]) _game.Pack.Remove(id, n - bag[id]);

        Vector3 BoxAt() => CellAt(box.X, box.Y, box.Z); // read live: a dead hull drifts
        // From the cell the way to it ends in, beside it. The suit floats at any tilt, and has drifted while the tool was held: with anything
        // but the box under the crosshair (a corner, the open door's edge), nearer that cell's middle and look again.
        const string OpenBox = "E  Open storage";
        // What the sleeper has before them: where the eye is, how far off the crosshair is, what is on the straight line to the box, and what E offers.
        string Seen() => $"{Before(BoxAt())}, the box {(ship.TryGet(box, out Block b) ? ship.TypeOf(b).Id : "GONE")}";
        Int3 beside = route[^1];
        for (int k = 0; k < 2 && (k == 0 || _game.UsePrompt() != OpenBox); k++)
        {
            if (_game.Survivor.WorldEye().DistanceTo(BodyAt(beside.X, beside.Y, beside.Z)) > 3f) break; // (held on the way: see below)
            foreach (int x in _pilot.FloatTo(() => BodyAt(beside.X, beside.Y, beside.Z), 0.6f - 0.2f * k, 8f)) yield return x;
            foreach (int x in _pilot.Stop()) yield return x;
            for (int i = 0; i < 20; i++) { _drive.Face(BoxAt()); yield return 0; }
            GD.Print($"  (look {k}: from beside at {beside}, the hull door {_door}, the way {string.Join(" ", route)}; {Seen()})");
        }
        // SETUP SHORTCUT (printed): the flying isn't what is judged here (the way in was, above). Where the thrusters leave the sleeper somewhere
        // the box can't be looked at (against a door on the way, or a hull never opened), they are set down in a free cell beside it.
        foreach (Int3 d in Sides.OrderBy(d => box + d != beside))
        {
            if (_game.UsePrompt() == OpenBox) break;
            Int3 free = box + d;
            if (ship.TryGet(free, out _) || ship.TryGet(new Int3(free.X, free.Y + 1, free.Z), out _)) continue;
            _game.Survivor.PlaceOutside((BodyAt(free.X, free.Y, free.Z) - (_game.Survivor.WorldEye() - _game.Survivor.WorldFeet)).ToNumerics());
            foreach (int x in _drive.Wait(4)) yield return x;
            foreach (int x in _pilot.Stop()) yield return x;
            for (int i = 0; i < 20; i++) { _drive.Face(BoxAt()); yield return 0; }
            GD.Print($"  (setup: set down beside the box at {free}, {Seen()})");
        }
        // Its air full: short of it, the suit takes one of the bottles as they reach the bag, and the count is one short.
        _game.Suit.Vitals.Oxygen = _game.Suit.Sim.OxygenCapacity;
        GD.Print("  (setup: the suit's air filled before the hold is taken)");
        Bill hold = _wreck.Storage.Contents;
        _game.Builder.Project();
        foreach (int x in _drive.Wait(2)) yield return x;
        string boxPrompt = _game.UsePrompt();
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(4)) yield return x;
        GD.Print($"  (a blueprint in hand: projecting {_game.Builder.Projecting})");
        Check(_game.Opened?.Vessel == _wreck && !hold.IsEmpty, $"E on a cargo box ('{boxPrompt}', {_game.Survivor.WorldEye().DistanceTo(BoxAt()):F1} m off) opens the wreck's hold beside the bag: {_game.Zone.Data.Items.Describe(hold, 5)}");
        Bill before = _game.Pack.Storage.Contents;
        if (_game.Opened?.Vessel == _wreck) // (told above if not: the rest of the trip is judged all the same)
        {
            foreach (int x in _drive.ClickWidget("box:take-all")) yield return x;
            foreach (int x in _drive.Tap(Key.Tab)) yield return x;
        }
        Check(_wreck.Storage.IsEmpty && hold.All(kv => _game.Pack[kv.Key] == before[kv.Key] + kv.Value), "TAKE ALL: everything in its hold is in the bag");
        _game.Builder.StopProjecting();

        _lootedFrom = hold.Total;

        // Out by the way in, and claim it from outside with the core.
        route.Reverse();
        foreach (int x in Along(ship, route)) yield return x;
        // (to the opening's middle first, as on the way in: a metre off it, the way out ends at the wall beside it)
        foreach (int x in _pilot.FloatTo(() => Door - Outward * 2f + HalfUp, 0.25f, 25f)) yield return x;
        foreach (int x in _pilot.FloatTo(() => Door + Outward * 3f + HalfUp, 0.7f, 25f)) yield return x;
        foreach (int x in _pilot.Stop()) yield return x;
        Check(_game.Survivor.WorldEye() is var eyes && eyes.DistanceTo(Door) < 5f && (eyes - Door).Dot(Outward) > 1f, $"back out through its door{(within ? "" : " (never in by it)")}");
        int coreSlot = _game.Pack.Grid.Slots.FindIndex(sl => sl.Item == "core");
        ItemGrid.Move(_game.Pack.Grid, coreSlot, _game.Pack.Grid, 4);
        foreach (int x in _drive.Tap(Key.Key5)) yield return x;
        // A hull block beside the door with room outside it for the core (a fitting on the hull there would refuse it), nearest the
        // door first: in each row the outermost block, the first a look straight in from outside meets (a hull may have a gap between
        // its layers: a cell there takes a core, but no look from outside reaches it). Floated to straight out from that block's
        // outer face and aimed at its middle, the build tool's own pick is the cell checked.
        Block core = Building.Make(ship, _game.Zone.Data.Catalogue.Type("core"));
        var (least, most) = ship.Bounds();
        Int3 Outermost(int y, int z)
        {
            for (int x = sx > 0 ? most.X : least.X; x != _door.X - sx; x -= sx)
                if (ship.Has(new Int3(x, y, z))) return new Int3(x, y, z);
            return new Int3(_door.X, y, z);
        }
        Int3 spot = (from dz in new[] { 2, -2, 3, -3, 1, -1, 4, -4 } from dy in new[] { 0, 1, -1 }
                     let c = Outermost(_door.Y + dy, _door.Z + dz)
                     where ship.Has(c) && Building.Check(ship, new Int3(c.X + sx, c.Y, c.Z), core) == PlaceError.None
                     select c).DefaultIfEmpty(new Int3(_door.X, 1, _door.Z + 2)).First();
        Vector3 Face() => CellAt(spot.X, spot.Y, spot.Z) + Outward * (ship.Grid.CellSize / 2f);
        foreach (int x in _pilot.FloatTo(() => Face() + Outward * 2.5f, 0.5f, 25f)) yield return x;
        foreach (int x in _pilot.Stop()) yield return x;
        foreach (int x in _drive.LookAt(Face(), 8)) yield return x;
        Int3? seat = _game.Builder.ClaimCell(out _, out _);
        GD.Print($"  (the core checked for {spot.X + sx} {spot.Y} {spot.Z}, outside hull {spot}; the build tool would seat it at {seat?.ToString() ?? "nothing"}, the eye {_game.Survivor.WorldEye().DistanceTo(Face()):F1} m off the face)");
        bool claimed = false;
        _game.Builder.Claimed += _ => claimed = true;
        (long last, double longest) = (System.Diagnostics.Stopwatch.GetTimestamp(), 0);
        foreach (int x in _drive.Click().Concat(_drive.Wait(4)))
        {
            yield return x;
            longest = Math.Max(longest, System.Diagnostics.Stopwatch.GetElapsedTime(last).TotalMilliseconds);
            last = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        GD.Print($"  (claimed, {ship.Count} blocks, {_wreck.HullShapes?.ShapeCount ?? 0} shapes: the longest between two ticks {longest:F0} ms)");
        // Gravity needs power (owner, 12 Dec): the derelict has none, so its core's gravity is on but holds nobody to its floor; where it is gives the pull.
        Check(claimed && ship.Core != null && _wreck.IsPlayers && !_wreck.IsDerelict && _game.Pack["core"] == 0 && _wreck.Structure.GravityOn && !_wreck.Powered && _wreck.Body.Core is { On: false },
            $"the core set into its hull claims it: it is yours, its gravity switched on, and unpowered its core holds nobody to its floor (claimed {claimed}, yours {_wreck.IsPlayers}, gravity {_wreck.Structure.GravityOn}, powered {_wreck.Powered}, its core's pull on {_wreck.Body.Core?.On}; hand {_game.Pack.Hand}, bag {_game.Pack["core"]}, said: {_said})");
        foreach (int x in _drive.Tap(Key.Key1)) yield return x;
    }

    int _salvagedTo, _lootedFrom;
    string _said;

    IEnumerable<int> BackToTheSkiff()
    {
        GD.Print("-- back to the Skiff --");
        Vessel v = _skiff;
        Vector3 Seat() => v.ToWorld(v.Seat.Value);
        foreach (int x in _pilot.FloatRound(Seat, 2.3f, 40f)) yield return x;
        foreach (int x in _drive.LookAt(Seat(), 6)) yield return x;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        _pilot.Seated();
        Check(_game.Survivor.Seated == v, $"floated back and into the seat (F); {_game.Suit.Vitals.Oxygen:F0} of {_game.Suit.Sim.OxygenCapacity:F0} oxygen left (the eye {_game.Survivor.WorldEye().DistanceTo(Seat()):F1} m from it, standing on {(_game.Survivor.Body.Frame == null ? "nothing" : _game.Survivor.Body.Frame == v.Body ? "the Skiff" : "another hull")}, floating {_game.Survivor.Binding.Floating}, moving {_game.Survivor.Body.WorldVelocity.Length():F1} m/s)");
    }

    // ---- Down ----------------------------------------------------------------------------------

    IEnumerable<int> Descent()
    {
        GD.Print("-- over a chosen point on the globe, and down --");
        Vessel v = _skiff;
        OrbitZone orbit = _game.Orbit;
        SurfaceZone surface = _game.Surface;
        Vector3 pad = FlatSpot(surface, _game.Start, 420f);
        double tx = Planets.Gen.Mathx.WrapX(pad.X, surface.Planet.Width), tz = Planets.Gen.Mathx.Wrap(pad.Z, surface.Planet.Height);
        const double heading = 45;
        float over = surface.Physics.Zone.Ceiling + orbit.Rules.Crossing.Band + 500f;
        Vector3 Above() => orbit.ToWorld(orbit.Map.Direction(tx, tz) * orbit.RadiusFor(over)).ToGodot();
        if (_wreck != null) // (out the way it came in, and round the hull)
        {
            foreach (int x in _pilot.FlyTo(v, InFront, 10f, 60f)) yield return x;
            foreach (Vector3 way in RoundTheHull(v.Body.InParentPosition.ToGodot(), Above()))
                foreach (int x in _pilot.FlyTo(v, () => way, 10f, 120f)) yield return x;
        }
        foreach (Vector3 way in RoundTheGlobe(orbit.Home, v.Body.InParentPosition.ToGodot(), Above()))
            foreach (int x in _pilot.FlyTo(v, () => way, 200f, 120f)) yield return x;
        foreach (int x in _pilot.FlyTo(v, Above, 6f, 150f)) yield return x;
        Check(v.Body.InParentPosition.ToGodot().DistanceTo(Above()) < 12f, $"the Skiff flew to a point over the map's ({tx:F0}, {tz:F0}), {orbit.Under(v.Body.InParentPosition.ToGodot()).x:F0} by the globe");
        // Nose north-east over that point, top to the sky.
        N.Quaternion toWorld = N.Quaternion.Normalize(orbit.Turn * orbit.Map.Frame(tx, tz));
        Vector3 nose = N.Vector3.Transform(N.Vector3.Transform(-N.Vector3.UnitZ, GlobeChecks.Attitude(heading)), toWorld).ToGodot();
        Vector3 top = N.Vector3.Transform(N.Vector3.UnitY, toWorld).ToGodot();
        foreach (int x in _pilot.TurnTo(v, nose, top)) yield return x;
        var (lx, lz) = orbit.Under(v.Body.InParentPosition.ToGodot());
        // Straight down its own legs: Ctrl thrusts down.
        int crossings = _game.Spaceflight.Crossings.Count;
        bool streamed = false;
        var probe = new FrameProbe(this);
        _game.Controls.Hold(Key.Ctrl);
        for (int i = 0; i < 60 * 90 && _game.Spaceflight.Crossings.Count == crossings; i++)
        {
            streamed |= _game.Spaceflight.StreamingAhead;
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        Check(_game.Spaceflight.Crossings.Count == crossings + 1 && !_game.InOrbit, "down through the band it crosses back into the atmosphere");
        if (_game.InOrbit) yield break;
        Crossing down = _game.Spaceflight.Crossings[^1];
        GD.Print($"  crossed down at map ({down.MapX:F0}, {down.MapZ:F0}) heading {down.HeadingDegrees:F1}°, in {down.Ms:F1} ms");
        Check(streamed, "the ground under it streamed in ahead of the crossing");
        float downBefore = orbit.Home.Height(down.PositionBefore.ToGodot());
        Check(MathF.Abs(downBefore - down.PositionAfter.Y) < 0.01f && N.Vector3.Distance(N.Vector3.Transform(down.VelocityBefore, down.Frame), down.VelocityAfter) < 0.001f
              && MathF.Abs(down.VelocityAfter.Length() - down.VelocityBefore.Length()) < 0.001f,
            $"its height over the ground and its velocity carried across through the map's frame: {downBefore:F2} m up before, {down.PositionAfter.Y:F2} m after, {down.VelocityAfter.Length():F1} m/s");
        double dx = Math.Abs(down.MapX - tx);
        dx = Math.Min(dx, surface.Planet.Width - dx);
        double offMap = Math.Sqrt(dx * dx + (down.MapZ - tz) * (down.MapZ - tz));
        Check(offMap < 60, $"it came in over the point it was over on the globe: {offMap:F1} m from the chosen map point");
        Check(HeadingError(down.HeadingDegrees, heading) < 3, $"heading kept: {down.HeadingDegrees:F1}° (north-east over the globe, north stays north)");
        Check(down.Audit.Count == 0, $"nothing lost or doubled on the way down ({string.Join("; ", down.Audit)})");
        Check(!Driver.Parked(surface) && Driver.Parked(orbit) && !orbit.Visible && v.Zone == surface,
            "the surface is live again and orbit waits, parked");

        // Set down on its gear where it came down (the landing is LandingTest's).
        foreach (int x in _drive.Harness.SetDown(v, _drive.Harness.Pad(v.Body.InParentPosition.ToGodot(), 40f))) yield return x;
        TheSkyCameBack();
    }

    // ---- Everything still there -----------------------------------------------------------------

    List<Holder> _left;

    IEnumerable<int> Persistence()
    {
        GD.Print("-- everything where it was --");
        if (_left == null) yield break;
        var now = _game.Worlds.Holders().ToList();
        var missing = new List<string>();
        foreach (Holder h in _left.Where(h => h.Zone == _game.Worlds.WorldKeyOf(_game.Surface) && h.Type != "sleeper"))
        {
            Holder back = now.FirstOrDefault(n => n.Id == h.Id);
            if (back.Id == null || back.Blocks != h.Blocks || back.Zone != h.Zone || !back.Items.Equals(h.Items)) missing.Add(h.Name);
        }
        Check(missing.Count == 0, $"every structure, device and container left on the surface is as it was: {_left.Count(h => h.Zone == _game.Worlds.WorldKeyOf(_game.Surface))} holders ({string.Join(", ", missing)})");
        Check(_game.Survivor.Seated == _skiff && _skiff.Structure.Count == _game.StarterPlan.Count && _skiff.Body.Damage == 0f, $"the Skiff came home whole and undamaged from the whole trip: {_skiff.Structure.Count} blocks, damage {_skiff.Body.Damage:F2}");
        if (_wreck != null)
            Check(_wreck.Structure.Count == _salvagedTo + 1 && _wreck.Storage.IsEmpty && _wreck.Structure.Core != null,
                $"orbit waits as it was left: the wreck salvaged ({_salvagedTo} blocks and the core), emptied ({_lootedFrom} items gone) and claimed");
    }

    // ---- The hand-over's frame cost --------------------------------------------------------------

    IEnumerable<int> Handovers()
    {
        GD.Print("-- the hand-over, three times up and down --");
        Vessel v = _skiff;
        float ceiling = _game.Surface.Physics.Zone.Ceiling;
        float gap = _game.Orbit.Rules.Crossing.Gap;
        var probe = new FrameProbe(this);
        var worst = new List<double>();
        _game.Spaceflight.WorstSeamMs = _game.Spaceflight.WorstSkyMs = 0;
        for (int round = 0; round < 3; round++)
        {
            _game.Controls.Hold(Key.Space);
            int crossings = _game.Spaceflight.Crossings.Count;
            for (int i = 0; i < 60 * 60 && v.Body.InParentPosition.Y < ceiling - 80f; i++) yield return 0;
            double top = 0;
            for (int i = 0; i < 60 * 20 && _game.Spaceflight.Crossings.Count == crossings; i++)
            {
                top = Math.Max(top, probe.LastMs);
                yield return 0;
            }
            for (int i = 0; i < 20; i++)
            {
                top = Math.Max(top, probe.LastMs);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(30)) yield return x;
            _game.Controls.Hold(Key.Ctrl);
            crossings = _game.Spaceflight.Crossings.Count;
            for (int i = 0; i < 60 * 30 && _game.Spaceflight.Crossings.Count == crossings; i++)
            {
                top = Math.Max(top, probe.LastMs);
                yield return 0;
            }
            for (int i = 0; i < 20; i++)
            {
                top = Math.Max(top, probe.LastMs);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            worst.Add(top);
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        probe.Remove();
        double best = worst.Min();
        GD.Print($"  (the seam and the skies took at most {_game.Spaceflight.WorstSeamMs:F2} ms of any frame across those crossings, the skies {_game.Spaceflight.WorstSkyMs:F2} ms of that: {_game.Spaceflight.WorstSeamParts})");
        Check(best < 33.4, $"no frame over 33 ms across a hand-over up and down, best of three: {best:F1} ms ({string.Join(", ", worst.Select(w => w.ToString("F1")))})");
        // Every crossing, the climb's and the descent's too: each world keeps its own frame (ARCHITECTURE.md 2, "Frames"), so what
        // crosses keeps its height over the ground and its velocity turned through the map's frame at the place under it, never its
        // numbers; and the ledger's audit after it found nothing lost or doubled.
        var off = new List<string>();
        for (int i = 0; i < _game.Spaceflight.Crossings.Count; i++)
        {
            Crossing c = _game.Spaceflight.Crossings[i];
            float before = c.Up ? c.PositionBefore.Y : _game.Orbit.Home.Height(c.PositionBefore.ToGodot());
            float after = c.Up ? _game.Orbit.Home.Height(c.PositionAfter.ToGodot()) : c.PositionAfter.Y;
            float slip = N.Vector3.Distance(N.Vector3.Transform(c.VelocityBefore, c.Frame), c.VelocityAfter);
            if (c.Audit.Count > 0 || MathF.Abs(after - before) >= 0.01f || slip >= 0.001f)
                off.Add($"{i} {(c.Up ? "up" : "down")}: {before:F2} m up before, {after:F2} m after, {slip:G3} m/s off, audit [{string.Join("; ", c.Audit)}]");
        }
        Check(off.Count == 0, $"all {_game.Spaceflight.Crossings.Count} crossings carried everything straight across, through the map's frame: nothing lost or doubled, the height over the ground and the velocity kept"
            + (off.Count > 0 ? $" ({string.Join("; ", off)})" : ""));
    }

    string IdOf(Vessel v) => _game.Worlds.Holders().First(h => h.Name == v.Name && h.Type == "structure").Id;

    static double HeadingError(double a, double b)
    {
        double d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }

    /// <summary>
    /// Dry, level ground about <paramref name="distance"/> off on a world looked down on from its orbit, to come down over; with none there it is whatever ground lies that way, the sea's bed too.
    /// (Where a craft is to stand is <see cref="Harness.Pad"/>'s to find, on the world the game is in.)
    /// </summary>
    static Vector3 FlatSpot(SurfaceZone zone, Vector3 near, float distance)
    {
        Flat(zone, near, distance, out Vector3 at);
        return at;
    }

    /// <summary>The same, and whether it is dry and level.</summary>
    internal static bool Flat(SurfaceZone zone, Vector3 near, float distance, out Vector3 at)
    {
        for (int i = 0; i < 64; i++)
        {
            float a = i * 0.61f, r = distance + (i / 16) * 6f;
            var p = new Vector3(near.X + MathF.Cos(a) * r, 0f, near.Z + MathF.Sin(a) * r);
            float h0 = zone.Grounds.Natural(p.X, p.Z), spread = 0f;
            for (int k = 0; k < 8; k++)
            {
                float b = k * MathF.Tau / 8f;
                spread = MathF.Max(spread, MathF.Abs(zone.Grounds.Natural(p.X + MathF.Cos(b) * 4f, p.Z + MathF.Sin(b) * 4f) - h0));
            }
            at = zone.Grounds.NaturalAt(p.X, p.Z);
            if (h0 > 1f && spread < 0.35f) return true;
        }
        at = zone.Grounds.NaturalAt(near.X + distance, near.Z);
        return false;
    }
}
