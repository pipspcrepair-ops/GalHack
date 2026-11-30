using System;

namespace GalHack.Testing;

/// <summary>
/// A test's own rolls (which star it folds to, which places it picks), drawn from the run's seed so a failing run replays
/// with <c>--seed</c>: never from an unseeded <see cref="Random"/>.
/// </summary>
public static class Rolls
{
    public static Random From(ulong seed) => new((int)(seed % int.MaxValue));
}
