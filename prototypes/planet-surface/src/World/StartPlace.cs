using System;
using System.Linq;
using GalHack.Stars;
using Planets.Gen;
using PlanetSurface.Skies;

namespace PlanetSurface.World;

/// <summary>
/// A new game's start (T2.9, F66): the galaxy made from the game's seed, the first star of its set's search
/// (<see cref="Galaxy.Search"/>) whose system, generated carrying the set (<see cref="StarSystem.Of"/>), has a body to start on
/// (<see cref="StartOn"/>), and that body. The search picks; it never makes (decisions.md: a start world is an ordinary world). A set
/// its system doesn't meet throws: a generator fault is loud, never a bad start.
/// </summary>
public sealed record StartPlace(Galaxy Galaxy, int Star, StarSystem System, Orbiter Body, Requirements Set)
{
    /// <param name="skip">the starts the search passes over first: starts a game counted no start (its bunker could not stand)</param>
    public static StartPlace Of(ulong seed, Requirements set, int skip = 0) => In(Galaxy.Make(seed), seed, set, skip);

    /// <summary>The start a seed's search finds in a galaxy (<see cref="Of"/>: the galaxy made from the same seed).</summary>
    public static StartPlace In(Galaxy galaxy, ulong seed, Requirements set, int skip = 0)
    {
        foreach (int star in galaxy.Search(set.Stars, set.Depth, seed))
        {
            StarSystem system = StarSystem.Of(galaxy, star, set);
            if (system.Meets(set) is string fault) throw new InvalidOperationException($"the start (galaxy {galaxy.Seed}, star {star}, a {galaxy.Stars[star].Kind}) doesn't meet its set: {fault}");
            if (StartOn(system, set) is Orbiter body && skip-- == 0) return new StartPlace(galaxy, star, system, body, set);
        }
        throw new InvalidOperationException($"galaxy {galaxy.Seed} has no start its set allows");
    }

    /// <summary>
    /// The body of a system a start is on, or null: the first, in its list's order, with ground whose own environment a sleeper
    /// lives out in (owner, 9 Dec: a non-hostile world): air breathed freely in a climate survived outside
    /// (<see cref="BreathingRule.Livable"/>), and of the start size, 16 km (<see cref="PlanetSpec.StartWidthKm"/>; owner, 12 Dec:
    /// "16 km, please"). A set that fixes its world (a test's or a custom start: its kind, air or size, each fixed on the anchor
    /// before the roll) starts on the anchor, and each fixed fact waives only its own check: a fixed kind or air the breathing, a
    /// fixed size the size check (decisions.md "Custom starts").
    /// </summary>
    public static Orbiter StartOn(StarSystem system, Requirements set)
    {
        bool airFixed = set.Archetype != null || set.Airless != null, sizeFixed = set.WidthKm != null;
        bool Takes(Orbiter b) => b.Spec is { } spec && (airFixed || BreathingRule.Shared.Livable(spec))
            && (sizeFixed || spec.WidthKm == PlanetSpec.StartWidthKm);
        return airFixed || sizeFixed ? (Takes(system.Home) ? system.Home : null) : system.Bodies.FirstOrDefault(Takes);
    }

    /// <summary>What its system gives a body of it made as a world: its set's ground on the body the start is on.</summary>
    public SystemShare Share(Orbiter body) => new(Galaxy, Star, System, body, Set, Body);

    /// <summary>How its start world is built: its share, and what a new game forced onto its roll.</summary>
    public BuildContext Context(PoiGenerator.Gen.WorldForce force = null) => new() { Share = Share(Body), Force = force };
}
