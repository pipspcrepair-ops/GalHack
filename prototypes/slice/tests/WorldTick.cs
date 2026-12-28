using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Slice.Tests;

/// <summary>The world's own tick by the clock (<see cref="Slice.Surface.SurfaceZone"/>'s, at priority 50): from just before it to just after, every tick from here on.</summary>
sealed partial class WorldTick
{
    sealed partial class At : Node
    {
        public Action Tick;
        public override void _PhysicsProcess(double delta) => Tick();
    }

    readonly List<double> _ms = new();
    long _started;

    public WorldTick(Node under)
    {
        under.AddChild(new At { Name = "BeforeTheWorld", ProcessPhysicsPriority = 49, Tick = () => _started = Stopwatch.GetTimestamp() });
        under.AddChild(new At { Name = "AfterTheWorld", ProcessPhysicsPriority = 51, Tick = () => _ms.Add(Stopwatch.GetElapsedTime(_started).TotalMilliseconds) });
    }

    public void Clear() => _ms.Clear();
    public double Worst => _ms.DefaultIfEmpty(0).Max();
    public double Middle => _ms.Count == 0 ? 0 : _ms.OrderBy(m => m).ElementAt(_ms.Count / 2);

    public int Over(double ms) => _ms.Count(m => m > ms);

    /// <summary>What it took, and how often it took more than so much, ms.</summary>
    public string Told(double most) => _ms.Count == 0 ? "no ticks" : $"median {Middle:F2} ms, worst {Worst:F2} on tick {_ms.IndexOf(Worst) + 1}, over {most:F0} ms on {_ms.Count(m => m > most)} of {_ms.Count}"
        + (Over(2) is > 0 and var n ? $", over 2 on {n}: {string.Join(", ", _ms.Select((m, i) => (Ms: m, Tick: i + 1)).Where(t => t.Ms > 2).OrderByDescending(t => t.Ms).Take(12).Select(t => $"{t.Ms:F1} on {t.Tick}"))}" : "");
}
