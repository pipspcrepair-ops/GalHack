using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Persistence;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Slice.Worlds;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The fridges of a structure make one cold store beside its cargo, and its replicators use both (F36; owner, 23 Dec: "Yes, definitely."),
/// on a base and on a landed ship, on a fresh world: three fridges, one of them on an outrigger held by a single block, two containers, a
/// locker and both replicators. The fridges are opened by hand; one is broken, then the power is off; a craft with a fridge of its own
/// stands on the deck; the replicators draw from the two stores and put what they make in the pack, the cold store or the cargo; the
/// structure is written to a ledger on the disk, as this build does and as one before containers held their own did, and set down again;
/// one fridge is replaced, one destroyed, one taken down and the outrigger cut off.
///
/// The shortcuts, printed: the outside held at room temperature round the open deck, each structure set down whole, its bank kept charged,
/// what the stores hold put in by hand, and the clock run fast while food ages.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ColdStoreTest.tscn   (windowed with -Extra '--shots=DIR' it pictures the tab)
/// </summary>
public partial class ColdStoreTest : FocusScene
{
    const string Meat = "meat", Meal = "meal", MeatMeal = "meat-meal", Biomass = Replicator.Biomass, Filler = "stone";
    const double RoomC = 20;
    static readonly Int3 Joint = new(-7, 0, 2);

    protected override double WatchdogMinutes => 15;

    Game.Game _game;
    Driver _drive;
    string _shots, _said = "";
    SurfaceZone Zone => _game.Zone;
    ItemCatalogue Items => _game.Zone.Data.Items;
    Sleeper A => _game.Local;

    protected override IEnumerable<int> Scenario()
    {
        _shots = Arg("shots");
        if (_shots != null) Directory.CreateDirectory(_shots);
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _drive = Play.Drive;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the stores, not the body");
        _game.Said += (text, _) => _said = text;
        Zone.SpaceStandIn = (_, _) => new(RoomC, 21, 0, null, "Room temperature", double.PositiveInfinity);
        GD.Print($"  (set-up: the outside held at {RoomC} °C round the open decks)");
        foreach (bool ship in new[] { false, true })
            foreach (int x in Each(ship, Play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 16f))) yield return x;
        Zone.SpaceStandIn = null;
    }

    // ---- The craft ---------------------------------------------------------------------------------

    /// <summary>Where each fridge of the craft in hand is anchored, in the order of their cells: the outrigger's, the tall one and the low one.</summary>
    Int3 _out, _tall, _low;

    Structure Plan(bool ship)
    {
        Structure s = PlanOf(Zone.Data.Catalogue, ship, out Int3 far, out Int3 tall, out Int3 low);
        (_out, _tall, _low) = (far, tall, low);
        return TestRows.Ours(s);
    }

    internal static Structure PlanOf(Catalogue cat, bool ship, out Int3 far, out Int3 tall, out Int3 lowOne)
    {
        var s = new Structure(cat) { Name = ship ? "Cold hold" : "Cold base", Mode = ship ? CoreMode.Flight : CoreMode.Base };
        void Plate(int x, int y, int z) => s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = -12; x <= 7; x++)
        {
            if (x == Joint.X) continue;
            for (int z = x < Joint.X ? 0 : -7; z <= 4; z++) Plate(x, 0, z);
            for (int y = 1; y <= 3; y++) Plate(x, y, 4);
        }
        Plate(Joint.X, Joint.Y, Joint.Z);
        s.SetCore(new Int3(7, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        Int3 Put(string id, Int3 low, bool faces = false)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, faces ? GreySheetTest.Facing(cat.Type(id)) : Orientations.Identity);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: {s.Name}'s {id} at {low}: {why}");
            return a;
        }
        far = Put("refrigeration", new Int3(-10, 1, 3), true);
        tall = Put("refrigeration", new Int3(-5, 1, 3), true);
        lowOne = Put("fridge", new Int3(-3, 1, 3), true);
        Put("replicator-galley", new Int3(0, 1, 3), true);
        Put("replicator-advanced", new Int3(2, 1, 3), true);
        Put("locker", new Int3(5, 1, 3), true);
        Put("container-t1", new Int3(-5, 1, 0));
        Put("container-t1", new Int3(6, 1, -3));
        Put("capacitor-t1", new Int3(3, 1, 0));
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>A craft small enough to stand on the deck, with a fridge and a container of its own.</summary>
    Structure Small() => TestRows.Ours(SmallOf(Zone.Data.Catalogue));

    internal static Structure SmallOf(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Tender", Mode = CoreMode.Flight };
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -3; z <= 1; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            s.Set(new Int3(x, 1, 1), Building.Make(s, cat.Type("iron-plated")));
        }
        s.SetCore(new Int3(2, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        foreach (var (id, low, rot) in new[] { ("fridge", new Int3(-1, 1, 0), GreySheetTest.Facing(cat.Type("fridge"))), ("container-t1", new Int3(-2, 1, -3), Orientations.Identity) })
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, rot);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: the tender's {id}: {why}");
        }
        s.DirtyChunks.Clear();
        return s;
    }

    static StoragePart In(Vessel v, Int3 fridge) => v.Structure.RecordAt(fridge).Held as StoragePart ?? throw new InvalidOperationException($"SET-UP MISS: no fridge of the store at {fridge}");
    static LockerHold Locker(Vessel v) => v.Hold(v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).IsLocker).Item1);

    static Bill Of(string id, int n, double spent = 0)
    {
        Bill b = Bill.Of((id, n));
        b.Age(id, spent);
        return b;
    }

    /// <summary>Things put in one container or fridge alone (STAGING).</summary>
    static void Lay(StoragePart p, Bill b)
    {
        if (!p.Store.AddAll(b, p).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: {b} did not go in the one at {p.At}");
    }

    static void Empty(SharedStorage s) => s.TryTake(s.Contents);

    /// <summary>How what something holds differs from what it should, or null: every count, and each food's age.</summary>
    string Differs(IEnumerable<KeyValuePair<string, int>> has, Bill want)
    {
        var now = has == null ? new Bill() : new Bill(has);
        var wrong = now.Ids.Union(want.Ids).Where(id => now[id] != want[id]).Select(id => $"{now[id]} {id} of {want[id]}")
            .Concat(now.Ids.Where(id => now[id] == want[id] && Math.Abs(now.SpentOf(id) - want.SpentOf(id)) > 0.005).Select(id => $"{id} {now.SpentOf(id):F3} spent of {want.SpentOf(id):F3}")).ToList();
        return wrong.Count == 0 ? null : string.Join(", ", wrong.Take(5));
    }

    /// <summary>Breaks a device by damage to a tenth of its health, or mends it whole.</summary>
    static void Break(Vessel v, Int3 at, bool broken)
    {
        Block b = v.Structure.Get(at);
        v.Structure.SetHp(at, v.Structure.MaxHp(b) * (broken ? 0.1f : 1f));
    }

    IEnumerable<int> Run(Vessel v, double seconds, double scale, Action tick = null)
    {
        double until = _game.Clock + seconds;
        _game.ClockScale = scale;
        while (_game.Clock < until)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            tick?.Invoke();
            yield return 0;
        }
        _game.ClockScale = 1;
    }

    /// <summary>Stood on the deck before a cell of its back wall, looking at it.</summary>
    IEnumerable<int> Before(Vessel v, Int3 at, float side = 0f)
    {
        A.Body.PlaceAboard(v, new N.Vector3(at.X + side, 0.55f, 1.4f));
        foreach (int x in _drive.Wait(15)) yield return x;
        foreach (int x in _drive.LookAt(v.ToWorld(new N.Vector3(at.X + side, 1.3f, 3f)), 20)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    // ---- One craft, from its fridges opened to its outrigger cut off -----------------------------------

    IEnumerable<int> Each(bool ship, Vector3 spot)
    {
        string on = ship ? "ship" : "base";
        foreach (int x in StandAt(_game, spot + new Vector3(0f, 0f, 14f))) yield return x;
        Structure plan = Plan(ship);
        Vector3 at = spot + Vector3.Up * (0.3f + plan.Grid.CellSize * 0.5f);
        Vessel v = ship ? Vessel.Spawn(Zone, plan, at.ToNumerics(), 0.4f, landed: true) : Vessel.SpawnBase(Zone, plan, at.ToNumerics(), 0.4f);
        if (!ship) v.ClearGround();
        A.Body.PlaceAboard(v, new N.Vector3(-1f, 0.55f, 0f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in OneStore(v, on)) yield return x;
        Filled(v, on);
        foreach (int x in Ages(v, on)) yield return x;
        foreach (int x in Docked(v, on)) yield return x;
        foreach (int x in Draws(v, on)) yield return x;
        foreach (int x in Goes(v, on)) yield return x;
        foreach (int x in Kept(v, on, w => v = w)) yield return x;
        foreach (int x in Lost(v, on)) yield return x;
    }

    /// <summary>One store, whichever fridge is opened, its room their sum; its tab beside the cargo's; its weight the structure's.</summary>
    IEnumerable<int> OneStore(Vessel v, string on)
    {
        double room = new[] { _out, _tall, _low }.Sum(c => v.Structure.TypeOf(v.Structure.Get(c)).Storage), mass = v.Body.Mass, cap = v.Storage.CapacitySu;
        Lay(In(v, _out), Of(Meal, 10, 0.1));
        Lay(In(v, _tall), Of(Meal, 20, 0.3));
        Lay(In(v, _low), Of(Meal, 30, 0.5));
        foreach (int x in _drive.Wait(3)) yield return x;
        double heavier = v.Body.Mass - mass, weighs = 60 * Items.Item(Meal).MassKg;
        Locker(v).Storage.AddAll(Of(Meal, 7, 0.9));
        v.Storage.Add("iron-ore", 25);
        var told = new List<string>();
        bool one = true;
        foreach (Int3 fridge in new[] { _tall, _low })
        {
            foreach (int x in Before(v, fridge)) yield return x;
            string prompt = _game.UsePrompt();
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in _drive.Wait(5)) yield return x;
            ItemGrid open = _game.Opened?.Grid;
            Rect2? cargo = _game.Menu.RectOf($"stab:{YouSection.TabKey(v)}"), cold = _game.Menu.RectOf($"stab:{YouSection.ColdKey(v)}");
            bool beside = cargo is Rect2 a && cold is Rect2 b && Math.Abs(a.Position.Y - b.Position.Y) < 1 && b.Position.X - a.End.X is > 0 and < 12;
            string wrong = open == null ? "nothing" : Differs(open.Storage, Of(Meal, 60, 11.0 / 30));
            one &= prompt == "E  Open cold store" && open == v.ColdGrid && wrong == null && beside && _game.Menu.Root.You.CurrentTab == YouSection.ColdKey(v);
            told.Add($"\"{prompt}\" opens {(wrong == null ? "all 60 meals" : wrong)} on the tab {_game.Menu.Root.You.CurrentTab}, {(beside ? "just after" : "not beside")} the cargo's");
            if (_shots != null && fridge == _tall) GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_shots, $"cold-tab-{on}.png"));
            _game.Menu.Close();
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        Check(one && v.ColdStore.Parts.Count == 3 && Math.Abs(v.ColdStore.CapacitySu - room) < 1e-6 && Math.Abs(v.Storage.CapacitySu - cap) < 1e-6 && v.Storage.Count(Meal) == 0,
            $"on a {on}, its fridges are one cold store beside the cargo, whichever is opened, with neither the cargo's things nor the locker's in it: {v.ColdStore.Parts.Count} fridges, {v.ColdStore.CapacitySu:F0} SU of their {room:F0}; {string.Join("; ", told)}");
        Check(Math.Abs(heavier - weighs) < 0.5, $"on a {on}, what its cold store holds weighs: 60 meals of {weighs:F1} kg make it {heavier:F1} kg heavier");
        Empty(v.Storage);
        Empty(Locker(v).Storage);
        Empty(v.ColdStore);
    }

    /// <summary>The one fill order, a fridge that keeps nothing cold after the rest: food put in by hand goes in a working one, and nothing in any moves as one breaks or is mended.</summary>
    void Filled(Vessel v, string on)
    {
        StoragePart broken = In(v, _out), tall = In(v, _tall), low = In(v, _low);
        SharedStorage pack = A.Pack.Storage;
        Lay(broken, Of(Meal, 10, 0.1));
        Break(v, _out, true);
        bool dark = v.Structure.Get(_out).Broken;
        Empty(pack);
        A.Pack.Add(Meat, 10);
        int moved = ItemGrid.QuickMove(A.Pack.Grid, A.Pack.Grid.IndexOf(Meat), v.ColdGrid);
        string first = $"{broken.Count(Meat)}, {tall.Count(Meat)} and {low.Count(Meat)}";
        bool working = moved == 10 && broken.Count(Meat) == 0 && tall.Count(Meat) == 10 && broken.Count(Meal) == 10;
        // The two that work filled to the top, then a little more; and some of that taken out again.
        int Fits(StoragePart p) => (int)((p.RoomSu - p.UsedSu + 1e-9) / Items.Item(Filler).VolumeSu);
        int both = Fits(tall) + Fits(low);
        v.ColdStore.Add(Filler, both);
        int early = broken.Count(Filler);
        v.ColdStore.Add(Filler, 5);
        int over = broken.Count(Filler);
        v.ColdStore.Remove(Filler, 5);
        bool last = early == 0 && over == 5 && broken.Count(Filler) == 0 && tall.Count(Filler) + low.Count(Filler) == both;
        v.ColdStore.Remove(Filler, both);
        Break(v, _out, false);
        bool still = broken.Count(Meat) == 0 && tall.Count(Meat) == 10 && broken.Count(Meal) == 10;
        v.ColdStore.Add(Meat, 3);
        Check(dark && !v.Structure.Get(_out).Broken && working && last && still && broken.Count(Meat) == 3,
            $"on a {on}, food goes in the fridges that work before one that is broken, by their cells otherwise, and none moves as one breaks or is mended: of 10 meat {first} in the broken, the tall and the low one, "
            + $"{both} stone fill the two and leave it {early}, 5 more are {over} in it and the first out; mended it still has its 10 meals ({broken.Count(Meal)}) and takes the next 3 meat ({broken.Count(Meat)})");
        Empty(v.ColdStore);
        Empty(pack);
        A.Pack.Grid.Reconcile();
    }

    /// <summary>Each fridge's food by its own cold: one broken, then none powered; and no tick asks every store.</summary>
    IEnumerable<int> Ages(Vessel v, string on)
    {
        double shelf = Items.Item(Meat).ShelfSeconds, share = v.Structure.TypeOf(v.Structure.Get(_tall)).Cold;
        Int3[] fridges = { _out, _tall, _low };
        Break(v, _tall, true);
        List<StoragePart> all = fridges.Select(c => In(v, c)).Concat(v.Storage.Parts).Append(Locker(v).Storage.Parts[0]).Append(A.Pack.Storage.Parts[0]).ToList();
        foreach (StoragePart p in all) Lay(p, Of(Meat, 10));
        long asked = _game.StoresAsked, most = 0;
        double start = _game.Clock;
        double[] Spent() => fridges.Select(c => In(v, c).SpentOf(Meat)).ToArray();
        foreach (int x in Run(v, shelf * 0.4, shelf / 12, () => { most = Math.Max(most, _game.StoresAsked - asked); asked = _game.StoresAsked; })) yield return x;
        double ran = (_game.Clock - start) / shelf;
        double[] one = Spent();
        Check(ran > 0.35 && Math.Abs(one[0] - ran * share) < 0.02 && Math.Abs(one[1] - ran) < 0.02 && Math.Abs(one[2] - ran * share) < 0.02,
            $"on a {on}, with one of three fridges broken only its food ages at the room's rate: {one[1]:F3} of a shelf life in {ran:F3} run, the others' {one[0]:F3} and {one[2]:F3} (theirs is {share} of it)");
        Check(most is > 0 and <= 4 && all.Count > 4, $"on a {on}, food in {all.Count} containers, fridges, a locker and a pack is never all looked at in a tick: at most {most} were");
        v.PowerOn = false;
        start = _game.Clock;
        foreach (int x in Run(v, shelf * 0.2, shelf / 12)) yield return x;
        ran = (_game.Clock - start) / shelf;
        double[] off = Spent().Zip(one, (now, was) => now - was).ToArray();
        Check(!v.Powered && off.All(g => Math.Abs(g - ran) < 0.02), $"on a {on}, switched off, every fridge's food ages at the room's rate: {string.Join(", ", off.Select(g => $"{g:F3}"))} in {ran:F3} run");
        v.PowerOn = true;
        Break(v, _tall, false);
        foreach (StoragePart p in all) p.Store.Remove(Meat, p.Count(Meat), p);
        A.Pack.Grid.Reconcile();
    }

    /// <summary>A craft standing on the deck keeps a cold store of its own, with a tab of its own.</summary>
    IEnumerable<int> Docked(Vessel v, string on)
    {
        float top = v.Structure.Grid.CellSize * 0.5f;
        A.Body.PlaceAboard(v, new N.Vector3(-1f, 0.55f, 0f));
        Vessel craft = Vessel.Spawn(Zone, Small(), v.ToWorld(new N.Vector3(0f, top * 2f + 0.02f, -4f)).ToNumerics(), 0.4f, landed: true);
        ((GalHack.Physics.VesselController)craft.Controller).Dock(Zone.Physics, craft.Body, v.Body);
        GD.Print("  (set-up: a small craft docked where it stands on the deck)");
        foreach (int x in _drive.Wait(30)) yield return x;
        if (craft.Body.DockedTo != v.Body) throw new InvalidOperationException($"SET-UP MISS: the tender stands on {craft.Body.DockedTo?.Label ?? "nothing"}, not the {on}'s deck");
        Lay(In(v, _tall), Of(Meal, 4));
        craft.ColdStore.Add(Meal, 9);
        craft.Storage.Add(Biomass, 50);
        A.Pack.Remove(Meal, A.Pack[Meal]);
        double hungry = A.Suit.Vitals.Food = A.Suit.Sim.Data.Vitals.Food.Max * 0.5;
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Outcome fed = _game.Feed(A, v, Galley(v));
        _game.Menu.OpenInventory();
        foreach (int x in _drive.Wait(5)) yield return x;
        Rect2? theirs = _game.Menu.RectOf($"stab:{YouSection.ColdKey(craft)}"), own = _game.Menu.RectOf($"stab:{YouSection.ColdKey(v)}");
        Check(craft.ColdStore != v.ColdStore && v.ColdStore.Count(Meal) == 4 && craft.ColdStore.Count(Meal) == 9 && craft.ColdStore.CapacitySu == Zone.Data.Catalogue.Type("fridge").Storage && v.ColdStore.Parts.Count == 3
              && theirs != null && own != null && theirs != own && !fed.Ok && craft.Storage.Count(Biomass) == 50,
            $"a craft docked on the {on}'s deck keeps its own cold store and its own tab: {craft.ColdStore.Count(Meal)} meals in {craft.ColdStore.Parts.Count} fridge, {v.ColdStore.Count(Meal)} in the {on}'s {v.ColdStore.Parts.Count}; the {on}'s replicator finds none of the craft's biomass (\"{fed.Message}\")");
        _game.Menu.Close();
        A.Suit.Vitals.Food = hungry;
        Zone.Remove(craft);
        foreach (int x in _drive.Wait(5)) yield return x;
        Empty(v.ColdStore);
    }

    static Int3 Galley(Vessel v) => v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).Id == "replicator-galley").Item1;

    /// <summary>What a replicator draws: a bill's things from the cargo and the cold store together, and of an item that spoils the units with the least time left.</summary>
    IEnumerable<int> Draws(Vessel v, string on)
    {
        ReplicatorTier tier = Zone.Data.Food.OfBlock("replicator-galley");
        Int3 cell = Galley(v);
        foreach (int x in Before(v, new Int3(0, 1, 3))) yield return x;
        int bill = tier.Food(Meal).From[Biomass];
        var told = new List<string>();
        bool right = true;
        foreach (var (cargo, cold) in new[] { (bill, 0), (0, bill), (bill - 2, 2), (bill - 3, 2) })
        {
            Empty(v.Storage);
            Empty(v.ColdStore);
            v.Storage.Add(Biomass, cargo);
            v.ColdStore.Add(Biomass, cold);
            A.Pack.Remove(Meal, A.Pack[Meal]);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            string prompt = _game.UsePrompt();
            _said = "";
            foreach (int x in _drive.MakeFood(Meal, s => _said = s)) yield return x;
            int left = v.Storage.Count(Biomass) + v.ColdStore.Count(Biomass);
            bool enough = cargo + cold >= bill;
            right &= prompt.Contains($"BIOMASS {cargo + cold} ") && A.Pack[Meal] == (enough ? 1 : 0) && left == (enough ? 0 : cargo + cold) && (enough || _said.Contains($"BIOMASS · {cargo + cold} / {bill}"));
            told.Add($"{cargo} and {cold}: {A.Pack[Meal]} made, {left} left{(enough ? "" : $", \"{_said}\"")}");
        }
        Check(right, $"on a {on}, a replicator makes a meal of {bill} biomass from the cargo, the cold store or both, and one short takes nothing: cargo and cold store {string.Join("; ", told)}");

        // The meat meal: its meat from either store or both; a meat short, or biomass in its place, none is made.
        int meat = tier.Food(MeatMeal).From[Meat], bio = tier.Food(MeatMeal).From[Biomass];
        told.Clear();
        right = true;
        foreach (var (cargo, cold, spare) in new[] { (meat, 0, 0), (0, meat, 0), (1, meat - 1, 0), (1, meat - 2, 0), (0, 0, 40) })
        {
            Empty(v.Storage);
            Empty(v.ColdStore);
            v.Storage.Add(Meat, cargo);
            v.ColdStore.Add(Meat, cold);
            v.Storage.Add(Biomass, 1 + spare); // (one of the two in each store)
            v.ColdStore.Add(Biomass, bio - 1);
            A.Pack.Remove(MeatMeal, A.Pack[MeatMeal]);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            _said = "";
            foreach (int x in _drive.MakeFood(MeatMeal, s => _said = s)) yield return x;
            int m = v.Storage.Count(Meat) + v.ColdStore.Count(Meat), b = v.Storage.Count(Biomass) + v.ColdStore.Count(Biomass);
            bool enough = cargo + cold >= meat;
            right &= A.Pack[MeatMeal] == (enough ? 1 : 0) && m == (enough ? 0 : cargo + cold) && b == (enough ? 0 : bio + spare) && (enough ? _said.StartsWith("MADE") : _said.Contains($"RAW MEAT · {cargo + cold} / {meat}"));
            told.Add($"{cargo} and {cold} beside {bio + spare} biomass: {A.Pack[MeatMeal]} made, {m} meat and {b} biomass left, \"{_said}\"");
        }
        Check(right, $"on a {on}, a meat meal of {meat} meat and {bio} biomass is made from the cargo, the cold store or both; a meat short, or with biomass in its place, it says so and takes nothing: meat in cargo and cold store {string.Join("; ", told)}");

        // Which meat: the cargo's fresher than a working fridge's and nearer to spoiling, another fridge's nearer yet, a broken one's between.
        Empty(v.Storage);
        Empty(v.ColdStore);
        v.Storage.Add(Biomass, 3 * bio);
        A.Pack.Remove(MeatMeal, A.Pack[MeatMeal]);
        Break(v, _out, true);
        foreach (var (p, spent) in new[] { (v.Storage.Parts[0], 0.4), (In(v, _tall), 0.5), (In(v, _low), 0.9), (In(v, _out), 0.3) }) Lay(p, Of(Meat, 2, spent));
        foreach (int x in Run(v, 3, 1)) yield return x; // (each store's own rate found)
        string Left() => $"{v.Storage.Count(Meat)} in the cargo, {In(v, _tall).Count(Meat)} in the tall fridge, {In(v, _low).Count(Meat)} in the low, {In(v, _out).Count(Meat)} in the broken";
        bool Is(int cargo, int tall, int low, int broken) => v.Storage.Count(Meat) == cargo && In(v, _tall).Count(Meat) == tall && In(v, _low).Count(Meat) == low && In(v, _out).Count(Meat) == broken;
        Outcome first = _game.Make(A, v, cell, MeatMeal);
        bool nearest = first.Ok && Is(1, 2, 0, 2);
        string after = Left();
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        Outcome second = _game.Make(A, v, cell, MeatMeal);
        nearest &= second.Ok && Is(0, 2, 0, 0);
        Outcome third = _game.Make(A, v, cell, MeatMeal);
        nearest &= !third.Ok && third.Message.Contains("2 / 3") && Is(0, 2, 0, 0);
        Check(nearest, $"on a {on}, of its meat a replicator takes the units with the least time left, not the least fresh, wherever they lie: of 2 each at 60 of 100 in the cargo, 50 in the tall fridge, 10 in the low and 70 in a broken one, a meat meal leaves {after}; another {Left()}; then \"{third.Message}\"");

        // How fresh the meat is changes nothing: a meal of meat nearly spoiled and one of fresh meat, each eaten hungry.
        double max = A.Suit.Sim.Data.Vitals.Food.Max, worth = _game.Zone.Data.Consumables[MeatMeal].Food * max;
        told.Clear();
        right = true;
        foreach (double spent in new[] { 0.95, 0 })
        {
            Empty(v.Storage);
            Empty(v.ColdStore);
            A.Pack.Remove(MeatMeal, A.Pack[MeatMeal]);
            v.Storage.Add(Biomass, bio);
            Lay(v.Storage.Parts[0], Of(Meat, meat, spent));
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            Outcome made = _game.Make(A, v, cell, MeatMeal);
            double aged = A.Pack.Storage.SpentOf(MeatMeal);
            A.Suit.Vitals.Food = 0.1 * max;
            bool ate = made.Ok && _game.Consume(A.Pack.Grid.Slots.FindIndex(s => s.Item == MeatMeal));
            double fed = A.Suit.Vitals.Food - 0.1 * max;
            right &= ate && aged < 0.001 && Math.Abs(fed - worth) < 0.01 * max;
            told.Add($"of meat {100 - spent * 100:F0} of 100 fresh, one {100 - aged * 100:F0} fresh feeding {fed:F1}");
        }
        Check(right, $"on a {on}, how fresh the meat is changes nothing in the meat meal made of it: {string.Join("; ", told)} (its row's {worth:F0})");
        Break(v, _out, false);
        Empty(v.Storage);
        Empty(v.ColdStore);
        A.Pack.Remove(Meal, A.Pack[Meal]);
    }

    /// <summary>Where a meal made to carry goes: the pack, else the cold store, else the cargo, refused only with all three full.</summary>
    IEnumerable<int> Goes(Vessel v, string on)
    {
        SharedStorage pack = A.Pack.Storage;
        Int3 cell = Galley(v);
        int bill = Zone.Data.Food.OfBlock("replicator-galley").Food(Meal).From[Biomass];
        double meal = Items.Item(Meal).VolumeSu;
        Empty(pack);
        A.Pack.Grid.Reconcile();
        var kinds = Items.Items.Where(i => i.Id is not (Meal or Biomass or Meat) && !i.Spoils).OrderBy(i => i.VolumeSu).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();
        ItemDef tiny = kinds[0];
        void Brim(SharedStorage s)
        {
            s.Add(Filler, s.RoomFor(Filler));
            s.Add(tiny.Id, s.RoomFor(tiny.Id));
            if (s.RoomFor(Meal) > 0) throw new InvalidOperationException($"SET-UP MISS: {s.Name} still has {s.FreeSu:F3} SU");
        }
        int Bags() => Zone.Loot.All.Count();
        (int Pack, int Cold, int Cargo) Meals() => (pack.Count(Meal), v.ColdStore.Count(Meal), v.Storage.Count(Meal));
        var told = new List<string>();
        bool right = true;
        void Made(string when, (int, int, int) want, string says)
        {
            var was = Meals();
            int bags = Bags(), biomass = v.Storage.Count(Biomass);
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            Outcome made = _game.Make(A, v, cell, Meal);
            var now = Meals();
            var went = (now.Pack - was.Pack, now.Cold - was.Cold, now.Cargo - was.Cargo);
            int paid = biomass - v.Storage.Count(Biomass);
            bool none = want == (0, 0, 0);
            right &= went == want && made.Ok != none && paid == (none ? 0 : bill) && (none ? v.Power.ChargeMJ == v.Power.CapacityMJ && made.Message == says : says == "" ? !made.Message.Contains("STORE") && !made.Message.Contains("CARGO") : made.Message.EndsWith(says)) && Bags() == bags;
            told.Add($"{when}: {went} for {paid} biomass, \"{made.Message}\"");
        }
        v.Storage.Add(Biomass, bill * 6);
        Made("room in all", (1, 0, 0), "");
        Brim(pack); // (more than its slots show: read before the game sets that down)
        Made("the pack full", (0, 1, 0), "COLD STORE");
        Empty(pack);
        A.Pack.Grid.Reconcile();
        foreach (ItemDef i in kinds.Take(A.Pack.Grid.Count)) pack.Add(i.Id, 1);
        A.Pack.Grid.Reconcile();
        if (pack.RoomFor(Meal) < 1 || A.Pack.Grid.Slots.Any(s => s.IsEmpty) || !A.Pack.Grid.Overflow.IsEmpty) throw new InvalidOperationException($"SET-UP MISS: a pack of {A.Pack.Grid.Used} slots in use, {pack.FreeSu:F0} SU free");
        Made("no slot free in it", (0, 1, 0), "COLD STORE");
        bool fresh = v.ColdStore.SpentOf(Meal) < 0.001;
        Brim(v.ColdStore);
        Made("the cold store full too", (0, 0, 1), "CARGO");
        Brim(v.Storage);
        Made("all three full", (0, 0, 0), "NO ROOM");
        Check(right && fresh, $"on a {on}, a meal made to carry goes to the pack, else the cold store, else the cargo, and with all three full none is made and nothing taken (pack, cold store, cargo; {meal:F0} SU each): {string.Join("; ", told)}");
        foreach (SharedStorage s in new[] { pack, v.ColdStore, v.Storage }) Empty(s);
        A.Pack.Grid.Reconcile();
        foreach (int x in _drive.Wait(3)) yield return x;
    }

    // ---- The record --------------------------------------------------------------------------------

    static string Folder(string name) => Path.Combine(OS.GetUserDataDir(), "coldstore-" + name);

    ZoneLedger Written(Vessel v, string name)
    {
        var ledger = new ZoneLedger(Folder(name));
        string id = Seeds.Record(v.Id);
        ledger.Snapshot(new[] { _game.Worlds.Holders().First(h => h.Id == id) with { Place = WorldManager.PlacingOf(v, Zone) } });
        if (!ledger.Drain()) throw new InvalidOperationException($"SET-UP MISS: the ledger wrote nothing: {ledger.Trouble}");
        return ledger;
    }

    Vessel Read(string name, ulong id)
    {
        var ledger = new ZoneLedger(Folder(name), fresh: false);
        if (ledger.Trouble != null) throw new InvalidOperationException($"SET-UP MISS: the ledger on the disk: {ledger.Trouble}");
        var kept = ledger.KeptIn(_game.Worlds.WorldKeyOf(Zone)).Single(k => k.Id == Seeds.Record(id));
        return WorldManager.PutBack(Zone, kept.Id, kept.Place, kept.Items) ?? throw new InvalidOperationException("SET-UP MISS: the structure didn't come back");
    }

    /// <summary>The structure's text after a change of what it holds alone, and after a fridge is replaced; then its record on the disk, this build's and an older one's, put back.</summary>
    IEnumerable<int> Kept(Vessel v, string on, Action<Vessel> now)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var holds = new Dictionary<Int3, Bill>
        {
            [_out] = Of(Meal, 10, 0.1).Add(Of(Meat, 4, 0.2)), [_tall] = Of(Meal, 20, 0.3).Add(Of("graphite", 6)), [_low] = Of(Meal, 30, 0.5),
        };
        foreach (var (c, b) in holds) Lay(In(v, c), b);
        Bill locked = Of(Meal, 40, 0.95), cargo = Of(Meal, 25, 0.2).Add(Of("iron-ore", 90));
        Locker(v).Storage.AddAll(locked);
        v.Storage.AddAll(cargo);
        string Wrong(Func<Int3, IEnumerable<KeyValuePair<string, int>>> held) => holds.Select(h => (h.Key, Why: Differs(held(h.Key), h.Value))).Where(w => w.Why != null).Select(w => $"the one at {w.Key}: {w.Why}").FirstOrDefault();
        string Text(out List<string> errors)
        {
            Structure back = Blueprint.Load(Blueprint.Save(v.Structure), cat, out errors);
            return errors.Count > 0 ? string.Join("; ", errors) : Wrong(c => back.RecordAt(c).Held);
        }

        string first = Text(out _);
        int touched = v.Structure.Touched;
        Lay(In(v, _tall), Of(Meat, 5, 0.4)); // (what it holds alone: no edit)
        holds[_tall].Add(Of(Meat, 5, 0.4));
        bool unedited = v.Structure.Touched == touched;
        string second = Text(out _);
        // The low one replaced where it stands by a tall one, and saved again.
        var known = Zone.Loot.All.ToHashSet();
        var ours = new List<Lootable>();
        var (a, bigger) = LivingTest.At(v.Structure, cat.Type("refrigeration"), new Int3(-3, 1, 3), GreySheetTest.Facing(cat.Type("refrigeration")));
        v.Structure.Set(a, bigger);
        v.ApplyEdits();
        if (a != _low) (holds[a], _low) = (holds[_low], a);
        foreach (Int3 c in holds.Keys.Where(c => c != _out && c != _tall && c != _low).ToList()) holds.Remove(c);
        foreach (int x in _drive.Wait(3)) yield return x;
        string replaced = Wrong(c => In(v, c)), third = Text(out _);
        int bags = Zone.Loot.All.Count(l => !known.Contains(l));
        Check(replaced == null && bags == 0 && v.ColdStore.Parts.Count == 3 && v.ColdStore.CapacitySu == 3 * cat.Type("refrigeration").Storage, $"on a {on}, a fridge replaced where it stands by a bigger one keeps what was in it, and nothing is set down: {replaced ?? "every fridge its own"}, {bags} bags, {v.ColdStore.CapacitySu:F0} SU");
        Check(first == null && unedited && second == null && third == null,
            $"on a {on}, a save written again tells what each fridge holds then, its food changed with no edit, and a fridge replaced: {first ?? "right"}; {second ?? "right"}{(unedited ? "" : " (counted as an edit)")}; {third ?? "right"}");
        Structure design = Blueprint.Load(Slice.Construction.BlueprintLibrary.Text(v.Structure, "Copy"), cat, out List<string> odd);
        string told = holds.Select(h => (h.Key, Why: Differs(design.RecordAt(h.Key).Held ?? Enumerable.Empty<KeyValuePair<string, int>>(), new Bill(h.Value.ToDictionary(kv => kv.Key, kv => kv.Value))))).Where(w => w.Why != null).Select(w => $"the one at {w.Key}: {w.Why}").FirstOrDefault();
        SharedStorage copy = Containers.ColdStoreOf(Items, _game.Builder.Copy(design));
        Check(odd.Count == 0 && told == null && copy.IsEmpty && copy.Parts.Count == 3 && Wrong(c => In(v, c)) == null, $"on a {on}, its blueprint says what each fridge held, one made from it has its fridges, empty of themselves, and the first keeps its own: {told ?? "every one told"}, {copy.Contents.Total} items in {copy.Parts.Count} fridges, {Wrong(c => In(v, c)) ?? "every fridge its own"}");

        ZoneLedger ledger = Written(v, on);
        ulong id = v.Id;
        A.Body.PlaceOutside(v.Body.InParentPosition + new N.Vector3(0f, 1f, 14f));
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        v = Read(on, id);
        foreach (int x in _drive.Wait(10)) yield return x;
        string Everything() => Wrong(c => In(v, c)) ?? (Differs(v.Storage, cargo) is { } c ? $"the cargo: {c}" : Differs(Locker(v).Storage, locked) is { } l ? $"the locker: {l}" : null);
        string back = Everything();
        Check(back == null, $"on a {on}, put away and brought back, each fridge holds its own again at its age, as the cargo and the locker do: {back ?? "every one"}");
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;

        // As a build before containers held their own wrote it: a fridge's things on its own line, as now, and in the one list of all it held.
        SaveRecord record = ledger.Table.Get(Seeds.Record(id));
        JsonObject p = JsonNode.Parse(record.Payload).AsObject();
        string text = (string)p["place"]["blueprint"];
        p["place"]["blueprint"] = string.Join("\n", text.Split('\n').Select(l => l.Contains(" container-") ? System.Text.RegularExpressions.Regex.Replace(l, " held=\\S+", "") : l));
        Bill all = holds.Values.Append(locked).Append(cargo).Aggregate(new Bill(), (sum, b) => sum.Add(b));
        p["items"] = new JsonObject(all.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode)kv.Value)));
        p["spent"] = new JsonObject(all.Ids.Where(i => all.SpentOf(i) > 0).Select(i => KeyValuePair.Create(i, (JsonNode)all.SpentOf(i))));
        var older = new ZoneLedger(Folder(on + "-older"));
        record = record with { Version = 1, Payload = p.ToJsonString() };
        older.Table.Put(record);
        older.Table.Declare(record.Items, record.Blocks);
        older.Snapshot(Array.Empty<Slice.Orbit.Holder>());
        if (!older.Drain()) throw new InvalidOperationException($"SET-UP MISS: the older ledger wrote nothing: {older.Trouble}");
        v = Read(on + "-older", id);
        foreach (int x in _drive.Wait(10)) yield return x;
        back = Everything();
        Check(back == null, $"on a {on}, a save from before containers held their own comes back with each fridge's things in it at their age, once: {back ?? "every one"}");
        now(v);
        _holds = holds;
    }

    Dictionary<Int3, Bill> _holds;

    /// <summary>One fridge destroyed, one taken down, and the outrigger cut off with one on it: each takes its own food, and nothing is lost or doubled.</summary>
    IEnumerable<int> Lost(Vessel v, string on)
    {
        var known = Zone.Loot.All.ToHashSet();
        var ours = new List<Lootable>();
        List<Lootable> NewBags()
        {
            List<Lootable> made = Zone.Loot.All.Where(l => known.Add(l)).ToList();
            ours.AddRange(made);
            return made;
        }
        IEnumerable<int> ShotAway(Int3 c)
        {
            v.Hits.Shot(c, v.ToWorld(StructureBridge.BlockCenter(v.Structure, c, v.Structure.Get(c))).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
            foreach (int x in _drive.Wait(3)) yield return x;
            if (v.Structure.Has(c)) throw new InvalidOperationException($"SET-UP MISS: the block at {c} still stands");
        }
        string Bag(List<Lootable> made, Bill want) => made.Count != 1 ? $"{made.Count} bags, of {made.Sum(b => b.Storage.Contents.Total)} items of {want.Total}" : Differs(made[0].Storage, want);
        string Rest(params Int3[] left) => left.Select(c => Differs(In(v, c), _holds[c])).FirstOrDefault(w => w != null) ?? (v.ColdStore.Parts.Count == left.Length ? null : $"{v.ColdStore.Parts.Count} fridges");
        Bill before = v.ColdStore.Contents;

        foreach (int x in ShotAway(_tall)) yield return x;
        string bag = Bag(NewBags(), _holds[_tall]), rest = Rest(_out, _low);
        Check(bag == null && rest == null, $"on a {on}, a fridge destroyed drops exactly what was in it, in one bag, and the others keep theirs: {bag ?? $"{_holds[_tall].Total} items"}; {rest ?? "the others untouched"}");
        int packed = A.Pack["refrigeration"];
        _game.Builder.Remove(v, _low);
        foreach (int x in _drive.Wait(3)) yield return x;
        bag = Bag(NewBags(), _holds[_low]);
        rest = Rest(_out);
        Check(bag == null && rest == null && A.Pack["refrigeration"] == packed + 1, $"on a {on}, a fridge taken down with the Sleeper tool leaves one bag of exactly what was in it: {bag ?? $"{_holds[_low].Total} items"}; {rest ?? "the other untouched"}; {A.Pack["refrigeration"] - packed} in the pack");
        A.Pack.Remove("refrigeration", A.Pack["refrigeration"]);

        var stands = Zone.Vessels.ToHashSet();
        foreach (int x in ShotAway(Joint)) yield return x;
        Vessel piece = Zone.Vessels.FirstOrDefault(w => !stands.Contains(w));
        string cut = piece == null ? "no piece came off" : Differs(piece.ColdStore, _holds[_out]);
        int spilled = NewBags().Count;
        Bill after = ours.Aggregate(new Bill(), (sum, b) => sum.Add(b.Storage.Contents)).Add(v.ColdStore.Contents).Add(piece?.ColdStore.Contents ?? new Bill());
        Check(cut == null && spilled == 0 && v.ColdStore.IsEmpty && v.ColdStore.Parts.Count == 0 && after.Equals(before),
            $"on a {on}, a piece cut off with a fridge on it keeps exactly what is in it, and it, the {on} and the bags come to what the fridges held: {cut ?? $"{_holds[_out].Total} items in the piece"}, {v.ColdStore.Contents.Total} left on the {on}, {spilled} bags, {after.Total} items of {before.Total}");
        Zone.Remove(v);
        if (piece != null) Zone.Remove(piece);
        foreach (Lootable b in ours)
        {
            Empty(b.Storage);
            b.Grid.Reconcile();
        }
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
