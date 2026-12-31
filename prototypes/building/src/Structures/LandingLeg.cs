using System;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>The stiff bodies a landing leg is made of. Nothing in it stretches: each only turns, and is carried by the one before it.</summary>
public enum Limb { Thigh, Shin, Barrel, Rod, Hub, Shoe }

/// <summary>How a gear block's leg stands: how far it is out, m, and which way what it stands on faces, in its structure's frame.</summary>
public readonly record struct LegStand(float Out, Vector3 Up)
{
    public static readonly LegStand Folded = new(0f, Vector3.UnitY);

    public static LegStand Between(in LegStand a, in LegStand b, float t) => a == b ? b : new(a.Out + (b.Out - a.Out) * t, Vector3.Lerp(a.Up, b.Up, t));
}

/// <summary>
/// Where a leg's limbs are, as the shader takes them (<see cref="Presentation.BlockMaterials"/>): the thigh's, the shin's and the ram's turn about the way
/// across the block from where each lies folded, the shoe's two turns (along the leg, then to its side), radians, and how far its ankle has come down, m.
/// </summary>
public readonly record struct LegPose(float Thigh, float Shin, float Ram, float Along, float Aside, float Down);

/// <summary>
/// One size of landing gear, block and leg as one machine (owner, 31 Dec): a plated thigh folds out of the housing about the hip pin at its back, the
/// shin folds back from the knee at its front, and the shoe hangs from the ankle under the block's middle, so its sole goes straight down. A ram pushes the thigh.
/// Folded, all of it is in the block and the shoe shuts it from under. Places are (z, y) m from the middle of the block's underside, -z its front.
/// It is drawn by <see cref="Looks"/> from these, and stood by them; how far a leg reaches and where a craft rests is the physics' own.
/// </summary>
public sealed class LandingLeg
{
    /// <summary>The block's width and length, and how far its leg reaches, m (vessel-parts.json's legLength).</summary>
    public float Width { get; private init; }
    public float Length { get; private init; }
    public float Reach { get; private init; }

    /// <summary>Folded: the hip's pin, the knee's, the ankle's, the ram's upper end and its pin on the thigh.</summary>
    public Vector2 Hip { get; private init; }
    public Vector2 Knee { get; private init; }
    public float Ankle { get; private init; }
    public Vector2 AnklePin => new(0f, Ankle);
    public Vector2 RamTop => new(-Length * 0.25f, 0.77f);
    /// <summary>How far down the thigh the ram's pin is, a share of it.</summary>
    public float RamAt { get; private init; }
    public Vector2 RamPin => Vector2.Lerp(Hip, Knee, RamAt);

    /// <summary>How far out it must be before its shoe turns all it can, m: nearer, it would meet its housing.</summary>
    public float Clears { get; private init; }

    /// <summary>The most its shoe turns to lie on the ground: 15 degrees.</summary>
    public const float Turns = MathF.PI / 12f;

    /// <summary>Big gear settles at the end of its way out (owner, 21 Dec): this far past, and back, m. Its leg is long enough for it.</summary>
    public float Settles { get; private init; }

    public static readonly LandingLeg Standard = new() { Width = 1, Length = 2, Reach = 1.4f, Hip = new(0.72f, 0.60f), Knee = new(-0.72f, 0.52f), Ankle = 0.25f, RamAt = 0.40f, Clears = 0.25f };
    public static readonly LandingLeg Heavy = new() { Width = 2, Length = 2, Reach = 1.4f, Hip = new(0.70f, 0.59f), Knee = new(-0.69f, 0.52f), Ankle = 0.32f, RamAt = 0.40f, Clears = 0.40f, Settles = 0.02f };
    public static readonly LandingLeg Long = new() { Width = 2, Length = 4, Reach = 4f, Hip = new(1.62f, 0.59f), Knee = new(-1.62f, 0.51f), Ankle = 0.35f, RamAt = 0.36f, Clears = 0.85f, Settles = 0.02f };

    /// <summary>The leg of a gear block so wide and so long.</summary>
    public static LandingLeg Of(float width, float length) => width < 1.5f ? Standard : length < 3f ? Heavy : Long;

    /// <summary>
    /// Which way the shoe faces, this far out over ground that faces <paramref name="up"/> (both in the block's own frame): the ground's way, 15 degrees at
    /// most, less while the shoe is still at its housing, and flat when it is folded into it.
    /// </summary>
    public Vector3 ShoeUp(float reach, Vector3 up)
    {
        up = Vector3.Normalize(up);
        float aside = MathF.Sqrt(up.X * up.X + up.Z * up.Z), lean = MathF.Min(MathF.Atan2(aside, up.Y), Turns * Math.Clamp(reach / Clears, 0f, 1f));
        return aside < 1e-5f || lean < 1e-5f ? Vector3.UnitY : new(up.X / aside * MathF.Sin(lean), MathF.Cos(lean), up.Z / aside * MathF.Sin(lean));
    }

    /// <summary>Where its limbs are this far out, its shoe on ground that faces <paramref name="up"/> in the block's own frame. The sole goes through the point straight under the block's middle, however it lies.</summary>
    public LegPose At(float reach, Vector3 up)
    {
        Vector3 n = ShoeUp(reach, up);
        var ankle = new Vector2(0f, Ankle / n.Y - reach);
        Vector2 knee = KneeAt(ankle);
        float thigh = Turn(Knee - Hip, knee - Hip);
        Vector2 pin = Hip + Vector2.Normalize(knee - Hip) * Vector2.Distance(Hip, RamPin);
        return new(thigh, Turn(AnklePin - Knee, ankle - knee), Turn(RamPin - RamTop, pin - RamTop), MathF.Atan2(n.Z, n.Y), -MathF.Asin(n.X), Ankle - ankle.Y);
    }

    /// <summary>The knee between its hip and an ankle here: of the two places both arms reach, the one to the front.</summary>
    Vector2 KneeAt(Vector2 ankle)
    {
        float a = Vector2.Distance(Hip, Knee), b = Vector2.Distance(Knee, AnklePin), d = Vector2.Distance(Hip, ankle);
        Vector2 u = (ankle - Hip) / d;
        float t = (a * a - b * b + d * d) / (2f * d), h = MathF.Sqrt(MathF.Max(a * a - t * t, 0f));
        Vector2 on = Hip + u * t, off = new(-u.Y * h, u.X * h);
        return on.X + off.X < on.X - off.X ? on + off : on - off;
    }

    /// <summary>The turn about the way across the block (+x) that brings one way in its (z, y) plane to another, the short way round.</summary>
    static float Turn(Vector2 from, Vector2 to) => MathF.Atan2(from.Y * to.X - from.X * to.Y, Vector2.Dot(from, to));

    /// <summary>What a limb turns about where it lies folded, and how far from the hip the thigh carries that (nought: the thigh doesn't), in the block's frame from the middle of its underside.</summary>
    public (Vector3 Pivot, Vector3 Arm) Hangs(Limb limb)
    {
        static Vector3 At(Vector2 p) => new(0f, p.Y, p.X);
        return limb switch
        {
            Limb.Thigh => (At(Hip), default),
            Limb.Shin => (At(Knee), At(Knee - Hip)),
            Limb.Barrel => (At(RamTop), default),
            Limb.Rod => (At(RamPin), At(RamPin - Hip)),
            _ => (At(AnklePin), default),
        };
    }

    /// <summary>A point of a limb, given where it lies folded, as the shader moves it (<see cref="LegPose"/>): the block's frame, from the middle of its underside.</summary>
    public Vector3 Moved(Limb limb, Vector3 p, in LegPose pose)
    {
        var (pivot, arm) = Hangs(limb);
        static Vector3 About(Vector3 v, Vector3 axis, float a) => Vector3.Transform(v, Quaternion.CreateFromAxisAngle(axis, a));
        Vector3 q = p - pivot, to = About(arm, Vector3.UnitX, pose.Thigh) - arm;
        if (limb == Limb.Shoe) q = About(q, Vector3.UnitZ, pose.Aside);
        if (limb is Limb.Hub or Limb.Shoe) to -= Vector3.UnitY * pose.Down;
        return pivot + to + About(q, Vector3.UnitX, limb switch { Limb.Thigh => pose.Thigh, Limb.Shin => pose.Shin, Limb.Barrel or Limb.Rod => pose.Ram, _ => pose.Along });
    }
}
