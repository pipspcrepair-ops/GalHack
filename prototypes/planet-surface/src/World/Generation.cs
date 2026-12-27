using System;
using System.Threading;
using System.Threading.Tasks;

namespace PlanetSurface.World;

/// <summary>
/// A world's generation (ARCHITECTURE.md 1, rule 1): moved on whenever what holds the world frees it or sets another in its
/// place. A worker job takes <see cref="Now"/> as it starts and drops its result unless that stamp is still
/// <see cref="Stamp.Current"/> when it lands, so nothing made for a world freed or rebuilt meanwhile is put into the one there now.
///
/// <para>It is the world's worker scope too: a job the world starts through <see cref="Run{T}"/> is counted till it ends and
/// takes the world's token. <see cref="Stop"/> cancels them as the world goes, and the world is let go of once they are all
/// over (<see cref="Idle"/>), so no worker reaches a world, or the engine, that is gone.</para>
/// </summary>
public sealed class Generation
{
    int _n, _running;
    readonly CancellationTokenSource _stop = new();

    /// <summary>The generation as a job starts.</summary>
    public Stamp Now => new(this, Volatile.Read(ref _n));

    /// <summary>The world was freed or rebuilt: every job begun before drops its result.</summary>
    public void Next() => Interlocked.Increment(ref _n);

    /// <summary>
    /// A job of the world's on a worker (the default pool, or the scheduler given), counted till it ends, whether it ran, threw
    /// or was cancelled before it began. It is handed the world's token, cancelled once the world goes.
    /// </summary>
    public Task<T> Run<T>(Func<CancellationToken, T> job, TaskScheduler on = null)
    {
        CancellationToken token = _stop.Token;
        Interlocked.Increment(ref _running);
        Task<T> task = Task.Factory.StartNew(() => job(token), token, TaskCreationOptions.None, on ?? TaskScheduler.Default);
        task.ContinueWith(_ => Interlocked.Decrement(ref _running), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }

    /// <summary>A job of the world's with no result, as <see cref="Run{T}"/>.</summary>
    public Task Run(Action<CancellationToken> job, TaskScheduler on = null) => Run(token =>
    {
        job(token);
        return true;
    }, on);

    /// <summary>
    /// A job of the world's on a line of its own threads, counted till it ends as <see cref="Run{T}(Func{CancellationToken, T}, TaskScheduler)"/>:
    /// one whose world has gone by its turn is cancelled unbegun, and one that throws faults its task and the line goes on.
    /// </summary>
    public Task<T> Run<T>(Func<CancellationToken, T> job, GalHack.WorkLine on)
    {
        CancellationToken token = _stop.Token;
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref _running);
        on.Ask(() =>
        {
            try
            {
                if (token.IsCancellationRequested) done.SetCanceled(token);
                else done.SetResult(job(token));
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        });
        return done.Task;
    }

    /// <summary>The world goes: every job begun drops its result, and is cancelled.</summary>
    public void Stop()
    {
        Next();
        _stop.Cancel();
    }

    /// <summary>No job of the world's is running or waiting to.</summary>
    public bool Idle => Volatile.Read(ref _running) == 0;

    /// <summary>A job's stamp. One never taken (the default) is never current, so a job can't skip taking one.</summary>
    public readonly record struct Stamp(Generation Of, int N)
    {
        public bool Current => Of != null && Volatile.Read(ref Of._n) == N;
    }
}
