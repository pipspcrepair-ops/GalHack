using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;

namespace Slice;

/// <summary>For a look at what is compiled when (FirstTimesTest): every method the runtime compiles, on which thread, when and how long.</summary>
public sealed class JitNames : EventListener
{
    public readonly record struct Made(DateTime At, long Thread, string Name, double Ms, int Tier, int Size);
    readonly List<Made> _all = new();
    readonly Dictionary<(long, ulong), DateTime> _from = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x10);
    }

    protected override void OnEventWritten(EventWrittenEventArgs e)
    {
        object Of(string name) => e.PayloadNames.IndexOf(name) is >= 0 and var i ? e.Payload[i] : null;
        if (_all == null || e.EventName == null) return;
        if (e.EventName.StartsWith("MethodJittingStarted")) { lock (_all) _from[(e.OSThreadId, Convert.ToUInt64(Of("MethodID")))] = e.TimeStamp; return; }
        if (!e.EventName.StartsWith("MethodLoadVerbose")) return;
        lock (_all)
        {
            var key = (e.OSThreadId, Convert.ToUInt64(Of("MethodID")));
            double ms = _from.Remove(key, out DateTime from) ? (e.TimeStamp - from).TotalMilliseconds : -1;
            _all.Add(new(e.TimeStamp, e.OSThreadId, $"{Of("MethodNamespace")}.{Of("MethodName")}", ms, (int)(Convert.ToUInt32(Of("MethodFlags")) >> 7 & 7), Convert.ToInt32(Of("MethodSize"))));
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern int GetCurrentThreadId();

    /// <summary>What a thread compiled between two moments, the longest first.</summary>
    public List<Made> Between(long thread, DateTime a, DateTime z) { lock (_all) return _all.Where(m => m.Thread == thread && m.At >= a && m.At <= z).OrderByDescending(m => m.Ms).ToList(); }
}
