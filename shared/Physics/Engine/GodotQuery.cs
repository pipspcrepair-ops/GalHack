using Godot;
using N = System.Numerics;

namespace GalHack.Physics.Engine;

/// <summary>
/// Answers the core's ray questions through its world's <see cref="WorldQuery"/>, and tells the core what a collider is: a
/// registered body, the ground, water or something static.
/// </summary>
public sealed class GodotQuery : IWorldQuery
{
    readonly PhysicsHost _host;

    /// <summary>The world its host's bodies live in (set each tick by the host).</summary>
    public WorldQuery World;

    public GodotQuery(PhysicsHost host) => _host = host;

    public bool Ray(N.Vector3 from, N.Vector3 to, uint mask, Body asker, out RayHit hit)
    {
        hit = default;
        if (World == null) return false;
        Rid skip = _host.BindingOf(asker)?.Collider is CollisionObject3D o && GodotObject.IsInstanceValid(o) ? o.GetRid() : default;
        Body space = asker?.Frame;
        QueryHit q;
        if (space == null && !World.Nested)
        {
            if (!World.Ray(from.ToGodot(), to.ToGodot(), Mask.Rules(mask), out q, skip)) return false;
        }
        else
        {
            // Something is in something here: what the asker is in answers first, then every space out from it, and what each structure on the way holds.
            Vector3 a = (space == null ? from : space.WorldPoint(from)).ToGodot(), way = (space == null ? to : space.WorldPoint(to)).ToGodot() - a;
            float reach = way.Length();
            if (reach < 1e-6f || !World.Look(a, way / reach, reach, Mask.Rules(mask), out q, space == null ? null : OwnWorld.Of(_host.SpaceIn(space)), skip, _host.CabinOf(asker))) return false;
        }
        GodotObject collider = q.Collider;
        // (A cabin's own walls are its structure's.)
        Body body = q.Cabin is CabinWorld cabin && collider == cabin.Cabin ? _host.BodyOf(cabin.Hull) : _host.BodyOf(collider);
        Surface surface = body != null ? Surface.Body : SurfaceOf(collider);
        object part = null;
        if (collider == null)
        {
            // A body made on the physics server alone (the flora's): only then are its body and shape read (rays are many).
            Rid rid = q.Rid;
            surface = SurfaceOf(rid);
            part = PartOf(surface, rid, q.Shape);
        }
        N.Vector3 point = q.Point.ToNumerics(), normal = q.Normal.ToNumerics();
        hit = space == null ? new RayHit(point, normal, body, surface, part) : new RayHit(space.FromWorld(point), Riding.DirectionToLocal(space, normal), body, surface, part);
        return true;
    }

    /// <summary>The handle a flora hit carries for the game's flora field: its body and shape. Nothing for the rest.</summary>
    public static object PartOf(Surface surface, Rid body, int shape) => surface == Surface.Flora ? (body, shape) : null;

    /// <summary>What a body made on the physics server alone is (no node: the flora's), by its layer.</summary>
    public static Surface SurfaceOf(Rid body) => SurfaceOfLayer(PhysicsServer3D.BodyGetCollisionLayer(body));

    /// <summary>What an unregistered collider is, by its layer.</summary>
    public static Surface SurfaceOf(GodotObject collider) =>
        collider is CollisionObject3D o ? SurfaceOfLayer(o.CollisionLayer) : Surface.Static;

    /// <summary>A trunk, a boulder or a crown is flora.</summary>
    static Surface SurfaceOfLayer(uint layer) =>
        (layer & Layers.World) != 0 ? Surface.Ground : (layer & Layers.Water) != 0 ? Surface.Water : (layer & (Layers.Flora | Layers.Canopy)) != 0 ? Surface.Flora : Surface.Static;
}
