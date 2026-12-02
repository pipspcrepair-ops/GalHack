using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using PlanetSurface;

namespace Slice.Tests;

/// <summary>
/// The worst frames from a moment on (a park or wake, a crossing, a wrap, an arrival): the frame it happens in and the few after
/// it, by wall time and by the main thread's own CPU (planet-surface's <see cref="FrameProbe"/>, so a machine busy with other work
/// shows as wall time only). Fed once a drawn frame, after the frame's callbacks (<see cref="Frame"/>, from a node with a high
/// process priority); each name keeps the worst over every time it is marked.
/// </summary>
sealed class FrameWindow
{
    /// <summary>The drawn frames watched from a mark: the one it is made in and those after it.</summary>
    public const int Frames = 6;

    readonly FrameProbe _probe;
    readonly List<(string Name, FrameWorst Into, int Left)> _open = new();
    long _last;

    /// <summary>The last frame drawn: its wall time from the one before, and its main thread's callbacks as CPU, ms.</summary>
    public double Wall { get; private set; }
    public double Cpu { get; private set; }

    /// <summary>The worst of each name's windows so far.</summary>
    public readonly Dictionary<string, FrameWorst> Worst = new();

    public FrameWindow(Node host) => _probe = new FrameProbe(host);

    /// <summary>The frame just drawn, into every window still open.</summary>
    public void Frame()
    {
        long now = Stopwatch.GetTimestamp();
        Wall = _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds;
        Cpu = _probe.LastCpuMs;
        _last = now;
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            var (name, into, left) = _open[i];
            into.Add(Wall, Cpu);
            if (left > 1)
            {
                _open[i] = (name, into, left - 1);
                continue;
            }
            _open.RemoveAt(i);
            Worst[name] = Worst.TryGetValue(name, out FrameWorst w) ? w.Max(into) : into;
            GD.Print($"  frame cost: {name}: worst of the {Frames} frames from it {into} (each, ms of CPU: {string.Join(", ", into.Each)})");
        }
    }

    /// <summary>Watches the frame being made now and the next ones under a name.</summary>
    public void Mark(string name) => _open.Add((name, new FrameWorst(), Frames));

    public void Remove() => _probe.Remove();
}

/// <summary>The worst frame of a window: its wall time and its main thread's CPU, and how many frames ran late.</summary>
sealed class FrameWorst
{
    public double Wall, Cpu;
    public int Late, Frames;

    /// <summary>Each frame's main thread CPU, ms, as it came (to see which of the window's frames is the worst).</summary>
    public readonly List<string> Each = new();

    public void Add(double wall, double cpu)
    {
        Frames++;
        Each.Add(cpu.ToString("F1"));
        Wall = Math.Max(Wall, wall);
        Cpu = Math.Max(Cpu, cpu);
        if (wall > 20.0) Late++;
    }

    public FrameWorst Max(FrameWorst o) => new() { Wall = Math.Max(Wall, o.Wall), Cpu = Math.Max(Cpu, o.Cpu), Late = Late + o.Late, Frames = Frames + o.Frames };

    public override string ToString() => $"{Wall:F1} ms wall, {Cpu:F1} ms of main thread CPU ({Late} of {Frames} frames over 20 ms)";
}
