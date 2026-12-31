using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// A big hulk let go over level ground comes down on its belly: hundreds of its shapes lie on the ground at once, and the game runs on while it settles. It takes the harm of its fall,
/// comes to rest on the ground and sleeps; pushed, it wakes, and sleeps again. A wrecked Frigate is thrown at what it can strike, too. SettleWreckageTest is this script as well: a hulk that
/// comes down on wreckage, as when a ship breaks up, and rides on it for some seconds. It is told what it touches there, and may fill the engine's room for contacts, which fails any scene: a normal run skips it (SettleWreckageTest.manual has its worlds and figures).
///
/// <c>--part=settles,thrown,alike</c> (or wreckage): only that. <c>--at=deck</c>: thrown at that alone. <c>--wreck=hulk</c>: a hulk is let fall on the deck and thrown at the base in place of the Frigate (two trees' figures side by side).
/// <c>--hulks=N</c>: how many, one after the other (2). <c>--only=K</c>: the one of them counted from 0. <c>--aside=CM</c>: let go so far to the side. <c>--poses=N</c>: how many poses the slab falls from on an edge (6).
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/SettleTest.tscn [-Extra '--seed=N','--type=K','--hulks=4'] [-Window]
/// </summary>
public partial class SettleTest : FocusScene
{
    protected override double WatchdogMinutes => 12;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;

    /// <summary>What a scene of it runs, unless told otherwise.</summary>
    [Export] public string Parts = "settles,thrown,alike";

    /// <summary>How high its origin hangs over the ground when it is let go, m, and how far it reaches from there at most.</summary>
    const float High = 6f, Reach = 170f;

    /// <summary>The most the engine's step may take in the middle one of the ticks it settles in, over what it takes with no hulk there, ms: the frame is 16.7 and has the rest of the game in it.</summary>
    const double Middle = 4;

    static readonly MethodInfo _spawnLoose = typeof(Vessel).GetMethod("SpawnLoose", BindingFlags.NonPublic | BindingFlags.Static);

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the hulk, never the sleeper's body");
        var clock = new TickClock { Name = "Whole ticks", Waits = () => Zone.Streamer.Arrivals.WaitTotalMs + TickJobs.TotalMs };
        AddChild(clock);
        string[] parts = (Arg("part") ?? Parts).Split(',');
        if (parts.Contains("alike")) foreach (int x in Alike()) yield return x;
        if (parts.Contains("thrown")) foreach (int x in Thrown()) yield return x;
        var seeds = Enumerable.Range(0, 4).Select(_ => (ulong)Rolls.Of("Hulk").NextInt64()).ToArray();
        if (parts.Contains("wreckage")) foreach (int x in Settles(2, seeds[2], clock, wreckage: 8)) yield return x;
        if (!parts.Contains("settles")) yield break;
        foreach (int k in Enumerable.Range(0, int.Parse(Arg("hulks") ?? "2")).Where(k => Arg("only") is not { } one || int.Parse(one) == k))
        {
            foreach (int x in Settles(k, seeds[k], clock)) yield return x;
            // (Asked on the bare ground alone. On wreckage it is told what it touches for as long as something holds it up, and that is as dear as it ever was: printed.)
            Check(_cost.Landed && _cost.Step - _cost.Idle < Middle, $"a big hulk settles on its belly on level ground, somebody beside it, and the engine's step takes under {Middle:F0} ms more for it in the middle tick ({_cost.Step:F1}, {_cost.Idle:F1} before; nine in ten under {_cost.Most:F1}; {_cost.Told})");
        }
    }

    /// <summary>The biggest piece of a crashed liner, as the game's own crash sites are made: 35,000 to 50,000 blocks.</summary>
    Structure Hulk(ulong seed)
    {
        var lib = WorldChoice.Library;
        var part = lib.Sites.Values.First(q => q.Parts.Count > 0 && q.Parts[0].Arg("what") == "capital");
        var plan = CapitalHull.Plan(lib.Kits[part.Style], WorldProfile.Parse(part.Parts[0].Arg("tech", "mid")), new CapitalHull.Spec("liner", "small", "long"), seed);
        return Hulks.Build(plan, Zone.Data.Catalogue, PoiState.Abandoned, seed, Zone.Decor).MaxBy(r => r.Structure.Count).Structure;
    }

    /// <summary>How far its middle goes in a second, m.</summary>
    static IEnumerable<int> Gone(Vessel v, Action<float> far)
    {
        Vector3 lies = v.Body.WorldCenterOfMass.ToGodot();
        float most = 0f;
        for (int t = 0; t < 60; t++)
        {
            yield return 0;
            most = MathF.Max(most, v.Body.WorldCenterOfMass.ToGodot().DistanceTo(lies));
        }
        far(most);
    }

    /// <summary>STAGING: a wreck and all that broke off it are taken away, so the next lies on nothing of it.</summary>
    void Away(Vessel wreck, HashSet<Vessel> there)
    {
        Pieces(wreck, there);
        Zone.Remove(wreck);
    }

    void Pieces(Vessel wreck, HashSet<Vessel> there)
    {
        foreach (Vessel v in Zone.Vessels.Where(v => v != wreck && !there.Contains(v)).ToList()) Zone.Remove(v);
    }

    static double Of(List<double> ticks, double part) => ticks.Count == 0 ? double.NaN : ticks.OrderBy(m => m).ElementAt((int)((ticks.Count - 1) * part));

    /// <summary>STAGING: the ground so far round a point kept solid, whoever is there (a loose body over any that isn't is held where it is), till the streamer has its own interests back.</summary>
    IEnumerable<int> Solid(Vector3 middle, float reach)
    {
        var was = Zone.Streamer.Interests;
        int many = Mathf.CeilToInt(reach / 32f);
        List<Vector3> round = (from x in Enumerable.Range(-many, 2 * many + 1) from z in Enumerable.Range(-many, 2 * many + 1) select middle + new Vector3(32f * x, 0f, 32f * z)).Where(p => p.DistanceTo(middle) < reach + 32f).ToList();
        Zone.Streamer.Interests = () => was().Concat(round.Select(p => new TerrainStreamer.Interest(p, 1, default, true))).ToList();
        for (int t = 0; t < 60 * 60 && !round.All(p => Zone.Streamer.CollidesAt(p)); t++) yield return 0;
        foreach (int x in Play.Drive.Wait(120)) yield return x;
    }

    /// <summary>Whether the engine tells it, in this step, what it touches (<see cref="FreeBinding"/>).</summary>
    static bool Told(Vessel v) => v.Binding is FreeBinding { Rigid.MaxContactsReported: > 0 };

    /// <summary>What the last hulk's settling cost the engine, ms: its step in the middle tick, before the hulk was there, and in nine ticks of ten at the most; and what became of it.</summary>
    (bool Landed, double Step, double Idle, double Most, string Told) _cost;

    /// <summary>A hulk let go over level ground, or over so many pieces of wreckage that lie there: it rides on those as it comes down, turning, for some seconds.</summary>
    IEnumerable<int> Settles(int k, ulong seed, TickClock clock, int wreckage = 0)
    {
        Vector3 pad = default;
        Structure hull = Hulk(seed);
        N.Quaternion turned = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, Mathf.DegToRad(k * 40f));
        var (lo, hi) = hull.Bounds();
        float cell = hull.Grid.CellSize;
        Vector3 Foot(float u, float w) => pad + N.Vector3.Transform(new N.Vector3(Mathf.Lerp(lo.X - 3f, hi.X + 4f, u), 0f, Mathf.Lerp(lo.Z - 3f, hi.Z + 4f, w)) * cell, turned).ToGodot();
        // A flat spot, dry and with nothing built on it as far as the hulk reaches (it lay across a ruin, 5 m up).
        bool Taken(Vector3 p) => Zone.Grounds.NaturalAt(p.X, p.Z) is var g && (g.Y <= 1f || Zone.Water?.LiquidAt(g.X, g.Z, out _) == true || Play.RuinAt(g, 22f));
        // Of some such spots the first that is about level as far as it reaches, or the least uneven (it was cut out of a mesa's edge, 75 m deep).
        (Vector3 Pad, float Relief) best = (default, float.MaxValue);
        for (int i = 0; i < 16 && best.Relief > 8f; i++)
        {
            pad = Play.FlatSpot(_game.Start + new Vector3(k is 1 or 3 ? 900f : 0f, 0f, k >= 2 ? 900f : 0f), 300f + 90f * i, 2f + i, 0.3f, span: 30f, dry: 40f);
            if (Enumerable.Range(0, 9).Any(q => Taken(Foot(0.5f, q / 8f)))) continue;
            float[] tops = Enumerable.Range(0, 27).Select(q => Foot(q % 3 / 2f, q / 3 / 8f)).Select(p => Zone.Grounds.Natural(p.X, p.Z)).ToArray();
            if (tops.Max() - tops.Min() < best.Relief) best = (pad, tops.Max() - tops.Min());
        }
        if (best.Relief == float.MaxValue) throw new InvalidOperationException("SET-UP MISS: no spot with nothing built on it for the length of a hulk");
        pad = best.Pad;
        Vector3 middle = Foot(0.5f, 0.5f), end = Foot(0.5f, hi.Z > -lo.Z ? 1f : 0f), out_ = ((end - middle) with { Y = 0f }).Normalized();
        foreach (int x in StandAt(_game, end + out_ * 4f)) yield return x;
        Playthrough.Clearing(Zone, middle, Foot(0f, 0f).DistanceTo(middle) + 6f);

        // STAGING (printed): the ground under it cut level, as only some worlds have it, and kept solid under the whole of it.
        var foot = new HashSet<(int X, int Z)>();
        for (float u = 0f; u <= 1f; u += 0.5f / (hi.X - lo.X + 7f))
            for (float w = 0f; w <= 1f; w += 0.5f / (hi.Z - lo.Z + 7f)) { Vector3 p = Foot(u, w); foot.Add((Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z))); }
        (int floor, string cut) = Level(foot);
        var was = Zone.Streamer.Interests;
        foreach (int x in Solid(middle, Foot(0f, 0f).DistanceTo(middle))) yield return x;
        GD.Print($"  (staging: hulk {k}, {hull.Count} blocks, {(hi.Z - lo.Z + 1) * cell:F0} m long, over {pad}, turned {k * 40}; {cut}, solid under the whole of it)");

        yield return 0;
        HashSet<Vessel> there = Zone.Vessels.ToHashSet();
        for (int n = 0; n < wreckage; n++) Cube(2 + n % 2, Foot(0.3f + 0.4f * (n % 2), 0.2f + 0.6f * n / wreckage) with { Y = floor + 0.6f }, 0.3f * n);
        if (wreckage > 0) foreach (int x in Play.Drive.Wait(240)) yield return x;
        clock.From();
        foreach (int x in Play.Drive.Wait(60)) yield return x;
        double idle = Of(clock.Each, 0.5), rest = Of(clock.Steps, 0.5);
        var v = (Vessel)_spawnLoose.Invoke(null, new object[] { Zone, hull, (pad with { X = pad.X + 0.01f * int.Parse(Arg("aside") ?? "0"), Y = floor + High }).ToNumerics(), turned, 0UL });
        int blocks = hull.Count, strikes = 0, slept = -1, landed = -1, tick = 0, fell = 0;
        float fastest = 0f, harm = 0f;
        void Struck(ImpactInfo i)
        {
            if (i.Body != v.Body) return;
            strikes++;
            fastest = MathF.Max(fastest, i.Speed);
            harm += i.Damage;
            GD.Print($"    strike {strikes}, tick {tick}: {i.Speed:F1} m/s on {(i.Other != null ? i.Other.Label : i.Surface.ToString())}, {i.Damage:F1} damage, normal {i.Normal:F2}");
        }
        Zone.Physics.Impact += Struck;
        // Timed from the tick it comes within a tick or two of the ground till it sleeps (or for 40 s; on wreckage it rocks for longer).
        for (; tick < 60 * (wreckage > 0 ? 80 : 40) && slept < 0; tick++)
        {
            Alone(tick);
            yield return 0;
            if (Told(v)) fell++;
            if (landed < 0 && v.DepthBelow() > -0.4f)
            {
                landed = tick;
                clock.From();
            }
            if (landed >= 0 && v.Body.Asleep) slept = tick;
            if (tick % 60 == 59 && slept < 0) GD.Print($"    {tick / 60 + 1} s: its lowest corner {-v.DepthBelow():F2} m up, it goes at {v.Body.InParentVelocity:F2}, turns {v.Body.InParentAngularVelocity.Length():F3} rad/s, {v.PendingShapes} chunks to come{(Zone.Held.Contains(v.Body) ? ", held till the ground is there" : "")}");
        }
        Zone.Physics.Impact -= Struck;
        List<double> settling = clock.Each.ToList(), steps = clock.Steps.ToList();
        string longest = $"{clock.Worst:F1}, tick {clock.At}: {clock.What}";
        float still = 0f;
        clock.From();
        foreach (int x in Gone(v, m => still = m)) yield return x;
        double after = Of(clock.Steps, 0.5);
        int awake = Zone.Physics.Bodies.Count(b => b.Motion == GalHack.Physics.Motion.Free && !b.Asleep);
        double step = Of(steps, 0.5), most = Of(steps, 0.9);
        N.Vector3 up = N.Vector3.Transform(N.Vector3.UnitY, v.Body.WorldRotation);
        float lean = Mathf.RadToDeg(MathF.Acos(Math.Clamp(up.Y, -1f, 1f))), deepest = v.DepthBelow();
        string told = $"{blocks} blocks, {v.HullShapes.ShapeCount} shapes, {strikes} strikes, the fastest at {fastest:F1} m/s, {harm:F1} harm, {v.Structure.Count} blocks left; at the ground on tick {landed}, asleep on {slept}, told what it touched in {fell} of them; leaning {lean:F1} degrees, its lowest corner {deepest:F2} m into the ground";
        GD.Print($"  hulk {k}: {told}; its middle at {v.Body.WorldCenterOfMass:F3}, its bow towards {N.Vector3.Transform(N.Vector3.UnitZ, v.Body.WorldRotation):F4}");
        GD.Print($"  hulk {k}: {settling.Count} ticks as it settled: the middle one {Of(settling, 0.5):F1} ms (before it was there, {idle:F1}), nine in ten under {Of(settling, 0.9):F1}; the engine's step {step:F1} (before, {rest:F1}; in the second after, {after:F1}, the hulk {(v.Body.Asleep ? "asleep" : "awake")} and {awake} loose things awake), nine in ten under {most:F1}; the longest {longest}; {settling.Count(m => m > 16.7)} longer than a frame");
        _cost = (landed >= 0, step, rest, most, told);
        bool hurt = strikes > 0 && (wreckage == 0 || fastest > Zone.Physics.Rules.Contacts.SafeSpeed ? harm > 0f : harm == 0f); // (let down by the pieces it may strike nothing hard enough)
        Check(hurt && deepest is > -0.5f and < 0.6f && slept >= 0 && still < 0.05f, $"{(wreckage > 0 ? $"a big hulk let go over {wreckage} pieces of wreckage" : "a big hulk let go over level ground")} takes the harm of its fall, and comes to rest on the ground and sleeps: it goes {still:F3} m in a second then ({told})");

        if (wreckage > 0)
        {
            Away(v, there);
            Zone.Streamer.Interests = was;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            yield break;
        }
        foreach (int x in LiesOn(v, middle)) yield return x;

        // Pushed along at a run, as something driven into it would: awake, and asleep again where it has slid to. (What broke off it is taken away first: a piece that lies before it stops it
        // sooner, and one it lies on, never quite still, keeps it awake. How far it slides is the ground's: 9 cm on a glacier, half a metre on another; one tick at that speed is 5.)
        Pieces(v, there);
        for (int t = 0; t < 60 * 20 && (t < 30 || !v.Body.Asleep); t++) yield return 0;
        bool asleep = v.Body.Asleep;
        Vector3 lay = v.Body.WorldCenterOfMass.ToGodot();
        Zone.Physics.AddImpulse(v.Body, v.Body.Mass * 3f * out_.ToNumerics(), ForceKind.Contact);
        int woke = -1, again = -1;
        clock.From();
        for (int t = 0; t < 60 * 20 && again < 0; t++)
        {
            yield return 0;
            if (woke < 0 && !v.Body.Asleep) woke = t;
            if (woke >= 0 && v.Body.Asleep) again = t;
        }
        float slid = (v.Body.WorldCenterOfMass.ToGodot() - lay).Length();
        Check(asleep && woke is >= 0 and < 5 && again >= 0 && slid is > 0.05f and < 3f, $"pushed at 3 m/s it wakes, slides {slid:F2} m and sleeps again (asleep before {asleep}, awake on tick {woke}, asleep on {again}; the middle tick {clock.Each.OrderBy(m => m).ElementAt(clock.Each.Count / 2):F1} ms)");
        Away(v, there);
        Zone.Streamer.Interests = was;
        foreach (int x in Play.Drive.Wait(30)) yield return x;
    }

    /// <summary>What comes to lie on a big hulk that is told of nothing knows it: a loose piece let fall on it, a craft set down on it and the sleeper.</summary>
    IEnumerable<int> LiesOn(Vessel hulk, Vector3 middle)
    {
        // The flattest spots on top of it, by rays from over it.
        PhysicsDirectSpaceState3D space = Zone.GetWorld3D().DirectSpaceState;
        float Top(float x, float z) => space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3(x, middle.Y + 120f, z), new Vector3(x, middle.Y - 20f, z), Layers.Hull)) is { Count: > 0 } hit
            && Zone.Host.BodyOf(hit["collider"].AsGodotObject()) == hulk.Body ? hit["position"].AsVector3().Y : float.NegativeInfinity;
        var (least, greatest) = hulk.Structure.Bounds();
        float cell = hulk.Structure.Grid.CellSize;
        var overIt = (from x in Enumerable.Range(0, 200) from z in Enumerable.Range(0, 200) where least.X + 2f * x < greatest.X && least.Z + 2f * z < greatest.Z
            select hulk.ToWorld(new N.Vector3(least.X + 2f * x + 0.7f, greatest.Y, least.Z + 2f * z + 0.7f) * cell)).Select(q => (At: q, High: Top(q.X, q.Z))).Where(q => float.IsFinite(q.High)).ToList();
        var taken = new List<(Vector3 At, float Round)>();
        Vector3 Spot(float round, float most)
        {
            (Vector3 At, float Off) best = (default, float.PositiveInfinity);
            foreach ((Vector3 at, float high) in overIt)
            {
                float off = 0f;
                if (taken.Any(t => (t.At - at) with { Y = 0f } is var d && d.Length() < t.Round + round + 2f)) continue;
                for (int k = 0; k < 16 && off < best.Off; k++)
                    off = MathF.Max(off, MathF.Abs(high - Top(at.X + MathF.Cos(k * Mathf.Tau / 8f) * round * (k < 8 ? 1f : 0.5f), at.Z + MathF.Sin(k * Mathf.Tau / 8f) * round * (k < 8 ? 1f : 0.5f))));
                if (off < best.Off) best = (at with { Y = high }, off);
            }
            if (best.Off > most) throw new InvalidOperationException($"SET-UP MISS: nowhere flat enough on the hulk for {round:F1} m (the best {best.Off:F2} m)");
            taken.Add((best.At, round));
            return best.At;
        }
        bool slept = hulk.Body.Asleep;
        Structure skiff = TestRows.Ours(_game.StarterPlan);
        var (lo, hi) = skiff.Bounds();
        Vector3 forCraft = Spot(0.5f * MathF.Max(hi.X - lo.X, hi.Z - lo.Z), 1.5f), forPiece = Spot(1.5f, 0.4f), forSleeper = Spot(0.6f, 0.4f);
        Vessel craft = Vessel.Spawn(Zone, skiff, (forCraft + Vector3.Up * 40f).ToNumerics(), 0f, landed: true);
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        float feet = MathF.Max(craft.Body.Shape.FeetBelowOrigin, craft.Spec.LandingGear.Select(l => l.Length - l.Position.Y).DefaultIfEmpty(0f).Max());
        craft.Controller.PlaceLanded(craft.Body, (forCraft + Vector3.Up * (feet + 0.5f)).ToNumerics(), 0f);
        craft.Controller.Wake(craft.Body); // (it lets itself down on its legs, whatever is under each)
        craft.Binding.Teleport();
        Vessel piece = Piece(forPiece + Vector3.Up * 5f);
        float struck = 0f;
        void Struck(ImpactInfo i)
        {
            if (i.Body == piece.Body && i.Other == hulk.Body || i.Body == hulk.Body && i.Other == piece.Body) struck = MathF.Max(struck, i.Speed);
        }
        Zone.Physics.Impact += Struck;
        N.Vector3 back = _game.Survivor.WorldFeet.ToNumerics();
        _game.Survivor.PlaceOutside((forSleeper + Vector3.Up * 0.1f).ToNumerics());
        for (int t = 0; t < 60 * 20 && (t < 120 || !piece.Body.Asleep); t++) yield return 0;
        // STAGING: it bounces, and may roll off the hulk: let fall again on another flat spot of it, twice at most.
        for (int more = 0; more < 2 && MathF.Abs(piece.Body.WorldCenterOfMass.Y - Top(piece.Body.WorldCenterOfMass.X, piece.Body.WorldCenterOfMass.Z)) > 1.5f; more++)
        {
            GD.Print($"    (staging: the piece rolled off the hulk, {N.Vector3.Distance(piece.Body.WorldCenterOfMass, forPiece.ToNumerics()):F1} m from where it was let fall on; again on another spot)");
            Zone.Remove(piece);
            forPiece = Spot(1.5f, 0.4f);
            piece = Piece(forPiece + Vector3.Up * 5f);
            struck = 0f;
            for (int t = 0; t < 60 * 20 && (t < 120 || !piece.Body.Asleep); t++) yield return 0;
        }
        Zone.Physics.Impact -= Struck;
        Body feetOn = _game.Survivor.Body;
        bool Holds(Body b) => b.Frame == hulk.Body;
        Check(struck > 8f && Holds(piece.Body) && piece.Body.Support == Support.On && piece.Body.StandsOn == hulk.Body && piece.Body.Asleep && Holds(craft.Body) && Holds(feetOn) && feetOn.Support == Support.On && feetOn.StandsOn == hulk.Body,
            $"what comes to lie on a big hulk knows it: a loose piece let fall on it struck it at {struck:F1} m/s ({piece.Body.Support} {piece.Body.StandsOn?.Label ?? "nothing"}, held by {piece.Body.Frame?.Label ?? "nobody"}, asleep {piece.Body.Asleep}, {N.Vector3.Distance(piece.Body.WorldCenterOfMass, forPiece.ToNumerics()):F1} m from where it was let fall on, {piece.Body.WorldCenterOfMass.Y - forPiece.Y:F1} m over that), "
            + $"a craft set down on it is held by {craft.Body.Frame?.Label ?? "nobody"}, the sleeper stands {feetOn.Support} {feetOn.StandsOn?.Label ?? "nothing"}, held by {feetOn.Frame?.Label ?? "nobody"} (the hulk asleep before {slept}, after {hulk.Body.Asleep})");
        _game.Survivor.PlaceOutside(back + N.Vector3.UnitY * 0.2f);
        Zone.Remove(piece);
        Zone.Remove(craft);
    }

    /// <summary>STAGING: every third of a second the animals about are taken away: what falls here comes down on what it is let fall on (a wreck had struck one that grazed there, and rolled off it).</summary>
    void Alone(int tick)
    {
        if (tick % 20 != 0) return;
        for (int i = 0; i < Zone.Wildlife.SimCount; i++)
        {
            Wildlife.WildSim sim = Zone.Wildlife.SimAt(i, out _);
            foreach (Wildlife.Creature c in sim.Creatures.ToList()) if (!c.Removed) sim.Remove(c);
        }
    }

    /// <summary>
    /// The ground cut level there, at its lowest or a little under it: cut less than half a cell under the lowest spot the smooth ground keeps dips and lips of it (from -0.16 to 0.44 m of the cut and up to 23
    /// degrees on volcanic 2074316430288022882, where the lowest lay 0.11 over it; a cell lower, within 0.05 m and one degree).
    /// </summary>
    (int Floor, string Cut) Level(HashSet<(int X, int Z)> foot)
    {
        var tops = foot.ToDictionary(f => f, f => Zone.Grounds.Natural(f.X + 0.5f, f.Z + 0.5f));
        float low = tops.Values.Min();
        int floor = Mathf.FloorToInt(low + 0.01f);
        if (low - floor < 0.5f && tops.Values.Max() - floor > 0.05f) floor--;
        int dug = Zone.Edits.DigCells(tops.SelectMany(t => Enumerable.Range(floor, Math.Max(0, Mathf.CeilToInt(t.Value) + 2 - floor)).Select(y => new TInt3(t.Key.X, y, t.Key.Z)))).Removed.Count;
        return (floor, $"the ground under it from {low:F2} to {tops.Values.Max():F2}, {dug} cells of it dug level at {floor}");
    }

    /// <summary>The same so far each way from a spot, and the spot there.</summary>
    Vector3 Level(Vector3 pad, int half)
    {
        var foot = new HashSet<(int X, int Z)>();
        for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++) foot.Add((Mathf.FloorToInt(pad.X) + x, Mathf.FloorToInt(pad.Z) + z));
        (int floor, string cut) = Level(foot);
        GD.Print($"  (staging: {cut}, {half} m each way from {pad})");
        return pad with { Y = floor };
    }

    /// <summary>How steep the ground is at the steepest so far each way from a spot, degrees, by rays.</summary>
    float Steepest(Vector3 pad, float half)
    {
        PhysicsDirectSpaceState3D space = _game.GetViewport().World3D.DirectSpaceState;
        float up = 1f;
        for (float x = -half; x <= half; x += 0.25f)
            for (float z = -half; z <= half; z += 0.25f)
            {
                Vector3 at = pad + new Vector3(x, 0f, z);
                Godot.Collections.Dictionary hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 3f, at + Vector3.Down * 3f, Layers.World));
                up = MathF.Min(up, hit.Count > 0 ? hit["normal"].AsVector3().Y : -1f);
            }
        return Mathf.RadToDeg(Mathf.Acos(up));
    }

    /// <summary>Two plates side by side, broken loose.</summary>
    Vessel Piece(Vector3 at)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var plan = new Structure(cat) { Name = "Piece", Mode = CoreMode.Flight };
        for (int x = 0; x < 2; x++) plan.Set(new Int3(x, 0, 0), Building.Make(plan, cat.Type("iron-plated")));
        plan.DirtyChunks.Clear();
        Vessel v = Vessel.Spawn(Zone, plan, at.ToNumerics(), 0f, landed: false);
        Zone.Physics.MakeWreck(v.Body);
        return v;
    }

    /// <summary>A lump of so many blocks each way, broken loose.</summary>
    Vessel Cube(int side, Vector3 at, float heading)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var plan = new Structure(cat) { Name = "Cube", Mode = CoreMode.Flight };
        for (int x = 0; x < side; x++)
            for (int y = 0; y < side; y++)
                for (int z = 0; z < side; z++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.DirtyChunks.Clear();
        Vessel v = Vessel.Spawn(Zone, plan, at.ToNumerics(), heading, landed: false);
        Zone.Physics.MakeWreck(v.Body);
        return v;
    }

    /// <summary>
    /// A slab just too big to be told by the engine always what it touches, so that it asks (contacts.toldUnder), let fall on the bare ground: flat, where it strikes as hard as the same one always
    /// told, takes as much harm, and lies on it; and in six poses on an edge or a corner, where its blow is worth the speed it came at. (There it is measured against its own fall. The told one falls
    /// from the same poses, and its harm is printed: where a corner touches level ground the engine tells it a slanted face now and then, and PhysicsWorld.FreeBodyImpact judges that blow too low.
    /// In 160 poses on four worlds 12 of the told ones came to 0.87 of the speed they came at, on average, and the asking ones there to 0.99; in the rest both came to 1.00. A pose under 0.90 is a finding
    /// to trace, never a limit to widen: of 220 none was, and six drawn from them fail once in 3,200. That holds for the pad as it is dug now, level to one degree. A pad that isn't is a set-up miss: run the scene
    /// again on another world, and never count the miss as passed.)
    /// Then on rock made for it: down on a ledge with a skirt that scrapes its side, and into a
    /// notch between two slopes. (A hulk that asked had the wall's face reckoned into the floor's blow on a town's roof, and took 280 harm in place of 335.)
    /// </summary>
    IEnumerable<int> Alike()
    {
        Vector3 pad = Play.FlatSpot(_game.Start, 200f, Rolled.Next(6), span: 20f, dry: 30f);
        foreach (int x in StandAt(_game, pad + Vector3.Back * 40f)) yield return x;
        Playthrough.Clearing(Zone, pad, 45f);
        pad = Level(pad, 12);
        var was = Zone.Streamer.Interests;
        foreach (int x in Solid(pad, 60f)) yield return x;
        float steep = Steepest(pad, 10f);
        if (steep > 3f) throw new InvalidOperationException($"SET-UP MISS: the ground dug level at {pad} is {steep:F1} degrees steep somewhere (3 at the most): on a slope a blow is not worth the whole fall");
        PhysicsRules.ContactData contacts = Zone.Physics.Rules.Contacts;
        float under = contacts.ToldUnder;
        var all = new List<(string At, bool Told, float Speed, float Harm, bool Lies, float Up, float Came)>();
        int poses = Math.Max(1, int.Parse(Arg("poses") ?? "6"));
        Random dice = Rolls.Of("Slab");
        foreach (string at in new[] { "flat" }.Concat(Enumerable.Range(1, poses).Select(k => $"on an edge {k}")).Concat(["past a wall", "clear of the wall", "in a notch"]))
        {
            bool ledge = at.EndsWith("wall"), notch = at == "in a notch", edge = at.StartsWith("on an edge"), first = at == "on an edge 1";
            // (The first stands all but on its edge; the others are turned, leant and tilted anyhow, and let go from somewhere else.)
            (float yaw, float lean, float tilt, float high) = !edge ? (0f, 0f, 0f, 9f) : first ? (dice.NextSingle() * Mathf.Tau, 0.05f, 0f, 14f)
                : (dice.NextSingle() * Mathf.Tau, dice.NextSingle() * 1.5f, dice.NextSingle() * 0.6f - 0.3f, 12f + 6f * dice.NextSingle());
            Vector3 rock = pad + Vector3.Up * 20f;
            // STAGING: a ledge (its side at rock.X, its top at rock.Y), or two slopes that meet at rock, fixed to the ground as a place's blocks are.
            var made = new List<StaticBody3D>();
            void Rock(Transform3D stands, Vector3 size)
            {
                var body = new StaticBody3D { CollisionLayer = GalHack.Physics.Layers.World, CollisionMask = 0 };
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
                Zone.AddChild(body);
                body.GlobalTransform = stands;
                made.Add(body);
            }
            if (ledge) Rock(new Transform3D(Basis.Identity, rock + new Vector3(15f, -4f, 0f)), new Vector3(30f, 8f, 30f));
            if (notch)
                foreach (float side in new[] { -1f, 1f })
                {
                    var leans = new Basis(Vector3.Back, side * Mathf.DegToRad(40f));
                    Rock(new Transform3D(leans, rock + leans * new Vector3(side * 10f, -2f, 0f)), new Vector3(20f, 4f, 30f));
                }
            foreach (bool always in new[] { true, false })
            {
                const int wide = 11;
                contacts.ToldUnder = always ? 1000f : under;
                Catalogue cat = Zone.Data.Catalogue;
                var plan = new Structure(cat) { Name = $"Slab {wide}", Mode = CoreMode.Flight };
                for (int x = 0; x < wide; x++)
                    for (int z = 0; z < 10; z++)
                        for (int y = ledge && x == 0 ? -4 : notch && x is 0 or wide - 1 ? -1 : 0; y < 2; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
                plan.DirtyChunks.Clear();
                Vessel v = Vessel.Spawn(Zone, plan, (pad + Vector3.Up * 60f).ToNumerics(), 0f, landed: false);
                for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
                Zone.Physics.MakeWreck(v.Body);
                N.Vector3 middle = new N.Vector3(wide, 2f, 10f) * 0.5f;
                N.Quaternion turned = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitX, edge ? Mathf.Pi / 2f + lean : ledge || notch ? 0f : 0.05f);
                if (edge) turned = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, yaw) * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, tilt) * turned;
                v.Body.InParentRotation = turned;
                v.Body.InParentPosition = (pad + Vector3.Up * high).ToNumerics() - N.Vector3.Transform(middle, turned);
                // (Its skirt, a block thick, passes the ledge's edge after 0.9 s, 3 cm from its side and drifting up against it, or half a metre further out; into the notch on both its feet at once.)
                if (ledge) v.Body.InParentPosition = (rock + new Vector3(at == "past a wall" ? -0.98f : -1.7f, 8f, -5f)).ToNumerics();
                if (notch) v.Body.InParentPosition = (rock + new Vector3(-5f, 20f, -4.5f)).ToNumerics();
                v.Body.InParentVelocity = new N.Vector3(ledge ? 0.5f : 0f, 0f, 0f);
                v.Body.InParentAngularVelocity = N.Vector3.Zero;
                v.Binding.Teleport();
                bool told = false;
                float mass = v.Body.Mass / 1000f, speed = 0f, harm = 0f, up = 1f, came = 0f;
                bool touched = false; // (before that: how fast its middle goes as the engine's step begins)
                void Struck(ImpactInfo i)
                {
                    if (i.Body != v.Body && i.Other != v.Body) return;
                    if (speed == 0f) told = Told(v);
                    speed = MathF.Max(speed, i.Speed);
                    if (i.Speed > 5f) up = MathF.Min(up, i.Normal.Y);
                    if (i.Body == v.Body) harm += i.Damage / mass;
                    if (made.Count > 0) GD.Print($"    {i.Speed:F2} m/s, {i.Damage:F3} damage, normal {i.Normal:F2}, blow {i.Body.InParentBlow:F2}");
                }
                Zone.Physics.Impact += Struck;
                int slept = -1;
                for (int t = 0; t < (edge && !first ? 240 : 60 * 20) && slept < 0; t++) // (the crash is over in two seconds; whether it comes to rest and sleeps, the first tells)
                {
                    Alone(t);
                    yield return 0;
                    touched |= v.Body.InParentBlow.Length() > 0.1f;
                    if (!touched) came = v.Body.InParentComing.Length();
                    if (v.Body.Asleep) slept = t;
                }
                Zone.Physics.Impact -= Struck;
                bool lies = (slept >= 0 || edge && !first) && (made.Count > 0 ? v.Body.WorldPosition.Y > rock.Y - 0.1f : v.DepthBelow() is > -0.3f and < 0.3f);
                GD.Print($"  a slab {wide} by 10 m, {mass:F0} t, {(told ? "told" : "asking")}, let fall {at}{(edge ? $" (yaw {yaw:F2}, lean {lean:F2}, tilt {tilt:F2}, {high:F1} m up)" : "")}: came at {came:F2} m/s, struck at {speed:F2} m/s, {harm:F3} harm a tonne, asleep on tick {slept}");
                all.Add((at, told, speed, harm, lies, up, came));
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(10)) yield return x;
            }
            foreach (StaticBody3D body in made) body.QueueFree();
            foreach (int x in Play.Drive.Wait(2)) yield return x;
        }
        Zone.Streamer.Interests = was;
        contacts.ToldUnder = under;
        bool staged = all.Count(a => a.Told) == all.Count / 2 && all.Where((_, i) => i % 2 == 0).All(a => a.Told);
        bool Near(float a, float b) => MathF.Abs(a - b) <= 0.05f * MathF.Max(a, b);
        int walls = 2 + 2 * poses;
        string Said(int from, int many) => string.Join("; ", all.Skip(from).Take(many).Select(a => $"{(a.Told ? "told" : "asking")}, {a.At}: {a.Speed:F1} m/s, {a.Harm:F3} a tonne, lies on it {a.Lies}, the faces it struck {a.Up:F2} up"));
        static bool Lies((string At, bool Told, float Speed, float Harm, bool Lies, float Up, float Came) a) => a.Lies && a.Speed > 8f && a.Harm > 0f;
        bool Same(int from, int many) => all.Skip(from).Take(many).All(Lies) && all.Skip(from).Take(many).Chunk(2).All(c => Near(c[0].Speed, c[1].Speed) && Near(c[0].Harm, c[1].Harm));
        // On an edge or a corner: what the asking one's blow was worth, of the speed it came at.
        var edges = all.Skip(2).Take(2 * poses).Chunk(2).ToArray();
        float[] worth = edges.Select(c => c[1].Speed / MathF.Max(c[1].Came, 1f)).Order().ToArray();
        float half = (worth[(poses - 1) / 2] + worth[poses / 2]) / 2f;
        string pairs = string.Join(", ", edges.Select(c => $"{c[1].Speed / c[1].Came:F3} (told {c[0].Speed / c[0].Came:F3}; {c[1].Harm:F4} and {c[0].Harm:F4} a tonne)"));
        GD.Print($"  on an edge, a blow's worth of the speed it came at, asking and told: {pairs}");
        Check(staged && Same(0, 2), $"a loose slab too big to be told what it touches ({under:F0} m2) strikes the bare ground flat and lies on it as the same slab told (staged {staged}; {Said(0, 2)})");
        Check(edges.All(c => Lies(c[1])) && worth[0] >= 0.9f && worth[^1] <= 1.01f && MathF.Abs(half - 1f) <= 0.01f,
            $"let fall on an edge or a corner its blow is worth the speed it came at: in each of {poses} poses 0.90 to 1.01 of it, the middle one within 1 % ({pairs}; the middle one {half:F3}; {Said(3, 1)})");
        Check(all[walls + 1].Lies && all[walls + 1].Up > 0.95f && Same(walls + 2, 2), $"scraping a wall on its way down onto a ledge it has only the floor's face in the blow ({Said(walls, 4)})");
        Check(Same(walls + 4, 2), $"and between two slopes both sides count for it as when it is told ({Said(walls + 4, 2)})");
        foreach (int x in Play.Drive.Wait(20)) yield return x;
    }

    /// <summary>What whoever stands under a wreck would take of it: read, and refused.</summary>
    sealed class Reads : IDamageSink
    {
        public readonly List<float> Each = new();
        public float All => Each.Sum();
        public float Take(Body body, float raw)
        {
            Each.Add(raw);
            return 0f;
        }
    }

    /// <summary>A square deck so many cells each way from its middle, two deep.</summary>
    Structure Deck(int half)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var plan = new Structure(cat) { Name = "Deck", Mode = CoreMode.Base };
        for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++)
                for (int y = -1; y <= 0; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(0, -2, 0), Building.Make(plan, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        plan.DirtyChunks.Clear();
        return plan;
    }

    /// <summary>One of the starting blueprints, as a sleeper's own.</summary>
    Structure Ours(string file) => TestRows.Ours(Blueprint.Load(File.ReadAllText(GameData.Own($"data/blueprints/{file}.gbp")), Zone.Data.Catalogue, out _));

    /// <summary>
    /// A wrecked Frigate (too big to be told always what it touches) thrown at the ground and at a base's wall, and let fall on a craft that stands there, a deck, a sleeper, one thrown in under it
    /// as it comes down, a loose piece and a wreck that lies there: it knows what it struck each time, told it by the engine wherever that is more than the ground, and takes the harm of it. What
    /// it is let fall on holds it, and it sleeps there.
    /// </summary>
    IEnumerable<int> Thrown()
    {
        bool hulk = Arg("wreck") == "hulk";
        if (Arg("at") is { } only) GD.Print($"  (only what is thrown at {only})");
        foreach (string at in hulk ? new[] { "a deck", "a base" } : new[] { "the ground", "a craft", "a base", "a deck", "a sleeper", "a sleeper coming in", "a loose piece", "a lying wreck" })
        {
            if (Arg("at") is { } one && !at.EndsWith(one)) continue;
            bool somebody = at.StartsWith("a sleeper");
            Vector3 pad = Play.FlatSpot(_game.Start, 260f, Rolled.Next(6), span: 20f, dry: 30f);
            foreach (int x in StandAt(_game, at == "a sleeper" ? pad : pad + (hulk ? Vector3.Right * 70f : Vector3.Back * 45f))) yield return x;
            Playthrough.Clearing(Zone, pad, hulk ? 120f : 90f);
            bool comes = at == "a sleeper coming in", light = at == "a loose piece"; // (a light thing it presses into the ground passes the blow on to that: PhysicsWorld.FreeBodyImpact)
            if (somebody) pad = Level(pad, 28); // (elsewhere it may strike a rise in the ground first)
            Vessel under = at switch
            {
                "a craft" => Vessel.Spawn(Zone, Ours("hauler"), (Zone.Grounds.NaturalAt(pad.X, pad.Z) + Vector3.Up * 3f).ToNumerics(), 0f, true),
                "a base" => Vessel.SpawnBase(Zone, Ours("outpost"), Zone.Grounds.NaturalAt(pad.X, pad.Z).ToNumerics(), 0f),
                "a deck" => Vessel.SpawnBase(Zone, Deck(28), (Zone.Grounds.NaturalAt(pad.X, pad.Z) + Vector3.Up * 6f).ToNumerics(), 0.4f) /* clear of the ground all along it */,
                "a loose piece" => Piece(Zone.Grounds.NaturalAt(pad.X, pad.Z) + Vector3.Up * 1f),
                _ => null,
            };
            var was = Zone.Streamer.Interests;
            foreach (int x in Solid(pad, 120f)) yield return x;
            if (at == "a sleeper") _game.Survivor.PlaceOutside((pad + Vector3.Up * 0.05f).ToNumerics());
            if (at == "a lying wreck")
            {
                under = Vessel.Spawn(Zone, Ours("frigate"), (Zone.Grounds.NaturalAt(pad.X, pad.Z) + Vector3.Up * 6f).ToNumerics(), 0f, false);
                for (int t = 0; t < 600 && under.PendingShapes > 0; t++) yield return 0;
                Zone.Physics.Hurt(under.Body, under.Body.Integrity * 2f + 1e5f);
                for (int t = 0; t < 1200 && !(under.IsWreck && under.Body.Asleep); t++) yield return 0;
            }
            HashSet<Vessel> there = Zone.Vessels.ToHashSet();
            Body met_ = somebody ? _game.Survivor.Body : under?.Body;
            // STAGING: wrecked high over the spot, then put where it is let go from, turned and thrown.
            Vessel v = hulk ? (Vessel)_spawnLoose.Invoke(null, new object[] { Zone, Hulk((ulong)Rolls.Of("Hulk").NextInt64()), (pad + Vector3.Up * 90f).ToNumerics(), N.Quaternion.Identity, 0UL })
                : Vessel.Spawn(Zone, Ours("frigate"), (pad + Vector3.Up * 60f).ToNumerics(), 0f, false);
            for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
            Zone.Physics.Hurt(v.Body, v.Body.Integrity * 2f + 1e5f);
            for (int t = 0; t < 60 && !v.IsWreck; t++) yield return 0;
            var (lo, hi) = v.Structure.Bounds();
            N.Vector3 middle = new N.Vector3(lo.X + hi.X + 1, lo.Y + hi.Y + 1, lo.Z + hi.Z + 1) * 0.5f * v.Structure.Grid.CellSize;
            float up = at == "a deck" ? 30f : at == "a lying wreck" ? 36f : 22f, off = at == "the ground" ? 25f : 0f;
            Vector3 over = somebody ? pad : Zone.Grounds.NaturalAt(pad.X, pad.Z);
            if (at == "a base" && !hulk)
            {
                // Thrown on its roof: one that touches the ground just before it is turned by that, another way a centimetre further on.
                var (low, top) = under.Structure.Bounds();
                over = under.ToWorld(new N.Vector3((low.X + top.X + 1) * 0.5f, top.Y + 1, (low.Z + top.Z + 1) * 0.5f) * under.Structure.Grid.CellSize);
                (up, off) = (middle.Y - lo.Y * v.Structure.Grid.CellSize + 9f, 10f); // (over the middle of it as it comes down: some 7 m, 1.2 s)
            }
            if (hulk) (up, off) = (middle.Y - lo.Y * v.Structure.Grid.CellSize + (at == "a base" ? under.ToWorld(new N.Vector3(0f, under.Structure.Bounds().max.Y + 1, 0f)).Y - Zone.Grounds.NaturalAt(pad.X, pad.Z).Y + 6f : 14f), 0f); // (straight down on it)
            N.Quaternion turned = N.Quaternion.CreateFromAxisAngle(N.Vector3.Normalize(new N.Vector3(1f, 0f, 0.4f)), hulk ? 0f : at == "the ground" ? 0.3f : 0.1f);
            v.Body.InParentRotation = turned;
            v.Body.InParentPosition = (over + new Vector3(0f, up, -off)).ToNumerics() - N.Vector3.Transform(middle, turned);
            v.Body.InParentVelocity = new N.Vector3(0f, 0f, off == 0f ? 0f : at == "a base" ? 8f : 20f);
            v.Body.InParentAngularVelocity = hulk || at != "the ground" ? N.Vector3.Zero : new N.Vector3(0.5f, 0.1f, 0f);
            v.Binding.Teleport();
            float mass = v.Body.Mass, harm = 0f, met = 0f, ground = 0f, its = 0f;
            int blocks = v.Structure.Count, strikes = 0;
            bool? told = null; // (as it first struck what was in its way)
            bool thrown = false;
            void Struck(ImpactInfo i)
            {
                if (i.Body != v.Body && i.Other != v.Body) return;
                Body other = i.Body == v.Body ? i.Other : i.Body;
                strikes++;
                harm += i.Damage;
                if (i.Body == v.Body && other != null && other == met_ && (comes || i.Speed > Zone.Physics.Rules.Contacts.SafeSpeed)) told ??= Told(v); // (one that has bounced off the ground first and only rolls onto it takes no harm by that, and has no need to be told)
                if (other == null) ground = MathF.Max(ground, i.Speed);
                else if (other == met_) (met, its) = (MathF.Max(met, i.Speed), its + i.Damage);
                if (strikes < 12) GD.Print($"    strike {strikes}: {i.Speed:F1} m/s on {other?.Label ?? i.Surface.ToString()}, {i.Damage:F1} damage, normal {i.Normal:F2}; it goes at {v.Body.InParentVelocity:F1}");
            }
            Zone.Physics.Impact += Struck;
            var takes = new Reads();
            IDamageSink sink = _game.Survivor.Body.DamageSink;
            if (somebody) _game.Survivor.Body.DamageSink = takes;
            int slept = -1, held = 0;
            float still = 0f;
            Body holder = v.Body.Frame;
            for (int t = 0; t < 60 * 40 && slept < 0; t++)
            {
                Alone(t);
                yield return 0;
                if (v.Body.Frame != holder) (holder, held) = (v.Body.Frame, held + 1);
                if (!thrown && comes && v.DepthBelow() > -1.2f)
                {
                    // STAGING: thrown in under it from beside it, 5 m a tick, clear of its box two ticks before it comes down on them.
                    thrown = true;
                    Aabb box = GodotMath.TransformOf(v.Body) * v.HullShapes.Bounds;
                    _game.Survivor.PlaceOutside(new N.Vector3(box.End.X + 2.2f, pad.Y + 0.05f, box.GetCenter().Z));
                    _game.Survivor.Body.InParentVelocity = new N.Vector3(-300f, 0f, 0f);
                }
                if (v.Body.Asleep) slept = t;
                if (t % 300 == 299 && slept < 0) GD.Print($"    {(t + 1) / 60} s: it goes at {v.Body.InParentVelocity:F3} m/s, turns {v.Body.InParentAngularVelocity:F4} rad/s");
            }
            Zone.Physics.Impact -= Struck;
            _game.Survivor.Body.DamageSink = sink;
            foreach (int x in Gone(v, m => still = m)) yield return x;
            string how = $"{mass / 1000f:F0} t, {v.HullShapes.ShapeCount} shapes; {strikes} strikes, on the ground at {ground:F1} m/s, on {met_?.Label ?? "nothing else"} at {met:F1}, {harm:F1} harm; {v.Structure.Count} of {blocks} blocks left; held by {v.Body.Frame?.Label ?? "nobody"}, {v.Body.Support} {v.Body.StandsOn?.Label ?? "nothing"} (another's {held} times), asleep on tick {slept}, {still:F3} m gone in the second after, its lowest corner {v.DepthBelow():F2} m into the ground";
            // (Of one coming in at 300 m/s the wreck's own share of the blow may be small, and it may ride down on them and reach the ground at a walk, with no harm to take: that it was told whom
            // it struck is what is asked, and harm where it did come down hard. Let fall flat on something it lies there. Thrown along the ground it may rock on its keel for a minute and more, however it is told what it touches: printed.)
            bool lies = at is not ("a craft" or "a deck") || slept >= 0 && still < 0.05f && v.Body.Frame == under.Body && v.Body.Support == Support.On && v.Body.StandsOn == under.Body;
            float hit = met_ == null ? ground : light || comes ? MathF.Max(met, ground) : met;
            Check(hit > 8f && (harm > 0f || comes && ground < 8f) && (comes ? told == true : told != false) && lies, $"a {(hulk ? "big hulk" : "wrecked Frigate")} thrown at {at} knows what it struck and takes the harm of it, and let fall flat on something it comes to rest there and sleeps, held by that ({how}{(somebody ? $"; the sleeper would have taken {takes.All / _game.Survivor.Body.Integrity:P1} of their health in {takes.Each.Count} blows" : "")}; told whom it struck: {told?.ToString() ?? "nobody was"})");
            Away(v, there);
            if (under != null) Zone.Remove(under);
            Zone.Streamer.Interests = was;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
        }
    }
}
