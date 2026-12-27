using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Player;
using Slice.Vessels;
using GalHack.Physics;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The frigate's crawlways to its thrusters (owner, 23 Dec: "Should we have internal rat runs to thrusters in the ship so they can be repaired
/// internally, despite radiation?", "Yes, add the crawlways and hatches"): --part=crawl.
/// Each is walked in by its hatch, to its end, up its ladder, along the top and back out on the keys a player has; a damaged thruster is mended from
/// inside each with the Sleeper tool; from inside them a look lands on every thruster the ship has; and each keeps its air behind its shut hatch,
/// and loses it alone with the thruster at its end shot out.
/// </summary>
public partial class FrigateTest
{
    /// <summary>A crawlway in the ship's cells: the spot in the room before its hatch, the feet's way along its foot, and its ladder's foot with the way along its top.</summary>
    sealed record Way(string Name, Int3 Before, Int3 Hatch, Int3[] Low, Int3? Ladder = null, params Int3[] High);

    static readonly Way[] Ways =
    {
        new("armoury, forward", new(21, 2, -21), new(21, 2, -23), new Int3[] { new(21, 2, -24), new(21, 2, -28) }, new Int3(22, 2, -25), new(21, 7, -25), new(21, 7, -31)),
        new("workshop, forward", new(-22, 2, -21), new(-22, 2, -23), new Int3[] { new(-22, 2, -24), new(-22, 2, -30) }, new Int3(-22, 2, -31), new(-22, 8, -30), new(-22, 8, -28)),
        new("airlock, aft", new(21, 2, -5), new(21, 2, -3), new Int3[] { new(21, 2, -2), new(21, 2, 6) }, new Int3(22, 2, -1), new(21, 8, -1), new(21, 8, 8)),
        new("port hold, aft", new(-22, 2, -7), new(-22, 2, -5), new Int3[] { new(-22, 2, -4), new(-22, 2, 6) }, new Int3(-23, 2, -3), new(-22, 8, -3), new(-22, 8, 8)),
        new("air plant, aft", new(-15, 2, -4), new(-15, 2, -2), new Int3[] { new(-15, 2, -1), new(-16, 2, -1), new(-16, 2, 4) }),
        new("drive room hatch", new(12, 2, 7), new(13, 3, 7), Array.Empty<Int3>()),
        new("boarding hall, aft", new(13, 2, -5), new(13, 2, -3), new Int3[] { new(13, 2, -1), new(14, 2, -1), new(14, 2, 1) }),
    };

    /// <summary>Where the feet stand in a cell, and a person's middle over it.</summary>
    static N.Vector3 Feet(Int3 c) => new(c.X, c.Y - 0.45f, c.Z);
    Vector3 Eye(Int3 c, float up) => At(c.X, c.Y - 0.5f + up, c.Z);
    bool Stands(Int3 c, float within = 0.6f) => Eye(c, 0f) is var f && new Vector2(f.X - _game.Survivor.WorldFeet.X, f.Z - _game.Survivor.WorldFeet.Z).Length() < within && MathF.Abs(f.Y - _game.Survivor.WorldFeet.Y) < 0.5f;
    string Spot() => $"{MathX.Unrotate(_v.Body.InParentRotation, (_game.Survivor.WorldFeet - At(0f, 0f, 0f)).ToNumerics()):F2}, climb {_game.Survivor.Legs.Climb}";

    /// <summary>The biggest crawlways from a standing sleeper's eyes, along the foot and along the top, and their hatches from the rooms they open from (--shots=DIR).</summary>
    IEnumerable<int> CrawlViews()
    {
        _game.Visor.Visible = false;
        _game.Survivor.PlaceAboard(_v, new N.Vector3(0f, 1.55f, -20f)); // (out of it all, the bay's floor: no hatch opens for them)
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;
        IEnumerable<int> From(string name, Vector3 eye, Vector3 to)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(to - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(40)) yield return x;
            Save(name);
        }
        foreach (Way w in Ways.Where(w => w.Low.Length > 0))
        {
            string tag = w.Name.Replace(", ", "-").Replace(' ', '-');
            Vector3 way = (Eye(w.Hatch, 0f) - Eye(w.Before, 0f)) with { Y = 0f };
            way = way.Normalized();
            foreach (int x in From($"{tag}-1-hatch", Eye(w.Hatch, Survivor.EyeHeight) - way * 2.6f, Eye(w.Hatch, 1.2f))) yield return x;
            foreach (int x in From($"{tag}-2-in", Eye(w.Low[0], Survivor.EyeHeight) - way * 0.2f, Eye(w.Low[^1], 1.2f) + way)) yield return x;
            foreach (int x in From($"{tag}-3-end", Eye(w.Low[^1], Survivor.EyeHeight) + way * 0.2f, Eye(w.Low[0], 1.2f) - way)) yield return x;
            if (w.High.Length == 0) continue;
            Vector3 along = (Eye(w.High[^1], 0f) - Eye(w.High[0], 0f)).Normalized();
            foreach (int x in From($"{tag}-4-top", Eye(w.High[0], Survivor.EyeHeight) - along * 0.2f, Eye(w.High[^1], 1.2f) + along)) yield return x;
            foreach (int x in From($"{tag}-5-top-back", Eye(w.High[^1], Survivor.EyeHeight) + along * 0.2f, Eye(w.High[0], 1.2f) - along)) yield return x;
        }
    }

    IEnumerable<int> Crawl()
    {
        _game.Mode = GameMode.Survival;
        Structure s = _v.Structure;
        var thrusters = s.Devices().Where(d => s.TypeOf(d.block).Function == "thruster").Select(d => d.pos).ToList();
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;

        // The air: every open cell of each in a sealed room of its own, apart from the room its hatch opens from.
        Room In(Int3 c) => _v.Rooms.At(c);
        var held = Ways.Where(w => w.Low.Length > 0).Select(w => (w.Name, Own: In(w.Low[0]), Out: In(w.Before))).ToList();
        Check(held.All(h => h.Own is { Sealed: true } && h.Out is { Sealed: true } && h.Own != h.Out), $"each crawlway holds its own air behind its shut hatch ({string.Join("; ", held.Select(h => $"{h.Name}: {(h.Own is { Sealed: true } r ? $"sealed, {r.Cells.Count} m³" : "leaking")}"))})");

        // Their own cells while every hatch is shut (an open one makes a room one with the next).
        var owned = Ways.ToDictionary(w => w, w => w.Low.Length > 0 && In(w.Low[0]) is Room r ? r.Cells.ToHashSet() : new HashSet<Int3>());

        foreach (Way w in Ways)
        {
            var stops = new List<string>();
            _game.Survivor.PlaceAboard(_v, Feet(w.Before));
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (Int3 c in w.Low) foreach (int x in Step(c, "in", stops)) yield return x;
            if (w.Ladder is { } foot)
            {
                Int3 beside = Posts(w).First(c => c.Y == foot.Y && Math.Abs(c.X - foot.X) + Math.Abs(c.Z - foot.Z) == 1); // the lane's own cell at its foot
                foreach (int x in Step(beside, "to its ladder", stops)) yield return x;
                foreach (int x in Up(foot, w.High[0], stops)) yield return x;
                foreach (Int3 c in w.High) foreach (int x in Step(c, "along the top", stops)) yield return x;
                foreach (int x in Down(foot, w.High[0], stops)) yield return x;
                foreach (int x in Step(beside, "off its ladder's foot", stops)) yield return x;
            }
            foreach (Int3 c in w.Low.Reverse()) foreach (int x in Step(c, "back", stops)) yield return x;
            if (w.Low.Length == 0) { if (!Stands(w.Before)) stops.Add($"at the hatch: {Spot()}"); }
            else foreach (int x in Step(w.Before, "out", stops)) yield return x;
            Check(stops.Count == 0, $"{w.Name}: a sleeper {(w.Low.Length == 0 ? "stands at the hatch" : $"walks in by its hatch, to its end{(w.Ladder != null ? ", up its ladder, along the top, down" : "")} and back out")}{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
        }

        // The lift's own ladder, for when the power is out: up it from deck 1 and off it at each deck above, and down again.
        // (Deck 2's door is on its stern side, deck 3's on its bow side.)
        _v.PowerOn = false;
        foreach (var (deck, off, through) in new[] { (7, new Int3(8, 7, -9), new Int3(7, 7, -7)), (13, new Int3(8, 13, -12), new Int3(7, 13, -14)) })
        {
            var stops = new List<string>();
            Int3 foot = new(8, 2, -10), before = new(8, 2, -9);
            _game.Survivor.PlaceAboard(_v, Feet(before));
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (int x in Up(foot, off, stops)) yield return x;
            foreach (int x in Step(through, "through the door", stops)) yield return x;
            foreach (int x in Down(foot, off, stops)) yield return x;
            foreach (int x in Step(before, "off its foot", stops)) yield return x;
            Check(stops.Count == 0, $"the lift's ladder, the power out: a sleeper climbs it from deck 1, steps off it at y {deck} and out through the door there, and climbs back down{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
        }

        _v.PowerOn = true;
        for (int i = 0; i < 600 && Leaking().Count > 0; i++) yield return 0;

        // What is in sight and reach from where one stands in them, standing or crouched: the ship's own cells, looked through as the Sleeper tool does.
        float reach = _game.Zone.Data.Rules.Tool.Repair.Range;
        var from = new Dictionary<Int3, (Way Way, Int3 At, Vector3 By, bool Low, Vector3 On, float Off)>();
        // What shows of a thruster in a crawlway: the sides of its cells with one of that crawlway's own cells, or its hatch, before them.
        var steps = new[] { new Int3(1, 0, 0), new Int3(-1, 0, 0), new Int3(0, 1, 0), new Int3(0, -1, 0), new Int3(0, 0, 1), new Int3(0, 0, -1) };
        var cells = s.Cells().ToList();
        var shows = thrusters.ToDictionary(t => t, _ => new List<(Int3 At, Int3 Way, Vector3 On)>());
        foreach (var (cell, _) in cells)
            if (s.TryGetBlock(cell, out Int3 of, out _) && shows.TryGetValue(of, out var sides))
                foreach (Int3 d in steps)
                    foreach (float up in new[] { -0.3f, 0f, 0.3f })
                        foreach (float side in new[] { -0.3f, 0f, 0.3f })
                            if (!s.TryGet(cell + d, out Block by) || !s.IsSolid(by) || s.TypeOf(by).IsDoor) // (a lamp on the wall beside it is passed by: the look below says what it stops)
                                sides.Add((cell + d, d, d.X != 0 ? new Vector3(0.5f * d.X, up, side) : d.Y != 0 ? new Vector3(up, 0.5f * d.Y, side) : new Vector3(up, side, 0.5f * d.Z)));
        foreach (Way w in Ways)
        {
            HashSet<Int3> own = owned[w];
            // Its hatch stands open for whoever is at it.
            _game.Survivor.PlaceAboard(_v, Feet(w.Low.Length > 0 ? w.Low[0] : w.Before));
            foreach (int x in _drive.Wait(90)) yield return x;
            foreach (Int3 c in Posts(w))
            {
                foreach (bool low in new[] { false, true })
                    foreach (float ex in new[] { -0.14f, 0f, 0.14f })
                        foreach (float ez in new[] { -0.14f, 0f, 0.14f })
                        {
                            Vector3 eye = At(c.X + ex, c.Y - 0.5f + (low ? Survivor.CrouchEyeHeight : Survivor.EyeHeight), c.Z + ez);
                            foreach (Int3 t in thrusters)
                                foreach (var (open, d, on0) in shows[t])
                                {
                                    if (!own.Contains(open) && !(s.Has(open) && steps.Any(q => own.Contains(open + q))) && (open.X != w.Hatch.X || open.Z != w.Hatch.Z)) continue;
                                    Int3 face = open - d;
                                    Vector3 on = At(face.X + on0.X, face.Y + on0.Y, face.Z + on0.Z);
                                    float off = on.DistanceTo(eye);
                                    if (off > reach - 0.3f || from.TryGetValue(t, out var had) && (had.Way != w || had.Off <= off)) continue;
                                    if (_game.Zone.Look(eye, (on - eye).Normalized(), reach, Mask.Work, out LookHit hit, _v) && hit.Vessel == _v && s.TryGetBlock(hit.Cell, out Int3 a, out _) && a == t) from[t] = (w, c, new Vector3(ex, 0f, ez), low, on, off);
                                }
                        }
                yield return 0;
            }
        }
        var hidden = thrusters.Where(t => !from.ContainsKey(t)).ToList();
        Check(thrusters.Count == 22 && hidden.Count == 0, $"from inside the crawlways the Sleeper tool reaches {from.Count} of the ship's {thrusters.Count} thrusters ({string.Join("; ", from.GroupBy(f => f.Value.Way.Name).Select(g => $"{g.Key} {g.Count()}"))}{(hidden.Count > 0 ? $"; not {string.Join(", ", hidden.Select(t => $"{s.TypeOf(s.Get(t)).Id} at {t}"))}" : "")})");

        // One damaged thruster mended from inside each, with its parts in the pack, held as a player holds it.
        var play = new Playthrough(_game);
        foreach (int x in ToolInHand(play)) yield return x;
        foreach (Way w in Ways)
        {
            var mine = from.Where(f => f.Value.Way == w).OrderBy(f => s.MaxHp(s.Get(f.Key))).ThenBy(f => f.Value.Off).ToList();
            if (mine.Count == 0) { Check(false, $"{w.Name}: a thruster is mended from inside it (none is in reach)"); continue; }
            var (t, seen) = (mine[0].Key, mine[0].Value);
            float full = s.MaxHp(s.Get(t));
            s.SetHp(t, full - 300f); // STAGING: a few shots' worth
            _v.ApplyEdits();
            foreach (var (id, n) in _v.Hits.RepairBill(t)) _game.Pack.Add(id, n + 1);
            _game.Survivor.PlaceAboard(_v, Feet(seen.At) + seen.By.ToNumerics());
            foreach (int x in play.Tool(ToolMode.Repair)) yield return x;
            _game.Controls.Hold(Key.Ctrl, seen.Low);
            foreach (int x in _drive.Wait(45)) yield return x;
            float hurt = s.Get(t).Hp;
            foreach (int x in _drive.LookAt(seen.On, 6)) yield return x;
            foreach (int x in _drive.HoldPrimary(seen.On, 60 * 12, () => s.Get(t).Hp >= full - 0.5f)) yield return x;
            _game.Controls.Hold(Key.Ctrl, false);
            Check(s.Get(t).Hp >= full - 0.5f, $"{w.Name}: a damaged {s.TypeOf(s.Get(t)).Id} at {t} is mended from inside, {(seen.Low ? "crouched" : "standing")} at {seen.At}, {seen.Off:F1} m off ({hurt:F0} to {s.Get(t).Hp:F0} of {full:F0}; last: {_game.Tool.LastMend})");
        }

        // The thruster at the end of one shot out: that crawlway loses its air, and no drawn room does.
        foreach (Way w in Ways.Where(w => w.Low.Length > 0))
        {
            Int3 end = from.Where(f => f.Value.Way == w).OrderBy(f => f.Value.Off).Select(f => f.Key).FirstOrDefault();
            s.TryGet(end, out Block was);
            s.Clear(end); // STAGING: gone, as one shot out is
            _v.ApplyEdits();
            for (int i = 0; i < 300 && In(w.Low[0]) is { Sealed: true }; i++) yield return 0;
            foreach (int x in _drive.Wait(30)) yield return x;
            bool own = In(w.Low[0]) is not { Sealed: true };
            var leak = Leaking();
            s.Set(end, was);
            _v.ApplyEdits();
            for (int i = 0; i < 300 && In(w.Low[0]) is not { Sealed: true }; i++) yield return 0;
            Check(own && leak.Count == 0 && In(w.Low[0]) is { Sealed: true }, $"{w.Name}: with its thruster at {end} shot out it loses its air and no room does{Said(leak)} (its own lost {own}; whole again {In(w.Low[0]) is { Sealed: true }})");
        }
    }

    /// <summary>The cells one stands in along a way: every cell of its straight runs, its ladder's rungs and the spot before its hatch where nothing is walked.</summary>
    static IEnumerable<Int3> Posts(Way w)
    {
        if (w.Low.Length == 0) yield return w.Before;
        foreach (Int3[] run in new[] { w.Low, w.High })
            for (int i = 0; i + 1 < run.Length; i++)
            {
                Int3 a = run[i], b = run[i + 1], d = new(Math.Sign(b.X - a.X), 0, Math.Sign(b.Z - a.Z));
                for (Int3 c = a; ; c += d) { yield return c; if (c == b) break; }
            }
        if (w.Ladder is { } foot) for (int y = foot.Y; y <= w.High[0].Y; y++) yield return new Int3(foot.X, y, foot.Z);
    }

    /// <summary>Straight to a cell with W held; a stop is noted.</summary>
    IEnumerable<int> Step(Int3 to, string how, List<string> stops)
    {
        if (stops.Count > 0) yield break;
        for (int go = 0; go < 2 && !(go > 0 && Stands(to)); go++) // (stepping off a ladder sideways climbs a little and drops on past the spot: once it is down, back to it)
        {
            foreach (int x in _drive.WalkStraight(Eye(to, 0f), 0.3f, 60 * 8)) yield return x;
            foreach (int x in _drive.Wait(6)) yield return x;
            for (int i = 0; i < 90 && !_game.Survivor.Body.OnFloor && _game.Survivor.Legs.Climb == ClimbMode.None; i++) yield return 0;
        }
        if (!Stands(to)) stops.Add($"{how}, on the way to {to}: {Spot()}");
    }

    /// <summary>From the crawlway's foot onto its ladder, up it with W, and off it at the top toward a cell there.</summary>
    IEnumerable<int> Up(Int3 foot, Int3 off, List<string> stops)
    {
        if (stops.Count > 0) yield break;
        LadderHold L() => _game.Survivor.Legs.Ladder;
        for (int i = 0; i < 60 * 8 && _game.Survivor.Legs.Climb != ClimbMode.Ladder; i++) { _drive.Face(Eye(foot, 1.6f)); _game.Controls.Hold(Key.W); yield return 0; }
        float top = Eye(off, 0f).Y;
        for (int i = 0; i < 60 * 20 && _game.Survivor.WorldFeet.Y < top + 0.05f; i++)
        {
            _drive.Face(_game.Survivor.WorldEye() - L().Out.ToGodot() + Vector3.Up * 0.5f);
            _game.Controls.Hold(Key.W);
            yield return 0;
        }
        _game.Controls.Hold(Key.W, false);
        if (_game.Survivor.WorldFeet.Y < top - 0.1f) { stops.Add($"up its ladder: {Spot()}"); yield break; }
        for (int i = 0; i < 60 * 6 && !Stands(off); i++) { _drive.Face(Eye(off, 1.6f)); _game.Controls.Hold(Key.W); yield return 0; }
        _game.Controls.Hold(Key.W, false);
        if (!Stands(off)) stops.Add($"off its ladder at the top: {Spot()}");
    }

    /// <summary>Back over the ladder's top and down it with S to its foot.</summary>
    IEnumerable<int> Down(Int3 foot, Int3 off, List<string> stops)
    {
        if (stops.Count > 0) yield break;
        foreach (int x in Step(off, "back along the top", stops)) yield return x;
        for (int i = 0; i < 60 * 6 && _game.Survivor.Legs.Climb != ClimbMode.Ladder; i++) { _drive.Face(Eye(new Int3(foot.X, off.Y, foot.Z), 1.6f)); _game.Controls.Hold(Key.W); yield return 0; }
        _game.Controls.Hold(Key.W, false);
        float low = Eye(foot, 0f).Y;
        for (int i = 0; i < 60 * 20 && !(_game.Survivor.WorldFeet.Y < low + 0.15f && _game.Survivor.Body.OnFloor); i++)
        {
            if (_game.Survivor.Legs.Ladder.Known) _drive.Face(_game.Survivor.WorldEye() - _game.Survivor.Legs.Ladder.Out.ToGodot());
            _game.Controls.Hold(Key.S);
            yield return 0;
        }
        _game.Controls.Hold(Key.S, false);
        if (_game.Survivor.WorldFeet.Y > low + 0.3f) stops.Add($"down its ladder: {Spot()}");
    }
}
