using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using DiegeticUi.Theme;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using PlanetSurface;
using PhysicsSandbox.Bridges;
using Slice.Construction;
using Slice.Places;
using Slice.Game;
using Slice.Orbit;
using Slice.Player;
using Slice.Ui;
using Slice.Vessels;
using Slice.Worlds;
using N = System.Numerics;
using Paint = GalHack.Structures.Paint;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>The parts of <see cref="HalfBuiltTest"/>, on this test's craft and its counts.</summary>
public partial class BlueprintCargoTest
{
    const string Plates = "iron-plated";

    /// <summary>What a tool says while something runs.</summary>
    static IEnumerable<int> Hearing(BuildTool tool, List<string> said, IEnumerable<int> run)
    {
        void Heard(string what, Color _) => said.Add(what);
        tool.Said += Heard;
        foreach (int x in run) yield return x;
        tool.Said -= Heard;
    }

    /// <summary>As <see cref="On"/>, by any sleeper's tool.</summary>
    static IEnumerable<int> Going(BuildTool tool, Func<bool> until = null)
    {
        for (int stalls = 0; tool.Projecting && until?.Invoke() != true && stalls < 60;)
        {
            stalls = tool.PlaceNext() ? 0 : stalls + 1;
            yield return 0;
        }
    }

    /// <summary>The right button, as a player presses it.</summary>
    IEnumerable<int> PutDown()
    {
        _drive.Controls.SecondaryPressed = true;
        foreach (int x in Ticks(2)) yield return x;
    }

    /// <summary>A half-built craft picked in the tab's BUILDING rows.</summary>
    IEnumerable<int> PickBuild(Vessel v)
    {
        foreach (int x in Play.OpenMenu(MenuTab.Blueprints)) yield return x;
        foreach (int x in _drive.ClickWidget($"bp:build:{v.Id}")) yield return x;
        foreach (int x in Ticks(3)) yield return x;
    }

    /// <summary>It is gone on with as a player does: its row in the tab, then GO ON.</summary>
    IEnumerable<int> GoOn(Vessel v)
    {
        foreach (int x in PickBuild(v)) yield return x;
        foreach (int x in _drive.ClickWidget("bp:goon")) yield return x;
        foreach (int x in Ticks(2)) yield return x;
    }

    void Add(Bill bill)
    {
        if (!Bag.AddAll(bill).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the bag hasn't room for {bill}");
        _game.Pack.Grid.Reconcile();
    }

    /// <summary>The craft to be built half: the test's own, in two paints, with two deco pieces on its deck and what each hold held.</summary>
    LibraryEntry Halfway(string name, Bill inEach = null)
    {
        Structure s = Plan(name);
        ushort red = s.Palette.Intern(Paint.Solid((uint)Rolled.Next(1, 0xffffff)), "first"), blue = s.Palette.Intern(Paint.Solid((uint)Rolled.Next(1, 0xffffff)), "second");
        foreach (var (at, b) in s.Blocks().Where(b => s.TypeOf(b.block).Id == Plates).ToList())
            if ((at.X + at.Z) % 3 is > 0 and var coat)
            {
                Block painted = b;
                painted.Paint = FacePaint.All(at.X < 5 && coat != 1 ? red : blue); // (the first paint only far from the core, so it isn't on yet when the craft is written half built, and its slot then means another)
                s.Set(at, painted);
            }
        var pieces = Decor.Shared.Catalogue.Pieces.Where(p => p.Mount == DecoMount.Floor && p.Cells == (1, 1, 1)).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        foreach (Int3 at in new[] { new Int3(0, 1, 3), new Int3(3, 1, 3) }) s.Decos.Add(new DecoRecord { Piece = Pick(pieces).Id, At = at, Turns = Rolled.Next(4), Paint = FacePaint.All(blue) });
        foreach (var (at, held) in _holds) s.SetRecord(at, s.RecordAt(at) with { Held = Cargo.Counts(inEach ?? held) });
        s.DirtyChunks.Clear();
        return Tab.Library.Save(s, name, out string why) ?? throw new InvalidOperationException($"SET-UP MISS: {name} isn't saved: {why}");
    }

    /// <summary>How a craft differs from its plan in blocks, their paint and its deco pieces, or null; but for some cells.</summary>
    static string Unlike(Vessel v, Structure plan, params Int3[] but)
    {
        Structure s = v.Structure;
        string Coat(Structure of, FacePaint paint) => string.Join(",", Dirs.All.Select(d => paint[d] == 0 ? "-" : of.Palette[paint[d]].ToString()));
        string Deco(Structure of, DecoRecord d) => $"{d.Piece} at {d.At} {d.On} {d.Turns} {Coat(of, d.Paint)}";
        foreach (var (at, b) in plan.Blocks().Where(b => !but.Contains(b.pos)))
            if (!s.TryGet(at, out Block is_) || is_.Type != b.Type || is_.Rot != b.Rot) return $"{plan.TypeOf(b).Id} at {at}: {(s.Has(at) ? s.TypeOf(s.Get(at)).Id : "nothing")}";
            else if (Coat(s, is_.Paint) != Coat(plan, b.Paint)) return $"the paint at {at}";
        string has = string.Join("; ", s.Decos.Select(d => Deco(s, d)).OrderBy(d => d, StringComparer.Ordinal)), want = string.Join("; ", plan.Decos.Select(d => Deco(plan, d)).OrderBy(d => d, StringComparer.Ordinal));
        return has == want ? null : $"deco {has} where {want}";
    }

    /// <summary>
    /// Everything there is, by the item: the bag, the ground, a craft's holds and its blocks. Against all that was given, less the cargo's materials, with what
    /// they made; or null if it is level.
    /// </summary>
    string Even(Vessel v, Bill given, Bill cargo)
    {
        Bill has = Bag.Contents.Clone().Add(Dropped()).Add(v.Cargo()).Add(BuildingBridge.ItemsOf(Items, v.Structure));
        Expansion whole = Whole(cargo);
        Bill want = given.Clone().Minus(whole.Leaves).Add(whole.Byproducts);
        foreach (var (id, n) in cargo) if (id != Food && id != _locked) want.Add(id, n);
        return Differs(has, want);
    }

    // ---- Short of blocks, then of materials -------------------------------------------------------------------------

    IEnumerable<int> PutDownShort()
    {
        LibraryEntry e = Halfway("Halfway");
        Bill cargo = Everything, hull = Hull(Items, e.Plan), whole = Whole(cargo).Leaves.Clone();
        string plate = Items.BlockItem(Plates).Id, deco = DecoCatalogue.UniversalItem;
        const int lacks = 6;
        Empty();
        Bill first = hull.Minus(Bill.Of((plate, lacks), (deco, 1))).Add(Food, 5).Add(_locked, 2);
        Add(first);
        Bill given = Bag.Contents;
        foreach (int x in Start(e, true)) yield return x;
        Vessel v = Tool.Underway;
        var said = new List<string>();
        foreach (int x in Hearing(Tool, said, On())) yield return x;
        _game.Progress.AllOpen = false;
        bool waits = Tool.Projecting && Tool.Remaining.Count >= lacks && said.Any(w => w.StartsWith(Items.Item(plate).Name) && w.Contains("BAG 0"));
        foreach (int x in Hearing(Tool, said, PutDown())) yield return x;
        bool down = !Tool.Projecting && v.Build is { Whole: false } && said.Any(w => w.StartsWith("BLUEPRINT PUT DOWN"));

        // The hands are the sleeper's own again: they dig.
        foreach (int x in ToolInHand(Play, byDrag: false)) yield return x;
        var store = Zone.Planet.Terrain.Store;
        int dug = store.RemovedCount;
        Vector3 before = _game.Survivor.WorldFeet;
        // (2 m off whichever way the ground is most nearly level with them: one way may be a drop, out of the tool's reach)
        Vector3 ground = Enumerable.Range(0, 8).Select(i => before + Vector3.Back.Rotated(Vector3.Up, i * MathF.Tau / 8f) * 2f).Select(p => Zone.Grounds.NaturalAt(p.X, p.Z)).MinBy(g => MathF.Abs(g.Y - before.Y));
        foreach (int x in _drive.HoldPrimary(ground, 900, () => store.RemovedCount > dug)) yield return x;
        foreach (int x in Ticks(30)) yield return x;
        dug = store.RemovedCount - dug;
        Check(waits && down && dug > 0, $"short of blocks with its hull unfinished it says what the bag lacks, and the right button puts it down: it stays its craft's, and the hands are free to dig ({(waits ? "waited" : $"NEVER WAITED: {string.Join(" / ", said)}")}, {(down ? "put down" : "NOT PUT DOWN")}, {dug} cells dug)");
        given = Bag.Contents.Clone().Add(Dropped()).Add(BuildingBridge.ItemsOf(Items, v.Structure)); // (with what the digging gave)

        // Meanwhile: a block of it taken off, a missing one set by hand, and another's block set where one of its own goes.
        Structure s = v.Structure;
        Int3 off = e.Plan.Blocks().Select(b => b.pos).Where(p => p.Y == 0 && p.X == 8 && s.Has(p) && !e.Plan.Has(p + Dir.PosY.Vec())).DefaultIfEmpty(new Int3(8, 0, 1)).First();
        var free = v.Build.Missing(s).Where(b => e.Plan.TypeOf(b.Block).Id == Plates && Building.Check(s, b.Cell, b.Block) == PlaceError.None).ToList();
        if (free.Count < 2 || !s.Has(off)) throw new InvalidOperationException($"SET-UP MISS: {free.Count} missing plates can go on by hand, and {off} {(s.Has(off) ? "stands" : "is missing")}");
        Vector3 was = v.Body.WorldPosition.ToGodot();
        Tool.Remove(v, off);
        BlockType theirs = Data.Catalogue.Type("hardened-plated");
        Add(Bill.Of((plate, 1)));
        Bag.Remove(plate, 1);
        string why = Tool.Restore(v, free[0].Cell, v.Build.On(s, free[0].Block), 1e6f) ?? Tool.Restore(v, free[1].Cell, Building.Make(s, theirs), 1e6f);
        if (why != null) throw new InvalidOperationException($"SET-UP MISS: a block set by hand: {why}");
        given.Add(plate, 1).Add(BuildingBridge.ItemsOf(Items, s, s.Get(free[1].Cell)));
        foreach (int x in Ticks(60)) yield return x;
        // (On rough ground it may come to stand higher or lower on the blocks it has now; never aside, and never let go of.)
        Vector3 now = v.Body.WorldPosition.ToGodot(), moved = (now - was) * 1000f, adrift = (now - v.Build.StoodAt) * 1000f;
        Check(new Vector2(moved.X, moved.Z).Length() < 0.5f && adrift.Length() < 0.5f && v.Controller is { Frozen: true },
            $"put down and changed by hand, the half-built craft is held where it stood ({moved.Y:F1} mm up, {new Vector2(moved.X, moved.Z).Length():F1} mm aside, {adrift.Length():F1} mm off where it was last stood{(v.Controller is { Frozen: true } ? "" : ", NOT HELD")})");

        // The tab: what is left of it, apart from another of the same.
        foreach (int x in PickBuild(v)) yield return x;
        Bill owed = new(Tab.Owed(v).Hull.ToDictionary(r => r.Item.Id, r => r.Count));
        Bill stands = BuildingBridge.ItemsOf(Items, s).Minus(BuildingBridge.ItemsOf(Items, s, s.Get(free[1].Cell)));
        string bill = Differs(owed, hull.Minus(stands).Minus(Bill.Of((plate, 1))));
        bool on = _game.Menu.RectOf("bp:goon") != null && _game.Menu.RectOf("bp:end") != null && _game.Menu.RectOf("bp:place") == null;
        Tab.Select(e);
        foreach (int x in Ticks(3)) yield return x;
        bool other = _game.Menu.RectOf("bp:place") != null && _game.Menu.RectOf("bp:goon") == null;
        foreach (int x in _drive.ClickWidget("bp:empty")) yield return x;
        bool kept = v.Build.Stocked && !Tab.Stocked(e);
        foreach (int x in _drive.ClickWidget("bp:stocked")) yield return x;
        Check(bill == null && on && other && kept, $"BUILDING lists it with what is left to pay, GO ON and END; its blueprint's own row still starts another, and the toggle there leaves it be ({bill ?? $"{owed}"}; {(on ? "" : "NO GO ON; ")}{(other ? "" : "NO PLACE; ")}{(kept ? "" : "ITS TOGGLE TURNED")})");

        // Gone on with to its last deco piece, which it is short of; the block under the first taken off then.
        Add(Bill.Of((plate, lacks + 2)));
        given.Add(plate, lacks + 2);
        foreach (int x in GoOn(v)) yield return x;
        bool hand = Tool.Projecting && Tool.Underway == v && !_game.Menu.IsOpen;
        foreach (int x in On()) yield return x;
        bool last = !Tool.AtCargo && Tool.Remaining.Count == 0 && s.Decos.Count == 1;
        foreach (int x in Ticks(10)) yield return x;
        foreach (int x in PutDown()) yield return x;
        Tool.Remove(v, s.Decos.Select(d => d.At - d.On.Vec()).FirstOrDefault());
        bool bare = s.Decos.Count == 0;
        Add(Bill.Of((deco, 1)));
        given.Add(deco, 1);
        foreach (int x in GoOn(v)) yield return x;
        foreach (int x in On(() => Tool.AtCargo)) yield return x;
        foreach (int x in Ticks(10)) yield return x;
        string unlike = Unlike(v, e.Plan, free[1].Cell), even = Differs(Bag.Contents.Clone().Add(Dropped()).Add(v.Cargo()).Add(BuildingBridge.ItemsOf(Items, s)), given);
        Check(hand && last && bare && Tool.AtCargo && unlike == null && s.TypeOf(s.Get(free[1].Cell)) == theirs && even == null,
            $"gone on with, what was taken off is built again, what was set by hand isn't, another's block stays, and nothing is paid twice or lost ({(hand ? "" : "GO ON DIDN'T; ")}{(last ? "" : "NOT DOWN TO ITS LAST PIECE; ")}{(bare ? "" : "ITS PIECE NOT TAKEN; ")}{unlike ?? "as its plan"}; {even ?? "every item level"})");

        // Short of the cargo's bars too, put down again; its hull has stood whole: what is taken off it now is a change of its owner's.
        foreach (int x in On(() => !Tool.PlaceNext())) yield return x;
        Add(whole.Minus(Bill.Of((_bar, whole[_bar] / 2 + 1))));
        given.Add(whole.Minus(Bill.Of((_bar, whole[_bar] / 2 + 1))));
        foreach (int x in Hearing(Tool, said = new(), On())) yield return x;
        bool shortOf = Tool.AtCargo && said.Any(w => w.StartsWith("CARGO") && w.Contains("BAG"));
        foreach (int x in PutDown()) yield return x;
        int left = v.Build?.Loading.Left ?? 0;
        var wall = new Int3(8, 2, 3);
        Tool.Remove(v, wall);
        Tool.Remove(v, B);
        Bill aboard = v.Storage.Contents;
        string took = aboard.Ids.FirstOrDefault() ?? throw new InvalidOperationException("SET-UP MISS: nothing aboard to take out");
        v.Storage.Remove(took, 1);
        Add(Bill.Of((took, 1)));
        Add(Bill.Of((_bar, whole[_bar] / 2 + 4)));
        given.Add(_bar, whole[_bar] / 2 + 4);
        foreach (int x in GoOn(v)) yield return x;
        foreach (int x in Hearing(Tool, said = new(), On())) yield return x;
        even = Even(v, given, cargo);
        Check(shortOf && left > 0 && !Tool.Projecting && !s.Has(wall) && !s.Has(B) && even == null,
            $"short of its cargo's materials it is put down and gone on with again: a wall and a container taken off since stay off, that container's cargo goes in another, and nothing is made or paid twice, or lost ({left} still to make as it was put down; {(shortOf ? "" : "NEVER WAITED; ")}{(Tool.Projecting ? $"NOT OVER: {Tool.Verdict} {said.LastOrDefault()}; " : "")}{(s.Has(wall) ? "THE WALL IS BACK; " : "")}{(s.Has(B) ? "THE CONTAINER IS BACK; " : "")}{even ?? "every item level"})");

        // What was left out stays listed till it is read.
        Bill due = Bill.Of((Food, Everything[Food] - 5), (_locked, Everything[_locked] - 2));
        foreach (int x in PickBuild(v)) yield return x;
        string listed = Differs(new Bill(Tab.Owed(v).Cargo.Where(r => r.Found).ToDictionary(r => r.Item.Id, r => r.Count)), due);
        bool shut = _game.Menu.RectOf("bp:goon") == null;
        foreach (int x in _drive.ClickWidget("bp:end")) yield return x;
        _game.Menu.Close();
        Check(v.Build == null && listed == null && shut && said.Any(w => w.StartsWith("LEFT OUT")), $"finished, it lists what was left out of it until that is cleared ({listed ?? $"{due}"})");
        Empty();
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    // ---- From the disk ----------------------------------------------------------------------------------------------

    IEnumerable<int> SavedHalf()
    {
        LibraryEntry e = Halfway("Saved Half");
        Structure plan = e.Plan;
        Bill cargo = Everything, given = Give(e, cargo, 5, 2);
        foreach (int x in Start(e, true)) yield return x;
        // (Its file holds another blueprint from the moment it is picked: what is kept is what was picked.)
        File.WriteAllText(e.File, File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")));
        Vessel v = Tool.Underway;
        int half = Rolled.Next(6, 14);
        foreach (int x in On(() => Tool.Remaining.Count <= plan.BlockCount - half)) yield return x;
        int left = Tool.Remaining.Count;
        var stood = plan.Blocks().Select(b => b.pos).Where(v.Structure.Has).ToHashSet();
        string folder = Path.Combine(OS.GetUserDataDir(), "half-built-ledger"), id = Seeds.Record(v.Id);
        var ledger = new ZoneLedger(folder);
        ledger.Snapshot(_game.Worlds.Holders().Where(h => h.Id == id).Select(h => h with { Place = WorldManager.PlacingOf(v, Zone) }).ToList());
        if (!ledger.Drain()) throw new InvalidOperationException($"SET-UP MISS: the ledger wrote nothing: {ledger.Trouble}");
        Tool.StopProjecting();
        Zone.Remove(v);
        File.Delete(e.File);
        Tab.Library.Refresh();
        foreach (int x in Ticks(5)) yield return x;
        var kept = new ZoneLedger(folder, fresh: false).KeptIn(_game.Worlds.WorldKeyOf(Zone)).Single(k => k.Id == id);
        v = WorldManager.PutBack(Zone, kept.Id, kept.Place, kept.Items, kept.Build) ?? throw new InvalidOperationException("SET-UP MISS: the craft didn't come back");
        foreach (int x in Ticks(5)) yield return x;
        int now = v.Build?.Missing(v.Structure).Count ?? -1;
        if (v.Build != null)
        {
            foreach (int x in GoOn(v)) yield return x;
            foreach (int x in ToCargo()) yield return x;
            foreach (int x in On()) yield return x;
        }
        foreach (int x in Ticks(10)) yield return x;
        string unlike = Unlike(v, plan), even = Even(v, given, cargo), apart = Apart(v, Due(5, 2));

        // Its hull bears a sleeper where it stood before it was written, and where it was built since.
        string amiss = HullSolids.Amiss(v.HullShapes, v.HullShapes.Owner), bears = "";
        var soles = new List<string>();
        bool Clear(Int3 p) => !plan.Has(p) && plan.Decos.All(d => d.At != p);
        foreach (var (when, there) in new[] { ("before", true), ("since", false) })
        {
            List<Int3> decks = plan.Blocks().Where(b => plan.TypeOf(b.block).Id == Plates && stood.Contains(b.pos) == there && Clear(b.pos + Dir.PosY.Vec()) && Clear(b.pos + Dir.PosY.Vec() * 2)).Select(b => b.pos)
                .OrderBy(p => Dirs.All.Count(d => !Clear(p + Dir.PosY.Vec() + d.Vec()))).ToList();
            if (decks.Count == 0) throw new InvalidOperationException($"SET-UP MISS: no plate {when} the save to stand on");
            Vector3 Top(Int3 p) => v.ToWorld(StructureBridge.CellCenter(v.Structure, p) + new N.Vector3(0f, 0.5f, 0f));
            // (Whoever stands aboard is borne by the cabin's shapes: the hull's own are met by lines down on it from outside.)
            foreach (Int3 p in decks)
                if (!Zone.Look(Top(p) + Vector3.Up * 0.5f, Vector3.Down, 2f, Mask.Solid, out LookHit hit) || hit.Vessel != v || MathF.Abs(hit.Point.Y - Top(p).Y) > 0.02f) bears += $"the hull isn't met on the plate {when} at {p}; ";
            Vector3 top = Top(decks[0]);
            _game.Survivor.PlaceOutside((top + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in Ticks(60)) yield return x;
            Vector3 feet = _game.Survivor.WorldFeet;
            soles.Add($"{(feet.Y - top.Y) * 100f:F1} cm");
            if (MathF.Abs(feet.Y - top.Y) > 0.1f || new Vector2(feet.X - top.X, feet.Z - top.Z).Length() > 0.3f) bears += $"the plate {when} at {decks[0]}: feet {feet - top} off its top; ";
        }
        Check(amiss == "" && bears == "", $"its hull is met on every plate put on before it was written and built since, a sleeper stands on one of each, and its shapes in the engine are those on its list ({(amiss + bears == "" ? $"both; soles {string.Join(" and ", soles)} over" : amiss + bears)})");

        // What a record grows by: a player's own carries its plan, packed; one of the game's own only its file's name.
        int Bytes(HalfBuilt b) => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(b.Kept(), new System.Text.Json.JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }).Length;
        GD.Print($"  (its record's half-built part: {plan.BlockCount} blocks of a player's own, {Bytes(new HalfBuilt(plan, e.Cargo))} bytes, {Blueprint.Save(plan).Length} letters of plan unpacked)");
        foreach (LibraryEntry stock in Tab.Library.Starters.OrderBy(b => b.Blocks))
        {
            var had = new HalfBuilt(stock.Plan, stock.Cargo, stock: stock.File);
            HalfBuilt back = HalfBuilt.From(had.Kept(), Data);
            Structure s = HalfBuilt.Like(stock.Plan);
            GD.Print($"  (the game's {stock.File}: {stock.Blocks} blocks, {stock.Cargo.Count} lots, {Bytes(had)} bytes with its cargo, {Bytes(new HalfBuilt(stock.Plan, stock: stock.File))} without)");
            if (had.Kept().Plan != null || back == null || !back.Missing(s).Select(b => (b.Cell, b.Block.Type, b.Block.Rot)).SequenceEqual(had.Missing(s).Select(b => (b.Cell, b.Block.Type, b.Block.Rot))) || back.Loading?.Left != had.Loading?.Left)
                unlike ??= $"the game's {stock.File} doesn't come back from its name";
        }
        Check(now == left && !Tool.Projecting && unlike == null && apart == null && even == null,
            $"written to the disk with its hull unfinished and read back, its library file gone, it is built to the end in its own paints, every item level, and one of the game's own comes back from its file's name alone ({now} of {left} blocks left; {unlike ?? apart ?? even ?? "as its plan"})");
        Empty();
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    // ---- Other sleepers ---------------------------------------------------------------------------------------------

    IEnumerable<int> Others()
    {
        Sleeper other = _game.Sleepers.FirstOrDefault(s => s != _game.Local) ?? _game.AddSleeper();
        other.Suit.Vitals.Spared = true;
        SharedStorage theirs = other.Pack.Storage;
        theirs.TryTake(theirs.Contents);
        var tool = new BuildTool(other, _game);

        // One of the many in each hold, a run each if nobody's leftovers are used; and two of what only one of them can make.
        LibraryEntry e = Halfway("Shared", Bill.Of((_many, 1)));
        int lots = Cargo.All(e.Cargo).Total;
        Structure with = Plan("Shared Locked");
        foreach (Int3 at in new[] { A, B, _locker }) with.SetRecord(at, with.RecordAt(at) with { Held = Cargo.Counts(Bill.Of((_many, 1))) });
        with.SetRecord(A, with.RecordAt(A) with { Held = Cargo.Counts(Bill.Of((_many, 1), (_locked, 2))) });
        e = Tab.Library.Save(with, "Shared Locked", out string why) ?? throw new InvalidOperationException($"SET-UP MISS: not saved: {why}");
        lots = Cargo.All(e.Cargo).Total;
        Expansion run = Items.Graph.Expand(Bill.Of((_many, 1)), BlueprintFactory.PaysIn);
        Empty();
        Add(Hull(Items, e.Plan).Clone().Add(run.Leaves));
        foreach (int x in Start(e, true)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in ToCargo()) yield return x;
        other.Progress.AllOpen = false;
        foreach (int x in On(() => Tool.Loading.Left == lots - 1)) yield return x;
        string mine = Differs(Bag.Contents, run.Byproducts);
        foreach (int x in PutDown()) yield return x;

        // The other goes on, with as many of the same things of their own: a whole run is theirs to pay.
        theirs.AddAll(run.Leaves.Clone().Add(run.Byproducts));
        tool.GoOn(v);
        foreach (int x in Going(tool, () => tool.Loading.Left == lots - 2)) yield return x;
        string spares = Differs(theirs.Contents, run.Byproducts.Clone().Add(run.Byproducts));
        tool.StopProjecting();
        // The first comes back: what their run left over is still theirs to use.
        foreach (int x in GoOn(v)) yield return x;
        foreach (int x in On(() => Tool.Loading?.Left == lots - 3)) yield return x;
        string back = Differs(Bag.Contents, run.Byproducts.Minus(Bill.Of((_many, 1))));
        Check(mine == null && spares == null && back == null,
            $"each sleeper pays from their own bag: the other's own {run.Byproducts} are never taken for what the first's run left over, and that is still there for the first when they come back (first {mine ?? "level"}; other {spares ?? "level"}; first again {back ?? "level"})");

        // What is left only the other can make: owed and named, and not dropped because the wrong one goes on.
        other.Progress.AllOpen = true;
        var said = new List<string>();
        foreach (int x in Hearing(Tool, said, On())) yield return x;
        bool waits = Tool.Projecting && Tool.Loading.Left == 2 && Tool.Loading.LeftOut.IsEmpty && said.Any(w => w.Contains($"{Items.Item(_locked).Name} · LOCKED"));
        bool Row(Func<BlueprintsSection.BillRow, bool> says) => Tab.Owed(v).Cargo.Any(r => r.Item.Id == _locked && r.Count == 2 && says(r));
        bool named = Row(r => r.Locked);
        other.Progress.AllOpen = false; // (as if the one who can had left the game)
        bool warned = Row(r => r.Found && !r.Locked);
        other.Progress.AllOpen = true;
        foreach (int x in PutDown()) yield return x;
        Bill needs = Items.Graph.Expand(Bill.Of((_locked, 2)), BlueprintFactory.PaysIn).Leaves;
        theirs.TryTake(theirs.Contents);
        if (!theirs.AddAll(needs).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: the other's bag hasn't room for {needs}");
        tool.GoOn(v);
        foreach (int x in Going(tool)) yield return x;
        Check(waits && named && warned && v.Build == null && v.Cargo()[_locked] == 2,
            $"what is locked for the one who goes on is named LOCKED and stays owed while another sleeper can make it, and they finish it; the tab says LEFT OUT once nobody can ({(waits ? "waits" : $"DOESN'T WAIT: {said.LastOrDefault()}")}; {(named ? "named" : "NOT NAMED")}; {(warned ? "warned" : "NO WARNING")}; {v.Cargo()[_locked]} of 2 {_locked} aboard)");
        Empty();
        Zone.Remove(v);

        // Two at one hull in the same ticks: each block handed out once.
        Bill hull = Hull(Items, e.Plan);
        Add(hull);
        theirs.TryTake(theirs.Contents);
        theirs.AddAll(hull);
        foreach (int x in Start(e, false)) yield return x;
        v = Tool.Underway;
        tool.GoOn(v);
        int one = 0, two = 0;
        for (int stalls = 0; v.Build != null && stalls < 60; stalls++)
        {
            if (Tool.PlaceNext()) (one, stalls) = (one + 1, 0);
            if (tool.PlaceNext()) (two, stalls) = (two + 1, 0);
            yield return 0;
        }
        string paid = Differs(Bag.Contents.Clone().Add(theirs.Contents), hull);
        Check(v.Build == null && one > 0 && two > 0 && Unlike(v, e.Plan) == null && paid == null && !Tool.Projecting && !tool.Projecting,
            $"two sleepers at one build at once are never charged twice for a block ({one} and {two} placed; {Unlike(v, e.Plan) ?? "as its plan"}; {paid ?? "one hull paid between them"})");
        tool.StopProjecting();
        tool.Hide();
        Empty();
        theirs.TryTake(theirs.Contents);
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    // ---- Two alike, ended, and dead ---------------------------------------------------------------------------------

    IEnumerable<int> Half(LibraryEntry e, int left, Action<Vessel> built)
    {
        Empty();
        Add(Hull(Items, e.Plan));
        foreach (int x in Start(e, false)) yield return x;
        Vessel v = Tool.Underway;
        foreach (int x in On(() => Tool.Remaining.Count <= left)) yield return x;
        foreach (int x in PutDown()) yield return x;
        if (v.Build == null || Tool.Projecting) throw new InvalidOperationException("SET-UP MISS: it wasn't put down half built");
        built(v);
    }

    IEnumerable<int> Alike()
    {
        LibraryEntry e = Halfway("Twin");
        Vessel one = null, two = null;
        foreach (int x in Half(e, 20, v => one = v)) yield return x;
        foreach (int x in Half(e, 14, v => two = v)) yield return x;
        int had = one.Structure.Count, others = two.Structure.Count;
        foreach (int x in GoOn(one)) yield return x;
        foreach (int x in On(() => Tool.Remaining.Count <= 16)) yield return x;
        bool only = Tool.Underway == one && one.Structure.Count > had && two.Structure.Count == others;
        foreach (int x in PutDown()) yield return x;
        Bill bag = Bag.Contents;
        foreach (int x in PickBuild(two)) yield return x;
        foreach (int x in _drive.ClickWidget("bp:end")) yield return x;
        bool Asks() => Tab.Ending == two && two.Build != null && _game.Menu.RectOf("bp:end-yes") != null;
        bool asks = Asks();
        if (asks) foreach (int x in _drive.ClickWidget("bp:goon")) yield return x; // (under the question: not clicked)
        bool under = Asks() && _game.Menu.IsOpen && !Tool.Projecting;
        if (under) foreach (int x in _drive.ClickWidget("bp:end-no")) yield return x;
        bool kept = two.Build != null && Tab.Ending == null;
        if (kept) foreach (int x in _drive.ClickWidget("bp:end")) yield return x;
        _game.Menu.Close();
        if (kept) foreach (int x in PickBuild(two)) yield return x;
        bool shut = two.Build != null && Tab.Ending == null;
        Check(asks && under && kept && shut, $"END asks before it ends a half-built craft's blueprint: nothing under the question is clicked, and KEEP or shutting the menu leaves it to go on with ({(asks ? "" : "NEVER ASKED; ")}{(under ? "" : "WHAT IS UNDER IT WAS CLICKED; ")}{(kept ? "" : "NOT KEPT; ")}{(shut ? "asked, and kept" : "GONE OR STILL ASKING AS IT OPENS")})");
        if (shut)
        {
            foreach (int x in _drive.ClickWidget("bp:end")) yield return x;
            foreach (int x in _drive.ClickWidget("bp:end-yes")) yield return x;
        }
        _game.Menu.Close();
        bool ended = two.Build == null && two.Structure.Count == others && Differs(Bag.Contents, bag) == null && one.Build != null;
        Check(only && ended, $"of two half-built craft of one blueprint, the one picked goes on, and END ends the other alone, with nothing given back ({(only ? "" : $"{Tool.Underway?.Id} IN HAND, {one.Structure.Count - had} AND {two.Structure.Count - others} BLOCKS MORE; ")}{(ended ? "ended" : "NOT ENDED ALONE")})");

        foreach (int x in GoOn(one)) yield return x;
        Int3 core = one.Structure.Core.Value;
        one.Hits.Shot(core, one.ToWorld(StructureBridge.CellCenter(one.Structure, core)).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in Ticks(5)) yield return x;
        if (one.Structure.Core != null) throw new InvalidOperationException("SET-UP MISS: its core still stands");
        bool on = Tool.PlaceNext();
        bool gone = one.Build == null && !Tool.Projecting && !on;
        string why = one.ClaimWith(core);
        Check(gone && one.Build == null, $"its core shot away, its blueprint is gone with it, and a new core doesn't bring it back ({(gone ? "gone" : "STILL THERE")}; {(why == null ? "claimed again" : why)}, {(one.Build == null ? "none" : "BACK")})");
        Empty();
        Zone.Remove(one);
        Zone.Remove(two);
        foreach (int x in Ticks(5)) yield return x;
    }

    IEnumerable<int> Dead()
    {
        LibraryEntry e = Halfway("Outlived");
        Vessel v = null;
        foreach (int x in Half(e, 12, b => v = b)) yield return x;
        foreach (int x in GoOn(v)) yield return x;
        Sleeper me = _game.Local;
        Harness.Spare(_game, "they are to die", on: false);
        me.Hurt(me.Suit.Sim.Data.Vitals.Health.Max * 3, SurvivalVitals.Model.DamageKind.Hit, null);
        for (int i = 0; i < 120 && !me.Down; i++) yield return 0;
        bool down = me.Down && !Tool.Projecting && v.Build is { Whole: false };
        foreach (int x in Ticks(30)) yield return x;
        for (int i = 0; i < 40 && me.Suit.Dead; i++)
        {
            foreach (int x in _drive.Tap(Key.R)) yield return x;
            foreach (int x in Ticks(15)) yield return x;
        }
        if (me.Suit.Dead) throw new InvalidOperationException("SET-UP MISS: they never woke again");
        Harness.Spare(_game, "the subject is a blueprint half built, not the body");
        foreach (int x in StandAt(_game, v.Body.WorldPosition.ToGodot() + Vector3.Back * 16f)) yield return x;
        Empty();
        Bill needs = v.Build?.Owed(Items, v) ?? new Bill();
        Add(needs);
        if (v.Build != null) foreach (int x in GoOn(v)) yield return x;
        foreach (int x in On()) yield return x;
        foreach (int x in Ticks(10)) yield return x;
        string unlike = Unlike(v, e.Plan);
        Check(down && !needs.IsEmpty && v.Build == null && unlike == null && Bag.Contents.IsEmpty, $"dying puts it down, and woken again they go on with it to the end for what was left to pay ({(down ? "put down" : "NOT PUT DOWN")}; {needs}; {unlike ?? "as its plan"}; {(Bag.Contents.IsEmpty ? "the bag empty" : $"{Bag.Contents} over")})");
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }

    // ---- Its ghost --------------------------------------------------------------------------------------------------

    /// <summary>What a chunk is drawn with, as one number; 0 with nothing in it.</summary>
    static int Print(ChunkMeshData made)
    {
        var all = new HashCode();
        int corners = 0;
        foreach (MeshBuffers b in made.Own.OrderBy(o => o.Key.X).ThenBy(o => o.Key.Y).ThenBy(o => o.Key.Z).Select(o => o.Value).Prepend(made.Glass).Prepend(made.Opaque))
        {
            corners += b.VertexCount;
            all.AddBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b.Vertices)));
            all.AddBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b.Normals)));
            all.AddBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b.UVs)));
            all.AddBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b.Indices)));
        }
        return corners == 0 ? 0 : all.ToHashCode() | 1;
    }

    /// <summary>A stock craft half built, then built on and taken from in turns: its ghost, made again a few chunks at a time, against one drawn whole.</summary>
    IEnumerable<int> GhostKept()
    {
        LibraryEntry e = Pick(Tab.Library.Starters.Where(l => l.Plan.Chunks.Count >= 8 && Math.Max(l.Size.X, l.Size.Z) >= 15).OrderBy(l => l.Name, StringComparer.Ordinal).ToList());
        PlanMesh ghost = Tool.Ghost;
        var drawn = new Dictionary<Int3, int>();
        var made = new HashSet<Int3>();
        Structure of = null;
        void Note(Int3 chunk, ChunkMeshData with)
        {
            if (ghost.Shown != of) drawn.Clear();
            of = ghost.Shown;
            made.Add(chunk);
            drawn[chunk] = Print(with);
        }
        ghost.Made += Note;
        // Its core from the bag, as a blueprint is begun; the rest free, for a big one's parts don't fit a bag.
        GameMode was = _game.Mode;
        Empty();
        Add(Bill.Of((Items.BlockItem(e.Plan.TypeOf(e.Plan.Get(e.Plan.Core.Value)).Id).Id, 1)));
        foreach (int x in Start(e, null)) yield return x;
        _game.Mode = GameMode.Creative;
        Vessel v = Tool.Underway;
        Structure s = v.Structure;
        var on = new List<Int3>();
        void Put(int blocks)
        {
            var had = Tool.Remaining.Select(b => b.cell).ToHashSet();
            for (int i = 0; i < blocks && Tool.PlaceNext(); i++) { }
            if (!Tool.Projecting) throw new InvalidOperationException("SET-UP MISS: the whole of it is built");
            had.ExceptWith(Tool.Remaining.Select(b => b.cell));
            on.AddRange(had);
        }
        Put(e.Plan.BlockCount / 2);
        if (on.Count < 20) throw new InvalidOperationException($"SET-UP MISS: only {on.Count} blocks of {e.Name} went on: \"{Tool.Verdict}\"");
        string wrong = null, far = null;
        int most = 0, chunks = 0, edits = 0, back = 0, spared = 0;
        for (int round = 0; round < 24; round++)
        {
            var touched = new HashSet<Int3>();
            void Touch(Int3 at) // (a block shows in its neighbours' faces; and one of several cells is drawn from its anchor's chunk)
            {
                foreach (Int3 cell in e.Plan.CellsOf(at, e.Plan.Get(at)))
                    for (int i = 0; i < 9 * 9 * 9; i++)
                    {
                        Int3 by = cell + new Int3(i % 9 - 4, i / 9 % 9 - 4, i / 81 - 4);
                        touched.Add(Structure.ChunkOf(by));
                        if (e.Plan.TryGetBlock(by, out Int3 anchor, out _)) touched.Add(Structure.ChunkOf(anchor));
                    }
            }
            int from = on.Count;
            if (round > 0 && round % 3 == 0)
            {
                // The last that went on, so nothing hangs loose by it.
                Int3 at = on[^1];
                on.RemoveAt(on.Count - 1);
                Tool.Remove(v, at);
                if (s.Has(at)) throw new InvalidOperationException($"SET-UP MISS: {e.Plan.TypeOf(e.Plan.Get(at)).Id} at {at} didn't come off");
                Touch(at);
                back++;
            }
            else if (round > 0) Put(1);
            for (int i = from; i < on.Count; i++) Touch(on[i]);
            made.Clear();
            for (int i = 0; i < 300 && (i < 3 || ghost.Busy); i++) yield return 0;
            Structure whole = v.Build.Rest(s);
            foreach (Int3 c in whole.Chunks.Keys.Union(drawn.Keys))
                if (drawn.GetValueOrDefault(c) != Print(ChunkMesher.Build(whole, c, colliders: false))) wrong ??= $"chunk {c} after edit {round}{(drawn.ContainsKey(c) ? "" : ", never drawn")}";
            chunks = Math.Max(chunks, whole.Chunks.Count);
            if (round == 0) continue;
            edits++;
            most = Math.Max(most, made.Count);
            spared = Math.Max(spared, whole.Chunks.Keys.Count(c => !touched.Contains(c)));
            if (made.Except(touched).Select(c => (Int3?)c).FirstOrDefault() is { } other) far ??= $"chunk {other} at edit {round}";
        }
        ghost.Made -= Note;
        Check(wrong == null, $"the ghost of what is left, kept up as blocks go on and come off, is the one drawn whole, corner for corner ({e.Name}: {edits} edits, {back} of them off, {chunks} chunks; {wrong ?? "all alike"})");
        Check(far == null && most > 0 && spared > 0, $"and an edit makes again only the chunks it reaches ({most} at the most of {chunks}, up to {spared} out of an edit's reach; {(most == 0 ? "NONE EVER MADE" : far ?? "none further off")})");
        _game.Mode = was;
        Tool.End(v);
        Zone.Remove(v);
        Empty();
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>
    /// The biggest of the game's own begun, and the bag short of all it could go on with: every press of the projector goes through what is left of it, eight times a second while
    /// the button is held. By the main thread's own work, so a busy machine doesn't count against it.
    /// </summary>
    IEnumerable<int> Searched()
    {
        const double Most = 8; // (half a frame, ms)
        LibraryEntry e = Tab.Library.Starters.MaxBy(l => l.Blocks);
        GameMode was = _game.Mode;
        Empty();
        Add(Bill.Of((Items.BlockItem(e.Plan.TypeOf(e.Plan.Get(e.Plan.Core.Value)).Id).Id, 1)));
        foreach (int x in Start(e, false)) yield return x;
        Vessel v = Tool.Underway;
        Structure s = v.Structure;
        _game.Mode = GameMode.Creative;
        for (int i = 0; i < 1000 && Tool.PlaceNext(); i++)
            if (i % 20 == 19) yield return 0;
        _game.Mode = GameMode.Survival;
        foreach (int x in Ticks(30)) yield return x;
        string Item(Block b) => Items.BlockItem(e.Plan.TypeOf(b).Id)?.Id;
        // The kind there is the most of left that can't go on anywhere yet: the bag has it, and that helps nobody.
        var open = Tool.Remaining.Where(b => Building.Check(s, b.cell, b.block) == PlaceError.None).Select(b => Item(b.block)).ToHashSet();
        string idle = Tool.Remaining.Select(b => Item(b.block)).Where(i => i != null && !open.Contains(i)).GroupBy(i => i).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        if (idle == null) throw new InvalidOperationException($"SET-UP MISS: every kind of block left of {e.Name} could go on");
        foreach (bool with in new[] { false, true })
        {
            Empty();
            if (with) Add(Bill.Of((idle, 5)));
            int left = Tool.Remaining.Count, on = 0;
            var said = new List<string>();
            var took = new List<double>();
            IEnumerable<int> Presses()
            {
                for (int i = 0; i < 7; i++)
                {
                    ulong from = FrameProbe.Cycles();
                    if (Tool.PlaceNext()) on++;
                    took.Add((FrameProbe.Cycles() - from) / FrameProbe.CyclesPerMs);
                    yield return 0;
                }
            }
            foreach (int x in Hearing(Tool, said, Presses())) yield return x;
            double ms = took.OrderBy(t => t).ElementAt(took.Count / 2);
            Check(on == 0 && said.Any(w => w.Contains("BAG 0")) && ms < Most,
                $"with the bag short of all that could go on, a press of the projector looks through the {left} blocks left of {e.Name} in under {Most:F0} ms of the main thread's work ({(with ? $"with some {Items.Item(idle).Name} that can't go on yet" : "with nothing in it")}: {ms:F1} ms, {took.Max():F1} at the most; {on} went on; says \"{said.LastOrDefault()}\")");
        }
        _game.Mode = was;
        Tool.End(v);
        Zone.Remove(v);
        Empty();
        foreach (int x in Ticks(5)) yield return x;
    }

    // ---- How it looks -----------------------------------------------------------------------------------------------

    /// <summary>The tab with one half built, its blueprint's own row and END's question, its lines measured; and with <c>--shots</c>, pictured in the narrowest and the widest windows.</summary>
    IEnumerable<int> Look()
    {
        LibraryEntry e = Halfway("Widest Name WWW MMM For Tabs");
        Vessel v = null;
        Tab.Library.Refresh();
        foreach (int x in Half(e, 15, b => v = b)) yield return x;
        v.Build.Stocked = true;
        _game.Progress.AllOpen = false;
        string dir = DisplayServer.GetName() == "headless" ? null : Arg("shots");
        if (dir != null) Directory.CreateDirectory(dir);
        Gui.Measure = true;
        var wrong = new List<string>();
        foreach (Vector2I size in new[] { new Vector2I(1024, 768), new Vector2I(1920, 1080), new Vector2I(2560, 1080) })
        {
            GetWindow().Size = size;
            foreach (int x in Ticks(10)) yield return x;
            foreach (string row in new[] { "build", "blueprint", "question" })
            {
                foreach (int x in PickBuild(v)) yield return x;
                if (row == "blueprint") Tab.Select(e);
                if (row == "question") foreach (int x in _drive.ClickWidget("bp:end")) yield return x;
                foreach (int x in Ticks(dir == null ? 5 : 60)) yield return x;
                Gui g = _game.Menu.Root.Gui;
                wrong.AddRange(g.TextProblems().Concat(g.Texts.Where(t => t.Box.End.Y > Gui.Height).Select(t => $"\"{t.Text}\" below the menu")).Select(p => $"{size.X}x{size.Y} {row}: {p}"));
                if (g.Texts.All(t => t.Text != "BUILDING")) wrong.Add($"{size.X}x{size.Y} {row}: no BUILDING row");
                if (dir != null) GD.Print($"  (picture: {GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"{row}-{size.X}x{size.Y}.png"))})");
            }
            _game.Menu.Close();
        }
        Gui.Measure = false;
        Check(wrong.Count == 0, $"the tab with a craft half built, in three windows from 1024 to 2560 wide: no line cut short or over another ({(wrong.Count == 0 ? "none" : string.Join("; ", wrong.Take(4)))})");
        Tool.End(v);
        Zone.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
    }
}
