using System;
using Godot;
using Slice.Items;

namespace Slice.Player;

/// <summary>
/// The arm that holds the mining drill to its work (owner, 29 Dec: "you need to make contact with the rocks"): the sleeper's own forearm and upper arm, at their
/// own lengths, bent at the elbow, and the shoulder and side of the body that leans in with them. The view stays where it is, and the shoulder comes in
/// just under its lower edge, so the arm runs out of the picture there.
/// </summary>
public partial class Hands
{
    /// <summary>The sleeper's own body, whose arm this is.</summary>
    static Wildlife.Figure Own => CharacterModel.Sleeper.Figure;

    /// <summary>From the drill's tip back to the wrist behind its grip, m, as it is made.</summary>
    static readonly float TipToWrist = ((HeldTool.TipAt - HeldTool.InGlove * GunHands.DrillWrist) / HeldTool.InGlove.Basis.Scale.X).Length();

    /// <summary>The share of its whole length the arm is out by when the body needn't lean, so the elbow stays bent; and the most it goes to.</summary>
    const float Bent = 0.93f, Straight = 0.995f;

    /// <summary>The share of an arm's reach within which the body stays upright; and how far past the view's edge the shoulder is kept, m.</summary>
    const float Near = 0.8f, Clear = 0.05f;

    /// <summary>Where the shoulder is with the body upright, m below the eye; and how far to the right of straight down it comes in to the work, rad.</summary>
    const float ShoulderBelowEye = 0.2f, Aside = 0.2f, AsideNear = 0.9f;

    MeshInstance3D _fore, _upper, _side;

    /// <summary>The drill's arm as it is drawn now (tests): its two lengths and the whole of the sleeper's own, at the size it is drawn; how far short of the shoulder the arm falls, m (none); and how far inside the view's edge the shoulder is, m (0: out of it).</summary>
    public (float Fore, float Upper, float Own, float Short, float Seen) Arm { get; private set; }

    /// <summary>The way the drill points and where the shoulder is, both in the view, to lay it on a point: upright where that is near enough, else an arm's length from the point and under the view's lower edge (within it only as far as the arm falls short). <paramref name="size"/>: how large the arm is drawn, 1 its own.</summary>
    Vector3 ShoulderFor(Vector3 contact, float size)
    {
        Vector3 up = Game.Camera.GlobalBasis.Inverse() * Game.Survivor.WorldUp(), rest = up * -ShoulderBelowEye + Vector3.Right * Own.ShoulderW;
        float arm = (Own.UpperArm + Own.Forearm) * size, reach = TipToWrist * size + arm * Bent;
        float off = rest.DistanceTo(contact), ahead = -contact.Z, edge = Mathf.Tan(Mathf.DegToRad(Game.Camera.Fov) * 0.5f);
        if (off <= reach * Near) return rest;
        // Round the point at arm's length, from straight back toward the eye down to where the view's edge is: reach * down * sin a = edge * (ahead - reach * cos a).
        // (Further to the side the nearer the work is, so the drill comes in across the view and its head is seen.)
        float aside = Mathf.Lerp(AsideNear, Aside, Mathf.SmoothStep(0.9f, 1.5f, ahead)), down = MathF.Cos(aside), whole = MathF.Sqrt(down * down + edge * edge), under = MathF.Asin(MathF.Min(1f, (edge * ahead + Clear * size) / (reach * whole))) - MathF.Atan2(edge, down);
        under = MathF.Max(under, 0.2f);
        Vector3 at = contact + reach * new Vector3(MathF.Sin(under) * MathF.Sin(aside), -MathF.Sin(under) * down, MathF.Cos(under));
        return rest.Lerp(at, Mathf.SmoothStep(reach * Near, reach, off));
    }

    /// <summary>The arm drawn from the drill's grip as it is now to the shoulder (<paramref name="t"/>: how far out it is), its elbow down and out.</summary>
    void DrawArm(float t, Vector3 shoulder)
    {
        bool on = _shown.Drawing == ToolDrawings.MiningDrill;
        if (_fore == null)
        {
            if (!on) return;
            foreach (MeshInstance3D m in new[] { _fore = GunHands.ArmPart("fore", Own), _upper = GunHands.ArmPart("upper", Own), _side = GunHands.ArmPart("side", Own) })
            {
                m.Layers = 1u << (Layer - 1);
                AddChild(m);
            }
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
        // The body from the shoulder on, down and back out of the view.
        Place(_side, to, to + new Vector3(0f, -1f, 0.35f), size);
        float edge = Mathf.Tan(Mathf.DegToRad(Game.Camera.Fov) * 0.5f) * MathF.Max(0f, -to.Z);
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        Arm = (wrist.DistanceTo(elbow), elbow.DistanceTo(to), whole, off - d, t > 0f ? MathF.Max(0f, MathF.Min(edge + to.Y, edge * screen.X / screen.Y - to.X)) : 0f);
    }

    static void Place(MeshInstance3D part, Vector3 from, Vector3 to, float size) =>
        part.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, (to - from).Normalized())).Scaled(Vector3.One * size), from);
}
