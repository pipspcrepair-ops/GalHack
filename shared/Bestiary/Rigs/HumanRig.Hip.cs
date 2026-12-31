using System;
using Godot;

namespace Wildlife;

/// <summary>
/// The hold for what is too heavy to shoulder: carried in two hands at the right hip. The right hand has the rear handle; the left goes
/// along a rail on the machine's left side, as far forward as that arm reaches (<see cref="GunHold.Near"/> to <see cref="GunHold.Far"/>).
/// Worked at something below, the body stoops to it: the hips sink and go back, the trunk leans, and the feet stay where they are.
/// </summary>
public sealed partial class HumanRig
{
    /// <summary>How far the body is stooped to its work, eased, 0 to 1.</summary>
    float _stoop;

    /// <summary>All the way down: how far the hips sink and go back, m on a 1.72 m human, and how far the trunk leans, radians.</summary>
    const float StoopSink = 0.17f, StoopBack = 0.3f, StoopLean = 0.8f;

    /// <summary>From how far under level the work is till how far, radians, the body goes from upright to all the way down.</summary>
    const float StoopFrom = 0.4f, StoopTo = 1.05f;

    /// <summary>How far the machine leans toward the body's middle as it is carried, and how far its nose is up: the way it points at nothing.</summary>
    static Vector3 HipCarried(Vector3 fwd, Vector3 right) => (fwd * 0.92f - right * 0.28f + Vector3.Up * 0.28f).Normalized();

    /// <summary>Eases the stoop to where the work is, and gives it. None in a crouch, which is low already, and none for any other hold.</summary>
    float Stoop(in Gesture g, float aim)
    {
        float want = 0f;
        if (_kind == HoldKind.Hip && aim > 0f && g.AimAt is Vector3 at)
        {
            Vector3 to = at - (g.Feet + Vector3.Up * 0.89f * _f.Height);
            float under = MathF.Atan2(-to.Y, MathF.Max(0.05f, WildSim.Flat(to).Length()));
            want = Mathf.SmoothStep(StoopFrom, StoopTo, under) * aim * (1f - MathF.Max(g.Crouch, g.Sit));
        }
        return _stoop = Ease(_stoop, want, 4f);
    }

    /// <summary>
    /// Where the machine and both hands on it are. The rear handle's place is by the shoulders, so one hold does standing, stooped and
    /// crouched: under the right one for level work, further ahead of it for work above or below.
    /// </summary>
    Hold AtHip(in Gesture g, float aim, Vector3 chest, Basis torso, Vector3 fwd, Vector3 right, Vector3 shoulderL, float armL, float u)
    {
        var h = new Hold();
        Vector3 handle(float o, float up, float a) => chest + (right * o + Vector3.Up * up + fwd * a) * u;
        Vector3 grip = handle(0.37f, -0.42f, 0.1f), dir = HipCarried(fwd, right);
        if (g.AimAt is Vector3 at && aim > 0f)
        {
            Vector3 to = at - chest;
            float up = MathF.Atan2(to.Y, MathF.Max(0.05f, WildSim.Flat(to).Length()));
            Vector3 level = handle(0.42f, -0.31f, 0.14f), below = handle(0.35f, -0.33f, 0.22f), above = handle(0.42f, 0.13f, 0.38f);
            Vector3 work = up > 0f ? level.Lerp(above, Mathf.SmoothStep(0.2f, 1.2f, up)) : level.Lerp(below, Mathf.SmoothStep(0.2f, 1.1f, -up));
            Vector3 line = at - work;
            // (Something nearer than the machine is long is met beside the middle: pointed no further across than that.)
            line = line.LengthSquared() > 0.04f ? line.Normalized() : dir;
            grip = grip.Lerp(work, aim);
            dir = dir.Lerp(line, aim).Normalized();
        }
        h.Prop = new Transform3D(Geo.AlongY(dir, right), grip);
        h.Line = dir;
        h.R = grip - h.Prop.Basis.Z * 0.04f * u;
        h.RW = 1f;
        // The rail: on the left side, so far off the handle's line and over it, from near to far along.
        Vector3 rail = grip - h.Prop.Basis.X * _gun.Wide * 0.1f * u + h.Prop.Basis.Z * _gun.Lift * 0.1f * u;
        h.L = Along(shoulderL, armL + Reach * u, rail, dir, _gun.Near * 0.1f * u, _gun.Far * 0.1f * u);
        h.LW = 1f;
        h.RAxis = h.Prop.Basis.Z;
        h.LAxis = h.Prop.Basis.Y;
        (h.RHand, h.LHand) = (HandTable.Mix("rifle-low", "rifle-aim", aim, 1), HandTable.At("hip-rail", 0));
        return h;
    }
}
