using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// Where a weapon may fire without meeting its own structure (owner, 12 Dec): a turret never tracks or fires into its own
/// structure, and a fixed gun's line of fire is checked clear of its own blocks when it is placed. A line is clear when, from a
/// turret's pivot or a fixed gun's muzzle, it runs out past the structure's furthest block meeting none of its blocks but the
/// weapon's own (the air round a turret's head is its own).
/// </summary>
public static class Arcs
{
    /// <summary>How finely the build preview works out a turret's arc: every 5° round its bearing and up its pitch.</summary>
    public const float Step = MathF.PI / 36;

    /// <summary>An aimed block's pivot (cells, the structure's frame) and the way its barrels point at a yaw and pitch.</summary>
    public static (Vector3 From, Vector3 Dir) Line(Structure s, Int3 anchor, in Block b, Aiming aim, float yaw, float pitch)
    {
        Mat3 m = Orientations.Matrix(b.Rot);
        Vector3 up = Vector3.Normalize(m.Apply(aim.Yaw.Axis)), front = m.Apply((s.LookOf(b).Front ?? Dir.NegZ).Normal());
        Vector3 level = front * MathF.Cos(yaw) + Vector3.Cross(up, front) * MathF.Sin(yaw);
        return (s.PointOf(anchor, b, aim.Pitch.Pivot), level * MathF.Cos(pitch) + up * MathF.Sin(pitch));
    }

    /// <summary>The yaw and pitch that point an aimed block's barrels along a direction (the structure's frame): <see cref="Line"/> the other way round.</summary>
    public static (float Yaw, float Pitch) Angles(Structure s, in Block b, Aiming aim, Vector3 dir)
    {
        Mat3 m = Orientations.Matrix(b.Rot);
        Vector3 up = Vector3.Normalize(m.Apply(aim.Yaw.Axis)), front = m.Apply((s.LookOf(b).Front ?? Dir.NegZ).Normal());
        float ahead = Vector3.Dot(dir, front), aside = Vector3.Dot(dir, Vector3.Cross(up, front));
        return (MathF.Atan2(aside, ahead), MathF.Atan2(Vector3.Dot(dir, up), MathF.Sqrt(ahead * ahead + aside * aside)));
    }

    /// <summary>Is the turret anchored here clear to aim at this yaw and pitch?</summary>
    public static bool Clear(Structure s, Int3 anchor, float yaw, float pitch)
    {
        if (!s.TryGet(anchor, out Block b) || Aiming.Of(s.LookOf(b)) is not Aiming aim) return false;
        var (from, dir) = Line(s, anchor, b, aim, yaw, pitch);
        return Clear(s, anchor, from, dir);
    }

    /// <summary>A fixed gun's line of fire, from its muzzle along its front: clear of its own structure?</summary>
    public static bool LineOfFire(Structure s, Int3 anchor, in Block b)
    {
        Vector3 front = Orientations.Matrix(b.Rot).Apply((s.LookOf(b).Front ?? Dir.NegZ).Normal());
        return Clear(s, anchor, s.PointOf(anchor, b, (s.LookOf(b).Front ?? Dir.NegZ).Normal() * 0.5f), front);
    }

    /// <summary>
    /// A turret's arc for the build preview, placed here or about to be: its pivot (cells) and each bearing (every <see cref="Step"/>)
    /// and pitch up its range, clear or not.
    /// </summary>
    public static List<(float Yaw, float Pitch, bool Clear)> Arc(Structure s, Int3 anchor, in Block b)
    {
        var arc = new List<(float, float, bool)>();
        if (Aiming.Of(s.LookOf(b)) is not Aiming aim) return arc;
        for (float yaw = 0; yaw < MathF.Tau - 1e-4f; yaw += Step)
            for (float pitch = aim.Least; pitch <= aim.Most + 1e-4f; pitch += Step)
            {
                var (from, dir) = Line(s, anchor, b, aim, yaw, pitch);
                arc.Add((yaw, pitch, Clear(s, anchor, from, dir)));
            }
        return arc;
    }

    /// <summary>Does a line ahead of a point go through a box, and from how far to how far (behind the point: less than none)?</summary>
    internal static bool Through(Vector3 from, Vector3 way, Vector3 min, Vector3 max, out float enters, out float leaves)
    {
        (enters, leaves) = (float.MinValue, float.MaxValue);
        for (int k = 0; k < 3; k++)
        {
            if (MathF.Abs(way[k]) < 1e-9f)
            {
                if (from[k] < min[k] || from[k] > max[k]) return false;
                continue;
            }
            float a = (min[k] - from[k]) / way[k], b = (max[k] - from[k]) / way[k];
            (enters, leaves) = (MathF.Max(enters, MathF.Min(a, b)), MathF.Min(leaves, MathF.Max(a, b)));
        }
        return leaves >= MathF.Max(0f, enters);
    }

    /// <summary>Does a line from a point run out past every block of the structure meeting none but the one anchored here?</summary>
    static bool Clear(Structure s, Int3 anchor, Vector3 from, Vector3 dir)
    {
        var (min, max) = s.Bounds();
        Vector3 lo = min.ToVector3() - new Vector3(0.5f), hi = max.ToVector3() + new Vector3(0.5f);
        for (float t = 0; t < 4096; t += 0.25f)
        {
            Vector3 p = from + dir * t;
            if (p.X < lo.X || p.Y < lo.Y || p.Z < lo.Z || p.X > hi.X || p.Y > hi.Y || p.Z > hi.Z) return true;
            if (s.TryGetBlock(Int3.Round(p), out Int3 at, out _) && at != anchor) return false;
        }
        return true;
    }
}
