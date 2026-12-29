using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Items;
using Slice.Player;

namespace Slice.Vessels;

/// <summary>
/// A personal locker's contents in play (owner: "personal lockers per player"; DESIGN.md, Storage and logistics): a storage of its
/// own, its type's SU, outside its structure's one shared storage, so no constructor, replicator, repair or turret draws from it and
/// the structure's total never counts it; opened as a grid. Its block's record holds it (<see cref="BlockRecord.Held"/>), so it goes
/// wherever the block goes; read as a record's contents it is what it holds, with its stacks' ages (<see cref="IAged"/>).
/// </summary>
public sealed class LockerHold : IEnumerable<KeyValuePair<string, int>>, IAged
{
    public double SpentOf(string id) => Storage.SpentOf(id);

    public LockerHold(ItemCatalogue items, double su, int[] grid, Func<double> clock) =>
        Grid = new ItemGrid(new SharedStorage(items, "Locker", su) { Clock = clock }, Math.Max(4, grid[0]), Math.Max(3, grid[1]), growable: true);

    public ItemGrid Grid { get; }
    public SharedStorage Storage => Grid.Storage;

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => Storage.Contents.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed partial class Vessel
{
    /// <summary>
    /// Whose the locker anchored here is: a sleeper's ID; while the start bunker's locker waits for the sleeper who will wake in its
    /// pod, that pod's ID (held for them, <see cref="Slice.Game.Game.AddSleeper"/>); 0 for nobody's, which opens to anyone.
    /// </summary>
    public ulong OwnerOf(Int3 anchor) => Structure.RecordAt(anchor).Owner;

    /// <summary>Whether the locker anchored here opens to a sleeper: nobody's opens to anyone, a sleeper's only to them.</summary>
    public bool OpensTo(Int3 anchor, Sleeper who) => OwnerOf(anchor) is var owner && (owner == 0 || owner == who?.Id);

    /// <summary>The locker anchored here made someone's (0, nobody's), what it holds kept.</summary>
    public void Own(Int3 anchor, ulong owner) => Structure.SetRecord(anchor, Structure.RecordAt(anchor) with { Owner = owner });

    /// <summary>The contents of the locker anchored here, in play (made from its record's the first time); null for no locker.</summary>
    public LockerHold Hold(Int3 anchor)
    {
        if (!Structure.TryGet(anchor, out Block b) || b.IsFiller || !Structure.TypeOf(b).HoldsOwn) return null;
        BlockRecord r = Structure.RecordAt(anchor);
        if (r.Held is LockerHold hold) return hold;
        hold = new LockerHold(Zone.Data.Items, Structure.TypeOf(b).Storage, Zone.Data.Rules.Containers.Corpse, Zone.Game?.ClockNow);
        Bill was = r.Held != null ? Zone.Data.Items.Still(new Bill(r.Held)) : new Bill();
        Bill refused = hold.Storage.AddAll(was);
        hold.Grid.Reconcile();
        Structure.SetRecord(anchor, r with { Held = hold });
        SetDown(refused, anchor, r.Owner); // what no longer fits it (never lost)
        return hold;
    }

    /// <summary>
    /// Things put in the locker anchored here (a sleeper's starting kit); what doesn't fit, or all of it with no locker standing there,
    /// set down at its cell as the owner's (never lost).
    /// </summary>
    public void Stow(Int3 anchor, Bill items, ulong owner)
    {
        Bill refused = items;
        if (Hold(anchor) is LockerHold hold)
        {
            refused = hold.Storage.AddAll(items);
            hold.Grid.Reconcile();
        }
        SetDown(refused, anchor, owner);
    }

    /// <summary>The store the container, fridge or locker anchored here is of, and its own part of it; null where none stands.</summary>
    (SharedStorage Store, StoragePart Part)? HoldAt(Int3 anchor) =>
        Hold(anchor) is { } own ? (own.Storage, own.Storage.Parts[0]) : Structure.RecordAt(anchor).Held is StoragePart { Store: { } store } part ? (store, part) : null;

    /// <summary>How many units of an item go in the hold anchored here (<see cref="PutIn"/>), or, with none there or no room in it, in its shared storage.</summary>
    public int RoomIn(Int3? anchor, string id)
    {
        if (anchor is Int3 at && HoldAt(at) is var (store, part) && Math.Min(store.RoomFor(id), part.Fits(Zone.Data.Items.Item(id))) is > 0 and int n) return n;
        return Storage.RoomFor(id);
    }

    /// <summary>
    /// Cargo a blueprint comes with put in the hold anchored here, a container, a fridge or a locker, and what it has no room for (or all of it, with
    /// none there) in its shared storage; returns what no room was found for, with its ages.
    /// </summary>
    public Bill PutIn(Int3? anchor, Bill items)
    {
        if (anchor is Int3 at && HoldAt(at) is var (store, part))
        {
            items = store.AddAll(items, part);
            if (store != Storage && store != ColdStore) Hold(at).Grid.Reconcile();
        }
        return items.IsEmpty ? items : Storage.AddAll(items);
    }

    /// <summary>Everything its lockers hold, with its ages: their own, never its shared storage's or its cold store's.</summary>
    public Bill InLockers()
    {
        var all = new Bill();
        foreach (var (cell, b) in Structure.Devices())
            if (Structure.TypeOf(b).HoldsOwn && Structure.RecordAt(cell).Held is { } held) all.Add(new Bill(held));
        return all;
    }

    /// <summary>
    /// Its lockers' contents and faces in play, as it is set down and after every edit; what a locker, a container or a fridge taken down, destroyed or
    /// replaced held (its structure's <see cref="Structure.Dropped"/>) is set down where it stood: a locker's as its owner's
    /// (<see cref="Lootables.Spill"/>), a container's or a fridge's in a bag of its own, under its structure's claim. Never deleted, never put in shared storage.
    /// </summary>
    void RefreshLockers(Node3D at)
    {
        foreach (var (anchor, record) in Structure.Dropped)
        {
            if (record.Held is StoragePart or Bill)
            {
                if (new Bill(record.Held) is { IsEmpty: false } cargo)
                    Zone.Loot.Kept(cargo, ToWorld(StructureBridge.CellCenter(Structure, anchor)), Structure.Claim, null, 0);
                continue;
            }
            var items = new Bill(record.Held);
            if (record.Held is LockerHold gone && gone.Storage.TryTake(items)) gone.Grid.Reconcile(); // emptied: a grid still open on it shows nothing to take twice
            SetDown(items, anchor, record.Owner);
        }
        Structure.Dropped.Clear();
        var present = new HashSet<Int3>();
        _holds.Clear();
        foreach (var (cell, b) in Structure.Devices())
        {
            if (!Structure.TypeOf(b).HoldsOwn) continue;
            _holds.Add(cell);
            if (Structure.RecordAt(cell).Held != null) Hold(cell); // (furniture nobody has opened has no store yet: a town is full of it)
            if (!Structure.TypeOf(b).IsLocker) continue;
            present.Add(cell);
            if (!_lockerFaces.ContainsKey(cell)) _lockerFaces[cell] = LockerFace.On(this, cell, at);
        }
        foreach (Int3 gone in _lockerFaces.Keys.Where(c => !present.Contains(c)).ToList())
        {
            _lockerFaces[gone].QueueFree();
            _lockerFaces.Remove(gone);
        }
    }

    /// <summary>Where its blocks that hold things of their own are anchored (its lockers), as of its last edit.</summary>
    readonly List<Int3> _holds = new();

    /// <summary>What on it has food in it now, by where it is anchored: each of its containers, lockers and fridges.</summary>
    public IEnumerable<(StoragePart Store, Int3 Anchor)> FoodStores()
    {
        foreach (SharedStorage store in new[] { Storage, ColdStore })
            if (store.Spoils)
                foreach (StoragePart p in store.Parts)
                    if (p.Spoils) yield return (p, new Int3(p.At.X, p.At.Y, p.At.Z));
        foreach (Int3 cell in _holds)
            if (Structure.RecordAt(cell).Held is LockerHold { Storage.Spoils: true } hold) yield return (hold.Storage.Parts[0], cell);
    }

    /// <summary>
    /// The rate food in one of its stores (<see cref="FoodStores"/>) ages at now (F36), by the temperature where it stands: a container's
    /// or a locker's by its own cells'; a fridge's by its cold while it works (whole, the structure powered) or by its place's, whichever is
    /// slower. As it was for one no longer there.
    /// </summary>
    public double FoodRate(StoragePart store, Int3 anchor)
    {
        if (!Structure.TryGet(anchor, out Block b)) return store.Rate;
        BlockType type = Structure.TypeOf(b);
        double there = RateAt(anchor, b);
        return type.Cold > 0 && !b.Broken && Powered ? Math.Min(type.Cold, there) : there;
    }

    /// <summary>The sealed room a block of it stands in, or null: its own cells', or, for one solid to air (a container), the one a face of it is in.</summary>
    Room SealedRoomOf(Int3 anchor, Block b)
    {
        if (b.IsEmpty) return null;
        List<Int3> cells = Footprint.Cells(anchor, Structure.TypeOf(b), b.Rot).ToList();
        foreach (Int3 c in cells)
            if (Rooms.At(c) is { Sealed: true } room) return room;
        foreach (Int3 c in cells)
        foreach (Dir d in Dirs.All)
            if (Rooms.At(c + d.Vec()) is { Sealed: true } room) return room;
        return null;
    }

    /// <summary>The rate food ages at in a block of it (slice.json food): by its sealed room's air, or the outside's there, as a sleeper there feels it.</summary>
    double RateAt(Int3 cell, Block b)
    {
        // (A structure with no core and no air held has none of its own: its rooms are the outside's, as TickAir has them.)
        if ((Structure.Core != null || _air.Count > 0) && AirOf(SealedRoomOf(cell, b)) is { } air) return Zone.Data.Rules.Food.RateAt(air.Temperature);
        Vector3 at = ToWorld(StructureBridge.CellCenter(Structure, cell));
        return Zone.Data.Rules.Food.RateAt(Zone.OutsideC(new SurvivalVitals.Model.Pos(at.X, at.Y, at.Z), _airAt, out _));
    }

    /// <summary>Its lockers' faces (their marks and lamps), by anchor: one for each locker block on it.</summary>
    readonly Dictionary<Int3, LockerFace> _lockerFaces = new();

    /// <summary>The face of the locker anchored here (its marks and lamp), or null.</summary>
    public LockerFace FaceOf(Int3 anchor) => _lockerFaces.GetValueOrDefault(anchor);

    /// <summary>A locker's things set down at its cell: its sleeper's, under the Sleepers' claim; nobody's, under its structure's.</summary>
    void SetDown(Bill items, Int3 anchor, ulong owner)
    {
        if (items.IsEmpty) return;
        Sleeper sleeper = owner == 0 ? null : Zone.Game?.Sleepers.FirstOrDefault(s => s.Id == owner);
        Zone.Loot.Spill(items, ToWorld(StructureBridge.CellCenter(Structure, anchor)), sleeper != null ? GalHack.Claims.Claim.Sleepers : Structure.Claim, sleeper);
    }
}
