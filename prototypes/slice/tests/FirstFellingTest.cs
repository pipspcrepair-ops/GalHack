using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Plants;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using Slice.Player;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The first tree felled after a start has nothing left for the graphics card to make ready (T4.10, <see cref="TreeFx.WarmUp"/>). The card's programs for a look are built in the frame it is first
/// drawn in: main built 14 or 15 for the first tree, in one frame of 150 ms, or over a second with the driver's own cache empty. The programs are counted, as that cache can hide the time; the
/// frames' times are printed. Those the engine builds in the background to speed up what it draws already (its "specialization") hold no frame: printed, not judged. The falling tree's shader is made one no cache has met before the game loads.
/// It draws, so a run with no window starts it again in one (<see cref="Windowed.Relaunch"/>).
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/FirstFellingTest.tscn [-- --shots=dir]
/// </summary>
public partial class FirstFellingTest : FocusScene
{
    protected override double WatchdogMinutes => 6;

    /// <summary>How long after a tree is cut its look counts as its, ticks: all of it is there from the first.</summary>
    const int Its = 10;

    public override void _Ready()
    {
        if (Windowed.Relaunch(this, 420) is int code)
        {
            SetPhysicsProcess(false);
            Backstop.Quit(this, code); // (the windowed run did the work)
            return;
        }
        Slice.Boot.ResourceMount.Mount(); // (as the game does first of all: its shaders are there from then on)
        Shader falling = FallingTree.Shader;
        string once = falling.Code.Replace("void fragment() {", FormattableString.Invariant($"void fragment() {{\n\tfloat once = {Stopwatch.GetTimestamp() % 100000000}.0;"));
        if (once == falling.Code) Fail("SET-UP MISS: the falling tree's shader has no fragment part to change, so a cache may have met it");
        falling.Code = once;
        base._Ready();
    }

    static readonly (string Name, Performance.Monitor Of)[] Kinds =
    {
        ("canvas", Performance.Monitor.PipelineCompilationsCanvas), ("mesh", Performance.Monitor.PipelineCompilationsMesh), ("surface", Performance.Monitor.PipelineCompilationsSurface),
        ("draw", Performance.Monitor.PipelineCompilationsDraw), (Background, Performance.Monitor.PipelineCompilationsSpecialization),
    };

    const string Background = "in the background";

    /// <summary>Those a frame waits for.</summary>
    static int Held(int[] built) => built.Where((_, k) => Kinds[k].Name != Background).Sum();

    /// <summary>The graphics card's programs built since the start, by what asked for them.</summary>
    static int[] Built() => Kinds.Select(k => (int)Performance.GetMonitor(k.Of)).ToArray();

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Game.Game game = Play.Game;
        Harness.Spare(game, "the subject is what is drawn");
        Harness.TimeOfDay(game.Zone, 0.42);
        Vector3 flat = Play.FlatSpot(game.Start, 60f, Rolled.Next(6), span: 8f, dry: 3f);
        foreach (int x in StandAt(game, flat)) yield return x;
        foreach (int x in Play.Drive.UntilSettled(40)) yield return x;
        List<TerrainStreamer.PlantSighting> trees = game.Zone.Streamer.FloraNear(flat, 120f).Where(p => TreeFx.IsTree(p.Kind) && p.Scale >= 0.6f).OrderBy(p => p.Root.DistanceTo(flat)).Take(2).ToList();
        var made = new int[2];
        for (int i = 0; i < 2; i++)
        {
            string which = i == 0 ? "first" : "second";
            Vector3 root = i < trees.Count ? trees[i].Root : flat + new Vector3(i == 0 ? -3f : 3f, 0f, -9f);
            foreach (int x in Play.Drive.LookAt(root + Vector3.Up * 2f, 60)) yield return x;
            // (What turning round brought into view is made ready; and what else comes into the world has its programs built then, not as the tree falls.)
            int[] was = Built();
            int still = 0, waited = 0;
            var others = new List<string>();
            for (; still < 120 && waited < 1800; waited++)
            {
                yield return 0;
                int[] now = Built();
                still = Held(now) == Held(was) ? still + 1 : 0;
                if (still == 0) others.Add($"{Held(now) - Held(was)} at tick {waited + 1}");
                was = now;
            }
            GD.Print($"  (before the {which} tree: {waited} ticks waited, others' programs built: {(others.Count == 0 ? "none" : string.Join(", ", others))})");
            if (still < 120) Fail($"SET-UP MISS: the world goes on having programs built ({string.Join(", ", others.TakeLast(5))}), so the tree's can't be told from them");
            if (i < trees.Count) game.Zone.Fell(trees[i], Vector3.Right);
            else
            {
                // (No tree of this world's is near: one of the test's own goes over, by the code that fells any.)
                game.Zone.Trees.Fell(root, Vector3.Right, 3f, 0.2f, Colors.Green, crown: true, body: Own(), turn: Basis.Identity);
                game.Zone.Trees.Leaves(root + Vector3.Up * 3f, Colors.Green, 30, 1.8f);
            }
            var frames = new List<(double Ms, int[] Built)>();
            long clock = Stopwatch.GetTimestamp();
            for (int t = 0; t < 60; t++)
            {
                yield return 0;
                int[] now = Built();
                frames.Add((Stopwatch.GetElapsedTime(clock).TotalMilliseconds, now.Zip(was, (a, b) => a - b).ToArray()));
                (clock, was) = (Stopwatch.GetTimestamp(), now);
            }
            made[i] = frames.Take(Its).Sum(f => Held(f.Built));
            GD.Print($"  ({which} tree, {(i < trees.Count ? $"{trees[i].Kind} of this world's" : "the test's own")}: longest frame {frames.Take(Its).Max(f => f.Ms):F1} ms of its first {Its}, {frames.Skip(Its).Max(f => f.Ms):F1} after; "
                + $"programs built {string.Join("; ", frames.Select((f, t) => (t, f)).Where(f => f.f.Built.Sum() > 0).Select(f => $"tick {f.t + 1}: {string.Join(" ", f.f.Built.Select((n, k) => (n, k)).Where(n => n.n > 0).Select(n => $"{n.n} {Kinds[n.k].Name}"))} ({f.f.Ms:F1} ms)").DefaultIfEmpty("none"))})");
            if (Arg("shots") is string dir) GetViewport().GetTexture().GetImage().SavePng($"{dir}/{which}-felled.png");
        }
        if (Built().Sum() == 0) Fail("SET-UP MISS: the engine counted no program built at all, so it can't tell of the tree's");
        Check(made[0] == 0, $"the first tree felled after a start has none of the graphics card's programs left that a frame would wait for ({made[0]} in its first {Its} ticks, {made[1]} for the second)");
    }

    /// <summary>A plant's mesh of one tall triangle.</summary>
    static Mesh Own() => PlantMeshes.ToGodot(new PlantMesh
    {
        Positions = new[] { new System.Numerics.Vector3(-0.4f, 0f, 0f), new(0f, 3f, 0f), new(0.4f, 0f, 0f) },
        Normals = Enumerable.Repeat(System.Numerics.Vector3.UnitZ, 3).ToArray(),
        Colors = Enumerable.Repeat(System.Numerics.Vector4.One, 3).ToArray(),
    });
}
