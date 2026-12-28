using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>A corridor of a hundred metres among shut rooms, three times as many lamps in it all as can be lit at once.</summary>
public partial class LampsTest
{
    /// <summary>
    /// What is in sight of the viewer is lit however many lamps are nearer behind walls: the corridor from either end, its middle and from outside
    /// through the panes over it, by lines walked here, not by what the game works out; and at a run along it, looking about, with every door
    /// opening as the viewer comes by and shutting behind them, no lamp in sight is still to come on.
    /// </summary>
    IEnumerable<int> Corridor(Catalogue cat)
    {
        _game.Zone.Remove(_craft);
        Structure s = LampCraft.Corridor(cat);
        int all = s.Devices().Count(d => s.TypeOf(d.block).IsLight), down = LampCraft.Down.Count();
        var feet = _game.Doors.Feet;
        Vector3 by = new(0f, -1000f, 0f); // the viewer's feet, in the craft
        _game.Doors.Feet = () => new[] { _craft.ToWorld(by.ToNumerics()) };
        foreach (int x in Stand(s)) yield return x;
        StructureMesh view = _craft.View;
        for (int i = 0; i < 600 && !view.Relit; i++) yield return 0;

        var (min, max) = s.Bounds();
        (min, max) = (min - new Int3(16, 16, 16), max + new Int3(16, 16, 16));
        Int3 size = max - min + new Int3(1, 1, 1);
        bool[] stops = null;
        LampSight mapped = null;
        var lights = new Dictionary<Int3, Int3[]>();
        int At(int x, int y, int z) => ((y - min.Y) * size.Z + z - min.Z) * size.X + x - min.X;
        // The lamps with a surface they light (a cell of air beside a wall, within their reach: past it another has their number) at the end of a line from the eye that nothing stops.
        HashSet<Int3> InSight(Vector3 eye)
        {
            if (view.Sight != mapped)
            {
                mapped = view.Sight;
                stops = new bool[size.X * size.Y * size.Z];
                foreach (var (c, cell) in new CellMap(s).Cells()) if ((cell & CellMap.StopsLight) != 0) stops[At(c.X, c.Y, c.Z)] = true;
                lights.Clear();
                foreach (var (at, b) in s.Devices())
                    if (s.TypeOf(b).IsLight)
                        lights[at] = (from y in Enumerable.Range(at.Y - 7, 15) from z in Enumerable.Range(at.Z - 7, 15) from x in Enumerable.Range(at.X - 7, 15) select new Int3(x, y, z))
                            .Where(c => (new Vector3(c.X, c.Y, c.Z) - new Vector3(at.X, at.Y, at.Z)).Length() < 6.5f && mapped.Sees(at, c) && !stops[At(c.X, c.Y, c.Z)] && Dirs.All.Any(d => c + d.Vec() is var n && stops[At(n.X, n.Y, n.Z)])).ToArray();
            }
            bool Clear(Int3 to)
            {
                Vector3 way = new Vector3(to.X, to.Y, to.Z) - eye;
                int steps = (int)(way.Length() * 20f) + 1;
                for (int i = 0; i < steps; i++)
                {
                    Vector3 p = eye + way * ((float)i / steps);
                    if (stops[At(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z))]) return false;
                }
                return true;
            }
            return lights.Where(l => l.Value.Any(Clear)).Select(l => l.Key).ToHashSet();
        }
        HashSet<Int3> Full() => view.LitLamps().Where(l => l.Light.LightEnergy > 0.99f * 1.4f).Select(l => l.Cell).ToHashSet();

        var dim = new List<string>();
        var left = new List<string>();
        int most = 0, over = 0, poses = 0;
        double spent = 0;
        float End() => LampCraft.Long - 2f;
        var eyes = new List<(string Where, Vector3 Eye)> { ("one end", new(0f, 2f, 1f)), ("the other", new(0f, 2f, End())), ("the middle", new(0f, 2f, LampCraft.Long / 2)) };
        for (int i = 0; i < 3; i++) eyes.Add(("over its panes", new(_rng.NextSingle() - 0.5f, 8f + _rng.NextSingle() * 6f, 5f + _rng.NextSingle() * (LampCraft.Long - 10f))));
        for (int i = 0; i < 4; i++) eyes.Add(("a door of it", new((_rng.NextSingle() - 0.5f) * 1.6f, 2f, LampCraft.DoorAt(_rng.Next(LampCraft.RoomsASide)) + _rng.NextSingle() - 0.5f)));
        foreach (var (where, eye) in eyes)
        {
            by = eye - Vector3.Up * 1.6f;
            foreach (int x in Look(eye, eye + new Vector3(0f, 0f, eye.Z > LampCraft.Long / 2 ? -1f : 1f), 45)) yield return x;
            for (int i = 0; i < 300 && !view.Relit; i++) yield return 0;
            foreach (int x in _drive.Wait(60)) yield return x; // (a door opens beside the viewer as they arrive: the light through it has just been worked out, and its lamps take the places others give up)
            var seen = InSight(eye);
            var full = Full();
            int short_ = seen.Count(c => !full.Contains(c));
            most = Math.Max(most, seen.Count);
            if (short_ > 0) dim.Add($"{where} {short_} of {seen.Count}");
            // And what the game takes to be in sight never leaves out what is, from there.
            if (view.Sight == null) continue;
            var clock = Stopwatch.StartNew();
            var game = view.Sight.SeenFrom(eye.ToNumerics());
            spent += clock.Elapsed.TotalMilliseconds;
            poses++;
            over = Math.Max(over, (game?.Count ?? 0) - seen.Count);
            int missed = seen.Count(c => game?.Contains(c) != true);
            if (missed > 0) left.Add($"{where} {missed}");
        }
        Check(all > 2 * StructureMesh.MaxLights && most <= StructureMesh.MaxLights && most >= down && dim.Count == 0,
            $"a corridor {LampCraft.Long} m long among {2 * LampCraft.RoomsASide} shut rooms is lit from end to end, from its ends, its middle, its doors and from outside through the panes over it, of {all} lamps ({most} in sight at the most{(dim.Count == 0 ? "" : $"; not in full from {string.Join(", ", dim)}")})");
        Check(poses == eyes.Count && left.Count == 0, $"every lamp a line reaches the light of counts as in sight ({poses} places, {over} more counted at the most, {spent / Math.Max(1, poses):F2} ms each{(left.Count == 0 ? "" : $"; left out from {string.Join(", ", left)}")})");

        // At a run from end to end, looking about: how long a lamp in sight went without its full light, and how much any changed in a frame.
        by = new Vector3(0f, 0.4f, 1f);
        foreach (int x in Look(new Vector3(0f, 2f, 1f), new Vector3(0f, 2f, 9f), 90)) yield return x;
        var since = new Dictionary<Int3, int>();
        var had = new Dictionary<Int3, float>();
        int latest = 0, tick = 0, opened = 0, came = 0;
        float jump = 0f;
        string worst = "";
        var ajar = new HashSet<Int3>();
        for (float z = 1f; z < End(); z += Step, tick++)
        {
            var eye = new Vector3(MathF.Sin(z * 0.3f) * 0.8f, 2f, z);
            by = eye - Vector3.Up * 1.6f;
            float turn = MathF.Sin(z * 0.21f) * 2.6f;
            foreach (int x in Look(eye, eye + new Vector3(MathF.Sin(turn), 0f, MathF.Cos(turn)), 1)) yield return x;
            foreach (var (_, _, anchor) in new CellMap(s).OpenDoors()) if (ajar.Add(anchor)) opened++;
            var now = view.LitLamps().ToDictionary(l => l.Cell, l => l.Light.LightEnergy / 1.4f);
            if (tick % 3 == 0)
            {
                var seen = InSight(eye);
                foreach (Int3 c in since.Keys.Where(c => !seen.Contains(c)).ToList()) since.Remove(c);
                foreach (Int3 c in seen)
                {
                    if (now.GetValueOrDefault(c) > 0.99f) { since.Remove(c); continue; }
                    if (!since.TryGetValue(c, out int from)) { since[c] = tick; came++; continue; }
                    if (tick - from > latest) (latest, worst) = (tick - from, $"{c} from {z:F0} m along");
                }
                foreach (Int3 c in seen)
                    if (tick > 0 && MathF.Abs(now.GetValueOrDefault(c) - had.GetValueOrDefault(c)) is var d && d > jump) jump = d;
            }
            had = now;
        }
        // (A door that swings open lets the light behind it in over 0.14 s, and its lamps come up with it.)
        Check(opened >= LampCraft.RoomsASide && latest <= 24 && jump < 0.5f, $"at a run along it, {opened} doors opening on the way, no lamp in sight is late: the last came up {latest / 60f:F2} s after its light was in sight{(worst == "" ? "" : $" ({worst})")}, {came} coming up as they came in sight, by {jump:P0} a frame at the most");
        _game.Doors.Feet = feet;
    }
}
