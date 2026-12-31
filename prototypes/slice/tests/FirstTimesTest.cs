using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface;
using Slice.Game;
using Slice.Player;
using Slice.Ui;
using static GalHack.Testing.Checks;
using JitInfo = System.Runtime.JitInfo;

namespace Slice.Tests;

/// <summary>
/// What is done for the first time in play finds its code compiled (T4.10, <see cref="AheadOfTime"/>): the first dig with a drill, the first crater, the first tree felled, each menu page's first
/// opening and a visiting ship's arrival, each done twice, with every method the runtime compiles heard of. Next to none of the game's own may be compiled on the thread its ticks run on. What each
/// first and second time costs is printed, with what was still compiled in its worst tick (generics of .NET's own).
/// <c>--as-net=1</c>, with DOTNET_TC_QuickJitForLoops=1 set before: nothing compiled ahead, as .NET comes, to set beside it. <c>--quiet-names=1</c>: only the times, the runtime not listened to.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/FirstTimesTest.tscn
/// </summary>
public partial class FirstTimesTest : FocusScene
{
    protected override double WatchdogMinutes => 15;
    readonly record struct T(string What, double Ms, double Jit, int Methods, double Gc, DateTime At);
    readonly List<T> _all = new();
    string _what = "start";
    JitNames _names;
    long _thread;
    /// <summary>From when on it is play: the world there, and all compiled that is compiled ahead.</summary>
    DateTime _played;

    protected override IEnumerable<int> Scenario()
    {
        if (Arg("quiet-names") == null) (_names, _thread) = (new JitNames(), JitNames.GetCurrentThreadId());
        ulong c = FrameProbe.Cycles(); var j = JitInfo.GetCompilationTime(true); long m = JitInfo.GetCompiledMethodCount(true); var g = GC.GetTotalPauseDuration();
        foreach (int x in Body())
        {
            yield return x;
            ulong c2 = FrameProbe.Cycles(); var j2 = JitInfo.GetCompilationTime(true); long m2 = JitInfo.GetCompiledMethodCount(true); var g2 = GC.GetTotalPauseDuration();
            _all.Add(new(_what, (c2 - c) / FrameProbe.CyclesPerMs, (j2 - j).TotalMilliseconds, (int)(m2 - m), (g2 - g).TotalMilliseconds, DateTime.UtcNow));
            (c, j, m, g) = (c2, j2, m2, g2);
        }
        foreach (var part in _all.GroupBy(t => t.What).Where(p => p.Key != "start" && !p.Key.StartsWith("-")))
        {
            var ts = part.ToList();
            T w = ts.MaxBy(t => t.Ms);
            GD.Print($"FIRST {part.Key,-26} worst {w.Ms,6:F1} ms (compiling {w.Jit,5:F1} of it, {w.Methods,3} methods; collector {w.Gc:F1})  in all compiling {ts.Sum(t => t.Jit),6:F1} ms, {ts.Sum(t => t.Methods),4} methods, over 16.7 ms {ts.Count(t => t.Ms > 16.7)} of {ts.Count}, the next worst {string.Join(" ", ts.OrderByDescending(t => t.Ms).Skip(1).Take(4).Select(t => $"{t.Ms:F0}({t.Jit:F0})"))}");
            if (_names == null) continue;
            int i = _all.IndexOf(w);
            foreach (var made in _names.Between(_thread, _all[Math.Max(0, i - 1)].At, w.At).Take(6)) GD.Print($"        {made.Ms,6:F1} ms tier {made.Tier}  {made.Name}");
        }
        if (_names == null) yield break;
        // (.NET's own generics over the game's structs bear its names inside theirs; what an engine call or a delegate needs in between has none.)
        bool Ours(string name) => !new[] { "System.", "Microsoft.", "Internal.", "Interop", "Godot.", "dynamicClass", "GalHack.Testing." }.Any(name.StartsWith) && !name.Contains(".Tests.");
        var all = _names.Between(_thread, _played, DateTime.UtcNow);
        var late = all.Where(m => Ours(m.Name)).ToList();
        // (A few stay: a generic of the game's own that is closed only inside another generic is named closed nowhere. As .NET comes it is some hundreds.)
        Check(late.Count <= 20 && _all.Select(t => t.What).Distinct().Count(w => w.StartsWith("first ")) >= 8,
            $"what is done for the first time in play finds the game's own code compiled ({late.Count} methods of it compiled in a tick, {late.Sum(m => m.Ms):F1} ms{string.Concat(late.Take(6).Select(m => $"; {m.Name} {m.Ms:F1}"))}; {all.Count - late.Count} of .NET's and the engine's, {all.Sum(m => m.Ms) - late.Sum(m => m.Ms):F0} ms)");
    }

    IEnumerable<int> Body()
    {
        // (--as-net=1, with DOTNET_TC_QuickJitForLoops=1: .NET as it comes, nothing compiled ahead, to set beside it.)
        if (Arg("as-net") != null) typeof(AheadOfTime).GetField("_begun", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, true);
        foreach (int x in Begin()) yield return x;
        Game.Game game = Play.Game;
        Driver drive = Play.Drive;
        GD.Print($"FIRST loading: playing {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:F1} s after the program began; {JitInfo.GetCompiledMethodCount()} methods compiled, {JitInfo.GetCompilationTime().TotalSeconds:F1} s on all threads; private {Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} MB; loops once: {System.Environment.GetEnvironmentVariable("DOTNET_TC_QuickJitForLoops") ?? "unset"}");
        while (!AheadOfTime.Done) yield return 0;
        GD.Print($"FIRST ahead of time: {AheadOfTime.Said}; now {(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds:F1} s after the program began, private {Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} MB");
        _played = DateTime.UtcNow;
        Harness.Spare(game, "the subject is the ticks");
        Harness.TimeOfDay(game.Zone, 0.42);
        _what = "- moving";
        Vector3 flat = Play.FlatSpot(game.Start, 60f, Rolled.Next(6), span: 8f, dry: 3f);
        foreach (int x in StandAt(game, flat)) yield return x;
        foreach (int x in drive.UntilSettled(40)) yield return x;
        bool ship = false;
        IEnumerable<int> Watched(IEnumerable<int> run)
        {
            foreach (int x in run)
            {
                if (!ship && game.Zone.Traffic?.Ship != null) { ship = true; _all[^1] = _all[^1] with { What = "a visiting ship comes" }; string was = _what; _what = "the ticks after it"; for (int k = 0; k < 20; k++) yield return 0; _what = was; }
                yield return x;
            }
        }
        foreach (int x in Watched(drive.Wait(240))) yield return x;
        // The drill, as a player's first dig.
        const string drill = ToolDrawings.MiningDrill;
        game.Pack.Add(drill, 1);
        _what = "- drill in hand";
        foreach (int x in Watched(CoreScanStage.Hold(Play, drill, _ => { }))) yield return x;
        for (int i = 0; i < 3 && game.Tool.Mode != ToolMode.Gather; i++) foreach (int x in drive.Tap(Key.Q)) yield return x;
        foreach (int x in Watched(drive.Wait(60))) yield return x;
        int dug = game.Zone.Planet.Terrain.Store.RemovedCount;
        foreach (string time in new[] { "first dig by drill", "second dig by drill" })
        {
            Vector3 at = game.Survivor.WorldFeet + new Vector3(time[0] == 'f' ? 0.6f : -0.6f, -0.2f, 0f);
            foreach (int x in Watched(drive.LookAt(at, 20))) yield return x;
            _what = time;
            foreach (int x in Watched(Press(game, drive, at, 180))) yield return x;
            game.Controls.ReleaseAll();
            foreach (int x in Watched(drive.Wait(60))) yield return x;
            _what = "- rest";
            foreach (int x in Watched(drive.Wait(60))) yield return x;
            GD.Print($"  ({time}: {game.Zone.Planet.Terrain.Store.RemovedCount - dug} cells dug so far)");
        }
        foreach (string time in new[] { "first crater", "second crater" })
        {
            _what = time;
            game.Zone.Edits.Crater((flat + new Vector3(time[0] == 'f' ? 14f : -14f, 0f, 8f)).ToNumerics(), 3f);
            foreach (int x in Watched(drive.Wait(90))) yield return x;
            _what = "- rest";
            foreach (int x in Watched(drive.Wait(30))) yield return x;
        }
        var trees = game.Zone.Streamer.FloraNear(flat, 250f).Where(p => p.Scale >= 0.6f && game.Zone.PlantMax(p) >= 20f).OrderBy(p => p.Root.DistanceTo(flat)).Take(2).ToList();
        for (int i = 0; i < trees.Count; i++)
        {
            _what = i == 0 ? "first tree felled" : "second tree felled";
            game.Zone.Fell(trees[i], Vector3.Right);
            foreach (int x in Watched(drive.Wait(120))) yield return x;
            _what = "- rest";
            foreach (int x in Watched(drive.Wait(30))) yield return x;
        }
        foreach (string time in new[] { "first", "second" })
            foreach (MenuTab tab in Enum.GetValues<MenuTab>())
            {
                _what = $"{time} {tab} page";
                foreach (int x in Watched(Play.OpenMenu(tab))) yield return x;
                foreach (int x in Watched(drive.Wait(30))) yield return x;
            }
        foreach (int x in Play.CloseMenu()) yield return x;
        _what = "- waiting for a ship";
        for (int i = 0; i < 60 * 150 && !ship; i++) foreach (int x in Watched(drive.Wait(1))) yield return x;
        if (!ship) GD.Print("FIRST (no visiting ship came)");
    }

    static IEnumerable<int> Press(Game.Game game, Driver drive, Vector3 at, int ticks)
    {
        for (int i = 0; i < ticks; i++) { drive.Face(at); game.Controls.Primary = true; yield return 0; }
    }
}
