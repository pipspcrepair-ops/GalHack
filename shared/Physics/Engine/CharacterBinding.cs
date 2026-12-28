using System.Collections.Generic;
using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// A walking body (players, creatures) on a CharacterBody3D, in whatever world it is in: the
/// zone's, or a structure's cabin world while it rides that structure (see <see cref="Riding"/>).
/// Its capsule and the controller's up follow the body's <see cref="Body.InParentUp"/>. Landing and
/// slamming into things are impacts like any other. Engine platform velocity is off: a rider is
/// never carried by the engine, only by living in its structure's frame.
///
/// Anything up to a step tall (<see cref="PhysicsRules.WalkingData.StepHeight"/>) is stepped up
/// onto, and a ledge up to a step deep is stepped down without leaving the floor, whichever way
/// up is: on terrain, a cabin floor or an outer hull.
///
/// In mag boots (<see cref="MagBoots"/>) the up follows the face underfoot, and two probes carry
/// the body round the hull: an outside edge (walked off a face: look a little below it and back
/// for the next face) and, if switched on, an inside corner (walked into a wall taller than a step:
/// climb onto it). Both turn the body, its velocity and its walk frame by the same smallest
/// rotation, so walking forward stays forward; the camera eases its roll separately.
/// </summary>
public sealed class CharacterBinding : BodyBinding
{
    public readonly CharacterBody3D Character;

    /// <summary>The game sets this while the body is out on a structure's hull and boots are on.</summary>
    public bool MagBoots;

    /// <summary>
    /// The game sets this while something holds the body as a seat holds its sitter (a seat, a cryopod): the holder's up, in the
    /// body's world. While it is set the body's up is the holder's and it leans with it, whatever its gravity; null, the rule below.
    /// </summary>
    public N.Vector3? HeldUp;

    /// <summary>How many times the boots have carried the body round an outside edge / onto a wall. For tests and the HUD.</summary>
    public int EdgesCrossed { get; private set; }
    public int WallsClimbed { get; private set; }

    /// <summary>How many times the body has stepped up onto something a step tall. For tests.</summary>
    public int StepsTaken { get; private set; }

    List<N.Vector3> _touched = new(), _touching = new();

    // What it is and what it meets in the zone's world, as its node was made.
    readonly uint _layer, _mask;
    bool _carried;

    /// <summary>The game sets this while something carries the body (a seat, a cryopod, a bike): it meets nothing, and nothing meets it.</summary>
    public bool Carried
    {
        get => _carried;
        set
        {
            _carried = value;
            Collide();
        }
    }

    /// <summary>On the layers of the space it is in: in a cabin it meets that structure and the twins of what is outside, besides all it meets anywhere.</summary>
    void Collide()
    {
        bool cabin = Body.Frame != null;
        Character.CollisionLayer = _carried ? 0u : cabin ? Layers.Interior : _layer;
        Character.CollisionMask = _carried ? 0u : cabin ? _mask | Layers.CabinMask : _mask;
    }

    internal override void Cross(Node space)
    {
        Collide();
        base.Cross(space);
    }

    public CharacterBinding(CharacterBody3D character)
    {
        Character = character;
        (_layer, _mask) = (character.CollisionLayer, character.CollisionMask);
        character.MotionMode = CharacterBody3D.MotionModeEnum.Grounded;
        character.PlatformFloorLayers = 0;
        character.PlatformWallLayers = 0;
        character.PlatformOnLeave = CharacterBody3D.PlatformOnLeaveEnum.DoNothing;
        character.FloorMaxAngle = Mathf.DegToRad(50f);
    }

    public override Node3D Node => Character;
    public override CollisionObject3D Collider => Character;
    public override int MoveOrder => 2;

    /// <summary>Floating in zero-g: no floor, no snapping.</summary>
    public bool Floating
    {
        get => Character.MotionMode == CharacterBody3D.MotionModeEnum.Floating;
        set => Character.MotionMode = value ? CharacterBody3D.MotionModeEnum.Floating : CharacterBody3D.MotionModeEnum.Grounded;
    }

    float Radius => Character.GetChildCount() > 0 && Character.GetChild(0) is CollisionShape3D { Shape: CapsuleShape3D c } ? c.Radius : 0.35f;

    public override void Move(PhysicsHost host, float dt)
    {
        Body b = Body;
        if (b.Asleep) return;

        // Up: the holder's while something holds the body (HeldUp); else gravity's, unless mag boots hold the body to the face
        // underfoot (kept by the probes). Weightless it is the decks' of the structure it is in, or has touched, so a door in a tilted hull fits.
        N.Vector3? righted = null;
        bool pulled = false;
        if (HeldUp is N.Vector3 held)
        {
            if (N.Vector3.Dot(held, b.InParentUp) < 0.99999f) Riding.SetUp(b, held);
        }
        else if (!MagBoots)
        {
            N.Vector3 g = host.World.GravityAt(b);
            pulled = g.LengthSquared() > 1e-6f;
            if (pulled || b.Frame != null || _met?.In != b.In) _met = null;
            N.Vector3 way = pulled ? -N.Vector3.Normalize(g) : b.Frame != null ? N.Vector3.UnitY : _met != null ? MathX.Up(_met.WorldRotation) : b.InParentUp;
            if (N.Vector3.Dot(way, b.InParentUp) < 0.99999f)
            {
                // On its feet a body turns about them, at once; off them it rights itself (below, once all it could meet is there).
                if (pulled && (_carried || b.OnFloor || b.Support == Support.On)) Riding.SetUp(b, way);
                else righted = way;
            }
            else _met = null;
        }
        Align();

        bool wasOnFloor = b.OnFloor;
        if (MagBoots && wasOnFloor && b.Controller is not WalkController { Jumped: true })
        {
            // In mag boots a body on a face stays on it. As its up follows a curving face its
            // velocity picks up a little lift, which would stop the controller snapping to the
            // face beyond; a real push off (a bump, a blast) is far more and is kept.
            float lift = N.Vector3.Dot(b.InParentVelocity, b.InParentUp);
            if (lift > 0f && lift < 0.5f) b.InParentVelocity -= b.InParentUp * lift;
        }
        Vector3 before = b.InParentVelocity.ToGodot();
        float step = host.World.Rules.Walking.StepHeight;
        // What stands outside is met in here: all it could reach this tick, a step up, down or on from its way.
        if (b.Frame != null && !_carried) host.Twins.Around(b, Mask.Of(Character), step + 0.05f + b.InParentVelocity.Length() * dt);
        Character.FloorSnapLength = step + 0.05f; // steps down a ledge up to a step deep without leaving the floor
        if (righted is N.Vector3 right) Right(right, host.World.Rules.Riding.Righting * System.MathF.PI / 180f * dt, pulled);
        Character.Velocity = before;
        Character.MoveAndSlide();
        b.InParentPosition = Character.GlobalPosition.ToNumerics();
        b.InParentVelocity = Character.Velocity.ToNumerics();
        b.OnFloor = Character.IsOnFloor();
        N.Vector3 up = b.InParentUp;
        bool jumped = b.Controller is WalkController { Jumped: true };
        bool stepped = (wasOnFloor || b.OnFloor) && !Floating && !jumped && StepUp(step, before.ToNumerics(), dt);
        // Walked off a ledge no deeper than a step (a stair's tread): down onto what is under it, never off its feet.
        if (!stepped && wasOnFloor && !b.OnFloor && !Floating && !MagBoots && !jumped && Steps.Down(Character, up.ToGodot(), before, step, Radius))
        {
            b.InParentPosition = Character.GlobalPosition.ToNumerics();
            b.InParentVelocity = Character.Velocity.ToNumerics();
            b.OnFloor = true;
        }

        // The hardest thing it ran into this move: landing, or being thrown into a wall. A new
        // contact counts its full closing speed. A surface it was already touching last move
        // counts only as far as this move really stopped it: the character controller can leave
        // a velocity pressing into a steep slope tick after tick, and that is leaning, not hitting.
        N.Vector3 change = Character.Velocity.ToNumerics() - before.ToNumerics();
        float hardest = 0f;
        Contact strongest = default;
        _touching.Clear();
        int count = Character.GetSlideCollisionCount();
        for (int i = 0; i < count; i++)
        {
            KinematicCollision3D hit = Character.GetSlideCollision(i);
            GodotObject collider = hit.GetCollider();
            Body other = host.BodyOf(collider);
            N.Vector3 n = hit.GetNormal().ToNumerics(), point = hit.GetPosition().ToNumerics();
            _touching.Add(n);
            if (Floating && !pulled && b.Frame == null && host.HolderOf(collider, out bool loose) is Body met && !loose) _met = met;
            if (stepped && Steps.Blocks(Character, n.ToGodot(), up.ToGodot())) continue; // the step's riser or edge: stepped up, not hit
            float closing = -N.Vector3.Dot(before.ToNumerics() - PhysicsWorld.Going(other ?? host.HolderOf(collider, out _), b, point), n);
            if (WasTouching(n)) closing = System.MathF.Min(closing, N.Vector3.Dot(change, n));
            if (closing <= hardest) continue;
            hardest = closing;
            strongest = new Contact(point, n, other, other != null ? Surface.Body : GodotQuery.SurfaceOf(collider));
        }
        (_touched, _touching) = (_touching, _touched);
        if (hardest > host.World.Rules.Contacts.EventSpeed && (!wasOnFloor || N.Vector3.Dot(strongest.Normal, up) < 0.7f))
            host.World.ResolveImpact(b, strongest.Other, strongest.Point, strongest.Normal, hardest, strongest.Surface);

        if (MagBoots) Boots(host, before.ToNumerics(), dt, stepped);
        Feel(host);
    }

    /// <summary>The structure it touched last, weightless with nothing holding it: it rights itself with the decks of that, till it is.</summary>
    Body _met;

    // ---- What bears it up ----------------------------------------------------------------------

    /// <summary>What it stands on is no further under the middle of its feet than this, m: over a slope, or a step's edge.</summary>
    const float Standing = 0.25f;

    /// <summary>
    /// What bears the body up now that it has moved (<see cref="Body.Support"/>), for the one test of whose it is. On its feet, what is under their middle, or, over
    /// an edge, what they touch. A ladder it hangs on bears it up like a floor, and so does the face of a structure whose own gravity presses it there, weightless.
    /// In the air it is over what it is in already while that is the first thing under it, no more than a hop down.
    /// </summary>
    void Feel(PhysicsHost host)
    {
        Body b = Body, stood = b.Support == Support.On ? b.StandsOn : b.Frame;
        bool On(Body what)
        {
            (b.Support, b.StandsOn) = (Support.On, what);
            return true;
        }
        if (b.OnFloor && On(Under(host, Standing, out Body floor) || Touched(host, out floor) ? floor : stood)) return;
        if (b.Controller is WalkController { OnLadder: true } climber && On(climber.LadderOf)) return;
        if (Floating && Pressed(host, out Body face) && On(face)) return;
        b.Support = !Floating && Under(host, Hop(host), out Body below) && below == b.Frame ? Support.Over : Support.None;
        b.StandsOn = null;
    }

    /// <summary>The first thing under the feet that could hold them up, within reach (m): whose it is. What is loose is looked through, down to what holds it.</summary>
    bool Under(PhysicsHost host, float reach, out Body holder)
    {
        holder = null;
        if (!Character.IsInsideTree()) return false;
        WorldQuery world = WorldQuery.Of(Character);
        Mask mask = Mask.Of(Character);
        Vector3 down = -Body.InParentUp.ToGodot(), from = Character.GlobalPosition - down * 0.3f, to = Character.GlobalPosition + down * reach;
        for (int i = 0; i < 8; i++)
        {
            if (!world.Ray(from, to, mask, out QueryHit hit, Character.GetRid())) return i > 0;
            holder = host.HolderOf(hit.Collider, out bool loose);
            if (!loose) return true;
            (from, to) = (hit.Point + down * 0.02f, hit.Point + down * 4f);
        }
        return true;
    }

    /// <summary>Whose the floor is that the feet touched in this move, with none under their middle: what holds the body now, if it is any of it.</summary>
    bool Touched(PhysicsHost host, out Body holder)
    {
        holder = null;
        bool any = false;
        for (int i = 0; i < Character.GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D hit = Character.GetSlideCollision(i);
            if (hit.GetNormal().Dot(Character.UpDirection) < 0.64f) continue; // (as steep as a floor can be: FloorMaxAngle)
            Body of = host.HolderOf(hit.GetCollider(), out _);
            if (!any || of == Body.Frame) holder = of;
            any = true;
        }
        return any;
    }

    /// <summary>The structure whose own gravity presses the body onto the face it touches.</summary>
    bool Pressed(PhysicsHost host, out Body holder)
    {
        for (int i = 0; i < Character.GetSlideCollisionCount(); i++)
        {
            KinematicCollision3D hit = Character.GetSlideCollision(i);
            holder = host.HolderOf(hit.GetCollider(), out bool loose);
            if (!loose && holder != null && host.World.Rules.Riding.MagBoots)
            {
                Riding.SetUp(Body, hit.GetNormal().ToNumerics()); // (boots hold it by any face of a hull, and that face is its floor)
                return true;
            }
            if (loose || holder?.Core is not { On: true } core) continue;
            N.Vector3 down = Riding.DirectionToLocal(Body.Frame, Riding.DirectionToWorld(holder, core.Local));
            if (N.Vector3.Dot(hit.GetNormal().ToNumerics(), N.Vector3.Normalize(down)) < -0.64f) return true;
        }
        holder = null;
        return false;
    }

    /// <summary>How high over what holds it a body is still over it, m (<see cref="PhysicsRules.RidingData.Hop"/>).</summary>
    float Hop(PhysicsHost host)
    {
        PhysicsRules.RidingData rules = host.World.Rules.Riding;
        float g = host.World.GravityAt(Body).Length(), jump = Body.Controller is WalkController legs ? legs.JumpSpeed : 0f;
        return System.Math.Clamp(jump * jump / (2f * System.MathF.Max(g, 0.01f)) * 1.05f + 0.15f, rules.Hop, rules.HopMost);
    }

    /// <summary>
    /// Walked into something no taller than a step: up by the step height (or the headroom there
    /// is), on by this move's walk, and down onto it, if all three are clear and it lands on a
    /// floor. Anything taller stays a wall (in mag boots, one the boots may climb). The same on
    /// terrain, a cabin floor or an outer hull, whichever way up is.
    /// </summary>
    bool StepUp(float height, N.Vector3 wanted, float dt)
    {
        Body b = Body;
        if (!Steps.Up(Character, b.InParentUp.ToGodot(), wanted.ToGodot(), height, Radius, dt)) return false;
        b.InParentPosition = Character.GlobalPosition.ToNumerics();
        b.InParentVelocity = Character.Velocity.ToNumerics();
        b.OnFloor = true;
        StepsTaken++;
        return true;
    }

    /// <summary>
    /// Off its feet a body rights itself about its middle, no more than <paramref name="most"/> (rad) a tick, and is moved off what its head or feet meet on the way.
    /// With no room to turn it stays as it lies, till it has floated to where there is some. Upside down between walls it turns by a way it has room to lie: along a narrow hall, not
    /// across it. With a weight to bear it can't lie so, and stands up at once, as it is if need be (the stuck guard finds it room).
    /// </summary>
    void Right(N.Vector3 up, float most, bool weight)
    {
        Body b = Body;
        if (!Turned(up, most, out N.Vector3 part, out Vector3 feet))
        {
            if (weight)
            {
                part = up;
                if (!Fits(up, out feet)) feet = Character.GlobalPosition;
            }
            else if (N.Vector3.Dot(b.InParentUp, up) > 0f || Lying() is not N.Vector3 by || !Turned(by, most, out part, out feet)) return;
        }
        if (part == up) _met = null;
        Riding.SetUp(b, part);
        Align();
        Character.GlobalPosition = feet;
        b.InParentPosition = feet.ToNumerics();
    }

    /// <summary>Its up a tick's turn nearer another way, and where its feet would be. False: no room.</summary>
    bool Turned(N.Vector3 to, float most, out N.Vector3 part, out Vector3 feet)
    {
        N.Vector3 now = Body.InParentUp;
        float angle = MathX.Angle(now, to);
        part = angle <= most ? to : MathX.Rotate(N.Quaternion.Slerp(N.Quaternion.Identity, Riding.FromTo(now, to), most / angle), now);
        return Fits(part, out feet);
    }

    /// <summary>The way along the decks it has room to lie, the one nearest to how it lies; null: none.</summary>
    N.Vector3? Lying()
    {
        N.Quaternion decks = Body.Frame == null && _met != null ? _met.WorldRotation : N.Quaternion.Identity;
        N.Vector3 along = MathX.Unrotate(decks, Body.InParentUp);
        N.Vector3 x = N.Vector3.UnitX * (along.X < 0f ? -1f : 1f), z = N.Vector3.UnitZ * (along.Z < 0f ? -1f : 1f);
        bool first = System.MathF.Abs(along.X) >= System.MathF.Abs(along.Z);
        foreach (N.Vector3 way in new[] { first ? x : z, first ? z : x, first ? -z : -x, first ? -x : -z })
            if (Fits(MathX.Rotate(decks, way), out _)) return MathX.Rotate(decks, way);
        return null;
    }

    /// <summary>
    /// Is there room for it with its up another way, about its middle, once moved off what is that close to it? Where its feet would be. With a little air left all round: one that
    /// touched floor and ceiling both would catch on every seam between two plates, and never get on.
    /// </summary>
    bool Fits(N.Vector3 up, out Vector3 feet)
    {
        const float Off = 0.02f, Air = 0.01f; // m
        feet = Character.GlobalPosition + ((Body.InParentUp - up) * (Body.Shape.Height * 0.5f)).ToGodot();
        var at = new Transform3D(Riding.FromTo(N.Vector3.UnitY, up).ToBasis(), feet);
        for (int i = 0; i < 2; i++) // (told by how close it is still, not by how far it was moved: between two walls the one push undoes the other)
        {
            if (!Character.TestMove(at, Vector3.Zero, _grazed, Off, true)) return true;
            at.Origin = feet += _grazed.GetTravel();
            if (_grazed.GetDepth() < Off - Air) return true;
        }
        return false;
    }

    readonly KinematicCollision3D _grazed = new();

    /// <summary>Turns the capsule (and the controller's idea of up) to the body's up.</summary>
    void Align()
    {
        Character.UpDirection = Body.InParentUp.ToGodot();
        Basis stands = Riding.FromTo(N.Vector3.UnitY, Body.InParentUp).ToBasis();
        if (Character.GlobalBasis != stands) Character.GlobalBasis = stands;
    }

    // ---- Mag boots ---------------------------------------------------------------------------

    void Boots(PhysicsHost host, N.Vector3 before, float dt, bool stepped)
    {
        Body b = Body;
        PhysicsRules.RidingData rules = host.World.Rules.Riding;
        bool jumped = b.Controller is WalkController { Jumped: true };
        if (jumped) return; // a deliberate jump is never held back

        if (b.OnFloor)
        {
            // Walked into a wall too tall to be a step: climb onto it. Otherwise follow the face
            // underfoot, eased so a seam between blocks never jolts.
            if (!stepped && rules.InsideCorners && InsideCorner(host.World.Rules.Walking.StepHeight, before)) WallsClimbed++;
            else
            {
                // The velocity turns with the up, so it stays along the face and the feet stay on it.
                N.Vector3 n = Character.GetFloorNormal().ToNumerics();
                float k = 1f - System.MathF.Exp(-rules.UpFollow * dt);
                N.Vector3 up = MathX.Slerp(b.InParentUp, n, k);
                b.InParentVelocity = MathX.Rotate(Riding.FromTo(b.InParentUp, up), b.InParentVelocity);
                Riding.SetUp(b, up);
            }
        }
        else if (OutsideEdge(rules)) EdgesCrossed++;
        Align();
    }

    /// <summary>
    /// Walked off a face: look just below it and back the way the body came for the next face
    /// round the edge. Found: turn onto it, feet on it, still walking forward. Only past a real
    /// edge: with anything still underfoot it is a slope or a seam, and the probe must start in
    /// open air that the feet can see, so it never finds a face inside the hull.
    /// </summary>
    bool OutsideEdge(PhysicsRules.RidingData rules)
    {
        Body b = Body;
        N.Vector3 up = b.InParentUp, v = b.InParentVelocity, feet = b.InParentPosition;
        N.Vector3 along = v - up * N.Vector3.Dot(v, up);
        if (along.LengthSquared() < 0.04f) along = MathX.Forward(b.InParentRotation); // drifting off slowly: look ahead
        along = N.Vector3.Normalize(along - up * N.Vector3.Dot(along, up));
        N.Vector3 above = feet + up * 0.05f;
        if (Ray(above, feet - up * rules.EdgeProbe, out _, out _)) return false;
        N.Vector3 from = feet - up * rules.EdgeProbe + along * 0.05f;
        if (Solid(from) || Ray(above, from, out _, out _)) return false;
        if (!Ray(from, from - along * 1.2f, out N.Vector3 point, out N.Vector3 normal)) return false;
        if (N.Vector3.Dot(normal, up) > 0.5f || N.Vector3.Dot(normal, along) < 0.5f) return false;
        Carry(normal, point + normal * 0.03f);
        return true;
    }

    /// <summary>
    /// Walked into a wall rising from the face: if it is taller than a step, climb onto it (the
    /// wall becomes the floor). Anything lower has already been stepped onto.
    /// </summary>
    bool InsideCorner(float stepHeight, N.Vector3 before)
    {
        Body b = Body;
        N.Vector3 up = b.InParentUp;
        for (int i = 0; i < Character.GetSlideCollisionCount(); i++)
        {
            N.Vector3 n = Character.GetSlideCollision(i).GetNormal().ToNumerics();
            if (N.Vector3.Dot(n, up) > 0.3f) continue; // a floor or a slope, not a wall
            N.Vector3 into = before - up * N.Vector3.Dot(before, up);
            if (N.Vector3.Dot(into, -n) < 0.5f) continue; // not walking into it
            N.Vector3 high = b.InParentPosition + up * stepHeight;
            if (!Ray(high, high - n * (Radius + 0.35f), out _, out N.Vector3 wall) || N.Vector3.Dot(wall, n) < 0.9f) continue;
            // Feet onto the wall, lifted off the old face so the turned capsule clears it.
            Carry(n, b.InParentPosition - n * Radius + up * (Radius + 0.03f));
            return true;
        }
        return false;
    }

    /// <summary>
    /// Turns body, velocity and walk frame from the old up to a face's normal, and puts the feet
    /// on it: just clear of it, then snapped down onto it, so it is standing there at once.
    /// </summary>
    void Carry(N.Vector3 normal, N.Vector3 feet)
    {
        Body b = Body;
        N.Quaternion turn = Riding.FromTo(b.InParentUp, normal);
        N.Vector3 v = MathX.Rotate(turn, b.InParentVelocity);
        b.InParentVelocity = v - normal * N.Vector3.Dot(v, normal); // along the new face
        Riding.SetUp(b, normal);
        Align();
        Character.GlobalPosition = feet.ToGodot();
        Character.Velocity = b.InParentVelocity.ToGodot();
        Character.ApplyFloorSnap();
        b.InParentPosition = Character.GlobalPosition.ToNumerics();
        b.OnFloor = true;
    }

    bool Ray(N.Vector3 from, N.Vector3 to, out N.Vector3 point, out N.Vector3 normal)
    {
        point = normal = default;
        if (!Character.IsInsideTree() || !WorldQuery.Of(Character).Ray(from.ToGodot(), to.ToGodot(), Mask.Of(Character), out QueryHit hit, Character.GetRid())) return false;
        point = hit.Point.ToNumerics();
        normal = hit.Normal.ToNumerics();
        return true;
    }

    bool Solid(N.Vector3 p) => Character.IsInsideTree() && WorldQuery.Of(Character).Holds(p.ToGodot(), Mask.Of(Character), Character.GetRid());

    bool WasTouching(N.Vector3 n)
    {
        foreach (N.Vector3 m in _touched)
            if (N.Vector3.Dot(m, n) > 0.95f) return true;
        return false;
    }

    Transform3D _was;
    int _still;

    /// <summary>
    /// The tick's moves are in. One who hasn't moved is at rest to the engine too. The controller tells it their place every tick, the same or not, which wakes
    /// their body, and with it the whole space it is in: a cabin where nothing else moves would be stepped only for somebody standing in it (0.1 ms).
    /// </summary>
    public override void Flush(PhysicsHost host, float dt)
    {
        Transform3D at = Character.GlobalTransform;
        if (at.Basis.IsEqualApprox(_was.Basis) && at.Origin.DistanceSquaredTo(_was.Origin) < 1e-6f) _still++;
        else (_was, _still) = (at, 0);
        if (_still < 2) return; // (its last move was stepped, so its body is where it stands)
        Character.ForceUpdateTransform(); // (now, not when the tree tells of the tick's moves, which would wake it again)
        PhysicsServer3D.BodySetState(Character.GetRid(), PhysicsServer3D.BodyState.Sleeping, true);
    }

    protected override void Put() => Place(true);

    /// <summary>Puts the character where its body was set this tick, drawn moving there from where it was (a script carrying it along a path).</summary>
    public void Glide() => Place(false);

    void Place(bool jump)
    {
        Align();
        // Only where that is somewhere else: one held still (seated, lying) is put there every tick, and each telling of the engine wakes its body, and
        // with it the whole space it is in, which costs a step of its own.
        Vector3 at = Body.InParentPosition.ToGodot();
        if (Character.GlobalPosition != at) Character.GlobalPosition = at;
        Character.Velocity = Body.InParentVelocity.ToGodot();
        if (jump) Character.ResetPhysicsInterpolation();
        _touched.Clear();
    }
}
