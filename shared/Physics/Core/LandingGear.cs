using System;
using System.Numerics;

namespace GalHack.Physics;

/// <summary>
/// One landing pad: where its face is on the hull (vessel frame) and how far its telescoping leg
/// reaches below it, m (0: a bare pad, which attaches only where its own face touches).
/// </summary>
public readonly record struct GearLeg(Vector3 Hip, float Length);

/// <summary>
/// Landing gear as an attachment point, not a load-bearing part: in effect a docking pad. It comes
/// out by itself near the ground at low speed and goes in again when the craft climbs or speeds
/// away, with no button. Each telescoping leg reaches down until its own foot meets the surface
/// under it, so on uneven ground or a host's deck every foot stands on its own ground. A foot on a
/// surface attaches the craft there: to the ground, or to another structure (which then holds
/// it). It carries no load and nothing counts legs or mass: what holds a craft up is its hull's
/// collision and, once attached and landed, its being landed. A foot never stands on a tree too thin
/// for the craft's weight (<see cref="PhysicsWorld.Footing"/>): the hull breaks that tree. Gear is a
/// weak point: a pad shot off or broken on a hard landing is simply gone from the structure, and its
/// attachment with it.
/// </summary>
public sealed class LandingGear
{
    readonly GearLeg[] _legs;
    readonly float[] _drop;

    /// <summary>Whose is what lies under its lowest foot (null: the space's own ground).</summary>
    Body _under;

    /// <summary>A foot within this of the surface under it touches it, m.</summary>
    public const float Touch = 0.2f;

    public LandingGear(GearLeg[] legs)
    {
        _legs = legs;
        _drop = new float[legs.Length];
        FootGround = new Vector3[legs.Length];
        FootFacing = new Vector3[legs.Length];
        FootFound = new bool[legs.Length];
        FootBody = new Body[legs.Length];
        FootTree = new long[legs.Length];
    }

    public int Count => _legs.Length;
    public GearLeg Leg(int i) => _legs[i];

    /// <summary>Whether the gear is (going) out.</summary>
    public bool Down { get; private set; }

    /// <summary>0 retracted .. 1 fully out. Animated over the extend time.</summary>
    public float Extension { get; private set; }

    public bool Deployed => Extension >= 0.999f;

    /// <summary>It is still on its way out, or in.</summary>
    public bool Moving => Extension != (Down ? 1f : 0f);

    /// <summary>A foot is on a surface: the craft is attached there.</summary>
    public bool Contact { get; private set; }

    /// <summary>Out, with a foot on a surface.</summary>
    public bool Attached => Deployed && Contact;

    /// <summary>The lowest foot's height above the surface under it with its leg fully out, m.</summary>
    public float FootAltitude { get; private set; } = float.PositiveInfinity;

    /// <summary>
    /// How much higher than it is now the craft stands on its legs, m: with every foot that can on its own ground, and the least folded of
    /// those legs all the way out. Under 0, so much lower must it come for that (<see cref="Short"/>): a leg already standing folds as it
    /// does, so no lower than the first pad's own face on its ground, and a foot over ground lower than that hangs.
    /// </summary>
    public float Higher
    {
        get
        {
            float room = float.PositiveInfinity, least = float.PositiveInfinity;
            for (int i = 0; i < _legs.Length; i++)
                if (FootFound[i]) room = MathF.Min(room, _drop[i]);
            for (int i = 0; i < _legs.Length; i++)
                if (FootFound[i] && _legs[i].Length - _drop[i] is var fold && fold >= -room) least = MathF.Min(least, fold);
            return float.IsPositiveInfinity(least) ? 0f : least;
        }
    }

    /// <summary>How much lower the craft must come for every foot that can to stand on its own ground, m (<see cref="Higher"/>).</summary>
    public float Short => MathF.Max(-Higher, 0f);

    /// <summary>The surface under each foot at the last probe (valid where <see cref="FootFound"/>).</summary>
    public Vector3[] FootGround { get; }

    /// <summary>
    /// The way that surface faces (one long, never down through it), for a shoe drawn lying on it: nothing the craft does goes by this. Where the land has no
    /// face to ask yet, the way it faced before, or the craft's own up.
    /// </summary>
    public Vector3[] FootFacing { get; }
    public bool[] FootFound { get; }

    /// <summary>The registered body under each foot (a structure's deck), or null for the ground.</summary>
    public Body[] FootBody { get; }

    /// <summary>The tree under each foot (<see cref="IFloraField"/>), or 0 for anything else.</summary>
    public long[] FootTree { get; }

    /// <summary>A foot of it stands on this tree.</summary>
    public bool Stands(long tree)
    {
        for (int i = 0; i < _legs.Length; i++)
            if (FootTree[i] == tree && Touching(i)) return true;
        return false;
    }

    /// <summary>How far leg <paramref name="i"/> is out now, m: down to its own surface when that is within its reach.</summary>
    public float Reach(int i)
    {
        float most = _legs[i].Length * Extension;
        return FootFound[i] ? Math.Clamp(_drop[i], 0f, most) : most;
    }

    /// <summary>Whether foot <paramref name="i"/> is on the surface under it.</summary>
    public bool Touching(int i) => Extension > 0.5f && FootFound[i] && _drop[i] <= _legs[i].Length * Extension + Touch;

    /// <summary>What a foot of the craft stands on is in this box, in the world.</summary>
    public bool StandsIn(Region region, Body body)
    {
        for (int i = 0; i < _legs.Length; i++)
            if (Touching(i) && region.Contains(body.OutOfParent(FootGround[i]))) return true;
        return false;
    }

    /// <summary>Whether every foot that stood stands yet, now that what is under them may have changed: each looks again, whatever it stood on before.</summary>
    public bool StillStands(PhysicsWorld world, Body body, ILand land)
    {
        Span<bool> stood = stackalloc bool[_legs.Length];
        for (int i = 0; i < stood.Length; i++) stood[i] = Touching(i);
        Probe(world, body, land, afresh: true);
        for (int i = 0; i < stood.Length; i++)
            if (stood[i] && !Touching(i)) return false;
        return true;
    }

    /// <summary>It stands on its feet, more than one of them on the surface under it: not lying on its hull with a foot against something.</summary>
    public bool OnFeet
    {
        get
        {
            int on = 0;
            for (int i = 0; i < _legs.Length; i++)
                if (Touching(i)) on++;
            return on >= Math.Min(2, _legs.Length);
        }
    }

    /// <summary>The registered body an attached foot stands on (a deck rather than the ground), else null.</summary>
    public Body StandingOn
    {
        get
        {
            if (!Attached) return null;
            for (int i = 0; i < _legs.Length; i++)
                if (Touching(i) && FootBody[i] != null) return FootBody[i];
            return null;
        }
    }

    /// <summary>The same, <paramref name="holds"/> before any other, if one of its feet stands on that.</summary>
    public Body On(Body holds)
    {
        if (holds != null && Attached)
            for (int i = 0; i < _legs.Length; i++)
                if (Touching(i) && FootBody[i] == holds) return holds;
        return StandingOn;
    }

    public void Reset(bool down)
    {
        Down = down;
        Extension = down ? 1f : 0f;
        Contact = false;
    }

    /// <param name="land">What its feet feel where the land isn't solid (<see cref="PhysicsWorld.Land"/>), or null: nothing there.</param>
    public void Step(PhysicsWorld world, Body body, float dt, ILand land = null)
    {
        PhysicsRules.GearData t = world.Rules.Gear;
        Probe(world, body, land);
        // Out below the deploy height and speed, in again past them plus the hysteresis, so it doesn't flicker.
        // By what is under it, a deck that may be moving.
        float speed = (body.InParentVelocity - PhysicsWorld.Going(_under, body, body.InParentPosition)).Length();
        Down = Down
            ? !(FootAltitude > t.DeployAltitude + t.Hysteresis || speed > t.DeploySpeed + t.Hysteresis)
            : FootAltitude < t.DeployAltitude && speed < t.DeploySpeed;
        Extension = MathX.MoveToward(Extension, Down ? 1f : 0f, dt / MathF.Max(t.ExtendTime, 1e-3f));
        Probe(world, body, land);
    }

    /// <summary>
    /// Looks at what is under each foot now, along the craft's own down, as its legs reach. Where the land isn't solid just now, a foot that stood and is still over what it stood on stands on it
    /// yet: a place's floor or a boulder isn't solid there either, and the land's own data has neither.
    /// </summary>
    /// <param name="land">What its feet feel where the land isn't solid (<see cref="PhysicsWorld.Land"/>), or null: nothing there.</param>
    /// <param name="keep">It stands where it stood when it last looked, and nothing under it has changed since: so it does wherever the land is solid too (what it stands on may still be coming).</param>
    /// <param name="afresh">What is under it may have changed: what it stood on before counts for nothing.</param>
    public void Probe(PhysicsWorld world, Body body, ILand land = null, bool keep = false, bool afresh = false)
    {
        PhysicsRules.GearData t = world.Rules.Gear;
        float lowest = float.PositiveInfinity;
        bool contact = false;
        Vector3 up = MathX.Up(body.InParentRotation);
        _under = null;
        for (int i = 0; i < _legs.Length; i++)
        {
            GearLeg leg = _legs[i];
            Vector3 hip = body.InParentPoint(leg.Hip);
            float reach = leg.Length + t.DeployAltitude + t.Hysteresis + 5f;
            Vector3 from = hip + up * 0.5f, to = hip - up * reach;
            bool found = world.Footing(body, from, to, out RayHit hit, out long tree);
            Vector3 ground = hit.Point;
            Body on = hit.Body;
            Vector3 before = FootFound[i] ? FootFacing[i] : up, facing = Vector3.Dot(hit.Normal, up) < 0f ? -hit.Normal : hit.Normal; // (a face wound the wrong way is still stood on)
            bool unsolid = land != null && !land.Solid(body.OutOfParent(hip));
            if (unsolid && land.Meets(body.OutOfParent(from), body.OutOfParent(to), out Vector3 met) && body.IntoParent(met) is var lies && (!found || Vector3.Dot(lies - ground, up) > 0f))
                (found, ground, facing, on, tree) = (true, lies, before, null, 0);
            if (!afresh && (keep || unsolid) && Touching(i) && StillOver(i, hip, up) is { } was && (!found || was < Vector3.Dot(hip - ground, up)))
                (found, ground, facing, on, tree) = (true, FootGround[i], before, FootBody[i], FootTree[i]);
            (FootFound[i], FootBody[i], FootTree[i]) = (found, found ? on : null, found ? tree : 0);
            if (!found) continue;
            FootGround[i] = ground;
            FootFacing[i] = facing;
            _drop[i] = Vector3.Dot(hip - ground, up);
            if (_drop[i] - leg.Length < lowest) (lowest, _under) = (_drop[i] - leg.Length, FootBody[i]);
            contact |= Touching(i);
        }
        FootAltitude = lowest;
        Contact = contact;
    }

    /// <summary>How far under its leg what a foot stood on lies, m, if the leg is still over that; null: it has moved off it.</summary>
    float? StillOver(int i, Vector3 hip, Vector3 up)
    {
        Vector3 off = hip - FootGround[i];
        float drop = Vector3.Dot(off, up);
        return (off - up * drop).Length() < Touch ? drop : null;
    }
}
