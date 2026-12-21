using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Slice.Tests;

/// <summary>
/// Where the main thread was when it stopped coming past the frame's markers: each marker (the frame split's edges, the
/// system split's marks) stamps its name and the time, and a watchdog thread looking every 2 ms notes any stretch of more
/// than <see cref="StallMs"/> with no stamp, after which marker it began, how long it lasted, and the garbage collector's
/// pause and collections over it. A stall that no system's time accounts for still names the marker it followed.
/// </summary>
public static class StallWatch
{
    public static double StallMs = 40;
    static volatile string _after = "(start)";
    static long _at = Stopwatch.GetTimestamp();
    static Thread _thread;

    /// <summary>The stalls seen since the last <see cref="Take"/>, oldest first.</summary>
    static readonly ConcurrentQueue<string> Seen = new();

    /// <summary>The main thread is past this marker now.</summary>
    public static void Stamp(string after)
    {
        _after = after;
        Volatile.Write(ref _at, Stopwatch.GetTimestamp());
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    /// <summary>The main thread's id in the operating system (read as it starts the watch, on the main thread).</summary>
    static uint _main;

    public static void Start()
    {
        if (_thread != null) return;
        _main = GetCurrentThreadId();
        _thread = new Thread(Watch) { IsBackground = true, Name = "Stall watch", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// What the main thread was doing in a stall, by the operating system's own word on it, looked at every few ms: on a core, ready
    /// for one and not given it (the other threads had them all), or waiting, and for what; with the process's threads on or
    /// waiting for a core meanwhile, and the main thread's own CPU time over it.
    /// </summary>
    sealed class States
    {
        public readonly System.Collections.Generic.Dictionary<string, int> Main = new();
        public int Samples, Busy;
        public TimeSpan Cpu0 = TimeSpan.MinValue, Cpu1;

        public void Look()
        {
            try
            {
                using Process me = Process.GetCurrentProcess();
                int busy = 0;
                foreach (ProcessThread t in me.Threads)
                {
                    bool on = t.ThreadState is System.Diagnostics.ThreadState.Running or System.Diagnostics.ThreadState.Ready or System.Diagnostics.ThreadState.Standby;
                    if (t.Id != _main)
                    {
                        if (on) busy++;
                        continue;
                    }
                    string state = t.ThreadState == System.Diagnostics.ThreadState.Wait ? "waiting (" + t.WaitReason + ")" : t.ThreadState.ToString().ToLowerInvariant();
                    Main[state] = Main.GetValueOrDefault(state) + 1;
                    if (Cpu0 == TimeSpan.MinValue) Cpu0 = t.TotalProcessorTime;
                    Cpu1 = t.TotalProcessorTime;
                }
                Samples++;
                Busy += busy;
            }
            catch (Exception) { } // (a thread gone as it was read)
        }

        public override string ToString() => Samples == 0 ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"; main thread {string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderByDescending(Main, kv => kv.Value), kv => $"{kv.Key} {kv.Value}"))} of {Samples} looks, its cpu {(Cpu1 - Cpu0).TotalMilliseconds:F0} ms; other threads on or ready for a core {(double)Busy / Samples:F1}");
    }

    /// <summary>The stalls seen since last asked, as one note (empty: none).</summary>
    public static string Take()
    {
        var parts = new System.Collections.Generic.List<string>();
        while (Seen.TryDequeue(out string s)) parts.Add(s);
        return string.Join("; ", parts);
    }

    static void Watch()
    {
        long stalledAt = 0;
        string after = null;
        TimeSpan pause = default;
        int gen0 = 0, gen1 = 0, gen2 = 0;
        States states = null;
        long statesAt = 0;
        States lastStates = null;
        while (true)
        {
            Thread.Sleep(2);
            long at = Volatile.Read(ref _at);
            double since = (Stopwatch.GetTimestamp() - at) * 1000.0 / Stopwatch.Frequency;
            // (Looked at from half the stall's length in, so a stall's own start is seen; a gap that ended starts them over.)
            if (at != statesAt) (states, statesAt) = (null, at);
            if (stalledAt == 0 && since > StallMs * 0.5)
            {
                states ??= new States();
                states.Look();
            }
            if (stalledAt == 0 && since > StallMs)
            {
                // The stall's start: what it followed, and the collector's count so far.
                stalledAt = at;
                after = _after;
                pause = GC.GetTotalPauseDuration();
                (gen0, gen1, gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
            }
            else if (stalledAt != 0 && at == stalledAt) (states ??= new States()).Look();
            else if (stalledAt != 0 && at != stalledAt)
            {
                double ms = (at - stalledAt) * 1000.0 / Stopwatch.Frequency;
                Seen.Enqueue(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{ms:F0} ms after {after} (gc pause {(GC.GetTotalPauseDuration() - pause).TotalMilliseconds:F1} ms, collections {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}{lastStates})"));
                stalledAt = 0;
            }
            if (stalledAt != 0) lastStates = states;
        }
    }
}
