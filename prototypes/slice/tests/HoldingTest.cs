using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Items;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Furniture that looks as if it holds things holds them (T7.40; owner, 27 Dec: "Anything that looks like it can hold things should be able to
/// hold things"): every such piece, in every one of its styles, stood on a base on a fresh world. Each is opened with E at its front, filled to what its data
/// says and no further, weighs what it holds, keeps it through its structure's record, and gives it back when taken down or shot away.
///
/// The shortcuts, printed: the base set down whole, its furniture with it, and the things put in by hand.
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/HoldingTest.tscn
/// </summary>
public partial class HoldingTest : FocusScene
{
    const string Filler = "stone";

    protected override double WatchdogMinutes => 15;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Zone => _game.Zone;
    ItemCatalogue Items => _game.Zone.Data.Items;
    Sleeper A => _game.Local;

    /// <summary>A piece on the base: its type and style, where it is anchored, and the middle of its box and of its front in the base's cells.</summary>
    sealed record Stood(BlockType Type, string Style, Int3 At, N.Vector3 Middle, N.Vector3 Front);

    readonly List<Stood> _stood = new();

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _drive = Play.Drive;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the furniture, not the body");
        Made();
        Structure plan = Plan();
        Vector3 spot = Play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 16f);
        foreach (int x in StandAt(_game, spot + new Vector3(0f, 0f, 14f))) yield return x;
        Vessel v = Vessel.SpawnBase(Zone, plan, (spot + Vector3.Up * 0.8f).ToNumerics(), 0.4f);
        v.ClearGround();
        GD.Print($"  (set-up: a base set down whole with {_stood.Count} pieces on it)");
        A.Body.PlaceAboard(v, new N.Vector3(0f, 0.55f, -2f));
        foreach (int x in _drive.UntilSettled()) yield return x;
        int made = _stood.Count(p => v.Structure.RecordAt(p.At).Held != null);
        Check(made == 0, $"furniture nobody has opened keeps no store: {made} of {_stood.Count} pieces have one as the base stands");
        foreach (int x in Opened(v)) yield return x;
        foreach (int x in Kept(v, w => v = w)) yield return x;
        foreach (int x in Lost(v)) yield return x;
        foreach (int x in Overfull(v)) yield return x;
    }

    /// <summary>Each is a thing a player makes and unlocks, billed for itself.</summary>
    void Made()
    {
        List<BlockType> holds = Holders();
        string[] kinds = holds.Select(t => t.Function).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToArray();
        Check(kinds.SequenceEqual(new[] { "bin", "cabinet", "chest", "counter", "hob", "shelf", "sink" }), $"the furniture that holds things: {string.Join(", ", kinds)}");
        var off = holds.Where(t => Items.BlockItem(BuildingBridge.ItemBlockOf(t)) is not { Recipe: not null, Unlock: not null } || BuildingBridge.ItemBlockOf(t) == DecoCatalogue.UniversalBlock).Select(t => t.Id).ToList();
        Check(off.Count == 0, $"each of the {holds.Count} has an item of its own, a recipe and a place in the tech tree ({(off.Count == 0 ? "all" : "not " + string.Join(", ", off))})");
        GD.Print("  " + string.Join("; ", holds.Select(t => $"{t.Id} {t.Storage:F0} SU for {BuildingBridge.BillOf(Items, _bench ??= new Structure(Zone.Data.Catalogue), Building.Make(_bench, t))}")));
    }

    Structure _bench;

    List<BlockType> Holders() => HoldersOf(Zone.Data.Catalogue);
    static List<BlockType> HoldersOf(Catalogue cat) => cat.Types.Skip(1).Where(t => t.Living != null && t.HoldsOwn && !t.IsLocker).ToList();

    /// <summary>A deck with every piece in every style, their backs to a wall, a metre between them; islands stand clear of it.</summary>
    Structure Plan() => TestRows.Ours(PlanOf(Zone.Data.Catalogue, _stood));

    static Structure PlanOf(Catalogue cat, List<Stood> stood)
    {
        var s = new Structure(cat) { Name = "Stores", Mode = CoreMode.Base };
        var rows = HoldersOf(cat).SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => (Type: t, Style: k))).ToList();
        int wide = rows.Sum(r => r.Type.Size.X + 1) + 3, x0 = -wide / 2;
        for (int x = x0; x < x0 + wide; x++)
        {
            for (int z = -5; z <= 4; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            for (int y = 1; y <= 2; y++) s.Set(new Int3(x, y, 4), Building.Make(s, cat.Type("iron-plated")));
        }
        s.SetCore(new Int3(x0, 1, -4), Building.Make(s, cat.CoreType), Claim.Sleepers);
        int at = x0 + 2;
        foreach (var (t, k) in rows)
        {
            int rot = GreySheetTest.Facing(t);
            var (min, max) = Footprint.Box(t, rot);
            var low = new Int3(at, 1, 3 - (max.Z - min.Z));
            var (a, b) = LivingTest.At(s, t, low, rot, k * t.FormCount);
            if (Building.Place(s, a, b, Claim.None) is var why && why != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: {t.Id} at {low}: {why}");
            Int3 high = low + (max - min);
            var middle = new N.Vector3((low.X + high.X) / 2f, (low.Y + high.Y) / 2f, (low.Z + high.Z) / 2f);
            stood.Add(new Stood(t, t.Styles is { } styles ? styles[k].StyleId ?? "a" : "a", a, middle, middle with { Y = 0.8f, Z = low.Z - 0.5f }));
            at += max.X - min.X + 2;
        }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>The same deck for the backs' test to look at (BacksTest).</summary>
    internal static Structure RoomOf(Catalogue cat) => PlanOf(cat, new());

    string Name(Stood p) => $"{p.Type.Id} {p.Style}";

    /// <summary>E at the front of each opens it and nothing else; it takes what its data says, and refuses the next; and its structure weighs that much more.</summary>
    IEnumerable<int> Opened(Vessel v)
    {
        var shut = new List<string>();
        var off = new List<string>();
        double su = Items.Item(Filler).VolumeSu, kg = Items.Item(Filler).MassKg;
        foreach (Stood p in _stood)
        {
            A.Body.PlaceAboard(v, p.Front with { Y = 0.55f, Z = p.Front.Z - 0.9f });
            foreach (int x in _drive.Wait(10)) yield return x;
            foreach (int x in _drive.LookAt(v.ToWorld(p.Middle with { Y = 0.9f }), 20)) yield return x;
            foreach (int x in _drive.Wait(3)) yield return x;
            string prompt = _game.UsePrompt();
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in _drive.Wait(3)) yield return x;
            LockerHold hold = v.Structure.RecordAt(p.At).Held as LockerHold;
            if (hold == null || _game.Opened?.Grid != hold.Grid || !prompt.StartsWith("E  Open ")) shut.Add($"{Name(p)} (\"{prompt}\", {(_game.Opened == null ? "nothing" : "something else")} open)");
            _game.Menu.Close();
            foreach (int x in _drive.Wait(3)) yield return x;
            if (hold == null) continue;
            int fits = (int)((p.Type.Storage + 1e-9) / su);
            double mass = v.Body.Mass;
            int left = hold.Storage.AddAll(Bill.Of((Filler, fits + 1)))[Filler];
            foreach (int x in _drive.Wait(3)) yield return x;
            double heavier = v.Body.Mass - mass;
            if (left != 1 || hold.Storage.Count(Filler) != fits || Math.Abs(heavier - fits * kg) > 1 || v.Storage.Count(Filler) != 0)
                off.Add($"{Name(p)} took {hold.Storage.Count(Filler)} of {fits}, {heavier:F0} kg of {fits * kg:F0}");
            hold.Storage.TryTake(Bill.Of((Filler, fits - 5)));
            hold.Grid.Reconcile();
        }
        Check(shut.Count == 0, $"E at the front of every piece in every style opens it, and only it ({_stood.Count - shut.Count} of {_stood.Count}{(shut.Count == 0 ? "" : ": not " + string.Join(", ", shut.Take(5)))})");
        Check(off.Count == 0, $"each takes as much as its data says and no more, by itself, and weighs what it holds ({(off.Count == 0 ? "all" : string.Join("; ", off.Take(5)))})");
    }

    /// <summary>Its base kept by its record and put back: every piece holds what it held.</summary>
    IEnumerable<int> Kept(Vessel v, Action<Vessel> now)
    {
        Slice.Orbit.ZoneLedger.Placing kept = Slice.Worlds.WorldManager.PlacingOf(v, Zone);
        string record = Seeds.Record(v.Id);
        Slice.Orbit.Holder holder = _game.Worlds.Holders().First(h => h.Id == record);
        A.Body.PlaceOutside((v.ToWorld(new N.Vector3(0f, 0f, -9f)) + Vector3.Up * 1.5f).ToNumerics());
        Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
        Vessel back = Slice.Worlds.WorldManager.PutBack(Zone, record, kept, holder.Rest) ?? throw new InvalidOperationException("SET-UP MISS: the base was not put back");
        foreach (int x in _drive.Wait(10)) yield return x;
        var wrong = _stood.Where(p => back.Hold(p.At)?.Storage.Count(Filler) != 5).Select(Name).ToList();
        Check(wrong.Count == 0, $"its base kept by its record and put back, every piece holds what it held ({(wrong.Count == 0 ? "all" : "not " + string.Join(", ", wrong.Take(5)))})");
        now(back);
    }

    /// <summary>Half of them taken down, half shot away, by turns: what each held is set down where it stood, count for count.</summary>
    IEnumerable<int> Lost(Vessel v)
    {
        var wrong = new List<string>();
        for (int i = 0; i < _stood.Count; i++)
        {
            Stood p = _stood[i];
            Vector3 at = v.ToWorld(p.Middle);
            int Lying() => Zone.Loot.All.Where(l => l.Position.DistanceTo(at) < 60f).Sum(l => l.Storage.Contents[Filler]);
            int before = Lying();
            bool shot = i % 2 == 1;
            if (shot) v.Hits.Shot(p.At, v.Body.InParentPoint(p.Front * v.Structure.Grid.CellSize), GalHack.Physics.MathX.Rotate(v.Body.InParentRotation, N.Vector3.UnitZ), 1e6f, DamageType.Kinetic);
            else _game.Builder.Remove(v, p.At);
            foreach (int x in _drive.Wait(12)) yield return x;
            int out_ = Lying() - before;
            if (v.Structure.Has(p.At) || out_ != 5) wrong.Add($"{Name(p)} {(shot ? "shot away" : "taken down")}: {(v.Structure.Has(p.At) ? "still there" : $"{out_} of 5")}");
        }
        Check(wrong.Count == 0, $"taken down or shot away, each gives back all it held, set down where it stood ({_stood.Count - wrong.Count} of {_stood.Count}{(wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong.Take(5)))})");
    }

    /// <summary>A locker kept from when one held more (2000 SU, before the storage review of 27 Dec): it keeps what fits it now, and the rest is set down beside it.</summary>
    IEnumerable<int> Overfull(Vessel v)
    {
        Structure s = v.Structure;
        BlockType type = s.Catalogue.Type("locker");
        var (a, b) = LivingTest.At(s, type, new Int3(_stood[0].At.X, 1, 3), GreySheetTest.Facing(type));
        Vector3 at = v.ToWorld(new N.Vector3(a.X, a.Y, a.Z) * s.Grid.CellSize);
        int Lying() => Zone.Loot.All.Where(l => l.Position.DistanceTo(at) < 60f).Sum(l => l.Storage.Contents[Filler]);
        int before = Lying(), had = (int)(2000 / Items.Item(Filler).VolumeSu), fits = (int)((type.Storage + 1e-9) / Items.Item(Filler).VolumeSu);
        string why = _game.Builder.Restore(v, a, b, s.MaxHp(b));
        if (why != null) throw new InvalidOperationException($"SET-UP MISS: no locker at {a}: {why}");
        s.SetRecord(a, s.RecordAt(a) with { Held = Bill.Of((Filler, had)) });
        int kept = v.Hold(a)?.Storage.Count(Filler) ?? -1;
        foreach (int x in _drive.Wait(10)) yield return x;
        int beside = Lying() - before;
        Check(fits < had && kept == fits && kept + beside == had, $"a locker holding {had} from when it held more keeps {kept} of the {fits} that fit it and sets the rest down, none lost ({beside} beside it)");
        // A fridge keeps all it held, past its room (as it does food that takes more once it has turned), and takes nothing more till there is some.
        Structure cold = new(s.Catalogue) { Name = "Old fridges", Mode = CoreMode.Base };
        for (int x = -2; x <= 2; x++) for (int z = -1; z <= 1; z++) cold.Set(new Int3(x, 0, z), Building.Make(cold, s.Catalogue.Type("iron-plated")));
        cold.SetCore(new Int3(-2, 1, 0), Building.Make(cold, s.Catalogue.CoreType), Claim.Sleepers);
        var over = new List<string>();
        int sum = 0;
        foreach (var (id, x, was) in new[] { ("fridge", 0, 600), ("refrigeration", 2, 1200) })
        {
            var (at0, block) = LivingTest.At(cold, s.Catalogue.Type(id), new Int3(x, 1, 0), GreySheetTest.Facing(s.Catalogue.Type(id)));
            if (Building.Place(cold, at0, block, Claim.None) is var no && no != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: {id}: {no}");
            int n = (int)(was / Items.Item(Filler).VolumeSu);
            cold.SetRecord(at0, cold.RecordAt(at0) with { Held = Bill.Of((Filler, n)) });
            sum += n;
            if (n * Items.Item(Filler).VolumeSu <= s.Catalogue.Type(id).Storage) over.Add($"{id} still has room for {n}");
        }
        cold.DirtyChunks.Clear();
        Vessel old = Vessel.SpawnBase(Zone, TestRows.Ours(cold), v.ToWorld(new N.Vector3(0f, 0.3f, -16f)).ToNumerics(), 0.4f);
        foreach (int x in _drive.Wait(10)) yield return x;
        int has = old.ColdStore.Count(Filler), took = 1 - old.ColdStore.AddAll(Bill.Of((Filler, 1)))[Filler];
        Check(over.Count == 0 && has == sum && took == 0, $"fridges holding {sum} from when they held more keep all {has}, and take no more till there is room ({took} more taken{(over.Count == 0 ? "" : "; " + string.Join(", ", over))})");
    }
}
