using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// The one path by which a structure's containers and its store follow each other, and its fridges and their cold store (F36): whatever changed its blocks (one placed, taken down,
/// destroyed, replaced, cut away with its section, put back from a record), <see cref="Fit"/> then gives the store each container the
/// structure has and takes out each it no longer has. A container's part (<see cref="StoragePart"/>) is its block's own record's
/// (<see cref="BlockRecord.Held"/>), as a locker's contents are, so what is in it goes wherever the block goes.
/// </summary>
public static class Containers
{
    /// <summary>A structure's shared storage, holding what its containers hold: its cargo's, up to its grid's cap.</summary>
    public static SharedStorage StoreOf(ItemCatalogue items, Structure s, Func<double> clock = null)
    {
        var store = SharedStorage.OfContainers(items, s.Name, s.Grid.StorageCap, clock);
        Fit(s, store);
        return store;
    }

    /// <summary>
    /// A structure's cold store, holding what its fridges hold, as much as they have room for. One that keeps nothing cold (broken) fills
    /// after the rest, so food put in the store doesn't rot in it while a working one has room.
    /// </summary>
    public static SharedStorage ColdStoreOf(ItemCatalogue items, Structure s, Func<double> clock = null)
    {
        var store = SharedStorage.OfContainers(items, $"{s.Name} cold store", double.PositiveInfinity, clock, p => s.Get(Cell(p)).Broken);
        Fit(s, store, cold: true);
        return store;
    }

    /// <summary>
    /// Matches a structure's store to the containers it has now, or its cold store (<paramref name="cold"/>) to its fridges. A container gone takes exactly what is in it: cut away, with its
    /// section; taken down or destroyed, among what its structure let go (<see cref="Structure.Dropped"/>, for the caller to set down);
    /// replaced where it stood, into the one that took its place, then by the fill order, and only what has no room there is let go. One
    /// that comes with contents written in its record (a blueprint's text, a ledger's) holds them. What the cargo weighs is
    /// written back for the structure's mass.
    /// </summary>
    public static void Fit(Structure s, SharedStorage store, bool cold = false)
    {
        bool Adds(BlockType t) => cold ? t.IsFridge : t.IsContainer;
        foreach (StoragePart p in store.Parts.ToList())
            if (!ReferenceEquals(s.RecordAt(Cell(p)).Held, p)) store.TakeOut(p);

        var laid = new List<(Int3 At, StoragePart Part, Bill Held)>();
        foreach (var (at, block) in s.Devices())
        {
            if (!Adds(s.TypeOf(block))) continue;
            BlockRecord r = s.RecordAt(at);
            if (r.Held is not StoragePart part)
            {
                part = new StoragePart(store.Catalogue, s.TypeOf(block).Storage, (at.X, at.Y, at.Z));
                s.SetRecord(at, r with { Held = part });
                store.Put(part, r.Held != null ? store.Catalogue.Still(new Bill(r.Held)) : null);
            }
            else store.Put(part);
        }
        // All of them are in now, each with its own: what one replaced held goes to the one in its place, and only what is over takes room in another.
        for (int i = s.Dropped.Count - 1; i >= 0; i--)
        {
            var (at, record) = s.Dropped[i];
            if (record.Held is not StoragePart gone || gone.LeftStore != store || !s.TryGetBlock(at, out Int3 now, out Block over) || !Adds(s.TypeOf(over))) continue;
            laid.Add((now, (StoragePart)s.RecordAt(now).Held, new Bill(gone)));
            s.Dropped.RemoveAt(i);
        }
        for (int i = 0; i < laid.Count; i++) laid[i] = laid[i] with { Held = store.AddAll(laid[i].Held, laid[i].Part) };
        foreach (var (at, _, over) in laid)
            if (store.AddAll(over) is { IsEmpty: false } left) s.Dropped.Add((at, new BlockRecord(Held: left)));
        if (!cold) s.CargoMass = store.MassKg / 1000;
    }

    /// <summary>What the things in a structure's containers weigh by their own records, kg (a section just cut away, before it has a store).</summary>
    public static double MassKg(Structure s) => s.Devices().Sum(d => s.TypeOf(d.Item2).IsContainer && s.RecordAt(d.Item1).Held is StoragePart p ? p.MassKg : 0);

    static Int3 Cell(StoragePart p) => new(p.At.X, p.At.Y, p.At.Z);
}
