using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Structures;
using Godot;
using GalHack.Physics.Engine;
using PhysicsSandbox.Bridges;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Vessels;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using Block = GalHack.Structures.Block;
using Dir = GalHack.Structures.Dir;
using Int3 = GalHack.Structures.Int3;
using NavGrid = GalHack.Structures.NavGrid;

namespace Slice.Tests;

/// <summary>
/// The stairs shape as it is walked, on a fresh world: the sleeper climbs the cryo bunker's stairs out and back down
/// holding W, never jumping, and an NPC's route (the structure's <see cref="NavGrid"/>, what crew, boarders and
/// invaders path on) runs up and down the same flight. Then a flight of a generated capital hull's switchback, cut out
/// with the decks round it as built, is set down level and walked up a deck and back by the sleeper, and routed by an NPC.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/StairsTest.tscn
/// </summary>
public partial class StairsTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        Backstop.Limit(20);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    /// <summary>A block of the stairs shape.</summary>
    static bool IsStair(Structure s, Block b) => s.ShapeOf(b).IsStairs;

    /// <summary>The way a stair rises (its local +z).</summary>
    static Dir Rises(Block b) => Orientations.ToWorld(b.Rot, Dir.PosZ);

    /// <summary>A flight from its lowest stair: each next one a cell on and a cell up. Its foot (the cell before it, on the floor) and head (the top stair, stood on).</summary>
    static (Int3 Foot, Int3 Head, int Steps) Flight(Structure s, Int3 lowest)
    {
        Dir d = Rises(s.Get(lowest));
        Int3 top = lowest;
        int steps = 1;
        while (s.TryGet(top + d.Vec() + Int3.UnitY, out Block n) && IsStair(s, n) && Rises(n) == d) { top += d.Vec() + Int3.UnitY; steps++; }
        return (lowest - d.Vec(), top, steps);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, Mode = GalHack.Items.GameMode.Creative, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        GD.Print($"world: {_game.World.Name}, seed {_game.World.Seed}");
        foreach (int x in Bunker()) yield return x;
        foreach (int x in Hull()) yield return x;
    }

    IEnumerable<int> Bunker()
    {
        GD.Print("-- the cryo bunker's stairs --");
        Slice.Start.Bunker b = _game.Bunker;
        Structure s = b.Ruin.Structure;
        var stairs = s.Blocks().Where(x => IsStair(s, x.block)).Select(x => x.pos).ToList();
        Check(stairs.Count > 0, $"the stairwell is built of the stairs shape ({stairs.Count} blocks)");
        if (stairs.Count == 0) yield break;
        Route(s, stairs, "the bunker");

        _drive.StairJumps = 0;
        foreach (int x in _drive.ClimbOut(b)) yield return x;
        for (int i = 0; i < 180 && !_game.Survivor.Body.OnFloor; i++) yield return 0;
        Vector3 top = _game.Survivor.WorldFeet;
        Check(_drive.OnSurface && top.DistanceTo(b.Outside) < 2f && _drive.StairJumps == 0,
            $"the sleeper walks up the bunker's {b.Steps} stairs to the surface, holding W, no jump ({top.DistanceTo(b.Outside):F1} m from the way out, {_drive.StairJumps} hops)");
        foreach (int x in _drive.ClimbIn(b)) yield return x;
        Vector3 down = _game.Survivor.WorldFeet, pod = _game.PodOf(_game.Local).Front;
        Check(down.DistanceTo(pod) < 1.2f && _drive.StairJumps == 0, $"and back down them to the cryopod ({down.DistanceTo(pod):F1} m from it, {_drive.StairJumps} hops)");
    }

    /// <summary>An NPC's route up every flight among these stairs and back down, on the structure's nav grid.</summary>
    static void Route(Structure s, List<Int3> stairs, string what)
    {
        NavGrid nav = NavGrid.Build(s);
        var flights = stairs.Where(p => !(s.TryGet(p - Rises(s.Get(p)).Vec() - Int3.UnitY, out Block under) && IsStair(s, under))).Select(p => Flight(s, p)).ToList();
        int up = 0, down = 0;
        var bad = new List<string>();
        foreach (var (foot, head, steps) in flights)
        {
            bool u = nav.FindPath(foot, head) != null, d = nav.FindPath(head, foot) != null;
            if (u) up++;
            if (d) down++;
            if (!u || !d) bad.Add($"{foot}->{head} ({steps} steps; foot a node {nav.Nodes.ContainsKey(foot)}, head {nav.Nodes.ContainsKey(head)})");
        }
        Check(flights.Count > 0 && up == flights.Count && down == flights.Count,
            $"an NPC routes up {up} and down {down} of {flights.Count} lanes of {what}'s stairs{(bad.Count > 0 ? "; not: " + string.Join(", ", bad.Take(4)) : "")}");
    }

    IEnumerable<int> Hull()
    {
        GD.Print("-- a generated capital hull's stairs --");
        PoiLibrary lib = WorldChoice.Library;
        Catalogue cat = _game.Zone.Data.Catalogue;
        var site = lib.Sites.Values.First(x => x.Parts.Count > 0 && x.Parts[0].Arg("what") == "capital");
        ulong seed = (ulong)Rolls.Of(nameof(Hull)).NextInt64();
        CapitalHull.HullPlan plan = CapitalHull.Plan(lib.Kits[site.Style], WorldProfile.Parse(site.Parts[0].Arg("tech", "mid")), CapitalHull.SpecOf(site.Parts[0]), seed);
        Structure hull = null;
        for (int i = 0; i < plan.Pieces.Count && hull == null; i++)
        {
            Structure st = HullVessel.Build(plan, plan.Pieces[i], cat, PoiState.Abandoned, seed + (ulong)i * 7919UL, intact: true).Structure;
            if (st.Blocks().Any(x => IsStair(st, x.block))) hull = st;
        }
        Check(hull != null, $"a hull of seed {seed} has stairs");
        if (hull == null) yield break;
        var stairs = hull.Blocks().Where(x => IsStair(hull, x.block)).Select(x => x.pos).ToList();
        Route(hull, stairs, "the hull");

        // One flight with the decks round it as built, set down level away from everything, walked up a deck and back.
        Int3 lowest = stairs.OrderBy(p => p.Y).ThenBy(p => p.X).ThenBy(p => p.Z).First(p => !(hull.TryGet(p - Rises(hull.Get(p)).Vec() - Int3.UnitY, out Block u) && IsStair(hull, u)));
        var (foot, head, steps) = Flight(hull, lowest);
        Int3 lo = Int3.Min(foot, head) - new Int3(3, 2, 3), hi = Int3.Max(foot, head) + new Int3(3, 3, 3);
        var cut = new Structure(cat) { Name = "Flight" };
        // The hull's paints, slot for slot: its blocks' paint slots read the same in the cut.
        for (int i = 1; i < hull.Palette.Count; i++) cut.Palette.Intern(hull.Palette[(ushort)i], hull.Palette.NameOf((ushort)i));
        foreach (var (p, blk) in hull.Blocks())
            if (p.X >= lo.X && p.Y >= lo.Y && p.Z >= lo.Z && p.X <= hi.X && p.Y <= hi.Y && p.Z <= hi.Z && cat.Types[blk.Type].IsArmor) cut.Set(p, blk);
        // Beside the bunker's way out (the ground round it is built), a metre over the highest ground under it as it stands (over a
        // frozen sea's ice, not on the bed under it): under every cell of the cut, wherever in the hull's frame its flight lies.
        Vector3 at = _game.Bunker.Outside + new Vector3(12f, 0f, 12f);
        float ground = float.MinValue, c = cat.Grid.CellSize;
        for (float x = lo.X - 0.5f; x <= hi.X + 0.5f; x += 0.5f)
            for (float z = lo.Z - 0.5f; z <= hi.Z + 0.5f; z += 0.5f) ground = MathF.Max(ground, _game.Zone.Grounds.Top(at.X + x * c, at.Z + z * c));
        at.Y = ground + 1f - lo.Y * c;
        Vessel v = Vessel.SpawnGroundWreck(_game.Zone, cut, at.ToNumerics(), N.Quaternion.Identity);
        foreach (int x in _drive.Wait(60)) yield return x;
        Vector3 Floor(Int3 c) => v.ToWorld(StructureBridge.CellCenter(cut, c) - N.Vector3.UnitY * 0.5f * cat.Grid.CellSize);
        Vector3 bottom = Floor(foot), headAt = Floor(head) + Vector3.Up * cat.Grid.CellSize; // the top stair's upper tread
        foreach (int x in Walk(bottom, headAt)) yield return x;
        Vector3 f = _game.Survivor.WorldFeet;
        Check(f.Y >= headAt.Y - 0.15f, $"the sleeper walks up the hull's flight of {steps} holding W, no jump (feet {f.Y - bottom.Y:F2} m over its foot, its head {headAt.Y - bottom.Y:F2} m)");
        foreach (int x in Walk(headAt, bottom)) yield return x;
        f = _game.Survivor.WorldFeet;
        Check(MathF.Abs(f.Y - bottom.Y) < 0.15f, $"and back down it to the deck at its foot (feet {f.Y - bottom.Y:F2} m over it)");
    }

    /// <summary>Set down at one end, then holding W toward the other (never Space) until there or a time limit.</summary>
    IEnumerable<int> Walk(Vector3 from, Vector3 to)
    {
        Vector3 dir = (to - from) with { Y = 0f };
        _game.Survivor.PlaceOutside((from - dir.Normalized() * 0.3f + Vector3.Up * 0.05f).ToNumerics());
        for (int i = 0; i < 600 && _game.Survivor.HeldAt != null; i++) yield return 0;
        if (_game.Menu.IsOpen) { _drive.Controls.Tap(Key.Tab); yield return 0; }
        foreach (int x in _drive.Wait(20)) yield return x;
        GD.Print($"  (set down at {from}: feet {_game.Survivor.WorldFeet}, held {_game.Survivor.HeldAt != null}, on the floor {_game.Survivor.Body.OnFloor}, menu {_game.Menu.IsOpen})");
        Vector3 beyond = to + dir.Normalized() * 0.6f;
        for (int i = 0; i < 60 * 12; i++)
        {
            Vector3 feet = _game.Survivor.WorldFeet;
            if ((beyond - feet with { Y = beyond.Y }).Dot(dir) <= 0f) break;
            _drive.Face(new Vector3(beyond.X, _game.Survivor.WorldEye().Y, beyond.Z));
            _drive.Controls.Hold(Key.W);
            yield return 0;
        }
        _drive.Controls.Hold(Key.W, false);
        foreach (int x in _drive.Wait(20)) yield return x;
        GD.Print($"  (walked toward {to}: feet {_game.Survivor.WorldFeet}, held {_game.Survivor.HeldAt != null})");
    }
}
