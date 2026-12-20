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

    public void Ask(Action piece) => _asked.Add(piece);

    /// <summary>One piece waited for and done. A call of its own, never inlined: what it held goes as it returns (a foreach over the queue keeps the last piece while it waits).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Next() => _asked.Take()();
}
