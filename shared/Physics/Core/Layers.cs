namespace GalHack.Physics;

/// <summary>
/// The one collision-layer table. Every prototype that adopts the shared module uses these
/// bits and masks and nothing else.
///
/// Reconciled from the prototypes: walkable-ship (World 1, ShipHull 2, Interior 4),
/// ship-handling (World 1, ShipHull 2, Water 4) and terrain-digging (Terrain 1, Structure 2,
/// Player 4, Props 8). World and Hull keep the values all three agreed on; Interior keeps
/// walkable-ship's 4 because cabin worlds are proven with it; Water, Player and Props move up
/// so no bit means two things. Interior only ever appears inside a cabin world, which is a
/// separate physics space, so it can never meet the others.
/// </summary>
public static class Layers
{
    /// <summary>Terrain, rocks, POIs: anything fixed to the planet.</summary>
    public const uint World = 1u << 0;

    /// <summary>A structure's outer hull: vessels, bases and wrecks. One body per structure, never one per block.</summary>
    public const uint Hull = 1u << 1;

    /// <summary>Inside a cabin world: the motionless cabin copy, its cargo and anyone aboard.</summary>
    public const uint Interior = 1u << 2;

    /// <summary>
    /// Water surfaces. Only hover probes see them: hover engines ride on water; everything else goes
    /// into it (water is a volume, see <see cref="IWaterField"/>).
    /// </summary>
    public const uint Water = 1u << 3;

    /// <summary>Players walking in the main world.</summary>
    public const uint Player = 1u << 4;

    /// <summary>Crates, creatures and loose cargo.</summary>
    public const uint Props = 1u << 5;

    /// <summary>Trunks and boulders of a planet's flora: fixed to the planet like the World layer, but apart from it so ground probes (heights, digging, hover) see only the ground.</summary>
    public const uint Flora = 1u << 6;

    /// <summary>
    /// Tree crowns: the leaves and the mass of a canopy, a body apart from the trunks (owner, 2 Dec). They collide with whatever
    /// meets flora, and stop shots, but eyes see through them (<see cref="Engine.Mask.Sight"/>).
    /// </summary>
    public const uint Canopy = 1u << 7;

    /// <summary>
    /// A twin (<see cref="Engine.Twins"/>): in a cabin's space, what really stands in a space outside it. Only what lives in that cabin collides with it,
    /// and no ray sees it: a look meets the real thing, in its own space.
    /// </summary>
    public const uint Twin = 1u << 8;

    /// <summary>A structure's body waiting in another space than its own (<see cref="Engine.HullCopies"/>), met by the structures there and by nothing else: no ray, nobody afoot.</summary>
    public const uint Copy = 1u << 11;

    /// <summary>On the hull of a structure nothing ever moves, besides <see cref="Hull"/>: it has no copy anywhere, so whoever comes near it from another space meets it itself.</summary>
    public const uint Fixed = 1u << 12;

    /// <summary>
    /// The body a held structure has in the space outside its holder's (<see cref="Engine.HullCopies"/>), as what lies loose out there meets it: a barrel on a base's deck, in the
    /// world's space yet, rests against the craft landed beside it, which is in the base's.
    /// </summary>
    public const uint Beyond = 1u << 13;

    /// <summary>In-world screens' glass: what the aim picks a screen by.</summary>
    public const uint Screens = 1u << 9;

    /// <summary>A place's aim-only pieces: looked at, salvaged and walked through (litter, things on tables, ceiling lamps); bags rest on them.</summary>
    public const uint Scenery = 1u << 10;

    // ---- Look targets: no body is ever on these. They are things met along a look that have no collider (the creatures' hit
    // spheres, a bag's ball, a door's box), each answered by the world's own (Engine.ILookTargets), only through its WorldQuery.

    /// <summary>What E opens, takes or works that has no collider of its own to aim at: bags, bodies, caches, doors, a bike's seat, a sealed locker.</summary>
    public const uint Usable = 1u << 24;

    /// <summary>Living creatures' hit spheres (the dead are on <see cref="Dead"/>).</summary>
    public const uint Creatures = 1u << 25;

    /// <summary>Living people's bodies (the dead are on <see cref="Dead"/>).</summary>
    public const uint People = 1u << 26;

    /// <summary>Plants the tool can cut: the scatter, by its columns.</summary>
    public const uint Plants = 1u << 27;

    /// <summary>
    /// The dead, creatures' and people's bodies: apart from the living, so a shot passes through the dead to the first living
    /// thing on its line, wherever it stands (one standing in a big carcass), and taking a body meets the dead past the living.
    /// </summary>
    public const uint Dead = 1u << 28;

    /// <summary>Every look-target layer.</summary>
    public const uint Targets = Usable | Creatures | People | Plants | Dead;

    // ---- Masks: what each kind of body collides with ------------------------------------

    /// <summary>
    /// Vessels sweep against the world and other hulls only. Players and props get out of a
    /// hull's way by themselves (their own move depenetrates them, or the engine pushes them),
    /// so a crate on the deck can never stop a ship lifting off.
    /// </summary>
    public const uint VesselMask = World | Hull | Flora | Canopy;

    /// <summary>Wrecks are free rigid bodies: they land on the world, hulls and props.</summary>
    public const uint WreckMask = World | Hull | Props | Flora | Canopy;

    public const uint PlayerMask = World | Hull | Props | Flora | Canopy;
    public const uint PropMask = World | Hull | Player | Props | Flora | Canopy | Beyond;

    /// <summary>Hover engines see ground, hulls and water: they ride on a water surface.</summary>
    public const uint ProbeMask = World | Hull | Water;

    /// <summary>
    /// Landing legs stand on solid things only. Water is a volume, not a floor: a vessel let down
    /// onto a lake goes under, and its feet find the bed. Flora and crowns too: a craft rests on a tree that takes
    /// its weight, so its feet do (<see cref="PhysicsWorld.Footing"/> looks through the rest).
    /// </summary>
    public const uint GearMask = World | Hull | Flora | Canopy;

    /// <summary>Everything solid in the main world.</summary>
    public const uint Solid = World | Hull;

    /// <summary>What a body meets in a cabin's space besides what it meets anywhere: the structure's still copy, and the twins of what stands outside.</summary>
    public const uint CabinMask = Interior | Twin;

    /// <summary>What a structure in another's cabin meets there besides: its still copy, and the structures of the space outside.</summary>
    public const uint HeldMask = Interior | Copy;

    /// <summary>What a structure in another's cabin meets in the space outside, by its copy there: what nothing moves.</summary>
    public const uint OutsideMask = World | Flora | Canopy | Fixed;
}
