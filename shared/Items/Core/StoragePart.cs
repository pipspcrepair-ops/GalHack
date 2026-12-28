using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GalHack.Items;

/// <summary>
/// One container's share of a <see cref="SharedStorage"/>: the stacks that lie in it, its room and where it stands. A structure's
/// container or fridge keeps its part on its block's own record, so what is in it goes wherever the block goes; a pack, a bag, a locker and a
/// device's hopper are stores of one part, which stands nowhere.
///
/// Its stacks have ages of their own (<see cref="IAged"/>) and its own <see cref="Rate"/>, as each container lies in its own warmth. Its
/// time is its store's clock's, and stands still while it is in no store. Only the store it is in changes what it holds.
/// </summary>
public sealed class StoragePart : IAged, IEnumerable<KeyValuePair<string, int>>
{
    internal const double Epsilon = 1e-9;
    /// <summary>As old as a stack is told to be before its part's rate is found: it doesn't spoil on a guess.</summary>
    const double NearlySpent = 1 - Epsilon;
    /// <summary>A stack this old has spent its shelf life (short of 1 by no more than the arithmetic's own error).</summary>
    const double Over = 1 - 1e-12;

    readonly ItemCatalogue _items;
    readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    /// <summary>The ages of the stacks that spoil, fresh ones too, as they were at <see cref="_at"/>.</summary>
    readonly Dictionary<string, double> _spent = new(StringComparer.Ordinal);
    double _rate = 1, _at;
    /// <summary>The rate has been found since its first food came in.</summary>
    bool _found = true;

    /// <summary>Its container's anchor cell: what a store orders its parts by, x, then y, then z.</summary>
    public (int X, int Y, int Z) At { get; }

    /// <summary>Its container's room, storage units.</summary>
    public double RoomSu { get; }

    /// <summary>The store it is a part of now, or null.</summary>
    public SharedStorage Store { get; private set; }

    /// <summary>The store it was last a part of, while it is in none: which of its structure's a container taken down or replaced was in.</summary>
    public SharedStorage LeftStore { get; private set; }

    public StoragePart(ItemCatalogue items, double roomSu, (int X, int Y, int Z) at = default)
    {
        _items = items;
        RoomSu = roomSu;
        At = at;
    }

    internal double Used { get; private set; }
    internal double Mass { get; private set; }
    /// <summary>When its first stack spoils, by its store's clock; never while none does. (One taken out since may leave it early: it is worked out again then.)</summary>
    internal double Due { get; private set; } = double.PositiveInfinity;

    public double UsedSu { get { Store?.CatchUp(); return Used; } }
    public double MassKg { get { Store?.CatchUp(); return Mass; } }
    public bool IsEmpty => _counts.Count == 0;
    /// <summary>It holds something that spoils: only then does its holder need to ask how cold it is there.</summary>
    public bool Spoils => _spent.Count > 0;

    public int Count(string id)
    {
        Store?.CatchUp();
        return Has(_items.Current(id));
    }

    /// <summary>The share of its shelf life its stack of an item has spent: 0 fresh, and for anything that never spoils.</summary>
    public double SpentOf(string id)
    {
        Store?.CatchUp();
        return Spent(_items.Current(id), Now);
    }

    /// <summary>
    /// How long its stack of an item still has, s, at the rate it ages here now: never up (infinite) for what doesn't spoil or lies frozen.
    /// It is time left and not freshness: the fresher of two stacks spoils first if it lies in the warm and the other in the cold.
    /// </summary>
    public double SecondsLeft(string id)
    {
        double spent = SpentOf(id);
        ItemDef item = _items.Item(id);
        return item.Spoils && _rate > 0 ? (1 - spent) * item.ShelfSeconds / _rate : double.PositiveInfinity;
    }

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator()
    {
        Store?.CatchUp();
        return _counts.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// How fast its stacks age, against their shelf life's own rate: 1 at room temperature, less the colder it is where it stands, 0
    /// frozen. Its holder finds it now and then: the time up to then has run at the rate before, and what follows runs at this one. For
    /// food put in a part that held none, the first found after it counts from when it came in.
    /// </summary>
    public double Rate
    {
        get => _rate;
        set
        {
            if (_found) Fold(Now);
            _rate = value;
            _found = true;
            Foresee();
            Store?.CatchUp();
        }
    }

    // ---- Its store's side ------------------------------------------------------------------------

    /// <summary>Its store's clock now; where it stopped, in no store or in one with no clock.</summary>
    double Now => Store?.Clock is { } clock ? clock() : _at;

    /// <summary>How many it holds of an item, by its id today.</summary>
    internal int Has(string id) => _counts.GetValueOrDefault(id);

    /// <summary>What a stack has spent by <paramref name="now"/>, at its rate; never told as spoilt before it is.</summary>
    internal double Spent(string id, double now) => _spent.TryGetValue(id, out double was) ? now > _at ? Later(id, was, now - _at) : was : 0;

    double Later(string id, double was, double seconds) => Math.Max(was, Math.Min(NearlySpent, was + seconds * _rate / _items.Item(id).ShelfSeconds));

    /// <summary>What it holds, as it was last brought up to date.</summary>
    internal IEnumerable<KeyValuePair<string, int>> Stock => _counts;

    /// <summary>How many units of an item still go in it.</summary>
    internal int Fits(ItemDef item) => RoomSu - Used + Epsilon is var free && free < item.VolumeSu ? 0 : SharedStorage.Whole(free / item.VolumeSu);

    /// <summary>Its stacks' ages brought up to <paramref name="now"/>: at its rate, or while that isn't found by the one last known, spoilt by no guess.</summary>
    internal void Fold(double now)
    {
        double since = now - _at;
        _at = now;
        if (since <= 0) return;
        if (_found) Run(since);
        else foreach (string id in _spent.Keys) SpentIn(id) = Later(id, _spent[id], since);
    }

    /// <summary>So long at its <see cref="Rate"/>: each stack that spoils spends that share of its shelf life.</summary>
    internal void Run(double seconds)
    {
        if (seconds <= 0 || _rate <= 0) return;
        foreach (string id in _spent.Keys) SpentIn(id) += seconds * _rate / _items.Item(id).ShelfSeconds;
    }

    ref double SpentIn(string id) => ref CollectionsMarshal.GetValueRefOrNullRef(_spent, id);

    /// <summary>The stacks that have spent their whole shelf life, as last brought up to date; null for none.</summary>
    internal List<string> Spoilt()
    {
        List<string> spoilt = null;
        foreach (var (id, spent) in _spent)
            if (spent >= Over) (spoilt ??= new()).Add(id);
        return spoilt;
    }

    /// <summary>Works out when its first stack spoils (never on a guess), and tells its store.</summary>
    internal void Foresee()
    {
        double due = double.PositiveInfinity;
        if (_found && _rate > 0 && Store?.Clock != null)
            foreach (var (id, spent) in _spent) due = Math.Min(due, _at + (1 - spent) * _items.Item(id).ShelfSeconds / _rate);
        if (due == Due) return;
        Due = due;
        Store?.Foresee();
    }

    /// <summary>In a store: its time runs on from now.</summary>
    internal void Enter(SharedStorage store)
    {
        (Store, LeftStore) = (store, null);
        _at = Now;
        Foresee();
    }

    /// <summary>Out of its store, its stacks as old as they are now.</summary>
    internal void Leave()
    {
        Fold(Now);
        (Store, LeftStore) = (null, Store);
        Due = double.PositiveInfinity;
    }

    /// <summary>Units put in, having spent <paramref name="spent"/> of their shelf life (the stack's becomes the mean), or taken out (the rest keep theirs). Its store keeps the totals.</summary>
    internal void Change(ItemDef item, int delta, double spent)
    {
        string id = item.Id;
        int was = Has(id), n = was + delta;
        if (n == 0) _counts.Remove(id);
        else _counts[id] = n;
        Used += item.VolumeSu * delta;
        Mass += item.MassKg * delta;
        if (_counts.Count == 0) Used = Mass = 0; // no drift from summing fractions
        if (!item.Spoils) return;
        if (n == 0) _spent.Remove(id);
        else if (delta > 0)
        {
            bool first = _spent.Count == 0;
            Fold(Now);
            _spent[id] = (_spent.GetValueOrDefault(id) * was + Math.Max(0, spent) * delta) / n;
            if (first && Store?.Clock != null) _found = false; // its first food: kept from now, at the rate found next
            Foresee();
        }
    }
}
