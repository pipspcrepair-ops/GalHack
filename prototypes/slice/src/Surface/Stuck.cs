using System;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using PlanetSurface.Terrain;
using TerrainDigging.Terrain;
using N = System.Numerics;

namespace Slice.Surface;

/// <summary>
/// Keeps bodies out of a world's ground (stuck-safety), reading its <see cref="Ground"/>: the density the mesh is drawn from,
/// never the collision mesh; a body found inside goes where the world's one placement query (<see cref="Placement.Spot"/>) says.
///
/// Only ground with collision built round it is asked whether a body is in it: nothing can be stuck where nothing collides
/// (the guard runs every tick, and asking far off would make ground from the seed every tick). The planet has no edge, so
/// the only way out of the world is down through the floor, which counts as stuck for anything below the top of the atmosphere.
/// Riders are checked too, out on a hull or in anything as good as still, whose cabin has the ground in it (<see cref="PhysicsWorld.Outdoors"/>); under a roof in flight they are
/// their hull's to keep safe.
/// </summary>
public sealed class Stuck : IStuckField
{
    readonly Ground _ground;
    readonly TerrainStreamer _streamer;
    readonly Placement _placement;

    public float Ceiling = float.PositiveInfinity;

    /// <summary>Lowest cell any planet has: below it is out of the world.</summary>
    static readonly float Floor = Ground.MinChunkY * Ground.S;

    public Stuck(Ground ground, TerrainStreamer streamer, Placement placement)
    {
        _ground = ground;
        _streamer = streamer;
        _placement = placement;
    }

    public string Name => "ground";
    public Body Owner => null;

    public bool Applies(Body body) => PhysicsWorld.Outdoors(body);

    static BodyShape Of(StuckShape s) => new(s.Height, s.Radius);

    /// <summary>The ground's collision stands at this point: its column is live, on the world's tick (never the drawn mesh's arrival, which is the clock's).</summary>
    bool Loaded(N.Vector3 p) => _streamer.CollidesAt(p.ToGodot());

    public bool IsInside(Body body, N.Vector3 feet, StuckShape shape)
    {
        if (feet.Y < Floor && feet.Y < Ceiling) return true;
        if (!Loaded(feet) || !Loaded(feet + N.Vector3.UnitY * shape.Height)) return false;
        if (body.Motion == Motion.Free) return _ground.Solid(feet + N.Vector3.UnitY * shape.FeetBelowOrigin);
        if (InsideSolid(feet, shape)) return true;
        return StuckResolver.IsInsideTerrain(_ground.Store, feet, Of(shape)) && !OnlyASliver(feet, shape);
    }

    /// <summary>
    /// Whether the solid at a body's core is no more than a one-cell pillar or ridge left between
    /// dug cells. The mesh, and so the collider, smooths such a sliver away (a walker stands in
    /// it, half a metre under the density's surface), so it doesn't bury anyone: ground that does
    /// reaches past the core on at least three sides.
    /// </summary>
    bool OnlyASliver(N.Vector3 feet, StuckShape shape)
    {
        const float Beside = 0.7f;
        float bottom = feet.Y + shape.Radius, top = feet.Y + MathF.Max(shape.Height - shape.Radius, shape.Radius);
        for (float y = bottom; y <= top; y += 0.4f)
        {
            var core = new N.Vector3(feet.X, y, feet.Z);
            if (!_ground.Solid(core, StuckResolver.InsideThreshold)) continue;
            int sides = 0;
            if (_ground.Solid(core + N.Vector3.UnitX * Beside)) sides++;
            if (_ground.Solid(core - N.Vector3.UnitX * Beside)) sides++;
            if (_ground.Solid(core + N.Vector3.UnitZ * Beside)) sides++;
            if (_ground.Solid(core - N.Vector3.UnitZ * Beside)) sides++;
            if (sides >= 3) return false;
        }
        return true;
    }

    public bool Fits(Body body, N.Vector3 feet, StuckShape shape) =>
        feet.Y > Floor && (!Loaded(feet) || StuckResolver.Fits(_ground.Store, feet, Of(shape)));

    public bool IsSolid(Body body, N.Vector3 point) =>
        point.Y < Floor || (Loaded(point) && _ground.Solid(point, StuckResolver.InsideThreshold));

    public bool Supports(Body body, N.Vector3 feet)
    {
        N.Vector3 below = feet - N.Vector3.UnitY * 0.3f;
        return Loaded(below) && _ground.Material(below) != CellMaterial.Air;
    }

    /// <summary>The undug surface, a little over: digging only ever lowers the ground, so nothing solid lies above it.</summary>
    public float TopAt(Body body, float x, float z) => _ground.Natural(x, z) + 0.5f;

    /// <summary>In a trunk or a boulder a walker has grown a collider round (the streamer's known solids).</summary>
    bool InsideSolid(N.Vector3 feet, StuckShape shape) => _streamer.OutOfSolids(feet.ToGodot(), shape.Height, shape.Radius) != null;

    /// <summary>Out of the ground, or back from under the world, where the world's placement query says: the nearest spot clear of every shape.</summary>
    public bool TryFindOpen(Body body, N.Vector3 feet, StuckShape shape, out N.Vector3 openFeet)
    {
        N.Vector3 near = feet.Y < Floor ? feet with { Y = _ground.Natural(feet.X, feet.Z) } : feet;
        openFeet = _placement.Spot(near.ToGodot(), null, shape).ToNumerics();
        return true;
    }
}
