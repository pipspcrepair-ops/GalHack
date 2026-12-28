using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using Godot;
using PhysicsSandbox.World;
using N = System.Numerics;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// Trees against craft, by the rules alone (owner, 20 Dec: "the same speed at which we take damage from collisions based on mass and
/// speed, we'd use for colliding with trees. Trees can still topple, but it depends on their mass and the mass of the vehicle colliding
/// with them"): a craft's contacts with a grove of three trees, each a mass by its own size, against its contacts with the ground.
/// </summary>
public partial class PhysicsTest
{
    /// <summary>Trees by the part of them met: what the rules fell, and what they wear.</summary>
    sealed class Grove : IFloraField
    {
        readonly Dictionary<string, FloraTree> _parts = new();
        public readonly List<long> Felled = new();
        public (N.Vector3 Point, N.Vector3 Away) Told;
        public void Plant(FloraTree tree, params string[] parts) { foreach (string p in parts) _parts[p] = tree; }
        public bool TreeAt(object part, out FloraTree tree) => _parts.TryGetValue((string)part, out tree);
        public void Fell(long tree, N.Vector3 point, N.Vector3 away)
        {
            Felled.Add(tree);
            Told = (point, away);
        }
        public void Uproot(IEnumerable<(long Plant, N.Vector3 Root)> plants) { }
        public void Wear(long tree, float share, N.Vector3 point, N.Vector3 away)
        {
            Told = (point, away);
            foreach (var (k, t) in _parts.Where(p => p.Value.Id == tree).ToList()) _parts[k] = t with { Left = t.Left - share };
        }
    }

    /// <summary>A hit as the rules left it: whether the tree was felled, how much of its speed the craft lost (into what it hit), and its damage.</summary>
    readonly record struct Struck(bool Felled, float Lost, float Damage, float Left);

    static readonly N.Vector3 Ahead = -N.Vector3.UnitZ;

    /// <summary>The rules the game plays by (physics.json).</summary>
    static readonly PhysicsRules Played = PhysicsRules.FromJson(System.IO.File.ReadAllText(SandboxWorld.DataPath("shared", "Physics", "physics.json")));

    /// <summary>One craft flown straight at parts of a grove in one move (or at the ground, stood on end: no grove), at a speed.</summary>
    static Struck Hit(float tonnes, float speed, Grove grove, string[] parts, N.Vector3 push = default, Surface surface = Surface.Flora, N.Vector3? normal = null)
    {
        N.Vector3 n = normal ?? -Ahead;
        var w = new PhysicsWorld(Played) { Flora = grove };
        Body craft = w.Register(new BodySpec { Kind = BodyKind.Vessel, Motion = Motion.Kinematic, Mass = tonnes * 1000f, Velocity = Ahead * speed, Label = "craft" });
        if (push != default) w.AddForce(craft, push, ForceKind.Thrust);
        int felled = grove?.Felled.Count ?? 0;
        var contacts = parts.Select(p => new Contact(Ahead * 2f, n, null, surface, p)).ToList();
        // (the sweep has slid it along what it met: nothing of its way into it left)
        N.Vector3 after = w.ResolveContacts(craft, contacts, Ahead * speed, MathX.Slide(Ahead * speed, n));
        return new Struck((grove?.Felled.Count ?? 0) > felled, speed - N.Vector3.Dot(after, Ahead), craft.Damage, N.Vector3.Dot(after, Ahead));
    }

    void TreeChecks()
    {
        PhysicsRules.FloraData flora = Played.Flora;
        FloraTree Tree(long id, float radius, float height) => new(id, radius, flora.MassOf(radius, height));
        FloraTree sapling = Tree(1, 0.1f, 6f), ordinary = Tree(2, 0.3f, 14f), giant = Tree(3, 2.35f, 30f);
        Grove Of(params FloraTree[] trees)
        {
            var g = new Grove();
            foreach (FloraTree t in trees) g.Plant(t, $"trunk {t.Id}", $"limb {t.Id}", $"crown {t.Id}");
            return g;
        }
        Struck At(float tonnes, float speed, FloraTree tree) => Hit(tonnes, speed, Of(tree), new[] { $"trunk {tree.Id}" });

        // Where the breaking energy is measured: rocks thrown at firs (Dorren & Berger 2006, 38.7 × DBH^2.31 J).
        var measured = new (float Cm, float Tall)[] { (20f, 15f), (30f, 20f), (45f, 26f), (60f, 30f) }.Select(t => (Ours: flora.BreakEnergy * flora.MassOf(t.Cm / 200f, t.Tall), Theirs: 38.7f * MathF.Pow(t.Cm, 2.31f))).ToList();
        Check(measured.All(e => e.Ours / e.Theirs is > 0.7f and < 1.4f), $"a tree takes the energy to break it that trees were measured to, 20 to 60 cm thick: {string.Join(", ", measured.Select(e => $"{e.Ours / 1000f:F0} kJ against {e.Theirs / 1000f:F0}"))}");

        // One tree, one speed, three masses.
        Struck light = At(5f, 12f, ordinary), middling = At(20f, 12f, ordinary), heavy = At(230f, 12f, ordinary);
        Check(!light.Felled && middling.Felled && heavy.Felled && light.Lost >= 12f && middling.Lost < 12f && heavy.Lost < middling.Lost * 0.25f && heavy.Lost > 0f,
            $"a {ordinary.Mass / 1000f:F1} t tree met at 12 m/s: it stops a 5 t craft and stands, a 20 t one breaks it and loses {middling.Lost:F2} m/s, a 230 t one {heavy.Lost:F2}");

        // One craft, one speed, three trees.
        Struck a = At(20f, 12f, sapling), b = middling, c = At(20f, 12f, giant);
        Check(a.Felled && b.Felled && !c.Felled && a.Lost < b.Lost && b.Lost < c.Lost && c.Lost >= 12f && a.Damage > 0f && a.Damage < b.Damage && b.Damage < c.Damage,
            $"a 20 t craft at 12 m/s loses {a.Lost:F2} m/s to a {sapling.Mass / 1000f:F2} t sapling, {b.Lost:F2} to a {ordinary.Mass / 1000f:F1} t tree and all of it to a {giant.Mass / 1000f:F0} t giant, which stands; hurt {a.Damage:F3}, {b.Damage:F3} and {c.Damage:F3}");

        // Three speeds at each.
        foreach (float tonnes in new[] { 20f, 230f })
            foreach (FloraTree tree in new[] { sapling, ordinary, giant })
            {
                var runs = new[] { 10f, 16f, 30f }.Select(v => At(tonnes, v, tree)).ToList();
                Check(runs[0].Damage < runs[1].Damage && runs[1].Damage < runs[2].Damage, $"a {tonnes:F0} t craft into a {tree.Mass / 1000f:F2} t tree at 10, 16 and 30 m/s: hurt {string.Join(", ", runs.Select(r => $"{r.Damage:F3}"))}, losing {string.Join(", ", runs.Select(r => $"{r.Lost:F2}{(r.Felled ? "" : " (it stands)")}"))} m/s");
            }

        // Damage starts at one speed, whatever is hit: a wall, a tree that stands, a tree that breaks.
        float safe = Played.Contacts.SafeSpeed;
        Struck Wall(float v) => Hit(20f, v, null, new[] { "wall" }, surface: Surface.Static);
        var under = new[] { Wall(safe - 0.05f), At(20f, safe - 0.05f, giant), At(20f, safe - 0.05f, ordinary) };
        var over = new[] { Wall(safe + 0.05f), At(20f, safe + 0.05f, giant), At(20f, safe + 0.05f, ordinary) };
        Check(under.All(h => h.Damage == 0f) && over.All(h => h.Damage > 0f) && over[1].Damage == over[0].Damage && over[2].Felled && over[2].Damage < over[1].Damage,
            $"a 20 t craft is unhurt at {safe - 0.05f:F2} m/s and hurt at {safe + 0.05f:F2} by a wall, by a tree that stands (as by the wall) and by one it breaks (less): {string.Join(", ", over.Select(h => $"{h.Damage:E1}"))}");

        // Hits add up.
        Grove worn = Of(ordinary);
        int hits = 0;
        for (; hits < 20 && worn.Felled.Count == 0; hits++) Hit(5f, 9f, worn, new[] { "trunk 2" });
        Check(hits is > 1 and < 6, $"a 5 t craft at 9 m/s is stopped by a {ordinary.Mass / 1000f:F1} t tree, which keeps what each hit wore off it: down at the {hits}. hit");

        // A tree met by several of its parts is met once; trees in a row each take the speed the last one left.
        Struck once = Hit(20f, 12f, Of(ordinary), new[] { "trunk 2", "limb 2", "crown 2" });
        FloraTree second = ordinary with { Id = 4 };
        Struck row = Hit(20f, 12f, Of(ordinary, second), new[] { "trunk 2", "trunk 4" }), next = At(20f, b.Left, second);
        Check(MathF.Abs(once.Lost - b.Lost) < 1e-4f && MathF.Abs(once.Damage - b.Damage) < 1e-6f && MathF.Abs(row.Left - next.Left) < 1e-3f && row.Damage >= b.Damage,
            $"trunk, limb and crown of one tree in one move cost what its trunk does ({once.Lost:F2} m/s); two trees in one move leave {row.Left:F2} m/s, one after the other {next.Left:F2}");
        Struck behind = Hit(20f, 12f, Of(sapling, giant), new[] { "trunk 1", "trunk 3" });
        Check(behind.Damage < a.Damage + c.Damage && behind.Damage > a.Damage && behind.Lost >= 12f, $"a giant behind a sapling is hit with the speed the sapling left: hurt {behind.Damage:F3}, less than {a.Damage + c.Damage:F3}");

        // A crown met on the slant of its leaves hands the whole blow to its stem, right ahead; a stem well off to one side takes little of it.
        N.Vector3 slant = N.Vector3.Normalize(new N.Vector3(0f, -1.7f, 1f));
        Struck leaf = Hit(20f, 12f, Of(ordinary with { Stem = Ahead * 6f }), new[] { "crown 2" }, normal: slant), aside = Hit(20f, 12f, Of(ordinary with { Stem = Ahead * 3f + N.Vector3.UnitX * 4f }), new[] { "crown 2" }, normal: slant);
        Check(leaf.Felled && MathF.Abs(leaf.Lost - b.Lost) < 0.01f && MathF.Abs(leaf.Damage - b.Damage) < 1e-6f && aside.Damage < b.Damage,
            $"a crown's slant turns no blow aside: the same tree met by its leaves takes {leaf.Lost:F2} m/s ({b.Lost:F2} by its trunk), hurt {leaf.Damage:F3} ({b.Damage:F3}); one whose stem stands off to a side, hurt {aside.Damage:F3}");

        // One it slides along, its stem right ahead: worn by the speed it was touched at, a third of the craft's, as the hull is hurt by it, and not by its way at the stem.
        FloraTree stout = new(5, 1.2f, 28_000f, Stem: Ahead * 3.5f);
        Grove slid = Of(stout), square = Of(stout);
        Struck glance = Hit(31f, 24f, slid, new[] { "trunk 5" }, normal: new N.Vector3(MathF.Sqrt(8f) / 3f, 0f, 1f / 3f)), touch = Hit(31f, 8f, square, new[] { "trunk 5" });
        slid.TreeAt("trunk 5", out FloraTree after);
        square.TreeAt("trunk 5", out FloraTree same);
        Struck next5 = Hit(31f, 19.6f, slid, new[] { "trunk 5" });
        Check(!glance.Felled && !touch.Felled && after.Left < 1f && MathF.Abs(after.Left - same.Left) < 1e-4f && !next5.Felled,
            $"a tree a craft slides along is worn as by the same touch met square, and stands up to the next blow: {after.Left:F3} of its strength left by a glance at 24 m/s that touches it at 8, {same.Left:F3} by 8 m/s straight at it; at 19.6 m/s next it {(next5.Felled ? "falls" : "stands")}");

        // Two it breaks, met at an angle to each other: the sweep slid it along both, and neither gives it any speed.
        var cross = new PhysicsWorld(Played) { Flora = Of(ordinary, ordinary with { Id = 9 }) };
        Body wide = cross.Register(new BodySpec { Kind = BodyKind.Vessel, Motion = Motion.Kinematic, Mass = 230_000f, Velocity = Ahead * 14f, Label = "craft" });
        N.Vector3 left = new(0.6f, 0f, 0.8f), right = new(-0.6f, 0f, 0.8f);
        N.Vector3 past = cross.ResolveContacts(wide, new[] { new Contact(Ahead, left, null, Surface.Flora, "trunk 2"), new Contact(Ahead, right, null, Surface.Flora, "trunk 9") },
            Ahead * 14f, MathX.Slide(MathX.Slide(Ahead * 14f, left), right));
        Check(past.Length() < 14f && N.Vector3.Dot(past, Ahead) > 13f, $"two trees broken at once, at an angle to each other, slow a 230 t craft at 14 m/s and never speed it up: {past.Length():F2} m/s after, {N.Vector3.Dot(past, Ahead):F2} of it ahead");

        // From rest, pushing: a heavy ship isn't held by a tree it outweighs a hundred times, a light one is.
        Struck Push(float tonnes) => Hit(tonnes, 0.16f, Of(ordinary), new[] { "trunk 2" }, push: Ahead * tonnes * 1000f * 10f);
        Check(Push(230f) is { Felled: true, Damage: 0f } && Push(20f) is { Felled: false, Damage: 0f }, $"pushing on a {ordinary.Mass / 1000f:F1} t tree from rest at 1 g, a 230 t craft has it over and a 20 t one is held, neither hurt");

        // Held by a deck that lies turned and leaning, a craft does to a tree what it does flown at it in the world the same way: the trees, and whatever the harm lands on, are told of it in the world.
        N.Quaternion lies = N.Quaternion.Normalize(N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, 2.1f) * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitX, 0.15f));
        N.Vector3 way = MathX.Rotate(N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, 0.7f), Ahead), stem = new N.Vector3(140f, 3f, -60f) + way * 5f;
        ((N.Vector3 Point, N.Vector3 Away) Told, ImpactInfo Hit, N.Vector3 After, bool Felled) Flown(bool held, FloraTree tree)
        {
            Grove grove = Of(tree with { Stem = stem });
            var w = new PhysicsWorld(Played) { Flora = grove };
            Body deck = held ? w.Register(new BodySpec { Kind = BodyKind.Vessel, Motion = Motion.Kinematic, Mass = 400_000f, Position = new N.Vector3(120f, 2f, -50f), Rotation = lies, Label = "deck" }) : null;
            N.Vector3 In(N.Vector3 at) => deck?.FromWorld(at) ?? at;
            N.Vector3 To(N.Vector3 dir) => Riding.DirectionToLocal(deck, dir);
            Body craft = w.Register(new BodySpec { Kind = BodyKind.Vessel, Motion = Motion.Kinematic, Mass = 20_000f, Position = In(stem - way * 6f), Velocity = To(way * 12f), Frame = deck, Label = "craft" });
            ImpactInfo hit = default;
            w.Impact += i => hit = i;
            // (met on the slant of its leaves, a metre to one side of its stem)
            N.Vector3 off = N.Vector3.Normalize(new N.Vector3(0f, -1.7f, 0f) - way), touch = stem - way * 1.5f + N.Vector3.UnitY * 4f + N.Vector3.Cross(way, N.Vector3.UnitY);
            N.Vector3 after = w.ResolveContacts(craft, new[] { new Contact(In(touch), To(off), null, Surface.Flora, $"crown {tree.Id}") }, To(way * 12f), To(MathX.Slide(way * 12f, off)));
            return (grove.Told, hit, Riding.DirectionToWorld(deck, after), grove.Felled.Count > 0);
        }
        foreach (FloraTree tree in new[] { ordinary, giant })
        {
            var (free, held) = (Flown(false, tree), Flown(true, tree));
            float point = N.Vector3.Distance(free.Told.Point, held.Told.Point), away = N.Vector3.Distance(free.Told.Away, held.Told.Away), where = N.Vector3.Distance(free.Hit.Point, held.Hit.Point),
                face = N.Vector3.Distance(free.Hit.Normal, held.Hit.Normal), apart = N.Vector3.Distance(free.After, held.After);
            Check(free.Felled == held.Felled && free.Felled == (tree.Id == ordinary.Id) && point < 0.01f && away < 0.01f && where < 0.01f && face < 0.001f && apart < 0.01f && MathF.Abs(free.Hit.Damage - held.Hit.Damage) < 1e-4f && free.Told.Point != default && (free.Hit.Damage > 0f || !free.Felled),
                $"a craft held by a deck that lies turned and leaning does to a {tree.Mass / 1000f:F1} t tree what one in the world does (felled {held.Felled} and {free.Felled}): it is told {point:F2} m from where the other tells it, and falls {away:F2} m apart; the harm lands {where:F2} m from the other's ({held.Hit.Damage:F3} and {free.Hit.Damage:F3}), and it goes on {apart:F2} m/s apart");
        }
    }
}
