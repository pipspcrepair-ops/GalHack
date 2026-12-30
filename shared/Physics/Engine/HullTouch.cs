using System.Collections.Generic;
using Godot;

namespace GalHack.Physics.Engine;

/// <summary>
/// What a big loose structure touches, asked of the engine when somebody wants to know. The engine reports a body's contacts step by step if it is asked to, and then it keeps each of them
/// by itself: only where neither body is told of them does it join those of one flat face into a few (Jolt's manifold reduction, which Godot turns off for a body that reports). So a hulk on
/// its belly, told, had every triangle of the ground under every box of it worked out on its own: 8,000 at once and more, 24 ms a tick on a quiet machine, past the engine's room for them, and past that
/// things go through each other. Small bodies are told (<see cref="FreeBinding"/>): they have few to join, and spin off what they struck in the very tick. A big one is told only while it is fast
/// and has more than the ground in its way.
///
/// <para>Found by the hull's parts (<see cref="StructureShapes.Near(System.Func{Aabb, bool}, List{HullShape}, Stack{int}, int, Vector3)"/>), those on the side it is pushed from first, and
/// of the shapes there by the engine's own nearest contact, till each thing it touches has given the face that pushes it.</para>
/// </summary>
sealed class HullTouch
{
    /// <summary>One face it touches, in the space it was asked in: the point, the way it pushes the hull, whose it is (null: a body with no node), and whether it pushes the way asked about.</summary>
    public readonly record struct Face(Vector3 Point, Vector3 Normal, GodotObject Of, bool Pushes);

    public readonly List<Face> Faces = new();

    /// <summary>
    /// How near a face is touched, m: the engine keeps a body off what it lies on by up to 2 cm, and lets it as far in. And how much further than it stands it is asked against the push, m: the
    /// engine names one face a shape, the one it is deepest in, and of a slab that lies on a deck up against its wall that has to be the deck's.
    /// </summary>
    const float Skin = 0.02f, Press = 0.04f;

    /// <summary>The most things looked for, the most faces asked for till one meets the push squarely, and the most questions put to the engine in all.</summary>
    const int Things = 8, Tries = 8, Most = 400;

    /// <summary>A face that meets the push so squarely, to the cosine, is as good as any: no better one is looked for. (Of an edge's the engine names one between its two sides.)</summary>
    const float Square = 0.95f;

    /// <summary>How far another face has to push the way the first leaves open, and the way asked about, to be the other side of a notch, to the cosine. (A wall it scrapes doesn't push that way at all.)</summary>
    const float Across = 0.3f;

    readonly PhysicsShapeQueryParameters3D _ask = new() { Margin = Skin };
    readonly BoxShape3D _box = new();
    readonly Godot.Collections.Array<Rid> _without = new();
    readonly List<HullShape> _by = new();
    readonly List<(Face Face, Rid Of)> _found = new();
    readonly Stack<int> _left = new();

    /// <summary>What to ask, where the node stands: null where it stands nowhere (a copy put by in a structure whose space isn't in the tree).</summary>
    static PhysicsDirectSpaceState3D SpaceOf(CollisionObject3D node) => PhysicsServer3D.BodyGetSpace(node.GetRid()) is { IsValid: true } space ? PhysicsServer3D.SpaceGetDirectState(space) : null;

    /// <summary>
    /// Whether there is anything but the bare ground (<see cref="Layers.World"/>: what stands fixed there is the ground for a blow) in a box of a hull that stands there, of all that meets that
    /// node and whoever walks: hulls, wrecks and broken pieces, crates, trunks and crowns.
    /// </summary>
    public bool Any(Aabb box, CollisionObject3D node, Rid but, Transform3D at)
    {
        PhysicsDirectSpaceState3D space = SpaceOf(node);
        if (space == null) return false;
        Of(node, but);
        _ask.CollisionMask &= ~Layers.World;
        _box.Size = box.Size;
        _ask.Shape = _box;
        _ask.Transform = at * new Transform3D(Basis.Identity, box.GetCenter());
        return space.IntersectShape(_ask, 1).Count > 0;
    }

    /// <summary>What there is to be touched by that node: all it collides with but itself and that one, and whoever walks.</summary>
    void Of(CollisionObject3D node, Rid but)
    {
        _without.Clear();
        _without.Add(node.GetRid());
        if (but.IsValid) _without.Add(but);
        _ask.Exclude = _without;
        _ask.CollisionMask = node.CollisionMask | Layers.Player;
    }

    /// <summary>
    /// The faces a hull touches, standing <paramref name="at"/> in the space of <paramref name="node"/>, by what that node collides with (never <paramref name="but"/>) and by whoever walks:
    /// their masks have hulls, though no hull's has them, and for the engine it is enough that one of the two meets the other. Of each thing the one that pushes it <paramref name="pushed"/>'s way
    /// the most squarely, to the cosine <paramref name="facing"/> at least, or else what others it has. All that is fixed there is one thing. In a <paramref name="blow"/> one that doesn't
    /// meet the push squarely may have another across from it, the two sides of a notch: both count.
    /// </summary>
    public void Ask(StructureShapes shapes, CollisionObject3D node, Rid but, Transform3D at, Vector3 pushed, float facing, bool blow)
    {
        Faces.Clear();
        PhysicsDirectSpaceState3D space = SpaceOf(node);
        if (space == null) return;
        Of(node, but);
        at.Origin -= pushed * Press;
        int asked = 0;
        for (int thing = 0; thing < Things && asked < Most && Next(); thing++) { }

        // The next thing it touches: false where there is none.
        bool Next()
        {
            int best = Look(pushed, facing, _ => true);
            if (_found.Count == 0) return false;
            (Face face, Rid of) = _found[best >= 0 ? best : ^1];
            bool ground = best >= 0 && Ground(of);
            if (best < 0) foreach (var (its, whose) in _found) { if (whose == of) Faces.Add(its); } // (what else was found is asked about again, by itself)
            else
            {
                Faces.Add(face);
                Vector3 open = pushed - face.Normal * face.Normal.Dot(pushed);
                if (blow && face.Normal.Dot(pushed) < Square && Look(open.Normalized(), Across, f => f.Face.Normal.Dot(pushed) >= Across && (f.Of == of || ground && Ground(f.Of))) is >= 0 and var other)
                    Faces.Add(_found[other].Face with { Pushes = true });
            }
            if (ground) _ask.CollisionMask &= ~Layers.World;
            else
            {
                _without.Add(of);
                _ask.Exclude = _without;
            }
            return true;
        }

        // Which of the faces found, the hull gone through from the side that way pushes, pushes it that way the most squarely: -1 where none does so far and may count.
        int Look(Vector3 way, float least, System.Predicate<(Face Face, Rid Of)> counts)
        {
            _found.Clear();
            _left.Clear();
            _left.Push(0);
            (float Faces, int At) best = (least, -1);
            while (_left.Count > 0 && asked < Most)
            {
                _by.Clear();
                shapes.Near(Meets, _by, _left, 1, -way * at.Basis);
                foreach (HullShape s in _by)
                {
                    _ask.Shape = s.Shape;
                    _ask.Transform = at * s.Transform;
                    asked++;
                    Godot.Collections.Dictionary r = space.GetRestInfo(_ask);
                    if (r.Count == 0) continue;
                    Vector3 normal = r["normal"].AsVector3();
                    GodotObject of = r["collider_id"].AsUInt64() is > 0 and var id ? GodotObject.InstanceFromId(id) : null;
                    var found = (Face: new Face(r["point"].AsVector3(), normal, of, normal.Dot(pushed) >= facing), Of: r["rid"].AsRid());
                    float faces = normal.Dot(way);
                    if (faces >= best.Faces && counts(found)) best = (faces, _found.Count);
                    _found.Add(found);
                    if (_found.Count == Tries || best.At >= 0 && best.Faces >= Square) return best.At;
                }
            }
            return best.At;
        }

        bool Ground(Rid of) => (PhysicsServer3D.BodyGetCollisionLayer(of) & Layers.World) != 0;

        bool Meets(Aabb part)
        {
            _box.Size = part.Size + Vector3.One * (2f * Skin);
            _ask.Shape = _box;
            _ask.Transform = at * new Transform3D(Basis.Identity, part.GetCenter());
            asked++;
            return space.IntersectShape(_ask, 1).Count > 0;
        }
    }
}
