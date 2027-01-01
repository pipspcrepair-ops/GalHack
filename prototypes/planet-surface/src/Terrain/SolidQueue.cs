using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;

namespace PlanetSurface.Terrain;

/// <summary>
/// One world's streamed solids, on its ticks (T1.11: what the simulation touches comes in on ticks; only what is drawn comes in on
/// the clock). Every streamed solid (the ground's columns, the far chunks' trees and rocks, the roads' ruins, wrecks and bridges) is
/// asked for on a tick, from the world's interest points' simulation positions, and built on a worker from what stood on that tick.
/// It goes live a fixed number of ticks after it was asked for (<see cref="Lead"/>, or its kind's), in the order asked, at most
/// <see cref="PerTick"/> in a tick in play (<see cref="Loading"/>): so the tick a solid turns up on is the seed's, never the frame rate's, a thread's or the machine's.
/// One nobody wants any more leaves at once with all that was built for it (<see cref="Drop"/>), and what waits behind it moves up.
/// </summary>
public sealed class SolidQueue
{
    /// <summary>
    /// Ticks from a solid's request to the tick it goes live, unless its kind says otherwise (<see cref="Item.Lead"/>): set from the build
    /// latency measured on the minimum spec's stand-in under load (a column's builds: 31 ticks at the most).
    /// </summary>
    public const int Lead = 20;

    /// <summary>
    /// The most solids put live in one tick: a streaming boundary's row can't pile onto one tick. A big one (a tile of ruins) goes live a
    /// part a tick over several (<see cref="Item.Apply"/>), and what is due behind it waits its turn. Two keep up with a flight at the
    /// 70 m/s cap across the columns' grid, every column of a reach's new rows and the far chunks and tiles with them (one fell behind
    /// a flight by more than a lead, and what it was about to fly over had to be put live ahead of its tick).
    /// </summary>
    public const int PerTick = 2;

    /// <summary>A solid asked for: built on a worker, put live on its tick by its owner.</summary>
    public abstract class Item
    {
        /// <summary>The first tick it may go live on: its lead after it was asked for (0: never asked for on a tick).</summary>
        public long Due { get; internal set; }

        /// <summary>Its tick has come and it, or its first part, was put live.</summary>
        internal bool Begun;

        /// <summary>Ticks from its request to its tick: a fixed number for its kind (a slow build is asked for further ahead, with a longer lead).</summary>
        public virtual int Lead => SolidQueue.Lead;

        /// <summary>Its build; null when it needs none (it goes live from what is already known).</summary>
        public Task Building;

        /// <summary>Its build as work the main thread can take on itself while no thread has begun it (a solid wanted now: <see cref="Now"/>).</summary>
        public Work Work;

        /// <summary>Nothing more is done with it: taken back (<see cref="Drop"/>), or put live ahead of its tick (<see cref="Now"/>).</summary>
        public bool Dropped { get; internal set; }

        /// <summary>It was taken back: a build of its own that no thread has begun needn't be done.</summary>
        protected internal virtual void CallOff() { }

        /// <summary>The world it was asked for (ARCHITECTURE.md 1, rule 1): a world freed or rebuilt since passes it over unbuilt.</summary>
        public PlanetSurface.World.Generation.Stamp Of;

        /// <summary>Its build's fault, caught on its tick: it is passed over, reported, and asked for again.</summary>
        public Exception Error { get; internal set; }

        /// <summary>A fault its build kept for itself instead of throwing (a far chunk's job): told on its tick as a thrown one is.</summary>
        protected internal virtual Exception BuildError => null;

        /// <summary>Puts it live, on its tick (main thread): all of it, or its next part (false: more parts to come, on the next ticks).</summary>
        public abstract bool Apply();

        /// <summary>The square of the map it is the ground of, or stands on (x and z, m), told once all of it is live (<see cref="Solid"/>); null for one nothing can stand on.</summary>
        public virtual Rect2? Ground => null;

        /// <summary>
        /// Passed over on its tick, nothing of it put live (or what was, taken out again): its world is gone (<see cref="Of"/>) or its build
        /// faulted (<see cref="Error"/>). Its owner forgets it, so a point still in reach asks for it again, and reports a fault through the
        /// one fault path.
        /// </summary>
        public abstract void Failed();
    }

    /// <summary>
    /// The ground of a square of the map (x and z, m) has just turned solid, or what stands on it has: all of a solid is live now, whichever of its
    /// kinds, or has been moved there (<see cref="Moved"/>). What came to rest there before it did looks again at what is under it.
    /// </summary>
    public event Action<Rect2> Solid;

    /// <summary>A live solid was moved to another copy of its square: that one's ground is solid now.</summary>
    internal void Moved(Rect2 to) => Solid?.Invoke(to);

    /// <summary>
    /// Tests: makes the builds this picks fault as they are asked for (as a worker's build that threw), to prove a fault passes over one
    /// solid on its tick and the world goes on. Null in play.
    /// </summary>
    public Func<Item, bool> FaultBuild;

    void Injected(Item item)
    {
        if (FaultBuild?.Invoke(item) != true) return;
        item.Work = null;
        item.Building = Task.FromException(new InvalidOperationException($"injected build fault: {item}"));
    }

    /// <summary>The solids asked for, by their tick and then the order asked.</summary>
    readonly PriorityQueue<Item, (long Due, long Asked)> _queue = new();
    long _asks;

    /// <summary>The world's ticks since it was set (the one this tick is).</summary>
    public long Tick { get; private set; }

    /// <summary>Solids asked for and not yet live or passed over.</summary>
    public int Pending => _queue.Count;

    // ---- Waits and costs (measurements) ----
    /// <summary>Ticks that waited for a build not finished by its tick, and their time, ms.</summary>
    public int Waits { get; private set; }
    public double WaitWorstMs { get; private set; }
    public double WaitTotalMs { get; private set; }
    /// <summary>What the worst wait was for.</summary>
    public string WorstWaitFor { get; private set; } = "";
    /// <summary>Each item kind's main-thread time putting solids live, ms: the most for one, the total, and how many.</summary>
    public readonly Dictionary<string, (double Worst, double Total, int Count)> Applied = new();
    /// <summary>Each item kind's ticks from request to its build being done (measurements set the leads from these).</summary>
    public readonly Dictionary<string, List<int>> Latency = new();
    /// <summary>The longest garbage collection that paused the process while a solid went live, ms (left out of <see cref="Applied"/>).</summary>
    public double GcInApplyWorstMs { get; private set; }
    /// <summary>The most ticks past its lead a solid was put back by the per-tick cap (a backlog).</summary>
    public int WorstLate { get; private set; }

    public void ResetStats()
    {
        Waits = WorstLate = Hurried = 0;
        GcInApplyWorstMs = 0;
        WaitWorstMs = WaitTotalMs = 0;
        WorstWaitFor = "";
        Applied.Clear();
        Latency.Clear();
    }

    /// <summary>
    /// The world is loading: nothing of it is drawn or played yet (a new game's start, its sleeper not yet able to move), so no frame
    /// has a budget to keep and nothing is reaching for a solid. What is asked for goes live on the next tick, whole, its build waited
    /// for, however many are due then: the leads and the cap a tick are for frames in play. Still on the world's ticks, so the tick each
    /// goes live on is still the seed's.
    /// </summary>
    public bool Loading;

    /// <summary>Asks for a solid on this tick: it goes live on the first tick its lead on with room, in the order asked (loading: the next tick).</summary>
    public void Request(Item item)
    {
        item.Due = Tick + (Loading ? 1 : item.Lead);
        Injected(item);
        _queue.Enqueue(item, (item.Due, _asks++));
        long asked = Tick;
        string kind = item.GetType().Name; // (not the item: a build nobody wants any more would hold it)
        item.Building?.ContinueWith(b => { if (!b.IsCanceled) lock (_late) _late.Add((kind, (int)(Tick - asked))); }, TaskContinuationOptions.ExecuteSynchronously);
    }

    /// <summary>
    /// Takes a solid back (out of reach, its world set again): it leaves the line on this tick, and what was built for it goes with it.
    /// (Only marked, and passed over when its tick came, it held its meshes and a wanted one's turn till then: a sleeper set down in
    /// place after place filled the memory with the ground of places left behind, and waited for the turns of them all.)
    /// </summary>
    public void Drop(Item item)
    {
        if (item.Dropped) return;
        item.Dropped = true;
        _queue.Remove(item, out _, out _);
        item.CallOff();
    }

    readonly List<(string Kind, int Ticks)> _late = new();

    /// <summary>
    /// The world's tick begins: what is due goes live. A build not finished by its tick holds this world's tick until it is: the wait
    /// is here, inside the waiting world's own tick, and no world ever skips a tick, so every world's tick count stays in lockstep with
    /// the rest. (While every world steps on the main thread, the wait holds the frame; once each world's tick is its own job (T2.4,
    /// ARCHITECTURE.md 2b), it holds only that world's.)
    /// </summary>
    public void Step()
    {
        Tick++;
        lock (_late)
        {
            foreach (var (kind, ticks) in _late)
            {
                if (!Latency.TryGetValue(kind, out List<int> list)) Latency[kind] = list = new List<int>();
                list.Add(ticks);
            }
            _late.Clear();
        }
        for (int applied = 0; (Loading || applied < PerTick) && _queue.TryPeek(out Item item, out _) && item.Due <= Tick; applied++)
        {
            if (!item.Begun) WorstLate = Math.Max(WorstLate, (int)(Tick - item.Due));
            item.Begun = true;
            if (Loading) while (!Put(item)) { } // part by part, till all of it is live
            else if (!Put(item)) continue;
            _queue.Remove(item, out _, out _);
        }
    }

    /// <summary>
    /// Puts a solid live now, ahead of its tick (main thread, inside the world's tick): something is about to reach it. Its build is
    /// waited for if it isn't done, all of it goes live, and it leaves the line. The tick this happens on is the simulation's
    /// (where a body is), so it is the seed's too.
    /// </summary>
    public void Now(Item item)
    {
        if (item.Dropped) return;
        if (item.Due == 0) Injected(item); // one never asked for on a tick (wanted now outright)
        while (!Put(item)) { }
        item.Dropped = true;
        _queue.Remove(item, out _, out _);
        Hurried++;
    }

    /// <summary>Solids put live ahead of their tick because something was about to reach them (<see cref="Now"/>).</summary>
    public int Hurried { get; private set; }

    /// <summary>Its build waited for if it isn't done, then it (or its next part) put live; true when all of it is.</summary>
    bool Put(Item item)
    {
        if (item.Building is { IsCompleted: false } building)
        {
            long waited = Stopwatch.GetTimestamp();
            // Built here and now while no thread has begun it: a build at the back of its thread's line isn't waited behind the rest.
            if (item.Work?.Run() != true) ((IAsyncResult)building).AsyncWaitHandle.WaitOne();
            double ms = Stopwatch.GetElapsedTime(waited).TotalMilliseconds;
            Waits++;
            WaitTotalMs += ms;
            if (ms > WaitWorstMs) (WaitWorstMs, WorstWaitFor) = (ms, $"{item} on tick {Tick}, due {item.Due}");
        }
        // Its world gone or its build faulted: passed over, nothing of it put live, the one place every kind is told so.
        item.Error ??= item.Building?.Exception?.GetBaseException() ?? item.BuildError;
        if (!item.Of.Current || item.Error != null)
        {
            item.Failed();
            return true;
        }
        long start = Stopwatch.GetTimestamp();
        TimeSpan paused = GC.GetTotalPauseDuration();
        bool all = item.Apply();
        // (A garbage collection that pauses the process meanwhile is the whole game's, not this solid's: told apart.)
        double gc = (GC.GetTotalPauseDuration() - paused).TotalMilliseconds;
        GcInApplyWorstMs = Math.Max(GcInApplyWorstMs, gc);
        double cost = Stopwatch.GetElapsedTime(start).TotalMilliseconds - gc;
        string kind = item.GetType().Name;
        var (worst, total, count) = Applied.GetValueOrDefault(kind);
        Applied[kind] = (Math.Max(worst, cost), total + cost, count + 1);
        if (all && item.Ground is { } ground) Solid?.Invoke(ground);
        return all;
    }

    // ---- The ground's builds: one thread of their own ----

    /// <summary>A build that whichever comes first does, its thread or the main thread wanting it now: once only.</summary>
    public sealed class Work
    {
        Action _build; // (let go of once it is taken: a thread's line may hold this for long after)
        int _taken;
        readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Work(Action build) => _build = build;

        public Task Task => _done.Task;

        /// <summary>Does it here, unless it was taken already (then false: wait on <see cref="Task"/>).</summary>
        public bool Run()
        {
            if (System.Threading.Interlocked.Exchange(ref _taken, 1) != 0) return false;
            Action build = _build;
            _build = null;
            try
            {
                build();
                _done.SetResult();
            }
            catch (Exception e)
            {
                _done.SetException(e); // told on its tick (Put), never on the thread that built it
            }
            return true;
        }

        /// <summary>Not to be done any more, unless a thread has begun it. Its task then never ends: only for a build nobody else waits for.</summary>
        public void CallOff()
        {
            if (System.Threading.Interlocked.Exchange(ref _taken, 1) == 0) _build = null;
        }
    }

    static readonly GalHack.WorkLine _builds = new("Solid builds");

    /// <summary>
    /// A build on the one thread every world's ground collision is built on, first asked first built: the pool's drawing work can't
    /// hold it up (on the stand-in under load, columns built on the pool waited up to 2.4 s behind it). The build reports its own faults.
    /// </summary>
    public static Work Build(Action build)
    {
        var work = new Work(build);
        _builds.Ask(() => work.Run());
        return work;
    }

    /// <summary>Everything asked for dropped (a world set again): its count of ticks starts over.</summary>
    public void Clear()
    {
        foreach (var (item, _) in _queue.UnorderedItems)
        {
            item.Dropped = true;
            item.CallOff();
        }
        _queue.Clear();
        lock (_late) _late.Clear();
        Tick = 0;
    }
}
