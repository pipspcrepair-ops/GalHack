using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Orbit;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Weightless, a body lies any way up. Round a start world, a sleeper afloat goes in at wrecks' hull doors with their body across the opening or upside down in it, and comes down on
/// their own craft's roof the same way; in a duct too low to turn in they lie as they are, and get out of it: they right themselves with what they touch, are in, or are pulled by (CharacterBinding.Right), about their middle, and are never thrown.
/// <para>Shortcuts, printed: up to orbit by the harness; the sleeper put before each door, and over the roof, another way up each time; the doors opened by their world's own rule.</para>
/// Run: tools\test.ps1 -Project prototypes/slice -Scene res://tests/FloatInTest.tscn   (in a window with --shots=name: pictures, a tenth of a second apart, from the touch on)
/// </summary>
public partial class FloatInTest : FocusScene
{
    /// <summary>What else than their floating may move the eye in a tick: a body turned about its middle carries its eye 0.7 m from that at riding.righting, m.</summary>
    const float Thrown = 0.25f;

    protected override double WatchdogMinutes => 12;

    Game.Game _game;
    Driver _drive;
    Body Me => _game.Survivor.Body;

    protected override IEnumerable<int> Scenario()
    {
        World = OrbitTest.WorldWithAShip();
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = World };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is which way up a body goes");
        Vessel ship = null;
        foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
        foreach (int x in _drive.Harness.ToOrbit()) yield return x;
        // One of each kind of wreck there is here with a door to go in by: a capital hull's in its recess, a small craft's flush with its plating.
        var wrecks = _game.Orbit.Wrecks.Where(w => WayIn(w) != null).OrderBy(w => w.Id).DistinctBy(w => w.Name).Take(3).ToList();
        if (wrecks.Count == 0) throw new InvalidOperationException($"SET-UP MISS: none of {_game.Orbit.Wrecks.Count()} wrecks round {_game.Orbit.Name} has a hull door to go in by");
        _game.Survivor.StandUp();
        foreach (int x in _drive.Tap(Key.L)) yield return x;
        GetTree().PhysicsFrame += Watch;

        int tried = 0;
        var stuck = new List<string>();
        foreach (Vessel w in wrecks)
        {
            var (cell, leads) = WayIn(w).Value;
            N.Vector3 door = StructureBridge.BlockCenter(w.Structure, cell, w.Structure.Get(cell)), away = leads.ToVector3();
            if (!w.Structure.Get(cell).Open) w.Zone.Doors.Use(w, cell);
            foreach (float tilt in new[] { 60f, 90f, 120f, 150f, 180f })
            {
                N.Vector3 up = MathX.Rotate(MathX.AxisAngle(N.Vector3.Transform(N.Vector3.UnitZ, MathX.AxisAngle(N.Vector3.UnitY, Rolled.NextSingle() * MathF.Tau)), Units.Radians(tilt)), N.Vector3.UnitY);
                foreach (int x in Put(w, door + away * 4f, up, $"{w.Name}-{tilt:F0}")) yield return x;
                bool within = false;
                for (int t = 0; t < 25 * 60 && !within; t++)
                {
                    N.Vector3 off = w.Body.FromWorld(Me.WorldPosition + Me.WorldUp * (Me.Shape.Height * 0.5f)) - door;
                    float ahead = N.Vector3.Dot(off, away);
                    N.Vector3 aside = off - away * ahead;
                    // In line with the opening first, a body's room off it, then straight in.
                    bool lined = aside.Length() < (ahead > 1.4f ? 0.06f : 0.2f);
                    Go(w, -aside * 2f, lined ? -away : -away * Math.Clamp((ahead - 1.6f) * 1.5f, -0.5f, 1f), w.ToWorld(door - away * 6f));
                    yield return 0;
                    within = ahead < -0.7f;
                }
                _game.Controls.ReleaseAll();
                tried++;
                if (!within) stuck.Add($"{w.Name} at {tilt:F0} deg, stopped at {w.Body.FromWorld(Me.WorldPosition):F1} against the door's {door:F1}, {Over(w):F0} deg over");
                GD.Print($"  {w.Name}, {tilt:F0} deg over: {(within ? "in" : "never in")}; thrown {_far:F2} m at most so far");
            }
        }
        Check(stuck.Count == 0, $"floating with their body across a wreck's door, or upside down in it, they get in: {tried - stuck.Count} of {tried}{(stuck.Count == 0 ? "" : $" ({string.Join("; ", stuck)})")}");

        foreach (int x in Low(ship)) yield return x;

        // Down on their own roof, whose core pulls: over the highest block of it, once the craft lies still (left alone it brakes to a stop).
        for (int t = 0; t < 60 * 60 && (ship.Body.WorldVelocity.Length() > 0.02f || ship.Body.InParentAngularVelocity.Length() > 0.01f); t++) yield return 0;
        var top = ship.Structure.Blocks().OrderByDescending(b => b.pos.Y).ThenBy(b => (b.pos.X * b.pos.X) + (b.pos.Z * b.pos.Z)).First().pos;
        N.Vector3 roof = StructureBridge.CellCenter(ship.Structure, top);
        foreach (int x in Put(ship, roof + N.Vector3.UnitY * 5f, N.Vector3.Normalize(new N.Vector3(0.6f, -0.7f, 0.4f)), "roof")) yield return x;
        Me.InParentVelocity = ship.Body.WorldVelocity - MathX.Rotate(ship.Body.WorldRotation, N.Vector3.UnitY) * 2f;
        bool stands = false;
        for (int t = 0; t < 8 * 60 && !stands; t++)
        {
            yield return 0;
            stands = Me.OnFloor && Over(ship) < 1f;
        }
        Check(stands && Me.IsIn(ship.Body), $"come down upside down over their own craft, its pull stands them on it ({Over(ship):F0} deg over, held by {Me.Frame?.Label ?? "nothing"}, on their feet {Me.OnFloor}, the craft going {ship.Body.WorldVelocity.Length():F1} m/s)");
        GetTree().PhysicsFrame -= Watch;
        Check(_far < Thrown, $"what they touch, are in or are pulled by turns them about their middle and never throws them: in no tick did their eye go {Thrown} m further than they floated ({_far:F2} m, {_where})");
    }

    /// <summary>
    /// A dead hull adrift: a room three metres high, and out of it a duct a metre square, shut at its far end. The sleeper lies in the duct, their head to the room: there is no room to
    /// turn there for good. They lie as they are, and float out into the room by their own thrusters, where they turn upright. Off the room's other side a hall a metre wide, as high as
    /// the room: upside down in it there is room to turn along it, not across it.
    /// </summary>
    IEnumerable<int> Low(Vessel ship)
    {
        Catalogue cat = ship.Structure.Catalogue;
        var s = new Structure(cat) { Name = "Duct" };
        for (int x = -2; x <= 2; x++)
            for (int y = 0; y <= 4; y++)
                for (int z = -5; z <= 10; z++)
                {
                    bool room = z is >= 0 and < 5, hall = z < 0, shell = room ? Math.Abs(x) == 2 || y is 0 or 4 || z is 0 or 4 : Math.Abs(x) <= 1 && (hall || y <= 2);
                    if (shell && !(x == 0 && (y == 1 && z is >= 4 and < 10 || y is > 0 and < 4 && z is > -5 and <= 0))) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
                }
        s.DirtyChunks.Clear();
        Vessel v = Vessel.PutBack(ship.Zone, s, ship.Body.WorldPoint(new N.Vector3(0f, 90f, 0f)), ship.Body.WorldRotation, new ZoneLedger.Placing(0, null, null, null));
        for (int t = 0; t < 60; t++) yield return 0;
        int rescued = 0;
        void Rescued(RescueInfo r) { if (r.Body == Me) rescued++; }
        ship.Zone.Physics.Rescued += Rescued;
        var lies = new N.Vector3(0f, 1f, 7f);
        foreach (int x in Put(v, lies, -N.Vector3.UnitZ, "duct")) yield return x;
        N.Vector3 Middle() => v.Body.FromWorld(Me.WorldPosition + Me.WorldUp * (Me.Shape.Height * 0.5f));
        for (int t = 0; t < 5 * 60; t++) yield return 0;
        float over = Over(v), drifted = N.Vector3.Distance(Middle(), lies);
        bool lay = over > 60f && drifted < 0.3f && Me.Frame == v.Body && rescued == 0;
        int went = 0;
        for (; went < 20 * 60 && !(Middle().Z < 2.6f && Over(v) < 1f); went++)
        {
            // Along the duct's middle, then up to the room's.
            N.Vector3 at = Middle(), to = new N.Vector3(0f, at.Z > 3.2f ? 1f : 2f, at.Z) - at;
            Go(v, to * 2f, -N.Vector3.UnitZ * Math.Clamp((at.Z - 2f) * 1.5f, -0.5f, 0.8f), v.ToWorld(new N.Vector3(0f, 1.5f, -6f)));
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        (float left, int moved) = (Over(v), rescued);
        N.Vector3 came = Middle();
        // Upside down in the hall, leaning a little across it.
        foreach (int x in Put(v, new N.Vector3(0f, 2f, -3f), N.Vector3.Normalize(new N.Vector3(0.05f, -1f, 0f)), "hall")) yield return x;
        (int turning, rescued) = (0, 0);
        for (; turning < 5 * 60 && Over(v) > 1f; turning++) yield return 0;
        Check(Over(v) < 1f && Me.Frame == v.Body && rescued == 0,
            $"upside down in a hall too narrow to turn in sideways they turn along it, and are upright ({Over(v):F0} deg over after {turning / 60f:F1} s, at {Middle():F1}; moved by the stuck guard {rescued} times)");
        ship.Zone.Physics.Rescued -= Rescued;
        Check(lay && came.Z < 2.6f && left < 1f && moved == 0,
            $"lying in a duct too low to turn in they stay as they lie, float out of it by themselves, and turn upright where there is room (after 5 s {over:F0} deg over and {drifted:F2} m off, held by {Me.Frame?.Label ?? "nothing"}; {went / 60f:F1} s on at {came:F1}, {left:F0} deg over; moved by the stuck guard {moved} times)");
    }

    /// <summary>A door of a wreck's into its hull from outside, and the way out by it: shut in at both sides, open before it as far as they are put and behind it for a body. Null: it has none.</summary>
    static (Int3 Door, Int3 Out)? WayIn(Vessel w)
    {
        Structure s = w.Structure;
        foreach (var (at, b) in s.Blocks().Where(b => s.TypeOf(b.block).IsDoor).OrderBy(b => b.pos != w.Derelict?.Door).ThenBy(b => (b.pos.X, b.pos.Y, b.pos.Z)))
            foreach (Int3 way in new[] { new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 0, 1), new Int3(0, 0, -1) })
            {
                var side = new Int3(way.Z, 0, way.X);
                bool Free(int far) => !s.Has(at + way * far) && !s.Has(at + way * far + Int3.UnitY);
                if (!s.TryGetBlock(at + Int3.UnitY, out Int3 of, out _) || of != at || !s.Has(at + side) || !s.Has(at - side) || !Free(-1) || !Free(-2)) continue;
                if (Enumerable.Range(1, 6).All(Free) && !w.Structure.Inside.Has(at + way * 6)) return (at, way);
            }
        return null;
    }

    /// <summary>How far over they are from a structure's own up, degrees.</summary>
    float Over(Vessel v) => Units.Degrees(MathX.Angle(Me.WorldUp, MathX.Rotate(v.Body.WorldRotation, N.Vector3.UnitY)));

    /// <summary>The sleeper's middle at a spot of a structure's frame, at rest there, with their up as given in it.</summary>
    IEnumerable<int> Put(Vessel v, N.Vector3 at, N.Vector3 up, string name)
    {
        _by = null;
        Riding.Move(Me, null);
        up = MathX.Rotate(v.Body.WorldRotation, up);
        (Me.InParentUp, Me.InParentRotation) = (up, Riding.FromTo(N.Vector3.UnitY, up));
        _game.Survivor.ViewFrame = Me.InParentRotation;
        Me.InParentPosition = v.Body.WorldPoint(at) - up * (Me.Shape.Height * 0.5f);
        Me.InParentVelocity = v.Body.WorldVelocity;
        _game.Survivor.Zone.Physics.Placed(Me);
        _game.Survivor.Binding.Teleport();
        for (int t = 0; t < 10; t++) yield return 0;
        (_by, _name, _ticks, _eye) = (v, name, -1, null);
    }

    /// <summary>The thrusters' keys for a speed in a structure's frame (<paramref name="aside"/> held to 0.6 m/s), looking at a point.</summary>
    void Go(Vessel v, N.Vector3 aside, N.Vector3 on, Vector3 look)
    {
        _drive.Face(look);
        N.Vector3 more = MathX.Rotate(v.Body.WorldRotation, MathX.LimitLength(aside, 0.6f) + on) + v.Body.WorldVelocity - Me.WorldVelocity;
        N.Quaternion eyes = MathX.ThenLocal(MathX.ThenLocal(Me.WorldRotation, MathX.Yaw(_game.Survivor.Yaw)), MathX.AxisAngle(N.Vector3.UnitX, _game.Survivor.Pitch));
        void Along(N.Vector3 axis, Key plus, Key minus)
        {
            float want = N.Vector3.Dot(more, MathX.Rotate(eyes, axis));
            _game.Controls.Hold(plus, want > 0.07f);
            _game.Controls.Hold(minus, want < -0.07f);
        }
        Along(N.Vector3.UnitX, Key.D, Key.A);
        Along(N.Vector3.UnitY, Key.Space, Key.Ctrl);
        Along(-N.Vector3.UnitZ, Key.W, Key.S);
    }

    // ---- Where the eye goes ---------------------------------------------------------------------

    Vessel _by;
    string _name, _where = "nowhere";
    float _far;
    int _ticks;
    N.Vector3? _eye;
    N.Vector3 _up;

    /// <summary>Every tick, in the frame of what they are by: how far the eye went past what the body floated.</summary>
    void Watch()
    {
        if (_by == null) return;
        N.Vector3 eye = _by.Body.FromWorld(_game.Survivor.WorldEye().ToNumerics()), up = Me.WorldUp;
        N.Vector3 floated = MathX.Unrotate(_by.Body.WorldRotation, Me.WorldVelocity - _by.Body.WorldVelocity) * (float)GetPhysicsProcessDeltaTime();
        if (_eye is N.Vector3 was && !Me.OnFloor && (eye - was - floated).Length() is float d && d > _far)
            (_far, _where) = (d, $"by the {_by.Name}, {_name}, {Me.Frame?.Label ?? "nothing"} holding them");
        if (_eye != null && _ticks < 0 && N.Vector3.Dot(up, _up) < 0.99999f) _ticks = 0;
        (_eye, _up) = (eye, up);
        if (_ticks < 0 || _ticks > 48 || DisplayServer.GetName() == "headless" || Arg("shots") is not { } run) return;
        if (_ticks++ % 6 != 0) return;
        string dir = $"F:/Galhack test/nest/pics/{run}";
        Directory.CreateDirectory(dir);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, $"{_name.Replace(' ', '-')}-{_ticks:00}.png"));
    }
}
