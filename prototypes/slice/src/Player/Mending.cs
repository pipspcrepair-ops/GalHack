using System;
using System.Collections.Generic;
using GalHack.Items;
using Slice.Surface;
using Slice.Vessels;
using Block = GalHack.Structures.Block;
using BlockType = GalHack.Structures.BlockType;
using SInt3 = GalHack.Structures.Int3;

namespace Slice.Player;

/// <summary>
/// Mending a structure's block and paying for it as it fills (the Sleeper tool's repair cone, a mining laser's repair beam): a share
/// of its health costs that share of its bill, owed item by item and each item taken as soon as any of it is owed (so nothing is
/// mended without the ingredients in hand, and what is taken is used up before the next), from the first of the stores given that
/// holds what is due. Free in Creative.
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

    /// <summary>What a whole block costs to mend from nothing: its bill (a plated block, its plates).</summary>
    public Bill BillOf(Vessel v, Block b)
    {
        BlockType t = v.Structure.TypeOf(b);
        return t.IsPlated ? Bill.Of((t.Plate, v.Structure.Catalogue.PlatesOf(b))) : GalHack.Items.Bridge.BuildingBridge.BillOf(_zone.Data.Items, v.Structure, b);
    }

    /// <summary>
    /// Pays for <paramref name="share"/> of a block's health from the first of <paramref name="stores"/> holding what is due: the store it
    /// paid from (the first when nothing was due yet, and <paramref name="took"/> false), or null (nothing taken) when none holds it.
    /// </summary>
    public SharedStorage Pay(Vessel v, SInt3 cell, Block b, float share, IReadOnlyList<SharedStorage> stores, out bool took, bool commit = true)
    {
        took = false;
        if (_zone.Settings.Rules.Creative) return stores[0];
        if (_for != (v, cell)) { _owed.Clear(); _for = (v, cell); }
        var due = new Bill();
        var next = new Dictionary<string, double>(_owed, StringComparer.Ordinal);
        foreach (var (id, n) in BillOf(v, b))
        {
            double owed = next.GetValueOrDefault(id) + n * share; // below zero: paid ahead
            int whole = owed > 1e-4 ? (int)Math.Ceiling(owed - 1e-4) : 0; // (a hair of float drift is no new item)
            next[id] = owed - whole;
            if (whole > 0) due.Add(id, whole);
        }
        SharedStorage from = due.IsEmpty ? stores[0] : null;
        for (int i = 0; from == null && i < stores.Count; i++)
            if (stores[i].Has(due)) from = stores[i];
        if (from == null || !commit) return from;
        took = !due.IsEmpty && from.TryTake(due);
        foreach (var (id, owed) in next) _owed[id] = owed;
        return from;
    }

    /// <summary>
    /// Mends a damaged block by up to <paramref name="hp"/> hit points, paid from <paramref name="stores"/>: the store it paid from, or
    /// null (nothing mended) when none holds what it takes.
    /// </summary>
    public SharedStorage Mend(Vessel v, SInt3 anchor, Block b, float hp, IReadOnlyList<SharedStorage> stores, out bool took)
    {
        float max = v.Structure.StatsOf(b).MaxHp, gain = MathF.Min(hp, max - b.Hp);
        SharedStorage from = Pay(v, anchor, b, gain / max, stores, out took);
        if (from != null) v.Hits.Heal(anchor, b.Hp + gain);
        return from;
    }
}
