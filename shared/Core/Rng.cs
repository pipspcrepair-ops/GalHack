using System;
using System.Collections.Generic;

namespace GalHack;

/// <summary>
/// The one hash (ARCHITECTURE.md 4). Every seed, key and noise lattice in the game is made here, from SplitMix64's finaliser,
/// so a seed gives one world on every run and machine. Never <c>string.GetHashCode</c>, which changes every run.
/// </summary>
public static class Hash
{
    /// <summary>The golden-ratio step of SplitMix64.</summary>
    internal const ulong Golden = 0x9E3779B97F4A7C15UL;

    /// <summary>SplitMix64's finaliser: every bit of the input moves about half the output's.</summary>
    public static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>A key from a seed and up to four numbers (a purpose, a cell, an index): one mix, so noise lattices can afford it.</summary>
    public static ulong Of(ulong seed, long a, long b = 0, long c = 0, long d = 0) =>
        Mix(seed ^ (ulong)a * Golden ^ (ulong)b * 0xC2B2AE3D27D4EB4FUL ^ (ulong)c * 0x165667B19E3779F9UL ^ (ulong)d * 0xD6E8FEB86659FD93UL);

    /// <summary>The same key, from numbers that are already 64-bit keys.</summary>
    public static ulong Of(ulong seed, ulong a, ulong b = 0, ulong c = 0, ulong d = 0) => Of(seed, (long)a, (long)b, (long)c, (long)d);

    /// <summary>
    /// The ID of the <paramref name="n"/>-th thing made in play in a world (ARCHITECTURE.md 4): the one way a made-in-play ID is made.
    /// <paramref name="world"/> is the world's base (the game's seed helper gives it for a world's key); a sim with no world is world 0.
    /// </summary>
    public static ulong Made(ulong world, long n) => Of(world, MadeTag, n);

    const long MadeTag = 0x4D414445; // "MADE": made IDs' own stream under a world's base

    /// <summary>A text's key (FNV-1a, mixed).</summary>
    public static ulong Of(string text)
    {
        ulong h = 14695981039346656037UL;
        foreach (char ch in text) h = (h ^ ch) * 1099511628211UL;
        return Mix(h);
    }

    /// <summary>The <paramref name="k"/>-th uniform value in [0, 1) drawn from one key.</summary>
    public static float Unit(ulong key, int k = 0) => Rng.Unit24(Mix(key + (ulong)k * Golden));
}

/// <summary>
/// The one random stream (SplitMix64): our own rather than <see cref="Random"/>, whose sequence .NET doesn't promise to keep.
/// A stream that must come out the same is made from a key (<see cref="Hash.Of(ulong, long, long, long, long)"/>, or a
/// world's seed helper for a persistent roll); a roll nothing remembers (a flash's jitter) may keep its own.
/// </summary>
public sealed class Rng
{
    ulong _state;

    public Rng(ulong seed) => _state = seed;

    /// <summary>A stream for one named purpose under a seed, so adding a roll in one place never shifts another.</summary>
    public static Rng For(ulong seed, string purpose, long index = 0) => new(Hash.Of(seed, Hash.Of(purpose), (ulong)index));

    /// <summary>The next number of a stream kept as a bare key (no allocation).</summary>
    public static ulong Next(ref ulong state) => Hash.Mix(state += Hash.Golden);

    /// <summary>Uniform in [0, 1), from a stream kept as a bare key.</summary>
    public static float Float(ref ulong state) => Unit24(Next(ref state));

    public static float Range(ref ulong state, float min, float max) => min + (max - min) * Float(ref state);

    internal static float Unit24(ulong z) => (z >> 40) * (1f / (1 << 24));

    public ulong Next() => Next(ref _state);

    /// <summary>Uniform in [0, 1).</summary>
    public float Float() => Unit24(Next());

    public float Range(float min, float max) => min + (max - min) * Float();

    public double Range(double min, double max) => min + (max - min) * Float();

    /// <summary>Uniform in a data range: [low, high], or the one value.</summary>
    public float Range(float[] range) => range.Length >= 2 ? Range(range[0], range[1]) : range[0];

    /// <summary>A uniform int in [0, count); 0 when there are none.</summary>
    public int Below(int count) => count <= 1 ? 0 : (int)(Next() % (ulong)count);

    /// <summary>A uniform int in [min, max], both ends included; min when max is below it.</summary>
    public int Between(int min, int max) => max <= min ? min : min + Below(max - min + 1);

    /// <summary>A uniform int in a data range: [low, high], or the one value.</summary>
    public int Between(int[] range) => range.Length >= 2 ? Between(range[0], range[1]) : range[0];

    public bool Chance(float p) => Float() < p;

    /// <summary>Uniform between two values on a log scale.</summary>
    public float Log(float a, float b) => a * MathF.Pow(b / a, Float());

    /// <summary>An exponentially distributed wait with mean 1: the gap between random events.</summary>
    public float Exponential() => -MathF.Log(1f - Float() * 0.999f);

    /// <summary>Uniform in [0, 1), biased towards the ends as <paramref name="extreme"/> goes to 1: wilder proportions.</summary>
    public float Extreme(float extreme)
    {
        float u = Float();
        return u < 0.5f ? 0.5f * MathF.Pow(2f * u, 1f + 2f * extreme) : 1f - 0.5f * MathF.Pow(2f * (1f - u), 1f + 2f * extreme);
    }

    public T Pick<T>(IReadOnlyList<T> items) => items[Below(items.Count)];

    /// <summary>An index drawn by weight, or -1 when no weight is above zero.</summary>
    public int PickWeighted(IReadOnlyList<float> weights)
    {
        float total = 0f;
        foreach (float w in weights) total += MathF.Max(0f, w);
        if (total <= 0f) return -1;
        float roll = Float() * total;
        for (int i = 0; i < weights.Count; i++)
        {
            roll -= MathF.Max(0f, weights[i]);
            if (roll < 0f) return i;
        }
        for (int i = weights.Count - 1; i >= 0; i--)
            if (weights[i] > 0f) return i;
        return -1;
    }

    /// <summary>An item drawn by weight, or any one when no weight is above zero.</summary>
    public T Weighted<T>(IReadOnlyList<T> items, Func<T, float> weight)
    {
        float total = 0f;
        for (int i = 0; i < items.Count; i++) total += MathF.Max(0f, weight(items[i]));
        if (total <= 0f) return Pick(items);
        float roll = Float() * total;
        for (int i = 0; i < items.Count; i++)
        {
            roll -= MathF.Max(0f, weight(items[i]));
            if (roll < 0f) return items[i];
        }
        return items[^1];
    }

    public void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = Below(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>Orders items by a weighted random draw without replacement.</summary>
    public List<T> WeightedOrder<T>(IReadOnlyList<T> items, Func<T, float> weight)
    {
        var pool = new List<T>(items);
        var order = new List<T>(items.Count);
        while (pool.Count > 0)
        {
            var w = new float[pool.Count];
            for (int i = 0; i < pool.Count; i++) w[i] = MathF.Max(0.0001f, weight(pool[i]));
            int k = PickWeighted(w);
            order.Add(pool[k]);
            pool.RemoveAt(k);
        }
        return order;
    }

    /// <summary>An independent stream that draws nothing from this one, so adding a roll in one pass never shifts another.</summary>
    public Rng Fork(string salt) => new(Hash.Of(_state, Hash.Of(salt)));
}
