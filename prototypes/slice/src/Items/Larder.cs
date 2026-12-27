using System;
using GalHack.Items.Bridge;
using SurvivalVitals.Model;

namespace Slice.Items;

/// <summary>
/// What a store holds for a replicator (DESIGN 8, "Food and replicators"): the pack for the portable one, a structure's shared storage
/// for one built in.
/// </summary>
public sealed class Larder : ILarder
{
    readonly ItemGrid _from;
    readonly GalHack.Items.ItemCatalogue _items;

    public Larder(ItemGrid from, GalHack.Items.ItemCatalogue items) => (_from, _items) = (from, items);

    public int Count(string item) => _from.Storage.Count(item);
    public string Name(string item) => _items.Item(item).Name;

    public void Take(string item, int count)
    {
        if (_from.Storage.Remove(item, count) != count) throw new InvalidOperationException($"a replicator took {count} {item} its store hasn't got");
        _from.Reconcile();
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
