using System;
using System.Text.Json.Serialization;
using PlanetSurface.Skies;

namespace Slice.Game;

/// <summary>What a <see cref="WorldKey"/> names: a layer of an anchor, a cabin (a structure's inside) or a transit world (a jump's).</summary>
public enum WorldKind { Anchored, Cabin, Transit }

/// <summary>
/// Which world something is in (ARCHITECTURE.md 4). An anchored world is the game's seed, an anchor in its system's tree and a
/// layer the anchor has. A cabin's key is its structure's ID alone and a transit world's its jump's ID alone, with no location
/// fields: where they are comes only from the record of what holds them. A structure's ID is, for now, its ledger record's id
/// (<c>WorldManager.IdOf</c>), as today's code identifies a structure; root-fix task T3.1a's third slice makes it opaque. Code
/// reads the fields; a key is never parsed from a string, and its one string form (<see cref="Record"/>) is only written.
/// </summary>
public readonly record struct WorldKey
{
    [JsonInclude] public WorldKind Kind { get; private init; }
    [JsonInclude] public ulong Seed { get; private init; }
    [JsonInclude] public Anchor Anchor { get; private init; }
    [JsonInclude] public Layer Layer { get; private init; }

    /// <summary>A cabin's structure or a transit world's jump (null for an anchored world).</summary>
    [JsonInclude] public string Holder { get; private init; }

    /// <summary>A layer of an anchor, in a game; thrown if the anchor has no such layer.</summary>
    public static WorldKey At(ulong seed, Anchor anchor, Layer layer) => anchor.Has(layer)
        ? new() { Kind = WorldKind.Anchored, Seed = seed, Anchor = anchor, Layer = layer }
        : throw new ArgumentException($"{anchor} has no {layer.ToString().ToLowerInvariant()}");

    public static WorldKey CabinOf(string structure) => new() { Kind = WorldKind.Cabin, Holder = structure };
    public static WorldKey TransitOf(string jump) => new() { Kind = WorldKind.Transit, Holder = jump };

    /// <summary>
    /// The one way from a key to a string on disk (a record's zone, a folder): written, never read back into a key. A save is one
    /// game's, so the seed isn't in it.
    /// </summary>
    public string Record => Kind switch
    {
        WorldKind.Cabin => "cabin-" + Holder,
        WorldKind.Transit => "transit-" + Holder,
        _ => $"{Anchor.System:x16}-{Anchor.Key:x16}-{Layer.ToString().ToLowerInvariant()}",
    };

    public override string ToString() => Kind switch
    {
        WorldKind.Cabin => $"the cabin of structure {Holder}",
        WorldKind.Transit => $"the transit world of jump {Holder}",
        _ => $"seed {Seed}, {Anchor}, {Layer.ToString().ToLowerInvariant()}",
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
        Hash.Of(Hash.Of(Hash.Of(world.Seed, (long)world.Kind, (long)world.Anchor.Key, (long)world.Layer), Hash.Of(world.Holder ?? ""), site), (long)purpose, a, b, c);
}
