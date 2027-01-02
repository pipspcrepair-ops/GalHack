using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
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
/// landing at one, above the ground and clear of structures, its lights on at night; it comes down on nobody; shot at, it runs; destroyed, it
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
        LowerLand();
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

    float _left = float.NegativeInfinity;
    bool _clearOf, _landed;
    int _lower;

    /// <summary>Whether this world has its ship leave a place it stood in for land so low that it cruises under that place's height (once such a ship hung there): printed once.</summary>
    void LowerLand()
    {
        if (_lower > 0 || _game?.Zone?.Traffic is not { Ship: { } ship } sky || ship.Phase == SkyPhase.Wrecked) return;
        bool landed = ship.Phase == SkyPhase.Landed;
        float y = ship.Vessel.Body.WorldPosition.Y;
        if (landed && !_landed) (_left, _clearOf) = (ship.Down.InPlace ? sky.HighestAhead(ship.Spot, N.Vector3.UnitX, 0f) : float.NegativeInfinity, false);
        else if (y >= _left) _clearOf = true;
        else if (_clearOf && ship.Phase == SkyPhase.Cruising && ++_lower > 0)
            GD.Print($"  (it left {ship.At?.Family.Name}, where it stood, for lower land: it cruises {_left - y:F1} m under that place's height)");
        _landed = landed;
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
                // It stands on its feet: on flat ground they reach it before anything else on the ship does.
                var legs = new StructureVessel(s, data.Handling).Legs;
                float foot = legs.Length == 0 ? 0f : legs.Max(l => l.Hip.Y - l.Length), under = s.Blocks().Where(x => s.TypeOf(x.block).Function != "gear").SelectMany(x => s.CellsOf(x.pos, x.block)).Min(c => c.Y) - 0.5f;
                if (legs.Length >= 3 && foot < under) stands++;
                else problems.Add($"seed {seed} g {g:F1}: {legs.Length} feet reaching {foot:F2}, the rest of it {under:F2}");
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

    /// <summary>The craft made once while loading (<see cref="Vessel.WarmUp"/>) has left nothing in its world: no vessel, no body, no node.</summary>
    void MadeWhileLoading(SurfaceZone zone)
    {
        var known = zone.Vessels.SelectMany(v => new[] { v.Node, v.Drawn }).ToHashSet();
        int bodies = zone.Physics.Bodies.Count(b => b.Kind == BodyKind.Vessel && zone.Vessels.All(v => v.Body != b));
        var nodes = zone.FindChildren("*", nameof(CharacterBody3D), true, false).Where(n => n.FindChild("CabinWorld", false, false) != null && !known.Contains(n)).ToList();
        int felled = zone.Planet.Felled.Count(id => id < 0);
        Check(zone.Vessels.All(v => v.Id != Vessel.WarmUpId) && bodies == 0 && nodes.Count == 0 && felled == 0 && zone.Toppling == 0,
            $"the craft made once while loading left nothing in the world: {zone.Vessels.Count(v => v.Id == Vessel.WarmUpId)} vessels, {bodies} bodies and {nodes.Count} hulls that are nobody's; {felled} trees that never stood, {zone.Toppling} falling");
    }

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
            MadeWhileLoading(_game.Zone);
            for (int i = 0; i < 7200 && !sky.Rolled; i++) yield return 0;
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
        float Off() => MathX.Flat(v.Body.InParentPosition - _game.Zone.Places.NearestPoint(v.Body.InParentPosition.ToGodot()).ToNumerics()).Length();
        float farthest = MathF.Min(sky.RouteReach, 0.45f * (float)Math.Min(_game.Zone.Planet.Width, _game.Zone.Planet.Height));
        SkyPhase first = ship.Phase;
        float firstOff = Off(), firstUp = v.AboveGround, stride = 0f;
        PlanetSurface.Poi.PoiSite home = ship.Bound ?? ship.At;
        // What standing it up takes is worked out before it comes, and its blocks are drawn over the frames after: its stand-in is there till they all are.
        var (comingMs, comingWhat) = (sky.WorstMs, sky.WorstWhat);
        int until = 0, half = 0, unseen = 0;
        for (; until < 600 && v.View.Waiting > 0; until++)
        {
            if (v.View.Visible) half++;
            if (v.Drawn.GetNodeOrNull<StandIn>("StandIn") is not { Visible: true }) unseen++;
            yield return 0;
        }
        Check(v.View.Waiting == 0 && half == 0 && unseen == 0, $"it is never seen half drawn: its stand-in there till its {s.BlockCount} blocks all are ({until} ticks, {half} of them with some of its blocks seen and {unseen} with nothing)");
        Check(comingMs < 16.7 / 2, $"no tick of its coming in takes half a frame (the main thread's own time in it): {comingMs:F2} ms at worst ({comingWhat})");
        int overlaps = 0, looked = 0, landedClear = 0, stood = 0, came = 0, wraps = _game.Zone.Wraps;
        var illStood = new List<string>();
        var illFelled = new List<string>();
        int felled = 0, among = 0;
        var listed = _game.Zone.Planet.Felled.ToHashSet();
        void Stood()
        {
            stood++;
            if (Stands(ship) is { } ill) illStood.Add(ill);
            int fell = ship.Felled - felled, still = _game.Zone.InTheWay(s, new Transform3D(v.Body.WorldRotation.ToBasis(), v.Body.WorldPosition.ToGodot()), 0f, Array.Empty<GearLeg>()).Count;
            felled = ship.Felled;
            // (What they add to the list of what is gone, an id each: 8 bytes, or a line of text as PlanetWorld.SaveFelled writes it.)
            var ids = _game.Zone.Planet.Felled.Where(listed.Add).ToList();
            if (ids.Count > 0) GD.Print($"  (gone since it last stood, whatever felled them: {ids.Count} ids, {ids.Count * sizeof(long)} bytes, {ids.Sum(i => i.ToString().Length + 1)} as lines of text)");
            if (ship.Down.Wooded) among++;
            GD.Print($"  (its spot{(ship.Down.InPlace ? $" in {ship.At?.Family.Name}," : "")} {(ship.Down.Gap > 0f ? "the best of rough ground" : ship.Down.Wooded ? "one that fits, with trees on it" : "a clear one that fits")}: {fell} trees felled coming down, {still} still at its hull)");
            if ((ship.Down.Wooded || ship.Down.Gap > 0f) && ClearSpotBy(ship, sky) is { } passed) illFelled.Add($"by {ship.At?.Family.Name}, on {(ship.Down.Wooded ? "ground with trees" : "rough ground")}, {fell} felled, with a clear level spot {passed}");
            if (!ship.Down.Wooded && fell > 0 || still > 0) illFelled.Add($"by {ship.At?.Family.Name}, {(ship.Down.Wooded ? "wooded" : "clear")}: {fell} felled, {still} still at its hull");
        }
        string overlapWhat = "";
        N.Vector3 was_ = v.Body.InParentPosition;
        for (; came < 60 * 60 * 8 && ship.Phase is not (SkyPhase.Landed or SkyPhase.Wrecked); came++)
        {
            yield return 0;
            if (_game.Zone.Wraps == wraps) stride = MathF.Max(stride, (v.Body.InParentPosition - was_).Length());
            (wraps, was_) = (_game.Zone.Wraps, v.Body.InParentPosition);
            if (came % 60 == 0 && ship.Phase is SkyPhase.Descending or SkyPhase.Approaching && Overlap(v, sky) is int n0)
            {
                looked++;
                if (n0 > 0) { overlaps += n0; overlapWhat = $"{ship.Phase} by {home?.Family.Name}"; }
            }
            if (came % 1800 == 0) GD.Print($"  coming in, {came / 60} s: {ship.Phase}, {Off():F0} m off, {v.AboveGround:F0} m up, {v.Body.InParentVelocity.Length():F0} m/s");
        }
        Check(first == SkyPhase.Cruising && firstOff >= farthest * 0.98f && firstUp > 30f && stride < 2f && ship.Phase == SkyPhase.Landed && ship.At == home && ship.Landings == 1,
            $"it is seen flying in and lands by its home: {first} {firstOff:F0} m off (its stops lie within {farthest:F0}) and {firstUp:F0} m up as it turned up, {ship.Phase} by {ship.At?.Family.Name ?? "nowhere"} (bound for {home?.Family.Name}) {came / 60f:F0} s later, the most it moved in a tick {stride:F2} m");
        if (ship.Phase == SkyPhase.Landed && Open(ship, sky)) landedClear++;
        if (ship.Phase == SkyPhase.Landed) Stood();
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
        double fuel = v.Power.FuelUnits;

        // Its lights by the time of day where it stands: the world's day there, which its lights follow, not the sky's at the eye.
        Slice.Surface.SurfaceZone z = _game.Zone;
        double Hour(bool highest) => Harness.SunHour(z, highest, v.Body.InParentPosition.ToGodot());
        float Daylight() => PlanetSurface.Skies.SkyRig.DaylightOf(z.ToSunAt(v.Body.InParentPosition.ToGodot()).Y);
        double noon = Hour(true), night = Hour(false);
        int Lit() => s.Blocks().Count(b => s.TypeOf(b.block).IsLight && !b.block.Off);
        // What their own rule asks at its darkest hour and its brightest: near a pole the one can be light, or the other dim, the whole day through.
        bool Asked() => Daylight() < SkyTraffic.LightsBelow || v.LightsOn && Daylight() <= SkyTraffic.LightsOver;
        Harness.TimeOfDay(z, night);
        bool on = Asked();
        for (int i = 0; i < 240 && v.LightsOn != on; i++) yield return 0;
        Check(v.LightsOn == on && (on ? Lit() >= 4 : Lit() == 0), $"at its darkest hour its lights are as the daylight there asks ({(on ? "on" : "off")}: {Lit()} lit, daylight {Daylight():F2} where it stands)");
        Harness.TimeOfDay(z, noon);
        on = Asked();
        for (int i = 0; i < 240 && v.LightsOn != on; i++) yield return 0;
        Check(v.LightsOn == on && (on ? Lit() >= 4 : Lit() == 0), $"and so they are at its brightest ({(on ? "on" : "off")}: {Lit()} lit, daylight {Daylight():F2} where it stands)");

        // Its business: under its own thrust between places, landing at them.
        var places = new HashSet<PlanetSurface.Poi.PoiSite>();
        if (ship.At != null) places.Add(ship.At);
        int shifts = _game.Zone.Wraps, flying = 0, thrusting = 0, under = 0;
        float jump = 0f, top = v.Stats?.TopSpeed ?? 70f;
        N.Vector3 last = v.Body.InParentPosition;
        var frames = new List<double>();
        var window = new List<double>();
        double skyMs = 0, skyWorst = 0;
        var skyTimes = new List<double>();
        int skyTicks = 0, collected = 0;
        double fuelLeast = fuel, fuelMost = fuel, leastCharge = double.PositiveInfinity, leastHeld = 1, leastSupply = 1;
        SkyPhase lastPhase = ship.Phase;
        int least = 60 * 60 * (int.TryParse(_args.GetValueOrDefault("minutes"), out int asked_) ? asked_ : 0), watched = 0; // --minutes=N: watched for so long at least
        bool Done() => places.Count >= 3 && ship.Landings >= 2 && ship.Departures >= 2;
        for (int t = 0; t < Math.Max(60 * 60 * 18, least) && (!Done() || t < least) && ship.Phase != SkyPhase.Wrecked; t++)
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
            if (landing && Open(ship, sky)) landedClear++;
            if (landing) Stood();
            if (sky.LastTickCollected) collected++; // the game's garbage collected in its tick: not its own work
            else
            {
                skyMs += sky.LastTickMs;
                skyWorst = Math.Max(skyWorst, sky.LastTickMs);
                skyTimes.Add(sky.LastTickMs);
                skyTicks++;
            }
            if (ship.At != null) places.Add(ship.At);
            // Its generators' fuel, and its capacitor whenever it is aloft.
            watched++;
            (fuelLeast, fuelMost) = (Math.Min(fuelLeast, v.Power.FuelUnits), Math.Max(fuelMost, v.Power.FuelUnits));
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
            if (_game.Zone.Wraps == shifts) jump = MathF.Max(jump, MathX.Flat(v.Body.InParentPosition - last).Length()); // a tick it went round the map moved it a map
            shifts = _game.Zone.Wraps;
            last = v.Body.InParentPosition;
            if (v.AboveGround < -1f) under++;
            if (t % 1800 == 0) GD.Print($"  {t / 60} s: {ship.Phase}, {MathX.Flat(v.Body.WorldPosition - _game.Survivor.WorldFeet.ToNumerics()).Length():F0} m off, {v.AboveGround:F0} m up, {MathX.Flat(v.Body.WorldVelocity).Length():F0} m/s; {v.Power.ChargeMJ:F0} of {v.Power.CapacityMJ:F0} MJ (the least yet {leastCharge:F0}), {v.Power.FuelUnits:F0} fuel, waited {ship.Waited} ticks; {places.Count} places, {ship.Departures} departures, {ship.Landings} landings");
        }
        Check(Done(), $"it flew between {places.Count} places ({string.Join(", ", places.Select(p => p.Family.Name))}): {ship.Departures} departures, {ship.Landings} landings at {string.Join(", ", ship.Visited.Select(p => p.Family.Name))}");
        Check(flying > 0 && thrusting > flying * 0.95f, $"under its own thrust: thrusters working {thrusting} of {flying} ticks aloft");
        Check(jump <= top * 1.6f / 60f + 0.5f, $"no jumps: the most it moved flat in a tick was {jump:F2} m (top speed {top:F0} m/s)");
        Check(under == 0 && ship.LeastClearance > 20f, $"above the ground: least {ship.LeastClearance:F0} m in cruise, {under} ticks under it");
        Check(looked > 0 && overlaps == 0, $"nothing passes through its hull: {overlaps} trees, rocks or crowns in it over {looked} looks near the ground{(overlaps > 0 ? $" ({overlapWhat})" : "")}");
        Check(landedClear == ship.Landings, $"every landing spot is clear of places, rocks and whatever stands by a road or on it: {landedClear} of {ship.Landings}");
        Check(illFelled.Count == 0, $"no tree falls where it had a clear spot that fits, and none stands at its hull where it came down among them ({stood} landings, {among} among trees, {felled} felled{string.Concat(illFelled.Select(i => "; " + i))})");
        Check(stood == ship.Landings && illStood.Count == 0, $"at every landing it stands as its search found it would, on its legs, its hull out of the ground ({stood} of {ship.Landings} landings{string.Concat(illStood.Select(i => "; " + i))})");
        GD.Print($"  (its searches' worst tick {sky.SearchWorstMs:F2} ms; the longest single step {sky.SearchWorstStep.Ms:F2} ms: {sky.SearchWorstStep.Doing})");
        for (int t = window.Count; t < Window; t++)
        {
            yield return 0;
            if (probe.LastMs > 0) window.Add(probe.LastMs);
        }
        Report("the ship flying", window);
        GD.Print($"  (the ticks by now: {Slice.Surface.TickJobs.ByName})");
        Check(fuel > 0 && fuelLeast == fuel && fuelMost == fuel && leastCharge < v.Power.CapacityMJ,
            $"its NPC flies it without using its fuel, its bank run down and filled as any craft's: {fuel:F0} fuel units as it first stood, {fuelLeast:F0} at the least over {watched / 3600f:F1} minutes, {ship.Departures} departures and {ship.Landings} landings");
        // (Pushing several ways at once can ask more than its bank gives: its pushes ease then, never its lift.)
        Check(leastCharge > 0.5 * v.Power.CapacityMJ && leastHeld >= 0.999, $"never on an empty capacitor, nor short of lift: least charge {leastCharge:F1} of {v.Power.CapacityMJ:F0} MJ aloft, its lift {leastHeld:P0} met at worst (its pushes {leastSupply:P0})");
        Check(ship.Bumps == 0, $"clear of structures and terrain: {ship.Bumps} knocks in flight");

        foreach (int x in Behindhand(ship, sky)) yield return x;
        foreach (int x in MakeWay(ship, v)) yield return x;
        foreach (int x in WhoBurns(s)) yield return x;

        // Shot at, it runs.
        for (int t = 0; t < 60 * 120 && ship.Phase != SkyPhase.Cruising; t++) yield return 0;
        SkyPhase was = ship.Phase;
        float Apart() => MathX.Flat(_game.Zone.Planet.NearestCopy(_game.Survivor.WorldFeet, v.Body.WorldPosition.ToGodot()).ToNumerics() - v.Body.WorldPosition).Length(); // (the short way, over the map's edge too)
        float before = Apart();
        var (cell, _) = s.Blocks().First(b => s.TypeOf(b.block).IsArmor);
        N.Vector3 at = v.Body.InParentPoint(StructureBridge.CellCenter(s, cell));
        v.Hits.Shot(cell, at, N.Vector3.Normalize(_game.Survivor.WorldFeet.ToNumerics() - at), 40f, DamageType.Kinetic);
        for (int t = 0; t < 120 && ship.Phase != SkyPhase.Fleeing; t++) yield return 0;
        Check(ship.Phase == SkyPhase.Fleeing, $"shot at ({was}), it runs");
        for (int t = 0; t < 60 * 15; t++) yield return 0;
        float after = Apart();
        Check(after > before + 150f, $"away from the sleeper: {before:F0} to {after:F0} m in 15 s");

        // Destroyed, it is a wreck with its cargo.
        _game.Zone.Physics.Hurt(v.Body, v.Body.Integrity * 2f + 1e5f);
        for (int t = 0; t < 300 && ship.Phase != SkyPhase.Wrecked; t++) yield return 0;
        Check(ship.Phase == SkyPhase.Wrecked && v.IsWreck && _game.Zone.Vessels.Contains(v) && s.Count > 0 && !v.Storage.IsEmpty,
            $"destroyed, it is a wreck of {s.Count} blocks to salvage, its holds still full ({v.Storage.UsedSu:F0} SU)");
        for (int t = 0; t < 60 * 60 && !(_game.Zone.Held.Contains(v.Body) || v.Body.InParentVelocity.Length() < 0.2f && v.AboveGround < 3f); t++) yield return 0;
        Check(v.Body.InParentVelocity.Length() < 0.5f && v.AboveGround > -2f, $"it came down and came to rest, over the ground ({v.AboveGround:F1} m up, {v.Body.InParentVelocity.Length():F2} m/s)");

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

    /// <summary>
    /// A spot its search looked at by the place it has landed at that is plainly level (to 0.3 m all round its reach) with nothing growing in it: one it should
    /// have taken before any with trees or any rough one. Gone over by the test's own look at the ground and the scatter; null with none. (The search's
    /// rings and its sixteen spots a ring, turned as the spot it took has them.)
    /// </summary>
    string ClearSpotBy(Skyship ship, SkyTraffic sky)
    {
        Vessel v = ship.Vessel;
        var z = _game.Zone;
        var stamp = ship.At.Stamp;
        var (lo, hi) = v.Structure.Bounds();
        N.Vector3 c = MathX.Flat(sky.CentreOf(ship.At, v.Body.WorldPosition)), took = MathX.Flat(ship.Down.At) - c;
        LandingGround land = null;
        float r = 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * v.Structure.Grid.CellSize + 1.5f, half = MathF.Max(stamp.MaxX - stamp.MinX, stamp.MaxZ - stamp.MinZ) * 0.5f;
        for (float ring = half + r + 10f; ring < half + 260f; ring += 14f)
            for (int k = 0; k < 16; k++)
            {
                float a = MathF.Atan2(took.Z, took.X) + k * MathF.Tau / 16f;
                N.Vector3 p = c + new N.Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * ring;
                float middle = z.Grounds.Natural(p.X, p.Z);
                bool level = true;
                for (int i = 0; i < 24 && level; i++)
                    level = MathF.Abs(z.Grounds.Natural(p.X + MathF.Cos(i * MathF.Tau / 8f) * r * (i / 8 + 1) / 3f, p.Z + MathF.Sin(i * MathF.Tau / 8f) * r * (i / 8 + 1) / 3f) - middle) < 0.15f;
                if (!level || (land ??= sky.GroundRound(c, half + 260f + r, v)).Taken(p, r) || land.FloorAt(p, r) is var floor && (floor.ByDeck || float.IsNegativeInfinity(floor.Foot(p.X, p.Z)))) continue;
                bool grown = Slice.Surface.TickJobs.Now(z.Scatter.Later(p, r + 12f), "a look for a clear spot").Any(s =>
                    !z.Planet.Felled.Contains(s.Id) && z.Planet.NearestCopy(s.Center, p.ToGodot()) is var at && new Vector2(at.X - p.X, at.Z - p.Z).Length() < r + 1.6f + Slice.Surface.ScatterSolids.Reach(s));
                if (!grown) return $"{ring - half:F0} m off its edge at {Mathf.RadToDeg(a):F0} degrees";
            }
        return null;
    }

    /// <summary>Its reach round its middle on the ground, m, as its search has it.</summary>
    static float Reach(Vessel v)
    {
        var (lo, hi) = v.Structure.Bounds();
        return 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * v.Structure.Grid.CellSize + 1.5f;
    }

    /// <summary>Whether what its search refuses is out of its reach where it has landed, and no rock is; in a place, nothing of it standing over the ground there, by its blocks.</summary>
    static bool Open(Skyship ship, SkyTraffic sky)
    {
        Vessel v = ship.Vessel;
        if (ship.Down.InPlace)
        {
            var planet = sky.Zone.Planet;
            float r = Reach(v) - 1f;
            foreach (PlanetSurface.Poi.PoiSite p in planet.Pois.Where(p => p.Generated && p.Laid && p.Stamp != null))
            {
                float dx = (float)Planets.Gen.Mathx.WrapDelta(v.Body.WorldPosition.X - p.Origin.X, planet.Width), dz = (float)Planets.Gen.Mathx.WrapDelta(v.Body.WorldPosition.Z - p.Origin.Z, planet.Height);
                if (dx < p.Footprint.Min.X - p.Origin.X - 20f || dx > p.Footprint.Max.X - p.Origin.X + 20f || dz < p.Footprint.Min.Z - p.Origin.Z - 20f || dz > p.Footprint.Max.Z - p.Origin.Z + 20f) continue;
                foreach (var (c, b) in p.Grid().Blocks())
                    if (c.Y >= 0 && PoiGenerator.Gen.BlockInfo.Collides(b.Type) && new Vector2(c.X + 0.5f - dx, c.Z + 0.5f - dz).Length() < r)
                    {
                        GD.Print($"  (in {p.Name}, a {b.Type} {new Vector2(c.X + 0.5f - dx, c.Z + 0.5f - dz).Length():F1} m from its middle)");
                        return false;
                    }
            }
            return sky.Clear(ship.Down with { At = v.Body.WorldPosition }, v);
        }
        return !sky.GroundRound(v.Body.WorldPosition, Reach(v), v).Taken(v.Body.WorldPosition, Reach(v)) && sky.Clear(ship.Down with { At = v.Body.WorldPosition }, v);
    }

    /// <summary>
    /// Whose fuel burns: one more of its make by the sleeper, its bank at half each time, so that its generators run. An NPC in its chair uses none; the chair
    /// empty, the core claimed by a player with the NPC still in the chair, and a player in the chair each burn what the generators make.
    /// </summary>
    IEnumerable<int> WhoBurns(Structure make)
    {
        var z = _game.Zone;
        // STAGING: set down frozen where it need not stand well, twenty packs in its hold; its core taken out of the one to claim.
        Vessel SetDown(float off, bool cored)
        {
            Vector3 at = _game.Survivor.WorldFeet + new Vector3(off, 0f, 0f);
            at.Y = z.Grounds.Natural(at.X, at.Z) + 6f;
            Structure s = Blueprint.Load(Blueprint.Save(make), make.Catalogue, out _);
            Int3 core = s.Core.Value;
            if (cored) s.SetCore(core, s.Get(core), CraftStyle.Freeholder.Claim);
            else s.Clear(core);
            Vessel made = Vessel.Spawn(z, s, at.ToNumerics(), 0f, landed: true, stood: !cored); // (what the core held up stands as it stood)
            made.Storage.Add("fuel-pack", 20);
            made.Roles.Sat(SkyTraffic.PilotName, made.Chairs.First());
            return made;
        }
        Vessel v = SetDown(60f, true);
        double was = 0, charge = 0;
        IEnumerable<int> Run()
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ * 0.5;
            (was, charge) = (v.Power.FuelUnits, v.Power.ChargeMJ);
            for (int i = 0; i < 300; i++) yield return 0;
        }
        string Said() => $"({was:F2} to {v.Power.FuelUnits:F2} units in 5 s, its bank {charge:F1} to {v.Power.ChargeMJ:F1} MJ; pilot {v.Roles.Pilot ?? "none"}, claim {v.Structure.Claim})";
        foreach (int x in Run()) yield return x;
        Check(v.Power.FuelUnits == was && v.Power.ChargeMJ > charge, $"with an NPC in its chair its generators fill its bank and burn nothing {Said()}");
        v.Roles.Stood(SkyTraffic.PilotName);
        foreach (int x in Run()) yield return x;
        Check(v.Power.FuelUnits < was, $"its NPC gone from the chair, it burns its fuel {Said()}");
        z.Remove(v);
        v = SetDown(120f, false);
        for (int i = 0; i < 10; i++) yield return 0;
        if (v.ClaimWith(make.Core.Value) is string why) { Fail($"SET-UP MISS: a player's core wouldn't go in ({why})"); yield break; }
        foreach (int x in Run()) yield return x;
        Check(v.Power.FuelUnits < was && v.Roles.Pilot == SkyTraffic.PilotName, $"claimed by a player's core, it burns its fuel, its NPC still in the chair {Said()}");
        v.Roles.Stood(SkyTraffic.PilotName);
        if (!_game.Survivor.Sit(v)) { Fail("SET-UP MISS: the sleeper couldn't sit in the claimed one"); yield break; }
        foreach (int x in Run()) yield return x;
        Check(v.Power.FuelUnits < was && v.Roles.Pilot == Vessel.Player, $"a player in its chair burns its fuel {Said()}");
        _game.Survivor.StandUp();
        z.Remove(v);
    }

    /// <summary>
    /// Workers that don't come round to what a landing's search asks of them: its every answer is held back on its way (planted). No tick waits for one, how late each comes is counted, and the spot
    /// found is the one found with nothing held back. Then the ship's own search, over a spot that is taken when it gets there: it holds there while its answers are held, and lands once they come.
    /// </summary>
    IEnumerable<int> Behindhand(Skyship ship, SkyTraffic sky)
    {
        const double Frozen = 2000; // ms between two ticks, at most: ten seconds, had one waited
        const int Behind = 30, Longer = 300; // ticks each answer is late at the least: the search's alone, and the ship's own first
        string[] four = { "the roads' plan", "a landing's ground", "a landing spot's trees", "a landing's places by their plans" };
        PlanetSurface.Poi.PoiSite to = ship.At ?? ship.Bound;
        if (to == null) { Fail("set-up: the ship is bound nowhere"); yield break; }
        ship.Stay(3600f);
        SkyTraffic.SpotSearch free = sky.FindSpot(to, ship.Vessel);
        for (int t = 0; t < 60 * 60 * 3 && !sky.Advance(free); t++) yield return 0;
        if (free.Spot is not { } spot) { Fail($"set-up: no spot to land on by {to.Name} ({(free.Done ? "none there" : "never done")})"); yield break; }

        var go = new TaskCompletionSource();
        sky.Held = () => Task.WhenAny(go.Task, Task.Delay(10000)); // (a game that waited for them still comes to its end)
        TickJobs.Reset();
        SkyTraffic.SpotSearch held = sky.FindSpot(to, ship.Vessel);
        held.Turn = free.Turn;
        (double worst, long last, int seen, int since) = (0, Stopwatch.GetTimestamp(), 0, 0);
        void Ticked()
        {
            worst = Math.Max(worst, Stopwatch.GetElapsedTime(last).TotalMilliseconds);
            last = Stopwatch.GetTimestamp();
        }
        for (int t = 0; t < 60 * 60 * 6 && !sky.Advance(held); t++)
        {
            // Each let go once it is this late, whatever is asked for after it held in its turn.
            if (TickJobs.Lates > seen && ++since >= Behind)
            {
                (TaskCompletionSource was, seen, since) = (go, TickJobs.Lates, 0);
                go = new();
                was.SetResult();
            }
            yield return 0;
            Ticked();
        }
        string waits = TickJobs.ByName, late = TickJobs.LateByName;
        go.TrySetResult();
        Check(worst <= Frozen && held.Spot == free.Spot && seen > 0 && !four.Any(waits.Contains), // (one asked for along with another is let go with it, and may come in time)
            $"no tick waits for a landing's search, however late its answers come, and it finds the spot it would have: {(held.Spot == free.Spot ? "the same" : held.Done ? "another" : "none yet")} by {to.Name}, the longest between two ticks {worst:F0} ms; late: {late}; waited for: {waits}");

        // The ship's own: the spot is taken when it gets there, by something put down on it.
        go = new();
        TickJobs.Reset();
        Device taken = Device.Place(_game.Zone, _game.Zone.Data.Items.Machines.Get("survival"), "survival-constructor", spot.At.ToGodot(), 0f, GalHack.Claims.Claim.Sleepers); // STAGING
        (int landings, int away, float most, int over) = (ship.Landings, ship.TurnedAway, 0f, 0);
        ship.Bring(to, spot);
        (worst, last) = (0, Stopwatch.GetTimestamp());
        for (int t = 0; t < 60 * 60 * 8 && ship.Landings == landings && ship.Phase != SkyPhase.Wrecked; t++)
        {
            yield return 0;
            Ticked();
            if (go.Task.IsCompleted || TickJobs.Lates == 0) continue;
            over++;
            most = MathF.Max(most, MathX.Flat(ship.Vessel.Body.WorldPosition - _game.Zone.Planet.NearestCopy(spot.At.ToGodot(), ship.Vessel.Body.WorldPosition.ToGodot()).ToNumerics()).Length());
            if (over < Longer) continue;
            sky.Held = null;
            go.SetResult();
        }
        sky.Held = null;
        go.TrySetResult();
        waits = TickJobs.ByName;
        Check(worst <= Frozen && ship.TurnedAway > away && over >= Longer && most < 60f && ship.Landings == landings + 1 && !four.Any(waits.Contains),
            $"its spot taken, the ship holds over it while its next search's answers are held back, and lands once they come: {over} ticks, {most:F0} m off it at the most, then {ship.Phase} by {ship.At?.Name ?? "nowhere"}; the longest between two ticks {worst:F0} ms; late: {TickJobs.LateByName}; waited for: {waits}");
        _game.Zone.TakeDown(taken);
        yield return 0;
    }

    /// <summary>
    /// People under it (the owner, 24 Dec: they should get out of the way, and it comes down on nobody): a sleeper who never moves, whom it holds over for its fixed
    /// ticks and then lands elsewhere; then one who steps under it as it comes down and off again, whom it holds over, and comes down when they are clear.
    /// </summary>
    IEnumerable<int> MakeWay(Skyship ship, Vessel v)
    {
        N.Vector3 Under() => ship.Spot with { Y = ship.Down.Deck ?? _game.Zone.Grounds.Natural(ship.Spot.X, ship.Spot.Z) };
        float Off(N.Vector3 at) => MathX.Flat(_game.Zone.Planet.NearestCopy(at.ToGodot(), v.Body.WorldPosition.ToGodot()).ToNumerics() - v.Body.WorldPosition).Length();
        float Belly() => v.Body.WorldPosition.Y + (v.Structure.Bounds().min.Y - 0.5f) * v.Structure.Grid.CellSize;

        string Where() => $"{ship.Phase} for {ship.Bound?.Family.Name ?? "nowhere"}, {Off(ship.Spot):F0} m off its spot, {v.AboveGround:F0} m up, {MathX.Flat(v.Body.WorldVelocity).Length():F0} m/s, {ship.Departures} departures, {ship.Landings} landings, turned away {ship.TurnedAway} times";
        for (int t = 0; t < 60 * 60 * 8 && !(ship.Phase == SkyPhase.Approaching && Off(ship.Spot) < 60f); t++)
        {
            yield return 0;
            if (t > 0 && t % 3600 == 0) GD.Print($"  (waiting for it to come to a landing, {t / 60} s: {Where()})");
        }
        if (!Check(ship.Phase == SkyPhase.Approaching, $"it flies on and comes to another landing within 8 minutes, hanging nowhere on its way ({Where()})")) yield break;
        for (int i = 0; i < 2; i++) { _game.Survivor.PlaceOutside(Under() + N.Vector3.UnitY * 0.05f); yield return 0; }
        N.Vector3 stood = _game.Survivor.WorldFeet.ToNumerics();
        (int away, int landings, int waited, float least) = (ship.TurnedAway, ship.Landings, ship.Waited, float.PositiveInfinity);
        int took = 0;
        for (; took < 60 * 60 * 8 && ship.Landings == landings; took++)
        {
            yield return 0;
            stood = _game.Survivor.WorldFeet.ToNumerics();
            if (Off(stood) < Reach(v)) least = MathF.Min(least, Belly() - stood.Y);
        }
        float off = Off(stood);
        Check(ship.Landings == landings + 1 && ship.TurnedAway > away && ship.LongestWait == Skyship.WaitsFor && off > Reach(v) && least > 5f,
            $"over somebody who never moves it holds its {Skyship.WaitsFor} ticks ({ship.Waited - waited} in all, {ship.LongestWait} at the longest), then lands on another spot: {ship.Landings - landings} landing {off:F0} m from them after {took / 60f:F0} s, turned away {ship.TurnedAway - away} times, its hull never under {least:F1} m over them");

        // Off out of its way, and under the next as it comes down.
        for (int t = 0; t < 60 * 60 * 8 && !(ship.Phase == SkyPhase.Descending && v.Body.WorldPosition.Y - ship.Spot.Y < 14f); t++) yield return 0;
        if (ship.Phase != SkyPhase.Descending) { Fail($"SET-UP MISS: it never came down again in 8 minutes ({ship.Phase})"); yield break; }
        N.Vector3 spot = ship.Spot;
        (away, landings, waited, least) = (ship.TurnedAway, ship.Landings, ship.Waited, float.PositiveInfinity);
        int wraps = _game.Zone.Wraps;
        _game.Survivor.PlaceOutside(Under() + N.Vector3.UnitY * 0.05f);
        int held = 0;
        for (int t = 0; t < 60 * 30 && held < 240; t++)
        {
            yield return 0;
            held = ship.Waited - waited;
            least = MathF.Min(least, Belly() - _game.Survivor.WorldFeet.Y);
        }
        Vector3 aside = (ship.Spot + N.Vector3.UnitX * (Reach(v) + 12f)).ToGodot();
        aside.Y = _game.Zone.Grounds.Natural(aside.X, aside.Z) + 0.05f;
        _game.Survivor.PlaceOutside(aside.ToNumerics());
        took = 0;
        for (; took < 60 * 60 && ship.Landings == landings; took++) yield return 0;
        Check(held >= 240 && least > 2f && ship.Landings == landings + 1 && ship.TurnedAway == away && (_game.Zone.Wraps != wraps || (ship.Spot - spot).Length() < 0.01f),
            $"over somebody who steps under it as it comes down it holds ({held} ticks, its hull {least:F1} m over them at the lowest), and comes down there when they are clear: {ship.Landings - landings} landing {took / 60f:F0} s after, turned away {ship.TurnedAway - away} times, {ship.Phase} {v.Body.WorldPosition.Y - ship.Spot.Y:F2} m over its spot");
    }

    /// <summary>
    /// How it stands where it has come down, on the undug ground (nobody digs here): what is wrong with that, or null. No foot further off its ground, its leg all the
    /// way out, than its search found; its hull out of the ground; turned as the search had it.
    /// </summary>
    string Stands(Skyship ship)
    {
        Vessel v = ship.Vessel;
        Func<float, float, float> top = _game.Zone.Traffic.GroundRound(v.Body.WorldPosition, Reach(v), v).FloorAt(v.Body.WorldPosition, Reach(v)).Top; // (a bridge's deck where it is on one)
        float Over(N.Vector3 local) { N.Vector3 p = v.Body.WorldPoint(local); return p.Y - top(p.X, p.Z); }
        var stands = new Standing(v.Structure, v.Spec.Legs, v.Zone.Data.Rules.Build.CraftGap);
        float belly = stands.Underside.Min(p => Over(p.ToNumerics()));
        var feet = stands.Legs.Select(l => MathF.Max(0f, Over(l.Hip) - l.Length)).ToList();
        float left = feet.Count > 0 ? feet.Max() : MathF.Max(0f, belly), turned = MathF.Abs(MathX.WrapAngle(MathX.Heading(v.Body.WorldRotation) - ship.Down.Heading));
        string line = $"by {ship.At?.Family.Name}: {(feet.Count == 0 ? "on its hull, no foot reaching" : $"its feet {string.Join(", ", feet.Select(f => f.ToString("F2")))} m off")} the ground (its search's most {ship.Down.Gap:F2}), its hull's lowest {belly:F2} m over it, {Mathf.RadToDeg(turned):F0} degrees off its heading";
        GD.Print($"  (landed {line})");
        return left <= ship.Down.Gap + LandingGear.Touch && belly > -0.1f && turned < 0.15f ? null : line;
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
        var near = sky.Zone.Scatter.Near(v.Body.InParentPosition, reach);
        if (near == null) return null;
        int n = 0;
        foreach (var s in near)
        {
            if (_game.Zone.Planet.Felled.Contains(s.Id)) continue;
            Vector3 c = _game.Zone.Planet.NearestCopy(s.Center, v.Body.InParentPosition.ToGodot());
            float r = s.IsTrunk ? s.Extents.X : MathF.Min(s.Extents.X, s.Extents.Z) * (s.IsCanopy ? 0.5f * s.Scale : 1f);
            Vector3 axis = s.Basis.Y.Normalized() * (s.IsTrunk ? s.Extents.Y : 0f);
            for (int k = 0; k <= 4; k++)
            {
                Vector3 p = c + axis * (k / 2f - 1f);
                if (v.DistanceFromHull(v.Body.InParentToLocal(p.ToNumerics()), r + 1f) < r - 0.05f) { n++; break; }
            }
        }
        return n;
    }
}
