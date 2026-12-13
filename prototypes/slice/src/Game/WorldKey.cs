namespace Slice.Game;

/// <summary>A layer of an anchor, a fact of the anchor (ARCHITECTURE.md 4): its ground, or the space round it.</summary>
public enum Layer { Surface, Orbit }

/// <summary>What a <see cref="WorldKey"/> names: a layer of an anchor, a cabin (a structure's inside) or a transit world (a jump's).</summary>
public enum WorldKind { Anchored, Cabin, Transit }

/// <summary>
/// Which world something is in (ARCHITECTURE.md 4). An anchored world is the game's seed, an anchor in the system tree (a star
/// of the galaxy's catalogue and a body of that star's system, by its place in the system's bodies) and a layer of it. A
/// cabin's key is its structure's ID alone and a transit world's its jump's ID alone, with no location fields: where they are
/// comes only from the record of what holds them. Code reads the fields; a key is never parsed from a string. Only the type
/// for now: the system tree it names anchors in, the IDs and the storage keyed by it are root-fix task T3.1a's.
/// </summary>
public readonly record struct WorldKey
{
    public WorldKind Kind { get; private init; }
    public ulong Seed { get; private init; }
    public int Star { get; private init; }
    public int Body { get; private init; }
    public Layer Layer { get; private init; }

    /// <summary>A cabin's structure or a transit world's jump (0 for an anchored world).</summary>
    public long Holder { get; private init; }

    public static WorldKey At(ulong seed, int star, int body, Layer layer) => new() { Kind = WorldKind.Anchored, Seed = seed, Star = star, Body = body, Layer = layer };
    public static WorldKey CabinOf(long structure) => new() { Kind = WorldKind.Cabin, Holder = structure };
    public static WorldKey TransitOf(long jump) => new() { Kind = WorldKind.Transit, Holder = jump };

    public override string ToString() => Kind switch
    {
        WorldKind.Cabin => $"the cabin of structure {Holder}",
        WorldKind.Transit => $"the transit world of jump {Holder}",
        _ => $"seed {Seed}, star {Star}, body {Body}, {Layer.ToString().ToLowerInvariant()}",
    };
}

/// <summary>What a persistent roll is for: each purpose its own stream under one world and site.</summary>
public enum Roll { Loot, Drops, Town, Hulk, Traffic }

/// <summary>The one seed helper (ARCHITECTURE.md 4).</summary>
public static class Seeds
{
    /// <summary>
    /// The seed of a persistent roll: its world, the site it belongs to, what it is for and up to three numbers inside the site (a
    /// cache's cell). The same arguments give the same roll on every run and machine, however often it is asked for; two sites, or
    /// one layout's two copies, never share one. Until opaque IDs (root-fix task T3.1a's third slice), <paramref name="site"/> is
    /// what identifies the site today: a place's spawn seed, a hulk's layout seed, a creature's birth key, 0 for the world itself.
    /// </summary>
    public static ulong Seed(WorldKey world, ulong site, Roll purpose, long a = 0, long b = 0, long c = 0) =>
        Hash.Of(Hash.Of(Hash.Of(Hash.Of(world.Seed, (long)world.Kind, world.Star, world.Body, (long)world.Layer), world.Holder), site), (long)purpose, a, b, c);
}
