using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// The adapter between building's structure model (prototypes/building/src/Structures) and the
/// item catalogue. Building keeps its own files: its catalogue is loaded from where it lives, with
/// any extra block files appended, and every block is priced through shared/Items/data/blocks.json
/// by its id. Pure translation, but for the rules of what a block is worth, taken apart (<see cref="Gives(ItemCatalogue, Structure, Int3)"/>)
/// and mended (BuildingBridge.Worth.cs).
/// </summary>
public static partial class BuildingBridge
{
    /// <summary>
    /// The block id a type is priced and carried as: a style family's head (every door is a door, every gear a gear), and the
    /// universal deco block for every living fitting that is flavour only (T7.40: one block each, whatever the piece; the personal
    /// locker, holding things, is its own item).
    /// </summary>
    public static string ItemBlockOf(BlockType t) => t.Flavour ? DecoCatalogue.UniversalBlock : (t.Head ?? t).Id;

    /// <summary>A structure's blocks as a build list, by item: a style family counts its blocks' units, and each deco piece on it is one deco block. A field's emitters come with its component (<see cref="FieldItems"/>).</summary>
    public static List<BlockCount> BlocksOf(Structure s) =>
        s.Blocks().Where(x => s.FieldAt(x.pos) == null).Select(x => (Id: ItemBlockOf(s.TypeOf(x.block)), s.TypeOf(x.block).Units))
            .Concat(s.Decos.Select(_ => (Id: DecoCatalogue.UniversalBlock, Units: 1))).GroupBy(x => x.Id)
            .Select(g => new BlockCount(g.Key, g.Sum(x => x.Units)))
            .OrderBy(b => b.BlockId, StringComparer.Ordinal).ToList();

    /// <summary>The block item a placed block is made from (any shape of an armour block, any size of a door), or null.</summary>
    public static ItemDef ItemOf(ItemCatalogue items, Structure s, in Block b) => items.BlockItem(ItemBlockOf(s.TypeOf(b)));

    /// <summary>What placing a block uses: one of its item, or a family block's units (one a cell) of the family's item.</summary>
    public static Bill ItemsOf(ItemCatalogue items, Structure s, in Block b) =>
        ItemOf(items, s, b) is ItemDef item ? Bill.Of((item.Id, s.TypeOf(b).Units)) : new Bill();

    /// <summary>What a whole structure is built from, as items: each block's (<see cref="ItemsOf"/>), each force field's (<see cref="FieldItems"/>), and a deco block for each deco piece.</summary>
    public static Bill ItemsOf(ItemCatalogue items, Structure s)
    {
        var bill = new Bill();
        foreach (var (p, b) in s.Blocks())
            if (s.FieldAt(p) == null) bill.Add(ItemsOf(items, s, b));
        foreach (ForceField f in s.Fields) bill.Add(FieldItems(s, f));
        if (s.Decos.Count > 0) bill.Add(items.BlockItem(DecoCatalogue.UniversalBlock).Id, s.Decos.Count);
        return bill;
    }

    /// <summary>What setting a field up uses: its one component, its four emitters with it, and the plates on those that are plated.</summary>
    public static Bill FieldItems(Structure s, ForceField f)
    {
        Bill bill = Bill.Of((f.Tier, 1));
        for (int i = 0; i < 4; i++)
            if (s.TryGet(f.Corner(i), out Block b) && s.TypeOf(b) is { IsPlated: true } t) bill.Add(t.Plate, s.Catalogue.PlatesOf(b));
        return bill;
    }

    /// <summary>
    /// What taking the block anchored here apart gives, whoever takes it and wherever it stands (owner, 4 Dec): whole and attached to a core of
    /// ours, what placing it used, whole; damaged (owner, 6 Dec), or on anything else (a wreck with no core, a stranger's hull), its
    /// construction components, as many as are left in it (<see cref="Parts"/>).
    /// </summary>
    public static Bill Gives(ItemCatalogue items, Structure s, Int3 anchor)
    {
        Block b = s.Get(anchor);
        return s.Claim.Ours && Whole(s, b) ? ItemsOf(items, s, b) : Parts(items, s, anchor);
    }

    /// <summary>The same rule for what is set on a structure as one item and is no block of its own: a deco piece (the deco block), a force field (its tier's component).</summary>
    public static Bill Gives(Structure s, ItemDef item) => s.Claim.Ours || item.Recipe == null ? Bill.Of((item.Id, 1)) : item.Recipe.InputsFor(1);

    /// <summary>
    /// Links the block items to building's blocks: named after them ("Iron plated block", "Thruster
    /// T1"), and each bill told how many cells one of its item fills (for its assembly time and XP): a family's item is one cell.
    /// </summary>
    public static void NameBlockItems(ItemCatalogue items, Catalogue blocks)
    {
        // An armour item says it is a block, once: "Iron plated block", and "Base block" as it is.
        items.NameBlockItems(id => blocks.TryGetType(id, out BlockType t)
            ? (t.IsArmor && !t.Name.EndsWith(" block", StringComparison.OrdinalIgnoreCase) ? $"{t.Name} block" : t.Name) : null);
        foreach (BlockBill bill in items.Blocks.All)
            if (bill.Family != BlockFamily.Deco && blocks.TryGetType(bill.BlockId, out BlockType t)) bill.Cells = t.Cells / t.Units;
    }

    /// <summary>The bill of one placed block. Every shape of an armour block shares its cube's bill; a family block is its units of the family's.</summary>
    public static Bill BillOf(ItemCatalogue items, Structure s, in Block b)
    {
        BlockType t = s.TypeOf(b);
        Bill one = items.Blocks.For(ItemBlockOf(t));
        return t.Units == 1 ? one : new Bill().Add(one, t.Units);
    }

    /// <summary>Seconds the blueprint factory takes to fit one placed block, and a deconstructor to take it apart.</summary>
    public static double AssemblySeconds(ItemCatalogue items, Structure s, in Block b) =>
        items.Blocks.TryGet(ItemBlockOf(s.TypeOf(b)), out BlockBill bill) ? bill.AssemblySeconds * s.TypeOf(b).Units : 0.4;

    /// <summary>True if the block has a bill (creative can place anything; survival only what it can price).</summary>
    public static bool Priced(ItemCatalogue items, Structure s, in Block b) => items.Blocks.TryGet(ItemBlockOf(s.TypeOf(b)), out _);

    /// <summary>The structure's shared storage capacity: every container's, capped.</summary>
    public static double StorageCapacity(Structure s) => StructureStats.Compute(s).StorageCapacity;

    /// <summary>Production machines on a structure, with where they sit.</summary>
    public static IEnumerable<(Int3 Cell, MachineDef Machine)> MachinesOn(ItemCatalogue items, Structure s)
    {
        foreach (var (p, b) in s.Devices())
        {
            MachineDef m = items.Machines.ForBlock(s.TypeOf(b).Id);
            if (m != null) yield return (p, m);
        }
    }
}
