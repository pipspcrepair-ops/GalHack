using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace GalHack;

/// <summary>
/// Hands for work a frame waits for (an edit's chunks drawn again, the ground dug under it): the caller does it itself and a few threads
/// of its own take what they can of it, so the frame waits only for what another hand has begun. They run before the machine's other
/// work: on the thread pool, behind the places being built there, four chunks of 2 ms held a frame 165 ms on the minimum spec's stand-in.
/// </summary>
public static class Crew
{
    /// <summary>Hands besides the caller's: a four-core machine's other cores.</summary>
    const int Hands = 3;

    static readonly BlockingCollection<Action> _asked = new();

    static Crew()
    {
        for (int i = 0; i < Hands; i++)
            new Thread(() =>
            {
                foreach (Action ask in _asked.GetConsumingEnumerable()) ask();
            }) { Name = $"Crew {i}", IsBackground = true, Priority = ThreadPriority.Highest }.Start();
    }

    /// <summary>Runs <paramref name="each"/> for 0 up to <paramref name="count"/>, in any order and on any hand, and returns with all done. Work within it may ask for hands too.</summary>
    public static void Run(int count, Action<int> each)
    {
        if (count == 0) return;
        int next = -1, left = count;
        Exception fault = null;
        var done = new ManualResetEventSlim(false, 0);
        void Help()
        {
            for (int i; (i = Interlocked.Increment(ref next)) < count;)
            {
                try { each(i); }
                catch (Exception e) { fault = e; }
                if (Interlocked.Decrement(ref left) == 0) done.Set();
            }
        }
        for (int i = 0; i < Math.Min(Hands, count - 1); i++) _asked.Add(Help);
        Help();
        // Woken as the last is done. (Turning round and round, it gave its core to whatever else was ready for a whole time slice: a frame
        // with 4 ms to do took 21 on the minimum spec's stand-in.)
        done.Wait();
        if (fault != null) throw new AggregateException(fault);
    }

    /// <summary>A short piece of work for a tick soon to come: done by the next hand free.</summary>
    public static Task<T> Later<T>(Func<T> work)
    {
        var task = new Task<T>(work);
        _asked.Add(task.RunSynchronously);
        return task;
    }

    /// <summary>
    /// The thread that draws the frames runs before all the work no frame waits for (the light flooded again, places built, code compiled
    /// again): level with it, its hands here above both, it shared the one core left by turns, and a frame with 6 ms to do took 15 on the
    /// minimum spec's stand-in.
    /// </summary>
    public static void Lead() => Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
}
