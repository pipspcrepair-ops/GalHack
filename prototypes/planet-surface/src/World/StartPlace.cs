using System;
using GalHack.Stars;
using PlanetSurface.Skies;

namespace PlanetSurface.World;

/// <summary>
/// A new game's start (T2.9): the galaxy made from the game's seed, the star its set's search finds there
/// (<see cref="Galaxy.Find"/>), that star's system generated carrying the set (<see cref="StarSystem.Of"/>), and the body the set
/// fixed, its anchor. A set its system doesn't meet throws: a generator fault is loud, never a bad start.
/// </summary>
public sealed record StartPlace(Galaxy Galaxy, int Star, StarSystem System, Requirements Set)
{
    /// <summary>The body the start is on: its system's anchor.</summary>
    public Orbiter Body => System.Home;

    /// <param name="skip">the search's candidates passed over first: starts a game counted no start (its bunker could not stand)</param>
    public static StartPlace Of(ulong seed, Requirements set, int skip = 0)
    {
        Galaxy galaxy = Galaxy.Make(seed);
        int star = galaxy.Find(set.Stars, set.Depth, seed, skip);
        StarSystem system = StarSystem.Of(galaxy, star, set);
        if (system.Meets(set) is string fault) throw new InvalidOperationException($"the start (galaxy {seed}, star {star}, a {galaxy.Stars[star].Kind}) doesn't meet its set: {fault}");
        return new StartPlace(galaxy, star, system, set);
    }

    /// <summary>What its system gives a body of it made as a world.</summary>
    public SystemShare Share(Orbiter body) => new(Galaxy, Star, System, body, Set);

    /// <summary>How its start world is built: its share, and what a new game forced onto its roll.</summary>
    public BuildContext Context(PoiGenerator.Gen.WorldForce force = null) => new() { Share = Share(Body), Force = force };
}
