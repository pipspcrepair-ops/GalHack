using System.Threading;

namespace PlanetSurface.World;

/// <summary>
/// A world's generation (ARCHITECTURE.md 1, rule 1): moved on whenever what holds the world frees it or sets another in its
/// place. A worker job takes <see cref="Now"/> as it starts and drops its result unless that stamp is still
/// <see cref="Stamp.Current"/> when it lands, so nothing made for a world freed or rebuilt meanwhile is put into the one there now.
/// </summary>
public sealed class Generation
{
    int _n;

    /// <summary>The generation as a job starts.</summary>
    public Stamp Now => new(this, Volatile.Read(ref _n));

    /// <summary>The world was freed or rebuilt: every job begun before drops its result.</summary>
    public void Next() => Interlocked.Increment(ref _n);

    /// <summary>A job's stamp. One never taken (the default) is never current, so a job can't skip taking one.</summary>
    public readonly record struct Stamp(Generation Of, int N)
    {
        public bool Current => Of != null && Volatile.Read(ref Of._n) == N;
    }
}
