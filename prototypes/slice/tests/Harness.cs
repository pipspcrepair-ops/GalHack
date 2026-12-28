using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Worlds;
using Slice.Surface;
using Slice.Vessels;
using Direction = ShipHandling.Handling.Direction;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The shared test harness (ARCHITECTURE.md 9). Any suite starts where its world choice says (<see cref="WorldChoice.Start"/>,
/// <c>-- --start starter|vacuum|moon|orbit|star</c>): <see cref="Driver.UntilPlaying"/> runs <see cref="Start"/>, which takes the
/// sleeper there by the game's own travel and then probes the world it arrived on (<see cref="Probe"/>). Its shortcuts, printed:
/// the ship set down whole near the sleeper (and they sat in its seat where no straight walk gets there), and set down on its
/// gear once it has come down through a world's crossing (the landing itself is LandingTest's, so no other scene lands by flight
/// on its way to its point). A start that can't be reached throws, so the suite reports it as its own failure.
/// <see cref="SaveAndReload"/> fails loudly until root-fix task T3.3b gives the game what it needs.
/// </summary>
public sealed class Harness
{
    readonly Driver _drive;
    readonly Pilot _pilot;
    Vessel _ship;

    public Harness(Driver drive)
    {
        _drive = drive;
        _pilot = drive.Pilot;
    }

    Game.Game Game => _drive.Game;
    Spaceflight Flight => Game.Spaceflight;
    WorldManager Worlds => Game.Worlds;

    /// <summary>Once the start world is up: to the start the world choice names, if any, and the probe of the world arrived on.</summary>
    public IEnumerable<int> Start()
    {
        if (Game.World.Start is not WorldKey start || Game.Zone != Game.Surface) yield break;
        foreach (int x in Travel(start)) yield return x;
        if (Here() != start) throw new InvalidOperationException($"harness: the start asked for is {start}, but the sleeper is at {Here()}");
        GD.Print($"(harness: started at {Here()}, in {Game.Zone.Name})");
        Probe(Game.Zone);
    }

    /// <summary>To the world a word of <c>--start</c> names from this game's start (<see cref="WorldChoice.KeyOf"/>).</summary>
    public IEnumerable<int> Travel(StartAt at) => Travel(WorldChoice.KeyOf(at, Game.Place, Game.World.Seed));

    /// <summary>
    /// To a world by its key, by the game's own travel (the thruster moon, the start world's orbit, another star's world): a fold
    /// to its star when it isn't this one, then down onto its body, or up into the start world's orbit. Nothing when already there.
    /// </summary>
    public IEnumerable<int> Travel(WorldKey key)
    {
        if (key == Here()) yield break;
        GD.Print($"-- harness: to {key}, by the game's own travel --");
        Game.FreePower = true;
        AirCells.Give(Game);
        GD.Print("  (setup: free power for the ship's generators, as in Creative)");
        if (key.Anchor.System != Flight.SystemHere.Root.Key) foreach (int x in FoldTo(StarOf(Game.Place.Galaxy, key))) yield return x;
        Orbiter body = Flight.SystemHere.Bodies.First(b => b.Anchor == key.Anchor);
        if (key.Layer == Layer.Orbit && body != Flight.SystemHere.Home) throw new InvalidOperationException($"harness: no travel to another body's orbit ({key})");
        IEnumerable<int> trip = key.Layer == Layer.Orbit ? ToOrbit() : Arrive(body);
        foreach (int x in trip) yield return x;
    }

    /// <summary>
    /// STAGING: every creature of the world is taken away, but those born to the marks kept: a live turret shoots at any hostile in its
    /// reach, half a kilometre for some, and held still is not gone. Called each tick, as the land goes on filling where a sleeper goes.
    /// </summary>
    public static void Alone(SurfaceZone world, ICollection<ulong> keep = null)
    {
        for (int i = 0; i < world.Wildlife.SimCount; i++)
        {
            Wildlife.WildSim sim = world.Wildlife.SimAt(i, out _);
            foreach (Wildlife.Creature c in sim.Creatures.ToList()) if (!c.Removed && (keep == null || !keep.Contains(c.Born))) sim.Remove(c);
        }
    }

    /// <summary>
    /// God mode for a test's sleepers (U1; owner, 21 Dec): they take no harm and need nothing (<see cref="SurvivalVitals.Model.Vitals.Spared"/>),
    /// for a scene whose subject is not the body (mining, building, travel, vehicles); what it spares is kept for the scene to tell. Set
    /// in a scene's set-up only, and printed with why; a game being played refuses it. Survival scenes never turn it on: the body
    /// temperature, hunger, falls and death tests, and LoopTest's own survival checks.
    /// </summary>
    public static void Spare(Game.Game game, string why, bool on = true)
    {
        if (game.Interactive) throw new InvalidOperationException("god mode is for tests: never in a game being played");
        foreach (Sleeper s in game.Sleepers) s.Suit.Vitals.Spared = on;
        GD.Print(on ? $"  (TEST: god mode on: the sleeper takes no harm and needs nothing; {why})" : $"  (TEST: god mode off: {why})");
    }

    /// <summary>The catalogue star whose system holds a key's anchor: searched for, as a key never carries a catalogue index.</summary>
    public static int StarOf(GalHack.Stars.Galaxy galaxy, WorldKey key) =>
        Enumerable.Range(0, galaxy.Stars.Length).First(i => Anchor.Root(galaxy.SystemSeed(i)).Key == key.Anchor.System);

    /// <summary>
    /// TEST SHORTCUT (printed): the galaxy clock's start (<see cref="Game.Game.StartTimeOfDay"/>) moved so <paramref name="world"/>
    /// reads the hour <paramref name="t"/> now, its whole days kept (<see cref="Days"/> for a moment days away). It is one clock, so
    /// every world's sky moves with it. Holding the time is <see cref="Game.Game.ClockScale"/> 0.
    /// </summary>
    public static void TimeOfDay(SurfaceZone world, double t) => Days(world, Today(world) + t);

    /// <summary>The day it is, whole: a clock set to a day's very start may read a hair under it, and is that day's all the same.</summary>
    static double Today(SurfaceZone world) => Math.Floor(world.Days + 1e-6);

    /// <summary>
    /// The hour of this day a world's sun stands highest, or lowest, as a share of the day: worked out from where its star will be, with no
    /// clock moved and no tick waited for (the sky drawn follows the clock only by the next frame). The one search for noon or midnight
    /// there is: every scene asks here. Over <paramref name="at"/>, or, with none given, over where its sky is seen from now: a scene that
    /// then goes far east or west names the place it goes to, whose hour is another.
    /// </summary>
    public static double SunHour(SurfaceZone world, bool highest = true, Vector3? at = null)
    {
        const int Steps = 480;
        double day = Today(world);
        float Up(double t) => at is { } p ? world.ToSunAt(p, day + t).Y : world.Sky.SunAt(t).Y;
        var hours = Enumerable.Range(0, Steps).Select(k => k / (double)Steps);
        return highest ? hours.MaxBy(Up) : hours.MinBy(Up);
    }

    /// <summary>TEST SHORTCUT (printed): clear weather and the sky set to a little before its brightest hour (<see cref="SunHour"/>), for pictures in daylight.</summary>
    public static IEnumerable<int> Noon(SurfaceZone world, Vector3? at = null)
    {
        world.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        TimeOfDay(world, SunHour(world, at: at) - 0.04);
        yield return 0;
    }

    /// <summary>The same shortcut to a moment in days on its system's clock (printed).</summary>
    public static void Days(SurfaceZone world, double days)
    {
        world.Game.StartTimeOfDay += days - world.Days;
        GD.Print($"  (setup: {world.Name}'s sky set to day {days:F3} on the game's one clock)");
    }

    /// <summary>The world the sleeper is in, as its key.</summary>
    public WorldKey Here()
    {
        return Worlds.WorldKeyOf(Game.Zone);
    }

    // ---- Travel ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// SETUP SHORTCUT (printed): the Skiff with a fold drive T1, a warp drive and their two Capacitor T2 at its tail and more lift jets, set down whole
    /// on the flat, dry, clear ground nearest the sleeper; in its hold generator fuel for hours of full thrust, fold crystal for
    /// five of the drive's longest folds (one a light year) and warp cells for every warp; its capacitor full. Once per harness.
    /// </summary>
    public IEnumerable<int> Ship(Action<Vessel> set)
    {
        if (_ship == null)
        {
            Structure s = Skiff(Game.Zone.Data);
            // The flat ground nearest the sleeper: they walk there only where a straight walk gets there (Aboard; on a cliff's top 57 m
            // up, boarding by walking failed).
            Vector3 pad = new Playthrough(Game).FlatSpot(Game.Survivor.WorldFeet, 26f, span: 12f);
            foreach (int x in Playthrough.ClearPad(Game.Zone, pad, s)) yield return x;
            _ship = Vessel.Spawn(Game.Zone, TestRows.Ours(s), pad.ToNumerics() + N.Vector3.UnitY * 2.5f, 0f, landed: true);
            ItemDef fuel = _ship.Power.Rules.Fuels[^1];
            _ship.Storage.Add(fuel.Id, 200);
            _ship.Power.ChargeMJ = _ship.Power.CapacityMJ;
            _ship.Storage.Add("fold-crystal", 300);
            _ship.Storage.Add("warp-cell", 60);
            GD.Print($"  (setup: the Skiff with a fold drive, a warp drive, the two Capacitor T2 that start them and six more lift jets set down whole at {pad}; in its hold 200 {fuel.Id}, 300 fold crystal and 60 warp cells; its capacitor full)");
            foreach (int x in _drive.Wait(30)) yield return x;
            Lift(_ship, new Int3(0, 1, 5), Game.Zone.Physics.Zone.Strength);
        }
        set(_ship);
    }

    /// <summary>The build of the test's ship (<see cref="Ship"/>): the Skiff with both drives, what starts them and more lift.</summary>
    public Structure Skiff(GameData data)
    {
        // Six more lift jets along its sides: the drives weigh more than the Skiff was built to lift.
        string text = File.ReadAllText(GameData.Own("data/blueprints/starter.gbp"))
            + string.Concat(new[] { -3, -1, 1 }.SelectMany(z => new[] { -3, 3 }.Select(x => $"\nblock {x} -1 {z} thruster-t1 rot=+z+y"))) + "\n";
        Structure s = Blueprint.Load(text, data.Catalogue, out List<string> errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"harness: the Skiff's blueprint doesn't load ({string.Join("; ", errors)})");
        if (!Fit(s, "fold-drive-t1", Enumerable.Range(3, 7), new[] { 0, -1, 1 }, new[] { 0, -1, 1 }) || !Fit(s, "warp-drive-t1", Enumerable.Range(3, 12), new[] { 0, -1, 1, 2 }, new[] { 0, -1, 1, -3, 3 }))
            throw new InvalidOperationException("harness: a fold drive T1 and a warp drive don't fit at the Skiff's tail");
        for (int i = 0; i < 2; i++) // the two whose charge starts the fold
            if (!Fit(s, "capacitor-t2", Enumerable.Range(3, 16), new[] { 0, -1, 1, 2 }, new[] { 0, -1, 1, -2, 2 })) throw new InvalidOperationException("harness: two Capacitor T2 don't fit behind the Skiff's drives");
        return s;
    }

    /// <summary>A vessel a scene set down itself, for this harness to travel in from now on.</summary>
    public void Use(Vessel v) => _ship = v;

    /// <summary>A block of a type fitted at the first free place behind the tail it attaches to.</summary>
    bool Fit(Structure s, string type, IEnumerable<int> zs, int[] ys, int[] xs)
    {
        Game.Zone.Data.Catalogue.TryGetType(type, out BlockType t);
        Block block = Building.Make(s, t);
        foreach (int z in zs)
        foreach (int y in ys)
        foreach (int x in xs)
            if (Building.Check(s, new Int3(x, y, z), block) == PlaceError.None && Building.Place(s, new Int3(x, y, z), block, Claim.None) == PlaceError.None) return true;
        return false;
    }

    /// <summary>
    /// A vessel's faces handed to the renderer afresh, for what reads them back: a headless run's keeps a surface as it was first
    /// handed over, and nothing written into it since (a device changed beside others: DeviceDraws).
    /// </summary>
    public static void DrawnAfresh(Vessel v) => v.View.Setup(v.Structure);

    /// <summary>
    /// SETUP SHORTCUT (printed): lift jets (T2) down both sides of a cell of the hull, pair by pair, till it lifts 1.6 times its
    /// weight in a pull of <paramref name="g"/> m/s², fourteen at most, none under its belly (it stands on its belly and pads).
    /// </summary>
    public static void Lift(Vessel v, Int3 near, float g)
    {
        Structure s = v.Structure;
        BlockType jet = v.Zone.Data.Catalogue.Type("thruster-t2");
        int[] rots = Enumerable.Range(0, 24).Where(r => Vessel.PushOf(Building.Make(s, jet, null, r)) == Direction.Up).ToArray();
        // Counted from its blocks: the craft's own stats are its last tick's, before the drives just fitted.
        StructureStats st = StructureStats.Compute(s);
        double Up() => st.Thrust[(int)GalHack.Structures.Dir.PosY];
        double up = Up();
        int belly = s.Bounds().min.Y, added = 0;
        var errors = new Dictionary<PlaceError, int>();
        foreach (int z in Enumerable.Range(near.Z - 1, 7))
            foreach (int side in new[] { near.X - 1, near.X + 3, near.X - 2, near.X + 4 })
                foreach (int y in new[] { near.Y, near.Y + 1, near.Y - 1 })
                {
                    if (Up() >= st.Mass * g * 1.6 || added >= 14) break;
                    var p = new Int3(side, y, z);
                    if (s.Has(p) || y < belly) continue;
                    foreach (int r in rots)
                    {
                        PlaceError e = Building.Place(s, p, Building.Make(s, jet, null, r), Claim.None);
                        if (e != PlaceError.None) { errors[e] = errors.GetValueOrDefault(e) + 1; continue; }
                        added++;
                        st = StructureStats.Compute(s);
                        break;
                    }
                }
        v.ApplyEdits();
        GD.Print($"  (setup: {added} lift jets added beside {near} ({rots.Length} turns push up; refused: {string.Join(", ", errors.Select(e => $"{e.Key} {e.Value}"))}): up thrust {up:F0} -> {Up():F0} for a mass of {st.Mass:F1} at {g:F1} m/s²)");
    }

    /// <summary>
    /// The ship (<see cref="Ship"/>) and the sleeper at its controls: out of the cryopod first, if still in it; then walked to it and
    /// boarded as a player would where a straight walk gets there, else SETUP SHORTCUT (printed): sat in its seat (on an islet with no
    /// flat ground for it, it stands on the nearest, over the water).
    /// </summary>
    public IEnumerable<int> Aboard()
    {
        foreach (int x in Ship(_ => { })) yield return x;
        if (Game.PodOf(Game.Local) is { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x; // out of the cryopod first
        var play = new Playthrough(Game);
        Vector3 from = play.WalksFrom(Game.Survivor.WorldFeet), seat = _ship.Body.InParentPoint(_ship.Seat.Value).ToGodot();
        if (Game.Survivor.Seated == _ship || play.Walkable(from, seat))
            foreach (int x in Board(_ship)) yield return x;
        else if (Game.Survivor.Sit(_ship))
            GD.Print($"  (setup: sat in the {_ship.Name}'s seat at {seat}: no straight walk gets there from {from}, {from.DistanceTo(seat):F0} m off (water or a drop on the way))");
        if (Game.Survivor.Seated != _ship) throw new InvalidOperationException($"harness: the sleeper never reached the ship's controls on {Game.Zone.Name}");
    }

    /// <summary>Up off the ground the sleeper is on into its orbit, seated in the ship, clear of the band and stopped there.</summary>
    public IEnumerable<int> ToOrbit()
    {
        if (Game.InOrbit) yield break;
        foreach (int x in Aboard()) yield return x;
        foreach (int x in Climb()) yield return x;
        if (!Game.InOrbit) throw new InvalidOperationException($"harness: the climb off {Game.Zone.Name} never crossed into orbit ({_ship.AboveGround:F0} m up, lift margin {_ship.Stats?.LiftMargin:F0} kN)");
    }

    /// <summary>Up into orbit and a fold to a star in the drive's reach.</summary>
    public IEnumerable<int> FoldTo(int star)
    {
        foreach (int x in ToOrbit()) yield return x;
        var galaxy = Flight.Stars.Galaxy;
        _ship.Power.ShieldsOn = false;
        Flight.Target = JumpTarget.ToStar(star);
        Charge(_ship);
        // The fold drive's own entry: null once it spools, else what stops it.
        foreach (int x in Through(Flight.FoldTo(star), $"the fold to {galaxy.Name(star)}")) yield return x;
        if (Flight.StarHere != star) throw new InvalidOperationException($"harness: the fold arrived round star {Flight.StarHere}, not {star}");
    }

    /// <summary>To a body of the system the sleeper is in: up to orbit if on the ground, a warp to it, down through its crossing, set down on its ground (<see cref="SetDown"/>), and out onto it beside the ship. A <paramref name="pad"/> given is where it is set down (the world turns: the ground under its crossing is another each time).</summary>
    public IEnumerable<int> Arrive(Orbiter body, Vector3? pad = null)
    {
        foreach (int x in ToOrbit()) yield return x;
        foreach (int x in WarpSpeed(_ship, body)) yield return x;
        foreach (int x in Through(Flight.Warp(body), $"the warp to {Charts.Tidy(body.Name)}")) yield return x;
        Game.Controls.ReleaseAll();
        OrbitZone o = Game.Orbit;
        Celestial c = WorldManager.CelestialOf(o, body) ?? throw new InvalidOperationException($"harness: the warp to {Charts.Tidy(body.Name)} arrived in {Game.Zone.Name}, which doesn't hold it");
        foreach (int x in UntilUp(o, c)) yield return x;
        if (Flight.Here != c || !c.Surface.Arrived) throw new InvalidOperationException($"harness: {c.Name}'s globe and ground never came up");
        foreach (int x in Descend(c, _ship)) yield return x;
        if (Game.Zone != c.Surface) throw new InvalidOperationException($"harness: the descent onto {c.Name} never crossed onto its ground ({c.Height(_ship.Body.InParentPosition.ToGodot()):F0} m up, in {Game.Zone.Name})");
        foreach (int x in SetDown(_ship, pad ?? Pad(_ship.Body.InParentPosition.ToGodot(), 40f))) yield return x;
        foreach (int x in StepOut(_ship, 7f)) yield return x;
        foreach (int x in Until(() => Game.WorldStanding)) yield return x; // (what is only drawn round them, places and the roads' tiles, is made on workers too: a waking waits for it, a landing doesn't)
    }

    /// <summary>
    /// Flat, dry ground for a ship near a point, flat under its whole hull and for a walk round it (on a canyon's rim it would rest out of
    /// the sleeper's reach, on a frozen sea's bed under the ice; on a mesa's top no wider than itself the sleeper stepping out of it walks
    /// off the edge): the first found ringing out from this far (<see cref="Playthrough.FlatSpot"/>).
    /// </summary>
    public Vector3 Pad(Vector3 near, float distance, float angle = 0f) => new Playthrough(Game).FlatSpot(near, distance, angle, span: 20f);

    /// <summary>Where a vessel was last set down (<see cref="SetDown"/>).</summary>
    public Vector3 LastPad { get; private set; }

    /// <summary>
    /// SETUP SHORTCUT (printed): a vessel come down through a world's crossing set down on its gear on the ground at a pad, cleared
    /// for it (<see cref="Playthrough.ClearPad"/>), its heading kept, and held there till the ground's collision round it is built (a
    /// minute at most by the clock: it is built on workers a loaded machine slows). Landing by flight is LandingTest's alone.
    /// </summary>
    public IEnumerable<int> SetDown(Vessel v, Vector3 pad)
    {
        LastPad = pad;
        Game.Controls.ReleaseAll();
        float from = v.AboveGround;
        foreach (int x in Playthrough.ClearPad(v.Zone, pad, v.Structure)) yield return x;
        v.Controller.PlaceLanded(v.Body, pad.ToNumerics() + N.Vector3.UnitY * v.Body.Shape.FeetBelowOrigin, MathX.Heading(v.Body.InParentRotation));
        v.Binding.Teleport();
        GD.Print($"  (setup: the {v.Name} set down on its gear at {pad}, from {from:F0} m up: the landing is LandingTest's)");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !Game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true)) yield return 0;
        v.Settle(); // on the ground's own collision, now that it is built
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    // ---- The steps of a trip, shared by every test that travels -----------------------------------------------------------------

    /// <summary>Walks up to a vessel's seat and takes it; set down out of reach (on a ledge over the sleeper), its stand is moved to flat ground by them first (a setup shortcut, printed).</summary>
    public IEnumerable<int> Board(Vessel v)
    {
        if (Game.Survivor.Seated == v) yield break;
        foreach (int x in _pilot.Board(v)) yield return x;
        if (Game.Survivor.Seated == v || v.Stand is not N.Vector3 stood) yield break;
        Vector3 spot = Pad(Game.Survivor.WorldFeet, 30f);
        foreach (int x in Playthrough.ClearPad(v.Zone, spot, v.Structure)) yield return x;
        v.Stand = new N.Vector3(spot.X, Game.Zone.Grounds.Natural(spot.X, spot.Z) + v.Body.Shape.FeetBelowOrigin + 0.1f, spot.Z);
        GD.Print($"  (setup: the {v.Name} stood out of reach at {stood.ToGodot()}: its stand moved to flat ground at {spot})");
        foreach (int x in _drive.Wait(10)) yield return x;
        foreach (int x in _pilot.Board(v)) yield return x;
    }

    /// <summary>
    /// At the controls, up off the ground into orbit: Space held till it crosses (150 s at most), on till clear of the band (60 s)
    /// and six seconds more, then stopped. <paramref name="each"/> runs once a tick on the way up. A climb that stalls or never
    /// crosses says why for every caller, in its own lines (<see cref="ClimbStall"/>); that it didn't cross is the caller's to fail.
    /// </summary>
    public IEnumerable<int> Climb(Action each = null)
    {
        Game.Controls.Hold(Key.Space);
        var watch = new ClimbStall(Game);
        for (int i = 0; i < 60 * 150 && !Game.InOrbit; i++)
        {
            each?.Invoke();
            watch.Tick();
            yield return 0;
        }
        if (!Game.InOrbit) foreach (int x in watch.End()) yield return x;
        for (int i = 0; i < 60 * 60 && Game.InOrbit && Flight.Band < 1f; i++) { each?.Invoke(); yield return 0; }
        for (int i = 0; i < 60 * 6 && Game.InOrbit; i++) { each?.Invoke(); yield return 0; }
        Game.Controls.ReleaseAll();
        if (Game.InOrbit) foreach (int x in _pilot.Stop()) yield return x;
    }

    /// <summary>SETUP SHORTCUT (printed): the bank filled for a jump. A spool takes most of it, and a T1 generator is a minute or two making the next.</summary>
    public static void Charge(Vessel v)
    {
        GD.Print($"  (setup: the {v.Name}'s bank filled for the jump, from {v.Power.ChargeMJ:F0} to {v.Power.CapacityMJ:F0} MJ)");
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    /// <summary>Ready to warp: its spool's charge (<see cref="Charge"/>), and a short-range warp (a body of the world you are round) goes from speed: W held, nose first, till past the speed it needs (20 s at most), and left held through the spool.</summary>
    static Vector3 Forward(Vessel v) => N.Vector3.Transform((v.PilotBasis * Vector3.Forward).ToNumerics(), v.Body.InParentRotation).ToGodot();

    public IEnumerable<int> WarpSpeed(Vessel v, Orbiter body)
    {
        Charge(v);
        if (!Flight.Route(body).Short)
        {
            // SETUP SHORTCUT (printed): a warp winds up pointed at where it goes, and a T1 held still (owner, 21 Dec). The pilot's
            // seat is turned onto the target and the craft held still, its top kept as near as it goes. Flying round onto it at the
            // stick is WarpTest's (WindUp: a T1 turned onto its target by the pilot, let go, warps), and so is the wind-up stopping when
            // the hull is turned off or nudged.
            // Hands off first, the stick let back to the middle (it dies away over half a second): a turn cut short leaves it over,
            // and it would turn the craft straight off what it was set on.
            Game.Controls.ReleaseAll();
            for (int i = 0; i < 45; i++) yield return 0;
            PlanetSurface.Skies.StarSystem model = Flight.SystemHere;
            D3 d = model.Position(body, Game.DaysIn(model)) - Spaceflight.ToSystem(Game.Orbit, v.Body.InParentPosition);
            Vector3 to = N.Vector3.Transform(new N.Vector3((float)d.X, (float)d.Y, (float)d.Z), N.Quaternion.Conjugate(Spaceflight.WorldToSystem(Game.Orbit))).ToGodot().Normalized();
            Basis hull = new Basis(v.Body.InParentRotation.ToGodot()), seat = v.Flight.State.Seat;
            Vector3 top = hull * seat * Vector3.Up, up = top - to * top.Dot(to);
            if (up.LengthSquared() < 1e-4f) up = to.Cross(hull * seat * Vector3.Right);
            Basis seatWorld = Basis.LookingAt(to, up.Normalized());
            N.Quaternion turned = (seatWorld * seat.Inverse()).Orthonormalized().GetRotationQuaternion().ToNumerics();
            float off = Mathf.RadToDeg(Forward(v).AngleTo(to));
            Game.Controls.ReleaseAll();
            v.Body.InParentRotation = turned;
            v.Body.InParentVelocity = N.Vector3.Zero;
            v.Body.InParentAngularVelocity = N.Vector3.Zero;
            ShipHandling.Handling.FlightState st = v.Flight.State;
            (st.Orientation, st.Velocity, st.AngularVelocity, st.Cruise) = (new Basis(turned.ToGodot()), Vector3.Zero, Vector3.Zero, false);
            v.Flight.State = st;
            v.Binding.Teleport();
            yield return 0;
            GD.Print($"  (setup: the {v.Name} turned {off:F0}° onto {Charts.Tidy(body.Name)} and held still for the warp: the turning is WarpTest's)");
            if (Flight.WarpHold(v, body) is string hold) GD.Print($"  (setup: still {hold} after the turn: {Flight.HoldSeen})");
            yield break;
        }
        Game.Controls.Hold(Key.W);
        for (int i = 0; i < 60 * 20 && v.Body.InParentVelocity.Length() < Flight.Warping.ShortRangeSpeed + 2f; i++) yield return 0;
    }

    /// <summary>
    /// A tick each till something made on the workers is done, four minutes at most by the clock: headless, the game's ticks pass
    /// many times faster than the clock the workers keep, so four minutes of ticks were up in under one while a world was still being made.
    /// </summary>
    static IEnumerable<int> Until(Func<bool> made)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!made() && clock.Elapsed.TotalMinutes < 4) yield return 0;
    }

    /// <summary>A tick each while a jump runs: its tunnel holds till the world it goes to is made (<see cref="Until"/>).</summary>
    public static IEnumerable<int> Jumping(Slice.Orbit.Jump j) => Until(() => !j.Running);

    /// <summary>The jump under way, waited through (<see cref="Jumping"/>), and a second after it ends.</summary>
    public IEnumerable<int> UntilJumped()
    {
        foreach (int x in Jumping(Flight.Jumping)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
    }

    /// <summary>A jump spooled (null: no refusal) and waited through to its arrival.</summary>
    IEnumerable<int> Through(string refused, string what)
    {
        if (refused != null) throw new InvalidOperationException($"harness: {what} won't spool: {refused}");
        foreach (int x in UntilJumped()) yield return x;
        if (Flight.Jumping.Now != Slice.Orbit.Jump.Stage.Done) throw new InvalidOperationException($"harness: {what} ended {Flight.Jumping.Now}: {Flight.Jumping.Trouble}");
    }

    /// <summary>Waits (<see cref="Until"/>) for a body to be the one below, its globe painted and its ground arrived.</summary>
    public IEnumerable<int> UntilUp(OrbitZone o, Celestial c) => Until(() => Flight.Here == c && c.Ready && c.Surface.Arrived);

    /// <summary>
    /// Down onto a body from over it: turned upright over the point under it, nose north (again, twice at most, while more than
    /// 20° off), then sinking at a pace it can stop from till the crossing hands it to the ground (150 s at most), or till
    /// <paramref name="until"/> holds. <paramref name="each"/> runs once a tick on the way down.
    /// </summary>
    public IEnumerable<int> Descend(Celestial c, Vessel v, Action each = null, Func<bool> until = null)
    {
        float Off() => Mathf.RadToDeg(N.Vector3.Transform(N.Vector3.UnitY, v.Body.InParentRotation).ToGodot().AngleTo((v.Body.InParentPosition.ToGodot() - c.Centre).Normalized()));
        for (int turns = 0; turns < 3 && (turns == 0 || Off() > 20f); turns++)
        {
            var (x0, z0) = c.Under(v.Body.InParentPosition.ToGodot());
            N.Quaternion toWorld = N.Quaternion.Normalize(c.Turn * c.Map.Frame(x0, z0));
            foreach (int x in _pilot.TurnTo(v, N.Vector3.Transform(-N.Vector3.UnitZ, toWorld).ToGodot(), N.Vector3.Transform(N.Vector3.UnitY, toWorld).ToGodot())) yield return x;
        }
        int crossings = Flight.Crossings.Count;
        for (int i = 0; i < 60 * 150 && Flight.Crossings.Count == crossings && until?.Invoke() != true; i++)
        {
            Game.Controls.Hold(Key.Ctrl, -v.Body.InParentVelocity.ToGodot().Dot((v.Body.InParentPosition.ToGodot() - c.Centre).Normalized()) < 40f);
            each?.Invoke();
            yield return 0;
        }
        Game.Controls.ReleaseAll();
    }

    /// <summary>
    /// Turned upright, as a pilot would before climbing (a stop noses it along its way): its roof to the map's up on a surface, away
    /// from the body below in orbit, its nose kept on its heading (again, twice at most; not at all while within 20°).
    /// </summary>
    public IEnumerable<int> Upright(Vessel v)
    {
        Vector3 Up() => Game.InOrbit ? (v.Body.InParentPosition.ToGodot() - Flight.Here.Centre).Normalized() : Vector3.Up;
        Vector3 Roof() => MathX.Rotate(v.Body.InParentRotation, N.Vector3.UnitY).ToGodot();
        for (int turns = 0; turns < 3 && Mathf.RadToDeg(Roof().AngleTo(Up())) > 20f; turns++)
        {
            Vector3 up = Up(), nose = MathX.Rotate(v.Body.InParentRotation, -N.Vector3.UnitZ).ToGodot();
            float along = nose.Dot(up);
            if (MathF.Abs(along) > 0.98f) nose = -Roof() * MathF.Sign(along); // nosed straight down or up: pitched level, its roof leads
            foreach (int x in _pilot.TurnTo(v, (nose - up * nose.Dot(up)).Normalized(), up)) yield return x;
        }
    }

    /// <summary>Landed on its gear near a point, cleared for it (<see cref="Playthrough.ClearPad"/>), as a pilot would, and once more on flat ground near where it stands if it bounced off. <paramref name="each"/> runs once a tick of the landing.</summary>
    public IEnumerable<int> Land(Vessel v, Vector3 pad, Action each = null)
    {
        for (int tries = 0; tries < 2 && v.Controller?.Frozen != true; tries++)
        {
            if (tries > 0) pad = Pad(v.Body.InParentPosition.ToGodot(), 30f);
            foreach (int x in Playthrough.ClearPad(v.Zone, pad, v.Structure)) yield return x;
            foreach (int x in _pilot.Land(v, pad))
            {
                each?.Invoke();
                yield return x;
            }
            foreach (int x in _drive.Wait(40)) yield return x;
        }
    }

    /// <summary>Up out of the seat and at a walk onto the ground off the vessel's right side, this far out; <paramref name="to"/> is told where, once standing.</summary>
    public IEnumerable<int> StepOut(Vessel v, float off, Action<Vector3> to = null)
    {
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        Vector3 there = v.Body.InParentPosition.ToGodot() + MathX.Rotate(v.Body.InParentRotation, N.Vector3.UnitX).ToGodot() * off;
        there.Y = Game.Zone.Grounds.Natural(there.X, there.Z);
        to?.Invoke(there);
        foreach (int x in _drive.WalkTo(there, 0.8f, 40f, sprint: false, dig: false, hop: false)) yield return x;
    }

    // ---- Sleepers and saves ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// Another sleeper (ARCHITECTURE.md rule 4) woken by the game's own <see cref="Game.Game.AddSleeper"/> in their own cryopod, then set
    /// at a point of any world in play (<see cref="MoveSleeper"/>): on its ground, held there till the ground's collision round them is
    /// built (a minute at most by the clock), or where they are put in an orbit's space. <paramref name="made"/> is given them.
    /// </summary>
    public IEnumerable<int> AddSleeper(WorldKey world, Vector3 at, Action<Slice.Player.Sleeper> made)
    {
        SurfaceZone zone = Game.Worlds.AllZones().FirstOrDefault(z => Game.Worlds.WorldKeyOf(z) == world)
            ?? throw new InvalidOperationException($"harness: no world {world} in play to add a sleeper to");
        Slice.Player.Sleeper s = Game.AddSleeper();
        GD.Print($"  (harness: sleeper {Game.Sleepers.Count} woke in cryopod {Game.PodOf(s).Slot + 1})");
        Vector3 feet = MoveSleeper(s, zone, at);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (zone is not OrbitZone && clock.Elapsed.TotalSeconds < 60 && !zone.Streamer.ReadyAround(feet, 1, needCollision: true))
        {
            if (s.Body.WorldFeet.Y < feet.Y - 1f) s.Body.PlaceOutside(feet.ToNumerics());
            yield return 0;
        }
        made(s);
    }

    /// <summary>
    /// A sleeper set at a point of a world in play: on its ground under the point, or at the point in an orbit's space, held there.
    /// Into another world by the game's one <see cref="Handover.Move"/> (a printed setup shortcut, as no crossing goes there). Their feet.
    /// </summary>
    public Vector3 MoveSleeper(Slice.Player.Sleeper s, SurfaceZone to, Vector3 at)
    {
        Vector3 feet = to is OrbitZone ? at : to.Grounds.NaturalAt(at.X, at.Z) + Vector3.Up * 0.2f;
        s.Body.PlaceOutside(s.Body.WorldFeet.ToNumerics()); // out of any seat or cabin, where they stand
        if (s.Body.Zone != to)
        {
            GD.Print($"  (harness: shortcut, sleeper {Game.Sleepers.TakeWhile(x => x != s).Count() + 1} moved from {s.Body.Zone.Name} to {to.Name} by Handover.Move)");
            Handover.Move(s.Body.Zone, to, s.Body, null, feet.ToNumerics(), N.Quaternion.Identity, N.Vector3.Zero);
        }
        s.Body.PlaceOutside(feet.ToNumerics());
        GD.Print($"  (harness: sleeper {Game.Sleepers.TakeWhile(x => x != s).Count() + 1} set at {feet} in {to.Name})");
        return feet;
    }

    /// <summary>The game saved and loaded again. Fails loudly: the game has no saves until root-fix task T3.3b.</summary>
    public IEnumerable<int> SaveAndReload() => throw new NotImplementedException("Harness.SaveAndReload: the game has no saves until root-fix task T3.3b");

    // ---- What a structure's body holds ----------------------------------------------------------------------------------------

    /// <summary>
    /// What hangs on the body of every structure of every world in play, its collision shapes and its cabin, and what each draws: one
    /// <see cref="Drawn"/>, by the one root of the drawn world its body is in, whatever holds the structure, where its body is.
    /// And one for one: nothing hangs in the drawn world whose structure is gone, and none is gone whose structure stands. The same of every
    /// bag and device: its one body in the space of what holds it, and its one look by what holds it, both where it lies.
    /// </summary>
    public static void Gathered(Game.Game game)
    {
        List<SurfaceZone> worlds = game.Worlds.AllZones().Where(z => z.IsNodeReady()).ToList();
        List<Vessel> all = worlds.SelectMany(z => z.Vessels).ToList();
        List<(SurfaceZone World, IPlaced Thing, string Name)> placed = worlds.SelectMany(z => z.Loot.All.Where(l => l.Kind == LootKind.Bag).Select(l => (z, (IPlaced)l, l.Name)).Concat(z.Devices.Select(d => (z, (IPlaced)d, d.Label)))).ToList();
        IEnumerable<Node> Hung(Node by) => by.GetChildren().Where(n => !n.IsQueuedForDeletion()).SelectMany(n => n is Drawn ? Hung(n).Prepend(n) : by is Drawn ? Enumerable.Empty<Node>() : new[] { n });
        static float Off(Transform3D a, Transform3D b) => a.Origin.DistanceTo(b.Origin) + a.Basis.X.DistanceTo(b.Basis.X) + a.Basis.Y.DistanceTo(b.Basis.Y);
        static bool Stands(Node n) => GodotObject.IsInstanceValid(n) && !n.IsQueuedForDeletion();
        HashSet<Node> drawn = all.Select(v => v.Drawn).Append(game.Console).Concat(placed.Select(p => p.Thing.Drawn)).Concat(game.Sleepers.Select(s => s.Body?.Binding.Drawn)).ToHashSet<Node>();
        List<string> loose = all.SelectMany(v => v.Node.GetChildren().Where(n => n is not CollisionShape3D && n != v.Cabin).Select(n => $"{n.Name} ({n.GetType().Name}) on {v.Name}'s body"))
            .Concat(all.Where(v => !Stands(v.Drawn)).Select(v => $"{v.Name} stands, but what it draws is gone"))
            .Concat(all.Where(v => GodotObject.IsInstanceValid(v.Drawn) && v.Drawn.GetParent() != v.Zone.DrawnRoot).Select(v => $"what {v.Name} draws, not by its own world's root"))
            .Concat(all.Where(v => GodotObject.IsInstanceValid(v.Drawn) && Off(v.Drawn.Transform, GodotMath.WorldTransformOf(v.Body)) + Off(v.Node.GlobalTransform, GodotMath.TransformOf(v.Body)) > 0.01f)
                .Select(v => $"what {v.Name} draws {Off(v.Drawn.Transform, GodotMath.WorldTransformOf(v.Body)):F2} off its body, its node {Off(v.Node.GlobalTransform, GodotMath.TransformOf(v.Body)):F2}"))
            .Concat(worlds.SelectMany(z => Hung(z.DrawnRoot)).Where(n => !drawn.Contains(n)).Select(n => $"{n.Name} ({n.GetType().Name}), hung in the drawn world for nothing that stands")).ToList();
        int wrecks = all.Count(v => v.IsWreck), bases = all.Count(v => v.IsBase && !v.IsWreck);
        Check(all.Count > 0 && loose.Count == 0,
            $"a structure's body holds only its shapes and its cabin, and what it draws hangs by the root of the drawn world it is in, where it is, one for one ({bases} bases, {wrecks} wrecks and {all.Count - bases - wrecks} craft looked at, {all.Count(v => v.Body.Frame != null)} held by another; {(loose.Count == 0 ? "nothing amiss" : $"{loose.Count} amiss: {string.Join(", ", loose.Take(6))}")})");
        HashSet<Node> bodies = all.Select(v => (Node)v.Node).Concat(placed.Select(p => p.Thing.Collider)).ToHashSet();
        List<string> amiss = placed.Where(p => !Stands(p.Thing.Collider) || !Stands(p.Thing.Drawn)).Select(p => $"{p.Name}'s {(Stands(p.Thing.Drawn) ? "body" : "look")} is gone")
            .Concat(placed.Where(p => Stands(p.Thing.Collider) && Stands(p.Thing.Drawn)).Where(p => p.Thing.Collider.GetParent() != (Node)(p.Thing.HeldBy == null ? p.World : p.Thing.HeldBy.Cabin)
                || p.Thing.Drawn.GetParent() != (p.Thing.HeldBy == null ? p.World.DrawnRoot : p.Thing.HeldBy.Drawn)
                || Off(p.Thing.Drawn.Transform, p.Thing.At) + Off(p.Thing.Collider.Transform, p.Thing.At) > 0.01f).Select(p => $"{p.Name} at {p.Thing.At.Origin}, its body or its look not there by what holds it"))
            .Concat(worlds.SelectMany(z => z.GetChildren().OfType<StaticBody3D>()).Where(b => Stands(b) && b.CollisionLayer is 0 or Layers.Props && !bodies.Contains(b)).Select(b => $"{b.Name}, a body of nothing that stands")).ToList();
        Check(amiss.Count == 0, $"a thing set down has one body, in the space of what holds it, and one look, by what holds it, both where it lies ({placed.Count} looked at; {(amiss.Count == 0 ? "nothing amiss" : $"{amiss.Count} amiss: {string.Join(", ", amiss.Take(6))}")})");
    }

    // ---- The world probe ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The world probe (ARCHITECTURE.md 8): every system of a world is present (made: nothing of a kind is the same system holding
    /// empty data, never none), attached (acting on this world, not another) and ready (set up for this world and running).
    /// One check a system, through the shared <see cref="Checks"/>. What a world's ground carries (its planet, terrain, sky and the
    /// rest) is there wherever its facts say it has ground; every other system is there on every world, space too. What is the view's
    /// (rule 12: the howl and what the eye is closed in by, heard, and the camera) hangs in no world: it is attached to the one it reads.
    /// </summary>
    public void Probe(SurfaceZone w)
    {
        Game.Game g = Game;
        string on = $"the world probe on {Here()} ({w.Name})";
        void Sys(string name, object system, bool ready = true, bool attached = true) =>
            Check(system != null && attached && ready, $"{on}: {name} {(system == null ? "missing" : !attached ? "not attached to this world" : !ready ? "not ready" : "present, attached and ready")}");
        // A node system: running in the tree, and under this world.
        void Part(string name, Node n, bool ready = true) => Sys(name, n, ready && n?.CanProcess() == true, n != null && w.IsAncestorOf(n));
        // The view's: running in the tree, and reading this world.
        void Seen(string name, Node n, Func<SurfaceZone> reads) => Sys(name, n, n?.CanProcess() == true, n != null && reads() == w);
        // A missing system throws (ARCHITECTURE.md 8): the probe reports it as missing.
        static object Of(Func<object> read)
        {
            try { return read(); }
            catch (InvalidOperationException) { return null; }
        }

        Sys("the world itself", w, w.Arrived && w.CanProcess() && w.Visible, g.Survivor.Zone == w && w.Camera == g.Camera);
        Check(w.HasGround == w is not OrbitZone && (w.HasGround || !w.HasAir && !w.HasLife && !w.HasWater),
            $"{on}: its facts: ground {w.HasGround}, air {w.HasAir} ({w.Oxygen:F0}% oxygen, breathable {w.Breathable}), life {w.HasLife}, water {w.HasWater}");
        if (w.HasGround)
        {
            Sys("its planet", w.Planet);
            Part("terrain streaming", w.Streamer, w.Streamer?.ReadyAround(g.Survivor.WorldFeet, 1, needCollision: true) == true);
            Part("sky", w.Sky);
            Part("sky light", w.Light);
            Sys("ground", w.Grounds.Of(g.Survivor.WorldFeet));
            Sys("stuck-safety", w.Stuck);
            Sys("terrain edits", w.Edits);
            Sys("water", w.Water);
            Part("places layer", w.Pois, w.Pois?.Built == true);
            Part("infrastructure", w.Infra, w.Infra is { Planned: true, Built: true });
            Part("underwater view", w.Underwater);
        }
        Sys("physics", Of(() => w.Physics));
        Part("physics host", Of(() => w.Host) as Node);
        Part("weather", Of(() => w.Weather) as Node);
        Sys("weather sim", Of(() => w.Weather.Sim));
        Sys("weather bridge", Of(() => w.Weather.Bridge));
        Part("wildlife", Of(() => w.Wildlife) as Node);
        Sys("wildlife sim", Of(() => w.Wildlife.Sim));
        Part("loot", Of(() => w.Loot) as Node, w.Loot is { BodyAt: not null, DrawnOf: not null });
        Sys("placement", Of(() => w.Placement));
        Part("blood", Of(() => w.Blood) as Node);
        Part("debris", Of(() => w.Dust) as Node);
        Part("gibs", Of(() => w.Gibs) as Node);
        Part("sound effects", Of(() => w.Sfx) as Node);
        Part("places", Of(() => w.Places) as Node);
        if (w.HasGround) Sys("place fauna", Of(() => w.Places.Fauna)); // (from its roster, on every world with ground: space has none)
        Part("ruin loot", Of(() => w.RuinLoot) as Node);
        Part("hulks", Of(() => w.Hulks) as Node);
        Part("sky traffic", Of(() => w.Traffic) as Node);
        Part("caves", Of(() => w.Caves) as Node);
        Part("underworld", Of(() => w.Underworld) as Node);
        Part("block doors", Of(() => w.Doors) as Node);
        Part("force fields", Of(() => w.Fields) as Node);
        Sys("sleeper tool", g.Tool, attached: g.Tool?.Zone == w);
        Sys("build tool", g.Builder, attached: g.Builder?.Zone == w);
        Sys("suit", g.Suit, attached: g.Suit?.Zone == w);
        Part("hover bikes", Of(() => w.Bikes) as Node);
        Part("arms", Of(() => w.Arms) as Node);
        Part("creature bodies", w.Wildlife.Bodies);
        Part("shots", Of(() => w.Arms.Flashes) as Node);
        Seen("wind howl", g.Howl, () => g.Howl.World());
        Seen("exposure", g.Exposure, () => g.Exposure.World());
        Seen("camera", g.Camera, () => g.Drawn);
    }
}
