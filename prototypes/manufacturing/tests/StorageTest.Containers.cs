using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Structures;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using Manufacturing.Game;

namespace Manufacturing.Tests;

/// <summary>
/// The containers of a structure and its store (<see cref="Containers"/>, T3.3c), against the rule worked out apart (<see cref="Rule"/>):
/// a row of slots on a deck, containers of rolled sizes placed, replaced where they stand and taken away among rolled adds, takes and
/// time, the deck cut in two, and the whole written as text and read back.
/// </summary>
public partial class StorageTest
{
    const int Slots = 8, Apart = 6;

    /// <summary>A slot's low corner on the deck: a row along x, some of them further along z than the one before.</summary>
    static Int3 Low(int slot) => new(slot * Apart, 1, slot % 3);

    void TestContainers()
    {
        Random roll = Rolls.Of("containers");
        Catalogue cat = DataPaths.BlockCatalogue;
        BlockType[] sizes = { cat.Type("container-t1"), cat.Type("container-t2"), cat.Type("container-t3") };
        List<string> ids = _items.Items.Where(i => i.VolumeSu <= 2).OrderBy(i => i.Spoils ? 0 : 1).ThenBy(_ => roll.Next()).Take(16).Select(i => i.Id).ToList();
        string own = null, gone = null, swapped = null, cut = null, text = null;
        int placed = 0, away = 0, handed = 0, over = 0, joined = 0, pieces = 0, fuller = 0;
        for (int hold = 0; hold < 10; hold++)
        {
            var s = new Structure(cat) { Name = "rolled" };
            for (int x = -2; x < Slots * Apart; x++)
                for (int z = 0; z < 8; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            s.SetCore(new Int3(-2, 1, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
            Structure plan = s;
            SharedStorage store = Containers.StoreOf(_items, s, () => _now);
            var rule = new Rule(_items, s.Grid.StorageCap);
            var standing = new Box[Slots];
            var type = new BlockType[Slots];
            string at = "";
            void Compare(ref string wrong)
            {
                wrong ??= (Counts(store, rule) ?? Ages(store, rule) ?? Totals(store, rule)) is { } w ? $"{at}: {w}" : null;
            }
            // The store matched to the structure's containers, and the structure weighed with what they hold.
            void Fitted(ref string wrong)
            {
                Containers.Fit(plan, store);
                if (Math.Abs(plan.CargoMass * 1000 - rule.MassKg) > 1e-6 * (1 + rule.MassKg)) wrong ??= $"{at}: the structure weighed with {plan.CargoMass * 1000:F2} kg aboard, {rule.MassKg:F2} in its containers";
            }
            // What the structure let go, against what it should have: at the slot, all together.
            void LetGo(ref string wrong, Dictionary<string, Lot> want)
            {
                var bill = new Bill();
                foreach (var (_, r) in plan.Dropped) bill.Add(new Bill(r.Held));
                plan.Dropped.Clear();
                foreach (string id in bill.Ids.Union(want.Keys).ToList())
                {
                    Lot l = want.GetValueOrDefault(id) ?? new Lot();
                    if (bill[id] != l.N || Math.Abs(bill.SpentOf(id) - l.Spent) > 1e-7) wrong ??= $"{at}: let go {bill[id]} {id} at {bill.SpentOf(id):F6}, {l.N} at {l.Spent:F6} by the rule";
                }
            }
            for (int op = 0; op < 120; op++)
            {
                int slot = roll.Next(Slots), kind = roll.Next(10);
                string id = Pick(roll, ids);
                at = $"hold {hold}, step {op}";
                if (kind < 4)
                {
                    int n = (int)(roll.Next(200, hold % 2 == 0 ? 4000 : 16000) / _items.Item(id).VolumeSu); // (every other hold fills up)
                    double spent = _items.Item(id).Spoils ? roll.NextDouble() * 0.9 : 0;
                    int fit = rule.Add(id, n, spent);
                    if (store.Add(id, n, spent) != fit) own ??= $"{at}: not {fit} of {n} {id} went in";
                }
                else if (kind == 4)
                {
                    int n = Math.Min(rule.Count(id), roll.Next(1, 2000));
                    rule.Take(id, n);
                    store.Remove(id, n);
                }
                else if (kind == 5)
                {
                    double seconds = roll.Next(1, 400);
                    rule.Pass(seconds);
                    _now += seconds;
                }
                else if (kind < 9)
                {
                    // A container of a rolled size put in the slot, over whatever container stands there.
                    BlockType t = Pick(roll, sizes);
                    if (t == type[slot]) continue;
                    Int3 anchor = Low(slot) - Footprint.Box(t, Orientations.Identity).min;
                    foreach (Int3 cell in s.CellsOf(anchor, Building.Make(s, t)).ToList())
                        if (s.TryGetBlock(cell, out Int3 old, out Block b) && s.TypeOf(b).IsContainer) s.Clear(old);
                    s.Set(anchor, Building.Make(s, t));
                    Box was = standing[slot], box = standing[slot] = new Box { At = (anchor.X, anchor.Y, anchor.Z), Room = t.Storage, Rate = 1 };
                    type[slot] = t;
                    if (was != null) rule.Boxes.Remove(was);
                    rule.Boxes.Add(box);
                    rule.Sort();
                    var left = new Dictionary<string, Lot>();
                    if (was != null && !s.CellsOf(anchor, s.Get(anchor)).Contains(new Int3(was.At.X, was.At.Y, was.At.Z))) left = was.Holds; // (the new one stands clear of where it was anchored)
                    else if (was != null)
                    {
                        // Its own into the one in its place, as much as goes, in the order of the ids; then the rest by the fill order.
                        var rest = new List<(string Id, int N, double Spent)>();
                        foreach (var (i, l) in was.Holds.OrderBy(h => h.Key, StringComparer.Ordinal))
                        {
                            var alone = new Rule(_items, s.Grid.StorageCap);
                            alone.Boxes.Add(box);
                            int k = alone.Add(i, l.N, l.Spent);
                            if (k < l.N) rest.Add((i, l.N - k, l.Spent));
                        }
                        foreach (var (i, n, spent) in rest)
                        {
                            int k = rule.Add(i, n, spent);
                            if (k > 0) joined++;
                            if (k < n) left[i] = new Lot { N = n - k, Spent = spent };
                        }
                        if (was.Holds.Count > 0) handed++;
                        if (left.Count > 0) over++;
                    }
                    else placed++;
                    Fitted(ref swapped);
                    foreach (StoragePart p in store.Parts) p.Rate = 1;
                    Compare(ref swapped);
                    LetGo(ref swapped, left);
                }
                else if (standing[slot] is { } box)
                {
                    s.Clear(new Int3(box.At.X, box.At.Y, box.At.Z));
                    (standing[slot], type[slot]) = (null, null);
                    rule.Boxes.Remove(box);
                    Fitted(ref gone);
                    LetGo(ref gone, box.Holds);
                    if (box.Holds.Count > 0) away++;
                }
                foreach (StoragePart p in store.Parts) p.Rate = 1; // (as the game finds it, now and then)
                Compare(ref own);
            }

            // Every other hold: filled up with the food that keeps least, which turns there into what takes more room than it did.
            if (hold % 2 == 1)
            {
                at = $"hold {hold}, its food turned";
                ItemDef quick = _items.Items.Where(i => i.Spoils).MinBy(i => i.ShelfSeconds);
                if (rule.Add(quick.Id, 1_000_000, 0) != store.Add(quick.Id, 1_000_000)) own ??= $"{at}: not as many went in";
                foreach (StoragePart p in store.Parts) p.Rate = 1;
                rule.Pass(quick.ShelfSeconds + 1);
                _now += quick.ShelfSeconds + 1;
                Compare(ref own);
            }

            // Written as text and read back.
            at = $"hold {hold}, read back";
            fuller += store.Parts.Count(p => p.UsedSu > p.RoomSu + 1e-6);
            Structure back = Blueprint.Load(Blueprint.Save(s), cat, out List<string> errors);
            if (back == null) text ??= $"{at}: {string.Join("; ", errors.Take(3))}";
            else
            {
                SharedStorage again = Containers.StoreOf(_items, back, () => _now);
                text ??= Counts(again, rule) is { } w ? $"{at}: {w}" : null;
                foreach (var (p, q) in store.Parts.Zip(again.Parts))
                foreach (var (i, _) in p)
                    if (Math.Abs(p.SpentOf(i) - q.SpentOf(i)) > 1e-6) text ??= $"{at}: {i} {q.SpentOf(i):F6} spent, {p.SpentOf(i):F6} when it was written";
            }

            // The deck cut in two at a rolled place between slots.
            int side = roll.Next(1, Slots - 1);
            at = $"hold {hold}, cut before slot {side}";
            for (int z = 0; z < 8; z++) s.Clear(new Int3(side * Apart - 1, 0, z));
            List<Structure> off = Connectivity.SplitOff(s);
            if (off.Count != 1) { Fail($"SET-UP MISS: the deck came apart in {off.Count + 1} pieces ({at})"); continue; }
            double weighed = Containers.MassKg(off[0]);
            SharedStorage theirs = Containers.StoreOf(_items, off[0], () => _now);
            var rest_ = new Rule(_items, s.Grid.StorageCap);
            foreach (Box b in rule.Boxes.Where(b => b.At.X >= side * Apart).ToList())
            {
                rule.Boxes.Remove(b);
                rest_.Boxes.Add(b);
            }
            if (rest_.Boxes.Any(b => b.Holds.Count > 0)) pieces++;
            Fitted(ref cut);
            Compare(ref cut);
            cut ??= (Counts(theirs, rest_) ?? Ages(theirs, rest_)) is { } wrong ? $"{at}, the piece: {wrong}" : null;
            if (Math.Abs(weighed - rest_.MassKg) > 1e-6 * (1 + rest_.MassKg)) cut ??= $"{at}: the piece weighed with {weighed:F2} kg aboard, {rest_.MassKg:F2} in it";
            LetGo(ref cut, new());
        }
        Note($"{placed} containers placed, {handed} replaced with things in them ({joined} stacks went on to another, {over} times some had no room), {away} taken away with things in them, {pieces} pieces cut off with things in them; {fuller} containers written holding more than their room, food turned in them");
        if (placed < 20 || handed < 20 || joined < 5 || over < 3 || away < 10 || pieces < 5 || fuller < 1) Fail($"SET-UP MISS: the rolls made too few of a kind of change ({placed}, {handed}, {joined}, {over}, {away}, {pieces}, {fuller})");
        Check(own == null, $"every container on a structure keeps its own things while others are placed, replaced and lost about it ({own ?? "every step"})");
        Check(gone == null, $"a container taken away lets go exactly what was in it, once ({gone ?? $"{away} times"})");
        Check(swapped == null, $"one replaced where it stands gives its things to the new one, then to the others by the fill order, and lets go only what has no room ({swapped ?? $"{handed} times"})");
        Check(cut == null, $"a piece cut off takes its own containers' things with it, and is weighed with them ({cut ?? $"{pieces} times"})");
        Check(text == null, $"a structure written and read back has each container's own things in it, at their ages ({text ?? "every one"})");
    }

    /// <summary>Food a moment from spoiling as its world is put away: a text may give no age of 1, so it is written just short of it, and comes back as food.</summary>
    void TestNearly()
    {
        Random roll = Rolls.Of("nearly");
        Catalogue cat = DataPaths.BlockCatalogue;
        var s = new Structure(cat) { Name = "nearly" };
        s.SetCore(new Int3(-1, 0, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.Set(Int3.Zero, Building.Make(s, cat.Type("container-t1")));
        string food = Pick(roll, _items.Items.Where(i => i.Spoils).ToList()).Id;
        int n = roll.Next(2, 50);
        SharedStorage store = Containers.StoreOf(_items, s, () => _now);
        store.Add(food, n, 0.9999999);
        Structure back = Blueprint.Load(Blueprint.Save(s), cat, out List<string> errors);
        SharedStorage again = back == null ? null : Containers.StoreOf(_items, back, () => _now);
        Check(again != null && again.Count(food) == n && again.SpentOf(food) > 0.99999, $"food a moment from spoiling is written and read back as food ({(again == null ? string.Join("; ", errors) : $"{again.Count(food)} of {n} {food}, {again.SpentOf(food):F7} spent")})");
    }
}
