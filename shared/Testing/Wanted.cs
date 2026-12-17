using System.Collections.Generic;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// Something a check needs that a roll may not have (a lake in reach, a second moon, a town that could be seated). The check
/// rolls again while it lacks it, up to its tries (<see cref="Again"/>); every roll that lacked it is noted by what it was (its
/// world and seed), and once the tries are spent with it never found the check fails, printing them all. Never a quiet pass
/// (ARCHITECTURE.md 9).
/// </summary>
public sealed class Wanted(string what, int tries = 1)
{
    readonly List<string> _lacked = new();

    /// <summary>How many rolls had it.</summary>
    public int Found { get; private set; }

    /// <summary>Another roll is due: none has had it yet and tries are left.</summary>
    public bool Again => Found == 0 && _lacked.Count < tries;

    /// <summary>This roll has it.</summary>
    public void Have() => Found++;

    /// <summary>This roll (named by its world and seed) lacks it: noted, and a failure once the tries are spent with it never found.</summary>
    public void Lacked(string roll)
    {
        _lacked.Add(roll);
        if (Found == 0 && _lacked.Count >= tries) Checks.Fail($"nothing to test: no {what} on {_lacked.Count} roll(s) ({string.Join("; ", _lacked)})");
        else GD.Print($"  (no {what} on {roll}: {(Found > 0 ? "another roll had it" : "rolled again")})");
    }
}
