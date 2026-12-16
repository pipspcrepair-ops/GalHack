using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Ui;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The bunker is marked as any core of ours is (owner, 16 Dec: a core marker named for its structure, not a special place at the
/// spot it spawned). Every structure of ours with a core is marked on the world it is on, at its core, under its structure's own
/// name, and the marker moves with it; the HUD, the compass (both the visor's one list) and the world map and the near map read one
/// source (<see cref="StructureMarks"/>) and agree on the place and the name. On the run's world (any kind): the bunker, a base and
/// a craft of ours are each marked once at their cores; the bunker moved on its world is marked once at its core, with nothing left
/// where it spawned; a base whose core is shot out has no marker; then the sleeper goes to the start world's moon, and the bunker
/// is set there (a printed shortcut: no crossing carries a base): it is marked there at its core and nowhere on the start world.
/// Names are compared with the structure's own name, never with a fixed word.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/CoreMarkerTest.tscn [-Extra '--seed=N','--type=K']
/// A windowed run with <c>--shots=DIR</c> (and <c>--tag=NAME</c>) also saves the world map on the moon.
/// </summary>
public partial class CoreMarkerTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    Game.Game G => Play.Game;
    readonly string _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?[8..];

    /// <summary>Where a structure's core is in its world, worked out here from the structure's own blocks.</summary>
    static Vector3 CoreOf(Vessel v) => v.ToWorld(StructureBridge.CellCenter(v.Structure, v.Structure.Core.Value));

    protected override IEnumerable<int> Scenario()
    {
        if (World.WithMoon().FirstOrDefault() is not { } world) yield break; // (a start system with no moon in its orbit world: the set-up miss, failed by name)
        World = world;
        foreach (int x in Begin()) yield return x;
        Quiet(G);
        Vessel bunker = G.Bunker.Ruin;
        Vector3 spawn = G.Start;
        Vector3 site = Play.FlatSpot(G.Start, 70f, (float)Rolled.NextDouble() * Mathf.Tau, span: 30f);
        foreach (int x in StandAt(G, site)) yield return x;

        // The bunker alone, then with a base and a craft of ours beside it: all marked by the same code.
        foreach (int x in Agree("the bunker, at the start", bunker)) yield return x;
        Vessel baseOf = SetBase(site + new Vector3(-12f, 0f, 14f));
        Vessel craft = SetCraft(site + new Vector3(12f, 0f, 14f));
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        foreach (int x in Agree("the bunker, a base and a craft of ours", bunker, baseOf, craft)) yield return x;

        // The bunker moved on its world.
        Vector3 to = Play.FlatSpot(G.Start, 260f, Rolled.Next(6), span: 30f);
        MoveTo(bunker, to);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        Check(bunker.Body.Position.ToGodot().DistanceTo(spawn) > 150f, $"set-up: the bunker moved {bunker.Body.Position.ToGodot().DistanceTo(spawn):F0} m from where it spawned");
        foreach (int x in Agree("the bunker moved on its world", bunker, baseOf, craft)) yield return x;
        Check(!G.Visor.Markers().Any(m => m.At.DistanceTo(spawn) < 8f), "nothing is marked where the bunker spawned");

        // A base whose core is shot out is nobody's: no marker.
        Int3 core = baseOf.Structure.Core.Value;
        baseOf.Hits.Shot(core, CoreOf(baseOf).ToNumerics(), N.Vector3.UnitY, 1e7f, DamageType.Kinetic);
        foreach (int x in Play.Drive.Wait(10)) yield return x;
        Check(baseOf.Structure.Core == null && baseOf.Structure.Count > 0 && G.Zone.Vessels.Contains(baseOf), $"set-up: the base's core shot out, its other {baseOf.Structure.Count} blocks stand");
        foreach (int x in Agree("a structure with no core gets no marker", bunker, craft)) yield return x;

        // To the start world's moon: the sleeper by the game's own travel with the craft of ours; the bunker set there by a shortcut.
        SurfaceZone start = G.Zone;
        foreach (int x in Play.Drive.Harness.Travel(StartAt.Moon)) yield return x;
        SurfaceZone moon = G.Zone;
        if (moon == start) { Fail("set-up: the sleeper on the moon"); yield break; }
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        Vector3 there = Play.FlatSpot(G.Start, 300f, Rolled.Next(6), span: 30f);
        foreach (int x in StandAt(G, there + new Vector3(30f, 0f, 0f))) yield return x;
        Vessel ship = moon.Vessels.FirstOrDefault(v => v.Structure.Claim.Ours && v.Structure.Core != null && !v.IsWreck);
        if (ship == null) { Fail($"set-up: the craft that flew to {moon.Name} is there"); yield break; }
        foreach (int x in Agree($"on {moon.Name}, before the bunker comes: the craft that flew there", ship)) yield return x;

        GD.Print($"  (set-up shortcut: the bunker set down on {moon.Name} by Handover.Move, as the harness sets a sleeper on another world; no crossing carries a base)");
        Handover.Move(start, moon, G.Survivor, bunker, (moon.Grounds.NaturalAt(there.X, there.Z) + Vector3.Up * 1f).ToNumerics(), N.Quaternion.Identity, N.Vector3.Zero);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        Check(bunker.Zone == moon && moon.Vessels.Contains(bunker) && !start.Vessels.Contains(bunker), $"set-up: the bunker is in {bunker.Zone?.Name}'s world, and out of {start.Name}'s");
        foreach (int x in Agree($"the bunker flown to {moon.Name}", ship, bunker)) yield return x;
        string left = string.Join(", ", StructureMarks.Of(start).Select(m => m.Name));
        Check(StructureMarks.Of(start).All(m => m.Vessel != bunker) && !StructureMarks.Of(start).Any(m => m.Name == bunker.Name), $"nothing of the bunker is marked on the start world ({(left == "" ? "none marked there" : left)})");
        foreach (int x in MapShot(moon, bunker, spawn)) yield return x;
    }

    /// <summary>A base of ours (a core and two blocks), set down directly on the ground.</summary>
    Vessel SetBase(Vector3 at)
    {
        Catalogue cat = G.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Marker test base", Mode = CoreMode.Base };
        Building.Place(s, Int3.Zero, Building.Make(s, cat.CoreType), Claim.Sleepers);
        Building.Place(s, new Int3(1, 0, 0), Building.Make(s, cat.Type("steel")), Claim.None);
        Building.Place(s, new Int3(-1, 0, 0), Building.Make(s, cat.Type("steel")), Claim.None);
        s.DirtyChunks.Clear();
        Vector3 ground = G.Zone.Grounds.NaturalAt(at.X, at.Z);
        Vessel v = Vessel.SpawnBase(G.Zone, s, (ground + Vector3.Up * (s.Grid.CellSize * 0.5f + 0.3f)).ToNumerics(), 0f);
        foreach (var (p, _) in s.Blocks()) v.ClearGround(p);
        GD.Print($"  (set-up: {v.Name}, a base of ours, set down at {ground})");
        return v;
    }

    /// <summary>A craft of ours (the starter design with its core seated for the Sleepers), set down on its gear.</summary>
    Vessel SetCraft(Vector3 at)
    {
        Structure s = TestRows.Ours(G.Zone.Data.Blueprint(G.Zone.Data.Rules.Build.StarterBlueprint));
        s.Name = "Marker test craft";
        Vector3 ground = G.Zone.Grounds.NaturalAt(at.X, at.Z);
        Vessel v = Vessel.Spawn(G.Zone, s, (ground + Vector3.Up * 2.5f).ToNumerics(), 0f, landed: true);
        GD.Print($"  (set-up: {v.Name}, a craft of ours, set down at {ground})");
        return v;
    }

    /// <summary>Set-up (printed): a structure moved to a point of its own world, as a flight would leave it.</summary>
    void MoveTo(Vessel v, Vector3 at)
    {
        Vector3 ground = G.Zone.Grounds.NaturalAt(at.X, at.Z);
        v.Body.Position = (ground + Vector3.Up * 2f).ToNumerics();
        v.Binding.Teleport();
        GD.Print($"  (set-up: {v.Name} moved to {ground}, as a flight would leave it)");
    }

    /// <summary>
    /// What the HUD (and the compass, which draws the same list), the near map and the world map each mark, against the structures
    /// that should be marked: every one once, under its own name, at its core, and nothing else of the kind.
    /// </summary>
    IEnumerable<int> Agree(string what, params Vessel[] marked)
    {
        Vector3[] cores = marked.Select(CoreOf).ToArray();
        string[] names = marked.Select(v => v.Name).ToArray();
        var hud = G.Visor.Markers().Select(m => (Name: m.Tag, m.At)).ToList();
        string Said(IEnumerable<(string Name, Vector3 At)> got) => string.Join("; ", got.Select(g => $"{g.Name} {g.At.X:F0},{g.At.Z:F0}"));
        bool Right(IEnumerable<(string Name, Vector3 At)> got, bool upper)
        {
            var list = got.ToList();
            if (list.Count != marked.Length) return false;
            for (int i = 0; i < marked.Length; i++)
            {
                string name = upper ? names[i].ToUpperInvariant() : names[i];
                if (list.Count(g => g.Name == name && g.At.DistanceTo(cores[i]) < 0.05f) != 1) return false;
            }
            return true;
        }
        Check(Right(hud, true), $"{what}: the HUD and the compass mark each once, by its own name, at its core ({marked.Length}: {Said(hud)})");
        List<(string Name, Vector3 At)> near = null, world = null;
        foreach (var (level, read) in new (MapLevel, Func<(string, Vector3)[]>)[]
        {
            (MapLevel.Local, () => G.Menu.Root.Map.Levels.NearStructuresShown.ToArray()),
            (MapLevel.World, () => G.Menu.Root.Map.Levels.StructuresShown.ToArray()),
        })
        {
            G.Menu.OpenMap(level);
            foreach (int x in Play.Drive.Wait(15)) yield return x;
            (level == MapLevel.Local ? near = new() : world = new()).AddRange(read());
        }
        foreach (int x in Play.CloseMenu()) yield return x;
        Check(Right(near, false), $"{what}: the near map marks each once, by its own name, at its core ({marked.Length}: {Said(near)})");
        Check(Right(world, false), $"{what}: the world map marks each once, by its own name, at its core ({marked.Length}: {Said(world)})");
    }

    /// <summary>The world map on the moon, the bunker and where it spawned both in view, saved in a windowed run.</summary>
    IEnumerable<int> MapShot(SurfaceZone moon, Vessel bunker, Vector3 spawn)
    {
        if (_shots == null || DisplayServer.GetName() == "headless") yield break;
        G.Menu.OpenMap(MapLevel.World);
        foreach (int x in Play.Drive.Wait(30)) yield return x;
        WorldMapView view = G.Menu.Root.Map.Levels.View;
        if (view == null) yield break;
        Vector3 core = CoreOf(bunker);
        view.CentreX = (core.X + spawn.X) / 2.0;
        view.CentreZ = (core.Z + spawn.Z) / 2.0;
        view.MetresPerPixel = Math.Max(WorldMapView.Closest, Math.Max(Math.Abs(core.X - spawn.X), Math.Abs(core.Z - spawn.Z)) * 2.4 / 1400.0);
        view.Settle();
        foreach (int x in Play.Drive.Wait(20)) yield return x;
        string file = System.IO.Path.Combine(_shots, $"worldmap-bunker-on-moon-{Arg("tag") ?? "run"}.png");
        bool done = false;
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GetViewport().GetTexture().GetImage().SavePng(file);
            done = true;
        }
        for (int i = 0; i < 30 && !done; i++) yield return 0;
        GD.Print($"  (shot {file}: {(done ? "saved" : "not drawn")}; the bunker's core at {core.X:F0},{core.Z:F0}, where it spawned {spawn.X:F0},{spawn.Z:F0}, {view.MetresPerPixel:F1} m a pixel)");
        foreach (int x in Play.CloseMenu()) yield return x;
    }
}
