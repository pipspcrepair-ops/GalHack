using System;
using System.Collections.Generic;
using GalHack.Physics;
using GalHack.Physics.Engine;
using Godot;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// Flies and floats through the game's own controls, the way hands on a mouse and keys would: the
/// mouse moves the cockpit's stick (it recentres by itself, as in ship-handling), WASD and
/// Space/Ctrl thrust, Q/E roll; on foot in zero-g the suit's thrusters push along the look. No
/// teleports: every routine only presses keys and moves the mouse, one physics tick per step.
/// </summary>
public sealed class Pilot
{
    readonly Game.Game _game;
    readonly Driver _drive;
    int _tick;
    Vector2 _stick; // the game's own stick, mirrored: it eases toward the mouse and recentres (Game.Fly)

    public Pilot(Game.Game game, Driver drive)
    {
        _game = game;
        _drive = drive;
    }

    Controls C => _game.Controls;

    /// <summary>The share of its full turn rate the stick asks for with this many degrees left: what its gyros can still stop in time, as an autopilot does.</summary>
    static float Ask(Vessel v, float off) => v.Stats is { } s ? Mathf.RadToDeg(s.Toward(Mathf.DegToRad(off), 1f / 0.45f)) / MathF.Max(1f, s.TurnRate) : off / 27f;

    /// <summary>Moves the mouse so the stick sits at a place next tick (x yaws right, y pitches down).</summary>
    public void Stick(Vector2 wanted)
    {
        wanted = wanted.Clamp(new Vector2(-1, -1), new Vector2(1, 1));
        C.Look = (wanted - _stick * 0.85f) / 0.012f;
        _stick = (_stick * 0.85f + C.Look * 0.012f).Clamp(new Vector2(-1, -1), new Vector2(1, 1));
    }

    /// <summary>A new seat: the stick starts centred.</summary>
    public void Seated() => _stick = Vector2.Zero;

    /// <summary>
    /// SETUP SHORTCUT (printed): the Skiff's parts handed over and the tech tree opened; then its
    /// blueprint set down on flat ground near the start and built block by block, by hand, and fuel
    /// put in its storage. Null if the projector set nothing down. The trees round the pad are left as they stand: what the projector
    /// does about them is the game's. <paramref name="pads"/>: the pads to try, in turn, where the ground isn't any flat spot's.
    /// </summary>
    public IEnumerable<int> BuildSkiff(Action<Vessel> built, IReadOnlyList<Vector3> pads = null)
    {
        if (_game.Pack["sleeper-tool"] == 0)
            foreach (int x in new Playthrough(_game).MakeTool()) yield return x; // you wake empty-handed: the tool is made first
        foreach (var (item, n) in _game.Builder.TotalCost(_game.StarterPlan)) _game.Pack.Add(item, n);
        _game.Progress.AllOpen = true;
        GD.Print("  (setup: handed over the Skiff's parts and opened the tech tree)");
        _game.Builder.Project(); // the projector, started as the BLUEPRINTS tab's PLACE does
        Vector3 pad = default;
        Vessel skiff = null;
        // A walk the ground blocks (a wall, a gully) leaves you too far off, so a few pads farther out are tried.
        for (int attempt = 0; attempt < (pads?.Count ?? 3) && skiff == null; attempt++)
        {
            pad = pads?[attempt] ?? new Playthrough(_game).FlatSpot(_game.Start, 18f + attempt * 14f, span: 10f); // room for you to stand off it and see it
            Vector3 stand = pad + (pad - _game.Start).Normalized() * 7f;
            foreach (int x in _drive.WalkTo(new Vector3(stand.X, 0, stand.Z), 1.5f)) yield return x;
            float off = new Vector2(stand.X - _game.Survivor.WorldFeet.X, stand.Z - _game.Survivor.WorldFeet.Z).Length();
            if (off > 6f) // (up a cliff or over the water: the craft is what is wanted here, not the way to its pad)
            {
                GD.Print($"  (setup: the walk to the Skiff's pad stopped {off:F0} m short of it: stood beside it instead)");
                _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(stand.X, stand.Z) + Vector3.Up * 0.3f).ToNumerics());
                foreach (int x in _drive.UntilSettled(30)) yield return x;
            }
            foreach (int x in _drive.LookAt(pad, 6)) yield return x;
            // The ground's collision may still be coming in where you look: the ghost shows once it can go down.
            for (int i = 0; i < 300 && !_game.Builder.PlanShown; i++)
                foreach (int x in _drive.LookAt(pad, 1)) yield return x;
            foreach (int x in _drive.Click()) yield return x;
            skiff = _game.Builder.Underway;
            if (skiff == null) GD.Print($"  (the blueprint set nothing down at {pad}, feet {_game.Survivor.WorldFeet}: {_game.Builder.Verdict})");
        }
        if (skiff == null)
        {
            GD.Print($"  (the projector: {_game.Builder.Verdict}; shown {_game.Builder.PlanShown}, plan {_game.Builder.Plan != null}; pad {pad}, slot {_game.Pack.Selected}, in hand {_game.Pack.InHand})");
            built(null);
            yield break;
        }
        // Set down, it builds from anywhere: you step back clear of all of it (it went down facing the way you looked, its tail
        // toward you, and a block you stand in the way of won't go on).
        var (lo, hi) = _game.StarterPlan.Bounds();
        float clear = 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * _game.StarterPlan.Grid.CellSize + 3f;
        Vector3 middle = skiff.Body.InParentPosition.ToGodot(), away = (_game.Survivor.WorldFeet - middle) with { Y = 0f };
        foreach (int x in _drive.WalkTo((middle + away.Normalized() * clear) with { Y = 0f }, 1f, 20f, dig: false)) yield return x; // digging would put the projector away
        if (_game.Pack.Selected != 3) foreach (int x in _drive.Tap(Key.Key4)) yield return x;
        int stalls = 0;
        while (_game.Builder.Underway == skiff && stalls < 240)
        {
            int before = skiff.Structure.Count;
            _drive.Face(skiff.Body.InParentPosition.ToGodot());
            C.Primary = true;
            yield return 0;
            stalls = skiff.Structure.Count > before ? 0 : stalls + 1;
        }
        C.Primary = false;
        foreach (int x in _drive.Wait(5)) yield return x;
        Playthrough.Fuel(skiff);
        built(skiff);
    }

    /// <summary>Walks up to a vessel's seat and takes it (F).</summary>
    public IEnumerable<int> Board(Vessel v)
    {
        foreach (int x in _drive.Board(v)) yield return x;
        Seated();
    }

    /// <summary>Points the nose along a world direction, rolling the top toward <paramref name="up"/> if given. Returns the angle still off, degrees.</summary>
    public float Aim(Vessel v, Vector3 direction, Vector3? up = null)
    {
        _tick++;
        N.Quaternion q = v.Body.WorldRotation;
        Vector3 d = MathX.Unrotate(q, direction.Normalized().ToNumerics()).ToGodot();
        float yaw = Mathf.RadToDeg(MathF.Atan2(d.X, -d.Z));
        float pitch = Mathf.RadToDeg(MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()));
        Stick(new Vector2(Ask(v, yaw), -Ask(v, pitch)));
        float roll = 0f;
        if (up is Vector3 u)
        {
            Vector3 lu = MathX.Unrotate(q, u.Normalized().ToNumerics()).ToGodot();
            roll = Mathf.RadToDeg(MathF.Atan2(-lu.X, lu.Y)); // positive: the wanted up is to the left, roll left (Q)
            // Roll is on keys (full rate or none): pulsed when nearly there, so it settles instead of rocking.
            bool on = MathF.Abs(roll) > 1.5f && (MathF.Abs(roll) > 25f || _tick % 3 == 0);
            C.Hold(Key.Q, on && roll > 0f);
            C.Hold(Key.E, on && roll < 0f);
        }
        float off = Mathf.RadToDeg(MathF.Acos(Math.Clamp(-d.Z, -1f, 1f)));
        return MathF.Max(off, MathF.Abs(roll));
    }

    /// <summary>
    /// Flies to within <paramref name="within"/> of a point and stops there: nose on it, full
    /// thrust while far, let go in time for the assist to brake. Returns when stopped there or
    /// after the time limit.
    /// </summary>
    /// <param name="through">A waypoint: fly on through it at speed rather than stopping there.</param>
    public IEnumerable<int> FlyTo(Vessel v, Func<Vector3> target, float within, float seconds = 120f, bool through = false)
    {
        int ticks = (int)(seconds * 60);
        float brake = MathF.Max(8f, v.Stats?.Accel(Direction.Back) ?? 8f);
        for (int i = 0; i < ticks; i++)
        {
            Vector3 p = v.Body.WorldPosition.ToGodot(), to = target() - p;
            float d = to.Length(), speed = v.Body.InParentVelocity.Length();
            float closing = v.Body.WorldVelocity.ToGodot().Dot(to.Normalized());
            if (d < within && (through || speed < 0.6f)) break;
            float off = Aim(v, to);
            float stopping = through ? 0f : closing * closing / (2f * brake) + within * 0.5f + 4f;
            bool thrust = off < 12f && d > stopping;
            C.Hold(Key.W, thrust);
            yield return 0;
        }
        C.ReleaseAll();
        Stick(Vector2.Zero);
        yield return 0;
    }

    /// <summary>Turns to an attitude (the nose along <paramref name="forward"/>, the top toward <paramref name="up"/>), holding position.</summary>
    public IEnumerable<int> TurnTo(Vessel v, Vector3 forward, Vector3 up, float within = 1.5f, float seconds = 30f)
    {
        int ticks = (int)(seconds * 60), steady = 0;
        for (int i = 0; i < ticks && steady < 20; i++)
        {
            float off = Aim(v, forward, up);
            steady = off < within && v.Body.InParentAngularVelocity.Length() < 0.02f ? steady + 1 : 0;
            yield return 0;
        }
        C.ReleaseAll();
        Stick(Vector2.Zero);
        yield return 0;
    }

    /// <summary>Down on the gear, as a pilot would: the height under it sets the sink rate, flown across to a point first if given. Returns once it has settled or after the time limit (the crossing's time on top).</summary>
    public IEnumerable<int> Land(Vessel v, Vector3? over = null, float seconds = 150f)
    {
        float Off() => over is Vector3 p ? ((p - v.Body.WorldPosition.ToGodot()) with { Y = 0f }).Length() : 0f;
        seconds += Off() / 25f;
        for (int i = 0; i < seconds * 60 && v.Controller is { Frozen: false }; i++) // no controller: wrecked
        {
            float agl = v.AboveGround, vy = v.Body.InParentVelocity.Y;
            float wanted = agl > 260f ? -50f : agl > 70f ? -16f : agl > 25f ? -6f : agl > 6f ? -2.5f : -1f;
            if (Off() > 60f && agl < 300f) wanted = agl > 150f ? 0f : 10f; // (high over the ground between till it is over the spot: sinking all the way, it came down short)
            // Hands off once it stands on its gear or lies on its hull (or rests just over the ground), and it settles: how high its middle
            // stands then goes by the gear and the ground under it, so a height alone can leave a pilot nudging it down for ever.
            bool onGear = v.Controller.Gear?.Attached == true || v.Body.OnFloor || agl < 3f && MathF.Abs(vy) < 0.4f;
            C.Hold(Key.Ctrl, !onGear && vy > wanted + 0.5f);
            C.Hold(Key.Space, !onGear && vy < wanted - 0.5f);
            if (over is Vector3 p) Creep(v, p, agl > 3f && !onGear);
            yield return 0;
        }
        C.ReleaseAll();
    }

    /// <summary>Sideslips toward a point, on the thrusters, keeping the heading: briskly from far off, gently near it.</summary>
    public void Creep(Vessel v, Vector3 over, bool on)
    {
        Vector3 to = MathX.Unrotate(v.Body.WorldRotation, (over - v.Body.WorldPosition.ToGodot()).ToNumerics()).ToGodot();
        Vector3 speed = MathX.Unrotate(v.Body.InParentRotation, v.Body.InParentVelocity).ToGodot();
        static float Pace(float off) => MathF.Min(off * 0.3f, Math.Clamp(off * 0.1f, 8f, 40f));
        C.Hold(Key.W, on && to.Z < -1.5f && speed.Z > -Pace(-to.Z));
        C.Hold(Key.S, on && to.Z > 1.5f && speed.Z < Pace(to.Z));
        C.Hold(Key.D, on && to.X > 1.5f && speed.X < Pace(to.X));
        C.Hold(Key.A, on && to.X < -1.5f && speed.X > -Pace(-to.X));
    }

    // ---- Floating ------------------------------------------------------------------------------

    /// <summary>
    /// On the suit's thrusters in zero-g: looks at a point and pushes toward it (W), coasting, then
    /// pushes back (S) to stop within reach. Returns when stopped near it or after the time limit.
    /// </summary>
    public IEnumerable<int> FloatTo(Func<Vector3> target, float within, float seconds = 60f)
    {
        int ticks = (int)(seconds * 60);
        var s = _game.Survivor;
        for (int i = 0; i < ticks; i++)
        {
            Vector3 eye = s.WorldEye(), to = target() - eye;
            float d = to.Length();
            Vector3 v = s.Body.WorldVelocity.ToGodot();
            float closing = v.Dot(to.Normalized());
            _drive.Face(target());
            bool there = d < within;
            if (there && v.Length() < 0.25f) break;
            // 7 m/s² of thruster: stop in v²/14 metres.
            bool push = !there && d > closing * closing / 14f + within * 0.6f;
            bool back = (there && closing > 0.05f) || (!push && closing > 0.4f);
            C.Hold(Key.W, push);
            C.Hold(Key.S, back && !push);
            yield return 0;
        }
        C.ReleaseAll();
        if (s.WorldEye().DistanceTo(target()) is var off && off > within)
        {
            CharacterBody3D body = s.Binding.Character;
            var met = new HashSet<string>();
            for (int i = 0; i < body.GetSlideCollisionCount(); i++) met.Add($"{Named(body.GetSlideCollision(i).GetCollider())} (its face {body.GetSlideCollision(i).GetNormal():F1})");
            GD.Print($"  (floated short: {off:F1} m off after {seconds:F0} s, {(target() - s.WorldEye()).Normalized():F1} on, held by {(met.Count == 0 ? "nothing it touches" : string.Join(", ", met))}{InWay(target())})");
        }
        yield return 0;
    }

    /// <summary>
    /// <see cref="FloatTo"/>, round any hull in the way: a straight line to a wreck's door or back to your seat can go through either of the two, and
    /// a floating body only presses against it. Says what stood in the line.
    /// </summary>
    public IEnumerable<int> FloatRound(Func<Vector3> target, float within, float seconds = 60f)
    {
        foreach (int x in Stop()) yield return x; // (a jump off a deck is still going: steered from there, it swings back into the hull it left)
        Vector3 to = target();
        foreach (Vector3 by in WayRound(to, within)) foreach (int x in FloatTo(() => by + target() - to, 0.7f, 20f)) yield return x;
        foreach (int x in FloatTo(target, within, seconds)) yield return x;
    }

    /// <summary>The places to pass on the way to <paramref name="to"/>, a body's room about each and between them: none if the straight line has it. Found over a grid of metres.</summary>
    List<Vector3> WayRound(Vector3 to, float within)
    {
        const float Room = 1.2f, Beside = 3f; // m about the body's middle, whichever way up it turns; within so far of the deck it left or the seat it comes to, just the body as it is
        const int Most = 60000;
        var s = _game.Survivor;
        PhysicsDirectSpaceState3D space = s.Zone.GetWorld3D().DirectSpaceState;
        CharacterBody3D body = s.Binding.Character;
        Vector3 from = s.WorldEye(), low = from.Min(to) - Vector3.One * 24f, high = from.Max(to) + Vector3.One * 24f;
        // (Where the eyes are to be: the body hangs under them, and it is the legs that catch.)
        Vector3 middle = s.WorldFeet + s.WorldUp() * (Player.Survivor.Height / 2f) - from;
        var up = new Basis(new Quaternion(Vector3.Up, s.WorldUp()));
        using var ball = new SphereShape3D { Radius = Room };
        using var self = new CapsuleShape3D { Radius = Player.Survivor.Radius + 0.05f, Height = Player.Survivor.Height + 0.1f };
        using var ask = new PhysicsShapeQueryParameters3D { CollisionMask = GalHack.Physics.Layers.PlayerMask, Exclude = new() { body.GetRid() } };
        bool Free(Vector3 at)
        {
            ask.Shape = at.DistanceTo(from) < Beside || at.DistanceTo(to) < Beside ? self : ball;
            ask.Transform = new Transform3D(up, at + middle);
            return space.IntersectShape(ask, 1).Count == 0;
        }
        bool Clear(Vector3 a, Vector3 b)
        {
            int steps = Math.Max(1, (int)MathF.Ceiling(a.DistanceTo(b) / 0.5f));
            for (int i = 1; i <= steps; i++) if (a.Lerp(b, i / (float)steps) is var p && p.DistanceTo(to) > within && !Free(p)) return false;
            return true;
        }
        if (Clear(from, to)) return new();
        string what = "a hull";
        for (float d = 0.5f; d < from.DistanceTo(to); d += 0.5f)
            if (!Free(from.MoveToward(to, d)) && space.IntersectShape(ask, 1) is { Count: > 0 } met)
            {
                what = $"{Named(met[0]["collider"].AsGodotObject())}, {d:F1} m on";
                break;
            }

        Vector3 At(Vector3I c) => from + (Vector3)c;
        var left = new PriorityQueue<Vector3I, float>();
        var cost = new Dictionary<Vector3I, float> { [Vector3I.Zero] = 0f };
        var by = new Dictionary<Vector3I, Vector3I>();
        var free = new Dictionary<Vector3I, bool>();
        var done = new HashSet<Vector3I>();
        left.Enqueue(Vector3I.Zero, from.DistanceTo(to));
        Vector3I end = Vector3I.Zero;
        while (left.TryDequeue(out Vector3I c, out _) && done.Count < Most)
        {
            if (!done.Add(c)) continue;
            if (At(c).DistanceTo(to) < At(end).DistanceTo(to)) end = c;
            if (At(c).DistanceTo(to) < MathF.Max(within, 1f)) break;
            for (int k = 0; k < 27; k++)
            {
                var n = c + new Vector3I(k % 3 - 1, k / 3 % 3 - 1, k / 9 - 1);
                if (done.Contains(n) || At(n) is var p && (p.X < low.X || p.Y < low.Y || p.Z < low.Z || p.X > high.X || p.Y > high.Y || p.Z > high.Z)) continue;
                if (!free.TryGetValue(n, out bool open)) free[n] = open = Free(At(n));
                if (!open) continue;
                float so = cost[c] + ((Vector3)(n - c)).Length();
                if (cost.TryGetValue(n, out float had) && had <= so) continue;
                (cost[n], by[n]) = (so, c);
                left.Enqueue(n, so + At(n).DistanceTo(to));
            }
        }
        var way = new List<Vector3>();
        for (Vector3I c = end; c != Vector3I.Zero; c = by[c]) way.Add(At(c));
        way.Reverse();
        // Straight from each to the furthest one with room all along.
        var kept = new List<Vector3>();
        Vector3 here = from;
        for (int i = 0; i < way.Count; i++)
        {
            int far = i;
            for (int j = way.Count - 1; j > i; j--) if (Clear(here, way[j])) { far = j; break; }
            kept.Add(here = way[far]);
            i = far;
        }
        GD.Print($"  (floating round {what}: by {kept.Count} places, {(way.Count == 0 ? 0f : cost[end]):F0} m for {from.DistanceTo(to):F0}, the last {(kept.Count == 0 ? from : kept[^1]).DistanceTo(to):F1} m from it; {done.Count} looked at)");
        return kept;
    }

    /// <summary>Aboard a hull, for a report: the cells the eyes and the feet are at in it, and the first block each meets on the way.</summary>
    string InWay(Vector3 to)
    {
        var s = _game.Survivor;
        if (s.Body.Frame == null || s.Aboard is not { } v) return "";
        Vector3 way = (to - s.WorldEye()).Normalized();
        string Ahead(Vector3 from)
        {
            for (float d = 0f; d < 3f; d += 0.25f)
            {
                var cell = PhysicsSandbox.Bridges.StructureBridge.CellAt(v.Structure, v.Body.InParentToLocal((from + way * d).ToNumerics()));
                if (v.Structure.TryGet(cell, out GalHack.Structures.Block b)) return $"{v.Structure.TypeOf(b).Id}{(b.Open ? " (open)" : "")} at {cell}, {d:F2} m on";
            }
            return "nothing in 3 m";
        }
        return $"; its eyes at {v.Body.InParentToLocal(s.WorldEye().ToNumerics()):F2} meet {Ahead(s.WorldEye())}, its feet at {v.Body.InParentToLocal(s.WorldFeet.ToNumerics()):F2} {Ahead(s.WorldFeet)}";
    }

    /// <summary>What a body is, for a report: the craft it is the hull of, else where it stands in the tree.</summary>
    string Named(GodotObject o) => o is not Node n ? "something freed"
        : _game.Survivor.Zone.Vessels.Find(v => v.Node == n || v.Node.IsAncestorOf(n)) is { } v ? v.Name : n.GetPath().ToString();

    /// <summary>Stops drifting (pushing against the way you move until still).</summary>
    public IEnumerable<int> Stop(float seconds = 6f)
    {
        var s = _game.Survivor;
        for (int i = 0; i < seconds * 60; i++)
        {
            Vector3 v = s.Body.WorldVelocity.ToGodot();
            if (v.Length() < 0.1f) break;
            _drive.Face(s.WorldEye() + v.Normalized() * 5f);
            C.Hold(Key.S);
            yield return 0;
        }
        C.ReleaseAll();
        yield return 0;
    }
}
