using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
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
    readonly Tally _tally;

    public WorkLine(string name, int hands = 1, ThreadPriority priority = ThreadPriority.Normal)
    {
        _tally = Count(name);
        for (int i = 0; i < hands; i++)
            new Thread(() => { while (true) Next(); }) { Name = hands > 1 ? $"{name} {i}" : name, IsBackground = true, Priority = priority }.Start();
    }

    /// <summary>What a line, or a thread of <see cref="Counted"/>'s, has asked of it and not done.</summary>
    sealed class Tally
    {
        public string Name;
        public int Pieces;
    }

    static readonly List<Tally> _tallies = new(); // (a line lasts as long as the process; a counted thread's goes with it)

    static Tally Count(string name)
    {
        var t = new Tally { Name = name };
        lock (_tallies) _tallies.Add(t);
        return t;
    }

    /// <summary>
    /// The lines with a piece asked for or being done and the threads of <see cref="Counted"/>'s that run, by name, or null with none: what the game waits for
    /// as it closes (Wildlife.Shutdown), whatever asked for the work and whether its world is still there.
    /// </summary>
    public static string Busy
    {
        get
        {
            lock (_tallies)
            {
                if (_tallies.All(t => Volatile.Read(ref t.Pieces) == 0)) return null;
                return string.Join(", ", _tallies.Where(t => Volatile.Read(ref t.Pieces) > 0).Select(t => $"{t.Name} {t.Pieces}"));
            }
        }
    }

    /// <summary>A thread with a loop of its own in place of a line, started, and counted with the lines till it ends.</summary>
    public static void Counted(string name, Action run)
    {
        Tally tally = Count(name);
        tally.Pieces = 1;
        new Thread(() =>
        {
            try { run(); }
            finally
            {
                lock (_tallies) _tallies.Remove(tally);
            }
        }) { Name = name, IsBackground = true }.Start();
    }

    public void Ask(Action piece)
    {
        Interlocked.Increment(ref _tally.Pieces);
        _asked.Add(piece);
    }

    /// <summary>One piece waited for and done. A call of its own, never inlined: what it held goes as it returns (a foreach over the queue keeps the last piece while it waits).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Next()
    {
        Action piece = _asked.Take();
        try { piece(); }
        finally { Interlocked.Decrement(ref _tally.Pieces); }
    }
}
