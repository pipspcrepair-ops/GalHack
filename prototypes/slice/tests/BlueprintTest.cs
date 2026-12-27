using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The stock blueprints (<see cref="BlueprintSet"/>) against the 1 m grid's standards (owner, 12 Nov). Pure first, for
/// every file: it is what the set writes now (--write rewrites them); it loads, everything joined to the core; rooms and
/// corridors a person walks are 3 m clear and 2 m wide; doors stand upright across their doorways, set in a wall, with a
/// floor on both sides, people doors 1x2 or 2x2; a chair or cockpit is reachable on foot from the ground outside (on the
/// structure's walk grid: half-metre steps and stairs, 1.8 m of headroom); power covers full load, its storage room for an hour's fuel;
/// a craft lifts 1.3 times its weight on its thrusters or plates, pushes and brakes, turns, every exhaust is clear and
/// its lift is balanced round its centre of mass, and loaded again it gives the same numbers. Then on a fresh random world, each
/// one set down whole by Creative's PLACE: the sleeper sits in its chair (drawn, the camera at the chair's eye), and a craft,
/// unpowered until fuel goes in its storage, takes off, hovers, flies, brakes and lands under the game's own keys on that fuel
/// (a hover craft runs and stops); the starter then flies the same hop twice on the same inputs, tick for tick (a heavy hull is
/// dented by touching the ground below an impact's speed, which a test can't mend, so no two of its hops start alike).
///
/// Run: G:\GalHack\.tools\queue\test-q.ps1 -Project prototypes/slice -Scene res://tests/BlueprintTest.tscn [-Extra --write | --pure]
/// </summary>
public partial class BlueprintTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>
    /// The cheapest flyer's affordability bar, ore: raised from 600 on 13 Dec, when every flyer came to carry its capacitor bank and the lift to bear it
    /// (T4.11), a cost that postdates the 600 bar.
    /// </summary>
    const int StarterOre = 750;

    /// <summary>Generator fuel each craft flies on, in its storage: energy cells.</summary>
    const int FuelCells = 40;

    /// <summary>The crafts whose guns' kick was judged against their brakes and gyros (a set with no gunned craft fails).</summary>
    int _kicked;

    /// <summary>The starter's name and ore cost, set as its standards are read (a set without starter.gbp fails).</summary>
    (string Name, double Ore)? _starter;

    public override void _Ready()
    {
        Designer.OnFrames = m => GD.Print("    frame blocks " + m);
        GalHack.Testing.Backstop.Limit(20);
        ProcessPhysicsPriority = 100;
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        // Set-up (printed): the sleeper's health kept full (minutes in cabins with no Life Support, on an ice world too): this is about the craft.
        if (_game?.Suit is { Dead: false } suit) suit.Vitals.Health = suit.Sim.Data.Vitals.Health.Max;
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }


    static string Repo => Path.GetFullPath(Path.Combine(GameData.PrototypesRoot, ".."));

    IEnumerable<int> Scenario()
    {
        GameData data = GameData.Shared;
        bool write = OS.GetCmdlineUserArgs().Contains("--write");
        var plans = new List<(string File, Structure Plan, Structure Again)>();
        foreach (BlueprintSet.Design d in BlueprintSet.All)
        {
            string path = Path.Combine(Repo, d.File), text = null;
            try { text = d.Make(data.Catalogue); }
            catch (InvalidOperationException e) { GD.Print("    " + e.Message); }
            if (!Check(text != null, $"{d.File}: the design keeps every device it places")) continue;
            if (write) File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
            else Check(File.Exists(path) && File.ReadAllText(path).Replace("\r\n", "\n") == text, $"{d.File} is what the set writes (else run with --write)");
            Structure s = Blueprint.Load(text, data.Catalogue, out List<string> errors);
            if (!Check(s != null, $"{d.File} loads, every block joined to the core{(errors.Count > 0 ? ": " + string.Join("; ", errors.Take(4)) : "")}")) continue;
            s.DirtyChunks.Clear();
            if (!d.Fixture) plans.Add((d.File, s, Blueprint.Load(text, data.Catalogue, out _)));
        }
        foreach (var (file, plan, again) in plans) Standards(data, file, plan, again);
        Check(_kicked > 0, $"the set has a craft with guns, its kick judged against its brakes and gyros ({_kicked} crafts)");
        Check(_starter is { } st && st.Ore <= StarterOre,
            $"{_starter?.Name ?? "starter.gbp (not in the set)"}: the cheapest flyer costs {_starter?.Ore ?? double.NaN:0} ore (its affordability bar {StarterOre})");
        if (OS.GetCmdlineUserArgs().Contains("--pure")) yield break; // the files and standards alone, quickly

        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        _game.Mode = GameMode.Creative;
        GD.Print("  (set-up: the sleeper's health kept full)");
        foreach (int x in Bars()) yield return x;
        if (OS.GetCmdlineUserArgs().Contains("--bars")) yield break; // the bars alone, quickly
        foreach (var (file, plan, _) in plans)
            foreach (int x in InWorld(plan, file.EndsWith("starter.gbp"))) yield return x;
    }

    // ---- The standards, on the plan ------------------------------------------------------------------

    void Standards(GameData data, string file, Structure s, Structure again)
    {
        string name = s.Name;
        StructureStats st = StructureStats.Compute(s);
        var (min, max) = s.Bounds();
        Int3 size = max - min + Footprint.One;
        double ore = data.Items.Graph.Expand(BlueprintLibrary.Cost(data.Items, s)).Leaves.Total;
        bool craft = s.Mode != CoreMode.Base;
        var walk = new WalkGrid(s);
        GD.Print($"-- {name} ({Path.GetFileName(file)}): {size.X} x {size.Y} x {size.Z} m, {s.BlockCount} blocks, {st.Mass:F1} t, {ore:0} ore, {s.Mode} --");

        // Rooms and corridors: 3 m clear, 2 m wide, wherever a person walks under a roof.
        // Rooms are walked under a roof on the structure itself (the ground under an overhang is not a room).
        var inside = walk.Reached.Where(n => walk.Roofed(n) && !walk.OnGround(n)).ToList();
        var low = inside.Where(n => !walk.OnStairsOrDoor(n) && walk.Clear(n) < 6).ToList();
        var narrow = inside.Where(n => !walk.Wide(n)).ToList();
        int heads = inside.Where(n => !walk.OnStairsOrDoor(n)).Select(walk.Clear).DefaultIfEmpty(0).Min();
        Check(low.Count == 0, $"{name}: every room and corridor walked is at least 3 m clear (lowest {heads * 0.5f:F1} m{(low.Count > 0 ? $", too low over {low.Count} cells such as {low[0]}" : "")})");
        foreach (var n in narrow) GD.Print($"    narrow {name}: {n}");
        Check(narrow.Count == 0, $"{name}: every corridor walked is at least 2 m wide{(narrow.Count > 0 ? $" ({narrow.Count} cells narrower, such as {narrow[0]})" : "")}");

        // Head room: a standing body (1.9 m and a margin) never has to duck, on a stair under the deck edge either.
        var ducks = walk.Ducks().ToList();
        Check(ducks.Count == 0, $"{name}: {WalkGrid.HeadRoom} m of head room at every cell walked, doorways and stairs too (lowest {walk.LeastHeadRoom() * 0.5f:F1} m{(ducks.Count > 0 ? $"; would duck at {ducks.Count} cells such as {ducks[0]}" : "")})");
        // Every room is walked to: a machine or locker in a room can be stood beside from outside (the core sits under the floor).
        var shut = walk.Shut().ToList();
        Check(shut.Count == 0, $"{name}: every machine, locker and chair has a floor walked to beside it{(shut.Count > 0 ? $" ({shut.Count} shut in, such as {(s.TryGet(shut[0], out Block sb) ? s.TypeOf(sb).Id : "?")} at {shut[0]})" : "")}");

        // Hull edges: no ramp, corner or inverted corner shows an open triangular side to the outside air.
        var notches = file.StartsWith("prototypes/slice/") ? Notches.Open(s).Select(n => $"{n.pos} facing {n.face.Name()}").ToList() : new List<string>();
        foreach (string n in notches) GD.Print($"    notch {name}: {n}");
        Check(notches.Count == 0, $"{name}: no open triangular ramp face on the hull's outside{(notches.Count > 0 ? $" ({notches.Count}, such as {notches[0]})" : "")}");

        var strays = file.StartsWith("prototypes/slice/") ? Notches.Strays(s) : new List<Int3>();
        foreach (Int3 c in strays) GD.Print($"    stray {name}: {c}");
        Check(strays.Count == 0, $"{name}: no hull piece stands proud on a single neighbour{(strays.Count > 0 ? $" ({strays.Count}, such as {strays[0]})" : "")}");

        // Doors: upright, across the doorway in a wall, a floor either side; people doors 1x2 or 2x2.
        foreach (var (p, b) in s.Blocks().Where(x => s.TypeOf(x.block).IsDoor))
        {
            string problem = walk.DoorProblem(p, b);
            BlockType t = s.TypeOf(b);
            Check(problem == null, $"{name}: {t.Id} at {p} stands across its doorway{(problem != null ? ": " + problem : "")}");
        }

        // A seat, reachable on foot from outside.
        var chairs = s.Blocks().Where(x => s.TypeOf(x.block).IsCommandChair).ToList();
        Check(chairs.Count > 0 && chairs.All(c => walk.SeatReached(c.pos, c.block)),
            $"{name}: {chairs.Count} chair(s) ({string.Join(", ", chairs.Select(c => s.TypeOf(c.block).Id).Distinct())}), each reached on foot from the ground outside");

        // Power, and room in its storage for fuel (there are no fuel tanks): half an hour of a craft's own hover at 1 g, or an hour
        // of a base's full load, in the early energy cells.
        ItemDef cell = data.Items.Item("energy-cell");
        double holds = st.HoverMW(s.Mode, StructureStats.G), fuelSu = (craft ? holds * 1800 : st.PowerUse * 3600) / (data.Power.FuelUnitMJ * cell.FuelUnits) * cell.VolumeSu;
        Check(st.Powered && st.StorageCapacity >= fuelSu, $"{name}: {st.StorageCapacity:0} SU of storage, {(craft ? "half an hour of hover" : "an hour at full load")} in energy cells takes {fuelSu:0}");
        var bank = s.Blocks().Where(x => s.TypeOf(x.block).Function == "capacitor").GroupBy(x => s.TypeOf(x.block).Id).Select(g => $"{g.Count()} {g.Key}");
        // (A base holds nothing up: its generators cover all it runs but its guns, a fifth over, and its bank those too.)
        string fault = craft ? st.PowerFault(s.Mode, StructureStats.G) : st.PowerOut < 1.2 * (st.PowerUse - st.GunLoad) ? $"generators {st.PowerOut:F2} MW" : st.BankMW < st.PowerUse ? $"capacitors {st.BankMW:F2} MW" : null;
        Check(fault == null, $"{name}: {st.PowerOut:F2} MW of generators, {st.BankMW:F2} MW from its bank ({string.Join(", ", bank)}), for {(craft ? $"{holds:F2} of hover and {st.AtOnceMW(s.Mode, StructureStats.G):F2} of all it runs at once" : $"{st.PowerUse:F2} at full load")}{(fault != null ? ": " + fault : "")}");
        if (!craft)
        {
            var machines = BuildingBridge.MachinesOn(data.Items, s).Select(m => m.Machine.Name).ToList();
            Check(st.Containers > 0, $"{name}: storage ({st.StorageCapacity:0} SU); machines: {(machines.Count > 0 ? string.Join(", ", machines) : "none")}");
            return;
        }

        // A craft: lift, push, brake, turn on the start world's gravity.
        float g = GalHack.Physics.Units.StandardGravity;
        bool hover = s.Mode == CoreMode.Hover;
        HandlingStats h = HandlingModel.Compute(new StructureVessel(s, data.Handling), new FlightConditions(g, true), data.Handling);
        HandlingStats h2 = HandlingModel.Compute(new StructureVessel(again, data.Handling), new FlightConditions(g, true), data.Handling);
        Check(h2.Accel(Direction.Forward) == h.Accel(Direction.Forward) && h2.TurnRate == h.TurnRate && h2.TopSpeed == h.TopSpeed && h2.LiftMargin == h.LiftMargin && h2.Mass == h.Mass,
            $"{name}: loaded again, it comes out with the same four numbers ({h2.Accel(Direction.Forward):G9} m/s² forward, {h2.TurnRate:G9}°/s, {h2.TopSpeed:G9} m/s, lift margin {h2.LiftMargin:G9} kN; first {h.Accel(Direction.Forward):G9}, {h.TurnRate:G9}, {h.TopSpeed:G9}, {h.LiftMargin:G9})");
        float lift = h.UpwardThrust / MathF.Max(1e-3f, h.Weight);
        Check(lift >= 1.3f, $"{name}: {(hover ? "hover plates" : "lift thrusters")} hold {lift:F2} times its {h.Mass:F1} t on {g} m/s² ({h.LiftMargin:+0;-0} kN spare)");
        float side = MathF.Min(h.Accel(Direction.Left), h.Accel(Direction.Right));
        Check(h.Accel(Direction.Forward) >= 5f && h.Accel(Direction.Back) >= 5f && (hover || side >= 2f) && h.TurnRate >= data.Handling.Turning.Floor,
            $"{name}: pushes {h.Accel(Direction.Forward):F1}, brakes {h.Accel(Direction.Back):F1}, slides {side:F1} m/s², turns {h.TurnRate:F0}°/s");
        Kick(data, s, h, hover, name);
        if (file.EndsWith("starter.gbp")) _starter = (name, ore); // (checked once the set is read: Scenario)

        // Every exhaust, plate and pad face clear (a pad's foot reaches down to attach); the lift balanced round the centre of mass.
        var blocked = new List<string>();
        foreach (var (p, b) in s.Blocks())
        {
            BlockType t = s.TypeOf(b);
            if (!t.IsThruster && t.Function != "hover" && t.Function != "gear") continue;
            Dir away = Orientations.ToWorld(b.Rot, t.IsThruster ? Dir.PosZ : Dir.NegY);
            var cells = s.CellsOf(p, b).ToList();
            int face = cells.Max(c => Int3.Dot(c, away.Vec()));
            if (cells.Any(c => Int3.Dot(c, away.Vec()) == face && s.Has(c + away.Vec()))) blocked.Add($"{t.Id} at {p}");
        }
        Check(blocked.Count == 0, $"{name}: every exhaust{(hover ? " and plate" : " and pad")} faces open air{(blocked.Count > 0 ? ": blocked " + string.Join(", ", blocked.Take(4)) : "")}");
        N.Vector3 com = StructureBridge.Mass(s).CenterOfMass / s.Grid.CellSize;
        N.Vector3 liftAt = BlueprintSet.LiftCentre(s);
        float off = BlueprintSet.LiftOff(s);
        var pads = s.Blocks().Where(x => s.TypeOf(x.block).Function == "gear").SelectMany(x => s.CellsOf(x.pos, x.block)).ToList();
        // It rests on its pads, or on its keel where it has none (building's example has no pads).
        if (pads.Count == 0) pads = s.Cells().Select(c => c.Item1).Where(c => c.Y == min.Y).ToList();
        bool stands = hover || com.X >= pads.Min(c => c.X) && com.X <= pads.Max(c => c.X) && com.Z >= pads.Min(c => c.Z) && com.Z <= pads.Max(c => c.Z);
        Check(off <= BlueprintSet.LiftReach && stands, $"{name}: its lift acts {off:F2} m from the centre of mass{(hover ? "" : ", which stands inside its pads")} (mass at x {com.X:F1} z {com.Z:F1}, lift at x {liftAt.X:F1} z {liftAt.Z:F1})");
    }

    // ---- In the world ------------------------------------------------------------------------------------

    /// <summary>
    /// Its guns' kick held: the sustained push within half of what its thrusters (or the assist's floor) brake against it, and on a
    /// flyer the turn within half of what its gyros hold (a hover craft's plates keep it level: it never turns). A craft with no guns
    /// has no kick; the set's gunned crafts are counted (<see cref="_kicked"/>, checked in Scenario).
    /// </summary>
    void Kick(GameData data, Structure s, HandlingStats h, bool hover, string name)
    {
        var (kick, twist) = BlueprintSet.Kick(s, data.Mounts);
        if (kick == N.Vector3.Zero && twist == N.Vector3.Zero) return;
        _kicked++;
        Direction against = MathF.Abs(kick.Z) >= MathF.Max(MathF.Abs(kick.X), MathF.Abs(kick.Y)) ? (kick.Z > 0f ? Direction.Forward : Direction.Back)
            : MathF.Abs(kick.X) >= MathF.Abs(kick.Y) ? (kick.X > 0f ? Direction.Left : Direction.Right) : (kick.Y > 0f ? Direction.Down : Direction.Up);
        float pushed = kick.Length() / (h.Mass * 1000f), braked = MathF.Max(h.Accel(against), data.Handling.Assist.MinBrake);
        N.Vector3 inertia = StructureBridge.Mass(s).Inertia;
        float turned = hover ? 0f : new N.Vector3(twist.X / inertia.X, twist.Y / inertia.Y, twist.Z / inertia.Z).Length();
        float gyros = Mathf.DegToRad(h.TurnRate) / h.GatherTime;
        Check(pushed <= 0.5f * braked && turned <= 0.5f * gyros,
            $"{name}: its guns' kick is held: {pushed:F3} m/s² of push against {braked:F1} braked, {turned:F3} rad/s² of turn against {gyros:F2} its gyros hold");
    }

    /// <summary>
    /// Every blueprint that carries a bar, of the game's own files and of a pilot's saved ones, set down whole by Creative's PLACE: the ship has the bar the
    /// blueprint was saved with. (The Skiff is saved here with its last function moved to the first slot, so a pilot's own arrangement is always among them.)
    /// </summary>
    IEnumerable<int> Bars()
    {
        GameData data = GameData.Shared;
        var texts = new List<(string File, string Text)>();
        foreach (string path in Directory.GetFiles(Path.Combine(Repo, "prototypes"), "*.gbp", SearchOption.AllDirectories).Where(p => p.Replace('\\', '/').Contains("/data/blueprints/")).OrderBy(p => p, StringComparer.Ordinal))
            texts.Add((Path.GetFileName(path), File.ReadAllText(path)));
        Vessel v = null;
        string why = null;
        Structure skiff = TestRows.Ours(Blueprint.Load(texts.First(t => t.File == "starter.gbp").Text, data.Catalogue, out _));
        skiff.DirtyChunks.Clear();
        foreach (int x in new Playthrough(_game).PlaceWhole(skiff, (placed, refused) => (v, why) = (placed, refused))) yield return x;
        if (!Check(v != null, $"the Skiff is set down to have its bar rearranged{(v == null ? $": {why}" : "")}")) yield break;
        BarSlot[] slots = v.Bar.Arranged();
        int last = Array.FindLastIndex(slots, f => f != null);
        v.Bar.Move(last, 0); // (as the pilot does on the CORE tab)
        texts.Add(($"the Skiff, its {slots[last].Key} moved from slot {last + 1} to 1", BlueprintLibrary.Text(v.Structure, "Skiff, own bar")));
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
        int carried = 0;
        foreach (var (file, text) in texts)
        {
            Structure plan = Blueprint.Load(text, data.Catalogue, out _);
            if (plan?.Bar == null) continue;
            carried++;
            string[] saved = (string[])plan.Bar.Clone();
            string Said(string[] bar) => bar == null ? "none" : string.Join(" ", bar.Select(k => k ?? "-"));
            plan = TestRows.Ours(plan);
            plan.DirtyChunks.Clear();
            v = null;
            foreach (int x in new Playthrough(_game).PlaceWhole(plan, (placed, refused) => (v, why) = (placed, refused))) yield return x;
            if (!Check(v != null, $"{file}: set down whole for its bar{(v == null ? $": {why}" : "")}")) continue;
            string[] shown = v.Bar.Arranged().Select(f => f?.Key).ToArray();
            Check(v.Structure.Bar != null && v.Structure.Bar.SequenceEqual(saved) && saved.Select((k, i) => (k, i)).All(e => e.k == null || shown[e.i] == e.k),
                $"{file}: a ship placed from its blueprint has the bar the blueprint was saved with (saved {Said(saved)}; placed {Said(v.Structure.Bar)}; shown {Said(shown)})");
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        Check(carried > 1, $"{carried} of {texts.Count} blueprints carry a bar, the Skiff as a pilot rearranged it among them");
    }

    /// <summary>Each foot's gap to the ground's own top and to what its leg finds, its leg full out, m; how it lies.</summary>
    string Feet(Vessel v)
    {
        if (v.Controller is not VesselController c) return "no controller";
        c.Gear?.Probe(_game.Zone.Physics, v.Body);
        GearLeg[] legs = v.Spec?.Legs ?? Array.Empty<GearLeg>();
        return $"at {v.Body.InParentPosition:F2}, up {N.Vector3.Transform(N.Vector3.UnitY, v.Body.InParentRotation):F3}, frozen {c.Frozen}, short {c.Gear?.Short:F2}; " + string.Join("; ", legs.Select((l, i) =>
        {
            Vector3 hip = v.Body.InParentPoint(l.Hip).ToGodot();
            return $"{hip.X:F1} {hip.Z:F1} (natural {hip.Y - _game.Zone.Grounds.Natural(hip.X, hip.Z) - l.Length:F2}): top {hip.Y - _game.Zone.Grounds.Top(hip.X, hip.Z) - l.Length:F2}, leg {(c.Gear?.FootFound[i] == true ? $"{hip.Y - c.Gear.FootGround[i].Y - l.Length:F2}" : "finds none")} of {l.Length:F2}";
        })) + "; lowest over the ground: " + string.Join("; ", v.Structure.Cells().Where(c => !v.Structure.Has(c.pos - Int3.UnitY)).SelectMany(c => Enumerable.Range(0, 5).Select(k =>
        {
            float half = v.Structure.Grid.CellSize * 0.5f;
            Vector3 p = v.ToWorld(StructureBridge.CellCenter(v.Structure, c.pos) + new N.Vector3(k == 4 ? 0f : (k & 1) * 2 - 1, -1f, k == 4 ? 0f : (k & 2) - 1) * half);
            return (Over: p.Y - _game.Zone.Grounds.Top(p.X, p.Z), Text: $"{v.Structure.TypeOf(c.block).Id} at {c.pos} {p.Y - _game.Zone.Grounds.Top(p.X, p.Z):F2} (natural {p.Y - _game.Zone.Grounds.Natural(p.X, p.Z):F2}, in the ground just under it {_game.Zone.Grounds.Solid(p + Vector3.Down * 0.05f)})");
        })).OrderBy(x => x.Over).Take(5).Select(x => x.Text));
    }

    IEnumerable<int> InWorld(Structure plan, bool starter)
    {
        string name = plan.Name;
        Vessel v = null;
        string why = null;
        foreach (int x in PlaceWithLeg(plan, (placed, refused) => (v, why) = (placed, refused))) yield return x;
        if (!Check(v != null, $"{name}: set down whole by Creative's PLACE{(v == null ? $" (five spots refused, the last: {why})" : "")}")) yield break;
        // PLACE fells what stands in its box and its head room; the rest stands. A crown met higher up breaks under a craft its trunk
        // can't take, and holds or turns aside a light one (vessels collide with flora). Its leg is cleared before it goes (ClearLeg).
        GD.Print($"    ({name}: {CrownsOver(v)} crown(s) over it above PLACE's head room)");
        // Woken where it stands, as anything near it changing wakes it: hanging over the ground, it would fall now.
        float placedAt = v.Body.InParentPosition.Y;
        GD.Print($"    ({name} as placed: {Feet(v)})");
        v.Controller?.Wake(v.Body);
        foreach (int x in _drive.Wait(30)) yield return x;
        for (int t = 0, still = 0; t < 300 && still < 10; t++)
        {
            still = v.Body.InParentVelocity.Length() < 0.1f ? still + 1 : 0;
            yield return 0;
        }
        // PLACE fells the plants under it before setting it down on the ground's collision: it drops nowhere, loses nothing.
        float drop = placedAt - v.Body.InParentPosition.Y;
        if (MathF.Abs(drop) > 0.05f) GD.Print($"    ({name} after it woke: {Feet(v)})");
        Check(drop < 0.3f && v.Structure.BlockCount == plan.BlockCount && plan.Blocks().All(b => v.Structure.Has(b.pos)) && v.Chairs.Any(),
            $"{name}: stands where PLACE set it down ({drop:F2} m lower), every block and its chair kept ({v.Structure.BlockCount} of {plan.BlockCount})");

        // Seated: drawn, the camera at the chair's eye.
        bool sat = _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(2)) yield return x; // the game switches the view on its next frame
        _game.ThirdPerson = false; // V: the chair's own eye
        foreach (int x in _drive.Wait(30)) yield return x;
        Camera3D cam = _game.Camera;
        float eyeOff = sat ? cam.GlobalPosition.DistanceTo(v.DrawTransform * v.Eye.ToGodot()) : float.NaN;
        Check(sat && _game.Figure.Visible && cam.GetCullMaskValue(CharacterModel.BodyLayer) && eyeOff < 0.03f,
            $"{name}: seated in its chair, the figure drawn, the camera at the chair's eye ({eyeOff * 100f:F1} cm off)");

        // Flown as in Survival, on fuel in its storage: its generator burns it to keep the capacitor charged.
        _game.Mode = GameMode.Survival;
        v.Power.ChargeMJ = 0; // STAGING: PLACE set it down on Creative's free power; built, its capacitor starts empty
        foreach (int x in _drive.Wait(2)) yield return x;
        bool craft = plan.Mode != CoreMode.Base;
        Check(!v.Powered, $"{name}: with nothing in its storage it has no power ({v.Power.ChargeMJ:F1} MJ)");
        int fuel = v.Storage.Add("energy-cell", FuelCells);
        for (int i = 0; i < 60 * 10 && !v.Powered; i++) yield return 0; // (its bank holds a little again first)
        Check(fuel == FuelCells && v.Powered && v.Power.ChargeMJ > 0, $"{name}: {fuel} energy cells in its storage, its generator charges the capacitor ({v.Power.ChargeMJ:F1} of {v.Power.CapacityMJ:F0} MJ)");
        // Its life support airs every sealed room (owner, 21 Dec: Life Support covers a sixth of what it did, 250 m³ a cell by its tier).
        int inside = v.Rooms.Sealed.Sum(r => r.Cells.Count), units = v.Structure.Blocks().Count(b => v.Structure.TypeOf(b.block).Function == "life-support");
        Check(inside == 0 || v.AirLevel >= 1 - 1e-9,
            $"{name}: its life support airs its sealed rooms in full: {v.LifeSupportAir:F0} m³ from {units} unit(s) for {inside} m³ sealed (air {v.AirLevel:P0})");
        double fuelled = v.Power.FuelUnits;
        if (plan.Mode == CoreMode.Flight)
        {
            foreach (int x in Fly(v)) yield return x;
            if (starter) foreach (int x in Replay(v)) yield return x;
        }
        else if (plan.Mode == CoreMode.Hover) foreach (int x in Drive(v)) yield return x;
        if (craft) Check(v.Power.FuelUnits < fuelled, $"{name}: the trip burned fuel from its storage ({fuelled:F1} fuel units to {v.Power.FuelUnits:F1}, {v.Storage.Count("energy-cell")} cells left)");
        _game.Mode = GameMode.Creative;

        _game.Survivor.StandUp();
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Survivor.PlaceOutside((v.Body.InParentPosition + N.Vector3.UnitY * 30f).ToGodot().ToNumerics());
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>The hull's height over the terrain under it, trees and all else left out (the probe under a vessel meets a canopy).</summary>
    float Height(Vessel v) => v.Body.InParentPosition.Y - _game.Zone.Grounds.Natural(v.Body.InParentPosition.X, v.Body.InParentPosition.Z);

    /// <summary>Tree crowns still standing over a structure's footprint, higher than its top.</summary>
    int CrownsOver(Vessel v)
    {
        var (lo, hi) = v.Structure.Bounds();
        float reach = 0.5f * v.Structure.Grid.CellSize * MathF.Max(hi.X - lo.X + 1, hi.Z - lo.Z + 1);
        float top = v.Body.InParentPosition.Y + v.Body.Shape.Height - v.Body.Shape.FeetBelowOrigin;
        return _game.Zone.Streamer.SolidsNear(v.Body.InParentPosition.ToGodot(), reach, canopies: true).Count(s => s.solid.IsCanopy && s.solid.Center.Y + s.offset.Y > top);
    }

    /// <summary>Take off, hover hands off, fly forward, let go and stop, land: the game's own keys.</summary>
    IEnumerable<int> Fly(Vessel v)
    {
        string name = v.Structure.Name;
        Controls c = _game.Controls;
        float ground = Height(v);
        int blocks = v.Structure.BlockCount;
        Listen(v);
        c.Hold(Key.Space);
        int t = 0;
        for (; t < 600 && Height(v) < ground + 8f; t++) yield return 0;
        c.Hold(Key.Space, false);
        Check(Height(v) >= ground + 8f, $"{name}: takes off and climbs 8 m in {t / 60f:F1} s{(Height(v) < ground + 8f ? $" (from {ground:F1} to {Height(v):F1} m over the ground; console: {v.Controller?.ConsoleMessage}; pilot {v.Roles.Pilot}, lift margin {v.Stats?.LiftMargin:F0} kN; {Over(v, 8f)}){Trouble(v, blocks)}" : "")}");

        Vector3 start = v.Body.InParentPosition.ToGodot();
        for (t = 0; t < 600 && MathF.Abs(v.Body.InParentVelocity.Y) > 0.3f; t++) yield return 0;
        float held = Height(v);
        foreach (int x in _drive.Wait(120)) yield return x;
        Check(MathF.Abs(Height(v) - held) < 1f && MathF.Abs(v.Body.InParentVelocity.Y) < 0.5f,
            $"{name}: hands off, the climb stops in {t / 60f:F1} s and it hovers ({Height(v) - held:+0.0;-0.0} m in 2 s)");
        Check(v.Structure.GravityOn && v.GravityHolds, $"{name}: its gravity holds aloft on its bank (T4.11: its draw met in full; {v.Power.CapacityMJ:F0} MJ bank, {v.Power.Supply:P0} supplied)");

        bool clear = false;
        foreach (int x in ClearLeg(v, found => clear = found)) yield return x;
        Listen(v);
        if (clear) foreach (int x in Forward(v, blocks)) yield return x; // (else its leg's check has failed, naming what stands there)

        // Back over the ground it rose from (cleared when it was set down: elsewhere it may meet trees), then down:
        // Ctrl to sink, slower near the ground, hands off once it stops sinking.
        var pilot = new Pilot(_game, _drive);
        for (t = 0; t < 60 * 60; t++)
        {
            Vector3 p = v.Body.InParentPosition.ToGodot();
            if (new Vector2(p.X - start.X, p.Z - start.Z).Length() < 1.5f && v.Body.InParentVelocity.Length() < 0.5f) break;
            pilot.Creep(v, start, true);
            yield return 0;
        }
        c.ReleaseAll();
        var heights = new Queue<float>();
        bool keel = false; // a hull with no pads: down on its keel at its rest height, not sinking
        for (t = 0; t < 120 * 60 && !v.Controller.Frozen; t++)
        {
            // The sink rate it really makes over half a second (pressed onto the ground, the flight model still asks for some).
            float agl = Height(v) - ground;
            heights.Enqueue(agl);
            float wanted = agl > 25f ? -6f : agl > 6f ? -2.5f : -1f;
            float vy = heights.Count > 30 ? (agl - heights.Dequeue()) * 2f : wanted;
            // Down on whatever it came to (the ground, or a tree that takes it): hands off, and it lands there.
            bool down = heights.Count >= 30 && MathF.Abs(vy) < 0.2f;
            if (down && agl < 0.6f && !v.Structure.Blocks().Any(b => v.Structure.TypeOf(b.block).Function == "gear")) { keel = true; break; }
            float now = v.Body.InParentVelocity.Y; // steer on the hull's own velocity, judge touchdown on the height
            c.Hold(Key.Ctrl, !down && now > wanted + 0.5f);
            c.Hold(Key.Space, !down && now < 2f * wanted - 1f);
            if (t % 600 == 599) GD.Print($"    ({name} landing: {agl:F1} m over its rest height, sinking {-vy:F1} m/s, drifting {new Vector2(v.Body.InParentVelocity.X, v.Body.InParentVelocity.Z).Length():F1} m/s)");
            yield return 0;
        }
        c.ReleaseAll();
        float up = MathX.Up(v.Body.InParentRotation).Y;
        // A hull with no pads rests on its keel: it lands when it is back at its rest height and still.
        bool padless = !v.Structure.Blocks().Any(b => v.Structure.TypeOf(b.block).Function == "gear");
        bool landed = v.Controller.Frozen || padless && keel;
        Check(landed && up > 0.97f && Whole(v, blocks), $"{name}: lands and settles upright (up {up:F3}, {Height(v):F1} m over the ground, {new Vector2(v.Body.InParentPosition.X - start.X, v.Body.InParentPosition.Z - start.Z).Length():F0} m from the spot){Trouble(v, blocks)}");
        Listen(null);
    }

    /// <summary>W for a second, then hands off: how fast it goes and how soon it stops.</summary>
    IEnumerable<int> Forward(Vessel v, int blocks)
    {
        Controls c = _game.Controls;
        c.Hold(Key.W);
        foreach (int x in _drive.Wait(Held(CoreMode.Flight))) yield return x;
        c.Hold(Key.W, false);
        float fast = v.Body.InParentVelocity.Length();
        int t = 0;
        for (; t < 900 && v.Body.InParentVelocity.Length() > 1f; t++) yield return 0;
        Check(fast > 5f && t < 60 * (fast / 6f + 3f) && Whole(v, blocks), $"{v.Structure.Name}: flies forward to {fast:F0} m/s in 1 s and stops within {t / 60f:F1} s of letting go{Trouble(v, blocks)}");
    }

    /// <summary>
    /// From where it landed (the trees within 40 m felled first, printed: a hop that breaks one would meet another world the second
    /// time), its capacitor full each time, in still air: the same inputs fly the same 4 s hop twice, tick for tick (up, a little way
    /// forward with a turn, then hands off, hovering: a powered touchdown can dent a heavy hull, and a test can't mend it, so the
    /// second hop would start from another state). The hop is flown once first, not compared (set-up): a craft in flight has the
    /// ground's collision streamed in further round it, which the first hop brings in as it goes.
    /// </summary>
    IEnumerable<int> Replay(Vessel v)
    {
        string name = v.Structure.Name;
        Controls c = _game.Controls;
        N.Vector3 at = v.Body.InParentPosition;
        N.Quaternion rot = v.Body.InParentRotation;
        GD.Print($"    ({name}: {Playthrough.Clearing(_game.Zone, at.ToGodot(), 40f)} trees and boulders felled round it for the hops)");
        var weather = _game.Zone.Physics.ForceProviders.ToList();
        _game.Zone.Physics.ForceProviders.Clear();
        var runs = new List<List<N.Vector3>>();
        // What each hop met (the ground, a block, a creature) and the hull it flew with: the reason, if the two part.
        var met = new List<string>[] { new(), new(), new() };
        int tick = 0, hop = 0;
        void Met(ImpactInfo i) { if (i.Body == v.Body) met[hop].Add($"{i.Other?.Label ?? i.Surface.ToString()} at tick {tick}, {i.Speed:F1} m/s"); }
        _game.Zone.Physics.Impact += Met;
        var hull = new string[3];
        for (int run = 0; run < 3; run++)
        {
            hop = run;
            v.Controller.PlaceLanded(v.Body, at, MathX.Heading(rot));
            v.Body.InParentRotation = rot;
            v.Flight.State = FlightState.At(rot.ToBasis());
            v.Power.ChargeMJ = v.Power.CapacityMJ; // the same state each time: its capacitor full (a short one browns the thrust out as it drains)
            v.Binding.Teleport();
            for (int i = 0; i < 3; i++) yield return 0;
            hull[run] = $"{v.Structure.Count} blocks, {v.Body.Mass:F0} kg, damage {v.Body.Damage:F2}";
            var track = new List<N.Vector3>();
            for (tick = 0; tick < 240; tick++)
            {
                c.Hold(Key.Space, tick < 70);
                c.Hold(Key.W, tick is > 40 and < 90);
                c.Look = new Vector2(tick is > 50 and < 80 ? 3f : 0f, 0f);
                yield return 0;
                track.Add(v.Body.InParentPosition);
            }
            c.ReleaseAll();
            runs.Add(track);
        }
        _game.Zone.Physics.Impact -= Met;
        _game.Zone.Physics.ForceProviders.AddRange(weather);
        float diff = runs[1].Zip(runs[2], N.Vector3.Distance).Max();
        int apart = runs[1].Zip(runs[2], (a, b) => a == b).TakeWhile(same => same).Count();
        string Hop(int r) => $"hop {r}: {hull[r]}, met {(met[r].Count == 0 ? "nothing" : string.Join("; ", met[r].Take(4)))}";
        Check(diff == 0f && N.Vector3.Distance(runs[1][^1], at) > 3f,
            $"{name}: the same inputs fly the same 4 s hop twice from where it landed, in still air (max difference {diff} m over {runs[1].Count} ticks{(diff > 0f ? $", apart from tick {apart}; {Hop(1)}; {Hop(2)}" : "")}; it ended {N.Vector3.Distance(runs[1][^1], at):F1} m off)");
        v.Controller.PlaceLanded(v.Body, at, MathX.Heading(rot));
        v.Body.InParentRotation = rot;
        v.Binding.Teleport();
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>A hover craft runs forward on its plates and stops when let go.</summary>
    IEnumerable<int> Drive(Vessel v)
    {
        string name = v.Structure.Name;
        Controls c = _game.Controls;
        foreach (int x in _drive.Wait(60)) yield return x;
        bool clear = false;
        foreach (int x in ClearLeg(v, found => clear = found)) yield return x;
        if (!clear) yield break; // (its leg's check has failed, naming what stands there)
        int blocks = v.Structure.BlockCount;
        Listen(v);
        N.Vector3 from = v.Body.InParentPosition;
        c.Hold(Key.W);
        foreach (int x in _drive.Wait(Held(CoreMode.Hover))) yield return x;
        c.Hold(Key.W, false);
        float Flat() => new Vector2(v.Body.InParentVelocity.X, v.Body.InParentVelocity.Z).Length();
        float fast = Flat(), ran = new Vector2(v.Body.InParentPosition.X - from.X, v.Body.InParentPosition.Z - from.Z).Length();
        int t = 0;
        for (; t < 900 && Flat() > 1f; t++) yield return 0;
        Check(ran > 5f && t < 60 * (fast / 5f + 3f) && Whole(v, blocks), $"{name}: rides its plates {ran:F0} m in 2 s, up to {fast:F0} m/s, and stops within {t / 60f:F1} s (velocity {v.Body.InParentVelocity}, {v.AboveGround:F1} m over the ground, up {MathX.Up(v.Body.InParentRotation).Y:F2}){Trouble(v, blocks)}");
        Listen(null);
        Check(v.Structure.GravityOn && v.GravityHolds, $"{name}: its gravity holds riding on its bank (T4.11: its draw met in full; {v.Power.CapacityMJ:F0} MJ bank, {v.Power.Supply:P0} supplied)");
    }
}

/// <summary>
/// Where a person can stand and walk on a structure, in half metres: on the top of a full block, a half block or a step of
/// a stair, with 1.8 m clear overhead, stepping up or down at most 0.5 m to the next cell, and on the ground under its
/// lowest cells all round it (a structure stands on its lowest face). Open doors, lights and ladders are walked through.
/// </summary>
public sealed class WalkGrid
{
    readonly Structure _s;
    readonly int _ground;
    /// <summary>Standing places: column and height in half metres (a cell spans 2y-1 to 2y+1).</summary>
    public readonly HashSet<(int X, int Z, int H)> Nodes = new(), Reached = new();
    const int Headroom = 4; // 1.8 m, in half metres, rounded up

    public WalkGrid(Structure s)
    {
        _s = s;
        var (min, max) = s.Bounds();
        _ground = 2 * min.Y - 1;
        for (int x = min.X - 2; x <= max.X + 2; x++)
            for (int z = min.Z - 2; z <= max.Z + 2; z++)
            {
                if (Fits(x, z, _ground, null)) Nodes.Add((x, z, _ground));
                for (int y = min.Y; y <= max.Y; y++)
                {
                    var c = new Int3(x, y, z);
                    if (!s.TryGetBlock(c, out Int3 anchor, out Block b)) continue;
                    BlockType t = s.TypeOf(b);
                    if (s.ShapeOf(b).IsStairs)
                    {
                        if (Fits(x, z, 2 * y, c)) Nodes.Add((x, z, 2 * y));
                        if (Fits(x, z, 2 * y + 1, c)) Nodes.Add((x, z, 2 * y + 1));
                    }
                    else if (Floor(c, anchor, b) is int top && Fits(x, z, top, null)) Nodes.Add((x, z, top));
                }
            }
        // Walk from the ground outside, at its corner.
        var open = new Queue<(int, int, int)>();
        var start = (min.X - 2, min.Z - 2, _ground);
        if (Nodes.Contains(start)) { Reached.Add(start); open.Enqueue(start); }
        while (open.Count > 0)
        {
            var (x, z, h) = open.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (0, 0) })
                for (int dh = -1; dh <= 1; dh++)
                {
                    var n = (x + dx, z + dz, h + dh);
                    if ((dx, dz, dh) == (0, 0, 0) || !Nodes.Contains(n) || !Reached.Add(n)) continue;
                    open.Enqueue(n);
                }
        }
    }

    /// <summary>What a person can't share a cell with: anything but an open way (a door, a light, a ladder).</summary>
    bool Blocks(Int3 c) => _s.TryGetBlock(c, out _, out Block b) && !(_s.TypeOf(b).IsDoor || _s.TypeOf(b).IsLight || _s.TypeOf(b).IsLadder);

    /// <summary>The height a block's cell can be stood on, in half metres, or null (a slope, a part's insides, a door).</summary>
    int? Floor(Int3 c, Int3 anchor, Block b)
    {
        BlockType t = _s.TypeOf(b);
        if (t.IsArmor)
        {
            if (_s.AttachCoverage(b, Dir.PosY) == Coverage.Full) return 2 * c.Y + 1;
            return _s.ShapeOf(b).Id == "half" && Orientations.ToWorld(b.Rot, Dir.PosY) == Dir.PosY ? 2 * c.Y : null;
        }
        // A device's top, where its cell is the top of the block.
        if (t.Collide != Collide.Cell || t.IsDoor) return null;
        return _s.TryGetBlock(c + Int3.UnitY, out Int3 above, out _) && above == anchor ? null : 2 * c.Y + 1;
    }

    /// <summary>A person stands at this height in the column with 1.8 m clear (a stair's own cell excepted).</summary>
    bool Fits(int x, int z, int h, Int3? own)
    {
        for (int y = (int)MathF.Floor((h + 1) / 2f); 2 * y - 1 < h + Headroom; y++)
        {
            var c = new Int3(x, y, z);
            if (c != own && 2 * y + 1 > h && Blocks(c)) return false;
        }
        return true;
    }

    /// <summary>On the ground round the structure, not on the structure.</summary>
    public bool OnGround((int X, int Z, int H) n) => n.H == _ground;

    /// <summary>Under a roof: something above it in its column.</summary>
    public bool Roofed((int X, int Z, int H) n)
    {
        var (_, max) = _s.Bounds();
        for (int y = (n.H + 1) / 2; y <= max.Y; y++)
            if (Blocks(new Int3(n.X, y, n.Z))) return true;
        return false;
    }

    /// <summary>Clear height over a place to the first thing above it, half metres.</summary>
    public int Clear((int X, int Z, int H) n)
    {
        var (_, max) = _s.Bounds();
        for (int y = (int)MathF.Ceiling(n.H / 2f); y <= max.Y; y++)
            if (2 * y - 1 >= n.H && Blocks(new Int3(n.X, y, n.Z))) return 2 * y - 1 - n.H;
        return int.MaxValue;
    }

    /// <summary>The head room a body needs over every place it walks, metres: 1.9 m of body and a 10 cm margin.</summary>
    public const float HeadRoom = 2f;

    /// <summary>
    /// Free height over a place for a body that is not only above its own cell: its head reaches into the next cell on
    /// the way up (a stair's step ahead stands higher), so it is the ceiling over the place less the highest place walked
    /// to from it in plan, half metres.
    /// </summary>
    int HeadAt((int X, int Z, int H) n)
    {
        int top = n.H;
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (0, 0) })
            for (int dh = 0; dh <= 1; dh++)
                if (Reached.Contains((n.X + dx, n.Z + dz, n.H + dh))) top = Math.Max(top, n.H + dh);
        int c = Clear(n);
        return c == int.MaxValue ? c : c - (top - n.H);
    }

    /// <summary>Places walked where a body would have to duck.</summary>
    public IEnumerable<(int X, int Z, int H)> Ducks() => Reached.Where(n => !OnGround(n) && HeadAt(n) < HeadRoom * 2);

    /// <summary>The least head room anywhere walked on the structure, half metres.</summary>
    public int LeastHeadRoom() => Reached.Where(n => !OnGround(n)).Select(HeadAt).DefaultIfEmpty(int.MaxValue).Min();

    /// <summary>In a doorway or on a stair, where the room rules are let off.</summary>
    public bool OnStairsOrDoor((int X, int Z, int H) n)
    {
        int y = (n.H + 1) / 2;
        bool Is(Int3 c, Func<Block, bool> f) => _s.TryGetBlock(c, out _, out Block b) && f(b);
        return Is(new Int3(n.X, y, n.Z), b => _s.TypeOf(b).IsDoor) || Is(new Int3(n.X, (int)MathF.Floor(n.H / 2f), n.Z), b => _s.ShapeOf(b).IsStairs)
            || Is(new Int3(n.X, y - 1, n.Z), b => _s.ShapeOf(b).IsStairs);
    }

    /// <summary>In a 2 x 2 square of places at its height (doorways and stairs are let off: a door is as wide as it is).</summary>
    public bool Wide((int X, int Z, int H) n)
    {
        if (OnStairsOrDoor(n)) return true;
        foreach (var (dx, dz) in new[] { (0, 0), (-1, 0), (0, -1), (-1, -1) })
        {
            bool all = true;
            for (int i = 0; i < 2 && all; i++)
                for (int k = 0; k < 2 && all; k++) all = Reached.Contains((n.X + dx + i, n.Z + dz + k, n.H));
            if (all) return true;
        }
        return false;
    }

    /// <summary>Why a door doesn't stand across its doorway, or null.</summary>
    public string DoorProblem(Int3 anchor, Block b)
    {
        BlockType t = _s.TypeOf(b);
        if (Orientations.ToWorld(b.Rot, Dir.PosY) != Dir.PosY) return "not upright";
        if (t.Size.Z != 1) return "thicker than a cell";
        Int3 through = Orientations.ToWorld(b.Rot, Dir.NegZ).Vec(), across = Orientations.ToWorld(b.Rot, Dir.PosX).Vec();
        var cells = _s.CellsOf(anchor, b).ToList();
        int bottom = cells.Min(c => c.Y);
        foreach (Int3 c in cells.Where(c => c.Y == bottom))
            foreach (Int3 side in new[] { c + through, c - through })
                if (!Reached.Contains((side.X, side.Z, 2 * bottom - 1))) return $"no floor walked to at {side}";
        foreach (Int3 c in cells)
            foreach (Int3 flank in new[] { c + across, c - across })
                if (!cells.Contains(flank) && !(_s.TryGetBlock(flank, out _, out Block w) && _s.TypeOf(w).IsArmor)) return $"no wall beside it at {flank}";
        bool people = t.Size.X <= 2 && t.Size.Y == 2;
        if (!people && t.Size.Y <= 2) return $"a {t.Size.X}x{t.Size.Y} door is neither a people door (1x2, 2x2) nor a vehicle opening";
        return null;
    }

    /// <summary>Every machine, locker and chair (not armour, a jet, a door, a lamp, a leg or the core) shut in a room, by anchor.</summary>
    public HashSet<Int3> Shut() => _s.Blocks().Where(x => { BlockType t = _s.TypeOf(x.block); return !t.IsArmor && !t.IsThruster && !t.IsDoor && !t.IsLight && t.Collide == Collide.Cell && t.Function != "gear" && t.Id != "core"; })
        .Where(x => ShutIn(x.pos, x.block)).Select(x => x.pos).ToHashSet();

    /// <summary>A device in a room (a 3 m clear standing place beside it) that no walk from outside reaches.</summary>
    public bool ShutIn(Int3 anchor, Block b)
    {
        bool room = false;
        foreach (Int3 c in _s.CellsOf(anchor, b))
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (int h = 2 * c.Y - 1; h <= 2 * c.Y + 1; h++)
                {
                    var n = (c.X + dx, c.Z + dz, h);
                    if (Reached.Contains(n)) return false;
                    room |= Nodes.Contains(n) && Roofed(n) && Clear(n) >= 6;
                }
        return room;
    }

    /// <summary>A chair is reached when someone can stand beside one of its cells, on its floor.</summary>
    public bool SeatReached(Int3 anchor, Block b)
    {
        var cells = _s.CellsOf(anchor, b).ToList();
        int floor = 2 * cells.Min(c => c.Y) - 1;
        foreach (Int3 c in cells)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (int dh = -1; dh <= 1; dh++)
                    if (Reached.Contains((c.X + dx, c.Z + dz, floor + dh))) return true;
        return false;
    }
}
