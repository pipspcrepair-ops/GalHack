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
/// wherever the block goes; read as a record's contents it is what it holds, with its stacks' ages (<see cref="IAged"/>). A fridge holds
/// its things the same way (F36: <see cref="BlockType.HoldsOwn"/>), anyone's to open, its food ageing slower while it works or where it is cold.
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

    /// <summary>Everything its lockers and fridges hold, with its ages: their own, never its shared storage's.</summary>
    public Bill InLockers()
    {
        var all = new Bill();
        foreach (var (cell, b) in Structure.Devices())
            if (Structure.TypeOf(b).HoldsOwn && Structure.RecordAt(cell).Held is { } held) all.Add(new Bill(held));
        return all;
    }

    /// <summary>
    /// Its lockers' contents and faces in play, as it is set down and after every edit; what a locker taken down, destroyed or replaced held
    /// (its structure's <see cref="Structure.Dropped"/>) is set down where it stood as its owner's, by the path any container's
    /// overflow takes (<see cref="Lootables.Spill"/>): never deleted, never put in shared storage.
    /// </summary>
    void RefreshLockers(Node3D at)
    {
        foreach (var (anchor, record) in Structure.Dropped)
        {
            var items = new Bill(record.Held);
            if (record.Held is LockerHold gone && gone.Storage.TryTake(items)) gone.Grid.Reconcile(); // emptied: a grid still open on it shows nothing to take twice
            SetDown(items, anchor, record.Owner);
        }
        Structure.Dropped.Clear();
        var present = new HashSet<Int3>();
        _holds.Clear();
        _containers.Clear();
        foreach (var (cell, b) in Structure.Devices())
        {
            if (Structure.TypeOf(b).IsContainer) _containers.Add(cell);
            if (!Structure.TypeOf(b).HoldsOwn) continue;
            Hold(cell);
            _holds.Add(cell);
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

    /// <summary>Where its blocks that hold things of their own are anchored (its lockers and fridges), as of its last edit.</summary>
    readonly List<Int3> _holds = new();

    /// <summary>Where its containers are anchored, broken ones too, as of its last edit.</summary>
    readonly List<Int3> _containers = new();

    /// <summary>Its stores with food in them now: its shared storage, and each locker and fridge by where it is anchored.</summary>
    public IEnumerable<(SharedStorage Store, Int3 Anchor)> FoodStores()
    {
        if (Storage.Spoils) yield return (Storage, default);
        foreach (Int3 cell in _holds)
            if (Hold(cell) is { Storage.Spoils: true } hold) yield return (hold.Storage, cell);
    }

    /// <summary>
    /// The rate food in one of its stores (<see cref="FoodStores"/>) ages at now (F36), by the temperature where it stands: a locker's by
    /// its own cell's; a fridge's by its cold while it works (whole, the structure powered) or by its place's, whichever is slower; its
    /// shared storage's by its containers' (<see cref="StorageRate"/>). As it was for a locker no longer there.
    /// </summary>
    public double FoodRate(SharedStorage store, Int3 anchor)
    {
        if (store == Storage) return StorageRate();
        if (!Structure.TryGet(anchor, out Block b)) return store.Rate;
        BlockType type = Structure.TypeOf(b);
        double there = RateAt(anchor, b);
        return type.Cold > 0 && !b.Broken && Powered ? Math.Min(type.Cold, there) : there;
    }

    /// <summary>
    /// The rate its shared storage's food ages at: the mean of its working containers', each by its room, as a stack lies in all of them
    /// alike, by the room each has; its core's with none. (One stock for them all until each holds its own, root-fix T3.3c.)
    /// </summary>
    double StorageRate()
    {
        double sum = 0, su = 0;
        foreach (Int3 cell in _containers)
        {
            if (!Structure.TryGet(cell, out Block b) || b.Broken) continue;
            double room = Structure.TypeOf(b).Storage;
            sum += room * RateAt(cell, b);
            su += room;
        }
        return su > 0 ? sum / su : RateAt(Structure.Core ?? default, Structure.Core is Int3 core && Structure.TryGet(core, out Block c) ? c : default);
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
