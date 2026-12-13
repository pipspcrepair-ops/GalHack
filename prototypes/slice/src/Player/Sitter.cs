using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using Wildlife;

namespace Slice.Player;

/// <summary>
/// How a body sits on a seat: its hips <see cref="Rise"/> m over the seat, its thighs, lying along the seat, let down past its
/// front edge by at most <see cref="Tilt"/> radians, as far as the feet need to reach the floor; and where they can't, its shins
/// hanging <see cref="Swing"/> radians forward of straight down, clear of the seat.
/// </summary>
public readonly record struct SitPose(float Rise, float Tilt, float Swing = 0f);

/// <summary>
/// A body that sits, measured from itself: its rig (its proportions, and the pose it takes) and what is drawn of it, piece by
/// piece. One rule seats any of them (<see cref="SitOn"/>), the sleeper or anyone of the world; each body's measures once.
/// </summary>
public sealed class Sitter
{
    /// <summary>The gap a seated body keeps off the seat under it and the backrest behind it, m: none of it passes into the seat.</summary>
    public const float Gap = 0.005f;

    /// <summary>How far a seated thigh tilts down from the seat at most, radians: the hip's reach.</summary>
    const float ThighLimit = MathF.PI / 4f;

    /// <summary>The pieces a seated body rests on: the body (its seat bone) and the thighs; its feet; and below the knees.</summary>
    static readonly string[] Underside = { "body", "leg0u", "leg1u" }, Soles = { "leg0f", "leg1f" }, Shins = { "leg0l", "leg1l", "leg0f", "leg1f" };

    public readonly HumanRig Rig;
    /// <summary>Each piece's triangles in the piece's own frame.</summary>
    readonly List<Vector3[]>[] _drawn;

    public Sitter(HumanRig rig, List<Vector3[]>[] drawn) => (Rig, _drawn) = (rig, drawn);

    Figure F => Rig.Species.Figure;

    /// <summary>Anyone of the world, drawn as the people are drawn (the pieces of their body, <see cref="PersonView"/>).</summary>
    public static Sitter Of(Species s) => People.GetValue(s, sp =>
    {
        var rig = new HumanRig(sp);
        return new Sitter(rig, rig.Layout.Pieces.Select(p => Faces(MeshBuilder.For(p), Transform3D.Identity).ToList()).ToArray());
    });
    static readonly ConditionalWeakTable<Species, Sitter> People = new();

    /// <summary>A mesh's triangles, carried by <paramref name="to"/>.</summary>
    public static IEnumerable<Vector3[]> Faces(Mesh mesh, Transform3D to)
    {
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            Vector3[] v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int n = index.Length > 0 ? index.Length : v.Length;
            for (int k = 0; k + 2 < n; k += 3)
                yield return index.Length > 0 ? new[] { to * v[index[k]], to * v[index[k + 1]], to * v[index[k + 2]] } : new[] { to * v[k], to * v[k + 1], to * v[k + 2] };
        }
    }

    /// <summary>Every triangle of the body as posed, in its own frame (feet at the origin, -Z ahead); only those of the named pieces if given.</summary>
    public List<Vector3[]> Triangles(string[] pieces = null)
    {
        var all = new List<Vector3[]>();
        var names = Rig.Layout.Pieces;
        for (int i = 0; i < _drawn.Length; i++)
            if (pieces == null || pieces.Contains(names[i].Name))
                foreach (Vector3[] t in _drawn[i]) all.Add(new[] { Rig.Pose[i] * t[0], Rig.Pose[i] * t[1], Rig.Pose[i] * t[2] });
        return all;
    }

    /// <summary>Where a piece is in the pose (its joint), in the body's frame.</summary>
    public Vector3 At(string piece) => Rig.Pose[Rig.Layout.Pieces.FindIndex(p => p.Name == piece)].Origin;

    /// <summary>How far the rig's feet go up under hips sitting <paramref name="rise"/> m over a seat <paramref name="drop"/> m over the floor (it sits them at the lower leg's height).</summary>
    public static float Lift(Figure f, float drop, float rise) => drop + rise - (f.LowerLeg + 0.05f);

    /// <summary>Poses the body sitting on a seat <paramref name="drop"/> m over the floor under its feet.</summary>
    public void Pose(float drop, SitPose pose)
    {
        Rig.Drive(new Gesture { Feet = Vector3.Up * Lift(F, drop, pose.Rise), Sit = 1f });
        Legs(Rig, F, pose.Tilt, pose.Swing);
    }

    /// <summary>
    /// The legs of a seated rig: each thigh lies along the seat from its hip, toward the foot the rig set, and pivots down past the
    /// seat's front edge (no further than <paramref name="limit"/>) until a shin hanging straight down from its knee reaches the
    /// floor. The shin then swings from the knee to put the foot flat on the floor; where it can't reach, it hangs from the knee,
    /// <paramref name="swing"/> radians forward of straight down.
    /// </summary>
    public static void Legs(HumanRig rig, Figure f, float limit, float swing)
    {
        Transform3D[] p = rig.Pose;
        var names = rig.Layout.Pieces;
        for (int side = 0; side < 2; side++)
        {
            int u = names.FindIndex(q => q.Name == $"leg{side}u"), l = names.FindIndex(q => q.Name == $"leg{side}l"), ft = names.FindIndex(q => q.Name == $"leg{side}f");
            if (u < 0 || l < 0 || ft < 0) continue;
            Vector3 hip = p[u].Origin, along = (p[ft].Origin - hip) with { Y = 0f };
            along = along.LengthSquared() > 1e-6f ? along.Normalized() : Vector3.Forward;
            float tilt = MathF.Min(MathF.Asin(Math.Clamp((hip.Y - f.Ankle - f.LowerLeg) / f.UpperLeg, 0f, 1f)), limit);
            Vector3 knee = hip + (along * MathF.Cos(tilt) + Vector3.Down * MathF.Sin(tilt)) * f.UpperLeg;
            float fall = knee.Y - f.Ankle;
            Vector3 ankle = fall <= f.LowerLeg ? knee + Vector3.Down * fall + along * MathF.Sqrt(f.LowerLeg * f.LowerLeg - fall * fall)
                : knee + (Vector3.Down * MathF.Cos(swing) + along * MathF.Sin(swing)) * f.LowerLeg;
            p[u] = Geo.Segment(hip, knee, Vector3.Right);
            p[l] = Geo.Segment(knee, ankle, Vector3.Right);
            p[ft] = new Transform3D(Basis.Identity, ankle);
        }
    }

    /// <summary>
    /// How far the body, seated with its hips <paramref name="rise"/> m over a seat, and what it wears (a pack), reaches behind its
    /// hips within a span across (<paramref name="x0"/> to <paramref name="x1"/>) and up from the seat (<paramref name="y0"/> to
    /// <paramref name="y1"/>), m, with <see cref="Gap"/> to spare: from its triangles, cut to the span. -infinity where none of it is.
    /// </summary>
    public float Behind(float x0, float x1, float y0, float y1, float rise)
    {
        const float drop = 0.45f;
        Pose(drop, new(rise, 0f));
        float back = float.NegativeInfinity;
        foreach (Vector3[] tri in Triangles())
            if (Clip(tri, (0, x0, 1f), (0, x1, -1f), (1, drop + y0, 1f), (1, drop + y1, -1f)) is { } poly) back = MathF.Max(back, poly.Max(v => v.Z));
        return back + Gap;
    }

    /// <summary>
    /// How the body sits on its seat, one rule for every seat and every body, posed on a seat <paramref name="drop"/> m over the
    /// floor under its feet. The thighs lie along the seat and pivot down over its front edge, as little as the feet need to reach
    /// the floor and no more than <see cref="ThighLimit"/>; at each tilt the hips rise until the body's own underside (seat bone
    /// and thighs, from its triangles) rests <see cref="Gap"/> over each part of <paramref name="seat"/> (the boxes whose top is
    /// the seat's, in the body's frame), so the thighs ride over that edge. Where the feet can't reach even then, the thighs lie
    /// along the seat and the feet hang clear.
    /// </summary>
    public SitPose SitOn(float drop, IReadOnlyList<Aabb> seat)
    {
        float rise = 0.09f;
        SitPose Tilted(float tilt)
        {
            for (int i = 0; i < 24; i++)
            {
                Pose(drop, new(rise, tilt));
                float gap = float.MaxValue;
                foreach (Vector3[] tri in Triangles(Underside))
                    foreach (Aabb box in seat)
                        if (Lowest(tri, box) is float low) gap = MathF.Min(gap, low - box.End.Y);
                if (gap == float.MaxValue || gap >= Gap && gap < Gap + 0.0005f) break;
                rise += Gap + 0.0002f - gap;
            }
            return new(rise, tilt);
        }
        bool Planted(SitPose pose)
        {
            Pose(drop, pose);
            return Triangles(Soles).SelectMany(v => v).Min(v => v.Y) < 0.0001f;
        }
        // The least tilt that plants the feet: stepped up a degree at a time (the hips' rise over the edge can outrun the knees'
        // fall, so a steeper tilt is not always lower), then halved down to between that step and the one before.
        SitPose sit = Tilted(0f);
        const float step = MathF.PI / 180f;
        float planted = float.NaN;
        for (float t = 0f; t <= ThighLimit + 1e-4f && float.IsNaN(planted); t += step)
            if (Planted(Tilted(t))) planted = t;
        if (planted > 0f) sit = Tilted(Least(planted - step, planted, t => Planted(Tilted(t))));
        else if (float.IsNaN(planted))
        {
            // Hanging: the shins swing forward from the knees as little as keeps them clear of the seat.
            SitPose flat = sit;
            bool Clear(float swing)
            {
                Pose(drop, flat with { Swing = swing });
                foreach (Vector3[] tri in Triangles(Shins))
                    foreach (Aabb box in seat)
                        if (Lowest(tri, box) is float low && low - box.End.Y < Gap) return false;
                return true;
            }
            if (!Clear(0f)) sit = flat with { Swing = Least(0f, MathF.PI / 2f, Clear) };
        }
        // The tilt the legs take (no more than the feet need), read back off the pose.
        Pose(drop, sit);
        Vector3 hip = At("leg0u"), knee = At("leg0l");
        return sit with { Tilt = MathF.Asin(Math.Clamp((hip.Y - knee.Y) / (knee - hip).Length(), 0f, 1f)) };
    }

    /// <summary>The least value in <paramref name="lo"/>..<paramref name="hi"/> that passes <paramref name="ok"/> (which <paramref name="hi"/> does), by halving.</summary>
    static float Least(float lo, float hi, Func<float, bool> ok)
    {
        for (int i = 0; i < 16; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (ok(mid)) hi = mid; else lo = mid;
        }
        return hi;
    }

    /// <summary>The lowest point of a triangle over a box's footprint (its x and z) and above its bottom, or null where it passes beside or under it.</summary>
    static float? Lowest(Vector3[] tri, Aabb box) =>
        Clip(tri, (0, box.Position.X, 1f), (0, box.End.X, -1f), (2, box.Position.Z, 1f), (2, box.End.Z, -1f), (1, box.Position.Y, 1f)) is { } poly ? poly.Min(v => v.Y) : null;

    /// <summary>A triangle cut to the planes given (axis, value, +1 to keep above it or -1 below), or null if nothing is left.</summary>
    static List<Vector3> Clip(Vector3[] tri, params (int axis, float at, float keep)[] planes)
    {
        var poly = new List<Vector3>(tri);
        foreach (var (axis, at, keep) in planes)
        {
            var cut = new List<Vector3>(poly.Count + 2);
            for (int k = 0; k < poly.Count; k++)
            {
                Vector3 a = poly[k], b = poly[(k + 1) % poly.Count];
                float da = (a[axis] - at) * keep, db = (b[axis] - at) * keep;
                if (da >= 0f) cut.Add(a);
                if (da >= 0f != db >= 0f) cut.Add(a.Lerp(b, da / (da - db)));
            }
            if ((poly = cut).Count == 0) return null;
        }
        return poly;
    }
}
