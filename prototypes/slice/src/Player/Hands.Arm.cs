using System;
using Godot;
using Slice.Items;

namespace Slice.Player;

/// <summary>
/// The arm that holds the mining drill to its work (owner, 29 Dec: "you need to make contact with the rocks"): the sleeper's own forearm and upper arm, at their
/// own lengths, bent at the elbow, and the shoulder and side of the body that leans in with them. The view stays where it is: the shoulder goes to
/// the work under it, no further than an arm's length needs, and mostly out of the picture's lower edge.
/// </summary>
public partial class Hands
{
    /// <summary>The sleeper's own body, whose arm this is.</summary>
    static Wildlife.Figure Own => CharacterModel.Sleeper.Figure;

    /// <summary>From the drill's tip back to the wrist behind its grip, m, as it is made.</summary>
    static readonly float TipToWrist = ((HeldTool.TipAt - HeldTool.InGlove * GunHands.DrillWrist) / HeldTool.InGlove.Basis.Scale.X).Length();

    /// <summary>The share of its whole length the arm is out by when the body needn't lean, so the elbow stays bent; and the most it goes to.</summary>
    const float Bent = 0.88f, Straight = 0.995f;

    /// <summary>Where the shoulder is with the body upright, and how it lies to the work when the body leans in: this far below the look and to its right, this far short of the point, m.</summary>
    const float ShoulderBelowEye = 0.2f, Under = 0.45f, Aside = 0.2f, Short = 0.62f;

    MeshInstance3D _fore, _upper, _side;

    /// <summary>The drill's arm as it is drawn now (tests): its two lengths and the whole of the sleeper's own, at the size it is drawn; how far short of the shoulder the arm falls, m (none); and how far the shoulder has come from upright, m.</summary>
    public (float Fore, float Upper, float Own, float Short, float Lean) Arm { get; private set; }

    /// <summary>The way the drill points and where the shoulder is, both in the view, to lay it on a point: with the body as near upright as reaches it. <paramref name="size"/>: how large the arm is drawn, 1 its own.</summary>
    Vector3 ShoulderFor(Vector3 contact, float size)
    {
        Vector3 up = Game.Camera.GlobalBasis.Inverse() * Game.Survivor.WorldUp(), rest = up * -ShoulderBelowEye + Vector3.Right * Own.ShoulderW;
        float arm = (Own.UpperArm + Own.Forearm) * size, reach = TipToWrist * size + arm * Bent;
        Vector3 off = rest - contact;
        if (off.Length() <= reach) return rest;
        // From upright toward its place at the work, only as far as brings the point within reach.
        Vector3 at = contact + (Vector3.Back * Short + Vector3.Down * Under + Vector3.Right * Aside) * size, way = at - rest;
        float a = way.LengthSquared(), b = off.Dot(way), c = off.LengthSquared() - reach * reach, d = b * b - a * c;
        return rest + way * (d <= 0f ? 1f : Mathf.Clamp((-b - MathF.Sqrt(d)) / a, 0f, 1f));
    }

    /// <summary>The arm drawn from the drill's grip as it is now to the shoulder (<paramref name="t"/>: how far out it is), its elbow down and out.</summary>
    void DrawArm(float t, Vector3 shoulder)
    {
        bool on = _shown.Drawing == ToolDrawings.MiningDrill;
        if (_fore == null)
        {
            if (!on) return;
            foreach (MeshInstance3D m in new[] { _fore = GunHands.ArmPart("fore", Own), _upper = GunHands.ArmPart("upper", Own), _side = GunHands.ArmPart("side", Own) }) AddChild(m);
        }
        _fore.Visible = _upper.Visible = on;
        _side.Visible = on && t > 0f;
        if (!on) return;
        float size = _rig.Basis.Scale.X * HeldTool.InGlove.Basis.Scale.X, fore = Own.Forearm * size, upper = Own.UpperArm * size, whole = fore + upper;
        Vector3 wrist = _rig.Transform * (HeldTool.InGlove * GunHands.DrillWrist);
        // In the hand the arm goes back out of the view as every tool's does.
        Vector3 rest = wrist + (_rig.Transform * (HeldTool.InGlove * GunHands.ArmBack) - wrist).Normalized() * whole * 0.97f;
        Vector3 to = rest.Lerp(shoulder, t), line = to - wrist;
        float off = line.Length(), d = MathF.Min(off, whole * Straight);
        line /= off;
        to = wrist + line * d;
        // The elbow: where the two lengths meet, below the line between and out to the right.
        float along = (fore * fore - upper * upper + d * d) / (2f * d), aside = MathF.Sqrt(MathF.Max(0f, fore * fore - along * along));
        Vector3 pole = new(0.8f, -0.6f, 0f);
        pole = (pole - line * pole.Dot(line)).Normalized();
        Vector3 elbow = wrist + line * along + pole * aside;
        Place(_fore, wrist, elbow, size);
        Place(_upper, elbow, to, size);
        // The body behind the shoulder, to where the hips are.
        Vector3 up = Game.Camera.GlobalBasis.Inverse() * Game.Survivor.WorldUp(), back = Vector3.Right.Cross(up).Normalized(), hips = up * -Survivor.HipsBelowEye + back * 0.35f + Vector3.Right * Own.ShoulderW * 0.5f;
        if ((to - hips).Dot(up) < 0.3f) hips += up * ((to - hips).Dot(up) - 0.3f); // (the knees bend)
        Place(_side, to, hips, size);
        Arm = (wrist.DistanceTo(elbow), elbow.DistanceTo(to), whole, off - d, t > 0f ? to.DistanceTo(up * -ShoulderBelowEye + Vector3.Right * Own.ShoulderW) : 0f);
    }

    static void Place(MeshInstance3D part, Vector3 from, Vector3 to, float size) =>
        part.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, (to - from).Normalized())).Scaled(Vector3.One * size), from);
}
