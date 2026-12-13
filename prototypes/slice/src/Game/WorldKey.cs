using System;
using System.Text.Json.Serialization;
using PlanetSurface.Skies;

namespace Slice.Game;

/// <summary>What a <see cref="WorldKey"/> names: a layer of an anchor, a cabin (a structure's inside) or a transit world (a jump's).</summary>
public enum WorldKind { Anchored, Cabin, Transit }

/// <summary>
/// Which world something is in (ARCHITECTURE.md 4). An anchored world is the game's seed, an anchor in its system's tree and a
/// layer the anchor has. A cabin's key is its structure's ID alone and a transit world's its jump's ID alone, with no location
/// fields: where they are comes only from the record of what holds them. Code reads the fields; a key is never parsed from a
/// string, and its one string form (<see cref="Record"/>) is only written.
/// </summary>
public readonly record struct WorldKey
{
    [JsonInclude] public WorldKind Kind { get; private init; }
    [JsonInclude] public ulong Seed { get; private init; }
    [JsonInclude] public Anchor Anchor { get; private init; }
    [JsonInclude] public Layer Layer { get; private init; }

    /// <summary>A cabin's structure's ID or a transit world's jump's (0 for an anchored world).</summary>
    [JsonInclude] public ulong Holder { get; private init; }

    /// <summary>A layer of an anchor, in a game; thrown if the anchor has no such layer.</summary>
    public static WorldKey At(ulong seed, Anchor anchor, Layer layer) => anchor.Has(layer)
        ? new() { Kind = WorldKind.Anchored, Seed = seed, Anchor = anchor, Layer = layer }
        : throw new ArgumentException($"{anchor} has no {layer.ToString().ToLowerInvariant()}");

    /// <summary>A structure's cabin: its key is the structure's ID alone, so it stays with the structure wherever it goes.</summary>
    public static WorldKey CabinOf(ulong structure) => new() { Kind = WorldKind.Cabin, Holder = structure };
    public static WorldKey TransitOf(ulong jump) => new() { Kind = WorldKind.Transit, Holder = jump };

    /// <summary>
    /// The one way from a key to a string on disk (a record's zone, a folder): written, never read back into a key. A save is one
    /// game's, so the seed isn't in it.
    /// </summary>
    public string Record => Kind switch
    {
        WorldKind.Cabin => "cabin-" + Seeds.Record(Holder),
        WorldKind.Transit => "transit-" + Seeds.Record(Holder),
        _ => $"{Anchor.System:x16}-{Anchor.Key:x16}-{Layer.ToString().ToLowerInvariant()}",
    };

    public override string ToString() => Kind switch
    {
        WorldKind.Cabin => $"the cabin of structure {Seeds.Record(Holder)}",
        WorldKind.Transit => $"the transit world of jump {Seeds.Record(Holder)}",
        _ => $"seed {Seed}, {Anchor}, {Layer.ToString().ToLowerInvariant()}",
    };
}

/// <summary>
/// What a persistent roll is for: each purpose its own stream under one world and site. An ID is a roll too (ARCHITECTURE.md 4):
/// a generated thing's from its generation key (<see cref="Place"/>, <see cref="Ruin"/>, <see cref="Cache"/>, <see cref="Wreck"/>,
/// <see cref="Deposit"/>; a creature from its ground cell's or place's slot, <see cref="Creature"/>; a town's people and kept animals
/// from the town's slot, <see cref="Person"/> and <see cref="Kept"/>). One made in play takes its world's count through
/// <see cref="GalHack.Hash.Made"/> under its world's <see cref="Seeds.Base"/>.
/// </summary>
public enum Roll { Loot, Drops, Town, Hulk, Traffic, Place, Ruin, Cache, Wreck, Deposit, Creature, Person, Kept }

/// <summary>The one seed helper (ARCHITECTURE.md 4), and so the one maker of IDs.</summary>
public static class Seeds
{
    /// <summary>
    /// The seed of a persistent roll: its world, the site it belongs to (its ID; 0 for the world itself), what it is for and up to
    /// three numbers inside the site (a cache's cell). The same arguments give the same roll on every run and machine, however often
    /// it is asked for; two sites, or one layout's two copies, never share one.
    /// <para>
    /// It makes the ID of anything that lasts, too: an opaque number that carries no location (nothing reads where a thing is out
    /// of it, only from the record of what holds it). A generated thing's comes from its generation key under its world (a place's
    /// from its cell, a cache's from its place's ID and its cell); a thing made in play takes its world's next count
    /// (<c>WorldManager.Made</c>). It stays with the thing when it moves.
    /// </para>
    /// </summary>
    public static ulong Seed(WorldKey world, ulong site, Roll purpose, long a = 0, long b = 0, long c = 0) =>
        Hash.Of(Hash.Of(Key(world), world.Holder, site), (long)purpose, a, b, c);

    /// <summary>A world's base for the IDs of things made in play in it (<see cref="Hash.Made"/>, the one maker of those).</summary>
    public static ulong Base(WorldKey world) => Hash.Of(Key(world), world.Holder);

    static ulong Key(WorldKey world) => Hash.Of(world.Seed, (long)world.Kind, (long)world.Anchor.Key, (long)world.Layer);

    /// <summary>An ID's one string form on disk (a record's id, a chart's key): written, never read back.</summary>
    public static string Record(ulong id) => id.ToString("x16");
}
