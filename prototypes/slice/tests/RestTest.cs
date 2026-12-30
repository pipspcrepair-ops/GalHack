using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Loose things that touch settle, sleep and wake as one (T4.9), on a fresh random world, on a base's deck and on the world's own ground.
/// - Left alone for ten minutes: a barrel standing clear, a stack of three crates, a loose Skiff, a barrel against a landed craft, two
///   crates leaning on each other, a tall crate leaning on a landed craft; on the ground, two crates side by side under a third, and a
///   crate against a craft landed there. Each sleeps throughout and moves under 1 mm.
/// - Three crates stacked at 5 g, the most any world has: they come to rest and stay there.
/// - One that floats slowly while its weight fades to nothing, too little at a time to wake a sleeper: with nothing pulling on it, it goes no faster.
/// - A sleeping pile wakes at once when one of it is struck, pushed over its friction or dug under, all of it, and nothing that
///   doesn't touch it; what lies on a landed craft wakes as it lifts off. (Wind on a thing at rest: WindTest, LooseTest.)
/// - A long wreck asleep across a hollow wakes when the ground under one end is dug away, far from its middle, and that end comes down.
/// - Sixty loose things in ten piles all sleep; what they cost a tick, while they settle and once they sleep, is printed.
///
/// Run: tools\test.ps1 -Scene res://tests/RestTest.tscn [-Extra '--part=alone|stack|fade|wake|yard|undermined','--ticks=36000','--shots=DIR']
/// (--shots with -Window saves each group as it lies, what has moved over a millimetre drawn in red where it lay.)
/// </summary>
public partial class RestTest : FocusScene
{
    protected override double WatchdogMinutes => 30;

    protected const float Still = 0.001f;
    const float Friction = FreeBinding.Friction;

    protected SurfaceZone Zone => Play.Game.Zone;
    protected float Gravity => Zone.Physics.Zone.Strength;

    /// <summary>The middle of the deck's top.</summary>
    protected Vector3 Floor;
    protected Vessel Host, Craft;
    static string Shots => Arg("shots");

    // ---- The things ---------------------------------------------------------------------------

    /// <summary>One loose thing, and what is read of it each tick it is watched.</summary>
    protected sealed class Thing
    {
        public string Name;
        public Body Body;
        /// <summary>Its node now: a structure's is another one in another space.</summary>
        public RigidBody3D Node => ((FreeBinding)Body.Tag).Rigid;
        public Vector3 From;
        public Quaternion Turn;
        public bool Pre;
        public int Ticks, Slept, Woken;
        public float Far;
        public Vector3 At => Node.GlobalPosition;
        public float Moved => (At - From).Length();
        public float Turned => Mathf.RadToDeg(Turn.AngleTo(Node.GlobalBasis.GetRotationQuaternion()));

        public void Start()
        {
            (From, Turn, Pre) = (At, Node.GlobalBasis.GetRotationQuaternion(), Node.Sleeping);
            (Ticks, Slept, Woken, Far) = (0, 0, 0, 0f);
        }

        public string Said => $"at most {Far * 1000f:F2} mm, {Moved * 1000f:F2} mm at the end, turned {Turned:F3} deg; asleep {(Ticks == 0 ? 0f : 100f * Slept / Ticks):F1}% of the time, woken in the step itself {Woken} times";
    }

    sealed partial class Reader : Node
    {
        public Action Tick, Frame;
        public override void _PhysicsProcess(double delta) => Tick?.Invoke();
        public override void _Process(double delta) => Frame?.Invoke();
    }

    protected readonly List<Thing> All = new();
    protected List<Thing> Watched;

    /// <summary>What the engine made of each thing in its last step (read before the world's own tick), and how each goes into the next.</summary>
    void Readers()
    {
        AddChild(new Reader
        {
            Name = "AfterTheStep", ProcessPhysicsPriority = -20,
            Tick = () =>
            {
                if (Watched == null) return;
                foreach (Thing t in Watched)
                {
                    t.Ticks++;
                    if (t.Node.Sleeping) t.Slept++;
                    else if (t.Pre) t.Woken++;
                    t.Far = MathF.Max(t.Far, t.Moved);
                }
            },
        });
        AddChild(new Reader
        {
            Name = "BeforeTheStep", ProcessPhysicsPriority = -5,
            Tick = () => { if (Watched != null) foreach (Thing t in Watched) t.Pre = t.Node.Sleeping; },
        });
    }

    /// <summary>A loose thing on the game's own binding for loose bodies, out of the weather.</summary>
    protected Thing Loose(string name, float mass, Shape3D shape, Transform3D at, Color? look = null)
    {
        Body b = Zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Crate, Motion = GalHack.Physics.Motion.Free, Label = name, Mass = mass, DragArea = 0.75f, Density = 450f,
            Shape = new StuckShape(0.4f, 0.2f, 0.2f), Position = at.Origin.ToNumerics(), Rotation = at.Basis.ToNumerics(),
        });
        var n = new RigidBody3D { Name = $"{name.Replace(" ", "").Replace(",", "")}{b.Id}", CollisionLayer = Layers.Props, CollisionMask = Layers.PropMask };
        n.AddChild(new CollisionShape3D { Shape = shape });
        n.AddChild(Look(shape, look ?? new Color("e85d04")));
        Zone.AddChild(n);
        Zone.Host.Bind(b, new FreeBinding(n, b)).Teleport();
        var t = new Thing { Name = name, Body = b };
        All.Add(t);
        return t;
    }

    static MeshInstance3D Look(Shape3D shape, Color c) => new()
    {
        Mesh = shape switch
        {
            BoxShape3D b => new BoxMesh { Size = b.Size },
            CylinderShape3D d => new CylinderMesh { TopRadius = d.Radius, BottomRadius = d.Radius, Height = d.Height },
            _ => shape.GetDebugMesh(),
        },
        MaterialOverride = new StandardMaterial3D { AlbedoColor = c, Roughness = 0.8f, Transparency = c.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled },
    };

    protected void Clear(IEnumerable<Thing> of)
    {
        foreach (Thing t in of.ToList())
        {
            All.Remove(t);
            if (Zone.VesselOf(t.Body) is { } v) { Zone.Remove(v); continue; }
            RigidBody3D node = t.Node;
            Zone.Physics.Unregister(t.Body);
            node.QueueFree();
        }
    }

    protected static readonly BoxShape3D Crate = new() { Size = Vector3.One * 0.8f }, Tall = new() { Size = new Vector3(0.5f, 1.2f, 0.8f) };
    protected static readonly CylinderShape3D Barrel = new() { Radius = 0.3f, Height = 0.9f };
    /// <summary>How far a leaning thing is tipped: 32 degrees, past the 23 where it would fall back upright.</summary>
    const float Tip = 0.56f;
    static float TippedUp => 0.6f * MathF.Cos(Tip) + 0.25f * MathF.Sin(Tip);

    static Transform3D Flat(Vector3 at, float turn = 0f) => new(new Basis(Vector3.Up, turn), at);

    /// <summary>Crates stacked as hands would (five at most): a centimetre over one another, none quite square on the one under it.</summary>
    protected List<Thing> Stack(string name, Vector3 foot, int count, float mass)
    {
        var off = new[] { Vector2.Zero, new Vector2(0.013f, -0.007f), new Vector2(-0.009f, 0.011f), new Vector2(0.006f, 0.014f), new Vector2(-0.012f, -0.005f) };
        return Enumerable.Range(0, count).Select(i => Loose($"{name}, crate {i + 1}", mass, Crate, Flat(foot + new Vector3(off[i].X, 0.41f + i * 0.81f, off[i].Y), 0.03f * i))).ToList();
    }

    /// <summary>Six crates in a pyramid, those in a row touching.</summary>
    protected List<Thing> Pile(string name, Vector3 foot)
    {
        var pile = new List<Thing>();
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 3 - row; i++)
                pile.Add(Loose($"{name}, row {row + 1}, crate {i + 1}", 100f, Crate, Flat(foot + new Vector3((i + row * 0.5f - 1f) * 0.8f, 0.4f + row * 0.8f + 0.002f, 0f))));
        return pile;
    }

    /// <summary>
    /// Where a shape swept level toward a craft, from 13 m off its middle, meets a side of it no further from upright than
    /// <paramref name="slant"/> (the height of its slope's normal), pressed 2 mm on; null if it meets none there.
    /// </summary>
    protected Transform3D? Beside(Vessel v, Shape3D shape, Basis turn, float y, Vector3 side, Vector3 along = default, float slant = 0.01f)
    {
        // In the space the craft is in, and in its axes: a base's, for one landed on its deck.
        var probe = new CharacterBody3D { CollisionLayer = 0, CollisionMask = Layers.Hull };
        probe.AddChild(new CollisionShape3D { Shape = shape });
        Zone.SpaceIn(v.Body.Frame).AddChild(probe);
        Transform3D into = v.Body.Frame is { } holds ? GodotMath.WorldTransformOf(holds).AffineInverse() : Transform3D.Identity;
        Basis back = into.Basis.Inverse();
        foreach (Vessel o in Zone.Vessels) if (o != v && o.Node is CollisionObject3D c) probe.AddCollisionExceptionWith(c);
        Vector3 middle = v.Body.WorldCenterOfMass.ToGodot();
        var at = new Transform3D(turn, new Vector3(middle.X, y, middle.Z) + side * 13f + along);
        var hit = new KinematicCollision3D();
        bool found = probe.TestMove(into * at, into.Basis * (side * -13f), hit, 0.001f) && MathF.Abs((back * hit.GetNormal()).Y) < slant;
        probe.Free();
        if (!found) return null;
        at.Origin += (back * hit.GetTravel()) with { Y = 0f } - side * 0.002f;
        return at;
    }

    /// <summary>Whether a thing lies on another: a centimetre lower it would be in it (whatever else it lies on, which would stop it first).</summary>
    protected bool LiesOn(Thing t, Body what)
    {
        var own = t.Node.GetChildren().OfType<CollisionShape3D>().First();
        var lower = new PhysicsShapeQueryParameters3D { Shape = own.Shape, Transform = new Transform3D(own.GlobalBasis, own.GlobalPosition + Vector3.Down * 0.01f), CollisionMask = Layers.PropMask, Margin = 0f };
        return Zone.GetWorld3D().DirectSpaceState.IntersectShape(lower, 64).Any(h => Zone.Host.BodyOf(h["collider"].AsGodotObject()) == what);
    }

    // ---- The run ------------------------------------------------------------------------------

    protected static int Ticks(float seconds) => Mathf.RoundToInt(seconds * Engine.PhysicsTicksPerSecond);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in SetUp()) yield return x;
        string part = Arg("part") ?? "all";
        if (part is "all" or "alone") foreach (int x in Alone(int.Parse(Arg("ticks") ?? "36000"))) yield return x;
        if (part is "all" or "stack") foreach (int x in Stacks()) yield return x;
        if (part is "all" or "fade") foreach (int x in Fades()) yield return x;
        if (part is "all" or "yard") foreach (int x in Yard()) yield return x;
        if (part is "all" or "wake") foreach (int x in Wakes()) yield return x;
        if (part is "all" or "undermined") foreach (int x in Undermined()) yield return x;
        if (part is "all" or "wake" or "back") foreach (int x in LiftOff()) yield return x;
    }

    /// <summary>The world playing, calm; a deck 41 by 29 m on flat ground, with a Skiff landed on it and the sleeper at its corner.</summary>
    protected IEnumerable<int> SetUp()
    {
        foreach (int x in Begin()) yield return x;
        Quiet(Play.Game);
        if (Zone.Weather.Sim is { } sim) sim.FrontsOff = true;
        Harness.Spare(Play.Game, "loose things are the subject, not the body");
        Zone.Physics.Rescued += r => GD.Print($"  (a stuck-rescue: {r.Body.Label}, {r.From} to {r.To}, inside {r.Inside})");
        Readers();
        Vector3 site = Play.FlatSpot(Play.Game.Survivor.WorldFeet, 45f, span: 26f);
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, site, 32f)} trees and boulders felled round the deck)");
        float top = float.NegativeInfinity;
        for (int dx = -21; dx <= 21; dx += 3) for (int dz = -15; dz <= 15; dz += 3) top = MathF.Max(top, Zone.Grounds.Natural(site.X + dx, site.Z + dz));
        var deck = new Structure(Zone.Data.Catalogue) { Name = "Deck" };
        BlockType plate = Zone.Data.Catalogue.Type("iron-plated");
        for (int x = -20; x <= 20; x++) for (int z = -14; z <= 14; z++) deck.Set(new Int3(x, 0, z), Building.Make(deck, plate));
        deck.DirtyChunks.Clear();
        var at = new Vector3(MathF.Round(site.X), MathF.Ceiling(top) + 1f, MathF.Round(site.Z));
        Host = Vessel.SpawnBase(Zone, deck, at.ToNumerics(), 0f);
        Floor = at + Vector3.Up * 0.5f;
        Play.Game.Survivor.PlaceOutside((Floor + new Vector3(-18.5f, 0.05f, 12.5f)).ToNumerics());
        var clock = Stopwatch.StartNew();
        while (Host.PendingShapes > 0 || !Zone.Streamer.ReadyAround(site, 1, needCollision: true) && clock.Elapsed.TotalSeconds < 60) yield return 0;
        foreach (int x in OnItsHull(Floor, v => Craft = v)) yield return x;
        if (Craft.Body.DockedTo != Host.Body) throw new InvalidOperationException("SET-UP MISS: the Skiff isn't parked on the deck");
        float step = MathF.BitIncrement(MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Z))) - MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Z));
        GD.Print($"  gravity {Gravity:F2} m/s2 ({Gravity / Units.StandardGravity:F2} g); the deck at {at}, one coordinate step there {step * 1000f:F2} mm");
        GD.Print($"  the engine's own rule of rest: allowed {Setting("allow_sleep")}, under {Setting("sleep_velocity_threshold")} m/s for {Setting("sleep_time_threshold")} s");
    }

    Structure Skiff() => TestRows.Ours(Zone.Data.Blueprint("starter.gbp"));

    /// <summary>
    /// A Skiff with its legs taken off and nothing in its power cells, let down 30 cm over a place: it comes to rest there on its hull and
    /// lands, by the game's own rules. (On its legs a craft's hull is over the head of whatever stands by it.)
    /// </summary>
    IEnumerable<int> OnItsHull(Vector3 at, Action<Vessel> made)
    {
        Structure s = Skiff();
        foreach (Int3 leg in s.Blocks().Where(b => s.TypeOf(b.block).Function == "gear").Select(b => b.pos).ToList()) s.Clear(leg);
        Vessel v = Vessel.Spawn(Zone, s, (at + Vector3.Up * 20f).ToNumerics(), 0f, landed: true);
        v.Controller.Place(v.Body, (at + Vector3.Up * (v.Body.Shape.FeetBelowOrigin + 0.3f)).ToNumerics(), 0f);
        v.Binding.Teleport();
        v.Power.ChargeMJ = 0f;
        for (int i = 0; i < Ticks(10f) && !v.Controller.Frozen; i++) yield return 0;
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        GD.Print($"  {v.Name}, {v.Body.Mass:F0} kg, on its hull: landed {v.Controller.Frozen}, parked on {v.Body.DockedTo?.Label ?? "nothing"}, its keel {(v.Body.WorldPosition.Y - v.Body.Shape.FeetBelowOrigin - at.Y) * 100f:F0} cm over {at}");
        if (!v.Controller.Frozen) throw new InvalidOperationException("SET-UP MISS: the Skiff didn't land on its hull");
        made(v);
    }

    /// <summary>
    /// <see cref="Craft"/>: a craft put down in the middle of the deck with its feet on it (<see cref="Vessel.Settle"/> stands one on the
    /// ground, not on a structure), where it takes hold by itself.
    /// </summary>
    IEnumerable<int> LandOnDeck(Structure s)
    {
        Craft = Vessel.Spawn(Zone, s, (Floor + Vector3.Up * 20f).ToNumerics(), 0f, landed: true);
        float feet = MathF.Max(Craft.Body.Shape.FeetBelowOrigin, Craft.Spec.LandingGear.Select(l => l.Length - l.Position.Y).DefaultIfEmpty(0f).Max());
        Craft.Controller.PlaceLanded(Craft.Body, (Floor + Vector3.Up * (feet + 0.02f)).ToNumerics(), 0f);
        Craft.Binding.Teleport();
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        GD.Print($"  {Craft.Name}, {Craft.Body.Mass:F0} kg, landed on the deck: {Craft.Controller.Frozen}, parked on {Craft.Body.DockedTo?.Label ?? "nothing"} (its feet {feet:F2} m under it, {Craft.Spec.LandingGear.Count} legs)");
        if (!Craft.Controller.Frozen) throw new InvalidOperationException($"SET-UP MISS: {Craft.Name} didn't stay landed on the deck");
    }

    static Variant Setting(string name) => ProjectSettings.GetSetting($"physics/jolt_physics_3d/simulation/{name}");

    /// <summary>Ticks until every one of them is asleep, all on the same tick; -1 if that never comes within the time.</summary>
    protected IEnumerable<int> UntilAsleep(IReadOnlyCollection<Thing> of, float seconds, Action<int> after)
    {
        for (int i = 0; i < Ticks(seconds); i++)
        {
            if (of.All(t => t.Node.Sleeping && t.Body.Asleep)) { after(i); yield break; }
            yield return 0;
        }
        after(-1);
    }

    static string Seconds(int ticks) => ticks < 0 ? "never" : $"after {ticks / (float)Engine.PhysicsTicksPerSecond:F2} s";

    // ---- Left alone ---------------------------------------------------------------------------

    /// <summary>Everything the ten minutes watch, set down on the deck and on the ground.</summary>
    protected IEnumerable<int> SetDown(List<Thing> into, Action<Vessel> grounded)
    {
        // Against the craft: the barrel wherever it stands on the deck from, the crate on a flat side of it.
        Transform3D? near = null, lean = null;
        for (int i = 0; i < 80 && near == null; i++)
        {
            float a = (float)Rolled.NextDouble() * MathF.Tau;
            near = Beside(Craft, Barrel, Basis.Identity, Floor.Y + 0.449f, new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)));
        }
        foreach (Vector3 side in new[] { Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward })
            for (int i = 0; i < 15 && lean == null; i++)
            {
                Vector3 along = side.Cross(Vector3.Up) * (((i + 1) / 2) * (i % 2 == 0 ? 0.5f : -0.5f));
                Basis turn = new Basis(Vector3.Up, MathF.Atan2(-side.Z, side.X)) * new Basis(Vector3.Forward, -Tip);
                lean = Beside(Craft, Tall, turn, Floor.Y + TippedUp + 0.002f, side, along, 0.6f); // (on a flat side, or its own side on an edge)
                if (lean is { } l && near is { } n && (l.Origin - n.Origin).Length() < 1.8f) lean = null; // (well apart from the barrel)
            }
        if (near == null || lean == null) throw new InvalidOperationException($"SET-UP MISS: no side of the Skiff for a barrel to stand against ({near != null}) or a crate to lean on ({lean != null})");
        into.Add(Loose("a barrel standing against a landed craft", 100f, Barrel, near.Value));
        into.Add(Loose("a tall crate leaning on a landed craft", 80f, Tall, lean.Value, new Color("2a9d8f")));
        into.Add(Loose("a barrel standing clear", 100f, Barrel, Flat(Floor + new Vector3(-16f, 0.451f, 8f))));
        into.AddRange(Stack("a stack of three", Floor + new Vector3(-16f, 0f, 4f), 3, 100f));
        into.Add(Loose("a crate leant on", 100f, Crate, Flat(Floor + new Vector3(-16f, 0.401f, -2f))));
        into.Add(Loose("a tall crate leaning on it", 80f, Tall, new Transform3D(new Basis(Vector3.Forward, -Tip), Floor + new Vector3(-16f + 0.8f, TippedUp + 0.002f, -2f)), new Color("2a9d8f")));

        // A Skiff out of hull points: a loose hull of the same shapes.
        Structure plan = Skiff();
        var (lo, hi) = plan.Bounds();
        Vessel skiff = Vessel.Spawn(Zone, plan, (Floor + new Vector3(19f - hi.X, 0.51f - lo.Y, 0f)).ToNumerics(), 0f, landed: false);
        Zone.Physics.MakeWreck(skiff.Body);
        while (skiff.PendingShapes > 0) yield return 0;
        var hull = new Thing { Name = "a loose Skiff", Body = skiff.Body };
        All.Add(hull);
        into.Add(hull);

        // On the world's own ground, clear of the deck: a second Skiff landed with a crate against it, and three crates in a heap.
        Vector3 ground = default;
        foreach (int x in BareGround(at => ground = at)) yield return x;
        Vessel parked = null;
        foreach (int x in OnItsHull(ground, v => parked = v)) yield return x;
        grounded(parked);
        Transform3D? by = null;
        for (int i = 0; i < 80 && by == null; i++)
        {
            float a = (float)Rolled.NextDouble() * MathF.Tau;
            var side = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            by = Beside(parked, Crate, new Basis(Vector3.Up, -a), ground.Y + 0.55f, side);
            if (by is { } b) by = b with { Origin = b.Origin with { Y = OnGround(b, 0.4f) } };
        }
        if (by == null) throw new InvalidOperationException("SET-UP MISS: no side of the landed Skiff for a crate to stand against");
        into.Add(Loose("on the ground, a crate against a landed craft", 100f, Crate, by.Value));
        Vector3 heap = by.Value.Origin + (by.Value.Origin - ground with { Y = by.Value.Origin.Y }).Normalized() * 5f;
        var left = Flat(heap);
        left.Origin.Y = OnGround(left, 0.4f);
        var right = Flat(heap + Vector3.Right * 0.8f);
        right.Origin.Y = OnGround(right, 0.4f);
        into.Add(Loose("on the ground, a crate beside another", 100f, Crate, left));
        into.Add(Loose("on the ground, the other", 100f, Crate, right));
        into.Add(Loose("on the ground, a crate on both", 100f, Crate, Flat(new Vector3(heap.X + 0.4f, MathF.Max(left.Origin.Y, right.Origin.Y) + 0.81f, heap.Z))));
    }

    /// <summary>
    /// The most level place on the ground along the deck's two long sides, trees or none (they are felled). Only two columns of ground
    /// (16 m each) round the sleeper's own are solid, so they stand at the deck's edge there and it lies within a column's width of them,
    /// both ways; it is waited for by the clock (workers build it).
    /// </summary>
    IEnumerable<int> BareGround(Action<Vector3> found)
    {
        // How far the ground rises or falls from a place's middle within 7 m of it.
        float Uneven(Vector3 g) => Enumerable.Range(0, 16).Max(d =>
        {
            float b = d * MathF.Tau / 8f, r = d < 8 ? 3.5f : 7f;
            return MathF.Abs(Zone.Grounds.Natural(g.X + MathF.Cos(b) * r, g.Z + MathF.Sin(b) * r) - g.Y);
        });
        var places = new List<(Vector3 At, float Uneven)>();
        foreach (float z in new[] { 27f, 29f, -27f, -29f })
            for (float x = -14f; x <= 14f; x += 2f)
            {
                Vector3 g = Zone.Grounds.NaturalAt(Floor.X + x, Floor.Z + z);
                if (g.Y <= 1f || Play.Held(g).DistanceTo(g) > 1f || Play.RuinAt(g, 10f) || Play.Hollowed(g, 10f)) continue; // (under water, over a seam, by a ruin, over a hole)
                if (Play.Game.Bunker is { } mound && mound.OnMound(g, 10f)) continue;
                places.Add((g, Uneven(g)));
            }
        string why = "";
        foreach (var (at, uneven) in places.Where(p => p.Uneven < 2.4f).OrderBy(p => p.Uneven).Take(6))
        {
            Vector3 stand = Floor + new Vector3(0f, 0.05f, at.Z > Floor.Z ? 13.8f : -13.8f);
            float off = new Vector2(at.X - stand.X, at.Z - stand.Z).Length();
            Play.Game.Survivor.PlaceOutside(stand.ToNumerics());
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 20 && !Zone.Streamer.CollisionAround(at, 1)) yield return 0;
            if (!Zone.Streamer.CollisionAround(at, 1)) { why += $" {at}, {off:F0} m from the sleeper, not solid in 20 s;"; continue; }
            GD.Print($"  (set-up: a place on the ground at {at}, {uneven:F2} m uneven, {off:F0} m from the sleeper, {Playthrough.Clearing(Zone, at, 14f)} trees and boulders felled there)");
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            found(at);
            yield break;
        }
        string least = places.Count > 0 ? $"{places.Min(p => p.Uneven):F2} m" : "none";
        throw new InvalidOperationException($"SET-UP MISS: no solid, fairly level ground along the deck ({places.Count} of 60 places dry, whole and clear, the most level {least} uneven;{why})");
    }

    /// <summary>The height a box's middle stands at with its foot clear of the ground's highest point under it.</summary>
    protected float OnGround(Transform3D at, float half) => Under(at, half).Top + half + 0.01f;

    /// <summary>The ground's highest and lowest points under a box.</summary>
    (float Top, float Low) Under(Transform3D at, float half)
    {
        float top = float.NegativeInfinity, low = float.PositiveInfinity;
        for (int i = 0; i < 25; i++)
        {
            Vector3 p = at * new Vector3((i % 5 - 2) * half / 2f, 0f, (i / 5 - 2) * half / 2f);
            float h = Zone.Grounds.Top(p.X, p.Z);
            (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
        }
        return (top, low);
    }

    IEnumerable<int> Alone(int ticks)
    {
        GD.Print($"== Left alone for {ticks / 3600f:F1} minutes ==");
        var things = new List<Thing>();
        Vessel grounded = null;
        foreach (int x in SetDown(things, v => grounded = v)) yield return x;
        // Given half a minute to come to rest; on from there it is all watched, at rest or not.
        var asleep = new Dictionary<Thing, int>();
        for (int i = 0; i < Ticks(30f) && asleep.Count < things.Count; i++)
        {
            foreach (Thing t in things)
                if (!t.Node.Sleeping) asleep.Remove(t); else asleep.TryAdd(t, i);
            yield return 0;
        }
        foreach (int x in Shot("before", things)) yield return x;
        N.Vector3 here = Craft.Body.WorldPosition, other = grounded.Body.WorldPosition;
        int up = 0;
        foreach (Thing t in things) t.Start();
        Watched = things;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++)
        {
            yield return 0;
            if (!Craft.Body.Asleep || !grounded.Body.Asleep) up++;
        }
        Watched = null;
        GD.Print($"  ({ticks} ticks in {clock.Elapsed.TotalSeconds:F0} s of ours)");
        foreach (Thing t in things)
        {
            Check(t.Far < Still, $"left alone for ten minutes, {t.Name} moves under 1 mm ({t.Said}; first at rest {Seconds(asleep.GetValueOrDefault(t, -1))})");
            Check(t.Slept == t.Ticks, $"and sleeps throughout, {t.Name} ({t.Slept} of {t.Ticks} ticks)");
        }
        Check(up == 0 && Craft.Body.WorldPosition == here && grounded.Body.WorldPosition == other, $"and neither landed craft stirs for what leans on it ({up} ticks awake)");
        foreach (int x in Shot("after", things)) yield return x;
        Clear(things);
        Zone.Remove(grounded);
        yield return 0;
    }

    // ---- Stacks -------------------------------------------------------------------------------

    /// <summary>The most any world pulls. (Five in a stack sway there, asleep or not: the engine's solver, a row of its own.)</summary>
    const float Heaviest = 5f * Units.StandardGravity;

    IEnumerable<int> Stacks()
    {
        GD.Print("== Three crates stacked at 5 g ==");
        float own = Gravity;
        Zone.Physics.Zone.Strength = Heaviest;
        List<Thing> stack = Stack("a stack at 5 g", Floor + new Vector3(-10f, 0f, -8f), 3, 60f);
        int rest = -1;
        foreach (int x in UntilAsleep(stack, 15f, i => rest = i)) yield return x;
        foreach (Thing t in stack) t.Start();
        Watched = stack;
        for (int i = 0; i < Ticks(10f); i++) yield return 0;
        Watched = null;
        Thing worst = stack.MaxBy(t => t.Far);
        bool stands = Enumerable.Range(0, 3).All(i => MathF.Abs(stack[i].At.Y - Floor.Y - 0.4f - i * 0.8f) < 0.05f);
        Check(rest >= 0 && rest < Ticks(5f), $"three crates stacked at 5 g come to rest within 5 s ({Seconds(rest)})");
        Check(stands && worst.Far < Still, $"and stand there, none moving 1 mm in 10 s (standing {stands}; {worst.Name}: {worst.Said})");
        foreach (int x in Shot("stack", stack)) yield return x;
        Clear(stack);
        Zone.Physics.Zone.Strength = own;
        yield return 0;
    }

    // ---- Fading -------------------------------------------------------------------------------

    /// <summary>A slow thing whose weight goes away by less at a time than would wake a sleeper is left with none of it (<see cref="FreeBinding"/> doesn't hand on such a change while it lies somewhere).</summary>
    IEnumerable<int> Fades()
    {
        GD.Print("== Its weight fades to nothing ==");
        float own = Gravity, pull = 0.019f;
        Zone.Physics.Zone.Strength = pull;
        Thing crate = Loose("a crate afloat", 60f, Crate, Flat(Floor + new Vector3(-10f, 6f, -8f)));
        Zone.Physics.AddImpulseAt(crate.Body, new N.Vector3(0f, -0.2f * 60f, 0f), crate.Body.WorldCenterOfMass, ForceKind.Contact); // (one that hardly moved at all would sleep where it floats)
        for (int i = 0; i < 10; i++) yield return 0;
        while (pull > 0f)
        {
            Zone.Physics.Zone.Strength = pull = MathF.Max(0f, pull - 0.0018f);
            yield return 0;
        }
        for (int i = 0; i < 2; i++) yield return 0;
        Vector3 before = crate.Node.LinearVelocity;
        for (int i = 0; i < Ticks(10f); i++) yield return 0;
        Vector3 after = crate.Node.LinearVelocity;
        Check((after - before).Length() < 0.005f, $"a slow thing whose weight fades to nothing in small steps goes no faster once nothing pulls on it ({before.Length() * 1000f:F2} mm/s then, {after.Length() * 1000f:F2} ten seconds on; asleep {crate.Node.Sleeping})");
        Clear(new List<Thing> { crate });
        Zone.Physics.Zone.Strength = own;
        yield return 0;
    }

    // ---- Waking -------------------------------------------------------------------------------

    /// <summary>A push on one thing each tick, as the weather's is.</summary>
    protected sealed class Push : IForceProvider
    {
        public Body On;
        public N.Vector3 Force;
        public void ApplyForces(PhysicsWorld world, float dt) { if (On != null) world.AddForce(On, Force, ForceKind.Other); }
    }

    /// <summary>
    /// Watches things from the tick something was done to them: the first tick each came out of the engine's step awake (1: the very
    /// next step), or -1.
    /// </summary>
    IEnumerable<int> FirstAwake(IReadOnlyList<Thing> of, int ticks, int[] first)
    {
        Array.Fill(first, -1);
        for (int i = 1; i <= ticks; i++)
        {
            yield return 0;
            for (int k = 0; k < of.Count; k++)
                if (first[k] < 0 && !of[k].Node.Sleeping) first[k] = i;
        }
    }

    IEnumerable<int> Wakes()
    {
        GD.Print("== Waking ==");
        var push = new Push();
        Zone.Physics.ForceProviders.Add(push);
        List<Thing> pile = Pile("a pile", Floor + new Vector3(-8f, 0f, 0f));
        Thing apart = Loose("a crate two metres off", 100f, Crate, Flat(Floor + new Vector3(-8f, 0.401f, 3f)));
        List<Thing> both = pile.Append(apart).ToList();
        var first = new int[both.Count];
        int rest = -1;
        foreach (int x in UntilAsleep(both, 20f, i => rest = i)) yield return x;
        Check(rest >= 0, $"a pile of six and a crate apart come to rest and sleep ({Seconds(rest)})");

        // Struck, as a shot or a blast strikes: an impulse between ticks. (This scene runs after the world's tick: it lands in the next.)
        Thing end = pile[2];
        Vector3 was = end.At;
        Zone.Physics.AddImpulseAt(end.Body, new N.Vector3(1.5f * 100f, 0f, 0f), end.Body.WorldPosition + N.Vector3.UnitY * 0.2f, ForceKind.Contact);
        yield return 0; // (the tick it lands in; the step after it is the first)
        foreach (int x in FirstAwake(both, 30, first)) yield return x;
        Check(first[2] == 1 && first.Take(6).All(f => f is 1 or 2), $"one of a sleeping pile struck: it wakes in that very step, and the rest with it or in the next (steps: {string.Join(" ", first.Take(6))}); it went {(end.At - was).Length() * 1000f:F0} mm");
        Check(first[6] < 0, "and the crate two metres off sleeps on");

        foreach (int x in UntilAsleep(both, 20f, i => rest = i)) yield return x;
        // Pushed level at half as much again as its friction holds, and what lies on it presses on it.
        was = end.At;
        (push.On, push.Force) = (end.Body, new N.Vector3(1.5f * Friction * 250f * Gravity, 0f, 0f));
        yield return 0;
        foreach (int x in FirstAwake(both, 30, first)) yield return x;
        push.On = null;
        Check(rest >= 0 && first[2] == 1 && first.Take(6).All(f => f is 1 or 2) && (end.At - was).Length() > 0.05f,
            $"asleep again {Seconds(rest)}, then one pushed over its friction: it wakes in that very step and goes ({(end.At - was).Length():F2} m in half a second), the rest with it or in the next (steps: {string.Join(" ", first.Take(6))})");
        foreach (int x in Shot("pushed", pile)) yield return x;
        Clear(both);

        foreach (int x in Dug()) yield return x;
        Zone.Physics.ForceProviders.Remove(push);
    }

    /// <summary>
    /// On the world's own ground: a crate at each end of a seven-metre beam laid on both, and one more on its far end. The ground is dug
    /// away under the near crate; the far two stand past what a dig wakes by itself (under 6 m from it), and wake by what they touch.
    /// </summary>
    IEnumerable<int> Dug()
    {
        Vector3 ground = default;
        foreach (int x in BareGround(at => ground = at)) yield return x;
        // Laid within 6 m of there, where the ground is most level under the two crates (on a slope they would topple) and from one to the other.
        float Slant(Vector3 mid, float turned)
        {
            Vector3 way = new Vector3(MathF.Cos(turned), 0f, MathF.Sin(turned)) * 3.2f;
            var (one, other) = (Under(Flat(mid - way, -turned), 0.4f), Under(Flat(mid + way, -turned), 0.4f));
            return one.Top - one.Low + other.Top - other.Low + 0.2f * MathF.Abs(one.Top - other.Top);
        }
        var spots = from x in Enumerable.Range(-6, 13) from z in Enumerable.Range(-6, 13) from k in Enumerable.Range(0, 8) select (Mid: ground + new Vector3(x, 0f, z), Turn: k * MathF.PI / 8f);
        (ground, float turn) = spots.MinBy(p => Slant(p.Mid, p.Turn));
        GD.Print($"  (the beam laid at {ground}, turned {Mathf.RadToDeg(turn):F0} deg: {Slant(ground, turn) * 100f:F0} cm off level)");
        var along = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
        Transform3D a = Flat(ground - along * 3.2f, -turn), b = Flat(ground + along * 3.2f, -turn);
        a.Origin.Y = OnGround(a, 0.4f);
        b.Origin.Y = OnGround(b, 0.4f);
        Thing near = Loose("the crate dug under", 100f, Crate, a), far = Loose("the far crate", 100f, Crate, b);
        Vector3 way = (b.Origin - a.Origin).Normalized(), up = way.Cross(along.Cross(Vector3.Up)).Normalized();
        if (up.Y < 0f) up = -up;
        var beam = new BoxShape3D { Size = new Vector3(7f, 0.2f, 0.4f) };
        var lies = new Transform3D(new Basis(way, up, way.Cross(up)), (a.Origin + b.Origin) / 2f + up * 0.51f);
        Thing plank = Loose("the beam", 120f, beam, lies, new Color("2a9d8f"));
        Thing top = Loose("the crate on its far end", 100f, Crate, Flat(b.Origin + up * 1.02f, -turn));
        var things = new List<Thing> { near, plank, far, top };
        foreach (Thing t in things) t.Start();
        int rest = -1;
        foreach (int x in UntilAsleep(things, 20f, i => rest = i)) yield return x;
        float off = (far.At - near.At).Length();
        bool onNear = LiesOn(plank, near.Body), onFar = LiesOn(plank, far.Body), onTop = LiesOn(top, plank.Body), lay = off > 6f && onNear && onFar && onTop;
        if (!lay) GD.Print($"  (the beam on the near crate {onNear}, on the far one {onFar}, the last crate on the beam {onTop}; gone from where they were set: {string.Join(", ", things.Select(t => $"{t.Name} {t.Moved:F2} m and {t.Turned:F0} deg"))})");
        foreach (int x in Shot("before-the-dig", things)) yield return x;
        Vector3 was = near.At;
        var cell = new TerrainDigging.Terrain.Int3(Mathf.FloorToInt(near.At.X), Mathf.FloorToInt(near.At.Y - 1.4f), Mathf.FloorToInt(near.At.Z));
        int dug = Zone.Edits.Dig(cell, 1.6f).Removed.Count; // (it wakes what is near at once: the step after this tick is the first)
        var first = new int[4];
        foreach (int x in FirstAwake(things, Ticks(4f), first)) yield return x;
        float fell = was.Y - near.At.Y;
        foreach (int x in Shot("dug-under", things)) yield return x;
        Check(rest >= 0 && lay && dug > 0, $"two crates, a beam on both and a crate on its far end come to rest on the ground and sleep ({Seconds(rest)}, lying so {lay}, {off:F1} m between the crates); {dug} cells dug from under the near one");
        Check(first[0] == 1 && first.All(f => f is 1 or 2), $"dug under, the near crate wakes in that very step, and the rest with it or in the next (steps: {string.Join(" ", first)})");
        Check(fell > 0.3f, $"and it falls ({fell:F2} m)");
        Clear(things);
        yield return 0;
    }

    /// <summary>A scout rolled to fly on this world, landed on the deck with a crate on its back, flown off by its pilot's key.</summary>
    IEnumerable<int> LiftOff()
    {
        Zone.Remove(Craft);
        float own = Gravity;
        Zone.Physics.Zone.Strength = MathF.Min(own, Units.StandardGravity); // (no scout flies on a world of 5 g)
        yield return 0;
        foreach (int x in LandOnDeck(TestRows.Scout(Play.Game))) yield return x;
        // The crate let down where the hull's top is level under it.
        Thing crate = null;
        for (int i = 0; i < 60 && crate == null; i++)
        {
            var (lo, hi) = Craft.Structure.Bounds();
            float Within(int a, int b) => a + (float)Rolled.NextDouble() * (b - a);
            Vector3 over = Craft.ToWorld(new N.Vector3(Within(lo.X, hi.X), hi.Y + 3f, Within(lo.Z, hi.Z)));
            var heights = new List<float>();
            foreach (var (dx, dz) in new[] { (0f, 0f), (0.38f, 0.38f), (0.38f, -0.38f), (-0.38f, 0.38f), (-0.38f, -0.38f) })
                if (Zone.Physics.Query.Ray((over + new Vector3(dx, 0f, dz)).ToNumerics(), (over + new Vector3(dx, -12f, dz)).ToNumerics(), Layers.Hull, null, out RayHit hit) && hit.Body == Craft.Body)
                    heights.Add(hit.Point.Y);
            if (heights.Count == 5 && heights.Max() - heights.Min() < 0.01f) crate = Loose("a crate on its back", 100f, Crate, Flat(over with { Y = heights.Max() + 0.41f }));
        }
        if (crate == null) throw new InvalidOperationException("SET-UP MISS: no level place on the scout's back for a crate");
        var on = new List<Thing> { crate };
        int rest = -1;
        foreach (int x in UntilAsleep(on, 20f, i => rest = i)) yield return x;
        bool lay = LiesOn(crate, Craft.Body);
        // Whoever flies it is put in its seat; the look and the seat push nothing.
        Craft.Storage.Add("energy-cell", 50);
        Craft.Power.ChargeMJ = Craft.Power.CapacityMJ;
        bool sat = Play.Game.Survivor.Sit(Craft);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        bool asleep = crate.Node.Sleeping;
        N.Vector3 was = Craft.Body.WorldPosition;
        Vector3 from = crate.At;
        Play.Game.Controls.Hold(Key.Space);
        int moved = -1, woke = -1;
        for (int i = 0; i < Ticks(8f) && (moved < 0 || i < moved + 60); i++)
        {
            yield return 0;
            if (woke < 0 && !crate.Node.Sleeping) woke = i; // (the step before this tick's)
            if (moved < 0 && Craft.Body.WorldPosition != was) moved = i;
        }
        Play.Game.Controls.Hold(Key.Space, false);
        Check(rest >= 0 && lay && asleep && sat, $"a crate on a landed craft's back comes to rest and sleeps ({Seconds(rest)}, on it {lay}, still so with its pilot seated {asleep})");
        Check(moved >= 0 && woke >= 0 && woke - moved is 0 or 1 && (crate.At - from).Length() > 0.1f,
            $"the craft lifts off: the crate wakes in the step that moves it ({woke - moved} ticks after; the craft first moved on tick {moved}) and goes with it ({(crate.At - from).Length():F2} m, the craft {(Craft.Body.WorldPosition - was).Length():F2} m)");
        Clear(on);
        Zone.Physics.Zone.Strength = own;
    }

    // ---- What a yard costs --------------------------------------------------------------------

    long _scripts, _step;
    double _stepMs;
    bool _seen;

    /// <summary>The engine's step and all that follows it to the frame's first script, ms, with our own tick beside it.</summary>
    IEnumerable<int> Timed(int ticks, List<double> step, List<double> ours)
    {
        for (int i = 0; i < ticks; i++)
        {
            yield return 0;
            step.Add(_stepMs);
            ours.Add(Zone.Host.LastStepMs);
        }
    }

    static double Median(List<double> l) => l.OrderBy(x => x).ElementAt(l.Count / 2);
    static string Two(List<double> l) => $"{Median(l):F3} (worst {l.Max():F2})";

    IEnumerable<int> Yard()
    {
        GD.Print("== Sixty loose things: ms a tick, median and worst ==");
        AddChild(new Reader { Name = "Last", ProcessPhysicsPriority = int.MaxValue, Tick = () => (_scripts, _seen) = (Stopwatch.GetTimestamp(), false) });
        AddChild(new Reader
        {
            Name = "First", ProcessPriority = int.MinValue,
            Frame = () => { if (_seen) return; (_seen, _step) = (true, Stopwatch.GetTimestamp()); _stepMs = (_step - _scripts) * 1000.0 / Stopwatch.Frequency; },
        });
        int least = int.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            foreach (int x in Play.Drive.Wait(120)) yield return x;
            List<double> none = new(), noneOurs = new(), settling = new(), settlingOurs = new(), later = new(), laterOurs = new();
            foreach (int x in Timed(Ticks(10f), none, noneOurs)) yield return x;
            var yard = new List<Thing>();
            for (int i = 0; i < 10; i++) yard.AddRange(Pile($"yard {i + 1}", Floor + new Vector3(-16f + i % 5 * 3f, 0.3f, i < 5 ? -11f : 8f)));
            foreach (int x in Timed(Ticks(10f), settling, settlingOurs)) yield return x;
            int asleep = 0, ticks = Ticks(10f);
            for (int i = 0; i < ticks; i++)
            {
                foreach (int x in Timed(1, later, laterOurs)) yield return x;
                int now = yard.Count(t => t.Node.Sleeping);
                (asleep, least) = (asleep + now, Math.Min(least, now));
            }
            GD.Print($"  round {round + 1}: none there: engine {Two(none)}, ours {Two(noneOurs)}; {yard.Count} let go, their first 10 s: engine {Two(settling)}, ours {Two(settlingOurs)}; the next 10 s: engine {Two(later)}, ours {Two(laterOurs)}, {(float)asleep / ticks:F1} of {yard.Count} asleep");
            Clear(yard);
        }
        Check(least == 60, $"sixty loose things in ten piles, ten seconds after they were let go, sleep and stay asleep (the fewest on any tick of ten seconds, in three rounds: {least})");
    }

    // ---- Pictures -----------------------------------------------------------------------------

    /// <summary>Set-up for a picture: the sleeper stood off a group, looking at it; what has moved over a millimetre shown in red where it lay.</summary>
    protected IEnumerable<int> Shot(string name, IReadOnlyList<Thing> of)
    {
        if (Shots == null || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(Shots);
        Vector3 stood = Play.Game.Survivor.WorldFeet;
        var ghosts = new List<Node>();
        foreach (Thing t in of)
            if (t.Ticks > 0 && t.Far > Still && t.Node.GetChildren().OfType<CollisionShape3D>().Take(2).ToList() is { Count: 1 } one)
            {
                MeshInstance3D g = Look(one[0].Shape, new Color(0.9f, 0.05f, 0.05f, 0.45f));
                Zone.AddChild(g);
                g.GlobalTransform = new Transform3D(new Basis(t.Turn), t.From);
                ghosts.Add(g);
            }
        // Each clump of them by itself.
        var left = of.ToList();
        for (int k = 1; left.Count > 0; k++)
        {
            Vector3 at = left[0].At;
            List<Thing> clump = left.Where(t => t.At.DistanceTo(at) < 5f).ToList();
            left.RemoveAll(clump.Contains);
            Vector3 middle = clump.Aggregate(Vector3.Zero, (a, t) => a + t.At) / clump.Count;
            Vector3 off = (middle - Craft.Body.WorldCenterOfMass.ToGodot()) with { Y = 0f };
            Vector3 eye = middle + (off.Length() > 0.1f ? off.Normalized() : Vector3.Right).Rotated(Vector3.Up, 0.9f) * 3.6f;
            eye.Y = MathF.Max(Zone.Grounds.Top(eye.X, eye.Z), middle.Y > Floor.Y - 0.2f ? Floor.Y : float.NegativeInfinity) + 0.05f;
            Play.Game.Survivor.PlaceOutside(eye.ToNumerics());
            foreach (int x in Play.Drive.LookAt(middle, 30)) yield return x;
            for (int i = 0; i < 4; i++) yield return 0;
            string to = $"{Shots}/{World.Kind}-{name}-{k}.png";
            GetViewport().GetTexture().GetImage().SavePng(to);
            GD.Print($"  picture: {to} ({string.Join("; ", clump.Select(t => t.Name))})");
        }
        foreach (Node g in ghosts) g.QueueFree();
        Play.Game.Survivor.PlaceOutside((stood + Vector3.Up * 0.02f).ToNumerics());
        for (int i = 0; i < 5; i++) yield return 0;
    }
}
