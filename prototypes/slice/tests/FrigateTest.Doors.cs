using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The frigate's doors, walked and told, with nothing claimed: all three parts only print what happens (GD.Print, no Check).
/// --part=doors: through every door aboard and back, on the keys a player has, the ship as set down.
/// --part=airlock: in orbit with the power off, out by the boarding hall's airlock three ways (straight through, with a stop in its middle until the
/// door behind is shut, with a stop just inside the first door), and then with the outer door shot away; the air of the hall, the airlock and the
/// multipurpose room before and after each. Without power there is no weight aboard: they float, on the suit's jets. --case=flat: W held all the way, on
/// the slow jets and on the fast.
/// --part=walk: through the joined air plant and main hold, in by each of its three doors, to both life support units and both containers, E at each, and in at the hatch. --case=rooms: round the ready room's table and through the four cabins.
/// </summary>
public partial class FrigateTest
{
    /// <summary>A door's lane: the cells one stands in before it, in it and beyond it, down its middle or as near it as is clear.</summary>
    (Int3 From, Int3 In, Int3 To)? Lane(Int3 anchor)
    {
        Structure s = _v.Structure;
        var all = s.Cells().Select(c => c.pos).Where(c => s.TryGetBlock(c, out Int3 of, out _) && of == anchor).ToList();
        if (all.Count == 0) return null;
        int low = all.Min(c => c.Y);
        var foot = all.Where(c => c.Y == low).ToList();
        bool alongX = foot.Select(c => c.X).Distinct().Count() > 1 || foot.Count == 1 && !Stand(foot[0] + new Int3(1, 0, 0)) && !Stand(foot[0] + new Int3(-1, 0, 0));
        Int3 n = alongX ? new Int3(0, 0, 1) : new Int3(1, 0, 0);
        float mid = foot.Average(c => alongX ? c.X : (float)c.Z);
        foreach (int far in new[] { 2, 1 })
            foreach (Int3 c in foot.OrderBy(c => MathF.Abs((alongX ? c.X : c.Z) - mid)))
            {
                Int3 a = c, b = c;
                for (int i = 0; i < far; i++) { a -= n; b += n; }
                if (Stand(c - n) && Stand(c + n) && Stand(a) && Stand(b)) return (a, c, b);
            }
        return null;

        bool Clear(Int3 c) => !s.TryGetBlock(c, out _, out Block b) || !s.IsSolid(b) || s.TypeOf(b).IsGravLift; // (a lamp, a ladder and a lift's shaft are walked through)
        bool Stand(Int3 c) => Clear(c) && Clear(c + new Int3(0, 1, 0)) && !Clear(c - new Int3(0, 1, 0));
    }

    IEnumerable<int> Doors()
    {
        _game.Mode = GameMode.Survival;
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        Structure s = _v.Structure;
        var doors = s.Devices().Where(d => s.TypeOf(d.block).IsDoor).Select(d => (d.pos, s.TypeOf(d.block).Id)).OrderBy(d => d.pos.Y).ThenBy(d => d.pos.Z).ThenBy(d => d.pos.X).ToList();
        int walked = 0;
        var not = new List<string>();
        foreach (var (at, id) in doors)
        {
            if (Lane(at) is not (var from, _, var to)) { not.Add($"{id} {at}: no straight lane two metres high on both sides"); continue; }
            _v.PowerOn = !new[] { from, to, new Int3((from.X + to.X) / 2, from.Y, (from.Z + to.Z) / 2) }.Any(c => s.TryGetBlock(c, out _, out Block b) && s.TypeOf(b).IsGravLift); // (inside a running lift a sleeper floats: its doors are walked with the power out)
            var stops = new List<string>();
            _game.Survivor.PlaceAboard(_v, Feet(from));
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (int x in Step(to, "through", stops)) yield return x;
            foreach (int x in Step(from, "back", stops)) yield return x;
            GD.Print($"  DOOR {id} {at}: {from} to {to} and back: {(stops.Count == 0 ? "walked" : $"STOPPED {string.Join("; ", stops)}")}");
            if (stops.Count == 0) walked++; else not.Add($"{id} {at}: {stops[0]}");
        }
        _v.PowerOn = true;
        GD.Print($"  DOORS {walked} of {doors.Count} walked both ways{(not.Count > 0 ? $"; not: {string.Join("; ", not)}" : "")}");
    }

    /// <summary>
    /// The ready room, from the corridor round its table to every chair, the bench and the counter; then each cabin, from the passage to its shelf, desk, bed and
    /// locker. At each it says what E would do there, and presses it at what keeps things.
    /// </summary>
    IEnumerable<int> RoomWalk()
    {
        _game.Mode = GameMode.Survival;
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        var way = new List<(string To, Int3 At, Int3? Look, bool Press)>
        {
            ("in from the corridor", new(10, 13, -21), null, false), ("beside the bench", new(11, 13, -23), new(11, 13, -24), false), ("behind the first chair", new(12, 13, -24), new(12, 13, -23), false),
            ("between the first two", new(13, 13, -23), new(14, 13, -23), false), ("behind the second", new(14, 13, -24), new(14, 13, -23), false), ("the window's end", new(15, 13, -23), null, false),
            ("along the window", new(15, 13, -19), new(14, 13, -19), false), ("behind the third", new(14, 13, -18), new(14, 13, -19), false), ("between the last two", new(13, 13, -19), new(12, 13, -19), false),
            ("behind the fourth", new(12, 13, -18), new(12, 13, -19), false), ("before the counter", new(11, 13, -18), new(10, 13, -18), true), ("and its other half", new(11, 13, -19), new(10, 13, -19), true), ("past the table", new(10, 13, -21), null, false),
        };
        foreach (int x in Walk(new Int3(7, 13, -21), way, "the ready room")) yield return x;
        foreach (var (n, z) in new[] { (1, -7), (2, -12), (3, -17), (4, -23) })
        {
            way = [("in from the passage", new(24, 7, z + 2), new(24, 7, z + 3), true), ("beside the bed", new(25, 7, z + 2), new(26, 7, z + 2), false), ("before the shelf", new(25, 7, z + 1), new(25, 7, z), true),
                ("beside the desk's chair", new(25, 7, z + 1), new(24, 7, z + 1), false), ("back", new(25, 7, z + 2), new(25, 7, z + 3), true), ("out", new(24, 7, z + 2), null, false), ("the passage", new(22, 7, z + 2), null, false)];
            foreach (int x in Walk(new Int3(22, 7, z + 2), way, $"cabin {n}")) yield return x;
        }
    }

    /// <summary>The bay's stern wall: what stands beside its doors, opened from the floor, and the small door beside the lift walked through both ways.</summary>
    IEnumerable<int> BayWalk()
    {
        _game.Mode = GameMode.Survival;
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        var way = new List<(string To, Int3 At, Int3? Look, bool Press)>
        {
            ("before the chest", new(17, 2, -10), new(17, 2, -9), true), ("before the small door", new(15, 2, -10), null, false), ("into the boarding hall", new(15, 2, -6), null, false),
            ("out by the chest's side", new(16, 2, -10), new(17, 2, -9), true), ("in once more", new(16, 2, -6), null, false), ("and out", new(15, 2, -11), null, false),
        };
        foreach (int x in Walk(new Int3(17, 2, -12), way, "the bay's small door")) yield return x;
        way = [("the lower container", new(-11, 2, -9), new(-13, 2, -9), true), ("the upper container", new(-11, 2, -9), new(-13, 3, -9), true), ("before the board", new(-11, 2, -11), null, false)];
        foreach (int x in Walk(new Int3(-11, 2, -12), way, "the bay's containers")) yield return x;
    }

    IEnumerable<int> Walk(Int3 from, List<(string To, Int3 At, Int3? Look, bool Press)> way, string where)
    {
        var stops = new List<string>();
        _game.Survivor.PlaceAboard(_v, Feet(from));
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (var (to, at, look, press) in way)
        {
            foreach (int x in Step(at, to, stops)) yield return x;
            if (stops.Count > 0) break;
            if (look is not { } u) { GD.Print($"  WALK {where}, {to}: at {at}"); continue; }
            foreach (int x in _drive.LookAt(At(u.X, u.Y + 0.3f, u.Z), 20)) yield return x;
            string thing = _v.Structure.TryGetBlock(u, out _, out Block b) ? _v.Structure.TypeOf(b).Id : "nothing", prompt = _game.UsePrompt();
            if (press) foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
            GD.Print($"  WALK {where}, {to}: at {at}, looking at {thing} {u}: \"{prompt}\"{(press ? $"; opened {_game.Opened?.Title ?? "nothing"}" : "")}");
            if (press && _shots != null) _game.GetViewport().GetTexture().GetImage().SavePng($"{_shots}/{where.Replace(' ', '-')}-{to.Replace(' ', '-')}.png");
            if (_game.Opened != null) foreach (int x in _drive.Tap(Key.Escape)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        GD.Print($"  WALK {where}: {(stops.Count == 0 ? "whole" : $"STOPPED {string.Join("; ", stops)}")}");
    }

    /// <summary>The joined air plant and main hold: a straight walk from spot to spot, and E at what one stands before.</summary>
    IEnumerable<int> HoldWalk()
    {
        _game.Mode = GameMode.Survival;
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        var way = new (string To, Int3 At, Int3? Use)[]
        {
            ("in from the bay", new(-7, 2, -6), null), ("the starboard container", new(-7, 2, -5), new(-7, 3, -3)), ("the port container", new(-10, 2, -5), new(-10, 3, -3)),
            ("the small life support", new(-13, 2, -6), new(-13, 3, -4)), ("the big life support", new(-17, 2, -7), new(-17, 3, -5)), ("back", new(-15, 2, -6), null), ("the hatch", new(-15, 2, -4), null),
            ("in at the hatch", new(-15, 2, -1), null), ("out of it", new(-15, 2, -6), null), ("before the way to the reactor room", new(-3, 2, -6), null), ("into the reactor room", new(-3, 2, 3), null),
            ("back out of it", new(-3, 2, -6), null), ("into the lobby", new(1, 2, -6), null), ("in from the lobby", new(-7, 2, -6), null), ("out to the bay", new(-7, 2, -11), null),
        };
        var stops = new List<string>();
        _game.Survivor.PlaceAboard(_v, Feet(new Int3(-7, 2, -11)));
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (var (to, at, use) in way)
        {
            foreach (int x in Step(at, to, stops)) yield return x;
            if (stops.Count > 0) break;
            if (use is not { } u) { GD.Print($"  WALK {to}: at {at}"); continue; }
            foreach (int x in _drive.LookAt(At(u.X, u.Y, u.Z), 20)) yield return x;
            _game.Suit.Vitals.Oxygen *= 0.5f; // STAGING: half the suit's air breathed
            double had = _game.Suit.Vitals.Oxygen;
            string prompt = _game.UsePrompt();
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
            GD.Print($"  WALK {to}: at {at}, \"{prompt}\"; opened {_game.Opened?.Title ?? "nothing"}; the suit's air {had:F0} to {_game.Suit.Vitals.Oxygen:F0}");
            if (_game.Opened != null) foreach (int x in _drive.Tap(Key.Escape)) yield return x;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        GD.Print($"  WALK {(stops.Count == 0 ? "whole" : $"STOPPED {string.Join("; ", stops)}")}");
    }

    IEnumerable<int> AirlockWays()
    {
        foreach (int x in ToSpace(_v.Body.WorldPosition + System.Numerics.Vector3.UnitY * 500f, 0f)) yield return x;
        if (!_game.InOrbit) yield break;
        _v.Controller.Place(_v.Body, _v.Body.WorldPosition, 0f); // STAGING: her up the zone's, as the walk's steps are written
        foreach (int x in _drive.Wait(60)) yield return x;
        Structure s = _v.Structure;
        Int3 hall = new(17, 2, -5), first = new(21, 2, -5), middle = new(24, 2, -5), last = new(26, 2, -5), outAt = new(27, 2, -5), multi = new(23, 2, -9);
        Int3 Door(Int3 c) => s.TryGetBlock(c, out Int3 of, out _) ? of : throw new InvalidOperationException($"no door at {c}");
        Int3 inner = Door(new Int3(20, 2, -5)), outer = Door(outAt);
        string Of(string name, Int3 c)
        {
            Room r = _v.Rooms.At(c);
            return $"{name} {(_v.AirOf(r) is { } a ? $"{a.Oxygen:F1}% oxygen, sealed, {r.Cells.Count} m³" : "open to space")}";
        }
        Int3 wide = Door(new Int3(20, 2, -10)); // (the Utility's door to the bay: the hall has the Utility's air)
        string Air() => $"{Of("hall", hall)}; {Of("airlock", middle)}; {Of("multipurpose room", multi)}; doors: inner {(BlockDoors.IsOpen(_v, inner) ? "open" : "shut")}, outer {(s.TryGet(outer, out _) ? BlockDoors.IsOpen(_v, outer) ? "open" : "shut" : "gone")}, the Utility's to the bay {(BlockDoors.IsOpen(_v, wide) ? "open" : "shut")}";
        s.TryGet(outer, out Block leaf);
        N.Vector3 Here() => _v.Body.InParentToLocal((_game.Survivor.WorldFeet + Vector3.Up * 0.9f).ToNumerics());
        // Without power there is no weight aboard and a sleeper floats on the suit's jets, keeping their way when no key is held: W toward the spot, S to brake, as one plays it.
        IEnumerable<int> Float(Int3 to, string how, List<string> stops, float most = 1.6f)
        {
            if (stops.Count > 0) yield break;
            Vector3 aim = Eye(to, 0.9f), was = _v.ToWorld(Here()), face = Eye(to, Survivor.EyeHeight) + (Eye(outAt, 0f) - Eye(hall, 0f)); // (looks out along the way, past the spot)
            int still = 0;
            for (int i = 0; i < 60 * 25 && still < 20; i++)
            {
                Vector3 at = _v.ToWorld(Here()), go = (at - was) * 60f, along = (Eye(outAt, 0f) - Eye(hall, 0f)).Normalized();
                was = at;
                float left = (aim - at).Dot(along), want = Math.Clamp(left * 1.2f, -most, most), now = go.Dot(along);
                Vector3 off = (aim - at) - along * left;
                _drive.Face(face with { Y = _game.Survivor.WorldEye().Y } + off);
                _game.Controls.Hold(Key.W, want - now > 0.15f);
                _game.Controls.Hold(Key.S, want - now < -0.15f);
                still = MathF.Abs(left) < 0.25f && MathF.Abs(now) < 0.2f ? still + 1 : 0;
                if (i % 30 == 0) GD.Print($"      ({how}, {i / 60f:F1} s: at x {Here().X:F1}, y {Here().Y:F1}, z {Here().Z:F1}, {now:F1} m/s; inner {(BlockDoors.IsOpen(_v, inner) ? "open" : "shut")}, outer {(BlockDoors.IsOpen(_v, outer) ? "open" : "shut")})");
                yield return 0;
            }
            _game.Controls.Hold(Key.W, false);
            _game.Controls.Hold(Key.S, false);
            if (still < 20) stops.Add($"{how}, on the way to {to}: {Here():F2}");
        }
        foreach (string way in (Arg("case") == "flat" ? new[] { "flat out", "flat out on the fast jets" } : new[] { "straight through both doors", "with a stop in the middle until the door behind is shut", "with a stop just inside the first door", "the outer door shot away, the inner one shut" }))
        {
            _v.PowerOn = true;
            _v.Power.ChargeMJ = _v.Power.CapacityMJ;
            _game.Survivor.PlaceAboard(_v, Feet(hall));
            bool Full() => new[] { hall, middle, multi }.All(c => _v.AirOf(_v.Rooms.At(c)) is { Oxygen: > 20 });
            for (int i = 0; i < 60 * 240 && !Full(); i++) yield return 0;
            _v.PowerOn = false;
            foreach (int x in _drive.Wait(60)) yield return x;
            GD.Print($"  AIRLOCK, power off, {way}: before: {Air()}");
            var stops = new List<string>();
            if (way.StartsWith("flat"))
            {
                // W held from the hall till well outside, no key let go: whether the first door has met before the second parts.
                int both = 0, ticks = 0;
                float fastest = 0f, was = Here().X;
                for (; ticks < 60 * 20 && Here().X < 29f; ticks++)
                {
                    _drive.Face(Eye(new Int3(60, 2, -5), 0f) with { Y = _game.Survivor.WorldEye().Y });
                    _game.Controls.Hold(Key.W);
                    _game.Controls.Hold(Key.Shift, way.EndsWith("jets"));
                    yield return 0;
                    if (BlockDoors.IsOpen(_v, inner) && BlockDoors.IsOpen(_v, outer)) both++;
                    fastest = MathF.Max(fastest, (Here().X - was) * 60f);
                    was = Here().X;
                }
                _game.Controls.Hold(Key.W, false);
                _game.Controls.Hold(Key.Shift, false);
                GD.Print($"    out at x {Here().X:F1} after {ticks / 60f:F1} s, {fastest:F1} m/s at the most, both doors open together {both / 60f:F2} s: {Air()}");
                foreach (int x in _drive.Wait(60)) yield return x;
            }
            else if (way.StartsWith("the outer"))
            {
                s.Clear(outer); // STAGING: gone, as one shot out is
                _v.ApplyEdits();
                foreach (int x in _drive.Wait(120)) yield return x;
            }
            else
            {
                if (way.Contains("just inside"))
                {
                    foreach (int x in Float(first, "just inside the first door", stops)) yield return x;
                    foreach (int x in _drive.Wait(180)) yield return x;
                    GD.Print($"    stopped there 3 s: {Air()}");
                }
                if (way.Contains("in the middle"))
                {
                    foreach (int x in Float(middle, "to the middle", stops)) yield return x;
                    int waited = 0;
                    for (; waited < 600 && BlockDoors.IsOpen(_v, inner); waited++) yield return 0;
                    foreach (int x in _drive.Wait(20)) yield return x;
                    GD.Print($"    in the middle, the door behind {(BlockDoors.IsOpen(_v, inner) ? "still open" : "shut")} after {waited / 60f:F1} s: {Air()}");
                }
                foreach (int x in Float(last, "to the outer door", stops, way.StartsWith("straight") ? 4f : 1.6f)) yield return x;
                for (int i = 0; i < 240 && !BlockDoors.IsOpen(_v, outer); i++) yield return 0;
                foreach (int x in Float(outAt, "onto its sill", stops)) yield return x;
                foreach (int x in _drive.Wait(30)) yield return x;
            }
            GD.Print($"  AIRLOCK, power off, {way}: after: {Air()}{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
            if (way.StartsWith("the outer")) { s.Set(outer, leaf); _v.ApplyEdits(); }
        }
        _v.PowerOn = true;
    }
}
