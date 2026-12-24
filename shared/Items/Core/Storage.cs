using System;
using System.Collections.Generic;
using System.Linq;

namespace GalHack.Items;

/// <summary>
/// The one shared storage of a structure: every container on it is a part of this single inventory (<see cref="StoragePart"/>), and
/// every machine takes its inputs from it and puts its products back (design section 18). Whoever asks it for anything asks the whole:
/// its counts, room, mass and version are kept totals over its containers, so no reading walks them. A structure may have more than one
/// (its cargo's containers one, its cold store another); a pack, a bag, a locker or a device's hopper is a store of one part.
///
/// Which container a thing lies in follows one rule. What goes in goes to the first container, by its cell (x, then y, then z), with room
/// for it, and splits on to the next; what is taken comes out of the last that holds it. A store may be told which of its containers come
/// after the others in that order (<see cref="Later"/>). What already lies in one stays there. A container joins with what it holds
/// (<see cref="Put"/>) and leaves with exactly that (<see cref="TakeOut"/>). Capacity is in storage units; an item's volume says how much
/// one unit takes.
///
/// <see cref="Version"/> goes up on every change, so a screen knows when to redraw and a queue
/// when to replan, without comparing contents.
///
/// Each stack keeps its age (F36, food spoiling; <see cref="IAged"/>): the share of its shelf life its units have spent, the mean over
/// them, kept by each container for its own. Units added bring theirs, taken ones take their stack's, and a move between two stores
/// (<see cref="MoveTo"/>, or a bill taken from one and added to the other) keeps it. A store in play has its game's <see cref="Clock"/>
/// and knows when its next stack spoils: an age is worked out when it is asked for, and nothing runs on a store till that time comes
/// (<see cref="CatchUp"/>, the one place). A stack at the end of its shelf life turns into what it spoils into, never lost.
/// </summary>
public sealed class SharedStorage : IAged, IEnumerable<KeyValuePair<string, int>>
{
    const double Epsilon = StoragePart.Epsilon;

    readonly ItemCatalogue _items;
    readonly List<StoragePart> _parts = new();
    readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    /// <summary>The most all its parts hold together, however much room they have.</summary>
    readonly double _most;
    double _capacity, _used, _mass, _due = double.PositiveInfinity;
    int _version;
    /// <summary>How many of its parts hold something that spoils.</summary>
    int _aging;

    public string Name { get; set; }
    public int Version { get { CatchUp(); return _version; } }
    public double UsedSu { get { CatchUp(); return _used; } }
    public double MassKg { get { CatchUp(); return _mass; } }

    /// <summary>The game's clock, s of play, its ages are kept by; null for a store with no time of its own (<see cref="Age"/> alone runs it on).</summary>
    public Func<double> Clock { get; init; }

    /// <summary>
    /// Whether a part comes after the others in the one order things go in by, and so is the first they are taken from (a fridge that keeps
    /// nothing cold); asked at each fill and take, so it is never out of date. Null for a store filled by its parts' cells alone.
    /// </summary>
    public Func<StoragePart, bool> Later { get; init; }

    /// <summary>Total storage units: its parts' room together, up to its most. Infinite for a spill crate.</summary>
    public double CapacitySu => _capacity;
    public double FreeSu { get { CatchUp(); return Math.Max(0, _capacity - _used); } }
    /// <summary>Whether so many units of an item go in is its parts' to say, each by its own room (one past its room, food turned in it, takes none of another's); together only up to its most.</summary>
    int UpToMost(ItemDef item) => Whole((_most - _used + Epsilon) / item.VolumeSu);
    public ItemCatalogue Catalogue => _items;

    /// <summary>Its parts, by their cells.</summary>
    public IReadOnlyList<StoragePart> Parts => _parts;

    /// <summary>Its parts in the order they fill now: by their cells, any that come <see cref="Later"/> after the rest.</summary>
    IReadOnlyList<StoragePart> Filling()
    {
        if (Later == null || !_parts.Exists(p => Later(p))) return _parts;
        return _parts.OrderBy(p => Later(p)).ToList(); // (a stable sort: by cell among themselves)
    }

    SharedStorage(double mostSu, ItemCatalogue items, string name)
    {
        _items = items;
        Name = name;
        _most = mostSu;
    }

    /// <summary>A store of one part: a pack, a bag, a locker, a device's hopper.</summary>
    public SharedStorage(ItemCatalogue items, string name, double capacitySu) : this(double.PositiveInfinity, items, name) => Put(new StoragePart(items, capacitySu));

    /// <summary>A structure's store, to be given its containers (<see cref="Put"/>): together they hold <paramref name="mostSu"/> at most.</summary>
    public static SharedStorage OfContainers(ItemCatalogue items, string name, double mostSu, Func<double> clock = null, Func<StoragePart, bool> later = null) => new(mostSu, items, name) { Clock = clock, Later = later };

    public static SharedStorage Unbounded(ItemCatalogue items, string name, Func<double> clock = null) => new(items, name, double.PositiveInfinity) { Clock = clock };

    // ---- What it holds ----------------------------------------------------------------------------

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
        return _counts.GetValueOrDefault(_items.Current(id));
    }

    public int this[string id] => Count(id);
    public bool IsEmpty => _counts.Count == 0;

    /// <summary>Everything inside, as a bill (a copy), with each stack's age.</summary>
    public Bill Contents => new(this);

    /// <summary>The share of its shelf life a stack has spent, the mean over its units in every part: 0 fresh, and for anything that never spoils.</summary>
    public double SpentOf(string id)
    {
        CatchUp();
        if (_aging == 0) return 0;
        ItemDef item = _items.Item(id);
        if (!item.Spoils) return 0;
        double now = Now, sum = 0;
        int units = 0;
        foreach (StoragePart p in _parts)
        {
            if (!p.Spoils || p.Has(item.Id) is not (> 0 and int n)) continue;
            double spent = p.Spent(item.Id, now);
            if (n == _counts[item.Id]) return spent; // all of it here
            sum += spent * n;
            units += n;
        }
        return units > 0 ? sum / units : 0;
    }

    /// <summary>It holds something that spoils.</summary>
    public bool Spoils => _aging > 0;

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

    // ---- Its parts ----------------------------------------------------------------------------------

    /// <summary>
    /// A part joins with what it holds, at its place in the order, its ages running on from now. One that is part of another store leaves
    /// that first. A new one put back from a record comes with what that says it held (<paramref name="holds"/>), all of it, past its room
    /// too: food takes more once it has turned.
    /// </summary>
    public void Put(StoragePart part, Bill holds = null)
    {
        if (part.Store == this) return;
        part.Store?.TakeOut(part);
        CatchUp();
        int at = _parts.FindIndex(p => p.At.CompareTo(part.At) >= 0);
        if (at < 0) at = _parts.Count;
        else if (_parts[at].At == part.At) throw new InvalidOperationException($"{Name}: two containers at {part.At}");
        _parts.Insert(at, part);
        part.Enter(this);
        Joined(part, 1);
        if (holds == null) return;
        foreach (var (id, n) in holds)
        {
            Change(part, _items.Item(id), n, holds.SpentOf(id));
            Told(_items.Item(id), n);
        }
    }

    /// <summary>A part leaves with exactly what it holds, as old as it is now.</summary>
    public void TakeOut(StoragePart part)
    {
        CatchUp();
        if (!_parts.Remove(part)) throw new InvalidOperationException($"{Name}: the container at {part.At} is none of its own");
        part.Leave();
        Foresee();
        Joined(part, -1);
    }

    /// <summary>The totals with a part's own put on them, or taken off (<paramref name="sign"/> -1), and told.</summary>
    void Joined(StoragePart part, int sign)
    {
        if (part.Spoils) _aging += sign;
        _used += sign * part.Used;
        _mass += sign * part.Mass;
        _capacity = Math.Min(_most, _parts.Sum(p => p.RoomSu));
        _version++;
        foreach (var (id, n) in part.Stock) Tally(id, sign * n);
        if (Changed != null)
            foreach (var (id, n) in part.Stock.ToList()) Changed(id, sign * n);
    }

    void Tally(string id, int delta)
    {
        int n = _counts.GetValueOrDefault(id) + delta;
        if (n == 0) _counts.Remove(id);
        else _counts[id] = n;
        if (_counts.Count == 0) _used = _mass = 0; // no drift from summing fractions
    }

    // ---- Time -----------------------------------------------------------------------------------------

    double Now => Clock?.Invoke() ?? 0;

    /// <summary>What has spoilt by now turned: every reading and every change comes through here first. Nothing to do before the time its next stack spoils.</summary>
    internal void CatchUp()
    {
        if (_due == double.PositiveInfinity) return;
        double now = Now;
        if (now < _due) return;
        _due = double.PositiveInfinity; // (what hears of it may read this store)
        foreach (StoragePart p in _parts)
            if (p.Due <= now)
            {
                p.Fold(now);
                Turn(p);
            }
        Foresee();
    }

    /// <summary>When its first stack spoils, of all its parts'.</summary>
    internal void Foresee()
    {
        double due = double.PositiveInfinity;
        foreach (StoragePart p in _parts) due = Math.Min(due, p.Due);
        _due = due;
    }

    /// <summary>A part's stacks that have spent their shelf life turn into what they spoil into, where they lie, their count kept (never lost, even past its room).</summary>
    void Turn(StoragePart p)
    {
        if (p.Spoilt() is { } spoilt)
            foreach (string id in spoilt)
            {
                ItemDef was = _items.Item(id), into = _items.Item(was.SpoilsInto);
                int n = p.Has(id);
                Change(p, was, -n, 0);
                Change(p, into, n, 0);
                Told(was, -n);
                Told(into, n);
            }
        p.Foresee();
    }

    /// <summary>Runs the store's time on by <paramref name="seconds"/> more, whatever its clock has (tests, and a store with no clock).</summary>
    public void Age(double seconds)
    {
        CatchUp();
        double now = Now;
        foreach (StoragePart p in _parts)
        {
            if (!p.Spoils) continue;
            if (Clock != null) p.Fold(now);
            p.Run(seconds);
            Turn(p);
        }
    }

    // ---- In ------------------------------------------------------------------------------------------

    /// <summary>How many of an item still fit.</summary>
    public int RoomFor(string id)
    {
        if (double.IsPositiveInfinity(_capacity)) return int.MaxValue;
        CatchUp();
        return Room(_items.Item(id), int.MaxValue);
    }

    /// <summary>How many of <paramref name="most"/> units of an item go in, part by part.</summary>
    int Room(ItemDef item, int most)
    {
        most = Math.Min(most, UpToMost(item));
        int n = 0;
        for (int i = 0; i < _parts.Count && n < most; i++) n += Math.Min(most - n, _parts[i].Fits(item));
        return n;
    }

    internal static int Whole(double units) => units >= int.MaxValue ? int.MaxValue : (int)Math.Floor(units);

    /// <summary>True if every unit of a bill fits at once, each stack where the rule puts it.</summary>
    public bool Fits(Bill bill)
    {
        if (double.IsPositiveInfinity(_capacity)) return true;
        double volume = _items.VolumeOf(bill);
        CatchUp();
        if (volume > _most - _used + Epsilon) return false;
        foreach (StoragePart p in _parts)
            if (p.RoomSu - p.Used + Epsilon >= volume) return true; // (a container that takes it all has its room left when the fill reaches it)
        double[] free = Filling().Select(p => Math.Max(0, p.RoomSu - p.Used)).ToArray();
        foreach (var (id, n) in bill)
        {
            double v = _items.Item(id).VolumeSu;
            int left = n;
            for (int i = 0; i < free.Length && left > 0; i++)
            {
                int k = Math.Min(left, Whole((free[i] + Epsilon) / v));
                free[i] -= k * v;
                left -= k;
            }
            if (left > 0) return false;
        }
        return true;
    }

    /// <summary>Adds as many as fit and returns how many went in: fresh, or having spent <paramref name="spent"/> of their shelf life.</summary>
    public int Add(string id, int count, double spent = 0) => Add(_items.Item(id), count, spent, null);

    int Add(ItemDef item, int count, double spent, StoragePart only)
    {
        CatchUp();
        int n = Lay(item, count, spent, only);
        if (n > 0) Told(item, n);
        return n;
    }

    /// <summary>Units laid in the parts by the fill order, or in one alone, as many as fit; returns how many.</summary>
    int Lay(ItemDef item, int count, double spent, StoragePart only = null)
    {
        int most = Math.Min(count, UpToMost(item)), laid = 0;
        IReadOnlyList<StoragePart> parts = Filling();
        for (int i = 0; i < parts.Count && laid < most; i++)
        {
            StoragePart p = parts[i];
            if (only != null && p != only) continue;
            int n = Math.Min(most - laid, p.Fits(item));
            if (n == 0) continue;
            Change(p, item, n, spent);
            laid += n;
        }
        return laid;
    }

    /// <summary>
    /// Adds all of a bill that fits, with its ages, and returns what didn't (never lost: the caller spills it), with theirs: by the fill
    /// order, or into <paramref name="only"/> one part of its own (what a container held, back in it).
    /// </summary>
    public Bill AddAll(Bill bill, StoragePart only = null)
    {
        var left = new Bill();
        foreach (var (id, n) in bill)
        {
            int added = Add(_items.Item(id), n, bill.SpentOf(id), only);
            if (added < n) left.Add(id, n - added, bill.SpentOf(id));
        }
        return left;
    }

    /// <summary>All or nothing, with the bill's ages.</summary>
    public bool TryAdd(Bill bill)
    {
        if (!Fits(bill)) return false;
        foreach (var (id, n) in bill) Add(id, n, bill.SpentOf(id));
        return true;
    }

    // ---- Out ------------------------------------------------------------------------------------------

    /// <summary>
    /// Moves up to <paramref name="count"/> of an item into another store, as many as are here and fit there, the age of each with it;
    /// returns how many moved. The one way a stack goes from store to store by the unit.
    /// </summary>
    public int MoveTo(SharedStorage to, string id, int count)
    {
        ItemDef item = _items.Item(id);
        to.CatchUp();
        int n = to.Room(item, Math.Min(count, Count(id)));
        if (n <= 0) return 0;
        IReadOnlyList<StoragePart> parts = Filling();
        int from = parts.Count - 1;
        for (int left = n; left > 0;)
        {
            var (units, spent) = Lot(item, left, parts, ref from);
            to.Lay(item, units, spent);
            left -= units;
        }
        Told(item, -n);
        to.Told(item, n);
        return n;
    }

    /// <summary>Up to <paramref name="count"/> units taken from the last of its parts (<see cref="Filling"/>) that holds them, of those up to <paramref name="from"/>, and their age.</summary>
    (int Units, double Spent) Lot(ItemDef item, int count, IReadOnlyList<StoragePart> parts, ref int from)
    {
        for (; from >= 0; from--)
        {
            StoragePart p = parts[from];
            int n = p.IsEmpty ? 0 : Math.Min(count, p.Has(item.Id));
            if (n == 0) continue;
            double spent = item.Spoils ? p.Spent(item.Id, Now) : 0;
            Change(p, item, -n, 0);
            return (n, spent);
        }
        throw new InvalidOperationException($"{Name}: {item.Id} would go below zero");
    }

    /// <summary>So many units (they are here) taken, from the last part that holds them back; returns their mean age.</summary>
    double Draw(ItemDef item, int count)
    {
        double sum = 0;
        IReadOnlyList<StoragePart> parts = Filling();
        int from = parts.Count - 1;
        for (int left = count; left > 0;)
        {
            var (units, spent) = Lot(item, left, parts, ref from);
            sum += units * spent;
            left -= units;
        }
        Told(item, -count);
        return sum / count;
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
        foreach (var (id, n) in bill.ToList()) bill.Age(id, Draw(_items.Item(id), n));
        return true;
    }

    /// <summary>Removes up to <paramref name="count"/> and returns how many came out (used up or gone: a move between stores is <see cref="MoveTo"/>).</summary>
    public int Remove(string id, int count)
    {
        int removed = Math.Min(count, Count(id));
        if (removed <= 0) return 0;
        Draw(_items.Item(id), removed);
        return removed;
    }

    /// <summary>Removes up to <paramref name="count"/> out of one of its parts alone, and returns how many came out.</summary>
    public int Remove(string id, int count, StoragePart only)
    {
        if (only.Store != this) throw new InvalidOperationException($"{Name}: the container at {only.At} is none of its own");
        CatchUp();
        ItemDef item = _items.Item(id);
        int removed = Math.Min(count, only.Has(item.Id));
        if (removed <= 0) return 0;
        Change(only, item, -removed, 0);
        Told(item, -removed);
        return removed;
    }

    /// <summary>Every change of what a part holds, its totals with it. (Under the item's id today, so an old id never makes a second stack.)</summary>
    void Change(StoragePart p, ItemDef item, int delta, double spent)
    {
        bool aging = p.Spoils;
        p.Change(item, delta, spent);
        if (p.Spoils != aging) _aging += aging ? -1 : 1;
        _used += item.VolumeSu * delta;
        _mass += item.MassKg * delta;
        Tally(item.Id, delta);
    }

    void Told(ItemDef item, int delta)
    {
        _version++;
        Changed?.Invoke(item.Id, delta);
    }

    /// <summary>Every add and take, as it happens: the item and the count (negative: taken). The one point a watcher hears them all.</summary>
    public event Action<string, int> Changed;
}
