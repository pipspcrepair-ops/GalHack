using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Orbit;
using Slice.Vessels;
using Slice.Worlds;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// What comes down among plants with nobody near, where they are no more solid than the ground: they turned solid inside it when somebody came, threw a hulk metres up and shook it for good. The land
/// isn't cleared here, as it is for every other fall in this scene.
/// </summary>
public partial class WreckFallTest
{
    /// <summary>What this world has nothing for: said where it comes to that, and again in the scene's last lines.</summary>
    readonly List<string> _notHere = new();

    void NotHere(string what, string why)
    {
        GD.Print($"  ({why}: {what} not looked at)");
        _notHere.Add($"{what} ({why})");
    }

    IEnumerable<int> InAWood()
    {
        var ticks = new WorldTick(this);
        ulong roll = Rolled();
        Structure hulk = Hulk(roll);
        float cell = hulk.Grid.CellSize;
        // Where the most stands in it as it will lie. On flat ground first; where little grows, over the tallest there is.
        var spots = new List<(Vector3 Pad, float Yaw, int Plants)>();
        int built = 0;
        bool Built(Vector3 at, float yaw) => OnBuilt(hulk, at, yaw) && ++built > 0;
        for (int k = 0; k < 4; k++)
        {
            float yaw = Mathf.DegToRad(k * 40f);
            Vector3 p = _play.FlatSpot(_game.Start + new Vector3(k is 1 or 3 ? 900f : 0f, 0f, k >= 2 ? 900f : 0f), 300f, 2f, 0.3f, span: 30f, dry: 40f, taken: at => Built(at, yaw));
            spots.Add((p, yaw, StandIn(hulk, p, yaw).Count));
            yield return 0;
        }
        Vector3 pad = spots.MaxBy(s => s.Plants).Pad;
        int known = 0;
        if (spots.Max(s => s.Plants) < 3)
        {
            List<FloraSolid> near = null;
            foreach (int x in Known(_game.Start, 300f, l => near = l)) yield return x;
            known = near.Count;
            var tall = near.Where(s => !s.IsCanopy && !Zone.Planet.Felled.Contains(s.Id)).Select(s => Zone.Planet.NearestCopy(s.Center, _game.Start) + Vector3.Up * s.Extents.Y)
                .Where(p => p.DistanceTo(_game.Start) > 90f && Dry(p)).OrderByDescending(p => p.Y - Zone.Grounds.Natural(p.X, p.Z)).Take(24).ToList();
            foreach (Vector3 top in tall)
                for (int k = 0; k < 4; k++)
                {
                    float yaw = k * MathF.PI * 0.25f;
                    var (min, max) = hulk.Bounds();
                    Vector3 p = top - new Basis(Vector3.Up, yaw) * (new Vector3(min.X + max.X, 0f, min.Z + max.Z) * 0.5f * cell);
                    if (!Built(p, yaw)) spots.Add((Zone.Grounds.NaturalAt(p.X, p.Z), yaw, StandIn(hulk, p, yaw).Count));
                    yield return 0;
                }
        }
        spots = spots.Where(s => s.Plants > 0).OrderByDescending(s => s.Plants).Take(3).ToList();
        GD.Print($"  (as a hulk lies, {string.Join(", ", spots.Select(s => $"{s.Plants} plants stand in it at {s.Pad:F0}"))}{(spots.Count == 0 ? "no plant stands in it" : "")}{(known > 0 ? $"; {known} grow within 300 m" : "")}; turned down: {built} on a place's ground)");
        // One rule for all that comes to rest there: a piece of a hull, and a craft nobody flies. (Before the big one: the code has run before a tick of it is timed.)
        var lie = new List<(string What, int Stood, int Alone, int Left, float Moved, bool Rests, bool Whole)>();
        var none = new List<string>();
        foreach (string what in new[] { "a piece", "a craft", "a piece out of a save" })
            foreach (int x in OnAPlant(what, pad, l => lie.Add(l), none.Add)) yield return x;
        Check(lie.Count + none.Count == 3 && lie.All(l => l is { Alone: 0, Left: 0, Rests: true, Whole: true } && l.Moved < 0.1f),
            $"no plant stands in a piece of a hull, let go or put back out of a save, or a craft nobody flies, that came down on it with nobody near ({string.Join("; ", lie.Select(l => $"{l.What}: {l.Stood} as it came to rest, {l.Alone} two seconds after, {l.Left} with somebody there, moved {l.Moved:F2} m, {(l.Rests ? "at rest" : "NOT AT REST")}, {(l.Whole ? "whole" : "HARMED")}"))}{(none.Count > 0 ? $"; nothing that grows there reaches {string.Join(" or ", none)}" : "")})");

        // (Low things under a hull that spans them all: worked out from the land and the hull, not from its having missed them.)
        if (spots.Count == 0) { NotHere("a big wreck come down among plants", "nothing that grows there reaches a hulk as it lies"); yield break; }
        Vessel v = null;
        HashSet<Vessel> others = null;
        int stood = 0, left = 0, felled = 0;
        foreach (var at in spots)
        {
            foreach (int x in Off(at.Pad, 600f)) yield return x;
            // (From half a metre: what a harder fall breaks off her comes down on her after her, 29 Dec, five blocks at 8.5 m/s, and that harm is the fall's.)
            others = Zone.Vessels.ToHashSet();
            v = Loose(Hulk(roll), at.Pad with { Y = Lying(hulk, at.Pad, at.Yaw) + 0.5f }, MathX.Yaw(at.Yaw));
            for (int t = 0; t < 60 * 30 && !Zone.Held.Contains(v.Body); t++) yield return 0;
            if (!Zone.Held.Contains(v.Body)) throw new InvalidOperationException("SET-UP MISS: it is never held");
            felled = Zone.Planet.Felled.Count;
            foreach (int x in Within(v, n => stood = n)) yield return x;
            if (stood > 0) break;
            GD.Print($"  (at {at.Pad:F0} no plant stands in it, of {at.Plants} looked for: another spot)");
            foreach (Vessel o in Zone.Vessels.Where(o => !others.Contains(o)).ToList()) Zone.Remove(o);
            yield return 0;
        }
        if (stood == 0) throw new InvalidOperationException($"SET-UP MISS: no plant stands in it on any of {spots.Count} spots");
        // Somebody at one end of it, the tick after: the ground is solid before what stands in it is known.
        Vector3 mid = v.Body.WorldCenterOfMass.ToGodot(), one = v.ShapeCorners().MaxBy(c => new Vector2(c.X - mid.X, c.Z - mid.Z).Length()), along = ((one - mid) with { Y = 0f }).Normalized();
        int broke = Zone.Vessels.Count(o => o != v && !others.Contains(o)), down = 0;
        for (; down < 60 * 60 && Zone.Vessels.Any(o => o != v && !others.Contains(o) && !Zone.Held.Contains(o.Body) && !o.Body.Asleep); down++) yield return 0;
        GD.Print($"  ({broke} pieces broke off it; the last lay still {down / 60f:F1} s after it was held)");
        var whole = Whole(v);
        var hits = new List<string>();
        void Hit(ImpactInfo i) { if (i.Body == v.Body || i.Other == v.Body) hits.Add($"{i.Speed:F1} m/s, {i.Body.Label} ({i.Body.Kind}, {i.Body.Mass:F0} kg) on {i.Other?.Label ?? i.Surface.ToString()}, {i.Damage:F2} harm, {i.Point.Y - mid.Y:F1} m over its middle"); }
        Zone.Physics.Impact += Hit;
        var goes = new Freed(this, v);
        ticks.Clear();
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(one.X + along.X * 4f, one.Z + along.Z * 4f) + Vector3.Up * 0.3f).ToNumerics());
        int free = -1, slept = -1;
        float up = 0f;
        (double Ms, int Tick) worst = default;
        for (int t = 0; t < 60 * 60 && (slept < 0 || t - slept < 300); t++)
        {
            yield return 0;
            if (free < 0 && ticks.Worst > worst.Ms) worst = (ticks.Worst, t);
            if (free < 0 && !Zone.Held.Contains(v.Body)) free = t;
            up = MathF.Max(up, v.Body.WorldCenterOfMass.Y - mid.Y);
            goes.Tick();
            slept = free < 0 || !v.Body.Asleep ? -1 : slept < 0 ? t : slept;
        }
        Zone.Physics.Impact -= Hit;
        goes.Done();
        foreach (int x in Within(v, n => left = n)) yield return x;
        var after = Whole(v);
        GD.Print($"  (the world's own tick, from when it was held to when it was let go: {worst.Ms:F2} ms at the most, on the {worst.Tick}th; {Zone.Planet.Felled.Count - felled} plants felled, {Zone.Planet.Felled.Count} on the world's list; {Slice.Surface.TickJobs.LateByName}; {Slice.Surface.TickJobs.ByName})");
        GD.Print($"  (how it moves from when it was let go, its fastest corner each half second, cm/s: {goes.Moved()}; under 3 cm/s for good after {goes.StillAfter(0.03f):F1} s, 5 after {goes.StillAfter(0.05f):F1}, 10 after {goes.StillAfter(0.1f):F1})");
        foreach (int x in Pictured(v, one, "in-a-wood", mid, along.Cross(Vector3.Up) * 105f + Vector3.Up * 45f)) yield return x;
        Check(free >= 0 && slept >= 0 && slept - free < 60 * 30 && up < 0.3f && left == 0 && goes.Worth && worst.Ms < MostTick,
            $"nor in a big wreck come down among them, which lies still where it is when somebody walks up to it ({v.Structure.Count} blocks, {stood} plants in it as it came to rest, {left} now; {(free < 0 ? "never let go" : $"let go after {free / 60f:F1} s")}, {(slept < 0 ? "AWAKE after a minute" : $"asleep {(slept - free) / 60f:F1} s after")}, thrown up {up:F2} m; {after.Blocks} blocks at {after.Hp:F0} for {whole.Blocks} at {whole.Hp:F0}, harm {after.Harm:F2} for {whole.Harm:F2}{(hits.Count == 0 ? "" : $", hit {hits.Count} times: {string.Join("; ", hits.Take(8))}")}; {goes}; the world's own tick {worst.Ms:F1} ms at the most)");
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>How high the origin of a hull is as it comes to lie there, level: its lowest corner over the land on the land.</summary>
    float Lying(Structure s, Vector3 at, float yaw)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize, high = float.NegativeInfinity;
        int wide = max.X - min.X + 1;
        int[] under = s.Undersides();
        var turned = new Basis(Vector3.Up, yaw);
        for (int i = 0; i < under.Length; i++)
        {
            if (under[i] == int.MaxValue) continue;
            Vector3 p = at + turned * (new Vector3(min.X + i % wide, 0f, min.Z + i / wide) * cell);
            high = MathF.Max(high, Zone.Grounds.Natural(p.X, p.Z) - (under[i] - 0.5f) * cell);
        }
        return high;
    }

    /// <summary>The plants and boulders that stand in it as it lies there: rooted under a block of it and half a metre higher than that block's underside.</summary>
    List<(long Plant, N.Vector3 Root, float Top)> StandIn(Structure s, Vector3 at, float yaw)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        int wide = max.X - min.X + 1;
        int[] under = s.Undersides();
        var frame = new Transform3D(new Basis(Vector3.Up, yaw), at with { Y = Lying(s, at, yaw) });
        return Zone.InTheWay(s, frame, 0f).Where(w =>
        {
            Vector3 p = frame.AffineInverse() * Zone.Planet.NearestCopy(w.Root.ToGodot(), at) / cell;
            int x = Mathf.RoundToInt(p.X) - min.X, z = Mathf.RoundToInt(p.Z) - min.Z;
            return x >= 0 && x < wide && z >= 0 && x + z * wide < under.Length && under[x + z * wide] != int.MaxValue && w.Top > (under[x + z * wide] - 0.5f) * cell + 0.5f;
        }).ToList();
    }

    /// <summary>
    /// What comes to rest across the edge of the solid ground, among plants: a column (16 m) of the ground stays solid behind somebody who walks off, and what comes down with one end over it alone has the
    /// ground solid under that end and not under the rest. Plants have bodies on the one side, which it comes to rest against, and none on the other, where those it lies in are felled. None is left standing
    /// in it there, then or once somebody has come to its other end, and none is felled twice. A piece that lies on its solid side with the rest out over the edge, and a hulk that has to be held.
    /// </summary>
    IEnumerable<int> AcrossTheEdge()
    {
        (bool Clean, string Told)? lay = null;
        var tried = 0;
        // The piece: seven metres of plates standing on more of them under its solid side alone, the rest of it out over the edge clear of the ground, where a plant within two metres of the edge goes up
        // through it. It lies still on what is solid: no corner of it is ever down on ground that isn't.
        float cell = new Structure(Zone.Data.Catalogue).Grid.CellSize;
        int wide = Mathf.CeilToInt(7f / cell);
        Vector3 corner = new(0.5f * (wide - 1) * cell, -0.5f * cell, 0.5f * (wide - 1) * cell);
        Structure Ledge(int side)
        {
            var s = new Structure(Zone.Data.Catalogue) { Name = "Ledge" };
            for (int x = 0; x < wide; x++)
                for (int z = 0; z < wide; z++)
                {
                    s.Set(new Int3(x, 1, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
                    if ((x * cell - corner.X) * side - 1f + 0.5f * cell < -0.3f) s.Set(new Int3(x, 0, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
                }
            s.DirtyChunks.Clear();
            return s;
        }
        List<FloraSolid> near = null;
        int known = 0, all = 0, looked = 0;
        var search = System.Diagnostics.Stopwatch.StartNew();
        // What each rule of the search turned down, in their order.
        var rules = new[] { "low, leaning or felled", "no higher than the piece's floor", "away from a column's edge", "wet on the solid side", "another plant there", "not flat there", "on a place's ground" };
        var refused = new int[rules.Length];
        bool Kept(int rule, bool good)
        {
            if (!good) refused[rule]++;
            return good;
        }
        float Steep(Vector3 p) => new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back }.Max(d => MathF.Abs(Zone.Grounds.Natural(p.X + 3f * d.X, p.Z + 3f * d.Z) - Zone.Grounds.Natural(p.X, p.Z)));
        // (Round four centres; where more than next to nothing grows, round more of them, further and further off, till one is found: low scrub on dunes has a tree in thirty, and an edge every sixteen metres.)
        for (int k = 0; k < Centres.Count && lay == null && (k < 4 || known >= 160); k++)
        {
            Vector3 centre = Zone.Grounds.NaturalAt(_game.Start.X + Centres[k].X, _game.Start.Z + Centres[k].Z);
            foreach (int x in Known(centre, 300f, l => near = l)) yield return x;
            if (k < 4) known += near.Count;
            (all, looked) = (all + near.Count, k + 1);
            var by = near.Where(s => Kept(0, !s.IsCanopy && !Zone.Planet.Felled.Contains(s.Id) && (s.IsTrunk ? s.Extents.Y > 1f && MathF.Abs(s.Basis.Y.Normalized().Y) > 0.9f : s.Extents.Y > 0.5f)))
                .Select(s => (s.Id, Top: s.Center.Y + s.Extents.Y * (s.IsTrunk ? MathF.Abs(s.ShapeTransform.Basis.Y.Normalized().Y) : 1f), At: Zone.Planet.NearestCopy(s.Center, centre) - (s.IsTrunk ? s.ShapeTransform.Basis.Y.Normalized() * MathF.Sign(s.ShapeTransform.Basis.Y.Y) * s.Extents.Y : Vector3.Up * s.Extents.Y)))
                .Where(p => Kept(1, Zone.Grounds.Natural(p.At.X, p.At.Z) is var y && p.At.Y < y && p.Top > y + 1.6f * cell && p.At.DistanceTo(_game.Start) > 60f))
                .Select(p => (p.Id, p.At, Column: Mathf.FloorToInt(p.At.X / Column), In: p.At.X - Mathf.Floor(p.At.X / Column) * Column))
                .Where(p => Kept(2, p.In is > 0.3f and < 2f or > Column - 2f and < Column - 0.3f))
                .Select(p => (p.At, Side: p.In < 2f ? 1 : -1, Solid: p.In < 2f ? p.Column - 1 : p.Column + 1, Edge: (p.In < 2f ? p.Column : p.Column + 1) * Column))
                // (None on the solid side to prop it up.)
                .Where(p => Kept(3, Enumerable.Range(0, 9).All(q => Dry(new Vector3(p.Edge - p.Side + (q % 3 - 1) * 4f, 0f, p.At.Z + (q / 3 - 1) * 4f)))))
                .Where(p => Kept(4, !near.Any(s => (Zone.Planet.NearestCopy(s.Center, p.At) - p.At) is var d && MathF.Abs(d.Z) < 6f && (d.X + p.At.X - p.Edge) * p.Side is < 0f and > -7f)))
                // (It is let go level, a metre over the land under its middle: no slope may reach up to it.)
                .Where(p => Kept(5, Enumerable.Range(0, 9).Max(q => Zone.Grounds.Natural(p.Edge - p.Side + (q % 3 - 1) * 3.5f, p.At.Z + (q / 3 - 1) * 3.5f)) - Zone.Grounds.Natural(p.Edge - p.Side, p.At.Z) < 0.7f))
                .Where(p => Kept(6, !OnBuilt(new Vector3(p.Edge - p.Side, 0f, p.At.Z), 0f, new Vector3(-5f, 0f, -5f), new Vector3(5f, 0f, 5f))))
                .OrderBy(p => Steep(p.At)).Take(8).ToList();
            foreach (var p in by)
            {
                tried++;
                bool there = false;
                foreach (int x in Behind(p.Solid, p.Side, p.At.Z, t => there = t)) yield return x;
                if (!there) continue;
                // Its middle a metre on the solid side.
                Vector3 middle = Zone.Grounds.NaturalAt(p.Edge - p.Side, p.At.Z);
                foreach (int x in Lay(Ledge(p.Side), new Transform3D(Basis.Identity, middle - corner), 1f, p.At + Vector3.Right * (p.Side * 9f), "across-a-piece", l => lay = l, clear: 0.2f)) yield return x;
                if (lay != null) break;
            }
        }
        string turned = string.Join(", ", rules.Zip(refused, (w, n) => $"{n} {w}"));
        GD.Print($"  (a plant at a column's edge: {search.Elapsed.TotalSeconds:F1} s, {tried} spots tried, something solid in it where it was let go in {_letInto}, {all} plants round {looked} centres, turned down: {turned})");
        // (A plant within two metres of an edge, on dry flat ground with none on its other side, is one of a few dozen; both ends of a hulk over some takes a wood.)
        if (lay == null && known < 160) NotHere("a piece of a hull across the edge of the solid ground", $"next to nothing grows there, {known} plants and boulders within 300 m of four spots, none at the edge of a column for it to come down on, {tried} spots tried");
        else if (lay is not { } piece) throw new InvalidOperationException($"SET-UP MISS: no piece came to rest across the edge of the solid ground with a plant in it ({tried} spots tried; {all} plants within 300 m of {looked} spots, turned down: {turned})");
        else Check(piece.Clean, $"a piece of a hull come to rest across the edge of the solid ground has no plant left standing in it past that, and none is felled twice{Let} ({piece.Told})");

        // The hulk, along the map's own way, all but its near end past the solid ground.
        ulong roll = Rolled();
        GD.Print($"  (across-a-hulk: roll {roll})");
        lay = null;
        string sought = null;
        foreach (int x in LaidAcross(() => Hulk(roll), Column - 0.5f, "across-a-hulk", (l, told) => (lay, sought) = (l, told), wood: known >= 400)) yield return x;
        if (lay == null && known < 400) NotHere("a hulk across the edge of the solid ground", $"next to nothing grows there, {known} plants and boulders within 300 m of four spots, and it came to rest in none: {sought}");
        else if (lay is not { } big) throw new InvalidOperationException($"SET-UP MISS: no hulk came to rest across the edge of the solid ground with plants in it ({sought}; {known} plants within 300 m of four spots)");
        else Check(big.Clean, $"nor has a hulk come to rest across the edge of the solid ground{Let} ({big.Told})");

        // A Frigate's wreck, half of it over ground that is solid, some of that kept round somebody, on its last six metres down: what grows under its other half, and stands in it by now, may not turn
        // solid there before it lies.
        Structure Half() => TestRows.Ours(Zone.Data.Blueprint("frigate.gbp"));
        var (first, last) = Half().Bounds();
        lay = null;
        foreach (int x in LaidAcross(Half, 0.5f * Math.Max(last.X - first.X + 1, last.Z - first.Z + 1) * cell, "half-on-solid-ground", (l, told) => (lay, sought) = (l, told), wood: known >= 400, from: 6f)) yield return x;
        if (lay == null && known < 400) NotHere("a Frigate's wreck half on solid ground", $"next to nothing grows there, {known} plants and boulders within 300 m of four spots, and it came to rest in none: {sought}");
        else if (lay is not { } half) throw new InvalidOperationException($"SET-UP MISS: no Frigate came to rest half on solid ground with plants in its other half ({sought}; {known} plants within 300 m of four spots)");
        else Check(half.Clean, $"nor has a Frigate's wreck come down half on solid ground and half off it, which nothing throws up on its way{Let} ({half.Told})");
    }

    /// <summary>How far from the start what grows at an edge is looked for, m each way: the four that were always looked round, then more, further and further off.</summary>
    static readonly List<(float X, float Z)> Centres = Enumerable.Range(0, 81).Select(c => (X: c % 9 - 4, Z: c / 9 - 4)).OrderBy(c => c.X is 0 or 1 && c.Z is 0 or 1 ? 0 : c.X * c.X + c.Z * c.Z)
        .Select(c => (c.X * 900f, c.Z * 900f)).ToList();

    /// <summary>
    /// What comes down along the map's own way, so much of it over the last of the solid ground and the rest past it: where the most stands in its way, over both, round four centres; where none of those
    /// will do, round one more at a time.
    /// </summary>
    /// <param name="on">How much of its length is over the solid ground, m.</param>
    /// <param name="lay">What came of it (<see cref="Lay"/>), and how it was looked for.</param>
    /// <param name="wood">More than next to nothing grows there: it is worth looking round more than the four.</param>
    /// <param name="from">How high it is let go from, m, where nothing grows on its solid side; 0: from over the highest that does there, where some does.</param>
    IEnumerable<int> LaidAcross(Func<Structure> made, float on, string name, Action<(bool Clean, string Told)?, string> lay, bool wood, float from = 0f)
    {
        const int Most = 25; // (centres, the furthest 2.5 km off: 3 to 5 s each, and the whole scene has 15 minutes in the gate)
        (bool, string)? came = null;
        Structure s = made();
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize, low = min.Y * cell - cell * 0.5f, turn = max.X - min.X > max.Z - min.Z ? 0f : MathF.PI * 0.5f;
        var search = System.Diagnostics.Stopwatch.StartNew();
        // What each rule of the search turned down, in their order, and what came of the rest.
        int looked = 0, ways = 0, wet = 0, built = 0, bare = 0, clear = 0, tried = 0, loose = 0, into = _letInto;
        for (int first = 0; first < Most && came == null && (first == 0 || wood); first = looked)
        {
            var spots = new List<(int Least, Transform3D At, int Solid, int Side, Vector3 Other, float Over, List<(long, N.Vector3)> Under)>();
            for (int k = first * 3; k < (first == 0 ? 4 : first + 1) * 3; k++)
            {
                // (A pad at each centre, and beside it at a hull's width both ways.)
                Vector3 pad = _play.FlatSpot(_game.Start + new Vector3(Centres[k / 3].X, 0f, Centres[k / 3].Z), 300f, 2f, 0.3f, span: 30f, dry: 40f) + Vector3.Back * ((k % 3 - 1) * 30f);
                foreach (int side in new[] { 1, -1 })
                    foreach (float yaw in new[] { turn, turn + MathF.PI })
                    {
                        ways++;
                        var basis = new Basis(Vector3.Up, yaw);
                        var ends = new[] { min, max }.Select(c => basis * (new Vector3(c.X, 0f, c.Z) * cell)).ToArray();
                        float near = ends.Min(e => e.X) - 0.5f * cell, far = ends.Max(e => e.X) + 0.5f * cell, end = pad.X + (side > 0 ? near : far);
                        int solid = Mathf.FloorToInt((end + side * MathF.Max(0f, on - Column + 0.5f)) / Column);
                        float edge = (side > 0 ? solid + 1 : solid) * Column;
                        pad.X += edge - side * on - end;
                        var at = new Transform3D(basis, pad with { Y = Lying(s, pad, yaw) });
                        Vector3 other = pad + new Vector3(side > 0 ? far + 8f : near - 8f, 0f, 0f);
                        if (!Dry(other) || !Dry(pad)) { wet++; continue; }
                        if (OnBuilt(s, pad, yaw)) { built++; continue; }
                        bool Over(N.Vector3 root) => (Zone.Planet.NearestCopy(root.ToGodot(), pad).X - edge) * side < 0f;
                        var way = Zone.InTheWay(s, at, 0f);
                        yield return 0;
                        // (Let go from over the highest on its solid side: it comes down on those, as nothing comes to lie inside a trunk the engine has.)
                        var over = way.Where(w => Over(w.Root)).ToList();
                        int beside = StandIn(s, pad, yaw).Count(w => !Over(w.Root));
                        yield return 0;
                        if (from <= 0f && over.Count == 0) bare++;
                        else if (beside == 0) clear++;
                        else spots.Add((from > 0f ? beside : Math.Min(over.Count, beside), at, solid, side, other, from > 0f ? from : MathF.Max(0.5f, over.Max(w => w.Top) - low + 0.5f), over.Select(w => (w.Plant, w.Root)).ToList()));
                    }
            }
            looked = first == 0 ? 4 : first + 1;
            // (One let go from so low comes down where nothing grows on its solid side; in a wood, where no spot is so, what grows there is taken away first.)
            foreach (var p in spots.OrderBy(p => from > 0f && p.Under.Count > 0).ThenByDescending(p => p.Least).Take(4))
            {
                tried++;
                if (from > 0f && p.Under.Count > 0)
                {
                    GD.Print($"  (STAGING, {name}: {p.Under.Count} plants taken away under its solid half, no spot being without)");
                    Zone.Uproot(p.Under);
                }
                bool there = false;
                foreach (int x in Behind(p.Solid, p.Side, p.At.Origin.Z, t => there = t)) yield return x;
                if (!there) { loose++; continue; }
                GD.Print($"  ({name}: placed {p.At.Origin.X},{p.At.Origin.Y},{p.At.Origin.Z},{p.At.Basis.GetEuler().Y},{p.Over},{p.Solid},{p.Side},{p.Other.X},{p.Other.Z})");
                foreach (int x in Lay(made(), p.At, p.Over, p.Other, name, l => came = l)) yield return x;
                if (came != null) break;
            }
        }
        string told = $"{search.Elapsed.TotalSeconds:F1} s, {ways} ways to lie round {looked} centres, turned down: {wet} wet, {built} on a place's ground, {(from > 0f ? "" : $"{bare} with nothing in its way over the solid ground, ")}{clear} with nothing standing in it past the edge; {tried} tried, "
            + $"the ground not solid under one end alone in {loose}, something solid in it where it was let go in {_letInto - into}";
        GD.Print($"  ({name}: {told})");
        lay(came, told);
    }

    /// <summary>
    /// A wreck let go with a trunk the engine has already in it (row T4.8, "A loose piece never breaks a tree"): --part=trunk alone runs it, on volcanic 3697787615000967428, whose drop it is, and it is red
    /// till a loose piece breaks what it is in.
    /// 30 Dec, a hulk of 47,554 blocks, the trunk 1.24 m in it at the start and 2.5 m a minute later. With what grows past the solid ground felled: seven are, it comes down 0.26 m on to the tops of two on
    /// solid ground and rocks there, 0.1 m/s and 0.3 degrees a second, getting nowhere, not asleep in two minutes more. On main 4aae72267, which fells none: asleep after 49 s, 0.72 m over where it was let
    /// go, that trunk and five more in it. In the game a piece starts so only where what it came off, or was kept as, had the trunk in it: every other drop of this scene starts clear of them.
    /// </summary>
    IEnumerable<int> RoundATrunk()
    {
        var spot = new Transform3D(new Basis(Vector3.Up, -MathF.PI * 0.5f), new Vector3(8650f, 32.111f, 5155.1826f));
        bool there = false;
        foreach (int x in Behind(532, 1, spot.Origin.Z, t => there = t)) yield return x;
        foreach (int x in Known(spot.Origin, 220f, _ => { })) yield return x; // (what grows there is asked for before it is let go, not while it falls)
        Vessel v = Loose(Hulk(797071194535360916), spot.Origin + Vector3.Up * 27.944872f, spot.Basis.GetRotationQuaternion().ToNumerics());
        List<(Vector3 At, float In)> first = null, last = null;
        foreach (int x in Inside(v, l => first = l)) yield return x;
        first.RemoveAll(p => !Zone.Streamer.CollidesAt(p.At));
        if (!there || first.Count == 0) throw new InvalidOperationException("SET-UP MISS: no trunk the engine has is in it as it is let go: the drop is volcanic 3697787615000967428's");
        // Two minutes with nobody at its other end, then one with somebody there.
        var ticks = new WorldTick(this);
        N.Vector3 let = v.Body.WorldCenterOfMass;
        float rest = 0f;
        int slept = -1;
        foreach (int minutes in new[] { 2, 1 })
        {
            if (minutes == 1) _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(8658.5f, spot.Origin.Z) + Vector3.Up * 0.3f).ToNumerics());
            slept = -1;
            for (int t = 0; t < 60 * 60 * minutes && (slept < 0 || t - slept < 300); t++)
            {
                yield return 0;
                slept = !v.Body.Asleep ? -1 : slept < 0 ? t : slept;
            }
            if (minutes == 2) rest = slept / 60f;
        }
        foreach (int x in Inside(v, l => last = l)) yield return x;
        string Deepest(List<(Vector3 At, float In)> l) => l.Count == 0 ? "none" : $"{l.Count}, {l.Max(p => p.In):F2} m of the deepest";
        Check(slept >= 0 && last.Count == 0, $"a wreck let go round a trunk the engine has breaks what it is in and lies still (trees in it, let go: {Deepest(first)}; now: {Deepest(last)}; {(rest > 0f ? $"still {rest:F1} s after it was let go" : "not still two minutes after it was let go")}, {(slept >= 0 ? "and with somebody at its other end" : $"at {v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass).Length():F2} m/s with somebody at its other end")}, {let.Y - v.Body.WorldCenterOfMass.Y:F2} m down; the world's own tick {ticks.Middle:F2} ms, {ticks.Worst:F1} at the most)");
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>What a fall that is no strike covers in a tick, and two centimetres for the measuring, m: one held in the tick it comes down on a tree is in the top of that by no more, unless the engine let it sink.</summary>
    float ATick => Zone.Physics.Rules.Contacts.SafeSpeed / Engine.PhysicsTicksPerSecond + 0.02f;

    /// <summary>How far one held lying may move once it is let go, m, and how much of a plant may be in any then (<see cref="Inside"/>'s own); how soon one held as it came down lies still, s.</summary>
    const float Moves = 0.1f, Falls = 30f;

    /// <summary>How far one may bounce back up on its way down, and how deep a corner of it may be in the ground once it is let go, m: what one strike gives.</summary>
    const float Up = 0.3f;

    /// <summary>How many had something solid in them where they were let go: passed over, each for another spot.</summary>
    int _letInto;

    /// <summary>
    /// How a held wreck goes once it is let go. Held with its middle over what it stands on it lies there, and stays. Held as a corner of it came down (it is held in that tick, whatever it would do next)
    /// it has the end of its fall before it: never higher than it was, but for what it was in the top of a tree, which it is pushed out of; no faster than its way down from the highest it has been gives;
    /// no more harm than the blow its ends come down with is worth, by the game's own rule; still soon.
    /// </summary>
    sealed class Freed
    {
        /// <summary>A block whose underside is so near the ground stands on it, m: the block is tilted with the wreck.</summary>
        const float Lie = 0.1f;

        public readonly bool Lying;
        readonly WreckFallTest _t;
        readonly Vessel _v;
        readonly Transform3D _held;
        readonly N.Vector3 _was;
        readonly Vector3 _foot;
        readonly Vector3[] _corners;
        readonly float[] _highest; // (each corner's, since it was let go)
        readonly (int Blocks, double Hp, float Harm) _whole;
        readonly int _on;
        readonly float _g, _tick, _into;
        /// <summary>How deep a plant was in it as the engine first moved it, m, as far as one is let stand (<see cref="Deep"/>), and whether that has been read. It turned solid with the ground: the engine pushes
        /// it out of that, and it falls so much further. The ground and what is built aren't counted: one held in those is the hold's own fault.</summary>
        float _plant;
        bool _moves;
        float _up, _moved, _more, _fast, _drop, _low, _fell, _hit;
        string _what;
        /// <summary>How far along it a corner is, m from its middle, and how its two ends and its middle have gone since it was let go, m over where they were held.</summary>
        readonly Func<Vector3, float> _along;
        readonly List<(int Tick, float Near, float Far, float Middle)> _ends = new();
        readonly Vector3[] _nearEnd, _farEnd;
        float _struck, _met, _dropped;
        /// <summary>How every loose thing went in the tick before, it among them, and how high each was the last time it lay still: what strikes it may be a piece of it that comes down on it.</summary>
        readonly Dictionary<Body, (N.Vector3 Middle, N.Vector3 Goes, N.Vector3 Turns, float Lay)> _all = new();
        string _onto = "", _loose = "";
        readonly List<string> _path = new();
        /// <summary>Where it was each tick, from when it was let go.</summary>
        readonly List<Transform3D> _went = new();
        int _ticks, _over = -1;

        /// <param name="into">How far it was held in the top of a tree it came down on, m: it is pushed out of that first.</param>
        public Freed(WreckFallTest t, Vessel v, float into = 0f)
        {
            _into = into;
            (_t, _v, _held, _was, _whole) = (t, v, GodotMath.WorldTransformOf(v.Body), v.Body.WorldCenterOfMass, Whole(v));
            (_g, _tick) = (t.Zone.Physics.Zone.Strength, 1f / Engine.PhysicsTicksPerSecond);
            float half = 0.5f * v.Structure.Grid.CellSize;
            var on = v.Structure.Blocks().Select(b => StructureBridge.CellCenter(v.Structure, b.pos).ToGodot()).Where(c => _held * c is var p && p.Y - half - t.Zone.Grounds.Natural(p.X, p.Z) < Lie).ToList();
            _on = on.Count;
            _foot = on.Count > 0 ? on.Aggregate(Vector3.Zero, (a, c) => a + c) / on.Count : default;
            Lying = on.Count > 0 && Enumerable.Range(0, 36).All(k => on.Any(c => (_held * c - _was.ToGodot()) is var d && d.X * MathF.Cos(k * MathF.Tau / 36f) + d.Z * MathF.Sin(k * MathF.Tau / 36f) > 0f));
            _corners = v.ShapeCorners().Select(c => _held.AffineInverse() * c).ToArray();
            _highest = _corners.Select(c => (_held * c).Y).ToArray();
            Vector3 centre = _held.AffineInverse() * _was.ToGodot();
            bool longX = _corners.Max(c => c.X) - _corners.Min(c => c.X) > _corners.Max(c => c.Z) - _corners.Min(c => c.Z);
            _along = c => longX ? c.X - centre.X : c.Z - centre.Z;
            Vector3[] Last(float way) => _corners.Max(c => _along(c) * way) is var last ? _corners.Where(c => _along(c) * way >= 0.98f * last).ToArray() : null;
            (_nearEnd, _farEnd) = (Last(-1f), Last(1f));
            t.Zone.Physics.Impact += Hit;
        }

        /// <summary>Another loose thing, and how much higher or lower it is than where it last lay still.</summary>
        string Piece(Body b) => $"{b.Label} ({_t.Zone.Vessels.FirstOrDefault(v => v.Body == b)?.Structure.Count ?? 0} blocks, {b.Mass / 1000f:F1} t, {(_all.TryGetValue(b, out var o) ? $"{MathF.Abs(o.Middle.Y - o.Lay):F1} m {(o.Middle.Y > o.Lay ? "over" : "under")} where it last lay" : "new")})";

        /// <summary>(The blow is the two's coming together: what it itself brought to it is no more than it went with there. Against what stands still that is the whole of it.)</summary>
        void Hit(ImpactInfo i)
        {
            if (i.Body != _v.Body && i.Other != _v.Body)
            {
                if (i.Other != null || i.Speed <= _dropped) return;
                _dropped = i.Speed;
                _loose = $"; {Piece(i.Body)} struck {i.Surface} at {i.Speed:F1} m/s on tick {_ticks}";
                return;
            }
            float Went(Body b) => b != null && _all.TryGetValue(b, out var w) ? (w.Goes + N.Vector3.Cross(w.Turns, i.Point - w.Middle)).Length() + _g * _tick : float.PositiveInfinity;
            Body other = i.Other == _v.Body ? i.Body : i.Other;
            Transform3D back = GodotMath.WorldTransformOf(_v.Body).AffineInverse();
            string where = $"on tick {_ticks}, {(back * i.Point.ToGodot() - back * _v.Body.WorldCenterOfMass.ToGodot()).Length():F0} m from its middle, {i.Point.Y - _t.Zone.Grounds.Natural(i.Point.X, i.Point.Z):F1} m over the ground";
            float own = other == null ? i.Speed : MathF.Min(i.Speed, Went(_v.Body));
            if (own < i.Speed && i.Speed > _met)
            {
                _met = i.Speed;
                _onto = $"; {Piece(other)} came on to it at {i.Speed:F1} m/s {where}, going {Went(other):F1} m/s there itself and this {Went(_v.Body):F1}: {i.Damage:F2} harm";
            }
            if (own <= _hit) return;
            _hit = own;
            _struck = _along(back * i.Point.ToGodot());
            _what = $"{other?.Label ?? i.Surface.ToString()} {where}";
        }

        public void Tick()
        {
            N.Vector3 middle = _v.Body.WorldCenterOfMass;
            float down = _was.Y - middle.Y, goes = _v.Body.WorldPointVelocity(middle).Length();
            _ticks++;
            if (!_moves && !_t.Zone.Held.Contains(_v.Body) && goes > 0f)
            {
                _moves = true;
                PhysicsDirectBodyState3D touched = PhysicsServer3D.BodyGetDirectState(((FreeBinding)_v.Binding).Rigid.GetRid());
                for (int i = 0; i < touched.GetContactCount(); i++)
                    if (_t.Zone.Streamer.SolidHit(touched.GetContactCollider(i), touched.GetContactColliderShape(i), out FloraSolid s) && s.Plant >= 0)
                        _plant = Mathf.Clamp((touched.GetContactColliderPosition(i) - touched.GetContactLocalPosition(i)).Dot(touched.GetContactLocalNormal(i)), _plant, Deep);
            }
            (_up, _drop, _moved, _fast) = (MathF.Max(_up, -down), MathF.Max(_drop, down), MathF.Max(_moved, N.Vector3.Distance(middle, _was)), MathF.Max(_fast, goes));
            // (What the way down so far has given it, from the highest it has been, and the tick it is read in: more than that has come from something else.)
            float more = goes - MathF.Sqrt(2f * _g * (down + _up + _plant)) - _g * _tick;
            _more = MathF.Max(_more, more);
            if (_over < 0 && (more > 0f || _up > Rise)) _over = _ticks;
            if (!_t.Zone.Held.Contains(_v.Body) && _path.Count < 400 && (_over < 0 || _ticks < _over + 15))
            {
                PhysicsDirectBodyState3D state = PhysicsServer3D.BodyGetDirectState(((FreeBinding)_v.Binding).Rigid.GetRid());
                var touch = Enumerable.Range(0, state.GetContactCount()).Select(i => (What: (state.GetContactColliderObject(i) as Node)?.Name.ToString() ?? "a plant", Push: state.GetContactImpulse(i).Length())).GroupBy(c => c.What).Select(g => $"{g.Key} {g.Sum(c => c.Push) / _v.Body.Mass:F2}");
                N.Vector3 way = _v.Body.WorldPointVelocity(middle);
                _path.Add($"{_ticks}: {-100f * down:F1} cm, {way.Y:F2} up {new Vector2(way.X, way.Z).Length():F2} along{(more > 0f ? $" OVER BY {more:F2}" : "")} [{string.Join(", ", touch)}]");
            }
            Transform3D now = GodotMath.WorldTransformOf(_v.Body);
            if (_went.Count > 0 || !_t.Zone.Held.Contains(_v.Body)) _went.Add(now);
            for (int i = 0; i < _corners.Length; i++)
            {
                float y = (now * _corners[i]).Y;
                _highest[i] = MathF.Max(_highest[i], y);
                (_low, _fell) = (MathF.Max(_low, (_held * _corners[i]).Y - y), MathF.Max(_fell, _highest[i] - y));
            }
            foreach (Vessel v in _t.Zone.Vessels)
                if (v.Body.Motion == Motion.Free) _all[v.Body] = (v.Body.WorldCenterOfMass, v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass), v.Body.WorldAngularVelocity, v.Body.Asleep || !_all.TryGetValue(v.Body, out var had) ? v.Body.WorldCenterOfMass.Y : had.Lay);
            float End(Vector3[] corners) => corners.Average(c => (now * c).Y - (_held * c).Y);
            if (_ticks < 600) _ends.Add((_ticks, End(_nearEnd), End(_farEnd), -down));
        }

        public void Done() => _t.Zone.Physics.Impact -= Hit;

        /// <summary>Half a second, ticks: how fast it goes is read over so long.</summary>
        const int Half = 30;

        /// <summary>How fast the corner of it that goes the fastest went at each half second since it was let go, m/s, and how far that corner is over (under: less than 0) where it is at the end, m.</summary>
        List<(float Goes, Vector3 Corner, float Over)> Halves()
        {
            if (_halves.Count == _went.Count / Half) return _halves;
            _halves.Clear();
            for (int k = Half; k <= _went.Count; k += Half)
            {
                Transform3D a = _went[k - Half], b = _went[k - 1];
                Vector3 fastest = _corners.MaxBy(c => (b * c).DistanceSquaredTo(a * c));
                _halves.Add(((b * fastest).DistanceTo(a * fastest) * 60f / (Half - 1), fastest, (b * fastest).Y - (_went[^1] * fastest).Y));
            }
            return _halves;
        }

        readonly List<(float Goes, Vector3 Corner, float Over)> _halves = new();

        /// <summary>How many seconds after it was let go no corner of it went as fast as that any more.</summary>
        public float StillAfter(float speed) => (Halves().FindLastIndex(h => h.Goes >= speed) + 1) * Half / 60f;

        /// <summary>How it moved from when it was let go: half second by half second, its fastest corner's speed, cm/s.</summary>
        public string Moved()
        {
            var halves = Halves();
            return string.Join(" ", halves.Select((h, i) => i % 10 == 0 ? $"[{i * 0.5f:F0} s, {(h.Corner - _corners.Aggregate(Vector3.Zero, (a, c) => a + c) / _corners.Length).Length():F0} m from its middle, {h.Over:F2} m over where it is now] {100f * h.Goes:F1}" : $"{100f * h.Goes:F1}"));
        }

        /// <summary>What the end that came down the furthest may strike with: a beam's, going over its other end.</summary>
        float Strikes => Struck(_low);

        float Struck(float low) => MathF.Sqrt(3f * _g * low) + _g * _tick;

        /// <summary>The end that struck, the other and the middle, tick by tick: whether the one rose as the other went down, or was pushed up.</summary>
        string BothEnds()
        {
            if (_hit <= 0f || _ends.Count == 0) return "";
            var went = _ends.Select(e => (e.Tick, This: _struck > 0f ? e.Far : e.Near, Other: _struck > 0f ? e.Near : e.Far, e.Middle)).ToList();
            var top = went.MaxBy(e => e.This);
            return $"; the end that struck was {top.This:F2} m over where it was held at the most, on tick {top.Tick}, the other {top.Other:F2} then and its middle {top.Middle:F2}; tick by tick, cm, that end, the other, the middle: "
                + string.Join(" | ", went.Where(e => e.Tick <= 12 || e.Tick % 8 == 0 && e.Tick <= 240).Select(e => $"{e.Tick}: {100f * e.This:F0} {100f * e.Other:F0} {100f * e.Middle:F0}"));
        }

        /// <summary>The harm that is worth, by the game's own rule.</summary>
        float May => Impacts.Damage(_v.Body.Mass, Strikes, _t.Zone.Physics.Rules.Contacts, _v.Body.Kind);

        /// <summary>One that lay stays there, no worse for it; one that came down is no worse than by the blow its own way down is worth.</summary>
        public bool Worth => Lying ? Whole(_v) == _whole && _moved <= Moves : _hit <= Strikes && _v.Body.Damage - _whole.Harm <= May;

        /// <summary>How far up it may go, m: out of the top of a tree it was held in, or of a plant that turned solid in it.</summary>
        float Rise => 0.02f + MathF.Max(_into, _plant);

        public bool Ends(int slept) => Lying ? Worth : _up < Rise && _more <= 0f && Worth && slept < 60 * Falls;

        public override string ToString()
        {
            Transform3D now = GodotMath.WorldTransformOf(_v.Body);
            N.Vector3 went = _v.Body.WorldCenterOfMass - _was;
            var whole = Whole(_v);
            return $"{(Lying ? "held lying" : "held as it came down")} on {_on} blocks, tilted {Tilt(_held.Basis):F1} degrees; let go it went {-went.Y:F2} m down and {new Vector2(went.X, went.Z).Length():F2} m sideways, {_moved:F2} m from there at the most, "
                + $"{_up:F2} m up, {_fast:F2} m/s its fastest where {MathF.Sqrt(2f * _g * (_drop + _up + _plant)):F2} is what the way down gives, tilted {Tilt(now.Basis):F1} degrees now, what it stood on {(now * _foot - _held * _foot).Length():F2} m from where it was, "
                + $"{_whole.Blocks - whole.Blocks} blocks and {whole.Harm - _whole.Harm:F2} harm the worse{(Lying ? "" : $" where {May:F2} is what its way down is worth, its end {_low:F2} m of it, {Strikes:F1} m/s (from the highest that end has been {_fell:F2} m, {Struck(_fell):F1} m/s)")}{(_hit > 0f ? $", struck {_what} at {_hit:F1} m/s" : "")}{_onto}{(_dropped > Strikes ? _loose : "")}{(_into > 0f ? $"; held {_into:F2} m in the top of a tree" : "")}{(_plant > 0f ? $"; a plant {100f * _plant:F1} cm in it on the first tick, {100f * _up:F1} cm up" : "")}"
                + (Lying || Worth ? "" : BothEnds())
                + (Lying || _over < 0 ? "" : $"; let go, tick by tick, its middle's height, its speed, what it touches and how that pushed it (m/s): {string.Join(" | ", _path)}");
        }
    }

    static float Tilt(Basis b) => Mathf.RadToDeg(b.Y.Normalized().AngleTo(Vector3.Up));

    string Let => $"; nothing that grows past the solid ground is deeper than {Deep:F1} m in it (a tree on solid ground stays, a loose piece breaks none: told if deeper than {ATick:F2} m, a tick of a fall); held lying it has moved no more than {Moves:F1} m, held as it came down it ends its fall: never higher than it was but for what it was in such a tree or a plant in it (the engine's first tick, {Deep:F1} m at the most), no faster than the way down from its highest gives, no more harm than that is worth, still in {Falls:F0} s";

    /// <summary>A column of the ground, m.</summary>
    const float Column = TerrainStreamer.Interest.Apart * 0.5f;

    /// <summary>The land's own height is the ground there: no water, no ice, no rock standing over it.</summary>
    bool Dry(Vector3 p) => Zone.Water?.LiquidAt(p.X, p.Z, out _) != true && Zone.Grounds.Face(p.X, p.Z) - Zone.Grounds.Natural(p.X, p.Z) < 0.5f;

    /// <summary>
    /// Somebody stands off so that one column of the ground is solid and those past it aren't: it is the last of what is kept round them where they walked off from it. (The ground solid under one part of a
    /// hull is asked for under all of it, but for this one: <see cref="WorldManager.GroundOn"/>.)
    /// </summary>
    /// <param name="side">Which way of it the rest lies, along the map's X: 1 or -1.</param>
    IEnumerable<int> Behind(int solid, int side, float z, Action<bool> there)
    {
        Vector3 Mid(int column) => Zone.Grounds.NaturalAt((column + 0.5f) * Column, z);
        foreach (int back in new[] { 2, 3 })
        {
            Vector3 stand = Mid(solid - side * back);
            if (!Dry(stand)) yield break;
            _game.Survivor.PlaceOutside((stand + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in _drive.UntilSettled(30)) yield return x;
            for (int t = 0; t < 600 && !Zone.Streamer.CollidesAt(Mid(solid)); t++) yield return 0;
        }
        foreach (int x in _drive.Wait(30)) yield return x;
        there(Zone.Streamer.CollidesAt(Mid(solid)) && !Zone.Streamer.CollidesAt(Mid(solid + side)));
    }

    /// <summary>Let go so far over where it would lie, it comes to rest; what stands in it then, three seconds on, and once somebody stands at its other end. Null: it came to rest with none in it out over the edge.</summary>
    /// <param name="clear">It must lie with every block of it over ground that isn't solid so far clear of that ground, m: not a corner of it is down there, so nothing but its rest says it has come down.</param>
    IEnumerable<int> Lay(Structure s, Transform3D at, float over, Vector3 other, string name, Action<(bool, string)?> lay, float clear = float.NegativeInfinity)
    {
        bool Solid(Vector3 p) => Zone.Streamer.CollidesAt(p);
        (N.Vector3 Middle, N.Vector3 Goes, N.Vector3 Turns) last = default; // (how it came down in the tick before it was held)
        float There(Vector3 at) => (last.Goes + N.Vector3.Cross(last.Turns, at.ToNumerics() - last.Middle)).Length();
        string Each(IEnumerable<(Vector3 At, float In)> left) => left.Any() ? $" ({string.Join(", ", left.Select(p => $"{p.In:F2} m in it{(Firm(p.At) ? $", on solid ground, where it came down at {There(p.At):F1} m/s, {There(p.At) / Engine.PhysicsTicksPerSecond:F2} m a tick" : "")}"))})" : "";
        var way = Zone.InTheWay(s, at, 0f);
        var ground = way.Where(w => Solid(w.Root.ToGodot())).Select(w => w.Plant).ToHashSet();
        int felled = Zone.Planet.Felled.Count, fellings = 0;
        void Changed(Region r) { if (MathF.Abs(r.Max.Y - r.Min.Y - 2f * Slice.Surface.SurfaceZone.TreeReach) < 0.01f) fellings++; } // (each felling tells what rested on the plant so)
        Zone.Physics.RegionChanged += Changed;
        Vessel v = Loose(s, at.Origin + Vector3.Up * over, at.Basis.GetRotationQuaternion().ToNumerics());
        Vector3 let = v.Body.WorldCenterOfMass.ToGodot();
        bool Rests() => Zone.Held.Contains(v.Body) || v.Body.Asleep; // (one the engine bears up on its solid side alone may lie still without being held)
        int fell = 0;
        float lowest = let.Y, rose = 0f, deep = 0f;
        for (; fell < 60 * 40 && !Rests(); fell++)
        {
            last = (v.Body.WorldCenterOfMass, v.Body.WorldPointVelocity(v.Body.WorldCenterOfMass), v.Body.WorldAngularVelocity);
            yield return 0;
            // (A tree is as solid as the ground under its trunk's middle, wherever it is rooted: one that leans in over the edge may stand in it before it has fallen at all, and the engine pushes it out, up.)
            if (fell == 0 && PhysicsServer3D.BodyGetDirectState(((FreeBinding)v.Binding).Rigid.GetRid()) is var state && state.GetContactCount() > 0)
            {
                _letInto++;
                GD.Print($"  (at {at.Origin:F0}, {name}: something solid is in it where it is let go: another spot)");
                Zone.Physics.RegionChanged -= Changed;
                Zone.Remove(v);
                yield return 0;
                yield break;
            }
            float now = v.Body.WorldCenterOfMass.Y;
            (lowest, rose) = (MathF.Min(lowest, now), MathF.Max(rose, now - lowest));
        }
        Vector3 went = v.Body.WorldCenterOfMass.ToGodot() - let;
        string rest = $"{v.Structure.Count} blocks, {(Zone.Held.Contains(v.Body) ? "held" : v.Body.Asleep ? "asleep" : $"still at {v.Body.WorldVelocity.Length():F1} m/s")} {fell / 60f:F1} s after it was let go, {-went.Y:F1} m down and {new Vector2(went.X, went.Z).Length():F1} m along, {rose:F2} m up on its way at the most, {-v.DepthBelow():F1} m over the ground";
        // What the ground was as it came to rest: all of it turns solid once somebody stands at its other end.
        var firm = new HashSet<(int, int)>();
        Vector3 rests = v.Body.WorldCenterOfMass.ToGodot();
        int columns = Mathf.CeilToInt((v.ShapeCorners().Max(c => new Vector2(c.X - rests.X, c.Z - rests.Z).Length()) + 10f) / Column);
        (int X, int Z) Of(Vector3 p) => (Mathf.FloorToInt(p.X / Column), Mathf.FloorToInt(p.Z / Column));
        for (int x = -columns; x <= columns; x++)
            for (int z = -columns; z <= columns; z++)
                if (Of(rests) is var (cx, cz) && Solid(new Vector3((cx + x + 0.5f) * Column, rests.Y, (cz + z + 0.5f) * Column))) firm.Add((cx + x, cz + z));
        bool Firm(Vector3 p) => firm.Contains(Of(p));
        // On solid ground it has come down on what stands there, not among it: held in the tick it does, it is in the top of that by what it fell in the tick. One in it by more than such a tick is the
        // engine's own, which let it sink on to a trunk it has there; a loose piece breaks none, so those are told and not judged.
        List<(Vector3 At, float In)> stood = new(), soon = null, late = null;
        if (Rests()) foreach (int x in Inside(v, l => stood = l)) yield return x;
        var bears = stood.Where(p => Firm(p.At)).ToList();
        int round = ground.Count, sunk = bears.Count(p => p.In > ATick);
        string on = $"{rest}; {way.Count} plants in its way, {round} on solid ground; {stood.Count - bears.Count} in it on the rest as it came to rest, {bears.Count} there{Each(bears)}{(sunk > 0 ? $", of which {sunk} by more than a tick of its fall: ON SOLID GROUND, TOLD AND NOT JUDGED" : "")}";
        float cell = v.Structure.Grid.CellSize, off = v.Structure.Blocks().Select(b => GodotMath.WorldTransformOf(v.Body) * StructureBridge.CellCenter(v.Structure, b.pos).ToGodot()).Where(p => !Solid(p))
            .Select(p => p.Y - 0.5f * cell - Zone.Grounds.Natural(p.X, p.Z)).DefaultIfEmpty(float.PositiveInfinity).Min();
        on += $"; its lowest block over that {off:F1} m clear of the ground";
        if (rose >= Up)
        {
            lay((false, $"{on}: THROWN UP on its way"));
            Zone.Physics.RegionChanged -= Changed;
            Zone.Remove(v);
            yield return 0;
            yield break;
        }
        if (stood.All(p => Firm(p.At)) || off < clear)
        {
            GD.Print($"  (at {at.Origin:F0}, {name}: {on}: another spot)");
            Zone.Physics.RegionChanged -= Changed;
            Zone.Remove(v);
            yield return 0;
            yield break;
        }
        foreach (int x in _drive.Wait(180)) yield return x;
        foreach (int x in Inside(v, l => soon = l)) yield return x;
        var soonFirm = soon.Where(p => Firm(p.At)).ToList();
        soon.RemoveAll(p => Firm(p.At));
        Vector3 mid = v.Body.WorldCenterOfMass.ToGodot();
        float far = v.ShapeCorners().Max(c => new Vector2(c.X - mid.X, c.Z - mid.Z).Length());
        foreach (int x in Pictured(v, mid, name, mid, new Vector3(0f, 0.45f, 1f) * (6f + 1.6f * far))) yield return x;
        // Somebody at its other end: now that ground turns solid.
        var goes = new Freed(this, v, bears.Count > 0 ? bears.Max(p => p.In) : 0f);
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(other.X, other.Z) + Vector3.Up * 0.3f).ToNumerics());
        int slept = -1;
        for (int t = 0; t < 60 * 60 && (slept < 0 || t - slept < 300); t++)
        {
            yield return 0;
            goes.Tick();
            if (t % 6 == 0) deep = MathF.Max(deep, v.DepthBelow());
            slept = Zone.Held.Contains(v.Body) || !v.Body.Asleep ? -1 : slept < 0 ? t : slept;
        }
        foreach (int x in Inside(v, l => late = l)) yield return x;
        var lateFirm = late.Where(p => Firm(p.At)).ToList();
        late.RemoveAll(p => Firm(p.At));
        Zone.Physics.RegionChanged -= Changed;
        int gone = Zone.Planet.Felled.Count - felled;
        var stands = way.Where(w => !Zone.Planet.Felled.Contains(w.Plant)).ToList();
        int solidStands = stands.Count(w => ground.Contains(w.Plant));
        float gap = 0f;
        foreach (int x in Gap(v, stands.Where(w => !ground.Contains(w.Plant)).Select(w => w.Plant).ToHashSet(), g => gap = g)) yield return x;
        on += $"; of those in its way {way.Count - stands.Count} were felled, {solidStands} stand on what was solid and {stands.Count - solidStands} beside it{(stands.Count > solidStands ? $", {gap:F1} m from its blocks the nearest" : "")}";
        goes.Done();
        lay((soon.Count == 0 && late.Count == 0 && fellings == gone && slept >= 0 && goes.Ends(slept) && rose < Up && deep < Up,
            $"{on}, left in it 3 s after {soon.Count}{Each(soon)}, and {soonFirm.Count} on what was solid{Each(soonFirm)}; with somebody at its other end {late.Count}{Each(late)}, and {lateFirm.Count}{Each(lateFirm)}; {deep:F2} m of it in the ground at the most; {gone} plants gone in {fellings} fellings; {(slept < 0 ? "AWAKE after a minute" : $"asleep after {slept / 60f:F1} s")}; {goes}"));
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>A small thing let go over a plant's own trunk (or a boulder), nobody near; two seconds after it came to rest somebody walks up.</summary>
    IEnumerable<int> OnAPlant(string what, Vector3 round, Action<(string, int, int, int, float, bool, bool)> lay, Action<string> low)
    {
        bool craft = what == "a craft";
        List<FloraSolid> near = null;
        foreach (int x in Known(round, 300f, l => near = l)) yield return x;
        // (Let go on its real ground it lies down to the slope: the flattest there is.)
        float Steep(Vector3 p) => new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back }.Max(d => MathF.Abs(Zone.Grounds.Natural(p.X + 2f * d.X, p.Z + 2f * d.Z) - Zone.Grounds.Natural(p.X, p.Z)));
        // (By its foot, which is in the ground: a limb, or a trunk on stilts, may stand clear of what lies under it.)
        var over = near.Where(s => !s.IsCanopy && !Zone.Planet.Felled.Contains(s.Id) && (s.IsTrunk ? s.Extents.Y > 1f && MathF.Abs(s.Basis.Y.Normalized().Y) > 0.9f : s.Extents.Y > 0.5f))
            .Select(s => (Foot: Zone.Planet.NearestCopy(s.Center, round) - (s.IsTrunk ? s.ShapeTransform.Basis.Y.Normalized() * MathF.Sign(s.ShapeTransform.Basis.Y.Y) * s.Extents.Y : Vector3.Up * s.Extents.Y),
                Top: s.Center.Y + s.Extents.Y * (s.IsTrunk ? MathF.Abs(s.ShapeTransform.Basis.Y.Normalized().Y) : 1f)))
            .Where(p => p.Foot.DistanceTo(round) > 90f && p.Foot.Y < Zone.Grounds.Natural(p.Foot.X, p.Foot.Z) && Dry(p.Foot) && !OnBuilt(p.Foot, 0f, new Vector3(-8f, 0f, -8f), new Vector3(8f, 0f, 8f)))
            .Select(p => (p.Foot, Rise: p.Top - Zone.Grounds.Natural(p.Foot.X, p.Foot.Z)))
            // (A craft stands on its legs over what is low: the tallest first, where the ground is flat enough for them.)
            .OrderBy(p => craft && Steep(p.Foot) < 0.4f ? -p.Rise : Steep(p.Foot)).Take(6).ToList();
        float belly = float.PositiveInfinity; // the lowest it stood over any of them, m
        foreach (var (plant, rise) in over)
        {
            Vector3 ground = Zone.Grounds.NaturalAt(plant.X, plant.Z);
            foreach (int x in Off(ground, 500f)) yield return x;
            Vessel v;
            if (craft)
            {
                Structure plan = TestRows.Ours(Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/starter.gbp")), Zone.Data.Catalogue, out _));
                v = Vessel.Spawn(Zone, plan, (ground + Vector3.Up * 4f).ToNumerics(), 0f, false);
                v.PowerOn = false;
            }
            else
            {
                Structure plate = Plate();
                v = Loose(plate, ground + new Vector3(-0.5f * plate.Grid.CellSize, 2f, -0.5f * plate.Grid.CellSize), N.Quaternion.Identity);
                if (what != "a piece")
                {
                    ZoneLedger.Placing kept = WorldManager.PlacingOf(v, Zone);
                    Zone.Remove(v);
                    foreach (int x in _drive.Wait(5)) yield return x;
                    v = WorldManager.PutBack(Zone, Seeds.Record(kept.Id), kept, new Bill());
                }
            }
            bool Rests() => craft ? v.Controller is { Frozen: true } : Zone.Held.Contains(v.Body) || v.Body.Asleep;
            for (int t = 0; t < 60 * 20 && !Rests(); t++) yield return 0;
            int stood = 0, alone = 0, left = 0;
            foreach (int x in Within(v, n => stood = n)) yield return x;
            if (!Rests() || stood == 0)
            {
                float cell = v.Structure.Grid.CellSize, under = v.Structure.Blocks().Select(b => GodotMath.WorldTransformOf(v.Body) * StructureBridge.CellCenter(v.Structure, b.pos).ToGodot())
                    .Min(p => p.Y - 0.5f * cell - Zone.Grounds.Natural(p.X, p.Z));
                if (Rests()) belly = MathF.Min(belly, under);
                GD.Print($"  ({what} let go over a plant {rise:F2} m tall, the ground {Steep(plant):F2} m up or down in 2 m: {(Rests() ? "at rest" : "not at rest")}, its lowest block {under:F2} m over the ground, no plant in it: another)");
                Zone.Remove(v);
                yield return 0;
                continue;
            }
            var whole = Whole(v);
            N.Vector3 lies = v.Body.WorldCenterOfMass;
            foreach (int x in _drive.Wait(120)) yield return x;
            foreach (int x in Within(v, n => alone = n)) yield return x;
            _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(ground.X, ground.Z + 9f) + Vector3.Up * 0.3f).ToNumerics());
            foreach (int x in _drive.UntilSettled(30)) yield return x;
            foreach (int x in _drive.Wait(300)) yield return x;
            foreach (int x in Within(v, n => left = n)) yield return x;
            lay((what, stood, alone, left, (v.Body.WorldCenterOfMass - lies).Length(), Rests(), Whole(v) == whole));
            Zone.Remove(v);
            yield return 0;
            yield break;
        }
        // (Where nothing that grows reaches it there is nothing to fell. Known by its own height over them, not by its having missed.)
        if (craft && over.Count > 0 && over.All(p => p.Rise < belly))
        {
            NotHere($"{what} come to stand over a plant", $"none round there reaches its belly: the tallest on flat ground {over.Max(p => p.Rise):F2} m, its belly {belly:F2} m up");
            low(what);
            yield break;
        }
        throw new InvalidOperationException($"SET-UP MISS: none of {over.Count} plants stood in {what} let go over it");
    }

    static (int Blocks, double Hp, float Harm) Whole(Vessel v) => (v.Structure.Count, v.Structure.Blocks().Sum(b => (double)b.block.Hp), v.Body.Damage);

    /// <summary>What grows within a reach of a point by the terrain's own scatter, felled since or not.</summary>
    IEnumerable<int> Known(Vector3 at, float reach, Action<List<FloraSolid>> known)
    {
        List<FloraSolid> near = null;
        for (int t = 0; t < 60 * 60 && (near = Zone.Scatter.Near(at.ToNumerics(), reach)) == null; t++) yield return 0;
        known(near ?? throw new InvalidOperationException($"SET-UP MISS: the plants round {at} not known in a minute"));
    }

    /// <summary>How deep in it a plant counts as standing in it, m.</summary>
    const float Deep = 0.1f;

    /// <summary>A box round a plant's solid in the hull's own frame, and how far it is from one of the hull's, m (none: they meet).</summary>
    static Aabb Round(Transform3D own, Vector3 middle, Basis turned, Vector3 half)
    {
        Basis b = own.Basis * turned;
        Vector3 reach = b.X.Abs() * half.X + b.Y.Abs() * half.Y + b.Z.Abs() * half.Z;
        return new Aabb(own * middle - reach, 2f * reach);
    }

    static float Apart(Aabb a, Vector3 middle, Vector3 half) => ((a.GetCenter() - middle).Abs() - a.Size * 0.5f - half).Max(Vector3.Zero).Length();

    /// <summary>How many plants and boulders still stand with a point of a trunk's middle line, or of a boulder, inside one of its own boxes, by more than a tenth of a metre.</summary>
    IEnumerable<int> Within(Vessel v, Action<int> stand) => Inside(v, l => stand(l.Count));

    /// <summary>The same, where each of them stands and how much of its own height is in the blocks, m.</summary>
    IEnumerable<int> Inside(Vessel v, Action<List<(Vector3 At, float In)>> stand)
    {
        Vector3 at = v.Body.WorldCenterOfMass.ToGodot();
        List<FloraSolid> near = null;
        foreach (int x in Known(at, v.ShapeCorners().Max(c => new Vector2(c.X - at.X, c.Z - at.Z).Length()) + 5f, l => near = l)) yield return x;
        Transform3D own = GodotMath.WorldTransformOf(v.Body).AffineInverse();
        var hull = StructureBridge.Colliders(v.Structure).SelectMany(c => c.Boxes).Select(b => (Middle: b.Center.ToGodot(), Half: b.Size.ToGodot() * 0.5f - Vector3.One * Deep)).ToArray();
        if (hull.Length == 0) { stand(new()); yield break; }
        Aabb all = hull.Select(b => new Aabb(b.Middle - b.Half - Vector3.One * Deep, 2f * (b.Half + Vector3.One * Deep))).Aggregate((a, b) => a.Merge(b));
        var into = new Dictionary<long, (Vector3 At, float In)>();
        foreach (FloraSolid s in near)
        {
            if (s.IsCanopy || into.ContainsKey(s.Id) || Zone.Planet.Felled.Contains(s.Id)) continue;
            Vector3 middle = Zone.Planet.NearestCopy(s.Center, at);
            Basis turned = s.ShapeTransform.Basis;
            // (Only the boxes by it: the whole of a big hull was asked at every step of every plant, and the scene stood still for seconds.)
            Aabb round = Round(own, middle, turned, s.Extents);
            if (Apart(round, all.GetCenter(), all.Size * 0.5f) > 0f) continue;
            var boxes = hull.Where(b => Apart(round, b.Middle, b.Half + Vector3.One * Deep) <= 0f).ToArray();
            if (boxes.Length == 0) continue;
            float step = 0.25f;
            int nx = s.IsTrunk ? 0 : Mathf.CeilToInt(s.Extents.X / step), ny = Mathf.CeilToInt(s.Extents.Y / step), nz = s.IsTrunk ? 0 : Mathf.CeilToInt(s.Extents.Z / step);
            for (int x = -nx; x <= nx && !into.ContainsKey(s.Id); x++)
            for (int y = -ny; y <= ny && !into.ContainsKey(s.Id); y++)
            for (int z = -nz; z <= nz; z++)
            {
                Vector3 p = own * (middle + turned * (s.Extents * new Vector3(x / (float)Math.Max(nx, 1), y / (float)Math.Max(ny, 1), z / (float)Math.Max(nz, 1))));
                if (!boxes.Any(b => (p - b.Middle).Abs() is var d && d.X < b.Half.X && d.Y < b.Half.Y && d.Z < b.Half.Z)) continue;
                const float Fine = 0.02f;
                int within = 0;
                for (float h = -s.Extents.Y; h <= s.Extents.Y; h += Fine)
                {
                    Vector3 q = own * (middle + turned * (s.Extents * new Vector3(x / (float)Math.Max(nx, 1), 0f, z / (float)Math.Max(nz, 1)) + Vector3.Up * h));
                    if (boxes.Any(b => (q - b.Middle).Abs() is var d && d.X < b.Half.X + Deep && d.Y < b.Half.Y + Deep && d.Z < b.Half.Z + Deep)) within++;
                }
                into[s.Id] = (Zone.Planet.NearestCopy(new Vector3(s.RootX + 0.5f, s.Center.Y, s.RootZ + 0.5f), at), within * Fine); // (its root's: a limb may reach over the edge)
                break;
            }
        }
        stand(into.Values.ToList());
    }

    /// <summary>How near its blocks any part of those plants comes, their crowns too, m.</summary>
    IEnumerable<int> Gap(Vessel v, HashSet<long> plants, Action<float> gap)
    {
        Vector3 at = v.Body.WorldCenterOfMass.ToGodot();
        List<FloraSolid> near = null;
        foreach (int x in Known(at, v.ShapeCorners().Max(c => new Vector2(c.X - at.X, c.Z - at.Z).Length()) + 30f, l => near = l)) yield return x;
        Transform3D own = GodotMath.WorldTransformOf(v.Body).AffineInverse();
        var boxes = StructureBridge.Colliders(v.Structure).SelectMany(c => c.Boxes).Select(b => (Middle: b.Center.ToGodot(), Half: b.Size.ToGodot() * 0.5f)).ToArray();
        var nearest = new Dictionary<long, (float Off, string What)>();
        foreach (FloraSolid s in near.Where(s => plants.Contains(s.Id)))
        {
            Vector3 middle = Zone.Planet.NearestCopy(s.Center, at);
            Basis turned = s.ShapeTransform.Basis;
            var points = new List<Vector3>();
            if (s.IsCanopy) foreach (var p in Zone.Planet.Flora.Book.Plants[s.Plant].Canopy[s.Variant][s.Part]) points.Add(new Vector3(p.X, p.Y, p.Z));
            else if (s.IsTrunk) for (int k = -40; k <= 40; k++) points.Add(new Vector3(0f, s.Extents.Y * k / 40f, 0f));
            else for (int k = 0; k < 9 * 9 * 9; k++) points.Add(s.Extents * new Vector3(k % 9 / 4f - 1f, k / 9 % 9 / 4f - 1f, k / 81 / 4f - 1f));
            // (The nearest boxes first, till the next is further than the nearest point found.)
            var at0 = points.Select(p => own * (middle + turned * p)).ToArray();
            Aabb round = new(at0.Aggregate((a, b) => a.Min(b)), Vector3.Zero);
            round.End = at0.Aggregate((a, b) => a.Max(b));
            float least = float.PositiveInfinity;
            foreach (var (mid, half, off) in boxes.Select(b => (b.Middle, b.Half, Off: Apart(round, b.Middle, b.Half))).OrderBy(b => b.Off))
            {
                if (off >= least) break;
                foreach (Vector3 q in at0) least = MathF.Min(least, ((q - mid).Abs() - half).Max(Vector3.Zero).Length());
            }
            if (s.IsTrunk) least -= s.Extents.X; // (its thickness, all round and at its ends)
            if (!nearest.TryGetValue(s.Id, out var had) || least < had.Off) nearest[s.Id] = (least, s.IsCanopy ? "a crown" : s.IsTrunk ? "a trunk" : "a boulder");
        }
        if (nearest.Count > 0) GD.Print($"  (those beside it, m from its blocks: {string.Join(", ", nearest.Values.OrderBy(n => n.Off).Select(n => $"{n.What} {n.Off:F2}"))})");
        gap(nearest.Count > 0 ? nearest.Values.Min(n => n.Off) : float.PositiveInfinity);
    }
}
