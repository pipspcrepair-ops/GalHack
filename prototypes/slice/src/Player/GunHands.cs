using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Slice.Arms;
using Wildlife;

namespace Slice.Player;

/// <summary>
/// The sleeper's own two hands on each drawn gun (<see cref="GunDrawings"/>), and the right one on each drawn tool (<see cref="ToolDrawings"/>), in the gun's frame: the right on its grip with a finger
/// on the trigger, the left on the fore-end, slide or foregrip of a gun that takes two; a bow has the left on its riser and the
/// right on its string (how each is held: <see cref="GunHolds"/>). Gloves and sleeves as on the bare rig (<see cref="Hands"/>), at a hand's own size beside the gun's.
/// </summary>
public static class GunHands
{
    /// <summary>Does this gun or tool have hands drawn on it?</summary>
    public static bool Has(string id) => GunDrawings.Has(id) || ToolDrawings.Has(id);

    /// <summary>Every place a hand holds this gun, in the gun's frame, m: on the thing itself, where the hand closes.</summary>
    public static IReadOnlyList<(string What, Vector3 At)> HeldAt(string id)
    {
        GunHold h = GunHolds.Of(id);
        var held = new List<(string, Vector3)>
        {
            h.Right switch
            {
                HandWay.Palm => ("underside", new Vector3(0f, h.Y, 0f) * GunMesher.Tenth),
                HandWay.String => ("string", new Vector3(0f, 0.042f, 0.15f)),
                _ => ("grip", new Vector3(0f, -0.055f, 0.016f)),
            },
        };
        if (h.Left == HandWay.Under) held.Add((h.At, new Vector3(0f, h.Y + 0.05f, -h.F) * GunMesher.Tenth));
        else if (h.Left != HandWay.None) held.Add((h.At, new Vector3(0f, h.Y - 0.5f, -h.F) * GunMesher.Tenth));
        return held;
    }

    static readonly GunStuff Glove = new("2b2d42", "1d1f30") { Edge = "4b4e68", Bump = 0.2f, Grain = 6f, Rough = 0.8f }, Sleeve = new("e85d04", "cf5204") { Edge = "ff8a3a", Bump = 0.15f, Grain = 5f, Rough = 0.7f };

    /// <summary>The wrist of the hand on a drill's grip, and where its arm goes back to, out of the view, in the tool's frame, m.</summary>
    public static readonly Vector3 DrillWrist = new Vector3(0.32f, -0.58f, 0.68f) * GunMesher.Tenth, ArmBack = new Vector3(0.45f, -2.4f, 5.6f) * GunMesher.Tenth;

    /// <summary>
    /// A part of the arm that holds the mining drill to its work (<see cref="Hands.Arm"/>), at the size of the body it is of, standing up from its near end: the
    /// forearm from the wrist to the elbow, the upper arm on to the shoulder, and the side of the body from there toward the hips.
    /// </summary>
    public static MeshInstance3D ArmPart(string part, Wildlife.Figure of)
    {
        var g = new GunMesher(true);
        float fore = of.Forearm / GunMesher.Tenth, upper = of.UpperArm / GunMesher.Tenth, trunk = of.Torso * 0.85f / GunMesher.Tenth;
        switch (part)
        {
            case "fore":
                g.Turned(Glove, (0.36f, -0.25f), (0.44f, 0f), (0.46f, 0.8f));
                g.Turned(Sleeve, (0.44f, 0.62f), (0.54f, 0.64f), (0.58f, 0.72f), (0.58f, 0.92f), (0.53f, 1f), (0.62f, fore * 0.7f), (0.6f, fore), (0.42f, fore + 0.42f), (0f, fore + 0.58f));
                break;
            case "upper":
                g.Turned(Sleeve, (0f, -0.58f), (0.42f, -0.42f), (0.6f, 0f), (0.68f, upper * 0.45f), (0.76f, upper), (0.56f, upper + 0.55f), (0f, upper + 0.78f));
                break;
            default:
                g.Group(Vector3.Zero, () => g.Turned(Sleeve, (0f, -1.05f), (0.7f, -0.8f), (1.15f, -0.1f), (1.3f, 1f), (1.2f, trunk * 0.7f), (1.15f, trunk), (0f, trunk + 0.1f)), new(-0.7f, 0f, 0f));
                break;
        }
        return new MeshInstance3D { Name = part, Mesh = g.Done().Body, MaterialOverride = GunFinish.Held, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    /// <summary>The hands on a gun, to be set where the gun itself is.</summary>
    public static MeshInstance3D Build(string id)
    {
        var g = new GunMesher(true);
        GunStuff glove = Glove, sleeve = Sleeve;

        // A sleeved arm from the wrist to out of the view, its cuff over the glove.
        void Arm(Vector3 wrist, Vector3 elbow)
        {
            if (id == ToolDrawings.MiningDrill) return; // (its own arm, that goes out with it: Hands.Arm)
            Vector3 along = (elbow - wrist).Normalized();
            float far = wrist.DistanceTo(elbow);
            Basis way = new(new Quaternion(Vector3.Up, along));
            g.Group(way.GetEuler() * (180f / MathF.PI), () =>
            {
                g.Turned(glove, (0.36f, -0.25f), (0.44f, 0f), (0.46f, 0.8f));
                g.Turned(sleeve, (0.44f, 0.62f), (0.54f, 0.64f), (0.58f, 0.72f), (0.58f, 0.92f), (0.53f, 1f), (0.78f, far), (0f, far));
            }, wrist);
        }
        static Vector3 At(float x, float y, float f) => new(x, y, -f);

        // A fist round an upright grip, seen from above: its back on the side s (1 the right hand), its fingers round the front.
        void Fist(float s, Func<float, float> front, Func<float, float> back, float half, float top, bool trigger, Vector3 elbow)
        {
            for (int i = 0; i < 4; i++)
            {
                float r = i == 3 ? 0.125f : 0.14f, y = top - 0.15f - i * 0.265f, f = front(y) + r * 0.7f, b = back(y), x = half + r * 0.75f;
                if (i == 0 && trigger) g.Tube(glove, r * 0.9f, (s * (x + 0.12f), y, b + 0.1f), (s * (x + 0.03f), y + 0.05f, front(y) + 0.02f), (s * 0.13f, y + 0.02f, front(y) + 0.14f), (s * 0.02f, y, front(y) + 0.1f));
                else g.Tube(glove, r, (s * (x + 0.16f), y + 0.03f, b + 0.1f), (s * (x + 0.05f), y, f), (0f, y - 0.01f, f + 0.03f), (-s * x, y - 0.02f, f - 0.06f), (-s * (x - 0.02f), y - 0.03f, b + 0.16f));
            }
            float mid = top - 0.55f, heel = back(mid);
            // The back of the hand along that side, its heel behind the grip, and the thumb over to the other side.
            g.Slab(glove, g.Soft(0.18f, (back(top - 0.05f) - 0.3f, top - 0.02f), (back(top - 0.05f) + 0.22f, top - 0.02f), (back(top - 1.05f) + 0.2f, top - 1.06f), (back(top - 1.05f) - 0.22f, top - 1.02f)),
                s > 0f ? half + 0.02f : -half - 0.38f, s > 0f ? half + 0.38f : -half - 0.02f, 0.1f);
            g.Slab(glove, g.Soft(0.14f, (back(top - 0.1f) - 0.34f, top - 0.04f), (back(top - 0.1f) + 0.02f, top - 0.04f), (back(top - 0.9f) + 0.02f, top - 0.95f), (back(top - 0.9f) - 0.26f, top - 0.9f)),
                s > 0f ? -half * 0.7f : -half - 0.3f, s > 0f ? half + 0.3f : half * 0.7f, 0.1f);
            g.Tube(glove, 0.15f, (s * half * 0.6f, top - 0.18f, back(top) - 0.24f), (-s * (half + 0.02f), top - 0.12f, back(top) - 0.12f), (-s * (half + 0.12f), top - 0.1f, back(top) + 0.2f), (-s * (half + 0.06f), top - 0.09f, front(top) + 0.05f));
            Arm(At(s * (half + 0.12f), mid - 0.05f, heel - 0.35f), elbow);
        }

        // A left hand under a fore-end: palm up, its fingers round the far side, its thumb along the near one.
        void Under(GunHold h, Vector3 elbow)
        {
            float w = h.Wide, y = h.Y;
            for (int i = 0; i < 4; i++)
            {
                float f = h.F + 0.42f - i * 0.28f, r = i == 3 ? 0.125f : 0.14f;
                g.Tube(glove, r, (-w * 0.3f, y - 0.2f, f), (w * 0.6f, y - 0.17f, f), (w + 0.16f, y - 0.08f, f), (w + 0.14f, y + h.High * 0.6f, f - 0.02f), (w + 0.09f, y + h.High, f - 0.03f));
            }
            g.Slab(glove, g.Soft(0.16f, (h.F - 0.62f, y - 0.36f), (h.F + 0.5f, y - 0.36f), (h.F + 0.54f, y - 0.02f), (h.F - 0.6f, y - 0.02f)), -w - 0.2f, w * 0.55f, 0.1f);
            g.Tube(glove, 0.15f, (-w - 0.02f, y - 0.2f, h.F - 0.45f), (-w - 0.17f, y + 0.06f, h.F - 0.2f), (-w - 0.13f, y + 0.24f, h.F + 0.2f), (-w - 0.1f, y + 0.28f, h.F + 0.45f));
            Arm(At(-w - 0.12f, y - 0.24f, h.F - 0.6f), elbow);
        }

        Vector3 right = ArmBack / GunMesher.Tenth, left = At(-7.0f, -4.4f, -1.0f);
        GunHold hold = GunHolds.Of(id);
        if (hold.Right == HandWay.Palm)
        {
            // Lying on the open palm, the fingers' ends up before it.
            for (int i = 0; i < 4; i++) g.Tube(glove, i == 3 ? 0.125f : 0.14f, (0.42f - i * 0.28f, -0.4f, 0.1f), (0.44f - i * 0.29f, -0.4f, 0.62f), (0.44f - i * 0.29f, -0.26f, 0.86f), (0.43f - i * 0.285f, 0.02f, 0.84f));
            g.Slab(glove, g.Soft(0.16f, (-0.75f, -0.6f), (0.3f, -0.56f), (0.32f, -0.3f), (-0.7f, -0.3f)), -0.56f, 0.56f, 0.1f);
            g.Tube(glove, 0.15f, (-0.42f, -0.42f, -0.4f), (-0.74f, -0.3f, -0.1f), (-0.8f, -0.04f, 0.16f), (-0.76f, 0.06f, 0.36f));
            Arm(At(0.1f, -0.5f, -0.8f), right);
        }
        else if (hold.Right == HandWay.String)
        {
            // The right hand's three fingers round the string at the arrow's nock.
            Fist(1f, _ => -1.44f, _ => -1.58f, 0.04f, 0.72f, false, At(1.9f, -0.9f, -6.5f));
        }
        else Fist(1f, y => 0.228f + 0.294f * y, y => -0.158f + 0.328f * y, 0.2f, 0.02f, true, right);
        switch (hold.Left)
        {
            case HandWay.Under: Under(hold, left); break;
            case HandWay.Riser: Fist(-1f, _ => 0.32f, _ => -0.08f, 0.2f, 0.33f, false, At(-5.2f, -2.6f, -3.6f)); break;
            case HandWay.Post: Fist(-1f, _ => hold.F + 0.16f, _ => hold.F - 0.15f, hold.Wide, hold.Y, false, left); break;
        }
        return new MeshInstance3D { Name = "Hands", Mesh = g.Done().Body, MaterialOverride = GunFinish.Held, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }
}
