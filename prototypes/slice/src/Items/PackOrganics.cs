using System;
using System.Linq;
using SurvivalVitals.Model;

namespace Slice.Items;

/// <summary>
/// The organics a sleeper's pack holds for a replicator (DESIGN 698, "from the player's inventory"): every item the data marks
/// organic (DESIGN 689: plant matter, creature meat and other biomass), each its own mass in kg. Items come out whole, so a take
/// rounds up to the next item.
/// </summary>
public sealed class PackOrganics : IOrganics
{
    readonly PlayerInventory _pack;

    public PackOrganics(PlayerInventory pack) => _pack = pack;

    public double Kg => _pack.Storage.Stacks.Where(s => s.Item.Organic).Sum(s => s.Count * s.Item.MassKg);

    public void Take(double kg)
    {
        foreach (var (item, count) in _pack.Storage.Stacks.Where(s => s.Item.Organic).ToList())
        {
            if (kg <= 1e-9) break;
            int n = Math.Min(count, (int)Math.Ceiling(kg / item.MassKg - 1e-9));
            _pack.Storage.Remove(item.Id, n);
            kg -= n * item.MassKg;
        }
        _pack.Grid.Reconcile();
    }
}
