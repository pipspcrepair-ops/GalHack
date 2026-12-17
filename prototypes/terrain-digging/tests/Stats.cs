using System;

namespace TerrainDigging;

/// <summary>Running average and maximum of a timing.</summary>
public sealed class Stats
{
    double _total;

    public int Count { get; private set; }
    public double Max { get; private set; }
    public double Average => Count == 0 ? 0 : _total / Count;

    public void Add(double value)
    {
        Count++;
        _total += value;
        Max = Math.Max(Max, value);
    }
}
