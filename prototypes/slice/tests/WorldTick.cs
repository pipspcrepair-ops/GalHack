using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using PlanetSurface;

namespace Slice.Tests;

/// <summary>
/// The world's own tick (<see cref="Slice.Surface.SurfaceZone"/>'s, at priority 50), from just before it to just after, every tick from here on: the main thread's own time (<see cref="FrameProbe.Cycles"/>),
/// what it sat waiting for a core left out, so other runs beside this one don't make a slow tick.
/// </summary>
sealed partial class WorldTick
{
    sealed partial class At : Node
    {
        public Action Tick;
        public override void _PhysicsProcess(double delta) => Tick();
    }

    /// <summary>What each took, and how long everything stood still in it while memory was collected (part of it, where that ran on the main thread), ms.</summary>
    readonly List<double> _ms = new(), _still = new();
    ulong _cycles;
    long _started;
    TimeSpan _stood;

    /// <param name="from">Or a wider stretch of the tick: from the nodes of this priority on, up to those of <paramref name="to"/>.</param>
    public WorldTick(Node under, int from = 50, int to = 50)
    {
        under.AddChild(new At { Name = "BeforeTheWorld", ProcessPhysicsPriority = from - 1, Tick = () => (_started, _stood, _cycles) = (Stopwatch.GetTimestamp(), GC.GetTotalPauseDuration(), FrameProbe.Cycles()) });
        under.AddChild(new At { Name = "AfterTheWorld", ProcessPhysicsPriority = to + 1, Tick = () => { _ms.Add(FrameProbe.CyclesPerMs > 0 ? (FrameProbe.Cycles() - _cycles) / FrameProbe.CyclesPerMs : Stopwatch.GetElapsedTime(_started).TotalMilliseconds); _still.Add((GC.GetTotalPauseDuration() - _stood).TotalMilliseconds); } });
    }

    public void Clear()
    {
        _ms.Clear();
        _still.Clear();
    }

    /// <summary>How many there have been: within one, which it is.</summary>
    public int Count => _ms.Count;

    /// <summary>What some of them took, each, ms, taken out of the rest.</summary>
    public List<double> Take(IReadOnlyCollection<int> ticks)
    {
        List<double> took = ticks.Select(t => _ms[t]).ToList();
        foreach (int t in ticks.OrderDescending())
        {
            _ms.RemoveAt(t);
            _still.RemoveAt(t);
        }
        return took;
    }

    public double Worst => _ms.DefaultIfEmpty(0).Max();
    public double Middle => _ms.Count == 0 ? 0 : _ms.OrderBy(m => m).ElementAt(_ms.Count / 2);

    public int Over(double ms) => _ms.Count(m => m > ms);

    /// <summary>What it took, and how often it took more than so much, ms.</summary>
    public string Told(double most) => _ms.Count == 0 ? "no ticks" : $"median {Middle:F2} ms, worst {Worst:F2} on tick {_ms.IndexOf(Worst) + 1}, over {most:F0} ms on {_ms.Count(m => m > most)} of {_ms.Count}"
        + (Over(2) is > 0 and var n ? $", over 2 on {n}: {string.Join(", ", _ms.Select((m, i) => (Ms: m, Tick: i + 1, Still: _still[i])).Where(t => t.Ms > 2).OrderByDescending(t => t.Ms).Take(12).Select(t => $"{t.Ms:F1} on {t.Tick}{(t.Still > 1 ? $" ({t.Still:F0} of it memory being collected)" : "")}"))}" : "");
}
