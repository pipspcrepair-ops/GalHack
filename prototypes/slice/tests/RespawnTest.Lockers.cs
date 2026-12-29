using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Player;
using Slice.Start;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using S = GalHack.Structures;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The personal locker (F8; owner: "personal lockers per player", "discrete from storage containers"): each sleeper's start locker in
/// the bunker theirs and sealed to the other; one built theirs, holding things of its own that its structure's constructor can't draw
/// and its shared storage never counts; its owner and contents carried through a cut-away section, its structure kept by its record
/// and put back, and set down as its owner's when it is taken down or destroyed; one placed from a blueprint the placer's and empty;
/// one nobody's open to anyone.
/// </summary>
public partial class RespawnTest
{
    IEnumerable<int> Lockers()
    {
        GD.Print("-- personal lockers: each sleeper's own, sealed to the other, kept on their block's record --");
        SurfaceZone world = _game.Zone;
        S.Catalogue cat = world.Data.Catalogue;
        Bunker bunker = _game.Bunker;
        Vessel ruin = bunker.Ruin;
        CryoPod pa = _game.PodOf(A), pb = _game.PodOf(_b);
        _game.CloseContainer();

        // E at B's start locker, from A: sealed to A, its prompt says so, and nothing opens; E at A's own opens it, the door shut.
        var seen = new List<string>();
        foreach (var (pod, mine) in new[] { (pb, false), (pa, true) })
        {
            S.Int3 start = Bunker.LockerOf(pod);
            A.Body.PlaceOutside(TestRows.LockerStand(ruin, start).ToNumerics());
            foreach (int x in Ticks(4)) yield return x;
            foreach (int x in _drive.LookAt(TestRows.LockerDoor(ruin, start), 30)) yield return x;
            Game.Game.Aimed aim = _game.Aim();
            string prompt = _game.UsePrompt();
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in Ticks(2)) yield return x;
            bool opened = _game.Opened != null && _game.Opened.Grid == ruin.Hold(start)?.Grid;
            bool shut = ruin.Structure.TryGet(start, out S.Block b) && !b.Open;
            seen.Add($"{(mine ? "A's" : "B's")}: {aim.Kind}, \"{prompt}\", {(opened ? "opened" : "not opened")}, door {(shut ? "shut" : "open")}");
            bool right = mine ? aim.Kind == Game.Game.UseKind.Locker && prompt == "E  Open locker" && opened : aim.Kind == Game.Game.UseKind.Sealed && prompt == "LOCKER · SEALED" && !opened;
            Check(right && shut, mine
                ? $"E at A's own start locker opens its contents beside the bag, its door shut ({seen.Last()})"
                : $"B's start locker reads sealed to A and E opens nothing ({seen.Last()})");
            foreach (int x in _play.CloseMenu()) yield return x; // the inventory E opened takes the mouse
            foreach (int x in Ticks(2)) yield return x;
        }

        // Built: A's, empty; things put in it are its own, outside the shared storage its constructor works from.
        Vector3 spot = _play.FlatSpot(_game.Start, 45f, Rolled.Next(6), span: 10f);
        Vessel v = Base(spot);
        foreach (int x in StandAt(_game, spot + new Vector3(5f, 0f, 5f))) yield return x;
        double capacity = v.Storage.CapacitySu;
        S.Block fab = S.Building.Make(v.Structure, cat.Type("fabricator-t1"));
        var fabCell = new S.Int3(-1, 1, 0);
        string whyFab = _game.Builder.Restore(v, fabCell, fab, v.Structure.MaxHp(fab));
        var cell = new S.Int3(1, 1, -1);
        S.Block locker = S.Building.Make(v.Structure, cat.Type("locker"));
        string why = _game.Builder.Restore(v, cell, locker, v.Structure.MaxHp(locker));
        foreach (int x in Ticks(5)) yield return x;
        LockerHold hold = v.Hold(cell);
        Check(why == null && hold != null && v.OwnerOf(cell) == A.Id && hold.Storage.IsEmpty && hold.Storage.CapacitySu == cat.Type("locker").Storage && v.FaceOf(cell) is { } face && Refreshed(face).Marks != null
                && CountedMarks.Read(face.Marks) == A.Number && face.ShowsOpen,
            $"a locker A builds is A's, empty, {cat.Type("locker").Storage} SU of its own, A's number in marks and its lamp green to A ({why ?? "placed"}; owner {Owner(v.OwnerOf(cell))}, holding {hold?.Storage.UsedSu ?? -1} SU of {hold?.Storage.CapacitySu ?? -1}; marks {(v.FaceOf(cell)?.Marks is { } m ? CountedMarks.Read(m) : 0)} for A's {A.Number})");
        if (hold == null) yield break;
        var things = new Bill().Add("iron-bar", 7).Add("graphite", 3);
        hold.Storage.AddAll(things);
        hold.Grid.Reconcile();
        GalHack.Items.Production.Constructor maker = v.Machines.GetValueOrDefault(fabCell);
        var order = maker?.Order("iron-plate");
        foreach (int x in Ticks(30)) yield return x;
        Check(whyFab == null && maker != null && order?.Job != null && !maker.CanStart(order.Value.Job) && v.Storage.Count("iron-bar") == 0 && v.Storage.Count("graphite") == 0
                && v.Storage.CapacitySu == capacity && GalHack.Items.Bridge.BuildingBridge.StorageCapacity(v.Structure) == capacity && hold.Storage.Contents.Equals(things),
            $"what A puts in it is its own: the constructor on its structure can't draw it, and the shared storage neither holds nor counts it ({whyFab ?? "constructor placed"}; the order {(order?.Job == null ? "not queued" : maker.CanStart(order.Value.Job) ? "can start" : "can't start")}; shared {v.Storage.Count("iron-bar")} iron bar, {v.Storage.CapacitySu} SU of {capacity} before the locker; the locker {Items(hold.Storage.Contents)})");
        if (order?.Job != null) maker.Cancel(order.Value.Job);

        // Unowned: nobody's opens to anyone, no marks, its lamp green.
        v.Own(cell, 0);
        A.Body.PlaceOutside(TestRows.LockerStand(v, cell).ToNumerics());
        foreach (int x in Ticks(4)) yield return x;
        foreach (int x in _drive.LookAt(TestRows.LockerDoor(v, cell), 30)) yield return x;
        Game.Game.Aimed open = _game.Aim();
        Check(v.OpensTo(cell, A) && v.OpensTo(cell, _b) && open.Kind == Game.Game.UseKind.Locker && Refreshed(v.FaceOf(cell))?.Marks == null && v.FaceOf(cell).ShowsOpen,
            $"a locker nobody's opens to anyone, with no marks and its lamp green (A {v.OpensTo(cell, A)}, B {v.OpensTo(cell, _b)}; aimed {open.Kind}, {Met(v)}; marks {(v.FaceOf(cell)?.Marks == null ? "none" : "some")})");

        // B's (as if B built it), holding the things: sealed to A.
        v.Own(cell, _b.Id);
        Check(!v.OpensTo(cell, A) && v.OpensTo(cell, _b) && _game.Aim().Kind == Game.Game.UseKind.Sealed && CountedMarks.Read(Refreshed(v.FaceOf(cell)).Marks) == _b.Number && !v.FaceOf(cell).ShowsOpen,
            $"B's locker opens to B only: sealed to A, B's number in marks, its lamp red to A (aimed {_game.Aim().Kind})");

        // Placed from a blueprint by A: the copy's locker is the placer's and empty (a blueprint names no owner; it says what the locker held, and gives none of it unless it is asked for and paid).
        foreach (int x in StandAt(_game, _play.FlatSpot(_game.Start, 210f, Rolled.Next(6), span: 10f))) yield return x;
        string text = Slice.Construction.BlueprintLibrary.Text(v.Structure, "Locker base copy");
        S.Structure plan = S.Blueprint.Load(text, cat, out List<string> errors);
        Vessel copy = null;
        string whyCopy = plan == null ? string.Join("; ", errors) : null;
        if (plan != null) foreach (int x in _play.PlaceWhole(plan, (placed, refused) => (copy, whyCopy) = (placed, refused))) yield return x;
        foreach (int x in Ticks(5)) yield return x;
        bool carries = text.Split('\n').Any(l => l.StartsWith("block ") && l.Contains(" owner=")), told = plan != null && plan.RecordAt(cell).Held is { } said && new Bill(said).Equals(things);
        Check(copy != null && !carries && told && copy.Hold(cell) is { } copied && copied.Storage.IsEmpty && copy.OwnerOf(cell) == A.Id,
            $"placed from a blueprint of B's locker, holding things, the locker is A's (the placer's) and empty ({(copy == null ? $"not placed: {whyCopy}" : $"owner {Owner(copy.OwnerOf(cell))}, holding {Items(copy.Hold(cell)?.Storage.Contents)}")}; the blueprint {(carries ? "NAMES AN OWNER" : "names no owner")} and {(told ? "says what it held" : "DOESN'T SAY WHAT IT HELD")})");
        if (copy != null) world.Remove(copy);
        v.Own(cell, A.Id);

        // Cut away: a locker of A's on an island held by one spar; the spar shot away, its section keeps the locker, A's, holding the same.
        Vector3 at = _play.FlatSpot(spot, 30f, Rolled.Next(6), span: 16f);
        GD.Print($"  (set-up: {Playthrough.Clearing(world, at, 8f)} trees and boulders felled round the island's base)");
        Vessel isle = Base(at, island: true);
        foreach (int x in StandAt(_game, at + new Vector3(-6f, 0f, 6f))) yield return x;
        var isleCell = new S.Int3(-1, 3, 1);
        string whyIsle = _game.Builder.Restore(isle, isleCell, locker, isle.Structure.MaxHp(locker));
        foreach (int x in Ticks(5)) yield return x;
        isle.Hold(isleCell)?.Storage.AddAll(things);
        Bill lying = Near(world, at, 12f);
        N.Vector3 hitAt = isle.Body.InParentPoint(StructureBridge.CellCenter(isle.Structure, Spar) - N.Vector3.UnitZ * 0.5f);
        isle.Hits.Shot(Spar, hitAt, GalHack.Physics.MathX.Rotate(isle.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, S.DamageType.Kinetic);
        foreach (int x in Ticks(120)) yield return x;
        Vessel cut = world.Vessels.FirstOrDefault(o => o != isle && o.Structure.TryGet(isleCell, out S.Block lb) && o.Structure.TypeOf(lb).IsLocker);
        Check(whyIsle == null && cut != null && !isle.Structure.Has(isleCell) && cut.OwnerOf(isleCell) == A.Id && cut.Hold(isleCell)?.Storage.Contents.Equals(things) == true
                && Near(world, at, 12f).Minus(lying).IsEmpty,
            $"a locker on a section cut away goes with it, still A's and holding the same, nothing set down ({whyIsle ?? "placed"}; {(cut == null ? "no section holds it" : $"on {cut.Name}, owner {Owner(cut.OwnerOf(isleCell))}, holding {Items(cut.Hold(isleCell)?.Storage.Contents)}")})");

        // Kept by its record and put back (the ledger's path): the locker still A's, holding the same; its shared storage just its own.
        v.Storage.Add("stone", 4);
        Bill shared = v.Storage.Contents;
        foreach (int x in StandAt(_game, spot + new Vector3(6f, 0f, 6f))) yield return x;
        Slice.Orbit.ZoneLedger.Placing kept = Slice.Worlds.WorldManager.PlacingOf(v, world);
        string record = Slice.Game.Seeds.Record(v.Id);
        Slice.Orbit.Holder holder = _game.Worlds.Holders().First(h => h.Id == record);
        Bill items = holder.Items;
        world.Remove(v);
        foreach (int x in Ticks(5)) yield return x;
        Vessel back = Slice.Worlds.WorldManager.PutBack(world, record, kept, holder.Rest);
        foreach (int x in Ticks(10)) yield return x;
        Check(back != null && back.OwnerOf(cell) == A.Id && back.Hold(cell)?.Storage.Contents.Equals(things) == true && back.Storage.Contents.Equals(shared)
                && items.Equals(shared.Clone().Add(things)),
            $"its structure kept by its record and put back, the locker is still A's, holding the same, and its shared storage holds just its own (the ledger counted {Items(items)}; back: {(back == null ? "not" : $"owner {Owner(back.OwnerOf(cell))}, the locker {Items(back.Hold(cell)?.Storage.Contents)}, shared {Items(back.Storage.Contents)}")})");
        if (back == null) yield break;

        // Taken down holding things: every one comes out as A's, set down where it stood, none in shared storage.
        Vector3 where = TestRows.Centre(back, cell);
        Bill before = Near(world, where);
        _game.Builder.Remove(back, cell);
        foreach (int x in Ticks(10)) yield return x;
        Bill out1 = Near(world, where).Minus(before);
        Check(!back.Structure.Has(cell) && out1.Equals(things) && back.Storage.Contents.Equals(shared) && Loose(world, A).All(l => l.Claim.Ours),
            $"taken down holding things, every one comes out as A's, set down where it stood, count for count; none goes to shared storage (A's bags there gained {Items(out1)}, of {Items(things)}; shared {Items(back.Storage.Contents)})");

        // Destroyed holding things: the same.
        var hitCell = new S.Int3(1, 1, 1);
        string whyHit = _game.Builder.Restore(back, hitCell, locker, back.Structure.MaxHp(locker));
        foreach (int x in Ticks(5)) yield return x;
        back.Hold(hitCell)?.Storage.AddAll(things);
        where = TestRows.Centre(back, hitCell);
        before = Near(world, where);
        back.Hits.Shot(hitCell, back.Body.InParentPoint(StructureBridge.CellCenter(back.Structure, hitCell)), GalHack.Physics.MathX.Rotate(back.Body.InParentRotation, -N.Vector3.UnitZ), 1e6f, S.DamageType.Kinetic);
        foreach (int x in Ticks(30)) yield return x;
        Bill out2 = Near(world, where).Minus(before);
        Check(whyHit == null && !back.Structure.Has(hitCell) && out2.Equals(things),
            $"destroyed holding things, every one comes out as A's where it stood, count for count ({whyHit ?? "placed"}; A's bags there gained {Items(out2)}, of {Items(things)})");

        world.Remove(back);
        world.Remove(isle);
        if (cut != null) world.Remove(cut);
        foreach (int x in Ticks(5)) yield return x;
    }

    /// <summary>What A's look meets: the collider, where (the structure's frame), and its cell's block.</summary>
    string Met(Vessel v)
    {
        Vector3 feet = v.Body.InParentToLocal(A.Body.WorldFeet.ToNumerics()).ToGodot(), look = v.Body.InParentToLocal((A.Body.WorldEye() + A.Body.WorldLook()).ToNumerics()).ToGodot() - v.Body.InParentToLocal(A.Body.WorldEye().ToNumerics()).ToGodot();
        string from = $"A's feet at {feet.X:F2} {feet.Y:F2} {feet.Z:F2}, looking {look.X:F2} {look.Y:F2} {look.Z:F2}";
        if (!_game.Zone.Look(A.Body, 6f, Mask.Use, out Slice.Game.LookHit hit)) return $"{from}; the look meets nothing";
        string col = hit.Collider is CollisionObject3D c ? $"{c.Name} layer {c.CollisionLayer:X}" : hit.Collider?.GetType().Name ?? "none";
        Vector3 local = v.Body.InParentToLocal(hit.Point.ToNumerics()).ToGodot();
        return $"{from}; the look meets {col} at {local.X:F2} {local.Y:F2} {local.Z:F2}, {hit.Distance:F2} m, {(hit.Vessel == v ? "the base" : hit.Vessel?.Name ?? "no vessel")} cell {hit.Cell}";
    }

    LockerFace Refreshed(LockerFace f)
    {
        f?.Refresh();
        return f;
    }

    string Owner(ulong owner) => owner == 0 ? "nobody" : owner == A.Id ? "A" : owner == _b?.Id ? "B" : $"{owner:x}";

    static string Items(Bill b) => b == null ? "nothing" : b.IsEmpty ? "nothing" : string.Join(", ", b.Select(kv => $"{kv.Value} {kv.Key}"));

    /// <summary>What A's bags (the Sleepers' claim, labelled A's) within reach of a point hold together (a spill joins a bag of the same label lying near).</summary>
    Bill Near(SurfaceZone world, Vector3 at, float reach = 4f)
    {
        var all = new Bill();
        foreach (Lootable l in Loose(world, A).Where(l => l.Claim.Ours && l.Position.DistanceTo(at) < reach)) all.Add(l.Storage.Contents);
        return all;
    }

    /// <summary>The bags lying in a world labelled as a sleeper's.</summary>
    static IEnumerable<Lootable> Loose(SurfaceZone world, Sleeper s) => world.Loot.All.Where(l => l.Kind == LootKind.Bag && l.Owner == s);
}
