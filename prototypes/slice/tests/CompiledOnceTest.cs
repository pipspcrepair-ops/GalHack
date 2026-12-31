using System;
using System.Linq;
using GalHack.Testing;
using Godot;
using Slice.Game;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A method with a loop is compiled once, in full, before it first runs, and never a second time in the middle of a tick (T4.10): in whatever is played or tested from source, as it is started
/// (tools/env.ps1), and in a build made to be given out (its own settings, which the project's build writes). A child run with .NET as it comes (--bare) shows that the look can tell the two apart.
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
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }
}
