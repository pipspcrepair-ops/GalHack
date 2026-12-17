using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// What a damaged block holds and what mending it takes (owner, 6 and 16 Dec). Armour holds its bill by its health, rounded down. A device that
/// still works holds its bill by its health, rounded up, and mends with the common materials of its bill alone. A broken one
/// (<see cref="Structure.Break"/>) holds one rare part, its ordinary ones by its health, at least one of each, and the rest of its rare ones come back
/// into it as it is mended: mending takes what it held then less what it held before, so taking it apart and mending it always add up to
/// its bill, and what was paid into a half-done repair is in it.
/// </summary>
public static partial class BuildingBridge
{
    /// <summary>A whole block (one set by hand with no health at all is whole: <see cref="Damage.Bucket"/>).</summary>
    static bool Whole(Structure s, in Block b) => b.Hp <= 0f || b.Hp >= s.MaxHp(b) - 0.01f;

    static bool Rare(ItemCatalogue items, string id) => items.Item(id).Rarity >= Rarity.Rare;

    /// <summary>
    /// The bill of the block anchored here: its own (<see cref="BillOf"/>), but an emitter holding up a field's is its quarter of the one
    /// component its field is made of, and its plates.
    /// </summary>
    static Bill BillAt(ItemCatalogue items, Structure s, Int3 anchor, in Block b)
    {
        BlockType t = s.TypeOf(b);
        if (t.IsFieldEmitter)
            foreach (ForceField f in s.Fields)
                for (int i = 0; i < 4; i++)
                    if (f.Corner(i) == anchor && items.Item(f.Tier).Recipe is Recipe made)
                    {
                        var quarter = new Bill(made.InputsFor(1).Select(kv => KeyValuePair.Create(kv.Key, (kv.Value + i) / 4)));
                        return t.IsPlated ? quarter.Add(t.Plate, s.Catalogue.PlatesOf(b)) : quarter;
                    }
        return BillOf(items, s, b);
    }

    /// <summary>What taking a field down gives: its one component with every emitter whole, on a core of ours; else the parts left in its emitters.</summary>
    public static Bill Gives(ItemCatalogue items, Structure s, ForceField f)
    {
        var corners = Enumerable.Range(0, 4).Select(f.Corner).Where(c => s.TryGet(c, out Block b) && s.TypeOf(b).IsFieldEmitter).ToList();
        var back = new Bill();
        if (!s.Claim.Ours || corners.Count < 4 || corners.Any(c => !Whole(s, s.Get(c))))
        {
            foreach (Int3 c in corners) back.Add(Parts(items, s, c));
            return back;
        }
        back.Add(f.Tier, 1);
        foreach (Int3 c in corners)
            if (s.TypeOf(s.Get(c)) is { IsPlated: true } t) back.Add(t.Plate, s.Catalogue.PlatesOf(s.Get(c)));
        return back;
    }

    /// <summary>The construction components left in the block anchored here.</summary>
    public static Bill Parts(ItemCatalogue items, Structure s, Int3 anchor)
    {
        Block b = s.Get(anchor);
        Bill whole = BillAt(items, s, anchor, b);
        if (Whole(s, b)) return whole;
        if (b.Broken) return Broken(items, whole, s.RecordAt(anchor).Broke?.Lot ?? 0, b.Hp / s.MaxHp(b));
        double left = b.Hp / s.MaxHp(b);
        bool armour = s.TypeOf(b).IsArmor;
        return new Bill(whole.Select(kv => KeyValuePair.Create(kv.Key, (int)(armour ? Math.Floor(kv.Value * left + 1e-4) : Math.Ceiling(kv.Value * left - 1e-4)))));
    }

    /// <summary>What a broken device of this bill and this draw holds at a share of its health (1: all of it).</summary>
    static Bill Broken(ItemCatalogue items, Bill whole, byte lot, double health)
    {
        if (health >= 1 - 1e-6) return whole;
        var held = new Bill();
        foreach (var (id, n) in whole)
            if (!Rare(items, id)) held.Add(id, Math.Max(1, (int)(n * health + 1e-4)));
        List<string> kinds = whole.Ids.Where(id => Rare(items, id)).ToList();
        if (kinds.Count == 0) return held;
        string kept = kinds[lot % kinds.Count];
        held.Add(kept, 1);
        // Mended past a quarter, the rest of its rare parts go back in one by one, the last as it comes whole.
        List<string> rest = kinds.SelectMany(id => Enumerable.Repeat(id, whole[id] - (id == kept ? 1 : 0))).ToList();
        int back = (int)(rest.Count * Math.Clamp((health - Structure.BrokenAt) / (1 - Structure.BrokenAt), 0, 1));
        foreach (string id in rest.Take(Math.Min(back, rest.Count - 1))) held.Add(id, 1);
        return held;
    }

    /// <summary>
    /// What mending a block that isn't broken is charged by its share of health: a plated block's plates, a device's common materials, other
    /// armour's whole bill.
    /// </summary>
    public static Bill MendedWith(ItemCatalogue items, Structure s, Int3 anchor, in Block b)
    {
        BlockType t = s.TypeOf(b);
        if (t.IsPlated) return Bill.Of((t.Plate, s.Catalogue.PlatesOf(b)));
        Bill whole = BillAt(items, s, anchor, b);
        return t.IsArmor ? whole : new Bill(whole.Where(kv => items.Item(kv.Key).Rarity == Rarity.Common));
    }

    /// <summary>What mending the broken device anchored here by so many hit points takes: what it holds then, less what it holds now.</summary>
    public static Bill MendsBroken(ItemCatalogue items, Structure s, Int3 anchor, float hp)
    {
        Block b = s.Get(anchor);
        float max = s.MaxHp(b), to = b.Hp + hp;
        return Broken(items, BillAt(items, s, anchor, b), s.RecordAt(anchor).Broke?.Lot ?? 0, to >= max - 0.01f ? 1 : to / max).Minus(Parts(items, s, anchor));
    }

    /// <summary>What the rest of a block's repair takes, to full, each item rounded up.</summary>
    public static Bill Mends(ItemCatalogue items, Structure s, Int3 anchor, float share = 1f)
    {
        Block b = s.Get(anchor);
        if (Whole(s, b)) return new Bill();
        float max = s.MaxHp(b), hp = MathF.Min(share * max, max - b.Hp);
        if (b.Broken) return MendsBroken(items, s, anchor, hp);
        return new Bill(MendedWith(items, s, anchor, b).Select(kv => KeyValuePair.Create(kv.Key, Math.Max(1, (int)MathF.Ceiling(kv.Value * hp / max)))));
    }

    /// <summary>
    /// What setting a destroyed device back up at a share of its health takes: what is in it then, so with its mending it comes to its
    /// whole bill. One that breaks comes back broken, with this draw; another, with all of its bill but the common materials still to mend.
    /// </summary>
    public static Bill Restores(ItemCatalogue items, Structure s, Int3 anchor, in Block b, byte lot, float share)
    {
        Bill whole = BillOf(items, s, b);
        if (s.TypeOf(b).Breaks) return Broken(items, whole, lot, share);
        return whole.Minus(new Bill(MendedWith(items, s, anchor, b).Select(kv => KeyValuePair.Create(kv.Key, (int)MathF.Ceiling(kv.Value * (1f - share) - 1e-4f)))));
    }
}
