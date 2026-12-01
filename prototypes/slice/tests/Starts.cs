using GalHack.Stars;
using PlanetSurface.Skies;
using Slice.Game;

namespace Slice.Tests;

/// <summary>
/// Start systems for tests that need thousands of them, without a galaxy each (T2.9): the system a start's set makes round a
/// star of a kind it allows, from a seed. The game's own start is <see cref="WorldChoice.Place"/> (the galaxy, its search, the
/// catalogue's seed); this is the same generator carrying the same set, so its statistics are a start's.
/// </summary>
public static class Starts
{
    /// <summary>The system a choice's set makes round a star its search allows (picked by the choice's seed), from that seed.</summary>
    public static StarSystem SystemOf(WorldChoice w)
    {
        Requirements set = w.Set;
        StarKind kind = set.Stars.Length == 0 ? StarKind.YellowDwarf : set.Stars[(int)(w.Seed % (ulong)set.Stars.Length)];
        return StarSystem.Generate(kind, w.Seed, set);
    }
}
