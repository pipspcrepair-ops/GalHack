using System;
using GalHack.Stars;
using PlanetSurface.Skies;
using PlanetSurface.World;
using Slice.Game;

namespace Slice.Tests;

/// <summary>
/// Start systems for tests that need thousands of them, without a galaxy each (T2.9, F66): the start a choice's seed and set find
/// by the one start search (<see cref="StartPlace.In"/>) in one galaxy made for the run, not one from each seed as the game's
/// own start (<see cref="WorldChoice.Place"/>). The same search and generator carrying the same set, so its statistics are a start's.
/// </summary>
public static class Starts
{
    static readonly Lazy<Galaxy> _galaxy = new(() => Galaxy.Make(WorldChoice.Tested.Seed));

    /// <summary>The start a choice's set and seed find in the run's galaxy.</summary>
    public static StartPlace Of(WorldChoice w) => StartPlace.In(_galaxy.Value, w.Seed, w.Set);

    /// <summary>The system of <see cref="Of"/>.</summary>
    public static StarSystem SystemOf(WorldChoice w) => Of(w).System;
}
