using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N3 = System.Numerics.Vector3;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The ground is solid under the whole of a craft's hull, however long (T4.5): the ground a sleeper keeps solid reaches 32 m for sure,
/// and a big ship's hull past it. A Shuttle with booms as long as a frigate (or the blueprint given): left to come down beside a sleeper
/// on foot, with nobody aboard; flown at its top speed low over the hills and turned hard; landed; and flown nose first into a slope.
/// All through, no part of it stands over ground with no collision, and it never sinks in. The Skiff, flown, streams what it always did.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/UnderHullTest.tscn [-Extra '--seed=N','--type=K','--plan=file.gbp'] [-Window]
/// </summary>
public partial class UnderHullTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    /// <summary>How deep its hull may stand in the ground at rest, and pressed on a slope, m; how far apart its hull is looked along, m.</summary>
    const float Sunk = 0.06f, Pressed = 0.3f, Every = 4f;

    /// <summary>How far over the highest ground of the way it is flown, m, and how long the way is, m.</summary>
    const float Over = 25f, Way = 1500f;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;
    (Int3 Cell, N3 Foot)[] _hull = Array.Empty<(Int3, N3)>();

    int _blocks;

    /// <summary>What a stretch saw: ticks, those with some of the hull over ground with no collision, the most of it, the furthest from its middle; the most columns live, the worst tick of the ground's own work, ms.</summary>
    sealed class Seen
    {
        public int Ticks, Bare, Most, Columns, Extra;
        public string When = "";
        public float Fastest, Nearest = float.PositiveInfinity;
        public double WorstMs;
        double _ms = double.NaN;

        public void Look(SurfaceZone z, Vessel v, (Int3 Cell, N3 Foot)[] hull)
        {
            Ticks++;
            int bare = 0;
            foreach (var (cell, h) in hull)
            {
                if (!v.Structure.Has(cell)) continue; // (knocked off it)
                Vector3 p = v.Body.InParentPoint(h).ToGodot();
                if (z.Streamer.CollidesAt(p)) continue;
                bare++;
                Nearest = MathF.Min(Nearest, new Vector2(p.X - v.Body.InParentPosition.X, p.Z - v.Body.InParentPosition.Z).Length());
            }
            if (bare > 0 && Bare++ < 3) When += $"{(When == "" ? "" : "; ")}look {Ticks}: {bare} places, at {v.Body.InParentPosition.ToGodot():F0}, {v.Body.InParentVelocity.Length():F0} m/s, its columns wanted {z.Streamer.Interests().Count} points";
            Most = Math.Max(Most, bare);
            Fastest = MathF.Max(Fastest, v.Body.InParentVelocity.Length());
            Columns = Math.Max(Columns, z.Streamer.LiveColumnCount);
            Extra = Math.Max(Extra, z.Streamer.Interests().Count - z.Game.Worlds.PointsOn(z).Count);
            if (!double.IsNaN(_ms)) WorstMs = Math.Max(WorstMs, z.Streamer.SolidsTotalMs - _ms);
            _ms = z.Streamer.SolidsTotalMs;
        }

        public string Said(int hull) => $"{Bare} of {Ticks} ticks with some of it over bare ground, {Most} of {hull} places at most{(Most == 0 ? "" : $", the nearest {Nearest:F0} m from its middle ({When})")}; "
            + $"up to {Fastest:F0} m/s, {Columns} columns live, {Extra} points of its own, the ground's work {WorstMs:F1} ms in its worst tick";
    }

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the craft and the ground, never the sleeper's body");
        _game.Mode = GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
        Structure plan = TestRows.Ours(Arg("plan") is { } file ? Load(FileAccess.GetFileAsString(file), file) : Long());
        _hull = Places(plan);
        _blocks = plan.Count;
        var (lo, hi) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        GD.Print($"  ({plan.Name}: {plan.Count} blocks, cells {lo} to {hi})");
        Vector3 site = Site(plan);

        // Left to come down by itself, the sleeper on foot by its middle: nobody aboard.
        Vector3 beside = site + Vector3.Right * ((hi.X + 1) * cell > 30f ? 12f : (hi.X + 1) * cell + 6f) + Vector3.Back * 10f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(beside.X, beside.Z) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        float top = Highest(plan, site), up = top - lo.Y * cell + 2f;
        Vessel v = Vessel.Spawn(Zone, plan, new N3(site.X, up, site.Z), 0f, landed: false);
        GD.Print($"  (staging: it is let go 2 m over the highest ground under it at {site:F0}, unpowered, the sleeper on foot {beside.DistanceTo(site):F0} m from its middle)");
        v.PowerOn = false;
        int knocks = 0;
        Zone.Physics.Impact += i => { if ((i.Body == v.Body || i.Other == v.Body) && i.Speed > 2f && knocks++ < 12) GD.Print($"  (knock {knocks}: {i.Surface} at {i.Speed:F1} m/s, {i.Point:F0}, the ground there {Zone.Grounds.Top(i.Point.X, i.Point.Z):F1} m high; it goes {v.Body.InParentVelocity.Length():F0} m/s at {v.Body.InParentPosition:F0})"); };
        for (int i = 0; i < 90; i++) { v.Body.InParentPosition = new N3(site.X, up, site.Z); v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N3.Zero; yield return 0; } // STAGING: it hangs there a second and a half, as nothing comes out of thin air
        var fell = new Seen();
        for (int i = 0; i < 900 && !(v.Controller?.Frozen == true && i > 60); i++) { yield return 0; fell.Look(Zone, v, _hull); }
        float sunk = Belly(v);
        Check(fell.Bare == 0 && sunk >= -Sunk && v.Controller?.Frozen == true,
            $"a craft longer than the ground kept solid round a sleeper comes down beside them with nobody aboard, all of it on solid ground (its hull's lowest {sunk:F2} m over the ground, at rest {v.Controller?.Frozen}; {fell.Said(_hull.Length)})");

        Whole(v, "set down");

        // At its controls: up, and at full speed low over the hills, then turned as hard as it goes.
        Fuel(v);
        if (!_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {v.Name}");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        if (v.Stats?.CanLiftOff != true) throw new InvalidOperationException($"SET-UP MISS: the {v.Name} can't lift off here ({v.Body.Mass / 1000f:F0} t)");
        var (way, high) = Clear(site);
        float level = high + Over - lo.Y * cell;
        var flown = new Seen();
        Vector3 from = site with { Y = level }, to = from + way * Way;
        foreach (int x in Playthrough.ClearPad(Zone, v.Body.InParentPosition.ToGodot(), v.Structure)) yield return x;
        GD.Print("  (staging: every tree and boulder in its way is felled a second and a half ahead of it: the subject is the ground under it, not what grows there)");
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 60 * 60 && v.Body.InParentPosition.Y < level; i++) { yield return 0; flown.Look(Zone, v, _hull); }
        _game.Controls.ReleaseAll();
        foreach (int x in Play.Drive.Pilot.TurnTo(v, way, Vector3.Up, 3f)) { yield return x; flown.Look(Zone, v, _hull); }
        GD.Print($"  (climbed: {flown.Said(_hull.Length)})");
        GD.Print($"  (staging: it is brought to its top speed, {TopSpeed(v):F0} m/s, along the way at 10 m/s²; its own thrust gives {v.Stats.Accel(Direction.Forward):F1} m/s² forward, {v.Stats.TurnRate:F0}°/s)");
        for (float s = 0f; s < TopSpeed(v); s += 10f / 60f) { v.Body.InParentVelocity = (way * s).ToNumerics(); Fell(v); yield return 0; flown.Look(Zone, v, _hull); }
        GD.Print($"  (at speed: {flown.Said(_hull.Length)})");
        foreach (int x in Play.Drive.Pilot.FlyTo(v, () => to, 60f, 60f, through: true)) { Fell(v); yield return x; flown.Look(Zone, v, _hull); }
        GD.Print($"  (along the way: {flown.Said(_hull.Length)})");
        Vector3 side = way.Cross(Vector3.Up);
        for (int i = 0; i < 60 * 5; i++) { Play.Drive.Pilot.Aim(v, side, Vector3.Up); _game.Controls.Hold(Key.W); Fell(v); yield return 0; flown.Look(Zone, v, _hull); }
        _game.Controls.ReleaseAll();
        foreach (int x in Play.Drive.Pilot.Stop(20f)) { Fell(v); yield return x; flown.Look(Zone, v, _hull); }
        if (flown.Fastest < 0.6f * TopSpeed(v)) throw new InvalidOperationException($"SET-UP MISS: it only reached {flown.Fastest:F0} of its {TopSpeed(v):F0} m/s");
        Check(flown.Bare == 0, $"flown at full speed low over the hills and turned hard, it never outruns the ground under any part of it (top {TopSpeed(v):F0} m/s; {flown.Said(_hull.Length)})");

        Whole(v, "flown");

        // Landed by its pilot, on the most uneven of the ground a craft its size comes down on.
        Vector3 rough = Site(plan, rough: true);
        Stage(v, rough with { Y = Highest(plan, rough) - lo.Y * cell + 15f }, Vector3.Forward);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        var down = new Seen();
        foreach (int x in Play.Drive.Pilot.Land(v, rough, 90f)) { yield return x; down.Look(Zone, v, _hull); }
        for (int i = 0; i < 120; i++) { yield return 0; down.Look(Zone, v, _hull); }
        sunk = Belly(v);
        Check(down.Bare == 0 && sunk >= -Sunk && v.Controller?.Frozen == true,
            $"landed on uneven ground, none of its hull stands in it (its hull's lowest {sunk:F2} m over it, at rest {v.Controller?.Frozen}; {down.Said(_hull.Length)})");

        Whole(v, "landed");

        // Nose first into a slope, slowly enough that nothing breaks.
        var (foot, uphill, rise) = Slope(-lo.Z * cell);
        Stage(v, foot, uphill);
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        var pushed = new Seen();
        float deep = 0f, went = 0f;
        Vector3 began = v.Body.InParentPosition.ToGodot();
        for (int i = 0; i < 60 * 40; i++)
        {
            float speed = v.Body.InParentVelocity.ToGodot().Dot(uphill);
            Play.Drive.Pilot.Aim(v, uphill, Vector3.Up);
            _game.Controls.Hold(Key.W, speed < 4f);
            Fell(v);
            yield return 0;
            pushed.Look(Zone, v, _hull);
            deep = MathF.Max(deep, _hull.Max(h => Within(v.Body.InParentPoint(h.Foot).ToGodot())));
            went = (v.Body.InParentPosition.ToGodot() - began).Dot(uphill);
        }
        _game.Controls.ReleaseAll();
        if (went < 5f) throw new InvalidOperationException($"SET-UP MISS: it never flew at the slope ({went:F1} m)");
        Check(pushed.Bare == 0 && deep <= Pressed,
            $"flown nose first into a slope, it stops at its face (at its deepest {deep:F2} m into the ground; it flew {went:F0} m at ground rising {rise:F0} m; {pushed.Said(_hull.Length)})");

        // A small craft streams what its pilot's own point does, no more.
        _game.Survivor.StandUp();
        Vessel skiff = null;
        foreach (int x in Play.Drive.Harness.Ship(s => skiff = s)) yield return x;
        Zone.Remove(v);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        _game.Survivor.PlaceOutside(skiff.Body.InParentPosition + new N3(8f, 1f, 8f));
        foreach (int x in Play.Drive.UntilSettled(20)) yield return x;
        GD.Print($"  (set-up: the sleeper sits down in the Skiff from {N3.Distance(_game.Survivor.Body.WorldPosition, skiff.Body.InParentPosition):F0} m away, at once)");
        if (!_game.Survivor.Sit(skiff)) throw new InvalidOperationException("SET-UP MISS: no sitting in the Skiff");
        var small = Places(skiff.Structure);
        var little = new Seen();
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 240; i++) { yield return 0; little.Look(Zone, skiff, small); }
        _game.Controls.ReleaseAll();
        Vector3 there = skiff.Body.InParentPosition.ToGodot() + way * 400f;
        there.Y = MathF.Max(there.Y, high + Over);
        foreach (int x in Play.Drive.Pilot.FlyTo(skiff, () => there, 30f, 60f, through: true)) { yield return x; little.Look(Zone, skiff, small); }
        Check(little.Extra == 0 && little.Bare == 0, $"a small craft flown streams the ground its pilot's own point does and no more ({little.Said(small.Length)})");
    }

    /// <summary>Fells what grows or lies where it will be a second and a half on, once in ten ticks.</summary>
    void Fell(Vessel v)
    {
        if (_ticks++ % 10 != 0) return;
        var (lo, hi) = v.Structure.Bounds();
        float reach = (hi - lo).ToVector3().Length() * 0.5f * v.Structure.Grid.CellSize + 10f;
        Vector3 at = v.Body.InParentPosition.ToGodot(), ahead = at + v.Body.InParentVelocity.ToGodot() * 1.5f;
        for (float along = 0f; along <= 1f; along += 0.25f)
        {
            Vector3 near = at.Lerp(ahead, along);
            if (Zone.Scatter.Near(near.ToNumerics(), reach) is { Count: > 0 } solids)
                Zone.Uproot(solids.Where(f => !Zone.Planet.Felled.Contains(f.Id)).DistinctBy(f => f.Id).Select(f => (f.Id, Zone.Planet.NearestCopy(f.Center, near).ToNumerics())));
        }
    }
    int _ticks;

    /// <summary>What it flies on with, said, and all of it still there: what it lost would leave the rest of the scene proving nothing.</summary>
    void Whole(Vessel v, string after)
    {
        GD.Print($"  ({after}: {v.Structure.Count} blocks, bank {v.Power.ChargeMJ:F0} of {v.Power.CapacityMJ:F0} MJ, can lift off {v.Stats?.CanLiftOff}, frozen {v.Controller?.Frozen}, a sleeper aboard {v.SleeperAboard}, seated {_game.Survivor.Seated == v}, \"{v.Controller?.ConsoleMessage}\")");
        if (v.Structure.Count < _blocks) throw new InvalidOperationException($"SET-UP MISS: {after}, the {v.Name} has lost {_blocks - v.Structure.Count} of its {_blocks} blocks");
    }

    /// <summary>STAGING (printed): stood still in the air at a point, its nose along a way.</summary>
    void Stage(Vessel v, Vector3 at, Vector3 nose)
    {
        GD.Print($"  (staging: the {v.Name} is put at {at:F0}, its nose along {nose:F2})");
        v.Body.InParentPosition = at.ToNumerics();
        v.Body.InParentRotation = System.Numerics.Quaternion.CreateFromAxisAngle(N3.UnitY, MathF.Atan2(-nose.X, -nose.Z));
        v.Body.InParentVelocity = v.Body.InParentAngularVelocity = N3.Zero;
        _ticks = 0;
        Fell(v); // (nothing that grows there stands in its hull)
        v.Controller?.Wake(v.Body);
        v.Binding.Teleport();
    }

    static float TopSpeed(Vessel v) => v.Stats?.TopSpeed is float t && t > 0f ? t : 100f;

    /// <summary>STAGING: its bank full and fuel in its hold.</summary>
    static void Fuel(Vessel v)
    {
        v.PowerOn = true;
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 200);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    Structure Load(string text, string name)
    {
        Structure s = Blueprint.Load(text, Zone.Data.Catalogue, out var errors);
        return s != null && errors.Count == 0 ? s : throw new InvalidOperationException($"SET-UP MISS: {name} doesn't load: {string.Join("; ", errors)}");
    }

    /// <summary>The Shuttle with a boom out of each side of it, 32 m to its left and right, 56 m past its nose and 20 behind, each with a post at its end down to the hull's own foot.</summary>
    Structure Long()
    {
        Structure s = Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/shuttle.gbp")), "the Shuttle");
        s.Name = "Shuttle with booms";
        BlockType beam = Zone.Data.Catalogue.Type("iron-plated");
        int foot = s.Bounds().min.Y + 1;
        foreach (var (way, reach) in new[] { (new Int3(-1, 0, 0), 32), (new Int3(1, 0, 0), 32), (new Int3(0, 0, -1), 56), (new Int3(0, 0, 1), 20) })
        {
            int Along(Int3 p) => p.X * way.X + p.Z * way.Z;
            // The outermost plain block of the highest row with open air all the way out.
            bool Open(Int3 p) { for (Int3 q = p + way; Along(q) <= reach; q += way) if (s.Has(q)) return false; return true; }
            Int3? root = s.Blocks().Where(b => s.TypeOf(b.block).Function == "" && Along(b.pos) > 0 && Open(b.pos) && Building.Check(s, b.pos + way, Building.Make(s, beam)) == PlaceError.None)
                .OrderByDescending(b => b.pos.Y).ThenByDescending(b => Along(b.pos)).Select(b => (Int3?)b.pos).FirstOrDefault();
            if (root is not { } r) throw new InvalidOperationException($"SET-UP MISS: no block of the Shuttle takes a boom along {way}");
            Int3 p = r;
            void Add() { if (Building.Place(s, p, Building.Make(s, beam), Claim.None) is var e && e != PlaceError.None) throw new InvalidOperationException($"SET-UP MISS: no beam at {p}: {e}"); }
            while (Along(p) < reach) { p += way; Add(); }
            while (p.Y > foot) { p += new Int3(0, -1, 0); Add(); }
        }
        return s;
    }

    /// <summary>Places over the whole of a hull's outline: along every fourth metre of its length and its width, and all round its edge, each the foot of a column of its blocks, in its own frame.</summary>
    (Int3 Cell, N3 Foot)[] Places(Structure s)
    {
        var feet = s.Cells().Select(c => c.pos).GroupBy(p => (p.X, p.Z)).Select(g => g.MinBy(p => p.Y)).ToList();
        int step = Math.Max(1, (int)(Every / s.Grid.CellSize));
        var (lo, hi) = s.Bounds();
        return feet.Where(p => p.X == lo.X || p.X == hi.X || p.Z == lo.Z || p.Z == hi.Z || p.X % step == 0 || p.Z % step == 0)
            .Select(p => (p, StructureBridge.CellCenter(s, p) - N3.UnitY * (s.Grid.CellSize * 0.5f))).ToArray();
    }

    /// <summary>How far a point is inside the ground, m: to the nearest open air whichever way that is, for straight up is no measure at a cliff or under an overhang. 0 in the open.</summary>
    float Within(Vector3 p)
    {
        const float Step = 0.02f, Most = 3f;
        if (!Zone.Grounds.Solid(p)) return 0f;
        for (float r = Step; r < Most; r += Step)
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if ((x, y, z) != (0, 0, 0) && !Zone.Grounds.Solid(p + new Vector3(x, y, z).Normalized() * r)) return r;
        return Most;
    }

    /// <summary>Its hull's lowest underside over the ground's own shape, m, every column of it.</summary>
    float Belly(Vessel v)
    {
        IEnumerable<N3> feet = v.Structure.Cells().Select(c => c.pos).GroupBy(p => (p.X, p.Z)).Select(g => StructureBridge.CellCenter(v.Structure, g.MinBy(p => p.Y)) - N3.UnitY * (v.Structure.Grid.CellSize * 0.5f));
        float least = float.PositiveInfinity;
        foreach (N3 f in feet)
        {
            Vector3 p = v.Body.InParentPoint(f).ToGodot();
            least = MathF.Min(least, p.Y - Zone.Grounds.Top(p.X, p.Z));
        }
        return least;
    }

    // ---- Where ------------------------------------------------------------------------------

    IEnumerable<Vector2> Under(Structure plan, Vector3 at)
    {
        var (lo, hi) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        for (int i = 0; i <= 12; i++)
            for (int j = 0; j <= 12; j++)
                yield return new Vector2(at.X + Mathf.Lerp(lo.X, hi.X + 1, i / 12f) * cell, at.Z + Mathf.Lerp(lo.Z, hi.Z + 1, j / 12f) * cell);
    }

    float Highest(Structure plan, Vector3 at) => Under(plan, at).Max(p => Zone.Grounds.Natural(p.X, p.Y));

    bool Dry(float x, float z) => Zone.Grounds.Natural(x, z) > 1f && !(Zone.Water != null && Zone.Water.LiquidAt(x, z, out _));

    /// <summary>Dry, clear ground near the start for the whole of a craft: the flattest there is, or the most uneven of no more than 4 m from its lowest to its highest.</summary>
    Vector3 Site(Structure plan, bool rough = false)
    {
        Vector3? best = null;
        float score = float.NegativeInfinity;
        for (float r = 60f; r <= 700f; r += 25f)
            for (float a = 0f; a < MathF.Tau; a += 25f / r)
            {
                Vector3 at = _game.Start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r;
                var under = Under(plan, at).ToList();
                if (!under.All(p => Dry(p.X, p.Y))) continue;
                float range = under.Max(p => Zone.Grounds.Natural(p.X, p.Y)) - under.Min(p => Zone.Grounds.Natural(p.X, p.Y));
                float s = rough ? (range <= 4f ? range : -range) : -range;
                if (s <= score || Zone.Vessels.Any(o => o.Body.InParentPosition.ToGodot().DistanceTo(at) < 90f) || Play.RuinAt(at, 60f) || Play.Hollowed(at, 60f)) continue;
                (best, score) = (at, s);
            }
        if (best is not { } found) throw new InvalidOperationException("SET-UP MISS: no dry, clear ground for the craft within 700 m of the start");
        found.Y = Zone.Grounds.Natural(found.X, found.Z);
        GD.Print($"  ({(rough ? "uneven" : "flat")} ground at {found:F0}: {MathF.Abs(score):F1} m from its lowest to its highest under the craft)");
        return found;
    }

    /// <summary>The way out of a place over the lowest hills, and the highest ground along it.</summary>
    (Vector3 Way, float High) Clear(Vector3 from)
    {
        var ways = Enumerable.Range(0, 16).Select(k => new Vector3(MathF.Cos(k * MathF.Tau / 16f), 0f, MathF.Sin(k * MathF.Tau / 16f)));
        return ways.Select(w =>
        {
            float high = float.NegativeInfinity;
            for (float d = -80f; d <= Way + 500f; d += 20f)
                for (float s = -500f; s <= 500f; s += d < Way - 300f ? 100f : 25f)
                {
                    if (d < Way - 300f && MathF.Abs(s) > 100f) continue;
                    Vector3 p = from + w * d + w.Cross(Vector3.Up) * s;
                    high = MathF.Max(high, Zone.Grounds.Natural(p.X, p.Z));
                }
            return (w, high);
        }).MinBy(w => w.high);
    }

    /// <summary>Where a craft whose nose is so far ahead of its middle hangs to fly level at a slope: its middle over lower ground, the slope rising past its nose's height ahead.</summary>
    (Vector3 At, Vector3 Uphill, float Rise) Slope(float nose)
    {
        const float Hang = 9f, Off = 15f;
        (Vector3 At, Vector3 Uphill, float Rise) best = default;
        for (float r = 60f; r <= 1500f; r += 40f)
            for (float a = 0f; a < MathF.Tau; a += 40f / r)
            {
                Vector3 at = _game.Start + new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)) * r;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 w = new(MathF.Cos(k * MathF.Tau / 8f), 0f, MathF.Sin(k * MathF.Tau / 8f)), side = w.Cross(Vector3.Up);
                    float G(float d, float s) { Vector3 p = at + w * d + side * s; return Zone.Grounds.Natural(p.X, p.Z); }
                    float Under(float along, float across)
                    {
                        float high = float.NegativeInfinity;
                        for (float d = -30f; d <= nose + 10f; d += along)
                            for (float s = -35f; s <= 35f; s += across) high = MathF.Max(high, G(d, s));
                        return high;
                    }
                    float far = G(nose + Off + 25f, 0f), under = Under(10f, 14f);
                    if (far - under <= best.Rise || under < 1f) continue;
                    under = Under(2.5f, 2.5f); // (looked at closely only where it would be taken: a hump between the places above holds the hull before it flies)
                    float rise = far - under;
                    if (rise <= best.Rise) continue;
                    if (Play.RuinAt(at + w * nose, 60f) || Zone.Vessels.Any(o => o.Body.InParentPosition.ToGodot().DistanceTo(at) < 90f)) continue;
                    best = (at with { Y = under + Hang }, w, rise);
                }
            }
        if (best.Rise < Hang + 6f) throw new InvalidOperationException($"SET-UP MISS: no slope to fly at within 1500 m of the start (the best rises {best.Rise:F0} m)");
        return best;
    }
}
