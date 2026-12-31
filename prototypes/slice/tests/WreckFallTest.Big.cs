using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Building = GalHack.Structures.Building;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>What a ship shot down far off costs and does: a derelict's biggest piece, loose, let go high over ground nobody is near.</summary>
public partial class WreckFallTest
{
    /// <summary>
    /// The most the world's own tick may take while a big wreck falls, the first look at the land under it with it, ms: twice what it was measured to (29 Dec, 3.9 to 5.4: a square of the land read,
    /// its own collision built a chunk a tick, and at the end the engine's putting it down for good). Not those it strikes and comes apart in (<see cref="MostStrike"/>).
    /// </summary>
    const double MostTick = 10;

    /// <summary>The most one tick of its strike may take, ms, and of those it comes apart in after it (<see cref="Vessel.Part"/>): a frame at 60 a second (DESIGN.md, the frame budget). In one tick it was 108 to 140.</summary>
    const double MostStrike = 16.7;

    /// <summary>And the middle one of its ticks, ms: a slow walk of the hull shows in every one of them, and in the worst no more than that (measured 0.3 to 0.5; 62 with every corner looked at each tick).</summary>
    const double MostMiddle = 1;

    static string Asked(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    IEnumerable<int> Big()
    {
        var ticks = new WorldTick(this);
        const float Turned = 0.7f;
        Structure plan = Hulk();
        Vector3 pad = _play.FlatSpot(_game.Start, 300f, 2f, 0.3f, span: 30f, dry: 40f, taken: p => OnBuilt(plan, p, Turned));
        foreach (int x in Off(pad, 600f)) yield return x;
        Playthrough.Clearing(Zone, pad, HulkReach);
        // (A small piece first: the code of a fall has run before one is timed.)
        Vessel small = Loose(Plate(), pad + Vector3.Up * 20f, N.Quaternion.Identity);
        for (int t = 0; t < 60 * 20 && !Zone.Held.Contains(small.Body); t++) yield return 0;
        Zone.Remove(small);
        ticks.Clear();
        foreach (int x in _drive.Wait(120)) yield return x;
        string quiet = ticks.Told(MostTick);
        // STAGING: nobody has read this land yet.
        int squares = Zone.Planet.Source.ForgetColumns((x, z) => Math.Abs(x - Mathf.FloorToInt(Zone.Planet.Canonical(pad).X / 16f)) < 10 && Math.Abs(z - Mathf.FloorToInt(Zone.Planet.Canonical(pad).Z / 16f)) < 10);
        Vessel v = Loose(plan, pad + Vector3.Up * 150f, MathX.Yaw(Turned)); // (its decks level: something is set down on them after)
        int blocks = v.Structure.Count;
        ticks.Clear();
        var crash = new SortedSet<int>(); // (the tick of each blow, and those what it broke off goes in)
        int blows = 0;
        void Crash(ImpactInfo i) { if (i.Body == v.Body && i.Other == null && crash.Add(ticks.Count)) blows++; }
        Zone.Physics.Impact += Crash;
        for (int t = 0; t < 60 * 30 && !Zone.Held.Contains(v.Body); t++)
        {
            yield return 0;
            if (v.Parting) crash.Add(ticks.Count);
        }
        for (int t = 0; t < 10; t++)
        {
            yield return 0;
            if (v.Parting) crash.Add(ticks.Count);
        }
        Zone.Physics.Impact -= Crash;
        int broke = Zone.Vessels.Count(o => o != v && o.Structure.Name.StartsWith(v.Structure.Name + " wreck "));
        List<double> strike = ticks.Take(crash);
        string fell = $"{squares} squares of land forgotten first: {ticks.Told(MostTick)}";
        double worst = ticks.Worst, middle = ticks.Middle;
        bool held = Zone.Held.Contains(v.Body);
        float clear = -v.DepthBelow();
        GD.Print($"  (the world's own tick, nothing falling: {quiet}; while it fell: {fell})");
        Check(held && crash.Count > 0 && MathF.Abs(clear) < 0.1f && worst < MostTick && middle < MostMiddle, $"a wreck of {blocks} blocks falling 150 m with nobody near takes the world's own tick no more than {MostTick:F0} ms, and the middle one of them {MostMiddle:F0}, the first look at the land under it with it ({fell}; it lies {clear:F2} m over the ground, held {held})");

        Check(blows > 0 && broke > 0 && strike.All(ms => ms < MostStrike), $"and none it strikes or comes apart in takes more than a frame, {MostStrike} ms ({blows} blows; {string.Join(" ", strike.Select(ms => $"{ms:F1}"))} ms; {broke} pieces off it, {v.Structure.Count} blocks left)");

        // Small pieces come to rest on it as it lies held.
        var pieces = new List<Vessel>();
        Random rng = Rolls.Of("where small pieces come down on a held wreck");
        List<Vector3> corners = v.ShapeCorners().ToList();
        Vector3 lo = corners.Aggregate((a, b) => a.Min(b)), hi = corners.Aggregate((a, b) => a.Max(b));
        for (int i = 0; i < 4000 && pieces.Count < 3; i++)
        {
            var over = new Vector3(Mathf.Lerp(lo.X, hi.X, rng.NextSingle()), hi.Y + 1f, Mathf.Lerp(lo.Z, hi.Z, rng.NextSingle()));
            if (pieces.Any(p => p.Body.WorldPosition.ToGodot().DistanceTo(over with { Y = p.Body.WorldPosition.Y }) < 5f)) continue;
            if (LevelRoof.Under(Zone, over, 1.2f, 0.05f, Layers.Hull) is not { } on || on.Y < pad.Y + 2f) continue;
            pieces.Add(Loose(Plate(), on + new Vector3(-0.5f, 1f, -0.5f), N.Quaternion.Identity));
        }
        if (pieces.Count < 3) throw new InvalidOperationException($"SET-UP MISS: {pieces.Count} of 3 level places on the wreck to set a piece down on");
        int asleep = -1;
        for (int t = 0; t < 60 * 15 && asleep < 0; t++)
        {
            yield return 0;
            if (pieces.All(p => p.Body.Asleep)) asleep = t;
        }
        string lie = string.Join(", ", pieces.Select(p => $"{p.Body.WorldPosition.Y - pad.Y:F1} m up at {p.Body.WorldVelocity.Length():F2} m/s {(p.Body.Asleep ? "asleep" : "AWAKE")}"));
        if (pieces.Any(p => p.Body.WorldPosition.Y < pad.Y + 1.5f)) throw new InvalidOperationException($"SET-UP MISS: a piece rolled off the wreck ({lie})");
        Check(asleep >= 0, $"small pieces that come to rest on a wreck held where no ground is solid sleep there ({(asleep < 0 ? "never, in 15 s" : $"after {asleep / 60f:F1} s")}: {lie})");
        foreach (Vessel p in pieces) Zone.Remove(p);
        foreach (int x in FromOneEnd(v)) yield return x;
        Zone.Remove(v);
        yield return 0;

        // Over a cliff's edge: it strikes at the height and speed the land under its own corners gives it.
        ulong roll = Rolled();
        Structure liner = Hulk(roll);
        (Vector3 edge, float drop) = Edge(liner);
        foreach (int x in Off(edge, 300f)) yield return x;
        Playthrough.Clearing(Zone, edge, HulkReach);
        v = Loose(liner, edge + Vector3.Up * 120f, N.Quaternion.Identity);
        float up = 120f, falls = -v.DepthBelow(), struck = 0f;
        while (falls < 90f && up < 900f)
        {
            // A cliff that rises that high beside the edge: clear of the highest land under it. (Deep in a hill it reads no deeper than it looks, so it goes up till it is out.)
            Zone.Remove(v);
            yield return 0;
            up += 110f - falls;
            v = Loose(Hulk(roll), edge + Vector3.Up * up, N.Quaternion.Identity);
            falls = -v.DepthBelow();
        }
        if (falls < 90f) throw new InvalidOperationException($"SET-UP MISS: {up:F0} m over the cliff's edge the wreck is {falls:F0} m over the land");
        void Struck(ImpactInfo i) { if (i.Body == v.Body && i.Other == null && struck == 0f) struck = i.Speed; }
        Zone.Physics.Impact += Struck;
        for (int t = 0; t < 60 * 30 && !Zone.Held.Contains(v.Body); t++) yield return 0;
        Zone.Physics.Impact -= Struck;
        clear = -v.DepthBelow();
        float due = MathF.Sqrt(2f * Zone.Physics.Zone.Strength * falls);
        Check(Zone.Held.Contains(v.Body) && MathF.Abs(struck - due) < 0.05f * due && MathF.Abs(clear) < 0.1f,
            $"one let go over a cliff's edge ({drop:F0} m down in 10) strikes as its lowest corner meets the land, and lies there ({falls:F0} m fallen, struck at {struck:F1} m/s for {due:F1}; {clear:F2} m over the ground)");
        Zone.Remove(v);
        yield return 0;

        foreach (int x in OnARoof()) yield return x;
    }

    /// <summary>Somebody comes up to one end of a long wreck: the ground there turns solid before the ground under its other end does.</summary>
    IEnumerable<int> FromOneEnd(Vessel v)
    {
        Vector3[] corners = v.ShapeCorners().ToArray();
        Vector3 origin = v.Body.WorldPosition.ToGodot(), mid = v.Body.WorldCenterOfMass.ToGodot();
        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
        Vector3 one = corners.MaxBy(c => Flat(c, mid)), other = corners.MaxBy(c => Flat(c, one));
        if (Flat(other, origin) < Flat(one, origin)) (one, other) = (other, one); // (the end it is kept by)
        float into = 0f;
        Vector3 off = ((one - mid) with { Y = 0f }).Normalized() * 4f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(one.X + off.X, one.Z + off.Z) + Vector3.Up * 0.3f).ToNumerics());
        int free = -1, live = Zone.Streamer.LiveColumnCount, most = 0, looked = 0;
        var work = new List<(int Tick, double Ms, double Whole)>(); // (each tick's: the ground's own work, and the most any whole physics tick took in the second before)
        double sum = Zone.Streamer.SolidsTotalMs;
        for (int t = 0, solid = 0; t < 1800 && solid < 900; t++)
        {
            yield return 0;
            work.Add((looked++, Zone.Streamer.SolidsTotalMs - sum, Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000));
            sum = Zone.Streamer.SolidsTotalMs;
            most = Math.Max(most, Zone.Streamer.LiveColumnCount);
            if (Zone.Streamer.CollidesAt(one)) solid++;
            if (free < 0 && solid > 0 && !Zone.Held.Contains(v.Body)) free = solid;
            if (t % 5 == 0) into = MathF.Max(into, Into(v));
        }
        string Told(IEnumerable<(int Tick, double Ms, double Whole)> of) => string.Join(", ", of.OrderByDescending(w => w.Ms).Take(6).Select(w => $"{w.Ms:F1} on {w.Tick}"));
        GD.Print($"  (columns of ground under {v.Structure.Count} blocks: {live} live as they came, {most} at the most; the ground's own work, ms: {Told(work)}; a whole physics tick {work.Max(w => w.Whole):F1} at the most)");
        foreach (int x in Pictured(v, one, "from-one-end", (one + other) * 0.5f, ((one - other) with { Y = 0f }).Normalized().Cross(Vector3.Up) * 105f + Vector3.Up * 30f)) yield return x;
        if (!Zone.Streamer.CollidesAt(one)) throw new InvalidOperationException("SET-UP MISS: the ground isn't solid under the end somebody is at");
        Check(free is >= 0 and < 300 && into < 0.3f, $"a wreck {Flat(one, other):F0} m long is let go soon after somebody comes up to one end of it, and never goes through the land with the other ({(free < 0 ? "held still" : $"let go after {free / 60f:F1} s")}; {into:F2} m into the land at the deepest)");
    }

    /// <summary>How deep the deepest corner of a loose thing is in the land, m.</summary>
    float Into(Vessel v) => v.ShapeCorners().Max(c => Zone.Grounds.Top(c.X, c.Z, c.Y + 0.05f) - c.Y);

    /// <summary>
    /// A beam 100 m long on a foot at each end, longer than the ground somebody keeps solid round them, held with nobody near: they come up to one end of it and blow the ground from under that foot.
    /// </summary>
    IEnumerable<int> DugAtOneEnd()
    {
        Vector3 pad = _play.FlatSpot(_game.Start, 450f, 2f, 0.6f, span: 52f, dry: 52f, taken: p => OnBuilt(p, 0f, new Vector3(-50.5f, 0f, -1.5f), new Vector3(50.5f, 0f, 1.5f))); // (a cratered world has none that rises less than 2 m)
        foreach (int x in Off(pad, 160f)) yield return x;
        Playthrough.Clearing(Zone, pad, 65f);
        var s = new Structure(Zone.Data.Catalogue) { Name = "Long Beam" };
        for (int x = 0; x < 100; x++) for (int z = -1; z <= 1; z++) for (int y = x is < 6 or > 93 ? 0 : 3; y < 5; y++) s.Set(new Int3(x, y, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
        float cell = s.Grid.CellSize;
        Vessel v = Loose(s, pad + new Vector3(-50f * cell, 6f, 0f), N.Quaternion.Identity);
        for (int t = 0; t < 60 * 20 && !Zone.Held.Contains(v.Body); t++) yield return 0;
        if (!Zone.Held.Contains(v.Body)) throw new InvalidOperationException("SET-UP MISS: the beam is never held");
        Vector3 Foot() => v.Body.WorldPoint(new N.Vector3(2.5f, 0f, 0f) * cell).ToGodot();
        float Under(float round) => v.ShapeCorners().Where(c => new Vector2(c.X - Foot().X, c.Z - Foot().Z).Length() < round * cell).Min(c => c.Y - Zone.Grounds.Face(c.X, c.Z, c.Y + 0.05f)); // (over the faces it lies on: in a fresh crater they stood 0.16 m over the top the ground's data gives)
        // Whether it lies on the ground there is the engine's to say, asked with its own boxes as far along it, 2 cm bigger all round: over the crest of a crater it lies on its side, with every corner clear of
        // the ground by 0.16 m (crystal 8469092958857872994). What the engine tells it touches won't do: that is four points, the deepest, and all four may be at its other end.
        bool Lies(float along, float by = 0.02f)
        {
            Transform3D own = GodotMath.WorldTransformOf(v.Body);
            foreach (var b in StructureBridge.Colliders(v.Structure).SelectMany(c => c.Boxes))
            {
                Vector3 low = b.Center.ToGodot() - b.Size.ToGodot() * 0.5f, high = low + b.Size.ToGodot();
                high.X = MathF.Min(high.X, along * cell);
                if (high.X > low.X && Zone.Query.Overlaps(new BoxShape3D { Size = high - low + 2f * by * Vector3.One }, own * new Transform3D(Basis.Identity, (low + high) * 0.5f), Mask.Ground, 16)
                        .Any(o => o["collider"].AsGodotObject() is Node n && n.GetParent() == Zone.Streamer)) return true;
            }
            return false;
        }
        // (How far the ground is from it there, m, to the centimetre: how much bigger its boxes must be to meet it.)
        float Clear(float along) => Enumerable.Range(0, 1000).Select(k => k * 0.01f).Where(by => Lies(along, by)).DefaultIfEmpty(float.PositiveInfinity).First();
        Vector3 at = Foot();
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X - 9f, at.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        float into = 0f;
        for (int t = 0; t < 900 && !(t > 60 && v.Body.Asleep && !Zone.Held.Contains(v.Body)); t++) { yield return 0; into = MathF.Max(into, Into(v)); }
        string came = $"{(Zone.Held.Contains(v.Body) ? "held still" : "let go")}, {(v.Body.Asleep ? "asleep" : "AWAKE")}, {into:F2} m into the land at the deepest";
        at = Foot();
        // STAGING: what they dig, at once. (Where each goes off is read before the first does: the next would go off at the bottom of the hole the last one made, deep enough to leave the crust the foot stands on.)
        var charges = Enumerable.Range(-1, 3).Select(k => new N.Vector3(at.X + 3f * k, Zone.Grounds.Top(at.X + 3f * k, at.Z), at.Z)).ToList();
        foreach (N.Vector3 charge in charges) Zone.Edits.Blast(charge, 3.5f);
        float End() => v.Body.WorldPoint(new N.Vector3(2.5f, 2f, 0f) * cell).Y; // (its middle there: the beam, 3 blocks wide and 5 high, may turn over as it goes)
        float air = Under(5f), stood = End();
        if (air < 1f) throw new InvalidOperationException($"SET-UP MISS: only {air:F2} m of air under the foot blown out");
        int down = -1;
        for (int t = 0; t < 600; t++)
        {
            yield return 0;
            into = MathF.Max(into, Into(v));
            // (Any of that half of it: on uneven land its middle may come to lie before its foot does.)
            if (down < 0 && stood - End() > 0.5f && Lies(45f)) down = t;
        }
        foreach (int x in Pictured(v, at, "dug-at-one-end", v.Body.WorldCenterOfMass.ToGodot(), new Vector3(0f, 22f, 75f))) yield return x;
        Check(down is >= 0 and < 240 && into < 0.3f, $"the ground blown from under one end of a wreck 100 m long by somebody there, that end comes down onto what is left and the other never goes through the land ({came}; {air:F1} m of air under it; {(down < 0 ? $"NOT DOWN in 10 s: the ground {Clear(45f):F2} m from that half of it, its lowest corner {Under(45f):F2} m over it, that end of it {stood - End():F1} m down" : $"down after {down / 60f:F1} s, the ground {Clear(45f):F2} m from it there, its lowest corner {Under(45f):F2} m over it")}, {into:F2} m into the land at the deepest, {(v.Body.Asleep ? "asleep" : "awake")})");
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>Two blocks by two.</summary>
    Structure Plate()
    {
        var s = new Structure(Zone.Data.Catalogue) { Name = "Plate" };
        for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, Zone.Data.Catalogue.Type("iron-plated")));
        return s;
    }

    /// <summary>A small piece of a hull comes down on a place's roof with nobody near: it meets the roof, at the speed of a fall that far, not the ground under it.</summary>
    IEnumerable<int> OnARoof()
    {
        string under = null;
        Vector3 at = default;
        foreach (int x in LevelRoof.Find(_game, over => LevelRoof.Under(Zone, over, 3.5f, 0.05f, Layers.World)?.Y, p => Off(p, 120f), (_, top, called) => (under, at) = (called, top))) yield return x;
        var piece = new Structure(Zone.Data.Catalogue) { Name = "Hull Piece" };
        for (int x = 0; x < 4; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 4; z++) piece.Set(new Int3(x, y, z), Building.Make(piece, Zone.Data.Catalogue.Type("iron-plated")));
        Vessel v = Loose(piece, at + new Vector3(-1.5f, High, -1.5f) * new Vector3(piece.Grid.CellSize, 1f, piece.Grid.CellSize), N.Quaternion.Identity);
        float falls = v.ShapeCorners().Min(c => c.Y) - at.Y, struck = 0f, high = 0f, slant = 0f;
        int tick = 0, first = -1;
        // (The engine may take over a tick to stop it: each says what the blow has come to by then, and a sixth of a second later it is another.)
        void Struck(ImpactInfo i)
        {
            if (i.Body != v.Body || first >= 0 && tick - first > 10) return;
            if (first < 0) (first, high) = (tick, i.Point.Y - at.Y); // (where the two met: its own corners are read somewhere in the half metre it falls in that tick)
            if (i.Speed > struck) (struck, slant) = (i.Speed, Mathf.RadToDeg(MathF.Acos(Math.Clamp(i.Normal.Y, -1f, 1f))));
        }
        Zone.Physics.Impact += Struck;
        int rest = -1;
        for (int t = 0, slow = 0; t < 60 * 25 && rest < 0; t++)
        {
            yield return 0;
            tick++;
            slow = v.Body.InParentVelocity.Length() < 0.1f ? slow + 1 : 0;
            if (slow > 60) rest = t;
        }
        Zone.Physics.Impact -= Struck;
        foreach (int x in Pictured(v, at, "roof")) yield return x;
        float lies = v.ShapeCorners().Min(c => c.Y) - at.Y, land = -v.DepthBelow(), due = MathF.Sqrt(2f * Zone.Physics.Zone.Strength * falls);
        GD.Print($"  (on {under}, {at.Y - Zone.Grounds.Face(at.X, at.Z):F1} m over the ground: struck at {struck:F1} m/s for {due:F1}, {high:F2} m over the roof; still after {rest / 60f:F1} s, its lowest corner {lies:F2} m over the roof and {land:F2} over the land, {(v.Body.Asleep ? "asleep" : "AWAKE")}, held {Zone.Held.Contains(v.Body)})");
        Check(MathF.Abs(struck - due) < 0.1f * due && MathF.Abs(high) < 0.6f,
            $"one dropped on a place's roof with nobody near strikes the roof, as fast as a fall that far makes it, and not the ground under it ({under}: struck at {struck:F1} m/s for {due:F1}, on a face {slant:F0} degrees off level, {high:F2} m over the roof, which is {at.Y - Zone.Grounds.Face(at.X, at.Z):F1} m up)");
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>The sleeper stood so far from a spot or further (an island may have sea for kilometres round it), on dry ground, and no ground solid at the spot.</summary>
    IEnumerable<int> Off(Vector3 at, float off)
    {
        Vector3? stand = null;
        // (rings 100 m apart, a spot every 100 m round each, out to half the world across: past that the world has come round again)
        float most = (float)Math.Min(Zone.Planet.Width, Zone.Planet.Height) * 0.5f;
        for (float r = off; r < most && stand == null; r += 100f)
        {
            int round = Mathf.CeilToInt(MathF.Tau * r / 100f);
            for (int k = 0; k < round && stand == null; k++)
            {
                Vector3 p = at + Vector3.Back.Rotated(Vector3.Up, k * MathF.Tau / round) * r;
                p = Zone.Grounds.NaturalAt(p.X, p.Z);
                if (Zone.Water?.LiquidAt(p.X, p.Z, out _) != true) stand = p;
            }
        }
        if (stand is not { } from) throw new InvalidOperationException($"SET-UP MISS: no dry ground from {off:F0} m to {most:F0} m from {at}");
        _game.Survivor.PlaceOutside((from + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 60 * 30 && Zone.Streamer.CollidesAt(at); t++) yield return 0;
        if (Zone.Streamer.CollidesAt(at)) throw new InvalidOperationException($"SET-UP MISS: the ground collides at {at} with the sleeper {off:F0} m off");
        if (Zone.Weather.Sim is { IsStill: false } sky) sky.Snap(Weather.Model.WeatherKind.Clear); // no lightning
    }

    /// <summary>The steepest edge of two thousand spots round the start: dry, and how far it falls in ten metres.</summary>
    (Vector3 At, float Drop) Edge(Structure liner)
    {
        Random rng = Rolls.Of("a cliff's edge for a wreck to come down on");
        (Vector3 At, float Drop) best = default;
        for (int i = 0; i < 2000; i++)
        {
            float a = rng.NextSingle() * MathF.Tau, d = Mathf.Lerp(300f, 1500f, rng.NextSingle());
            Vector3 at = Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * d, _game.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water?.LiquidAt(at.X, at.Z, out _) == true) continue;
            for (int k = 0; k < 8; k++)
            {
                (float s, float c) = MathF.SinCos(k * MathF.Tau / 16f);
                float drop = MathF.Abs(Zone.Grounds.Natural(at.X + c * 5f, at.Z + s * 5f) - Zone.Grounds.Natural(at.X - c * 5f, at.Z - s * 5f));
                if (drop > best.Drop && !OnBuilt(liner, at, 0f)) best = (at, drop);
            }
        }
        return best;
    }

    /// <summary>How far a hulk may reach from its origin, which is at one end of it, m.</summary>
    const float HulkReach = 170f;

    /// <summary>A derelict liner's biggest piece, 35,000 to 50,000 blocks.</summary>
    Structure Hulk() => Hulk(Rolled());

    /// <summary>The roll of the next hulk: the same one twice is the same hulk.</summary>
    static ulong Rolled() => (ulong)Rolls.Of(nameof(Hulk)).NextInt64();

    Structure Hulk(ulong seed)
    {
        var lib = WorldChoice.Library;
        var part = lib.Sites.Values.First(q => q.Parts.Count > 0 && q.Parts[0].Arg("what") == "capital");
        var plan = CapitalHull.Plan(lib.Kits[part.Style], WorldProfile.Parse(part.Parts[0].Arg("tech", "mid")), new CapitalHull.Spec("liner", "small", "long"), seed);
        return Hulks.Build(plan, Zone.Data.Catalogue, PoiState.Abandoned, seed, Zone.Decor).MaxBy(r => r.Structure.Count).Structure;
    }

    /// <summary>
    /// Whether anything is built, or will be, under any part of that set down there: a place, a ruin, a pole or a road's works, by the world's plan. What lies held with nobody near knows the land alone,
    /// and what is built once somebody comes turns solid inside it: a fault of its own (T4.8, "A place turns solid inside a wreck that came to rest on it while nobody was near"; red on rainforest
    /// 9175012596607552175 at (8848, 4535), the same on main), and no part of what this scene judges.
    /// </summary>
    bool OnBuilt(Structure s, Vector3 at, float yaw)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        return OnBuilt(at, yaw, new Vector3(min.X - 0.5f, 0f, min.Z - 0.5f) * cell, new Vector3(max.X + 0.5f, 0f, max.Z + 0.5f) * cell);
    }

    /// <summary>The same for what reaches so far each way from there, m, before it is turned.</summary>
    bool OnBuilt(Vector3 at, float yaw, Vector3 min, Vector3 max)
    {
        const float Step = 6f; // (asked at points this far apart, m, and as far round each: no part of it is left out, and it may slide a little)
        var turned = new Basis(Vector3.Up, yaw);
        int along = Mathf.CeilToInt((max.X - min.X) / Step), across = Mathf.CeilToInt((max.Z - min.Z) / Step);
        for (int i = 0; i <= along; i++)
            for (int k = 0; k <= across; k++)
            {
                Vector3 p = at + turned * new Vector3(Mathf.Lerp(min.X, max.X, i / (float)along), 0f, Mathf.Lerp(min.Z, max.Z, k / (float)across));
                if (Playthrough.WorksPlanned(Zone, p, 0f) || Zone.Planet.Pois.Any(q => Zone.Places.DistanceTo(q, p) <= Step)) return true;
            }
        return false;
    }

    static readonly MethodInfo _spawnLoose = typeof(Vessel).GetMethod("SpawnLoose", BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>A loose piece, let go at rest there: as one kept is put back.</summary>
    Vessel Loose(Structure s, Vector3 at, N.Quaternion turned) => (Vessel)_spawnLoose.Invoke(null, new object[] { Zone, s, at.ToNumerics(), turned, 0UL });

    /// <summary>--shots=folder: it and what it lies on, from over it, at noon.</summary>
    IEnumerable<int> Pictured(Vessel v, Vector3 at, string name, Vector3? middle = null, Vector3? off = null)
    {
        if (Asked("shots") is not { } dir || DisplayServer.GetName() == "headless") yield break;
        System.IO.Directory.CreateDirectory(dir);
        foreach (int x in Harness.Noon(Zone, at)) yield return x;
        Vector3 look = middle ?? v.Body.WorldPosition.ToGodot(), from = look + (off ?? new Vector3(15f, 11f, 15f));
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - from, Vector3.Up), from);
        for (int i = 0; i < 90; i++) yield return 0;
        Image shot = GetViewport().GetTexture().GetImage();
        shot.Resize(800, 450);
        GD.Print(shot.SavePng($"{dir}/{name}.png") == Error.Ok ? $"  saved {dir}/{name}.png" : $"  could not save {dir}/{name}.png");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
