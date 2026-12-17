using System.Linq;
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
        /// The plant a look meets, from the planet streamer's own scatter: each its stem, from its root up to its height (at least
        /// about its scale), as wide as its trunk really is, so a plant you aren't pointing at never takes the pulse from the ground
        /// you are, and a beam meets a tall trunk at any height (a hover rig's laser, level with its deck). A tree being shredded
        /// stands drawn whole till it is eaten, though its trunk's and crown's colliders left with the scatter at its first bite, so
        /// it is met by the shape it is drawn with: its crown about its stem.
        /// </summary>
        bool PlantAlong(Vector3 eye, Vector3 dir, float reach, out float best, out TerrainStreamer.PlantSighting found)
        {
            found = default;
            best = reach;
            bool any = false;
            var book = Streamer.World.Flora.Book.Plants;
            foreach (var (seen, shredding) in Streamer.FloraNear(eye, reach + 2f).Select(p => (p, false)).Concat(Shredding.Select(p => (p, true))))
            {
                float s = seen.Scale;
                GalHack.Plants.Plant kind = seen.Plant >= 0 && seen.Plant < book.Count ? book[seen.Plant] : null;
                float trunk = (kind?.TrunkRadius ?? 0f) * s, top = Mathf.Max(Mathf.Min(1.2f, s), (kind?.Height ?? 0f) * s);
                float wide = shredding ? Crown(seen) : Mathf.Max(0.35f + 0.3f * s, trunk + 0.3f);
                if (Stem(eye, dir, seen.Root, top, out float along) > wide || along < 0f || along >= best) continue;
                best = along;
                found = seen;
                any = true;
            }
            return any;
        }

        /// <summary>How far a plant's crown reaches from its stem, m (its trunk's girth at least).</summary>
        public float Crown(in TerrainStreamer.PlantSighting p) =>
            SpeciesOf(p.Plant) is { } k ? Mathf.Max(k.CrownRadius, k.TrunkRadius) * p.Scale + 0.5f : 1f;

        /// <summary>How near a look comes to a stem standing from <paramref name="root"/> to <paramref name="top"/> m up, and how far along it that is (behind the eye: less than 0).</summary>
        static float Stem(Vector3 eye, Vector3 dir, Vector3 root, float top, out float along)
        {
            Vector3 w = eye - root;
            float b = dir.Y, d = dir.Dot(w), square = 1f - b * b;
            float h = Mathf.Clamp(square > 1e-6f ? (w.Y - b * d) / square : b < 0f ? top : 0f, 0f, top);
            along = h * b - d;
            return (eye + dir * along - (root + Vector3.Up * h)).Length();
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
                : CellOf(v, v.Body.ToLocal(q.Point.ToNumerics()).ToGodot(), MathX.Unrotate(v.Body.Rotation, q.Normal.ToNumerics()).ToGodot(), MathX.Unrotate(v.Body.Rotation, dir.ToNumerics()).ToGodot());
            hit = new LookHit(q.Point, q.Normal, q.Distance, v, cell, q.Collider, q.Shape, q.Thing, q.Rid);
            return true;
        }

        /// <summary>
        /// The block a local hit is on: just inside the face it hit. A hit on a block's edge lies on the next cell's boundary too, as
        /// near as floats go, and the face's normal says nothing across it, so it may round into the empty cell beside the block; then
        /// a centimetre on along the look, into what the look met.
        /// </summary>
        static Int3 CellOf(Vessel v, Vector3 local, Vector3 localNormal, Vector3 localDir)
        {
            Vector3 inside = local - localNormal * 0.02f;
            Int3 cell = StructureBridge.CellAt(v.Structure, inside.ToNumerics());
            return v.Structure.Has(cell) ? cell : StructureBridge.CellAt(v.Structure, (inside + localDir * 0.01f).ToNumerics());
        }
    }
}
