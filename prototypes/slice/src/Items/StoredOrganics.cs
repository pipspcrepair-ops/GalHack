using System;
using System.Linq;
using GalHack.Items.Bridge;
using SurvivalVitals.Model;

namespace Slice.Items;

/// <summary>
/// The organics a store holds for a replicator (DESIGN 8, "Food and replicators"): the pack's for the portable one, a structure's
/// shared storage for one built in. Every item the data marks organic (plant matter, creature meat and other biomass) counts, each its
/// own mass in kg. Items come out whole, so a take rounds up to the next item.
/// </summary>
public sealed class StoredOrganics : IOrganics
{
    readonly ItemGrid _from;

    public StoredOrganics(ItemGrid from) => _from = from;

    public double Kg => _from.Storage.Stacks.Where(s => s.Item.Organic).Sum(s => s.Count * s.Item.MassKg);

    public void Take(double kg)
    {
        foreach (var (item, count) in _from.Storage.Stacks.Where(s => s.Item.Organic).ToList())
        {
            if (kg <= 1e-9) break;
            int n = Math.Min(count, (int)Math.Ceiling(kg / item.MassKg - 1e-9));
            _from.Storage.Remove(item.Id, n);
            kg -= n * item.MassKg;
        }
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
