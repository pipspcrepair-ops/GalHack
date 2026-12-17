using System.Text.Json.Serialization;
using GalHack;

namespace PlanetSurface.Skies;

/// <summary>A layer of an anchor, a fact of the anchor (ARCHITECTURE.md 4): its ground, or the space round it.</summary>
public enum Layer { Surface, Orbit }

/// <summary>
/// What a node of a system's tree is (ARCHITECTURE.md 2 and 4): the system itself (its root); a barycentre (a close pair's, which
/// circumbinary worlds circle); a star; a planet or a giant; a moon; a rock field or ring; a gap site (deep space between orbits);
/// a rogue body (no star); a black hole's inner system.
/// </summary>
public enum AnchorKind { System, Barycentre, Star, Planet, Giant, Moon, Field, Gap, Rogue, Inner }

/// <summary>
/// The generation slot an anchor was made for under its parent: what placed it and, where that step places several, which of
/// its places (an orbit of a chain, a moon of a parent's run of moons, a pass of the moons added to make up the count). Never a
/// list index, a count of siblings or a name, so making something else (a companion star, a gap site, one more moon) or making
/// things in another order moves no anchor.
/// </summary>
public enum Slot { Star, Inner, Outer, Home, Moon, Added, RockBelt, IceBelt, Gap }

/// <summary>
/// A node of a system's tree (ARCHITECTURE.md 4): system, then barycentre, then star or body, and on down to a site, each with
/// its own orbital path. The system's key comes from its seed, never its place in the galaxy's catalogue; every other anchor's
/// from its parent's key and its own generation <see cref="Slot"/>. So a key never moves when a list is reordered or something
/// is added beside it. Which layers it has is a fact of it (<see cref="Has"/>).
/// </summary>
public readonly record struct Anchor
{
    /// <summary>Its system's key: the root's, which every anchor under it carries.</summary>
    [JsonInclude] public ulong System { get; private init; }

    /// <summary>Its own key, from its parent's and its slot.</summary>
    [JsonInclude] public ulong Key { get; private init; }

    [JsonInclude] public AnchorKind Kind { get; private init; }

    /// <summary>The kind of what it circles (<see cref="AnchorKind.System"/> for the root).</summary>
    [JsonInclude] public AnchorKind Round { get; private init; }

    /// <summary>The root of the system a seed makes.</summary>
    public static Anchor Root(ulong systemSeed)
    {
        ulong key = Hash.Of(systemSeed, 0x414E43484F52); // "ANCHOR"
        return new Anchor { System = key, Key = key, Kind = AnchorKind.System, Round = AnchorKind.System };
    }

    /// <summary>
    /// The root of the system the galaxy's catalogue lists at an entry, from that system's seed. The catalogue lists stars to draw the
    /// galaxy; what lasts keys a system by this root's key, never by its entry.
    /// </summary>
    public static Anchor Root(GalHack.Stars.Galaxy galaxy, int star) => Root(galaxy.SystemSeed(star));

    /// <summary>The anchor made under this one in <paramref name="slot"/>; <paramref name="n"/> says which of that slot's places.</summary>
    public Anchor Child(AnchorKind kind, Slot slot, int n = 0) => new() { System = System, Key = Hash.Of(Key, (long)slot, n), Kind = kind, Round = Kind };

    /// <summary>
    /// Whether it has a layer. Ground has a surface: a planet, a moon, a rogue body. Anything has an orbit but a field that circles
    /// a body: the one rule for rock fields and rings is that a field round a star or barycentre (a belt) is a world of its own,
    /// its orbit, and one round a body (a ring) is part of that body's orbit world. A body's ring today is a fact of the body
    /// (<see cref="Orbiter.Ring"/>), not an anchor.
    /// </summary>
    public bool Has(Layer layer) => layer == Layer.Surface
        ? Kind is AnchorKind.Planet or AnchorKind.Moon or AnchorKind.Rogue
        : Kind != AnchorKind.Field || Round is AnchorKind.Star or AnchorKind.Barycentre or AnchorKind.System;

    public override string ToString() => $"{Kind.ToString().ToLowerInvariant()} {Key:x16}";
}
