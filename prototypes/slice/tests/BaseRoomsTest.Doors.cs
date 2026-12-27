using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Infra;
using Slice.Construction;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// How high PLACE sets a base down on a slope, half way between the highest and the lowest ground under it, and the ground before its doors (the owner, 25 Dec): cleared before each that leads
/// outside where it stands over the door's foot, so that anybody walks out and back in, and never the ground that carries another structure, a road or a place. A box with a door in each wall.
/// </summary>
public partial class BaseRoomsTest
{
    /// <summary>More earth than a door's foot can be left with, m: the ground goes by whole metres, and one more than half under the foot stays (in a low door, to be crouched over).</summary>
    const float AStep = 0.5f;

    /// <summary>A door of a base as it stands: its foot's middle on the outer face of its wall, the way out, half its width, and the cell it is anchored in.</summary>
    sealed record Way(string Name, Vector3 Sill, Vector3 Out, float Half, Int3 Cell)
    {
        public Vector3 Aside => Out.Cross(Vector3.Up);
        public Vector3 At(float outward, float aside = 0f) => Sill + Out * outward + Aside * aside;
    }

    static readonly (string Name, Int3 Out, int Wide)[] FourDoors = { ("front", new(0, 0, -1), 1), ("left", new(-1, 0, 0), 1), ("right", new(1, 0, 0), 2), ("back", new(0, 0, 1), 3) };

    /// <summary>The shut box with a door in each wall: two of one block wide, one of two, one of three.</summary>
    Structure Doored()
    {
        Structure s = Box("shut", 0f).Plan;
        s.Name = "doors";
        foreach (var (_, way, wide) in FourDoors)
        {
            BlockType type = Zone.Data.Catalogue.Type(wide == 3 ? "door-plain-3x3x1" : $"door-plain-{wide}x2x1");
            int turn = Enumerable.Range(0, 24).First(o => Orientations.ToWorld(o, Dir.PosY) == Dir.PosY && Orientations.ToWorld(o, Dir.PosZ).Vec() is var z && z == way);
            Block door = Building.Make(s, type, null, turn);
            var cells = s.CellsOf(Int3.Zero, door).ToList();
            Int3 least = new(cells.Min(c => c.X), cells.Min(c => c.Y), cells.Min(c => c.Z)), corner = way.X != 0 ? new(way.X < 0 ? 0 : 8, 1, 4) : new(wide == 3 ? 3 : 4, 1, way.Z < 0 ? 0 : 8);
            foreach (Int3 c in cells) s.Clear(c - least + corner);
            s.Set(corner - least, door);
        }
        s.DirtyChunks.Clear();
        return s;
    }

    static List<Way> Ways(Vessel v)
    {
        var ways = new List<Way>();
        foreach (var (at, door) in v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).IsDoor))
        {
            var cells = v.Structure.CellsOf(at, door).ToList();
            var (name, way, wide) = FourDoors.First(d => d.Out.X != 0 ? cells.All(c => c.X == (d.Out.X < 0 ? 0 : 8)) : cells.All(c => c.Z == (d.Out.Z < 0 ? 0 : 8)));
            N.Vector3 middle = new(cells.Average(c => (float)c.X), cells.Min(c => c.Y) - 0.5f, cells.Average(c => (float)c.Z)), o = new(way.X, 0f, way.Z);
            Vector3 sill = v.ToWorld((middle + o * 0.5f) * v.Structure.Grid.CellSize), far = v.ToWorld((middle + o * 1.5f) * v.Structure.Grid.CellSize);
            ways.Add(new Way(name, sill, (far - sill).Normalized(), wide * 0.5f, at));
        }
        return ways;
    }

    /// <summary>The box's doors where PLACE would set it down.</summary>
    static List<Way> Ways(Transform3D frame) => FourDoors.Select(d => new Way(d.Name, frame * (new Vector3(4f, 0.5f, d.Wide == 2 ? 4.5f : 4f) + new Vector3(d.Out.X, 0f, d.Out.Z) * 4.5f), frame.Basis * new Vector3(d.Out.X, 0f, d.Out.Z), d.Wide * 0.5f, default)).ToList();

    float Natural(Vector3 p) => Zone.Grounds.Natural(p.X, p.Z);

    /// <summary>The most earth standing over a door's foot in the three metres before it, m.</summary>
    float Bank(Way w) => (from o in new[] { 0.5f, 1.5f, 2.5f } from a in new[] { -w.Half + 0.5f, 0f, w.Half - 0.5f } select Natural(w.At(o, a)) - w.Sill.Y).Max();

    /// <summary>Whether a point of a base's outside is in a door's way as the rule has it: its width and a metre each side (and what a ground cell there reaches), 15 m out, or three against a hill, over its foot.</summary>
    bool InWay(Way w, Vector3 p, float reach) => (p - w.Sill) is var d && d.Dot(w.Out) is var o && o > -0.1f && o < (Against(w) ? 3f : 15f) + reach && MathF.Abs(d.Dot(w.Aside)) < w.Half + 1f + reach && d.Y > -0.01f - reach;

    /// <summary>What is dug of the ground round a base that is in none of its blocks and rooms: how many cells, and the first that is in no way out of a door with earth before it.</summary>
    (int Dug, string Stray) DugRound(Vessel v, List<Way> ways)
    {
        var undug = new ChunkStore(Zone.Planet.Terrain.Store.Base);
        var (lo, hi) = Box(v, 18f);
        var (rooms, open) = (Box("shut", 0f).Room.ToHashSet(), ways.Where(w => Bank(w) > AStep - 0.1f).ToList());
        int dug = 0;
        string stray = null;
        for (int x = Mathf.FloorToInt(lo.X); x <= hi.X; x++) for (int y = Mathf.FloorToInt(lo.Y); y <= hi.Y; y++) for (int z = Mathf.FloorToInt(lo.Z); z <= hi.Z; z++)
        {
            var cell = Zone.Planet.Terrain.Canonical(new(x, y, z));
            if (!Zone.Planet.Terrain.Store.IsRemoved(cell) || !undug.IsSolid(cell)) continue;
            var middle = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            Int3 p = StructureBridge.CellAt(v.Structure, v.Body.InParentToLocal(middle.ToNumerics()));
            if (rooms.Contains(p) || v.Structure.Has(p)) continue;
            dug++;
            if (!open.Any(w => InWay(w, middle, 0.1f))) stray ??= $"{middle:F1}";
        }
        return (dug, stray);
    }

    /// <summary>A door with earth in it that can't go: half a metre or less over its foot at its face, by the ground as the world made it, and too much to walk through upright. (A door three metres high has the room.)</summary>
    /// <param name="up">With the door so much higher.</param>
    bool Left(Way w, float up = 0f) => w.Half < 1.2f && new[] { -w.Half + 0.5f, 0f, w.Half - 0.5f }.Min(a => MathF.Max(Natural(w.At(0f, a)), Natural(w.At(0.35f, a))) - w.Sill.Y - up) is > 0.12f and <= AStep + 0.1f;

    /// <summary>
    /// A door whose way out can never reach the surface, by the hill as the world made it (never by how the walk went): behind the three level metres the ground rises at least as steeply as a way out
    /// does, a metre for each metre, all along the twelve it goes on for.
    /// </summary>
    bool Against(Way w) => Out(w) == 16;

    /// <summary>How many metres out from a door its way out meets the surface, by the hill as the world made it: 16 where it never does.</summary>
    int Out(Way w)
    {
        int k = 4;
        while (k < 16 + 1 && new[] { -w.Half + 0.5f, 0f, w.Half - 0.5f }.Max(a => Natural(w.At(k - 0.5f, a))) > w.Sill.Y + k - 4 + 1.5f) k++;
        return Math.Min(k, 17) - 1;
    }

    /// <summary>Of the doors with the ground at their foot or over it: how many somebody walked out of, and how many were left out as <see cref="Against"/> a hill.</summary>
    int _walked, _leftOut;

    IEnumerable<int> Stood(Vector3 at, float yaw)
    {
        _game.Survivor.PlaceOutside((at + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
        foreach (int x in _drive.Wait(10)) yield return x;
    }

    /// <summary>
    /// A stand from where PLACE sets a box down with so much earth before a door (the most before any of them), on a hill its way out gets up and ground that falls no more than so much under the box;
    /// else the one with the most earth before a door that was looked at.
    /// </summary>
    (Vector3 At, float Yaw)? Deep(Structure plan, float least, float most, float fall)
    {
        (Vector3 At, float Yaw, float Bank)? best = null;
        for (int i = 0, looked = 0; i < 1500 && looked < 120; i++)
        {
            float yaw = Rolled.NextSingle() * MathF.Tau;
            if (Stand(null, yaw) is not { } at || PlaceOnLegsTest.LeastRise(Zone, plan, at, yaw) is not { } rise || rise < 1f || rise > fall) continue;
            looked++;
            _game.Survivor.PlaceOutside((at + Vector3.Up * 0.2f).ToNumerics());
            _game.Survivor.Yaw = yaw;
            if (!_game.Builder.FindSite(plan, out Transform3D frame, out _)) continue;
            Way deepest = Ways(frame).MaxBy(Bank);
            float bank = Bank(deepest);
            if (bank > least && bank < most && !Against(deepest)) return (at, yaw);
            if (!(best?.Bank >= bank)) best = (at, yaw, bank);
        }
        return best is { } b ? (b.At, b.Yaw) : null;
    }

    /// <summary>
    /// The box with four doors set down by PLACE on a hillside, walked out of and into, and on the steepest ground there is for it; another with a craft stood before a door; by a road and a place;
    /// on level ground.
    /// </summary>
    IEnumerable<int> Doors(Action<Case> made)
    {
        Structure plan = Doored();
        foreach (int x in OnSlope(plan, 2.6f, made)) yield return x;
        foreach (int x in OnSlope(plan, 6f, made)) yield return x;
        if (_walked == 0) Fail($"SET-UP MISS: every door the hill stands over is left out of the walk ({_walked} walked out of; {_leftOut} left out, against a hill that rises as steeply as a way out can)");
        if (Arg("only") == "slope") yield break;
        foreach (int x in Upright(plan)) yield return x;
        foreach (int x in Before(plan)) yield return x;
        foreach (int x in ByRoad(plan)) yield return x;
        foreach (int x in Level(plan)) yield return x;
    }

    /// <summary>The box set down by PLACE where the ground falls as near <paramref name="most"/> under it as there is: its height, its doors, and who walks out of them (on the steepest, a jump where the way out meets the hill).</summary>
    IEnumerable<int> OnSlope(Structure plan, float most, Action<Case> made)
    {
        bool steepest = most > 3f;
        // (On the steepest they can slide from where it was looked at, to where none of it is level enough: another then.)
        WholePlacement job = null;
        for (int tries = 0; tries < 5 && job?.Vessel == null; tries++)
        {
            if ((steepest ? Deep(plan, 2f, 3.5f, most) : Deep(plan, 0.9f, 2f, most)) is not { } steep) { Fail("SET-UP MISS: no slope near the start for the box with doors"); yield break; }
            foreach (int x in Stood(steep.At, steep.Yaw)) yield return x;
            job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
        }
        if (job.Vessel is not { } v) { Fail($"SET-UP MISS: the box with doors wasn't set down: {job.Why}"); yield break; }
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        foreach (int x in _drive.Wait(5)) yield return x;
        var under = (from i in Enumerable.Range(0, 19) from j in Enumerable.Range(0, 19) select Natural(v.ToWorld(new N.Vector3(i * 0.5f - 0.5f, 0f, j * 0.5f - 0.5f)))).ToList();
        float foot = v.ToWorld(new N.Vector3(4f, -0.5f, 4f)).Y, half = (under.Min() + under.Max()) * 0.5f;
        // (Where it stands further off than the nearest whole metre, the nearest is a metre back towards half way.)
        List<Way> doors = Ways(v);
        float other = foot + 0.5f > half ? -1f : 1f;
        Check(MathF.Abs(foot + 0.5f - half) < (doors.Count(w => Left(w)) < doors.Count(w => Left(w, other)) ? 1.1f : 0.65f) && MathF.Abs(foot - MathF.Round(foot)) < 0.01f, $"a base set down by PLACE on a slope sits half way between the highest and the lowest ground under it, to the metre nearest it, or the next one where that leaves fewer doors to crouch through (the ground falls {under.Max() - under.Min():F1} m; its lowest cells' middles {foot + 0.5f - half:F2} m over half way)");

        List<Way> ways = doors;
        var (blocked, untouched) = (new List<string>(), new List<string>());
        var (lo, hi) = Box(v, 16f);
        var (now, was) = (new GroundFaces(Zone, lo, hi), new GroundFaces(Zone, lo, hi, undug: true));
        foreach (Way w in ways)
        {
            float bank = Bank(w), over = float.MinValue, below = float.MaxValue, moved = 0f;
            for (float o = 0.25f; o < 2.6f; o += 0.25f)
                foreach (float a in new[] { -w.Half + 0.25f, 0f, w.Half - 0.25f })
                {
                    Vector3 p = w.At(o, a);
                    if (now.At(p.X, p.Z) is not { Count: > 0 } top || was.At(p.X, p.Z) is not { Count: > 0 } before) continue;
                    (over, below, moved) = (MathF.Max(over, top[^1] - w.Sill.Y), MathF.Min(below, top[^1] - w.Sill.Y), MathF.Max(moved, MathF.Abs(top[^1] - before[^1])));
                }
            GD.Print($"  ({w.Name} door: the ground up to {bank:F2} m over its foot within 3 m of it before, {below:F2} to {over:F2} m now)");
            if (bank > AStep && over > AStep) blocked.Add($"{w.Name}: {over:F2} m of earth over its foot");
            if (bank < AStep - 0.1f && moved > 0.3f) untouched.Add($"{w.Name}: {moved:F2} m");
        }
        if (!ways.Any(w => Bank(w) > 0.8f)) Fail("SET-UP MISS: no door of the box had earth before it to speak of");
        Check(blocked.Count == 0, $"the ground is cleared before every door of a base that it stood more than half a metre over the foot of ({ways.Count(w => Bank(w) > AStep)} of {ways.Count} doors, up to {ways.Max(Bank):F1} m of earth{All(blocked)})");
        var (dug, stray) = DugRound(v, ways);
        Check(untouched.Count == 0 && stray == null, $"nothing else of the ground round it is touched, nor before a door over lower ground ({dug} cells dug before its doors; {(stray == null ? "none out of a door's way" : $"one out of every door's way at {stray}")}{All(untouched)})");
        foreach (int x in Walks(v, ways)) yield return x;
        foreach (int x in DoorShots(v, ways, steepest ? "steep" : "doors")) yield return x;
        made(new Case { Name = steepest ? "doors, steep" : "doors", Plan = plan, Id = v.Id, Room = Box("shut", 0f).Room, Out = 14 });
    }

    /// <summary>Somebody walks out of each door whose ground is at its foot or over it, straight out to the open ground, a jump at most at its edge, and back in.</summary>
    IEnumerable<int> Walks(Vessel v, List<Way> ways)
    {
        var stuck = new List<string>();
        int walked = 0, most = 0;
        foreach (Way w in ways.Where(w => (Natural(w.At(1f)) > w.Sill.Y - 0.1f || Bank(w) > AStep) && !Left(w) && !Against(w)))
        {
            // As far as the open ground past what was cleared.
            float far = Out(w);
            (Vector3 inside, Vector3 outside) = (w.At(-2.5f), w.At(far + 1.5f));
            _game.Survivor.PlaceOutside((inside + Vector3.Up * 0.1f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            int jumps = 0;
            foreach (int x in Afoot(outside, () => jumps++)) yield return x;
            Vector3 feet = _game.Survivor.WorldFeet;
            float left = MathF.Max(0f, far + 0.9f - (feet - w.Sill).Dot(w.Out)), off = feet.Y - Natural(feet);
            var faces = new GroundFaces(Zone, w.At(0f).Min(w.At(16f)) - Vector3.One * 6f, w.At(0f).Max(w.At(16f)) + Vector3.One * 12f);
            GD.Print($"  ({w.Name} door: over its foot, every metre out: {string.Join(" ", Enumerable.Range(1, (int)far + 3).Select(o => $"{(faces.At(w.At(o).X, w.At(o).Z) is { Count: > 0 } top ? top[^1] - w.Sill.Y : 99f):F1}"))}, the ground there {string.Join(" ", Enumerable.Range(1, (int)far + 3).Select(o => $"{Natural(w.At(o)) - w.Sill.Y:F1}"))}; {jumps} jumps, and they got {(feet - w.Sill).Dot(w.Out):F1} m out, {feet.Y - w.Sill.Y:F1} m over it)");
            if (left > 0f || MathF.Abs(off) > 0.6f) { stuck.Add($"{w.Name}: {left:F1} m short of the open ground, {off:F1} m over it"); continue; }
            most = Math.Max(most, jumps);
            jumps = 0;
            foreach (int x in Afoot(inside, () => jumps++)) yield return x;
            if (jumps > 0) stuck.Add($"{w.Name}: {jumps} jumps to get back in");
            feet = _game.Survivor.WorldFeet;
            left = new Vector2(inside.X - feet.X, inside.Z - feet.Z).Length();
            if (left > 0.6f || MathF.Abs(feet.Y - inside.Y) > 0.3f) stuck.Add($"{w.Name}: {left:F1} m short of its room on the way back");
            walked++;
        }
        (_walked, _leftOut) = (_walked + walked, _leftOut + ways.Count(Against));
        Check(stuck.Count == 0 && (walked > 0 || ways.All(w => Bank(w) <= AStep || Against(w) || Left(w))), $"somebody walks out of every door the ground was over, a jump at most where the way out meets the hill, and back in with none ({walked} doors, the deepest {ways.Max(Bank):F1} m under it, {most} jumps; {ways.Count(w => Left(w))} more left with less than half a metre before them, to be crouched over, {ways.Count(Against)} against a hill too steep to walk out onto{All(stuck)})");
    }

    /// <summary>
    /// Where the whole metre nearest half way would leave earth in a doorway that can't be dug, too much of it to walk through upright, and the one on the other side of half way none: PLACE sets the
    /// box down at that one, and somebody walks out of that door on their feet.
    /// </summary>
    IEnumerable<int> Upright(Structure plan)
    {
        // (A slope of the stand's own first, as that is quick to tell: the ground ahead is likely much the same.)
        float Slope(Vector3 p) => MathF.Max(MathF.Abs(Natural(p + Vector3.Right * 4.5f) - Natural(p - Vector3.Right * 4.5f)), MathF.Abs(Natural(p + Vector3.Back * 4.5f) - Natural(p - Vector3.Back * 4.5f)));
        for (int tries = 0; tries < 6000; tries++)
        {
            if (tries % 10 == 0) yield return 0;
            float yaw = Rolled.NextSingle() * MathF.Tau, low = 0f, top = 0f;
            if (Stand(null, yaw) is not { } at) break;
            if (Slope(at) is not (> 1f and < 3f)) continue;
            if (PlaceOnLegsTest.LeastRise(Zone, plan, at, yaw) is not (> 1.1f and < 3f)) continue;
            _game.Survivor.PlaceOutside((at + Vector3.Up * 0.2f).ToNumerics());
            _game.Survivor.Yaw = yaw;
            _game.Builder.BaseFoot = (l, t) => { (low, top) = (l, t); return MathF.Max(MathF.Round((l + t - 1f) * 0.5f), l); };
            bool found = _game.Builder.FindSite(plan, out Transform3D frame, out _);
            _game.Builder.BaseFoot = null;
            float half = (low + top - 1f) * 0.5f, near = MathF.Round(half), other = near > half ? near - 1f : near + 1f;
            if (!found || half <= low + 0.05f || near < low || other < low + 0.05f || MathF.Abs(half - near) > 0.45f) continue;
            // The earth in each low doorway with the box at one height and at the other: clearly in the way in one at the first, and in none at the other.
            float[] In(float up) => Ways(frame).Where(w => w.Half < 1.2f).SelectMany(w => new[] { -w.Half + 0.5f, w.Half - 0.5f }.SelectMany(a => new[] { 0f, 0.5f }.Select(o => Natural(w.At(o, a)) - w.Sill.Y - up))).ToArray();
            if (In(other - near).Any(g => g is > 0.1f and < 0.7f) || Ways(frame).FirstOrDefault(w => w.Half < 0.6f && Natural(w.At(0f)) - w.Sill.Y is > 0.25f and < 0.47f) is not { } stuck) continue;
            if (Natural(stuck.At(1.5f)) - Natural(stuck.At(6f)) > 3f) continue; // (open ground to walk out onto)
            foreach (int x in Stood(at, yaw)) yield return x;
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
            if (job.Vessel is not { } v) { Fail($"SET-UP MISS: the box with doors wasn't set down: {job.Why}"); yield break; }
            if (MathX.Flat(v.Body.InParentPosition - frame.Origin.ToNumerics()).Length() > 0.1f) { Zone.Remove(v); yield return 0; continue; } // (they slid: another spot)
            for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
            foreach (int x in _drive.Wait(5)) yield return x;
            float foot = v.ToWorld(new N.Vector3(4f, -0.5f, 4f)).Y;
            Check(MathF.Abs(foot - other) < 0.01f, $"where the whole metre nearest half way would leave a door to crouch through, a base goes to the one on the other side of it (half way {half - low:F2} m over the lowest ground; {Natural(stuck.At(0f)) - stuck.Sill.Y:F2} m of earth in its {stuck.Name} door at the nearest, {near - low:F2} m; it stands at {foot - low:F2} m)");
            Way w = Ways(v).First(q => q.Name == stuck.Name);
            Vector3 outside = w.At(Math.Min(Out(w), 15) + 1.5f);
            _game.Survivor.PlaceOutside((w.At(-2.5f) + Vector3.Up * 0.1f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            int jumps = 0;
            foreach (int x in Afoot(outside, () => jumps++)) yield return x;
            Vector3 feet = _game.Survivor.WorldFeet;
            float left = MathF.Max(0f, (outside - w.Sill).Dot(w.Out) - 0.6f - (feet - w.Sill).Dot(w.Out));
            Check(left == 0f && jumps <= 1, $"somebody walks out of that door upright (its {w.Name} door, the ground {Natural(w.At(0f)) - w.Sill.Y:F2} m over its foot as the world made it; {jumps} jumps, {left:F1} m short of the open ground)");
            foreach (int x in DoorShots(v, new() { w }, "upright")) yield return x;
            yield break;
        }
        Fail("SET-UP MISS: no spot near the start where the nearest whole metre leaves a door to crouch through and the other doesn't");
    }

    /// <summary>Straight to a point with W held, a tap of the jump where something stops them.</summary>
    IEnumerable<int> Afoot(Vector3 to, Action jumped)
    {
        float best = float.MaxValue;
        for (int t = 0, still = 0; t < 1200; t++)
        {
            Vector3 feet = _game.Survivor.WorldFeet;
            float left = new Vector2(to.X - feet.X, to.Z - feet.Z).Length();
            if (left < 0.5f) break;
            still = left < best - 0.02f ? 0 : still + 1;
            best = MathF.Min(best, left);
            _drive.Face(new Vector3(to.X, _game.Survivor.WorldEye().Y, to.Z));
            _drive.Controls.Hold(Key.W);
            _drive.Controls.Hold(Key.Space, still is >= 40 and < 44);
            if (still == 40)
            {
                jumped();
                GD.Print($"  (stopped {left:F1} m from there at {feet:F1}: a jump)");
            }
            if (still == 100) still = 0;
            yield return 0;
        }
        _drive.Controls.Hold(Key.W, false);
        _drive.Controls.Hold(Key.Space, false);
        // Down from a jump too: a long one where little pulls them down.
        for (int t = 0, still = 0; t < 900 && still < 30; t++)
        {
            float y = _game.Survivor.WorldFeet.Y;
            yield return 0;
            still = MathF.Abs(_game.Survivor.WorldFeet.Y - y) < 0.002f ? still + 1 : 0;
        }
    }

    /// <summary>A craft standing right before a door's place: the ground it stands on stays, and it doesn't move.</summary>
    IEnumerable<int> Before(Structure plan)
    {
        for (int tries = 0; tries < 24 && Deep(plan, 1.3f, 3.4f, 6f) is { } steep; tries++)
        {
            foreach (int x in Stood(steep.At, steep.Yaw)) yield return x;
            if (!_game.Builder.FindSite(plan, out Transform3D frame, out _)) continue;
            Vector3 On(Int3 way, float o) => frame * (new Vector3(4f, 0.5f, 4f) + new Vector3(way.X, 0f, way.Z) * (4.5f + o));
            // (Ground a craft can stand on, and no cliff: not over the box's own roof.)
            float Falls(Int3 way) => (from i in new[] { -1.5f, 0f, 1.5f } from j in new[] { -1.5f, 0f, 1.5f } select Natural(On(way, 2.8f) + new Vector3(i, 0f, j))).ToList() is var g ? g.Max() - g.Min() : 0f;
            var (name, way, _) = FourDoors.Where(d => Natural(On(d.Out, 2f)) - On(d.Out, 0f).Y is > 1.2f and < 3.5f && Falls(d.Out) < 1.3f).DefaultIfEmpty().MaxBy(d => Natural(On(d.Out, 2f)) - On(d.Out, 0f).Y);
            if (name == null) continue;
            var craft = new Structure(Zone.Data.Catalogue) { Name = "before a door", Mode = CoreMode.Flight };
            foreach (Int3 c in from x in Enumerable.Range(-1, 3) from y in Enumerable.Range(0, 2) from z in Enumerable.Range(-1, 3) select new Int3(x, y, z)) craft.Set(c, Building.Make(craft, Zone.Data.Catalogue.Type("iron-plated")));
            craft.SetCore(new Int3(0, 1, 0), Building.Make(craft, Zone.Data.Catalogue.CoreType), GalHack.Claims.Claim.Sleepers);
            craft.DirtyChunks.Clear();
            Vector3 spot = On(way, 2.8f);
            spot.Y = Natural(spot) + 1f;
            Vessel it = Vessel.Spawn(Zone, craft, spot.ToNumerics(), 0f, landed: true);
            // It comes to rest awake first, so nothing of what it does later is its own settling.
            it.Controller?.Wake(it.Body);
            foreach (int x in _drive.Wait(300)) yield return x;
            N.Vector3 stood = it.Body.InParentPosition;
            it.Controller?.Wake(it.Body);
            foreach (int x in _drive.Wait(180)) yield return x;
            if ((it.Body.InParentPosition - stood).Length() > 0.01f) { GD.Print($"  (the craft slides there by itself, {(it.Body.InParentPosition - stood).Length():F2} m in 3 s: another spot)"); Zone.Remove(it); yield return 0; continue; }
            stood = it.Body.InParentPosition;
            List<Vector3> points = (from i in Enumerable.Range(-3, 7) from j in Enumerable.Range(-3, 7) select it.ToWorld(new N.Vector3(i * 0.5f, 0f, j * 0.5f))).ToList();
            float[] Under() => points.Select(p => new GroundFaces(Zone, p - Vector3.One * 6f, p + Vector3.One * 6f).At(p.X, p.Z).DefaultIfEmpty(-999f).Max()).ToArray();
            float[] was = Under();
            float foot = it.Structure.Cells().Min(c => it.ToWorld(StructureBridge.CellCenter(it.Structure, c.pos)).Y) - 0.5f;
            GD.Print($"  (the craft's foot {foot - was.Min():F1} m over the lowest ground within a metre of its middle, {foot - was.Max():F1} m over the highest)");
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
            if (job.Vessel is not { } v) { Fail($"SET-UP MISS: no box went down by the craft: {job.Why}"); yield break; }
            foreach (int x in _drive.Wait(180)) yield return x;
            float[] now = Under();
            GD.Print($"  (the ground under it by the point, m less: {string.Join(" ", was.Zip(now, (a, b) => $"{a - b:F1}"))}; {Ways(v).First(w => w.Name == name).Out:F1} out)");
            float most = was.Zip(now, (a, b) => MathF.Abs(a - b)).Max(), moved = (it.Body.InParentPosition - stood).Length(), off = MathX.Flat(v.Body.InParentPosition - frame.Origin.ToNumerics()).Length();
            if (off > 0.1f) { GD.Print($"  (it went down {off:F0} m from there: another spot)"); Zone.Remove(v); Zone.Remove(it); yield return 0; continue; }
            Check(most < 0.02f && moved < 0.05f, $"the ground under a craft standing before a door is left as it was, and the craft with it ({name} door, {Bank(Ways(v).First(w => w.Name == name)):F1} m of earth before it; the ground under it changed by {most:F2} m at most, the craft moved {moved:F2} m in 3 s)");
            foreach (int x in DoorShots(v, Ways(v).Where(w => w.Name == name).ToList(), "craft")) yield return x;
            yield break;
        }
        Fail("SET-UP MISS: no slope with a door deep enough to stand a craft before");
    }

    /// <summary>The box set down low by a road, and by a place's own ground, a door towards it: neither loses a cell.</summary>
    IEnumerable<int> ByRoad(Structure plan)
    {
        var source = Zone.Planet.Source;
        // Every road of the world and every place, not only those by the start: some have none near it.
        var roads = Zone.Planet.Infra.Routes.Where(q => q.Kind != RouteKind.Rail && !q.Maglev && q.Count > 20).ToList(); // (tracks too: some have nothing wider)
        var places = Zone.Planet.Pois.Where(q => q.Stamp != null).ToList();
        Vector3 Some(bool road)
        {
            if (!road) return places[Rolled.Next(places.Count)].Center is var c ? new Vector3((float)c.X + Rolled.Next(-40, 41), 0f, (float)c.Z + Rolled.Next(-40, 41)) : default;
            var route = roads[Rolled.Next(roads.Count)];
            int k = Enumerable.Range(0, 10).Select(_ => Rolled.Next(10, route.Count - 10)).FirstOrDefault(i => route.Span[i] == RoadSpan.Ground, 10);
            return new((float)route.X[k], 0f, (float)route.Z[k]);
        }
        foreach (bool road in new[] { true, false })
        {
            bool On(Vector3 p) => source.Built(Planets.Gen.Mathx.WrapX(p.X, Zone.Planet.Width), Planets.Gen.Mathx.Wrap(p.Z, Zone.Planet.Height), out bool deck) is var built && (road ? deck : built >= 1f);
            bool Any(Vector3 p) => source.Built(Planets.Gen.Mathx.WrapX(p.X, Zone.Planet.Width), Planets.Gen.Mathx.Wrap(p.Z, Zone.Planet.Height), out bool deck) > 0f || deck;
            string what = road ? "a road" : "a place";
            Vessel v = null;
            for (int i = 0; i < 6000 && v == null && (road ? roads.Count : places.Count) > 0; i++)
            {
                float turn = Rolled.Next(4) * MathF.PI * 0.5f;
                Vector3 p = Zone.Planet.NearestCopy(Some(road), Zone.Start);
                p = new(MathF.Round(p.X), 0f, MathF.Round(p.Z));
                if (!On(p)) continue;
                // Out from it the way a front door faces back, to its edge: the box's front wall two metres and a half past that, clear of it all.
                Vector3 back = new Basis(Vector3.Up, turn) * Vector3.Back;
                int edge = Enumerable.Range(1, 30).FirstOrDefault(k => !On(p + back * k));
                if (edge == 0) continue;
                Vector3 front = p + back * (edge + 2);
                var basis = new Basis(Vector3.Up, turn);
                if ((from x in Enumerable.Range(-5, 11) from z in Enumerable.Range(-1, 11) select front + basis * new Vector3(x, 0f, z + 0.5f)).Any(q => road ? On(q) : On(q) || Natural(q) < Zone.Planet.Source.WaterLevel + 1f)) continue;
                Vector3 origin = front + basis * new Vector3(-4f, 0f, 1f);
                origin.Y = Natural(front) - 2.5f;
                v = Vessel.SpawnBase(Zone, Blueprint.Load(Blueprint.Save(plan), plan.Catalogue, out _), origin.ToNumerics(), turn);
            }
            if (v == null) { Fail($"SET-UP MISS: no spot by {what} anywhere for the box with doors ({roads.Count} roads and tracks, {places.Count} places)"); continue; }
            v.ClearGround(rooms: true);
            foreach (int x in _drive.Wait(2)) yield return x;
            Way w = Ways(v).First(q => q.Name == "front");
            int lost = 0, before = 0;
            var (lo, hi) = Box(v, 18f);
            var undug = new ChunkStore(Zone.Planet.Terrain.Store.Base);
            for (int x = Mathf.FloorToInt(lo.X); x <= hi.X; x++) for (int z = Mathf.FloorToInt(lo.Z); z <= hi.Z; z++)
            {
                bool carries = On(new(x + 0.5f, 0f, z + 0.5f));
                for (int y = Mathf.FloorToInt(lo.Y); y <= hi.Y; y++)
                {
                    var cell = Zone.Planet.Terrain.Canonical(new(x, y, z));
                    if (!Zone.Planet.Terrain.Store.IsRemoved(cell) || !undug.IsSolid(cell)) continue;
                    if (carries) lost++;
                    else if (InWay(w, new(x + 0.5f, y + 0.5f, z + 0.5f), 0.1f)) before++;
                }
            }
            float reach = Enumerable.Range(0, 40).Select(k => k * 0.25f).FirstOrDefault(o => On(w.At(o)), 99f);
            if (!(Bank(w) > 1f) || reach > 6f) { Fail($"SET-UP MISS: the box by {what} has {Bank(w):F1} m of earth before its door, {what} {reach:F1} m off"); continue; }
            Check(lost == 0, $"the ground before a door is cleared no further than {what} it would carry ({what} {reach:F1} m before a door with {Bank(w):F1} m of earth over its foot; {before} cells cleared short of it, {lost} of its own gone)");
            Zone.Remove(v);
            yield return 0;
        }
    }

    /// <summary>On level ground a base sits as it did, on the lowest ground under it, and nothing is dug before its doors.</summary>
    IEnumerable<int> Level(Structure plan)
    {
        for (int i = 0; i < 3000; i++)
        {
            float yaw = Rolled.NextSingle() * MathF.Tau, a = Rolled.NextSingle() * MathF.Tau, d = 60f + Rolled.NextSingle() * 1500f;
            Vector3 at = Zone.Grounds.NaturalAt(Zone.Start.X + MathF.Cos(a) * d, Zone.Start.Z + MathF.Sin(a) * d);
            if (Zone.Vessels.Any(v => MathX.Flat(v.Body.InParentPosition - at.ToNumerics()).Length() < 120f) || Zone.Planet.Source.StampsAt(at.X, at.Z).Any() || PlaceOnLegsTest.LeastRise(Zone, plan, at, yaw) is not < 0.45f) continue;
            foreach (int x in Stood(at, yaw)) yield return x;
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
            if (job.Vessel is not { } v) { Fail($"SET-UP MISS: the box with doors wasn't set down on level ground: {job.Why}"); yield break; }
            var under = (from x in Enumerable.Range(0, 19) from z in Enumerable.Range(0, 19) select Natural(v.ToWorld(new N.Vector3(x * 0.5f - 0.5f, 0f, z * 0.5f - 0.5f)))).ToList();
            float foot = v.ToWorld(new N.Vector3(4f, -0.5f, 4f)).Y;
            List<Way> ways = Ways(v);
            var (dug, _) = DugRound(v, ways);
            if (under.Max() - under.Min() > 0.5f || ways.Max(Bank) > AStep) { Zone.Remove(v); yield return 0; continue; }
            Check(dug == 0 && MathF.Abs(foot - under.Min()) < 0.15f, $"on level ground a base sits on the lowest ground under it as before, and nothing is dug before its doors (the ground falls {under.Max() - under.Min():F2} m; its foot {foot - under.Min():F2} m over the lowest; up to {ways.Max(Bank):F2} m over a door's foot before one; {dug} cells dug)");
            yield break;
        }
        Fail("SET-UP MISS: no level ground near the start for the box with doors");
    }

    /// <summary>--shots: out through each door, open, from inside, and the way out from over it.</summary>
    IEnumerable<int> DoorShots(Vessel v, List<Way> ways, string when = "doors")
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        Directory.CreateDirectory(dir);
        foreach (Way w in ways)
        {
            Vector3 by = w.At(5f, w.Half + 2.5f);
            _game.Survivor.PlaceOutside(new N.Vector3(by.X, Natural(by) + 0.2f, by.Z));
            foreach (int x in _drive.UntilSettled(40)) yield return x;
            foreach (int x in Harness.Noon(Zone, w.Sill)) yield return x;
            foreach (int x in _drive.Wait(60)) yield return x;
            var feet = Zone.Doors.Feet;
            Zone.Doors.Feet = () => new[] { w.At(-1.2f) }; // STAGING: it opens as for somebody inside it
            var lamp = new OmniLight3D { OmniRange = 20f, LightEnergy = 1.5f, Position = w.At(-3.5f) + Vector3.Up * 2f }; // STAGING: the box has no lights
            Zone.AddChild(lamp);
            foreach (int x in Snap(w.At(-3.6f) + Vector3.Up * 1.6f, w.At(2f) + Vector3.Up * 1f, $"{dir}/{World.Kind}-{when}-{w.Name}-in.png")) yield return x;
            lamp.QueueFree();
            Vector3 eye = w.At(10f, 5f);
            eye.Y = MathF.Max(Natural(eye), w.Sill.Y) + 4f;
            foreach (int x in Snap(eye, w.At(1.5f) + Vector3.Up * 0.8f, $"{dir}/{World.Kind}-{when}-{w.Name}-out.png")) yield return x;
            Zone.Doors.Feet = feet;
        }
    }
}
