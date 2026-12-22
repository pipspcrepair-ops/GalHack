using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace GalHack.Items;

/// <summary>
/// The one shared storage of a structure: every container on it adds capacity to this single
/// inventory, and every machine takes its inputs from it and puts its products back (design
/// section 18). Capacity is in storage units; an item's volume says how much one unit takes.
///
/// <see cref="Version"/> goes up on every change, so a screen knows when to redraw and a queue
/// when to replan, without comparing contents.
///
/// Each stack keeps its age (F36, food spoiling; <see cref="IAged"/>): the share of its shelf life its units have spent, the mean over
/// them. Units added bring theirs, taken ones take the stack's, and a move between two stores (<see cref="MoveTo"/>, or a bill taken
/// from one and added to the other) keeps it. A store in play has its game's <see cref="Clock"/> and remembers when its ages were last
/// worked out: whatever reads or changes it first brings them up to now (<see cref="CatchUp"/>, the one place), at the rate last found for
/// it, so an age is right whenever it is asked, and nothing runs on a store nobody asks about. A stack at the end of its shelf life turns
/// into what it spoils into, never lost.
/// </summary>
public sealed class SharedStorage : IAged, IEnumerable<KeyValuePair<string, int>>
{
    const double Epsilon = 1e-9;
    /// <summary>As old as a stack is told to be before its store's rate is found: it doesn't spoil on a guess.</summary>
    const double NearlySpent = 1 - Epsilon;

    readonly ItemCatalogue _items;
    readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    /// <summary>The ages of the stacks that spoil, fresh ones too: every stack <see cref="Age"/> runs on.</summary>
    readonly Dictionary<string, double> _spent = new(StringComparer.Ordinal);
    double _capacity, _used, _mass, _rate = 1, _at;
    int _version;
    /// <summary>The rate has been found since its first food came in.</summary>
    bool _found = true;

    public string Name { get; set; }
    public int Version { get { CatchUp(); return _version; } }
    public double UsedSu { get { CatchUp(); return _used; } }
    public double MassKg { get { CatchUp(); return _mass; } }

    /// <summary>The game's clock, s of play, its ages are kept by; null for a store with no time of its own (<see cref="Age"/> alone runs it on).</summary>
    public Func<double> Clock { get; init; }

    /// <summary>Total storage units. Infinite for a spill crate.</summary>
    public double CapacitySu
    {
        get => _capacity;
        set
        {
            if (value == _capacity) return;
            _capacity = value;
            _version++;
        }
    }

    public double FreeSu => Math.Max(0, _capacity - UsedSu);
    /// <summary>More inside than there is room for (a container was taken away).</summary>
    public bool OverCapacity => UsedSu > _capacity + Epsilon;
    public ItemCatalogue Catalogue => _items;

    public SharedStorage(ItemCatalogue items, string name, double capacitySu)
    {
        _items = items;
        Name = name;
        _capacity = capacitySu;
    }

    public static SharedStorage Unbounded(ItemCatalogue items, string name, Func<double> clock = null) => new(items, name, double.PositiveInfinity) { Clock = clock };

    /// <summary>Its stacks by item id and count, as a bill reads them (with <see cref="SpentOf"/> for their ages).</summary>
    public IEnumerator<KeyValuePair<string, int>> GetEnumerator()
    {
        CatchUp();
        return _counts.GetEnumerator();
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    public int Count(string id)
    {
        CatchUp();
        return _counts.TryGetValue(_items.Current(id), out int n) ? n : 0;
    }

    public int this[string id] => Count(id);
    public bool IsEmpty => _counts.Count == 0;

    /// <summary>Everything inside, as a bill (a copy), with each stack's age.</summary>
    public Bill Contents => new(this);

    /// <summary>The share of its shelf life a stack has spent, the mean over its units: 0 fresh, and for anything that never spoils.</summary>
    public double SpentOf(string id)
    {
        CatchUp();
        id = _items.Current(id);
        if (!_spent.TryGetValue(id, out double s) || _found || Clock == null) return s;
        return Guessed(id, s, Clock() - _at);
    }

    /// <summary>
    /// How fast its stacks age, against their shelf life's own rate: 1 at room temperature, less the colder it is where the store lies,
    /// 0 frozen. Its holder finds it now and then: the time up to then has run at the rate before, and what follows runs at this one. For
    /// food put in a store that held none, the first found after it counts from when it came in.
    /// </summary>
    public double Rate
    {
        get => _rate;
        set
        {
            CatchUp();
            _rate = value;
            _found = true;
            CatchUp();
        }
    }

    /// <summary>It holds something that spoils: only then does its holder need to ask how cold it is there.</summary>
    public bool Spoils => _spent.Count > 0;

    /// <summary>Its ages brought up to the clock: every reading and every change of it comes through here first. Nothing to do twice at one time of the clock.</summary>
    void CatchUp()
    {
        if (_spent.Count == 0 || !_found || Clock == null) return;
        double now = Clock(), since = now - _at;
        if (since == 0) return;
        _at = now;
        Run(since);
    }

    /// <summary>The same before a change of what it holds, its first food's rate not found yet or not.</summary>
    void Settle()
    {
        CatchUp();
        if (_found || Clock == null) return;
        double now = Clock(), since = now - _at;
        _at = now;
        foreach (string id in _spent.Keys)
        {
            ref double spent = ref CollectionsMarshal.GetValueRefOrNullRef(_spent, id);
            spent = Guessed(id, spent, since);
        }
    }

    /// <summary>What a stack has spent so long on, its store's rate not found since its first food came in: by the rate last known, never spoilt by it.</summary>
    double Guessed(string id, double spent, double seconds) =>
        Math.Max(spent, Math.Min(NearlySpent, spent + seconds * _rate / _items.Item(id).ShelfSeconds));

    /// <summary>Runs the store's time on by <paramref name="seconds"/> more, whatever its clock has (tests, and a store with no clock).</summary>
    public void Age(double seconds)
    {
        CatchUp();
        Run(seconds);
    }

    /// <summary>
    /// So long at its <see cref="Rate"/>: each stack that spoils spends that share of its shelf life, and one that has spent it all turns
    /// into what it spoils into, its count kept (never lost, even past the store's room, as a shrunk store keeps what it held).
    /// </summary>
    void Run(double seconds)
    {
        if (_spent.Count == 0 || seconds <= 0 || _rate <= 0) return;
        List<string> spoiled = null;
        foreach (string id in _spent.Keys)
        {
            ref double spent = ref CollectionsMarshal.GetValueRefOrNullRef(_spent, id);
            spent += seconds * _rate / _items.Item(id).ShelfSeconds;
            if (spent >= 1) (spoiled ??= new()).Add(id);
        }
        if (spoiled == null) return;
        foreach (string id in spoiled)
        {
            int n = Count(id);
            Change(id, -n, 0);
            Change(_items.Item(id).SpoilsInto, n, 0);
        }
    }

    /// <summary>Stacks for a screen: by category, then rarity, then name.</summary>
    public IEnumerable<(ItemDef Item, int Count)> Stacks
    {
        get
        {
            CatchUp();
            return _counts.Select(kv => (Item: _items.Item(kv.Key), Count: kv.Value))
                .OrderBy(s => s.Item.Category).ThenBy(s => s.Item.Rarity).ThenBy(s => s.Item.Name, StringComparer.Ordinal);
        }
    }

    /// <summary>How many of an item still fit.</summary>
    public int RoomFor(string id)
    {
        if (double.IsPositiveInfinity(_capacity)) return int.MaxValue;
        double v = _items.Item(id).VolumeSu;
        return (int)Math.Min(int.MaxValue, Math.Floor((FreeSu + Epsilon) / v));
    }

    /// <summary>True if every unit of a bill fits at once.</summary>
    public bool Fits(Bill bill) => double.IsPositiveInfinity(_capacity) || _items.VolumeOf(bill) <= FreeSu + Epsilon;

    /// <summary>Adds as many as fit and returns how many went in: fresh, or having spent <paramref name="spent"/> of their shelf life.</summary>
    public int Add(string id, int count, double spent = 0)
    {
        int added = Math.Min(count, RoomFor(id));
        if (added <= 0) return 0;
        Change(id, added, spent);
        return added;
    }

    /// <summary>Adds all of a bill that fits, with its ages, and returns what didn't (never lost: the caller spills it), with theirs.</summary>
    public Bill AddAll(Bill bill)
    {
        var left = new Bill();
        foreach (var (id, n) in bill)
        {
            int added = Add(id, n, bill.SpentOf(id));
            if (added < n) left.Add(id, n - added, bill.SpentOf(id));
        }
        return left;
    }

    /// <summary>All or nothing, with the bill's ages.</summary>
    public bool TryAdd(Bill bill)
    {
        if (!Fits(bill)) return false;
        foreach (var (id, n) in bill) Change(id, n, bill.SpentOf(id));
        return true;
    }

    /// <summary>
    /// Moves up to <paramref name="count"/> of an item into another store, as many as are here and fit there, their age with them;
    /// returns how many moved. The one way a stack goes from store to store by the unit.
    /// </summary>
    public int MoveTo(SharedStorage to, string id, int count)
    {
        double spent = SpentOf(id);
        int n = Math.Min(Math.Min(count, Count(id)), to.RoomFor(id));
        if (n <= 0) return 0;
        Change(id, -n, 0);
        to.Change(id, n, spent);
        return n;
    }

    public bool Has(Bill bill) => bill.All(kv => Count(kv.Key) >= kv.Value);

    /// <summary>What a bill needs beyond what's here.</summary>
    public Bill Missing(Bill bill)
    {
        var missing = new Bill();
        foreach (var (id, n) in bill)
            if (Count(id) < n) missing.Add(id, n - Count(id));
        return missing;
    }

    /// <summary>
    /// Takes a whole bill, or nothing if any of it is short. The bill is given the ages of what it took, so what it then puts
    /// elsewhere keeps them.
    /// </summary>
    public bool TryTake(Bill bill)
    {
        if (!Has(bill)) return false;
        foreach (var (id, n) in bill.ToList())
        {
            bill.Age(id, SpentOf(id));
            Change(id, -n, 0);
        }
        return true;
    }

    /// <summary>Removes up to <paramref name="count"/> and returns how many came out (used up or gone: a move between stores is <see cref="MoveTo"/>).</summary>
    public int Remove(string id, int count)
    {
        int removed = Math.Min(count, Count(id));
        if (removed > 0) Change(id, -removed, 0);
        return removed;
    }

    /// <summary>
    /// Takes out whatever no longer fits after the capacity shrank, newest-looking (largest
    /// volume) first so few stacks are split. The caller spills it to a crate.
    /// </summary>
    public Bill TakeOverflow()
    {
        var overflow = new Bill();
        foreach (var (item, _) in Stacks.OrderByDescending(s => s.Item.VolumeSu).ToList())
        {
            if (!OverCapacity) break;
            double excess = UsedSu - _capacity;
            int n = Math.Min(Count(item.Id), (int)Math.Ceiling(excess / item.VolumeSu - Epsilon));
            if (n <= 0) continue;
            overflow.Add(item.Id, n, SpentOf(item.Id));
            Change(item.Id, -n, 0);
        }
        return overflow;
    }

    /// <summary>
    /// Every change goes in under the item's id today, so an old id never makes a second stack. Units added bring their age
    /// (<paramref name="spent"/>), and the stack's becomes the mean; units taken leave the rest theirs.
    /// </summary>
    void Change(string id, int delta, double spent)
    {
        Settle();
        id = _items.Current(id);
        ItemDef item = _items.Item(id);
        int was = Count(id), n = was + delta;
        bool none = _spent.Count == 0;
        if (n < 0) throw new InvalidOperationException($"{Name}: {id} would go below zero");
        if (n == 0) _counts.Remove(id);
        else _counts[id] = n;
        if (n == 0 || !item.Spoils) _spent.Remove(id);
        else if (delta > 0) _spent[id] = (SpentOf(id) * was + Math.Max(0, spent) * delta) / n;
        if (none && _spent.Count > 0 && Clock != null) (_at, _found) = (Clock(), false); // its first food: kept from now, at the rate found next
        _used += item.VolumeSu * delta;
        _mass += item.MassKg * delta;
        if (_counts.Count == 0) _used = _mass = 0; // no drift from summing fractions
        _version++;
        Changed?.Invoke(id, delta);
    }

    /// <summary>Every add and take, as it happens: the item and the count (negative: taken). The one point a watcher hears them all.</summary>
    public event Action<string, int> Changed;
}
