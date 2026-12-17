using System;
using System.Diagnostics;
using Godot;

namespace Slice.Game;

/// <summary>
/// Keeps the garbage collector's pauses short and out of the way while the world streams. Left alone, .NET lets tens
/// of megabytes of young objects pile up on this kind of machine and then stops every thread to copy the half still
/// alive: 40 to 60 ms, a visible hitch every couple of seconds on a road. So the young objects are collected before
/// that, in the first frame with room left for its pause (<see cref="Room"/>, the frame pacer's) that has done no more than the usual
/// frame has (what allocates most in a frame costs it most too: a block placed, drawn again and then collected after was three
/// bills in one), or at once once far past it.
/// In a firefight's breakages a pause by 8 to 20 MB was 2 to 9 ms; the runtime's own at 48 to 64 MB, 12 to 36 ms.
/// </summary>
public partial class GcPacer : Node
{
    /// <summary>Allocated at least this many bytes (every thread) since the last collection: the first frame with room for its pause collects.</summary>
    public long LeastBytes = 8L * 1024 * 1024;

    /// <summary>
    /// Past this many, it collects whatever room there is, in the first frame that does no more than the usual, and past half as many
    /// again whatever the frame: well under the runtime's own young budget (48 MB on the owner's machine),
    /// which would otherwise collect first, at any moment, and pause 12 to 36 ms (a firefight's breakages).
    /// </summary>
    public long MostBytes = 16L * 1024 * 1024;

    /// <summary>The room left in this frame for work that can wait, ms (none given: always room).</summary>
    public Func<double> Room;

    /// <summary>A collection's pause a megabyte allocated since the last, ms (eased): what this frame's would take.</summary>
    public double PausePerMb { get; private set; } = 0.1;

    long _last;
    int _count;

    /// <summary>When this frame's first tick or step began, and what the frames before it had done by this node's turn, the last of all (ms, eased).</summary>
    long _begun;
    double _usual;

    public GcPacer() => ProcessPriority = 999_000;

    public override void _EnterTree()
    {
        GetTree().PhysicsFrame += Begin;
        GetTree().ProcessFrame += Begin;
    }

    public override void _ExitTree()
    {
        GetTree().PhysicsFrame -= Begin;
        GetTree().ProcessFrame -= Begin;
    }

    void Begin()
    {
        if (_begun == 0) _begun = Stopwatch.GetTimestamp();
    }

    int _fullAtDone;
    long _done = -1;
    double _runningSince;

    /// <summary>
    /// A full (generation 2) collection started and not yet over: more started than had been when the last one finished.
    /// (After 2 s it counts as over whatever the count says: two finishing between looks would otherwise hold it for good.)
    /// </summary>
    bool FullRunning()
    {
        long done = Math.Max(GC.GetGCMemoryInfo(GCKind.Background).Index, GC.GetGCMemoryInfo(GCKind.FullBlocking).Index);
        int started = GC.CollectionCount(2);
        double now = Time.GetTicksMsec() / 1000.0;
        if (done != _done)
        {
            _done = done;
            _fullAtDone = started;
        }
        if (started <= _fullAtDone) { _runningSince = 0; return false; }
        if (_runningSince == 0) _runningSince = now;
        if (now - _runningSince < 2.0) return true;
        _fullAtDone = started;
        _runningSince = 0;
        return false;
    }

    /// <summary>The frame a freed world's full collection is due on (the most there is: none due).</summary>
    ulong _fullDue = ulong.MaxValue;

    /// <summary>
    /// A world was freed: one full collection in the background, a couple of frames on once its nodes are gone, so its managed
    /// memory (and the engine's that its finalizers hold) goes back. Young collections alone never reach it, and a blocking
    /// one took 392 to 609 ms (ARCHITECTURE.md 2b).
    /// </summary>
    public void WorldFreed() => _fullDue = Engine.GetProcessFrames() + 2;

    public override void _Process(double delta)
    {
        double done = _begun == 0 ? 0 : Stopwatch.GetElapsedTime(_begun).TotalMilliseconds;
        _begun = 0;
        bool busy = done > _usual + 1.0;
        _usual += (done - _usual) * 0.05;
        if (Engine.GetProcessFrames() >= _fullDue && !FullRunning())
        {
            _fullDue = ulong.MaxValue;
            GC.Collect(2, GCCollectionMode.Forced, blocking: false, compacting: false);
            return;
        }
        // Counted from the last collection, the runtime's own too.
        if (GC.CollectionCount(0) != _count) (_count, _last) = (GC.CollectionCount(0), GC.GetTotalAllocatedBytes(false));
        long since = GC.GetTotalAllocatedBytes(false) - _last;
        if (since < LeastBytes) return;
        double mb = since / 1048576.0;
        if (since < MostBytes && Room != null && mb * PausePerMb > Room()) return;
        if (since < MostBytes * 3 / 2 && busy) return;
        // Never while a full collection runs in the background: a forced collection then waits for it, 50 to 100 ms on the
        // main thread with only a few of them counted as pause (the city's unexplained hitches, caught after this node).
        if (FullRunning()) return;
        TimeSpan before = GC.GetTotalPauseDuration();
        GC.Collect(0, GCCollectionMode.Forced, blocking: true, compacting: false);
        PausePerMb += ((GC.GetTotalPauseDuration() - before).TotalMilliseconds / mb - PausePerMb) * 0.3;
        _count = GC.CollectionCount(0);
        _last = GC.GetTotalAllocatedBytes(false);
    }
}
