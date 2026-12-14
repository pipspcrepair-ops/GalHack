using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Planets.Gen;

/// <summary>
/// Where one world's build time went, part by part (tests print it): each part's wall time, ms, in the order the parts were first
/// timed; a part timed again adds to its total. Parts are named "phase: piece". Any thread may time a part.
/// </summary>
public sealed class BuildTimes
{
    readonly List<(string Part, double Ms)> _parts = new();

    public void Add(string part, double ms)
    {
        lock (_parts)
        {
            int i = _parts.FindIndex(p => p.Part == part);
            if (i >= 0) _parts[i] = (part, _parts[i].Ms + ms);
            else _parts.Add((part, ms));
        }
    }

    public T Time<T>(string part, Func<T> work)
    {
        long started = Stopwatch.GetTimestamp();
        try { return work(); }
        finally { Add(part, Stopwatch.GetElapsedTime(started).TotalMilliseconds); }
    }

    public void Time(string part, Action work) => Time(part, () => { work(); return 0; });

    /// <summary>The parts so far, in order.</summary>
    public IReadOnlyList<(string Part, double Ms)> Parts { get { lock (_parts) return _parts.ToArray(); } }

    /// <summary>A part's total so far, ms (0 if it never ran).</summary>
    public double this[string part] => Parts.FirstOrDefault(p => p.Part == part).Ms;

    public override string ToString() => string.Join(", ", Parts.Select(p => $"{p.Part} {p.Ms / 1000:F2} s"));
}
