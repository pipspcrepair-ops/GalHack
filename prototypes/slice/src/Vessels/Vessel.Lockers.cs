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
/// wherever the block goes; read as a record's contents it is what it holds.
/// </summary>
public sealed class LockerHold : IEnumerable<KeyValuePair<string, int>>
{
    public LockerHold(ItemCatalogue items, double su, int[] grid) =>
        Grid = new ItemGrid(new SharedStorage(items, "Locker", su), Math.Max(4, grid[0]), Math.Max(3, grid[1]), growable: true);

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
        if (!Structure.TryGet(anchor, out Block b) || b.IsFiller || !Structure.TypeOf(b).IsLocker) return null;
        BlockRecord r = Structure.RecordAt(anchor);
        if (r.Held is LockerHold hold) return hold;
        hold = new LockerHold(Zone.Data.Items, Structure.TypeOf(b).Storage, Zone.Data.Rules.Containers.Corpse);
        Bill was = r.Held != null ? new Bill(r.Held) : new Bill();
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

    /// <summary>Everything its lockers hold: its own, never its shared storage's.</summary>
    public Bill InLockers()
    {
        var all = new Bill();
        foreach (var (cell, b) in Structure.Devices())
            if (Structure.TypeOf(b).IsLocker && Structure.RecordAt(cell).Held is { } held) all.Add(new Bill(held));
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
        foreach (var (cell, b) in Structure.Devices())
        {
            if (!Structure.TypeOf(b).IsLocker) continue;
            Hold(cell);
            present.Add(cell);
            if (!_lockerFaces.ContainsKey(cell)) _lockerFaces[cell] = LockerFace.On(this, cell, at);
        }
        foreach (Int3 gone in _lockerFaces.Keys.Where(c => !present.Contains(c)).ToList())
        {
            _lockerFaces[gone].QueueFree();
            _lockerFaces.Remove(gone);
        }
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
