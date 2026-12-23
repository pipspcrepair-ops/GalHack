using System;
using System.Collections.Concurrent;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// A test's own rolls (which star it folds to, which places it picks), all drawn from the one die a run rolls, its seed
/// (<see cref="Seed"/>), so a failing run replays with <c>--seed</c>: never from an unseeded <see cref="Random"/>, the engine's dice
/// or the clock (tools\test-dice.ps1 names any that is).
/// </summary>
public static class Rolls
{
    /// <summary>
    /// The run's seed: <c>--seed=N</c> (or <c>--seed N</c>), which the queue draws fresh for every run; a run started without one draws
    /// it here, the one place a test run rolls a die of its own. Printed once, before anything is rolled from it.
    /// </summary>
    public static ulong Seed => _seed.Value;
    static readonly Lazy<ulong> _seed = new(Draw);

    static readonly ConcurrentDictionary<string, int> Taken = new();

    public static Random From(ulong seed) => new((int)(seed % int.MaxValue));

    /// <summary>
    /// The dice of one use, by a name of its own: a stream of the run's seed that no other use's rolls shift. Asked for again (a section
    /// that runs for each world), the same name gives its next stream, the same ones in the same order every run of a seed: so ask on
    /// one thread, and hand the dice, or a seed rolled from them, to work on another.
    /// </summary>
    public static Random Of(string use)
    {
        ulong h = 14695981039346656037UL; // FNV-1a: string.GetHashCode differs from process to process
        foreach (char c in use) h = (h ^ c) * 1099511628211UL;
        return From(Mix(Mix(Seed ^ h) + (ulong)Taken.AddOrUpdate(use, 0, (_, n) => n + 1)));
    }

    static ulong Draw()
    {
        string[] args = OS.GetCmdlineUserArgs();
        int at = Array.FindIndex(args, a => a == "--seed" || a.StartsWith("--seed=", StringComparison.Ordinal));
        string given = at < 0 ? null : args[at] != "--seed" ? args[at]["--seed=".Length..] : at + 1 < args.Length ? args[at + 1] : "";
        if (!ulong.TryParse(given, out ulong seed))
        {
            if (given != null) Checks.Fail($"--seed {given}: not a seed (a whole number)");
            seed = (ulong)Random.Shared.NextInt64(1, long.MaxValue);
        }
        GD.Print($"(run seed {seed}: --seed={seed} rolls this run again)");
        return seed;
    }

    static ulong Mix(ulong x)
    {
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
