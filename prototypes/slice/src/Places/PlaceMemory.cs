using System.Collections.Generic;
using GalHack.Items;
using GalHack.Deco;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Items;

namespace Slice.Places;

/// <summary>
/// Everything a place remembers for the whole game, whether or not it stands near you right now:
/// its caches (their contents), which doors are open, the walls broken and the
/// blocks and pieces salvaged, its creatures and its people. The place's own block grid
/// (<see cref="PoiInstance.Blocks"/>) carries every block change, so a place built again later is
/// built as it was left. Nothing here is a scene of its own: a place stands in the surface world
/// like the ground does.
/// </summary>
public sealed class PlaceMemory
{
    public readonly PoiSite Site;
    public PoiInstance Inst => Site.Build();

    /// <summary>The library its rooms are dressed from: its world's own.</summary>
    public readonly Decor Decor;

    /// <param name="decor">Null for a place of no world (tests): the shipped library's.</param>
    public PlaceMemory(PoiSite site, Decor decor = null)
    {
        Site = site;
        Decor = decor ?? Decor.Shared;
    }

    /// <summary>Each cache as a container in the zone (made the first time the place stands), by its cell in the place: its generation key, as its ID's (<see cref="PoiPlaces.CacheId"/>).</summary>
    public readonly Dictionary<Int3, Lootable> Caches = new();
    /// <summary>Doors left open, by doorway index (-1 is the way in).</summary>
    public readonly Dictionary<int, bool> DoorsOpen = new();
    public readonly Dictionary<SecretRoom, float> WallDamage = new();
    public readonly HashSet<SecretRoom> Broken = new();
    /// <summary>Damage dealt to blocks being salvaged, by cell.</summary>
    public readonly Dictionary<Int3, float> BlockDamage = new();
    /// <summary>Deco pieces salvaged, by room (module) and placement index; and damage on the ones being worked.</summary>
    public readonly Dictionary<int, HashSet<int>> DecoTaken = new();
    public readonly Dictionary<(int Room, int Piece), float> DecoDamage = new();
    /// <summary>Hit points worn off each doorway's door (by doorway index), by the Sleeper tool's blasts.</summary>
    public readonly Dictionary<int, float> DoorDamage = new();
    /// <summary>Where each lift's car stands (walk height).</summary>
    public float[] LiftY;

    /// <summary>The rooms the decorations library dresses, made once (worker): the generic props there are cleared.</summary>
    public Dictionary<int, PlaceRoom> Rooms;
    public bool Prepared;
    /// <summary>
    /// The cells the dressing cleared (the generator's props in a dressed room, the litter where a piece stands). A place taken
    /// down lets its blocks go and makes them again from its plan when it stands again (<see cref="PoiSite.DropGrid"/>): these
    /// are cleared again then, or its pieces would stand in the props they replaced.
    /// </summary>
    public readonly HashSet<Int3> Cleared = new();
    /// <summary>The blocks the dressing set, over what it cleared: its consoles, set round the furniture (<see cref="RoomConsoles"/>). Set again with it.</summary>
    public readonly Dictionary<Int3, Block> Set = new();

    /// <summary>A block changed since it was generated: the planet's far drawing of it is stale, so this one stays.</summary>
    public bool Modified;
    /// <summary>The survivor has been inside.</summary>
    public bool Entered;
    /// <summary>
    /// A settlement's temper now (a peaceful one turns hostile if you shoot in it): as its generator rolled it until it changes. Read
    /// from its place once built (on the worker standing it up), never by making the memory: a city block's blocks built on the
    /// main thread were a tick of 200 ms.
    /// </summary>
    public Mood Mood
    {
        get => _mood ??= Inst.Mood;
        set => _mood = value;
    }
    Mood? _mood;

    /// <summary>Fractions of salvage yields not yet a whole item.</summary>
    public readonly Dictionary<string, double> SalvageCarry = new();

    /// <summary>What in it fills only part of its cell, as it collides (<see cref="PlaceParts"/>): made once, kept as blocks and pieces go.</summary>
    public Wildlife.PartSet Parts;
    /// <summary>The same without its doors' leaves: what the people's walking grid is worked out on (they open the doors on their way).</summary>
    public Wildlife.PartSet Fixed;
    /// <summary>Its doors as bodies meet them (<see cref="DoorWays"/>).</summary>
    public List<DoorWay> DoorWays;
    /// <summary>Who is about in it (local feet, radius, height): its people, its creatures, you. A door never shuts on any of them.</summary>
    public readonly List<System.Func<IEnumerable<(Godot.Vector3 Feet, float Radius, float Height)>>> Bodies = new();

    /// <summary>
    /// Its closed rooms' air, by room (its least cell), held here so it lasts while the place is down; the game clock at their last
    /// tick (<see cref="Place.TickAir"/>). Not saved yet: places' records come in T3.2.
    /// </summary>
    public readonly Dictionary<Int3, Slice.Player.RoomAir> Air = new();
    public double AirClock;

    /// <summary>Its creatures (a sim of their own, kept while you are away) and its people.</summary>
    public PlaceFauna Fauna;
    public Town Town;
}

/// <summary>One room the decorations library dresses: where it sits (place cells) and its plan.</summary>
public sealed class PlaceRoom
{
    public int Module;
    /// <summary>The room's floor corner (the lowest x and z cell, walk level) in place cells.</summary>
    public Int3 Corner;
    /// <summary>The floor's height in the corner cell's level: 0 on a bare floor, a plate's top where the room is laid with them.</summary>
    public float Floor;
    public DecoRoom Room;
    public DecoPlan Plan;
    /// <summary>Placements that block walking (collide), by index; the rest are scenery.</summary>
    public readonly HashSet<int> Solid = new();
    /// <summary>The cells a blocking piece stands in (for walking routes): all of <see cref="Blocking"/>.</summary>
    public readonly HashSet<Int3> Cells = new();
    /// <summary>Each blocking piece's cells: those it stands in, and those whose middle a person can't reach for it.</summary>
    public readonly Dictionary<int, HashSet<Int3>> Blocking = new();
    /// <summary>Its wires' mesh, every cable of its plan, made on the place's worker (null: no cables).</summary>
    public GalHack.Deco.DecoMeshData Wires;
}
