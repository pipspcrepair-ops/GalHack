using PlanetSurface.Poi;
using PoiGenerator.Gen;

namespace PlanetSurface.World;

/// <summary>
/// How one world is built (structure audit root A): whether it is the game's start world, what the new game forced onto its
/// roll, and its load's counters. Whoever makes a world passes its own into <see cref="PlanetWorld.Build"/>, and the world keeps
/// it (<see cref="PlanetWorld.Context"/>): nothing about one world is held in a static, so worlds built side by side on workers
/// never read each other's. A new one is a plain world: not the start, nothing forced.
/// </summary>
public sealed class BuildContext
{
    /// <summary>The game's start world: no faction holds ground there, and a start town is planned by its landing site (the POI siting's rule).</summary>
    public bool Start { get; init; }

    /// <summary>What the new game (or a test) forced onto this world's roll (depth, theme, fall, mid-collapse, eras, population); null sets nothing.</summary>
    public WorldForce Force { get => _force; init => _force = value ?? new WorldForce(); }
    WorldForce _force = new();

    /// <summary>This world's load: what was laid out or built unasked while it loaded.</summary>
    public readonly PlaceLoad Load = new();

    /// <summary>The flavour ruins' layouts drawn for this world, by family, variant, facing, tech, salt and home (a street's houses share them).</summary>
    public readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int, Dir, TechLevel?, int, HomeHints), Layout> FlavourLayouts = new();
}
