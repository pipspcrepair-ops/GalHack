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
/// What a thing draws hangs by whatever holds it and is drawn where it is (T2.7 Job B1, <see cref="Drawn"/>), in every drawn frame between
/// the ticks. A carrier flies at 70 m/s, turning and rolling; a ship turns and slides in its frame; a crate turns and slides in the ship's,
/// three deep. Each goes its own way through the world by a rule of the clock, whoever holds it, so where it should be drawn is known at
/// any moment: the ship and the crate are handed between holders all the while, the carrier is taken away with both still on it, and what
/// each draws is held to that way. Beside them a loose body the engine moves itself, drawn where the engine has it.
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
    Node3D _root;
    Held _carrier, _ship, _crate;
    readonly List<Held> _held = new();
    Held[] _watched = Array.Empty<Held>();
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

        float F(float from, float to) => from + (float)Rolled.NextDouble() * (to - from);
        N.Vector3 Any() => N.Vector3.Normalize(new N.Vector3(F(-1f, 1f), F(-1f, 1f), F(0.2f, 1f)));
        float turning = F(0.6f, 1.2f), rolling = F(0.4f, 0.8f), shipTurn = F(0.5f, 1.2f), crateTurn = F(0.8f, 1.6f), phase = F(0f, 6f);
        N.Vector3 shipAxis = Any(), crateAxis = Any();
        _carrier = Hold("the carrier", null, t => (new N.Vector3(70f * t, 6f * MathF.Sin(t + phase), 0f),
            N.Quaternion.CreateFromYawPitchRoll(turning * t, 0f, rolling * MathF.Sin(t))));
        _ship = Hold("the ship aboard it", _carrier, t => (new N.Vector3(20f + 4f * MathF.Sin(1.3f * t + phase), 3f, -6f), N.Quaternion.CreateFromAxisAngle(shipAxis, shipTurn * t)));
        _crate = Hold("the crate aboard that", _ship, t => (new N.Vector3(5f, 2f + 1.5f * MathF.Sin(2f * t), 3f), N.Quaternion.CreateFromAxisAngle(crateAxis, crateTurn * t)));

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
        int moves = 0, handed = 0;
        for (int i = 0; i < 40; i++)
        {
            bool ship = i % 3 != 0, crate = i % 3 != 1;
            if (ship) moves += To(_ship, _ship.Body.Frame == null ? _carrier : null);
            if (crate) moves += To(_crate, new[] { null, _carrier, _ship }.Where(h => h?.Body != _crate.Body.Frame).ElementAt(Rolled.Next(2)));
            Tick();
            handed += _host.DrawnHanded;
            yield return 0;
            for (int k = Rolled.Next(0, 8); k > 0; k--) { Tick(); yield return 0; }
            _doing = "";
        }
        Check(_held.All(h => h.Worst < Near), $"handed from one holder to another on its way, a thing is drawn on along it: no stop, no jump, no lag ({Worst()}; {moves} moves, {handed} handed over by the host, {_frames} frames)");

        // At rest in its holder's frame it isn't written, however that flies.
        To(_ship, _carrier);
        To(_crate, _ship);
        _crate.Rests = Clock + Dt;
        for (int i = 0; i < 3; i++) { Tick(); yield return 0; }
        Forget();
        int writes = 0;
        for (int i = 0; i < 30; i++) { Tick(); writes += _host.DrawnWrites; yield return 0; }
        Check(writes == 90 && _held.All(h => h.Worst < Near), $"a thing lying still in its holder's frame is never written and goes along ({writes} writes in 30 ticks, 90 of them the carrier's, the ship's and the loose crate's; {Worst()})");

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

    Held Hold(string name, Held on, Func<float, (N.Vector3, N.Quaternion)> way)
    {
        var node = new StaticBody3D { Name = name.Replace(" ", "") };
        AddChild(node);
        var h = new Held { Name = name, On = on, Way = way };
        h.Body = _host.World.Register(new BodySpec { Kind = BodyKind.Base, Motion = Motion.Fixed, Label = name, Mass = 1000f });
        (h.Body.InParentPosition, h.Body.InParentRotation) = h.True(0f);
        if (on != null) Riding.EnterCabin(h.Body, on.Body);
        _host.Bind(h.Body, new FixedBinding(node));
        _host.Draws(h.Body, h.Drawn = new Drawn { Name = node.Name });
        h.Drawn.AddChild(h.Look = new MeshInstance3D { Name = "Look", Mesh = new BoxMesh(), Position = Vector3.One * Reach * 0.5f });
        _held.Add(h);
        return h;
    }

    /// <summary>Into another's hold (or out into the world, null), as anything is.</summary>
    int To(Held h, Held holder)
    {
        if (h.Body.Frame == holder?.Body) return 0;
        Riding.LeaveCabin(h.Body);
        if (holder != null) Riding.EnterCabin(h.Body, holder.Body);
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
        _host.Step(Dt);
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
            (N.Vector3 at, N.Quaternion turn) = h.True(Clock - Dt + part * Dt);
            Transform3D due = new Transform3D(new Basis(turn.ToGodot()), at.ToGodot()) * h.Look.Transform, drawn = h.Look.GetGlobalTransformInterpolated();
            float off = 0f;
            for (int k = 0; k < 4; k++)
            {
                Vector3 on = k switch { 0 => new(Reach, 0f, 0f), 1 => new(0f, Reach, 0f), 2 => new(0f, 0f, Reach), _ => Vector3.Zero };
                off = MathF.Max(off, (drawn * on).DistanceTo(due * on));
            }
            if (off > h.Worst) (h.Worst, h.When) = (off, $" (tick {_ticks} and {part:F2}{(_doing == "" ? "" : $",{_doing}")})");
        }
        _looseWorst = MathF.Max(_looseWorst, _looseDrawn.GetGlobalTransformInterpolated().Origin.DistanceTo(_loose.GetGlobalTransformInterpolated().Origin));
        _looseFar = MathF.Max(_looseFar, _looseDrawn.GlobalPosition.X);
    }
}
