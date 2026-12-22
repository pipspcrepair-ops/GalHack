using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Planets.Gen;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Surface;
using Slice.Vehicles;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A hover bike over the map's edge goes round it as every body does (<see cref="SurfaceZone.Wrap"/>), over each of the four edges:
/// ridden by the game's own keys from 45 m short of it to 100 m past, and coasting, its rider off it (F) at full boost 6 m past the
/// edge while it runs on past where things go round (8 m) and stops by itself. It goes round once, at the same height over the ground, speed and heading; ridden, its
/// rider goes with it, still seated and steering, on solid ground, drawn where it is; left coasting, it rests there and its rider,
/// walking on after it, gets on again. Past a corner, two edges at once, it goes round both together (staged there, not ridden: a map has
/// four corners and no say in what stands on them), on every world, whether it has a lane or not. Each ride is along a gentle lane from the generated ground (dry before wet), clear of places,
/// what grows on it uprooted (set-up); a ride that never got there (something still stood in its way) goes again on the next lane, four at most. A world
/// without a lane over all four edges is rolled again (another of its kind), three times at most.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/BikeEdgeTest.tscn [-Extra '--seed=N','--type=K','--trace=1','--shots=DIR'] [-Window]
/// --trace: every tick of the first ride from 20 m short of the edge; --shots (with -Window): the ridden bike 15 m short of each edge and 3 s past it,
/// and what the rider of one left coasting finds as they walk round after it.
/// </summary>
public partial class BikeEdgeTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    /// <summary>A lane: this far short of the edge to this far past it, m, its ground no steeper than this in a <see cref="Step"/>, and cleared this far each side.</summary>
    const float Before = 45f, After = 100f, Gentle = 0.5f, Step = 2.5f, Wide = 8f;

    static readonly (string Name, Vector3 Way)[] Edges = { ("east", Vector3.Right), ("west", Vector3.Left), ("south", Vector3.Back), ("north", Vector3.Forward) };

    Game.Game _game;
    Driver _drive;
    HoverBike _bike;
    SurfaceZone Z => _game.Zone;
    float Width => Z.Planet.Terrain.Width;
    float Height => Z.Planet.Terrain.Height;

    readonly string _shots = Arg("shots");
    bool _trace = Arg("trace") != null;
    void Snap(string name) { if (_shots != null) GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{name}.png"); }

    protected override IEnumerable<int> Scenario()
    {
        ProcessPriority = 1000; // each drawn frame after the game has placed the camera and the figure
        var wanted = new Wanted("gentle lane over each of the map's four edges", tries: 3);
        foreach (WorldChoice world in World.Rerolls())
        {
            if (!wanted.Again) yield break;
            _game = new Game.Game { Interactive = false, SkipIntro = true, World = world };
            AddChild(_game);
            _drive = new Driver(_game);
            foreach (int x in _drive.UntilPlaying()) yield return x;
            Quiet(_game);
            Harness.Spare(_game, "BikeEdgeTest's subject is the bike, never the rider's body");
            List<List<float>> lanes = Edges.Select(e => Lanes(e.Way)).ToList();
            if (lanes.All(l => l.Count > 0))
            {
                wanted.Have();
                for (int e = 0; e < Edges.Length; e++)
                {
                    foreach (int x in Cross(Edges[e].Name, Edges[e].Way, lanes[e], Ridden)) yield return x;
                    foreach (int x in Cross(Edges[e].Name, Edges[e].Way, lanes[e], Coasting)) yield return x;
                }
            }
            else wanted.Lacked($"{world} ({string.Join(", ", Edges.Select((e, i) => $"{e.Name} {lanes[i].Count}"))})");
            foreach (int x in Corners()) yield return x;
            _watch = null;
            _bike = null;
            _game.QueueFree();
            yield return 0;
        }
    }

    // ---- The lanes ------------------------------------------------------------------------------

    /// <summary>The map's size along a way over its edge, m.</summary>
    float Span(Vector3 way) => MathF.Abs(way.X) > 0.5f ? Width : Height;

    /// <summary>How far past the edge a point is, m (below zero, short of it), whichever side of the map it is on.</summary>
    float Past(Vector3 way, Vector3 p)
    {
        float span = Span(way);
        return Mathf.Wrap(p.Dot(way) - (way.X + way.Z > 0f ? span : 0f), -span * 0.5f, span * 0.5f);
    }

    /// <summary>A point of the lane that crosses the edge this far along it, this far past the edge, on the ground (or the water over it).</summary>
    Vector3 On(Vector3 way, float along, float past, out bool wet)
    {
        Vector3 p = way * ((way.X + way.Z > 0f ? Span(way) : 0f) + past) + new Vector3(MathF.Abs(way.Z), 0f, MathF.Abs(way.X)) * along;
        float ground = Z.Grounds.Natural(p.X, p.Z);
        wet = Z.Planet.Source.WaterSurfaceAt(Mathx.WrapX(p.X, Z.Planet.Width), Mathx.Wrap(p.Z, Z.Planet.Height), out float sea) && sea > ground;
        return p with { Y = wet ? sea : ground };
    }

    /// <summary>The lanes over an edge (where along it each crosses): gentle all the way and clear of places, dry before wet, then the most level first, four at most.</summary>
    List<float> Lanes(Vector3 way)
    {
        const int Tries = 160;
        float edge = MathF.Abs(way.X) > 0.5f ? Height : Width;
        var found = new List<(float Along, bool Wet, float Rough)>();
        for (int k = 0; k < Tries; k++)
        {
            float along = edge * (k + 0.5f) / Tries, rough = 0f;
            bool wet = false;
            foreach (float side in new[] { 0f, -4f, 4f })
            {
                float last = float.NaN;
                for (float past = -Before; past <= After && rough < Gentle; past += Step)
                {
                    float y = On(way, along + side, past, out bool water).Y;
                    if (!float.IsNaN(last)) rough = MathF.Max(rough, MathF.Abs(y - last));
                    wet |= water;
                    last = y;
                }
            }
            if (rough >= Gentle) continue;
            bool built = false;
            for (float past = -Before; past <= After && !built; past += 20f)
            {
                Vector3 p = On(way, along, past, out _);
                built = Z.Planet.Pois.Any(s => Z.Places.DistanceTo(s, p) < Wide * 2f);
            }
            if (!built) found.Add((along, wet, rough));
        }
        return found.OrderBy(l => l.Wet).ThenBy(l => l.Rough).Take(4).Select(l => l.Along).ToList();
    }

    /// <summary>Set-up (printed): whatever solid grows or lies along a lane uprooted, on both sides of the edge, from the ground's own scatter.</summary>
    IEnumerable<int> Clear(Vector3 way, float along)
    {
        var chunks = new HashSet<(int, int)>();
        for (float past = -Before - Wide; past <= After + Wide; past += Wide)
            foreach (float side in new[] { -Wide, 0f, Wide })
            {
                Vector3 c = Z.Planet.Canonical(On(way, along + side, past, out _));
                chunks.Add(((int)MathF.Floor(c.X / FarBuilder.Size), (int)MathF.Floor(c.Z / FarBuilder.Size)));
            }
        List<Task<List<FloraSolid>>> reads = chunks.Select(c => Z.Streamer.SolidsOfChunk(c.Item1, c.Item2)).ToList();
        while (reads.Any(r => !r.IsCompleted)) yield return 0;
        Vector3 on = On(way, along, 0f, out _), side1 = new(MathF.Abs(way.Z), 0f, MathF.Abs(way.X));
        var uproot = new Dictionary<long, Vector3>();
        foreach (FloraSolid s in reads.SelectMany(r => r.Result))
        {
            Vector3 at = Z.NearestCopy(s.Center, on);
            float past = Past(way, at);
            if (past > -Before - Wide && past < After + Wide && MathF.Abs((at - on).Dot(side1)) < Wide) uproot[s.Id] = at;
        }
        Z.Uproot(uproot.Select(u => (u.Key, u.Value.ToNumerics())));
        GD.Print($"  (set-up: {uproot.Count} plants and boulders uprooted along the lane at {on})");
    }

    // ---- The corners ----------------------------------------------------------------------------

    /// <summary>Each of the map's corners: the ridden bike put 1 m past where things go round, past both edges at once (STAGING), comes round both in one go with its rider.</summary>
    IEnumerable<int> Corners()
    {
        const float Beyond = 9f;
        if (_bike == null) // (a world with no lane to ride)
        {
            Vector3 start = On(Vector3.Right, Height * 0.5f, -Before, out _);
            _game.Survivor.PlaceOutside((start + Vector3.Up * 0.2f).ToNumerics());
            _bike = Z.Bikes.Place(start, 0f);
        }
        foreach (var (name, x1, z1) in new[] { ("south-east", true, true), ("south-west", false, true), ("north-east", true, false), ("north-west", false, false) })
        {
            if (_game.Survivor.OnBike != _bike)
            {
                _game.Survivor.Dismount();
                if (!_game.Survivor.Mount(_bike)) throw new InvalidOperationException($"the sleeper can't get on the bike for the {name} corner");
            }
            var at = new Vector3(x1 ? Width + Beyond : -Beyond, 0f, z1 ? Height + Beyond : -Beyond);
            var due = new Vector3(x1 ? Beyond : Width - Beyond, 0f, z1 ? Beyond : Height - Beyond);
            at.Y = Z.Grounds.Natural(at.X, at.Z) + HoverBike.Hover;
            _bike.Position = at;
            foreach (int x in _drive.Wait(2)) yield return x;
            Vector3 p = _bike.Position, rider = _game.Survivor.WorldFeet;
            float off = new Vector2(p.X - due.X, p.Z - due.Z).Length(), apart = new Vector2(rider.X - p.X, rider.Z - p.Z).Length();
            Check(off < 2f && apart < 0.1f && _game.Survivor.OnBike == _bike,
                $"a hover bike past the map's corner goes round both edges at once with its rider ({name}: put {Beyond:F0} m past both, it is {off:F1} m from where it is due, at {p}; its rider {apart:F2} m from it)");
        }
    }

    // ---- The rides ------------------------------------------------------------------------------

    /// <summary>Why this ride never got there (something stood in its way): it says nothing of the edge.</summary>
    string _stopped;

    /// <summary>An edge crossed one way, on the first of its lanes nothing stands in the way on.</summary>
    IEnumerable<int> Cross(string edge, Vector3 way, List<float> lanes, Func<string, Vector3, IEnumerable<int>> ride)
    {
        foreach (float along in lanes)
        {
            _stopped = null;
            foreach (int x in Stage(way, along)) yield return x;
            foreach (int x in ride(edge, way)) yield return x;
            _game.Controls.ReleaseAll();
            _watch = null;
            if (_stopped == null) yield break;
            GD.Print($"  ({edge} edge, {ride.Method.Name.ToLowerInvariant()}: {_stopped}: the next lane)");
        }
        Fail($"a hover bike {ride.Method.Name.ToLowerInvariant()} over the {edge} edge: it never got there on any of {lanes.Count} lanes ({_stopped})");
    }

    /// <summary>Set-up: the sleeper on a hover bike at the lane's start, facing over the edge, the ground's collision round them live; with pictures, by day and drawn all round.</summary>
    IEnumerable<int> Stage(Vector3 way, float along)
    {
        _game.Survivor.Dismount();
        if (_bike != null) Z.Bikes.Remove(_bike);
        foreach (int x in Clear(way, along)) yield return x;
        Vector3 start = On(way, along, -Before, out bool wet);
        _game.Survivor.PlaceOutside((start + Vector3.Up * 0.2f).ToNumerics());
        _bike = Z.Bikes.Place(start, MathF.Atan2(-way.X, -way.Z));
        if (!_game.Survivor.Mount(_bike)) throw new InvalidOperationException($"the sleeper can't get on the bike at {start}");
        _game.ThirdPerson = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 60 && !(Z.Streamer.SolidsReady && Z.Streamer.CollidesAt(start))) yield return 0;
        _bike.Settle();
        foreach (int x in _drive.Wait(60)) yield return x;
        // (The view still eases behind them out of the pod the game began in, 1.8 s, from where that stands.)
        for (int t = 0; t < 300 && _game.Camera.GlobalPosition.DistanceTo(_bike.Position) > 9f; t++) yield return 0;
        if (_shots != null)
        {
            foreach (int x in Harness.Noon(Z)) yield return x;
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in _drive.Wait(30)) yield return x;
        }
        GD.Print($"  (set-up: on a hover bike at {_bike.Position}, {Before:F0} m short of the edge, {(wet ? "over water" : "on dry ground")}; the map {Width:F0} by {Height:F0} m)");
        _watch = new Watch(this, way);
    }

    /// <summary>
    /// What a ride does, looked at each tick after everything has stepped (this scene's priority is after the world's wrap): the times
    /// it went round the map and what changed over the tick it did, how far its rider was from it, and the ground under it.
    /// </summary>
    sealed class Watch
    {
        readonly BikeEdgeTest _t;
        public readonly Vector3 Way;
        readonly int _wraps, _unlive;
        Vector3 _at, _focus, _wild;
        float _above, _speed, _yaw, _slowing;

        /// <summary>Times the bike, the world's focus (what the drawn ground, the blood, the light and the shots go round by) and the wildlife's patch jumped a map, and other things that went round.</summary>
        public int Rounds, Refocused, Wild, Others;
        /// <summary>Over the tick it went round: the change of height over the ground, m, of speed, m/s, past what it lost the tick before (a coasting bike is braking), and of heading, degrees.</summary>
        public float Rise, Slowed, Turned;
        /// <summary>The farthest its rider's body was from it, m; the farthest it, its rider's figure and the camera were drawn from it, m, and how far past the edge it was then.</summary>
        public float Apart, Drawn, Figure, Eye, EyeAt;
        /// <summary>Ticks past the edge with nothing solid within 5 m under it.</summary>
        public int Bare;
        public bool GotOff;
        public float Above => _above;

        public Watch(BikeEdgeTest t, Vector3 way)
        {
            (_t, Way, _wraps, _unlive) = (t, way, t.Z.Wraps, t.Z.Streamer.EnteredUnlive);
            Keep();
            t.Z.BodyWrapped += Heard;
        }

        public void Done() => _t.Z.BodyWrapped -= Heard;

        /// <summary>Times something went round counted for the bike and its rider: all, less the others (a ship over the edge; the rider on their own feet).</summary>
        public int Counted => _t.Z.Wraps - _wraps - Others;
        public int Unlive => _t.Z.Streamer.EnteredUnlive - _unlive;

        void Heard(Body body, Vector3 by)
        {
            if (body != _t._game.Survivor.Body || _t._game.Survivor.OnBike == null) Others++;
        }

        void Keep()
        {
            HoverBike b = _t._bike;
            (_at, _focus, _wild, _speed, _yaw) = (b.Position, _t.Z.Focus(), _t.Z.Wildlife.Origin, b.Speed, b.Yaw);
            _above = b.Position.Y - _t.Z.Bikes.SurfaceAt(b.Position.X, b.Position.Z, b.Position.Y + 1.5f, out _);
        }

        static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

        public void Look()
        {
            HoverBike b = _t._bike;
            float half = MathF.Min(_t.Width, _t.Height) * 0.5f;
            var (at, focus, wild, above, speed, yaw) = (_at, _focus, _wild, _above, _speed, _yaw);
            Keep();
            bool round = Flat(_at - at) > half;
            if (round)
            {
                Rounds++;
                Rise = MathF.Max(Rise, MathF.Abs(_above - above));
                Slowed = MathF.Max(Slowed, MathF.Abs(_speed - speed - _slowing));
                Turned = MathF.Max(Turned, Mathf.RadToDeg(MathF.Abs(Mathf.Wrap(_yaw - yaw, -MathF.PI, MathF.PI))));
            }
            _slowing = _speed - speed;
            if (Flat(_focus - focus) > half) Refocused++;
            if (Flat(_wild - wild) > half) Wild++;
            GotOff |= _t._game.Survivor.OnBike != b;
            Vector3 rider = _t._game.Survivor.WorldFeet;
            if (!GotOff) Apart = MathF.Max(Apart, Flat(rider - _at));
            float past = _t.Past(Way, _at);
            // (On the tick it goes round, the ground's collision is still on the side it left: it follows before anything moves again, EnteredUnlive.)
            if (past > 0f && !round && !b.OnWater && !_t.Z.Query.Ray(_at + Vector3.Up * 0.3f, _at + Vector3.Down * 5f, Mask.Solid, out _)) Bare++;
            if (_t._trace && past is > -20f and < 100f)
                GD.Print($"  TRACE {past,6:F1} m past: bike ({_at.X:F1}, {_at.Y:F2}, {_at.Z:F1}) {_speed:F1} m/s {_above:F2} m up; rider ({rider.X:F1}, {rider.Y:F2}, {rider.Z:F1}); Wraps {_t.Z.Wraps - _wraps}; gone round: bike {Rounds}, focus and drawn ground {Refocused}, wildlife {Wild}");
        }
    }

    Watch _watch;

    /// <summary>Each drawn frame of a ride: the bike, its rider's figure and the camera as they are drawn, against where the bike is.</summary>
    public override void _Process(double delta)
    {
        if (_watch is not Watch w || _bike == null || _game?.Survivor?.OnBike != _bike || _game.Figure == null) return;
        Vector3 drawn = _bike.Node.GetGlobalTransformInterpolated().Origin;
        w.Drawn = MathF.Max(w.Drawn, drawn.DistanceTo(_bike.Position));
        w.Figure = MathF.Max(w.Figure, _game.Figure.GlobalPosition.DistanceTo(drawn));
        float eye = _game.Camera.GlobalPosition.DistanceTo(drawn);
        if (eye > w.Eye) (w.Eye, w.EyeAt) = (eye, Past(w.Way, _bike.Position));
    }

    /// <summary>What every crossing is held to: round to the other side once, counted once, at the same height, speed and heading.</summary>
    void WentRound(string what, Watch w)
    {
        Vector3 p = _bike.Position;
        bool on = p.X >= -8f && p.X < Width + 8f && p.Z >= -8f && p.Z < Height + 8f;
        Check(w.Rounds == 1 && w.Counted == 1 && on,
            $"{what} edge of the map comes round to the other side, once (round {w.Rounds} times, counted {w.Counted}; it ends at {p}, {(on ? "on" : "OFF")} the {Width:F0} by {Height:F0} m map, {Past(w.Way, p):F0} m past the edge)");
        Check(w.Rounds == 1 && w.Rise < 0.2f && w.Slowed < 1f && w.Turned < 1f,
            $"{what} edge of the map goes round as it was going: {w.Rise:F2} m off its height over the ground, {w.Slowed:F1} m/s off its speed, {w.Turned:F1}° off its heading over that tick (went round {w.Rounds} times)");
    }

    /// <summary>Ridden over by the keys at full throttle, steered to the right and back once past the edge.</summary>
    IEnumerable<int> Ridden(string edge, Vector3 way)
    {
        Watch w = _watch;
        float was = 0f, steered = 0f, fastest = 0f;
        int turning = 0, after = 0;
        bool shot = false;
        _game.Controls.Hold(Key.W);
        for (int t = 0; t < 900 && Past(way, _bike.Position) < After && _stopped == null; t++)
        {
            float past = Past(way, _bike.Position);
            if (past > 25f && turning <= 24)
            {
                if (turning == 0) was = _bike.Yaw;
                if (turning == 12) steered = Mathf.RadToDeg(MathF.Abs(Mathf.Wrap(_bike.Yaw - was, -MathF.PI, MathF.PI)));
                _game.Controls.Hold(Key.D, turning < 12);
                _game.Controls.Hold(Key.A, turning is >= 12 and < 24);
                turning++;
            }
            yield return 0;
            w.Look();
            if (!shot && past > -15f) { shot = true; Snap($"{edge}-before"); }
            if (past > 0f && after++ == 180) Snap($"{edge}-3s-after");
            fastest = MathF.Max(fastest, _bike.Speed);
            if (fastest > 15f && _bike.Speed < fastest * 0.5f) _stopped = $"stopped {past:F0} m past the edge at {_bike.Position}";
        }
        w.Done();
        _trace = false;
        if (_stopped == null && Past(way, _bike.Position) < After) _stopped = $"never got there, {Past(way, _bike.Position):F0} m past the edge at {_bike.Position}";
        if (_stopped != null) yield break;
        string what = $"a hover bike ridden over the {edge}";
        GD.Print($"  ({what} edge at {fastest:F0} m/s: focus and drawn ground round {w.Refocused} times, wildlife {w.Wild}, {w.Others} others gone round)");
        WentRound(what, w);
        Check(w.Rounds == 1 && !w.GotOff && w.Apart < 0.1f && steered > 10f,
            $"{what} edge takes its rider with it, still seated and steering (at most {w.Apart:F2} m from it, {(w.GotOff ? "OFF it" : "on it")} throughout; it turns {steered:F0}° in a fifth of a second to the keys, round the other side)");
        Check(w.Rounds == 1 && w.Bare == 0 && w.Unlive == 0,
            $"{what} edge has solid ground under it all the way ({w.Bare} ticks with none, {w.Unlive} let on to a column not yet live; went round {w.Rounds} times)");
        Check(w.Rounds == 1 && w.Refocused == 1 && w.Drawn < 1.5f && w.Figure < 3f && w.Eye < 9f,
            $"{what} edge is drawn where it is, and the ground, its rider and the view go round with it (drawn at most {w.Drawn:F2} m from it, its rider's figure {w.Figure:F2} m, the camera {w.Eye:F1} m at {w.EyeAt:F0} m past the edge; the drawn ground went round {w.Refocused} times)");
    }

    /// <summary>Its rider off it by F, 6 m past the edge at full boost: it runs on with nobody on it and stops past where a thing goes round, and they walk on after it.</summary>
    IEnumerable<int> Coasting(string edge, Vector3 way)
    {
        Watch w = _watch;
        _game.Controls.Hold(Key.W);
        _game.Controls.Hold(Key.Shift);
        for (int t = 0; t < 600 && Past(way, _bike.Position) < 6f; t++)
        {
            yield return 0;
            w.Look();
        }
        float speed = _bike.Speed;
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.Tap(Key.F)) { yield return x; w.Look(); }
        for (int t = 0; t < 120; t++)
        {
            yield return 0;
            w.Look();
        }
        w.Done();
        float came = Past(way, _bike.Position), feet = Past(way, _game.Survivor.WorldFeet);
        if (came < 8.5f || came > After || _game.Survivor.OnBike != null) { _stopped = $"left at {speed:F0} m/s it stopped {came:F1} m past the edge"; yield break; }
        string what = $"a hover bike coasting, nobody on it, over the {edge}";
        WentRound(what, w);
        Check(w.Rounds == 1 && MathF.Abs(w.Above - HoverBike.Hover) < 0.05f && _bike.Speed < 0.1f,
            $"{what} edge comes to rest at its ride height there ({w.Above:F2} m over the ground, {_bike.Speed:F2} m/s; left at {speed:F0} m/s, it stopped {came:F1} m past the edge, went round {w.Rounds} times)");

        // Its rider after it on foot, over where they go round themselves, and on again.
        bool shot = false;
        for (int t = 0; t < 420 && !(Past(way, _game.Survivor.WorldFeet) > 8.5f && _game.Survivor.WorldEye().DistanceTo(_bike.Seat) < 2.5f); t++)
        {
            _drive.Face(_game.Survivor.WorldFeet + way * 6f + Vector3.Up * 1.6f);
            _game.Controls.Hold(Key.W);
            yield return 0;
            if (!shot && Past(way, _game.Survivor.WorldFeet) > 8.5f) { shot = true; Snap($"{edge}-left-coasting"); }
        }
        _game.Controls.ReleaseAll();
        float off = _game.Survivor.WorldEye().DistanceTo(_bike.Seat);
        foreach (int x in _drive.LookAt(_bike.Seat, 4)) yield return x;
        foreach (int x in _drive.Tap(Key.F)) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        Check(_game.Survivor.OnBike == _bike,
            $"{what} edge is there for its rider: from {feet:F1} m past it they walk on after it, go round themselves and get on again (its seat {off:F1} m off as they press F)");
    }
}
