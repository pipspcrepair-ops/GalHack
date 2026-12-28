using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using GalHack.Physics.Engine;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;
using N = System.Numerics;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The camera against what it rides with (the owner: "the camera STILL isn't tied to the position of
/// the cabin"). On a fresh random world, sampled every drawn frame at 60 fps and at an uneven rate:
/// seated in a vessel flying, turning, rolling, speeding up, braking and bumped, the first-person eye
/// stands still in the vessel's drawn frame (a millimetre, a tenth of a degree), and that drawn frame
/// is this frame's interpolation of the physics ticks, never the last frame's. Third person, the chase
/// view stands still in the vessel's own frame as it rolls; the right button held swings it round the
/// vessel without steering and it eases back behind on letting go; the wheel zooms it between just
/// outside the hull and several hull sizes; it is never inside the hull's bounds or the ground. The
/// same free look and zoom on foot (the sleeper keeps facing its way) and on the hover bike (the bike
/// keeps its heading). On foot in third person, the sleeper's own figure turns with the view, its legs
/// walk while it walks and are still when it stands.
///
/// Run (no --fixed-fps: drawn frames must fall between physics ticks):
///   Godot --headless --path prototypes/slice res://tests/PilotCamTest.tscn
/// </summary>
public partial class PilotCamTest : Node
{
    const int WatchdogMinutes = 9;
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Random _rng = Rolls.Of(nameof(PilotCamTest));
    readonly Random _delays = Rolls.Of("frame delays"); // their own: how many frames a run draws varies, and must not shift the rest
    Survivor S => _game.Survivor;

    // ---- Sampled every drawn frame, after the game has placed the camera ----
    Vessel _vessel;
    bool _watching, _uneven;
    Transform3D _tickWas, _tickNow;
    int _ticksSeen;
    readonly List<float> _moved = new(), _turned = new(), _stale = new(), _inside = new(), _underground = new();
    (Vector3 pos, Basis basis)? _first;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
        ProcessPhysicsPriority = 100; // after the physics host, the game and its after-step: the tick's last word
        ProcessPriority = 1000;       // after the game's camera
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--shots=") && DisplayServer.GetName() != "headless") System.IO.Directory.CreateDirectory(_shots = arg["--shots=".Length..]);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        // The vessel's transform as the tick left it: drawing interpolates between the last two.
        if (_vessel != null)
        {
            _tickWas = _ticksSeen > 0 ? _tickNow : _vessel.Drawn.GlobalTransform;
            _tickNow = _vessel.Drawn.GlobalTransform;
            _ticksSeen++;
        }
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        SetProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        if (_uneven) OS.DelayUsec(_delays.Next(0, 14000)); // frames of every length, out of step with the ticks
        if (_strip > 0)
        {
            _strip--;
            Image img = Shot($"{_stripName}-{_stripAt++}");
            if (img != null && _stripWas != null) Diff(_stripWas, img, $"{_stripName}-diff-{_stripAt - 1}");
            _stripWas = _strip > 0 ? img : null;
        }
        if (_hPivot != null) WatchHold();
        if (!_watching || _vessel == null || _ticksSeen < 2) return;
        Transform3D cam = _game.Camera.GlobalTransform, drawn = _vessel.DrawTransform;
        // What this frame draws the vessel with: the last two ticks at this frame's fraction.
        Transform3D due = _tickWas.InterpolateWith(_tickNow, (float)Engine.GetPhysicsInterpolationFraction());
        _stale.Add((float)Gap(drawn.Origin, due.Origin));
        // The camera in the vessel's drawn frame, worked out in double precision (the world runs to kilometres).
        // The camera as drawn (after everything that sets it: the view, the hands' kick, any tilt) in the vessel's drawn frame,
        // worked out in double precision (the world runs to kilometres).
        var rel = (pos: Local(drawn, cam.Origin), basis: drawn.Basis.Orthonormalized().Inverse() * cam.Basis.Orthonormalized());
        _first ??= rel;
        // How far the vessel and the view have tipped from the world's up: a view kept level would not tip with the ship.
        _shipTipped = MathF.Max(_shipTipped, Mathf.RadToDeg(drawn.Basis.Y.Normalized().AngleTo(Vector3.Up)));
        _viewTipped = MathF.Max(_viewTipped, Mathf.RadToDeg(cam.Basis.Y.Normalized().AngleTo(Vector3.Up)));
        _turned.Add(Mathf.RadToDeg((_first.Value.basis.Inverse() * rel.basis).GetRotationQuaternion().GetAngle()));
        if (_game.ThirdPerson)
        {
            var (middle, radius) = Middle(_vessel, drawn);
            float out_ = cam.Origin.DistanceTo(middle);
            _inside.Add(radius - out_);
            // Against the ground as it stands: where it was blown or dug out, the camera is rightly under the undug height.
            _underground.Add(_game.Zone.Grounds.Top(cam.Origin.X, cam.Origin.Z, cam.Origin.Y) - cam.Origin.Y);
            // Brought in short of the ground or something in the way: rightly not where it would stand in the clear (the turn still counts).
            if (MathF.Abs(out_ - _game.Zoom(Game.Game.OrbitMode.Vessel) * radius * 2f) > 0.05f)
            {
                _pulledIn++;
                return;
            }
        }
        _moved.Add((rel.pos - _first.Value.pos).Length());
    }

    float _shipTipped, _viewTipped;

    // ---- The right button held still, then let go: sampled every drawn frame ----
    Func<Vector3> _hPivot;
    Func<Basis> _hRest;
    float _hWant, _hDrift, _hStep, _hFrom, _hOff;
    Basis? _hAt;
    int _hFrames, _hKept;
    bool _hReturning;

    static float Deg(Basis b)
    {
        float a = Mathf.RadToDeg(b.Orthonormalized().GetRotationQuaternion().GetAngle());
        return a > 180f ? 360f - a : a;
    }

    void WatchHold()
    {
        Transform3D cam = _game.Camera.GlobalTransform;
        Basis b = cam.Basis.Orthonormalized();
        if (!_hReturning)
        {
            // Held: its turn in the world stays put, its distance from the middle holds.
            _hAt ??= b;
            _hDrift = MathF.Max(_hDrift, Deg(_hAt.Value.Inverse() * b));
            _hFrames++;
            if (MathF.Abs(cam.Origin.DistanceTo(_hPivot()) - _hWant) < 0.05f) _hKept++;
            return;
        }
        // Let go: back into the frame it follows, a little each frame.
        float off = Deg(_hRest().Inverse() * b);
        if (float.IsNaN(_hFrom)) _hFrom = off;
        else _hStep = MathF.Max(_hStep, MathF.Abs(off - _hOff));
        _hOff = off;
    }

    int _pulledIn;

    /// <summary>Windowed runs (--shots=DIR): frames saved for the eye, a strip of them while turning.</summary>
    string _shots;
    int _strip, _stripAt;
    string _stripName;

    Image _stripWas;

    Image Shot(string name)
    {
        if (_shots == null) return null;
        Image img = GetViewport().GetTexture().GetImage();
        img.SavePng(System.IO.Path.Combine(_shots, name + ".png"));
        return img;
    }

    /// <summary>What changed between two frames, brightened (still pixels black), and how much of the frame changed.</summary>
    void Diff(Image a, Image b, string name)
    {
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        byte[] p = a.GetData(), q = b.GetData(), d = new byte[p.Length];
        int w = a.GetWidth(), h = a.GetHeight(), moved = 0, movedLow = 0, low = 0;
        for (int i = 0; i + 2 < p.Length; i += 3)
        {
            int sum = 0;
            for (int k = 0; k < 3; k++)
            {
                int x = Math.Abs(p[i + k] - q[i + k]);
                sum += x;
                d[i + k] = (byte)Math.Min(255, x * 4);
            }
            bool lower = i / 3 / w > h * 2 / 3;
            if (lower) low++;
            if (sum <= 24) continue;
            moved++;
            if (lower) movedLow++;
        }
        Image.CreateFromData(w, h, false, Image.Format.Rgb8, d).SavePng(System.IO.Path.Combine(_shots, name + ".png"));
        GD.Print($"   {name}: {100f * moved / (w * h):F1}% of the frame changed, {100f * movedLow / Math.Max(1, low):F1}% of its lower third");
    }

    void Strip(string name, int frames)
    {
        _stripName = name;
        _strip = frames;
        _stripAt = 0;
    }

    static double Gap(Vector3 a, Vector3 b)
    {
        double x = (double)a.X - b.X, y = (double)a.Y - b.Y, z = (double)a.Z - b.Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    /// <summary>A world point in a frame, in double precision: a millimetre means a millimetre 9 km out.</summary>
    static Vector3 Local(Transform3D t, Vector3 p)
    {
        double x = (double)p.X - t.Origin.X, y = (double)p.Y - t.Origin.Y, z = (double)p.Z - t.Origin.Z;
        Basis b = t.Basis.Orthonormalized();
        double Dot(Vector3 a) => a.X * x + a.Y * y + a.Z * z;
        return new Vector3((float)Dot(b.Column0), (float)Dot(b.Column1), (float)Dot(b.Column2));
    }

    static (Vector3 middle, float radius) Middle(Vessel v, Transform3D t)
    {
        var (min, max) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize;
        Vector3 lo = (min.ToVector3().ToGodot() - Vector3.One * 0.5f) * cell, hi = (max.ToVector3().ToGodot() + Vector3.One * 0.5f) * cell;
        return (t * ((lo + hi) * 0.5f), (hi - lo).Length() * 0.5f);
    }


    static string Stats(List<float> xs, float scale, string unit)
    {
        if (xs.Count == 0) return "no samples";
        var s = xs.OrderBy(x => x).ToList();
        return $"median {s[s.Count / 2] * scale:F2}, 99th {s[(int)(s.Count * 0.99f)] * scale:F2}, worst {s[^1] * scale:F2} {unit} over {s.Count} frames";
    }

    void Watch(bool on)
    {
        _watching = on;
        if (!on) return;
        _first = null;
        _pulledIn = 0;
        _shipTipped = _viewTipped = 0f;
        foreach (var l in new[] { _moved, _turned, _stale, _inside, _underground }) l.Clear();
    }

    IEnumerable<int> Scenario()
    {
        // TEST SHORTCUT: generators burn no fuel; this tests flight and handling, not fuel (PowerTest does).
        _game = new Game.Game { FreePower = true, Interactive = false, SkipIntro = false, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Zone.Wildlife.Frozen = true;
        var play = new Playthrough(_game);
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(40)) yield return x;
        foreach (int x in _drive.WalkTo(_game.PodOf(_game.Local).Front, 0.3f, 10f)) yield return x;
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Controls c = _game.Controls;

        // ---- On foot, third person: free look round the sleeper, and the wheel ------------------------
        Vector3 site = play.FlatSpot(S.WorldFeet, 40f, span: 14f);
        S.PlaceOutside((site + Vector3.Up * 0.5f).ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x;
        _game.ThirdPerson = true;
        foreach (int x in OwnFigure()) yield return x;
        foreach (int x in FreeLookAndZoom("on foot", () => S.Eye().Origin, () => S.Yaw, "the sleeper's heading")) yield return x;

        // ---- On the hover bike, riding ------------------------------------------------------------------
        var bike = _game.Bikes.Place(site + new Vector3(2f, 0.6f, 0f), S.Yaw);
        foreach (int x in _drive.Wait(10)) yield return x;
        S.Mount(bike);
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(S.OnBike == bike, "on the hover bike");
        if (S.OnBike == bike)
        {
            c.Hold(Key.W);
            foreach (int x in FreeLookAndZoom("on the bike", () => S.Eye().Origin, () => bike.Yaw, "the bike's heading")) yield return x;
            c.ReleaseAll();
            S.Dismount();
            foreach (int x in _drive.Wait(20)) yield return x;
        }

        // ---- Seated in a vessel ----------------------------------------------------------------------------
        S.PlaceOutside((site + new Vector3(0f, 1f, 8f)).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        Vessel v = Vessel.Spawn(_game.Zone, TestRows.Ours(_game.Zone.Data.Blueprint("starter.gbp")), (site + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Settle();
        foreach (int x in _drive.Wait(10)) yield return x;
        v.TakeChair(v.Chairs.First());
        S.Sit(v);
        foreach (int x in _drive.Wait(10)) yield return x;
        Check(S.Seated == v, "in the vessel's chair");
        if (S.Seated != v) yield break;
        _vessel = v;
        _game.ThirdPerson = false;
        c.Hold(Key.Space);
        for (int i = 0; i < 300; i++) yield return 0;
        c.ReleaseAll();
        var (_, radius) = Middle(v, v.DrawTransform);
        GD.Print($"   the vessel: {radius * 2f:F1} m across");

        foreach (bool uneven in new[] { false, true })
        {
            Engine.MaxFps = uneven ? 0 : 60;
            _uneven = uneven;
            string rate = uneven ? "uneven frames" : "60 fps";
            foreach (bool third in new[] { false, true })
            {
                _game.ThirdPerson = third;
                // Each pass from the same height, level and still: the loops climb, and the crossing to orbit is no place for this.
                v.Body.InParentPosition = (site + Vector3.Up * 220f).ToNumerics();
                v.Body.InParentRotation = N.Quaternion.Identity;
                v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N.Vector3.Zero;
                v.Binding.Teleport();
                foreach (int x in _drive.Wait(30)) yield return x; // the zoom settles
                Watch(true);
                int ticks0 = (int)Engine.GetPhysicsFrames();
                foreach (int x in Manoeuvre(v, uneven ? null : third ? "tp-roll" : "fp-turn")) yield return x;
                Watch(false);
                int frames = _stale.Count, ticks = (int)Engine.GetPhysicsFrames() - ticks0;
                string view = third ? "third person" : "first person";
                GD.Print($"-- {view}, {rate}: {frames} frames over {ticks} ticks; {v.Body.InParentVelocity.Length():F0} m/s, {v.AboveGround:F0} m up, {_game.Camera.GlobalPosition.Length() / 1000f:F1} km from the origin --");
                GD.Print($"   drawn vs this frame's interpolation {Stats(_stale, 1000f, "mm")}; the ship tipped up to {_shipTipped:F0} degrees from the world's up, the view {_viewTipped:F0}");
                Check(_shipTipped > 150f && _viewTipped > 150f, $"{(third ? "third person" : "first person")}, {rate}: through the bank, the rolls and the loop the view tips with the ship, never kept level to the world (ship {_shipTipped:F0}, view {_viewTipped:F0} degrees from the world's up at most)");
                GD.Print($"   camera in the vessel's frame: moved {Stats(_moved, 1000f, "mm")}; turned {Stats(_turned, 1f, "deg")}; {_pulledIn} frames brought in short of the ground");
                Check(_stale.Count > 200 && _stale.Max() < 1e-3f, $"{view}, {rate}: the vessel is drawn on this frame's interpolation of its ticks, never the last frame's ({Stats(_stale, 1000f, "mm")})");
                float within = third ? 5e-3f : 1e-3f; // third person: metres out, a few millimetres of float rounding are nothing
                Check(_moved.Count > 200 && _moved.Max() < within && _turned.Max() < 0.1f,
                    $"{view}, {rate}: turning, rolling, speeding up, braking and bumped, the camera stands still in the vessel's drawn frame (moved {_moved.DefaultIfEmpty(float.MaxValue).Max() * 1000f:F2} mm, turned {_turned.DefaultIfEmpty(float.MaxValue).Max():F3} deg at worst)");
                if (third)
                    Check(_inside.Max() < 0f && _underground.Max() < 0f,
                        $"{view}, {rate}: never inside the hull's bounds ({-_inside.Max():F2} m clear at least) or the ground ({-_underground.Max():F2} m above at least)");
            }
        }
        Engine.MaxFps = 60;
        _uneven = false;

        // ---- Third person in the vessel: free look round it, without steering; the wheel --------------
        _game.ThirdPerson = true;
        c.Hold(Key.W);
        foreach (int x in FreeLookAndZoom("piloting", () => Middle(v, v.DrawTransform).middle, () => v.Flight.Input.Turn.Length(), "the stick", vessel: v, radius: radius)) yield return x;
        c.ReleaseAll();
    }

    /// <summary>Flying: turns, rolls both ways, a boost, a brake, and a knock from the side.</summary>
    IEnumerable<int> Manoeuvre(Vessel v, string strip)
    {
        Controls c = _game.Controls;
        c.Hold(Key.W);
        for (int i = 0; i < 780; i++)
        {
            // Turns and banks, both rolls, a boost, a brake and a knock; then a loop (the stick held back).
            c.Look = i < 360 ? new Vector2(i % 120 < 60 ? 25f : -25f, i % 90 < 45 ? 8f : -8f) : new Vector2(0f, -40f);
            c.Hold(Key.Q, i is >= 60 and < 120);
            c.Hold(Key.E, i is >= 120 and < 180);
            c.Hold(Key.Shift, i is >= 180 and < 240);
            c.Hold(Key.S, i is >= 270 and < 330);
            c.Hold(Key.W, i is < 270 or >= 330);
            c.Hold(Key.Space, i < 360 && v.AboveGround < 160f); // well clear of the ground
            if (i == 80 && strip != null) Strip(strip, 6); // turning and rolling
            if (i == 200)
            {
                v.Body.InParentVelocity += N.Vector3.Transform(new N.Vector3(9f, 3f, 0f), v.Body.InParentRotation); // a knock
                v.Body.InParentAngularVelocity += new N.Vector3(0.6f, 0.3f, 0.9f);
            }
            yield return 0;
        }
        c.ReleaseAll();
        c.Look = Vector2.Zero;
    }

    /// <summary>The sleeper's own figure, as third person shows it on foot: it faces the way you look, and walks when you walk.</summary>
    IEnumerable<int> OwnFigure()
    {
        static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z).Normalized();
        float worst = 0f;
        foreach (float turn in new[] { 1.1f + (float)_rng.NextDouble(), -2.3f })
        {
            S.Yaw += turn;
            foreach (int x in _drive.Wait(20)) yield return x;
            worst = MathF.Max(worst, Mathf.RadToDeg(Flat(-_game.Figure.GlobalTransform.Basis.Z).AngleTo(Flat(S.WorldLook()))));
        }
        Check(worst < 10f, $"on foot, third person, the figure turns with the view: its forward within {worst:F1}° of the view's after two turns");
        static float Spread(List<Vector3> feet) => feet.Count == 0 ? 0f : feet.Max(f => f.Z) - feet.Min(f => f.Z) + feet.Max(f => f.Y) - feet.Min(f => f.Y);
        GD.Print($"  (set-up: {Playthrough.Clearing(_game.Zone, S.WorldFeet, 12f)} trees and boulders felled round the sleeper, for a clear walk)");
        var walking = new List<Vector3>();
        Vector3 from = S.WorldFeet;
        _game.Controls.Hold(Key.W);
        for (int i = 0; i < 70; i++)
        {
            yield return 0;
            if (i > 20) walking.Add(CharacterModel.Feet(_game.Figure).left);
        }
        _game.Controls.ReleaseAll();
        float walked = new Vector2(S.WorldFeet.X - from.X, S.WorldFeet.Z - from.Z).Length();
        foreach (int x in _drive.Wait(60)) yield return x;
        var standing = new List<Vector3>();
        for (int i = 0; i < 40; i++)
        {
            yield return 0;
            standing.Add(CharacterModel.Feet(_game.Figure).left);
        }
        Check(walked > 3f && Spread(walking) > 0.25f && Spread(standing) < 0.02f,
            $"on foot, third person, its legs walk while it walks and are still when it stands (walked {walked:F1} m in 70 ticks; a foot moves {Spread(walking):F2} m walking, {Spread(standing):F3} m standing)");
    }

    /// <summary>
    /// The right button held swings the camera round <paramref name="pivot"/> while <paramref name="held"/>
    /// (what you face, or the stick) stays put; let go and it eases back; the wheel zooms between the mode's limits.
    /// </summary>
    IEnumerable<int> FreeLookAndZoom(string what, Func<Vector3> pivot, Func<float> held, string heldName, Vessel vessel = null, float radius = 0f)
    {
        Controls c = _game.Controls;
        Game.Game.OrbitMode mode = _game.Following;
        var (near, far) = Game.Game.ZoomLimits(mode);
        float unit = mode == Game.Game.OrbitMode.Vessel ? radius * 2f : 1f;
        foreach (int x in _drive.Wait(30)) yield return x;
        if (vessel != null) foreach (int x in _drive.Wait(60)) yield return x; // the stick recentred
        Vector3 Away() => _game.Camera.GlobalPosition - pivot();
        // Directions in the frame it orbits in: the vessel's, or the eye's heading.
        Vector3 Behind()
        {
            Basis frame = vessel != null ? vessel.DrawTransform.Basis.Orthonormalized() : S.Eye().Basis * new Basis(Vector3.Right, -S.Pitch);
            return (frame.Inverse() * Away()).Normalized();
        }
        Vector3 start = Behind();
        Shot($"{what}-behind".Replace(' ', '-'));
        int slot = _game.Pack.Selected;
        float heldWas = held();
        float most = 0f, drift = 0f;
        c.Secondary = true;
        for (int i = 0; i < 50; i++)
        {
            c.Look = new Vector2(60f, i < 25 ? -6f : 6f);
            if (i == 0) c.SecondaryPressed = true;
            if (i == 12) Shot($"{what}-side".Replace(' ', '-'));
            yield return 0;
            most = MathF.Max(most, Mathf.RadToDeg(start.AngleTo(Behind())));
            drift = MathF.Max(drift, vessel != null ? held() : MathF.Abs(Mathf.Wrap(held() - heldWas, -MathF.PI, MathF.PI)));
        }
        c.Look = Vector2.Zero;
        Check(most > 60f && drift < (vessel != null ? 1e-4f : 0.01f),
            $"{what}: the right button held swings the camera {most:F0} degrees round, {heldName} unmoved ({drift:F4})");

        // Still held, the mouse still: what it follows turns under it (the ship loops and rolls, the sleeper turns, the bike steers round).
        foreach (int x in _drive.Wait(3)) yield return x; // the last swing drawn out
        float want = _game.Zoom(mode) * (vessel != null ? unit : MathF.Sqrt(1f + 0.13f * 0.13f));
        Basis Rest() => vessel != null ? vessel.DrawTransform.Basis.Orthonormalized() * new Basis(Vector3.Right, -Game.Game.VesselRise) : S.Eye().Basis.Orthonormalized();
        (_hPivot, _hRest, _hWant, _hAt, _hDrift, _hFrames, _hKept, _hReturning, _hStep, _hFrom) = (pivot, Rest, want, null, 0f, 0, 0, false, 0f, float.NaN);
        Basis subjectWas = Rest();
        float subjectTurned = 0f;
        for (int i = 0; i < 240; i++)
        {
            // The ship rolls on its own keys (the mouse is the camera's) and is pitched round a loop by hand.
            if (vessel != null) { c.Hold(Key.Q); vessel.Body.InParentRotation = GalHack.Physics.MathX.ThenLocal(vessel.Body.InParentRotation, GalHack.Physics.MathX.AxisAngle(N.Vector3.UnitX, 0.025f)); }
            else if (mode == Game.Game.OrbitMode.Bike) c.Hold(Key.D);
            else S.Yaw += 0.03f;
            if (i == 120) Shot($"{what}-held".Replace(' ', '-'));
            yield return 0;
            subjectTurned = MathF.Max(subjectTurned, Deg(subjectWas.Inverse() * Rest()));
        }
        c.Hold(Key.D, false);
        c.Hold(Key.Q, false);
        GD.Print($"   {what}: held still {_hFrames} frames while it turned up to {subjectTurned:F0} degrees: the camera turned {_hDrift:F3} degrees in the world, {_hKept} frames at its distance");
        Check(_hFrames > 100 && subjectTurned > (vessel != null ? 150f : 60f) && _hDrift < 0.1f && _hKept >= _hFrames * (vessel != null ? 1f : 0.9f),
            $"{what}: held, the camera keeps its turn in the world ({_hDrift:F3} degrees) and its distance ({_hKept} of {_hFrames} frames) while what it follows turns {subjectTurned:F0} degrees under it");
        // Let go: it eases back behind, into the frame it follows, without a jump.
        _hReturning = true;
        c.Secondary = false;
        for (int i = 0; i < 120; i++) yield return 0;
        _hPivot = null;
        GD.Print($"   {what}: let go {_hFrom:F0} degrees off the frame it follows, {_hOff:F2} after 2 s; the most it moved in a frame {_hStep:F1} degrees");
        Check(_hOff < 1f && _hStep < _hFrom * 0.15f + 1f, $"{what}: let go, it eases back into the frame it follows smoothly ({_hFrom:F0} to {_hOff:F2} degrees over 2 s, at most {_hStep:F1} in a frame)");

        float dist0 = Away().Length();
        c.Wheel = -40; // as far in as it goes
        yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        float zin = Away().Length(), zinWant = _game.Zoom(mode) * unit;
        Shot($"{what}-in".Replace(' ', '-'));
        c.Wheel = 60; // as far out
        yield return 0;
        foreach (int x in _drive.Wait(60)) yield return x;
        float zout = Away().Length(), zoutWant = _game.Zoom(mode) * unit;
        Shot($"{what}-out".Replace(' ', '-'));
        GD.Print($"   {what}: {dist0:F1} m out, zoomed in {zin:F1} m (limit {near * unit:F1}), out {zout:F1} m (limit {far * unit:F1})");
        Check(MathF.Abs(zinWant - near * unit) < 1e-3f && MathF.Abs(zoutWant - far * unit) < 1e-3f && zin < dist0 * 0.8f && zout > dist0 * 1.5f && zin >= near * unit * 0.95f,
            $"{what}: the wheel zooms between {near * unit:F1} and {far * unit:F1} m ({zin:F1} in, {zout:F1} out)");
        if (vessel != null) Check(zin > radius, $"{what}: zoomed right in it stays outside the hull's bounds ({zin:F1} m from the middle, {radius:F1} m to its corners)");
        else Check(_game.Pack.Selected == slot, $"{what}: the wheel zooms instead of changing the toolbar slot");
        // Back to the default for the next mode.
        c.Wheel = 0;
        foreach (int x in _drive.Wait(2)) yield return x;
    }
}
