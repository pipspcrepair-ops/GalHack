using System;
using Godot;

namespace Wildlife;

/// <summary>
/// What is in a sleeper's hands, fitted to where they are: clear of the ground when the body is low, and out of the walls and the roof about them.
/// The weapon turns about its grip and both hands go with it. Everyone else's holds are left as they are.
/// </summary>
public sealed partial class HumanRig
{
    /// <summary>How far off the ground what is held stays, and off a wall or a roof, m; and how far before that it starts to go upright (raised along a wall beside them it goes aside from it first, so far).</summary>
    const float GroundClear = 0.1f, WallClear = 0.12f, WallLead = 0.25f, Slides = 0.28f, SlideLead = 0.06f, HandWide = 0.1f;

    /// <summary>How far the grip itself stays off a wall, m: a hand and a sleeve go beyond it.</summary>
    const float GripClear = 0.21f;

    /// <summary>How much room there is before them, and how high the roof is over their feet, m (0: not known yet; no roof near).</summary>
    float _room, _roof;

    /// <summary>What stands close to either side.</summary>
    Beside _beside;

    /// <summary>Which way the elbows of arms that hold something keep, out of the walls close by (right, 0, ahead).</summary>
    Vector3 _elbowsOff;

    /// <summary>How far what is held has gone upright, 0 to 1: all the way in <see cref="UprightSeconds"/> at the quickest.</summary>
    float _upright;

    const float UprightSeconds = 0.25f;

    /// <summary>Where the grip was last, from their middle, m; and the quickest it goes there from, m/s: past a corner, or round the shoulder, it swings and never jumps.</summary>
    Vector3 _gripAt;
    const float GripSpeed = 3.6f;
    bool _late;

    /// <summary>Whether it stands before the chest rather than beside the shoulder.</summary>
    bool _before;

    /// <summary>How near its shoulder the hand of a folded arm comes with a bow in it, of that arm's length.</summary>
    const float Folds = 0.5f;

    /// <summary>Whether a bow is held back from the shoulder rather than out ahead of it.</summary>
    bool _foldsBack;

    /// <summary>Under a low roof, whether it slants back rather than ahead, and how far round it has come (0 ahead, 1 back).</summary>
    bool _back;
    float _slant;

    /// <summary>Whether what is too long to stand under a roof where the arm reaches slants instead, and how far it is into that, 0 to 1.</summary>
    bool _leans;
    float _leaning;

    /// <summary>How far the wall before them leaves room to draw a bow, and to square up to a long gun, 0 to 1: it follows the room no quicker than the gun goes upright.</summary>
    float _drawRoom = 1f, _open = 1f;

    /// <summary>
    /// How far there is room to draw a bow, 0 to 1: before them, and low down, where an archer's side-on stance leans the head out over their right, there too; and over them.
    /// </summary>
    float DrawRoom(in Gesture g, float room)
    {
        if (room == float.MaxValue)
        {
            (_bowFits, _bowLean) = (true, 0f);
            return 1f;
        }
        BowRoom(g);
        float ahead = Math.Clamp((room - 0.35f) / 0.55f, 0f, 1f);
        for (int k = 0; k < Beside.Ways; k++)
            if (g.Short > 0f && _beside[k].Z > 0f && _beside[k].X > 0.4f) ahead = MathF.Min(ahead, Math.Clamp((_beside[k].Z / _beside[k].X - 0.4f) / 0.25f, 0f, 1f));
        return _bowFits ? ahead : 0f;
    }

    /// <summary>Whether a bow drawn here fits between the walls, the ground and the roof about it, leant over as far as that takes; and how far it leans for them, radians.</summary>
    bool _bowFits = true;
    float _bowLean;

    /// <summary>How far a drawn bow's tips stay off what is about them, and the fist on it, m; the furthest it leans from upright, and how fast, radians and radians a second.</summary>
    const float BowTip = 0.04f, BowFist = 0.15f, BowOver = 1.05f, BowLeans = 4f;

    /// <summary>Where a body 1.8 m tall holds a drawn bow, level (right, up, ahead, from its feet), and its upper limb's way: standing, and crouched.</summary>
    static readonly Vector3 BowStood = new(0.23f, 1.57f, 0.87f), BowLow = new(0.44f, 0.67f, 0.91f), LimbStood = new(0.08f, 1f, 0f), LimbLow = new(0.5f, 0.87f, 0f);

    /// <summary>Whether there is a lean that brings both ends of a drawn bow clear of what is about it, and the least such. Told from where it is held drawn, not from where it is now: that shifts as it is drawn.</summary>
    void BowRoom(in Gesture g)
    {
        float crouch = Math.Clamp(g.Crouch, 0f, 1f), tall = _f.Height / 1.8f;
        Vector3 at = BowStood.Lerp(BowLow, crouch) * tall, d = LimbStood.Lerp(LimbLow, crouch).Normalized() * BowLimb;
        float In(float a)
        {
            Vector3 way = d.Rotated(Vector3.Forward, a);
            return MathF.Max(MathF.Max(MathF.Max(End(at + way, BowTip), End(at - way, BowTip)), End(at, BowFist)), MathF.Cos(BowOver) * BowLimb - MathF.Abs(way.Y));
        }
        float End(Vector3 p, float off)
        {
            float past = off - p.Y;
            if (_roof > 0f) past = MathF.Max(past, p.Y + off + 0.03f - _roof);
            for (int k = 0; k < Beside.Ways; k++)
                if (_beside[k].Z > 0f && Meets(_beside[k], k, p.X, off)) past = MathF.Max(past, p.X * _beside[k].X + p.Z * _beside[k].Y + off - _beside[k].Z);
            return past;
        }
        float best = In(0f), lean = 0f, side = _bowLean < 0f ? -1f : 1f;
        for (float a = 0.0875f; a < 2f * BowOver && best > 0f; a += 0.0875f)
        {
            if (In(side * a) is var one && one < best - 0.001f) (best, lean) = (one, side * a);
            if (best > 0f && In(-side * a) is var other && other < best - 0.001f) (best, lean) = (other, -side * a);
        }
        _bowFits = best < (_bowFits ? 0.03f : 0.005f);
        _bowLean = _dt > 0f ? Mathf.MoveToward(_bowLean, _bowFits ? lean : 0f, BowLeans * _dt) : lean;
    }

    /// <summary>Whether a hand has let go of what it can't reach, and how far it is still on it.</summary>
    bool _letsGo;
    float _stillOn = 1f;

    float Follow(ref float now, float to) => now = _dt > 0f ? Mathf.MoveToward(now, to, _dt / UprightSeconds) : to;

    /// <summary>Takes in the room there is ahead, beside them and overhead, and gives what is ahead; without end for a body nobody measures it for.</summary>
    float Room(in Gesture g)
    {
        if (g.Room <= 0f)
        {
            (_beside, _roof, _upright, _gripAt, _elbowsOff) = (default, 0f, 0f, Vector3.Zero, Vector3.Zero);
            return _room = float.MaxValue;
        }
        (_beside, _roof) = (g.Beside, g.Roof); // (as they are: what is held follows them no quicker than a hand moves it)
        Vector3 off = new(0f, 0f, -Near(g.Room));
        for (int k = 0; k < Beside.Ways; k++)
        {
            // (Each wall once, however many ways it is seen.)
            var from = new Vector3(-_beside[k].X, 0f, -_beside[k].Y);
            float more = Near(_beside[k].Z) - MathF.Max(0f, off.Dot(from));
            if (_beside[k].Z > 0f && _beside[k].W <= 0f && more > 0f) off += from * more;
        }
        _elbowsOff = new Vector3(Ease(_elbowsOff.X, off.X, 14f), 0f, Ease(_elbowsOff.Z, off.Z, 14f));
        return _room = g.Room;

        static float Near(float wall) => 1.6f * Math.Clamp((0.65f - wall) / 0.2f, 0f, 1f);
    }

    /// <summary>
    /// How free they are to turn the chest to a gun, 0 to 1. Not right before a wall. Nor beside one at their right with the back bent: the turn swings the right
    /// shoulder out that way (7 cm, crouched).
    /// </summary>
    float Free(in Gesture g, float room)
    {
        float free = Clear(room);
        for (int k = 0; k < Beside.Ways; k++)
            if (_beside[k].Z > 0f && _beside[k].W <= 0f && _beside[k].X > 0f) free = MathF.Min(free, 1f - Math.Clamp(g.Crouch, 0f, 1f) * _beside[k].X * (1f - Clear(_beside[k].Z)));
        return free;

        static float Clear(float wall) => Math.Clamp((wall - 0.4f) / 0.4f, 0f, 1f);
    }

    /// <summary>
    /// How far a thing at a place (from their middle: right, up as it is drawn, ahead), lying along a way and reaching so far both ways, goes past where it is clear
    /// of what stands about them, m (under 0: it is clear by that much). <paramref name="slides"/>: how far it goes aside from
    /// a wall at their side that it points along, m, before it turns up.
    /// </summary>
    float Past(Vector3 at, Vector3 along, float far, float behind, float slides = 0f)
    {
        float past = at.Z + MathF.Max(MathF.Max(along.Z * far, -along.Z * behind) + WallClear, GripClear) - _room;
        if (_roof > 0f) past = MathF.Max(past, 5f * (at.Y + MathF.Max(along.Y * far, -along.Y * behind) + WallClear - _roof)); // (level under it, it needn't turn: only just before it would touch)
        for (int k = 0; k < Beside.Ways; k++) past = MathF.Max(past, Past(k, at, along, far, behind, slides));
        return past;
    }

    float Past(int k, Vector3 at, Vector3 along, float far, float behind, float slides = 0f)
    {
        Vector4 wall = _beside[k];
        if (wall.Z <= 0f) return float.MinValue;
        float lean = along.X * wall.X + along.Z * wall.Y, grip = at.X * wall.X + at.Z * wall.Y - wall.Z, past = float.MinValue;
        if (Meets(wall, k, at.X, 0.06f)) past = grip + GripClear;
        if (Meets(wall, k, at.X + along.X * far, 0.04f)) past = MathF.Max(past, grip + lean * far + WallClear);
        if (Meets(wall, k, at.X - along.X * behind, 0.04f)) past = MathF.Max(past, grip - lean * behind + WallClear);
        if (wall.W > 0f) return slides > 0f ? MathF.Min(past, (Over(wall, k, at, along, far) - slides) * WallLead / SlideLead) : past;
        float along2 = Mathf.SmoothStep(0.35f, 0.1f, MathF.Abs(lean)) * Mathf.SmoothStep(0.5f, 0.9f, MathF.Abs(wall.X)) * slides;
        return along2 > 0f ? Mathf.Lerp(past, (past - along2) * WallLead / SlideLead, along2 / Slides) : past;
    }

    /// <summary>How far to a side a thing and its hand reach over the edge of the opening before them, m.</summary>
    static float Over(Vector4 wall, int k, Vector3 at, Vector3 along, float far) => MathF.Max(at.X * Beside.Side(k) + HandWide, (at.X + along.X * far) * Beside.Side(k) + 0.06f) - wall.W;

    /// <summary>Whether what is so far to their right, and so broad, is before a face, and not before the opening it is the edge of.</summary>
    static bool Meets(Vector4 wall, int k, float x, float broad) => wall.W <= 0f || x * Beside.Side(k) + broad > wall.W;

    /// <summary>Moves a thing straight out of each wall about them that it is in, off the ground and out of the roof.</summary>
    Vector3 Out(Vector3 at, Vector3 along, float far, float behind, float slides = 0f)
    {
        for (int k = 0; k < Beside.Ways && slides > 0f; k++)
            if (_beside[k].W > 0f && Past(k, at, along, far, behind) > 0f && Over(_beside[k], k, at, along, far) is > 0f and var over && over < slides) at.X -= over * Beside.Side(k); // (aside, into the opening)
        at.Y += MathF.Max(0f, 0.03f - at.Y - MathF.Min(along.Y * far, -along.Y * behind));
        if (_roof > 0f) at.Y -= MathF.Max(0f, at.Y + MathF.Max(along.Y * far, -along.Y * behind) + WallClear - _roof);
        for (int i = 0; i < 3; i++)
        {
            at.Z -= MathF.Max(0f, at.Z + MathF.Max(MathF.Max(along.Z * far, -along.Z * behind) + WallClear, GripClear) - _room);
            for (int k = 0; k < Beside.Ways; k++) at -= new Vector3(_beside[k].X, 0f, _beside[k].Y) * MathF.Max(0f, Past(k, at, along, far, behind));
        }
        return at;
    }

    /// <summary>
    /// Low down, what would reach the ground lies flatter. As it comes near a wall, a corner or a roof it goes upright beside the shoulder, muzzle up, there before it would
    /// touch; under a roof too low for that it slants back. On a body drawn shorter than it is posed the hands go where the weapon, at its own size, is held.
    /// </summary>
    void Fit(ref Hold h, in Gesture g, HoldKind kind, float room, Vector3 fwd, Vector3 right, Vector3 shoulderL, float armL, float u)
    {
        if (kind == HoldKind.None || g.Short <= 0f && room == float.MaxValue) return;
        float s = 1f - g.Short, far = MathF.Max(0.05f, g.Long), behind = kind == HoldKind.Bow ? far : g.Behind;
        Vector3 grip = h.Prop.Origin, was = h.Prop.Basis.Y, d = new Vector3(was.X, was.Y * s, was.Z).Normalized(), set = grip;
        float swung = 0f;
        bool turned = false;
        if (g.Short > 0f && kind != HoldKind.Bow) // (a bow is laid over by its own hold)
        {
            float down = Math.Clamp(((grip.Y - g.Feet.Y) * s - GroundClear) / far, -0.5f, 1f);
            if (-d.Y > down)
            {
                Vector3 level = WildSim.Flat(d);
                level = level.LengthSquared() > 1e-4f ? level.Normalized() : fwd;
                d = level * MathF.Sqrt(1f - down * down) + Vector3.Down * down;
                turned = true;
            }
        }
        if (room < float.MaxValue)
        {
            Vector3 at = Own(grip, g, fwd, right), way = new(d.Dot(right), d.Y, d.Dot(fwd));
            float near = Math.Clamp(Past(at, way, far, behind, kind == HoldKind.Bow ? 0f : Slides * Math.Clamp(g.Aim, 0f, 1f)) / WallLead + 1f, 0f, 1f);
            if (kind == HoldKind.Bow) near = Mathf.Lerp(near, Math.Clamp((at.Z + GripClear - _room) / WallLead + 1f, 0f, 1f), BowDrawn(g)); // (drawn, it is clear of the rest as it leans)
            _upright = _dt > 0f ? Mathf.MoveToward(_upright, near, _dt / UprightSeconds) : near;
            float on = Mathf.SmoothStep(0f, 1f, _upright);
            if (on > 0f)
            {
                float high = _roof > 0f ? MathF.Max(0.2f, _roof - WallClear - 0.005f) : float.MaxValue, stands = Math.Clamp((high - 0.05f) / (far + behind), 0.1f, 1f);
                float side = (_f.ShoulderW * _f.Padding + 0.1f * u) * (kind == HoldKind.Bow ? -1f : 1f), top = high - far * stands;
                float tall = MathF.Min(MathF.Max(at.Y, GroundClear + behind * stands), top);
                // Beside the shoulder; or before the chest, where a wall beside them leaves less room there.
                Vector3 beside = new(side, tall, -0.12f * u), before = new(side * 0.5f, tall, _f.ChestD * _f.Padding + 0.07f * u);
                float Moved(Vector3 to) => Out(to, Vector3.Up * stands, far, behind).DistanceTo(to);
                if (_before ? Moved(beside) < Moved(before) - 0.02f : Moved(before) < Moved(beside) - 0.05f) _before = !_before;
                Vector3 to = _before ? before : beside;
                // Held near its end (a spear), it would stand with its grip lower than the arm comes: it slants instead, where it is less in the way so.
                float lowest = (shoulderL.Y - g.Feet.Y - armL) * s, slants = Math.Clamp((high - lowest) / far, 0.1f, 1f);
                if (slants < stands - 0.001f)
                {
                    float over = lowest + far * stands - high, aslant = MathF.Min(In(0f), In(1f));
                    _leans = _leans ? aslant < over + 0.02f : aslant < over - 0.02f;
                    float In(float round)
                    {
                        Vector3 slant = Leant(slants, round, side), at = Out(to, slant, far, behind);
                        return MathF.Max(0f, Past(at, slant, far, behind));
                    }
                }
                else _leans = false;
                stands = Mathf.Lerp(stands, slants, Mathf.SmoothStep(0f, 1f, Follow(ref _leaning, _leans ? 1f : 0f)));
                if (_leaning > 0f) to.Y = MathF.Min(MathF.Max(at.Y, GroundClear + behind * stands), high - far * stands);
                if (stands < 1f)
                {
                    // It slants ahead or back, whichever has the room (and stays so till the other has more of it), and swings round between them.
                    float Tight(float round)
                    {
                        Vector3 slant = Leant(stands, round, side), at = Out(to, slant, far, behind);
                        return MathF.Max(0f, Past(at, slant, far, behind)) + 0.3f * at.DistanceTo(to);
                    }
                    if (Tight(_back ? 0f : 1f) < Tight(_back ? 1f : 0f) - 0.03f) _back = !_back;
                }
                _slant = _dt > 0f && _upright > 0f ? Mathf.MoveToward(_slant, _back ? 1f : 0f, _dt / UprightSeconds) : _back ? 1f : 0f;
                Vector3 up = Leant(stands, _slant, side);
                to = Out(to, up, far, behind);
                if (kind == HoldKind.Bow)
                {
                    // No nearer the shoulder than that arm folds (low down the shoulder is as low as the grip): out ahead of it, or back, whichever has the room.
                    float fold = Folds * armL, tight = 0f;
                    Gesture body = g;
                    Vector3 Folded(float way)
                    {
                        Vector3 off = At(to, body, fwd, right) - shoulderL;
                        float ahead = off.Dot(fwd) * way, flat2 = fold * fold - off.LengthSquared() + ahead * ahead;
                        Vector3 p = flat2 > 0f && MathF.Sqrt(flat2) > ahead ? Out(to + Vector3.Back * (MathF.Sqrt(flat2) - ahead) * way, up, far, behind) : to;
                        tight = fold - (At(p, body, fwd, right) - shoulderL).Length();
                        return p;
                    }
                    Vector3 one = Folded(_foldsBack ? -1f : 1f);
                    float first = tight;
                    if (first > 0.03f && Folded(_foldsBack ? 1f : -1f) is var other && tight < first - 0.03f) (one, _foldsBack) = (other, !_foldsBack);
                    to = one;
                }
                float aside = 1f - (1f - on) * (1f - on); // (first out to the side, then back: round the shoulder and not through it)
                at = new Vector3(Mathf.Lerp(at.X, to.X, aside), Mathf.Lerp(at.Y, to.Y, on), Mathf.Lerp(at.Z, to.Z, on * on));
                if (kind == HoldKind.Bow || stands >= 1f) way = way.Dot(up) > -0.999f ? way.Slerp(up, on).Normalized() : way.Lerp(up, on).Normalized();
                else
                {
                    // Under a roof it goes round to its slant, and not over the top.
                    float from = MathF.Atan2(way.X, way.Z), onto = MathF.Atan2(up.X, up.Z), rise = Mathf.Lerp(MathF.Asin(Math.Clamp(way.Y, -1f, 1f)), MathF.Asin(stands), on);
                    if (onto < -0.5f && side > 0f) onto += MathF.Tau; // (by the side it is held at)
                    float round = Mathf.Lerp(from, onto, on);
                    way = new Vector3(MathF.Sin(round) * MathF.Cos(rise), MathF.Sin(rise), MathF.Cos(round) * MathF.Cos(rise));
                }
                set = At(at, g, fwd, right);
                d = right * way.X + Vector3.Up * way.Y + fwd * way.Z;
                turned = true;
                // Beside them it is out of the other hand's reach: the left lets a pistol go, the right a bow's string.
                swung = on;
            }
        }
        if (kind == HoldKind.Pistol) h.LW *= Lets(swung, 0.2f, 0.3f);
        if (kind == HoldKind.Bow) h.RW *= Lets(swung, 0.2f, 0.3f);
        if (!turned && g.Short <= 0f) return;
        Vector3 dir = turned ? new Vector3(d.X, d.Y / s, d.Z).Normalized() : was;
        Basis turn = turned && was.Dot(dir) > -0.999f ? new Basis(new Quaternion(was, dir)) : Basis.Identity;
        Transform3D held = h.Prop.AffineInverse();
        Vector3 r = held * h.R, l = held * h.L;
        h.Prop = new Transform3D(turn * h.Prop.Basis, set);
        (h.RAxis, h.LAxis, h.Line) = (turn * h.RAxis, turn * h.LAxis, turn * h.Line);
        if (kind == HoldKind.Bow)
        {
            h.L += set - grip; // (the string hand stays at the cheek till it lets go)
            return;
        }
        Transform3D own = OwnSize(g, h.Prop);
        h.R = own * r;
        if (_gun.Two && kind is HoldKind.LongGun or HoldKind.Hip)
        {
            // The left goes along to where that arm reaches it now.
            Vector3 along = own.Basis.Y;
            float k = along.Length();
            h.L = Along(shoulderL, armL + Reach * u, own * new Vector3(l.X, 0f, l.Z), along / k, _gun.Near * 0.1f * u * k, _gun.Far * 0.1f * u * k);
            h.LW *= Lets(h.L.DistanceTo(shoulderL) - armL - Reach * u, 0.01f, 0.03f); // (too far across for it: the right has it alone)
        }
        else h.L = own * l;
        if (kind == HoldKind.Spear && room < float.MaxValue)
        {
            Vector3 at = Own(h.L, g, fwd, right);
            float wall = at.Z - _room;
            for (int k = 0; k < Beside.Ways; k++) if (_beside[k].Z > 0f && Meets(_beside[k], k, at.X, 0.06f)) wall = MathF.Max(wall, at.X * _beside[k].X + at.Z * _beside[k].Y - _beside[k].Z);
            h.LW *= Lets(wall + 0.05f, -0.03f, 0f); // (in a place too narrow for it, that end is in the wall)
        }
    }

    /// <summary>The hand that lets go of what it can't reach, as far as it is still on it: off past the second, on again before the first, never half way.</summary>
    float Lets(float by, float again, float off)
    {
        _letsGo = by > off || _letsGo && by > again;
        return Follow(ref _stillOn, _letsGo ? 0f : 1f);
    }

    /// <summary>A way, as posed on a body drawn this much shorter, turned about another as it is drawn.</summary>
    static Vector3 Leant(Vector3 dir, Vector3 about, float s, float by)
    {
        Vector3 d = new Vector3(dir.X, dir.Y * s, dir.Z).Normalized().Rotated(new Vector3(about.X, about.Y * s, about.Z).Normalized(), by);
        return new Vector3(d.X, d.Y / s, d.Z).Normalized();
    }

    /// <summary>The way of what stands no steeper than it may under a roof: slanting ahead (0), back (1), or on its way round between them, by the side it is held at.</summary>
    static Vector3 Leant(float stands, float round, float side)
    {
        float flat = MathF.Sqrt(1f - stands * stands);
        return new Vector3(MathF.Sin(round * MathF.PI) * MathF.Sign(side) * flat, stands, MathF.Cos(round * MathF.PI) * flat);
    }

    /// <summary>
    /// The way an elbow goes, turned about the line from shoulder to wrist as little as takes the sleeve round it out of the walls, the roof and the ground: as far out as
    /// it can be, where nothing takes it all the way.
    /// </summary>
    Vector3 OffTheWalls(int arm, in Gesture g, Vector3 shoulder, Vector3 wrist, Vector3 pole, float upper, float fore, Vector3 fwd, Vector3 right, float on)
    {
        const int Ways = 24;
        Vector3 axis = (wrist - shoulder).Normalized(), elbow = ArmIK(shoulder, wrist, upper, fore, pole).Item1, foot = shoulder + axis * (elbow - shoulder).Dot(axis), out0 = elbow - foot;
        if (out0.LengthSquared() < 1e-5f) return pole;
        float sleeve = 0.04f * HumanBody.Scale(_f) * (0.85f + 0.5f * _f.Build) * _f.Padding + 0.01f;
        Vector3 across = axis.Cross(out0);
        Vector3 At(float a) => out0 * MathF.Cos(a) + across * MathF.Sin(a);
        Gesture q = g;
        float In(float a)
        {
            Vector3 e = Own(foot + At(a), q, fwd, right);
            float most = MathF.Max(e.Z + sleeve - _room, sleeve - e.Y);
            if (_roof > 0f) most = MathF.Max(most, e.Y + sleeve - _roof);
            for (int k = 0; k < Beside.Ways; k++)
                if (_beside[k].Z > 0f && Meets(_beside[k], k, e.X, sleeve)) most = MathF.Max(most, e.X * _beside[k].X + e.Z * _beside[k].Y + sleeve - _beside[k].Z);
            return most;
        }
        float straight = In(0f);
        if (straight <= 0f) return pole;
        // The least turn each way that clears it, or that has it least far in.
        (float Turn, float In) To(int side)
        {
            (float Turn, float In) best = (0f, straight);
            for (int j = 1; j <= Ways / 2; j++)
            {
                float a = side * j * MathF.Tau / Ways, now = In(a);
                if (now < best.In) best = (a, now);
                if (now > 0f) continue;
                float lo = side * (j - 1) * MathF.Tau / Ways, hi = a;
                for (int n = 0; n < 5; n++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (In(mid) > 0f) lo = mid;
                    else hi = mid;
                }
                return (hi, 0f);
            }
            return best;
        }
        // (The way it went last, until the other is clearly the better: never to and fro between them.)
        ref int went = ref _elbowWent[arm];
        (float Turn, float In) one = To(went >= 0 ? 1 : -1), other = To(went >= 0 ? -1 : 1);
        if (went == 0 ? Cost(other) < Cost(one) : Cost(other) < Cost(one) - 1f) (one, went) = (other, went >= 0 ? -1 : 1);
        else if (went == 0) went = 1;
        float turn = one.Turn;
        static float Cost((float Turn, float In) to) => MathF.Abs(to.Turn) + 30f * MathF.Max(0f, to.In - 0.02f);
        return At(turn * on).Normalized();
    }

    /// <summary>How far a bow is drawn where it fits so, 0 to 1 (0 at once where it no longer does).</summary>
    float BowDrawn(in Gesture g) => _bowFits ? Math.Clamp(g.Aim, 0f, 1f) * _drawRoom : 0f;

    /// <summary>Which way round each elbow last went out of a wall (1, -1; 0: neither yet).</summary>
    readonly int[] _elbowWent = new int[2];

    /// <summary>The hands kept out of the body take the weapon with them, maybe back into a wall: it goes straight out of it again.</summary>
    void OutOfTheWall(ref Hold h, in Gesture g, HoldKind kind, Vector3 fwd, Vector3 right, Vector3 shoulder, float arm, float u)
    {
        float far = MathF.Max(0.05f, g.Long), behind = kind == HoldKind.Bow ? far : g.Behind;
        Vector3 d = new Vector3(h.Prop.Basis.Y.X, h.Prop.Basis.Y.Y * (1f - g.Short), h.Prop.Basis.Y.Z).Normalized(), at = Own(h.Prop.Origin, g, fwd, right);
        Vector3 push = Out(at, new Vector3(d.Dot(right), d.Y, d.Dot(fwd)), far, behind, kind == HoldKind.Bow ? 0f : Slides * Math.Clamp(g.Aim, 0f, 1f)) - at;
        if (kind == HoldKind.Bow) push *= 1f - BowDrawn(g) * (1f - Mathf.SmoothStep(0f, 1f, _upright));
        at += push;
        _gripAt = _gripAt == Vector3.Zero || _dt <= 0f || _upright <= 0f && !_late ? at : _gripAt.MoveToward(at, GripSpeed * _dt);
        _late = _gripAt != at;
        if (kind == HoldKind.Bow && _late)
        {
            // (On its way no nearer the shoulder than that arm folds, or than where it is going: round it, not through it.)
            Vector3 off = At(_gripAt, g, fwd, right) - shoulder;
            float fold = MathF.Min(Folds * arm, At(at, g, fwd, right).DistanceTo(shoulder));
            if (off.LengthSquared() < fold * fold) _gripAt = Own(shoulder + (off.LengthSquared() > 1e-6f ? off.Normalized() : -right) * fold, g, fwd, right);
        }
        Vector3 back = At(_gripAt, g, fwd, right) - h.Prop.Origin, hand = (kind == HoldKind.Bow ? h.L : h.R) + back - shoulder;
        float over = hand.Length() - arm - Reach * u;
        if (over > 0f && _upright > 0f)
        {
            // (And no further off than the arm that carries it reaches: a spear in a place too low and narrow for it.)
            back -= hand.Normalized() * over;
            _gripAt = Own(h.Prop.Origin + back, g, fwd, right);
        }
        h.Prop.Origin += back;
        h.L += back;
        if (kind != HoldKind.Bow) h.R += back;
    }

    /// <summary>A place from their middle: right, up as it is drawn, ahead; and back.</summary>
    static Vector3 Own(Vector3 p, in Gesture g, Vector3 fwd, Vector3 right) => new((p - g.Feet).Dot(right), (p.Y - g.Feet.Y) * (1f - g.Short), (p - g.Feet).Dot(fwd));

    static Vector3 At(Vector3 own, in Gesture g, Vector3 fwd, Vector3 right) => g.Feet + right * own.X + Vector3.Up * (own.Y / (1f - g.Short)) + fwd * own.Z;
}
