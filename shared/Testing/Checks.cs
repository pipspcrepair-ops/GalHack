using Godot;

namespace GalHack.Testing;

/// <summary>
/// The one <see cref="Check"/> every test scene reports through, with the one set of counters its summary line reads.
/// Lines are always <c>  ok    text</c> and <c>  FAIL  text</c> on standard output: tools\gate.ps1 reads FAIL lines against
/// tools\known-failures.tsv by the text after the FAIL.
/// </summary>
public static class Checks
{
    public static int Passes, Failures, Total;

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

    /// <summary>Counts and prints one failure that has no condition of its own.</summary>
    public static void Fail(string what)
    {
        Failures++;
        GD.Print(Section.Length > 0 ? $"  FAIL  [{Section}] {what}" : "  FAIL  " + what);
    }
}
