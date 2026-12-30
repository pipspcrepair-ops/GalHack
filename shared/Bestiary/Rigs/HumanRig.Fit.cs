using System;
using Godot;

namespace Wildlife;

/// <summary>
/// What is in a sleeper's hands, fitted to where they are: clear of the ground when the body is low, and out of a wall before them. The weapon
/// turns about its grip and both hands go with it. Everyone else's holds are left as they are.
/// </summary>
public sealed partial class HumanRig
{
    /// <summary>How far off the ground what is held stays, and off a wall, m.</summary>
    const float GroundClear = 0.1f, WallClear = 0.09f;

    /// <summary>How much room there is before them, eased, m (0: not known yet).</summary>
    float _room;

    /// <summary>Eases the room there is ahead, and gives it; without end for a body nobody measures it for.</summary>
    float Room(in Gesture g)
    {
        if (g.Room <= 0f) return _room = float.MaxValue;
        return _room = _room is <= 0f or float.MaxValue ? g.Room : Ease(_room, g.Room, 14f);
    }

    /// <summary>
    /// Low down, what would reach the ground lies flatter. Before a wall it is first drawn back to the chest, then on to beside the ribs, and then turned:
    /// lowered, across the chest (carried at the port); raised, a long one goes muzzle up beside the shoulder. On a body drawn shorter
    /// than it is posed the hands go where the weapon, at its own size, is held.
    /// </summary>
    /// <param name="front">How far before its middle the body goes, m.</param>
    void Fit(ref Hold h, in Gesture g, HoldKind kind, float aim, float room, Vector3 fwd, Vector3 right, float front, Vector3 shoulderL, float armL, float u)
    {
        if (kind == HoldKind.None || g.Short <= 0f && room == float.MaxValue) return;
        float s = 1f - g.Short, far = MathF.Max(0.05f, g.Long);
        Vector3 grip = h.Prop.Origin, was = h.Prop.Basis.Y, d = new Vector3(was.X, was.Y * s, was.Z).Normalized(), back = Vector3.Zero;
        bool turned = false;
        float upright = kind is HoldKind.LongGun or HoldKind.Spear ? Mathf.SmoothStep(0f, 1f, aim) : 0f;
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
        float a = (grip - g.Feet).Dot(fwd), ahead = MathF.Max(0f, d.Dot(fwd)), over = a + ahead * far + WallClear - room;
        if (over > 0f)
        {
            bool beside = kind is HoldKind.Hip or HoldKind.Bow;
            float give = kind switch
            {
                HoldKind.Hip => 0.5f * u, // (beside the hip there is nothing behind it)
                HoldKind.Bow => 0.6f * u * MathF.Min(1f, g.Short * 2.6f), // (laid level beside the leg)
                _ => MathF.Max(0f, a - front - 0.12f * u),
            };
            float slid = MathF.Min(over, give), out_ = 0f;
            if (!beside && over > slid)
            {
                // No room before the chest: the grip goes on back beside the ribs, one hand's thing all the way, a long gun as far as it still crosses before the chest.
                float ribs = a - slid - (kind is HoldKind.Pistol or HoldKind.Tool or HoldKind.Palm ? -0.05f : Mathf.Lerp(0.1f, 0f, upright)) * u, on = MathF.Min(over - slid, MathF.Max(0f, ribs));
                float share = ribs > 0f ? on / ribs : 1f;
                out_ = share * MathF.Max(0f, _f.ShoulderW * _f.Padding + 0.1f * u - (grip - g.Feet).Dot(right));
                slid += on;
                if (kind == HoldKind.Pistol) h.LW *= 1f - share; // (out of the left's reach)
            }
            float left = MathF.Max(0f, room - WallClear - a + slid) / far;
            back = right * out_ - fwd * slid;
            if (ahead > left && kind != HoldKind.Bow)
            {
                float across = d.Dot(right) > 0.1f ? 1f : -1f, rest = MathF.Sqrt(MathF.Max(0f, 1f - left * left)), y = Math.Clamp(d.Y, -rest, rest);
                float rise = Mathf.Lerp(MathF.Asin(rest > 1e-4f ? y / rest : 0f), MathF.PI * 0.5f, upright);
                d = (fwd * left + (Vector3.Up * MathF.Sin(rise) + right * across * MathF.Cos(rise)) * rest).Normalized();
                turned = true;
            }
        }
        if (!turned && back == Vector3.Zero && g.Short <= 0f) return;
        Vector3 dir = turned ? new Vector3(d.X, d.Y / s, d.Z).Normalized() : was;
        Basis turn = turned && was.Dot(dir) > -0.999f ? new Basis(new Quaternion(was, dir)) : Basis.Identity;
        Transform3D held = h.Prop.AffineInverse();
        Vector3 r = held * h.R, l = held * h.L;
        h.Prop = new Transform3D(turn * h.Prop.Basis, grip + back);
        (h.RAxis, h.LAxis, h.Line) = (turn * h.RAxis, turn * h.LAxis, turn * h.Line);
        if (kind == HoldKind.Bow)
        {
            h.R += back;
            h.L += back;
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
            h.LW *= Math.Clamp(1f - (h.L.DistanceTo(shoulderL) - armL - Reach * u) / 0.06f, 0f, 1f); // (too far across for it: the right has it alone)
        }
        else h.L = own * l;
    }
}
