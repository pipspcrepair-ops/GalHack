using System;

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

/// <summary>
/// Where a replicator takes organics from, kg (DESIGN 698: the player's inventory; organics are plant matter, creature meat and other
/// biomass, DESIGN 689). The holder decides how a take comes out of what it holds.
/// </summary>
public interface IOrganics
{
    double Kg { get; }
    void Take(double kg);
}

/// <summary>Organics and energy one feed will take.</summary>
public readonly record struct FeedQuote(double Organics, double Energy);

/// <summary>
/// Turns organics plus energy into food. Every tier can feed the player straight to full;
/// the tier sets how much nourishment each kilogram of organics gives. The replicator itself is
/// a thing in the world (the game's device), held by the world it stands in.
/// </summary>
public sealed class Replicator
{
    public ReplicatorTier Tier;
    public IEnergySource Energy;

    /// <summary>The cost of this much nourishment: in proportion to it, cheaper at higher tiers.</summary>
    public FeedQuote Quote(double nourishment) =>
        new(nourishment / Tier.NourishmentPerOrganic, nourishment * Tier.EnergyPerNourishment);

    /// <summary>
    /// Pays for one of the food it makes for carrying, worth this much nourishment, at the cost that much feeding has: all of it, or
    /// nothing taken and what it is short of said. The caller hands the food over.
    /// </summary>
    public Outcome Make(double nourishment, IOrganics organics)
    {
        FeedQuote cost = Quote(nourishment);
        if (organics.Kg < cost.Organics - 1e-9) return Outcome.No($"{Tier.Name.ToUpperInvariant()} · ORGANICS · {organics.Kg:0.#} / {cost.Organics:0.#} kg");
        if (Energy.Available < cost.Energy - 1e-9) return Outcome.No($"{Tier.Name.ToUpperInvariant()} · {(Tier.Portable ? "FUEL" : "POWER")} · LOW");
        organics.Take(cost.Organics);
        Energy.Draw(cost.Energy);
        return Outcome.Done($"MADE · -{cost.Organics:F1} kg ORGANICS");
    }

    /// <summary>
    /// Feeds to full on demand. If organics or energy run short it feeds as far as they go,
    /// rather than refusing: half a meal now beats a trip back.
    /// </summary>
    public Outcome FeedToFull(Vitals vitals, IOrganics organics, double foodMax)
    {
        double hunger = foodMax - vitals.Food;
        if (hunger < 0.5) return Outcome.No("FULL");
        FeedQuote cost = Quote(hunger);
        double share = Math.Min(1, Math.Min(organics.Kg / cost.Organics, Energy.Available / cost.Energy));
        if (share <= 0)
            return Outcome.No(organics.Kg <= 0
                ? $"{Tier.Name.ToUpperInvariant()} · ORGANICS · 0"
                : $"{Tier.Name.ToUpperInvariant()} · FUEL · 0");

        organics.Take(cost.Organics * share);
        Energy.Draw(cost.Energy * share);
        vitals.Food = Math.Min(foodMax, vitals.Food + hunger * share);
        string used = $"-{cost.Organics * share:F1} kg ORGANICS";
        return share >= 1
            ? Outcome.Done($"FED · FULL · {used}")
            : Outcome.Done($"FED · {vitals.Food / foodMax:P0} · {used}");
    }
}
