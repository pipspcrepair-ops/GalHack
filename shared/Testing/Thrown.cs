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
/// So does a limit of the engine's that is full (<see cref="Full"/>): past it things go through each other, and all the engine does is warn, once.
/// </para>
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

    static int _noNumbers;

    /// <summary>How often the engine was handed a direction that is no number, so far: it draws on with none, and warns with its whole call stack each time.</summary>
    public static int NoNumbers => Volatile.Read(ref _noNumbers);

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
        if (code.Contains("the elements must be finite", StringComparison.Ordinal) || rationale.Contains("the elements must be finite", StringComparison.Ordinal)) Interlocked.Increment(ref _noNumbers);
        string said = rationale.Length > 0 ? rationale : code, what = Full(said);
        if (what == null && !function.Contains("ExceptionUtils.", StringComparison.Ordinal)) return;
        what ??= Name(said, scriptBacktraces);
        int times = Times.AddOrUpdate(what, 1, (_, n) => n + 1);
        if (times == 1) Unsaid.Enqueue(what);
        else if (times is 10 or 100 or 1000 or 10000 or 100000) Unsaid.Enqueue($"{times} times now: {what}");
        else return;
        if (Interlocked.Exchange(ref _due, 1) == 0) Callable.From(Say).CallDeferred();
    }

    /// <summary>
    /// "a limit of the physics is full: Jolt Physics body pair cache exceeded capacity and contacts were ignored", or null: what the engine says
    /// when a space has no room for a body, a pair or a contact (project.godot, jolt_physics_3d/limits), its first sentence without whose body it was.
    /// </summary>
    static string Full(string said) =>
        said.Contains("Consider increasing maximum number of", StringComparison.Ordinal) && said.Contains("Jolt Physics", StringComparison.Ordinal)
            ? "a limit of the physics is full: " + Regex.Replace(said.Split(". ", 2)[0], " for '.*$", "") : null;

    static void Say()
    {
        Interlocked.Exchange(ref _due, 0);
        while (Unsaid.TryDequeue(out string what))
            if (char.IsDigit(what[0])) GD.Print($"  ({what})");
            else Checks.Fail(what);
    }

    /// <summary>
    /// "an exception nobody caught: ObjectDisposedException at SurfaceZone.Look, called from ArmsHost.SolidHit (SurfaceZone.Look.cs:105)": from its own text, the engine's and the runtime's frames left out.
    /// One thrown and logged inside the engine's own code has none of ours there: what called into the engine is under it in the engine's backtrace ("under ItemIcons.ctor, called from ...").
    /// </summary>
    static string Name(string text, Godot.Collections.Array<ScriptBacktrace> under)
    {
        var ours = Frame.Matches(text).Select(f => (Method: Method(f.Groups["method"].Value), File: f.Groups["file"].Value, Line: f.Groups["line"].Value)).Where(f => Ours(f.File)).ToList();
        string at = "at", type = text.Split(':', 2)[0].Split('.')[^1].Trim();
        if (ours.Count == 0)
        {
            at = "under";
            ours = (from t in under ?? [] where t != null
                    from i in Enumerable.Range(0, t.GetFrameCount())
                    let file = t.GetFrameFile(i) where Ours(file)
                    select (Method(t.GetFrameFunction(i).Split('(')[0].Split(' ')[^1].Replace('+', '.')), file, t.GetFrameLine(i).ToString())).ToList();
        }
        if (ours.Count == 0) return $"an exception nobody caught: {type}, no code of ours in its stack";
        string first = ours[0].Method, from = ours.Skip(1).Select(f => f.Method).FirstOrDefault(m => m != first);
        return $"an exception nobody caught: {type} {at} {first}{(from == null ? "" : $", called from {from}")} ({ours[0].File.Split('/', '\\')[^1]}:{ours[0].Line})";
    }

    static bool Ours(string file) => file.Length > 0 && !file.StartsWith("/root/", StringComparison.Ordinal) && !file.Contains(".godot");

    static readonly Regex Frame = new(@"^\s*at (?<method>[^\r\n]+?)\([^\r\n]*\) in (?<file>[^\r\n]+?):line (?<line>\d+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    /// <summary>A frame's class and method; for the compiler's own (an iterator, a lambda, a local function) the ones they were written in, without the numbers it gave them.</summary>
    static string Method(string m)
    {
        m = Regex.Replace(m.Replace("..", "."), @"\.MoveNext$|\.<>c(__DisplayClass\w*)?(?=\.)|`\d+|\[[^\]]*\]", "");
        m = Regex.Replace(m, @"<(\w+)>[a-z]__(\w*\|)?\w*", "$1");
        return string.Join('.', m.Split('.').TakeLast(2));
    }
}
