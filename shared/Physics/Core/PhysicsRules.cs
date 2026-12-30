using System;
using System.Text.Json;

namespace GalHack.Physics;

/// <summary>
/// Every number the shared physics module uses, loaded from <c>shared/Physics/physics.json</c>.
/// The defaults here are the same numbers, so a test or tool can run without the file.
///
/// The contact, hover and gear numbers started life in ship-handling's handling.json and the
/// crater cap in terrain-digging's ChunkStore. Anything built on the shared module reads them
/// from here; the handling model keeps only flight numbers (classes, turning, assist, boost,
/// parts).
/// </summary>
public sealed class PhysicsRules
{
    public ContactData Contacts { get; set; } = new();
    public CraterData Craters { get; set; } = new();
    public IntegrityData Integrity { get; set; } = new();
    public HoverData Hover { get; set; } = new();
    public GearData Gear { get; set; } = new();
    public StuckData Stuck { get; set; } = new();
    public RidingData Riding { get; set; } = new();
    public WalkingData Walking { get; set; } = new();
    public WaterData Water { get; set; } = new();
    public FloraData Flora { get; set; } = new();
    public DriftData Drift { get; set; } = new();

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>
    /// Parses the rules file (the caller reads it, so this stays engine-free). Every block is in the file: one missing (the
    /// hover cushion's, say) throws rather than leave the code's defaults standing in for it unseen.
    /// </summary>
    public static PhysicsRules FromJson(string json)
    {
        using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }))
            foreach (System.Reflection.PropertyInfo block in typeof(PhysicsRules).GetProperties())
                if (!System.Linq.Enumerable.Any(doc.RootElement.EnumerateObject(), e => string.Equals(e.Name, block.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new System.IO.InvalidDataException($"physics rules: no \"{block.Name.ToLowerInvariant()}\" block");
        return JsonSerializer.Deserialize<PhysicsRules>(json, Options) ?? throw new InvalidOperationException("empty physics rules");
    }

    public sealed class ContactData
    {
        /// <summary>Closing speeds at or below this do no damage at all: landing, docking, nudging. m/s.</summary>
        public float SafeSpeed { get; set; } = 8f;

        /// <summary>
        /// A player's own safe speed, m/s. A suited player lands on their legs: hops, jetpack
        /// landings and drops up to about 12 m (15.5 m/s) never hurt. Only the safe speed differs;
        /// the damage formula is the same one.
        /// </summary>
        public float PlayerSafeSpeed { get; set; } = 15.5f;

        /// <summary>Damage = mass (t) × (closing − safe)² × this. Never capped, never scaled down.</summary>
        public float DamageScale { get; set; } = 0.001f;

        /// <summary>The safe speed for a body of this kind: a player's own, everything else's <see cref="SafeSpeed"/>.</summary>
        public float SafeSpeedFor(BodyKind kind) => kind == BodyKind.Player ? PlayerSafeSpeed : SafeSpeed;

        /// <summary>Kinematic hulls bounce off fixed things with this much of the closing speed.</summary>
        public float Restitution { get; set; } = 0.2f;

        /// <summary>Share of the sliding speed lost on a contact that did damage.</summary>
        public float Scrape { get; set; } = 0.3f;

        /// <summary>Contacts slower than this raise no event (resting, nudging). m/s.</summary>
        public float EventSpeed { get; set; } = 2f;

        /// <summary>A loose body's hit is over once it has been stopped, and clear of what it struck for this long: a corner lifts for a tick or two as the rest comes down. s.</summary>
        public float HitSeconds { get; set; } = 0.1f;

        /// <summary>And, stopped but still touching it, once it has lasted this long: one that scrapes along and then meets a wall has hit twice. One not stopped yet, its first corner crumpled, may be clear of it for as long, if what it comes down on next stops it the same way. s.</summary>
        public float HitLongest { get; set; } = 0.5f;

        /// <summary>A loose structure is told by the engine what it touches while no face of its box is over this; a bigger one only while it is fast enough to do harm and has more than the ground in its way. m².</summary>
        public float ToldUnder { get; set; } = 100f;
    }

    public sealed class CraterData
    {
        /// <summary>Ground hits faster than this blast a crater. m/s.</summary>
        public float Speed { get; set; } = 25f;

        /// <summary>Radius = scale × ∛(kinetic energy in MJ), m.</summary>
        public float Scale { get; set; } = 2f;

        /// <summary>
        /// Never wider than this, m. It is terrain-digging's own crater cap (ChunkStore.MaxCraterRadius),
        /// which also caps the cells one crater may remove, so the decal and the hole always agree.
        /// </summary>
        public float MaxRadius { get; set; } = 6f;

        /// <summary>Smaller blasts would remove a cell or none; they make no crater, m.</summary>
        public float MinRadius { get; set; } = 1f;

        /// <summary>The blast sphere's centre sits this share of the radius above the contact point, so it cuts a bowl.</summary>
        public float Lift { get; set; } = 0.25f;
    }

    /// <summary>
    /// How much damage a body can take, per tonne of it: the one formula hurts everything the
    /// same way, and toughness (with a player's own safe speed) is all that differs. Hull points
    /// are ship-handling's 4 per tonne. A suited player is far softer per tonne than armour plate:
    /// 0.6 per tonne, over their 15.5 m/s safe speed, makes a 30 m fall cost about an eighth of
    /// their health and a 50 m one about two fifths; only a fall of 80 m or so kills.
    /// </summary>
    public sealed class IntegrityData
    {
        public float HullPerTonne { get; set; } = 4f;
        public float CratePerTonne { get; set; } = 4f;
        public float PlayerPerTonne { get; set; } = 0.6f;
        public float CreaturePerTonne { get; set; } = 0.5f;

        public float PerTonne(BodyKind kind) => kind switch
        {
            BodyKind.Vessel or BodyKind.Wreck => HullPerTonne,
            BodyKind.Crate => CratePerTonne,
            BodyKind.Player => PlayerPerTonne,
            _ => CreaturePerTonne,
        };
    }

    /// <summary>Hover engines: see <see cref="HoverController"/>.</summary>
    public sealed class HoverData
    {
        /// <summary>The cushion's bob, Hz, and its damping as a share of critical: one spring for every hover vessel and the bike (stiffness and damping scale with mass).</summary>
        public float RideFrequency { get; set; } = 1.2f;
        public float RideDamping { get; set; } = 0.4f;
        public float MaxRise { get; set; } = 40f;
        public float MaxClimbRate { get; set; } = 14f;
        public float LookAheadTime { get; set; } = 0.45f;
        public float LookAheadMin { get; set; } = 2f;
        public float LookAheadMax { get; set; } = 14f;
        public float StepAllowance { get; set; } = 0.5f;

        /// <summary>The look-ahead never lifts the vessel more than this × its ride height: it clears rocks and steps, it never hops a cliff.</summary>
        public float MaxLift { get; set; } = 1.5f;
        public float LevelRate { get; set; } = 6f;

        /// <summary>
        /// The steepest ground a hover vessel climbs, degrees, as a grade across its own length (the
        /// rise from the ground under it over the run to the ground ahead): a crater's lip is climbed,
        /// a cliff is not. Also the most it tilts to follow the ground.
        /// </summary>
        public float MaxSlope { get; set; } = 45f;
        public float JumpSpeed { get; set; } = 7f;
        public float JumpCooldown { get; set; } = 1.2f;
        public float ProbeDepth { get; set; } = 3f;
    }

    /// <summary>Landing gear and landing: see <see cref="LandingGear"/>.</summary>
    public sealed class GearData
    {
        public float DeployAltitude { get; set; } = 15f;
        public float DeploySpeed { get; set; } = 20f;
        public float Hysteresis { get; set; } = 5f;
        public float ExtendTime { get; set; } = 0.8f;
        public float LandSpeed { get; set; } = 3f;
        public float IdleBeforeLanding { get; set; } = 0.3f;
        public float SettleTime { get; set; } = 0.5f;

        /// <summary>How hard its feet grip, against the load on them: a landed craft knocked awake.</summary>
        public float Grip { get; set; } = 0.8f;
    }

    /// <summary>Whose child a body is (<see cref="PhysicsWorld.Belongs"/>), and mag boots.</summary>
    public sealed class RidingData
    {
        /// <summary>What is in a structure is out of it once its middle is this far past the edge of its inside-set, m; what isn't, in at the edge itself: nothing flickers there.</summary>
        public float Edge { get; set; } = 1f;

        /// <summary>The same for one that stands on something else, m: the pull of a deck stepped off ends within a step of it.</summary>
        public float Step { get; set; } = 0.35f;

        /// <summary>
        /// In the air no higher than this over what holds it, a walker is still its, m: a hop, a stumble or a drop off a step changes nothing. Where
        /// its jump carries it higher (little gravity) that counts, up to <see cref="HopMost"/>.
        /// </summary>
        public float Hop { get; set; } = 1.4f;
        public float HopMost { get; set; } = 8f;

        /// <summary>
        /// Mag boots on the outer hull, switched off: out on the hull, down is the gravity the rider
        /// is in (the core's, or the zone's when the core is off), so walls and undersides can't be
        /// walked on. On, down would be the hull face under the rider's feet, at <see cref="MagBootGravity"/>,
        /// and outside edges would carry them round onto the next face.
        /// </summary>
        public bool MagBoots { get; set; }
        public float MagBootGravity { get; set; } = 9.8f;

        /// <summary>With mag boots on, they would also carry a rider up onto a wall rising from their face, if taller than a step (<see cref="WalkingData.StepHeight"/>). Off.</summary>
        public bool InsideCorners { get; set; }

        /// <summary>How far below the face just walked off to look for the next face round an outside edge, m.</summary>
        public float EdgeProbe { get; set; } = 0.35f;

        /// <summary>How fast a mag-booted rider's up follows a gently changing face (1/s).</summary>
        public float UpFollow { get; set; } = 20f;

        /// <summary>How fast a body off its feet turns to the up it is given (another gravity's, or, weightless, a structure's decks'), about its middle, °/s.</summary>
        public float Righting { get; set; } = 240f;

        /// <summary>How fast a camera eases its roll to a rider's new up (1/s). Presentation reads it.</summary>
        public float ViewEase { get; set; } = 10f;
    }

    /// <summary>Walking bodies (players, creatures), wherever they walk: terrain, a cabin floor, an outer hull.</summary>
    public sealed class WalkingData
    {
        /// <summary>
        /// Anything up to this tall is a step: walking into it steps up onto it, and walking off
        /// a ledge this deep steps down onto the floor below without leaving it. Taller is a wall. m.
        /// </summary>
        public float StepHeight { get; set; } = 0.6f;
    }

    /// <summary>Water as a volume: buoyancy, drag and swimming (see <see cref="WaterForces"/>).</summary>
    public sealed class WaterData
    {
        /// <summary>kg/m³.</summary>
        public float Density { get; set; } = 1000f;

        /// <summary>
        /// Water drag uses a body's CdA times this: anything moving through water goes streamlined,
        /// not broadside as it stands in a wind.
        /// </summary>
        public float DragScale { get; set; } = 0.25f;

        /// <summary>Linear damping in water, 1/s (times the share under): bobbing and drifting settle.</summary>
        public float Damping { get; set; } = 3f;

        /// <summary>
        /// Each kind's density, kg/m³ of the water it displaces, when its spec gives none: below
        /// water's it floats, above it sinks. Keys are body kinds in lower case.
        /// </summary>
        public System.Collections.Generic.Dictionary<string, float> Bodies { get; set; } = new()
        {
            ["vessel"] = 1600f, ["wreck"] = 2200f, ["crate"] = 450f, ["player"] = 800f, ["creature"] = 1000f,
        };

        /// <summary>A walking body swims once this share of its height is under water, and wades again below <see cref="WadeDepth"/>.</summary>
        public float SwimDepth { get; set; } = 0.7f;
        public float WadeDepth { get; set; } = 0.55f;

        /// <summary>Swimming speed, m/s (sprinting: <see cref="SwimSprintSpeed"/>), reached at <see cref="SwimAccel"/> m/s².</summary>
        public float SwimSpeed { get; set; } = 2.1f;
        public float SwimSprintSpeed { get; set; } = 3f;
        public float SwimAccel { get; set; } = 6f;

        /// <summary>How hard strokes can hold against buoyancy and drag, m/s² of the body's mass.</summary>
        public float SwimGrip { get; set; } = 30f;

        public float DensityOf(BodyKind kind) =>
            Bodies != null && Bodies.TryGetValue(kind.ToString().ToLowerInvariant(), out float d) && d > 0f ? d : Density;
    }

    /// <summary>
    /// What a tree is to a structure that meets it: a mass, worked out from its own size, that the craft has to break off its
    /// stump and take along. One rule for every craft and tree (owner, 20 Dec: trees topple by "their mass and the mass of the
    /// vehicle colliding with them"): <see cref="Through"/>. What is left standing is met like the ground.
    /// </summary>
    public sealed class FloraData
    {
        /// <summary>The load a trunk takes resting on it per square metre of its cross-section, Pa.</summary>
        public float Strength { get; set; } = 200_000f;

        /// <summary>Living wood, kg/m³.</summary>
        public float Density { get; set; } = 1000f;

        /// <summary>A whole tree's wood, crown and all, as a share of a cylinder as thick as its trunk and as tall as the tree.</summary>
        public float Form { get; set; } = 0.65f;

        /// <summary>What it takes to break a tree off, J per kg of it.</summary>
        public float BreakEnergy { get; set; } = 100f;

        /// <summary>How far a tree leans before it breaks under a craft pushing on it, m: its push over this is work into it.</summary>
        public float Give { get; set; } = 0.5f;

        /// <summary>The most weight a trunk of this radius takes, N.</summary>
        public float Takes(float trunkRadius) => Strength * MathF.PI * trunkRadius * trunkRadius;

        /// <summary>A tree's mass by its own size, kg.</summary>
        public float MassOf(float trunkRadius, float height) => Density * Form * MathF.PI * trunkRadius * trunkRadius * height;

        /// <summary>
        /// The speed a craft of <paramref name="craft"/> kg meeting a tree at <paramref name="speed"/> goes on with once it has
        /// broken it, m/s, or null: it stands. The tree takes its share of the craft's way (the two as one, by their masses),
        /// and breaking it takes <see cref="BreakEnergy"/> of every kilogram of it, less what is worn off it; what is left of the
        /// craft's energy is its speed after. <paramref name="push"/>: the force it presses on it with, N.
        /// </summary>
        public float? Through(float craft, in FloraTree tree, float speed, float push = 0f)
        {
            float shared = speed * craft / (craft + tree.Mass);
            float left = 0.5f * craft * shared * shared + push * Give - Breaking(tree);
            return left < 0f ? null : MathF.Min(shared, MathF.Sqrt(2f * left / craft));
        }

        /// <summary>The share of a tree's whole strength a hit it stood up to took off it.</summary>
        public float Spent(float craft, in FloraTree tree, float speed)
        {
            float shared = speed * craft / (craft + tree.Mass);
            return tree.Mass <= 0f ? 0f : 0.5f * craft * shared * shared / (BreakEnergy * tree.Mass);
        }

        float Breaking(in FloraTree tree) => BreakEnergy * tree.Mass * tree.Left;
    }

    public sealed class DriftData
    {
        /// <summary>How fast what is adrift slows to a stop, m/s² (<see cref="PhysicsWorld.Slowed"/>).</summary>
        public float Brake { get; set; } = 2f;
    }

    public sealed class StuckData
    {
        /// <summary>A body must be inside something this many ticks in a row before it is moved, so one frame of overlap never teleports anyone.</summary>
        public int TicksBeforeRescue { get; set; } = 2;

        /// <summary>How far to look for open space, m.</summary>
        public float SearchRadius { get; set; } = 14f;
    }
}
