using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Player;
using Slice.Places;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// A craft a deck holds is in the deck's own space, and reaches out over the deck's edge into the world: whatever stands out there it meets as one standing in the world does. Its nose turned
/// at rock, at a place's wall and at another structure stops at their faces; trees it was set down among break; one it flies into falls the way it went, and the blocks that struck it take the
/// harm; the ground past the edge is kept solid under the whole of it; and lying half on the deck and half on the ground it comes to rest and stays there.
///
/// <c>--part=turn,trees,wood,strike,ground,lie,buried,decks</c>: only those. <c>--before</c>: on a build whose decks hold no craft (to read what it did), nothing is asked to be held.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/EdgeTest.tscn [-Extra '--seed=N','--type=K','--part=turn'] [-Window]
/// </summary>
public partial class EdgeTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    Game.Game _game;
    SurfaceZone Zone => _game.Zone;
    static bool Before => OS.GetCmdlineUserArgs().Contains("--before");

    /// <summary>The place whose wall a nose is turned at.</summary>
    const string Walls = "vharn_outpost";

    /// <summary>How far a nose may be in what it is turned at, m: resting contact, and the margin a hull is swept with.</summary>
    const float Touch = 0.05f;

    /// <summary>How high over a deck a craft is hung to turn, m: the deck holds it to 1.4.</summary>
    const float Hung = 0.7f;

    protected override IEnumerable<int> Scenario()
    {
        World = World with { Places = new[] { new PlaceWant(Walls) } };
        foreach (int x in Up()) yield return x;
        string[] parts = (Arg("part") ?? "turn,trees,strike,ground,lie,buried,among,back,spun,heap,decks").Split(',');
        if (parts.Contains("turn")) foreach (int x in Turns()) yield return x;
        if (parts.Contains("ground")) foreach (int x in Ground()) yield return x;
        if (parts.Contains("lie")) foreach (int x in Lies()) yield return x;
        if (parts.Contains("buried")) foreach (int x in OverBuried()) yield return x;
        if (parts.Contains("among")) foreach (int x in Among()) yield return x;
        if (parts.Contains("back")) foreach (int x in PutBack()) yield return x;
        if (parts.Contains("spun")) foreach (int x in Spun()) yield return x;
        if (parts.Contains("heap")) foreach (int x in Heap()) yield return x;
        if (parts.Contains("decks")) foreach (int x in Decks()) yield return x;
        if (parts.Contains("decks") || parts.Contains("pads")) foreach (int x in Pads()) yield return x;
        if (parts.Intersect(new[] { "trees", "wood", "strike" }).Any()) foreach (int x in Wooded()) yield return x;
        if (parts.Contains("trees")) foreach (int x in AmongTrees()) yield return x;
        if (parts.Contains("trees") || parts.Contains("wood")) foreach (int x in OffInAWood()) yield return x;
        if (parts.Contains("strike")) foreach (int x in Strikes()) yield return x;
    }

    /// <summary>The game on <see cref="FocusScene.World"/>, calm, at noon.</summary>
    IEnumerable<int> Up()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the craft, never the sleeper's body");
        _game.Mode = GalHack.Items.GameMode.Creative;
        foreach (int x in Harness.Noon(Zone)) yield return x;
    }

    /// <summary>The trees of this world tall and slim enough to stand up through a craft on a deck and to break, those nearest two tonnes first.</summary>
    List<Grove.Kind> Tall() => Grove.Kinds(_game).Where(k => k.Height >= 7f && k.Radius < 0.8f).OrderBy(k => MathF.Abs(k.Tonnes - 2f)).ToList();

    /// <summary>A world such trees grow on: the run's own, or the first of one of each other kind that has any.</summary>
    IEnumerable<int> Wooded()
    {
        foreach (WorldChoice other in World.EveryKind().Take(WorldChoice.Kinds.Count))
        {
            if (Tall().Count > 0) yield break;
            GD.Print($"  (set-up: no such tree grows on {World}; a world of another kind, {other})");
            _game.QueueFree();
            for (int i = 0; i < 5; i++) yield return 0;
            World = other;
            foreach (int x in Up()) yield return x;
        }
    }

    // ---- Staging --------------------------------------------------------------------------------

    /// <summary>A base's deck, square, its top at a height over a point, turned so its own axes are nothing like the world's.</summary>
    Vessel Deck(Vector3 at, float top, int half, int deep, float heading)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var plan = new Structure(cat) { Name = "Landing deck", Mode = CoreMode.Base };
        for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++)
                for (int y = -deep; y <= 0; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(0, -deep - 1, 0), Building.Make(plan, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        plan.DirtyChunks.Clear();
        return Vessel.SpawnBase(Zone, plan, (at with { Y = top - 0.5f }).ToNumerics(), heading);
    }

    /// <summary>The Shuttle without its legs, so a deck holds it as high as it holds anything hopping off it, and a beam low out of its nose.</summary>
    Structure Shuttle(int nose)
    {
        Structure s = TestRows.Ours(Blueprint.Load(System.IO.File.ReadAllText(GameData.Own("data/blueprints/shuttle.gbp")), Zone.Data.Catalogue, out _));
        Bare(s);
        return TestRows.Boomed(s, false, true, (new Int3(0, 0, -1), nose));
    }

    static void Bare(Structure s)
    {
        foreach (Int3 leg in s.Blocks().Where(b => s.TypeOf(b.block).Function == "gear").Select(b => b.pos).ToList()) s.Clear(leg);
    }

    static float Feet(Vessel v) => MathF.Max(v.Body.Shape.FeetBelowOrigin, v.Spec.LandingGear.Select(l => l.Length - l.Position.Y).DefaultIfEmpty(0f).Max());

    static float HeadingOf(Vector3 way) => MathF.Atan2(-way.X, -way.Z);

    /// <summary>A craft stood on a deck, its nose along a way, its bank full, a sleeper at its controls.</summary>
    IEnumerable<int> OnDeck(Structure plan, Vector3 at, float top, Vector3 way, Action<Vessel> stood, bool seated = true)
    {
        Vessel v = Vessel.Spawn(Zone, plan, (at + Vector3.Up * 80f).ToNumerics(), HeadingOf(way), landed: true);
        v.Storage.Add(v.Power.Rules.Fuels[^1].Id, 200);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        foreach (int x in Play.Drive.Wait(5)) yield return x;
        v.Controller.PlaceLanded(v.Body, (at with { Y = top + Feet(v) + 0.02f }).ToNumerics(), HeadingOf(way));
        v.Binding.Teleport();
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        if (seated && !_game.Survivor.Sit(v)) throw new InvalidOperationException($"SET-UP MISS: no sitting in the {v.Name}");
        foreach (int x in Play.Drive.Wait(60)) yield return x; // (what waits outside for it is made some shapes a tick)
        stood(v);
    }

    /// <summary>Hung over its deck, as high as that holds one hopping off it (its hull's foot 1.4 m up) and no higher than <see cref="Hung"/> off its feet. Whether the deck held it as it stood.</summary>
    bool Hang(Vessel v)
    {
        bool stood = v.Body.Frame != null;
        float legs = Feet(v) - v.Body.Shape.FeetBelowOrigin, up = MathF.Min(Hung, 1.2f - legs);
        GD.Print($"  (staging: the {v.Name}, {v.Body.Mass / 1000f:F0} t, stood on the deck, held {stood}, is hung {up:F2} m up; its hull's foot is {legs:F2} m over its legs')");
        v.Body.InParentPosition += N.Vector3.UnitY * up;
        v.Controller.Wake(v.Body);
        v.Binding.Teleport();
        return stood;
    }

    void Gone(Vessel v)
    {
        _game.Controls.ReleaseAll();
        _game.Survivor.StandUp();
        _game.Survivor.PlaceOutside(v.Body.WorldPosition + N.Vector3.UnitY * 8f);
        Zone.Remove(v);
    }

    /// <summary>The corners of the outer cells of its nose, in its own axes.</summary>
    static List<N.Vector3> Nose(Structure s)
    {
        int tip = s.Bounds().min.Z;
        var at = new List<N.Vector3>();
        foreach (var (p, _) in s.Blocks().Where(b => b.pos.Z <= tip + 2))
            for (int k = 0; k < 8; k++)
                at.Add(StructureBridge.CellCenter(s, p) + new N.Vector3((k & 1) - 0.5f, (k >> 1 & 1) - 0.5f, (k >> 2) - 0.5f) * s.Grid.CellSize);
        return at;
    }

    // ---- A nose turned at something ---------------------------------------------------------------

    /// <summary>The deck's half side, and how far from its middle the nose's tip goes round and the thing it is turned at stands, m.</summary>
    const int Half = 7;
    const int Reach = 18;
    const float Off = 15.5f;

    IEnumerable<int> Turns()
    {
        var found = new List<string>();
        var bad = new List<string>();
        float nose = 0f; // how high its nose is over its feet, m
        {
            Structure s = Shuttle(Reach);
            int tip = s.Bounds().min.Z;
            nose = (s.Blocks().First(b => b.pos.Z == tip).pos.Y - s.Bounds().min.Y) * s.Grid.CellSize + 1f;
        }

        // Rock: the deck in a pit in the ground, its wall round it.
        Vector3 at = Play.FlatSpot(_game.Start, 90f, Rolled.Next(6), span: 24f);
        foreach (int x in StandAt(_game, at + Vector3.Right * (Off + 6f))) yield return x;
        Playthrough.Clearing(Zone, at, Off + 6f);
        int deep = (int)MathF.Ceiling(nose + Hung) + 3;
        Vector3 way = Vector3.Forward.Rotated(Vector3.Up, 0.6f + 6f * (float)Rolled.NextDouble());
        var pit = new List<TInt3>();
        int ground = Mathf.FloorToInt(at.Y);
        for (int x = -Reach - 2; x <= Reach + 2; x++)
            for (int z = -Reach - 2; z <= Reach + 2; z++)
                if (x * x + z * z < (Reach + 2f) * (Reach + 2f) && x * way.X + z * way.Z < Off)
                    for (int y = ground - deep; y <= ground + 4; y++) pit.Add(new TInt3(Mathf.FloorToInt(at.X) + x, y, Mathf.FloorToInt(at.Z) + z));
        int dug = Zone.Edits.DigCells(pit).Removed.Count;
        foreach (int x in Play.Drive.Wait(120)) yield return x;
        float floor = at.Y - deep;
        GD.Print($"  (staging: a pit {deep} m deep dug round the deck, {dug} cells, one side of it straight, {Off:F1} m from its middle: that is the rock)");
        Vessel deck = Deck(at, floor + 1.5f, Half, 2, HeadingOf(way) + 0.8f);
        foreach (int x in Turned("rock", at, floor + 1.5f, way, p => Within(p, way), found, bad)) yield return x;
        Zone.Remove(deck);

        // Another structure: a base's wall beside the deck.
        at = Play.FlatSpot(_game.Start, 200f, Rolled.Next(6), span: 24f);
        foreach (int x in StandAt(_game, at + Vector3.Right * (Off + 6f))) yield return x;
        Playthrough.Clearing(Zone, at, Off + 6f);
        float top = High(at, Reach + 2f) + 0.6f;
        deck = Deck(at, top, Half, 5, HeadingOf(way) + 0.8f);
        var wall = new Structure(Zone.Data.Catalogue) { Name = "Wall", Mode = CoreMode.Base };
        for (int x = -3; x <= 3; x++)
            for (int y = -4; y <= (int)(nose + Hung) + 3; y++)
                for (int z = -1; z <= 0; z++) wall.Set(new Int3(x, y, z), Building.Make(wall, Zone.Data.Catalogue.Type("iron-plated")));
        wall.SetCore(new Int3(0, -4, -2), Building.Make(wall, Zone.Data.Catalogue.CoreType), GalHack.Claims.Claim.Sleepers);
        wall.DirtyChunks.Clear();
        Vessel stands = Vessel.SpawnBase(Zone, wall, ((at + way * (Off + 0.5f)) with { Y = top }).ToNumerics(), HeadingOf(way));
        Vector3 mid = at + way * Off, across = way.Cross(Vector3.Up);
        float Plane(Vector3 p) => MathF.Abs((p - mid).Dot(across)) < 3.5f ? MathF.Max(0f, (p - mid).Dot(way)) : 0f;
        foreach (int x in Turned("another structure's hull", at, top, way, Plane, found, bad)) yield return x;
        Zone.Remove(deck);
        Zone.Remove(stands);

        // A place's wall.
        Vector3? face = null;
        Vector3 facing = default;
        var no = new int[5];
        foreach (PlanetSurface.Poi.PoiSite site in Zone.Planet.Pois.Where(p => p.Layout != null && p.Whole == null).OrderBy(p => p.Family.Id == Walls ? 0 : 1).ThenBy(p => Middle(p).DistanceTo(_game.Start)).Take(8))
        {
            Vector3 middle = Zone.Grounds.NaturalAt(Middle(site).X, Middle(site).Z);
            foreach (int x in StandAt(_game, middle + Vector3.Right * 40f)) yield return x;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 40 && Zone.Places.PlaceOf(site) is not { Ready: true }) yield return 0;
            for (int k = 0; k < 48 && face == null; k++)
            {
                Vector3 d = Vector3.Forward.Rotated(Vector3.Up, k * MathF.Tau / 48f), from = middle - d * 70f;
                from.Y = High(middle - d * 20f, 4f) + nose + 1f;
                if (!WorldQuery.Of(Zone).Ray(from, from + d * 80f, Mask.Solid, out QueryHit hit) || hit.Collider is not Node n || PlaceOf(n) == null || MathF.Abs(hit.Normal.Y) > 0.05f) { no[0]++; continue; }
                Vector3 back = hit.Normal.Normalized(), c = hit.Point + back * Off;
                float high = High(c, Reach + 1f) + 0.6f, low = c.Y;
                for (int j = 0; j < 12; j++) low = MathF.Min(low, Zone.Grounds.Natural(c.X + MathF.Cos(j * 0.52f) * Half * 1.4f, c.Z + MathF.Sin(j * 0.52f) * Half * 1.4f));
                if (high - low > 6f || Zone.Water != null && Zone.Water.LiquidAt(c.X, c.Z, out _)) { no[1]++; continue; }
                // The wall stands there at the nose's height, half a boom each side of it, and nothing else in the nose's way round to it.
                Vector3 eye = c with { Y = high + Hung + nose - 0.5f }, side = back.Cross(Vector3.Up);
                bool Wall(float s) => WorldQuery.Of(Zone).Ray(eye + side * s, eye + side * s - back * (Off + 1f), Mask.Solid, out QueryHit w) && MathF.Abs(w.Distance - Off) < 0.3f && w.Collider is Node wn && PlaceOf(wn) != null;
                // (what the nose sweeps, a box as wide and high as the boom, and what the hull does, a drum of its length)
                bool Clear(float turn)
                {
                    Vector3 along = -back.Rotated(Vector3.Up, turn);
                    return !WorldQuery.Of(Zone).Touches(new BoxShape3D { Size = new Vector3(2.4f, 2f, Reach) }, new Transform3D(Basis.LookingAt(along), eye + along * (Reach * 0.5f)), Mask.Solid);
                }
                bool Round() => !WorldQuery.Of(Zone).Touches(new CylinderShape3D { Radius = 10f, Height = 5f }, new Transform3D(Basis.Identity, c with { Y = high + Hung + 2.4f }), Mask.Solid);
                if (!Wall(-1f) || !Wall(0f) || !Wall(1f)) { no[2]++; continue; }
                if (!Clear(1.13f) || !Clear(0.95f) || !Clear(0.8f) || !Clear(0.7f) || !Round()) { no[3]++; continue; }
                (face, facing) = (hit.Point, back);
                at = c;
                top = high;
            }
            if (face != null) break;
        }
        if (face is not { } stone) Fail($"SET-UP MISS: no wall of 8 places has room for a deck before it (of the ways looked: {no[0]} met none, {no[1]} on uneven or wet ground, {no[2]} too low, narrow or broken a wall, {no[3]} something else in the nose's way)");
        else
        {
            Playthrough.Clearing(Zone, at, Off + 4f);
            deck = Deck(at, top, Half, 7, HeadingOf(-facing) + 0.8f);
            Vector3 right = facing.Cross(Vector3.Up);
            foreach (int x in Turned("a place's wall", at, top, -facing, p => MathF.Abs((p - stone).Dot(right)) < 2f ? MathF.Max(0f, (stone - p).Dot(facing)) : 0f, found, bad)) yield return x;
            Zone.Remove(deck);
        }
        Check(bad.Count == 0 && found.Count == 3, $"held on a deck, its nose out over the edge, a craft turned at what stands out there stops at its face: {string.Join("; ", found)}{(bad.Count == 0 ? "" : $" (wrong: {string.Join("; ", bad)})")}");
    }

    /// <summary>The highest ground within a reach of a point, m.</summary>
    float High(Vector3 at, float reach)
    {
        float high = float.NegativeInfinity;
        for (float x = -reach; x <= reach; x += 1.5f)
            for (float z = -reach; z <= reach; z += 1.5f)
                if (x * x + z * z <= reach * reach) high = MathF.Max(high, Zone.Grounds.Natural(at.X + x, at.Z + z));
        return high;
    }

    Vector3 Middle(PlanetSurface.Poi.PoiSite site) => Zone.Planet.NearestCopy(new Vector3((float)site.Center.X, 0f, (float)site.Center.Z), _game.Start);

    static Place PlaceOf(Node n)
    {
        for (; n != null; n = n.GetParent()) if (n is Place p) return p;
        return null;
    }

    /// <summary>How far a point is behind the ground's face as it collides, m, along the way it came (3 m of it).</summary>
    float Within(Vector3 p, Vector3 way) => WorldQuery.Of(Zone).Ray(p - way * 3f, p, Mask.Ground, out QueryHit hit) ? 3f - hit.Distance : 0f;

    /// <summary>One turn: hung over the deck, its nose 65° off what stands there, turned at it by its pilot for four seconds.</summary>
    IEnumerable<int> Turned(string what, Vector3 at, float top, Vector3 way, Func<Vector3, float> within, List<string> found, List<string> bad)
    {
        Vector3 start = way.Rotated(Vector3.Up, 1.13f);
        Vessel v = null;
        foreach (int x in OnDeck(Shuttle(Reach), at, top, start, s => v = s)) yield return x;
        List<N.Vector3> nose = Nose(v.Structure);
        float In() => nose.Max(c => within(v.Body.WorldPoint(c).ToGodot()));
        float clear = In();
        bool stood = Hang(v);
        N.Vector3 middle = v.Body.WorldCenterOfMass;
        float deepest = 0f, last = 0f, pushed = 0f, turned = 0f;
        int held = 0, ticks = 0, met = 0;
        for (; ticks < 240; ticks++)
        {
            Play.Drive.Pilot.Aim(v, way, Vector3.Up);
            yield return 0;
            last = In();
            if (last > 0.001f) met++;
            deepest = MathF.Max(deepest, last);
            if (v.Body.Frame != null) held++;
            turned = MathF.Max(turned, start.AngleTo(MathX.Forward(v.Body.WorldRotation).ToGodot()));
            N.Vector3 off = v.Body.WorldCenterOfMass - middle;
            pushed = MathF.Max(pushed, new Vector2(off.X, off.Z).Length());
        }
        float faced = Mathf.RadToDeg(MathX.Forward(v.Body.WorldRotation).ToGodot().AngleTo(way));
        found.Add($"{what}: {deepest * 100f:F1} cm in at the most, {last * 100f:F1} at the end, turned {Mathf.RadToDeg(turned):F0} degrees of 65, its middle pushed {pushed:F2} m aside, held {held} of {ticks} ticks (as it stood {stood})");
        GD.Print($"  (turned at {found[^1]})");
        if (clear > 0f || !Before && held < ticks * 0.9f || turned < 0.2f) bad.Add($"SET-UP MISS at {what}: {clear * 100f:F1} cm in before it turned, held {held} of {ticks}, {faced:F0} degrees left");
        else if (deepest > Touch || faced < 5f) bad.Add($"{what}, {deepest * 100f:F1} cm in, {(faced < 5f ? $"it came round to face what stands nearer than its nose reaches, shoved {pushed:F1} m aside" : "stopped by it")}");
        Gone(v);
        foreach (int x in Play.Drive.Wait(20)) yield return x;
    }

    // ---- The ground past the edge -------------------------------------------------------------------

    /// <summary>A craft as long as a frigate parked on a deck, its nose 56 m out over the ground, the sleeper on foot by its tail: the ground is solid under all of it, as under one parked on the ground.</summary>
    IEnumerable<int> Ground()
    {
        Vector3 at = Play.FlatSpot(_game.Start, 260f, Rolled.Next(6), span: 18f), way = Vector3.Forward.Rotated(Vector3.Up, 0.6f + 6f * (float)Rolled.NextDouble());
        foreach (int x in StandAt(_game, at - way * 16f)) yield return x;
        float top = High(at, 58f) + 1f, low = at.Y;
        for (int j = 0; j < 12; j++) low = MathF.Min(low, Zone.Grounds.Natural(at.X + MathF.Cos(j * 0.52f) * Half * 1.4f, at.Z + MathF.Sin(j * 0.52f) * Half * 1.4f));
        Vessel deck = Deck(at, top, Half, (int)MathF.Ceiling(top - low) + 2, HeadingOf(way) + 0.8f), v = null; // (as deep as it takes to stand on the ground there)
        Playthrough.Clearing(Zone, at, 62f);
        foreach (int x in OnDeck(Shuttle(56), at, top, way, s => v = s, seated: false)) yield return x;
        _game.Survivor.PlaceOutside((Zone.Grounds.NaturalAt(at.X - way.X * 16f, at.Z - way.Z * 16f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in Play.Drive.Wait(600)) yield return x;
        int bare = 0, looked = 0;
        float nearest = float.PositiveInfinity;
        foreach (var (p, _) in v.Structure.Blocks())
        {
            Vector3 w = v.Body.WorldPoint(StructureBridge.CellCenter(v.Structure, p)).ToGodot();
            looked++;
            if (Zone.Streamer.CollidesAt(w)) continue;
            bare++;
            nearest = MathF.Min(nearest, new Vector2(w.X - at.X, w.Z - at.Z).Length());
        }
        bool held = v.Body.Frame == deck.Body;
        string said = $"{bare} of its {looked} blocks over ground with no collision{(bare == 0 ? "" : $", the nearest {nearest:F0} m from its middle")}, held {held}, the sleeper {_game.Survivor.WorldFeet.DistanceTo(at):F0} m from its middle";
        if (!held && !Before) Fail($"SET-UP MISS: the deck doesn't hold it ({said})");
        else Check(bare == 0, $"parked on a deck, its nose 56 m out past the edge and nobody near that, a craft has solid ground under all of it ({said})");
        _game.Survivor.PlaceOutside(v.Body.WorldPosition + N.Vector3.UnitY * 8f);
        Zone.Remove(v);
        Zone.Remove(deck);
    }

    // ---- Half on, half off ---------------------------------------------------------------------------

    /// <summary>
    /// Craft with no legs let down half over the edge of a deck, with the ground outside a little the higher and a little the lower: dropped from the air, held by nothing on the way, and let go of
    /// 0.7 m up by the deck that holds them. Each lies on what bears it, in neither the deck nor the ground, lies still, and goes over from the one's space to the other's with no jump.
    /// (Where each comes to rest is its own: one that meets the rim of the pit in its fall is turned aside by it.)
    /// </summary>
    IEnumerable<int> Lies()
    {
        const int half = 5;
        var lay = new List<(bool Good, string Said)>();
        foreach (float over in new[] { 0.3f, -0.3f }) // the ground outside over the deck, m
        {
            Vector3 at = Play.FlatSpot(_game.Start, over > 0f ? 140f : 330f, Rolled.Next(6), span: 16f);
            foreach (int x in StandAt(_game, at + Vector3.Right * 14f)) yield return x;
            Playthrough.Clearing(Zone, at, 22f);
            Vector3 way = Vector3.Forward.Rotated(Vector3.Up, 0.6f + 6f * (float)Rolled.NextDouble()), aside = way.Cross(Vector3.Up);
            float top = float.NaN;
            Vessel deck = null;
            foreach (bool held in new[] { false, true })
            {
                Structure bare = TestRows.Ours(TestRows.Scout(_game));
                Bare(bare);
                Vessel v = Vessel.Spawn(Zone, bare, (at + Vector3.Up * 60f).ToNumerics(), HeadingOf(way) + MathF.PI * 0.5f, landed: true);
                foreach (int x in Play.Drive.Wait(5)) yield return x;
                var feet = new List<Vector3>(); // the corners of what is lowest in each of its columns, from its origin, as it is let down
                foreach (var g in v.Structure.Cells().Select(c => c.pos).GroupBy(p => (p.X, p.Z)))
                {
                    N.Vector3 foot = StructureBridge.CellCenter(v.Structure, g.MinBy(p => p.Y)) - N.Vector3.UnitY * 0.5f;
                    foreach (var (dx, dz) in new[] { (0f, 0f), (-0.45f, -0.45f), (0.45f, -0.45f), (-0.45f, 0.45f), (0.45f, 0.45f) })
                        feet.Add((v.Body.WorldPoint(foot + new N.Vector3(dx, 0f, dz)) - v.Body.WorldPosition).ToGodot());
                }
                // (the ground as a hull meets it, not as it is drawn or was)
                float Met(Vector3 p) => WorldQuery.Of(Zone).Ray(p with { Y = at.Y + 8f }, p with { Y = at.Y - 12f }, Mask.Ground, out QueryHit g) ? g.Point.Y : at.Y - 12f;
                bool Past(Vector3 p) => MathF.Abs((p - at).Dot(way)) > half + 0.5f || MathF.Abs((p - at).Dot(aside)) > half + 0.5f;
                // Its middle over the deck, 0.6 m in from the edge.
                Vector3 mid = (v.Body.WorldCenterOfMass - v.Body.WorldPosition).ToGodot() with { Y = 0f }, over_ = at + way * (half - 0.1f) - mid;
                if (deck == null)
                {
                    float lowest = feet.Min(f => f.Y); // (its legless foot: only what comes that low meets the ground)
                    float High(bool past = true) => feet.Select(f => (F: f, P: over_ + f)).Where(f => Past(f.P) == past).Max(f => Met(f.P) - (f.F.Y - lowest));
                    // (the ground the deck stands in taken out first, or it stands over the deck's top where the land rises; and a metre round what hangs low over it, or the edge of the hole is in that)
                    bool Low(Vector3 c) => feet.Any(f => f.Y - lowest < 1f && !Past(over_ + f) && new Vector2(c.X - over_.X - f.X, c.Z - over_.Z - f.Z).Length() < 1.5f);
                    var hole = new List<TInt3>();
                    for (int x = -half - 4; x <= half + 4; x++)
                        for (int z = -half - 4; z <= half + 4; z++)
                            if (new Vector3(Mathf.Floor(at.X) + x + 0.5f, 0f, Mathf.Floor(at.Z) + z + 0.5f) is var c && ((c - at).Dot(way) < half + 0.5f || Low(c)))
                                for (int y = Mathf.FloorToInt(at.Y) - 4; y <= Mathf.FloorToInt(at.Y) + 6; y++) hole.Add(new TInt3(Mathf.FloorToInt(c.X), y, Mathf.FloorToInt(c.Z)));
                    Zone.Edits.DigCells(hole);
                    foreach (int x in Play.Drive.Wait(90)) yield return x;
                    top = High() - over;
                    deck = Deck(at, top, half, 6, HeadingOf(way));
                    foreach (int x in Play.Drive.Wait(90)) yield return x;
                    float now = High() - top, inside = High(past: false) - top; // (as high as each part of it hangs: what would meet it there before the deck does)
                    GD.Print($"  (staging: the ground outside stands {now:F2} m over the deck where the craft is let down, and {inside:F2} m over it where the deck is; the deck's middle meets a ray {(WorldQuery.Of(Zone).Ray(at with { Y = top + 4f }, at with { Y = top - 4f }, Mask.Solid, out QueryHit d) ? $"{d.Point.Y - top:F2} m over its top, {(d.Collider as Node)?.Name}" : "nowhere")})");
                    if (now * over < 0.02f || inside > MathF.Max(0f, now) + 0.05f) lay.Add((false, $"SET-UP MISS: the ground {now:F2} m over the deck outside it, {inside:F2} m inside"));
                }
                if (held)
                {
                    v.Controller.PlaceLanded(v.Body, ((at - mid) with { Y = top + Feet(v) + 0.02f }).ToNumerics(), HeadingOf(way) + MathF.PI * 0.5f);
                    v.Binding.Teleport();
                    foreach (int x in Play.Drive.Wait(30)) yield return x;
                }
                N.Vector3 let = (over_ with { Y = top + Feet(v) + (held ? 0.7f : 2f) }).ToNumerics();
                v.Body.InParentPosition = v.Body.Frame?.FromWorld(let) ?? let;
                v.PowerOn = false;
                v.Controller.Wake(v.Body);
                v.Binding.Teleport();
                bool began = v.Body.Frame == deck.Body;
                float put = Overlap.InGround(Zone, v);
                int still = 0, ticks = 0, hold = 0;
                N.Vector3 was = v.Body.WorldPosition, went = v.Body.WorldVelocity;
                float jump = 0f; // how much further than it was going it was moved in one tick, m
                void Step()
                {
                    N.Vector3 now = v.Body.WorldPosition, goes = v.Body.WorldVelocity;
                    jump = MathF.Max(jump, N.Vector3.Distance(now, was) - (MathF.Max(went.Length(), goes.Length()) + 9.8f / 60f) / 60f);
                    (was, went) = (now, goes);
                }
                for (; ticks < 60 * 20 && still < 30; ticks++)
                {
                    yield return 0;
                    Step();
                    still = v.Controller.Frozen ? still + 1 : 0;
                    if (still == 0 && v.Body.Frame == deck.Body) hold++;
                }
                N.Vector3 lies = v.Body.WorldPosition;
                bool woke = false;
                for (int i = 0; i < 60 * 6; i++)
                {
                    yield return 0;
                    Step();
                    woke |= !v.Controller.Frozen;
                }
                // (By what it collides with, not by its cells: a sloped block fills half of its cell, and a nozzle stands in the middle of one.)
                float moved = N.Vector3.Distance(lies, v.Body.WorldPosition), inGround = Overlap.InGround(Zone, v), inDeck = Overlap.Deep(v, deck);
                bool byDeck = Overlap.Deep(v, deck, 0.1f) > 0f, byGround = Overlap.InGround(Zone, v, 0.1f) > 0f, onDeck = v.Controller.RestsOn == deck.Body;
                N.Vector3 off = v.Body.WorldPosition - let;
                string said = $"{(held ? "let go of 0.7 m up" : "dropped from 2 m")} where the ground is {MathF.Abs(over):F1} m {(over > 0f ? "over" : "under")} the deck, held at first {began} and {hold} of {ticks} ticks on the way: lies on {v.Controller.RestsOn?.Label ?? "the ground"}, "
                    + $"held {v.Body.Frame == deck.Body}, by the deck {byDeck}, by the ground {byGround}, {inGround * 100f:F1} cm in the ground and {inDeck * 100f:F1} cm in the deck, its foot {v.Body.WorldPosition.Y - Feet(v) - top:F2} m over the deck, {new N.Vector2(off.X, off.Z).Length():F2} m from where it was let go, "
                    + $"tilted {Mathf.RadToDeg(MathF.Acos(Math.Clamp(v.Body.WorldUp.Y, -1f, 1f))):F1} degrees, moved {jump * 100f:F1} cm more in a tick than it was going, at rest {v.Controller.Frozen} after {ticks / 60f:F1} s, moved {moved * 100f:F1} cm in six more, woken {woke}";
                var wrong = new List<string>();
                if (!v.Controller.Frozen || woke || moved >= 0.02f) wrong.Add("it does not lie still");
                if (inGround >= 0.05f) wrong.Add("it is in the ground");
                if (inDeck >= 0.05f) wrong.Add("it is in the deck");
                if (jump >= 0.05f) wrong.Add("it was moved faster than it went");
                if (!(onDeck ? byDeck : byGround)) wrong.Add("nothing bears it up");
                if (v.Body.Frame != (onDeck ? deck.Body : null)) wrong.Add("it is not held by what bears it up");
                if (!Before && began != held) wrong.Add("SET-UP MISS: not held as it was to be");
                if (put >= 0.01f) wrong.Add($"SET-UP MISS: it was put {put * 100f:F1} cm into the ground");
                if (wrong.Count > 0) said = $"WRONG, {string.Join(", ", wrong)}: {said}";
                GD.Print($"  ({said})");
                if (FailShots != null) // (in a window: a picture of it as it lies, along the deck's edge)
                {
                    Vector3 look = at + way * (half + 0.5f), eye = look + aside * 16f + way * 6f;
                    look.Y = top;
                    eye.Y = MathF.Max(top, Zone.Grounds.NaturalAt(eye.X, eye.Z).Y) + 3f;
                    _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
                    foreach (int x in Play.Drive.Wait(3)) yield return x;
                    Shot($"lies-{(held ? "let-go" : "dropped")}-ground-{(over > 0f ? "over" : "under")}");
                    _game.FixedCamera = null;
                }
                lay.Add((wrong.Count == 0, said));
                Zone.Remove(v);
                foreach (int x in Play.Drive.Wait(20)) yield return x;
            }
            Zone.Remove(deck);
        }
        Check(lay.All(l => l.Good), $"let down half on a deck and half off it, a craft with no legs comes to rest on the one or the other and stays there, in neither of them, and is never moved but as it was going, held by the deck on the way or not: {string.Join("; ", lay.Select(l => l.Said))}");
    }

    // ---- Trees ---------------------------------------------------------------------------------------

    /// <summary>
    /// A craft set down on a deck, half of it out over the edge, where trees stand: they break as they do under one set down on the ground, and it lifts off as it does with none there.
    /// The deck holds it, so it is in the deck's own space, and the trees are outside that.
    /// </summary>
    IEnumerable<int> AmongTrees()
    {
        SurfaceZone zone = Zone;
        Catalogue cat = zone.Data.Catalogue;
        List<Grove.Kind> kinds = Tall();
        if (kinds.Count == 0)
        {
            Fail("SET-UP MISS: no tree 7 m tall grows on a world of any kind: nothing for a craft on a deck to stand in");
            yield break;
        }
        const int Half = 6;
        const float Top = 2.5f; // the deck's top over the ground at its middle, m
        (Vector3 from, Vector3 way) = Grove.Strip(_game, 30f, 10f);
        Vector3 across = way.Cross(Vector3.Up), middle = from + way * (Half + 2f), edge = middle + way * (Half + 0.5f);
        // Three stems, each up through a block of what is out over the edge: the craft's furthest to each side, and one in its middle.
        List<Vector2> ahead = Columns(TestRows.Scout(_game)).Where(c => c.Y > 1.3f).ToList(), columns = ahead.Where(c => c.Y < MathF.Max(3f, ahead.Min(a => a.Y) + 1f)).ToList(); // (one whose low blocks begin further ahead: by those)
        List<Grove.Stood> trees = Grove.Plant(_game, new[] { columns.MinBy(c => c.X), columns.MinBy(c => MathF.Abs(c.X)), columns.MaxBy(c => c.X) }.Select(c => (edge + way * c.Y + across * c.X, kinds[0])));
        foreach (int x in StandAt(_game, middle)) yield return x;
        bool stood = false;
        foreach (int x in Grove.Wait(_game, trees, 3f, () => { }, r => stood = r)) yield return x;
        foreach (var (s, by) in zone.Streamer.SolidsNear(edge, 24f, canopies: true).ToList()) // (all but those planted: no other's crown hangs over the way up)
            if (trees.All(t => t.Id != s.Id)) zone.Fell(s.Id, s.Center + by);

        var plan = new Structure(cat) { Name = "Landing deck", Mode = CoreMode.Base };
        for (int x = -Half; x <= Half; x++)
            for (int z = -Half; z <= Half; z++)
                for (int y = -4; y <= 0; y++) plan.Set(new Int3(x, y, z), Building.Make(plan, cat.Type("iron-plated")));
        plan.SetCore(new Int3(Half, 1, Half), Building.Make(plan, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        plan.DirtyChunks.Clear();
        float heading = MathF.Atan2(-way.X, -way.Z);
        Vessel deck = Vessel.SpawnBase(zone, plan, (middle with { Y = middle.Y + Top - 0.5f }).ToNumerics(), heading);
        _game.Survivor.PlaceOutside((middle + Vector3.Up * (Top + 0.1f) - way * 4f).ToNumerics());
        foreach (int x in Play.Drive.Wait(30)) yield return x;

        int knocks = 0;
        Vessel up = null;
        var by_ = new List<string>();
        void Met(GalHack.Physics.ImpactInfo i)
        {
            if (i.Body != up?.Body) return;
            knocks++;
            by_.Add($"{i.Surface} {(i.Other?.Label ?? "")} {i.Point.Y - middle.Y - Top:F1} m over the deck");
        }
        zone.Physics.Impact += Met;
        var flights = new List<(int In, int Felled, float Rise, float Aside, int Knocks, float Hurt, bool Held)>();
        for (int k = 0; k < 2; k++) // among them, and again with them gone
        {
            if (k > 0) foreach (Grove.Stood t in trees.Where(t => !zone.Planet.Felled.Contains(t.Id)).ToList()) zone.Fell(t.Id, t.Root); // (any the first left standing)
            Structure craft = TestRows.Scout(_game);
            var (lo, hi) = craft.Bounds();
            up = Vessel.Spawn(zone, craft, (edge + Vector3.Up * 60f).ToNumerics(), heading, landed: true);
            foreach (int x in Play.Drive.Wait(5)) yield return x;
            float feet = MathF.Max(up.Body.Shape.FeetBelowOrigin, up.Spec.LandingGear.Select(l => l.Length - l.Position.Y).DefaultIfEmpty(0f).Max());
            Vector3 off = new Basis(Vector3.Up, heading) * (new Vector3(lo.X + hi.X, 0f, lo.Z + hi.Z) * 0.5f * craft.Grid.CellSize);
            up.Controller.PlaceLanded(up.Body, (edge + Vector3.Up * (Top + feet + 0.02f) - off).ToNumerics(), heading);
            up.Binding.Teleport();
            int inIt = trees.Count(t => up.HullShapes.All.Any(s => WorldQuery.Of(zone).Overlaps(s.Shape, GodotMath.WorldTransformOf(up.Body) * s.Transform, Mask.Trees, 8)
                .Any(h => zone.TreeAt(((Rid)h["rid"], (int)h["shape"]), out GalHack.Physics.FloraTree tree) && tree.Id == t.Id)));
            up.Storage.Add("energy-cell", 50);
            up.Power.ChargeMJ = up.Power.CapacityMJ;
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            int felled = trees.Count(t => zone.Planet.Felled.Contains(t.Id));
            bool held = up.Body.Frame == deck.Body, sat = _game.Survivor.Sit(up);
            foreach (int x in Play.Drive.Wait(60)) yield return x;
            N.Vector3 was = up.Body.WorldPosition;
            float whole = up.Body.Damage;
            knocks = 0;
            _game.Controls.Hold(Key.Space);
            foreach (int x in Play.Drive.Wait(90)) yield return x;
            _game.Controls.Hold(Key.Space, false);
            N.Vector3 rose = up.Body.WorldPosition - was;
            flights.Add((inIt, felled, rose.Y, MathF.Sqrt(rose.X * rose.X + rose.Z * rose.Z), knocks, up.Body.Damage - whole, held && sat));
            _game.Survivor.StandUp();
            _game.Survivor.PlaceOutside((middle + Vector3.Up * (Top + 0.1f) - way * 4f).ToNumerics());
            zone.Remove(up);
            foreach (int x in Play.Drive.Wait(30)) yield return x;
        }
        zone.Physics.Impact -= Met;
        var (among, free) = (flights[0], flights[1]);
        if (!stood || among.In == 0 || (!among.Held || !free.Held) && !Before || free.Rise < 2f)
        {
            Fail($"set-up: a craft held by a deck, half out over its edge, in the way of trees (they stand {stood}, it is in {among.In} of {trees.Count} {kinds[0]} and {among.Felled} are down, held {among.Held} and {free.Held}, free it rose {free.Rise:F1} m)");
            yield break;
        }
        Check(among.Felled >= among.In && among.Knocks == 0 && among.Hurt == 0f && MathF.Abs(among.Rise - free.Rise) < 0.3f && among.Aside < 0.3f,
            $"set down on a deck's edge among trees, those a craft stands in break and it lifts off as with none there ({among.In} of {trees.Count} {kinds[0]} in it, {among.Felled} felled; {among.Rise:F1} m up in a second and a half and {among.Aside:F2} m aside, {among.Knocks} knocks{(by_.Count == 0 ? "" : $" ({string.Join(", ", by_.Distinct().Take(4))})")}, {among.Hurt:F0} damage; {free.Rise:F1} m with none)");
    }

    /// <summary>Where each of a craft's columns of blocks stands from the middle of its bounds, m: to its right, and ahead.</summary>
    static IEnumerable<Vector2> Columns(Structure s)
    {
        var (lo, hi) = s.Bounds();
        return s.Blocks().Select(b => b.pos).Where(p => p.Y <= lo.Y + 3).Select(p => new Vector2(p.X - (lo.X + hi.X) * 0.5f, (lo.Z + hi.Z) * 0.5f - p.Z) * s.Grid.CellSize).Distinct();
    }

    /// <summary>
    /// A craft a deck holds flown low along it into a tree past its edge: the tree falls the way the craft went, and what of the craft struck it takes the harm. The deck's own axes are turned well away
    /// from the world's, so a hit told in them would send the tree another way and hurt blocks that were nowhere near it.
    /// </summary>
    IEnumerable<int> Strikes()
    {
        List<Grove.Kind> kinds = Tall();
        if (kinds.Count == 0)
        {
            Fail("SET-UP MISS: no tree 7 m tall grows on a world of any kind: nothing for a craft to fly into");
            yield break;
        }
        const float Speed = 12f;
        List<N.Vector3> tip = Nose(Shuttle(Reach));
        // (The tree's crown, as wide as it is anywhere up to over the craft's top, a metre before its nose: a craft set down in a crown breaks the tree, and it was gone before the flight. In the nose's way,
        // which isn't in the craft's middle.)
        float crown = kinds[0].Species.Reach is { Length: > 0 } reach ? reach.Where(r => r.From * kinds[0].Scale < 10f).Select(r => r.Radius).DefaultIfEmpty(kinds[0].Species.CrownRadius).Max() * kinds[0].Scale : kinds[0].Species.CrownRadius * kinds[0].Scale;
        float ahead = -tip.Min(c => c.Z) + 1f + MathF.Max(crown, 1f), aside = (tip.Min(c => c.X) + tip.Max(c => c.X)) * 0.5f;
        (Vector3 from, Vector3 way) = Grove.Strip(_game, 40f, 10f);
        // The way along the strip that is the further from the way the world's own axes lie.
        Vector3 at = from + way * (Half + 2f);
        List<Grove.Stood> trees = Grove.Plant(_game, new[] { (at + way * ahead + way.Cross(Vector3.Up) * aside, kinds[0]) });
        foreach (int x in StandAt(_game, at)) yield return x;
        bool stood = false;
        foreach (int x in Grove.Wait(_game, trees, 6f, () => { }, r => stood = r)) yield return x;
        foreach (var (s, by) in Zone.Streamer.SolidsNear(at, Half + 2f, canopies: true).ToList())
            if (trees.All(t => t.Id != s.Id)) Zone.Fell(s.Id, s.Center + by);
        float turn = new[] { 0.9f, 2.4f, -0.9f, -2.4f }.MaxBy(a => MathF.Abs(MathX.WrapAngle(HeadingOf(way) + a))), top = High(at, Reach + 3f) + 0.6f;
        Vessel deck = Deck(at, top, Half, 6, HeadingOf(way) + turn), v = null;
        foreach (int x in OnDeck(Shuttle(Reach), at, top, way, s => v = s)) yield return x;
        stood &= !Zone.Planet.Felled.Contains(trees[0].Id);
        var hits = new List<(ImpactInfo Hit, bool Held)>();
        var struck = new List<N.Vector3>();
        void Met(ImpactInfo i)
        {
            if (i.Body != v.Body || i.Surface != GalHack.Physics.Surface.Flora) return;
            hits.Add((i, v.Body.Frame == deck.Body));
            struck.Add(v.Body.FromWorld(i.Point));
        }
        Zone.Physics.Impact += Met;
        HashSet<Int3> hurt = v.Structure.Blocks().Where(b => Building.IsDamaged(v.Structure, b.pos)).Select(b => b.pos).ToHashSet(), all = v.Structure.Blocks().Select(b => b.pos).ToHashSet();
        Hang(v);
        Node3D fell = null;
        Vector3 fallen = default;
        void Look(Node n) { if (n is FallingTree f && f.Position.DistanceTo(trees[0].Root) < 3f) fell = f; }
        GetTree().NodeAdded += Look;
        for (int i = 0; i < 60 && hits.Count == 0; i++)
        {
            v.Body.InParentVelocity = v.Body.Frame == null ? (way * Speed).ToNumerics() : Riding.DirectionToLocal(v.Body.Frame, (way * Speed).ToNumerics());
            yield return 0;
        }
        v.Body.InParentVelocity = N.Vector3.Zero;
        foreach (int x in Play.Drive.Wait(90)) yield return x;
        GetTree().NodeAdded -= Look;
        Zone.Physics.Impact -= Met;
        if (fell != null && IsInstanceValid(fell)) fallen = (fell.GlobalBasis.Y with { Y = 0f }).Normalized();
        var harmed = all.Where(p => !v.Structure.Has(p) || !hurt.Contains(p) && Building.IsDamaged(v.Structure, p)).ToList();
        // (each place it was struck, in its own axes as it was struck there)
        float Near(Int3 c) => struck.Count == 0 ? float.PositiveInfinity : struck.Min(s => N.Vector3.Distance(s, StructureBridge.CellCenter(v.Structure, c)));
        float gap = struck.Count == 0 ? float.NaN : struck.Max(s => all.Min(c => N.Vector3.Distance(s, StructureBridge.CellCenter(v.Structure, c)))), far = harmed.Count == 0 ? float.NaN : harmed.Max(Near), off = fallen == default ? float.NaN : Mathf.RadToDeg(fallen.AngleTo(way));
        string said = $"a {kinds[0]} at {Speed:F0} m/s, the deck turned {Mathf.RadToDeg(MathX.WrapAngle(HeadingOf(way) + turn)):F0} degrees: {hits.Count} hits, held {hits.Count(h => h.Held)}, told {gap:F1} m from its nearest block, {hits.Sum(h => h.Hit.Damage):F2} harm on {harmed.Count} blocks, the furthest {far:F1} m from where it was struck; the tree {(off is float.NaN ? "didn't fall" : $"fell {off:F0} degrees off the way it flew")}";
        if (!stood || hits.Count == 0 || !Before && !hits[0].Held || hits.Sum(h => h.Hit.Damage) <= 0f) Fail($"SET-UP MISS: a craft a deck holds flown into a tree (it stood {stood}, its crown {crown:F1} m out; {said})");
        else Check(off < 30f && gap < 1.2f && harmed.Count > 0 && far < 5f, $"held on a deck and flown into a tree past its edge, a craft sends it the way it went and what struck it takes the harm ({said})");
        Gone(v);
        Zone.Remove(deck);
    }
}
