using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GalHack.Structures;

namespace BlockBuilding;

/// <summary>A device's sides read back from the parts it draws (F8): its recesses, and how deep each side lies over its whole face.</summary>
public static class SideReading
{
    /// <summary>A recess as drawn: its side, and the box round it in metres from the block's corner.</summary>
    public readonly record struct Cut(Dir On, Vector3 Min, Vector3 Max);

    static Vector3 Metres(BlockType t, Vector3 p) => (p + new Vector3(0.5f)) * t.Size.ToVector3();

    /// <summary>Every recess of a look: each window in a side of the block, as deep as the walls round it go. What is wrong with one (no wall at an edge, no back) goes in <paramref name="faults"/>.</summary>
    public static List<Cut> Recesses(BlockType t, List<string> faults)
    {
        var all = new List<Cut>();
        foreach (Dir d in Dirs.All)
        {
            var on = t.Detail.Where(p => p.Mount == d).ToList();
            var faces = on.Where(p => !p.Window).SelectMany(p => p.Polygons).ToList();
            foreach (Polygon mouth in on.Where(p => p.Window).SelectMany(p => p.Polygons))
            {
                static bool Has(Polygon p, Vector3 at) => p.Points.Any(q => Vector3.DistanceSquared(q, at) < 1e-9f);
                int n = mouth.Points.Length, walls = 0;
                float deep = 0;
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = mouth.Points[i], b = mouth.Points[(i + 1) % n];
                    if (faces.FirstOrDefault(p => p.Points.Length == 4 && Has(p, a) && Has(p, b) && MathF.Abs(Vector3.Dot(p.Normal, d.Normal())) < 1e-3f) is not Polygon wall) continue;
                    walls++;
                    deep = MathF.Max(deep, wall.Points.Max(q => Vector3.Dot(a - q, d.Normal())));
                }
                var floor = mouth.Points.Select(q => q - d.Normal() * deep).ToArray();
                if (walls < n || deep <= 0 || !faces.Any(p => floor.All(q => Has(p, q)))) faults.Add($"{d} open at {walls} of {n} walls or its back");
                var box = mouth.Points.Concat(floor).Select(q => Metres(t, q)).ToList();
                all.Add(new Cut(d, box.Aggregate(Vector3.Min), box.Aggregate(Vector3.Max)));
            }
        }
        return all;
    }

    /// <summary>The sides a piece of which lies outside every recess of its side, over 1 mm: behind a back or past a wall, where it could come out in another.</summary>
    public static List<Dir> Strays(BlockType t, List<Cut> cuts)
    {
        const float e = 1e-3f;
        bool In(Cut c, Vector3 p) => p.X > c.Min.X - e && p.Y > c.Min.Y - e && p.Z > c.Min.Z - e && p.X < c.Max.X + e && p.Y < c.Max.Y + e && p.Z < c.Max.Z + e;
        return Dirs.All.Where(d => cuts.Any(c => c.On == d) && t.Detail.Where(p => p.Mount == d && !p.Window).SelectMany(p => p.Polygons)
            .Any(q => q.Points.Any(v => Vector3.Dot(v, d.Normal()) < 0.5f - 1e-4f) && !cuts.Any(c => c.On == d && q.Points.All(v => In(c, Metres(t, v)))))).ToList();
    }

    /// <summary>How deep a side lies (metres in from it), over a grid of <paramref name="n"/> by n points of its whole face, rows up from its foot: in a recess what is in it, elsewhere the block's own body (infinite, where there is none).</summary>
    public static float[,] Depths(BlockType t, Dir d, int n)
    {
        int axis = d.Axis(), ua = (axis + 1) % 3, va = (axis + 2) % 3;
        var deep = new float[n, n];
        var mouths = new List<Polygon>();
        var pieces = new List<Polygon>();
        bool aims = t.Parts.Any(p => p.Motion is { Kind: MotionKind.Yaw }); // a turret's mount and head are alike round it: its sides are told by what is let into them
        var body = t.Parts.Where(p => p.Shows(default) && (d.Axis() == 1 || !aims)).SelectMany(p => p.Polygons).Where(q => Vector3.Dot(q.Normal, d.Normal()) > 0.05f).ToList();
        foreach (Part p in t.Detail.Where(p => p.Mount == d || p.Mount == null)) (p.Window ? mouths : pieces).AddRange(p.Polygons.Where(q => Vector3.Dot(q.Normal, d.Normal()) > 0.05f));
        static float Get(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;
        bool Over(Polygon p, float u, float v)
        {
            int side = 0;
            for (int i = 0; i < p.Points.Length; i++)
            {
                Vector3 a = p.Points[i], b = p.Points[(i + 1) % p.Points.Length];
                float c = (Get(b, ua) - Get(a, ua)) * (v - Get(a, va)) - (Get(b, va) - Get(a, va)) * (u - Get(a, ua));
                if (MathF.Abs(c) < 1e-9f) continue;
                if (side != 0 && MathF.Sign(c) != side) return false;
                side = MathF.Sign(c);
            }
            return side != 0;
        }
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                float u = (i + 0.5f) / n - 0.5f, v = (j + 0.5f) / n - 0.5f;
                bool cut = mouths.Any(m => Over(m, u, v));
                float top = float.PositiveInfinity; // nothing there: open air
                foreach (Polygon p in cut ? pieces : body)
                {
                    if (!Over(p, u, v)) continue;
                    // Where the line into the side at (u, v) meets its plane.
                    float off = Vector3.Dot(p.Points[0], p.Normal) - Get(p.Normal, ua) * u - Get(p.Normal, va) * v, at = off / Get(p.Normal, axis);
                    top = MathF.Min(top, (0.5f - at * d.Sign()) * Get(t.Size.ToVector3(), axis));
                }
                deep[j, i] = top;
            }
        return deep;
    }

    /// <summary>The share of one side's shape, the air round an open frame left out, that lies elsewhere than the other's (over <paramref name="apart"/> metres), turned or mirrored whichever way brings them closest: 0, a copy.</summary>
    public static float Unlike(float[,] a, float[,] b, float apart = 0.03f)
    {
        int n = a.GetLength(0);
        float least = 1;
        for (int way = 0; way < 8; way++)
        {
            int off = 0, seen = 0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    int x = (way & 1) == 0 ? i : n - 1 - i, y = (way & 2) == 0 ? j : n - 1 - j;
                    if ((way & 4) != 0) (x, y) = (y, x);
                    if (float.IsInfinity(a[i, j]) && float.IsInfinity(b[x, y])) continue;
                    seen++;
                    if (MathF.Abs(a[i, j] - b[x, y]) > apart) off++;
                }
            least = MathF.Min(least, off / (float)Math.Max(1, seen));
        }
        return least;
    }
}
