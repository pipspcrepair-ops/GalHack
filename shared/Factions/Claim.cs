using System;

namespace GalHack.Claims;

/// <summary>
/// The galaxy's factions (the design's ids): the Sleepers, the players' own (DESIGN.md 1, "the faction the Sleepers"), and the seven
/// NPC factions. None is for places nobody living built, such as Precursor ruins, and for anything claimed by no one.
/// </summary>
public enum Faction : byte { None, Meridian, Exchange, Vharn, Kessari, Reavers, Freeholders, Hollow, Sleepers }

public static class Factions
{
    /// <summary>The id in data files, blueprints and saves: meridian, exchange, vharn, kessari, reavers, freeholders, hollow, sleepers.</summary>
    public static string Id(this Faction f) => f.ToString().ToLowerInvariant();

    public static string DisplayName(this Faction f) => f switch
    {
        Faction.Meridian => "Meridian Combine",
        Faction.Exchange => "Ledger Exchange",
        Faction.Vharn => "Vharn Dominion",
        Faction.Kessari => "Kessari Clans",
        Faction.Reavers => "Carrion Reavers",
        Faction.Freeholders => "Freeholders",
        Faction.Hollow => "Hollow Bloom",
        Faction.Sleepers => "Sleepers",
        _ => "No one living",
    };

    /// <summary>
    /// A place's, a site's or a kit's faction as a data file names it. The Sleepers are never one: nothing generated is theirs, it
    /// becomes theirs only by a sleeper's core. False (and why) for those and for an unknown id.
    /// </summary>
    public static bool TryData(string id, out Faction f, out string why)
    {
        why = !Enum.TryParse(id, ignoreCase: true, out f) || int.TryParse(id, out _) ? $"'{id}' is not a faction"
            : f == Faction.Sleepers ? $"'{id}': a generated place is never the Sleepers'"
            : null;
        return why == null;
    }
}

/// <summary>
/// Who claims a lasting thing (ARCHITECTURE.md 3): the Sleepers, an NPC faction, or no one. It is kept apart from where the thing is
/// held. A structure's claim is its core's (<see cref="GalHack.Structures.Structure.Claim"/>): no core, no claim. A claim names a
/// faction only: a sleeper's own body and record are held by its Sleeper; a claim naming one sleeper waits for T3.1a's IDs.
/// </summary>
public readonly record struct Claim(Faction Faction)
{
    public static readonly Claim None = default;
    public static readonly Claim Sleepers = new(Faction.Sleepers);

    public static Claim Of(Faction f) => new(f);

    /// <summary>The Sleepers': every sleeper's, a teammate's included. The one way anything asks "ours".</summary>
    public bool Ours => Faction == Faction.Sleepers;

    /// <summary>The claim as a blueprint or a record writes it (the faction's id), or null for none.</summary>
    public string Key => Faction == Faction.None ? null : Faction.Id();

    /// <summary>A claim as written (<see cref="Key"/>): null or empty is none. False for an id that names no faction.</summary>
    public static bool TryParse(string key, out Claim claim)
    {
        claim = None;
        if (string.IsNullOrEmpty(key)) return true;
        if (int.TryParse(key, out _) || !Enum.TryParse(key, ignoreCase: true, out Faction f) || f == Faction.None) return false;
        claim = new Claim(f);
        return true;
    }

    public override string ToString() => Key ?? "none";
}
