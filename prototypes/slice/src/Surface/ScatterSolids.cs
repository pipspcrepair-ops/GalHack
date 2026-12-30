using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using FloraSolid = PlanetSurface.Terrain.FloraSolid;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// The trees, rocks and crowns the terrain's own scatter puts on the ground, worked out a far chunk at a time
/// on a worker as the terrain does and kept by chunk: nothing is streamed in for it, and a lookup only reads the
/// chunks round a point. What a landing ship clears its spot of, and what creatures and people walk round.
/// </summary>
public sealed class ScatterSolids
{
    readonly SurfaceZone _zone;
    readonly Dictionary<(int, int), Task<List<FloraSolid>>> _chunks = new();

    public ScatterSolids(SurfaceZone zone) => _zone = zone;

    /// <summary>Those within a reach of a point (frame metres); null while their chunks are still being worked out.</summary>
    public List<FloraSolid> Near(N.Vector3 p, float reach)
    {
        var jobs = Jobs(p, reach);
        foreach (var job in jobs)
            if (!job.IsCompleted) return null;
        return Within(jobs, p, reach);
    }

    /// <summary>The same once their chunks are worked out, for a worker to wait on (the lookup is made here, on the main thread).</summary>
    public Task<List<FloraSolid>> Later(N.Vector3 p, float reach)
    {
        var jobs = Jobs(p, reach);
        return Task.WhenAll(jobs).ContinueWith(_ => Within(jobs, p, reach));
    }

    /// <summary>The chunks round a point, each worked out once and kept.</summary>
    List<Task<List<FloraSolid>>> Jobs(N.Vector3 p, float reach)
    {
        var planet = _zone.Planet;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        var tiles = _zone.Streamer.FarTiles;
        double size = tiles.Size;
        var jobs = new List<Task<List<FloraSolid>>>();
        for (int fz = (int)Math.Floor((cz - reach) / size); fz <= (int)Math.Floor((cz + reach) / size); fz++)
        for (int fx = (int)Math.Floor((cx - reach) / size); fx <= (int)Math.Floor((cx + reach) / size); fx++)
        {
            var key = tiles.Canonical(fx, fz);
            if (!_chunks.TryGetValue(key, out var job)) _chunks[key] = job = _zone.Streamer.SolidsOfChunk(key.Item1, key.Item2);
            jobs.Add(job);
        }
        return jobs;
    }

    List<FloraSolid> Within(List<Task<List<FloraSolid>>> jobs, N.Vector3 p, float reach)
    {
        var planet = _zone.Planet;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        var found = new List<FloraSolid>();
        foreach (var job in jobs)
        {
            if (!job.IsCompletedSuccessfully) continue;
            foreach (FloraSolid s in job.Result)
                if (Math.Abs(Mathx.WrapDelta(s.Center.X - cx, planet.Width)) < reach + Reach(s) && Math.Abs(Mathx.WrapDelta(s.Center.Z - cz, planet.Height)) < reach + Reach(s)) found.Add(s);
        }
        return found;
    }

    /// <summary>
    /// The plants and rocks still standing with any part (a trunk, a limb, a crown) in a box, each once with where it is rooted (frame
    /// coordinates) and how high its highest part stands in the box's own frame: the box from <paramref name="lo"/> to <paramref name="hi"/>
    /// in that frame, or with <paramref name="parts"/>, those boxes in it alone. Waits for ground nobody has been near.
    /// </summary>
    public List<(long Plant, N.Vector3 Root, float Top)> In(Transform3D frame, Vector3 lo, Vector3 hi, IReadOnlyList<(Vector3 Lo, Vector3 Hi)> parts = null) =>
        Standing(InLater(frame, lo, hi, parts));

    /// <summary>What was asked for by <see cref="InLater"/>, less what has been felled by now.</summary>
    public List<(long Plant, N.Vector3 Root, float Top)> Standing(Task<List<(long Plant, N.Vector3 Root, float Top)>> asked) =>
        TickJobs.Now(asked, "the trees in a box").Where(t => !_zone.Planet.Felled.Contains(t.Plant)).ToList();

    /// <summary>The same worked out by a worker, to be read later with nothing to wait for (<see cref="Standing"/>): all that grew there, felled since or not.</summary>
    public Task<List<(long Plant, N.Vector3 Root, float Top)>> InLater(Transform3D frame, Vector3 lo, Vector3 hi, IReadOnlyList<(Vector3 Lo, Vector3 Hi)> parts = null)
    {
        var planet = _zone.Planet;
        Vector3 middle = frame * ((lo + hi) * 0.5f), half = (hi - lo) * 0.5f;
        Transform3D into = frame.AffineInverse();
        Basis b = frame.Basis;
        // How far the box reaches over the ground from its middle, whichever way it is turned.
        float x = MathF.Abs(b.X.X) * half.X + MathF.Abs(b.Y.X) * half.Y + MathF.Abs(b.Z.X) * half.Z, z = MathF.Abs(b.X.Z) * half.X + MathF.Abs(b.Y.Z) * half.Y + MathF.Abs(b.Z.Z) * half.Z;
        return Later(middle.ToNumerics(), MathF.Max(x, z) + Longest).ContinueWith(near =>
        {
            var met = new Dictionary<long, N.Vector3>();
            var points = new List<Vector3>();
            foreach (FloraSolid s in near.Result)
            {
                if (met.ContainsKey(s.Id)) continue;
                float r = Outline(s);
                if (Meets(points, r, lo, hi) && (parts == null || In(parts, r))) met[s.Id] = planet.NearestCopy(new Vector3(s.RootX + 0.5f, s.Center.Y, s.RootZ + 0.5f), middle).ToNumerics();
            }
            var tops = new Dictionary<long, float>();
            foreach (FloraSolid s in near.Result)
                if (met.ContainsKey(s.Id))
                {
                    float r = Outline(s);
                    tops[s.Id] = MathF.Max(tops.GetValueOrDefault(s.Id, float.MinValue), points.Max(p => p.Y) + r);
                }
            return met.Select(m => (m.Key, m.Value, tops[m.Key])).ToList();

            // Whether it is in one of the boxes: the box round it first, a big hull having thousands.
            bool In(IReadOnlyList<(Vector3 Lo, Vector3 Hi)> of, float r)
            {
                Vector3 least = points.Aggregate((a, p) => a.Min(p)) - Vector3.One * r, most = points.Aggregate((a, p) => a.Max(p)) + Vector3.One * r;
                for (int i = 0; i < of.Count; i++)
                {
                    var (a, b) = of[i];
                    if (a.X <= most.X && b.X >= least.X && a.Y <= most.Y && b.Y >= least.Y && a.Z <= most.Z && b.Z >= least.Z && Meets(points, r, a, b)) return true;
                }
                return false;
            }

            // A solid's outline in the box's frame, into points; the radius that goes round it.
            float Outline(FloraSolid s)
            {
                Corners(s, points);
                var at = new Transform3D(s.ShapeTransform.Basis, planet.NearestCopy(s.Center, middle));
                for (int i = 0; i < points.Count; i++) points[i] = into * (at * points[i]);
                return s.IsTrunk ? s.Extents.X : 0f;
            }
        });
    }

    /// <summary>The longest a limb or a trunk reaches from its middle, m (<see cref="Near"/> goes by a solid's thickness alone).</summary>
    const float Longest = 24f;

    /// <summary>A solid's outline in its own frame: a trunk's two ends (its radius goes on top), a box's corners, a crown's hull (its scale is in its shape's transform).</summary>
    void Corners(FloraSolid s, List<Vector3> into)
    {
        into.Clear();
        if (s.IsTrunk) into.AddRange([Vector3.Up * s.Extents.Y, Vector3.Down * s.Extents.Y]);
        else if (s.IsCanopy) foreach (var p in _zone.Planet.Flora.Book.Plants[s.Plant].Canopy[s.Variant][s.Part]) into.Add(new Vector3(p.X, p.Y, p.Z));
        else for (int k = 0; k < 8; k++) into.Add(s.Extents * new Vector3((k & 1) * 2 - 1, (k & 2) - 1, (k & 4) / 2 - 1));
    }

    /// <summary>
    /// Whether a solid's outline (a radius round it) reaches into a box, both in the box's frame: no line of thirteen, along the box and across its
    /// edges and corners, has the two apart. It may answer yes for one just clear of an edge, never no for one that is in.
    /// </summary>
    static bool Meets(List<Vector3> points, float r, Vector3 lo, Vector3 hi)
    {
        foreach (Vector3 way in Ways)
        {
            float least = float.MaxValue, most = float.MinValue;
            foreach (Vector3 p in points) (least, most) = (MathF.Min(least, p.Dot(way)), MathF.Max(most, p.Dot(way)));
            Vector3 middle = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f;
            float at = middle.Dot(way), reach = half.Dot(way.Abs()) + r;
            if (least > at + reach || most < at - reach) return false;
        }
        return true;
    }

    /// <summary>The thirteen lines through a cube's faces, edges and corners.</summary>
    static readonly Vector3[] Ways = Enumerable.Range(0, 27).Select(k => new Vector3(k % 3 - 1, k / 3 % 3 - 1, k / 9 - 1)).Skip(14).Select(v => v.Normalized()).ToArray();

    /// <summary>A solid's reach round its centre, flat, m: a trunk's radius, a box's half diagonal, a crown's at its tree's scale.</summary>
    public static float Reach(FloraSolid s) =>
        s.IsTrunk ? s.Extents.X : new Vector2(s.Extents.X, s.Extents.Z).Length() * (s.IsCanopy ? s.Scale : 1f);

    /// <summary>How high over its plant's foot a part still stands in a walker's way, m: a limb or a cap higher up is walked under.</summary>
    public const float Underfoot = 2f;

    /// <summary>
    /// Where solids stand in a walker's way, as flat circles in the frame nearest a point (the planet wraps): a rock whole;
    /// a trunk, a limb, a pipe or a stalk along as much of it as comes within <see cref="Underfoot"/> of its plant's foot,
    /// a circle every radius; never a crown, nor a limb or a cap overhead. Worker-safe.
    /// </summary>
    public static void Footprints(PlanetWorld planet, List<FloraSolid> solids, Vector3 near, List<(long Id, Vector3 At, float R)> into)
    {
        into.Clear();
        var feet = new Dictionary<long, float>();
        foreach (FloraSolid s in solids)
            if (s.IsTrunk) feet[s.Id] = MathF.Min(feet.GetValueOrDefault(s.Id, float.MaxValue), Low(s).Y);
        foreach (FloraSolid s in solids)
        {
            if (s.IsCanopy) continue;
            var at = new Vector3(near.X + (float)Mathx.WrapDelta(s.Center.X - Mathx.WrapX(near.X, planet.Width), planet.Width), 0f,
                near.Z + (float)Mathx.WrapDelta(s.Center.Z - Mathx.Wrap(near.Z, planet.Height), planet.Height));
            if (!s.IsTrunk) { into.Add((s.Id, at, Reach(s))); continue; }
            Vector3 low = Low(s), run = (s.Center - low) * 2f;
            float above = feet[s.Id] + Underfoot - low.Y;
            if (above < 0f) continue;
            Vector3 flat = new Vector3(run.X, 0f, run.Z) * (run.Y > 1e-3f ? MathF.Min(1f, above / run.Y) : 1f);
            Vector3 from = at + new Vector3(low.X - s.Center.X, 0f, low.Z - s.Center.Z);
            int n = (int)MathF.Ceiling(flat.Length() / MathF.Max(0.25f, s.Extents.X));
            for (int i = 0; i <= n; i++) into.Add((s.Id, from + flat * (n == 0 ? 0f : (float)i / n), s.Extents.X));
        }
    }

    /// <summary>A trunk's lower end (canonical): its foot, or a limb's end nearer the ground.</summary>
    static Vector3 Low(FloraSolid s)
    {
        Vector3 half = s.Basis.Y * s.Extents.Y;
        return half.Y > 0f ? s.Center - half : s.Center + half;
    }
}
