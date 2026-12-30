using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Slice.Tests;

/// <summary>
/// How long each tick's work takes, whole: every script's tick (what the scenario itself does in it too), the engine's step after them, and the frame that follows; never what the frame
/// waits for the next, nor the frames after it till the next tick (in a run with no fixed frame rate there are some).
/// </summary>
public sealed partial class TickClock : Node
{
    sealed partial class Mark : Node
    {
        public Action Tick, Frame;
        public override void _PhysicsProcess(double delta) => Tick();
        public override void _Process(double delta) => Frame();
    }

    long _began, _scripts, _frame;
    double _work, _share, _shareWas, _paused;
    int _tick;

    /// <summary>What part of a tick is asked about by itself, as a sum that only grows, ms.</summary>
    public Func<double> Share;

    /// <summary>What the ticks have waited for a worker, as a sum that only grows, ms: told with the longest tick (a busy machine's, seldom the game's).</summary>
    public Func<double> Waits;
    double _waitsWas;

    /// <summary>The longest tick since <see cref="From"/>, by part, which it was (1: the one it was started in), and the most the share took in one.</summary>
    public double Worst { get; private set; }
    public double WorstShare { get; private set; }
    public int At { get; private set; }
    public string What { get; private set; } = "";

    /// <summary>Each tick since then, whole, ms.</summary>
    public readonly List<double> Each = new();

    /// <summary>The engine's own step in each, ms.</summary>
    public readonly List<double> Steps = new();

    /// <summary>The first few of them, as they are printed.</summary>
    public string First(int ticks = 4) => string.Join(", ", Each.Take(ticks).Select(t => $"{t:F1}"));

    static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;

    public override void _Ready()
    {
        AddChild(new Mark
        {
            Name = "First", ProcessPhysicsPriority = int.MinValue, ProcessPriority = int.MinValue,
            Tick = () => { if (_began != 0 && _work == 0) return; Close(); (_began, _frame) = (Stopwatch.GetTimestamp(), 0); }, // (two ticks before a frame count as one: never one lost)
            Frame = () => { if (_frame == 0) _frame = Stopwatch.GetTimestamp(); },
        });
        AddChild(new Mark
        {
            Name = "Last", ProcessPhysicsPriority = int.MaxValue, ProcessPriority = int.MaxValue,
            Tick = () => _scripts = Stopwatch.GetTimestamp(),
            Frame = () => { if (_began != 0 && _work == 0) _work = Ms(_began, Stopwatch.GetTimestamp()); },
        });
    }

    /// <summary>From this tick on, itself among them.</summary>
    public void From()
    {
        (Worst, WorstShare, At, What, _tick) = (0, 0, 0, "", 0);
        _shareWas = Share?.Invoke() ?? 0;
        _waitsWas = Waits?.Invoke() ?? 0;
        _paused = GC.GetTotalPauseDuration().TotalMilliseconds;
        Each.Clear();
        Steps.Clear();
    }

    void Close()
    {
        if (_began == 0) return;
        _tick++;
        Each.Add(_work);
        Steps.Add(Ms(_scripts, _frame));
        double share = Share?.Invoke() ?? 0;
        (_share, _shareWas) = (share - _shareWas, share);
        WorstShare = Math.Max(WorstShare, _share);
        double paused = GC.GetTotalPauseDuration().TotalMilliseconds, swept = paused - _paused;
        _paused = paused;
        double waits = Waits?.Invoke() ?? 0, waited = waits - _waitsWas;
        _waitsWas = waits;
        if (_work > Worst) (Worst, At, What) = (_work, _tick, $"scripts {Ms(_began, _scripts):F1}, the engine's step {Ms(_scripts, _frame):F1}, the frame {_work - Ms(_began, _frame):F1}; memory swept {swept:F1} of it{(waited > 0.5 ? $", {waited:F1} a wait for a worker" : "")}");
        _work = 0;
    }
}
