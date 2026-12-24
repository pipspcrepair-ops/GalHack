using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace GalHack.Items;

/// <summary>
/// A list of items and counts: a block's cost, a recipe's inputs, a bill of materials, what's
/// missing. Kept sorted by id so two equal bills print and compare the same. Counts are never
/// zero or negative: an item at zero simply isn't in the bill.
///
/// Items moved by a bill keep their age (<see cref="IAged"/>): a bill made from anything that carries ages takes them on, two bills of
/// one item added together give it the mean of both, and taking units away leaves the rest their age. Ages never change what a bill
/// equals: two bills of the same counts are the same bill.
/// </summary>
public sealed class Bill : IEnumerable<KeyValuePair<string, int>>, IEquatable<Bill>, IAged
{
    readonly SortedDictionary<string, int> _items = new(StringComparer.Ordinal);
    /// <summary>The ages of the items that have spent any of their shelf life; the rest are fresh.</summary>
    readonly Dictionary<string, double> _spent = new(StringComparer.Ordinal);

    public Bill() { }

    /// <summary>A bill of these items, each with its age if they carry ages.</summary>
    public Bill(IEnumerable<KeyValuePair<string, int>> items)
    {
        IAged aged = items as IAged;
        foreach (var (id, n) in items) Add(id, n, aged?.SpentOf(id) ?? 0);
    }

    public static Bill Of(params (string id, int count)[] items)
    {
        var b = new Bill();
        foreach (var (id, n) in items) b.Add(id, n);
        return b;
    }

    public int this[string id] => _items.TryGetValue(id, out int n) ? n : 0;

    /// <summary>Distinct items.</summary>
    public int Kinds => _items.Count;
    public int Total => _items.Values.Sum();
    public bool IsEmpty => _items.Count == 0;
    public IEnumerable<string> Ids => _items.Keys;

    /// <summary>Adds (or, with a negative count, takes away down to zero) one item; added units are fresh.</summary>
    public Bill Add(string id, int count) => Add(id, count, 0);

    /// <summary>
    /// Adds units of one item that have spent this much of their shelf life (the item's age becomes the mean of what was here and what
    /// came); a negative count takes units away down to zero, leaving the rest their age.
    /// </summary>
    public Bill Add(string id, int count, double spent)
    {
        if (count == 0) return this;
        int was = this[id], n = was + count;
        if (n <= 0)
        {
            _items.Remove(id);
            _spent.Remove(id);
            return this;
        }
        _items[id] = n;
        if (count > 0) Age(id, (SpentOf(id) * was + spent * count) / n);
        return this;
    }

    /// <summary>Another bill's items added, with their ages (<paramref name="times"/> over).</summary>
    public Bill Add(Bill other, int times = 1)
    {
        foreach (var (id, n) in other._items) Add(id, n * times, other.SpentOf(id));
        return this;
    }

    /// <summary>The share of its shelf life an item's units have spent, the mean over them: 0 fresh.</summary>
    public double SpentOf(string id) => _spent.TryGetValue(id, out double s) ? s : 0;

    /// <summary>
    /// What is left of this bill's mean ages once <paramref name="part"/>, at its own ages, is taken out of them: the ages of
    /// <c>Minus(part)</c> when this bill was that rest and the part added together (a structure's record from before its containers held
    /// their own has everything in it as one bill, and its lockers' own once more on their blocks).
    /// </summary>
    public Bill Without(Bill part)
    {
        Bill rest = Minus(part);
        foreach (var (id, n) in rest._items)
            rest.Age(id, Math.Clamp((SpentOf(id) * this[id] - part.SpentOf(id) * Math.Min(part[id], this[id])) / n, 0, 1));
        return rest;
    }

    /// <summary>Sets the age of an item in the bill (the units of a store it was taken from); nothing for an item not in it.</summary>
    public Bill Age(string id, double spent)
    {
        if (spent > 0 && _items.ContainsKey(id)) _spent[id] = spent;
        else _spent.Remove(id);
        return this;
    }

    public Bill Clone() => new(this);

    public Bill Times(int factor)
    {
        var b = new Bill();
        if (factor > 0) foreach (var (id, n) in _items) b.Add(id, n * factor, SpentOf(id));
        return b;
    }

    /// <summary>What this bill has beyond <paramref name="other"/> (never negative), at its ages: units taken leave the rest theirs.</summary>
    public Bill Minus(Bill other)
    {
        var b = new Bill();
        foreach (var (id, n) in _items)
        {
            int left = n - other[id];
            if (left > 0) b.Add(id, left, SpentOf(id));
        }
        return b;
    }

    /// <summary>True if this bill holds at least every count in <paramref name="other"/>.</summary>
    public bool Covers(Bill other) => other._items.All(kv => this[kv.Key] >= kv.Value);

    public bool Equals(Bill other) =>
        other != null && other._items.Count == _items.Count && _items.All(kv => other[kv.Key] == kv.Value);

    public override bool Equals(object obj) => obj is Bill b && Equals(b);

    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (var (id, n) in _items) { h.Add(id); h.Add(n); }
        return h.ToHashCode();
    }

    public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>"2 hull-plate, 1 servo", or "nothing".</summary>
    public override string ToString() => IsEmpty ? "nothing" : string.Join(", ", _items.Select(kv => $"{kv.Value} {kv.Key}"));
}
