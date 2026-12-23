using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Structures;
using GalHack.Testing;
using GalHack.Physics.Engine;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Food spoils, and refrigeration keeps it (F36), through the real game on a fresh world every run. On a base and on a landed vessel,
/// raw meat put in the sleeper's pack, the structure's shared storage, a locker, the refrigeration unit and the counter fridge ages as
/// play runs on: by its shelf life (items.json's "spoils") everywhere but the two fridges, which keep it at their cold while the
/// structure is powered. A stack keeps its age as it moves: dragged between grids (the mean when it joins another), set down in a bag,
/// written into a blueprint's text and read back. At the end of its shelf life a stack turns into biomass, unit for unit, never lost;
/// in the fridges it is still meat then, and with the power off a fridge keeps nothing cold.
///
/// The shortcuts, printed: each structure set down whole, its bank kept charged; the game clock run fast (ClockScale) so a shelf
/// life passes in seconds; the meat put in each store by hand.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FridgeTest.tscn
/// </summary>
public partial class FridgeTest : FocusScene
{
    const string Meat = "meat", Into = "biomass";
    const int Ten = 10;
    static readonly (string Id, Int3 Low)[] Fridges = { ("refrigeration", new Int3(-2, 1, 3)), ("fridge", new Int3(1, 1, 3)) };

    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    string _shots;
    Sleeper A => _game.Local;

    protected override IEnumerable<int> Scenario()
    {
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8);
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Quiet(_game);
        GD.Print($"world: {_game.World}");
        if (_game.PodOf(A) is { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x;

        // Built like any device that holds things: from an item of its own at its bill, after the galley replicator, never the deco block.
        var items = _game.Zone.Data.Items;
        var seen = new List<string>();
        bool own = true;
        foreach (var (id, _) in Fridges)
        {
            BlockType t = _game.Zone.Data.Catalogue.Type(id);
            bool billed = items.Blocks.TryGet(id, out GalHack.Items.BlockBill bill) && bill.Item != null && bill.Bill.Any();
            bool offered = _game.Builder.DecoChoices().Any(c => c.Living?.Id == id);
            own &= billed && GalHack.Items.Bridge.BuildingBridge.ItemBlockOf(t) == id && !offered && t.HoldsOwn && t.Cold is > 0 and < 1
                && bill.Unlock?.Parent == "replicator-galley";
            seen.Add($"{id}: {(billed ? $"{bill.Item.Name}, {string.Join(" ", bill.Bill.Select(kv => $"{kv.Value} {kv.Key}"))}, level {bill.Unlock?.Level} after {bill.Unlock?.Parent}" : "no item")}, {t.Storage:F0} SU of its own, cold {t.Cold}{(offered ? ", in the deco gallery" : "")}");
        }
        Check(own, $"refrigeration and the counter fridge are built from items of their own at their bills, unlocked after the galley replicator, each holding its own things and keeping them cold ({string.Join("; ", seen)})");

        Vector3 open = new Playthrough(_game).FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 8f);
        foreach (CoreMode mode in new[] { CoreMode.Base, CoreMode.Flight })
        {
            Vessel v = Galley(mode, open);
            string on = mode == CoreMode.Base ? "base" : "vessel";
            A.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, 0f));
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in Spoils(v, on)) yield return x;
            A.Body.PlaceOutside(v.Body.InParentPosition + new N.Vector3(0f, 6f, 12f));
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        foreach (int x in Fresh()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    IEnumerable<int> Spoils(Vessel v, string on)
    {
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds;
        LockerHold Hold(Func<BlockType, bool> which) => v.Hold(v.Structure.Devices().First(d => which(v.Structure.TypeOf(d.Item2))).Item1);
        LockerHold locker = Hold(t => t.IsLocker), cold = Hold(t => t.Id == Fridges[0].Id), counter = Hold(t => t.Id == Fridges[1].Id);
        double coldShare = v.Structure.Catalogue.Type(Fridges[0].Id).Cold;
        var stores = new (string Name, SharedStorage Store, bool Cold)[]
        {
            ("the pack", A.Pack.Storage, false), ("shared storage", v.Storage, false), ("a locker", locker.Storage, false),
            ("refrigeration", cold.Storage, true), ("the counter fridge", counter.Storage, true),
        };
        foreach (var (_, store, _) in stores)
        {
            store.Remove(Meat, store.Count(Meat));
            store.Remove(Into, store.Count(Into));
            store.Add(Meat, Ten);
        }
        string Ages() => string.Join(", ", stores.Select(s => $"{s.Name} {s.Store.Count(Meat)} meat at {s.Store.SpentOf(Meat):F3}, {s.Store.Count(Into)} biomass"));

        // Play runs on fast, the bank kept full, until the clock has passed the share of a shelf life asked for.
        IEnumerable<int> Run(double shares)
        {
            double until = _game.Clock + shares * shelf;
            _game.ClockScale = shelf / 12.0; // a shelf life in 12 s
            while (_game.Clock < until)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                foreach (int x in _drive.Wait(1)) yield return x;
            }
            _game.ClockScale = 1;
            foreach (int x in _drive.Wait(2)) yield return x;
        }
        double start = _game.Clock;
        foreach (int x in Run(0.4)) yield return x;
        double ran = (_game.Clock - start) / shelf;
        bool even = stores.All(s => Math.Abs(s.Store.SpentOf(Meat) - (s.Cold ? ran * coldShare : ran)) < 0.02 && s.Store.Count(Meat) == Ten);
        Check(even && v.Powered, $"on a {on}, meat ages by its shelf life ({shelf:F0} s) wherever it is kept, and at {coldShare} of that in the two fridges while the structure is powered: {ran:F3} of a shelf life run, {Ages()}");

        // Food loses nourishment as it ages (DESIGN.md 8): one meat from the pack, eaten hungry, gives what its age has left of its value.
        {
            var vit = A.Suit.Vitals;
            double max = A.Suit.Sim.Data.Vitals.Food.Max, value = _game.Zone.Data.Consumables[Meat].Food, age = A.Pack.Storage.SpentOf(Meat);
            vit.Food = max * 0.2;
            double hungry = vit.Food;
            A.Pack.Grid.Reconcile();
            int meat = A.Pack.Grid.Slots.FindIndex(sl => sl.Item == Meat);
            bool ate = _game.Consume(meat);
            double got = vit.Food - hungry, want = value * (1 - age) * max;
            Check(ate && age > 0.3 && Math.Abs(got - want) < 0.01 * max,
                $"on a {on}, meat eaten at {age:F3} of its shelf life nourishes by what it has left: {got:F2} of its fresh {value * max:F2} (want {want:F2})");
            A.Pack.Storage.Add(Meat, 1, age); // (put back, as old)
            A.Pack.Grid.Reconcile();
        }

        // A stack keeps its age as it moves: dragged from shared storage into refrigeration it joins the stack there at the mean.
        double warm = v.Storage.SpentOf(Meat), was = cold.Storage.SpentOf(Meat);
        v.StorageGrid.Reconcile();
        int slot = v.StorageGrid.Slots.FindIndex(s => s.Item == Meat);
        int moved = ItemGrid.QuickMove(v.StorageGrid, slot, cold.Grid, 5);
        double mean = (was * Ten + warm * moved) / (Ten + moved);
        Check(moved == 5 && Math.Abs(cold.Storage.SpentOf(Meat) - mean) < 1e-9 && Math.Abs(v.Storage.SpentOf(Meat) - warm) < 1e-9,
            $"on a {on}, 5 meat at {warm:F3} moved from shared storage into refrigeration at {was:F3} join it at the mean, {cold.Storage.SpentOf(Meat):F3} (want {mean:F3}), and leave the rest theirs ({v.Storage.SpentOf(Meat):F3}); {moved} moved");
        // Set down in a bag, as a death bag or a dropped stack is, it is as old there; a blueprint's text keeps a fridge's ages.
        Bill dropped = Bill.Of((Meat, 3));
        double packAge = A.Pack.Storage.SpentOf(Meat);
        A.Pack.Storage.TryTake(dropped);
        Lootable bag = _game.Zone.Loot.Spill(dropped, v.ToWorld(new N.Vector3(0f, 1f, 0f)), Claim.Sleepers, A);
        Structure copy = Blueprint.Load(Blueprint.Save(v.Structure), v.Structure.Catalogue, out List<string> errors);
        Int3 coldAt = v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).Id == Fridges[0].Id).Item1;
        double written = (copy?.RecordAt(coldAt).Held as IAged)?.SpentOf(Meat) ?? -1;
        Check(Math.Abs(bag.Storage.SpentOf(Meat) - packAge) < 1e-9 && bag.Storage.Count(Meat) == 3 && errors.Count == 0 && Math.Abs(written - cold.Storage.SpentOf(Meat)) < 1e-5,
            $"on a {on}, 3 meat set down in a bag from the pack keep its age ({bag.Storage.SpentOf(Meat):F3}, the pack's {packAge:F3}), and the structure's blueprint text gives refrigeration's back ({written:F5} of {cold.Storage.SpentOf(Meat):F5}{(errors.Count > 0 ? "; " + string.Join("; ", errors) : "")})");
        A.Pack.Storage.Add(Meat, 3, packAge); // (back in the pack, as it was)
        bag.Storage.Remove(Meat, 3); // (an emptied bag goes)
        bag.Grid.Reconcile();

        // To the end of its shelf life: out of the cold it is biomass, unit for unit; in the fridges it is still meat.
        foreach (int x in Run(0.65)) yield return x;
        bool turned = stores.Where(s => !s.Cold).All(s => s.Store.Count(Meat) == 0 && s.Store.Count(Into) == (s.Store == v.Storage ? Ten - 5 : Ten));
        bool kept = stores.Where(s => s.Cold).All(s => s.Store.Count(Meat) >= Ten && s.Store.SpentOf(Meat) < 0.5 && s.Store.Count(Into) == 0);
        Check(turned && kept, $"on a {on}, past its shelf life meat kept warm has turned into biomass, unit for unit, and meat in the fridges is still meat: {Ages()}");

        // The power off: a fridge keeps nothing cold, its meat ageing at the full rate.
        v.PowerOn = false;
        double before = counter.Storage.SpentOf(Meat);
        start = _game.Clock;
        foreach (int x in Run(0.2)) yield return x;
        ran = (_game.Clock - start) / shelf;
        double gained = counter.Storage.SpentOf(Meat) - before;
        Check(!v.Powered && Math.Abs(gained - ran) < 0.02, $"on a {on}, switched off, the counter fridge's meat ages at the full rate: {gained:F3} of a shelf life in {ran:F3} run");
        v.PowerOn = true;
        foreach (var (_, store, _) in stores)
        {
            store.Remove(Meat, store.Count(Meat));
            store.Remove(Into, store.Count(Into));
        }
    }

    /// <summary>
    /// Freshness on a food stack (owner, 21 Dec): meat in the pack made fresh shows 100, half through its shelf life 50, at its end 0;
    /// a little later each unit is biomass, which shows none. With --shots= each is pictured in the pack.
    /// </summary>
    IEnumerable<int> Fresh()
    {
        _game.ClockScale = 1;
        ItemDef meat = _game.Zone.Data.Items.Item(Meat);
        SharedStorage pack = A.Pack.Storage;
        var shown = new List<string>();
        bool right = true;
        foreach (var (age, want) in new[] { (0.0, 100), (0.5, 50), (0.997, 0) })
        {
            pack.Remove(Meat, pack.Count(Meat));
            pack.Remove(Into, pack.Count(Into));
            pack.Add(Meat, 3, age);
            A.Pack.Grid.Reconcile();
            int f = Slots.Freshness(meat, pack);
            right &= f == want;
            shown.Add($"made {age:F3} through shows {f}");
            if (_shots != null) foreach (int x in Pictured($"fresh-{want:000}.png")) yield return x;
        }
        pack.Age(meat.ShelfSeconds * 0.01);
        A.Pack.Grid.Reconcile();
        int left = Slots.Freshness(_game.Zone.Data.Items.Item(Into), pack);
        right &= pack.Count(Meat) == 0 && pack.Count(Into) == 3 && left < 0;
        shown.Add($"then {pack.Count(Meat)} meat and {pack.Count(Into)} biomass, {(left < 0 ? "showing none" : $"showing {left}")}");
        if (_shots != null) foreach (int x in Pictured("fresh-spoiled.png")) yield return x;
        Check(right, $"a food stack shows its freshness, 100 when made falling to 0, where each unit turns into biomass, which shows none: {string.Join(", ", shown)}");
    }

    /// <summary>The pack open on the You tab, pictured.</summary>
    IEnumerable<int> Pictured(string name)
    {
        _game.Menu.Open(MenuTab.You);
        foreach (int x in _drive.Wait(6)) yield return x;
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name));
        _game.Menu.Close();
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    /// <summary>A deck open to the sky: refrigeration and the counter fridge along a wall, a locker, a container, a core and a capacitor.</summary>
    Vessel Galley(CoreMode mode, Vector3 open)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = $"Galley {mode}", Mode = mode };
        for (int x = -5; x <= 5; x++)
        for (int z = -4; z <= 4; z++)
        for (int y = 0; y <= 3; y++)
            if (y == 0 || z == 4) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-5, 1, -1), Building.Make(s, cat.CoreType), Claim.Sleepers);
        void Put(string id, Int3 low, int rot)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, rot);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"set-up: the {mode} galley's {id}: {why}");
        }
        foreach (var (id, low) in Fridges) Put(id, low, GreySheetTest.Facing(cat.Type(id)));
        Put("capacitor-t1", new Int3(4, 1, -1), Orientations.Identity);
        Put("container-t1", new Int3(4, 1, -4), Orientations.Identity);
        Put("locker", new Int3(-5, 1, 3), GreySheetTest.Facing(cat.Type("locker")));
        s.DirtyChunks.Clear();
        N.Vector3 at = (open + Vector3.Up * (mode == CoreMode.Base ? 4f : 1.5f)).ToNumerics();
        Vessel v = mode == CoreMode.Base ? Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), at, 0f) : Vessel.Spawn(_game.Zone, TestRows.Ours(s), at, 0f, landed: true);
        GD.Print($"  (set-up: {v.Name} set down whole, its bank {v.Power.CapacityMJ:F1} MJ, the clock run fast to pass a shelf life in seconds)");
        return v;
    }
}
