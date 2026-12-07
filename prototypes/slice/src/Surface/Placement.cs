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
    /// The nearest spot to <paramref name="near"/> clear of every shape, its feet on what is under them: on <paramref name="support"/>
    /// if it has room within the reach, else on anything. Nothing clear within the reach: over the point, on top of what stands there.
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

    /// <summary>Whether a shape standing on these feet is clear of every shape (the ground with room round it, blocks, trunks).</summary>
    public bool Clear(Vector3 feet, StuckShape shape) => Clear(feet, shape, new Shapes(this, feet, shape));

    Vector3? Search(Vector3 near, Vessel support, StuckShape shape, Shapes shapes)
    {
        bool ground = Zone.Grounds.Bodies.Count > 0;
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        foreach (Vector2 c in Columns)
        {
            if (c.Length() > bestDistance) break;
            float x = near.X + c.X, z = near.Z + c.Y;
            Vector3 feet;
            if (ground || support != null)
            {
                float floor = FloorAt(x, z, near.Y + MathF.Max(shape.Height * 0.5f, Grid), support, shapes);
                if (!float.IsFinite(floor)) continue;
                feet = new Vector3(x, floor + Lift, z);
            }
            else feet = new Vector3(x, near.Y, z); // nothing to stand on: in the open where it is
            float d = feet.DistanceTo(near);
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

    /// <summary>Clear of every shape: the ground (its density open, with room round the shape, as the stuck guard's fit asks), every block and trunk.</summary>
    bool Clear(Vector3 feet, StuckShape shape, Shapes shapes)
    {
        if (shapes.Blocked(feet + Vector3.Up * Room)) return false;
        float ring = shape.Radius + Room, diagonal = ring * 0.7071f;
        float bottom = feet.Y + shape.Radius, top = feet.Y + MathF.Max(shape.Height - 0.08f, shape.Radius);
        int steps = Math.Max(1, (int)MathF.Ceiling((top - bottom) / 0.4f));
        for (int i = 0; i <= steps; i++)
        {
            var axis = new Vector3(feet.X, bottom + (top - bottom) * i / steps, feet.Z);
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
        readonly List<(long Id, Vector3 At, float R)> _flora = new();
        readonly List<(Vector3 At, float R2, float Top)> _trunks = new();

        public Shapes(Placement p, Vector3 near, StuckShape shape)
        {
            _p = p;
            SurfaceZone zone = p.Zone;
            float reach = Reach + shape.Radius + Down;
            foreach (Vessel v in zone.Vessels)
                if (v.Body.WorldPosition.ToGodot().DistanceTo(near) < reach + StructureBridge.ShapeOf(v.Structure).Height + StructureBridge.ShapeOf(v.Structure).Radius)
                    _structures.Add(v);
            if (zone.Grounds.Bodies.Count == 0) return;
            List<FloraSolid> solids = zone.Scatter.Later(near.ToNumerics(), Reach + shape.Radius + Room).Result;
            ScatterSolids.Footprints(zone.Planet, solids, near, _flora);
            foreach (var (id, at, r) in _flora)
                if (!zone.Planet.Felled.Contains(id)) _trunks.Add((at, r * r, zone.Grounds.Natural(at.X, at.Z) + ScatterSolids.Underfoot));
        }

        /// <summary>Solid in a structure's blocks (the support's alone, if one is given) or, with none given, a standing place's.</summary>
        public bool Built(Vector3 p, Vessel only)
        {
            N.Vector3 q = p.ToNumerics();
            foreach (Vessel v in _structures)
                if ((only == null || v == only) && v.Structure.SolidAt(v.Body.ToLocal(q) / v.Structure.Grid.CellSize)) return true;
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
