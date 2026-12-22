using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// An exception nobody caught fails the test it happened in (U1). The engine catches what a script lets out of a callback, logs it and
/// goes on, so a run could throw thousands of times and pass. This hears that log, in every scene under res://tests, with nothing for a
/// scene to do or forget: it starts with the assembly. In play it isn't there. A fault the game does catch is <see cref="Checks.Fault"/>'s.
/// <para>
/// One FAIL line for each kind of exception and the place in our own code it came out of, however often it comes; then a plain line at the
/// tenth, hundredth and so on. The line holds no number that changes from run to run but the source line, at its end, so
/// tools\known-failures.tsv can name it by the exception and the two methods.
/// </para>
/// </summary>
public partial class Thrown : Logger
{
    static readonly ConcurrentDictionary<string, int> Times = new();
    static readonly ConcurrentQueue<string> Unsaid = new();
    static int _due;

    /// <summary>How many exceptions nobody caught, so far.</summary>
    public static int Count => Times.Values.Sum();

    /// <summary>The exit code of a run that would end with this one: a run that threw never ends with 0.</summary>
    public static int Code(int exitCode) => exitCode == 0 && !Times.IsEmpty ? 1 : exitCode;

    [ModuleInitializer]
    internal static void Listen()
    {
        if (OS.GetCmdlineArgs().Any(a => a.StartsWith("res://tests/", StringComparison.Ordinal))) OS.AddLogger(new Thrown());
    }

    /// <summary>Any thread, inside the engine's own logging: nothing is printed from here.</summary>
    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        if (!function.Contains("ExceptionUtils.", StringComparison.Ordinal)) return;
        string what = Name(rationale.Length > 0 ? rationale : code);
        int times = Times.AddOrUpdate(what, 1, (_, n) => n + 1);
        if (times == 1) Unsaid.Enqueue(what);
        else if (times is 10 or 100 or 1000 or 10000 or 100000) Unsaid.Enqueue($"{times} times now: {what}");
        else return;
        if (Interlocked.Exchange(ref _due, 1) == 0) Callable.From(Say).CallDeferred();
    }

    static void Say()
    {
        Interlocked.Exchange(ref _due, 0);
        while (Unsaid.TryDequeue(out string what))
            if (char.IsDigit(what[0])) GD.Print($"  ({what})");
            else Checks.Fail(what);
    }

    /// <summary>"an exception nobody caught: ObjectDisposedException at SurfaceZone.Look, called from ArmsHost.SolidHit (SurfaceZone.Look.cs:105)": from its own text, the engine's and the runtime's frames left out.</summary>
    static string Name(string text)
    {
        var ours = Frame.Matches(text).Where(f => !f.Groups["file"].Value.StartsWith("/root/", StringComparison.Ordinal) && !f.Groups["file"].Value.Contains(".godot")).ToList();
        string type = text.Split(':', 2)[0].Split('.')[^1].Trim();
        if (ours.Count == 0) return $"an exception nobody caught: {type}, no code of ours in its stack";
        string at = Method(ours[0]), from = ours.Skip(1).Select(Method).FirstOrDefault(m => m != at);
        return $"an exception nobody caught: {type} at {at}{(from == null ? "" : $", called from {from}")} ({ours[0].Groups["file"].Value.Split('/', '\\')[^1]}:{ours[0].Groups["line"].Value})";
    }

    static readonly Regex Frame = new(@"^\s*at (?<method>[^\r\n]+?)\([^\r\n]*\) in (?<file>[^\r\n]+?):line (?<line>\d+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>A frame's class and method; for the compiler's own (an iterator, a lambda, a local function) the ones they were written in, without the numbers it gave them.</summary>
    static string Method(Match frame)
    {
        string m = Regex.Replace(frame.Groups["method"].Value, @"\.MoveNext$|\.<>c(__DisplayClass\w*)?(?=\.)|`\d+|\[[^\]]*\]", "");
        m = Regex.Replace(m, @"<(\w+)>[a-z]__(\w*\|)?\w*", "$1");
        return string.Join('.', m.Split('.').TakeLast(2));
    }
}
