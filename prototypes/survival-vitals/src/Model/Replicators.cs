using System;
using System.Linq;

namespace SurvivalVitals.Model;

/// <summary>The result of an action the player asked for, with a message worth showing them.</summary>
public readonly record struct Outcome(bool Ok, string Message)
{
    public static Outcome Done(string message) => new(true, message);
    public static Outcome No(string message) => new(false, message);
}

/// <summary>Where a replicator's energy comes from (the survival replicator: the fuel in its own storage).</summary>
public interface IEnergySource
{
    double Available { get; }
    void Draw(double amount);
}

/// <summary>Where a replicator takes what it uses from: whole items, by their ids.</summary>
public interface ILarder
{
    int Count(string item);
    void Take(string item, int count);
    /// <summary>An item's name, for what a replicator says it is short of.</summary>
    string Name(string item);
}

/// <summary>Biomass and energy one feed will take (a part of a biomass costs a whole one: <see cref="Replicator.FeedToFull"/>).</summary>
public readonly record struct FeedQuote(double Biomass, double Energy);

/// <summary>
/// Turns biomass plus energy into food. Every tier can feed the player straight to full;
/// the tier sets how much nourishment each biomass gives. The replicator itself is
/// a thing in the world (the game's device), held by the world it stands in.
/// </summary>
public sealed class Replicator
{
    /// <summary>The item it feeds from: nothing stands in for it, meat and wood least of all (owner, 23 Dec).</summary>
    public const string Biomass = "biomass";

    public ReplicatorTier Tier;
    public IEnergySource Energy;

    /// <summary>The cost of this much nourishment: in proportion to it, cheaper at higher tiers.</summary>
    public FeedQuote Quote(double nourishment) =>
        new(nourishment / Tier.NourishmentPerBiomass, nourishment * Tier.EnergyPerNourishment);

    /// <summary>
    /// Pays for one of a food it makes for carrying: its bill, and the energy of feeding this much nourishment. All of it, or
    /// nothing taken and what it is short of said. The caller hands the food over.
    /// </summary>
    public Outcome Make(ReplicatorFood food, double nourishment, ILarder larder)
    {
        double energy = Quote(nourishment).Energy;
        foreach (var (item, n) in food.From)
            if (larder.Count(item) < n) return Outcome.No($"{Tier.Name.ToUpperInvariant()} · {larder.Name(item).ToUpperInvariant()} · {larder.Count(item)} / {n}");
        if (Energy.Available < energy - 1e-9) return Outcome.No($"{Tier.Name.ToUpperInvariant()} · {(Tier.Portable ? "FUEL" : "POWER")} · LOW");
        foreach (var (item, n) in food.From) larder.Take(item, n);
        Energy.Draw(energy);
        return Outcome.Done($"MADE · {string.Join(" · ", food.From.Select(i => $"-{i.Value} {larder.Name(i.Key).ToUpperInvariant()}"))}");
    }

    /// <summary>
    /// Feeds to full on demand, out of biomass alone, whole ones (a part used costs a whole one). If biomass or energy run short it
    /// feeds as far as they go, rather than refusing: half a meal now beats a trip back.
    /// </summary>
    public Outcome FeedToFull(Vitals vitals, ILarder larder, double foodMax)
    {
        double hunger = foodMax - vitals.Food;
        if (hunger < 0.5) return Outcome.No("FULL");
        FeedQuote cost = Quote(hunger);
        int held = larder.Count(Biomass);
        double share = Math.Min(1, Math.Min(held / cost.Biomass, Energy.Available / cost.Energy));
        if (share <= 0)
            return Outcome.No(held <= 0
                ? $"{Tier.Name.ToUpperInvariant()} · {larder.Name(Biomass).ToUpperInvariant()} · 0"
                : $"{Tier.Name.ToUpperInvariant()} · FUEL · 0");

        int taken = Math.Min(held, (int)Math.Ceiling(cost.Biomass * share - 1e-9));
        larder.Take(Biomass, taken);
        Energy.Draw(cost.Energy * share);
        vitals.Food = Math.Min(foodMax, vitals.Food + hunger * share);
        string used = $"-{taken} {larder.Name(Biomass).ToUpperInvariant()}";
        return share >= 1
            ? Outcome.Done($"FED · FULL · {used}")
            : Outcome.Done($"FED · {vitals.Food / foodMax:P0} · {used}");
    }
}
