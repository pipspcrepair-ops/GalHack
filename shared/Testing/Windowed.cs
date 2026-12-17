using System.Collections.Concurrent;
using System.Diagnostics;
using Godot;

namespace GalHack.Testing;

/// <summary>
/// A gate scene that needs drawn frames in a headless run: headless runs draw nothing, so the scene starts itself again in a
/// window, with the same arguments (and the sound off, as the queue runs Godot), passes on what it prints and its exit code.
/// </summary>
public static class Windowed
{
    /// <summary>
    /// In a headless run, starts this scene again in a window, passes on what it prints and returns its exit code (1 if it ran
    /// too long). Returns null when already windowed: the caller does the work itself.
    /// </summary>
    public static int? Relaunch(Node scene, int timeoutSeconds = 400)
    {
        if (DisplayServer.GetName() != "headless") return null;
        var start = new ProcessStartInfo(OS.GetExecutablePath())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string a in new[] { "--audio-driver", "Dummy", "--path", ProjectSettings.GlobalizePath("res://"), scene.SceneFilePath, "--" })
            start.ArgumentList.Add(a);
        foreach (string a in OS.GetCmdlineUserArgs()) start.ArgumentList.Add(a);
        var lines = new ConcurrentQueue<string>();
        using var process = Process.Start(start);
        if (process == null)
        {
            GD.Print("FAIL  could not start the windowed run");
            return 1;
        }
        process.OutputDataReceived += (_, e) => { if (e.Data != null) lines.Enqueue(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null && (e.Data.Contains("ERROR") || e.Data.Contains("FAIL"))) lines.Enqueue(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        bool done = process.WaitForExit(timeoutSeconds * 1000);
        if (!done) process.Kill(entireProcessTree: true);
        process.WaitForExit();
        while (lines.TryDequeue(out string line)) GD.Print(line);
        if (!done)
        {
            GD.Print($"FAIL  the windowed run took over {timeoutSeconds} s");
            return 1;
        }
        return process.ExitCode;
    }
}
