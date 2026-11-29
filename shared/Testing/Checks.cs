using System;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// The one <see cref="Check"/> every test scene reports through, with the one set of counters its summary line reads.
/// A scene says how its lines look once, from a static field (<c>static readonly bool _shape = Checks.Use(...)</c>), so each
/// scene's output stays as it was: the tools\gate.ps1 gate reads its FAIL lines against tools\known-failures.tsv.
/// </summary>
public static class Checks
{
    /// <summary>Where a failed check's line goes: standard output, the error stream, or both.</summary>
    public enum Sink { Out, Err, Both }

    public static int Passes, Failures, Total;

    /// <summary>A section name shown in brackets after the fail prefix; empty for none.</summary>
    public static string Section = "";

    /// <summary>Runs after each failure's line is printed, for scenes that add context to it.</summary>
    public static Action<string> OnFail;

    /// <summary>While false, checks are shown as "(as it was)" and counted nowhere.</summary>
    public static bool Counting = true;

    static string _ok = "  ok    ";
    static string _fail = "  FAIL  ";
    static Sink _sink;
    static Func<string, bool> _silent;

    /// <summary>Sets a scene's line shapes: the prefix of a passing line (null to print none), of a failing one, and where failures go. Passing lines are kept off the screen, though still counted, for the texts <paramref name="silent"/> accepts.</summary>
    public static bool Use(string ok, string fail, Sink sink = Sink.Out, Func<string, bool> silent = null)
    {
        (_ok, _fail, _sink, _silent) = (ok, fail, sink, silent);
        return true;
    }

    /// <summary>Counts one check and prints its line. Returns <paramref name="ok"/>.</summary>
    public static bool Check(bool ok, string what)
    {
        if (!Counting) { GD.Print($"  (as it was) {what}"); return ok; }
        Total++;
        if (!ok) Fail(what);
        else
        {
            Passes++;
            if (_ok != null && _silent?.Invoke(what) != true) GD.Print(_ok + what);
        }
        return ok;
    }

    /// <summary>Counts and prints one failure that has no condition of its own.</summary>
    public static void Fail(string what)
    {
        Failures++;
        string line = Section.Length > 0 ? $"{_fail}[{Section}] {what}" : _fail + what;
        if (_sink != Sink.Out) GD.PrintErr(line);
        if (_sink != Sink.Err) GD.Print(line);
        OnFail?.Invoke(what);
    }
}
