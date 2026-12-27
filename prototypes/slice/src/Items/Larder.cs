using System;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using SurvivalVitals.Model;

namespace Slice.Items;

/// <summary>
/// What a replicator draws from (DESIGN 8, "Food and replicators"): the pack for the portable one, a structure's shared storage and its
/// cold store together for one built in (owner, 23 Dec). Of an item that ages it takes the units nearest to spoiling: those with the least
/// time left where they lie (<see cref="StoragePart.SecondsLeft"/>), not the lowest freshness, as food in the warm can be fresher than a
/// fridge's and still spoil first. Of any other, the first store's before the next one's.
/// </summary>
public sealed class Larder : ILarder
{
    readonly ItemGrid[] _from;
    readonly ItemCatalogue _items;

    public Larder(ItemCatalogue items, params ItemGrid[] from) => (_items, _from) = (items, from);

    public int Count(string item) => _from.Sum(g => g.Storage.Count(item));
    public string Name(string item) => _items.Item(item).Name;

    public void Take(string item, int count)
    {
        if (Count(item) < count) throw new InvalidOperationException($"a replicator took {count} {item} its stores haven't got");
        if (_items.Item(item).Spoils)
            for (int left = count; left > 0;)
            {
                StoragePart next = _from.SelectMany(g => g.Storage.Parts).Where(p => p.Count(item) > 0).OrderBy(p => p.SecondsLeft(item)).ThenByDescending(p => p.SpentOf(item)).First();
                left -= next.Store.Remove(item, left, next);
            }
        else
            foreach (ItemGrid g in _from) count -= g.Storage.Remove(item, count);
        foreach (ItemGrid g in _from) g.Reconcile();
    }
}

/// <summary>A structure's bank as a replicator's energy, paid at once like a booth's heal (<see cref="StructurePower.Pay"/>).</summary>
public sealed class BankEnergy : IEnergySource
{
    readonly StructurePower _power;
    readonly double _mj;

    /// <param name="mj">What one unit of the replicator's energy is, MJ.</param>
    public BankEnergy(StructurePower power, double mj) => (_power, _mj) = (power, mj);

    public double Available => _power.Brownout ? 0 : _power.ChargeMJ / _mj;
    public void Draw(double amount) => _power.Pay(Math.Min(_power.ChargeMJ, amount * _mj));
}
