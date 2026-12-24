using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using Manufacturing.Game;

namespace Manufacturing.Tests;

/// <summary>
/// A structure's store in parts, one for each container (T3.3c), against the rule written out plainly here (<see cref="Rule"/>): thousands
/// of rolled adds, takes, moves, bills, containers taken out and put back and time passing, over containers of rolled sizes at rolled
/// cells, every container's stacks and their ages compared after each. And what a store costs with 1, 4 and 40 containers.
/// Run: .\tools\test.ps1 -Project prototypes/manufacturing -Scene res://tests/StorageTest.tscn
/// </summary>
public partial class StorageTest : TestBase
{
    const double T1 = 2000;
    /// <summary>What the foods here spoil into: twice the room a unit of food takes.</summary>
    const string Into = "iron-ore";

    /// <summary>Foods of the test's own, half a SU each: the shared items have none that spoils.</summary>
    static readonly string Foods = string.Concat(new[] { ("test-meat", 1440), ("test-meal", 4320), ("test-stew", 21600), ("test-ration", 43200) }.Select(f =>
        $$"""{ "id": "{{f.Item1}}", "name": "{{f.Item1}}", "category": "raw", "rarity": "common", "source": "explore", "mass": 1, "volume": 0.5, "spoils": { "after": {{f.Item2}}, "into": "{{Into}}" } },"""));

    ItemCatalogue _items;
    double _now;

    protected override void RunAll()
    {
        _items = ItemCatalogue.Load(file =>
        {
            string text = File.ReadAllText(Path.Combine(DataPaths.Items, file));
            return file == ItemCatalogue.ItemsFile ? text.Replace("\"items\": [", "\"items\": [" + Foods) : text;
        });
        Run("Against the rule", TestRule);
        Run("A bill that fits", TestFits);
        Run("The same whole", TestWhole);
        Run("The containers of a structure", TestContainers);
        Run("Food a moment from spoiling, written", TestNearly);
        Run("What a store costs", TestCost);
    }

    SharedStorage Store(double most = double.PositiveInfinity) => SharedStorage.OfContainers(_items, "hold", most, () => _now);

    SharedStorage Hold(int n)
    {
        SharedStorage s = Store();
        for (int i = 0; i < n; i++) s.Put(new StoragePart(_items, T1, (i, 0, 0)));
        return s;
    }

    static T Pick<T>(Random r, IReadOnlyList<T> from) => from[r.Next(from.Count)];

    // ---- The rule, apart from the store ------------------------------------------------------------

    sealed class Lot { public int N; public double Spent; }

    /// <summary>One container by the rule: what lies in it, each stack's age, and how fast it ages there.</summary>
    sealed class Box
    {
        public (int X, int Y, int Z) At;
        public double Room, Rate;
        public readonly Dictionary<string, Lot> Holds = new();
    }

    /// <summary>
    /// The rule, plainly: containers by x, then y, then z; an add goes to the first with room, whole units, and on to the next, never past
    /// the most they hold together; a take comes from the last that has the item; what spent its shelf life turns where it lies.
    /// </summary>
    sealed class Rule
    {
        readonly ItemCatalogue _items;
        readonly double _most;
        public readonly List<Box> Boxes = new();
        public Rule(ItemCatalogue items, double most) => (_items, _most) = (items, most);

        double Vol(string id) => _items.Item(id).VolumeSu;
        double In(Box b) => b.Holds.Sum(h => h.Value.N * Vol(h.Key));
        public double Used => Boxes.Sum(In);
        public double MassKg => Boxes.Sum(b => b.Holds.Sum(h => h.Value.N * _items.Item(h.Key).MassKg));
        public double Capacity => Math.Min(_most, Boxes.Sum(b => b.Room));
        public int Count(string id) => Boxes.Sum(b => b.Holds.TryGetValue(id, out Lot l) ? l.N : 0);
        public void Sort() => Boxes.Sort((a, b) => a.At.X != b.At.X ? a.At.X - b.At.X : a.At.Y != b.At.Y ? a.At.Y - b.At.Y : a.At.Z - b.At.Z);

        public int Add(string id, int n, double spent)
        {
            int left = Math.Min(n, (int)Math.Floor(Math.Min(int.MaxValue, (Math.Max(0, _most - Used) + 1e-7) / Vol(id)))), added = left;
            foreach (Box b in Boxes)
            {
                int k = Math.Min(left, (int)Math.Floor((Math.Max(0, b.Room - In(b)) + 1e-7) / Vol(id)));
                if (k <= 0) continue;
                Lot l = b.Holds.TryGetValue(id, out Lot was) ? was : b.Holds[id] = new Lot();
                l.Spent = (l.Spent * l.N + (_items.Item(id).Spoils ? spent : 0) * k) / (l.N + k);
                l.N += k;
                left -= k;
            }
            return added - left;
        }

        /// <summary>So many taken: each lot with its own age.</summary>
        public List<(int N, double Spent)> Take(string id, int n)
        {
            var lots = new List<(int, double)>();
            for (int i = Boxes.Count - 1; i >= 0 && n > 0; i--)
            {
                if (!Boxes[i].Holds.TryGetValue(id, out Lot l)) continue;
                int k = Math.Min(n, l.N);
                lots.Add((k, l.Spent));
                n -= k;
                if ((l.N -= k) == 0) Boxes[i].Holds.Remove(id);
            }
            return lots;
        }

        public void Pass(double seconds)
        {
            foreach (Box b in Boxes)
            foreach (string id in b.Holds.Keys.Where(k => _items.Item(k).Spoils).ToList())
            {
                Lot l = b.Holds[id];
                l.Spent += seconds * b.Rate / _items.Item(id).ShelfSeconds;
                if (l.Spent < 1) continue;
                b.Holds.Remove(id);
                (b.Holds.TryGetValue(Into, out Lot turned) ? turned : b.Holds[Into] = new Lot()).N += l.N;
            }
        }
    }

    /// <summary>The first container whose counts aren't the rule's, or null.</summary>
    static string Counts(SharedStorage s, Rule r)
    {
        if (!s.Parts.Select(p => p.At).SequenceEqual(r.Boxes.Select(b => b.At))) return $"containers at {string.Join(" ", s.Parts.Select(p => p.At))}, not {string.Join(" ", r.Boxes.Select(b => b.At))}";
        for (int i = 0; i < r.Boxes.Count; i++)
        foreach (string id in s.Parts[i].Select(kv => kv.Key).Union(r.Boxes[i].Holds.Keys))
            if (s.Parts[i].Count(id) != (r.Boxes[i].Holds.TryGetValue(id, out Lot l) ? l.N : 0)) return $"container {i} of {r.Boxes.Count} has {s.Parts[i].Count(id)} {id}, {l?.N ?? 0} by the rule";
        return null;
    }

    /// <summary>The first stack whose age isn't the rule's, or null.</summary>
    static string Ages(SharedStorage s, Rule r)
    {
        for (int i = 0; i < Math.Min(s.Parts.Count, r.Boxes.Count); i++)
        foreach (var (id, l) in r.Boxes[i].Holds)
            if (s.Parts[i].Count(id) > 0 && Math.Abs(s.Parts[i].SpentOf(id) - l.Spent) > 1e-7) return $"container {i}'s {id} {s.Parts[i].SpentOf(id):F6} spent, {l.Spent:F6} by the rule";
        return null;
    }

    /// <summary>The first total that isn't the sum of the containers', or null.</summary>
    string Totals(SharedStorage s, Rule r)
    {
        foreach (string id in s.Select(kv => kv.Key).Union(r.Boxes.SelectMany(b => b.Holds.Keys)))
        {
            if (s.Count(id) != r.Count(id)) return $"{s.Count(id)} {id} in all, {r.Count(id)} in the containers";
            var lots = r.Boxes.Where(b => b.Holds.ContainsKey(id)).Select(b => b.Holds[id]).ToList();
            double mean = _items.Item(id).Spoils ? lots.Sum(l => l.N * l.Spent) / lots.Sum(l => l.N) : 0;
            if (Math.Abs(s.SpentOf(id) - mean) > 1e-7) return $"{id} {s.SpentOf(id):F6} spent, {mean:F6} the mean of the containers'";
        }
        double mass = r.Boxes.Sum(b => b.Holds.Sum(h => h.Value.N * _items.Item(h.Key).MassKg));
        if (Math.Abs(s.UsedSu - r.Used) > 1e-6) return $"{s.UsedSu} SU used, {r.Used} in the containers";
        if (Math.Abs(s.MassKg - mass) > 1e-6) return $"{s.MassKg} kg, {mass} in the containers";
        if (Math.Abs(s.CapacitySu - r.Capacity) > 1e-6) return $"room for {s.CapacitySu}, {r.Capacity} in the containers up to their most";
        return s.Spoils != r.Boxes.Any(b => b.Holds.Keys.Any(k => _items.Item(k).Spoils)) ? $"spoils {s.Spoils}" : null;
    }

    void TestRule()
    {
        Random roll = Rolls.Of("rule");
        List<ItemDef> foods = _items.Items.Where(i => i.Spoils).ToList();
        string counts = null, ages = null, totals = null, told = null, out_ = null, bills = null, cap = null;
        int ops = 0, spoilt = 0, split = 0, away = 0, full = 0;
        for (int hold = 0; hold < 12; hold++)
        {
            List<string> ids = _items.Items.Where(i => !i.Spoils && i.VolumeSu <= 4).OrderBy(_ => roll.Next()).Take(6).Concat(foods).Select(i => i.Id).ToList();
            int n = roll.Next(2, 9);
            var boxes = Enumerable.Range(0, n * 3).Select(_ => (roll.Next(-3, 4), roll.Next(-2, 3), roll.Next(-3, 4))).Distinct().Take(n)
                .Select(at => new Box { At = at, Room = roll.Next(40, 200), Rate = Pick(roll, new[] { 1, 0.25, 0.6, 0 }) }).ToList();
            double most = hold % 3 == 0 ? boxes.Sum(b => b.Room) * 0.7 : double.PositiveInfinity;
            SharedStorage s = Store(most), pack = new(_items, "pack", 1e6) { Clock = () => _now };
            var rule = new Rule(_items, most);
            var rates = new Dictionary<StoragePart, double>();
            void Join(Box b, StoragePart p)
            {
                rule.Boxes.Add(b);
                rule.Sort();
                rates[p] = b.Rate;
                s.Put(p);
            }
            foreach (Box b in boxes) Join(b, new StoragePart(_items, b.Room, b.At));
            int heard = 0;
            s.Changed += (_, k) => heard += k;
            Box outBox = null;
            StoragePart outPart = null;
            for (int op = 0; op < 400; op++, ops++)
            {
                string id = Pick(roll, ids);
                bool food = _items.Item(id).Spoils;
                int k = roll.Next(1, 60), had = rule.Boxes.Sum(b => b.Holds.Values.Sum(l => l.N)), version = s.Version;
                double used = s.UsedSu;
                heard = 0;
                double spent = food ? roll.NextDouble() * 0.9 : 0;
                int kind = roll.Next(12);
                if (kind < 5)
                {
                    int fit = rule.Add(id, k, spent), room = s.RoomFor(id), put = s.Add(id, k, spent);
                    if (put != fit || Math.Min(k, room) != fit) counts ??= $"op {ops}: {put} of {k} {id} went in with room told for {room}, {fit} by the rule";
                    if (fit < k) full++;
                }
                else if (kind < 7)
                {
                    pack.Parts[0].Rate = 0; // (its own time stood still: what comes to it is read as it came)
                    int want = Math.Min(k, rule.Count(id)), holding = pack.Count(id);
                    if (holding > 0) pack.Remove(id, holding);
                    var lots = rule.Take(id, want);
                    if (lots.Count > 1) split++;
                    int moved = s.MoveTo(pack, id, k);
                    if (moved != want) counts ??= $"op {ops}: {moved} {id} moved out of {want}";
                    if (want > 0 && Math.Abs(pack.SpentOf(id) - lots.Sum(l => l.N * l.Spent) / want) > 1e-7) ages ??= $"op {ops}: {want} {id} moved out {pack.SpentOf(id):F6} spent, {lots.Sum(l => l.N * l.Spent) / want:F6} by the rule";
                    if (roll.Next(2) == 0)
                    {
                        int back = rule.Add(id, want, want > 0 ? pack.SpentOf(id) : 0);
                        if (pack.MoveTo(s, id, want) != back) counts ??= $"op {ops}: not {back} of {want} {id} moved back in";
                    }
                }
                else if (kind < 9)
                {
                    var bill = new Bill();
                    foreach (string i in ids.OrderBy(_ => roll.Next()).Take(3))
                        if (rule.Count(i) > 0) bill.Add(i, roll.Next(1, rule.Count(i) + 1));
                    Bill took = bill.Clone();
                    if (!s.TryTake(took)) bills ??= $"op {ops}: a bill it holds not taken";
                    foreach (var (i, m) in bill)
                    {
                        var lots = rule.Take(i, m);
                        if (Math.Abs(took.SpentOf(i) - lots.Sum(l => l.N * l.Spent) / m) > 1e-7) bills ??= $"op {ops}: a bill's {m} {i} {took.SpentOf(i):F6} spent, {lots.Sum(l => l.N * l.Spent) / m:F6} by the rule";
                    }
                    bill.Add(id, rule.Count(id) + 1);
                    if (s.TryTake(bill)) bills ??= $"op {ops}: a bill it is short of taken";
                }
                else if (kind == 9)
                {
                    double seconds = roll.Next(1, 900);
                    int was = rule.Boxes.Sum(b => b.Holds.Count(h => _items.Item(h.Key).Spoils));
                    rule.Pass(seconds);
                    spoilt += was - rule.Boxes.Sum(b => b.Holds.Count(h => _items.Item(h.Key).Spoils));
                    _now += seconds;
                }
                else if (outBox == null && rule.Boxes.Count > 1)
                {
                    int i = roll.Next(rule.Boxes.Count);
                    (outBox, outPart) = (rule.Boxes[i], s.Parts[i]);
                    rule.Boxes.RemoveAt(i);
                    s.TakeOut(outPart);
                    away++;
                    if (outPart.Store != null || !new Bill(outPart).Equals(new Bill(outBox.Holds.Select(h => new KeyValuePair<string, int>(h.Key, h.Value.N)))) || outBox.Holds.Any(h => Math.Abs(outPart.SpentOf(h.Key) - h.Value.Spent) > 1e-7))
                        out_ ??= $"op {ops}: a container taken out has {new Bill(outPart)}";
                }
                else if (outBox != null)
                {
                    Join(outBox, outPart);
                    (outBox, outPart) = (null, null);
                }
                foreach (StoragePart p in s.Parts) p.Rate = rates[p]; // (as the game finds it, now and then)
                int has = rule.Boxes.Sum(b => b.Holds.Values.Sum(l => l.N));
                counts ??= Counts(s, rule) is { } c ? $"op {ops}: {c}" : null;
                ages ??= Ages(s, rule) is { } a ? $"op {ops}: {a}" : null;
                totals ??= Totals(s, rule) is { } t ? $"op {ops}: {t}" : null;
                if (heard != has - had || has != had && s.Version == version) told ??= $"op {ops}: told of {heard} more, {has - had} came; version {version} to {s.Version}";
                if (kind < 7 && s.UsedSu > Math.Max(used, most) + 1e-6) cap ??= $"op {ops}: {s.UsedSu:F1} SU in it of {most:F1} at most";
            }
        }
        Note($"{ops} rolled changes: {split} takes from more than one container, {full} adds with no room for all, {away} containers taken out, {spoilt} stacks spoilt");
        if (split < 20 || full < 20 || away < 20 || spoilt < 20) Fail($"SET-UP MISS: the rolls made too few of a kind of change ({split} split takes, {full} full, {away} taken out, {spoilt} spoilt)");
        Check(counts == null, $"what goes in fills the first container with room, by its cell, and splits on, and what is taken comes out of the last that holds it ({counts ?? "every count, every time"})");
        Check(ages == null, $"each container's stacks keep their own ages through every add, take and move, each at its own container's rate ({ages ?? "every age, every time"})");
        Check(bills == null, $"a bill taken carries the age of what it took from each container ({bills ?? "every one"})");
        Check(totals == null, $"the store's counts, ages, room and mass are its containers' together ({totals ?? "every time"})");
        Check(out_ == null, $"a container taken out has exactly what was in it, as old as it was ({out_ ?? $"{away} times"})");
        Check(told == null, $"every change is told once, as the store changes ({told ?? "every time"})");
        Check(cap == null, $"its containers hold no more together than the store's most ({cap ?? "never"})");
    }

    /// <summary>A bill fits when every unit has a place by the fill order: things too big for the last corners of the containers don't, though the room adds up.</summary>
    void TestFits()
    {
        Random roll = Rolls.Of("fits");
        List<ItemDef> all = _items.Items.Where(i => !i.Spoils).ToList();
        string wrong = null;
        int fit = 0, corners = 0;
        for (int round = 0; round < 400; round++)
        {
            SharedStorage s = Store();
            for (int i = roll.Next(1, 6); i > 0; i--) s.Put(new StoragePart(_items, roll.Next(5, 60), (i, 0, 0)));
            s.Add("iron-ore", roll.Next(40));
            var bill = new Bill();
            for (int i = roll.Next(1, 4); i > 0; i--) bill.Add(Pick(roll, all).Id, roll.Next(1, 6));
            Bill before = s.Contents;
            bool said = s.Fits(bill), room = _items.VolumeOf(bill) <= s.FreeSu;
            if (s.TryAdd(bill) != said) wrong ??= $"round {round}: told {said}, and it went {(said ? "not " : "")}in";
            if (said && !s.Contents.Equals(before.Clone().Add(bill))) wrong ??= $"round {round}: told it fits, and only {s.Contents.Total - before.Total} of {bill.Total} are in";
            if (!said && (!s.Contents.Equals(before) || s.AddAll(bill).IsEmpty)) wrong ??= $"round {round}: told it doesn't fit, and {bill} went in";
            if (said) fit++;
            else if (room) corners++;
        }
        if (fit < 20 || corners < 5) Fail($"SET-UP MISS: {fit} bills fitted and {corners} had the room only in corners");
        Check(wrong == null, $"a bill is said to fit exactly when every unit of it has a place in a container ({wrong ?? $"{fit} did, {corners} had only corners left"})");
    }

    /// <summary>The whole of a store says the same whatever order its things came in, and whichever containers they lie in.</summary>
    void TestWhole()
    {
        Random roll = Rolls.Of("whole");
        var things = _items.Items.Where(i => i.VolumeSu <= 1).OrderBy(_ => roll.Next()).Take(20).Select(i => (i.Id, N: (int)(roll.Next(120, 270) / i.VolumeSu))).ToList(); // (some two containers full)
        SharedStorage one = Hold(3), other = Hold(3);
        foreach (var (id, n) in things) one.Add(id, n);
        foreach (var (id, n) in things.OrderBy(_ => roll.Next()))
        {
            other.Add(id, n / 2);
            other.Add(id, n - n / 2);
        }
        bool apart = Enumerable.Range(0, 3).Any(i => !new Bill(one.Parts[i]).Equals(new Bill(other.Parts[i])));
        if (!apart) Fail("SET-UP MISS: both stores laid their things in the same containers");
        Check(one.Contents.Equals(other.Contents) && one.Contents.ToString() == other.Contents.ToString(), "the whole of a store reads the same whatever order its things came in");
    }

    // ---- Cost ------------------------------------------------------------------------------------------

    void TestCost()
    {
        List<ItemDef> foods = _items.Items.Where(i => i.Spoils).OrderBy(i => i.Id, StringComparer.Ordinal).ToList();
        List<ItemDef> kinds = _items.Items.Where(i => !i.Spoils && i.VolumeSu <= 2).OrderBy(i => i.Id, StringComparer.Ordinal).Take(30 - foods.Count).Concat(foods).ToList();
        var counts = new Dictionary<int, double>();
        foreach (int n in new[] { 1, 4, 40 })
        {
            _now = 0;
            SharedStorage s = Hold(n);
            foreach (ItemDef i in kinds) s.Add(i.Id, (int)(0.5 * n * T1 / kinds.Count / i.VolumeSu));
            foreach (StoragePart p in s.Parts) p.Rate = 0.01;
            const int Ops = 1500;
            var bills = Enumerable.Range(0, Ops).Select(k => Bill.Of((kinds[k % kinds.Count].Id, 1))).ToArray();
            double add = double.MaxValue, take = double.MaxValue, count = double.MaxValue, tick = double.MaxValue, still = double.MaxValue, spent = double.MaxValue;
            long sum = 0;
            for (int round = 0; round < 40; round++)
            {
                add = Math.Min(add, Ns(Ops, k => s.Add(kinds[k % kinds.Count].Id, 1)));
                take = Math.Min(take, Ns(Ops, k => s.TryTake(bills[k])));
                count = Math.Min(count, Ns(20000, k => sum += s.Count(kinds[k % kinds.Count].Id)));
                spent = Math.Min(spent, Ns(2000, k => sum += (long)s.SpentOf(foods[k % foods.Count].Id)));
                tick = Math.Min(tick, Ns(20000, _ => { _now += 1.0 / 60; sum += s.Version; }));
                still = Math.Min(still, Ns(20000, _ => sum += s.Version));
            }
            counts[n] = count + tick;
            Note($"{n} containers, {s.Stacks.Count()} kinds in {s.UsedSu:F0} of {s.CapacitySu:F0} SU: Add {add:F0} ns, TryTake {take:F0} ns, Count {count:F1} ns, SpentOf {spent:F1} ns, a tick of its ages {tick:F1} ns, a tick with the clock still {still:F1} ns ({sum % 7})");
        }
        // (Walked, 40 containers would cost some 40 times one.)
        Check(counts[40] < 5 * counts[1], $"a count and a tick of a store's ages cost no more with 40 containers than with one ({counts[1]:F0} ns with 1, {counts[4]:F0} with 4, {counts[40]:F0} with 40)");
    }

    static double Ns(int runs, Action<int> action)
    {
        long from = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < runs; i++) action(i);
        return System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalNanoseconds / runs;
    }
}
