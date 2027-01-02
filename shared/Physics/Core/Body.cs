using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// What a body is. The rules are the same for all of them; only toughness and who moves it differ.
/// A base is a vessel in base mode: it never flies and nothing ever moves it (<see cref="Motion.Fixed"/>), in the world or in what holds it.
/// </summary>
public enum BodyKind { Vessel, Wreck, Crate, Player, Creature }

/// <summary>Who integrates a body's motion.</summary>
public enum Motion
{
    /// <summary>
    /// The core integrates velocity from the summed forces, and a mover sweeps the body through
    /// the world with collisions: vessels (gamey handling), players and creatures (character
    /// controllers). Deterministic and readable.
    /// </summary>
    Kinematic,

    /// <summary>
    /// A rigid body the engine integrates (crates, wrecks): the core hands it the same summed
    /// forces each tick, with the engine's own gravity and damping off, so acceleration is still
    /// exactly force / mass. The engine adds what it is good at: tumbling, stacking, resting.
    /// </summary>
    Free,

    /// <summary>
    /// Nobody: it stays exactly where it was placed (a base). It is registered so things can land
    /// on it, park on it and hit it, but no force, contact or rescue ever moves it.
    /// </summary>
    Fixed,
}

/// <summary>What bears a body up, as its mover felt it in its last move (<see cref="Body.StandsOn"/>: whose it is).</summary>
public enum Support
{
    /// <summary>Nothing: it falls, floats or flies.</summary>
    None,

    /// <summary>It stands on something.</summary>
    On,

    /// <summary>In the air, no higher than a hop over something of what holds it already.</summary>
    Over,
}

/// <summary>Where a force came from. Every force goes through <see cref="PhysicsWorld.AddForce"/> with one of these.</summary>
public enum ForceKind { Gravity, Thrust, Weather, Walk, Contact, Other, Water }

/// <summary>
/// The room a body needs, for stuck checks: an upright capsule standing on its feet.
/// Feet are <see cref="FeetBelowOrigin"/> below the body's position.
/// </summary>
public readonly record struct StuckShape(float Height, float Radius, float FeetBelowOrigin = 0f)
{
    public static StuckShape Box(float size) => new(size, size * 0.5f, size * 0.5f);

    readonly Region? _round;

    /// <summary>The box round all of the body, in its own frame (a structure's own; anything else's from its height and radius).</summary>
    public Region Round
    {
        get => _round ?? new(new Vector3(-Radius, -FeetBelowOrigin, -Radius), new Vector3(Radius, Height - FeetBelowOrigin, Radius));
        init => _round = value;
    }
}

/// <summary>Everything needed to register a body. Mass and drag area are the two numbers every body has.</summary>
public sealed class BodySpec
{
    public BodyKind Kind;
    public Motion Motion = Motion.Kinematic;
    public string Label = "";

    /// <summary>kg.</summary>
    public float Mass;

    /// <summary>Drag coefficient × frontal area, m². Wind pushes with ½ρ·CdA·|v|·v.</summary>
    public float DragArea;

    /// <summary>
    /// kg per cubic metre of the water it displaces: below water's density it floats, above it
    /// sinks. NaN: the rules' density for its kind (physics.json, water.bodies).
    /// </summary>
    public float Density = float.NaN;

    /// <summary>Centre of mass in the body's own frame, m.</summary>
    public Vector3 CenterOfMass;

    /// <summary>Moments of inertia about the centre of mass along the body's own axes, kg·m² (<see cref="MassProperties.Inertia"/>).</summary>
    public Vector3 Inertia;

    public Vector3 Position;
    public Quaternion Rotation = Quaternion.Identity;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;

    /// <summary>The structure whose cabin world it is put into, the place and speeds above in that structure's axes; null: the zone's world.</summary>
    public Body Frame;

    /// <summary>How much damage it takes to break it. NaN: the rules' toughness for its kind and mass.</summary>
    public float Integrity = float.NaN;

    public StuckShape Shape;
    public object Tag;
}

/// <summary>Adds the forces a body makes for itself (thrust, walking) and reacts after it has moved.</summary>
public interface IBodyController
{
    /// <summary>Before velocities are integrated: add this tick's own forces, set orientation.</summary>
    void Drive(PhysicsWorld world, Body body, float dt);

    /// <summary>After the body has moved and its contacts are resolved.</summary>
    void AfterMove(PhysicsWorld world, Body body, float dt);
}

/// <summary>
/// Takes damage for a body that keeps its health somewhere else (a player's health). Returns what was actually dealt. The default just adds it up.
/// </summary>
public interface IDamageSink
{
    float Take(Body body, float raw);
}

/// <summary>
/// A damage sink that also hears where the damage landed: a structure, whose blocks take the hit
/// where it struck. World frame; <paramref name="into"/> is the unit direction into the body from
/// the point. Everything else about the hit (the formula, the sum in <see cref="Body.Damage"/>) is
/// as for any other sink.
/// </summary>
public interface ILocatedDamageSink : IDamageSink
{
    float TakeAt(Body body, float raw, Vector3 point, Vector3 into);
}

/// <summary>Where something is and how it goes, in one frame's axes: a body in its parent's, or in the world's.</summary>
public readonly record struct Pose(Vector3 Position, Quaternion Rotation, Vector3 Velocity, Vector3 AngularVelocity)
{
    /// <summary>A point of its own frame, in the frame this is given in.</summary>
    public Vector3 Point(Vector3 local) => Position + Vector3.Transform(local, Rotation);

    /// <summary>A point of the frame this is given in, in its own.</summary>
    public Vector3 Local(Vector3 point) => Vector3.Transform(point - Position, Quaternion.Inverse(Rotation));

    /// <summary>The velocity of a point fixed to it, spin included.</summary>
    public Vector3 PointVelocity(Vector3 point) => Velocity + Vector3.Cross(AngularVelocity, point - Position);

    /// <summary>The same thing one frame out: this is given in <paramref name="holder"/>'s frame, and comes out in the frame the holder is given in.</summary>
    public Pose OutOf(in Pose holder)
    {
        Vector3 at = holder.Point(Position);
        return new Pose(at, Quaternion.Normalize(holder.Rotation * Rotation),
            holder.PointVelocity(at) + Vector3.Transform(Velocity, holder.Rotation), holder.AngularVelocity + Vector3.Transform(AngularVelocity, holder.Rotation));
    }

    /// <summary>The same thing one frame in: this and <paramref name="holder"/> are given in one frame, and it comes out in the holder's.</summary>
    public Pose Into(in Pose holder) => new(holder.Local(Position), Quaternion.Normalize(Quaternion.Conjugate(holder.Rotation) * Rotation),
        MathX.Unrotate(holder.Rotation, Velocity - holder.PointVelocity(Position)), MathX.Unrotate(holder.Rotation, AngularVelocity - holder.AngularVelocity));
}

/// <summary>
/// What a body is in, from the structure whose cabin space it lives in out to the one that stands in the zone's world: the one way up the
/// chain (ARCHITECTURE.md 2, "Cabins nest to any depth"). Everything that asks past the first holder asks here. Nothing is allocated.
/// </summary>
public struct Holders
{
    Body _next;

    internal Holders(Body first) => (_next, Current) = (first, null);

    public Body Current { get; private set; }

    public readonly Holders GetEnumerator() => this;

    public bool MoveNext()
    {
        Current = _next;
        _next = _next?.Frame;
        return Current != null;
    }
}

/// <summary>
/// One registered body: a vessel, wreck, crate, player or creature. It registers once, with
/// mass and drag area, and from then on every force on it goes through the world's one force
/// path. Plain data plus a few derived values; the world and the movers change it.
/// </summary>
public sealed class Body
{
    /// <summary>Put into the world by nothing, or straight into a structure's cabin world.</summary>
    internal Body(Body frame = null) => Frame = frame;

    /// <summary>The world it is registered in, which is told as it changes hands; null between two.</summary>
    internal PhysicsWorld In;

    /// <summary>Registration order. Bodies always step in this order, so runs repeat exactly.</summary>
    public int Id { get; internal set; }

    public BodyKind Kind { get; internal set; }
    public Motion Motion { get; internal set; }
    public string Label { get; set; } = "";

    /// <summary>kg. Changes when a structure is edited or severed.</summary>
    public float Mass { get; set; }

    /// <summary>CdA, m².</summary>
    public float DragArea { get; set; }

    /// <summary>A loose body's shape as a box in its own frame, m; zero for bodies whose <see cref="DragArea"/> is fixed.</summary>
    public Vector3 DragBox { get; set; }

    /// <summary>
    /// CdA a level wind meets, m². With a <see cref="DragBox"/>, the side the box shows as it lies now: a lamp blown off a
    /// wall lying flat shows its edge, not its face (its mass is a fraction of a kilogram, so the difference is whether a
    /// breeze carries it off). Otherwise <see cref="DragArea"/>.
    /// </summary>
    public float WindArea()
    {
        if (DragBox == Vector3.Zero) return DragArea;
        Matrix4x4 r = Matrix4x4.CreateFromQuaternion(InParentRotation);
        Vector3 Axis(Vector3 local) => Vector3.Abs(Vector3.Transform(local, r));
        Vector3 extent = Axis(Vector3.UnitX * DragBox.X) + Axis(Vector3.UnitY * DragBox.Y) + Axis(Vector3.UnitZ * DragBox.Z);
        return extent.Y * (extent.X + extent.Z) * 0.5f * DragCoefficient;
    }

    /// <summary>The drag coefficient a structure's area is taken at (a blunt box).</summary>
    public const float DragCoefficient = 0.8f;

    /// <summary>kg/m³ of displaced water: buoyancy is water's density / this × weight × the share under water.</summary>
    public float Density { get; set; }

    /// <summary>
    /// The height its share under water is reckoned by, if not its shape's: a person who crouches keeps
    /// the body they have, so crouching in shallow water neither floats them nor sets them swimming.
    /// </summary>
    public float? WaterHeight { get; set; }

    /// <summary>
    /// How the body sits in water this tick (the world updates it before anything reacts to it):
    /// the share of it under the surface, and whether it is wholly under, the cue for a vitals
    /// system that a suit must breathe its own oxygen.
    /// </summary>
    public WaterState Water { get; internal set; } = WaterState.Dry;

    /// <summary>
    /// The mass of the structures it holds, chains included (A in B in C: C carries both), kg. Its thrust
    /// has to move that too. Worked out at the start of each tick.
    /// </summary>
    public float Carried { get; internal set; }

    /// <summary>Centre of mass in the body's own frame, m.</summary>
    public Vector3 CenterOfMass { get; set; }

    /// <summary>Moments of inertia about the centre of mass along its own axes, kg·m²: what a push off the centre turns a flown vessel against.</summary>
    public Vector3 Inertia { get; set; }

    /// <summary>
    /// The body's origin. In the world frame, or in <see cref="Frame"/>'s frame while it rides
    /// that structure (inside its cabin or out on its hull: both are its cabin world). Where it is in the world: <see cref="WorldPosition"/>.
    /// </summary>
    public Vector3 InParentPosition;

    /// <summary>
    /// Orientation, in the same frame. For a walking body it is its walk frame: its Y is
    /// <see cref="InParentUp"/>, and its heading is the way "forward" points.
    /// </summary>
    public Quaternion InParentRotation = Quaternion.Identity;

    /// <summary>Velocity of <see cref="InParentPosition"/>, m/s, in the frame's axes.</summary>
    public Vector3 InParentVelocity;

    /// <summary>Spin, rad/s, in the same frame as the velocity.</summary>
    public Vector3 InParentAngularVelocity;

    /// <summary>A loose body's: the velocity its middle goes into the engine's step with, before anything it hits there changes it, m/s, world axes.</summary>
    public Vector3 InParentComing;

    /// <summary>And its spin before that step, rad/s.</summary>
    public Vector3 InParentTurning;

    /// <summary>What the engine's last step did to a loose body's speed beyond what its own forces explain, m/s: the blow its contacts gave it.</summary>
    public Vector3 InParentBlow;

    public float Integrity { get; set; }

    /// <summary>Damage taken so far. Never capped: it can go past <see cref="Integrity"/>.</summary>
    public float Damage { get; internal set; }

    public bool Broken => Damage >= Integrity;

    /// <summary>Not simulated this tick: a landed vessel or a sleeping rigid body. Costs nothing.</summary>
    public bool Asleep { get; set; }

    /// <summary>
    /// Seconds left that a vessel is at the weather's mercy: a tornado has hold of it or has just
    /// thrown it, and its engines can't hold it (<see cref="VesselController"/>). It flies as thrown,
    /// falls, and lands by the same impact rule as everything else.
    /// </summary>
    public float Tossed { get; set; }

    public StuckShape Shape { get; set; }

    /// <summary>
    /// The structure whose cabin world this body rides in (inside, or out on the hull), or null
    /// for the zone's world. That structure may ride in another's: <see cref="Holders"/>. Only <see cref="Riding.Move"/> changes it.
    /// </summary>
    public Body Frame { get; private set; }

    /// <summary>
    /// The one place a body's space changes (<see cref="Riding.Move"/>'s): what holds it now, and where it is and how it goes in there. A walker takes no spin from what it leaves or joins.
    /// What pushes on it this tick is turned into the axes it is in now.
    /// </summary>
    internal void Into(Body holder, in Pose there, Vector3 up)
    {
        Quaternion turn = Quaternion.Normalize(there.Rotation * Quaternion.Conjugate(InParentRotation));
        if (Kind is not (BodyKind.Player or BodyKind.Creature))
        {
            (PendingForce, PendingImpulse, PendingAngularImpulse, PendingSpin) = (MathX.Rotate(turn, PendingForce), MathX.Rotate(turn, PendingImpulse), MathX.Rotate(turn, PendingAngularImpulse), MathX.Rotate(turn, PendingSpin));
            for (int i = 0; i < ForceKinds; i++) _forceBy[i] = MathX.Rotate(turn, _forceBy[i]);
            (Controller as VesselController)?.Crossed(MathX.Unrotate(there.Rotation, there.AngularVelocity) - MathX.Unrotate(InParentRotation, InParentAngularVelocity));
        }
        Frame = holder;
        InParentPosition = there.Position;
        InParentVelocity = there.Velocity;
        InParentRotation = there.Rotation;
        if (Kind is not (BodyKind.Player or BodyKind.Creature)) InParentAngularVelocity = there.AngularVelocity;
        InParentUp = up;
    }

    /// <summary>Every structure this body is in, the nearest first (none in the zone's world).</summary>
    public Holders Holders => new(Frame);

    /// <summary>Whether this body is in a structure's cabin world, or in that of anything that is in it, however deep.</summary>
    public bool IsIn(Body structure)
    {
        foreach (Body h in Holders)
            if (h == structure) return true;
        return false;
    }

    /// <summary>How many structures it is in, one in the other: 0 in the zone's world.</summary>
    public int Depth
    {
        get
        {
            int n = 0;
            foreach (Body _ in Holders) n++;
            return n;
        }
    }

    /// <summary>What stands in the zone's world with this body in it: the outermost structure it is in, or itself.</summary>
    public Body Outermost
    {
        get
        {
            Body last = this;
            foreach (Body h in Holders) last = h;
            return last;
        }
    }

    /// <summary>What bore it up in its mover's last move: what the one test of whose it is goes by first (<see cref="PhysicsWorld.Belongs"/>).</summary>
    public Support Support { get; internal set; }

    /// <summary>The structure that holds up what it stands on (<see cref="Support.On"/>): one it stands on itself, or whose cabin that stands in. Null: the world's own (its ground, a tree, a place), or nothing.</summary>
    public Body StandsOn { get; internal set; }

    /// <summary>The structure it is docked to: held by it, on its gear, its hull or clamps (<see cref="VesselController.Clamped"/>). Null for one that flies, or stands on the ground.</summary>
    public Body DockedTo => Controller is VesselController { Clamped: true } ? Frame : null;

    /// <summary>
    /// The structures its middle is in, by their inside-sets (<see cref="IStuckField.Holds"/>), the innermost first, whoever holds it: on the bare ground of a
    /// base's yard it is the world's, and the base is here. Their gravity reaches it, and their roofs keep the weather off it. Kept by the one test.
    /// </summary>
    public IReadOnlyList<Body> Inside => Sets;
    internal readonly List<Body> Sets = new();

    /// <summary>Something of a structure it is in is over it: no weather and no water reaches it.</summary>
    public bool Roofed { get; internal set; }

    /// <summary>
    /// A walking body's up, in its frame: the way its feet push off. Gravity's up normally; the
    /// hull face under its feet when mag boots hold it.
    /// </summary>
    public Vector3 InParentUp = Vector3.UnitY;

    /// <summary>Ship gravity, for structures with a core. Null for everything else.</summary>
    public CoreGravity Core { get; set; }

    public IBodyController Controller { get; set; }
    public IDamageSink DamageSink { get; set; }

    /// <summary>Whatever the game hangs on the body (its node binding).</summary>
    public object Tag { get; set; }

    /// <summary>Set by the mover each tick: standing on something.</summary>
    public bool OnFloor { get; set; }

    /// <summary>Where a structure touches what bears it as it lies, if its mover found it so on its last move (it went nowhere, and no one thing it was told of is a floor; or it stands on something loose), in its
    /// parent's space, and on what (null: the world's own). Null: never yet.</summary>
    internal System.Collections.Generic.List<(Body Of, Vector3 At)> Between;

    /// <summary>The registered body this one rested on in its last move (a contact from below), or null.</summary>
    public Body Underfoot { get; internal set; }

    // ---- The force path ---------------------------------------------------------------

    internal Vector3 PendingForce, PendingImpulse, PendingAngularImpulse;

    /// <summary>What a loose body's spin changes by this tick, rad/s (world): adrift, it dies away (<see cref="PhysicsWorld.Slowed"/>).</summary>
    public Vector3 PendingSpin { get; internal set; }

    readonly Vector3[] _forceBy = new Vector3[ForceKinds];
    readonly Vector3[] _lastForceBy = new Vector3[ForceKinds];
    internal const int ForceKinds = 7;

    /// <summary>Total force from each source during the last completed tick, N. For tests and the HUD.</summary>
    public Vector3 LastForce(ForceKind kind) => _lastForceBy[(int)kind];

    /// <summary>The summed force of the last completed tick, N.</summary>
    public Vector3 LastTotalForce { get; private set; }

    /// <summary>The summed impulse of the last completed tick, N·s.</summary>
    public Vector3 LastImpulse { get; private set; }

    /// <summary>What the forces alone did to the velocity last tick: ΣF / m, m/s².</summary>
    public Vector3 LastAcceleration => Mass > 0f ? LastTotalForce / Mass : Vector3.Zero;

    /// <summary>The force from one source so far this tick, N.</summary>
    public Vector3 PendingForceFrom(ForceKind kind) => _forceBy[(int)kind];

    internal void Accumulate(Vector3 force, ForceKind kind)
    {
        PendingForce += force;
        _forceBy[(int)kind] += force;
    }

    internal void Publish()
    {
        LastTotalForce = PendingForce;
        LastImpulse = PendingImpulse;
        Array.Copy(_forceBy, _lastForceBy, ForceKinds);
    }

    /// <summary>This tick's summed force so far, N (engine adapters hand it to free bodies).</summary>
    public Vector3 PendingTotalForce => PendingForce;
    public Vector3 PendingTotalImpulse => PendingImpulse;

    /// <summary>This tick's angular impulse about the centre of mass, N·m·s (world): free bodies spin from it, a flown vessel turns by it (<see cref="VesselController.Take"/>).</summary>
    public Vector3 PendingSpinImpulse => PendingAngularImpulse;

    internal void ClearForces()
    {
        PendingForce = Vector3.Zero;
        PendingImpulse = Vector3.Zero;
        PendingAngularImpulse = Vector3.Zero;
        PendingSpin = Vector3.Zero;
        Array.Clear(_forceBy);
    }

    // ---- Frames -----------------------------------------------------------------------
    // Two sets, and each reader says which it means. InParent...: as it is kept, in the axes of what holds the body (the zone's world
    // where nothing does), right for whatever happens inside one space. World... and FromWorld: up the chain, wherever it is simulated.

    /// <summary>A point in the body's own frame, in the frame its position is in.</summary>
    public Vector3 InParentPoint(Vector3 local) => InParentPosition + Vector3.Transform(local, InParentRotation);

    /// <summary>A point in the parent frame, in the body's own frame.</summary>
    public Vector3 InParentToLocal(Vector3 point) => Vector3.Transform(point - InParentPosition, Quaternion.Inverse(InParentRotation));

    /// <summary>The velocity of a point fixed to the body, spin included. Passengers stepping off need this.</summary>
    public Vector3 InParentPointVelocity(Vector3 point) => InParentVelocity + Vector3.Cross(InParentAngularVelocity, point - InParentPosition);

    /// <summary>Where it is and how it goes, as it is kept: in the axes of what holds it.</summary>
    public Pose InParent => new(InParentPosition, InParentRotation, InParentVelocity, InParentAngularVelocity);

    /// <summary>Where it is and how it goes in the world, out of each structure it is in.</summary>
    public Pose World
    {
        get
        {
            Pose p = InParent;
            foreach (Body h in Holders) p = p.OutOf(h.InParent);
            return p;
        }
    }

    /// <summary>The body's orientation in the world, wherever it is simulated.</summary>
    public Quaternion WorldRotation => Frame == null ? InParentRotation : World.Rotation;

    /// <summary>Where the body is in the world, wherever it is simulated.</summary>
    public Vector3 WorldPosition => Frame == null ? InParentPosition : World.Position;

    /// <summary>The body's velocity relative to the ground, wherever it is simulated.</summary>
    public Vector3 WorldVelocity => Frame == null ? InParentVelocity : World.Velocity;

    /// <summary>The body's spin in the world, rad/s, wherever it is simulated: its own and that of everything it is in.</summary>
    public Vector3 WorldAngularVelocity => Frame == null ? InParentAngularVelocity : World.AngularVelocity;

    /// <summary>A walking body's up, in the world.</summary>
    public Vector3 WorldUp => Frame == null ? InParentUp : MathX.Rotate(Frame.WorldRotation, InParentUp);

    /// <summary>A point in the body's own frame, in the world.</summary>
    public Vector3 WorldPoint(Vector3 local) => Frame == null ? InParentPoint(local) : World.Point(local);

    /// <summary>The box in the world, along its axes, round the box round this body (<see cref="StuckShape.Round"/>) as it is turned.</summary>
    public Region WorldRound
    {
        get
        {
            Region own = Shape.Round;
            Vector3 middle = WorldPoint((own.Min + own.Max) * 0.5f), reach = Reach(own, WorldRotation);
            return new(middle - reach, middle + reach);
        }
    }

    /// <summary>Whether a box in the world touches the box round this body (<see cref="StuckShape.Round"/>), however it is turned.</summary>
    public bool Touches(Region region)
    {
        Region round = WorldRound;
        if (!Meet(region, (round.Min + round.Max) * 0.5f, (round.Max - round.Min) * 0.5f)) return false;
        return Meet(Shape.Round, FromWorld((region.Min + region.Max) * 0.5f), Reach(region, Quaternion.Conjugate(WorldRotation)));

        // Whether a box so big round a middle meets one.
        static bool Meet(Region box, Vector3 middle, Vector3 reach) =>
            middle.X + reach.X >= box.Min.X && middle.X - reach.X <= box.Max.X && middle.Y + reach.Y >= box.Min.Y && middle.Y - reach.Y <= box.Max.Y
            && middle.Z + reach.Z >= box.Min.Z && middle.Z - reach.Z <= box.Max.Z;
    }

    /// <summary>How far a turned box reaches from its middle along each axis.</summary>
    static Vector3 Reach(Region box, Quaternion by)
    {
        Vector3 half = (box.Max - box.Min) * 0.5f;
        return Vector3.Abs(Vector3.Transform(Vector3.UnitX, by)) * half.X + Vector3.Abs(Vector3.Transform(Vector3.UnitY, by)) * half.Y + Vector3.Abs(Vector3.Transform(Vector3.UnitZ, by)) * half.Z;
    }

    /// <summary>A point of the space it is in (its position's), in the world, and back.</summary>
    public Vector3 OutOfParent(Vector3 point) => Frame == null ? point : Frame.WorldPoint(point);
    public Vector3 IntoParent(Vector3 point) => Frame == null ? point : Frame.FromWorld(point);

    /// <summary>A point in the world, in the body's own frame.</summary>
    public Vector3 FromWorld(Vector3 point) => Frame == null ? InParentToLocal(point) : World.Local(point);

    /// <summary>The velocity in the world of a point fixed to the body, given in the world.</summary>
    public Vector3 WorldPointVelocity(Vector3 point) => Frame == null ? InParentPointVelocity(point) : World.PointVelocity(point);

    /// <summary>The centre of mass, in the world.</summary>
    public Vector3 WorldCenterOfMass => Frame == null ? InParentCenterOfMass : Frame.WorldPoint(InParentCenterOfMass);

    /// <summary>The centre of mass, in the frame the body's position is in.</summary>
    public Vector3 InParentCenterOfMass => InParentPoint(CenterOfMass);

    /// <summary>Linear momentum, kg·m/s: mass times the velocity of the centre of mass.</summary>
    public Vector3 InParentMomentum => Mass * InParentPointVelocity(InParentCenterOfMass);

    public override string ToString() => $"{Kind} #{Id} {Label}";
}
