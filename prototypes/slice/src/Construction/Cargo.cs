using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Items.Production;
using GalHack.Structures;
using Slice.Game;
using Slice.Orbit;
using Slice.Vessels;

namespace Slice.Construction;

/// <summary>What one hold of a blueprint comes with: the container, fridge or locker anchored at <paramref name="At"/>, or (null) any of its containers by the fill order.</summary>
public sealed record CargoLot(Int3? At, Bill Items);

/// <summary>
/// The cargo a blueprint comes with (T7.39; owner, 22 Dec: "If you save your own blueprint, it records what you had in the cargo at the time, so
/// if you rebuild it, you have a toggle to manufacture it with the stuff it it's cargo or not"). A player's own says it on the blocks that held it
/// (held=, <see cref="BlockRecord.Held"/>); the game's own have theirs worked out (<see cref="Construction.Stores"/>). In Survival it is made: what
/// has a recipe costs its materials down to refined ones, a material costs itself, and what can't be made or isn't unlocked is only ever
/// taken from the bag, or left out.
/// </summary>
public static class Cargo
{
    /// <summary>What a block holds as a design writes it: its counts alone, fresh; null for nothing.</summary>
    public static HeldItems Counts(IEnumerable<KeyValuePair<string, int>> held)
    {
        if (held == null) return null;
        var counts = new HeldItems();
        foreach (var (id, n) in held)
            if (n > 0) counts.Add(id, n, 0);
        return counts.Count > 0 ? counts : null;
    }

    /// <summary>What a plan's blocks say they held, each hold its own lot, less any item the game no longer has.</summary>
    public static IReadOnlyList<CargoLot> Recorded(Structure plan, ItemCatalogue items)
    {
        var lots = new List<CargoLot>();
        foreach (var (at, _) in plan.Devices())
        {
            if (Counts(plan.RecordAt(at).Held) is not { } held) continue;
            var fresh = new Bill();
            foreach (var (id, n) in items.Still(new Bill(held))) fresh.Add(items.Current(id), n);
            if (!fresh.IsEmpty) lots.Add(new CargoLot(at, fresh));
        }
        return lots;
    }

    /// <summary>The stores one of the game's own blueprints comes with, for its containers.</summary>
    public static IReadOnlyList<CargoLot> Stores(Structure plan, GameData data, float gravity) =>
        Construction.Stores.For(plan, data, gravity).Items is { IsEmpty: false } stores ? new[] { new CargoLot(null, stores) } : Array.Empty<CargoLot>();

    /// <summary>All of it together.</summary>
    public static Bill All(IEnumerable<CargoLot> lots) => lots.Aggregate(new Bill(), (sum, lot) => sum.Add(lot.Items));

    /// <summary>It is a material: it costs itself.</summary>
    static bool Material(ItemDef item) => item.Category is ItemCategory.Raw or ItemCategory.Refined;

    /// <summary>It can be made for the sleeper: a recipe, unlocked, and so is every part in it (a unique find in one is paid as a material is).</summary>
    public static bool Made(ItemDef item, Func<ItemDef, bool> unlocked) =>
        !BlueprintFactory.PaysIn(item) && item.Recipe != null && unlocked(item) && item.Recipe.Inputs.All(i => BlueprintFactory.PaysIn(i.Item) || Made(i.Item, unlocked));

    /// <summary>Neither made nor a material: taken from the bag if it is there, else left out.</summary>
    public static bool Found(ItemDef item, Func<ItemDef, bool> unlocked) => !Material(item) && !Made(item, unlocked);

    /// <summary>What a cargo takes from the bag: its materials, and the items of it that can only be found.</summary>
    /// <param name="credit">What the bag has left over from its runs before, used first (<see cref="CargoLoading.Credit"/>); null for none.</param>
    public static (Bill Materials, Bill Found) Price(ItemCatalogue items, Bill cargo, Func<ItemDef, bool> unlocked, Bill credit = null)
    {
        Bill made = new(), found = new();
        foreach (var (id, n) in cargo) (Found(items.Item(id), unlocked) ? found : made).Add(id, n);
        return (items.Graph.Expand(made, BlueprintFactory.PaysIn, credit).Leaves, found);
    }
}

/// <summary>
/// The cargo of a blueprint under way still to be made: the build's own list, never read off its holds, so what is taken out of them, or a
/// container taken down with what is in it, is never made again. A lot at a time is paid from the bag as it goes in its hold, so nothing is ever
/// held in between: stopped anywhere, what is made is aboard and what isn't is unpaid.
/// </summary>
public sealed class CargoLoading
{
    sealed class Line
    {
        public Int3? At;
        public string Item;
        public int Count;
    }

    readonly List<Line> _left = new();

    /// <summary>
    /// What whole runs of its recipes left over, by the sleeper whose bag it went in: used by that one's next runs as far as it is still there, so in
    /// lots it costs what its bill says. Another's own things of the same kind are never taken for it, and it waits for them if they come back.
    /// </summary>
    readonly Dictionary<ulong, Bill> _over = new();

    /// <summary>Its units still to be made, and in all.</summary>
    public int Left => _left.Sum(l => l.Count);
    public int Total { get; }
    public bool Done => _left.Count == 0;

    /// <summary>What none of the sleepers in the game could make and wasn't in the bag, once all the rest was in.</summary>
    public Bill LeftOut { get; private set; } = new();

    public CargoLoading(IEnumerable<CargoLot> lots)
    {
        foreach (CargoLot lot in lots)
            foreach (var (id, n) in lot.Items) _left.Add(new Line { At = lot.At, Item = id, Count = n });
        Total = Left;
    }

    /// <summary>Taken up again from its craft's record, less any item the game no longer has.</summary>
    public CargoLoading(ZoneLedger.CargoKept kept, ItemCatalogue items)
    {
        foreach (var (at, item, n) in kept.Left)
            if (items.Has(items.Current(item))) _left.Add(new Line { At = at == null ? null : new Int3(at[0], at[1], at[2]), Item = items.Current(item), Count = n });
        Total = kept.Total;
        foreach (var (sleeper, over) in kept.Over) _over[sleeper] = items.Still(new Bill(over));
        LeftOut = items.Still(new Bill(kept.LeftOut));
    }

    public ZoneLedger.CargoKept Kept() =>
        new(_left.Select(l => new ZoneLedger.CargoLeft(l.At is Int3 at ? new[] { at.X, at.Y, at.Z } : null, l.Item, l.Count)).ToArray(), Total,
            _over.ToDictionary(o => o.Key, o => Counts(o.Value)), Counts(LeftOut));

    static Dictionary<string, int> Counts(Bill bill) => bill.ToDictionary(kv => kv.Key, kv => kv.Value);

    /// <summary>All of it still to be made.</summary>
    public Bill Owed => _left.Aggregate(new Bill(), (sum, l) => sum.Add(l.Item, l.Count));

    /// <summary>What its runs left over in a sleeper's bag that is still there.</summary>
    public Bill Credit(ulong payer, SharedStorage bag)
    {
        var had = new Bill();
        if (_over.TryGetValue(payer, out Bill over))
            foreach (var (id, k) in over) had.Add(id, Math.Min(k, bag.Count(id)));
        return had;
    }

    /// <summary>
    /// The next lot of it, a stack at most, put in its hold: paid from the bag (nothing in Creative), its runs' leftovers put back by <paramref name="giveBack"/>,
    /// which returns what the bag had no room for. False with why if it waits (the bag short, no room aboard, only another sleeper can make the rest); false with
    /// none once it is done, whatever nobody can make and isn't in the bag then left out.
    /// </summary>
    /// <param name="payer">The sleeper whose bag it is.</param>
    /// <param name="others">It can be made for another sleeper in the game.</param>
    /// <param name="paid">What the lot took from the bag.</param>
    public bool Next(Vessel v, ulong payer, SharedStorage bag, ItemCatalogue items, Func<ItemDef, bool> unlocked, Func<ItemDef, bool> others, bool creative, Func<Bill, Bill> giveBack, out Bill paid, out string why)
    {
        why = null;
        paid = new Bill();
        for (int i = 0; i < _left.Count; i++)
        {
            Line l = _left[i];
            ItemDef item = items.Item(l.Item);
            bool found = !creative && Cargo.Found(item, unlocked);
            if (found && bag.Count(item.Id) == 0) continue;
            int most = Math.Min(Math.Min(l.Count, item.StackSize), v.RoomIn(l.At, item.Id));
            if (most <= 0)
            {
                why ??= $"{v.Name.ToUpperInvariant()} FULL";
                continue;
            }
            Bill lot = Bill.Of((item.Id, most)), back = null, over = null;
            if (!creative && (found || !Cargo.Made(item, unlocked)))
            {
                // A thing taken as it is: with the age it has.
                lot = Bill.Of((item.Id, Math.Min(most, bag.Count(item.Id))));
                if (lot.IsEmpty)
                {
                    why ??= $"{item.Name} · BAG 0";
                    continue;
                }
                bag.TryTake(lot);
                paid = lot.Clone();
            }
            else if (!creative)
            {
                if (Most(item, most, payer, bag, items, out string lacks) is not (> 0 and int n))
                {
                    why ??= lacks;
                    continue;
                }
                (paid, back, over) = Runs(item, n, payer, bag, items);
                bag.TryTake(paid);
                lot = Bill.Of((item.Id, n));
            }
            Bill refused = v.PutIn(l.At, lot);
            if (!refused.IsEmpty) giveBack(refused); // (never: it was asked what goes in)
            l.Count -= lot[item.Id];
            if (l.Count == 0) _left.RemoveAt(i);
            if (over != null) _over[payer] = over.Minus(back.IsEmpty ? back : giveBack(back));
            return true;
        }
        if (why != null) return false;
        foreach (Line l in _left.ToList())
        {
            if (others(items.Item(l.Item)))
            {
                why ??= $"{items.Item(l.Item).Name} · LOCKED";
                continue;
            }
            LeftOut.Add(l.Item, l.Count);
            _left.Remove(l);
        }
        return false;
    }

    /// <summary>What so many of an item take from the bag, its own leftovers still there used first; what they put back in it; and all of its leftovers in it then.</summary>
    (Bill Takes, Bill Back, Bill Over) Runs(ItemDef item, int n, ulong payer, SharedStorage bag, ItemCatalogue items)
    {
        Bill had = Credit(payer, bag);
        Expansion e = items.Graph.Expand(Bill.Of((item.Id, n)), BlueprintFactory.PaysIn, had);
        return (e.Leaves.Clone().Add(had.Minus(e.Byproducts)), e.Byproducts.Minus(had), e.Byproducts);
    }

    /// <summary>The most of an item, up to so many, the bag pays for; for none, what it is short of.</summary>
    int Most(ItemDef item, int most, ulong payer, SharedStorage bag, ItemCatalogue items, out string lacks)
    {
        bool Pays(int n) => bag.Has(Runs(item, n, payer, bag, items).Takes);
        lacks = null;
        if (Pays(most)) return most;
        if (!Pays(1))
        {
            string short_ = bag.Missing(Runs(item, 1, payer, bag, items).Takes).Ids.First();
            lacks = $"{items.Item(short_).Name} · BAG {bag.Count(short_)}";
            return 0;
        }
        int pays = 1;
        for (int over = most; over - pays > 1;)
            if ((pays + over) / 2 is var half && Pays(half)) pays = half;
            else over = half;
        return pays;
    }
}
