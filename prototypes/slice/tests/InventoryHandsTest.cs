using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Surface;
using Slice.Ui;
using Wildlife;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A body's loot and the bag, by the mouse on the Tab menu. On a fresh world, the sleeper stood on flat ground with the Sleeper
/// tool, a stack of biomass, patch kits and air given (printed): one of the world's walking animals is set down 5 m off, held
/// still (printed), and shot with the tool until it falls (the kill is worth its experience). Its body holds meat and hide, and a
/// few more stacks put in it (printed). E on it opens it beside the bag; the meat is dragged onto a bag slot, the hide sent across
/// with a double-click, a range picked with Shift+click and dragged across as one, and TAKE ALL takes the rest, the emptied body
/// going at once with its panel. Then in the bag: a right click splits a stack, a patch kit dragged onto the toolbar stays there,
/// and the one air bottle is made by the suit and used from the toolbar. A machine's body and people's (set down,
/// printed) hold salvage and what they carried, never meat or hide.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/InventoryHandsTest.tscn [-Extra '--seed=N']
/// </summary>
public partial class InventoryHandsTest : FocusScene
{
    protected override double WatchdogMinutes => 8;

    Game.Game _game;
    Driver Drive => Play.Drive;
    PlayerInventory Pack => _game.Pack;
    Selection Picks => _game.Menu.Root.Gui.Picks;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        foreach (int x in StandAt(_game, WildSpot(120f))) yield return x;
        foreach (int x in ToolInHand(Play, byDrag: false)) yield return x; // (the drag is under test here: the set-up doesn't lean on it)
        foreach (var (item, n) in new[] { ("biomass", 12), ("patch-kit", 2) }) Pack.Add(item, n);
        GD.Print("  (set-up: 12 biomass and 2 patch kits in the bag)");
        Lootable body = null;
        foreach (int x in Kill(b => body = b)) yield return x;
        if (body == null) yield break;
        foreach (int x in Loot(body)) yield return x;
        foreach (int x in Bag()) yield return x;
        Bodies();
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>One of the world's walking animals (a head of stock where it has none) set down 5 m ahead, held still, shot with the tool until it falls: its body, or null (a failed check says why).</summary>
    IEnumerable<int> Kill(Action<Lootable> body)
    {
        WildlifePatch w = _game.Zone.Wildlife;
        var walkers = w.Fauna.Species.Where(s => !s.Flies && !s.Mechanical && s.Figure == null && s.Plan is BodyPlan.Walker or BodyPlan.Hopper && s.Drops.Meat > 0).ToList();
        if (walkers.Count == 0) walkers.Add(w.Life.Domestic(DomesticKind.Stock)); // (nothing of its own on a lifeless world: a settlement's stock, which any world may have)
        Species prey = Pick(walkers);
        foreach (int x in WildlifeHere(_game)) yield return x;
        Creature c = SpawnNear(w, prey, _game.Survivor.WorldFeet, 5f);
        if (c == null) { Fail($"a {prey.CommonName} set down 5 m from the sleeper ({w.Sim.InBaseZone(w.PatchLocal(_game.Survivor.WorldFeet))} in a no-spawn zone)"); yield break; }
        foreach (int x in Drive.Wait(10)) yield return x;
        GD.Print($"  (set-up: a {prey.CommonName} set down 5 m off, held still, its middle {_game.Survivor.WorldEye().DistanceTo(w.FromPatch(c.Rig.BoundsCenter)):F1} m from the eye; {prey.Stats.MaxHealth:F0} health)");
        double xp = _game.Progress.State.Xp;
        for (int shot = 0; shot < 30 && !c.Dead; shot++)
            foreach (int x in Play.ShootAt(() => w.FromPatch(c.Rig.BoundsCenter))) yield return x;
        foreach (int x in Drive.Wait(10)) yield return x;
        double gain = _game.Progress.Rules.Xp.Gain;
        Check(c.Dead && _game.Progress.State.Xp >= xp + prey.Stats.Xp * gain - 1e-6,
            $"the {prey.CommonName}, shot with the tool, is brought down: +{_game.Progress.State.Xp - xp:F2} XP ({prey.Stats.Xp} at a gain of {gain})");
        Lootable l = _game.Zone.Loot.All.FirstOrDefault(b => b.Kind == LootKind.Corpse && b.Creature == c);
        Check(l != null && l.Storage.Count("meat") > 0 && l.Storage.Count("hide") > 0,
            $"its body lies where it fell, holding meat and hide: {(l == null ? "no body" : _game.Zone.Data.Items.Describe(l.Storage.Contents))}");
        body(l);
    }

    /// <summary>E on the body, and its stacks taken by drag, double-click, a Shift+click range and TAKE ALL.</summary>
    IEnumerable<int> Loot(Lootable body)
    {
        foreach (var (item, n) in new[] { ("trail-ration", 3), ("polymer", 2), ("copper-wire", 2), ("iron-bar", 1) }) body.Storage.Add(item, n);
        body.Grid.Reconcile();
        GD.Print($"  (set-up: four more stacks put in the body: {_game.Zone.Data.Items.Describe(body.Storage.Contents)})");
        foreach (int x in Drive.WalkTo(body.Position, 1.6f, 15f)) yield return x;
        foreach (int x in Drive.LookAt(body.Position + Vector3.Up * 0.3f, 6)) yield return x;
        foreach (int x in Drive.Tap(Key.E)) yield return x;
        foreach (int x in Drive.Wait(2)) yield return x;
        // On a slope too steep to stand on the walker slides off below it: up on the jetpack and E from the air, as a player would.
        if (_game.Opened?.Loot != body)
            foreach (int x in Drive.HopToward(body.Position + Vector3.Up * 0.3f, Game.Game.UseReach - 0.5f, 1f, () => _game.Opened?.Loot == body, () => _game.Controls.Tap(Key.E))) yield return x;
        if (!Check(_game.Opened?.Loot == body && _game.Menu.IsOpen,
                $"E on the body opens it beside the bag ('{_game.UsePrompt()}'; the eye {_game.Survivor.WorldEye().DistanceTo(body.Position):F1} m from it)")) yield break;

        int meat = body.Storage.Count("meat"), had = Pack["meat"], free = FreeBagSlot();
        if (meat > 0) foreach (int x in Drive.DragWidget($"box:{body.Grid.IndexOf("meat")}", $"bag:{free}")) yield return x;
        Check(meat > 0 && Pack.Grid[free].Item == "meat" && Pack["meat"] == had + meat && body.Storage.Count("meat") == 0, $"the meat dragged onto a bag slot moves there, the whole stack ({meat})");

        int hide = body.Storage.Count("hide");
        if (hide > 0) foreach (int x in Drive.DoubleClickWidget($"box:{body.Grid.IndexOf("hide")}")) yield return x;
        Check(hide > 0 && Pack["hide"] == hide && body.Storage.Count("hide") == 0, $"a double-click sends the hide across ({hide})");

        // A range: the first stack shown, then Shift on the third: those between are picked too, and one dragged takes them all.
        var stacks = ItemViews.Get("box").Visible(body.Grid).Where(i => body.Grid[i].Item != null).ToList();
        foreach (int x in Drive.ClickWidget($"box:{stacks[0]}")) yield return x;
        foreach (int x in Drive.ClickWidget($"box:{stacks[2]}", shift: true)) yield return x;
        var picked = Picks.Grid == body.Grid ? Picks.Slots.Select(i => body.Grid[i].Item).Where(i => i != null).ToList() : new List<string>();
        var bagBefore = picked.ToDictionary(i => i, i => Pack[i]);
        var inBody = picked.ToDictionary(i => i, i => body.Storage.Count(i));
        foreach (int x in Drive.DragWidget($"box:{stacks[0]}", $"bag:{FreeBagSlot()}")) yield return x;
        Check(picked.Count >= 3 && picked.All(i => Pack[i] == bagBefore[i] + inBody[i] && body.Storage.Count(i) == 0),
            $"Shift+click picks a range, and the lot dragged onto the bag goes across ({string.Join(", ", picked)})");

        foreach (int x in Drive.ClickWidget("box:take-all")) yield return x;
        foreach (int x in Drive.Wait(3)) yield return x;
        Check(body.Storage.IsEmpty && _game.Opened?.Loot != body && !_game.Zone.Loot.All.Contains(body),
            "TAKE ALL takes the rest, and the emptied body goes at once with its panel");
    }

    /// <summary>In the bag: a right click splits a stack, a patch kit dragged onto the toolbar, and the air bottle.</summary>
    IEnumerable<int> Bag()
    {
        foreach (int x in Play.OpenMenu(MenuTab.You)) yield return x;
        int stacks = Pack.Grid.Slots.Count(s => s.Item == "biomass"), total = Pack["biomass"];
        foreach (int x in Drive.RightClickWidget($"bag:{Play.BagSlotOf("biomass")}")) yield return x;
        Check(Pack.Grid.Slots.Count(s => s.Item == "biomass") == stacks + 1 && Pack["biomass"] == total, $"a right click splits a stack in two ({total} biomass in {stacks + 1} stacks)");
        foreach (int x in Drive.DragWidget($"bag:{Play.BagSlotOf("patch-kit")}", "bar:7")) yield return x;
        foreach (int x in Play.CloseMenu()) yield return x;
        Check(Pack.Grid[7].Item == "patch-kit" && Pack.Grid[7].Count == 2, "a patch kit stack dragged onto toolbar slot 8 is there");

        foreach (int x in Air()) yield return x;
    }

    /// <summary>
    /// The one air bottle (owner, 22 Dec: "One air bottle, change the recipe to 1 iron three biomass."): what an old world kept as either of the two there
    /// were comes back as it, the suit makes it from its bill, and one used from the toolbar gives its air.
    /// </summary>
    IEnumerable<int> Air()
    {
        const string bottle = "air-cell"; // (its id, kept since it was the larger of the two)
        var data = _game.Zone.Data;
        Pack.Storage.AddAll(data.Items.Still(Bill.Of(("o2-bottle", 2), (bottle, 1))));
        Pack.Grid.Reconcile();
        var held = Pack.Grid.Slots.Where(s => s.Item != null && data.Consumables.TryGetValue(s.Item, out ConsumableEffect e) && e.Oxygen > 0).ToList();
        Check(held.Count == 1 && held[0].Count == 3 && data.Items.Item(held[0].Item).Name == "Air bottle",
            $"two of the small bottles there were and one air cell, kept by an old world, come back as one stack of 3 air bottles ({string.Join(", ", held.Select(s => $"{s.Count} {data.Items.Item(s.Item).Name}"))})");

        Pack.Add("iron-ore", 1);
        Pack.Add("biomass", 3);
        var before = (Ore: Pack["iron-ore"], Biomass: Pack["biomass"], Bottles: Pack[bottle]);
        bool taken = _game.Fabricator.Order(bottle, 1).Ok;
        for (int i = 0; i < 1800 && _game.Fabricator.Busy; i++) yield return 0;
        Check(taken && Pack["iron-ore"] == before.Ore - 1 && Pack["biomass"] == before.Biomass - 3 && Pack[bottle] == before.Bottles + 1,
            $"the suit makes an air bottle from 1 iron ore and 3 biomass ({before.Ore - Pack["iron-ore"]} and {before.Biomass - Pack["biomass"]} used, {Pack[bottle] - before.Bottles} made)");

        double gives = data.Consumables[bottle].Oxygen;
        int had = Pack[bottle];
        _game.Suit.Vitals.Oxygen = _game.Suit.Sim.OxygenCapacity * 0.25; // over the line where the suit plugs in air by itself
        foreach (int x in CoreScanStage.Hold(Play, bottle, _ => { })) yield return x;
        double low = _game.Suit.Vitals.Oxygen, then = _game.Suit.Sim.Time;
        _game.Controls.PrimaryPressed = true;
        foreach (int x in Drive.Wait(3)) yield return x;
        // (Less what the air round the suit gave it meanwhile, by its quality.)
        var (body, air) = (_game.Suit.Sim.Data.Vitals, _game.Suit.Last.Exposure);
        double own = body.Oxygen.RefillPerSecond * body.Oxygen.RefillShare(air.OxygenPercent, air.Toxic, body.Temperature.HardToBreathe(air.Temperature));
        double gained = _game.Suit.Vitals.Oxygen - low - own * (_game.Suit.Sim.Time - then);
        Check(Math.Abs(gained - 250) < 1 && Math.Abs(gives - 250) < 1e-6 && Pack[bottle] == had - 1, $"an air bottle used from the toolbar gives 250 suit air at once (+{gained:F1})");
    }

    /// <summary>
    /// What a body holds follows what it was: a machine's (one of this world's era, rolled for the test) holds salvage, a person's
    /// (one of each role of this world's people) what they carried, never meat or hide. Each body set down beside the sleeper
    /// (set-up, printed), as a death leaves it.
    /// </summary>
    void Bodies()
    {
        WorldLife life = _game.Zone.Wildlife.Life;
        ItemCatalogue items = _game.Zone.Data.Items;
        Vector3 at = _game.Survivor.WorldFeet + Vector3.Right * 3f;
        bool Flesh(Bill b) => b["meat"] + b["hide"] > 0;
        bool Known(Bill b) => b.Ids.All(items.Has);
        Species machine = Robots.Roll(life.World, 2);
        Lootable m = _game.Corpse(_game.Zone, machine, _game.BodyDrops(_game.Zone, machine, machine.Seed), at, null, () => false);
        var people = Enum.GetValues<PersonRole>().Select((r, i) => life.People.Person(Hash.Of(World.Seed, 0xB0D1 + (ulong)i), r, i % 2 == 0 ? Occupancy.Friendly : Occupancy.Raider)).ToList();
        var bags = people.Select((p, i) => _game.Corpse(_game.Zone, p, _game.BodyDrops(_game.Zone, p, Hash.Of(p.Seed, i)), at, null, () => false)).ToList();
        GD.Print($"  (set-up: a {machine.CommonName}'s body and {bags.Count(b => b != null)} people's set down beside the sleeper)");
        Bill mb = m?.Storage.Contents ?? new Bill();
        Check(m != null && mb["iron-bar"] > 0 && !Flesh(mb) && Known(mb), $"a machine's body holds salvage, no meat or hide: {items.Describe(mb)}");
        var held = bags.Where(b => b != null).Select(b => b.Storage.Contents).ToList();
        Check(held.Count > 0 && held.All(b => !Flesh(b) && Known(b)),
            $"a person's body holds what they carried, no meat or hide ({held.Count} of {people.Count} roles carried something: {string.Join(" | ", held.Take(3).Select(b => items.Describe(b)))})");
    }

    int FreeBagSlot() => Enumerable.Range(PlayerInventory.ToolbarSlots, Pack.Grid.BagSlots).First(i => Pack.Grid[i].IsEmpty);
}
