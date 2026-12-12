using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Wildlife;
using static GalHack.Testing.Checks;
using Damage = SurvivalVitals.Model.DamageKind;

namespace Slice.Tests;

/// <summary>
/// World things come out of the sleeper's models (T2.3 slice 4; SA A-R3, S7, A-3.1 to 3.4). The survival sim keeps only vitals:
/// the survival replicator is a device item, built from its recipe in a survival constructor, set down from a toolbar slot, fuelled
/// through its storage tab, fed from with E and packed up with the Sleeper tool's take-down as the climate pod is; it is held by the world it stands in, so two sleepers use the
/// same one and what one takes is gone for the other, deaths and respawns leave it as it was, and set down past the map's edge it goes
/// round with the world and is used there. What the survival model carried is the pack's now: a sleeper carrying organics and air dies
/// and the bag holds them, taken back from the bag they are theirs again, and the suit plugs in air from the pack by itself. Charts
/// are the Sleepers' record, each mark on its own world's map: one made on the moon is shown there, not on the start world. Every
/// situation is set up here; a world with no dry stretch across its east edge is rolled again (another of its kind), three times at most.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/WorldThingsTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class WorldThingsTest : FocusScene
{
    protected override double WatchdogMinutes => 25;

    const string Replicator = "survival-replicator", Fuel = "fuel-pack";
    const int Bar = 4;

    Game.Game _game;
    Driver _drive;
    Playthrough _play;
    Sleeper _b;
    Sleeper A => _game.Local;
    SurfaceZone Z => _game.Zone;
    float Width => Z.Planet.Terrain.Width;

    protected override IEnumerable<int> Scenario()
    {
        var wanted = new Wanted("dry stretch across the map's east edge", tries: 3);
        foreach (WorldChoice world in World.WithMoon())
        {
            if (!wanted.Again) yield break;
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
            AddChild(_game);
            _drive = new Driver(_game);
            _play = new Playthrough(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            Quiet(_game);
            if (Stretch() is float edge)
            {
                wanted.Have();
                foreach (int x in Built()) yield return x;
                foreach (int x in Shared()) yield return x;
                foreach (int x in Deaths()) yield return x;
                foreach (int x in CarriedToTheBag()) yield return x;
                foreach (int x in AirFromThePack()) yield return x;
                foreach (int x in AcrossTheEdge(edge)) yield return x;
                foreach (int x in Charted()) yield return x;
            }
            else wanted.Lacked(world.ToString());
            _game.QueueFree();
            yield return 0;
        }
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------

    /// <summary>Every living sleeper's air and health kept up: only the checks kill them.</summary>
    void TopUp()
    {
        foreach (Sleeper s in _game.Sleepers.Where(s => !s.Suit.Dead))
        {
            s.Suit.Vitals.Health = s.Suit.Sim.Data.Vitals.Health.Max;
            s.Suit.Vitals.Oxygen = s.Suit.Sim.OxygenCapacity;
        }
    }

    IEnumerable<int> Ticks(int n)
    {
        for (int i = 0; i < n; i++) { TopUp(); yield return 0; }
    }

    double FoodMax => A.Suit.Sim.Data.Vitals.Food.Max;

    /// <summary>The replicators standing in a world.</summary>
    static List<Device> Replicators(SurfaceZone w) => w.Devices.Where(d => d.Replicator != null).ToList();

    /// <summary>Set-up (printed): items into a sleeper's pack.</summary>
    static void Give(Sleeper s, params (string Id, int N)[] items)
    {
        foreach (var (id, n) in items) s.Pack.Add(id, n);
        s.Pack.Grid.Reconcile();
        GD.Print($"  (set-up: {string.Join(", ", items.Select(i => $"{i.N} {i.Id}"))} into {(s.Body == null ? "?" : "a")} sleeper's pack)");
    }

    /// <summary>A kit device in the local sleeper's pack (the survival replicator unless named) set down from a toolbar slot on the ground at a point: the device that went down, or null.</summary>
    IEnumerable<int> SetDown(Vector3 at, Action<Device> put, string item = Replicator)
    {
        foreach (int x in _play.ToToolbar(item, Bar)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        var before = Z.Devices.ToList();
        foreach (int x in _play.PlaceOnGround(Bar, at)) yield return x;
        foreach (int x in Ticks(5)) yield return x;
        put(Z.Devices.FirstOrDefault(d => !before.Contains(d)));
    }

    /// <summary>The local sleeper beside a device, looking at it.</summary>
    IEnumerable<int> Facing(Device d)
    {
        Vector3 at = d.GlobalPosition, away = (A.Body.WorldFeet - at) with { Y = 0f };
        away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Right;
        foreach (int x in StandAt(_game, at + away * 1.6f)) yield return x;
        foreach (int x in _drive.LookAt(at + Vector3.Up * 0.5f, 8)) yield return x;
    }

    /// <summary>The local sleeper packs a kit device up with the Sleeper tool's take-down (gather mode, the beam held on it); true if it went.</summary>
    IEnumerable<int> PackUp(Device d, Action<bool> gone)
    {
        foreach (int x in ToolInHand(_play)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        foreach (int x in _play.Tool(ToolMode.Gather)) yield return x;
        foreach (int x in Facing(d)) yield return x;
        foreach (int x in _drive.HoldPrimary(d.GlobalPosition + Vector3.Up * 0.45f, 300, () => !Z.Devices.Contains(d))) yield return x;
        foreach (int x in Ticks(3)) yield return x;
        gone(!Z.Devices.Contains(d));
    }

    IEnumerable<int> Kill(Sleeper s)
    {
        s.Hurt(s.Suit.Sim.Data.Vitals.Health.Max * 3, Damage.Hit, null);
        for (int i = 0; i < 60 && !s.Down; i++) { TopUp(); yield return 0; }
    }

    IEnumerable<int> Wake(Sleeper s)
    {
        if (s == A) foreach (int x in _drive.Tap(Key.R)) yield return x;
        else _game.Respawn(s);
        foreach (int x in Ticks(20)) yield return x;
    }

    /// <summary>A row across the east edge (up the map) where the spots the edge case uses are dry land within 2 m of one height, or null.</summary>
    float? Stretch()
    {
        float h = Z.Planet.Terrain.Height;
        for (int k = 0; k < 64; k++)
        {
            float z = h * (k + 0.5f) / 64f;
            float lo = float.MaxValue, hi = float.MinValue;
            bool dry = true;
            foreach (float x in new[] { Width - 2f, Width + 5f, Width + 10f, Width + 12f })
            {
                float y = Z.Grounds.Natural(x, z);
                dry &= !Z.Planet.Source.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(x, Z.Planet.Width), z, out float sea) || sea < y - 0.5f;
                (lo, hi) = (MathF.Min(lo, y), MathF.Max(hi, y));
            }
            if (dry && hi - lo < 2f) return z;
        }
        return null;
    }

    // ---- Built from its recipe, set down, fuelled, fed from, packed up ----------------------------------------------------------

    IEnumerable<int> Built()
    {
        GD.Print("-- the survival replicator: built from its recipe, set down from the toolbar, fuelled at its tab, fed from with E, packed up by the tool --");
        ItemCatalogue items = Z.Data.Items;
        if (!Check(items.TryGet(Replicator, out ItemDef item) && item.Kit == DeviceKit.Replicator && item.Recipe != null,
                $"the survival replicator is a device item with a recipe ({(item == null ? "no item" : $"kit {item.Kit}, recipe {item.Recipe?.Inputs.Count ?? 0} inputs")})")) yield break;
        // A survival constructor (its maker, tier 0) set down by the sleeper with the recipe's inputs in its hopper.
        _game.Progress.AllOpen = true;
        Vector3 site = _play.FlatSpot(A.Body.WorldFeet, 10f, Rolled.Next(6), span: 6f);
        foreach (int x in StandAt(_game, site)) yield return x;
        Device fab = Device.Place(Z, items.Machines.All.First(m => m.ItemId == "survival-constructor"), "survival-constructor", Z.Grounds.NaturalAt(site.X + 3f, site.Z), 0f, GalHack.Claims.Claim.Sleepers);
        foreach (var (input, n) in item.Recipe.Inputs) fab.Storage.Add(input.Id, n);
        GD.Print($"  (set-up: every unlock open, a survival constructor set down at {fab.GlobalPosition} with {string.Join(", ", item.Recipe.Inputs.Select(i => $"{i.Count} {i.Item.Id}"))} in its hopper)");
        foreach (int x in Ticks(5)) yield return x;
        bool ordered = fab.Constructor.Order(Replicator, 1).Ok;
        foreach (int x in _play.WaitFor(() => fab.Storage.Count(Replicator) > 0, 60)) yield return x;
        Check(ordered && fab.Storage.Count(Replicator) == 1, $"the survival constructor makes one from its recipe (ordered {ordered}, {fab.Storage.Count(Replicator)} made)");
        if (fab.Storage.Remove(Replicator, 1) == 0) GD.Print("  (set-up: none made, so one given to go on with)");
        A.Pack.Add(Replicator, 1);
        A.Pack.Grid.Reconcile();
        Z.Devices.Remove(fab);
        fab.QueueFree();

        Device rep = null;
        foreach (int x in SetDown(Z.Grounds.NaturalAt(site.X - 3f, site.Z), d => rep = d)) yield return x;
        Check(rep is { Kit: DeviceKit.Replicator } && A.Pack[Replicator] == 0 && rep.FuelLeft == 0,
            $"set down from toolbar slot {Bar + 1}, it stands in the world, held by it, with an empty fuel slot ('{_game.Builder.Verdict}'; {(rep == null ? "nothing went down" : $"{rep.Label}, fuel {rep.FuelLeft}")})");
        if (rep == null) yield break;

        // Fuel through its storage tab (DESIGN 1130): in reach, a fuel pack dragged from the bag onto the tab.
        Give(A, (Fuel, 1), ("biomass", 20));
        foreach (int x in Facing(rep)) yield return x;
        foreach (int x in _play.OpenMenu(MenuTab.You)) yield return x;
        string tab = $"stab:{YouSection.TabKey(rep)}";
        bool shown = _game.Menu.RectOf(tab) != null;
        if (shown) foreach (int x in _drive.DragWidget($"bag:{_play.BagSlotOf(Fuel)}", tab)) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        Check(shown && rep.Storage.Count(Fuel) == 1 && A.Pack[Fuel] == 0,
            $"in reach it is a storage tab, and a fuel pack dragged onto the tab goes into its slot (tab shown {shown}, {rep.Storage.Count(Fuel)} in it, {A.Pack[Fuel]} left in the bag)");

        // E feeds: organics from the pack, energy from its fuel.
        A.Suit.Vitals.Food = FoodMax - 300;
        int biomass = A.Pack["biomass"];
        double fuel = rep.FuelLeft;
        foreach (int x in _drive.LookAt(rep.GlobalPosition + Vector3.Up * 0.5f, 4)) yield return x;
        string prompt = _game.UsePrompt();
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in Ticks(3)) yield return x;
        Check(prompt.StartsWith("E  Eat  ·  FUEL") && A.Suit.Vitals.Food >= FoodMax - 0.5 && A.Pack["biomass"] < biomass && rep.FuelLeft < fuel,
            $"E feeds the sleeper to full from the biomass in their pack and the fuel in its slot (prompt '{prompt}', food {A.Suit.Vitals.Food:F0} of {FoodMax:F0}, biomass {biomass} to {A.Pack["biomass"]}, fuel {fuel:F1} to {rep.FuelLeft:F1} units)");

        // The tool's take-down packs up both kit devices: the item and its slot's fuel back in the pack, the device gone from the world.
        int fuelPacks = rep.Storage.Count(Fuel), had = A.Pack[Fuel];
        bool went = false;
        foreach (int x in PackUp(rep, g => went = g)) yield return x;
        Check(went && A.Pack[Replicator] == 1 && A.Pack[Fuel] == had + fuelPacks,
            $"the Sleeper tool's take-down packs it up: gone from the world, the replicator and its slot's {fuelPacks} fuel pack(s) back in the pack ({A.Pack[Replicator]} replicator, {A.Pack[Fuel] - had} fuel)");
        Give(A, (Device.ClimateItem, 1), (Fuel, 2)); // a pod lights one at once: the other stays in its slot
        Device pod = null;
        foreach (int x in SetDown(Z.Grounds.NaturalAt(site.X - 3f, site.Z + 2f), d => pod = d, Device.ClimateItem)) yield return x;
        if (pod == null) { Fail($"set-up: a climate pod set down from the toolbar ('{_game.Builder.Verdict}')"); yield break; }
        foreach (int x in Facing(pod)) yield return x;
        foreach (int x in _play.OpenMenu(MenuTab.You)) yield return x;
        if (_game.Menu.RectOf($"stab:{YouSection.TabKey(pod)}") is null) Fail("set-up: the climate pod's storage tab, to fuel it");
        else foreach (int x in _drive.DragWidget($"bag:{_play.BagSlotOf(Fuel)}", $"stab:{YouSection.TabKey(pod)}")) yield return x;
        foreach (int x in _play.CloseMenu()) yield return x;
        had = A.Pack[Fuel];
        int left = pod.Storage.Count(Fuel);
        foreach (int x in PackUp(pod, g => went = g)) yield return x;
        Check(went && left >= 1 && A.Pack[Device.ClimateItem] == 1 && A.Pack[Fuel] == had + left,
            $"and the climate pod the same way, the fuel left in its slot with it ({A.Pack[Device.ClimateItem]} pod, {A.Pack[Fuel] - had} of {left} fuel back)");
    }

    // ---- Two sleepers, one replicator -------------------------------------------------------------------------------------------

    Device _shared;

    IEnumerable<int> Shared()
    {
        GD.Print("-- two sleepers on one world use the same replicator; what one takes is gone for the other --");
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), A.Body.WorldFeet + new Vector3(3f, 0f, 2f), s => _b = s)) yield return x;
        if (_b == null || _b.Body.Zone != A.Body.Zone) { Fail("set-up: a second sleeper, B, on A's world"); yield break; }
        if (A.Pack[Replicator] == 0) Give(A, (Replicator, 1));
        Device rep = null;
        foreach (int x in SetDown(Z.Grounds.NaturalAt(A.Body.WorldFeet.X - 3f, A.Body.WorldFeet.Z), d => rep = d)) yield return x;
        if (rep == null) { Fail($"set-up: A sets a replicator down ('{_game.Builder.Verdict}')"); yield break; }
        rep.Storage.Add(Fuel, 1);
        Give(_b, ("biomass", 30));
        GD.Print("  (set-up: a fuel pack in its slot)");
        Check(Replicators(_b.Body.Zone).Contains(rep) && Replicators(A.Body.Zone).Contains(rep), "B's world holds A's replicator, the same one A sees");

        _b.Suit.Vitals.Food = FoodMax - 300;
        double fuel = rep.FuelLeft;
        var fed = _game.Feed(_b, rep);
        Check(fed.Ok && _b.Suit.Vitals.Food >= FoodMax - 0.5 && rep.FuelLeft < fuel,
            $"B eats at it, and the fuel B's meal took is gone for A too: one replicator ({fed.Message}; fuel {fuel:F1} to {rep.FuelLeft:F1} units)");

        foreach (int x in PackUp(rep, _ => { })) yield return x;
        Check(!_b.Body.Zone.Devices.Contains(rep) && Replicators(_b.Body.Zone).Count == 0 && A.Pack[Replicator] == 1,
            "A packs it up: it is gone for B, no replicator left in B's world");
        foreach (int x in SetDown(Z.Grounds.NaturalAt(A.Body.WorldFeet.X - 3f, A.Body.WorldFeet.Z + 2f), d => _shared = d)) yield return x;
        if (_shared != null) _shared.Storage.Add(Fuel, 1);
    }

    // ---- Deaths and respawns change nothing in the world ------------------------------------------------------------------------

    IEnumerable<int> Deaths()
    {
        GD.Print("-- a sleeper's death and respawn changes no replicator --");
        Device rep = _shared;
        if (rep == null || _b == null) { Fail("set-up: a replicator set down again, fuelled, and B"); yield break; }
        SurfaceZone world = A.Body.Zone;
        Vector3 at = rep.GlobalPosition;
        double fuel = rep.FuelLeft;
        int standing = Replicators(world).Count;
        foreach (Sleeper s in new[] { A, _b })
        {
            foreach (int x in Kill(s)) yield return x;
            foreach (int x in Wake(s)) yield return x;
        }
        Check(!A.Suit.Dead && !_b.Suit.Dead && world.Devices.Contains(rep) && rep.GlobalPosition == at && rep.FuelLeft == fuel && Replicators(world).Count == standing,
            $"A and B each died and woke again: the replicator stands where it was, as it was ({rep.GlobalPosition.DistanceTo(at):F2} m moved, fuel {fuel:F1} to {rep.FuelLeft:F1}, {Replicators(world).Count} of {standing} standing)");
        Give(_b, ("biomass", 10)); // B's last went into their bag
        _b.Suit.Vitals.Food = FoodMax - 200;
        var fed = _game.Feed(_b, rep);
        Check(fed.Ok && rep.FuelLeft < fuel, $"and B, woken, still eats at it ({fed.Message})");
    }

    // ---- What the survival model carried is the pack's: the bag holds it --------------------------------------------------------

    IEnumerable<int> CarriedToTheBag()
    {
        GD.Print("-- organics and air carried die with the sleeper into their bag, and come back from it --");
        var carried = new (string, int)[] { ("biomass", 7), ("meat", 3), ("air-cell", 2), ("o2-bottle", 2) };
        foreach (var (id, _) in carried) A.Pack.Remove(id, A.Pack[id]);
        Give(A, carried);
        bool offBelt = carried.All(c => Enumerable.Range(0, A.Pack.Grid.Toolbar).All(i => A.Pack.Grid[i].Item != c.Item1));
        Lootable bag = null;
        void Met(Sleeper s, Creature _, Lootable l) { if (s == A) bag = l; }
        _game.Died += Met;
        foreach (int x in Kill(A)) yield return x;
        _game.Died -= Met;
        bool held = bag != null && carried.All(c => bag.Storage.Count(c.Item1) == c.Item2) && carried.All(c => A.Pack[c.Item1] == 0);
        Check(offBelt && held, $"A dies carrying them off the Belt: the bag holds each ({(bag == null ? "no bag" : string.Join(", ", carried.Select(c => $"{c.Item1} {bag.Storage.Count(c.Item1)}/{c.Item2}")))})");
        foreach (int x in Wake(A)) yield return x;
        if (bag == null) yield break;
        A.Body.PlaceOutside((bag.Position + Vector3.Up * 0.3f + (A.Body.WorldFeet - bag.Position).Normalized() * 1.2f).ToNumerics());
        foreach (int x in Ticks(30)) yield return x;
        _game.Open(new OpenContainer { Title = bag.Name, Grid = bag.Grid, Loot = bag, Where = () => bag.Position });
        foreach (int x in _drive.Wait(2)) yield return x;
        foreach (int x in _drive.ClickWidget("box:take-all")) yield return x;
        foreach (int x in _drive.Wait(2)) yield return x;
        _game.Menu.Close();
        _game.CloseContainer();
        Check(carried.All(c => A.Pack[c.Item1] == c.Item2), $"taken back from the bag, they are A's again ({string.Join(", ", carried.Select(c => $"{c.Item1} {A.Pack[c.Item1]}"))})");
    }

    /// <summary>Low on suit air in air it can't breathe, the suit plugs in an air item from the pack by itself.</summary>
    IEnumerable<int> AirFromThePack()
    {
        GD.Print("-- the suit plugs in air from the pack --");
        Suit suit = A.Suit;
        int cells = A.Pack["air-cell"] + A.Pack["o2-bottle"];
        if (cells == 0) Give(A, ("air-cell", 1));
        cells = A.Pack["air-cell"] + A.Pack["o2-bottle"];
        // Out in the open: a room holds its own air whatever is outside it (the bunker's, where A wakes, fills the suit).
        Vector3 from = A.Body.WorldFeet;
        for (int k = 0; k < 8 && suit.Room != Slice.Player.RoomKind.None; k++)
        {
            Vector3 o = from + new Vector3(60f, 0f, 0f).Rotated(Vector3.Up, k * Mathf.Pi / 4f);
            A.Body.PlaceOutside(A.Body.Zone.Grounds.NaturalAt(o.X, o.Z).ToNumerics());
            foreach (int x in Ticks(5)) yield return x;
        }
        if (!suit.Sim.Player.Gear.HelmetOn) suit.Sim.ToggleHelmet();
        suit.Zone.SpaceStandIn = (_, _) => new SurvivalVitals.Model.Exposure(-20, 0, 0, null, "Vacuum", double.PositiveInfinity);
        GD.Print("  (set-up: no air round the suit, the helmet sealed, suit air low)");
        suit.Vitals.Oxygen = suit.Sim.OxygenCapacity * 0.1;
        double low = suit.Vitals.Oxygen;
        for (int i = 0; i < 20 && A.Pack["air-cell"] + A.Pack["o2-bottle"] == cells; i++) yield return 0;
        double after = suit.Vitals.Oxygen;
        Slice.Player.RoomKind room = suit.Room;
        suit.Zone.SpaceStandIn = null;
        foreach (int x in Ticks(5)) yield return x;
        Check(A.Pack["air-cell"] + A.Pack["o2-bottle"] == cells - 1 && after > low + 50,
            $"one air item from the pack plugged in by itself ({cells} to {A.Pack["air-cell"] + A.Pack["o2-bottle"]} carried, suit air {low:F0} to {after:F0}; {(room == Slice.Player.RoomKind.None ? "in no room" : $"in a {room} room")})");
    }

    // ---- Across the map's edge --------------------------------------------------------------------------------------------------

    IEnumerable<int> AcrossTheEdge(float z)
    {
        GD.Print("-- a replicator set down past the map's east edge goes round with the world and is used there --");
        foreach (int x in StandAt(_game, new Vector3(Width + 5f, 0f, z))) yield return x;
        if (A.Pack[Replicator] == 0) Give(A, (Replicator, 1));
        Device rep = null;
        Vector3 past = Z.Grounds.NaturalAt(Width + 10f, z);
        foreach (int x in SetDown(past, d => rep = d)) yield return x;
        if (rep == null) { Fail($"set-up: A, {A.Body.WorldFeet.X - Width:F1} m past the east edge, sets a replicator down 10 m past it ('{_game.Builder.Verdict}')"); yield break; }
        rep.Storage.Add(Fuel, 1);
        foreach (int x in Ticks(5)) yield return x;
        Vector3 now = rep.GlobalPosition;
        Check(Z.Devices.Contains(rep) && MathF.Abs(now.X - (past.X - Width)) < 1.5f && MathF.Abs(now.Z - past.Z) < 1.5f,
            $"it went round the map with the world: at x {now.X:F1} (set down at {past.X:F1}, the map {Width:F0} m wide)");
        // A walks on east across the edge and goes round too; beside it there, E feeds.
        foreach (int x in StandAt(_game, now + new Vector3(-1.6f, 0f, 0f))) yield return x;
        foreach (int x in Facing(rep)) yield return x;
        A.Suit.Vitals.Food = FoodMax - 200;
        if (A.Pack["biomass"] < 10) Give(A, ("biomass", 20));
        string prompt = _game.UsePrompt();
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in Ticks(3)) yield return x;
        Check(prompt.StartsWith("E  Eat") && A.Suit.Vitals.Food >= FoodMax - 0.5,
            $"there A eats at it with E (prompt '{prompt}', food {A.Suit.Vitals.Food:F0} of {FoodMax:F0})");
    }

    // ---- Charts: each mark on its world's map -----------------------------------------------------------------------------------

    IEnumerable<int> Charted()
    {
        GD.Print("-- a mark made on the moon is shown there, never on the start world --");
        // Back by the start, away from the map's edge: the harness's ship is set down beside the sleeper, and across the edge it would
        // stand on the far side of the map until T2.7 draws each thing at its nearest copy.
        foreach (int x in StandAt(_game, _play.FlatSpot(_game.Start, 30f, Rolled.Next(6), span: 8f))) yield return x;
        SurfaceZone start = Z;
        Charts charts = _game.SleepersFaction.Charts;
        MapLevels levels = _game.Menu.Root.Map.Levels;
        Vector3 here = A.Body.WorldFeet + new Vector3(30f, 0f, 0f);
        levels.LocalRightClick(new Vector2(-1e6f, -1e6f), _ => Vector2.Zero, _ => here);
        ChartMark home = charts.Marks.LastOrDefault();
        foreach (int x in _drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = Z;
        if (moon == start || A.Body.Zone != moon || home == null) { Fail($"set-up: a mark made on the start world's local map, then A on the moon ({moon.Name})"); yield break; }
        foreach (int x in Ticks(30)) yield return x;
        Vector3 there = A.Body.WorldFeet + new Vector3(40f, 0f, 0f);
        levels.LocalRightClick(new Vector2(-1e6f, -1e6f), _ => Vector2.Zero, _ => there);
        ChartMark made = charts.Marks.LastOrDefault();
        foreach (int x in Ticks(3)) yield return x;
        List<Visor.Marker> shown = _game.Visor.Markers().Where(m => m.Kind == "mark").ToList();
        WorldKey onMoon = _game.Worlds.WorldKeyOf(moon), onStart = _game.Worlds.WorldKeyOf(start);
        Check(made != null && made != home && made.World == onMoon && shown.Count == 1 && shown[0].Tag == made.Label.ToUpperInvariant(),
            $"made on the moon's local map, the mark is on the moon's chart and the visor shows it there, alone ({string.Join(", ", shown.Select(m => m.Tag))}; made on {made?.World})");
        Check(!charts.On(onStart).Contains(made) && charts.On(onStart).Contains(home) && !charts.On(onMoon).Contains(home),
            $"the start world's chart keeps its own mark and not the moon's ({charts.On(onStart).Count(m => m.Kind == "mark")} mark(s) there, {charts.On(onMoon).Count(m => m.Kind == "mark")} on the moon)");
    }
}
