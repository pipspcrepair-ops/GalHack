using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// What a thing draws is drawn where it is (T2.7 Job B1, <see cref="Drawn"/>), in every drawn frame between the ticks: a structure's hangs by the
/// root of its world, whatever holds it, and a crate's by whatever holds the crate. A carrier flies at 70 m/s, turning and rolling; a ship turns
/// and slides in its frame; a crate turns and slides in the ship's, three deep. Each goes its own way through the world by a rule of the clock, whoever holds it, so where it should be drawn is known at
/// any moment: the ship and the crate are handed between holders all the while, the carrier is taken away with both still on it, and what
/// each draws is held to that way. Then the ship is parked in the carrier's hold and its feet are looked at on the hold's floor through the
/// hardest turn a craft has; the carrier is put elsewhere, and handed to another world, with all it holds. Beside them a loose body the engine moves itself, drawn where the engine has it.
/// The steering, spins and moves are rolled from the run's seed; no world is made.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/DrawnNestTest.tscn
/// (no --fixed-fps: drawn frames must fall between the ticks)
/// </summary>
public partial class DrawnNestTest : FocusScene
{
    protected override double WatchdogMinutes => 4;

    /// <summary>How far off its way a thing may be drawn, m, anywhere on it (<see cref="Reach"/> about its middle): a tick's stop at 70 m/s is 1.17 m.</summary>
    const float Near = 0.005f, Reach = 5f;

    const float Dt = 1f / 60f;

    sealed class Held
    {
        public string Name;
        public Body Body;
        public Drawn Drawn;
        public MeshInstance3D Look;                 // what it draws, out from its middle
        public Held On;                             // the one it was laid out on (its way is a way in that one's frame), null for the world
        public Func<float, (N.Vector3 At, N.Quaternion Turn)> Way; // in that frame, by the clock
        public float Rests = float.PositiveInfinity; // from when on it lies still in it
        public int Left;                            // how often its look has left the tree
        public float Worst;
        public string When = "";

        public (N.Vector3 At, N.Quaternion Turn) True(float t)
        {
            (N.Vector3 at, N.Quaternion turn) = Way(MathF.Min(t, Rests));
            if (On == null) return (at, turn);
            (N.Vector3 p, N.Quaternion q) = On.True(t);
            return (p + N.Vector3.Transform(at, q), N.Quaternion.Normalize(q * turn));
        }
    }

    PhysicsHost _host;
    readonly List<PhysicsHost> _hosts = new(); // every world's, each stepped on every tick
    Node3D _root;
    Held _carrier, _ship, _crate;
    readonly List<Held> _held = new();
    Held[] _watched = Array.Empty<Held>();

    /// <summary>The hardest turn the flight rules give a craft, rad/s (90 degrees), and how far out from its carrier's origin the parked ship stands, m: a hold 100 m long, its far end.</summary>
    const float Hardest = MathF.PI / 2f, Out = 50f;
    bool _parked;
    float _parting;                                  // the most the parked ship's feet were drawn off the floor they stand on, m
    (N.Vector3 At, N.Quaternion Turn) _stand;        // its place in the carrier's frame
    RigidBody3D _loose;
    Drawn _looseDrawn;
    float _looseWorst, _looseFar;
    int _ticks, _frames, _between;
    string _doing = "";

    float Clock => _ticks * Dt;

    protected override IEnumerable<int> Scenario()
    {
        Engine.MaxFps = 150; // drawn frames between the ticks
        ProcessPriority = 1000;
        _root = new Node3D { Name = "Drawn" };
        AddChild(_root);
        var world = new PhysicsWorld(GameData.Shared.Physics);
        world.Zone.Strength = 0f;
        world.Zone.Ceiling = float.NegativeInfinity;
        _host = new PhysicsHost(world) { DrawnRoot = _root, AutoStep = false };
        AddChild(_host);
        _hosts.Add(_host);

        float F(float from, float to) => from + (float)Rolled.NextDouble() * (to - from);
        N.Vector3 Any() => N.Vector3.Normalize(new N.Vector3(F(-1f, 1f), F(-1f, 1f), F(0.2f, 1f)));
        float turning = F(0.6f, 1.2f), aside = 0f, rolling = F(0.4f, 0.8f), shipTurn = F(0.5f, 1.2f), crateTurn = F(0.8f, 1.6f), phase = F(0f, 6f);
        N.Vector3 shipAxis = Any(), crateAxis = Any();
        _carrier = Hold("the carrier", null, t => (new N.Vector3(70f * t, 6f * MathF.Sin(t + phase), aside),
            N.Quaternion.CreateFromYawPitchRoll(turning * t, 0f, rolling * MathF.Sin(t))));
        _ship = Hold("the ship aboard it", _carrier, t => (new N.Vector3(20f + 4f * MathF.Sin(1.3f * t + phase), 3f, -6f), N.Quaternion.CreateFromAxisAngle(shipAxis, shipTurn * t)));
        _crate = Hold("the crate aboard that", _ship, t => (new N.Vector3(5f, 2f + 1.5f * MathF.Sin(2f * t), 3f), N.Quaternion.CreateFromAxisAngle(crateAxis, crateTurn * t)), BodyKind.Crate);

        _loose = new RigidBody3D { Name = "Loose" };
        _loose.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One } });
        AddChild(_loose);
        Body free = world.Register(new BodySpec
        {
            Kind = BodyKind.Crate, Motion = Motion.Free, Label = "a loose crate", Mass = 100f, Position = new N.Vector3(0f, 200f, 0f),
            Velocity = new N.Vector3(20f, 0f, F(-5f, 5f)), AngularVelocity = Any() * 2f,
        });
        _host.Bind(free, new FreeBinding(_loose, free)).Teleport();
        _looseDrawn = new Drawn { Name = "Loose" };
        _host.Draws(free, _looseDrawn);
        yield return 0;

        // Three deep, each turning.
        _watched = _held.ToArray();
        for (int i = 0; i < 90; i++) { Tick(); yield return 0; }
        if (_between < 30) Fail($"set-up: only {_between} of {_frames} frames were drawn between two ticks");
        Check(_held.All(h => h.Worst < Near), $"held three deep, each turning in its holder's frame, all are drawn where they are in every frame ({Worst()}; {_frames} frames, {_between} of them between two ticks)");

        // Handed from holder to holder on their way, one or both in a tick.
        Forget();
        int moves = 0, handed = 0, ships = 0, crates = 0, left = _ship.Left;
        for (int i = 0; i < 40; i++)
        {
            bool ship = i % 3 != 0, crate = i % 3 != 1;
            if (ship) ships += To(_ship, _ship.Body.Frame == null ? _carrier : null);
            if (crate) crates += To(_crate, new[] { null, _carrier, _ship }.Where(h => h?.Body != _crate.Body.Frame).ElementAt(Rolled.Next(2)));
            Tick();
            handed += _host.DrawnHanded;
            yield return 0;
            for (int k = Rolled.Next(0, 8); k > 0; k--) { Tick(); yield return 0; }
            _doing = "";
        }
        moves = ships + crates;
        Check(_held.All(h => h.Worst < Near), $"handed from one holder to another on its way, a thing is drawn on along it: no stop, no jump, no lag ({Worst()}; {moves} moves, {handed} handed over by the host, {_frames} frames)");
        Check(ships > 20 && crates > 20 && _ship.Left == left && _ship.Drawn.GetParent() == _root && handed == crates,
            $"a craft changes hands and nothing it draws leaves the tree, only what is small is hung anew (its look out of the tree {_ship.Left - left} times in {ships} moves; {handed} of the crate's {crates} handed over)");

        // At rest in its holder's frame it isn't written, however that flies.
        To(_ship, _carrier);
        To(_crate, _ship);
        _crate.Rests = Clock + Dt;
        for (int i = 0; i < 3; i++) { Tick(); yield return 0; }
        Forget();
        int writes = 0;
        for (int i = 0; i < 30; i++) { Tick(); writes += _host.DrawnWrites; yield return 0; }
        Check(writes == 90 && _held.All(h => h.Worst < Near), $"a thing lying still in its holder's frame is never written and goes along ({writes} writes in 30 ticks, 90 of them the carrier's, the ship's and the loose crate's; {Worst()})");

        // The ship parked at the hold's far end, its carrier turning as hard as one can.
        turning = Hardest;
        _stand = (new N.Vector3(Out * MathF.Cos(phase), 2f, Out * MathF.Sin(phase)), N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, shipTurn));
        (N.Vector3, N.Quaternion) Parked(float t) => _stand;
        _ship.Way = Parked;
        for (int i = 0; i < 3; i++) { Tick(); yield return 0; }
        (_parked, _parting) = (true, 0f);
        Forget();
        for (int i = 0; i < 90; i++) { Tick(); yield return 0; }
        _parked = false;
        Check(_between > 30 && _parting < Near, $"a craft parked in a carrier turning as hard as one can is drawn on the floor it stands on ({_parting * 1000f:F1} mm off it at most, {Out:F0} m out, at {Mathf.RadToDeg(Hardest):F0} degrees a second; {_between} frames between two ticks)");

        // Its carrier put elsewhere by the rules, between two ticks: it is drawn there at once, with what it holds.
        (turning, aside, _stand.At) = (1f, 500f, _stand.At * 0.4f);
        Lay();
        _host.BindingOf(_carrier.Body).Teleport();
        float late = _held.Max(h => Off(h, h.True(Clock), h.Drawn.GetGlobalTransformInterpolated() * h.Look.Transform));
        for (int i = 0; i < 3; i++) { Tick(); yield return 0; }
        Check(late < Near, $"its carrier put elsewhere, a craft in it is drawn there at once, and what the craft holds ({late:F3} m off at most, 500 m away)");

        // The carrier handed to another world with all it holds, as at a crossing: all of it is drawn there, and nothing in the one it left, which is hidden, then gone.
        var there = new Node3D { Name = "DrawnThere" };
        AddChild(there);
        var second = new PhysicsWorld(GameData.Shared.Physics);
        (second.Zone.Strength, second.Zone.Ceiling) = (0f, float.NegativeInfinity);
        var host = new PhysicsHost(second) { DrawnRoot = there, AutoStep = false };
        AddChild(host);
        _hosts.Add(host);
        BodyBinding[] bindings = _held.Select(h => _host.BindingOf(h.Body)).ToArray();
        second.Adopt(_host.World.Release(_carrier.Body));
        for (int i = 0; i < bindings.Length; i++) host.Bind(_held[i].Body, bindings[i]);
        int stay = _root.GetChildCount();
        Node3D here = _root;
        (_host, _root) = (host, there);
        here.Visible = false;
        for (int i = 0; i < 3; i++) { Tick(); yield return 0; }
        bool shown = _held.All(h => h.Look.IsVisibleInTree());
        there.Visible = false;
        bool hidden = _held.All(h => !h.Look.IsVisibleInTree());
        there.Visible = true;
        Check(stay == 1 && shown && hidden && _ship.Drawn.GetParent() == there && _carrier.Drawn.GetParent() == there && _crate.Drawn.GetParent() == _ship.Drawn,
            $"a carrier handed to another world is drawn there with all it holds, shown and hidden with it ({stay} left to draw in the world it left, the loose crate's; {(shown ? "shown" : "NOT SHOWN")} there, {(hidden ? "hidden" : "NOT HIDDEN")} as it hides)");
        Forget();

        // The carrier goes with the ship on it and the crate on that, once the tick's step is done; then the ship too, before the next one's: as a wreck cleared away is.
        _doing = " as the carrier went";
        Tick();
        Gone(_carrier, _ship, _crate);
        bool shipUp = IsInstanceValid(_ship.Drawn) && _ship.Drawn.GetParent() == _root && _crate.Drawn.GetParent() == _ship.Drawn;
        yield return 0;
        for (int i = 0; i < 15; i++) { Tick(); yield return 0; }
        _doing = " as the ship went";
        Gone(_ship, _crate);
        Tick();
        yield return 0;
        for (int i = 0; i < 15; i++) { Tick(); yield return 0; }
        Check(shipUp && !IsInstanceValid(_carrier.Drawn) && !IsInstanceValid(_ship.Drawn) && IsInstanceValid(_crate.Drawn) && _crate.Drawn.GetParent() == _root && _ship.Worst < Near && _crate.Worst < Near,
            $"its holder gone, what it held is handed up and drawn on along its way, with all it holds itself (the ship {_ship.Worst * 1000f:F1} mm off it at most{_ship.When}, the crate {_crate.Worst * 1000f:F1}{_crate.When})");
        Check(_looseWorst < 0.001f && _looseFar > 50f, $"a loose body is drawn where the engine has it in every frame ({_looseWorst * 1000f:F2} mm off at most, {_looseFar:F0} m gone)");
        _watched = Array.Empty<Held>();
    }

    Held Hold(string name, Held on, Func<float, (N.Vector3, N.Quaternion)> way, BodyKind kind = BodyKind.Vessel)
    {
        var node = new StaticBody3D { Name = name.Replace(" ", "") };
        AddChild(node);
        var h = new Held { Name = name, On = on, Way = way };
        h.Body = _host.World.Register(new BodySpec { Kind = kind, Motion = Motion.Fixed, Label = name, Mass = 1000f });
        (h.Body.InParentPosition, h.Body.InParentRotation) = h.True(0f);
        Riding.Move(h.Body, on?.Body);
        _host.Bind(h.Body, new FixedBinding(node, new StructureShapes(node)));
        _host.Draws(h.Body, h.Drawn = new Drawn { Name = node.Name });
        h.Drawn.AddChild(h.Look = new MeshInstance3D { Name = "Look", Mesh = new BoxMesh(), Position = Vector3.One * Reach * 0.5f });
        h.Look.TreeExiting += () => h.Left++;
        _held.Add(h);
        return h;
    }

    /// <summary>Into another's hold (or out into the world, null), as anything is.</summary>
    int To(Held h, Held holder)
    {
        if (h.Body.Frame == holder?.Body) return 0;
        Riding.Move(h.Body, holder?.Body);
        _doing += $" {h.Name} to {holder?.Name ?? "the world"}";
        return 1;
    }

    /// <summary>Taken out of the world for good, and what it held stays: these are watched on.</summary>
    void Gone(Held h, params Held[] left)
    {
        _watched = left;
        _host.World.Unregister(h.Body);
        h.Drawn.Leave();
    }

    /// <summary>One tick: each body where its way has it now, in the frame of whatever holds it, then the host's own step.</summary>
    void Tick()
    {
        _ticks++;
        Lay();
        foreach (PhysicsHost h in _hosts) h.Step(Dt);
    }

    void Lay()
    {
        foreach (Held h in _held)
        {
            if (h.Body.Frame == h.On?.Body) (h.Body.InParentPosition, h.Body.InParentRotation) = h.Way(MathF.Min(Clock, h.Rests));
            else
            {
                (N.Vector3 at, N.Quaternion turn) = h.True(Clock);
                Held on = _held.FirstOrDefault(o => o.Body == h.Body.Frame);
                (N.Vector3 p, N.Quaternion q) = on?.True(Clock) ?? (N.Vector3.Zero, N.Quaternion.Identity);
                N.Quaternion back = N.Quaternion.Conjugate(q);
                (h.Body.InParentPosition, h.Body.InParentRotation) = (N.Vector3.Transform(at - p, back), N.Quaternion.Normalize(back * turn));
            }
        }
    }

    /// <summary>How far a look is drawn off where it should be, anywhere on it, m.</summary>
    static float Off(Held h, (N.Vector3 At, N.Quaternion Turn) should, Transform3D drawn)
    {
        Transform3D due = new Transform3D(new Basis(should.Turn.ToGodot()), should.At.ToGodot()) * h.Look.Transform;
        float off = 0f;
        for (int k = 0; k < 4; k++)
        {
            Vector3 on = k switch { 0 => new(Reach, 0f, 0f), 1 => new(0f, Reach, 0f), 2 => new(0f, 0f, Reach), _ => Vector3.Zero };
            off = MathF.Max(off, (drawn * on).DistanceTo(due * on));
        }
        return off;
    }

    void Forget()
    {
        (_frames, _between) = (0, 0);
        foreach (Held h in _held) (h.Worst, h.When) = (0f, "");
    }

    string Worst() => string.Join(", ", _watched.Select(h => $"{h.Name} {h.Worst * 1000f:F1} mm off its way at most{(h.Worst < Near ? "" : h.When)}"));

    public override void _Process(double delta)
    {
        if (_watched.Length == 0 || _ticks < 3) return;
        float part = (float)Engine.GetPhysicsInterpolationFraction();
        _frames++;
        if (part is > 0.05f and < 0.95f) _between++;
        foreach (Held h in _watched)
        {
            float off = Off(h, h.True(Clock - Dt + part * Dt), h.Look.GetGlobalTransformInterpolated());
            if (off > h.Worst) (h.Worst, h.When) = (off, $" (tick {_ticks} and {part:F2}{(_doing == "" ? "" : $",{_doing}")})");
        }
        if (_parked)
        {
            Transform3D floor = _carrier.Drawn.GetGlobalTransformInterpolated() * new Transform3D(new Basis(_stand.Turn.ToGodot()), _stand.At.ToGodot()), ship = _ship.Drawn.GetGlobalTransformInterpolated();
            foreach (Vector3 foot in new Vector3[] { new(-3f, 0f, -4f), new(3f, 0f, -4f), new(-3f, 0f, 4f), new(3f, 0f, 4f) }) _parting = MathF.Max(_parting, (floor * foot).DistanceTo(ship * foot));
        }
        if (_looseDrawn.IsVisibleInTree()) _looseWorst = MathF.Max(_looseWorst, _looseDrawn.GetGlobalTransformInterpolated().Origin.DistanceTo(_loose.GetGlobalTransformInterpolated().Origin));
        _looseFar = MathF.Max(_looseFar, _looseDrawn.GlobalPosition.X);
    }
}
