using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

namespace GalHack;

/// <summary>
/// Work done on threads of its own, first asked first done, for as long as the process runs. A thread waiting for its next piece holds
/// nothing of its last: a piece reaches the world it was for, and a world freed (or a whole game left) stayed in memory, held by a
/// thread with nothing to do, until something else was asked of it.
/// </summary>
public sealed class WorkLine
{
    readonly BlockingCollection<Action> _asked = new();

    public WorkLine(string name, int hands = 1, ThreadPriority priority = ThreadPriority.Normal)
    {
        for (int i = 0; i < hands; i++)
            new Thread(() => { while (true) Next(); }) { Name = hands > 1 ? $"{name} {i}" : name, IsBackground = true, Priority = priority }.Start();
    }

    static int _working;

    /// <summary>
    /// No line has a piece asked for or being done, and no thread of <see cref="Counted"/>'s runs: what the game waits for as it closes
    /// (Wildlife.Shutdown), whatever asked for the work and whether its world is still there.
    /// </summary>
    public static bool AllIdle => Volatile.Read(ref _working) == 0;

    /// <summary>A thread with a loop of its own in place of a line, started, and counted with the lines till it ends.</summary>
    public static void Counted(string name, Action run)
    {
        Interlocked.Increment(ref _working);
        new Thread(() =>
        {
            try { run(); }
            finally { Interlocked.Decrement(ref _working); }
        }) { Name = name, IsBackground = true }.Start();
    }

    public void Ask(Action piece)
    {
        Interlocked.Increment(ref _working);
        _asked.Add(piece);
    }

    /// <summary>One piece waited for and done. A call of its own, never inlined: what it held goes as it returns (a foreach over the queue keeps the last piece while it waits).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Next()
    {
        Action piece = _asked.Take();
        try { piece(); }
        finally { Interlocked.Decrement(ref _working); }
    }
}
