using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Production;
using GalHack.Persistence;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Items;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Each storage container holds its own items (T3.3c), on a landed ship and on a base, on a fresh world: five T1 containers in a row, two of
/// them on an outrigger joined by a single block, filled by a fabricator aboard, a sleeper's pack and staged bills till the first three are
/// full, the fourth is about half full and the last is empty. The structure is written to a ledger on the disk, as a build before this one
/// wrote it and as this one does, read back and set down again each time; then the half full one is replaced by a bigger one, the full one
/// on the deck shot away, then the empty one, the half full one is taken down with the Sleeper tool, and the outrigger is cut off and looted.
/// Then a fabricator aboard one with its containers filled to the top as it works: its run waits at its end till there is room, or is cancelled.
/// What each held is worked out here by the rule itself (<see cref="Rule"/>), from every add and take the store told of.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ContainersTest.tscn
/// </summary>
public partial class ContainersTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Zone => _game.Zone;
    ItemCatalogue Items => _game.Zone.Data.Items;

    /// <summary>A food that spoils slowly: its age tells which container it lay in.</summary>
    const string Food = "meal";
    const double Old = 0.6, Fresh = 0.1;
    /// <summary>From a cell's middle to its corner, m: what is no further lies in the cell.</summary>
    const float HalfAcross = 0.87f;

    static readonly Int3 D = new(-11, 1, 1), E = new(-9, 1, 1), A = new(-4, 1, 1), B = new(-1, 1, 1), C = new(2, 1, 1), Joint = new(-7, 0, 2), Press = new(5, 1, 3), Locker = new(7, 1, 0);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin(craftScale: 40)) yield return x;
        _game = Play.Game;
        _drive = Play.Drive;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the containers, not the body");
        Bytes();
        foreach (bool ship in new[] { true, false })
        {
            Vector3 spot = Play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 14f);
            foreach (int x in Each(ship, spot)) yield return x;
            foreach (int x in Waiting(ship, spot)) yield return x;
        }
    }

    // ---- The rule, apart from the game ------------------------------------------------------------

    /// <summary>What each container holds, by the rule: an add goes in the first by its cell (x, then y, then z) that has room and splits on; a take comes out of the last that holds the item.</summary>
    sealed class Rule
    {
        readonly ItemCatalogue _items;
        public List<(Int3 At, double Room, Bill Held)> Parts;
        /// <summary>The age of what goes in next, as the test puts it in (the store's event tells only the count).</summary>
        public double Spent;

        public Rule(ItemCatalogue items, IEnumerable<(Int3 At, double Room)> parts)
        {
            _items = items;
            Parts = parts.OrderBy(p => p.At.X).ThenBy(p => p.At.Y).ThenBy(p => p.At.Z).Select(p => (p.At, p.Room, new Bill())).ToList();
        }

        public Bill In(Int3 at) => Parts.First(p => p.At == at).Held;
        public double Free(Int3 at) => Parts.First(p => p.At == at) is var p ? p.Room - _items.VolumeOf(p.Held) : 0;
        public Bill All => Parts.Aggregate(new Bill(), (sum, p) => sum.Add(p.Held));

        public void Told(string id, int n)
        {
            double v = _items.Item(id).VolumeSu;
            if (n > 0)
                foreach (var (_, room, held) in Parts)
                {
                    int k = Math.Min(n, (int)Math.Floor((room - _items.VolumeOf(held) + 1e-6) / v));
                    if (k > 0) { held.Add(id, k, _items.Item(id).Spoils ? Spent : 0); n -= k; }
                }
            else
                foreach (var (_, _, held) in Enumerable.Reverse(Parts))
                {
                    int k = Math.Min(-n, held[id]);
                    if (k > 0) { held.Add(id, -k); n += k; }
                }
        }
    }

    /// <summary>How what a structure's containers hold, each alone, differs from the rule's, or null.</summary>
    static string Apart(Vessel v, Rule rule)
    {
        if (v.Storage.Parts.Count != rule.Parts.Count) return $"{v.Storage.Parts.Count} containers of {rule.Parts.Count}";
        foreach (StoragePart p in v.Storage.Parts)
            if (Differs(p, rule.In(new Int3(p.At.X, p.At.Y, p.At.Z))) is { } wrong) return $"the one at {p.At}: {wrong}";
        return null;
    }

    /// <summary>How what a store or a bag holds differs from what it should, or null: every count, and the food's age.</summary>
    static string Differs(IEnumerable<KeyValuePair<string, int>> has, Bill want)
    {
        var now = new Bill(has);
        var wrong = now.Ids.Union(want.Ids).Where(id => now[id] != want[id]).Select(id => $"{now[id]} {id} of {want[id]}").ToList();
        if (wrong.Count > 0) return $"{string.Join(", ", wrong.Take(4))}{(wrong.Count > 4 ? $" and {wrong.Count - 4} kinds more" : "")}";
        return want[Food] > 0 && Math.Abs(now.SpentOf(Food) - want.SpentOf(Food)) > 0.01 ? $"its {Food} {now.SpentOf(Food):F3} spent, {want.SpentOf(Food):F3} when it was put away" : null;
    }

    // ---- The craft ---------------------------------------------------------------------------------

    /// <summary>A deck with a core, a bank, a fabricator, a locker and three containers, and a fourth on an outrigger held by the one block at <see cref="Joint"/>, or <paramref name="two"/> there.</summary>
    Structure Plan(string name, bool ship, bool two) => PlanOf(Zone.Data.Catalogue, name, ship, two);

    internal static Structure PlanOf(Catalogue cat, string name, bool ship, bool two)
    {
        var s = new Structure(cat) { Name = name, Mode = ship ? CoreMode.Flight : CoreMode.Base };
        void Plate(int x, int z) => s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        for (int z = 0; z < 5; z++)
        {
            for (int x = -6; x <= 7; x++) Plate(x, z);
            for (int x = -12; x <= -8; x++) Plate(x, z);
        }
        Plate(Joint.X, Joint.Z);
        s.SetCore(new Int3(5, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        void Put(string id, Int3 low)
        {
            var (a, b) = LivingTest.At(s, cat.Type(id), low, Orientations.Identity);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: the {name}'s {id} at {low}: {why}");
        }
        foreach (Int3 at in new[] { D, A, B, C }) Put("container-t1", at);
        Put("capacitor-t1", new Int3(5, 1, 2));
        Put("fabricator-t1", Press);
        if (!two) return Done();
        Put("container-t1", E);
        for (int y = 1; y <= 2; y++) s.Set(new Int3(Locker.X, y, Locker.Z + 1), Building.Make(s, cat.Type("iron-plated"))); // a wall to its back
        Put("locker", Locker);
        return Done();
        Structure Done()
        {
            s.DirtyChunks.Clear();
            return TestRows.Ours(s);
        }
    }

    Vessel Stand(Structure s, bool ship, Vector3 spot)
    {
        Vector3 at = spot + Vector3.Up * (0.3f + s.Grid.CellSize * 0.5f);
        Vessel v = ship ? Vessel.Spawn(Zone, s, at.ToNumerics(), 0.4f, landed: true) : Vessel.SpawnBase(Zone, s, at.ToNumerics(), 0.4f);
        if (!ship) v.ClearGround();
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        return v;
    }

    /// <summary>So many kinds that never spoil and lie small, drawn afresh each run.</summary>
    List<ItemDef> Kinds(int n) => Items.Items.Where(i => !i.Spoils && !i.IsBlock && i.VolumeSu <= 2 && i.Id is not ("iron-ore" or "iron-bar")).OrderBy(_ => Rolled.Next()).Take(n).ToList();

    // ---- The record --------------------------------------------------------------------------------

    /// <summary>A structure as the ledger writes it for a world put away, and what its record takes, bytes.</summary>
    int Written(Vessel v, ZoneLedger ledger)
    {
        string id = Seeds.Record(v.Id);
        ledger.Snapshot(new[] { _game.Worlds.Holders().First(h => h.Id == id) with { Place = WorldManager.PlacingOf(v, Zone) } });
        if (!ledger.Drain()) throw new InvalidOperationException($"SET-UP MISS: the ledger wrote nothing: {ledger.Trouble}");
        return RecordFile.Encode(ledger.Table.Get(id)).Length;
    }

    /// <summary>
    /// The same record as a build before this one wrote it: everything the structure held in one list, its locker's things too, and nothing
    /// on its containers' own blocks.
    /// </summary>
    static SaveRecord Before(SaveRecord now, Bill all)
    {
        JsonObject p = JsonNode.Parse(now.Payload).AsObject();
        string text = (string)p["place"]["blueprint"];
        p["place"]["blueprint"] = string.Join("\n", text.Split('\n').Select(l => l.Contains(" container-") ? System.Text.RegularExpressions.Regex.Replace(l, " held=\\S+", "") : l));
        if (((string)p["place"]["blueprint"]).Length >= text.Length) throw new InvalidOperationException("SET-UP MISS: the record's containers say nothing of what they hold");
        p["items"] = new JsonObject(all.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode)kv.Value)));
        p["spent"] = new JsonObject(all.Ids.Where(i => all.SpentOf(i) > 0).Select(i => KeyValuePair.Create(i, (JsonNode)all.SpentOf(i))));
        return now with { Version = 1, Payload = p.ToJsonString() };
    }

    /// <summary>A structure read from a ledger's folder on the disk and set down again, or the reason not.</summary>
    Vessel Read(string folder, ulong id)
    {
        var ledger = new ZoneLedger(folder, fresh: false);
        if (ledger.Trouble != null) throw new InvalidOperationException($"SET-UP MISS: the ledger on the disk: {ledger.Trouble}");
        var kept = ledger.KeptIn(_game.Worlds.WorldKeyOf(Zone)).Single(k => k.Id == Seeds.Record(id));
        return WorldManager.PutBack(Zone, kept.Id, kept.Place, kept.Items) ?? throw new InvalidOperationException("SET-UP MISS: the structure didn't come back");
    }

    static string Folder(string name) => Path.Combine(OS.GetUserDataDir(), "containers-" + name);

    /// <summary>What a ship's record takes on the disk: with four containers and thirty kinds of item in them, and empty.</summary>
    void Bytes()
    {
        var ledger = new ZoneLedger(Folder("bytes"));
        Vessel v = Stand(Plan("Weighed", true, false), true, Play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 14f));
        int empty = Written(v, ledger);
        var kinds = Items.Items.Where(i => !i.Spoils && !i.IsBlock && i.VolumeSu <= 2).OrderBy(i => i.Id, StringComparer.Ordinal).Take(28).ToList(); // (the same every run, so its bytes compare)
        foreach (ItemDef i in kinds) v.Storage.Add(i.Id, (int)(200 / i.VolumeSu));
        v.Storage.Add(Food, 20, Old);
        v.Storage.Add("trail-ration", 20, Fresh);
        int full = Written(v, ledger);
        GD.Print($"  (a structure's record on the disk: {empty} bytes empty, {full} bytes with {v.Storage.Stacks.Count()} kinds, {v.Storage.Contents.Total} items, {v.Storage.UsedSu:F0} SU in four containers)");
        Zone.Remove(v);
    }

    // ---- One craft, from its filling to its last container ----------------------------------------

    IEnumerable<int> Each(bool ship, Vector3 spot)
    {
        string on = ship ? "ship" : "base";
        foreach (int x in StandAt(_game, spot + new Vector3(0f, 0f, 14f))) yield return x;
        Vessel v = Stand(Plan(ship ? "Five holds" : "Five stores", ship, true), ship, spot);
        var rule = new Rule(Items, new[] { D, E, A, B, C }.Select(c => (c, (double)v.Structure.TypeOf(v.Structure.Get(c)).Storage)));
        v.Storage.Changed += rule.Told;

        // Old food first, so it lies in the first container; then a pack's things, the fabricator's bars, and enough of many kinds to fill it.
        rule.Spent = Old;
        v.Storage.Add(Food, 40, Old);
        rule.Spent = 0;
        v.Storage.Add("iron-ore", 200);
        SharedStorage pack = _game.Pack.Storage;
        pack.Add("stone", 60);
        if (pack.MoveTo(v.Storage, "stone", 60) != 60) throw new InvalidOperationException("SET-UP MISS: the pack's stone didn't go in");
        _game.Pack.Grid.Reconcile();
        Constructor press = v.Machines[Press];
        if (!press.Order("iron-bar", 24).Ok) throw new InvalidOperationException("SET-UP MISS: the fabricator took no order");
        for (int i = 0; i < 60 * 60 && press.AllJobs.Any(); i++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            yield return 0;
        }
        if (v.Storage.Count("iron-bar") < 24) throw new InvalidOperationException($"SET-UP MISS: the fabricator made {v.Storage.Count("iron-bar")} of 24 bars: {press.Status}");
        List<ItemDef> kinds = Kinds(26);
        void Fill(Int3 to, List<ItemDef> with)
        {
            double each = rule.Free(to) / with.Count;
            foreach (ItemDef i in with) v.Storage.Add(i.Id, (int)(each / i.VolumeSu));
            v.Storage.Add("iron-ore", (int)Math.Floor(rule.Free(to) + 1e-6));
        }
        Fill(D, kinds.Take(18).ToList());
        Fill(E, kinds.Skip(12).ToList());
        rule.Spent = Fresh;
        v.Storage.Add(Food, 30, Fresh);
        rule.Spent = 0;
        Fill(A, kinds.Skip(8).ToList());
        foreach (ItemDef i in kinds.Take(9)) v.Storage.Add(i.Id, (int)(110 / i.VolumeSu));
        string Told() => string.Join(", ", rule.Parts.Select(p => $"{(p.At == D ? "D" : p.At == E ? "E" : p.At == A ? "A" : p.At == B ? "B" : "C")} {Items.VolumeOf(p.Held):F0} of {p.Room:F0} SU in {p.Held.Kinds} kinds"));
        GD.Print($"  (a {on} filled, by the rule: {Told()})");
        if (rule.Free(D) >= 1 || rule.Free(E) >= 1 || rule.Free(A) >= 1 || rule.In(B).IsEmpty || !rule.In(C).IsEmpty) throw new InvalidOperationException($"SET-UP MISS: not three full, one part full and one empty: {Told()}");
        Bill before = v.Storage.Contents, locked = Bill.Of(("graphite", 7), (Food, 40));
        locked.Age(Food, 0.95); // (so many and so old that the containers' food read with them in it would be plainly older)
        if (!v.Hold(Locker).Storage.AddAll(locked).IsEmpty) throw new InvalidOperationException("SET-UP MISS: the locker didn't take its things");

        // (Its food comes fresh: what was spent of it is no part of a blueprint.)
        Structure design = Blueprint.Load(Slice.Construction.BlueprintLibrary.Text(v.Structure, "Copy"), Zone.Data.Catalogue, out _);
        Bill Unspent(Bill b) => new(b.ToDictionary(kv => kv.Key, kv => kv.Value));
        string told = rule.Parts.Select(p => (p.At, Held: Unspent(p.Held))).Append((Locker, Held: Unspent(locked)))
            .Select(h => (At: h.Item1, Why: Differs(design.RecordAt(h.Item1).Held is { } held ? held : new Bill(), h.Held))).Where(w => w.Why != null).Select(w => $"the one at {w.At}: {w.Why}").FirstOrDefault();
        Structure made = _game.Builder.Copy(design);
        int given = made.Blocks().Count(b => made.RecordAt(b.pos).Held != null);
        Check(told == null && given == 0 && Differs(v.Storage.Contents, before) == null,
            $"a blueprint made of a structure says what each of its containers and its locker held, and one made from it has nothing in them of itself ({on}: {told ?? "every one"}; {given} of its blocks hold something)");

        // To the disk and back, as a world put away and come back to.
        var ledger = new ZoneLedger(Folder(on));
        int bytes = Written(v, ledger);
        GD.Print($"  (the {on}'s record: {bytes} bytes, {before.Kinds} kinds, {before.Total} items)");
        ulong id = v.Id;
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;

        v = Read(Folder(on), id);
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(Differs(v.Storage.Contents, before) is null, $"a structure put away and brought back holds what it held ({on}: {Differs(v.Storage.Contents, before) ?? "all of it"})");
        string wrong = Apart(v, rule) ?? Differs(v.Hold(Locker).Storage.Contents, locked);
        Check(wrong == null, $"and each of its containers holds its own again, as its locker does ({on}: {wrong ?? "every one"})");
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;

        // As a build before this one would have saved it: laid in the containers by the fill order, once.
        var older = new ZoneLedger(Folder(on + "-older"));
        SaveRecord record = Before(ledger.Table.Get(Seeds.Record(id)), before.Clone().Add(locked));
        older.Table.Put(record);
        older.Table.Declare(record.Items, record.Blocks);
        older.Snapshot(Array.Empty<Holder>());
        if (!older.Drain()) throw new InvalidOperationException($"SET-UP MISS: the older ledger wrote nothing: {older.Trouble}");
        v = Read(Folder(on + "-older"), id);
        foreach (int x in _drive.Wait(10)) yield return x;
        var laid = new Rule(Items, rule.Parts.Select(p => (p.At, p.Room)));
        foreach (var (item, n) in before)
        {
            laid.Spent = before.SpentOf(item);
            laid.Told(item, n);
        }
        wrong = Apart(v, laid) ?? Differs(v.Hold(Locker).Storage.Contents, locked);
        Check(wrong == null, $"a structure saved before its containers held their own comes back with everything in them by the fill order, as old as it was, and its locker's own not counted twice ({on}: {wrong ?? $"{v.Storage.Contents.Total} items"})");
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;

        v = Read(Folder(on), id);
        foreach (int x in _drive.Wait(10)) yield return x;

        // The full one, then the empty one, shot away.
        Bill InBags(IEnumerable<Lootable> bags) => bags.Aggregate(new Bill(), (sum, b) => sum.Add(b.Storage.Contents));
        var known = Zone.Loot.All.ToHashSet();
        var ours = new List<Lootable>();
        List<Lootable> NewBags()
        {
            List<Lootable> made = Zone.Loot.All.Where(l => known.Add(l)).ToList();
            ours.AddRange(made);
            return made;
        }
        Vector3 Middle(Int3 c) => v.ToWorld(StructureBridge.BlockCenter(v.Structure, c, v.Structure.Get(c)));
        IEnumerable<int> ShotAway(Int3 c)
        {
            v.Hits.Shot(c, Middle(c).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
            foreach (int x in _drive.Wait(3)) yield return x;
            if (v.Structure.Has(c)) throw new InvalidOperationException($"SET-UP MISS: the block at {c} still stands");
        }
        // Where a container stands: the middle of each cell it fills. Its bag lies in one of them.
        List<Vector3> Cells(Int3 c) => v.Structure.CellsOf(c, v.Structure.Get(c)).Select(cell => v.ToWorld(StructureBridge.CellCenter(v.Structure, cell))).ToList();
        string Bag(List<Lootable> made, List<Vector3> at, Bill want) => made.Count != 1 ? $"{made.Count} bags, of {InBags(made).Total} items of {want.Total}"
            : Differs(made[0].Storage.Contents, want) is { } wrong ? wrong
            : at.Min(made[0].Position.DistanceTo) is var off && off > HalfAcross ? $"{off:F2} m from the nearest cell it filled" : null;

        // The half full one replaced by a bigger one where it stands: its things in that, nothing let go.
        var (big, bigger) = LivingTest.At(v.Structure, Zone.Data.Catalogue.Type("container-t2"), B, Orientations.Identity);
        v.Structure.Set(big, bigger);
        v.ApplyEdits();
        rule.Parts = rule.Parts.Select(p => p.At == B ? (big, (double)Zone.Data.Catalogue.Type("container-t2").Storage, p.Held) : p).ToList();
        foreach (int x in _drive.Wait(3)) yield return x;
        List<Lootable> dropped = NewBags();
        wrong = Apart(v, rule);
        Check(wrong == null && dropped.Count == 0, $"a container replaced by a bigger one where it stands keeps what was in it, and nothing is set down ({on}: {wrong ?? "every container's own"}, {dropped.Count} bags)");

        List<Vector3> stood = Cells(A);
        foreach (int x in ShotAway(A)) yield return x;
        dropped = NewBags();
        string bag = Bag(dropped, stood, rule.In(A));
        Check(bag == null, $"a full container destroyed leaves one bag where it stood, holding exactly what was in it ({on}: {bag ?? $"{rule.In(A).Total} items"})");
        double age = InBags(dropped).SpentOf(Food);
        Check(InBags(dropped)[Food] == 30 && Math.Abs(age - Fresh) < 0.01, $"and its food is as old after being put away as it was before, whatever lay in another container ({on}: {InBags(dropped)[Food]} of 30, {age:F3} spent, {Fresh} when put in)");
        foreach (int x in ShotAway(C)) yield return x;
        dropped = NewBags();
        Check(dropped.Count == 0, $"an empty container destroyed drops nothing ({on}: {dropped.Count} bags, {InBags(dropped).Total} items)");

        // The half full one taken down with the Sleeper tool's own removal: its contents where it stood, the block itself in the pack.
        stood = Cells(big);
        int packed = pack.Count("container-t2");
        _game.Builder.Remove(v, big);
        foreach (int x in _drive.Wait(3)) yield return x;
        dropped = NewBags();
        bag = Bag(dropped, stood, rule.In(big));
        Check(bag == null && pack.Count("container-t2") == packed + 1, $"a container taken down with the Sleeper tool leaves one bag where it stood, holding exactly what was in it ({on}: {bag ?? $"{rule.In(big).Total} items"}, {pack.Count("container-t2") - packed} container in the pack)");

        // The outrigger cut off.
        Bill aboard = rule.In(D).Clone().Add(rule.In(E));
        var stands = Zone.Vessels.ToHashSet();
        foreach (int x in ShotAway(Joint)) yield return x;
        Vessel piece = Zone.Vessels.FirstOrDefault(w => !stands.Contains(w));
        dropped = NewBags();
        string cut = piece == null ? "no piece came off" : Differs(piece.Storage.Contents, aboard);
        Check(cut == null && dropped.Count == 0 && v.Storage.IsEmpty, $"a piece cut off with a container on it keeps exactly what is in it, and the rest keeps none of it ({on}: {cut ?? $"{aboard.Total} items"}, {v.Storage.Contents.Total} left on the {on}, {dropped.Count} bags)");
        if (piece != null) foreach (int x in Looted(piece, on, aboard)) yield return x;
        Bill after = InBags(ours).Add(v.Storage.Contents).Add(piece?.Storage.Contents ?? new Bill()).Add(_taken);
        Check(after.Equals(before), $"what the structure, its piece and the bags hold comes to what it held at the start ({on}: {after.Total} items of {before.Total})");

        Zone.Remove(v);
        if (piece != null) Zone.Remove(piece);
        foreach (Lootable b in ours) b.Storage.TryTake(b.Storage.Contents);
        foreach (int x in _drive.Wait(5)) yield return x;
    }
    /// <summary>What the sleeper took out of the cut off piece's containers.</summary>
    Bill _taken = new();

    /// <summary>A piece with no core, where it came to rest: E on one of its containers opens them all as one, and its things come out of it into the pack.</summary>
    IEnumerable<int> Looted(Vessel piece, string on, Bill aboard)
    {
        foreach (int x in _drive.Wait(120)) yield return x;
        Vector3 at = piece.ToWorld(StructureBridge.BlockCenter(piece.Structure, D, piece.Structure.Get(D)));
        foreach (int x in StandAt(_game, at + new Vector3(-2.4f, 0f, 0f))) yield return x;
        foreach (int x in _drive.LookAt(at, 20)) yield return x;
        Game.Game.Aimed aim = _game.Aim();
        if (aim.Kind != Game.Game.UseKind.Container) throw new InvalidOperationException($"SET-UP MISS: the look at the piece's container meets {aim.Kind} at {at}, from {_game.Survivor.WorldEye()}");
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(5)) yield return x;
        ItemGrid open = _game.Opened?.Grid;
        string wrong = piece.Structure.Core != null ? "it has a core" : open == null ? "nothing opened" : Differs(open.Storage, aboard);
        string most = aboard.OrderByDescending(kv => rule(kv.Key)).First().Key;
        double rule(string id) => Math.Min(aboard[id], 40) + (piece.Storage.Parts.Count(p => p.Count(id) > 0) - 1) * 1000; // (one lying in both containers, if any does)
        int had = _game.Pack.Storage.Count(most), moved = open?.Storage.MoveTo(_game.Pack.Storage, most, 40) ?? 0;
        _taken = open == null ? new Bill() : Bill.Of((most, moved));
        _game.Pack.Grid.Reconcile();
        Check(wrong == null && moved > 0 && _game.Pack.Storage.Count(most) == had + moved && piece.Storage.Count(most) == aboard[most] - moved,
            $"a piece cut off with no core is looted as one store, whichever of its containers is opened ({on}: {wrong ?? $"{open.Storage.Contents.Total + moved} items in {piece.Storage.Parts.Count} containers"}, {moved} {most} taken)");
        _game.Menu.Close();
        foreach (int x in _drive.Wait(5)) yield return x;
        _game.Pack.Storage.Remove(most, moved);
        _game.Pack.Grid.Reconcile();
    }
    /// <summary>A fabricator whose containers fill up as it works: held at the end of its run, set going again by what a sleeper takes out, then cancelled with no room and with some.</summary>
    IEnumerable<int> Waiting(bool ship, Vector3 spot)
    {
        const string Makes = "iron-bar", From = "iron-ore";
        string on = ship ? "ship" : "base", filler = Items.Items.Where(i => i.Id is not (Makes or From)).MinBy(i => i.VolumeSu).Id;
        foreach (int x in StandAt(_game, spot + new Vector3(0f, 0f, 14f))) yield return x;
        Vessel v = Stand(Plan(ship ? "Full holds" : "Full stores", ship, false), ship, spot);
        Constructor press = v.Machines[Press];
        SharedStorage store = v.Storage, pack = _game.Pack.Storage;
        v.Storage.Add(From, 200);
        void Full()
        {
            store.Add("stone", Math.Max(0, store.RoomFor("stone") - 2));
            store.Add(filler, store.RoomFor(filler));
        }
        // The run under way, its containers filled to the top behind it till it is held (or a minute has gone).
        IEnumerable<int> Held()
        {
            for (int i = 0; i < 60 * 60 && !press.Waits; i++)
            {
                v.Power.ChargeMJ = v.Power.CapacityMJ;
                if (press.Current != null) Full();
                yield return 0;
            }
            if (!press.Waits) throw new InvalidOperationException($"SET-UP MISS: the fabricator on the {on} never came to wait: {press.Status}, {store.FreeSu:F2} SU free");
        }
        Full();
        store.Remove(filler, 100);
        Job job = press.Order(Makes, 40).Job;
        foreach (int x in Held()) yield return x;
        int made = store.Count(Makes), ore = store.Count(From);
        Bill took = press.InWork;
        foreach (int x in _drive.Wait(90)) yield return x;
        bool waited = press.Waits && !v.Works(Press, v.Structure.Get(Press)) && store.Count(Makes) == made && store.Count(From) == ore && press.InWork.Equals(took) && took[From] > 0 && press.Status == "STORAGE FULL";
        string stood = $"{press.Status}, {store.Count(Makes) - made} made, {press.InWork} held";
        int out_ = store.MoveTo(pack, "stone", 6);
        for (int i = 0; i < 60 * 20 && store.Count(Makes) == made; i++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            yield return 0;
        }
        Check(waited && out_ > 0 && store.Count(Makes) > made, $"a fabricator with no room for what it makes holds its run at the end, and finishes it once a sleeper takes something out ({on}: {stood}; {out_} stone out, {store.Count(Makes) - made} {Makes} made)");

        // Cancelled with no room anywhere: what its run took is by it, in a bag.
        foreach (int x in Held()) yield return x;
        took = press.InWork;
        Bill before = store.Contents;
        var known = Zone.Loot.All.ToHashSet();
        press.Cancel(job);
        yield return 0;
        List<Lootable> bags = Zone.Loot.All.Where(l => !known.Contains(l)).ToList();
        Vector3 by = v.ToWorld(StructureBridge.BlockCenter(v.Structure, Press, v.Structure.Get(Press)));
        Check(bags.Count == 1 && bags[0].Storage.Contents.Equals(took) && store.Contents.Equals(before) && bags[0].Position.DistanceTo(by) < 3f && !press.Busy,
            $"cancelled as it waits with no room anywhere, what its run took is in a bag by it ({on}: {bags.Count} bags with {(bags.Count > 0 ? bags[0].Storage.Contents : new Bill())} of {took}, {(bags.Count > 0 ? bags[0].Position.DistanceTo(by) : 0):F1} m from it)");

        // Cancelled with room: back in its containers, and nothing beside.
        store.Remove(filler, 100);
        ore = store.Count(From);
        job = press.Order(Makes, 4).Job;
        foreach (int x in Held()) yield return x;
        store.Remove(filler, 100);
        store.MoveTo(pack, "stone", 6);
        known = Zone.Loot.All.ToHashSet();
        took = press.InWork;
        press.Cancel(job);
        yield return 0;
        Check(!took.IsEmpty && store.Count(From) == ore && press.InWork.IsEmpty && Zone.Loot.All.All(known.Contains), $"and with room it is back in its containers, once ({on}: {store.Count(From)} {From} of {ore}, {took} held)");

        Zone.Remove(v);
        foreach (Lootable b in bags) b.Storage.TryTake(b.Storage.Contents);
        pack.Remove("stone", pack.Count("stone"));
        _game.Pack.Grid.Reconcile();
        foreach (int x in _drive.Wait(5)) yield return x;
    }
}
