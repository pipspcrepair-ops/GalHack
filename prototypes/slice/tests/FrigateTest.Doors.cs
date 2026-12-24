using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Vessels;

namespace Slice.Tests;

/// <summary>
/// The frigate's doors, walked and told, with nothing claimed: both parts only print what happens (GD.Print, no Check).
/// --part=doors: through every door aboard and back, on the keys a player has, the ship as set down.
/// --part=airlock: in orbit with the power off, out by the boarding hall's airlock three ways (straight through, with a stop in its middle until the
/// door behind is shut, with a stop just inside the first door), and then with the outer door shot away; the air of the hall, the airlock and the
/// multipurpose room before and after each.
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

        bool Stand(Int3 c) => !s.TryGetBlock(c, out _, out _) && !s.TryGetBlock(c + new Int3(0, 1, 0), out _, out _) && s.TryGetBlock(c - new Int3(0, 1, 0), out _, out _);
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
            var stops = new List<string>();
            _game.Survivor.PlaceAboard(_v, Feet(from));
            foreach (int x in _drive.Wait(60)) yield return x;
            foreach (int x in Step(to, "through", stops)) yield return x;
            foreach (int x in Step(from, "back", stops)) yield return x;
            GD.Print($"  DOOR {id} {at}: {from} to {to} and back: {(stops.Count == 0 ? "walked" : $"STOPPED {string.Join("; ", stops)}")}");
            if (stops.Count == 0) walked++; else not.Add($"{id} {at}: {stops[0]}");
        }
        GD.Print($"  DOORS {walked} of {doors.Count} walked both ways{(not.Count > 0 ? $"; not: {string.Join("; ", not)}" : "")}");
    }

    IEnumerable<int> AirlockWays()
    {
        foreach (int x in ToSpace(_v.Body.Position + System.Numerics.Vector3.UnitY * 500f, 0f)) yield return x;
        if (!_game.InOrbit) yield break;
        _v.Controller.Place(_v.Body, _v.Body.Position, 0f); // STAGING: her up the zone's, as the walk's steps are written
        foreach (int x in _drive.Wait(60)) yield return x;
        Structure s = _v.Structure;
        Int3 hall = new(17, 2, -5), first = new(21, 2, -5), middle = new(23, 2, -5), last = new(26, 2, -5), sill = new(27, 2, -5), multi = new(23, 2, -9);
        Int3 Door(Int3 c) => s.TryGetBlock(c, out Int3 of, out _) ? of : throw new InvalidOperationException($"no door at {c}");
        Int3 inner = Door(new Int3(20, 2, -5)), outer = Door(sill);
        string Of(string name, Int3 c)
        {
            Room r = _v.Rooms.At(c);
            return $"{name} {(_v.AirOf(r) is { } a ? $"{a.Oxygen:F1}% oxygen, sealed, {r.Cells.Count} m³" : "open to space")}";
        }
        string Air() => $"{Of("hall", hall)}; {Of("airlock", middle)}; {Of("multipurpose room", multi)}; doors: inner {(BlockDoors.IsOpen(_v, inner) ? "open" : "shut")}, outer {(s.TryGet(outer, out _) ? BlockDoors.IsOpen(_v, outer) ? "open" : "shut" : "gone")}";
        s.TryGet(outer, out Block leaf);
        foreach (string way in new[] { "straight through both doors", "with a stop in the middle until the door behind is shut", "with a stop just inside the first door", "the outer door shot away, the inner one shut" })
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
            if (way.StartsWith("the outer"))
            {
                s.Clear(outer); // STAGING: gone, as one shot out is
                _v.ApplyEdits();
                foreach (int x in _drive.Wait(120)) yield return x;
            }
            else
            {
                if (way.Contains("just inside"))
                {
                    foreach (int x in Step(first, "just inside the first door", stops)) yield return x;
                    foreach (int x in _drive.Wait(180)) yield return x;
                    GD.Print($"    stopped there 3 s: {Air()}");
                }
                if (way.Contains("in the middle"))
                {
                    foreach (int x in Step(middle, "to the middle", stops)) yield return x;
                    int waited = 0;
                    for (; waited < 600 && BlockDoors.IsOpen(_v, inner); waited++) yield return 0;
                    foreach (int x in _drive.Wait(20)) yield return x;
                    GD.Print($"    in the middle, the door behind {(BlockDoors.IsOpen(_v, inner) ? "still open" : "shut")} after {waited / 60f:F1} s: {Air()}");
                }
                foreach (int x in Step(last, "to the outer door", stops)) yield return x;
                for (int i = 0; i < 240 && !BlockDoors.IsOpen(_v, outer); i++) yield return 0;
                foreach (int x in Step(sill, "onto its sill", stops)) yield return x;
                foreach (int x in _drive.Wait(30)) yield return x;
            }
            GD.Print($"  AIRLOCK, power off, {way}: after: {Air()}{(stops.Count > 0 ? $"; stopped {string.Join("; ", stops)}" : "")}");
            if (way.StartsWith("the outer")) { s.Set(outer, leaf); _v.ApplyEdits(); }
        }
        _v.PowerOn = true;
    }
}
