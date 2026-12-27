using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using Planets.Gen;
using Slice.Vessels;
using FloraSolid = PlanetSurface.Terrain.FloraSolid;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// The one placement query (ARCHITECTURE.md 6, Placement; T2.3 slice 3a), used by every spawn, login, restore and fallback: given
/// a point to be near, optionally a support and a shape (an upright capsule on its feet), the nearest spot in the world's frame
/// clear of every shape, standing on that support if it has room, else the nearest anywhere under the same holder. It reads the
/// world's <see cref="Grounds"/> (seed and edits) and the shapes' own data (every structure's blocks, every standing place's blocks,
/// the scatter's trunks and rocks), never the streamed collision, so it answers the same with no interest point near.
/// A world with no ground (space) has nothing to stand on: the spot is the nearest clear point. The holder is the world until
/// cabins hold things (T2.7).
/// </summary>
public sealed class Placement
{
    SurfaceZone Zone { get; }

    public Placement(SurfaceZone zone) => Zone = zone;

    /// <summary>Whether a point is in a standing place's built blocks (set by whoever stands the places; none until then).</summary>
    public Func<Vector3, bool> Places = _ => false;

    /// <summary>How far round the point a spot is looked for, m, and the grid it is looked on.</summary>
    const float Reach = 16f, Grid = 0.5f;

    /// <summary>Over a floor, m: a spot's feet stand this far over what is under them.</summary>
    const float Lift = 0.05f;

    /// <summary>The room a shape keeps round it (as the stuck guard's fit asks), m, and the least the ground's density is under zero there.</summary>
    const float Room = 0.12f, Open = -0.05f;

    /// <summary>Under a point, how far down a floor is looked for in a structure or a place, m; from inside one, how far up its top.</summary>
    const float Down = 40f, Up = 16f, Fine = 0.25f;

    /// <summary>Column offsets, nearest first: the grid within the reach.</summary>
    static readonly Vector2[] Columns = MakeColumns();

    static Vector2[] MakeColumns()
    {
        var list = new List<Vector2>();
        int n = (int)(Reach / Grid);
        for (int z = -n; z <= n; z++)
            for (int x = -n; x <= n; x++)
                if (x * x + z * z <= n * n) list.Add(new Vector2(x, z) * Grid);
        list.Sort((a, b) => a.LengthSquared() != b.LengthSquared() ? a.LengthSquared().CompareTo(b.LengthSquared())
            : a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return list.ToArray();
    }

    /// <summary>
    /// The nearest spot clear of every shape, its feet on what is under them, to where a thing at <paramref name="near"/> comes to
    /// rest straight down (or, in a block or the ground, on top of what it is in): on <paramref name="support"/> if it has room within
    /// the reach, else on anything. Nothing clear within the reach: over the point, on top of what stands there.
    /// </summary>
    public Vector3 Spot(Vector3 near, Vessel support, StuckShape shape)
    {
        var shapes = new Shapes(this, near, shape);
        if (support != null && Search(near, support, shape, shapes) is Vector3 on) return on;
        if (Search(near, null, shape, shapes) is Vector3 any) return any;
        // Over it, on top of all of it (a sky is always clear).
        float floor = FloorAt(near.X, near.Z, near.Y + Down, null, shapes);
        var feet = new Vector3(near.X, float.IsFinite(floor) ? floor + Lift : near.Y, near.Z);
        while (!Clear(feet, shape, shapes)) feet.Y += Grid;
        return feet;
    }

    Vector3? Search(Vector3 near, Vessel support, StuckShape shape, Shapes shapes)
    {
        bool stands = Zone.Grounds.Bodies.Count > 0 || support != null;
        float from = near.Y + MathF.Max(shape.Height * 0.5f, Grid);
        // Nearness is reckoned from where it would come to rest straight under the point (with nothing to stand on, the point).
        Vector3 rest = near;
        if (stands && FloorAt(near.X, near.Z, from, support, shapes) is var under && float.IsFinite(under)) rest = near with { Y = under + Lift };
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        foreach (Vector2 c in Columns)
        {
            if (c.Length() > bestDistance) break;
            float x = near.X + c.X, z = near.Z + c.Y;
            Vector3 feet = new(x, near.Y, z); // with nothing to stand on: in the open where it is
            if (stands)
            {
                float floor = FloorAt(x, z, from, support, shapes);
                if (!float.IsFinite(floor)) continue;
                feet.Y = floor + Lift;
            }
            float d = feet.DistanceTo(rest);
            if (d >= bestDistance || !Clear(feet, shape, shapes)) continue;
            best = feet;
            bestDistance = d;
        }
        return best;
    }

    /// <summary>
    /// The floor of a column at or under a height: the highest face, under it, of the support's blocks alone, or of anything
    /// (the ground, every structure and place); from inside a block, the top of what it is in. Negative infinity with none.
    /// </summary>
    float FloorAt(float x, float z, float from, Vessel support, Shapes shapes)
    {
        float ground = support == null ? Zone.Grounds.Top(x, z, from) : float.NegativeInfinity;
        float y = from;
        bool Solid(float h) => shapes.Built(new Vector3(x, h, z), support);
        if (Solid(y))
        {
            for (float climbed = 0f; climbed < Up && Solid(y); climbed += Fine) y += Fine;
            return Solid(y) ? float.NegativeInfinity : MathF.Max(ground, Face(y - Fine, y));
        }
        for (float bottom = MathF.Max(from - Down, ground); y - Fine > bottom; y -= Fine)
            if (Solid(y - Fine)) return MathF.Max(ground, Face(y - Fine, y));
        return ground;

        // Between a point in a block and one out of it, the face, to a centimetre.
        float Face(float inside, float outside)
        {
            for (int i = 0; i < 5; i++)
            {
                float mid = (inside + outside) * 0.5f;
                if (Solid(mid)) inside = mid; else outside = mid;
            }
            return outside;
        }
    }

    /// <summary>
    /// Clear of every shape (the ground with its density open, every block and trunk): the capsule up its middle, and round it, the
    /// hemispheres at its foot and head as they are and its sides with room to spare, as the stuck guard's fit asks.
    /// </summary>
    bool Clear(Vector3 feet, StuckShape shape, Shapes shapes)
    {
        float r = shape.Radius, h = MathF.Max(shape.Height, 2f * r);
        float Across(float up) => MathF.Sqrt(MathF.Max(0f, r * r - (r - up) * (r - up)));
        int steps = Math.Max(1, (int)MathF.Ceiling((h - 2f * Lift) / Fine));
        for (int i = 0; i <= steps; i++)
        {
            float y = Lift + (h - 2f * Lift) * i / steps;
            float ring = y < r ? Across(y) : y > h - r ? Across(h - y) : r + Room, diagonal = ring * 0.7071f;
            var axis = new Vector3(feet.X, feet.Y + y, feet.Z);
            if (shapes.Blocked(axis)
                || shapes.Blocked(axis + new Vector3(ring, 0f, 0f)) || shapes.Blocked(axis - new Vector3(ring, 0f, 0f))
                || shapes.Blocked(axis + new Vector3(0f, 0f, ring)) || shapes.Blocked(axis - new Vector3(0f, 0f, ring))
                || shapes.Blocked(axis + new Vector3(diagonal, 0f, diagonal)) || shapes.Blocked(axis - new Vector3(diagonal, 0f, diagonal))
                || shapes.Blocked(axis + new Vector3(diagonal, 0f, -diagonal)) || shapes.Blocked(axis - new Vector3(diagonal, 0f, -diagonal)))
                return false;
        }
        return true;
    }

    /// <summary>The shapes round one query, gathered once: the structures within its reach and the scatter's trunks and rocks there.</summary>
    sealed class Shapes
    {
        readonly Placement _p;
        readonly List<Vessel> _structures = new();
        readonly List<(Vector3 At, float R2, float Top)> _trunks = new();

        public Shapes(Placement p, Vector3 near, StuckShape shape)
        {
            _p = p;
            SurfaceZone zone = p.Zone;
            float reach = Reach + shape.Radius + Down;
            foreach (Vessel v in zone.Vessels)
                if (StructureBridge.ShapeOf(v.Structure) is var size && v.Body.WorldPosition.ToGodot().DistanceTo(near) < reach + size.Height + size.Radius)
                    _structures.Add(v);
            if (zone.Grounds.Bodies.Count == 0) return;
            List<FloraSolid> solids = TickJobs.Now(zone.Scatter.Later(near.ToNumerics(), Reach + shape.Radius + Room), "the trees round a place to stand");
            var flora = new List<(long Id, Vector3 At, float R)>();
            ScatterSolids.Footprints(zone.Planet, solids, near, flora);
            foreach (var (id, at, r) in flora)
                if (!zone.Planet.Felled.Contains(id)) _trunks.Add((at, r * r, zone.Grounds.Natural(at.X, at.Z) + ScatterSolids.Underfoot));
        }

        /// <summary>Solid in a structure's blocks (the support's alone, if one is given) or, with none given, a standing place's.</summary>
        public bool Built(Vector3 p, Vessel only)
        {
            N.Vector3 q = p.ToNumerics();
            foreach (Vessel v in _structures)
                if ((only == null || v == only) && v.Structure.SolidAt(v.Body.InParentToLocal(q) / v.Structure.Grid.CellSize)) return true;
            return only == null && _p.Places(p);
        }

        /// <summary>Anything solid at a point: the ground (its density over <see cref="Open"/>), a block, a trunk or a rock.</summary>
        public bool Blocked(Vector3 p)
        {
            if (_p.Zone.Grounds.Density(p) > Open || Built(p, null)) return true;
            foreach (var (at, r2, top) in _trunks)
            {
                float dx = p.X - at.X, dz = p.Z - at.Z;
                if (dx * dx + dz * dz < r2 && p.Y < top) return true;
            }
            return false;
        }
    }
}
