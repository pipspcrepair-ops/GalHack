using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// The one way a test or screenshot run ends itself when the orderly way doesn't come: a run past its time limit
/// (<see cref="Limit"/>), or one told to quit whose engine never gets out (<see cref="Arm"/>). One background thread waits for
/// the earliest deadline set and then ends the process through TerminateProcess with that deadline's exit code. None of the
/// runtime's shutdown runs (Environment.Exit from a side thread, while the main thread was still in managed code, crashed the
/// runtime with 0xC0000602 instead of quitting with the code), and a main thread held by a long check can't stop it (a scene
/// timer can't fire then). It is the process ending itself, no other process is touched. <see cref="Stage"/> notes how far
/// the run got, so a hang says where.
/// </summary>
public static class Backstop
{
    /// <summary>How long after quit is asked for the process has to be gone: a long teardown of a big world takes a few seconds.</summary>
    public const double Seconds = 25;

    static readonly object Due = new();
    static long _due = long.MaxValue; // the earliest deadline set, a Stopwatch timestamp
    static int _code;
    static Func<string> _say;
    static Thread _thread;
    static volatile string _stage = "not started";

    /// <summary>Notes the last step reached (read only when the backstop fires).</summary>
    public static void Stage(string stage) => _stage = stage;

    [DllImport("kernel32.dll")]
    static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(nint process, uint exitCode);

    /// <summary>The run's wall-clock time limit: still going after <paramref name="minutes"/>, it prints a FAIL line (with what
    /// <paramref name="where"/> says, if given) and ends itself with exit code 1.</summary>
    public static void Limit(double minutes, Func<string> where = null) =>
        Set(minutes * 60, 1, () => $"FAIL  the run took over {minutes:0.##} minutes: watchdog (last step reached: {_stage}{(where == null ? "" : "; " + where())})");

    /// <summary>Asks the engine to quit with this exit code (1 in place of 0 where something threw: <see cref="Thrown"/>), and arms the countdown to the process ending itself if it does not.</summary>
    public static void Quit(Node anyNode, int exitCode = 0)
    {
        exitCode = Thrown.Code(exitCode);
        Stage("quit asked of the engine");
        Arm(exitCode);
        anyNode.GetTree().Quit(exitCode);
    }

    /// <summary>Quit is asked with this exit code: the process ends itself with it after <see cref="Seconds"/> if it is still here.</summary>
    public static void Arm(int exitCode = 0) =>
        Set(Seconds, exitCode, () => $"quit backstop: still running {Seconds:F0} s after quit was asked for (last step reached: {_stage}); the process ends itself with code {exitCode}");

    /// <summary>Sets a deadline <paramref name="seconds"/> from now, kept only if it is the earliest; starts the one waiting thread.</summary>
    static void Set(double seconds, int exitCode, Func<string> say)
    {
        lock (Due)
        {
            long due = Stopwatch.GetTimestamp() + (long)(seconds * Stopwatch.Frequency);
            if (due >= _due) return;
            (_due, _code, _say) = (due, exitCode, say);
            if (_thread == null) (_thread = new Thread(Wait) { IsBackground = true, Name = "Backstop" }).Start();
            Monitor.PulseAll(Due);
        }
    }

    static void Wait()
    {
        int code;
        Func<string> say;
        lock (Due)
        {
            for (long left; (left = _due - Stopwatch.GetTimestamp()) > 0;)
                Monitor.Wait(Due, TimeSpan.FromSeconds(Math.Min((double)left / Stopwatch.Frequency, 3600)));
            (code, say) = (_code, _say);
        }
        try { Console.Out.WriteLine(say()); Console.Out.Flush(); } catch { }
        try
        {
            if (OperatingSystem.IsWindows() && TerminateProcess(GetCurrentProcess(), (uint)code)) return;
        }
        catch { }
        try { OS.Kill(OS.GetProcessId()); } catch { }
        try { Process.GetCurrentProcess().Kill(); } catch { }
    }
}
