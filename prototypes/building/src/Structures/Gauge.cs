using System.Numerics;

namespace GalHack.Structures;

/// <summary>What a device's display can show: a figure its structure's own sim keeps, 0 to 1 (<see cref="Readouts"/>).</summary>
public enum Reading : byte { Charge, Output, Air, Shield, Warp, Fold }

/// <summary>
/// What a structure's displays read now (owner, 16 Dec: "The bars and such on units don't mean any thing right now, they're static"):
/// its bank's charge, its generators' output over their most, how much of its sealed rooms' air it keeps, its shield's strength and its
/// drives' spool-up, each 0 to 1; and whether its charge is low, which reads red.
/// </summary>
public readonly record struct Readouts(float Charge, float Output, float Air, float Shield, float Warp, float Fold, bool Low)
{
    /// <summary>All full: how a device is drawn that is part of no structure (its picture, a preview).</summary>
    public static readonly Readouts Full = new(1, 1, 1, 1, 1, 1, false);
}

/// <summary>A bar on a display: the reading it shows, and the share of it each point of the bar stands for (several bars can share one reading out between them).</summary>
public sealed record Gauge(Reading Shows, float Start, Vector3 Per)
{
    /// <summary>A bar from <paramref name="a"/> to <paramref name="b"/> (its block's own frame), showing the reading from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static Gauge Between(Reading shows, Vector3 a, Vector3 b, float from, float to)
    {
        Vector3 per = (b - a) * ((to - from) / (b - a).LengthSquared());
        return new(shows, from - Vector3.Dot(a, per), per);
    }

    /// <summary>The share of the reading a point of the bar stands for: lit while the reading is past it.</summary>
    public float At(Vector3 point) => Start + Vector3.Dot(point, Per);
}
