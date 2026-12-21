using System;
using System.Numerics;
using GalHack.Structures;

namespace GalHack.Items.Bridge;

/// <summary>
/// The bubble one shield generator throws round itself (F32): an ovaloid centred on it, a sphere or an oval along one of its craft's axes
/// as the generator is set (<see cref="ShieldShape"/>). It has its own hit points, takes what would cross it from outside, and grows
/// outward from its generator whenever it comes up.
/// </summary>
public sealed class ShieldBubble
{
    /// <summary>Its generator's anchor cell, and that tier's figures.</summary>
    public Int3 Cell { get; }
    public ShieldBlock Block { get; }

    /// <summary>Its middle (its generator's), in its structure's frame, and its three half lengths at full size, metres.</summary>
    public Vector3 Centre { get; }
    public Vector3 Full { get; }

    /// <summary>Its shape, as its generator is set.</summary>
    public ShieldShape Shape { get; }

    /// <summary>
    /// It burst (<see cref="StructurePower.Fry"/>: its edge met another's, or it was shot to nothing), as against going down switched off
    /// or without power: what is drawn of it flashes and is gone (owner, 21 Dec: "we want it frying to be obvious").
    /// </summary>
    public bool Fried { get; internal set; }

    /// <summary>Its hit points' share of its most, 0 to 1.</summary>
    public double Health => Block.Hp > 0 ? Math.Clamp(Hp / Block.Hp, 0, 1) : 0;

    public double Hp { get; internal set; }

    /// <summary>The share of its grow time gone, 0 to 1. Its size follows <see cref="Size"/>.</summary>
    public double Grown { get; internal set; }

    /// <summary>The share of its full size it stands at: fast at first, slowing to its full size on a curve (owner, 21 Dec: "shields
    /// growth should start fast and end slow, on a curve"), an ease-out, 1 - (1 - grown)³.</summary>
    public double Size => 1 - Math.Pow(1 - Math.Clamp(Grown, 0, 1), 3);

    /// <summary>This tick, refilling.</summary>
    public bool Recharging { get; internal set; }

    /// <summary>Holding, with points left: it takes hits, and is there to touch.</summary>
    public bool Up => Hp > 0 && Grown > 0;

    /// <summary>Its half lengths as it stands now, metres.</summary>
    public Vector3 Half => Full * (float)Size;

    internal ShieldBubble(Int3 cell, in ShieldBlock block, Vector3 centre, double across, ShieldShape shape)
    {
        (Cell, Block, Centre, Shape) = (cell, block, centre, shape);
        Full = ShieldShapes.Half(shape, (float)block.Reach, (float)across);
    }
}

/// <summary>An ovaloid where it stands in a world: its middle, its turn and its half lengths, metres.</summary>
public readonly record struct Ovaloid(Vector3 Centre, Quaternion Turn, Vector3 Half)
{
    /// <summary>A world point as it would be with the ovaloid a ball one metre in radius at nothing: inside under a length of 1.</summary>
    public Vector3 Unit(Vector3 point) => Vector3.Transform(point - Centre, Quaternion.Conjugate(Turn)) / Half;

    public bool Holds(Vector3 point) => Unit(point).LengthSquared() < 1f;

    /// <summary>Does one of the two lie wholly inside the other: their surfaces apart, and either's middle inside the other?</summary>
    public bool Nested(in Ovaloid other) => !Meets(other) && (Holds(other.Centre) || other.Holds(Centre));

    /// <summary>The way straight out of it at a world point on it.</summary>
    public Vector3 Out(Vector3 point) => Vector3.Normalize(Vector3.Transform(Unit(point) / Half, Turn));

    /// <summary>How far a point outside is from it, metres (0 inside): its own distance to first order, exact on it and for a ball.</summary>
    public float Away(Vector3 point)
    {
        Vector3 u = Unit(point);
        float k = u.Length();
        return k <= 1f ? 0f : k * (k - 1f) / (u / Half).Length();
    }

    /// <summary>The share of the way from one point to another where a line goes into it from outside, if it does.</summary>
    public bool Enters(Vector3 from, Vector3 to, out float share)
    {
        Vector3 a = Unit(from), d = Unit(to) - a;
        float aa = Vector3.Dot(d, d), b = Vector3.Dot(a, d), c = Vector3.Dot(a, a) - 1f, disc = b * b - aa * c;
        share = 0f;
        if (c < 0f || b >= 0f || disc < 0f || aa < 1e-12f) return false; // inside already, going away, or past it
        share = (-b - MathF.Sqrt(disc)) / aa;
        return share <= 1f;
    }

    /// <summary>
    /// Do two ovaloids' surfaces meet: not clear of each other, and neither wholly inside the other (owner, 14 Dec: "Only when edges meet.")?
    /// Seen where this one is a ball of radius 1, the other's nearest and farthest points from its middle lie either side of 1.
    /// </summary>
    public bool Meets(in Ovaloid other)
    {
        float far = MathF.Max(Half.X, MathF.Max(Half.Y, Half.Z)) + MathF.Max(other.Half.X, MathF.Max(other.Half.Y, other.Half.Z));
        if (Vector3.DistanceSquared(Centre, other.Centre) > far * far) return false;
        Vector3 c = Unit(other.Centre);
        Vector3 x = Unit(other.Centre + Vector3.Transform(new Vector3(other.Half.X, 0, 0), other.Turn)) - c;
        Vector3 y = Unit(other.Centre + Vector3.Transform(new Vector3(0, other.Half.Y, 0), other.Turn)) - c;
        Vector3 z = Unit(other.Centre + Vector3.Transform(new Vector3(0, 0, other.Half.Z), other.Turn)) - c;
        // |c + M u| over every unit u, M's columns x, y and z: its turning points are where (MᵀM - λ)u = -Mᵀc, the farthest at the
        // greatest λ and the nearest at the least. Found along MᵀM's own axes.
        Span<double> e = stackalloc double[3], b = stackalloc double[3];
        Axes(x, y, z, c, e, b);
        return Reach(e, b, c, farthest: false) <= 1 && Reach(e, b, c, farthest: true) >= 1;
    }

    /// <summary>The square of the nearest or the farthest distance.</summary>
    static double Reach(ReadOnlySpan<double> e, ReadOnlySpan<double> b, Vector3 c, bool farthest)
    {
        // Past every axis's own length the sum of squares falls from endless to nothing: one place where it is 1.
        double size = Math.Sqrt(b[0] * b[0] + b[1] * b[1] + b[2] * b[2]), sign = farthest ? 1 : -1;
        double edge = farthest ? Math.Max(e[0], Math.Max(e[1], e[2])) : Math.Min(e[0], Math.Min(e[1], e[2]));
        double lo = 0, hi = size * 2 + 1e-9;
        for (int i = 0; i < 60; i++)
        {
            double mid = (lo + hi) * 0.5, sum = 0;
            for (int k = 0; k < 3; k++)
            {
                double u = b[k] / (edge + sign * mid - e[k]);
                sum += u * u;
            }
            if (sum > 1) lo = mid;
            else hi = mid;
        }
        double l = edge + sign * hi, at = Vector3.Dot(c, c);
        for (int k = 0; k < 3; k++)
        {
            double u = b[k] / (l - e[k]);
            at += 2 * b[k] * u + e[k] * u * u;
        }
        return at;
    }

    /// <summary>MᵀM's own axes by Jacobi's turns: its values along them, and Mᵀc's share of each (never quite nothing, so every turning point is found).</summary>
    static void Axes(Vector3 x, Vector3 y, Vector3 z, Vector3 c, Span<double> e, Span<double> b)
    {
        double[,] a =
        {
            { Vector3.Dot(x, x), Vector3.Dot(x, y), Vector3.Dot(x, z) },
            { Vector3.Dot(x, y), Vector3.Dot(y, y), Vector3.Dot(y, z) },
            { Vector3.Dot(x, z), Vector3.Dot(y, z), Vector3.Dot(z, z) },
        };
        (b[0], b[1], b[2]) = (Vector3.Dot(x, c), Vector3.Dot(y, c), Vector3.Dot(z, c));
        for (int sweep = 0; sweep < 8; sweep++)
            for (int p = 0; p < 2; p++)
                for (int q = p + 1; q < 3; q++)
                {
                    if (Math.Abs(a[p, q]) < 1e-14) continue;
                    double turn = 0.5 * Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]), co = Math.Cos(turn), si = Math.Sin(turn);
                    for (int k = 0; k < 3; k++) (a[k, p], a[k, q]) = (co * a[k, p] - si * a[k, q], si * a[k, p] + co * a[k, q]);
                    for (int k = 0; k < 3; k++) (a[p, k], a[q, k]) = (co * a[p, k] - si * a[q, k], si * a[p, k] + co * a[q, k]);
                    (b[p], b[q]) = (co * b[p] - si * b[q], si * b[p] + co * b[q]);
                }
        for (int k = 0; k < 3; k++)
        {
            e[k] = a[k, k];
            if (Math.Abs(b[k]) < 1e-9) b[k] = 1e-9;
        }
    }
}
