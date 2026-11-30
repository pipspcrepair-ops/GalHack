#nullable enable
using System; using System.Collections.Generic; using System.Numerics;
namespace GalHack.Geometry;
public static partial class Coplanar {
public const float Standoff = 0.003f;

    /// <summary>
    /// Sets fighting parts apart: face <c>i</c> belongs to part <c>group[i]</c>, and of two parts whose faces
    /// fight the smaller (<paramref name="size"/>) is what lies on the other, so it moves <paramref name="standoff"/>
    /// out along its fighting face's normal (ties: the later part). Rounds repeat for parts stacked three deep.
    /// <paramref name="may"/> can refuse a move (a part must not sink through the floor): the other part moves
    /// back instead. Faces marked <paramref name="apart"/> are known never to fight one another (see <see cref="Find"/>).
    /// Returns each part's offset; the caller moves its own vertices.
    /// </summary>
    public static Vector3[] Separate(IReadOnlyList<Face> faces, IReadOnlyList<int> group, IReadOnlyList<float> size, Func<int, Vector3, bool>? may = null, float standoff = Standoff, int rounds = 8, IReadOnlyList<bool>? apart = null)
    {
        int n = faces.Count;
        var offset = new Vector3[size.Count];
        List<Pair> pairs = Find(faces, group: group, apart: apart);
        if (pairs.Count == 0) return offset;
        // Each part's faces, to find what a part moved now lies on.
        var partStart = new int[size.Count + 1];
        for (int i = 0; i < n; i++) partStart[group[i] + 1]++;
        for (int g = 0; g < size.Count; g++) partStart[g + 1] += partStart[g];
        var partFaces = new int[n];
        var fill = (int[])partStart.Clone();
        for (int i = 0; i < n; i++) partFaces[fill[group[i]]++] = i;
        Face At(int i) => offset[group[i]] is var o && o == Vector3.Zero ? faces[i] : faces[i] with { A = faces[i].A + o, B = faces[i].B + o, C = faces[i].C + o };
        // The faces a round looks at, by their index in the whole list (all of them in the first round).
        int[]? ids = null;
        for (int r = 0; r < rounds && pairs.Count > 0; r++)
        {
            int Id(int k) => ids == null ? k : ids[k];
            var step = new Dictionary<int, Vector3>();
            foreach (Pair p in pairs)
            {
                int fp = Id(p.P), fq = Id(p.Q), gp = group[fp], gq = group[fq];
                if (gp == gq) continue;
                bool pMoves = size[gp] < size[gq] || size[gp] == size[gq] && gp > gq;
                int mover = pMoves ? gp : gq, other = pMoves ? gq : gp;
                if (step.ContainsKey(mover) || step.ContainsKey(other)) continue;
                Vector3 s = Front(At(pMoves ? fp : fq)) * standoff;
                if (may != null && !may(mover, offset[mover] + s))
                {
                    if (!may(other, offset[other] - s)) continue;
                    (mover, s) = (other, -s);
                }
                step[mover] = s;
            }
            if (step.Count == 0 || r + 1 == rounds) { foreach (var kv in step) offset[kv.Key] += kv.Value; break; }
            foreach (var kv in step) offset[kv.Key] += kv.Value;
            // What can fight next round: a face of a part just moved, or of a pair still fighting, and whatever shares a
            // plane and a cell with one (the rest of the mesh is as it was, and was found clear).
            var hotFaces = new HashSet<int>();
            foreach (Pair p in pairs) { hotFaces.Add(Id(p.P)); hotFaces.Add(Id(p.Q)); }
            foreach (int g in step.Keys)
                for (int k = partStart[g]; k < partStart[g + 1]; k++) hotFaces.Add(partFaces[k]);
            var hot = new BucketMap(hotFaces.Count * 8);
            foreach (int i in hotFaces)
            {
                Face f = At(i);
                var (nx, ny, nz, s) = PlaneOf(f);
                var (lo, hi) = CellsOf(f);
                for (int x = lo.X; x <= hi.X; x++)
                    for (int y = lo.Y; y <= hi.Y; y++)
                        for (int z = lo.Z; z <= hi.Z; z++)
                            for (int k = -1; k <= 1; k++) hot.Add(Hash(nx, ny, nz, s + k, x, y, z), 0);
            }
            var keep = new bool[n];
            void Mark(int from, int to)
            {
                for (int i = from; i < to; i++)
                {
                    if (hotFaces.Contains(i)) { keep[i] = true; continue; }
                    Face f = At(i);
                    var (nx, ny, nz, s) = PlaneOf(f);
                    var (lo, hi) = CellsOf(f);
                    for (int x = lo.X; x <= hi.X && !keep[i]; x++)
                        for (int y = lo.Y; y <= hi.Y && !keep[i]; y++)
                            for (int z = lo.Z; z <= hi.Z && !keep[i]; z++)
                                if (hot.Get(Hash(nx, ny, nz, s, x, y, z)) >= 0) keep[i] = true;
                }
            }
            if (n < ParallelFrom) Mark(0, n);
            else System.Threading.Tasks.Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, n, 8192), part => Mark(part.Item1, part.Item2));
            var kept = new List<int>();
            for (int i = 0; i < n; i++) if (keep[i]) kept.Add(i);
            ids = kept.ToArray();
            var work = new Face[ids.Length];
            var groups = new int[ids.Length];
            bool[]? aparts = apart == null ? null : new bool[ids.Length];
            for (int k = 0; k < ids.Length; k++)
            {
                work[k] = At(ids[k]);
                groups[k] = group[ids[k]];
                if (aparts != null) aparts[k] = apart![ids[k]];
            }
            pairs = Find(work, group: groups, apart: aparts);
        }
        return offset;
    }

    /// <summary>The 2 m cells a face's box touches, as <see cref="Find"/> buckets it.</summary>
    static ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) CellsOf(Face f)
    {
        Vector3 l = Vector3.Min(f.A, Vector3.Min(f.B, f.C)), h = Vector3.Max(f.A, Vector3.Max(f.B, f.C));
        return (((int)MathF.Floor(l.X / Cell), (int)MathF.Floor(l.Y / Cell), (int)MathF.Floor(l.Z / Cell)),
                ((int)MathF.Floor(h.X / Cell), (int)MathF.Floor(h.Y / Cell), (int)MathF.Floor(h.Z / Cell)));
    }

    /// <summary>A face's plane, coarsely: its facing and a 5 cm slab along it.</summary>
    static (int, int, int, int) PlaneOf(Face f)
    {
        Vector3 n = Front(f);
        return ((int)MathF.Round(n.X * 40f), (int)MathF.Round(n.Y * 40f), (int)MathF.Round(n.Z * 40f), (int)MathF.Floor(Vector3.Dot(n, (f.A + f.B + f.C) / 3f) / 0.05f));
    }
}
