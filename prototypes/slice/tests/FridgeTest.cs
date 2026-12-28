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
/// Cold keeps food where it lies (owner, 21 Dec): the same meat in a heated room, a cold one, a fridge and on frozen ground ages fastest
/// to not at all, by the temperature the sleeper's own suit reads standing there; a fridge in a colder place takes the place's cold; out
/// on the world as it is, and in space's vacuum, the pack and a bag age by what the suit reads. The replicators' four foods age side by
/// side, paste spoiling first, then the meat meal, then the meal, the long-haul ration never, each feeding its full value.
///
/// Nothing asks how cold every store is at once: with sixty bags of meat on the ground a few are asked a tick, and each is as old as its
/// time makes it whenever it is read, moved, merged or copied for a save between its turns. A parked world's food runs on at the rate last
/// found there.
///
/// The shortcuts, printed: the outside held at room temperature, or frozen, where a check says so; each structure set down whole, its bank kept charged; the game clock run fast (ClockScale) so a shelf
/// life passes in seconds; the meat put in each store by hand.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/FridgeTest.tscn
/// </summary>
public partial class FridgeTest : FocusScene
{
    const string Meat = "meat", Into = "biomass";
    /// <summary>The 24-minute days each other food keeps at room temperature (owner, 23 Dec: "they should last half as long in every instance"); raw meat keeps one.</summary>
    static readonly Dictionary<string, double> Days = new() { ["ration-paste"] = 3, ["trail-ration"] = 15, ["meal"] = 30, ["meat-meal"] = 15, ["long-haul-ration"] = double.PositiveInfinity };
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
            own &= billed && GalHack.Items.Bridge.BuildingBridge.ItemBlockOf(t) == id && !offered && t.IsFridge && !t.HoldsOwn && t.Cold is > 0 and < 1
                && bill.Unlock?.Parent == "replicator-galley";
            seen.Add($"{id}: {(billed ? $"{bill.Item.Name}, {string.Join(" ", bill.Bill.Select(kv => $"{kv.Value} {kv.Key}"))}, level {bill.Unlock?.Level} after {bill.Unlock?.Parent}" : "no item")}, {t.Storage:F0} SU of room, cold {t.Cold}{(offered ? ", in the deco gallery" : "")}");
        }
        Check(own, $"refrigeration and the counter fridge are built from items of their own at their bills, unlocked after the galley replicator, each keeping what it holds cold ({string.Join("; ", seen)})");

        Vector3 open = new Playthrough(_game).FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 8f);
        Func<SurvivalVitals.Model.Pos, double, SurvivalVitals.Model.Exposure> roomWarm = (_, _) => new(RoomC, 21, 0, null, "Room temperature", double.PositiveInfinity);
        _game.Zone.SpaceStandIn = roomWarm;
        GD.Print($"  (set-up: the outside held at {RoomC} °C round the open decks)");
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
        foreach (int x in Foods()) yield return x;
        _game.Zone.SpaceStandIn = null;
        foreach (int x in AsItIs(open)) yield return x;
        foreach (int x in Cold(open)) yield return x;
        foreach (int x in Turns(open)) yield return x;
        foreach (int x in Parked()) yield return x;
        Nearly();
        foreach (int x in Fresh()) yield return x;
        _game.QueueFree();
        yield return 0;
    }

    IEnumerable<int> Spoils(Vessel v, string on)
    {
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds;
        Int3 At(Func<BlockType, bool> which) => v.Structure.Devices().First(d => which(v.Structure.TypeOf(d.Item2))).Item1;
        StoragePart Fridge(int i) => (StoragePart)v.Structure.RecordAt(At(t => t.Id == Fridges[i].Id)).Held;
        StoragePart cold = Fridge(0), counter = Fridge(1);
        double coldShare = v.Structure.Catalogue.Type(Fridges[0].Id).Cold;
        var stores = new (string Name, StoragePart Store, bool Cold)[] // (each of them one container of its store)
        {
            ("the pack", A.Pack.Storage.Parts[0], false), ("shared storage", v.Storage.Parts.Single(), false), ("a locker", v.Hold(At(t => t.IsLocker)).Storage.Parts[0], false),
            ("refrigeration", cold, true), ("the counter fridge", counter, true),
        };
        static void Out(StoragePart p)
        {
            foreach (string id in new[] { Meat, Into }) p.Store.Remove(id, p.Count(id), p);
        }
        // The bank charged and its power found live before any food goes in: the first store asked for its temperature is a fridge's.
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in _drive.Wait(2)) yield return x;
        foreach (var (_, store, _) in stores)
        {
            Out(store);
            store.Store.AddAll(Bill.Of((Meat, Ten)), store);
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
        // Every food beside the meat in the warm shared storage and the powered fridge: how long each keeps, by what this run of play aged it.
        foreach (string id in Days.Keys) { v.Storage.Add(id, 1); v.ColdStore.AddAll(Bill.Of((id, 1)), cold); }
        double start = _game.Clock;
        foreach (int x in Run(0.4)) yield return x;
        double ran = (_game.Clock - start) / shelf;
        double Keeps(IAged s, string id) => s.SpentOf(id) is > 0 and var spent ? ran * shelf / spent / (24 * 60) : double.PositiveInfinity;
        var keeps = Days.Keys.Append(Meat).Select(id => (Id: id, Want: id == Meat ? 1 : Days[id], Warm: Keeps(v.Storage, id), Cold: Keeps(cold, id))).ToList();
        static bool Near(double a, double b) => double.IsInfinity(b) ? double.IsInfinity(a) : Math.Abs(a - b) < 0.02 * b;
        Check(keeps.All(k => Near(k.Warm, k.Want) && Near(k.Cold, k.Want / coldShare)),
            $"on a {on}, each food keeps the days the owner set, half what it did, and {1 / coldShare:F0} times as long in a powered fridge: {string.Join(", ", keeps.Select(k => $"{k.Id} {k.Warm:F2} warm and {k.Cold:F2} cold (wanted {k.Want})"))}");
        foreach (string id in Days.Keys) { v.Storage.Remove(id, 1); v.ColdStore.Remove(id, 1, cold); }
        bool even = stores.All(s => Math.Abs(s.Store.SpentOf(Meat) - (s.Cold ? ran * coldShare : ran)) < 0.02 && s.Store.Count(Meat) == Ten);
        Check(even && v.Powered, $"on a {on}, meat ages by its shelf life ({shelf:F0} s) wherever it is kept, and at {coldShare} of that in the two fridges while the structure is powered: {ran:F3} of a shelf life run, {Ages()}");

        // Food feeds its full value until it rots (owner, 23 Dec: "keep food nutrion values flat"): meat from the pack, eaten hungry at 100, 50 and 1 freshness.
        {
            var vit = A.Suit.Vitals;
            double max = A.Suit.Sim.Data.Vitals.Food.Max, value = _game.Zone.Data.Consumables[Meat].Food * max, age = A.Pack.Storage.SpentOf(Meat);
            int held = A.Pack.Storage.Count(Meat);
            var told = new List<string>();
            bool flat = age > 0.3;
            foreach (int fresh in new[] { 100, 50, 1 })
            {
                A.Pack.Storage.Remove(Meat, held);
                A.Pack.Storage.Add(Meat, 1, 1 - fresh / 100.0);
                double hungry = vit.Food = max * 0.2;
                A.Pack.Grid.Reconcile();
                int shown = Slots.Freshness(_game.Zone.Data.Items.Item(Meat), A.Pack.Storage);
                bool ate = _game.Consume(A.Pack.Grid.Slots.FindIndex(sl => sl.Item == Meat));
                double got = vit.Food - hungry;
                flat &= ate && shown == fresh && Math.Abs(got - value) < 0.01 * max;
                told.Add($"at {shown} it gives {got:F1}");
            }
            Check(flat, $"on a {on}, meat feeds the same however fresh it is, its full {value:F0}: {string.Join(", ", told)}");
            A.Pack.Storage.Add(Meat, held, age); // (put back, as old)
            A.Pack.Grid.Reconcile();
        }

        // A stack keeps its age as it moves: dragged from shared storage into the cold store it joins the stack in the first fridge, refrigeration, at the mean.
        double warm = v.Storage.SpentOf(Meat), was = cold.SpentOf(Meat);
        v.StorageGrid.Reconcile();
        int slot = v.StorageGrid.Slots.FindIndex(s => s.Item == Meat);
        int moved = ItemGrid.QuickMove(v.StorageGrid, slot, v.ColdGrid, 5);
        double mean = (was * Ten + warm * moved) / (Ten + moved);
        Check(moved == 5 && Math.Abs(cold.SpentOf(Meat) - mean) < 1e-9 && Math.Abs(v.Storage.SpentOf(Meat) - warm) < 1e-9,
            $"on a {on}, 5 meat at {warm:F3} moved from shared storage into refrigeration at {was:F3} join it at the mean, {cold.SpentOf(Meat):F3} (want {mean:F3}), and leave the rest theirs ({v.Storage.SpentOf(Meat):F3}); {moved} moved");
        // Set down in a bag, as a death bag or a dropped stack is, it is as old there; a blueprint's text keeps a fridge's ages.
        Bill dropped = Bill.Of((Meat, 3));
        double packAge = A.Pack.Storage.SpentOf(Meat);
        A.Pack.Storage.TryTake(dropped);
        Lootable bag = _game.Zone.Loot.Spill(dropped, v.ToWorld(new N.Vector3(0f, 1f, 0f)), Claim.Sleepers, A);
        Structure copy = Blueprint.Load(Blueprint.Save(v.Structure), v.Structure.Catalogue, out List<string> errors);
        Int3 coldAt = v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).Id == Fridges[0].Id).Item1;
        double written = (copy?.RecordAt(coldAt).Held as IAged)?.SpentOf(Meat) ?? -1;
        Check(Math.Abs(bag.Storage.SpentOf(Meat) - packAge) < 1e-9 && bag.Storage.Count(Meat) == 3 && errors.Count == 0 && Math.Abs(written - cold.SpentOf(Meat)) < 1e-5,
            $"on a {on}, 3 meat set down in a bag from the pack keep its age ({bag.Storage.SpentOf(Meat):F3}, the pack's {packAge:F3}), and the structure's blueprint text gives refrigeration's back ({written:F5} of {cold.SpentOf(Meat):F5}{(errors.Count > 0 ? "; " + string.Join("; ", errors) : "")})");
        A.Pack.Storage.Add(Meat, 3, packAge); // (back in the pack, as it was)
        bag.Storage.Remove(Meat, 3); // (an emptied bag goes)
        bag.Grid.Reconcile();

        // To the end of its shelf life: out of the cold it is biomass, unit for unit; in the fridges it is still meat.
        foreach (int x in Run(0.65)) yield return x;
        bool turned = stores.Where(s => !s.Cold).All(s => s.Store.Count(Meat) == 0 && s.Store.Count(Into) == (s.Store.Store == v.Storage ? Ten - 5 : Ten));
        bool kept = stores.Where(s => s.Cold).All(s => s.Store.Count(Meat) >= Ten && s.Store.SpentOf(Meat) < 0.5 && s.Store.Count(Into) == 0);
        Check(turned && kept, $"on a {on}, past its shelf life meat kept warm has turned into biomass, unit for unit, and meat in the fridges is still meat: {Ages()}");

        // The power off: a fridge keeps nothing cold, its meat ageing at the full rate.
        v.PowerOn = false;
        double before = counter.SpentOf(Meat);
        start = _game.Clock;
        foreach (int x in Run(0.2)) yield return x;
        ran = (_game.Clock - start) / shelf;
        double gained = counter.SpentOf(Meat) - before;
        Check(!v.Powered && Math.Abs(gained - ran) < 0.02, $"on a {on}, switched off, the counter fridge's meat ages at the full rate: {gained:F3} of a shelf life in {ran:F3} run");
        v.PowerOn = true;
        foreach (var (_, store, _) in stores) Out(store);
    }

    static readonly string[] Four = { "ration-paste", "meal", "long-haul-ration", "meat-meal" };

    /// <summary>The rate the temperature read by the suit gives (slice.json food): none at 0 °C or colder, all of it at 20 °C or warmer, evenly between.</summary>
    static double RateOf(double c) => Math.Clamp(c / RoomC, 0, 1);
    const double RoomC = 20;

    double Felt => A.Suit.Last.Exposure.Temperature;

    /// <summary>Play run on fast by <paramref name="seconds"/> of the clock, <paramref name="each"/> told how far each tick took it.</summary>
    IEnumerable<int> Pass(double seconds, double scale, Action<double> each = null)
    {
        double until = _game.Clock + seconds, was = _game.Clock;
        _game.ClockScale = scale;
        while (_game.Clock < until)
        {
            A.Suit.Vitals.Health = A.Suit.Sim.Data.Vitals.Health.Max;
            A.Suit.Vitals.Normalise();
            A.Suit.Vitals.Oxygen = A.Suit.Sim.OxygenCapacity;
            yield return 0;
            each?.Invoke(_game.Clock - was);
            was = _game.Clock;
        }
        _game.ClockScale = 1;
    }

    void Empty(SharedStorage store)
    {
        foreach (string id in Four.Append(Meat).Append(Into)) store.Remove(id, store.Count(id));
    }

    /// <summary>The replicators' four foods side by side in the pack at room temperature: eaten at half the paste's shelf life, then run past it, past the meat meal's, then past the meal's.</summary>
    IEnumerable<int> Foods()
    {
        var items = _game.Zone.Data.Items;
        SharedStorage pack = A.Pack.Storage;
        Empty(pack);
        foreach (string id in Four) pack.Add(id, 3);
        double paste = items.Item(Four[0]).ShelfSeconds, meal = items.Item(Four[1]).ShelfSeconds, meat = items.Item(Four[3]).ShelfSeconds, max = A.Suit.Sim.Data.Vitals.Food.Max;
        foreach (int x in _drive.Wait(5)) yield return x;
        string Now() => string.Join(", ", Four.Select(id => $"{pack.Count(id)} {id} at {pack.SpentOf(id):F3}")) + $", {pack.Count(Into)} biomass";
        double start = _game.Clock;
        foreach (int x in Pass(paste * 0.5, paste / 12)) yield return x;
        double ran = _game.Clock - start;
        bool aged = Math.Abs(pack.SpentOf(Four[0]) - ran / paste) < 0.02 && Math.Abs(pack.SpentOf(Four[1]) - ran / meal) < 0.02 && pack.SpentOf(Four[2]) == 0 && Math.Abs(pack.SpentOf(Four[3]) - ran / meat) < 0.02;
        // Each eaten hungry: its full value, whatever its freshness.
        var fed = new List<double>();
        var told = new List<string>();
        bool right = true;
        foreach (string id in Four)
        {
            double fresh = 1 - pack.SpentOf(id), worth = _game.Zone.Data.Consumables[id].Food * max;
            double hungry = A.Suit.Vitals.Food = max * 0.1;
            A.Pack.Grid.Reconcile();
            bool ate = _game.Consume(A.Pack.Grid.Slots.FindIndex(s => s.Item == id));
            double got = A.Suit.Vitals.Food - hungry;
            right &= ate && Math.Abs(got - worth) < 0.01 * max;
            fed.Add(worth);
            told.Add($"{id} at {fresh * 100:F0} of 100 gives {got:F1} of its {worth:F0}");
        }
        Check(right && pack.SpentOf(Four[0]) > 0.4 && fed[0] < fed[1] && fed[1] < fed[2] && fed[2] < fed[3],
            $"each replicator food feeds its full value at any freshness, the paste least and the meat meal most: {string.Join(", ", told)}");
        string half = Now();
        foreach (int x in Pass(paste * 0.55, paste / 12)) yield return x;
        bool first = pack.Count(Four[0]) == 0 && pack.Count(Into) == 2 && new[] { 1, 2, 3 }.All(i => pack.Count(Four[i]) == 2);
        string second = Now();
        foreach (int x in Pass(meat, meal / 12)) yield return x;
        bool next = pack.Count(Four[3]) == 0 && pack.Count(Into) == 4 && pack.Count(Four[1]) == 2 && pack.Count(Four[2]) == 2;
        string third = Now();
        foreach (int x in Pass(meal - meat, meal / 12)) yield return x;
        bool then = pack.Count(Four[1]) == 0 && pack.Count(Into) == 6 && pack.Count(Four[2]) == 2 && pack.SpentOf(Four[2]) == 0;
        Check(aged && first && next && then, $"side by side at room temperature the paste spoils first, then the meat meal, then the meal, the long-haul ration never: {half}; past the paste's {paste:F0} s, {second}; past the meat meal's {meat:F0} s, {third}; past the meal's {meal:F0} s, {Now()}");
        Empty(pack);
    }

    /// <summary>The world as it is, then space's vacuum round the sleeper: the pack and a bag on the ground beside them age by what the suit reads there.</summary>
    IEnumerable<int> AsItIs(Vector3 open)
    {
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds;
        A.Body.PlaceOutside((open + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in _drive.Wait(20)) yield return x;
        SharedStorage pack = A.Pack.Storage;
        foreach (bool vacuum in new[] { false, true })
        {
            _game.Zone.SpaceStandIn = vacuum ? _game.Spaceflight.Space : null;
            foreach (int x in _drive.Wait(3)) yield return x;
            Empty(pack);
            pack.Add(Meat, Ten);
            Lootable bag = _game.Zone.Loot.Spill(Bill.Of((Meat, Ten)), A.Body.WorldFeet + new Vector3(1f, 0f, 0f), Claim.Sleepers, A);
            double want = 0, ran = 0, low = double.MaxValue, high = double.MinValue;
            foreach (int x in Pass(shelf * 0.4, shelf / 12, dt => { want += RateOf(Felt) * dt / shelf; ran += dt / shelf; (low, high) = (Math.Min(low, Felt), Math.Max(high, Felt)); })) yield return x;
            double inPack = pack.SpentOf(Meat), inBag = bag.Storage.SpentOf(Meat);
            string where = vacuum ? "in space's vacuum" : "out on the world as it is";
            Check(ran > 0.39 && Math.Abs(inPack - want) < 0.01 && Math.Abs(inBag - want) < 0.01 && (!vacuum || want < 0.3 * ran),
                $"{where}, meat in the pack and in a bag ages by the temperature the suit reads there: {low:F1} to {high:F1} °C, {inPack:F3} and {inBag:F3} of a shelf life in {ran:F3} run (want {want:F3})");
            bag.Storage.Remove(Meat, Ten); // (an emptied bag goes)
            bag.Grid.Reconcile();
            Empty(pack);
        }
        _game.Zone.SpaceStandIn = null;
        foreach (int x in _drive.Wait(3)) yield return x;
    }

    /// <summary>
    /// A frozen world, a heated sealed room and a cold one on it, both with power: meat in a locker and a fridge in each, in the heated
    /// one's shared storage (one container in the room, one out on its roof) and in a bag on the ground.
    /// </summary>
    IEnumerable<int> Cold(Vector3 open)
    {
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds;
        Vessel warm = Larder("Heated", open, true);
        Vector3 there = new Playthrough(_game).FlatSpot(open + new Vector3(0f, 0f, 40f), 0f, span: 8f); // (clear of the one just set down)
        Vessel cold = Larder("Cold", there, false);
        Vector3 ground = ClimateTest.OpenGround(_game, open + new Vector3(-20f, 0f, 20f));
        // STAGING: the world's field pinned low enough that this ground is frozen whatever its light and weather.
        double field = 0;
        do
        {
            field -= 40;
            double pinned = field;
            _game.Zone.FieldStandIn = _ => pinned;
        } while (field > -240 && _game.Zone.Outside(new(ground.X, ground.Y, ground.Z), _game.Clock, out _).Temperature > -40);
        double coldC = 8;
        void Hold()
        {
            foreach (Vessel v in new[] { warm, cold }) v.Power.ChargeMJ = v.Power.CapacityMJ;
            foreach (Room r in cold.Rooms.Sealed)
                if (cold.AirOf(r) is { } air) (air.Temperature, air.Unpowered) = (coldC, 0); // STAGING: the cold room held at one temperature
        }
        GD.Print($"  (set-up: the world's field pinned to {field:F0} °C; two sealed rooms set down whole, their banks kept charged, one's life support heating it, the other held at {coldC} °C, then 3)");
        foreach (int x in Pass(300, 60, _ => Hold())) yield return x; // the heated one's air to its comfortable temperature

        // What the sleeper's suit reads standing in each.
        var reads = new Dictionary<string, double>();
        IEnumerable<int> Read(string name, Action stand)
        {
            stand();
            foreach (int x in Pass(0.5, 1, _ => Hold())) yield return x;
            reads[name] = Felt;
        }
        N.Vector3 middle = new(0f, 0.55f, 0f);
        foreach (int x in Read("ground", () => A.Body.PlaceOutside((ground + Vector3.Up * 0.3f).ToNumerics()))) yield return x;
        foreach (int x in Read("cold room", () => A.Body.PlaceAboard(cold, middle))) yield return x;
        foreach (int x in Read("warm room", () => A.Body.PlaceAboard(warm, middle))) yield return x;
        SharedStorage Locker(Vessel v) => v.Hold(v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).IsLocker).Item1).Storage;
        double fridge = warm.Structure.Catalogue.Type(Fridges[0].Id).Cold;
        SharedStorage warmRoom = Locker(warm), coldRoom = Locker(cold), warmFridge = warm.ColdStore, coldFridge = cold.ColdStore; // (one fridge in each)
        SharedStorage[] stores = { warmRoom, coldRoom, warmFridge, coldFridge, warm.Storage };
        foreach (SharedStorage s in stores) { Empty(s); s.Add(Meat, Ten); }
        foreach (StoragePart p in warm.Storage.Parts.Skip(1)) warm.Storage.AddAll(Bill.Of((Meat, Ten)), p); // (as much in each of its containers)
        Lootable bag = _game.Zone.Loot.Spill(Bill.Of((Meat, Ten)), ground, Claim.Sleepers, A);
        // With --shots= the four are opened (E) where they lie and pictured, fresh and then aged.
        IEnumerable<int> Side(string when)
        {
            if (_shots == null) yield break;
            if (!_game.Torch.Visible) foreach (int x in _drive.Tap(Key.L)) yield return x;
            foreach (var (name, v, look) in new (string, Vessel, N.Vector3)[] { ("1-warm-room", warm, new N.Vector3(-3f, 1.6f, 3f)), ("2-cold-room", cold, new(-3f, 1.6f, 3f)), ("3-fridge", warm, new(-1f, 1.6f, 3f)), ("4-frozen-ground", null, default) })
            {
                if (v != null) A.Body.PlaceAboard(v, new N.Vector3(-2f, 0.55f, 1f));
                else A.Body.PlaceOutside((ground + new Vector3(1.4f, 0.3f, 0f)).ToNumerics());
                foreach (int x in Pass(0.7, 1, _ => Hold())) yield return x;
                foreach (int x in _drive.LookAt(v?.ToWorld(look) ?? bag.Position, 12)) yield return x;
                Save($"side-{name}-{when}-place.png");
                foreach (int x in _drive.Tap(Key.E)) yield return x;
                foreach (int x in Pass(0.2, 1, _ => Hold())) yield return x;
                Save($"side-{name}-{when}.png");
                _game.Menu.Close();
                foreach (int x in Pass(0.1, 1, _ => Hold())) yield return x;
            }
            A.Body.PlaceAboard(warm, middle);
        }
        foreach (int x in Side("fresh")) yield return x;
        double start = _game.Clock;
        foreach (int x in Pass(shelf * 0.4, shelf / 12, _ => Hold())) yield return x;
        double ran = (_game.Clock - start) / shelf;
        double inWarm = warmRoom.SpentOf(Meat), inCold = coldRoom.SpentOf(Meat), inFridge = warmFridge.SpentOf(Meat), onGround = bag.Storage.SpentOf(Meat), shared = warm.Storage.SpentOf(Meat);
        bool Is(double spent, double rate, double of) => Math.Abs(spent - rate * of) < 0.01;
        Check(warm.Powered && cold.Powered && reads["ground"] < 0 && Math.Abs(reads["warm room"] - RoomC) < 0.5 && Math.Abs(reads["cold room"] - 8) < 0.5
              && Is(inWarm, RateOf(reads["warm room"]), ran) && Is(inCold, RateOf(reads["cold room"]), ran) && Is(inFridge, fridge, ran) && onGround == 0 && bag.Storage.Count(Meat) == Ten
              && inWarm > inCold && inCold > inFridge && inFridge > onGround,
            $"the same meat ages fastest in a heated room ({reads["warm room"]:F1} °C by the suit), slower in a cold one ({reads["cold room"]:F1}), slower still in a powered fridge and not at all on frozen ground ({reads["ground"]:F1}): {inWarm:F3}, {inCold:F3}, {inFridge:F3} and {onGround:F3} of a shelf life in {ran:F3} run");
        Check(Is(shared, RateOf(reads["warm room"]) / 2, ran),
            $"a structure's shared storage ages by where its containers stand, one in the heated room and one as big out in the frost: {shared:F3} in {ran:F3} run, half the room's {inWarm:F3}");

        foreach (int x in Side("aged")) yield return x;

        // The cold room colder than a fridge keeps: its fridge takes the room's cold.
        double was = coldFridge.SpentOf(Meat), wasRoom = coldRoom.SpentOf(Meat);
        coldC = 3;
        Hold();
        start = _game.Clock;
        foreach (int x in Pass(shelf * 0.4, shelf / 12, _ => Hold())) yield return x;
        double on = (_game.Clock - start) / shelf, own = coldFridge.SpentOf(Meat) - was, room = coldRoom.SpentOf(Meat) - wasRoom;
        Check(Is(was, fridge, ran) && RateOf(coldC) < fridge && Is(own, RateOf(coldC), on) && Math.Abs(own - room) < 0.005,
            $"a powered fridge is never warmer than its own cold, and takes its place's when that is colder: in a room at 8 °C {was:F3} of a shelf life in {ran:F3} run, at {coldC} °C {own:F3} in {on:F3}, as the room's own {room:F3}");
        _game.Zone.FieldStandIn = null;
        foreach (SharedStorage s in stores) Empty(s);
        Empty(bag.Storage);
        bag.Grid.Reconcile();
        A.Body.PlaceOutside((open + new Vector3(-20f, 0.5f, 0f)).ToNumerics());
        foreach (int x in _drive.Wait(5)) yield return x;
        foreach (Vessel v in new[] { warm, cold }) _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>Sixty bags of meat out in the cool (STAGING: the outside held at 10 °C), play run on fast, each read at a tick of its own.</summary>
    IEnumerable<int> Turns(Vector3 open)
    {
        const int Bags = 60, Few = 4, Ticks = 180;
        const double CoolC = 10;
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds, rate = RateOf(CoolC);
        _game.Zone.SpaceStandIn = (_, _) => new(CoolC, 21, 0, null, "Cool", double.PositiveInfinity);
        GD.Print($"  (set-up: the outside held at {CoolC} °C, {Bags} bags of meat on the ground)");
        A.Body.PlaceOutside((open + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        Lootable Bag(int i, double spent)
        {
            Lootable b = _game.Zone.Loot.Create(LootKind.Bag, "Bag", _game.Zone.Grounds.NaturalAt(open.X + 3f + i % 8 * 1.5f, open.Z + i / 8 * 1.5f), 4, 3, Claim.Sleepers);
            b.Storage.Add(Meat, Ten, spent);
            return b;
        }
        var bags = Enumerable.Range(0, Bags).Select(i => Bag(i, i == 1 ? 0.2 : 0)).ToList();
        double put = _game.Clock, off = 0;
        double Want(double from = 0) => from + (_game.Clock - put) * rate / shelf;
        _game.ClockScale = shelf / 120; // a shelf life in two minutes: a tick between a store's turns is a 7200th of one
        long asked = _game.StoresAsked, first = asked, most = 0;
        void Asked()
        {
            most = Math.Max(most, _game.StoresAsked - asked);
            asked = _game.StoresAsked;
        }
        for (int t = 0; t < 60; t++) { yield return 0; Asked(); } // (every bag's first turn)
        Lootable into = null;
        var told = new List<string>();
        void Is(string what, double spent, double want)
        {
            off = Math.Max(off, Math.Abs(spent - want));
            told.Add($"{what} {spent:F5} (want {want:F5})");
        }
        double worstRead = 0, mean = 0, joined = 0;
        for (int t = 0; t < Ticks; t++)
        {
            yield return 0;
            Asked();
            if (t % 3 == 0 && t / 3 is > 4 and < Bags) worstRead = Math.Max(worstRead, Math.Abs(bags[t / 3].Storage.SpentOf(Meat) - Want()));
            if (t == 50)
            {
                into = _game.Zone.Loot.Create(LootKind.Bag, "Bag", _game.Zone.Grounds.NaturalAt(open.X + 3f, open.Z - 3f), 4, 3, Claim.Sleepers);
                bags[0].Storage.MoveTo(into.Storage, Meat, 5);
                Is("5 moved", into.Storage.SpentOf(Meat), Want());
                Is("the 5 left", bags[0].Storage.SpentOf(Meat), Want());
                bags[2].Storage.MoveTo(bags[1].Storage, Meat, 5);
                (joined, mean) = (_game.Clock, (Want(0.2) * Ten + Want() * 5) / (Ten + 5));
                Is("5 joined to 10 older", bags[1].Storage.SpentOf(Meat), mean);
                Is("copied for a save", bags[3].Storage.Contents.SpentOf(Meat), Want());
            }
            if (t == Ticks - 7)
            {
                Is("the 5 moved, later", into.Storage.SpentOf(Meat), Want());
                Is("the 15 joined, later", bags[1].Storage.SpentOf(Meat), mean + (_game.Clock - joined) * rate / shelf);
            }
        }
        _game.ClockScale = 1;
        Check(most is > 0 and <= Few && asked - first >= Bags,
            $"however many stores hold food, no tick asks how cold more than {Few} of them are: {Bags} bags of it and what else the world has, at most {most} asked in a tick, {asked - first} times in {60 + Ticks} ticks");
        Check(worstRead < 1e-6 && off < 1e-6,
            $"a store's food is as old as its time in the cool makes it whenever it is read, moved, merged or copied for a save, between its turns too: {Bags - 5} bags each read at a tick of its own at most {worstRead:E1} of a shelf life off; {string.Join(", ", told)}");
        foreach (Lootable b in bags.Append(into))
        {
            Empty(b.Storage); // (an emptied bag goes)
            b.Grid.Reconcile();
        }
        _game.Zone.SpaceStandIn = null;
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>A heated larder in the start world's orbit, kept in play by a second sleeper there; they go (STAGING), it parks, and they come back.</summary>
    IEnumerable<int> Parked()
    {
        double shelf = _game.Zone.Data.Items.Item(Meat).ShelfSeconds;
        for (int i = 0; i < 60 * 120 && !_game.Spaceflight.LoadOrbit(); i++) yield return 0;
        Slice.Orbit.OrbitZone orbit = _game.Orbit;
        N.Vector3 o = orbit.ToGlobe(N.Vector3.Zero);
        N.Vector3 up = o.LengthSquared() > 1f ? N.Vector3.Normalize(o) : N.Vector3.UnitY;
        Vector3 at = orbit.ToWorld(up * MathF.Max(o.Length(), orbit.ShellRadius + 3000f)).ToGodot();
        Sleeper second = null;
        foreach (int x in _drive.Harness.AddSleeper(_game.Worlds.WorldKeyOf(orbit), at, s => second = s)) yield return x;
        Vessel larder = Larder("Orbit", at + new Vector3(30f, 0f, 0f), true, orbit);
        void Charge() => larder.Power.ChargeMJ = larder.Power.CapacityMJ;
        foreach (int x in Pass(300, 60, _ => Charge())) yield return x; // (its air to its comfortable temperature)
        SharedStorage locker = larder.Hold(larder.Structure.Devices().First(d => larder.Structure.TypeOf(d.Item2).IsLocker).Item1).Storage;
        locker.Add(Meat, Ten);
        double put = _game.Clock;
        foreach (int x in Pass(3, 1, _ => Charge())) yield return x;
        double rate = locker.Parts[0].Rate, played = locker.SpentOf(Meat), playedFor = (_game.Clock - put) / shelf;
        second.Connected = false;
        for (int i = 0; i < 120 && !Driver.Parked(orbit); i++) yield return 0;
        bool parked = Driver.Parked(orbit);
        foreach (int x in Pass(60, 30)) yield return x;
        parked &= Driver.Parked(orbit);
        double read = locker.SpentOf(Meat), readAt = (_game.Clock - put) / shelf;
        second.Connected = true;
        for (int i = 0; i < 600 && Driver.Parked(orbit); i++) yield return 0;
        foreach (int x in Pass(3, 1, _ => Charge())) yield return x;
        double back = locker.SpentOf(Meat), backAt = (_game.Clock - put) / shelf;
        Check(parked && !Driver.Parked(orbit) && rate > 0.9 && Math.Abs(played - rate * playedFor) < 1e-6 && Math.Abs(read - rate * readAt) < 1e-6 && Math.Abs(back - rate * backAt) < 1e-4 && locker.Count(Meat) == Ten,
            $"food in a parked world runs on at the rate last found there: in a heated larder in {orbit.Name} ({rate:F2} of its rate) {played:F5} of a shelf life in {playedFor:F5} played, {read:F5} in {readAt:F5} read while it is parked ({parked}), {back:F5} in {backAt:F5} when it is back in play");
        second.Connected = false; // the orbit parks again
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    /// <summary>A sealed steel room 7 m across inside: refrigeration, a locker, a container in it and one on its roof, a core and a capacitor; life support in it if it is heated.</summary>
    internal static Structure LarderOf(Catalogue cat, string name, bool heated)
    {
        var s = new Structure(cat) { Name = $"{name} larder", Mode = CoreMode.Base };
        for (int x = -4; x <= 4; x++)
        for (int z = -4; z <= 4; z++)
        for (int y = 0; y <= 4; y++)
            if (y is 0 or 4 || Math.Abs(x) == 4 || Math.Abs(z) == 4) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-3, 1, -3), Building.Make(s, cat.CoreType), Claim.Sleepers);
        void Put(string id, Int3 low, int rot)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, rot);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"set-up: the {name} larder's {id}: {why}");
        }
        Put(Fridges[0].Id, new Int3(-1, 1, 3), GreySheetTest.Facing(cat.Type(Fridges[0].Id)));
        Put("locker", new Int3(-3, 1, 3), GreySheetTest.Facing(cat.Type("locker")));
        Put("capacitor-t1", new Int3(2, 1, -3), LivingTest.Facing(Dir.PosZ));
        Put("container-t1", new Int3(-3, 1, 0), LivingTest.Facing(Dir.PosX));
        Put("container-t1", new Int3(0, 5, 0), Orientations.Identity);
        if (heated) Put("life-support-t1", new Int3(3, 1, 3), Orientations.Identity);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>A larder (<see cref="LarderOf"/>) set down over <paramref name="at"/>.</summary>
    Vessel Larder(string name, Vector3 at, bool heated, Slice.Surface.SurfaceZone world = null)
    {
        Structure s = LarderOf(_game.Zone.Data.Catalogue, name, heated);
        return Vessel.SpawnBase(world ?? _game.Zone, TestRows.Ours(s), (at + Vector3.Up * 4f).ToNumerics(), 0f);
    }

    /// <summary>
    /// Meat a moment from spoiling put in stores that held none, their rate not found yet, on a clock of the test's own: past its end by
    /// the rate last known it is still meat, to be taken whole; the rate found, it has spoilt where it is warm, and kept where it is frozen.
    /// </summary>
    void Nearly()
    {
        var items = _game.Zone.Data.Items;
        double now = 0, shelf = items.Item(Meat).ShelfSeconds;
        SharedStorage Made()
        {
            var s = new SharedStorage(items, "nearly", 100) { Clock = () => now };
            s.Add(Meat, 3, 0.999);
            return s;
        }
        SharedStorage taken = Made(), warm = Made(), frozen = Made();
        now = shelf * 0.01;
        double told = taken.SpentOf(Meat);
        Bill bill = Bill.Of((Meat, 3));
        string threw = null;
        bool took = false;
        try { took = taken.TryTake(bill); }
        catch (InvalidOperationException e) { threw = e.Message; }
        warm.Add(Meat, 1, 0.999);
        (warm.Parts[0].Rate, frozen.Parts[0].Rate) = (1, 0);
        now += 1;
        Check(took && threw == null && told is > 0.999 and < 1 && bill.SpentOf(Meat) < 1 && warm.Count(Meat) == 0 && warm.Count(Into) == 4 && frozen.Count(Meat) == 3,
            $"food put in a store a moment from spoiling doesn't spoil before how cold it is there is found: told {told:F4} spent, 3 taken whole {took}{(threw != null ? $" ({threw})" : "")}; found warm, {warm.Count(Into)} biomass of 4 meat; found frozen, {frozen.Count(Meat)} meat of 3");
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
        pack.Parts[0].Rate = 1; // (at room temperature, whatever the world outside)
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
        Save(name);
        _game.Menu.Close();
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    void Save(string name) => GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name));

    /// <summary>A deck open to the sky: refrigeration and the counter fridge along a wall, a locker, a container, a core and a capacitor.</summary>
    internal static Structure GalleyOf(Catalogue cat, CoreMode mode)
    {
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
        return s;
    }

    /// <summary>The galley (<see cref="GalleyOf"/>) set down at <paramref name="open"/>.</summary>
    Vessel Galley(CoreMode mode, Vector3 open)
    {
        Structure s = GalleyOf(_game.Zone.Data.Catalogue, mode);
        N.Vector3 at = (open + Vector3.Up * (mode == CoreMode.Base ? 4f : 1.5f)).ToNumerics();
        Vessel v = mode == CoreMode.Base ? Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), at, 0f) : Vessel.Spawn(_game.Zone, TestRows.Ours(s), at, 0f, landed: true);
        GD.Print($"  (set-up: {v.Name} set down whole, its bank {v.Power.CapacityMJ:F1} MJ, the clock run fast to pass a shelf life in seconds)");
        return v;
    }
}
