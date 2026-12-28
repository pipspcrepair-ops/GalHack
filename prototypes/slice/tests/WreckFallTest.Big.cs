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
    /// The most the world's own tick may take while a big wreck falls, the first look at the land under it with it, ms. (Not the tick it strikes in: what a crash breaks off a hull that big takes a
    /// tenth of a second, on ground that collides too.)
    /// </summary>
    const double MostTick = 5;

    static string Asked(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    IEnumerable<int> Big()
    {
        var ticks = new WorldTick(this);
        Vector3 pad = _play.FlatSpot(_game.Start, 300f, 2f, 0.3f, span: 30f, dry: 40f);
        foreach (int x in Off(pad, 600f)) yield return x;
        GD.Print($"  (set-up: {Playthrough.Clearing(Zone, pad, 70f)} trees and boulders felled round {pad})");
        Structure plan = Hulk();
        // (A small piece first: the code of a fall has run before one is timed.)
        Vessel small = Loose(Plate(), pad + Vector3.Up * 20f, N.Quaternion.Identity);
        for (int t = 0; t < 60 * 20 && !Zone.Held.Contains(small.Body); t++) yield return 0;
        Zone.Remove(small);
        ticks.Clear();
        foreach (int x in _drive.Wait(120)) yield return x;
        string quiet = ticks.Told(MostTick);
        // STAGING: nobody has read this land yet.
        int squares = Zone.Planet.Source.ForgetColumns((x, z) => Math.Abs(x - Mathf.FloorToInt(Zone.Planet.Canonical(pad).X / 16f)) < 10 && Math.Abs(z - Mathf.FloorToInt(Zone.Planet.Canonical(pad).Z / 16f)) < 10);
        Vessel v = Loose(plan, pad + Vector3.Up * 150f, MathX.Yaw(0.7f)); // (its decks level: something is set down on them after)
        int blocks = v.Structure.Count;
        ticks.Clear();
        var crash = new HashSet<int>();
        void Crash(ImpactInfo i) { if (i.Body == v.Body && i.Other == null) crash.Add(ticks.Count); }
        Zone.Physics.Impact += Crash;
        for (int t = 0; t < 60 * 30 && !Zone.Held.Contains(v.Body); t++) yield return 0;
        yield return 0;
        Zone.Physics.Impact -= Crash;
        double crashed = ticks.Take(crash);
        string fell = $"{squares} squares of land forgotten first: {ticks.Told(MostTick)}; the crash itself {crashed:F1}";
        double worst = ticks.Worst;
        bool held = Zone.Held.Contains(v.Body);
        float clear = -v.DepthBelow();
        GD.Print($"  (the world's own tick, nothing falling: {quiet}; while it fell: {fell})");
        Check(held && crash.Count > 0 && MathF.Abs(clear) < 0.1f && worst < MostTick, $"a wreck of {blocks} blocks falling 150 m with nobody near takes the world's own tick no more than {MostTick:F0} ms, the first look at the land under it with it ({fell}; it lies {clear:F2} m over the ground, held {held})");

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
        (Vector3 edge, float drop) = Edge();
        foreach (int x in Off(edge, 300f)) yield return x;
        Playthrough.Clearing(Zone, edge, 70f);
        v = Loose(Hulk(), edge + Vector3.Up * 120f, N.Quaternion.Identity);
        float falls = -v.DepthBelow(), struck = 0f;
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

    /// <summary>Somebody comes up to one end of a long wreck: the ground there turns solid, and under its other end it doesn't.</summary>
    IEnumerable<int> FromOneEnd(Vessel v)
    {
        Vector3[] corners = v.ShapeCorners().ToArray();
        Vector3 origin = v.Body.WorldPosition.ToGodot(), mid = v.Body.WorldCenterOfMass.ToGodot();
        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
        Vector3 one = corners.MaxBy(c => Flat(c, mid)), other = corners.MaxBy(c => Flat(c, one));
        if (Flat(other, origin) < Flat(one, origin)) (one, other) = (other, one); // (the end it is kept by)
        N.Vector3[] ends = { v.Body.FromWorld(one.ToNumerics()), v.Body.FromWorld(other.ToNumerics()) }, lay = { one.ToNumerics(), other.ToNumerics() };
        float harm = v.Body.Damage, went = 0f;
        Vector3 off = ((one - mid) with { Y = 0f }).Normalized() * 4f;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(one.X + off.X, one.Z + off.Z) + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0, solid = 0; t < 1800 && solid < 600; t++)
        {
            yield return 0;
            if (Zone.Streamer.CollidesAt(one)) solid++;
            for (int i = 0; i < 2; i++) went = MathF.Max(went, N.Vector3.Distance(v.Body.WorldPoint(ends[i]), lay[i]));
        }
        foreach (int x in Pictured(v, one, "from-one-end", (one + other) * 0.5f, ((one - other) with { Y = 0f }).Normalized().Cross(Vector3.Up) * 105f + Vector3.Up * 30f)) yield return x;
        if (!Zone.Streamer.CollidesAt(one) || Zone.Streamer.CollidesAt(other)) throw new InvalidOperationException($"SET-UP MISS: the ground is {(Zone.Streamer.CollidesAt(one) ? "" : "not ")}solid under the end somebody is at, {(Zone.Streamer.CollidesAt(other) ? "" : "not ")}under the other");
        Check(went < 0.1f && v.Body.Damage - harm < 1f, $"a wreck {Flat(one, other):F0} m long lies as it lay when somebody has come up to one end of it, the ground under the other not solid yet (an end went {went:F2} m at the most, {v.Body.Damage - harm:F1} hull points more)");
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
        float falls = v.ShapeCorners().Min(c => c.Y) - at.Y, struck = 0f, high = 0f;
        void Struck(ImpactInfo i)
        {
            if (i.Body != v.Body || struck > 0f) return;
            (struck, high) = (i.Speed, v.ShapeCorners().Min(c => c.Y) - at.Y);
        }
        Zone.Physics.Impact += Struck;
        int rest = -1;
        for (int t = 0, slow = 0; t < 60 * 25 && rest < 0; t++)
        {
            yield return 0;
            slow = v.Body.InParentVelocity.Length() < 0.1f ? slow + 1 : 0;
            if (slow > 60) rest = t;
        }
        Zone.Physics.Impact -= Struck;
        foreach (int x in Pictured(v, at, "roof")) yield return x;
        float lies = v.ShapeCorners().Min(c => c.Y) - at.Y, land = -v.DepthBelow(), due = MathF.Sqrt(2f * Zone.Physics.Zone.Strength * falls);
        GD.Print($"  (on {under}, {at.Y - Zone.Grounds.Face(at.X, at.Z):F1} m over the ground: struck at {struck:F1} m/s for {due:F1}, {high:F2} m over the roof; still after {rest / 60f:F1} s, its lowest corner {lies:F2} m over the roof and {land:F2} over the land, {(v.Body.Asleep ? "asleep" : "AWAKE")}, held {Zone.Held.Contains(v.Body)})");
        Check(MathF.Abs(struck - due) < 0.1f * due && MathF.Abs(high) < 0.6f,
            $"one dropped on a place's roof with nobody near strikes the roof, as fast as a fall that far makes it, and not the ground under it ({under}: struck at {struck:F1} m/s for {due:F1}, {high:F2} m over the roof, which is {at.Y - Zone.Grounds.Face(at.X, at.Z):F1} m up)");
        Zone.Remove(v);
        yield return 0;
    }

    /// <summary>The sleeper stood so far from a spot, on dry ground, and no ground solid at the spot.</summary>
    IEnumerable<int> Off(Vector3 at, float off)
    {
        Vector3? stand = null;
        for (int k = 0; k < 24 && stand == null; k++)
        {
            Vector3 p = at + Vector3.Back.Rotated(Vector3.Up, k * MathF.Tau / 24f) * off;
            p = Zone.Grounds.NaturalAt(p.X, p.Z);
            if (Zone.Water?.LiquidAt(p.X, p.Z, out _) != true) stand = p;
        }
        if (stand is not { } from) throw new InvalidOperationException($"SET-UP MISS: no dry ground {off:F0} m from {at}");
        _game.Survivor.PlaceOutside((from + Vector3.Up * 0.3f).ToNumerics());
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        for (int t = 0; t < 60 * 30 && Zone.Streamer.CollidesAt(at); t++) yield return 0;
        if (Zone.Streamer.CollidesAt(at)) throw new InvalidOperationException($"SET-UP MISS: the ground collides at {at} with the sleeper {off:F0} m off");
        if (Zone.Weather.Sim is { IsStill: false } sky) sky.Snap(Weather.Model.WeatherKind.Clear); // no lightning
    }

    /// <summary>The steepest edge of two thousand spots round the start: dry, and how far it falls in ten metres.</summary>
    (Vector3 At, float Drop) Edge()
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
                if (drop > best.Drop) best = (at, drop);
            }
        }
        return best;
    }

    /// <summary>A derelict liner's biggest piece, 35,000 to 50,000 blocks.</summary>
    Structure Hulk()
    {
        ulong seed = (ulong)Rolls.Of(nameof(Hulk)).NextInt64();
        var lib = WorldChoice.Library;
        var part = lib.Sites.Values.First(q => q.Parts.Count > 0 && q.Parts[0].Arg("what") == "capital");
        var plan = CapitalHull.Plan(lib.Kits[part.Style], WorldProfile.Parse(part.Parts[0].Arg("tech", "mid")), new CapitalHull.Spec("liner", "small", "long"), seed);
        return Hulks.Build(plan, Zone.Data.Catalogue, PoiState.Abandoned, seed, Zone.Decor).MaxBy(r => r.Structure.Count).Structure;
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
