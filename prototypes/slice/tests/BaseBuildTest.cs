using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// A base built from its core, by looking and clicking. On a fresh world, the sleeper stood beside flat ground with its trees
/// felled (printed) and the Sleeper tool, a core and the base's block stacks given (printed): the core set down founds a base;
/// two containers, a generator, a small constructor and two steel go onto it from the toolbar, each using one from its stack;
/// the generator burns the fuel put in its storage; the tool's blast takes one of its own blocks back to the bag whole and it
/// goes back on; STORE ORE + MATS fills its storage, and its small constructor makes a steel block from it. A command chair set on
/// its core (given, printed): sat in, out in the open, it gives no air. Then the Skiff's
/// blueprint by the projector (set going, printed, with the Skiff's parts given and the tree open): in Survival, holding the
/// button builds it piece by piece, every block where the blueprint has it and paid for from the pack, its body weighing what its
/// blocks do, flying on the blueprint's numbers and never pushed out of the ground; in Creative the same build uses nothing.
/// Crafting runs faster (printed); weather calm and creatures held still (printed).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BaseBuildTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class BaseBuildTest : FocusScene
{
    const double CraftScale = 40;
    const string Fuel = "energy-cell";
    protected override double WatchdogMinutes => 12;

    Game.Game _game;
    Driver Drive => Play.Drive;
    Slice.Items.PlayerInventory Pack => _game.Pack;
    Vessel _base;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin(CraftScale)) yield return x;
        _game = Play.Game;
        Quiet(_game);
        foreach (int x in ToolInHand(Play)) yield return x;
        Vector3 site = Play.FlatSpot(_game.Start, 60f, Rolled.Next(6), 0.3f, span: 12f);
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, site, 16f)} trees and boulders felled round the site)");
        foreach (int x in Found(site)) yield return x;
        if (_base != null)
        {
            foreach (int x in Blocks()) yield return x;
            foreach (int x in Power()) yield return x;
            foreach (int x in TakeBack()) yield return x;
            foreach (int x in Storage()) yield return x;
            foreach (int x in Chair()) yield return x;
        }
        foreach (int x in Projector(site)) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>A stack of an item given into the bag (set-up) and dragged onto a toolbar slot.</summary>
    IEnumerable<int> Carry(string item, int n, int slot)
    {
        Pack.Add(item, n);
        foreach (int x in Play.ToToolbar(item, slot)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
    }

    /// <summary>The core, given and on the toolbar, set down on the flat ground: it founds a base.</summary>
    IEnumerable<int> Found(Vector3 site)
    {
        foreach (int x in StandAt(_game, site + new Vector3(5f, 0f, 0f))) yield return x;
        GD.Print("  (set-up: a core given)");
        foreach (int x in Carry("core", 1, 3)) yield return x;
        Action<Vessel> started = v => _base = v;
        _game.Builder.Started += started;
        foreach (int x in Play.PlaceOnGround(3, site)) yield return x;
        _game.Builder.Started -= started;
        Check(_base != null && _base.Structure.Mode == CoreMode.Base && _base.Body.Motion == GalHack.Physics.Motion.Fixed && Pack["core"] == 0,
            $"the core set down on flat ground founds a base: base mode, a fixed body where it stands ('{_game.Builder.Verdict}')");
    }

    /// <summary>Set-up: the sleeper stood 3.5 m out from a face of one of the base's blocks.</summary>
    IEnumerable<int> StandOff(Int3 on, Dir face)
    {
        Vector3 core = _base.Body.InParentPosition.ToGodot();
        Vector3 faceAt = _base.ToWorld(StructureBridge.CellCenter(_base.Structure, on) + face.Vec().ToVector3());
        Vector3 outward = (faceAt - core) with { Y = 0f };
        foreach (int x in StandAt(_game, faceAt + (outward.LengthSquared() < 0.01f ? Vector3.Right : outward.Normalized()) * 3.5f)) yield return x;
    }

    /// <summary>Stood out from a face of the base, the block on a toolbar slot placed on it by looking and clicking.</summary>
    IEnumerable<int> PlaceOn(int slot, Int3 on, Dir face, Action<bool> placed)
    {
        foreach (int x in StandOff(on, face)) yield return x;
        foreach (int x in Play.PlaceBlock(slot, _base, on, face, placed)) yield return x;
    }

    /// <summary>Two containers, a generator, a small constructor and two steel, from their stacks on the toolbar.</summary>
    IEnumerable<int> Blocks()
    {
        var stacks = new[] { ("container", 2, 4), ("generator", 1, 5), ("smallfab", 1, 6), ("steel", 2, 8) };
        GD.Print($"  (set-up: the base's block stacks given: {string.Join(", ", stacks.Select(s => $"{s.Item2} {s.Item1}"))})");
        foreach (var (block, n, slot) in stacks)
        {
            Pack.Add(Play.BlockItem(block), n);
            foreach (int x in Play.BlockToToolbar(block, slot)) yield return x;
        }
        foreach (int x in Play.CloseMenu()) yield return x;
        int had = stacks.Sum(s => Pack[Play.BlockItem(s.Item1)]), built = 0;
        var steps = new (string block, int slot)[] { ("container", 4), ("container", 4), ("generator", 5), ("smallfab", 6), ("steel", 8), ("steel", 8) };
        foreach (var (block, slot) in steps)
        {
            var (on, face) = Play.RoomFor(_base, block);
            foreach (int x in PlaceOn(slot, on, face, p => built += p ? 1 : 0)) yield return x;
        }
        int used = had - stacks.Sum(s => Pack[Play.BlockItem(s.Item1)]);
        Check(built == steps.Length && used == steps.Length && _base.Structure.BlockCount == steps.Length + 1,
            $"{built} of {steps.Length} blocks built onto the base by looking and clicking, each using one from its stack ({used} used)");
        Check(Pack.Grid[8].IsEmpty && Pack[Play.BlockItem("steel")] == 0, "the steel stack is used up: its toolbar slot is empty");
    }

    /// <summary>Fuel into the base's storage by a double-click beside the bag: its generator burns it.</summary>
    IEnumerable<int> Power()
    {
        Pack.Add(Fuel, 10);
        GD.Print($"  (set-up: 10 {Fuel} given)");
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(_base)) yield return x;
        foreach (int x in Drive.ClickWidget("storage:open")) yield return x;
        foreach (int x in Drive.DoubleClickWidget($"bag:{Play.BagSlotOf(Fuel)}")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        foreach (int x in Drive.Wait(30)) yield return x;
        Check(_base.Machines.Count == 1 && _base.Storage.CapacitySu > 0 && _base.Storage.Count(Fuel) > 0 && _base.Powered,
            $"the base has a constructor, storage ({_base.Storage.CapacitySu:F0} SU) and power, its generator burning the {_base.Storage.Count(Fuel)} {Fuel} put in its storage");
    }

    /// <summary>The tool's blast at one of the base's own blocks: back in the bag whole; and it goes back on.</summary>
    IEnumerable<int> TakeBack()
    {
        string steel = Play.BlockItem("steel");
        int stock = Pack[steel];
        // Our block: a steel block on the base held by one face only (nothing else rests on it), found on the base as built; shot from the
        // side across from that face, and put back on it.
        GalHack.Structures.Structure s = _base.Structure;
        BlockType steelType = _game.Zone.Data.Catalogue.Type("steel");
        var (end, open) = s.Blocks().Where(b => s.TypeOf(b.block) == steelType && Dirs.All.Count(d => s.Has(b.pos + d.Vec())) == 1)
            .SelectMany(b => new[] { Dir.PosX, Dir.NegX, Dir.PosZ, Dir.NegZ }.Select(d => (b.pos, d)))
            .Where(t => s.Has(t.pos - t.d.Vec())).Cast<(Int3, Dir)?>().FirstOrDefault()
            ?? throw new InvalidOperationException($"no steel block on {s.Name} held by one side face only");
        foreach (int x in StandOff(end, open)) yield return x;
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x;
        foreach (int x in Drive.LookAt(_base.ToWorld(StructureBridge.CellCenter(s, end) + open.Normal() * 0.45f), 6)) yield return x;
        foreach (int x in Drive.Click()) yield return x;
        foreach (int x in Drive.Wait(3)) yield return x;
        Check(!_base.Structure.Has(end) && Pack[steel] == stock + 1, "the Sleeper tool's blast takes our block down and gives its item back to the bag");
        if (Pack[steel] == 0) { Fail("and it goes back on from the toolbar: no steel in the bag to put back"); yield break; }
        if (Pack.Grid[8].Item != steel)
        {
            foreach (int x in Play.BlockToToolbar("steel", 8)) yield return x;
            foreach (int x in Play.CloseMenu()) yield return x;
        }
        foreach (int x in PlaceOn(8, end - open.Vec(), open, _ => { })) yield return x;
        Check(_base.Structure.Has(end) && Pack[steel] == stock, "and it goes back on from the toolbar");
    }

    /// <summary>STORE ORE + MATS on the CORE tab fills the base's storage; its small constructor makes a steel block from it.</summary>
    IEnumerable<int> Storage()
    {
        string steel = Play.BlockItem("steel");
        Bill raw = _game.Zone.Data.Items.Graph.Expand(Bill.Of((steel, 1))).Leaves;
        foreach (var (id, n) in raw) Pack.Add(id, n);
        GD.Print($"  (set-up: what a steel block is made of, into the bag: {_game.Zone.Data.Items.Describe(raw)})");
        foreach (int x in Play.OpenMenu(MenuTab.Core)) yield return x;
        foreach (int x in Play.PickCore(_base)) yield return x;
        foreach (int x in Drive.ClickWidget("storage:store-raw")) yield return x;
        Check(raw.All(kv => Pack[kv.Key] == 0 && _base.Storage.Count(kv.Key) >= kv.Value), $"STORE ORE + MATS moves the bag's ore into the base's storage ({_game.Zone.Data.Items.Describe(raw)})");
        var c = _base.Machines.Values.FirstOrDefault();
        if (c == null) { Fail("the base has no constructor to make a steel block"); yield break; }
        int had = _base.Storage.Count(steel);
        foreach (int x in Play.Order("core", steel, 1)) yield return x;
        foreach (int x in Play.WaitFor(() => _base.Storage.Count(steel) > had, 60)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Check(_base.Storage.Count(steel) == had + 1, "its small constructor makes a steel block from what is stored, into the base's storage");
    }

    /// <summary>A command chair (given, printed) set on top of the base's core from a hop: sat in, out in the open, it gives no air (only a sealed room does).</summary>
    IEnumerable<int> Chair()
    {
        Pack.Add(Play.BlockItem("chair"), 1);
        GD.Print("  (set-up: a command chair given)");
        foreach (int x in Play.BlockToToolbar("chair", 7)) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        // Stood off the core's corner, where nothing is built beside it, to hop and look down on its top.
        foreach (int x in StandAt(_game, _base.ToWorld(StructureBridge.CellCenter(_base.Structure, Int3.Zero) + new N.Vector3(1.6f, 0f, 1.6f)))) yield return x;
        bool placed = false;
        foreach (int x in Play.Select(7)) yield return x;
        foreach (int x in Play.HopAndPlace(7, _base, Int3.Zero, Dir.PosY, p => placed = p)) yield return x;
        if (!Check(placed && _base.Seat != null, $"a command chair goes on top of the base's core ('{_game.Builder.Verdict}')")) yield break;
        foreach (int x in Drive.Board(_base)) yield return x;
        foreach (int x in Drive.Wait(30)) yield return x;
        Check(_game.Survivor.Seated == _base && !_game.Suit.InSealedRoom, $"sat in it out in the open, the suit gets no air from it: only a sealed room gives air (seated {_game.Survivor.Seated?.Name}, sealed {_game.Suit.InSealedRoom})");
        foreach (int x in Drive.Tap(Key.F)) yield return x;
        foreach (int x in Drive.Wait(10)) yield return x;
    }

    /// <summary>The Skiff's blueprint by the projector: built in Survival by holding the button, paid for; again in Creative, free.</summary>
    IEnumerable<int> Projector(Vector3 site)
    {
        Structure plan = _game.StarterPlan;
        Bill cost = _game.Builder.TotalCost(plan);
        foreach (var (id, n) in cost) Pack.Add(id, n);
        _game.Progress.AllOpen = true;
        GD.Print($"  (set-up: the Skiff's parts given, {_game.Zone.Data.Items.Describe(cost, 6)}, the tech tree opened, and the projector set going on its blueprint)");
        Vessel skiff = null;
        Bill bag = Pack.Storage.Contents;
        var spent = new Dictionary<string, int>(_game.Builder.Spent);
        bool half = false;
        var pushed = new List<Body>();
        void Pushed(RescueInfo r) => pushed.Add(r.Body);
        _game.Zone.Physics.Rescued += Pushed;
        foreach (int x in Build(site, 30f, (v, h) => (skiff, half) = (v, h))) yield return x;
        _game.Zone.Physics.Rescued -= Pushed;
        bool same = skiff != null && plan.Blocks().All(b => skiff.Structure.TryGet(b.pos, out Block got) && got.Type == b.block.Type && got.Shape == b.block.Shape && got.Rot == b.block.Rot);
        Check(skiff != null && skiff.Structure.Count == plan.Count && half && same,
            $"in Survival, holding the button builds the Skiff piece by piece: {skiff?.Structure.Count} of {plan.Count} blocks, every one where the blueprint has it");
        Check(cost.All(kv => bag[kv.Key] - Pack[kv.Key] == kv.Value && _game.Builder.Spent.GetValueOrDefault(kv.Key) - spent.GetValueOrDefault(kv.Key) == kv.Value),
            $"every block paid for from the pack: {string.Join(", ", cost.Select(kv => $"{bag[kv.Key] - Pack[kv.Key]}/{kv.Value} {kv.Key}"))}");
        // Built, it is the blueprint's craft: its body weighs what its blocks do, it flies on the numbers the blueprint gives on this
        // world (its pull, its air), and building it never pushed it out of the ground.
        var tunables = _game.Zone.Data.Handling;
        HandlingStats live = skiff?.Stats, planned = skiff == null ? null : HandlingModel.Compute(new StructureVessel(plan, tunables), HandlingFlight.Conditions(skiff.Controller.Zone), tunables);
        float weighs = StructureBridge.Mass(plan).Mass;
        bool numbers = live != null && MathF.Abs(live.Mass - planned.Mass) < 1e-3f && MathF.Abs(live.LiftMargin - planned.LiftMargin) < 1e-2f
                       && MathF.Abs(live.Accel(Direction.Forward) - planned.Accel(Direction.Forward)) < 1e-3f && live.TurnRate == planned.TurnRate && live.TopSpeed == planned.TopSpeed;
        Check(skiff != null && MathF.Abs(skiff.Body.Mass - weighs) < 0.5f && numbers && !pushed.Contains(skiff.Body),
            $"the Skiff's body weighs what its blocks do ({skiff?.Body.Mass:F0} of {weighs:F0} kg), it flies on the blueprint's four numbers "
            + (live == null ? "(it has none)" : $"({live.Accel(Direction.Forward):F1} of {planned.Accel(Direction.Forward):F1} m/s² forward, {live.TurnRate:F0} of {planned.TurnRate:F0}°/s, {live.TopSpeed:F0} of {planned.TopSpeed:F0} m/s, lift margin {live.LiftMargin:+0} of {planned.LiftMargin:+0} kN)")
            + $", and building never pushed it out of the ground ({pushed.Count(b => b == skiff?.Body)} rescues)");

        _game.Mode = GameMode.Creative;
        bag = Pack.Storage.Contents;
        spent = new Dictionary<string, int>(_game.Builder.Spent);
        Vessel twin = null;
        foreach (int x in Build(site, 55f, (v, _) => twin = v)) yield return x;
        Check(twin != null && twin.Structure.Count == plan.Count && Pack.Storage.Contents.Equals(bag)
              && _game.Builder.Spent.All(kv => spent.GetValueOrDefault(kv.Key) == kv.Value),
            $"in Creative the same blueprint builds whole ({twin?.Structure.Count} blocks) and uses nothing: the pack and the spend unchanged");
        _game.Mode = GameMode.Survival;
    }

    /// <summary>The projector's blueprint set down on a flat spot this far from the site (stood 7 m off it), then held to build: the structure, and whether it was seen half built.</summary>
    IEnumerable<int> Build(Vector3 site, float distance, Action<Vessel, bool> built)
    {
        Vector3 pad = Play.FlatSpot(site, distance, Rolled.Next(6), span: 10f);
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, pad, 12f)} trees and boulders felled round the pad)");
        foreach (int x in StandAt(_game, pad + (pad - site).Normalized() * 7f)) yield return x;
        foreach (int x in Play.Tool(Slice.Player.ToolMode.Gather)) yield return x; // (a block in hand would go down where the blueprint should)
        _game.Builder.Project();
        for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++)
            foreach (int x in Drive.LookAt(pad, 1)) yield return x;
        foreach (int x in Drive.Click()) yield return x;
        Vessel v = _game.Builder.Underway;
        if (v == null) { Fail($"in {_game.Mode}, the projector's blueprint set down on flat ground ('{_game.Builder.Verdict}')"); yield break; }
        int total = _game.StarterPlan.Count, stalls = 0;
        bool half = false;
        while (_game.Builder.Underway == v && stalls < 240)
        {
            int before = v.Structure.Count;
            Drive.Face(v.Body.InParentPosition.ToGodot());
            _game.Controls.Primary = true;
            yield return 0;
            stalls = v.Structure.Count > before ? 0 : stalls + 1;
            half |= v.Structure.Count * 2 >= total && v.Structure.Count < total;
        }
        _game.Controls.Primary = false;
        foreach (int x in Drive.Wait(5)) yield return x;
        built(v, half);
    }
}
