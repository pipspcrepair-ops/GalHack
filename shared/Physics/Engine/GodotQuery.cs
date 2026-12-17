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

    public bool Ray(N.Vector3 from, N.Vector3 to, uint mask, Body exclude, out RayHit hit)
    {
        hit = default;
        Rid skip = _host.BindingOf(exclude)?.Collider is CollisionObject3D o && GodotObject.IsInstanceValid(o) ? o.GetRid() : default;
        if (World == null || !World.Ray(from.ToGodot(), to.ToGodot(), Mask.Rules(mask), out QueryHit q, skip)) return false;
        GodotObject collider = q.Collider;
        Body body = _host.BodyOf(collider);
        Surface surface = body != null ? Surface.Body : SurfaceOf(collider);
        object part = null;
        if (collider == null)
        {
            // A body made on the physics server alone (the flora's): only then are its body and shape read (rays are many).
            Rid rid = q.Rid;
            surface = SurfaceOf(rid);
            part = PartOf(surface, rid, q.Shape);
        }
        hit = new RayHit(q.Point.ToNumerics(), q.Normal.ToNumerics(), body, surface, part);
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
