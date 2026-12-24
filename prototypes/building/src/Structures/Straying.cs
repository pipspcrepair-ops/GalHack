using System;
using System.Collections.Generic;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// How far off a gun's line its shots may stray before one meets its own structure or passes too near another of its guns, aim by aim.
/// A look along an aim finds the angle to the nearest thing in the way, so it answers for any straying, however fast the craft turns, and
/// for every aim near enough to it that nothing can have come nearer (or gone) since: a turret with open sky about it hardly looks again.
/// An edit takes back only what it can make untrue: a block lost only opens lines, a block added only shuts them.
/// </summary>
public sealed class Straying
{
    /// <summary>One look: the aim, the angle to the nearest thing in the way (or as far as was looked), how near the mouth anything stands, how near that thing is; and which way it can still be trusted.</summary>
    record struct Look(float Yaw, float Pitch, float Off, float Near, float There, bool Shuts, bool Opens);

    /// <summary>A gun's looks, the oldest given up first, and what its look (its block's shape) says of its bores, once.</summary>
    sealed class Gun
    {
        public Look[] Looks = new Look[Kept];
        public int Count, Next;
        public Block Block;
        public (Vector3 Mouth, Vector3 Behind, bool Pitched, bool Turned)[] Bores;
        public Vector3 Pivot, Size, Up, Across;
        public float Arm;
        public List<(Vector3 Min, Vector3 Max)> Others;
    }

    /// <summary>A chunk's filled cells as bits: 4 cells a side to a brick, 4 bricks a side to the chunk.</summary>
    sealed class Bricks
    {
        public ulong Any;
        public readonly ulong[] Cells = new ulong[64];
    }

    const int Kept = 48;
    /// <summary>How far off its line is looked at the least, radians, and how far round the mouth for what stands by it, cells.</summary>
    const float Wide = MathF.PI / 3, Round = 2f;

    readonly Structure _s;
    readonly IReadOnlyList<Int3> _guns;
    readonly float _apart;
    readonly Dictionary<Int3, Gun> _known = new();
    readonly List<(float Cos, Int3 At, Bricks Of)> _chunks = new();
    long? _place;
    int _version = -1;

    /// <summary>How many lines it has looked along, a bore each: what it costs.</summary>
    public int Looked { get; private set; }
    /// <summary>How many more it may look along (<see cref="Strays"/> answers null once they are spent): its owner's to set each tick.</summary>
    public int Left { get; set; } = int.MaxValue;

    /// <param name="guns">Every gun block of the structure: this is made anew when they change.</param>
    /// <param name="apart">How near a shot may pass another gun, cells.</param>
    public Straying(Structure s, IReadOnlyList<Int3> guns, float apart) => (_s, _guns, _apart) = (s, guns, apart);

    /// <summary>
    /// Would a shot of the gun anchored here, let go aimed at this yaw and pitch and straying up to <paramref name="most"/> radians off its
    /// line, meet a block of its own structure, or pass nearer than allowed to another of its guns? Null: it would have to look, and
    /// may look no more this tick (<see cref="Left"/>).
    /// </summary>
    public bool? Strays(Int3 at, float yaw, float pitch, float most)
    {
        Follow();
        if (!_s.TryGet(at, out Block b)) return false;
        Gun g = Known(at, b);
        for (int i = 0; i < g.Count; i++)
        {
            ref Look k = ref g.Looks[i];
            // Turned by this much at most, the mouth has moved no further than that along its arm.
            float turned = MathF.Abs(MathF.IEEERemainder(yaw - k.Yaw, MathF.Tau)) + MathF.Abs(pitch - k.Pitch), moved = turned * g.Arm;
            if (k.Shuts && Beside(k.Near) < k.Off - most) return false;
            if (k.Opens && Beside(k.There) <= most - k.Off) return true;
            // How much the angle to a thing so far from the mouth can have changed (a sine to a half is no more than 1.05 of its angle's).
            float Beside(float far) => turned == 0f ? 0f : moved <= far * 0.5f ? turned + 1.05f * moved / far : float.PositiveInfinity;
        }
        if (Left <= 0) return null;
        Left -= g.Bores.Length;
        Look made = Along(at, g, yaw, pitch, MathF.Max(Wide, most + 0.01f));
        g.Looks[g.Next] = made;
        g.Next = (g.Next + 1) % Kept;
        g.Count = Math.Min(Kept, g.Count + 1);
        return made.Off <= most;
    }

    /// <summary>The angle from a gun's line, at an aim, to the nearest thing its shots may not meet, radians, looked for no further off than <paramref name="wide"/>.</summary>
    public float Off(Int3 at, float yaw, float pitch, float wide = Wide)
    {
        Follow();
        return _s.TryGet(at, out Block b) ? Along(at, Made(at, b), yaw, pitch, wide).Off : wide;
    }

    /// <summary>Brought up to its structure as it stands: what each edit since can have made untrue is taken back.</summary>
    void Follow()
    {
        if (_version == _s.Version) return;
        _version = _s.Version;
        List<CellChange> since = _s.Changes.Since(ref _place);
        bool lost = since == null, added = since == null;
        if (since != null)
            foreach (CellChange c in since)
            {
                // (One block for another: a gun of another make, or a cell that was one gun's own and is another block's now.)
                bool was = !c.Was.IsEmpty, now = !c.Now.IsEmpty;
                if (was && (!now || c.Was.Type != c.Now.Type || c.Was.ToAnchor != c.Now.ToAnchor)) lost = true;
                if (now && (!was || c.Was.Type != c.Now.Type || c.Was.ToAnchor != c.Now.ToAnchor)) added = true;
            }
        if (lost || added)
            foreach (Gun g in _known.Values)
                for (int i = 0; i < g.Count; i++)
                {
                    ref Look k = ref g.Looks[i];
                    (k.Shuts, k.Opens) = (k.Shuts && !added, k.Opens && !lost);
                }
        _chunks.Clear();
        foreach (var (at, chunk) in _s.Chunks)
            if (chunk.Count > 0) _chunks.Add((0f, at, chunk.Counted(0, static (c, _) => Bits(c))));
    }

    static Bricks Bits(Chunk c)
    {
        var bits = new Bricks();
        foreach (ushort i in c.Filled)
        {
            Int3 p = Chunk.At(i);
            int brick = (p.X >> 2) | (p.Y >> 2) << 2 | (p.Z >> 2) << 4;
            bits.Any |= 1ul << brick;
            bits.Cells[brick] |= 1ul << ((p.X & 3) | (p.Y & 3) << 2 | (p.Z & 3) << 4);
        }
        return bits;
    }

    /// <summary>Where a gun's first bore lets its shots go at an aim, and along what way, cells, the structure's frame.</summary>
    public (Vector3 From, Vector3 Dir) Mouth(Int3 at, float yaw, float pitch)
    {
        if (!_s.TryGet(at, out Block b)) return (at.ToVector3(), Vector3.UnitZ);
        Gun g = Known(at, b);
        return Bore(at, g, 0, yaw, pitch);
    }

    Gun Known(Int3 at, in Block b) => _known.TryGetValue(at, out Gun g) && g.Block.Type == b.Type && g.Block.Rot == b.Rot ? g : _known[at] = Made(at, b);

    Gun Made(Int3 at, in Block b)
    {
        BlockType look = _s.LookOf(b);
        var g = new Gun { Block = b, Size = look.Size.ToVector3(), Others = new() };
        Aiming? aims = Aiming.Of(look);
        List<Part> bores = Bores.Of(look);
        Vector3 front = (look.Front ?? Dir.NegZ).Normal();
        g.Bores = new (Vector3, Vector3, bool, bool)[Math.Max(1, bores.Count)];
        if (bores.Count == 0) g.Bores[0] = (front * 0.6f * g.Size, Vector3.Zero, false, false);
        for (int k = 0; k < bores.Count; k++)
        {
            Vector3 mouth = bores[k].Mouth.Value * g.Size;
            int by = aims != null && bores[k].Motion is { AimedBy: > 0 } m ? m.AimedBy : 0;
            g.Bores[k] = (mouth, mouth - front * g.Size, by == 2, by > 0);
        }
        if (aims is Aiming aim)
        {
            (g.Pivot, g.Up, g.Across) = (aim.Pitch.Pivot * g.Size, aim.Yaw.Axis, aim.Pitch.Axis);
            foreach (var bore in g.Bores) if (bore.Turned) g.Arm = MathF.Max(g.Arm, (bore.Mouth - g.Pivot).Length());
        }
        foreach (Int3 gun in _guns)
        {
            if (gun == at || !_s.TryGet(gun, out Block other)) continue;
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (Int3 cell in _s.CellsOf(gun, other)) (min, max) = (Vector3.Min(min, cell.ToVector3() - Half), Vector3.Max(max, cell.ToVector3() + Half));
            g.Others.Add((min, max));
        }
        return g;
    }

    static readonly Vector3 Half = new(0.5f);

    /// <summary>Where a bore of a gun lets its shots go at an aim, and along what way: <see cref="Bores.Muzzle"/>, its block's shape read once.</summary>
    (Vector3 From, Vector3 Dir) Bore(Int3 at, Gun g, int k, float yaw, float pitch)
    {
        var (mouth, behind, pitched, turned) = g.Bores[k];
        Vector3 from = Aimed(mouth), dir = Vector3.Normalize(from - Aimed(behind));
        return (from, dir);
        Vector3 Aimed(Vector3 p)
        {
            if (pitched) p = g.Pivot + Vector3.Transform(p - g.Pivot, Quaternion.CreateFromAxisAngle(g.Across, pitch));
            if (turned) p = g.Pivot + Vector3.Transform(p - g.Pivot, Quaternion.CreateFromAxisAngle(g.Up, yaw));
            return _s.PointOf(at, g.Block, p / g.Size);
        }
    }

    /// <summary>A look along every bore of a gun: the nearest of all.</summary>
    Look Along(Int3 at, Gun g, float yaw, float pitch, float wide)
    {
        Looked += g.Bores.Length;
        var all = new Look(yaw, pitch, wide, Round, 0f, true, false);
        for (int k = 0; k < g.Bores.Length; k++)
        {
            var (from, dir) = Bore(at, g, k, yaw, pitch);
            float off = all.Off, there = 0f, near = MathF.Min(all.Near, Beside(at, from));
            foreach (var (min, max) in g.Others)
            {
                // Another gun: no nearer than allowed, or, standing nearer already, no nearer than it stands.
                Vector3 gap = Vector3.Max(Vector3.Zero, Vector3.Max(min - from, from - max));
                float clear = MathF.Min(_apart, MathF.Max(gap.X, MathF.Max(gap.Y, gap.Z)) - 0.01f);
                Vector3 lo = min - new Vector3(clear) - from, hi = max + new Vector3(clear) - from;
                float cos = Nearest(dir, lo, hi, out float far), angle = Angle(cos);
                near = MathF.Min(near, Vector3.Max(Vector3.Zero, Vector3.Max(lo, -hi)).Length() * 0.5f); // (what is allowed moves with the mouth too)
                if (angle < off) (off, there) = (angle, far * 0.5f);
            }
            Hull(at, from, dir, ref off, ref there);
            all.Near = near;
            if (off < all.Off) (all.Off, all.There, all.Opens) = (off, there, true);
        }
        return all;
    }

    /// <summary>How near a mouth any block but its gun's own stands, cells, looked for no further than <see cref="Round"/>.</summary>
    float Beside(Int3 own, Vector3 from)
    {
        float least = Round;
        Int3 mid = Int3.Round(from);
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                for (int z = -2; z <= 2; z++)
                {
                    Int3 c = mid + new Int3(x, y, z);
                    Vector3 to = c.ToVector3() - from;
                    float far = Vector3.Max(Vector3.Zero, Vector3.Abs(to) - Half).Length();
                    if (far < least && _s.TryGetBlock(c, out Int3 at, out _) && at != own) least = far;
                }
        return least;
    }

    /// <summary>The block of the structure nearest a line by angle: chunks nearest first, then bricks, then cells, each passed over where nothing in it can be nearer than what is found.</summary>
    void Hull(Int3 own, Vector3 from, Vector3 dir, ref float off, ref float there)
    {
        float cos = MathF.Cos(off), sin = MathF.Sin(off);
        for (int i = 0; i < _chunks.Count; i++)
        {
            var c = _chunks[i];
            Vector3 lo = c.At.ToVector3() * Chunk.Size - Half - from;
            _chunks[i] = (AtBest(lo + new Vector3(Chunk.Size * 0.5f), Chunk.Size * 0.8661f), c.At, c.Of);
        }
        _chunks.Sort(static (a, b) => b.Cos.CompareTo(a.Cos));
        foreach (var (nearest, at, of) in _chunks)
        {
            if (nearest <= cos) break;
            Vector3 first = at.ToVector3() * Chunk.Size - from;
            if (Nearest(dir, first - Half, first + new Vector3(Chunk.Size - 0.5f), out _) <= cos) continue;
            for (ulong bricks = of.Any; bricks != 0; bricks &= bricks - 1)
            {
                int k = BitOperations.TrailingZeroCount(bricks);
                Vector3 corner = first + new Vector3((k & 3) * 4, (k >> 2 & 3) * 4, (k >> 4) * 4);
                if (!May(corner + new Vector3(1.5f), 3.4642f) || Nearest(dir, corner - Half, corner + new Vector3(3.5f), out _) <= cos) continue;
                for (ulong cells = of.Cells[k]; cells != 0; cells &= cells - 1)
                {
                    int n = BitOperations.TrailingZeroCount(cells);
                    Vector3 middle = corner + new Vector3(n & 3, n >> 2 & 3, n >> 4);
                    if (!May(middle, 0.8661f)) continue;
                    float found = Nearest(dir, middle - Half, middle + Half, out float far);
                    if (found <= cos || _s.TryGetBlock(Int3.Round(middle + from), out Int3 whose, out _) && whose == own) continue;
                    (off, there) = (Angle(found), far);
                    (cos, sin) = (found, MathF.Sqrt(MathF.Max(0f, 1f - found * found)));
                    if (off <= 0f) return;
                }
            }
        }

        // The cosine of the least angle to the line that anything within a ball can have.
        float AtBest(Vector3 to, float radius)
        {
            float far = to.Length();
            if (far <= radius) return 1f;
            float s = radius / far, c = MathF.Sqrt(1f - s * s), k = Math.Clamp(Vector3.Dot(to, dir) / far, -1f, 1f);
            return k >= c ? 1f : k * c + s * MathF.Sqrt(1f - k * k);
        }

        // Can anything within a ball lie nearer the line than what is found?
        bool May(Vector3 to, float radius)
        {
            float far = to.Length();
            if (far <= radius) return true;
            float s = radius / far, c = MathF.Sqrt(1f - s * s);
            return s >= sin && cos < 0f || Vector3.Dot(to, dir) / far > cos * c - sin * s;
        }
    }

    static float Angle(float cos) => cos >= 1f ? 0f : MathF.Acos(MathF.Max(-1f, cos));

    /// <summary>
    /// The cosine of the least angle between a line from the origin and any point of a box, and how far that point is: 1 where the line
    /// goes through it; else it lies on one of the box's edges, whose nearest point is worked out whole.
    /// </summary>
    static float Nearest(Vector3 dir, Vector3 lo, Vector3 hi, out float far)
    {
        if (Arcs.Through(Vector3.Zero, dir, lo, hi, out float enters, out _)) { far = MathF.Max(0f, enters); return 1f; }
        float best = -2f, farthest = 0f;
        for (int axis = 0; axis < 3; axis++)
        {
            int u = (axis + 1) % 3, w = (axis + 2) % 3;
            float b = dir[axis], long_ = hi[axis] - lo[axis];
            for (int k = 0; k < 4; k++)
            {
                float pu = (k & 1) == 0 ? lo[u] : hi[u], pw = (k & 2) == 0 ? lo[w] : hi[w], pa = lo[axis];
                // Along the edge p + t e: (A + tB) over the root of (C + 2tD + t²).
                float a = pu * dir[u] + pw * dir[w] + pa * b, c = pu * pu + pw * pw + pa * pa;
                float over = a - b * pa, t = MathF.Abs(over) > 1e-9f ? (b * c - a * pa) / over : 0f;
                At(0f); At(long_);
                if (t > 0f && t < long_) At(t);
                void At(float t)
                {
                    float length = MathF.Sqrt(MathF.Max(1e-12f, c + 2f * t * pa + t * t)), cos = (a + t * b) / length;
                    if (cos > best) (best, farthest) = (cos, length);
                }
            }
        }
        far = farthest;
        return MathF.Min(best, 1f);
    }
}
