using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// The one <see cref="Check"/> every test scene reports through, with the one set of counters its summary line reads.
/// Lines are always <c>  ok    text</c> and <c>  FAIL  text</c> on standard output: tools\gate.ps1 reads FAIL lines against
/// tools\known-failures.tsv by the text after the FAIL.
/// </summary>
public static class Checks
{
    public static int Passes, Failures, Total, Looks;

    /// <summary>A section name shown in brackets before a failure's text; empty for none.</summary>
    public static string Section = "";

    /// <summary>Counts one check and prints its line. Returns <paramref name="ok"/>.</summary>
    public static bool Check(bool ok, string what)
    {
        Total++;
        if (ok) { Passes++; GD.Print("  ok    " + what); }
        else Fail(what);
        return ok;
    }

    /// <summary>
    /// Counts one look check and prints its line: <c>  ok    text</c>, or <c>  LOOK  text</c> where it misses (owner, 14 Dec: seating is
    /// "good enough"). A look never fails a test; the hard rules (overlap, floating, z-fighting, refusals) are <see cref="Check"/>s.
    /// </summary>
    public static bool Look(bool ok, string what)
    {
        Total++;
        if (ok) Passes++;
        else Interlocked.Increment(ref Looks);
        GD.Print((ok ? "  ok    " : "  LOOK  ") + what);
        return ok;
    }

    /// <summary>Counts and prints one failure that has no condition of its own (any thread).</summary>
    public static void Fail(string what)
    {
        int n = Interlocked.Increment(ref Failures);
        GD.Print(Section.Length > 0 ? $"  FAIL  [{Section}] {what}" : "  FAIL  " + what);
        Picture(n);
    }

    /// <summary>The folder a run with a window saves its pictures of what fails in (tools\test.ps1 -Window); null without one.</summary>
    public static string FailShots => System.Environment.GetEnvironmentVariable("GALHACK_FAIL_SHOTS") is { Length: > 0 } to && DisplayServer.GetName() != "headless" ? to : null;

    /// <summary>
    /// In a run with a window (tools\test.ps1 -Window, a failure replayed to be looked at), what the screen shows as a check fails:
    /// fail-1.png, the first six failures of a run.
    /// </summary>
    static void Picture(int n)
    {
        if (n <= 6) Shot($"fail-{n}");
    }

    /// <summary>What the screen shows now, saved as <paramref name="name"/>.png beside the failures' pictures (<see cref="FailShots"/>); nothing in a run without a window.</summary>
    public static void Shot(string name)
    {
        if (FailShots is not { } to || OS.GetThreadCallerId() != OS.GetMainThreadId() || Engine.GetMainLoop() is not SceneTree { Root: { } view }) return;
        view.GetTexture().GetImage().SavePng($"{to}/{name}.png");
        GD.Print($"  (picture: {to}/{name}.png)");
    }

    static readonly HashSet<string> Heard = new();
    static string _plant;

    /// <summary>The faults a test planted (<see cref="Plant"/>) and heard, by their lines.</summary>
    public static readonly List<string> Planted = new();

    /// <summary>
    /// The one way a fault in the game's own work is reported, from any thread (a generator, mesher, planner or search that
    /// threw; ARCHITECTURE.md 8): one line naming the world it was for and its seed, once however often the same fault comes. It
    /// is logged with its stack, which is all it does in play; in a test run it is a failure, so a generator bug never passes as
    /// a bare room or a missing place. Its site keeps the thing it was making as it was.
    /// </summary>
    public static void Fault(string world, ulong seed, string what, Exception e)
    {
        Exception cause = e.GetBaseException();
        string line = $"fault on {world}, seed {seed}: {what}: {cause.GetType().Name}: {cause.Message.ReplaceLineEndings(" ")}";
        lock (Heard)
        {
            if (!Heard.Add(line)) return;
            if (_plant != null && line.Contains(_plant, StringComparison.Ordinal))
            {
                Planted.Add(line);
                GD.Print("  (the planted fault, heard: " + line + ")");
                return;
            }
        }
        GD.PushError($"{line}\n{e}");
        Fail(line);
    }

    /// <summary>A test plants a fault: one whose line holds this text is heard into <see cref="Planted"/>, not failed.</summary>
    public static void Plant(string text)
    {
        lock (Heard) _plant = text;
    }
}
