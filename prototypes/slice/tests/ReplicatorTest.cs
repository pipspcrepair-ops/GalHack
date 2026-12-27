using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using GalHack.Physics.Engine;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Vessels;
using SurvivalVitals.Model;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The galley and advanced replicators feed you (F36), through the real game on a fresh world every run: on a base and on a landed
/// vessel, E at each feeds a hungry sleeper full, the biomass out of the structure's shared storage and the charge out of its bank by
/// the figures in food.json, the advanced one using less of both. Broken, switched off, out of charge or out of biomass (meat and wood beside it left alone) it says which
/// and takes nothing, whatever the sleeper carries or keeps in a locker there. Shift+E at each opens the list of its foods for
/// carrying, and the one picked is made into the pack, fresh, for its bill and the energy of being fed that much, the meat meal out of meat and biomass; the survival
/// one has one food and makes it at once, from the pack's biomass and its own fuel. And wood is made into biomass when it is ordered, never by itself.
///
/// The shortcuts, printed: each structure set down whole, its bank charged and its storage filled; the sleeper stood before each, their
/// hunger set.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ReplicatorTest.tscn
/// </summary>
public partial class ReplicatorTest : FocusScene
{
    const string Biomass = Replicator.Biomass, Meat = "meat", Wood = "wood";
    static readonly (string Id, Int3 Low, float X)[] Both = { ("replicator-galley", new Int3(-2, 1, 3), -2f), ("replicator-advanced", new Int3(1, 1, 3), 1.5f) };

    protected override double WatchdogMinutes => 10;

    Game.Game _game;
    Driver _drive;
    string _said, _shots;
    Sleeper A => _game.Local;

    protected override IEnumerable<int> Scenario()
    {
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?.Substring(8); // (each replicator's prompt on screen, pictured)
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Quiet(_game);
        Ui.Gui.Measure = true; // (what the replicators' lists say is read off the menu)
        GD.Print($"world: {_game.World}");
        if (_game.PodOf(A) is { Open: false }) foreach (int x in _drive.Tap(Key.F)) yield return x;
        _game.Said += (text, _) => _said = text;

        // Built like any device that does a job: each from an item of its own at its bill, after life support, never the one deco block.
        var items = _game.Zone.Data.Items;
        var seen = new List<string>();
        bool own = true;
        string after = "life-support-t1";
        foreach (var (id, _, _) in Both)
        {
            BlockType t = _game.Zone.Data.Catalogue.Type(id);
            bool billed = items.Blocks.TryGet(id, out GalHack.Items.BlockBill bill) && bill.Item != null && bill.Bill.Any();
            bool offered = _game.Builder.DecoChoices().Any(c => c.Living?.Id == id);
            own &= billed && GalHack.Items.Bridge.BuildingBridge.ItemBlockOf(t) == id && !offered && bill.Unlock?.Parent == after && bill.Unlock.Level > 1;
            seen.Add($"{id}: {(billed ? $"{bill.Item.Name}, {string.Join(" ", bill.Bill.Select(kv => $"{kv.Value} {kv.Key}"))}, level {bill.Unlock?.Level} after {bill.Unlock?.Parent}" : "no item")}{(offered ? ", in the deco gallery" : "")}");
            after = id;
        }
        Check(own, $"each replicator is built from an item of its own at its bill, unlocked after life support, and not from the deco block ({string.Join("; ", seen)})");

        Vector3 open = new Playthrough(_game).FlatSpot(_game.Start + new Vector3(-45f, 0f, 0f), 0f, span: 8f);
        foreach (CoreMode mode in new[] { CoreMode.Base, CoreMode.Flight })
        {
            Vessel v = Galley(mode, open);
            string on = mode == CoreMode.Base ? "base" : "vessel";
            A.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, 0f));
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in Feeds(v, on)) yield return x;
            A.Body.PlaceOutside(v.Body.InParentPosition + new N.Vector3(0f, 6f, 12f));
            foreach (int x in _drive.Wait(5)) yield return x;
            _game.Zone.Remove(v);
            foreach (int x in _drive.Wait(5)) yield return x;
        }
        foreach (int x in Survival(open)) yield return x;
        foreach (int x in InSuit()) yield return x;
        FromWood();
        Ui.Gui.Measure = false;
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>The survival replicator set down on open ground with a fuel pack in its slot: Shift+E makes its food out of the pack's biomass and that fuel.</summary>
    IEnumerable<int> Survival(Vector3 open)
    {
        ItemDef item = _game.Zone.Data.Items.Items.First(i => i.Kit == DeviceKit.Replicator);
        ReplicatorTier t = _game.Zone.Data.Food.Portable;
        ReplicatorFood paste = t.Foods[0];
        A.Body.PlaceOutside((open + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        Device set = Device.PlaceKit(_game.Zone, item, _game.Zone.Grounds.NaturalAt(open.X, open.Z - 2f), 0f, Claim.Sleepers);
        set.Storage.Add("fuel-pack", 1);
        A.Pack.Remove(Biomass, A.Pack[Biomass]);
        A.Pack.Add(Biomass, 10);
        A.Pack.Remove(paste.Item, A.Pack[paste.Item]);
        GD.Print("  (set-up: the survival replicator set down fuelled, 10 biomass in the pack)");
        foreach (int x in _drive.Wait(20)) yield return x;
        foreach (int x in _drive.LookAt(set.GlobalPosition + Vector3.Up * 0.5f, 20)) yield return x;
        double worth = _game.Zone.Data.Consumables[paste.Item].Food * A.Suit.Sim.Data.Vitals.Food.Max;
        double fuel = set.FuelLeft, wantFuel = worth * t.EnergyPerNourishment / t.EnergyPerFuelUnit;
        string prompt = _game.UsePrompt();
        Save("prompt-survival.png");
        bool atOnce = true;
        foreach (int x in _drive.MakeFood(paste.Item, shown: () => atOnce = false)) yield return x;
        int took = 10 - A.Pack[Biomass];
        double burnt = fuel - set.FuelLeft;
        Check(atOnce && t.Foods.Count == 1 && paste.Item == "ration-paste" && prompt.Contains("Shift+E  Make ration paste") && A.Pack[paste.Item] == 1 && A.Pack.Storage.SpentOf(paste.Item) < 0.001
              && took == paste.From[Biomass] && Math.Abs(burnt - wantFuel) < 1e-6,
            $"Shift+E at the survival replicator makes ration paste into the pack from its biomass and its own fuel: \"{prompt}\", {A.Pack[paste.Item]} made, {took} biomass and {burnt:F2} fuel units taken (its row's {paste.From[Biomass]} and {wantFuel:F2})");
        // With no slot free in the pack it is made all the same and set down at the sleeper's feet; a pack out of room makes none. It has no store but the pack.
        Bill had = A.Pack.Storage.Contents;
        A.Pack.Storage.TryTake(had);
        A.Pack.Add(Biomass, 10);
        foreach (ItemDef i in _game.Zone.Data.Items.Items.Where(i => i.Id != Biomass && i.Id != paste.Item && !i.Spoils).OrderBy(i => i.VolumeSu).ThenBy(i => i.Id, StringComparer.Ordinal).Take(A.Pack.Grid.Count - 1)) A.Pack.Add(i.Id, 1);
        A.Pack.Grid.Reconcile();
        bool slots = A.Pack.Grid.Slots.All(s => !s.IsEmpty) && A.Pack.Grid.Overflow.IsEmpty && A.Pack.Storage.RoomFor(paste.Item) >= 1;
        var known = _game.Zone.Loot.All.ToHashSet();
        Outcome dropped = _game.Make(A, set, paste.Item);
        foreach (int x in _drive.Wait(5)) yield return x;
        List<Lootable> bags = _game.Zone.Loot.All.Where(l => !known.Contains(l)).ToList();
        int down = bags.Sum(l => l.Storage.Count(paste.Item)), kept = A.Pack[paste.Item], paid = 10 - A.Pack[Biomass];
        const string filler = "stone";
        A.Pack.Storage.Add(filler, A.Pack.Storage.RoomFor(filler));
        ItemDef small = _game.Zone.Data.Items.Items.Where(i => i.Id != Biomass && i.Id != paste.Item && !i.Spoils).OrderBy(i => i.VolumeSu).ThenBy(i => i.Id, StringComparer.Ordinal).First();
        A.Pack.Storage.Add(small.Id, A.Pack.Storage.RoomFor(small.Id));
        int before = A.Pack[Biomass];
        Outcome full = _game.Make(A, set, paste.Item); // (read before the game sets down what its slots can't show)
        Check(slots && dropped.Ok && down == 1 && kept == 0 && paid == paste.From[Biomass] && !full.Ok && full.Message == "BAG FULL" && A.Pack[Biomass] == before,
            $"the survival replicator with no slot free in the pack sets what it makes down on the ground ({down} in {bags.Count} bag, {kept} in the pack, {paid} biomass taken, \"{dropped.Message}\"), and with the pack out of room makes none and takes nothing (\"{full.Message}\")");
        foreach (Lootable l in _game.Zone.Loot.All.Where(l => !known.Contains(l)).ToList()) l.Storage.TryTake(l.Storage.Contents);
        A.Pack.Storage.TryTake(A.Pack.Storage.Contents);
        A.Pack.Storage.AddAll(had);
        A.Pack.Grid.Reconcile();
        _game.Zone.Devices.Remove(set);
        set.QueueFree();
        A.Pack.Remove(Biomass, A.Pack[Biomass]);
    }

    /// <summary>The trail ration, the food the suit makes with no replicator: 8 biomass out of the pack for one, and more biomass for what it feeds than any replicator's food.</summary>
    IEnumerable<int> InSuit()
    {
        const string ration = "trail-ration";
        GameData data = _game.Zone.Data;
        A.Pack.Remove(Biomass, A.Pack[Biomass]);
        A.Pack.Add(Biomass, 8);
        int had = A.Pack[ration];
        bool taken = _game.Fabricator.Order(ration, 1).Ok;
        for (int i = 0; i < 1800 && _game.Fabricator.Busy; i++) yield return 0;
        foreach (int x in _drive.Wait(2)) yield return x;
        double suit = data.Consumables[ration].Food / 8;
        double least = data.Food.Replicators.SelectMany(t => t.Foods).Where(f => f.From.Count == 1).Min(f => data.Consumables[f.Item].Food / f.From[Biomass]);
        Check(taken && A.Pack[ration] == had + 1 && A.Pack[Biomass] == 0 && suit < least,
            $"the suit makes a trail ration out of 8 biomass, less food for it than any replicator's food of biomass alone: {A.Pack[ration] - had} made, {8 - A.Pack[Biomass]} biomass taken, {suit:F4} of a full belly a biomass against {least:F4} or more");
    }

    /// <summary>
    /// Wood into biomass (owner, 23 Dec: "Wood can be used for biofuel, or food", "It's up to the player"): one for one at the first
    /// constructor when it is ordered, and never by itself for something else ordered. A machine of its own on a store of its own.
    /// </summary>
    void FromWood()
    {
        ItemCatalogue items = _game.Zone.Data.Items;
        (Constructor C, SharedStorage Store) Machine()
        {
            var store = new SharedStorage(items, "the wood's store", 1000);
            store.Add(Wood, 10);
            return (new Constructor(items, items.Machines.Get("survival"), store, new GameRules()), store);
        }
        var (asked, wood) = Machine();
        bool taken = asked.Order(Biomass, 4).Ok;
        for (int i = 0; i < 200 && asked.Busy; i++) asked.Tick(0.5);
        Check(taken && wood.Count(Biomass) == 4 && wood.Count(Wood) == 6 && !_game.Fabricator.Knows(items.Item(Biomass)),
            $"ordered at the survival constructor, 4 biomass are made from 4 wood: {wood.Count(Biomass)} made, {wood.Count(Wood)} of 10 wood left; the suit, which makes no biofuel either, doesn't list it");
        var (short_, store2) = Machine();
        bool fuel = short_.Order("biofuel", 1).Ok;
        for (int i = 0; i < 200; i++) short_.Tick(0.5);
        string said = string.Join("; ", short_.Blockers);
        bool waited = fuel && store2.Count("biofuel") == 0 && store2.Count(Wood) == 10 && short_.SubParts.Count == 0 && said == "3 Biomass: not in storage";
        short_.Order(Biomass, 3); // the player's own order for it
        for (int i = 0; i < 200 && short_.Busy; i++) short_.Tick(0.5);
        Check(waited && store2.Count("biofuel") == 1 && store2.Count(Wood) == 7,
            $"biofuel ordered with 10 wood and no biomass waits, saying \"{said}\", the wood untouched; it is made once the player orders the biomass themself ({store2.Count("biofuel")} made, {store2.Count(Wood)} wood left)");
    }

    void Save(string name)
    {
        if (_shots != null) GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_shots, name));
    }

    /// <summary>What one press of E did: what it offered and said, the food after, and what went from the store, the bank, the pack and the locker.</summary>
    record struct Press(string Prompt, string Said, double Food, int Took, double Paid, int Own);

    IEnumerable<int> Feeds(Vessel v, string on)
    {
        double full = A.Suit.Sim.Data.Vitals.Food.Max;
        FoodCatalog food = _game.Zone.Data.Food;
        double mj = v.Power.Rules.FuelUnitMJ / food.Portable.EnergyPerFuelUnit;
        var locker = v.Hold(v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).IsLocker).Item1);
        Press p = default;
        // (Biomass in the sleeper's own pack and in a locker there the whole time: neither is ever touched.)
        A.Pack.Add(Biomass, 40);
        locker.Grid.Storage.Add(Biomass, 40);
        int Own() => A.Pack[Biomass] + locker.Grid.Storage.Count(Biomass);
        List<string> listed = null, words = null;
        IEnumerable<int> Use(int which, double hungry, int stored, double charge, string make = null)
        {
            float x0 = Both[which].X;
            A.Body.PlaceAboard(v, new N.Vector3(x0, 0.55f, 1.4f));
            v.Storage.Remove(Biomass, v.Storage.Count(Biomass));
            v.Storage.Add(Biomass, stored);
            v.StorageGrid.Reconcile();
            foreach (int x in _drive.Wait(20)) yield return x;
            foreach (int x in _drive.LookAt(v.ToWorld(new N.Vector3(x0, 1.6f, 3f)), 20)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
            v.Power.ChargeMJ = charge;
            foreach (int x in _drive.Wait(2)) yield return x;
            A.Suit.Vitals.Food = hungry;
            double was = v.Power.ChargeMJ;
            int own = Own();
            _said = "";
            string prompt = _game.UsePrompt();
            if (make != null) Save($"prompt-{on}-{Both[which].Id}-{stored}.png");
            foreach (int x in make == null ? _drive.Tap(Key.E) : _drive.MakeFood(make, s => { _said = s; Save($"made-{on}-{make}-{stored}.png"); }, () =>
            {
                listed = _game.Menu.Root.WidgetIds.Where(w => w.StartsWith("order:foods:")).Select(w => w.Split(':')[2]).ToList();
                words = _game.Menu.Root.Gui.Texts.Select(w => w.Text).ToList();
                Save($"list-{on}-{Both[which].Id}-{stored}.png");
            })) yield return x;
            p = new(prompt, _said, A.Suit.Vitals.Food, stored - v.Storage.Count(Biomass), was - v.Power.ChargeMJ, own - Own());
        }
        string Seen() => $"\"{p.Prompt}\"{(p.Said == "" ? "" : $", \"{p.Said}\"")}: food {p.Food:F0} of {full:F0}, {p.Took} biomass and {p.Paid:F3} MJ taken, {p.Own} of their own";
        double hungry0 = full * 0.2, bank = v.Power.CapacityMJ;
        bool Nothing() => Math.Abs(p.Food - hungry0) < 1 && p.Took == 0 && p.Paid < 0.05 && p.Own == 0;

        var costs = new List<(int Took, double MJ)>();
        for (int i = 0; i < Both.Length; i++)
        {
            ReplicatorTier t = food.OfBlock(Both[i].Id);
            int want = (int)Math.Ceiling((full - hungry0) / t.NourishmentPerBiomass);
            double wantMJ = (full - hungry0) * t.EnergyPerNourishment * mj;
            foreach (int x in Use(i, hungry0, 60, bank)) yield return x;
            costs.Add((p.Took, p.Paid));
            Check(p.Prompt.StartsWith("E  Eat  ·  BIOMASS 60") && p.Food > full - 1 && p.Took == want && Math.Abs(p.Paid - wantMJ) < 0.1 * wantMJ && p.Own == 0,
                $"on a {on}, E at the {t.Name.ToLowerInvariant()} feeds a hungry sleeper full from the biomass in its storage and its bank: {Seen()} (its row's {want} and {wantMJ:F2} MJ)");
        }
        Check(costs[1].Took < costs[0].Took && costs[1].MJ < costs[0].MJ, $"on a {on}, the advanced one takes less than the galley's: {costs[1].Took} biomass and {costs[1].MJ:F2} MJ against {costs[0].Took} and {costs[0].MJ:F2}");

        foreach (int x in Use(0, hungry0, 4, bank)) yield return x;
        double part = hungry0 + 4 * food.OfBlock(Both[0].Id).NourishmentPerBiomass;
        Check(Math.Abs(p.Food - part) < 1 && p.Took == 4 && p.Own == 0, $"on a {on}, short of biomass it feeds as far as they go: {Seen()} (to {part:F0})");

        // Shift+E: each lists its foods for carrying, and makes the one picked into the pack, fresh, for its bill and the energy of being fed that much; the sleeper isn't fed.
        string[] foods = { "meal", "long-haul-ration" };
        const string meatMeal = "meat-meal";
        for (int i = 0; i < Both.Length; i++)
        {
            ReplicatorTier t = food.OfBlock(Both[i].Id);
            string[] want = { foods[i], meatMeal };
            int Foods() => new[] { "ration-paste", "meal", "long-haul-ration", meatMeal }.Sum(id => A.Pack[id]);
            bool right = true, shown = true;
            var told = new List<string>();
            var rows = new List<string>();
            foreach (string id in want)
            {
                Dictionary<string, int> bill = t.Food(id).From;
                double share = _game.Zone.Data.Consumables[id].Food, wantMJ = share * full * t.EnergyPerNourishment * mj;
                A.Pack.Remove(id, A.Pack[id]);
                int had = Foods();
                v.Storage.Add(Meat, 20 - v.Storage.Count(Meat));
                foreach (int x in Use(i, hungry0, 60, bank, make: id)) yield return x;
                int meat = 20 - v.Storage.Count(Meat);
                right &= p.Prompt.Contains("Shift+E  Choose a food") && A.Pack[id] == 1 && Foods() == had + 1 && A.Pack.Storage.SpentOf(id) < 0.001 && Math.Abs(p.Food - hungry0) < 1
                    && p.Took == bill[Biomass] && meat == bill.GetValueOrDefault(Meat) && Math.Abs(p.Paid - wantMJ) < 0.1 * wantMJ && p.Own == 0;
                told.Add($"{A.Pack[id]} {id}, {Seen()} and {meat} meat (its row's {string.Join(" and ", bill.Select(b => $"{b.Value} {b.Key}"))}, {wantMJ:F2} MJ)");
                string[] line = bill.Select(b => $"{(b.Key == Meat ? 20 : 60)}/{b.Value}").Append(_game.Zone.Data.Items.Item(id).Name).Append($"FOOD +{share * 100:0}%").ToArray();
                shown &= listed.SequenceEqual(want) && line.All(words.Contains) && words.Contains("READY");
                rows.Add(string.Join(", ", line.Select(w => words.Contains(w) ? w : $"no \"{w}\"")));
            }
            Check(right, $"on a {on}, a food picked from the {t.Name.ToLowerInvariant()}'s list is made into the pack for its own bill: {string.Join("; ", told)}");
            Check(shown, $"on a {on}, Shift+E at the {t.Name.ToLowerInvariant()} lists its two foods and no other, each with what there is of each part over what it takes and what it feeds: {string.Join(" ", listed)}; {string.Join("; ", rows)}");
            v.Storage.Remove(Meat, v.Storage.Count(Meat));
        }
        int before = A.Pack["meal"];
        foreach (int x in Use(0, hungry0, 4, bank, make: "meal")) yield return x;
        Check(Nothing() && A.Pack["meal"] == before && p.Said.Contains("BIOMASS · 4 / 5"), $"on a {on}, one biomass short of a meal: none made, {Seen()}");

        // What it refuses, saying which, with nothing taken.
        foreach (int x in Use(1, hungry0, 0, bank)) yield return x;
        Check(Nothing() && p.Said.Contains("BIOMASS · 0"), $"on a {on}, no biomass stored: {Seen()}");
        // Meat and wood beside it stand in for nothing (owner, 23 Dec: "biomass and meat shouldn't be interchangeable").
        v.Storage.Add(Meat, 20);
        v.Storage.Add(Wood, 20);
        var alone = new List<string>();
        bool spared = true;
        for (int i = 0; i < Both.Length; i++)
        foreach (bool make in new[] { false, true })
        {
            int made = A.Pack[foods[i]];
            foreach (int x in Use(i, hungry0, 0, bank, make ? foods[i] : null)) yield return x;
            spared &= Nothing() && A.Pack[foods[i]] == made && p.Said.Contains("BIOMASS · 0") && v.Storage.Count(Meat) == 20 && v.Storage.Count(Wood) == 20;
            alone.Add($"{(make ? "making" : "eating")} at the {food.OfBlock(Both[i].Id).Name.ToLowerInvariant()}: \"{p.Said}\", {v.Storage.Count(Meat)} meat and {v.Storage.Count(Wood)} wood left");
        }
        Check(spared, $"on a {on}, beside 20 meat and 20 wood alone a replicator says it has no biomass, feeds nothing, makes nothing and takes neither: {string.Join("; ", alone)}");
        v.Storage.Remove(Meat, v.Storage.Count(Meat));
        v.Storage.Remove(Wood, v.Storage.Count(Wood));
        v.PowerOn = false;
        foreach (int x in Use(1, hungry0, 60, bank)) yield return x;
        Check(Nothing() && p.Said == "POWER OFF", $"on a {on}, switched off: {Seen()}");
        v.PowerOn = true;
        foreach (int x in Use(1, hungry0, 60, 0)) yield return x;
        Check(Nothing() && p.Said == "NO POWER", $"on a {on}, its bank empty: {Seen()}");
        Int3 at = v.Structure.Devices().First(d => v.Structure.TypeOf(d.Item2).Id == Both[1].Id).Item1;
        v.Structure.SetHp(at, v.Structure.MaxHp(v.Structure.Get(at)) * 0.1f);
        foreach (int x in Use(1, hungry0, 60, bank)) yield return x;
        Check(Nothing() && p.Said == "BROKEN" && p.Prompt == "BROKEN", $"on a {on}, broken: {Seen()}");
        A.Pack.Remove(Biomass, A.Pack[Biomass]);
    }

    /// <summary>A deck open to the sky: both replicators along a wall, a locker, a container, a core and a capacitor, with nothing that makes power.</summary>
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
        foreach (var (id, low, _) in Both) Put(id, low, GreySheetTest.Facing(cat.Type(id)));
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
        GD.Print($"  (set-up: {v.Name} set down whole, its bank {v.Power.CapacityMJ:F1} MJ)");
        return v;
    }
}
