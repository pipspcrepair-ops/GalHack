using System;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Game
{
    /// <summary>For <see cref="Slice.Tests.CompiledOnceTest"/>: code of the game's that nothing calls before the test does, one of each sort.</summary>
    static class AheadProbe
    {
        public static bool Woken;

        /// <summary>With a constructor of its own, run as it is first used and no sooner.</summary>
        static class Sleeper
        {
            public static readonly int Half = Wake();
            static int Wake() { Woken = true; return 2; }
        }

        readonly record struct Spot(int X, short Y);

        interface IShape { int Size(int of); }
        sealed class Square : IShape { public int Size(int of) { int sum = 0; for (int i = 0; i < of; i++) sum += of; return sum; } }

        static System.Collections.Generic.IEnumerable<Spot> Spots(int n) { for (int i = 0; i < n; i++) yield return new Spot(i, (short)(i / Sleeper.Half)); }

        /// <summary>A loop, a method behind an interface, an iterator, a dictionary by a struct of the game's own, and a class with a constructor.</summary>
        public static int Use()
        {
            var by = new System.Collections.Generic.Dictionary<Spot, long>();
            foreach (Spot s in Spots(40)) by[s] = s.X;
            IShape shape = new Square();
            return shape.Size(5) + by.Count;
        }
    }
}

namespace Slice.Tests
{

/// <summary>
/// A method with a loop is compiled once, in full, before it first runs, and never a second time in the middle of a tick (T4.10): in whatever is played or tested from source, as it is started
/// (tools/env.ps1), and in a build made to be given out (its own settings, which the project's build writes). A child run with .NET as it comes (--bare) shows that the look can tell the two apart.
/// And all of the game's own code is compiled ahead of its first use, by spare threads as the program starts (<see cref="AheadOfTime"/>), with none of it run.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/CompiledOnceTest.tscn
/// </summary>
public partial class CompiledOnceTest : Node
{
    public override void _Ready()
    {
        SetProcess(false);
        Backstop.Limit(3);
        if (OS.GetCmdlineUserArgs().Contains("--bare"))
        {
            GD.Print($"compiled {CompiledOnce.Times} times");
            Wildlife.Shutdown.Quit(this, 0);
            return;
        }
        Check(CompiledOnce.Holds, $"a method with a busy loop is compiled once, as the game and its tests are started ({CompiledOnce.Times} times)");

        string set = OS.GetEnvironment("DOTNET_TC_QuickJitForLoops");
        OS.SetEnvironment("DOTNET_TC_QuickJitForLoops", "1");
        var said = new Godot.Collections.Array();
        int code = OS.Execute(OS.GetExecutablePath(), ["--headless", "--audio-driver", "Dummy", "--path", ProjectSettings.GlobalizePath("res://"), "res://tests/CompiledOnceTest.tscn", "--", "--bare"], said, readStderr: true);
        OS.SetEnvironment("DOTNET_TC_QuickJitForLoops", set);
        string text = string.Join("", said);
        Check(code == 0 && text.Contains("compiled 2 times"), $"and with .NET as it comes twice, by the same look (exit {code}; {text.Split('\n').FirstOrDefault(l => l.StartsWith("compiled "))?.Trim() ?? "nothing said"})");

        string own = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/Slice.runtimeconfig.json");
        Check(System.IO.File.Exists(own) && System.Text.RegularExpressions.Regex.IsMatch(System.IO.File.ReadAllText(own), "\"System\\.Runtime\\.TieredCompilation\\.QuickJitForLoops\"\\s*:\\s*false"),
            "and the settings the project's build writes for a game given out say the same");
        Ahead();
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    /// <summary>The first use of code that nothing has called compiles nothing on the thread that uses it.</summary>
    static void Ahead()
    {
        AheadOfTime.Begin();
        while (!AheadOfTime.Done) System.Threading.Thread.Sleep(5);
        bool woken = AheadProbe.Woken;
        Check(!AheadOfTime.Said.Contains("REFUSED") && !woken, $"all of the game's own code is compiled ahead of its first use, with none of it refused and none run ({AheadOfTime.Said}{(woken ? "; a static constructor RAN" : "")})");
        int First(Func<int> use)
        {
            long before = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true);
            before = System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true);
            use();
            return (int)(System.Runtime.JitInfo.GetCompiledMethodCount(currentThread: true) - before);
        }
        Func<int> game = AheadProbe.Use, own = Own;
        int left = First(game), mine = First(own);
        Check(left == 0 && AheadProbe.Woken && mine > 0, $"so its first use compiles nothing on the thread that calls it: a loop, a method behind an interface, an iterator, a dictionary by a struct of the game's own ({left} methods; {mine} of a test's own code, which is left out)");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Own() => new System.Collections.Generic.Dictionary<(byte, long, short), sbyte> { [(1, 2, 3)] = 4 }.Count;
}
}
