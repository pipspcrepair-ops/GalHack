using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Arms;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Construction;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Ui;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A blueprint set down STOCKED or EMPTY (T7.39; owner, 22 Dec: "it's containers should have ample fuel, fold, warp fuel, ammo for the
/// weapons on the ship", "We should have a toggle"). The BLUEPRINTS tab's switch, kept for the next game; what each of the game's own blueprints
/// is stocked with against its own devices, its guns fired out for the ten minutes their ammunition is for; and, set down on a
/// fresh world with nothing put aboard by hand, a craft's guns fire, its generators run, it warps and it folds.
/// <c>--plan=file.gbp</c> puts another blueprint beside the library's.
/// </summary>
public partial class StoresTest : FocusScene
{
    Game.Game _game;
    Driver _drive;
    Playthrough _play;

    protected override double WatchdogMinutes => 25;

    GameData Data => _game.Zone.Data;
    SliceRules.StoreRules Rules => Data.Rules.Stores;
    BlueprintsSection Tab => _game.Menu.Root.Blueprints;

    protected override IEnumerable<int> Scenario()
    {
        string settings = Path.Combine(OS.GetUserDataDir(), "stores-test.cfg");
        if (File.Exists(settings)) File.Delete(settings);
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World.WithNeighbour().FirstOrDefault() ?? throw new InvalidOperationException("SET-UP MISS: no start with a star in the fold drive's reach"), SettingsPath = settings };
        AddChild(_game);
        _drive = new Driver(_game);
        _play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is what a craft comes with, not the body");
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;

        Rates();
        var plans = Tab.Library.Starters.Select(e => e.Plan).ToList();
        if (Arg("plan") is { } file)
            plans.Add(_given = Blueprint.Load(File.ReadAllText(file), Data.Catalogue, out List<string> errors) ?? throw new InvalidOperationException($"SET-UP MISS: {file} doesn't load ({string.Join("; ", errors)})"));
        foreach (Structure plan in plans) Amounts(plan);
        foreach (int x in Switch(settings)) yield return x;
        foreach (int x in Aboard()) yield return x;
    }

    /// <summary>One more craft to judge, from the file --plan names.</summary>
    Structure _given;

    // ---- The amounts ------------------------------------------------------------------------------------------------

    /// <summary>Rounds each mounted gun fires in the minutes its stores are for, fired by the gun itself: its trigger held, its magazine always refilled.</summary>
    readonly Dictionary<string, int> _fired = new();

    void Rates()
    {
        var off = new List<string>();
        foreach (WeaponDef def in Data.Mounts.All.Where(d => d.Ammo != ""))
        {
            var gun = new Gun(def) { Available = _ => 1000000, Take = (_, n) => n };
            gun.LoadNow();
            int shots = 0, ticks = (int)(Rules.FireMinutes * 3600);
            for (int t = 0; t < ticks; t++) shots += gun.Tick(1f / 60f, true, t == 0, out _);
            _fired[def.Id] = shots;
            double said = def.SteadyRate * Rules.FireMinutes * 60;
            GD.Print($"  ({def.Name}: {shots} rounds in {Rules.FireMinutes:F0} minutes, {said:F0} by its rate)");
            if (Math.Abs(shots - said) > 0.03 * said + def.Magazine) off.Add($"{def.Name} fired {shots}, its rate says {said:F0}");
        }
        Check(off.Count == 0, $"every mounted gun fires on as fast as its stores count on ({string.Join("; ", off)})");
    }

    /// <summary>A blueprint's stores against its own devices: each thing they use and nothing else, as much as each is for, or all in one share, in under half its hold and within its lift.</summary>
    void Amounts(Structure plan)
    {
        var (bill, share) = Stores.For(plan, Data, _game.Zone.Physics.Zone.Strength);
        StructureStats st = StructureStats.Compute(plan);
        var types = plan.Blocks().Select(b => plan.TypeOf(b.block)).ToList();
        var want = new Dictionary<string, double>();
        void Add(string item, double n) { if (n > 0) want[item] = want.GetValueOrDefault(item) + n; }
        foreach (WeaponDef def in types.Select(t => Data.Mounts.OfItem(t.Id)).Where(d => d != null && d.Ammo != ""))
            Add(def.Ammo, _fired[def.Id] / (double)(def.PerItem > 0 ? def.PerItem : Math.Max(1, Data.Items.Item(def.Ammo).Rounds)));
        double fuelMJ = st.PowerOut * Rules.FuelHours * 3600;
        // (Folds as far as its farthest drive goes, by the jump's own reach.)
        double fold = types.Where(t => t.Function == Spaceflight.FoldDrive).Select(t => Data.Power.Drives[Spaceflight.FoldDrive].Reach[t.Id]).DefaultIfEmpty().Max();
        Add(Data.Power.Drives[Spaceflight.FoldDrive].Item, Rules.Folds * Data.Power.Drives[Spaceflight.FoldDrive].Burn(fold));
        if (types.Any(t => t.Function == Spaceflight.WarpDrive))
            Add(Data.Power.Drives[Spaceflight.WarpDrive].Item, Rules.WarpTrips * 2 * PlanetSurface.Skies.StarSystem.WidestAcross * Data.Power.Drives[Spaceflight.WarpDrive].Per);

        double fuel = bill.Where(b => Data.Items.Item(b.Key).FuelUnits > 0).Sum(b => b.Value * Data.Items.Item(b.Key).FuelUnits * Data.Power.FuelUnitMJ);
        var others = bill.Where(b => Data.Items.Item(b.Key).FuelUnits <= 0).ToDictionary(b => b.Key, b => b.Value);
        var wrong = new List<string>();
        foreach (string id in others.Keys.Except(want.Keys)) wrong.Add($"{id} for nothing aboard");
        foreach (var (id, n) in want)
            if (Math.Abs(others.GetValueOrDefault(id) - n * share) > 0.035 * n * share + 2) wrong.Add($"{others.GetValueOrDefault(id)} {id} where {n * share:F0} are due");
        if (Math.Abs(fuel - fuelMJ * share) > 0.01 * fuelMJ * share + 1500) wrong.Add($"{fuel:F0} MJ of fuel where {fuelMJ * share:F0} are due");
        double su = Data.Items.VolumeOf(bill), heavier = Data.Items.MassOf(bill) / 1000;
        double spare = plan.Mode == CoreMode.Base ? double.PositiveInfinity
            : ShipHandling.Handling.HandlingModel.Compute(new PhysicsSandbox.Bridges.StructureVessel(plan, Data.Handling), new((float)StructureStats.G, true), Data.Handling).SpareLift;
        GD.Print($"  ({plan.Name}: {bill}; {share:P0} of ample; {su:F0} of {st.StorageCapacity:F0} SU, {heavier:F1} t, {spare:F1} t to spare at 1 g)");
        Check(wrong.Count == 0, $"{plan.Name} stocked: what its own devices use and nothing else, in one share ({string.Join("; ", wrong)})");
        Check(su <= st.StorageCapacity * (1 - Rules.FreeShare) + 1e-6 && (heavier <= spare || bill.IsEmpty),
            $"{plan.Name} stocked: over half its hold is free and it can still lift ({su:F0} of {st.StorageCapacity:F0} SU, {heavier:F1} of {spare:F1} t)");
    }

    // ---- The switch -------------------------------------------------------------------------------------------------

    IEnumerable<int> Switch(string settings)
    {
        _game.Mode = GameMode.Creative;
        foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
        bool first = _game.Settings.Stocked && _game.Menu.RectOf("bp:stocked") != null && _game.Menu.RectOf("bp:empty") != null;
        if (DisplayServer.GetName() != "headless" && Arg("shots") is { } dir)
        {
            Tab.Select(Tab.Library.Starters.First());
            foreach (int x in _drive.Wait(60)) yield return x;
            Directory.CreateDirectory(dir);
            GD.Print($"  (picture: {GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "tab.png"))})");
        }
        foreach (int x in _drive.ClickWidget("bp:empty")) yield return x;
        bool empty = !_game.Settings.Stocked, kept = !GameSettings.Load(settings).Stocked;
        foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
        Check(first && empty && kept && _game.Settings.Stocked && GameSettings.Load(settings).Stocked,
            $"the BLUEPRINTS tab's STOCKED and EMPTY: stocked at first, each pressed takes, and the last choice is kept (first {first}, empty {empty}, kept {kept})");
        _game.Menu.Close();
        yield return 0;
    }

    /// <summary>A blueprint picked on the tab, its switch pressed one way, and PLACE pressed, on open ground: the craft that stands there.</summary>
    IEnumerable<int> Place(LibraryEntry e, bool stocked, Action<Vessel> placed)
    {
        Vessel v = null;
        string why = "never placed";
        float radius = 0.5f * new Vector2(e.Size.X, e.Size.Z).Length();
        for (int attempt = 0; attempt < 6 && v == null; attempt++, _spots++)
        {
            Vector3 spot = _play.FlatSpot(_game.Start, 60f + 40f * _spots, _spots * 1.3f, 0.5f + attempt * 0.5f, span: MathF.Max(14f, radius));
            Vector3 stand = spot - Vector3.Forward * (radius + 4f);
            _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            _game.Survivor.Yaw = _game.Survivor.Pitch = 0f;
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in _play.OpenMenu(MenuTab.Blueprints)) yield return x;
            Tab.Select(e);
            foreach (int x in _drive.Wait(2)) yield return x;
            foreach (int x in _drive.ClickWidget(stocked ? "bp:stocked" : "bp:empty")) yield return x;
            foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
            WholePlacement job = _game.Builder.Placing;
            for (int t = 0; t < 900 && job is { Done: false }; t++) yield return 0;
            (v, why) = (job?.Vessel, job?.Why);
            if (_game.Menu.IsOpen) _game.Menu.Close();
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        if (v == null) throw new InvalidOperationException($"SET-UP MISS: {e.Name} wasn't placed: {why}");
        placed(v);
    }

    int _spots;

    static string Aboard(Vessel v) => v.Storage.Contents.ToString();

    // ---- Set down ---------------------------------------------------------------------------------------------------

    IEnumerable<int> Aboard()
    {
        Tab.Library.UseFolder(Path.Combine(OS.GetUserDataDir(), "stores-test"));
        // The sleepers' own blueprint: the test's ship with both drives, saved as a player saves one, with a turret and a gun of its own, and
        // what its devices are due in its first container: a player's own comes with what it held.
        Structure Held(Structure s)
        {
            Int3 at = s.Devices().First(d => s.TypeOf(d.block).Function == "container").pos;
            s.SetRecord(at, s.RecordAt(at) with { Held = Cargo.Counts(Stores.For(s, Data, _game.Zone.Physics.Zone.Strength).Items) });
            return s;
        }
        Structure own = Held(_drive.Harness.Skiff(Data));
        own.Name = "Stocked Skiff";
        LibraryEntry mine = Tab.Library.Save(own, own.Name, out string why) ?? throw new InvalidOperationException($"SET-UP MISS: the Skiff isn't saved: {why}");
        var starters = Tab.Library.Starters.ToList();
        bool Guns(LibraryEntry e) => e.Plan.Blocks().Any(b => Data.Mounts.OfItem(e.Plan.TypeOf(b.block).Id) != null);
        LibraryEntry small = starters.Where(Guns).OrderBy(e => e.Blocks).First(), post = starters.First(e => e.Plan.Mode == CoreMode.Base && !Guns(e));
        LibraryEntry given = _given == null ? null : Tab.Library.Save(Held(_given), _given.Name, out why) ?? throw new InvalidOperationException($"SET-UP MISS: {_given.Name} isn't saved: {why}");
        foreach (LibraryEntry e in new[] { small, post, given, mine }.Where(e => e != null))
        {
            Vessel none = null, full = null;
            foreach (int x in Place(e, false, v => none = v)) yield return x;
            Check(none.Storage.Contents.IsEmpty, $"{e.Name} set down EMPTY holds nothing ({Aboard(none)})");
            none.Zone.Remove(none);
            foreach (int x in Place(e, true, v => full = v)) yield return x;
            Bill due = Stores.For(e.Plan, Data, _game.Zone.Physics.Zone.Strength).Items;
            Check(!due.IsEmpty && full.Storage.Contents.Equals(due),
                $"{e.Name} set down STOCKED holds what its devices are due, once ({Aboard(full)})");
            if (Guns(e)) foreach (int x in Fire(full)) yield return x;
            if (e != mine) { full.Zone.Remove(full); continue; }
            foreach (int x in Travel(full)) yield return x;
        }
    }

    /// <summary>Every gun aboard fires, its trigger held for three seconds, and takes its ammunition from the hold.</summary>
    IEnumerable<int> Fire(Vessel v)
    {
        _game.Mode = GameMode.Survival; // (Creative's power is free, and what it takes is the subject)
        for (int t = 0; t < 60 * 60 && v.Power.ChargeMJ < 0.5 * v.Power.CapacityMJ; t++) yield return 0;
        var guns = v.Structure.Blocks().Where(b => Data.Mounts.OfItem(v.Structure.TypeOf(b.block).Id) != null).Select(b => b.pos).ToList();
        var silent = new List<string>();
        foreach (Int3 at in guns)
        {
            WeaponDef def = Data.Mounts.OfItem(v.Structure.TypeOf(v.Structure.Get(at)).Id);
            int before = _game.Arms.MountedFired, had = def.Ammo == "" ? 0 : v.Storage[def.Ammo];
            for (int t = 0; t < 180; t++) { v.Bar.Shoot(at, null, _game.Arms, 1f / 60f, true, t == 0); yield return 0; }
            int shots = _game.Arms.MountedFired - before;
            if (shots == 0 || def.Ammo != "" && v.Storage[def.Ammo] >= had) silent.Add($"{def.Name} at {at}: {shots} shots, {had} to {(def.Ammo == "" ? 0 : v.Storage[def.Ammo])} {def.Ammo}");
        }
        Check(guns.Count > 0 && silent.Count == 0, $"{v.Name} stocked: every one of its {guns.Count} guns fires, on what it came with ({string.Join("; ", silent)})");
        _game.Mode = GameMode.Creative;
    }

    /// <summary>Its generators run on what it came with; it warps to another world and folds to another star.</summary>
    IEnumerable<int> Travel(Vessel v)
    {
        _game.Mode = GameMode.Survival;
        GD.Print($"  (its lift {v.Stats?.LiftMargin:F0} kN over its weight, stocked: {v.Storage.UsedSu:F0} SU, {v.Storage.MassKg:F0} kg aboard)");
        string fuel = v.Storage.Contents.Select(c => c.Key).FirstOrDefault(id => Data.Items.Item(id).FuelUnits > 0) ?? Data.Power.Fuels[0].Id, cell = Data.Power.Drives[Spaceflight.WarpDrive].Item, crystal = Data.Power.Drives[Spaceflight.FoldDrive].Item;
        int had = v.Storage[fuel];
        double bank = v.Power.ChargeMJ;
        for (int t = 0; t < 60 * 180 && v.Power.ChargeMJ < 0.95 * v.Power.CapacityMJ; t++) yield return 0;
        Check(v.Powered && v.Storage[fuel] < had && v.Power.ChargeMJ > bank, $"its generators run on the fuel it came with ({had} to {v.Storage[fuel]} {fuel}, its bank {bank:F0} to {v.Power.ChargeMJ:F0} of {v.Power.CapacityMJ:F0} MJ)");
        _drive.Harness.Use(v);
        int cells = v.Storage[cell], crystals = v.Storage[crystal];
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        Spaceflight flight = _game.Spaceflight;
        PlanetSurface.Skies.Orbiter to = flight.SystemHere.Bodies.Where(b => b.Spec != null && !flight.Route(b).Short).OrderBy(_ => Rolled.Next()).FirstOrDefault()
            ?? throw new InvalidOperationException("SET-UP MISS: no other world in this system to warp to");
        foreach (int x in _drive.Harness.WarpSpeed(v, to)) yield return x;
        WarpRoute route = flight.Route(to);
        string refused = flight.Warp(to);
        if (refused == null) foreach (int x in _drive.Harness.UntilJumped()) yield return x;
        int burnt = cells - v.Storage[cell];
        Check(refused == null && flight.Jumping.Now == Jump.Stage.Done && burnt == route.Cells && burnt > 0, $"it warps {route.Au:F1} AU to {to.Name} on the cells it came with ({refused ?? "no refusal"}; {burnt} of {cells} burnt, {route.Cells} due)");
        int star = flight.Stars.Galaxy.Neighbours(flight.StarHere, (float)v.Power.JumpReach(Spaceflight.FoldDrive)).OrderBy(_ => Rolled.Next()).First(), due = flight.CrystalTo(star);
        for (int t = 0; t < 60 * 180 && v.Power.ChargeMJ < 0.95 * v.Power.CapacityMJ; t++) yield return 0; // (its own generators fill the bank the warp emptied)
        flight.Target = JumpTarget.ToStar(star);
        refused = flight.FoldTo(star);
        if (refused == null) foreach (int x in _drive.Harness.UntilJumped()) yield return x;
        burnt = crystals - v.Storage[crystal];
        Check(flight.StarHere == star && burnt == due && burnt > 0, $"it folds to another star on the crystal it came with ({refused ?? "no refusal"}; {burnt} of {crystals} burnt, {due} due)");
    }
}
