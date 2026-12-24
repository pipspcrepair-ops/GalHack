using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A world's lone trader or scout (owner, 15 Nov). First the generator on its own: many rolls of both roles at
/// random gravities, each built only of the catalogue's blocks as a player builds, passing the player's blueprint
/// validation and flight standards (lift, push, brake, slide, turn, power, fuel) with a positive lift margin, in the
/// Freeholder look, never a stock blueprint; losing a thruster costs it what it would cost a player. Then on a fresh
/// random start world whose own roll gives it a ship (settled, with two stops or more; rolled again while it gives none, or not the role
/// --role asks for): the ship comes in from the sky and lands by its home, generated, flying under its own thrust between at least three places and
/// landing at one, above the ground and clear of structures, its lights on at night; shot at, it runs; destroyed, it
/// leaves a wreck with its cargo; and what it costs stays within the frame budget.
///
/// Run: test-q.ps1 -Project prototypes/slice -Scene res://tests/SkyshipTest.tscn [-Extra --role=scout,--minspec=1,--pure]
/// </summary>
public partial class SkyshipTest : Node
{
    const int WatchdogMinutes = 40;
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Dictionary<string, string> _args = new();

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            int eq = arg.IndexOf('=');
            _args[eq > 2 ? arg[2..eq] : arg.TrimStart('-')] = eq > 2 ? arg[(eq + 1)..] : "1";
        }
        // The minimum-spec stand-in: four of the machine's cores.
        MinSpec.Apply(_args);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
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


    IEnumerable<int> Scenario()
    {
        Rolls(GameData.Shared);
        if (_args.ContainsKey("pure")) yield break;
        foreach (int x in InWorld()) yield return x;
    }

    // ---- The generator --------------------------------------------------------------------------------

    static string Repo => Path.GetFullPath(Path.Combine(GameData.PrototypesRoot, ".."));

    void Rolls(GameData data)
    {
        Catalogue cat = data.Catalogue;
        var stock = BlueprintSet.All.Select(d => d.Make(cat)).Select(t => Blueprint.Load(t, cat, out _)).Where(s => s != null).ToList();
        var stockText = stock.Select(Blueprint.Save).ToHashSet();
        var stockNames = stock.Select(s => s.Name).ToHashSet();
        var rng = GalHack.Testing.Rolls.Of(nameof(Rolls));
        int rolls = int.TryParse(_args.GetValueOrDefault("rolls"), out int n) ? n : 10; // per body plan
        foreach (CraftRole role in new[] { CraftRole.Trader, CraftRole.Scout })
        foreach (CraftForm form in SmallCraft.FormsOf[role])
        {
            int made = 0, valid = 0, flies = 0, standards = 0, freeholder = 0, unlike = 0, roleParts = 0, balanced = 0, stands = 0;
            var sizes = new HashSet<int>();
            var pack = data.Items.Item("fuel-pack");
            var problems = new List<string>();
            long ms = 0;
            for (int i = 0; i < rolls; i++)
            {
                int seed = rng.Next();
                float g = 5f + (float)rng.NextDouble() * 10f;
                var clock = Stopwatch.StartNew();
                Structure s = SmallCraft.Roll(cat, role, CraftStyle.Freeholder, seed, g, out string short_, null, form);
                ms = Math.Max(ms, clock.ElapsedMilliseconds);
                if (s == null) { problems.Add($"seed {seed} g {g:F1}: no roll met its needs: {short_}"); continue; }
                made++;
                sizes.Add(s.BlockCount);
                // The player's blueprint validation: it saves and loads back whole, every block joined to the core.
                Structure back = Blueprint.Load(Blueprint.Save(s), cat, out List<string> errors);
                if (back != null) valid++;
                else problems.Add($"seed {seed}: {string.Join("; ", errors.Take(3))}");
                // Its flight mode lacks nothing, and its four numbers by the handling model meet the player's standards here.
                var missing = ModeFit.Missing(s, CoreMode.Flight, data.Handling, g);
                HandlingStats h = HandlingModel.Compute(new StructureVessel(s, data.Handling), new FlightConditions(g, true), data.Handling);
                StructureStats st = StructureStats.Compute(s);
                if (missing.Count == 0 && h.LiftMargin > 0f) flies++;
                else problems.Add($"seed {seed} g {g:F1}: missing {string.Join(", ", missing)}, lift margin {h.LiftMargin:F0} kN");
                float side = MathF.Min(h.Accel(Direction.Left), h.Accel(Direction.Right));
                string power = st.PowerFault(CoreMode.Flight, g);
                bool room = CraftNeeds.Default.FuelMJ(st, g) / (pack.FuelUnits * data.Power.FuelUnitMJ) * pack.VolumeSu <= st.StorageCapacity; // its fuel goes in its hold
                bool meets = h.UpwardThrust / h.Weight >= 1.3f && h.Accel(Direction.Forward) >= 5f && h.Accel(Direction.Back) >= 5f && side >= 2f
                             && h.Accel(Direction.Down) >= 2f && h.TurnRate >= data.Handling.Turning.Floor && power == null && room;
                if (meets) standards++;
                else problems.Add($"seed {seed} g {g:F1}: lift x{h.UpwardThrust / h.Weight:F2}, fwd {h.Accel(Direction.Forward):F1}, back {h.Accel(Direction.Back):F1}, side {side:F1}, down {h.Accel(Direction.Down):F1}, turn {h.TurnRate:F0}, power {power ?? "ok"}, its fuel {(room ? "fits" : "doesn't fit")}");
                // It stands on its feet: on flat ground they reach it before anything else on the ship does, and its weight is between them.
                var legs = new StructureVessel(s, data.Handling).Legs;
                float foot = legs.Length == 0 ? 0f : legs.Max(l => l.Hip.Y - l.Length), under = s.Blocks().Where(x => s.TypeOf(x.block).Function != "gear").SelectMany(x => s.CellsOf(x.pos, x.block)).Min(c => c.Y) - 0.5f;
                if (legs.Length >= 3 && foot < under && Between(legs, s)) stands++;
                else problems.Add($"seed {seed} g {g:F1}: {legs.Length} feet reaching {foot:F2}, the rest of it {under:F2}{(foot < under ? ", its weight not between them" : "")}");
                // Every exhaust faces open air, as the player's standards ask: all of its width, for five cells.
                bool open = s.Blocks().Where(x => s.TypeOf(x.block).IsThruster).All(x =>
                {
                    Dir away = Orientations.ToWorld(x.block.Rot, Dir.PosZ);
                    var cells = s.CellsOf(x.pos, x.block).ToList();
                    int face = cells.Max(c => Int3.Dot(c, away.Vec()));
                    return !cells.Any(c => Int3.Dot(c, away.Vec()) == face && Enumerable.Range(1, 5).Any(k => s.Has(c + away.Vec() * k)));
                });
                if (open) balanced++;
                else problems.Add($"seed {seed}: an exhaust is blocked");
                if (Freeholder(s)) freeholder++;
                else problems.Add($"seed {seed}: not in the Freeholder look");
                if (!stockText.Contains(Blueprint.Save(s)) && !stockNames.Contains(s.Name)) unlike++;
                int containers = st.Containers, masts = s.Blocks().Count(x => s.ShapeOf(x.block).Id == "cylinder");
                if (role == CraftRole.Trader ? containers >= 4 : masts >= 3) roleParts++;
                else problems.Add($"seed {seed}: {containers} containers, {masts} mast cells");
            }
            foreach (string p in problems.Distinct().Take(8)) GD.Print($"    {role} {form}: {p}");
            Check(made == rolls, $"{role} {form}: {made} of {rolls} rolls at random gravities (5 to 15 m/s²) met the needs (slowest {ms} ms)");
            Check(valid == made, $"{role} {form}: {valid} of {made} pass the player's blueprint validation (every block joined to the core, built as a player builds)");
            Check(flies == made, $"{role} {form}: {flies} of {made} lack nothing for Flight Mode, with a positive lift margin on their gravity");
            Check(standards == made, $"{role} {form}: {standards} of {made} meet the player's flight standards: lift 1.3x weight, push and brake 5, slide 2, down 2 m/s², the turn floor, the build rule's power, room for their fuel");
            Check(stands == made, $"{role} {form}: {stands} of {made} stand on their feet on flat ground, nothing else of them touching it");
            Check(balanced == made, $"{role} {form}: {balanced} of {made} have every exhaust facing open air, all its width for five metres");
            Check(freeholder == made, $"{role} {form}: {freeholder} of {made} in the Freeholder look (theirs, faded mismatched coats, grimy, patched, a hand-painted number)");
            Check(unlike == made, $"{role} {form}: {unlike} of {made} unlike every stock blueprint");
            Check(roleParts == made, $"{role} {form}: {roleParts} of {made} carry their role's parts ({(role == CraftRole.Trader ? "cargo pods of containers" : "a sensor mast")})");
            Check(sizes.Count >= Math.Min(Math.Max(rolls / 2, 2), 5), $"{role} {form}: rolls vary ({sizes.Count} different block counts, {sizes.Min()} to {sizes.Max()})");
        }
        Losses(data);
    }

    /// <summary>Whether its centre of mass, seen from above, is inside the outline of its feet.</summary>
    static bool Between(GearLeg[] legs, Structure s)
    {
        N.Vector3 sum = default;
        float total = 0f;
        foreach (var (p, b) in s.Blocks()) { float m = s.StatsOf(b).Mass; sum += s.CentreOf(p, b) * m; total += m; }
        N.Vector3 mid = sum / total;
        // It is outside if every foot lies to one side of some line through it.
        var ways = legs.Select(l => MathF.Atan2(l.Hip.Z - mid.Z, l.Hip.X - mid.X)).OrderBy(a => a).ToList();
        return Enumerable.Range(0, ways.Count).All(i => (i + 1 < ways.Count ? ways[i + 1] : ways[0] + MathF.Tau) - ways[i] < MathF.PI);
    }

    /// <summary>Theirs, its armour in at least three of the style's faded coats, all of them grimy, and a hull number stencilled on.</summary>
    static bool Freeholder(Structure s)
    {
        CraftStyle style = CraftStyle.Freeholder;
        var coats = new HashSet<uint>();
        bool grimy = true;
        int stencils = 0;
        foreach (var (_, b) in s.Blocks())
        {
            if (!s.TypeOf(b).IsArmor || s.TypeOf(b).Id == "glass-plated") continue; // glass is glazing, not livery
            foreach (ushort slot in new[] { b.Paint.PX, b.Paint.NX, b.Paint.PY, b.Paint.NY, b.Paint.PZ, b.Paint.NZ })
            {
                Paint p = s.Palette[slot];
                if (style.Coats.Contains(p.Base)) coats.Add(p.Base);
                grimy &= p.Grime >= style.GrimeLow;
                if (p.Stencil is >= (byte)'0' and <= (byte)'9') stencils++;
            }
        }
        return s.Claim == style.Claim && coats.Count >= 3 && grimy && stencils >= 4;
    }

    /// <summary>Losing a thruster costs it what it would cost a player: the handling model counts what's left.</summary>
    void Losses(GameData data)
    {
        float g = GalHack.Physics.Units.StandardGravity;
        Structure s = SmallCraft.Roll(data.Catalogue, CraftRole.Trader, CraftStyle.Freeholder, GalHack.Testing.Rolls.Of(nameof(Losses)).Next(), g);
        if (!Check(s != null, "a trader to shoot thrusters off")) return;
        HandlingStats Stats() => HandlingModel.Compute(new StructureVessel(s, data.Handling), new FlightConditions(g, true), data.Handling);
        foreach (Dir push in new[] { Dir.PosY, Dir.NegZ })
        {
            HandlingStats before = Stats();
            var (p, b) = s.Blocks().First(x => s.TypeOf(x.block).IsThruster && Orientations.ToWorld(x.block.Rot, Dir.NegZ) == push);
            BlockType t = s.TypeOf(b);
            s.Clear(p);
            HandlingStats after = Stats();
            Direction d = push == Dir.PosY ? Direction.Up : Direction.Forward;
            float lost = before.Thrust[(int)d] - after.Thrust[(int)d];
            Check(MathF.Abs(lost - t.Thrust) < 0.5f && after.Mass < before.Mass,
                $"a {t.Id} pushing {push.Name()} shot off: {lost:F0} kN of {d} thrust gone (its {t.Thrust:F0}), {before.Mass - after.Mass:F2} t lighter; lift margin {before.LiftMargin:F0} to {after.LiftMargin:F0} kN");
        }
    }

    // ---- On a start world -------------------------------------------------------------------------------

    /// <summary>Fresh worlds rolled at most for one whose own roll gives it a ship (of the role asked for).</summary>
    const int Tries = 6;

    IEnumerable<int> InWorld()
    {
        Skyship.WaitScale = 0.12f;
        // The ship's own cost is the main thread's time in it: a stall while the OS ran something else is not the ship's.
        if (PlanetSurface.FrameProbe.CyclesPerMs > 0) SkyTraffic.Clock = () => PlanetSurface.FrameProbe.Cycles() / PlanetSurface.FrameProbe.CyclesPerMs;
        CraftRole? role = _args.TryGetValue("role", out string r) && Enum.TryParse(r, true, out CraftRole asked) ? asked : null;
        var probe = new PlanetSurface.FrameProbe(this);
        var lacked = new List<string>();
        SkyTraffic sky = null;
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls())
        {
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            GD.Print($"-- world: {world} (the same again: --seed={world.Seed} --type={world.Kind}) --");
            sky = _game.Zone.Traffic;
            for (int i = 0; i < 3600 && !sky.Rolled; i++) yield return 0;
            if (sky.Missing != null || sky.Ship != null && (role == null || sky.Ship.Role == role)) break;
            lacked.Add($"{world}: {(sky.Ship != null ? $"a {sky.Ship.Role}" : $"none ({(_game.Zone.Planet.Reading.Settled ? "settled" : "unsettled")}, {sky.StopCount} stops)")}");
            if (lacked.Count >= Tries)
            {
                Fail($"SET-UP MISS, no world whose roll gives it {(role == null ? "a ship" : $"a {role}")} in {lacked.Count} ({string.Join("; ", lacked)})");
                yield break;
            }
            GD.Print($"  (rolled again: {lacked[^1]})");
            _game.QueueFree();
            yield return 0;
        }
        _game.Zone.Wildlife.Frozen = true;
        Skyship ship = sky.Ship;
        if (!Check(ship != null, $"its roll gives the world a ship (settled, {sky.StopCount} stops), and it is in the sky{(sky.Missing != null ? ": " + sky.Missing : "")}")) yield break;
        Vessel v = ship.Vessel;
        Structure s = v.Structure;
        // It comes in from where nobody sees it turn up, and lands by its home: it never stands there of a sudden.
        float Off() => MathX.Flat(v.Body.Position - _game.Zone.Places.NearestPoint(v.Body.Position.ToGodot()).ToNumerics()).Length();
        float farthest = MathF.Min(sky.RouteReach, 0.45f * (float)Math.Min(_game.Zone.Planet.Width, _game.Zone.Planet.Height));
        SkyPhase first = ship.Phase;
        float firstOff = Off(), firstUp = v.AboveGround, stride = 0f;
        PlanetSurface.Poi.PoiSite home = ship.Bound ?? ship.At;
        int overlaps = 0, looked = 0, landedClear = 0, came = 0, wraps = _game.Zone.Wraps;
        string overlapWhat = "";
        N.Vector3 was_ = v.Body.Position;
        for (; came < 60 * 60 * 8 && ship.Phase is not (SkyPhase.Landed or SkyPhase.Wrecked); came++)
        {
            yield return 0;
            if (_game.Zone.Wraps == wraps) stride = MathF.Max(stride, (v.Body.Position - was_).Length());
            (wraps, was_) = (_game.Zone.Wraps, v.Body.Position);
            if (came % 60 == 0 && ship.Phase is SkyPhase.Descending or SkyPhase.Approaching && Overlap(v, sky) is int n0)
            {
                looked++;
                if (n0 > 0) { overlaps += n0; overlapWhat = $"{ship.Phase} by {home?.Family.Name}"; }
            }
            if (came % 1800 == 0) GD.Print($"  coming in, {came / 60} s: {ship.Phase}, {Off():F0} m off, {v.AboveGround:F0} m up, {v.Body.Velocity.Length():F0} m/s");
        }
        Check(first == SkyPhase.Cruising && firstOff >= farthest * 0.98f && firstUp > 30f && stride < 2f && ship.Phase == SkyPhase.Landed && ship.At == home && ship.Landings == 1,
            $"it is seen flying in and lands by its home: {first} {firstOff:F0} m off (its stops lie within {farthest:F0}) and {firstUp:F0} m up as it turned up, {ship.Phase} by {ship.At?.Family.Name ?? "nowhere"} (bound for {home?.Family.Name}) {came / 60f:F0} s later, the most it moved in a tick {stride:F2} m");
        if (ship.Phase == SkyPhase.Landed && sky.Clear(v.Body.Position, v)) landedClear++;
        for (int i = 0; i < 60 && v.Stats == null; i++) yield return 0;
        GD.Print($"  (its world's ticks so far: {Slice.Surface.TickJobs.ByName})");
        GD.Print($"-- a {ship.Role}, {s.BlockCount} blocks, {v.Stats?.Mass:F1} t, top {v.Stats?.TopSpeed:F0} m/s, home {ship.At?.Family.Name}, trees up to {sky.Growth:F0} m --");
        Check(_game.Zone.Vessels.Count(x => x.Roles.Pilot == SkyTraffic.PilotName || x.Structure.Claim == CraftStyle.Freeholder.Claim) == 1, "one such ship on the world");
        Check(Freeholder(s) && BlueprintSet.All.All(d => d.Make(s.Catalogue) != Blueprint.Save(s)), "generated in the Freeholder style, no stock blueprint");
        Check(v.Stats is { CanLiftOff: true } && v.Stats.LiftMargin > 0f && v.MissingFor(CoreMode.Flight).Count == 0,
            $"on this world ({_game.Zone.Physics.Zone.Strength:F1} m/s²) it lacks nothing to fly: lift margin {v.Stats?.LiftMargin:F0} kN");
        Check(!s.Blocks().Any(b => s.TypeOf(b.block).Function is "turret" or "weapon"),
            "it carries no weapon: it never fires");
        Check(!v.Storage.IsEmpty, "its holds carry cargo and fuel");

        // Its lights by the time of day where it stands: the world's day there, which its lights follow, not the sky's at the eye.
        Slice.Surface.SurfaceZone z = _game.Zone;
        double Hour(bool highest) => Harness.SunHour(z, highest, v.Body.Position.ToGodot());
        float Daylight() => PlanetSurface.Skies.SkyRig.DaylightOf(z.ToSunAt(v.Body.Position.ToGodot()).Y);
        double noon = Hour(true), night = Hour(false);
        int Lit() => s.Blocks().Count(b => s.TypeOf(b.block).IsLight && !b.block.Off);
        Harness.TimeOfDay(z, night);
        for (int i = 0; i < 240 && !v.LightsOn; i++) yield return 0;
        Check(v.LightsOn && Lit() >= 4, $"its lights come on at night ({Lit()} lit, daylight {Daylight():F2} where it stands)");
        Harness.TimeOfDay(z, noon);
        for (int i = 0; i < 240 && v.LightsOn; i++) yield return 0;
        Check(!v.LightsOn && Lit() == 0, $"and go off by day (daylight {Daylight():F2} where it stands)");

        // Its business: under its own thrust between places, landing at them.
        var places = new HashSet<PlanetSurface.Poi.PoiSite>();
        if (ship.At != null) places.Add(ship.At);
        int shifts = _game.Zone.Wraps, flying = 0, thrusting = 0, under = 0;
        float jump = 0f, top = v.Stats?.TopSpeed ?? 70f;
        N.Vector3 last = v.Body.Position;
        var frames = new List<double>();
        var window = new List<double>();
        double skyMs = 0, skyWorst = 0;
        var skyTimes = new List<double>();
        int skyTicks = 0, collected = 0;
        double tookOff = double.NaN, landedWith = double.NaN, leastCharge = double.PositiveInfinity, leastHeld = 1, leastSupply = 1;
        SkyPhase lastPhase = ship.Phase;
        if (ship.Phase != SkyPhase.Landed) tookOff = v.Power.FuelUnits; // already off the ground when the watch began
        bool Done() => places.Count >= 3 && ship.Landings >= 2 && ship.Departures >= 2;
        for (int t = 0; t < 60 * 60 * 18 && !Done() && ship.Phase != SkyPhase.Wrecked; t++)
        {
            yield return 0;
            if (probe.LastMs > 0) frames.Add(probe.LastMs);
            if (probe.LastMs > 0 && t < Window) window.Add(probe.LastMs);
            // Nothing of the terrain's scatter through its hull: at every landing, and near the ground a second at a time.
            bool landing = lastPhase != SkyPhase.Landed && ship.Phase == SkyPhase.Landed;
            if (landing || t % 60 == 0 && ship.Phase is SkyPhase.Descending or SkyPhase.Rising or SkyPhase.Approaching or SkyPhase.Landed)
                if (Overlap(v, sky) is int n)
                {
                    looked++;
                    if (n > 0) { overlaps += n; overlapWhat = $"{ship.Phase} by {ship.At?.Family.Name}"; }
                }
            if (landing && sky.Clear(v.Body.Position, v)) landedClear++;
            if (sky.LastTickCollected) collected++; // the game's garbage collected in its tick: not its own work
            else
            {
                skyMs += sky.LastTickMs;
                skyWorst = Math.Max(skyWorst, sky.LastTickMs);
                skyTimes.Add(sky.LastTickMs);
                skyTicks++;
            }
            if (ship.At != null) places.Add(ship.At);
            // Its generator fuel, taking off and putting down, and its capacitor whenever it is aloft.
            if (lastPhase == SkyPhase.Landed && ship.Phase != SkyPhase.Landed && double.IsNaN(tookOff)) tookOff = v.Power.FuelUnits;
            if (lastPhase != SkyPhase.Landed && ship.Phase == SkyPhase.Landed && !double.IsNaN(tookOff) && double.IsNaN(landedWith)) landedWith = v.Power.FuelUnits;
            lastPhase = ship.Phase;
            if (ship.Phase != SkyPhase.Landed)
            {
                leastCharge = Math.Min(leastCharge, v.Power.ChargeMJ);
                leastHeld = Math.Min(leastHeld, v.Power.Held);
                leastSupply = Math.Min(leastSupply, v.Power.Supply);
            }
            if (ship.Phase != SkyPhase.Landed)
            {
                flying++;
                if (v.Flight.State.ThrustLocal.LengthSquared() > 1e-4f || v.Flight.Input.AnyThrust) thrusting++;
            }
            if (_game.Zone.Wraps == shifts) jump = MathF.Max(jump, MathX.Flat(v.Body.Position - last).Length()); // a tick it went round the map moved it a map
            shifts = _game.Zone.Wraps;
            last = v.Body.Position;
            if (v.AboveGround < -1f) under++;
            if (t % 1800 == 0) GD.Print($"  {t / 60} s: {ship.Phase}, {MathX.Flat(v.Body.Position - _game.Survivor.WorldFeet.ToNumerics()).Length():F0} m off, {v.AboveGround:F0} m up, {MathX.Flat(v.Body.Velocity).Length():F0} m/s; {places.Count} places, {ship.Departures} departures, {ship.Landings} landings");
        }
        Check(Done(), $"it flew between {places.Count} places ({string.Join(", ", places.Select(p => p.Family.Name))}): {ship.Departures} departures, {ship.Landings} landings at {string.Join(", ", ship.Visited.Select(p => p.Family.Name))}");
        Check(flying > 0 && thrusting > flying * 0.95f, $"under its own thrust: thrusters working {thrusting} of {flying} ticks aloft");
        Check(jump <= top * 1.6f / 60f + 0.5f, $"no jumps: the most it moved flat in a tick was {jump:F2} m (top speed {top:F0} m/s)");
        Check(under == 0 && ship.LeastClearance > 20f, $"above the ground: least {ship.LeastClearance:F0} m in cruise, {under} ticks under it");
        Check(looked > 0 && overlaps == 0, $"nothing passes through its hull: {overlaps} trees, rocks or crowns in it over {looked} looks near the ground{(overlaps > 0 ? $" ({overlapWhat})" : "")}");
        Check(landedClear == ship.Landings, $"every landing spot is clear of places, roads, roadside pieces and the scatter: {landedClear} of {ship.Landings}");
        for (int t = window.Count; t < Window; t++)
        {
            yield return 0;
            if (probe.LastMs > 0) window.Add(probe.LastMs);
        }
        Report("the ship flying", window);
        GD.Print($"  (the ticks by now: {Slice.Surface.TickJobs.ByName})");
        Check(landedWith < tookOff, $"its generators burn the fuel in its hold as it flies: {tookOff:F0} fuel units at take-off, {landedWith:F0} on landing");
        // (Pushing several ways at once can ask more than its bank gives: its pushes ease then, never its lift.)
        Check(leastCharge > 0.5 * v.Power.CapacityMJ && leastHeld >= 0.999, $"never on an empty capacitor, nor short of lift: least charge {leastCharge:F1} of {v.Power.CapacityMJ:F0} MJ aloft, its lift {leastHeld:P0} met at worst (its pushes {leastSupply:P0})");
        Check(ship.Bumps == 0, $"clear of structures and terrain: {ship.Bumps} knocks in flight");

        // Shot at, it runs.
        for (int t = 0; t < 60 * 120 && ship.Phase != SkyPhase.Cruising; t++) yield return 0;
        SkyPhase was = ship.Phase;
        float before = MathX.Flat(v.Body.Position - _game.Survivor.WorldFeet.ToNumerics()).Length();
        var (cell, _) = s.Blocks().First(b => s.TypeOf(b.block).IsArmor);
        N.Vector3 at = v.Body.ToParent(StructureBridge.CellCenter(s, cell));
        v.Hits.Shot(cell, at, N.Vector3.Normalize(_game.Survivor.WorldFeet.ToNumerics() - at), 40f, DamageType.Kinetic);
        for (int t = 0; t < 120 && ship.Phase != SkyPhase.Fleeing; t++) yield return 0;
        Check(ship.Phase == SkyPhase.Fleeing, $"shot at ({was}), it runs");
        for (int t = 0; t < 60 * 15; t++) yield return 0;
        float after = MathX.Flat(v.Body.Position - _game.Survivor.WorldFeet.ToNumerics()).Length();
        Check(after > before + 150f, $"away from the sleeper: {before:F0} to {after:F0} m in 15 s");

        // Destroyed, it is a wreck with its cargo.
        _game.Zone.Physics.Hurt(v.Body, v.Body.Integrity * 2f + 1e5f);
        for (int t = 0; t < 300 && ship.Phase != SkyPhase.Wrecked; t++) yield return 0;
        Check(ship.Phase == SkyPhase.Wrecked && v.IsWreck && _game.Zone.Vessels.Contains(v) && s.Count > 0 && !v.Storage.IsEmpty,
            $"destroyed, it is a wreck of {s.Count} blocks to salvage, its holds still full ({v.Storage.UsedSu:F0} SU)");
        for (int t = 0; t < 60 * 60 && !(_game.Zone.Held.Contains(v.Body) || v.Body.Velocity.Length() < 0.2f && v.AboveGround < 3f); t++) yield return 0;
        Check(v.Body.Velocity.Length() < 0.5f && v.AboveGround > -2f, $"it came down and came to rest, over the ground ({v.AboveGround:F1} m up, {v.Body.Velocity.Length():F2} m/s)");

        // What it cost.
        frames.Sort();
        double median = frames.Count > 0 ? frames[frames.Count / 2] : 0, p95 = frames.Count > 0 ? frames[(int)(frames.Count * 0.95)] : 0;
        GD.Print($"  frames {frames.Count}: median {median:F2} ms, 95th {p95:F2} ms; the sky's own tick {skyMs / Math.Max(1, skyTicks):F3} ms mean, {skyWorst:F2} ms worst{(_args.ContainsKey("minspec") ? " (min-spec: 4 cores)" : "")}");
        Check(median <= 16.7, $"frame time within budget: median {median:F2} ms");
        skyTimes.Sort();
        double sky99 = skyTimes.Count > 0 ? skyTimes[(int)(skyTimes.Count * 0.999)] : 0;
        Check(skyMs / Math.Max(1, skyTicks) < 0.3 && sky99 < 2.0 && skyWorst < 16.7,
            $"the ship costs little (the main thread's own time in it): {skyMs / Math.Max(1, skyTicks):F3} ms a tick, 99.9th {sky99:F2} ms, {skyWorst:F2} ms at worst ({sky.WorstWhat}; {collected} ticks with a garbage collection in them left out)");
    }

    /// <summary>The frames measured with the ship flying (150 s).</summary>
    const int Window = 60 * 150;

    void Report(string what, List<double> frames)
    {
        frames.Sort();
        double P(double q) => frames.Count > 0 ? frames[Math.Min(frames.Count - 1, (int)(frames.Count * q))] : 0;
        GD.Print($"  window, {what}: {frames.Count} frames, median {P(0.5):F2} ms, 95th {P(0.95):F2} ms, 99th {P(0.99):F2} ms, worst {P(1):F2} ms{(_args.ContainsKey("minspec") ? " (min-spec)" : "")}");
    }

    /// <summary>
    /// How many of the scatter's solids round the vessel (from the terrain's own scatter, not what has streamed in) stand
    /// inside its blocks: points along each trunk's axis, a rock's middle and a crown's middle, each its inscribed radius
    /// from the nearest block. Null while the scatter there is still being worked out.
    /// </summary>
    int? Overlap(Vessel v, SkyTraffic sky)
    {
        var (lo, hi) = v.Structure.Bounds();
        float reach = (hi - lo).ToVector3().Length() * v.Structure.Grid.CellSize * 0.5f + 2f;
        var near = sky.Zone.Scatter.Near(v.Body.Position, reach);
        if (near == null) return null;
        int n = 0;
        foreach (var s in near)
        {
            Vector3 c = _game.Zone.Planet.NearestCopy(s.Center, v.Body.Position.ToGodot());
            float r = s.IsTrunk ? s.Extents.X : MathF.Min(s.Extents.X, s.Extents.Z) * (s.IsCanopy ? 0.5f * s.Scale : 1f);
            Vector3 axis = s.Basis.Y.Normalized() * (s.IsTrunk ? s.Extents.Y : 0f);
            for (int k = 0; k <= 4; k++)
            {
                Vector3 p = c + axis * (k / 2f - 1f);
                if (v.DistanceFromHull(v.Body.ToLocal(p.ToNumerics()), r + 1f) < r - 0.05f) { n++; break; }
            }
        }
        return n;
    }
}
