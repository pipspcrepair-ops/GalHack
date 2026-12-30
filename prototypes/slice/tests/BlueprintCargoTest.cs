using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using PlanetSurface.Skies;
using Godot;
using Slice.Construction;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using Slice.Worlds;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A blueprint records its cargo and is built with it or without (T7.39; owner, 22 Dec: "If you save your own blueprint, it records what you had
/// in the cargo at the time, so if you rebuild it, you have a toggle to manufacture it with the stuff it it's cargo or not"). A craft with
/// things drawn from the run's seed in its containers, its locker and its fridge is saved, and built through the BLUEPRINTS tab, both ways, in
/// both modes; every item and material is counted each time against its whole bill, whatever stops the build on the way: let go of, a
/// container taken down, written to the disk and read back, its world left for another star's, a bag with no room, materials that run out.
/// <c>--part=tab,built,creative,stopped,disk,full,wait,starter,folded</c> runs some of it.
/// </summary>
public partial class BlueprintCargoTest : FocusScene
{
    /// <summary>The parts run with none asked for.</summary>
    protected virtual string Default => "tab,built,creative,stopped,disk,full,wait,starter,folded";

    Game.Game _game;
    Driver _drive;
    Vector3 _spot;
    int _spots;
    /// <summary>Where the ground its crafts are built on is looked for from.</summary>
    Vector3 _from;

    protected override double WatchdogMinutes => 30;

    SurfaceZone Zone => _game.Zone;
    GameData Data => _game.Zone.Data;
    ItemCatalogue Items => Data.Items;
    BuildTool Tool => _game.Builder;
    SharedStorage Bag => _game.Pack.Storage;
    BlueprintsSection Tab => _game.Menu.Root.Blueprints;

    const string Food = "meal";
    static readonly Int3 A = new(1, 1, 1), B = new(4, 1, 1);
    Int3 _locker, _fridge;

    /// <summary>Drawn from the seed: made two or more at a time, made one at a time, a material, an ore, and one the sleeper hasn't unlocked.</summary>
    string _many, _one, _bar, _ore, _locked;

    /// <summary>What each hold is given before the craft is saved.</summary>
    readonly Dictionary<Int3, Bill> _holds = new();

    Bill Everything => _holds.Values.Aggregate(new Bill(), (sum, b) => sum.Add(b));

    protected override IEnumerable<int> Scenario()
    {
        string settings = Path.Combine(OS.GetUserDataDir(), "blueprint-cargo-test.cfg"), folder = Path.Combine(OS.GetUserDataDir(), "blueprint-cargo-test");
        if (File.Exists(settings)) File.Delete(settings);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        World = World.WithNeighbour().FirstOrDefault() ?? throw new InvalidOperationException("SET-UP MISS: no start with a star in the fold drive's reach");
        foreach (int x in Begin(settings: settings)) yield return x;
        _game = Play.Game;
        _drive = Play.Drive;
        Quiet(_game);
        Harness.Spare(_game, "the subject is a blueprint's cargo, not the body");
        _game.Mode = GameMode.Survival;
        Tab.Library.UseFolder(folder);
        Draw();
        _from = _game.Start;

        LibraryEntry mine = null;
        foreach (int x in Saved(e => mine = e)) yield return x;
        Older(mine);
        var parts = new (string Name, Func<IEnumerable<int>> Run)[]
        {
            ("tab", () => Switch(mine, settings)), ("built", () => BothWays(mine)), ("creative", () => Creative(mine)), ("stopped", () => Stopped(mine)),
            ("disk", () => OnDisk(mine)), ("full", FullBag), ("wait", Short), ("starter", Starter), ("folded", () => Folded(mine)),
            ("short", PutDownShort), ("saved", SavedHalf), ("others", Others), ("alike", Alike), ("dead", Dead), ("slope", OnASlope), ("ghost", GhostKept), ("search", Searched), ("look", Look),
        };
        string[] asked = (Arg("part") ?? Default).Split(',');
        foreach (var part in parts.Where(p => asked.Contains(p.Name)))
            foreach (int x in part.Run()) yield return x;
    }

    // ---- What is in it ----------------------------------------------------------------------------------------------

    bool Allowed(ItemDef i) => _game.Progress.ItemAllowed(i);

    void Draw()
    {
        _game.Progress.AllOpen = false;
        List<ItemDef> all = Items.Items.Where(i => !i.IsBlock && !i.Spoils && i.VolumeSu <= 4).ToList();
        var made = all.Where(i => Cargo.Made(i, Allowed)).ToList();
        string One(string what, IEnumerable<ItemDef> from) => from.OrderBy(i => i.Id, StringComparer.Ordinal).ToList() is { Count: > 0 } l ? Pick(l).Id : throw new InvalidOperationException($"SET-UP MISS: the catalogue has no {what}");
        _many = One("thing made several at a time", made.Where(i => i.Recipe.Count > 1));
        _one = One("other thing made", made.Where(i => i.Id != _many && i.Recipe.Count == 1));
        _bar = One("refined material", all.Where(i => i.Category == ItemCategory.Refined));
        _ore = One("raw material", all.Where(i => i.Category == ItemCategory.Raw));
        _locked = One("thing still locked", all.Where(i => i.Recipe != null && !BlueprintFactory.PaysIn(i) && !Allowed(i)));
        int Odd(int from, int to) => Rolled.Next(from, to) * 2 + 1;
        _holds[A] = Bill.Of((_many, Odd(3, 9)), (_bar, Rolled.Next(20, 60)));
        _holds[B] = Bill.Of((_one, Rolled.Next(2, 7)), (_ore, Rolled.Next(30, 90)), (_many, Odd(1, 5)), (_locked, Rolled.Next(5, 9)));
        GD.Print($"  (drawn: {_many} made {Items.Item(_many).Recipe.Count} at a time, {_one}, {_bar}, {_ore}, and {_locked}, locked)");
    }

    /// <summary>A small craft: two containers, a locker and a fridge on a deck, a wall to their backs.</summary>
    Structure Plan(string name)
    {
        Catalogue cat = Data.Catalogue;
        var s = new Structure(cat) { Name = name, Mode = CoreMode.Flight };
        void Plate(int x, int y, int z) => s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        for (int x = 0; x < 9; x++) for (int z = 0; z < 4; z++) Plate(x, 0, z);
        for (int y = 1; y <= 2; y++) { Plate(7, y, 3); Plate(8, y, 3); }
        s.SetCore(new Int3(7, 1, 0), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        Int3 Put(string id, Int3 low, int rot)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, rot);
            if (Building.Place(s, a, b, GalHack.Claims.Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: the {id} at {low}: {why}");
            return a;
        }
        if (Put("container-t1", A, Orientations.Identity) != A || Put("container-t1", B, Orientations.Identity) != B) throw new InvalidOperationException("SET-UP MISS: the containers are anchored elsewhere");
        _locker = Put("locker", new Int3(7, 1, 2), Orientations.Identity);
        _fridge = Put("refrigeration", new Int3(8, 1, 2), GreySheetTest.Facing(cat.Type("refrigeration")));
        s.DirtyChunks.Clear();
        return TestRows.Ours(s);
    }

    IEnumerable<int> Ticks(int n) => _drive.Wait(n);

    static Bill Of(IEnumerable<KeyValuePair<string, int>> held) => held == null ? new Bill() : new Bill(held);

    /// <summary>What one hold of a craft holds now.</summary>
    static Bill In(Vessel v, Int3 at) => v.Structure.Has(at) ? Of(v.Hold(at) is { } own ? own.Storage.Contents : v.Structure.RecordAt(at).Held) : new Bill();

    static string Differs(Bill has, Bill want)
    {
        var wrong = has.Ids.Union(want.Ids).Where(id => has[id] != want[id]).Select(id => $"{has[id]} {id} of {want[id]}").ToList();
        return wrong.Count == 0 ? null : string.Join(", ", wrong);
    }

    /// <summary>How each hold differs from what it should hold, less what is left out (looked for nowhere else), or null.</summary>
    string Apart(Vessel v, IReadOnlyDictionary<Int3, Bill> want) =>
        want.Select(h => (h.Key, Why: Differs(In(v, h.Key), h.Value))).Where(w => w.Why != null).Select(w => $"the hold at {w.Key}: {w.Why}").FirstOrDefault()
        ?? Differs(v.Cargo(), want.Values.Aggregate(new Bill(), (sum, b) => sum.Add(b)));

    // ---- Saved ------------------------------------------------------------------------------------------------------

    IEnumerable<int> Saved(Action<LibraryEntry> saved)
    {
        _spot = Play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 14f);
        foreach (int x in StandAt(_game, _spot + new Vector3(0f, 0f, 16f))) yield return x;
        Structure s = Plan("Hauler");
        _holds[_locker] = Bill.Of((_bar, Rolled.Next(5, 15)), (_one, 1), (_many, 1)); // (an odd count of the many in each of three holds: made hold by hold with no thought of what the last left over, they would cost a run more)
        _holds[_fridge] = Bill.Of((Food, Rolled.Next(9, 14)));
        Vessel v = Vessel.Spawn(Zone, s, (_spot + Vector3.Up * 1f).ToNumerics(), 0.4f, landed: true);
        foreach (var (at, b) in _holds)
        {
            Bill aged = b.Clone();
            if (aged[Food] > 0) aged.Age(Food, 0.5);
            Bill refused = v.Hold(at) is { } own ? own.Storage.AddAll(aged) : v.Structure.RecordAt(at).Held is StoragePart part ? part.Store.AddAll(aged, part) : aged;
            if (!refused.IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the hold at {at} refused {refused}");
        }
        foreach (int x in Ticks(3)) yield return x;
        LibraryEntry e = Tab.Library.Save(v.Structure, "Hauler", out string why) ?? throw new InvalidOperationException($"SET-UP MISS: not saved: {why}");
        string wrong = _holds.Select(h => Differs(e.Cargo.Where(l => l.At == h.Key).Aggregate(new Bill(), (sum, l) => sum.Add(l.Items)), h.Value)).FirstOrDefault(w => w != null);
        string text = File.ReadAllText(e.File);
        Check(wrong == null && e.Cargo.Count == _holds.Count && !text.Contains(" owner=") && Cargo.All(e.Cargo).SpentOf(Food) == 0,
            $"a blueprint saved from a craft says what each of its {_holds.Count} holds held, where it was, its food fresh and its locker nobody's ({wrong ?? Cargo.All(e.Cargo).ToString()})");
        Check(Apart(v, _holds) == null, $"and the craft it was saved from holds what it held ({Apart(v, _holds) ?? "all of it"})");
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
        saved(e);
    }

    /// <summary>A file from before blueprints said what they held: it loads as it did, and has nothing to come with.</summary>
    void Older(LibraryEntry e)
    {
        string file = Path.Combine(Path.GetDirectoryName(e.File), "older.gbp");
        File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(e.File), " held=\\S+", "").Replace("Hauler", "Older"));
        Tab.Library.Refresh();
        LibraryEntry old = Tab.Library.Yours.FirstOrDefault(o => Path.GetFileName(o.File) == "older.gbp");
        Check(old != null && old.Blocks == e.Blocks && old.Cargo.Count == 0, $"a file from before loads, every block of it, with no cargo ({old?.Blocks} of {e.Blocks} blocks, {old?.Cargo.Count} lots)");
    }

    // ---- The tab ----------------------------------------------------------------------------------------------------

    IEnumerable<int> Show(LibraryEntry e)
    {
        foreach (int x in Play.OpenMenu(MenuTab.Blueprints)) yield return x;
        Tab.Select(e);
        foreach (int x in Ticks(3)) yield return x;
    }

    IEnumerable<int> Switch(LibraryEntry mine, string settings)
    {
        LibraryEntry old = Tab.Library.Yours.First(o => Path.GetFileName(o.File) == "older.gbp");
        foreach (int x in Show(old)) yield return x;
        bool none = _game.Menu.RectOf("bp:stocked") == null && _game.Menu.RectOf("bp:empty") == null;
        foreach (int x in Show(mine)) yield return x;
        bool shown = _game.Menu.RectOf("bp:stocked") != null && _game.Menu.RectOf("bp:empty") != null, empty = !Tab.Stocked(mine);
        foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
        GameSettings kept = GameSettings.Load(settings);
        bool stocked = Tab.Stocked(mine) && kept.StockedSurvival;
        _game.Mode = GameMode.Creative;
        foreach (int x in Show(mine)) yield return x;
        bool creative = Tab.Stocked(mine);
        foreach (int x in _drive.ClickWidget("bp:empty")) yield return x;
        kept = GameSettings.Load(settings);
        bool apart = !kept.Stocked && kept.StockedSurvival;
        foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
        _game.Mode = GameMode.Survival;
        Check(none && shown && empty && stocked && creative && apart,
            $"the tab's STOCKED and EMPTY show for a blueprint with cargo and for none without, EMPTY at first in Survival and STOCKED in Creative, each mode's last choice kept (none {none}, shown {shown}, empty {empty}, kept {stocked}, Creative {creative}, apart {apart})");

        // The bill's two parts, against the bag: what can't be made or isn't unlocked is a line of its own, and what the bag lacks of it.
        Empty();
        Bag.Add(Food, 5);
        Bag.Add(_locked, 2);
        List<BlueprintsSection.BillRow> rows = Tab.CargoRows(mine, new Bill());
        Bill leaves = Whole(Everything).Leaves;
        string wrong = Differs(new Bill(rows.Where(r => !r.Found).ToDictionary(r => r.Item.Id, r => r.Count)), leaves)
            ?? Differs(new Bill(rows.Where(r => r.Found).ToDictionary(r => r.Item.Id, r => r.Count - r.Have)), Bill.Of((Food, Everything[Food] - 5), (_locked, Everything[_locked] - 2)));
        Check(wrong == null, $"its bill's cargo part asks for the materials its cargo is made of, and says how many of what can only be found the bag lacks ({wrong ?? string.Join(", ", rows.Select(r => $"{r.Count} {r.Item.Id}"))})");
        if (DisplayServer.GetName() != "headless" && Arg("shots") is { } dir)
        {
            GetWindow().Size = new Vector2I(1400, 788);
            foreach (var (id, n) in leaves) Bag.Add(id, n * Rolled.Next(1, 5) / 3);
            _game.Pack.Grid.Reconcile();
            foreach (int x in Show(mine)) yield return x;
            foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
            foreach (int x in Ticks(60)) yield return x;
            Directory.CreateDirectory(dir);
            GD.Print($"  (picture: {GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, "tab.png"))})");
        }
        _game.Menu.Close();
        yield return 0;
    }

    // ---- Built ------------------------------------------------------------------------------------------------------

    /// <summary>The bag emptied: each part counts from nothing.</summary>
    void Empty()
    {
        Bag.TryTake(Bag.Contents);
        _game.Pack.Grid.Reconcile();
    }

    /// <summary>What a cargo's materials come to, and what its runs leave over, worked out for the whole of it at once: what no order of building may change.</summary>
    Expansion Whole(Bill cargo)
    {
        var made = new Bill();
        foreach (var (id, n) in cargo) if (id != Food && id != _locked) made.Add(id, n);
        return Items.Graph.Expand(made, BlueprintFactory.PaysIn);
    }

    static Bill Hull(ItemCatalogue items, Structure plan) => BlueprintLibrary.Cost(items, plan);

    Bill _lay = new();

    /// <summary>What lies on the ground in the Sleepers' own bags: what is set down of theirs, never a place's own things, which come with their ground whenever it does.</summary>
    Bill Lying() => Zone.Loot.All.Where(l => l.Kind == LootKind.Bag && l.Claim.Ours).Aggregate(new Bill(), (sum, l) => sum.Add(l.Storage.Contents));

    /// <summary>What has been set down since the part began.</summary>
    Bill Dropped() => Lying().Minus(_lay);

    /// <summary>A blueprint picked in the tab, its toggle pressed one way (none pressed for null), PLACE, and its core set down where the sleeper looks, on ground of its own.</summary>
    IEnumerable<int> Start(LibraryEntry e, bool? stocked, Vector3? on = null)
    {
        _lay = Lying();
        _game.Progress.AllOpen = true;
        float span = MathF.Max(14f, 0.5f * new Vector2(e.Size.X, e.Size.Z).Length() + 2f);
        Vector3 pad = on ?? Play.FlatSpot(_from, 50f + 30f * (_spots % 5), _spots++ * 1.3f, span: span);
        Playthrough.Clearing(Zone, pad, span + 2f);
        const float back = 5.5f; // (within the hand's reach of the pad)
        foreach (int x in StandAt(_game, pad - Vector3.Forward * back)) yield return x;
        foreach (int x in Show(e)) yield return x;
        if (stocked is bool with) foreach (int x in _drive.ClickWidget(with ? "bp:stocked" : "bp:empty")) yield return x;
        foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
        for (int i = 0; i < 300 && !Tool.PlanShown; i++) foreach (int x in _drive.LookAt(pad, 1)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        if (Tool.Underway == null) throw new InvalidOperationException($"SET-UP MISS: {e.Name}'s core didn't go down: \"{Tool.Verdict}\"");
        // Out of its own footprint, as anyone told they are in the way steps.
        Vector3 away = pad - Vector3.Forward * (new Vector2(e.Size.X, e.Size.Z).Length() + 10f);
        foreach (int x in StandAt(_game, away)) yield return x;
    }

    /// <summary>The build gone on with, a block or a lot a tick, till <paramref name="until"/> holds, it is over, or nothing goes on for a second.</summary>
    IEnumerable<int> On(Func<bool> until = null)
    {
        for (int stalls = 0; Tool.Projecting && until?.Invoke() != true && stalls < 60;)
        {
            stalls = Tool.PlaceNext() ? 0 : stalls + 1;
            yield return 0;
        }
    }

    /// <summary>Its hull done: only what the sleeper has unlocked is made from here.</summary>
    IEnumerable<int> ToCargo()
    {
        foreach (int x in On(() => Tool.AtCargo)) yield return x;
        if (!Tool.AtCargo) throw new InvalidOperationException($"SET-UP MISS: the hull never stood whole: {Tool.Remaining.Count} blocks left, \"{Tool.Verdict}\"");
        _game.Progress.AllOpen = false;
    }

    /// <summary>What a build takes, in the bag: the hull's, the cargo's materials, some spare of each, and some of what can only be found.</summary>
    Bill Give(LibraryEntry e, Bill cargo, int food, int locked)
    {
        Empty();
        Bill give = Hull(Items, e.Plan).Clone().Add(Whole(cargo).Leaves);
        foreach (string id in Whole(cargo).Leaves.Ids.ToList()) give.Add(id, 3);
        give.Add(Food, food).Add(_locked, locked);
        if (!Bag.AddAll(give).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the bag hasn't room for {give}");
        _game.Pack.Grid.Reconcile();
        return Bag.Contents;
    }

    /// <summary>What each hold should have with so much of what can only be found left out, the last hold's first.</summary>
    Dictionary<Int3, Bill> Due(int food, int locked)
    {
        var due = _holds.ToDictionary(h => h.Key, h => h.Value.Clone());
        due[_fridge].Add(Food, food - due[_fridge][Food]);
        due[B].Add(_locked, locked - due[B][_locked]);
        return due;
    }

    /// <summary>How the bag and the ground differ from what a build that had <paramref name="before"/> should leave: its hull and its cargo's one bill taken, its leftovers there; or null.</summary>
    string Level(LibraryEntry e, Bill before, Bill cargo, int food, int locked)
    {
        Expansion whole = Whole(cargo);
        return Differs(Bag.Contents.Clone().Add(Dropped()), before.Minus(Hull(Items, e.Plan)).Minus(whole.Leaves).Minus(Bill.Of((Food, food), (_locked, locked))).Add(whole.Byproducts));
    }

    IEnumerable<int> BothWays(LibraryEntry mine)
    {
        Bill cargo = Everything;
        string left = null;
        int over = 0;
        Vessel finished = null;
        void Heard(string what, Color _) { if (what.StartsWith("LEFT OUT")) left = what; }
        void Over(Vessel v) { over++; finished = v; }
        Tool.Said += Heard;
        Tool.Finished += Over;

        Sleeper other = _game.AddSleeper();
        other.Pack.Storage.AddAll(Whole(cargo).Leaves);
        Bill theirs = other.Pack.Storage.Contents;

        Bill before = Give(mine, cargo, 5, 2);
        foreach (int x in Start(mine, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        bool bare = v.Cargo().IsEmpty;
        foreach (int x in On()) yield return x;
        string apart = Apart(v, Due(5, 2)), level = Level(mine, before, cargo, 5, 2);
        Check(bare && over == 1 && finished == v && apart == null, $"built in Survival STOCKED, its cargo goes in last, once its holds stand, each thing in the hold it was saved in ({(bare ? "" : "CARGO BEFORE THE HULL; ")}{over} finished; {apart ?? v.Cargo().ToString()})");
        Check(level == null, $"and what it cost is its hull's bill and its cargo's, no more and no less, what its runs left over in the bag ({level ?? $"left over: {Whole(cargo).Byproducts}"})");
        Check(left != null && left.Contains($"{Everything[Food] - 5}") && left.Contains($"{Everything[_locked] - 2}") && left.Contains(Items.Item(Food).Name),
            $"what can't be made and what isn't unlocked is taken from the bag as far as it is there, and the rest named with how many (\"{left}\"; {Everything[Food] - 5} and {Everything[_locked] - 2} due)");
        Check(Differs(other.Pack.Storage.Contents, theirs) == null && v.OwnerOf(_locker) == _game.Local.Id, $"another sleeper's bag pays for none of it, and its locker is its builder's ({Differs(other.Pack.Storage.Contents, theirs) ?? "all there"}; owner {v.OwnerOf(_locker):x})");

        // Over: the toggle for the next one, and the button held on, change nothing of it.
        Bill bag = Bag.Contents;
        foreach (int x in Show(mine)) yield return x;
        foreach (int x in _drive.ClickWidget("bp:empty")) yield return x;
        foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
        _game.Menu.Close();
        foreach (int x in On()) yield return x;
        Check(Apart(v, Due(5, 2)) == null && Differs(Bag.Contents, bag) == null && over == 1, $"the toggle turned for the next one changes nothing of one that is finished ({Apart(v, Due(5, 2)) ?? Differs(Bag.Contents, bag) ?? "the same"})");

        // Saved again, it says what it holds now.
        LibraryEntry again = Tab.Library.Save(v.Structure, "Again", out _);
        Check(Differs(Cargo.All(again.Cargo), v.Cargo()) == null && Apart(v, Due(5, 2)) == null, $"a craft built from a blueprint and saved again says what it holds, once ({Differs(Cargo.All(again.Cargo), v.Cargo()) ?? "the same"})");
        Zone.Remove(v);

        before = Give(mine, cargo, 5, 2);
        foreach (int x in Start(mine, false)) yield return x;
        v = Tool.Underway;
        foreach (int x in On()) yield return x;
        level = Differs(Bag.Contents.Clone().Add(Dropped()), before.Minus(Hull(Items, mine.Plan)));
        Check(over == 2 && v.Cargo().IsEmpty && level == null, $"built EMPTY it holds nothing and costs its hull alone ({over} finished; {v.Cargo()}; {level ?? "level"})");
        Zone.Remove(v);
        Tool.Said -= Heard;
        Tool.Finished -= Over;
        foreach (int x in Ticks(5)) yield return x;
    }

    IEnumerable<int> Creative(LibraryEntry mine)
    {
        Empty();
        Bag.Add("stone", 7);
        foreach (bool stocked in new[] { true, false })
        {
            _game.Mode = GameMode.Creative;
            Vessel v = null;
            string why = "never placed";
            for (int attempt = 0; attempt < 5 && v == null; attempt++)
            {
                Vector3 pad = Play.FlatSpot(_game.Start, 60f + 40f * attempt, _spots++ * 1.3f, 0.5f + attempt * 0.5f, span: 14f);
                foreach (int x in StandAt(_game, pad - Vector3.Forward * 14f)) yield return x;
                _game.Survivor.Yaw = _game.Survivor.Pitch = 0f;
                foreach (int x in Ticks(20)) yield return x;
                foreach (int x in Show(mine)) yield return x;
                foreach (int x in _drive.ClickWidget(stocked ? "bp:stocked" : "bp:empty")) yield return x;
                foreach (int x in _drive.ClickWidget("bp:place")) yield return x;
                WholePlacement job = Tool.Placing;
                for (int t = 0; t < 900 && job is { Done: false }; t++) yield return 0;
                (v, why) = (job?.Vessel, job?.Why);
                if (_game.Menu.IsOpen) _game.Menu.Close();
            }
            if (v == null) throw new InvalidOperationException($"SET-UP MISS: not placed: {why}");
            foreach (int x in Ticks(5)) yield return x;
            string apart = stocked ? Apart(v, _holds) : v.Cargo().IsEmpty ? null : v.Cargo().ToString();
            Check(apart == null && Bag.Contents.Equals(Bill.Of(("stone", 7))), $"placed in Creative {(stocked ? "STOCKED, each hold has all it was saved with, once" : "EMPTY, it holds nothing")}, and the bag is as it was ({apart ?? "right"}; {Bag.Contents})");
            Zone.Remove(v);
            foreach (int x in Ticks(5)) yield return x;
        }
        _game.Mode = GameMode.Survival;
    }

    /// <summary>Let go of and gone on with, a container that has some of it taken down in between: that comes back as a container's things do, and none of it is made again.</summary>
    IEnumerable<int> Stopped(LibraryEntry mine)
    {
        Bill cargo = Everything, before = Give(mine, cargo, 5, 2);
        foreach (int x in Start(mine, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in On(() => Tool.Remaining.Count <= 12 && Tool.Remaining.Count > 0)) yield return x;
        foreach (int x in Ticks(30)) yield return x;
        foreach (int x in ToCargo()) yield return x;
        foreach (int x in On(() => !In(v, B).IsEmpty)) yield return x;
        int left = Tool.Loading?.Left ?? 0;
        Bill was = In(v, B);
        foreach (int x in Ticks(30)) yield return x;
        Tool.Remove(v, B);
        foreach (int x in Ticks(5)) yield return x;
        bool gone = !v.Structure.Has(B) && left > 0 && !was.IsEmpty;
        foreach (int x in On()) yield return x;
        // Everything there is: what was in the container taken down lies on the ground or in a hold, whichever; nothing twice.
        Expansion whole = Whole(cargo);
        Bill should = before.Minus(Hull(Items, mine.Plan)).Minus(whole.Leaves).Minus(Bill.Of((Food, 5), (_locked, 2))).Add(whole.Byproducts).Add(Due(5, 2).Values.Aggregate(new Bill(), (sum, b) => sum.Add(b)));
        should.Add(BuildingBridge.ItemsOf(Items, mine.Plan, mine.Plan.Get(B))); // (the container itself, given back as it came down)
        string level = Differs(Bag.Contents.Clone().Add(Dropped()).Add(v.Cargo()), should);
        Check(gone && !Tool.Projecting && !v.Structure.Has(B) && v.Structure.Count == mine.Plan.Count - mine.Plan.CellsOf(B, mine.Plan.Get(B)).Count() && level == null,
            $"stopped halfway through its cargo, a container taken down with {was} in it, and gone on with: the container stays down, its cargo goes in another, and nothing is free, doubled or lost ({left} still to make as it stopped; {v.Structure.Count} of {mine.Plan.Count} blocks; {level ?? "every item level"})");
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>Halfway through its cargo the ledger is written to the disk, the craft and the tool's build gone; both are read back from there, and it is gone on with.</summary>
    IEnumerable<int> OnDisk(LibraryEntry mine)
    {
        Bill cargo = Everything, before = Give(mine, cargo, 5, 2);
        foreach (int x in Start(mine, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        int all = Tool.Loading.Left;
        foreach (int x in On(() => Tool.Loading.Left <= all / 2)) yield return x;
        if (!Tool.Projecting) throw new InvalidOperationException("SET-UP MISS: it was over before it could be stopped halfway");
        int left = Tool.Loading.Left;
        Bill aboard = v.Cargo();
        string folder = Path.Combine(OS.GetUserDataDir(), "blueprint-cargo-ledger"), id = Seeds.Record(v.Id);
        var ledger = new ZoneLedger(folder);
        ledger.Snapshot(_game.Worlds.Holders().Where(h => h.Id == id).Select(h => h with { Place = WorldManager.PlacingOf(v, Zone) }).ToList());
        if (!ledger.Drain()) throw new InvalidOperationException($"SET-UP MISS: the ledger wrote nothing: {ledger.Trouble}");
        Tool.StopProjecting();
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;

        var read = new ZoneLedger(folder, fresh: false);
        var kept = read.KeptIn(_game.Worlds.WorldKeyOf(Zone)).Single(k => k.Id == id);
        v = WorldManager.PutBack(Zone, kept.Id, kept.Place, kept.Items, kept.Build) ?? throw new InvalidOperationException("SET-UP MISS: the craft didn't come back");
        foreach (int x in Ticks(5)) yield return x;
        string back = Differs(v.Cargo(), aboard);
        Tool.GoOn(v);
        int now = Tool.Loading?.Left ?? 0;
        foreach (int x in On()) yield return x;
        string apart = Apart(v, Due(5, 2)), level = Level(mine, before, cargo, 5, 2);
        Check(kept.Build != null && back == null && now == left && !Tool.Projecting && apart == null && level == null,
            $"written to the disk halfway, read back and gone on with, what is left to make is as it was, and nothing is free, doubled or lost ({now} of {left} to make; {back ?? apart ?? level ?? "every item level"})");
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>
    /// A bag its runs' leftovers have no room in: they are set down beside the sleeper, none lost. STAGING: what a run takes always leaves
    /// more room than it fills, so the bag is full and the materials lie past its room, as food turned in it does.
    /// </summary>
    IEnumerable<int> FullBag()
    {
        Structure s = Plan("Spiller");
        s.SetRecord(A, s.RecordAt(A) with { Held = Cargo.Counts(Bill.Of((_many, 2 * Items.Item(_many).Recipe.Count + 1))) });
        LibraryEntry e = Tab.Library.Save(s, "Spiller", out _);
        Bill cargo = Cargo.All(e.Cargo);
        Expansion whole = Whole(cargo);
        Give(e, cargo, 0, 0);
        foreach (int x in Start(e, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        Empty();
        ItemDef fine = Items.Items.Where(i => !cargo.Ids.Contains(i.Id) && !whole.Leaves.Ids.Contains(i.Id) && !whole.Byproducts.Ids.Contains(i.Id) && !i.Spoils && !i.IsBlock).OrderBy(i => i.VolumeSu).ThenBy(i => i.Id, StringComparer.Ordinal).First();
        Bag.Add(fine.Id, Bag.RoomFor(fine.Id));
        var past = new StoragePart(Items, 0, (1, 0, 0));
        Bag.Put(past, whole.Leaves.Clone());
        if (whole.Byproducts.IsEmpty || whole.Byproducts.Ids.Any(id => Bag.RoomFor(id) > 0)) throw new InvalidOperationException($"SET-UP MISS: the bag has room for {whole.Byproducts}");
        Bill before = Bag.Contents;
        foreach (int x in On()) yield return x;
        Bill dropped = Dropped();
        string level = Differs(Bag.Contents.Clone().Add(dropped), before.Minus(whole.Leaves).Add(whole.Byproducts)) ?? Differs(dropped, whole.Byproducts) ?? Differs(v.Cargo(), cargo);
        Check(!Tool.Projecting && level == null, $"with a full bag, what its runs leave over is set down beside you, none of it lost ({whole.Byproducts} left over, {dropped} on the ground; {level ?? "level"})");
        Bag.TakeOut(past);
        Empty();
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>
    /// One of the game's own blueprints, drawn from those a bag can pay for, pressed STOCKED in Survival: the bag pays the bill the tab shows for its
    /// hull and its cargo, and its holds have the stores worked out for it.
    /// </summary>
    IEnumerable<int> Starter()
    {
        Empty();
        _game.Progress.AllOpen = true;
        (LibraryEntry Entry, Bill Hull, Bill Cargo, Bill Give) Bills(LibraryEntry e)
        {
            Bill hull = Hull(Items, e.Plan), cargo = new Bill(Tab.CargoRows(e, hull).ToDictionary(r => r.Item.Id, r => r.Count)), give = hull.Clone().Add(cargo);
            foreach (string id in give.Ids.ToList()) give.Add(id, 2);
            return (e, hull, cargo, give);
        }
        var payable = Tab.Library.Starters.Where(e => e.Cargo.Count > 0).Select(Bills).Where(b => Items.VolumeOf(b.Give) <= Bag.FreeSu).ToList();
        if (payable.Count == 0) throw new InvalidOperationException("SET-UP MISS: a bag pays for none of the game's own blueprints");
        var (e, hull, shown, give) = Pick(payable);
        if (!Bag.AddAll(give).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the bag hasn't room for {give}");
        _game.Pack.Grid.Reconcile();
        Bill before = Bag.Contents, due = Stores.For(e.Plan, Data, Zone.Physics.Zone.Strength).Items;
        GD.Print($"  (drawn: the {e.Name}, one of {string.Join(", ", payable.Select(b => b.Entry.Name))}; its stores {due})");
        foreach (int x in Start(e, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in On()) yield return x;
        // What its recipes' whole runs leave over: of what is made of materials, never of a material itself.
        Bill over = Items.Graph.Expand(due, BlueprintFactory.PaysIn).Byproducts;
        string level = Differs(Bag.Contents.Clone().Add(Dropped()), before.Minus(hull).Minus(shown).Add(over));
        // It runs as it is built: what its generators have lit from its holds since is gone from them, to the item.
        int lit = v.Power.FuelTaken;
        string Stock(Bill has)
        {
            Bill gone = due.Minus(has);
            bool burnt = has.Minus(due).IsEmpty && gone.Total == lit && gone.Ids.All(id => Items.Item(id).FuelUnits > 0);
            return burnt ? null : $"{Differs(has, due) ?? "all of it there"}, its generators having lit {lit}";
        }
        string stores = Stock(v.Storage.Contents) ?? Stock(v.Cargo());
        Check(!Tool.Projecting && v.Structure.Count == e.Plan.Count && !due.IsEmpty && level == null && stores == null,
            $"one of the game's own blueprints built in Survival STOCKED: the bag pays the bill the tab shows, its hull's and its cargo's, and its holds have the stores it should come with ({e.Name}, {v.Structure.Count} of {e.Plan.Count} blocks{(Tool.Projecting ? $", NOT OVER: \"{Tool.Verdict}\"" : "")}; {level ?? $"paid {hull.Total} for its hull and {shown} for its cargo"}; {stores ?? $"holds {due}{(lit > 0 ? $", less the {lit} its generators lit" : "")}"})");
        if (Tool.Projecting) Tool.StopProjecting();
        Empty();
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>The Skiff built with cargo the bag runs short of: it waits and says so; it is boarded, powered and flown meanwhile; and turned EMPTY it is finished with what went in.</summary>
    IEnumerable<int> Short()
    {
        string settle = null;
        Structure s = TestRows.Ours(_drive.Harness.Skiff(Data));
        Int3 hold = s.Devices().Where(d => s.TypeOf(d.block).Function == "container").Select(d => d.pos).First();
        string fuel = Data.Power.Fuels[^1].Id;
        Bill cargo = Bill.Of((_bar, 40), (_many, 9));
        s.SetRecord(hold, s.RecordAt(hold) with { Held = Cargo.Counts(cargo) });
        LibraryEntry e = Tab.Library.Save(s, "Short Skiff", out _);
        Empty();
        Bill hull = Hull(Items, e.Plan);
        Bill refused = Bag.AddAll(hull);
        if (!refused.IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the bag hasn't room for the Skiff: {refused}");
        Bag.Add(_bar, 15);
        _game.Pack.Grid.Reconcile();
        Bill before = Bag.Contents;
        foreach (int x in Start(e, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        void Heard(string what, Color _) => settle = what.StartsWith("CARGO") ? what : settle;
        Tool.Said += Heard;
        foreach (int x in On()) yield return x;
        Tool.Said -= Heard;
        // (What of the many the fifteen bars themselves could have made, none may have gone for: the bars are cargo first.)
        Bill aboard = v.Cargo();
        int still = Tool.Loading?.Left ?? 0;
        Check(Tool.AtCargo && !aboard.IsEmpty && aboard[_bar] <= 15 && still == cargo.Total - aboard.Total && settle != null && settle.Contains("BAG") && settle.Contains(BuildTool.EmptyLabel),
            $"short of materials it waits, what it could pay for in its hold, and says what the bag lacks and the way out (\"{settle}\"; aboard {aboard}; {still} of {cargo.Total - aboard.Total} still to make)");

        // Used meanwhile, its build still waiting.
        v.Storage.Add(fuel, 60);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in Ticks(30)) yield return x;
        Harness.Lift(v, new Int3(0, 1, 5), Zone.Physics.Zone.Strength);
        foreach (int x in _drive.Harness.Board(v)) yield return x;
        bool sat = _game.Survivor.Seated == v;
        N.Vector3 from = v.Body.WorldPosition;
        _drive.Controls.Hold(Key.Space);
        float up = 0f;
        for (int t = 0; t < 60 * 20 && up < 12f; t++) { up = v.Body.WorldPosition.Y - from.Y; yield return 0; }
        _drive.Controls.Hold(Key.Space, false);
        bool waits = Tool.AtCargo;
        for (int t = 0; t < 60 * 20 && v.Body.WorldPosition.Y - from.Y > 4f; t++) yield return 0;
        Check(sat && v.Powered && up >= 12f && waits, $"and while it waits it is boarded, powered and flown ({(sat ? "seated" : "NOT SEATED")}, {(v.Powered ? "powered" : "NO POWER")}, {up:F1} m up, {(waits ? "still waiting" : "no longer waiting")})");

        int over = 0;
        void Over(Vessel _) => over++;
        Tool.Finished += Over;
        Bill bag = Bag.Contents, held = v.Cargo();
        held.Add(fuel, -held[fuel]);
        foreach (int x in Play.OpenMenu(MenuTab.Blueprints)) yield return x;
        foreach (int x in Ticks(3)) yield return x;
        bool way = Tab.Picked == v && v.Build.Stocked; // (what is in hand is picked as the tab opens)
        foreach (int x in _drive.ClickWidget("bp:empty")) yield return x;
        _game.Menu.Close();
        foreach (int x in Ticks(5)) yield return x;
        Tool.Finished -= Over;
        Bill now = v.Cargo();
        now.Add(fuel, -now[fuel]);
        string changed = Differs(Bag.Contents, bag) ?? Differs(now, held);
        string level = Differs(Bag.Contents.Clone().Add(Dropped()).Add(Whole(held).Leaves), before.Minus(hull).Add(Whole(held).Byproducts));
        Check(way && over == 1 && !Tool.Projecting && changed == null && level == null, $"turned EMPTY it is over like any finished one, what went in still in it, nothing given back or charged ({over} finished; {changed ?? level ?? "level"})");
        if (_game.Survivor.Seated != null) foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in Ticks(30)) yield return x;
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>On another star's world (the start's own system is only parked when they leave it, another's is put away), left halfway through its cargo for the start's star and come back to: it goes on where it was.</summary>
    IEnumerable<int> Folded(LibraryEntry mine)
    {
        Empty();
        Vessel ship = null;
        int start = _game.Spaceflight.StarHere;
        foreach (int x in _drive.Harness.Ship(s => ship = s)) yield return x;
        var (star, body) = _game.Spaceflight.Stars.Galaxy.Neighbours(start, (float)ship.Power.JumpReach(Spaceflight.FoldDrive))
            .SelectMany(s => _game.Worlds.Profile.System(s).Bodies.Where(b => b.Kind is OrbiterKind.Planet or OrbiterKind.Moon && b.Spec is { HighGravity: false } spec && spec.GravityScale <= _game.Place.Body.Spec.GravityScale * 1.05f).Select(b => (s, b)))
            .OrderBy(w => w.b.Spec.Airless).ThenBy(_ => Rolled.Next()).FirstOrDefault();
        if (body == null) throw new InvalidOperationException("SET-UP MISS: no star in reach has a world to land on");
        _game.FreePower = true;
        foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
        foreach (int x in _drive.Harness.Arrive(_game.Spaceflight.SystemHere.Bodies.First(b => b.Anchor == body.Anchor))) yield return x;
        Quiet(_game);
        _from = _game.Survivor.WorldFeet;

        Bill cargo = Everything, before = Give(mine, cargo, 5, 2);
        foreach (int x in Start(mine, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        int all = Tool.Loading.Left;
        foreach (int x in On(() => Tool.Loading.Left <= all / 2)) yield return x;
        int left = Tool.Loading?.Left ?? 0;
        ulong id = v.Id;
        Bill aboard = v.Cargo(), bag = Bag.Contents;
        WorldKey there = _drive.Harness.Here();
        AirCells.Give(_game);
        Bill air = Bag.Contents.Minus(bag);
        foreach (int x in _drive.Harness.FoldTo(start)) yield return x;
        // Away from it, nothing of it goes on, whatever is held.
        bool idle = !Tool.PlaceNext() && !Tool.Projecting && v.Build.Loading.Left == left;
        foreach (int x in _drive.Harness.Travel(there)) yield return x;
        Vessel back = Zone.Vessels.Find(o => o.Id == id);
        if (back == null) throw new InvalidOperationException("SET-UP MISS: the craft isn't in the world come back to");
        string same = Differs(back.Cargo(), aboard) ?? (back.Build?.Loading.Left == left ? null : $"{back.Build?.Loading.Left} left to make");
        if (back.Build != null) foreach (int x in GoOn(back)) yield return x;
        foreach (int x in On()) yield return x;
        string apart = Apart(back, Due(5, 2));
        Expansion whole = Whole(cargo);
        Bill due = before.Minus(Hull(Items, mine.Plan)).Minus(whole.Leaves).Minus(Bill.Of((Food, 5), (_locked, 2))).Add(whole.Byproducts);
        // (The breath of the way there and back is the bag's own: only what the build takes and gives is counted.)
        var counted = before.Ids.Union(whole.Byproducts.Ids).Except(air.Ids).ToHashSet();
        Bill Only(Bill b) => new(b.Where(kv => counted.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
        string level = Differs(Only(Bag.Contents), Only(due));
        Check(left > 0 && !ReferenceEquals(back, v) && idle && same == null && !Tool.Projecting && apart == null && level == null,
            $"left halfway for another star and come back to, it goes on where it was, and nothing is free, doubled or lost ({left} to make as it was left; {(ReferenceEquals(back, v) ? "NEVER PUT AWAY; " : "")}{(idle ? "" : "WENT ON WHILE AWAY; ")}{same ?? apart ?? level ?? "every item level"})");
    }
}
