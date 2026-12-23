using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Arms;
using Slice.Game;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// Whether a turret's cone of fire holds a block of our own that its shots could reach (owner, 23 Dec: "Just have to make sure our turrets
/// won't auto fire when their cone of fire is over one of our faction blocks"). The cone is as long as its shots fly and as wide as they
/// stray, and wider by their burst; it leans with its craft's own speed and the other's, as its shots do. A block fully behind the
/// ground or someone else's structure doesn't count, and what the turret shoots at is no shelter. Its own structure is <see cref="Straying"/>'s.
/// Each structure is met as one ball first, and its blocks are looked at only when the cone touches that; an answer stands while the aim keeps to it
/// and its build doesn't change. What isn't worked out yet counts as in the way: silence is the safe side.
/// </summary>
public sealed class FireCone
{
    /// <summary>How far an aim may move from a look and still be answered by it, radians: every look is wider by it.</summary>
    const float Grain = MathF.PI / 360f;
    /// <summary>How long a look is good for, s: what shelters a block may move, and so may the block.</summary>
    const float Fresh = 0.5f;
    /// <summary>How many looks a turret keeps (it weighs several targets at once), and how many lines one may take; more, and it is in the way.</summary>
    const int Kept = 8, Most = 256;
    /// <summary>How closely a line over land past the ground's collision is followed, m.</summary>
    const float Step = 6f;

    sealed class Look
    {
        public Int3 Gun;
        public Vessel Of;
        public int Version;
        /// <summary>Where from and along what way, in the other structure's own frame.</summary>
        public N.Vector3 From, Way;
        public double Made;
        /// <summary>The blocks still to be looked at, the structure's frame, m; null till they are listed.</summary>
        public List<N.Vector3> Cells;
        public int Next;
        /// <summary>Those a shot could reach (<see cref="Share"/>).</summary>
        public readonly List<N.Vector3> Open = new();
        /// <summary>In the way, or not; null while it is being worked out.</summary>
        public bool? Shuts;
        /// <summary>How far off the block met is, m.</summary>
        public float Far;
    }

    readonly Vessel _v;
    readonly List<Look> _looks = new();
    double _now;
    int _lines, _lists;

    /// <summary>MEASURING ONLY: 0, any block of ours in the cone holds its fire; above 0, one dead ahead or this share of the spread; below 0, none does.</summary>
    public float Share { get; set; }

    /// <summary>How many lines its turrets may look along together in a tick, and how many structures' blocks may be listed.</summary>
    public int Lines { get; set; } = 6;
    /// <summary>Lines looked along and lists made so far (what it costs; tests).</summary>
    public int Looked { get; private set; }
    public int Listed { get; private set; }
    /// <summary>What it cost this tick, ms (tests).</summary>
    public double Ms { get; private set; }

    public FireCone(Vessel v) => _v = v;

    /// <summary>A tick begins: what it may spend, and looks gone stale put away.</summary>
    public void Begin(float dt)
    {
        _now += dt;
        (_lines, _lists, Ms) = (Lines, 1, 0.0);
        _looks.RemoveAll(l => _now - l.Made > 2f * Fresh || !_v.Zone.Vessels.Contains(l.Of));
    }

    /// <summary>
    /// Would the turret anchored here, firing along <paramref name="dir"/> (world), have a block of ours in its cone that a shot could reach, and how far
    /// off? Null: not known yet.
    /// </summary>
    public bool? Shut(Int3 at, WeaponDef def, Vector3 from, Vector3 dir, ArmsHost arms, out float far)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        bool? shut = Weigh(at, def, from, dir, arms, out far);
        Ms += System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        return shut;
    }

    bool? Weigh(Int3 at, WeaponDef def, Vector3 from, Vector3 dir, ArmsHost arms, out float far)
    {
        far = 0f;
        if (Share < 0f) return false;
        float stray = Mathf.DegToRad(def.Spread + (def.Pellets is { Count: > 1 } p ? p.Spread : 0f)), burst = def.Blast?.Radius ?? 0f;
        Vector3 flies = dir.Normalized() * def.Speed + _v.Body.Velocity.ToGodot();
        bool known = true;
        foreach (Vessel o in _v.Zone.Vessels)
        {
            if (o == _v || !o.Structure.Claim.Ours || o.Structure.Count == 0) continue;
            float cell = o.Structure.Grid.CellSize;
            var (low, high) = o.Structure.Bounds();
            N.Vector3 mid = (low.ToVector3() + high.ToVector3()) * 0.5f * cell;
            float ball = (high.ToVector3() - low.ToVector3() + N.Vector3.One).Length() * 0.5f * cell;
            Vector3 centre = o.ToWorld(mid), nearest = _v.Zone.NearestCopy(centre, from), over = centre - nearest;
            Vector3 way = flies - o.Body.Velocity.ToGodot();
            float reach = way.Length() * def.Life;
            way = way.Normalized();
            if (!Within((nearest - from).ToNumerics(), way.ToNumerics(), reach, stray, burst, ball)) continue;
            bool? shut = Blocks(at, o, from + over, way, reach, stray, burst, arms, out float off);
            if (shut == true) { far = off; return true; }
            known &= shut != null;
        }
        return known ? false : null;
    }

    /// <summary>Is a ball this far off (from the muzzle) touched by a cone this long, straying so far, wider by its burst?</summary>
    static bool Within(N.Vector3 to, N.Vector3 way, float reach, float stray, float burst, float ball)
    {
        float along = N.Vector3.Dot(to, way);
        if (along < -ball - burst || along > reach + burst + ball) return false;
        float off = MathF.Sqrt(MathF.Max(0f, to.LengthSquared() - along * along));
        return off <= MathF.Tan(stray) * Math.Clamp(along + ball, 0f, reach) + burst + ball;
    }

    /// <summary>The same of one block, met as the box it is: the corner of it nearest the way out is looked for along the cone.</summary>
    static bool Meets(N.Vector3 to, N.Vector3 way, float reach, float stray, float burst, float cell)
    {
        N.Vector3 half = new(cell * 0.5f);
        float wide = MathF.Tan(stray), along = Math.Clamp(N.Vector3.Dot(to, way), 0f, reach);
        for (int i = 0; i < 3; i++)
        {
            N.Vector3 near = N.Vector3.Clamp(way * along, to - half, to + half);
            along = Math.Clamp(N.Vector3.Dot(near, way), 0f, reach);
            if ((near - way * along).Length() <= wide * along + burst + 0.02f) return true;
        }
        return false;
    }

    /// <summary>The same of its blocks, by a look kept from before if one still answers.</summary>
    bool? Blocks(Int3 at, Vessel o, Vector3 from, Vector3 way, float reach, float stray, float burst, ArmsHost arms, out float far)
    {
        N.Quaternion back = N.Quaternion.Conjugate(o.Body.Rotation);
        N.Vector3 start = o.Body.ToLocal(from.ToNumerics()), along = N.Vector3.Transform(way.ToNumerics(), back);
        Look had = null;
        int kept = 0, oldest = -1;
        for (int i = 0; i < _looks.Count; i++)
        {
            Look l = _looks[i];
            if (l.Gun != at || l.Of != o) continue;
            if (kept++ == 0 || l.Made < _looks[oldest].Made) oldest = i;
            if (l.Version == o.Structure.Version && N.Vector3.DistanceSquared(l.From, start) < 0.25f && N.Vector3.Dot(l.Way, along) > MathF.Cos(Grain) - 1e-7f
                && (had == null || l.Made > had.Made)) had = l;
        }
        if (had == null || had.Shuts != null && _now - had.Made > Fresh)
        {
            if (kept >= Kept) _looks.RemoveAt(oldest);
            _looks.Add(had = new Look { Gun = at, Of = o, Version = o.Structure.Version, From = start, Way = along, Made = _now });
        }
        far = had.Far;
        if (had.Shuts != null) return had.Shuts;
        if (had.Cells == null)
        {
            if (_lists <= 0) return null;
            _lists--;
            had.Cells = List(o.Structure, start, along, reach, stray + Grain, burst);
            if (had.Cells == null) { had.Shuts = true; return true; } // (more than it may look at: in the way)
        }
        for (; had.Next < had.Cells.Count; had.Next++)
        {
            if (_lines <= 0) return null;
            _lines--;
            Looked++;
            Vector3 cell = o.ToWorld(had.Cells[had.Next]);
            if (!Reaches(from, cell, arms)) continue;
            if (Share > 0f) { had.Open.Add(had.Cells[had.Next]); continue; }
            (had.Shuts, had.Far, far) = (true, from.DistanceTo(cell), from.DistanceTo(cell));
            return true;
        }
        if (Share > 0f && had.Open.Count > 0)
        {
            // Nineteen ways a shot may stray, evenly over its spread, the first dead ahead.
            N.Vector3 side = N.Vector3.Normalize(N.Vector3.Cross(along, MathF.Abs(along.Y) < 0.9f ? N.Vector3.UnitY : N.Vector3.UnitX)), up = N.Vector3.Cross(side, along);
            int met = 0;
            bool ahead = false;
            float near = float.MaxValue;
            for (int i = 0; i < 19; i++)
            {
                float off = i == 0 ? 0f : MathF.Tan(stray) * (i < 7 ? 0.45f : 0.86f), turn = i < 7 ? i * MathF.Tau / 6f : i * MathF.Tau / 12f;
                N.Vector3 goes = N.Vector3.Normalize(along + (side * MathF.Cos(turn) + up * MathF.Sin(turn)) * off);
                foreach (N.Vector3 c in had.Open)
                    if (Meets(c - start, goes, reach, 0f, burst, o.Structure.Grid.CellSize)) { met++; ahead |= i == 0; near = MathF.Min(near, (c - start).Length()); break; }
            }
            if (ahead || met >= Share * 19f) { (had.Shuts, had.Far, far) = (true, near, near); return true; }
        }
        had.Shuts = false;
        return false;
    }

    /// <summary>
    /// A structure's blocks in a cone, one to each way a shot could take to it (the nearest there), the nearest first: null if there are too many to look at.
    /// </summary>
    List<N.Vector3> List(Structure s, N.Vector3 from, N.Vector3 way, float reach, float stray, float burst)
    {
        Listed++;
        float cell = s.Grid.CellSize;
        N.Vector3 side = N.Vector3.Normalize(N.Vector3.Cross(way, MathF.Abs(way.Y) < 0.9f ? N.Vector3.UnitY : N.Vector3.UnitX)), up = N.Vector3.Cross(side, way);
        var ways = new Dictionary<(int, int), (float Far, N.Vector3 At)>();
        foreach (var (corner, chunk) in s.Chunks)
        {
            if (chunk.Count == 0) continue;
            N.Vector3 first = corner.ToVector3() * Chunk.Size, mid = (first + new N.Vector3((Chunk.Size - 1) * 0.5f)) * cell;
            if (!Within(mid - from, way, reach, stray, burst, Chunk.Size * 0.87f * cell)) continue;
            foreach (ushort i in chunk.Filled)
            {
                N.Vector3 at = (first + Chunk.At(i).ToVector3()) * cell, to = at - from;
                if (!Within(to, way, reach, stray, burst, 0.87f * cell) || !Meets(to, way, reach, stray, burst, cell)) continue;
                float far = to.Length();
                if (far < cell) return null; // (at its very muzzle)
                // (As wide as a block looks from there, a way each.)
                float grain = cell / MathF.Max(cell, (mid - from).Length());
                var key = ((int)MathF.Floor(N.Vector3.Dot(to, side) / far / grain), (int)MathF.Floor(N.Vector3.Dot(to, up) / far / grain));
                if (ways.TryGetValue(key, out var was) ? far < was.Far : ways.Count <= Most) ways[key] = (far, at);
            }
        }
        return ways.Count > Most ? null : ways.Values.OrderBy(w => w.Far).Select(w => w.At).ToList();
    }

    /// <summary>
    /// Does a shot from here reach a block there: past nothing but what is alive, a tree, or a structure of ours (which is as much ours)?
    /// Sheltered by solid ground, by a place, or by a structure that isn't ours.
    /// </summary>
    bool Reaches(Vector3 from, Vector3 to, ArmsHost arms)
    {
        Vector3 dir = to - from;
        float len = dir.Length();
        dir /= len;
        if (arms.Stops(from, dir, len, _v, out ShotHit hit)) // (its last block's own face stands before its middle)
        {
            if (hit.Kind == HitKind.Block) return hit.Thing is Vessel { Structure: { Claim.Ours: true } };
            return hit.Thing is Rid; // (a tree's: a shot or two and it is gone)
        }
        // Past where the land has its collision, by the height of it.
        if (_v.Zone.HasGround)
            for (float d = Step; d < len - 1f; d += Step)
            {
                Vector3 p = from + dir * d;
                if (_v.Zone.Grounds.Natural(p.X, p.Z) > p.Y) return false;
            }
        return true;
    }
}
