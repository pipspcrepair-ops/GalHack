using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics.Engine;
using Godot;
using Slice.Surface;
using Wildlife;
using Layers = GalHack.Physics.Layers;

namespace Slice.Items;

/// <summary>What a ground container is.</summary>
public enum LootKind
{
    /// <summary>
    /// A body that lies where it fell, holding what it had: an animal's meat, hide and parts (a machine's
    /// salvage), a person's weapon, ammo and goods. Once the body is gone, by any means, what's left on it
    /// is in a bag where it lay.
    /// </summary>
    Corpse,
    /// <summary>
    /// A bag of someone's things: the one bag, the same everywhere. The sleeper's own (left on death with
    /// everything but the toolbar and the tool, or set down out of the inventory), what's left of a body
    /// once it's gone, and the bundle a frightened one tosses down to make you leave.
    /// </summary>
    Bag,
    /// <summary>
    /// A place's cache (a locker, a crate, a vault's strongbox): part of the place, drawn by it, and
    /// never taken away, empty or not (Empyrion's POI containers stay where they stand).
    /// </summary>
    Cache,
}

/// <summary>
/// A container on the ground: a grid of slots over its own storage, at a place in the zone. Only a bag has a body and a look of its
/// own (<see cref="IPlaced"/>): a corpse is its creature's, a cache its place's.
/// </summary>
public sealed class Lootable : IPlaced
{
    /// <summary>Its ID (ARCHITECTURE.md 4): a cache's from its place and cell, one made in play its world's next count.</summary>
    public ulong Id { get; init; }
    public LootKind Kind { get; init; }
    public string Name { get; init; }
    /// <summary>Where it is, in the frame of what holds it (the world's own for none): a bag's or a body's bottom, a cache's floor.</summary>
    public Vector3 Position;
    /// <summary>The same place in the world, and its up there, whatever holds it.</summary>
    public Vector3 WorldPosition => SurfaceZone.Frame(HeldBy) * Position;
    public Vector3 WorldUp => SurfaceZone.Frame(HeldBy).Basis * Up;
    public float Radius = 0.6f;
    public ItemGrid Grid { get; init; }
    public SharedStorage Storage => Grid.Storage;
    /// <summary>The creature this is the body of, while the wildlife still draws it.</summary>
    public Creature Creature;
    /// <summary>A body's: true once the body is no more (eaten, cleared away, blown apart, gathered).</summary>
    public Func<bool> Gone;
    /// <summary>A bag's colour, as it is drawn; a body's, that of the bag what's left of it ends up in.</summary>
    public Color Colour = Lootables.HideColour;
    public bool IsEmpty => Storage.IsEmpty;

    /// <summary>Who claims it (ARCHITECTURE.md 3): the Sleepers' bags and lockers are ours, marked on the compass and the map; a body, and what's left of one, is no one's.</summary>
    public Claim Claim { get; init; }
    /// <summary>Its label: whose things or body it was, of any kind (a sleeper, a person, a creature), or none. "Ours" never reads it.</summary>
    public object Owner;
    /// <summary>A bag in the air (tossed, or falling onto what is under it): how fast it goes; null once it rests.</summary>
    public Vector3? Flying;
    /// <summary>How it lies: turned its own way round, its up that of the face it rests on.</summary>
    public Basis Turn = Basis.Identity;
    public Vector3 Up => Turn.Y;

    /// <summary>A bag's (<see cref="IPlaced"/>); a corpse and a cache have none.</summary>
    public StaticBody3D Collider { get; init; }
    public Drawn Drawn { get; init; }
    public Slice.Vessels.Vessel HeldBy { get; set; }
    public Transform3D At { get => new(Turn, Position); set => (Turn, Position) = (value.Basis, value.Origin); }
    public bool Solid => Flying == null;

    /// <summary>The Husk its owner's body rose as, to be met about it (the game keeps one walking near while the bag lies), and the one walking now.</summary>
    public Species Risen;
    public Creature RisenNow;
}

/// <summary>
/// Every container lying in the world: creature bodies and bags. Each is a grid like any storage
/// (Empyrion's loot window), opened with E on it. Nothing here is ever deleted while it holds anything:
/// a container goes only once it is empty (and closed).
///
/// A bag is a sack drawn by code (its profile turned about its axis, tied at the neck, in its owner's
/// colour), with a collision shape of the same hull; where it is and how it lies are its own, and its world puts both there
/// (<see cref="SurfaceZone.Put"/>). It comes down on a real arc and rests on the first
/// face it meets under it, its bottom flat on that face: never in the air, never in the ground.
/// </summary>
public partial class Lootables : Node3D, ILookTargets
{
    public ItemCatalogue Items;
    public readonly List<Lootable> All = new();

    /// <summary>The containers sleepers have open right now (a body isn't taken away while open).</summary>
    public readonly HashSet<Lootable> Open = new();

    /// <summary>A container went for good: emptied and taken away, or a body gone (what was left on it now in a bag of its own).</summary>
    public event Action<Lootable> Removed;

    /// <summary>A bag came to rest.</summary>
    public event Action<Lootable> Landed;

    /// <summary>A bag's slots across and down: its world's rules' (set as the world makes it).</summary>
    public int[] BagSize { get; init; }

    /// <summary>The colour of a sleeper's own bag: the sleepers' clothes (every sleeper wears the one figure).</summary>
    public static Color YourColour => BagColour(Slice.Player.CharacterModel.Sleeper.Figure);

    /// <summary>The colour of someone's bag: their clothes' colour, gone toward their leather.</summary>
    public static Color BagColour(Figure f) => f.Cloth.Lerp(f.Leather, 0.35f);

    /// <summary>A bag of hide: what's left of an animal once its body is gone.</summary>
    public static readonly Color HideColour = new("7f5539");

    /// <summary>The world these lie in.</summary>
    SurfaceZone Zone => (SurfaceZone)GetParent();

    /// <summary>How fast things fall here, m/s²: the zone's own gravity (none in orbit).</summary>
    float Fall => Zone.Physics.Zone.Strength;

    /// <param name="id">its generated ID (a cache's) or the one it had (put back from its record); 0 for one made in play, which takes its world's next count</param>
    public Lootable Create(LootKind kind, string name, Vector3 at, int columns, int rows, Claim claim, Bill contents = null, ulong id = 0)
    {
        var storage = SharedStorage.Unbounded(Items, name, Zone.Game.ClockNow);
        bool bag = kind == LootKind.Bag;
        var loot = new Lootable
        {
            Id = id != 0 ? id : Zone.Game.Worlds.Made(Zone), Kind = kind, Name = name, Position = at, Claim = claim,
            Grid = new ItemGrid(storage, columns, rows, growable: true),
            Collider = bag ? new StaticBody3D { Name = "Bag", CollisionMask = 0 } : null, Drawn = bag ? new Drawn { Name = "Bag" } : null,
        };
        if (contents != null) storage.AddAll(contents);
        loot.Grid.Reconcile();
        All.Add(loot);
        return loot;
    }

    /// <summary>
    /// A bag set down on what is under a point, holding the items: its bottom flat on that face, upright to it. One put back from its record
    /// (<paramref name="id"/>) lies where it lay: its place was found when it was set down, and nothing there changed while its world was away.
    /// </summary>
    public Lootable Bag(Bill items, Vector3 at, string name, Color colour, Claim claim, object owner, ulong id = 0)
    {
        Lootable bag = NewBag(items, at, name, colour, claim, owner, id);
        Rest(bag, at, kept: id != 0);
        return bag;
    }

    /// <summary>A bag lying somewhere it can't stay (a cryopod's stand, kept for its sleeper) set down again near a point, as any bag is set down.</summary>
    public void SetDown(Lootable bag, Vector3 at) => Rest(bag, at);

    /// <summary>A bag thrown from a point (where it is held) to come down at another, on a real arc: a lob, up and down in well under a second; it rests where it first meets something under it.</summary>
    public Lootable Toss(Bill items, Vector3 from, Vector3 to, string name, Color colour, Claim claim, object owner)
    {
        Vector3 start = from + Vector3.Down * BagHeight * 0.5f; // (its bottom: held by its middle)
        Lootable bag = NewBag(items, start, name, colour, claim, owner);
        Vector3 flat = new(to.X - start.X, 0f, to.Z - start.Z);
        float time = Math.Clamp(0.35f + flat.Length() * 0.06f, 0.4f, 1f);
        bag.Flying = new Vector3(flat.X / time, (to.Y - start.Y) / time + 0.5f * Fall * time, flat.Z / time);
        Zone.Put(bag);
        return bag;
    }

    /// <summary>What's left of a body once it's gone, in one bag set down where it lay (owner), with the body's claim: nothing left, no bag.</summary>
    public Lootable Leftovers(Bill items, Vector3 at, Color colour, Claim claim, object owner) =>
        items.IsEmpty ? null : Bag(items, at, "Bag", colour, claim, owner);

    /// <summary>
    /// Puts things down with their claim and label: into a bag of the same claim and label lying within 2.5 m of a spot, or a new
    /// one set down there. A stranger's cargo spills into a bag that is theirs, never ours.
    /// </summary>
    public Lootable Spill(Bill items, Vector3 at, Claim claim, object owner)
    {
        if (items == null || items.IsEmpty) return null;
        Lootable near = All.Where(l => l.Kind == LootKind.Bag && l.Claim == claim && Equals(l.Owner, owner) && l.Flying == null && l.WorldPosition.DistanceTo(at) < 2.5f).OrderBy(l => l.WorldPosition.DistanceTo(at)).FirstOrDefault();
        if (near == null) return Kept(items, at, claim, owner, 0);
        near.Storage.AddAll(items);
        near.Grid.Reconcile();
        return near;
    }

    /// <summary>A bag of its own (never one it joins) with its claim's look: a spilt one's, or one put back from its record with its ID.</summary>
    public Lootable Kept(Bill items, Vector3 at, Claim claim, object owner, ulong id) =>
        claim.Ours ? Bag(items, at, "Your bag", YourColour, claim, owner, id) : Bag(items, at, "Bag", HideColour, claim, owner, id);

    /// <summary>A bag with its look and its hull, not yet put anywhere.</summary>
    Lootable NewBag(Bill items, Vector3 at, string name, Color colour, Claim claim, object owner, ulong id = 0)
    {
        Lootable bag = Create(LootKind.Bag, name, at, BagSize[0], BagSize[1], claim, items, id);
        bag.Owner = owner;
        bag.Colour = colour;
        bag.Radius = BagRadius;
        bag.Turn = new Basis(Vector3.Up, bag.Id % 64 * 2.4f); // (each lies its own way round)
        bag.Collider.AddChild(new CollisionShape3D { Shape = Hull() });
        BagLook(bag.Drawn, colour);
        return bag;
    }

    public override void _EnterTree() => WorldQuery.Of(this).Add(this);
    public override void _ExitTree() => WorldQuery.Of(this).Remove(this);

    /// <summary>
    /// The container a look meets first within reach (its world's look asks: <see cref="Layers.Usable"/>). Each is a ball round
    /// its middle a little bigger than what's drawn (a cache with its lid, a bag, a body's bulk): wherever the look lands on it,
    /// from any side or from above, it's that container, as long as nothing nearer stands in the way. The ball is met where the
    /// look enters it, not at its middle: a look that stops on a cache's own lid (a fifth of a metre short of its middle and
    /// more) is a look at the cache.
    /// </summary>
    bool ILookTargets.Along(uint layers, Vector3 eye, Vector3 dir, float reach, out LookTarget hit)
    {
        hit = default;
        if ((layers & Layers.Usable) == 0) return false;
        Lootable best = null;
        float distance = reach;
        foreach (Lootable l in All)
        {
            // A body is searched wherever the look lands on it as it lies (fallen, tumbled): its drawn parts.
            if (l.Kind == LootKind.Corpse && l.Creature != null && DrawnOf?.Invoke(l.Creature) is Node3D drawn && drawn.Visible && Along(drawn, eye, dir, distance) is float at)
            {
                distance = at;
                best = l;
                continue;
            }
            Vector3 c = l.WorldPosition + l.WorldUp * (l.Kind switch { LootKind.Corpse => l.Radius * 0.6f, LootKind.Bag => BagHeight * 0.5f, _ => 0.25f });
            float r = l.Radius + 0.25f, along = (c - eye).Dot(dir), off = (eye + dir * along - c).Length();
            if (off > r) continue;
            float enter = along - MathF.Sqrt(r * r - off * off);
            if (along < 0f || enter > distance) continue;
            distance = MathF.Max(0f, enter);
            best = l;
        }
        if (best == null) return false;
        hit = new LookTarget(distance, -dir, best);
        return true;
    }

    /// <summary>A creature's drawn body (its view), while the wildlife still draws it (set by the game): what a look at its body meets.</summary>
    public Func<Creature, Node3D> DrawnOf;

    /// <summary>Where a look first meets any drawn part of a body (each part's box as posed, a little grown), within reach; null if it misses.</summary>
    static float? Along(Node3D body, Vector3 eye, Vector3 dir, float reach)
    {
        float? best = null;
        foreach (Node n in body.GetChildren())
        {
            if (n is not MeshInstance3D mi || !mi.Visible || mi.Mesh == null) continue;
            Aabb box = mi.Mesh.GetAabb().Grow(0.06f);
            if (box.Size.LengthSquared() < 1e-6f) continue;
            Transform3D inv = mi.GlobalTransform.AffineInverse();
            Vector3 o = inv * eye, d = inv.Basis * dir;
            float near = 0f, far = reach;
            bool hit = true;
            for (int k = 0; k < 3 && hit; k++)
            {
                float lo = box.Position[k], hi = box.End[k];
                if (MathF.Abs(d[k]) < 1e-6f) { if (o[k] < lo || o[k] > hi) hit = false; continue; }
                float t0 = (lo - o[k]) / d[k], t1 = (hi - o[k]) / d[k];
                if (t0 > t1) (t0, t1) = (t1, t0);
                near = MathF.Max(near, t0);
                far = MathF.Min(far, t1);
                if (near > far) hit = false;
            }
            if (hit && (best == null || near < best)) best = near;
        }
        return best;
    }

    /// <summary>Where a creature's body is in the zone, while the wildlife still draws it (set by the game).</summary>
    public Func<Creature, Vector3> BodyAt;

    /// <summary>Empty ones go the moment they're emptied, open or not (owner, 17 Nov: "it shouldn't wait until we close the menu"); bags in the air come down; a body goes where its creature's body goes (it falls off a ledge, it lets go of a ceiling), and once the body is gone what's left on it is in a bag where it lay.</summary>
    public void Tick()
    {
        float dt = (float)GetPhysicsProcessDeltaTime();
        for (int i = All.Count - 1; i >= 0; i--)
        {
            Lootable l = All[i];
            if (l.IsEmpty && l.Kind != LootKind.Cache)
            {
                Open.Remove(l); // its panel closes with it (the game sees it gone)
                if (l.Kind == LootKind.Bag) SurfaceZone.TakeAway(l);
                All.RemoveAt(i);
                if (l.Creature != null) l.Creature.MeatLeft = 0f; // the wildlife clears the body away
                Removed?.Invoke(l);
                continue;
            }
            if (l.Flying is Vector3 v) { Fly(l, v, dt); continue; }
            if (l.Gone?.Invoke() == true && !Open.Contains(l))
            {
                Leftovers(l.Storage.Contents, l.Position, l.Colour, l.Claim, l.Owner);
                All.RemoveAt(i);
                Removed?.Invoke(l);
                continue;
            }
            if (l.Creature != null && !l.Creature.Removed && BodyAt != null && BodyAt(l.Creature) is var at && at.DistanceSquaredTo(l.Position) > 1e-4f) l.Position = at;
        }
    }

    /// <summary>
    /// The wildlife moved bodies (<see cref="Surface.WildlifePatch.BodiesMoved"/>): each body's container follows its creature, now the
    /// one carried across (gone when that one is taken away, as <see cref="Game.Game.Corpse"/> has a creature's), or, with none (the
    /// body let go to lie where no patch holds it), stays where it is, its body no one's to draw until it is brought back.
    /// </summary>
    public void Rebind(IReadOnlyDictionary<Creature, Creature> moved)
    {
        foreach (Lootable l in All)
        {
            Creature was = l.Creature ?? l.Owner as Creature;
            if (was == null || !moved.TryGetValue(was, out Creature now)) continue;
            l.Creature = now;
            if (now == null) continue;
            l.Owner = now;
            l.Gone = () => now.Removed;
        }
    }

    /// <summary>Each loose thing past an edge of the map goes round it alone (<see cref="Surface.SurfaceZone.Wrap"/>), one in a structure's cabin with the structure.</summary>
    public void Wrap(Func<Vector3, Vector3> wrapOf)
    {
        foreach (Lootable l in All)
        {
            if (l.HeldBy != null) continue;
            Vector3 by = wrapOf(l.Position);
            if (by == Vector3.Zero) continue;
            l.Position += by;
            if (l.Kind == LootKind.Bag) Zone.Put(l);
        }
    }

    // ---- A bag in the air, and at rest ------------------------------------------------------------

    /// <summary>A step of a bag's flight, its bottom along the arc: a floor it meets takes it; a wall or a trunk turns it straight down.</summary>
    void Fly(Lootable l, Vector3 v, float dt)
    {
        Vector3 from = l.Position, to = from + v * dt;
        if (WorldQuery.Of(this).Ray(from + Vector3.Up * 0.05f, to, Mask.Rest, out QueryHit hit))
        {
            Vector3 p = hit.Point, n = hit.Normal;
            if (n.Y > 0.5f) { Rest(l, p); return; }
            // (A wall or a trunk: off it. A ceiling: back down.)
            Vector3 side = new(n.X, 0f, n.Z);
            to = side.LengthSquared() > 1e-4f ? p + side.Normalized() * (BagRadius + 0.05f) : p + Vector3.Down * 0.05f;
            v = new Vector3(0f, MathF.Min(v.Y, 0f), 0f);
        }
        v += Vector3.Down * Fall * dt;
        l.Flying = v;
        l.Position = to;
        // Falling a long way with nothing met (no collision there yet): down on what's there.
        if (v.Y < -30f) Rest(l, to);
        else Zone.Put(l, going: true);
    }

    /// <summary>
    /// Sets a bag down where the world's placement query puts it near a point (in space, where it was let go if that is clear),
    /// lying on the face's height at its middle and round the edge of its bottom where those collide, and the slope they make: its
    /// bottom flat on that slope, never under any of it. One <paramref name="kept"/> goes back on the very spot.
    /// </summary>
    void Rest(Lootable l, Vector3 at, bool kept = false)
    {
        bool falling = l.Flying != null;
        l.Flying = null;
        // Where it lies: the world's placement query's spot (clear of every shape, on what is under it, seed and edits, collision or none);
        // tilted to the faces that collide right under it, where they do (with none, in space or far off, it lies level).
        Vector3 p = kept ? at : Spot(at), up = Vector3.Up;
        if (Under(p) is Vector3 mid && MathF.Abs(mid.Y - p.Y) < 0.2f)
        {
            p = mid;
            float e = BagFoot;
            float x0 = Under(p + new Vector3(-e, 0f, 0f))?.Y ?? p.Y, x1 = Under(p + new Vector3(e, 0f, 0f))?.Y ?? p.Y;
            float z0 = Under(p + new Vector3(0f, 0f, -e))?.Y ?? p.Y, z1 = Under(p + new Vector3(0f, 0f, e))?.Y ?? p.Y;
            up = new Vector3(-(x1 - x0) / (2f * e), 1f, -(z1 - z0) / (2f * e)).Normalized();
            // Lifted clear of any of the edge that stands proud of the slope through its middle; too steep to lie on, it sits level on the highest.
            if (up.Y < 0.7f) { up = Vector3.Up; p.Y = MathF.Max(p.Y, MathF.Max(MathF.Max(x0, x1), MathF.Max(z0, z1))); }
            else p.Y = MathF.Max(p.Y, MathF.Max((x0 + x1) * 0.5f, (z0 + z1) * 0.5f));
        }
        l.Position = p;
        Vector3 back = l.Turn.Z;
        Vector3 x = up.Cross(back).LengthSquared() > 1e-4f ? up.Cross(back).Normalized() : up.Cross(Vector3.Back).Normalized();
        l.Turn = new Basis(x, up, x.Cross(up));
        Zone.Put(l, falling);
        Landed?.Invoke(l);
    }

    /// <summary>A bag as the placement query reads it: an upright capsule, its sack's height and widest.</summary>
    public static readonly GalHack.Physics.StuckShape BagShape = new(BagHeight, BagRadius);

    /// <summary>Where a bag let go at a point lies: its world's placement query's spot.</summary>
    Vector3 Spot(Vector3 at) => Zone.Placement.Spot(at, null, BagShape);

    /// <summary>The first face a bag would rest on straight under a point (from a little above it), or null.</summary>
    Vector3? Under(Vector3 at) => WorldQuery.Of(this).Ray(at + Vector3.Up * 0.35f, at + Vector3.Down * 60f, Mask.Rest, out QueryHit hit) ? hit.Point : null;

    // ---- Looks ----------------------------------------------------------------------------------

    /// <summary>A bag's size: the sack's widest from its middle, its height, and how far out from its middle its flat bottom reaches, m.</summary>
    public const float BagRadius = 0.27f, BagHeight = 0.47f, BagFoot = 0.15f;

    /// <summary>The sack's profile from its flat bottom up, (out, up), m: a bulging body narrowing to a tied neck, the cloth flaring above the tie.</summary>
    static readonly Vector2[] Profile =
    {
        new(0f, 0f), new(0.17f, 0f), new(0.215f, 0.04f), new(0.235f, 0.13f), new(0.225f, 0.24f), new(0.185f, 0.32f),
        new(0.12f, 0.37f), new(0.055f, 0.395f), new(0.05f, 0.41f), new(0.085f, 0.45f), new(0.06f, 0.47f), new(0f, 0.465f),
    };

    static ArrayMesh _sack;
    static Shape3D _hull;
    static readonly Dictionary<Color, StandardMaterial3D> Cloths = new();

    /// <summary>The sack: its profile turned about its axis, wider one way than the other (a bag, not a pot).</summary>
    static ArrayMesh Sack()
    {
        if (_sack != null) return _sack;
        const int around = 14;
        static Vector3 At(int ring, int step)
        {
            float t = step * MathF.Tau / around;
            Vector2 r = Profile[ring];
            return new Vector3(MathF.Cos(t) * r.X * 1.15f, r.Y, MathF.Sin(t) * r.X * 0.88f);
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int k = 0; k < Profile.Length - 1; k++)
            for (int a = 0; a < around; a++)
            {
                Vector3 p0 = At(k, a), p1 = At(k, a + 1), p2 = At(k + 1, a + 1), p3 = At(k + 1, a);
                st.AddVertex(p0); st.AddVertex(p1); st.AddVertex(p2);
                st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p3);
            }
        st.GenerateNormals();
        return _sack = st.Commit();
    }

    /// <summary>The sack's own hull, as its collision: what stops you is what's drawn.</summary>
    static Shape3D Hull() => _hull ??= Sack().CreateConvexShape(true, false);

    static StandardMaterial3D Cloth(Color c)
    {
        if (Cloths.TryGetValue(c, out var m)) return m;
        if (Cloths.Count > 64) Cloths.Clear();
        return Cloths[c] = new StandardMaterial3D { AlbedoColor = c, Roughness = 0.9f };
    }

    /// <summary>A bag's look: the sack in its owner's colour, and the cord round its neck.</summary>
    static void BagLook(Node3D root, Color colour)
    {
        root.AddChild(new MeshInstance3D { Name = "Sack", Mesh = Sack(), MaterialOverride = Cloth(colour) });
        root.AddChild(new MeshInstance3D
        {
            Name = "Tie", Mesh = new TorusMesh { InnerRadius = 0.045f, OuterRadius = 0.068f, Rings = 12, RingSegments = 6 },
            MaterialOverride = Cloth(colour.Darkened(0.5f)), Position = Vector3.Up * 0.405f, Scale = new Vector3(1.1f, 1f, 0.9f),
        });
    }
}
