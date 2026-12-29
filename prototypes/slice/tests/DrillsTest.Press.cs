using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Slice.Tests;

public partial class DrillsTest
{
    readonly record struct Drawn(ulong Frame, double Whole, double Work, double Draw, double Card);

    /// <summary>Every drawn frame on a clock of its own, ms: from one picture's end to the next, the work before the drawing, the drawing, and what the engine says the graphics card took.</summary>
    readonly List<Drawn> _frames = new();
    long _began, _drew, _ended;

    /// <summary>
    /// What the first press of each tool costs, and a second one after a switch to the scanner and back, each beside the frames just before it with the tool idle in hand: figures, no checks.
    /// The first press has to be the first in the process, so the part goes before any other.
    /// </summary>
    IEnumerable<int> FirstPress()
    {
        if (_parts > 1) throw new InvalidOperationException("SET-UP MISS: another part ran before press, and may have used a drill: ask for press first");
        GD.Print("-- what a tool's first press costs (figures) --");
        Rid view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        static double Ms(long a, long b) => (b - a) * 1000.0 / Stopwatch.Frequency;
        void Begins() { if (_began == 0) _began = Stopwatch.GetTimestamp(); }
        void Draws() => _drew = Stopwatch.GetTimestamp();
        void Ends()
        {
            long now = Stopwatch.GetTimestamp();
            if (_ended != 0 && _began != 0) _frames.Add(new Drawn(Engine.GetProcessFrames(), Ms(_ended, now), Ms(_began, _drew), Ms(_drew, now), RenderingServer.ViewportGetMeasuredRenderTimeGpu(view)));
            (_ended, _began) = (now, 0);
        }
        GetTree().PhysicsFrame += Begins;
        GetTree().ProcessFrame += Begins;
        RenderingServer.FramePreDraw += Draws;
        RenderingServer.FramePostDraw += Ends;
        string[] order = Arg("order")?.Split(',') ?? new[] { Sleeper, Mining, Plasma };
        GD.Print($"  (the order: {string.Join(", ", order)}; what the first of them warms for all three is in its own figures)");
        foreach (string tool in order)
        {
            foreach (int x in Hold(Other)) yield return x;
            foreach (int x in Cutting()) yield return x; // (a wall of its own, whole)
            for (int press = 1; press <= 2; press++)
            {
                foreach (int x in Hold(Other)) yield return x;
                foreach (int x in Stand(In(press == 1 ? -2.2f : 2.2f, 0f, 0.9f))) yield return x;
                foreach (int x in _drive.LookAt(Eye + Vector3.Forward, 10)) yield return x;
                foreach (int x in Hold(tool)) yield return x;
                foreach (int x in _drive.LookAt(Eye + Vector3.Forward, 40)) yield return x;
                int from = _frames.Count;
                foreach (int x in _drive.Wait(90)) yield return x;
                List<Drawn> idle = _frames.Skip(from).ToList();
                from = _frames.Count;
                int dug = Store.RemovedCount;
                foreach (int x in Press(Eye + Vector3.Forward, 60)) yield return x;
                _game.Controls.ReleaseAll();
                List<Drawn> pressed = _frames.Skip(from).ToList();
                dug = Store.RemovedCount - dug;
                if (idle.Count < 10 || pressed.Count < 10 || dug == 0) throw new InvalidOperationException($"SET-UP MISS: {idle.Count} idle frames and {pressed.Count} of the {tool}'s press drawn (a window's run?), {dug} cells dug");
                GD.Print($"  PRESS {press} of the {tool}, {dug} cells dug");
                GD.Print($"    its first ten frames: {Longest(pressed.Take(10).ToList())}");
                GD.Print($"    all {pressed.Count} of the second it was held: {Longest(pressed)}");
                GD.Print($"    the {idle.Count} before it, idle in hand: {Longest(idle)}");
                foreach (int x in _drive.Wait(60)) yield return x;
            }
        }
        GetTree().PhysicsFrame -= Begins;
        GetTree().ProcessFrame -= Begins;
        RenderingServer.FramePreDraw -= Draws;
        RenderingServer.FramePostDraw -= Ends;

        static string Longest(List<Drawn> of)
        {
            Drawn w = of.MaxBy(f => f.Whole);
            return $"longest {w.Whole:F1} ms (work {w.Work:F1}, drawing {w.Draw:F1}), most work {of.Max(f => f.Work):F1}, most drawing {of.Max(f => f.Draw):F1}, most on the card {of.Max(f => f.Card):F1}; middle {of.Select(f => f.Whole).Order().ElementAt(of.Count / 2):F1}";
        }
    }

    /// <summary>What the tool is changed for and back: no drill.</summary>
    const string Other = "scanner";
}
