using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;

namespace Slice.Game
{
    /// <summary>What a look met, in the zone's world (frame coordinates): a structure's block (its cell), a collider (and its body, as the physics server knows it), or a look target's thing.</summary>
    public readonly record struct LookHit(Vector3 Point, Vector3 Normal, float Distance, Vessel Vessel, Int3 Cell, GodotObject Collider, int Shape = -1, object Thing = null, Rid Rid = default)
    {
        /// <summary>A structure's block (its cell is <see cref="Cell"/>).</summary>
        public bool OnBlock => Vessel != null;
    }
}

namespace Slice.Surface
{
    public partial class SurfaceZone : ILookTargets
    {
        /// <summary>Every ray and shape query in this zone's world (ARCHITECTURE.md section 6).</summary>
        public WorldQuery Query => WorldQuery.Of(this);

        public override void _EnterTree() => Query.Add(this);
        public override void _ExitTree() => Query.Remove(this);

        /// <summary>
        /// What the zone itself answers a look with: its structures' field emitters, which have no collider (people, creatures
        /// and vessels pass through them, owner 16 Nov), met by their parts as the hulls they are on; and the plants of its
        /// ground's scatter the tool can cut.
        /// </summary>
        bool ILookTargets.Along(uint layers, Vector3 from, Vector3 dir, float reach, out LookTarget hit)
        {
            hit = default;
            if ((layers & Layers.Hull) != 0 && ForceFields.EmitterAlong(this, from, dir, reach, out Vessel v, out Int3 cell, out float d, out Vector3 normal))
            {
                hit = new LookTarget(d, normal, new FieldPart(v, cell));
                reach = d;
            }
            if ((layers & Layers.Plants) != 0 && Streamer != null && PlantAlong(from, dir, reach, out float p, out TerrainStreamer.PlantSighting plant))
                hit = new LookTarget(p, -dir, plant);
            return hit.Thing != null;
        }

        /// <summary>
        /// The plant a look meets, from the planet streamer's own scatter: each a column from its root up to about twice its scale,
        /// as wide as it really is, so a plant you aren't pointing at never takes the pulse from the ground you are.
        /// </summary>
        bool PlantAlong(Vector3 eye, Vector3 dir, float reach, out float best, out TerrainStreamer.PlantSighting found)
        {
            found = default;
            best = reach;
            bool any = false;
            var book = Streamer.World.Flora.Book.Plants;
            foreach (TerrainStreamer.PlantSighting seen in Streamer.FloraNear(eye, reach + 2f))
            {
                float s = seen.Scale;
                Vector3 mid = seen.Root + Vector3.Up * Mathf.Min(1.2f, s);
                float along = (mid - eye).Dot(dir);
                if (along < 0f || along >= best) continue;
                float trunk = seen.Plant >= 0 && seen.Plant < book.Count ? book[seen.Plant].TrunkRadius * s : 0f;
                if ((eye + dir * along - mid).Length() > Mathf.Max(0.35f + 0.3f * s, trunk + 0.3f)) continue;
                best = along;
                found = seen;
                any = true;
            }
            return any;
        }

        /// <summary>
        /// The look from a sleeper's eye along their aim, in the world they are really in: aboard a structure its cabin answers for
        /// it, so E, the tools and the shots work the same inside a pod as out on the ground, and nothing reaches through a wall you are behind.
        /// </summary>
        public bool Look(Survivor s, float reach, Mask mask, out LookHit hit) => Look(s.WorldEye(), s.WorldLook(), reach, mask, out hit, s.Aboard);

        /// <param name="aboard">The structure the look starts in (its cabin answers for it), or null.</param>
        /// <param name="skip">A collider passed by (the camera's own craft).</param>
        public bool Look(Vector3 eye, Vector3 dir, float reach, Mask mask, out LookHit hit, Vessel aboard = null, CollisionObject3D skip = null)
        {
            hit = default;
            Aboard from = aboard?.Cabin is { } cabin
                ? new Aboard(cabin, GodotMath.TransformOf(aboard.Body), aboard.Binding?.Collider is CollisionObject3D own ? own.GetRid() : default)
                : default;
            if (!Query.Look(eye, dir, reach, mask, out QueryHit q, from, skip?.GetRid() ?? default)) return false;
            Vessel v = q.Thing is FieldPart part ? part.Vessel : q.Cabin != null ? aboard : q.Thing == null ? VesselOf(Host.BodyOf(q.Collider)) : null;
            Int3 cell = q.Thing is FieldPart p ? p.Cell : v == null ? default
                : CellOf(v, v.Body.ToLocal(q.Point.ToNumerics()).ToGodot(), MathX.Unrotate(v.Body.Rotation, q.Normal.ToNumerics()).ToGodot());
            hit = new LookHit(q.Point, q.Normal, q.Distance, v, cell, q.Collider, q.Shape, q.Thing, q.Rid);
            return true;
        }

        /// <summary>The block a local hit is on: just inside the face it hit.</summary>
        static Int3 CellOf(Vessel v, Vector3 local, Vector3 localNormal) =>
            StructureBridge.CellAt(v.Structure, (local - localNormal * 0.02f).ToNumerics());
    }
}
