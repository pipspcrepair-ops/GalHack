using System;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using Slice.Vehicles;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Player;

/// <summary>
/// What holds a body as a seat holds its sitter (a seat, a cryopod; PLANNING, 16 Dec): the structure holding it, the holder's up and
/// where the body rests in it, in that structure's frame. While it holds a body the body rests there, still, its up the holder's, so it
/// leans with it at whatever tilt the structure stands at (<see cref="Survivor.HoldIn"/>); let go, it is set down and its up is its
/// gravity's again (CharacterBinding.Move).
/// </summary>
public readonly record struct Holder(Vessel Vessel, N.Vector3 Up, N.Vector3 At);

/// <summary>
/// The sleeper's body: a registered body like any other (100 kg with suit and pack), walked by
/// the shared <see cref="WalkController"/> (legs, jump, the suit's jetpack) and moved by a
/// character controller. It is the physics sandbox's player, on a planet: landing on (or, in
/// the air, touching) a hull puts it in that structure's cabin world; it lets go by the shared
/// rules (a jump, or out of contact), sits in a command chair to fly, and takes every impact in
/// full through the survival suit (<see cref="Suit"/>).
/// </summary>
public sealed class Survivor
{
    public const float Mass = 100f, Radius = 0.35f, Height = 1.8f, EyeHeight = 1.6f;

    /// <summary>What the wind takes hold of, m²: standing tall, and crouched to brace.</summary>
    public const float StandDragArea = 0.9f, CrouchDragArea = 0.45f;

    /// <summary>Crouched, the capsule and the eye drop: low enough for a 1.2 m gap.</summary>
    public const float CrouchHeight = 1.1f, CrouchEyeHeight = 0.95f;

    /// <summary>The zone the sleeper is in (the planet's surface, or its orbit): set by <see cref="Attach"/>, so it changes only at a zone handover.</summary>
    public SurfaceZone Zone { get; private set; }

    /// <summary>Their registrations with the world they are in (<see cref="Attach"/>), undone by their Detach when they move on.</summary>
    public Attachment Attached { get; private set; }

    /// <summary>
    /// Joins a world (ARCHITECTURE.md 5): its vessels' removal (they are set out of one first), the weather's forces, and its wrap
    /// round the map, which carries their set-down's hold. Their body and node are the handover's to carry.
    /// </summary>
    public Attachment Attach(SurfaceZone world)
    {
        Zone = world;
        HeldAt = null; // a set-down's hold is in the world it was made in
        var a = Attached = new Attachment();
        world.Removing += SetOutOf;
        a.OnDetach(() => world.Removing -= SetOutOf);
        PhysicsSandbox.Bridges.WeatherBridge bridge = world.Weather.Bridge;
        bridge.Track(Body);
        a.OnDetach(() => bridge.Untrack(Body));
        world.BodyWrapped += OnWrapped;
        a.OnDetach(() => world.BodyWrapped -= OnWrapped);
        return a;
    }

    void OnWrapped(Body body, Vector3 by)
    {
        if (body != Body) return;
        if (HeldAt is N.Vector3 at) HeldAt = at + by.ToNumerics(); // the hold goes round with the body
    }

    /// <summary>A vessel about to be taken out of the world: held by it (in its seat, in a pod of its) or aboard, the sleeper is let go and set out of it first, so their body stays theirs.</summary>
    void SetOutOf(Vessel vessel)
    {
        if (HeldIn?.Vessel == vessel) LetGo();
        if (Aboard == vessel) Leave();
    }
    public readonly Body Body;
    public readonly CharacterBinding Binding;
    public readonly WalkController Legs = new();

    public CharacterBody3D Node => Binding.Character;

    /// <summary>View heading and pitch, radians, within the body's walk frame.</summary>
    public float Yaw, Pitch;

    /// <summary>
    /// How far the view is drawn ahead of <see cref="Yaw"/> and <see cref="Pitch"/> this frame, radians (set by the game each
    /// frame): the mouse moved since the last tick, which the next tick applies, and the bike's last turn drawn between ticks.
    /// The look turns every drawn frame, not only on the frames a tick falls in.
    /// </summary>
    public Vector2 ViewLead;
    public float ViewYaw => Yaw + ViewLead.X;
    public float ViewPitch => Mathf.Clamp(Pitch + ViewLead.Y, -1.5f, 1.5f);

    /// <summary>The walk frame the camera uses: it eases after the body's, so hull edges roll the view smoothly.</summary>
    public N.Quaternion ViewFrame = N.Quaternion.Identity;

    /// <summary>The vessel whose seat the survivor sits in, or null.</summary>
    public Vessel Seated { get; private set; }

    /// <summary>What holds the body (its seat, the cryopod it stands in), or null: a free body.</summary>
    public Holder? HeldIn { get; private set; }

    /// <summary>
    /// The sleeper moves to step out of what holds them (PLANNING, 16 Dec): walk input or a jump, the legs' own inputs whoever sets them
    /// (the keys, another sleeper's driver), once the legs have been still since the body was taken, so the stride that carried a body
    /// into a pod never carries it straight out again. The same for every sleeper; a seat is left by its own key (F, <see cref="StandUp"/>).
    /// </summary>
    public bool StepsOut => HeldIn != null && _restedHeld && (Legs.Move != N.Vector2.Zero || Legs.Jump);

    /// <summary>The legs have been still since the body was taken into its hold.</summary>
    bool _restedHeld;

    /// <summary>The hover bike being ridden, or null.</summary>
    public HoverBike OnBike { get; private set; }

    /// <summary>Hold-to-crouch, set every tick by the game while on foot (Ctrl). Swimming, climbing and floating ignore it: there Ctrl goes down.</summary>
    public bool WantCrouch;

    /// <summary>Crouched: the capsule is short and the walk slow. It stays so until there is <see cref="CanStand">room to stand</see>, whatever is wanted.</summary>
    public bool Crouched { get; private set; }

    /// <summary>The capsule's height now, m.</summary>
    public float CapsuleHeight => Crouched ? CrouchHeight : Height;

    /// <summary>How high the eye is above the feet now: it eases between standing and crouched, so the view glides.</summary>
    public float EyeAbove => _eye;

    /// <summary>The structure whose cabin world the survivor is in (inside or on its hull), or null.</summary>
    public Vessel Aboard => Body.Frame == null ? null : Zone.VesselOf(Body.Frame);

    public bool OnOuterHull => Body.Frame != null && Body.OnOuterHull;

    /// <summary>
    /// The structure the survivor is in, and the room of it (sealed or leaking) their chest is in: the one they sit in or ride (no room
    /// out on its hull or in a hollow of it), else the fixed one with a core in one of whose rooms they stand, as nothing rides a base. Null with none.
    /// </summary>
    public Vessel Within(out Room room)
    {
        N.Vector3 chest = Seated?.Seat is N.Vector3 seat ? Seated.Body.WorldPoint(seat) : (WorldFeet + WorldUp()).ToNumerics();
        room = null;
        if ((Seated ?? Aboard) is Vessel v)
        {
            room = v.RoomAt(chest);
            return v;
        }
        foreach (Vessel fixedOne in Zone.Vessels)
            if (!Rides(fixedOne.Body) && fixedOne.Structure.Core != null && (room = fixedOne.RoomAt(chest)) != null) return fixedOne;
        return null;
    }

    /// <summary>Joined or let go of a structure, or passed through its doorway.</summary>
    public event Action<string> Moved;

    /// <summary>
    /// How fast the body would hit the ground, m/s: its speed while it is airborne and coming down
    /// (falling, or flung downward); nothing on its feet, in a seat, or while it rises or hangs
    /// level (lifting off on the jetpack is never a fall). The visor flashes IMPACT once this passes
    /// the safe landing speed, so the warning always comes before a hard landing can hurt.
    /// </summary>
    public float ImpactSpeed => Body.OnFloor || HeldIn != null || -N.Vector3.Dot(Body.InParentVelocity, Body.InParentUp) < 0.5f ? 0f : Body.InParentVelocity.Length();

    /// <summary>
    /// The sleeper's fall: what landing at a speed (m/s) costs, as a share of their health (the physics module's one formula with a
    /// sleeper's own safe speed, over a sleeper's toughness, as <see cref="Suit.Take"/> has it; the mass falls out). Nothing to about
    /// a 12 m drop, a 30 m one about a tenth, 90 m kills. Everyone else who falls lands by it too.
    /// </summary>
    public static float FallShare(PhysicsRules rules, float speed) =>
        Impacts.Damage(Mass, speed, rules.Contacts, BodyKind.Player) / Impacts.Integrity(BodyKind.Player, Mass, rules.Integrity);

    /// <summary>Times the survivor walked off a structure straight onto the ground (tests).</summary>
    public int StepsOff { get; private set; }

    Body _letGoOf;
    float _rejoinBlocked;
    bool _wasOutside;
    float _eye = EyeHeight;
    readonly CollisionShape3D _shape;
    readonly CapsuleShape3D _capsule;
    readonly CapsuleShape3D _standing;

    Survivor(Body body, CharacterBinding binding, CollisionShape3D shape)
    {
        Body = body;
        Binding = binding;
        body.Controller = Legs;
        _shape = shape;
        _capsule = (CapsuleShape3D)shape.Shape;
        // The room to stand: the standing capsule, a hair smaller and off the floor so the floor and walls it already touches don't count.
        _standing = new CapsuleShape3D { Radius = Radius - 0.02f, Height = Height - 0.03f };
    }

    public static Survivor Spawn(SurfaceZone zone, N.Vector3 feet)
    {
        Body body = zone.Physics.Register(new BodySpec
        {
            // Lighter than water with the suit's air: it floats with the eyes well clear of the surface.
            Kind = BodyKind.Player, Label = "Survivor", Mass = Mass, DragArea = StandDragArea, Density = 700f,
            Shape = new StuckShape(Height, Radius), Position = feet,
        });
        // A crouch shortens the capsule, not the person: in water they're reckoned at their full height.
        body.WaterHeight = Height;
        var c = new CharacterBody3D { Name = "Survivor", CollisionLayer = Layers.Player, CollisionMask = Layers.PlayerMask };
        var shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = Radius, Height = Height }, Position = Vector3.Up * (Height / 2f) };
        c.AddChild(shape);
        zone.AddChild(c);
        var survivor = new Survivor(body, zone.Host.Bind(body, new CharacterBinding(c)), shape);
        // Sprinting tops out just under the safe impact speed, so running into a rock never hurts;
        // only airborne speed (falls, flings, the jetpack) can, and the visor warns of that.
        survivor.Legs.SprintSpeed = MathF.Min(survivor.Legs.SprintSpeed, zone.Physics.Rules.Contacts.SafeSpeed - 0.1f);
        survivor.Attach(zone);
        survivor.PlaceOutside(feet);
        return survivor;
    }

    // ---- Every tick, after physics ----------------------------------------------------------

    public void AfterPhysics(float dt)
    {
        PhysicsRules.RidingData rules = Zone.Physics.Rules.Riding;
        _rejoinBlocked -= dt;
        UpdateCrouch(dt);
        Hold();

        if (OnBike != null)
        {
            Body.InParentPosition = (OnBike.Position + new Vector3(0f, HoverBike.EyeAt.Y - EyeHeight, 0f)).ToNumerics();
            Body.InParentVelocity = N.Vector3.Zero;
            Binding.Teleport();
            return;
        }

        if (HeldIn is Holder held)
        {
            if (Legs.Move == N.Vector2.Zero && !Legs.Jump) _restedHeld = true;
            HeldStep = 0f;
            if (_turn is var (y0, y1, u, span))
            {
                float now = MathF.Min(1f, u + dt / span);
                Yaw = y0 + MathX.WrapAngle(y1 - y0) * (now * now * (3f - 2f * now));
                HeldStep = MathF.Abs(MathX.WrapAngle(y1 - y0)) * 6f * now * (1f - now) / span * TurnStride;
                _turn = now >= 1f ? null : (y0, y1, now, span);
            }
            if (_ease is var (from, to, t, leaving))
            {
                float time = EaseTime(from, to), now = MathF.Min(1f, t + dt / time);
                _ease = (from, to, now, leaving);
                HeldStep = MathF.Max(HeldStep, N.Vector3.Distance(from, to) * 6f * now * (1f - now) / time); // (the smoothstep's own speed: the legs keep pace with it)
                if (now >= 1f)
                {
                    _ease = null;
                    if (leaving)
                    {
                        SetDown(to);
                        return;
                    }
                }
            }
            Rest(held);
            return;
        }

        if (Node.GetParent() != Zone.SpaceOf(Body)) MoveNode(); // a rescue took it out of a cabin
        if (Body.Frame == null)
        {
            if (Binding.TouchedHull is Body hull && Rides(hull) && (Binding.TouchedHullUnderfoot || !Body.OnFloor)
                && !(hull == _letGoOf && _rejoinBlocked > 0f) && Zone.VesselOf(hull) is Vessel vessel)
                Join(vessel, Binding.TouchedHullNormal);
        }
        else
        {
            Vessel vessel = Aboard;
            Body.OnOuterHull = !vessel.Interior.Contains(Body.InParentPosition + Body.InParentUp * 0.9f);
            float distance = vessel.DistanceFromHull(Body.InParentPosition, rules.LetGoDistance + 0.5f);
            // Walked out of the door and off its floor, over the ground: back in the zone's world at
            // once (shared riding's step-off).
            // No block right under the middle of its feet (the character controller still calls the
            // floor's edge "floor" while it slides off it), so it isn't standing on the hull.
            bool hullUnder = vessel.DistanceFromHull(Body.InParentPosition - Body.InParentUp * 0.1f, 0.3f) < 0.02f;
            N.Vector3 ground = default;
            bool steppedOff = !hullUnder && Riding.StepsOntoGround(Body, hullUnder, Zone.Physics.Query, Zone.Physics.Rules.Walking.StepHeight * 2f, out ground);
            if (steppedOff || Riding.LetGo(rules, Body, Legs.Jumped, Binding.Touching, distance, dt))
            {
                _letGoOf = vessel.Body;
                _rejoinBlocked = rules.RejoinAfter;
                Leave();
                if (steppedOff)
                {
                    // Onto the ground it stepped over, never into it.
                    ground = Here(ground);
                    if (Body.InParentPosition.Y < ground.Y) Body.InParentPosition = Body.InParentPosition with { Y = ground.Y + 0.02f };
                    Binding.Teleport();
                    StepsOff++;
                }
            }
            else if (Body.OnOuterHull != _wasOutside)
                Moved?.Invoke(Body.OnOuterHull ? $"out on the {vessel.Name}'s hull" : $"inside the {vessel.Name}");
        }
        _wasOutside = Body.Frame != null && Body.OnOuterHull;

        // Mag boots hold you to the face underfoot out on a hull; anywhere without gravity you float.
        Binding.MagBoots = _wasOutside && rules.MagBoots;
        Binding.Floating = !Binding.MagBoots && Zone.Physics.GravityAt(Body).LengthSquared() < 1e-6f;
        Legs.Floating = Binding.Floating;
        Legs.Yaw = Yaw;
        Legs.Pitch = Pitch;
        ViewFrame = N.Quaternion.Normalize(N.Quaternion.Slerp(ViewFrame, Body.InParentRotation, 1f - MathF.Exp(-rules.ViewEase * dt)));
    }

    // ---- Crouching ----------------------------------------------------------------------------

    /// <summary>
    /// Holding crouch shortens the capsule at once and lowers the eye smoothly. Letting go stands up
    /// only where the standing capsule fits; under a low ceiling it stays crouched until it does. In
    /// a seat or on a bike, or swimming, climbing or floating (where Ctrl is down), it stands.
    /// </summary>
    void UpdateCrouch(float dt)
    {
        bool carried = OnBike != null || HeldIn != null;
        bool want = !carried && WantCrouch && !Legs.Swimming && !Legs.Floating && Legs.Climb == ClimbMode.None;
        if (carried) SetCrouched(false); // nothing collides while it is carried, so there is nothing to make room for
        else if (want) SetCrouched(true);
        else if (Crouched && CanStand()) SetCrouched(false);
        Legs.Crouch = Crouched;
        float eye = Crouched ? CrouchEyeHeight : EyeHeight;
        _eye = carried ? eye : Mathf.Lerp(_eye, eye, 1f - MathF.Exp(-12f * dt));
        // Seen from outside, the figure squats with it (Game.PoseFigure).
    }

    void SetCrouched(bool crouched)
    {
        if (Crouched == crouched) return;
        Crouched = crouched;
        float height = crouched ? CrouchHeight : Height;
        _capsule.Height = height;
        _shape.Position = Vector3.Up * (height / 2f);
        Body.Shape = new StuckShape(height, Radius);
        Body.DragArea = crouched ? CrouchDragArea : StandDragArea; // braced low, the wind has half as much of you
    }

    /// <summary>Whether the standing capsule would fit where the survivor is: nothing solid overhead or alongside.</summary>
    public bool CanStand()
    {
        if (!Crouched) return true;
        var at = Node.GlobalTransform * new Transform3D(Basis.Identity, Vector3.Up * (0.03f + (Height - 0.03f) / 2f));
        return !WorldQuery.Of(Node).Touches(_standing, at, Mask.Of(Node), Node.GetRid());
    }

    // ---- Changing frames ----------------------------------------------------------------------

    /// <summary>Into a structure's cabin world: world position, velocity and orientation are kept.</summary>
    public void Join(Vessel vessel, N.Vector3? worldNormal = null)
    {
        N.Quaternion view = WorldView();
        Riding.EnterCabin(Body, vessel.Body);
        ViewFrame = N.Quaternion.Normalize(N.Quaternion.Conjugate(Body.Frame.WorldRotation) * view);
        MoveNode();
        Body.OnOuterHull = !vessel.Interior.Contains(Body.InParentPosition + Body.InParentUp * 0.9f);
        if (Body.OnOuterHull && Zone.Physics.Rules.Riding.MagBoots && worldNormal is N.Vector3 n)
            Riding.SetUp(Body, Riding.DirectionToLocal(vessel.Body, n));
        _wasOutside = Body.OnOuterHull;
        Binding.MagBoots = _wasOutside && Zone.Physics.Rules.Riding.MagBoots;
        Binding.Teleport();
        Moved?.Invoke(Body.OnOuterHull ? $"on the {vessel.Name}'s hull" : $"aboard the {vessel.Name}");
    }

    /// <summary>Lets go of the structure: into the space it is in (the zone's world, or the cabin of what holds it) with its velocity there plus your own.</summary>
    public void Leave()
    {
        Vessel vessel = Aboard;
        N.Quaternion view = WorldView();
        Riding.LeaveCabin(Body);
        ViewFrame = Body.Frame == null ? view : N.Quaternion.Normalize(N.Quaternion.Conjugate(Body.Frame.WorldRotation) * view);
        MoveNode();
        _wasOutside = false;
        Binding.MagBoots = false;
        Binding.Teleport();
        Moved?.Invoke($"off the {vessel?.Name}");
    }

    /// <summary>Lets go of every structure it is in, the innermost first: into the zone's world.</summary>
    public void LeaveAll()
    {
        while (Body.Frame != null) Leave();
    }

    /// <summary>The node in the space its body is in, on that space's layers.</summary>
    void MoveNode()
    {
        Node space = Zone.SpaceOf(Body);
        if (Node.GetParent() != space) Node.Reparent(space, false);
        bool inCabin = Body.Frame != null;
        Node.CollisionLayer = inCabin ? Layers.Interior : Layers.Player;
        Node.CollisionMask = inCabin ? Layers.CabinMask : Layers.PlayerMask;
    }

    /// <summary>A place in the world, in the space the body is in.</summary>
    N.Vector3 Here(N.Vector3 world) => Body.Frame == null ? world : Body.Frame.FromWorld(world);

    N.Quaternion WorldView() => Body.Frame == null ? ViewFrame : N.Quaternion.Normalize(Body.Frame.WorldRotation * ViewFrame);

    /// <summary>The frame the view's yaw and pitch turn in, in the world (the eased walk frame, and the ship's turn aboard).</summary>
    public N.Quaternion WorldViewFrame => Seated is Vessel seat ? seat.Body.WorldRotation : WorldView();

    /// <summary>
    /// Sits in a command chair (<paramref name="chair"/>, else the one in use): the body stops simulating and the controls fly the
    /// vessel. The one way into a chair, and its one claim check: only a structure whose core is the Sleepers' (no wreck: it has
    /// no core) is sat in; false, and nothing changes, on any other.
    /// </summary>
    public bool Sit(Vessel vessel, GalHack.Structures.Int3? chair = null)
    {
        if (!vessel.IsPlayers) return false;
        if (chair is GalHack.Structures.Int3 c) vessel.TakeChair(c);
        if (vessel.Seat == null) return false;
        if (Aboard != vessel) PlaceAboard(vessel, vessel.Seat.Value);
        Seated = vessel;
        vessel.SeatLost += StandUp;
        if (vessel.Chair == null) vessel.TakeChair(FirstChair(vessel));
        HoldIn(new Holder(vessel, vessel.ChairBasis.Y.ToNumerics(), vessel.Seat.Value + N.Vector3.UnitY * 0.05f));
        vessel.Roles.Sat(Vessel.Player, vessel.Chair.Value);
        Yaw = 0f;
        Pitch = -0.08f;
        if (vessel.Flight != null) vessel.Flight.Input = ShipHandling.Handling.PilotInput.LetGo;
        return true;
    }

    /// <summary>Gets on a hover bike: the body sleeps and the bike carries it (the camera rides the bike's seat).</summary>
    public bool Mount(HoverBike bike)
    {
        if (OnBike != null || HeldIn != null || Body.Frame != null) return false;
        if (bike.Toppled) bike.SetUpright(); // the rider sets it back on its plates first
        OnBike = bike;
        bike.Ridden = true;
        Body.Asleep = true;
        Node.CollisionLayer = 0;
        Node.CollisionMask = 0;
        Yaw = bike.Yaw;
        Pitch = -0.05f;
        return true;
    }

    /// <summary>Gets off beside the bike, on its right, on its own height of ground.</summary>
    public void Dismount()
    {
        HoverBike bike = OnBike;
        if (bike == null) return;
        OnBike = null;
        bike.Ridden = false;
        bike.Throttle = bike.Steer = 0f;
        bike.Aim = float.NaN;
        bike.Boost = bike.Hop = false;
        Node.CollisionLayer = Layers.Player;
        Node.CollisionMask = Layers.PlayerMask;
        Vector3 beside = bike.Position + bike.Right * 1.3f;
        float ground = Zone.Bikes.SurfaceAt(beside.X, beside.Z, bike.Position.Y + 3f, out _);
        PlaceOutside(new N.Vector3(beside.X, ground + 0.15f, beside.Z));
    }

    static GalHack.Structures.Int3 FirstChair(Vessel vessel) => System.Linq.Enumerable.First(vessel.Chairs);

    /// <summary>Gets up from the seat, set down a step behind it (<see cref="SetDown"/>): from their next step their up is their gravity's (CharacterBinding.Move).</summary>
    public void StandUp()
    {
        Vessel vessel = Seated;
        if (vessel == null) return;
        Seated = null;
        vessel.SeatLost -= StandUp;
        vessel.Roles.Stood(Vessel.Player);
        if (vessel.Flight != null) vessel.Flight.Input = ShipHandling.Handling.PilotInput.LetGo; // every key let go; from here it flies by its mode and who is aboard (Vessel.LeftAlone)
        SetDown(vessel.Seat.Value + StandOffset(vessel));
    }

    /// <summary>Where getting up from a seat puts you: straight behind the chair however it is turned, or at its side only if that is walled; where the chair was, on its floor, once it is gone.</summary>
    static N.Vector3 StandOffset(Vessel vessel)
    {
        N.Vector3 feet = vessel.Seat.Value - N.Vector3.UnitY * vessel.SeatDrop;
        if (vessel.ChairGone && Vessel.CanStandAt(vessel.Structure, feet)) return N.Vector3.UnitY * (0.05f - vessel.SeatDrop);
        foreach (N.Vector3 o in vessel.StandSpots)
            if (Vessel.CanStandAt(vessel.Structure, feet + o)) return o;
        return vessel.StandSpots.Length > 0 ? vessel.StandSpots[0] : new N.Vector3(0f, 0.05f, 1f);
    }

    /// <summary>A structure a body on it rides (joins its cabin world): one that moves. A base never moves, so there is nothing to ride: it is walked on in the zone's world.</summary>
    static bool Rides(Body hull) => hull.Motion != Motion.Fixed;

    /// <summary>
    /// Stands the survivor in what holds them (a cryopod), at rest where it holds them and held there (<see cref="HoldIn"/>): on its
    /// structure as anyone stands on it, aboard it, in its cabin world (<see cref="PlaceAboard"/>), if it is one a body rides
    /// (<see cref="Rides"/>), else in the zone's world (<see cref="PlaceOutside"/>).
    /// </summary>
    public void StandIn(Holder holder)
    {
        // (owner, 18 Dec: "the lurch when going into and out of cryo booths needs to smooth out into a lerp"): a body that steps in
        // eases from where it stands to its place; one put there from elsewhere (a respawn) is put there.
        N.Vector3? from = Body.Frame == null || Body.Frame == holder.Vessel.Body ? (Body.Frame == null ? holder.Vessel.Body.FromWorld(Body.InParentPosition) : Body.InParentPosition) : null;
        if (from is { } f && N.Vector3.Distance(f, holder.At) > 1.5f) from = null;
        N.Vector3 start = from ?? holder.At;
        if (Rides(holder.Vessel.Body)) PlaceAboard(holder.Vessel, start);
        else PlaceOutside(holder.Vessel.Body.WorldPoint(start));
        _ease = from is { } go ? (go, holder.At, 0f, false) : null;
        _turn = null;
        HoldIn(holder);
        if (from is { } went) TurnAbout(holder, went, holder.At);
    }

    /// <summary>
    /// The held body eases out of its holder to a spot in its holder's frame (a cryopod's front, <see cref="Slice.Start.CryoPod.Outside"/>),
    /// along the way its holder found clear, and is set down there (<see cref="SetDown"/>); held, it collides with nothing on the way.
    /// </summary>
    public void EaseOut(N.Vector3 at)
    {
        if (HeldIn is not Holder h) return;
        _ease = (h.At, at, 0f, true);
        _turn = null;
    }

    /// <summary>
    /// Stepping in, the body turns about as it goes to face the way it came in, out of its holder, there facing out as it arrives (owner,
    /// 18 Dec: "The sleeper needs to animate properly when entering and leaving"; "while walking them into the pod, have them turn to face
    /// outwards"), eased as its steps are, over the steps' time or a turn's own if that is longer; its view turns with it, free again once it has.
    /// </summary>
    void TurnAbout(Holder h, N.Vector3 from, N.Vector3 to)
    {
        N.Vector3 up = N.Vector3.Transform(N.Vector3.UnitY, ViewFrame), back = In(h, from) - In(h, to);
        back -= up * N.Vector3.Dot(back, up);
        if (back.LengthSquared() < 0.0025f) return;
        N.Vector3 d = N.Vector3.Transform(back, N.Quaternion.Conjugate(ViewFrame));
        float yaw = MathF.Atan2(-d.X, -d.Z);
        if (MathF.Abs(MathX.WrapAngle(yaw - Yaw)) > 0.05f) _turn = (Yaw, yaw, 0f, MathF.Max(EaseTime(from, to), TurnTime(Yaw, yaw)));
    }

    /// <summary>How long turning about takes, s: a half turn 0.75 s, the same for every body.</summary>
    static float TurnTime(float from, float to) => 0.25f + 0.5f * MathF.Abs(MathX.WrapAngle(to - from)) / MathF.PI;

    /// <summary>Metres a foot steps for each radian the body turns about where it stands (its feet a stride's half apart).</summary>
    const float TurnStride = 0.3f;

    /// <summary>A held body turning about as it steps in, its view's yaw from, to, how far along (0 to 1) and over how long, s.</summary>
    (float From, float To, float T, float Span)? _turn;

    /// <summary>How fast a held body's feet step this tick, m/s: easing in or out, or turning about; still, none. Its figure walks at it.</summary>
    public float HeldStep { get; private set; }

    /// <summary>Stepping out of its holder, eased to where it is set down (<see cref="EaseOut"/>).</summary>
    public bool Leaving => _ease is { Out: true };

    /// <summary>Easing into its holder's place or out of it: not yet still.</summary>
    public bool Easing => _ease != null || _turn != null;

    /// <summary>A held body easing into its holder's place or out to where it is set down, in its holder's frame: from, to, how far along (0 to 1), and which.</summary>
    (N.Vector3 From, N.Vector3 To, float T, bool Out)? _ease;

    /// <summary>
    /// How long a body takes to ease into a cryopod or out of it, s: at its quickest (midway) 2 m/s, a slow step, and never under 0.4 s;
    /// the same for every body.
    /// </summary>
    static float EaseTime(N.Vector3 from, N.Vector3 to) => MathF.Max(0.4f, 1.5f * N.Vector3.Distance(from, to) / EasePeak);

    /// <summary>A body easing into or out of a cryopod moves at most this fast, m/s (smoothstep: half again its average).</summary>
    const float EasePeak = 2f;

    /// <summary>
    /// The one hold, a seat's and a cryopod's (PLANNING, 16 Dec): held, the body rests where its holder holds it, still (asleep, colliding
    /// with nothing, put back there every tick), and takes its holder's up (in the body's own world, <see cref="CharacterBinding.HeldUp"/>),
    /// leaning with it at any tilt its structure stands at; its weight is the holder's, so nothing slides it out. Null lets go where it is
    /// (<see cref="SetDown"/> sets it down somewhere), and from its next step its up is its gravity's, as any free body's
    /// (CharacterBinding.Move). The seat holds from <see cref="Sit"/> to <see cref="StandUp"/>; the game holds a body in a cryopod from
    /// stepping into its stand till its sleeper <see cref="StepsOut"/>.
    /// </summary>
    public void HoldIn(Holder? holder)
    {
        Holder? was = HeldIn;
        HeldIn = holder;
        if (holder is not Holder h)
        {
            _ease = null;
            _turn = null;
            HeldStep = 0f;
            Binding.HeldUp = null;
            if (was == null) return;
            Body.Asleep = false;
            MoveNode(); // colliding again, in its world
            return;
        }
        if (was != holder) _restedHeld = false;
        Node.CollisionLayer = 0;
        Node.CollisionMask = 0;
        N.Vector3 up = N.Vector3.Normalize(Riding.DirectionToWorld(h.Vessel.Body, h.Up));
        if (Body.Frame != null) up = Riding.DirectionToLocal(Body.Frame, up);
        Binding.HeldUp = up;
        if (N.Vector3.Dot(up, Body.InParentUp) < 0.99999f) Riding.SetUp(Body, up);
        Rest(h);
    }

    /// <summary>The held body at rest where its holder holds it, this tick.</summary>
    void Rest(Holder h)
    {
        N.Vector3 at = h.At;
        if (_ease is var (from, to, t, _)) at = N.Vector3.Lerp(from, to, t * t * (3f - 2f * t)); // (eased in and out: it never jumps)
        Body.InParentPosition = In(h, at);
        Body.InParentVelocity = N.Vector3.Zero;
        Body.Asleep = true;
        Binding.Teleport();
    }

    /// <summary>A point in a holder's structure's frame, in the body's world (its cabin world aboard, else the zone's).</summary>
    N.Vector3 In(Holder h, N.Vector3 at) => Body.Frame == h.Vessel.Body ? at : Here(h.Vessel.Body.WorldPoint(at));

    /// <summary>Lets go of whatever holds the body: a seat stands its sitter up (<see cref="StandUp"/>), a cryopod sets its body down where it held it.</summary>
    public void LetGo()
    {
        if (Seated != null) StandUp();
        else if (HeldIn is Holder h) SetDown(h.At);
    }

    /// <summary>
    /// Lets go of the held body, set down at rest at a spot in its holder's frame: a step behind a seat (<see cref="StandUp"/>), out of a
    /// cryopod's front as its sleeper steps out (<see cref="Slice.Start.CryoPod.Outside"/>). From its next step its up is its gravity's.
    /// </summary>
    public void SetDown(N.Vector3 at)
    {
        if (HeldIn is not Holder h) return;
        HoldIn(null);
        Body.InParentPosition = In(h, at);
        Body.InParentVelocity = N.Vector3.Zero;
        Binding.Teleport();
    }

    /// <summary>
    /// Puts the survivor in a structure's cabin world at a structure-local spot, at rest relative to it. A set-down still waiting on the
    /// ground (<see cref="HeldAt"/>, a spot in the zone's world) ends: this is where they are now.
    /// </summary>
    public void PlaceAboard(Vessel vessel, N.Vector3 local)
    {
        if (Seated != null) StandUp();
        HoldIn(null);
        HeldAt = null;
        if (Aboard != vessel)
        {
            LeaveAll();
            Body.InParentPosition = vessel.Body.WorldPoint(local);
            Body.InParentVelocity = vessel.Body.WorldPointVelocity(Body.InParentPosition);
            Join(vessel);
        }
        Body.InParentPosition = local;
        Body.InParentVelocity = N.Vector3.Zero;
        Body.InParentRotation = N.Quaternion.Identity;
        Body.InParentUp = N.Vector3.UnitY;
        ViewFrame = Body.InParentRotation;
        Body.OnOuterHull = !vessel.Interior.Contains(local + Body.InParentUp * 0.9f);
        _wasOutside = Body.OnOuterHull;
        Binding.MagBoots = _wasOutside && Zone.Physics.Rules.Riding.MagBoots;
        Binding.Teleport();
    }

    /// <summary>
    /// A blow throws the survivor (m/s, zone frame), on foot only: off their feet, so the legs don't
    /// simply stand against it, and down again where it carries them.
    /// </summary>
    public void Knock(Vector3 push)
    {
        if (HeldIn != null || OnBike != null || push.LengthSquared() < 1e-4f) return;
        float lift = Math.Clamp(push.Length() * 0.35f, 1.5f, 4f);
        N.Vector3 kick = (push + Vector3.Up * MathF.Max(0f, lift - push.Y)).ToNumerics();
        Body.InParentVelocity += Body.Frame == null ? kick : Riding.DirectionToLocal(Body.Frame, kick);
        Body.OnFloor = false;
    }

    /// <summary>
    /// Sets the survivor down in the zone's world, upright, at rest: every set-down by position goes this way (the start, a
    /// respawn, getting off a bike, tests, screenshots). They are held there (<see cref="HeldAt"/>) till the ground's collision
    /// round the spot is built, so nothing set down falls through ground not yet built. <paramref name="glide"/>: drawn moving
    /// there from where they were, not jumping (a test carrying them along a route a tick at a time).
    /// </summary>
    public void PlaceOutside(N.Vector3 feet, bool glide = false)
    {
        if (Seated != null) StandUp();
        HoldIn(null);
        if (OnBike != null) Dismount();
        LeaveAll();
        Body.InParentPosition = feet;
        Body.InParentVelocity = N.Vector3.Zero;
        Body.InParentRotation = N.Quaternion.Identity;
        Body.InParentUp = N.Vector3.UnitY;
        ViewFrame = N.Quaternion.Identity;
        Body.OnFloor = false;
        _letGoOf = null;
        if (glide) Binding.Glide();
        else Binding.Teleport();
        HeldAt = feet;
        Hold();
    }

    /// <summary>Where the survivor was set down and is held still, till the ground's collision round it is built; null once let go.</summary>
    public N.Vector3? HeldAt { get; private set; }

    /// <summary>The hold of a set-down, every tick: let go once the ground round the spot collides, else kept still there (put back if anything moved it).</summary>
    void Hold()
    {
        if (HeldAt is not N.Vector3 at) return;
        if (Zone.Streamer == null || Zone.Streamer.ReadyAround(at.ToGodot(), 1, needCollision: true))
        {
            HeldAt = null;
            Body.Asleep = HeldIn != null || OnBike != null;
            return;
        }
        if (N.Vector3.DistanceSquared(Body.InParentPosition, at) > 1e-4f)
        {
            Body.InParentPosition = at;
            Binding.Teleport();
        }
        Body.InParentVelocity = N.Vector3.Zero;
        Body.Asleep = true;
    }

    // ---- View ---------------------------------------------------------------------------------

    /// <summary>The eye, from interpolated transforms, standing on the eased view frame.</summary>
    public Transform3D Eye()
    {
        var look = new Basis(Vector3.Up, ViewYaw) * new Basis(Vector3.Right, ViewPitch);
        if (Seated is Vessel seat)
            return seat.DrawTransform * new Transform3D(seat.ChairBasis * look, seat.Eye.ToGodot());
        Vector3 feet = Node.GetGlobalTransformInterpolated().Origin;
        if (OnBike != null)
            return new Transform3D(look, OnBike.Node.GetGlobalTransformInterpolated() * HoverBike.EyeAt);
        Basis frame = ViewFrame.ToBasis();
        var local = new Transform3D(frame * look, feet + frame.Y * _eye);
        Vessel aboard = Aboard;
        return aboard == null ? local : aboard.DrawTransform * local;
    }

    /// <summary>Feet in the zone's world.</summary>
    public Vector3 WorldFeet => Body.WorldPosition.ToGodot();

    /// <summary>The look direction in the world (not interpolated: for aiming).</summary>
    public Vector3 WorldLook()
    {
        N.Quaternion look = MathX.ThenLocal(MathX.ThenLocal(WorldView(), MathX.Yaw(Yaw)), MathX.AxisAngle(N.Vector3.UnitX, Pitch));
        if (Seated is Vessel seat) look = MathX.ThenLocal(MathX.ThenLocal(MathX.ThenLocal(seat.Body.WorldRotation, seat.ChairBasis.ToNumerics()), MathX.Yaw(Yaw)), MathX.AxisAngle(N.Vector3.UnitX, Pitch));
        return MathX.Forward(look).ToGodot();
    }

    /// <summary>The body's up in the world.</summary>
    public Vector3 WorldUp() => Body.WorldUp.ToGodot();

    /// <summary>The eye in the world (not interpolated: for aiming).</summary>
    public Vector3 WorldEye()
    {
        if (Seated is Vessel seat) return seat.Body.WorldPoint(seat.Eye).ToGodot();
        return (Body.WorldPosition + Body.WorldUp * _eye).ToGodot();
    }
}
