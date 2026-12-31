using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using GalHack.Testing;
using Godot;

namespace Wildlife;

/// <summary>
/// Quitting in a fixed order, so nothing is left running or half-freed when the engine tears
/// itself down. Every way out goes through here: the test, the screenshot harness and closing
/// the game window.
///
/// The prototype starts no threads of its own, but the engine's audio server mixes on its own
/// thread (even headless, where the dummy driver runs one), and a looping stream such as the
/// hovercraft's hum is only retired by that thread on its next mix step after it is stopped.
/// Quitting straight after freeing the scene could leave a live playback on the mixer while the
/// engine shut down, an intermittent crash on exit. Static caches of meshes and materials, and
/// any C# wrappers waiting for the garbage collector, are released here on the main thread too,
/// rather than by the finalizer thread while the engine is half gone.
///
/// The game's other work is on the runtime's thread pool and on lines of its own (<see cref="GalHack.WorkLine"/>), much of it using the engine
/// (images, meshes' bytes, sounds), and asked for by many: closing, the game waits for all of it to end, whoever asked, once the
/// tree is held and nothing new is asked for. A job still at it in the engine's own code as the engine went broke the process.
///
/// The finalizer thread is waited for from a worker while the main loop goes on: it frees dropped
/// engine objects, and some of those frees are handed back to the main thread (the renderer's),
/// so a main thread parked in WaitForPendingFinalizers can wait on a thread that is waiting on it.
/// And whatever else blocks the way out, <see cref="Backstop"/> ends the process in the end.
/// </summary>
public static class Shutdown
{
    /// <summary>How long to let the audio thread retire stopped playbacks: a few mix steps.</summary>
    const double AudioDrainSeconds = 0.25;

    /// <summary>The longest to wait for the finalizer thread before going on without it, seconds.</summary>
    const double FinalizerSeconds = 5;

    /// <summary>The longest to wait for the worlds' worker jobs to end, seconds.</summary>
    const double WorkSeconds = 10;

    /// <summary>A node whose worker jobs must be over before the engine goes: stopped at the quit, and waited for.</summary>
    public interface IWorkers
    {
        void StopWork();
        bool WorkDone { get; }
    }

    /// <summary>The engine goes: the tree is held from then on, whatever else was quieting it (a game making way for another).</summary>
    static bool _closing;

    /// <summary>The engine goes next: what runs on threads of its own, and is no node's, ends itself (once, as the quit begins).</summary>
    public static event Action Closes;

    /// <summary>What runs on another thread or waits its turn to, said for a log; null with nothing.</summary>
    static string Working()
    {
        ThreadPool.GetMaxThreads(out int threads, out _);
        ThreadPool.GetAvailableThreads(out int free, out _);
        long waiting = ThreadPool.PendingWorkItemCount;
        string lines = GalHack.WorkLine.Busy;
        return free < threads || waiting > 0 || lines != null ? $"{threads - free} jobs on the pool and {waiting} waiting; lines: {lines ?? "none"}" : null;
    }

    /// <summary>Stops all sound and every world's worker jobs, waits for the mixer and the jobs to let go, and releases shared resources: a game making way for another.</summary>
    public static Task Quiet(Node anyNode) => Quiet(anyNode, false);

    /// <param name="closing">the engine goes next: all work on other threads is waited for, not the worlds' own only</param>
    static async Task Quiet(Node anyNode, bool closing)
    {
        SceneTree tree = anyNode.GetTree();
        var working = new System.Collections.Generic.List<IWorkers>();
        foreach (Node n in tree.Root.FindChildren("*", "", true, false))
        {
            if (n is IWorkers w)
            {
                w.StopWork();
                working.Add(w);
            }
            switch (n)
            {
                case AudioStreamPlayer p: p.Stop(); break;
                case AudioStreamPlayer2D p: p.Stop(); break;
                case AudioStreamPlayer3D p: p.Stop(); break;
            }
            // What runs only while the tree is held (a parked world's pause, GalHack.Physics.Engine.OwnWorld) must not run while it
            // is held below: it stays off.
            if (n.ProcessMode == Node.ProcessModeEnum.WhenPaused) n.ProcessMode = Node.ProcessModeEnum.Disabled;
        }
        Backstop.Stage("sound stopped");
        // Real time, not frames: headless frames can pass faster than the mixer steps.
        await anyNode.ToSignal(tree.CreateTimer(AudioDrainSeconds, true, false, true), SceneTreeTimer.SignalName.Timeout);
        Backstop.Stage("audio drained");
        long workFrom = Stopwatch.GetTimestamp();
        while (working.Exists(w => !w.WorkDone) && Stopwatch.GetElapsedTime(workFrom).TotalSeconds < WorkSeconds)
            await anyNode.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Backstop.Stage(working.Exists(w => !w.WorkDone) ? "worker jobs still running" : "worker jobs over");
        await anyNode.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        // Nothing runs on with the shared materials once they are gone (the wildlife's fades touched freed ones in the frames waited
        // out below): the tree is held while they go and the runtime collects, as it was after.
        bool paused = tree.Paused;
        tree.Paused = true;
        while (closing && Working() != null && Stopwatch.GetElapsedTime(workFrom).TotalSeconds < WorkSeconds)
            await anyNode.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (closing && Working() is { } still) GD.Print($"closing with work still running on other threads, {WorkSeconds:F0} s after it was told to stop ({still})");
        Backstop.Stage("nothing on other threads");

        MeshBuilder.ReleaseCache();
        CreatureMaterials.Release();
        VeinView.Release();
        Backstop.Stage("caches released");
        // Anything else the scripts dropped is finalized now, while the engine is whole and the
        // main thread waits, instead of racing the engine's own teardown.
        GC.Collect();
        Backstop.Stage("collected, waiting for the finalizer thread");
        Task finalizing = Task.Run(GC.WaitForPendingFinalizers);
        long from = Stopwatch.GetTimestamp();
        while (!finalizing.IsCompleted && Stopwatch.GetElapsedTime(from).TotalSeconds < FinalizerSeconds)
            await anyNode.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Backstop.Stage(finalizing.IsCompleted ? "finalized" : "finalizer thread still busy");
        if (finalizing.IsCompleted) GC.Collect();
        tree.Paused = paused || _closing;
    }

    /// <summary>Quiets everything, then quits with the given exit code (1 in place of 0 where something threw, up to now: <see cref="Thrown"/>). The process ends itself if the engine does not get out.</summary>
    public static async void Quit(Node anyNode, int exitCode = 0)
    {
        SceneTree tree = anyNode.GetTree();
        Backstop.Arm(exitCode);
        // Held first of all, so nothing new begins: a start found on a worker would still land, and its whole world be made and waited for.
        _closing = tree.Paused = true;
        Closes?.Invoke();
        await Quiet(anyNode, true);
        tree.Paused = true; // (the frame the engine quits in runs nothing more on what was released)
        Backstop.Stage("quit asked of the engine");
        tree.Quit(Thrown.Code(exitCode));
    }
}
