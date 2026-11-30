using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GalHack.Items;

namespace GalHack.Deco;

/// <summary>
/// Floor geometry for dressing: a placement's footprint, what blocks a walkway, and a raster of
/// the room for path checks (an agent of a given width must get from every doorway to every other).
/// </summary>
public static class DecoLayout
{
    /// <summary>The piece's footprint in its own frame (x and z bounds) for a state and fall.</summary>
    public static (Vector3 Min, Vector3 Max) LocalBounds(DecoForge forge, DecoPiece p, DecoState state, DecoFall fall, bool doors)
    {
        bool declared = fall == DecoFall.None && !doors && state is not (DecoState.Open or DecoState.Buried);
        if (declared) return (new Vector3(-p.Width / 2, 0, -p.Depth / 2), new Vector3(p.Width / 2, p.Height, p.Depth / 2));
        DecoForge.Shape s = forge.ShapeOf(p.Id, state, fall, doors);
        return (s.Min, s.Max);
    }

    public static DecoRect Footprint(DecoForge forge, DecoPlacement pl)
    {
        DecoPiece p = forge.Catalogue.Piece(pl.Piece);
        var (min, max) = LocalBounds(forge, p, pl.State, pl.Fall, pl.Doors);
        return RectOf(min, max, pl.X, pl.Z, pl.Yaw);
    }

    public static DecoRect RectOf(Vector3 min, Vector3 max, float x, float z, float yaw)
    {
        Vector2 c = new((min.X + max.X) / 2, (min.Z + max.Z) / 2);
        Vector2 h = new((max.X - min.X) / 2, (max.Z - min.Z) / 2);
        return new DecoRect(new Vector2(x, z) + DecoGeo.Yaw(c, yaw), DecoGeo.Yaw(new Vector2(h.X, 0), yaw), DecoGeo.Yaw(new Vector2(0, h.Y), yaw));
    }

    /// <summary>Its height range above the room floor.</summary>
    public static (float Lo, float Hi) Heights(DecoForge forge, DecoPlacement pl)
    {
        DecoPiece p = forge.Catalogue.Piece(pl.Piece);
        var (min, max) = LocalBounds(forge, p, pl.State, pl.Fall, pl.Doors);
        return (pl.Y + min.Y, pl.Y + max.Y);
    }

    /// <summary>
    /// True if it stops someone walking: anything on the floor that isn't flat litter, and wall
    /// pieces that hang lower than head height. Things on tables and ceiling lamps don't.
    /// </summary>
    public static bool Blocks(DecoForge forge, DecoPlacement pl)
    {
        if (pl.Support >= 0) return false;
        DecoPiece p = forge.Catalogue.Piece(pl.Piece);
        if (p.WalkOver && pl.Fall == DecoFall.None) return false;
        if (p.WalkOver && p.Height <= 0.3f) return false;
        if (p.Mount == DecoMount.Ceiling && pl.Fall == DecoFall.None) return false;
        return Heights(forge, pl).Lo < 2.0f;
    }

    /// <summary>What a placement clashes by (<see cref="Clash(in Body, in Body)"/>), worked out once: a planner tries each new piece against every one it has set down.</summary>
    public readonly struct Body
    {
        public readonly int Assembly, Support;
        public readonly bool WalkOver;
        /// <summary>A rug (a floor covering laid under a room's furniture), and a piece that stands on the floor or a top.</summary>
        public readonly bool Rug, Stands;
        public readonly float Lo, Hi;
        /// <summary>Its footprint, the same a centimetre in all round, and the box round that (a rug's: round its cloth too).</summary>
        public readonly DecoRect Foot, Rect;
        public readonly Vector2 Min, Max;
        /// <summary>A rug's cloth as it is made (its look's shape, not its declared box).</summary>
        public readonly DecoRect Cloth;

        public Body(DecoForge forge, DecoPlacement pl)
        {
            DecoPiece p = forge.Catalogue.Piece(pl.Piece);
            (Assembly, Support, WalkOver) = (pl.Assembly, pl.Support, p.WalkOver);
            (Rug, Stands) = (p.WalkOver && p.Has("rug"), !p.WalkOver && p.Mount is DecoMount.Floor or DecoMount.Top);
            (Lo, Hi) = Heights(forge, pl);
            Foot = Footprint(forge, pl);
            Rect = Foot.Shrink(0.01f);
            (Min, Max) = Rect.Bounds();
            Cloth = default;
            if (!Rug) return;
            Cloth = Laid(forge, pl);
            var (lo, hi) = Cloth.Bounds();
            (Min, Max) = (Vector2.Min(Min, lo), Vector2.Max(Max, hi));
        }
    }

    /// <summary>
    /// Two placements that may not share floor: both block (or both stand on the floor), their heights overlap, and they
    /// aren't parts of one machine. A piece standing on the floor shares it with a rug only standing wholly on its cloth
    /// (<see cref="Rest"/> sets it on its top), never half on, half off; with anything else walked over (a site's scar or
    /// track, a mine's rails) as it falls.
    /// </summary>
    public static bool Clash(DecoForge forge, DecoPlacement a, DecoPlacement b) => Clash(new Body(forge, a), new Body(forge, b));

    public static bool Clash(in Body a, in Body b)
    {
        // Boxes a centimetre or more apart: the footprints can't overlap (far past any rounding in the test at the end).
        if (a.Min.X > b.Max.X + 0.01f || b.Min.X > a.Max.X + 0.01f || a.Min.Y > b.Max.Y + 0.01f || b.Min.Y > a.Max.Y + 0.01f) return false;
        if (a.Assembly >= 0 && a.Assembly == b.Assembly) return false;
        if (a.Support >= 0 || b.Support >= 0) return false;
        if (a.WalkOver != b.WalkOver) return a.WalkOver ? HalfOn(a, b) : HalfOn(b, a);
        if (a.Lo >= b.Hi - 0.01f || b.Lo >= a.Hi - 0.01f) return false;
        return a.Rect.Overlaps(b.Rect);
    }

    /// <summary>Whether a piece standing on the floor stands half on a rug, half off: over its cloth, not wholly within it.</summary>
    static bool HalfOn(in Body rug, in Body stood) => rug.Rug && stood.Stands && stood.Rect.Overlaps(rug.Cloth.Shrink(0.01f)) && !Within(stood.Foot, rug.Cloth);

    /// <summary>What a walked-over piece lies over as it is made (a rug's own cloth, not its declared box), in its look.</summary>
    static DecoRect Laid(DecoForge forge, DecoPlacement pl)
    {
        DecoForge.Shape s = forge.ShapeOf(pl.Piece, pl.State, pl.Fall, pl.Doors, pl.Age, pl.Exposed);
        return RectOf(s.Min, s.Max, pl.X, pl.Z, pl.Yaw);
    }

    /// <summary>Whether a footprint lies wholly within another (to a millimetre).</summary>
    static bool Within(DecoRect r, DecoRect outer)
    {
        DecoRect s = r.Shrink(0.001f);
        return outer.Contains(s.Centre - s.U - s.V) && outer.Contains(s.Centre + s.U - s.V) && outer.Contains(s.Centre + s.U + s.V) && outer.Contains(s.Centre - s.U + s.V);
    }

    /// <summary>
    /// Every piece standing wholly on one walked over (a chair on a rug, a cart on its rails) set on that one's top, with
    /// what stands on it: never through it, its feet and whatever it lays on the floor in the rug's own plane. Run once
    /// a room's placements and looks are final (a rug's top is its look's: an old one's is worn thinner).
    /// </summary>
    public static void Rest(DecoForge forge, List<DecoPlacement> pls)
    {
        for (int i = 0; i < pls.Count; i++)
        {
            DecoPlacement s = pls[i];
            if (s.Support >= 0 || forge.Catalogue.Piece(s.Piece) is not { WalkOver: false, Mount: DecoMount.Floor or DecoMount.Top }) continue;
            float top = s.Y;
            foreach (DecoPlacement f in pls)
                if (f.Support < 0 && forge.Catalogue.Piece(f.Piece).WalkOver && !(f.Assembly >= 0 && f.Assembly == s.Assembly) && Within(Footprint(forge, s), Laid(forge, f)))
                    top = MathF.Max(top, f.Y + forge.ShapeOf(f.Piece, f.State, f.Fall, f.Doors, f.Age, f.Exposed).Max.Y);
            Raise(pls, i, top - s.Y);
        }
    }

    static void Raise(List<DecoPlacement> pls, int i, float by)
    {
        if (by <= 0f) return;
        pls[i].Y += by;
        for (int j = 0; j < pls.Count; j++)
            if (pls[j].Support == i) Raise(pls, j, by);
    }

    /// <summary>Inside the room, within a millimetre: not through a wall.</summary>
    public static bool Inside(DecoRoom room, DecoRect r, float eps = 0.001f)
    {
        // Its four corners, worked out as Corners() does them, with no iterator.
        return In(r.Centre - r.U - r.V) && In(r.Centre + r.U - r.V) && In(r.Centre + r.U + r.V) && In(r.Centre - r.U + r.V);
        bool In(Vector2 c) => c.X >= -eps && c.Y >= -eps && c.X <= room.Width + eps && c.Y <= room.Depth + eps;
    }
}

/// <summary>
/// The room floor as square cells, each counting the blocking footprints on it, with a
/// breadth-first search for an agent of k by k cells.
/// </summary>
public sealed class DecoRaster
{
    public readonly float Cell;
    public readonly int Nx, Nz;
    readonly int[] _count;
    // What Fits and Reach work in, kept for this raster's next call. What they return is good until the raster's next Fits or Reach.
    int[] _sum;
    bool[] _fit, _seen;
    Queue<int> _queue;
    List<int> _starts;

    public DecoRaster(float width, float depth, float cell)
    {
        Cell = cell;
        Nx = Math.Max(1, (int)MathF.Floor(width / cell + 1e-4f));
        Nz = Math.Max(1, (int)MathF.Floor(depth / cell + 1e-4f));
        _count = new int[Nx * Nz];
    }

    public bool Blocked(int i, int j) => _count[j * Nx + i] > 0;

    /// <summary>Adds (or with -1 removes) a footprint: every cell it covers, by a separating-axis test against the cell. Cells it is the
    /// first to cover go into <paramref name="covered"/>.</summary>
    public void Add(DecoRect r, int delta, List<int> covered = null)
    {
        DecoRect s = r.Shrink(0.005f);
        var (min, max) = s.Bounds();
        int i0 = Math.Max(0, (int)MathF.Floor(min.X / Cell)), i1 = Math.Min(Nx - 1, (int)MathF.Floor(max.X / Cell));
        int j0 = Math.Max(0, (int)MathF.Floor(min.Y / Cell)), j1 = Math.Min(Nz - 1, (int)MathF.Floor(max.Y / Cell));
        var half = new Vector2(Cell / 2, 0);
        var halfz = new Vector2(0, Cell / 2);
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                var cell = new DecoRect(new Vector2((i + 0.5f) * Cell, (j + 0.5f) * Cell), half, halfz);
                if (s.Overlaps(cell) && (_count[j * Nx + i] += delta) == 1 && delta == 1) covered?.Add(j * Nx + i);
            }
    }

    /// <summary>Where a k-by-k agent fits (its low corner cell), from a prefix sum of blocked cells.</summary>
    public bool[] Fits(int k)
    {
        var sum = _sum ??= new int[(Nx + 1) * (Nz + 1)]; // every entry is written below, the first row and column left at nought
        for (int j = 0; j < Nz; j++)
            for (int i = 0; i < Nx; i++)
                sum[(j + 1) * (Nx + 1) + i + 1] = (Blocked(i, j) ? 1 : 0) + sum[j * (Nx + 1) + i + 1] + sum[(j + 1) * (Nx + 1) + i] - sum[j * (Nx + 1) + i];
        var fit = _fit ??= new bool[Nx * Nz];
        Array.Clear(fit);
        for (int j = 0; j + k <= Nz; j++)
            for (int i = 0; i + k <= Nx; i++)
            {
                int s = sum[(j + k) * (Nx + 1) + i + k] - sum[j * (Nx + 1) + i + k] - sum[(j + k) * (Nx + 1) + i] + sum[j * (Nx + 1) + i];
                fit[j * Nx + i] = s == 0;
            }
        return fit;
    }

    /// <summary>The agent positions (low corner cells) standing in a doorway: against its wall, wholly within the opening.</summary>
    public List<int> DoorStarts(DecoRoom room, DecoDoor d, int k)
    {
        var list = new List<int>();
        DoorStarts(room, d, k, list);
        return list;
    }

    /// <summary>The same, added to a list the caller keeps.</summary>
    public void DoorStarts(DecoRoom room, DecoDoor d, int k, List<int> list)
    {
        float a = d.Offset - d.Width / 2, b = d.Offset + d.Width / 2;
        int lo = (int)MathF.Ceiling(a / Cell - 1e-4f), hi = (int)MathF.Floor(b / Cell + 1e-4f) - k;
        for (int t = lo; t <= hi; t++)
        {
            switch (d.Wall)
            {
                case DecoWall.North: if (t >= 0 && t + k <= Nx) list.Add(t); break;
                case DecoWall.South: if (t >= 0 && t + k <= Nx && Nz - k >= 0) list.Add((Nz - k) * Nx + t); break;
                case DecoWall.West: if (t >= 0 && t + k <= Nz) list.Add(t * Nx); break;
                default: if (t >= 0 && t + k <= Nz && Nx - k >= 0) list.Add(t * Nx + Nx - k); break;
            }
        }
    }

    /// <summary>Every position a k-by-k agent reaches from the starts.</summary>
    public bool[] Reach(IEnumerable<int> starts, int k, bool[] fit = null)
    {
        fit ??= Fits(k);
        bool[] seen = Seen();
        foreach (int s in starts) Start(s, fit, seen);
        return Flood(fit, seen);
    }

    /// <summary>The same from a list (no enumerator made).</summary>
    public bool[] Reach(List<int> starts, int k, bool[] fit = null)
    {
        fit ??= Fits(k);
        bool[] seen = Seen();
        for (int i = 0; i < starts.Count; i++) Start(starts[i], fit, seen);
        return Flood(fit, seen);
    }

    bool[] Seen()
    {
        var seen = _seen ??= new bool[Nx * Nz];
        Array.Clear(seen);
        (_queue ??= new Queue<int>()).Clear();
        return seen;
    }

    void Start(int s, bool[] fit, bool[] seen)
    {
        if (s >= 0 && s < fit.Length && fit[s] && !seen[s]) { seen[s] = true; _queue.Enqueue(s); }
    }

    bool[] Flood(bool[] fit, bool[] seen)
    {
        var q = _queue;
        while (q.Count > 0)
        {
            int c = q.Dequeue(), i = c % Nx, j = c / Nx;
            void Try(int ni, int nj)
            {
                if (ni < 0 || nj < 0 || ni >= Nx || nj >= Nz) return;
                int n = nj * Nx + ni;
                if (!seen[n] && fit[n]) { seen[n] = true; q.Enqueue(n); }
            }
            Try(i + 1, j); Try(i - 1, j); Try(i, j + 1); Try(i, j - 1);
        }
        return seen;
    }

    /// <summary>
    /// True if a walker as wide as the room's agent gets from the first doorway to every other; with
    /// one doorway, that it can at least get a metre and a half into the room.
    /// </summary>
    public bool DoorsJoined(DecoRoom room)
    {
        if (room.Doors.Count == 0) return true;
        int k = AgentCells(room);
        var starts = _starts ??= new List<int>();
        starts.Clear();
        DoorStarts(room, room.Doors[0], k, starts);
        return Joined(room, k, Reach(starts, k, Fits(k)));
    }

    /// <summary>The room's agent, cells across.</summary>
    public int AgentCells(DecoRoom room) => Math.Max(1, (int)MathF.Ceiling(room.Agent / Cell - 1e-4f));

    /// <summary><see cref="DoorsJoined"/> for where a walker <paramref name="k"/> cells across gets to from the first doorway.</summary>
    public bool Joined(DecoRoom room, int k, bool[] reach)
    {
        var starts = _starts ??= new List<int>();
        if (room.Doors.Count == 1)
        {
            var (at, inward) = room.DoorPoint(room.Doors[0]);
            for (int c = 0; c < reach.Length; c++)
            {
                if (!reach[c]) continue;
                var p = new Vector2((c % Nx + k / 2f) * Cell, (c / Nx + k / 2f) * Cell);
                if (Vector2.Dot(p - at, inward) >= MathF.Min(1.5f, MathF.Max(room.Width, room.Depth) * 0.4f)) return true;
            }
            return false;
        }
        for (int d = 1; d < room.Doors.Count; d++)
        {
            starts.Clear();
            DoorStarts(room, room.Doors[d], k, starts);
            bool joined = false;
            for (int i = 0; i < starts.Count && !joined; i++) joined = reach[starts[i]];
            if (!joined) return false;
        }
        return true;
    }
}
