using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using Slice.Surface;
using Slice.Vessels;
using Block = GalHack.Structures.Block;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Player;

/// <summary>
/// Mending a structure's block and paying for it as it fills (the Sleeper tool's repair cone, a mining laser's repair beam): a share
/// of its health costs that share of what it mends with (<see cref="BuildingBridge.MendedWith"/>: a device that still works, its common
/// materials), owed item by item and each item taken as soon as any of it is owed (so nothing is mended without the ingredients in hand,
/// and what is taken is used up before the next), from the first of the stores given that holds what is due. A broken device takes each
/// part it lost as its health comes to where that part is back in it (<see cref="BuildingBridge.MendsBroken"/>). Free in Creative.
/// </summary>
public sealed class Mending
{
    /// <summary>The world it mends in, read on every use (a sleeper or a vessel goes on to another world with it).</summary>
    readonly Func<SurfaceZone> _world;
    SurfaceZone _zone => _world();
    /// <summary>What the block being mended owes so far, item by item (below zero: paid ahead, an item's worth not yet used).</summary>
    readonly Dictionary<string, double> _owed = new(StringComparer.Ordinal);
    (Vessel, SInt3) _for;

    public Mending(Func<SurfaceZone> world) => _world = world;

    /// <summary>What setting a destroyed block back up at a share of its health takes (<see cref="BuildingBridge.Restores"/>; nothing in Creative).</summary>
    public Bill RestoreBill(Vessel v, SInt3 cell, Block b, byte lot, float share) =>
        _zone.Settings.Rules.Creative ? new Bill() : BuildingBridge.Restores(_zone.Data.Items, v.Structure, cell, b, lot, share);

    /// <summary>The first of <paramref name="stores"/> that holds a bill (the first of all when it is empty), or null.</summary>
    public SharedStorage Holding(Bill due, IReadOnlyList<SharedStorage> stores) => due.IsEmpty ? stores[0] : stores.FirstOrDefault(s => s.Has(due));

    /// <summary>What is due to mend a block by so many hit points now, and what it owes after.</summary>
    Bill Due(Vessel v, SInt3 cell, Block b, float hp, out Dictionary<string, double> next)
    {
        if (_for != (v, cell)) { _owed.Clear(); _for = (v, cell); }
        next = new Dictionary<string, double>(_owed, StringComparer.Ordinal);
        if (_zone.Settings.Rules.Creative) return new Bill();
        if (b.Broken) return BuildingBridge.MendsBroken(_zone.Data.Items, v.Structure, cell, hp);
        var due = new Bill();
        float share = hp / v.Structure.StatsOf(b).MaxHp;
        foreach (var (id, n) in BuildingBridge.MendedWith(_zone.Data.Items, v.Structure, cell, b))
        {
            double owed = next.GetValueOrDefault(id) + n * share; // below zero: paid ahead
            int whole = owed > 1e-4 ? (int)Math.Ceiling(owed - 1e-4) : 0; // (a hair of float drift is no new item)
            next[id] = owed - whole;
            if (whole > 0) due.Add(id, whole);
        }
        return due;
    }

    /// <summary>
    /// What mending a block by so many hit points lacks, the store nearest to holding it counted: what is due next, and for a broken device
    /// all it still lost that none of the stores has, its rare parts first.
    /// </summary>
    public Bill Lacks(Vessel v, SInt3 cell, Block b, float hp, IReadOnlyList<SharedStorage> stores)
    {
        Bill due = b.Broken ? BuildingBridge.Mends(_zone.Data.Items, v.Structure, cell) : Due(v, cell, b, hp, out _);
        return stores.Select(s => due.Minus(new Bill(due.Ids.Select(id => KeyValuePair.Create(id, s.Count(id)))))).MinBy(l => l.Total);
    }

    /// <summary>
    /// Mends a damaged block by up to <paramref name="hp"/> hit points, paid from <paramref name="stores"/>: the store it paid from, or
    /// null (nothing mended) when none holds what it takes.
    /// </summary>
    public SharedStorage Mend(Vessel v, SInt3 anchor, Block b, float hp, IReadOnlyList<SharedStorage> stores, out bool took)
    {
        float gain = MathF.Min(hp, v.Structure.StatsOf(b).MaxHp - b.Hp);
        Bill due = Due(v, anchor, b, gain, out var next);
        SharedStorage from = Holding(due, stores);
        took = from != null && !due.IsEmpty && from.TryTake(due);
        if (from == null) return null;
        foreach (var (id, owed) in next) _owed[id] = owed;
        v.Hits.Heal(anchor, b.Hp + gain);
        return from;
    }
}
