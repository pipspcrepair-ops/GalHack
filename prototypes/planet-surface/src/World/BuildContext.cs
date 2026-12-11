using GalHack.Stars;
using PlanetSurface.Poi;
using PlanetSurface.Skies;
using PoiGenerator.Gen;

namespace PlanetSurface.World;

/// <summary>
/// How one world is built (structure audit root A): its place in its system and what that system's set requires of it, what
/// the new game forced onto its roll, and its load's counters. Whoever makes a world passes its own into
/// <see cref="PlanetWorld.Build"/>, and the world keeps it (<see cref="PlanetWorld.Context"/>): nothing about one world is held in
/// a static, so worlds built side by side on workers never read each other's. A new one is a lone world: no system, nothing forced.
/// </summary>
public sealed class BuildContext
{
    /// <summary>Its place in a system (the galaxy, its star, the system, the body it is), or null for a lone world (a tool's), which has none.</summary>
    public SystemShare Share { get; init; }

    /// <summary>What its system's set requires of its ground (the places it wants): the bunker's, on the world the start is on; none on any other world, or a lone one.</summary>
    public Requirements Set => Share?.Ground ?? Requirements.None;

    /// <summary>What the new game (or a test) forced onto this world's roll (depth, theme, fall, mid-collapse, eras, population); null sets nothing.</summary>
    public WorldForce Force { get => _force; init => _force = value ?? new WorldForce(); }
    WorldForce _force = new();

    /// <summary>
    /// The highest a standing eye breathes freely on this world, m: the game's breathing rule read against its air (set by the game's
    /// zone as it builds the world). A site that wants free air (siting buried) keeps under it wherever it can. Positive infinity where
    /// whoever builds it has no breathing rule (a tool's or a test's own build), negative infinity where its air is nowhere free.
    /// </summary>
    public float FreeAir { get; set; } = float.PositiveInfinity;

    /// <summary>This world's load: what was laid out or built unasked while it loaded.</summary>
    public readonly PlaceLoad Load = new();

    /// <summary>The flavour ruins' layouts drawn for this world, by family, variant, facing, tech, salt and home (a street's houses share them).</summary>
    public readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int, Dir, TechLevel?, int, HomeHints), Layout> FlavourLayouts = new();
}

/// <summary>
/// What a system gives each body of it made as a world: the galaxy's catalogue, its star there, the system's model
/// (<see cref="StarSystem"/>), the body, the set the system carries (<see cref="Requirements"/>) and the body its set's ground rules
/// hold on (<paramref name="Start"/>: a start's, the body its search took; null where they hold on none).
/// </summary>
public sealed record SystemShare(Galaxy Catalogue, int Star, StarSystem System, Orbiter Body, Requirements Set, Orbiter Start)
{
    /// <summary>How deep in the galaxy its star lies, 0 on the rim to 1 at the core.</summary>
    public float Depth => Catalogue.DepthOf(Star);

    /// <summary>What the set requires of this body's ground: the set's own on the body the start is on, nothing on any other.</summary>
    public Requirements Ground => Body == Start ? Set : Requirements.None;
}
