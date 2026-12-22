using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Construction;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A craft weighs what it carries (T7.39; DESIGN.md 13: "Structure mass is blocks, devices, cargo and docked craft"; owner, 22 Dec: "Things
/// have weight, it's like a truckload of bricks vs a truckload of feathers"), on a fresh random world: things put aboard, taken out, made,
/// shot loose, taken to orbit and folded with weigh what the item list says from the next tick on, and move its balance; a loaded craft
/// parked on another weighs on it; one loaded past its lift in a hover sinks and never drops. Then every stock craft is flown with its hold
/// full of iron ore, and full of what its own devices use, on a common world's pull and a heavy one's: listed, and each lifts or not as its
/// own numbers say. <c>--plan=file.gbp</c> puts another blueprint beside the library's; <c>--part=</c> aboard, stock or space runs one part.
/// </summary>
public partial class WeightTest : FocusScene
{
    Game.Game _game;
    Driver _drive;
    Playthrough _play;

    protected override double WatchdogMinutes => 30;

    GameData Data => _game.Zone.Data;

    protected override IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is what a craft weighs, not the body");
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        string part = Arg("part");
        if (part is null or "aboard") foreach (int x in Aboard()) yield return x;
        if (part is null or "stock") foreach (int x in Stock()) yield return x;
        if (part is null or "space") foreach (int x in Space()) yield return x;
        if (part == "fill") foreach (int x in Fill()) yield return x;
    }

    // ---- What it should weigh ---------------------------------------------------------------------------------------

    /// <summary>What a structure's blocks weigh, each by its own mass, kg.</summary>
    static double Blocks(Structure s) => s.Blocks().Where(b => !b.block.IsFiller).Sum(b => (double)s.StatsOf(b.block).Mass) * 1000;

    /// <summary>What a store holds, each thing by the item list's own mass, kg.</summary>
    double Held(SharedStorage store) => store.Sum(kv => kv.Value * Data.Items.Item(kv.Key).MassKg);

    /// <summary>A craft's weight against its blocks and what it holds: its body's, and what its engines are told to lift.</summary>
    bool Weighs(Vessel v, out string said)
    {
        double lockers = v.InLockers().Sum(kv => kv.Value * Data.Items.Item(kv.Key).MassKg);
        double due = Blocks(v.Structure) + Held(v.Storage) + lockers, told = v.Stats == null ? due : v.Stats.Mass * 1000.0 - v.Body.Carried;
        said = $"{v.Body.Mass:F0} kg, {told:F0} to its engines, of {Blocks(v.Structure):F0} in blocks and {Held(v.Storage) + lockers:F0} aboard";
        double near = Math.Max(5, due * 1e-4);
        return Math.Abs(v.Body.Mass - due) < near && Math.Abs(told - due) < near;
    }

    Structure Starter(string name) => Data == null ? null : _game.Menu.Root.Blueprints.Library.Starters.First(e => e.Name == name).Plan;

    Structure Read(Structure plan) => TestRows.Ours(Blueprint.Load(Blueprint.Save(plan), Data.Catalogue, out _));

    /// <summary>Set down whole on open ground cleared for it, its bank full.</summary>
    IEnumerable<int> Stand(Structure plan, float height, Action<Vessel> stood)
    {
        Structure s = Read(plan);
        var (lo, hi) = s.Bounds();
        float span = MathF.Max(12f, MathF.Max(hi.X - lo.X, hi.Z - lo.Z) + 4f);
        Vector3 spot = _play.FlatSpot(_game.Start, 60f + 50f * _spots, _spots * 1.1f, 1f, span: span);
        _spots++;
        Playthrough.Clearing(_game.Zone, spot, span);
        Vessel v = Vessel.Spawn(_game.Zone, s, spot.ToNumerics() + N.Vector3.UnitY * (StructureBridge.ShapeOf(s).FeetBelowOrigin + height), 0f, landed: true);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(5)) yield return x;
        stood(v);
    }

    int _spots;
    string Locker => Data.Catalogue.Types.First(t => t?.IsLocker == true).Id;

    // ---- Everything put in and taken out ----------------------------------------------------------------------------

    IEnumerable<int> Aboard()
    {
        Vessel v = null;
        foreach (int x in Stand(Starter("Shuttle"), 0.1f, made => v = made)) yield return x;
        var steps = new List<string>();
        N.Vector3 bare = v.Body.CenterOfMass;
        double empty = v.Body.Mass;
        IEnumerable<int> After(string what, Action act)
        {
            act();
            foreach (int x in _drive.Wait(2)) yield return x;
            if (!Weighs(v, out string said)) steps.Add($"{what}: {said}");
            else GD.Print($"  ({what}: {said})");
        }
        foreach (int x in After("empty", () => { })) yield return x;
        foreach (int x in After("loaded with iron ore", () => v.Storage.Add("iron-ore", 9000))) yield return x;
        // Its balance goes to its hold by the share of the weight in it.
        var holds = v.Structure.Blocks().Where(b => !b.block.IsFiller && v.Structure.TypeOf(b.block).IsContainer).Select(b => StructureBridge.BlockCenter(v.Structure, b.pos, b.block)).ToList();
        N.Vector3 hold = holds.Aggregate(N.Vector3.Zero, (a, b) => a + b) / holds.Count;
        double load = Held(v.Storage);
        N.Vector3 due = (bare * (float)empty + hold * (float)load) / (float)(empty + load);
        Check(N.Vector3.Distance(v.Body.CenterOfMass, due) < 0.02f && N.Vector3.Distance(due, bare) > 0.1f,
            $"its balance follows its cargo: {N.Vector3.Distance(v.Body.CenterOfMass, bare):F2} m from where it was empty, {N.Vector3.Distance(due, bare):F2} due");
        foreach (int x in After("plates beside it", () => v.Storage.Add("combat-plate", 500))) yield return x;
        foreach (int x in After("half the ore taken out", () => v.Storage.TryTake(new Bill().Add("iron-ore", 4500)))) yield return x;
        foreach (int x in After("a feather's load of biomass", () => v.Storage.Add("biomass", 2000))) yield return x;
        // A locker stood on it, filled and emptied: its own things weigh where it stands.
        Int3 top = v.Structure.Blocks().Where(b => !b.block.IsFiller).Select(b => b.pos + new Int3(0, 1, 0)).Where(p => Building.Check(v.Structure, p, Building.Make(v.Structure, Data.Catalogue.Type(Locker))) == PlaceError.None).OrderByDescending(p => Math.Abs(p.Z)).ThenBy(p => p.X).First();
        Building.Place(v.Structure, top, Building.Make(v.Structure, Data.Catalogue.Type(Locker)), Claim.Sleepers);
        v.ApplyEdits();
        foreach (int x in _drive.Wait(2)) yield return x;
        double unlocked = v.Body.Mass;
        foreach (int x in After("plates in a locker", () => v.Stow(top, new Bill().Add("combat-plate", 60), 0))) yield return x;
        Check(v.Hold(top) is { } stowed && stowed.Storage["combat-plate"] > 0 && Math.Abs(v.Body.Mass - unlocked - stowed.Storage.MassKg) < 5,
            $"what a locker holds weighs too: {v.Hold(top)?.Storage.MassKg:F0} kg put in it, {v.Body.Mass - unlocked:F0} kg heavier");
        foreach (int x in After("and out again", () => v.Hold(top).Storage.TryTake(v.Hold(top).Storage.Contents))) yield return x;
        // Its hold shot away: what no container is left for goes out of it, and its weight with it.
        Int3 at = v.Structure.Blocks().First(b => !b.block.IsFiller && v.Structure.TypeOf(b.block).IsContainer).pos;
        foreach (int x in After("a container shot away", () => v.Hits.Shot(at, v.Body.ToParent(StructureBridge.CellCenter(v.Structure, at)), N.Vector3.UnitY, 1e6f, DamageType.Kinetic))) yield return x;
        bool gone = !v.Structure.Has(at);
        foreach (int x in After("emptied", () => v.Storage.TryTake(v.Storage.Contents))) yield return x;
        Check(steps.Count == 0 && gone, $"loaded, unloaded, shot and emptied, it weighs its blocks and what it holds, by each item's own mass, two ticks later ({string.Join("; ", steps)}{(gone ? "" : "; the container still stands")})");
        _game.Zone.Remove(v);

        // Machines draw from the hold and put in it what they make.
        Vessel post = null;
        foreach (int x in Stand(Starter("Outpost"), 0.1f, made => post = made)) yield return x;
        post.Storage.Add("fusion-cell", 20);
        post.Storage.Add("iron-ore", 400);
        foreach (int x in _drive.Wait(60)) yield return x;
        double before = post.Body.Mass;
        ItemDef made1 = Data.Items.Items.Where(i => i.Recipe != null && i.Recipe.Inputs.All(n => n.Item.Id == "iron-ore")).OrderBy(i => i.Id, StringComparer.Ordinal).FirstOrDefault()
            ?? throw new InvalidOperationException("SET-UP MISS: nothing is made of iron ore alone");
        var (_, machine) = post.Machines.First();
        OrderResult order = machine.Order(made1.Id, 20);
        for (int t = 0; t < 60 * 120 && post.Storage[made1.Id] == 0; t++) yield return 0;
        foreach (int x in _drive.Wait(2)) yield return x;
        bool right = Weighs(post, out string crafted);
        Check(order.Ok && post.Storage[made1.Id] > 0 && right, $"a base's constructor makes {post.Storage[made1.Id]} {made1.Id} of the ore it holds, and it weighs what is left and what was made ({before:F0} kg before; {crafted}; {order.Message})");
        _game.Zone.Remove(post);

        // A loaded craft parked on another weighs on it, its cargo too.
        Vessel carrier = null, skiff = null;
        foreach (int x in Stand(Starter("Hauler"), 0.1f, made => carrier = made)) yield return x;
        foreach (int x in Stand(Starter("Skiff"), 0.1f, made => skiff = made)) yield return x;
        bool parked = _game.Zone.Physics.Park(skiff.Body, carrier.Body);
        foreach (int x in _drive.Wait(3)) yield return x;
        double light = carrier.Body.Carried;
        skiff.Storage.Add("iron-ore", 1500);
        foreach (int x in _drive.Wait(3)) yield return x;
        double heavy = carrier.Body.Carried, all = Blocks(carrier.Structure) + Blocks(skiff.Structure) + 1500 * Data.Items.Item("iron-ore").MassKg;
        Check(parked && Math.Abs(heavy - light - 1500 * Data.Items.Item("iron-ore").MassKg) < 5 && Math.Abs(carrier.Stats.Mass * 1000.0 - all) < all * 1e-4,
            $"a craft parked on another weighs on it with its cargo: {light:F0} kg, {heavy:F0} once loaded, {carrier.Stats.Mass * 1000:F0} for its engines to lift of {all:F0} due");
        _game.Zone.Physics.Unpark(skiff.Body);
        _game.Zone.Remove(skiff);
        _game.Zone.Remove(carrier);
        foreach (int x in Sinks()) yield return x;
    }

    /// <summary>Hovering near its limit, loaded a little past what it lifts: it sinks as the difference pulls it, never let go of.</summary>
    IEnumerable<int> Sinks()
    {
        Vessel v = null;
        foreach (int x in Stand(Starter("Shuttle"), 60f, made => v = made)) yield return x;
        v.Storage.Add("fusion-cell", 30);
        _game.Survivor.PlaceOutside(v.Body.Position + N.Vector3.UnitY * 6f);
        bool sat = _game.Survivor.Sit(v);
        _game.Controls.Hold(Key.Space);
        foreach (int x in _drive.Wait(90)) yield return x;
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.Wait(240)) yield return x;
        float g = _game.Zone.Physics.Zone.Strength, hung = v.Body.Velocity.Y;
        double lift = v.Stats.LiftMargin + v.Stats.Mass * g, over = lift * 1.05 / g * 1000 - v.Body.Mass; // kg to a twentieth past its lift
        // (Of the densest thing there is: its hold is small for its lift.)
        ItemDef dense = Data.Items.Items.MaxBy(i => i.MassKg / i.VolumeSu);
        int n = v.Storage.Add(dense.Id, (int)Math.Ceiling(over / dense.MassKg));
        float worst = 0f;
        for (int t = 0; t < 120; t++) { worst = MathF.Min(worst, v.Body.Velocity.Y); yield return 0; }
        double past = 1 - lift / (v.Body.Mass / 1000.0 * g), pull = past * g * 2; // m/s after two seconds, by the difference alone
        Check(sat && MathF.Abs(hung) < 0.5f && past > 0.01 && worst < -0.2f && -worst < pull * 1.5 + 0.5,
            $"hovering ({hung:F1} m/s), then loaded {past:P1} past its lift with {n} {dense.Id}: it sinks at {-worst:F1} m/s after 2 s, where the difference makes {pull:F1} and a fall {2 * g:F0} (seated {sat})");
        _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>What weighing it again costs with one thing put in its hold each tick (printed: a look, not a gate): the frame's share beside the same craft left alone.</summary>
    IEnumerable<int> Fill()
    {
        Structure plan = Arg("plan") is { } file ? Blueprint.Load(File.ReadAllText(file), Data.Catalogue, out _) : Starter("Shuttle");
        Vessel v = null;
        foreach (int x in Stand(plan, 0.1f, made => v = made)) yield return x;
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (bool filling in new[] { false, true, false, true })
        {
            var weigh = new List<double>();
            var tick = new List<double>();
            for (int t = 0; t < 300; t++)
            {
                if (filling) v.Storage.Add("iron-ore", 1);
                long from = System.Diagnostics.Stopwatch.GetTimestamp();
                v.TickWeight();
                weigh.Add(System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds);
                yield return 0;
                tick.Add(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000);
            }
            weigh.Sort();
            tick.Sort();
            GD.Print($"  ({plan.Name}, {v.Structure.BlockCount} blocks, {(filling ? "one thing put in each tick" : "left alone")}: weighed in {weigh[150]:F3} ms, {weigh[^3]:F3} at the worst 1%; the physics tick {tick[150]:F2} ms, {tick[^3]:F2} at the worst 1%)");
        }
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- The stock craft, full --------------------------------------------------------------------------------------

    /// <summary>What its own devices use: its fuel, its drives', its guns' ammunition.</summary>
    List<string> Uses(Structure s)
    {
        var types = s.Blocks().Where(b => !b.block.IsFiller).Select(b => s.TypeOf(b.block)).ToList();
        var ids = new List<string> { Data.Power.Fuels.MaxBy(f => f.FuelUnits / f.VolumeSu).Id };
        ids.AddRange(Data.Power.Drives.Where(d => types.Any(t => t.Function == d.Key)).Select(d => d.Value.Item));
        ids.AddRange(types.Select(t => Data.Mounts.OfItem(t.Id)).Where(d => d is { Ammo: not "" }).Select(d => d.Ammo));
        return ids.Distinct().ToList();
    }

    IEnumerable<int> Stock()
    {
        var plans = _game.Menu.Root.Blueprints.Library.Starters.Select(e => e.Plan).Where(p => p.Mode != CoreMode.Base).ToList();
        if (Arg("plan") is { } file)
            plans.Add(Blueprint.Load(File.ReadAllText(file), Data.Catalogue, out List<string> errors) ?? throw new InvalidOperationException($"SET-UP MISS: {file} doesn't load ({string.Join("; ", errors)})"));
        float own = _game.Zone.Physics.Zone.Strength;
        var odd = new List<string>();
        GD.Print("  | craft | full of | cargo t | weight t | lift at 1 g | lift at 2.2 g | flown at 1 g | flown at 2.2 g |");
        foreach (Structure plan in plans)
            foreach (string load in new[] { "iron-ore", null, "combat-plate" }) // (null: its own stores; plates, the densest, for a craft given by file)
            {
                if (load == "combat-plate" && plan != plans[^1] | Arg("plan") == null) continue;
                Vessel v = null;
                foreach (int x in Stand(plan, plan.Mode == CoreMode.Hover ? 0.1f : 60f, made => v = made)) yield return x;
                string fuel = Uses(plan)[0];
                v.Storage.Add(fuel, 20); // (enough to fly on)
                if (load != null) v.Storage.Add(load, int.MaxValue / 4);
                else
                {
                    List<string> uses = Uses(plan);
                    double each = v.Storage.FreeSu / uses.Count;
                    foreach (string id in uses) v.Storage.Add(id, (int)(each / Data.Items.Item(id).VolumeSu));
                }
                _game.Survivor.PlaceOutside(v.Body.Position + N.Vector3.UnitY * (v.Body.Shape.Height + 2f));
                bool sat = _game.Survivor.Sit(v);
                var said = new List<string>();
                var flew = new List<string>();
                foreach (float g in new[] { 1f, 2.2f })
                {
                    _game.Zone.Physics.Zone.Strength = g * Units.StandardGravity; // STAGING: a world's pull is its size's; the same ground stands for both
                    foreach (int x in _drive.Wait(10)) yield return x;
                    v.Power.ChargeMJ = v.Power.CapacityMJ;
                    v.Body.Velocity = N.Vector3.Zero; // (from rest each time: one still climbing from the lighter world rises on this one whatever it weighs)
                    HandlingStats st = v.Stats;
                    float from = v.Body.Position.Y;
                    _game.Controls.Hold(Key.Space);
                    foreach (int x in _drive.Wait(180)) yield return x;
                    _game.Controls.ReleaseAll();
                    float rose = v.Body.Position.Y - from;
                    said.Add($"{(st.LiftMargin + st.Mass * st.PlanetGravity) / (st.Mass * Units.StandardGravity):F2}");
                    flew.Add($"{(st.CanLiftOff ? "lifts" : "TOO HEAVY")}, {rose:+0.0;-0.0} m in 3 s");
                    if (plan.Mode != CoreMode.Hover && st.CanLiftOff != rose > 0.3f) odd.Add($"{plan.Name} at {g} g: {(st.CanLiftOff ? "said to lift" : "said too heavy")}, went {rose:F1} m");
                }
                _game.Zone.Physics.Zone.Strength = own;
                if (!sat || !Weighs(v, out string w)) odd.Add($"{plan.Name}: {(sat ? "not its weight" : "no seat")}");
                GD.Print($"  | {plan.Name} | {load ?? string.Join(", ", Uses(plan))} | {Held(v.Storage) / 1000:F1} | {v.Body.Mass / 1000:F1} | {said[0]} g | {said[1]} g | {flew[0]} | {flew[1]} |");
                _game.Survivor.StandUp();
                _game.Zone.Remove(v);
                foreach (int x in _drive.Wait(5)) yield return x;
            }
        Check(odd.Count == 0, $"every stock craft, its hold full, weighs its cargo, and lifts or doesn't as its own numbers say ({string.Join("; ", odd)})");
    }

    // ---- In orbit and at another star -------------------------------------------------------------------------------

    IEnumerable<int> Space()
    {
        Vessel v = null;
        foreach (int x in _drive.Harness.Ship(s => v = s)) yield return x;
        v.Storage.Add("iron-ore", 300);
        foreach (int x in _drive.Wait(3)) yield return x;
        bool ground = Weighs(v, out string down);
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        if (!_game.InOrbit) throw new InvalidOperationException("SET-UP MISS: it never reached orbit");
        v.Storage.TryTake(new Bill().Add("iron-ore", 100));
        foreach (int x in _drive.Wait(3)) yield return x;
        bool up = Weighs(v, out string above);
        Spaceflight flight = _game.Spaceflight;
        int star = flight.Stars.Galaxy.Neighbours(flight.StarHere, (float)v.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next()).First();
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        bool there = Weighs(v, out string far);
        Check(ground && up && there && flight.StarHere == star, $"on the ground, unloaded in orbit and folded to another star, it weighs what it holds (ground {down}; orbit {above}; there {far})");
    }
}
