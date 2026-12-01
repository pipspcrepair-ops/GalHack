using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Godot;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The resource mount (src/Boot/ResourceMount.cs) never silently overwrites a file: two folders that put a file at one
/// packed path are refused, the error naming both files and the path.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/MountTest.tscn
/// </summary>
public partial class MountTest : Node
{
    public override void _Ready()
    {
        // Two folders a and b, each holding clash/same.gdshader; their absolute paths stand in for prototypes.
        string dir = ProjectSettings.GlobalizePath("user://mount-test");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        string[] files = { Path.Combine(dir, "a", "clash", "same.gdshader"), Path.Combine(dir, "b", "clash", "same.gdshader") };
        foreach (string f in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, f);
        }
        string pack = Path.Combine(dir, "clash.zip"), said = null;
        try
        {
            using var zip = ZipFile.Open(pack, ZipArchiveMode.Create);
            Boot.ResourceMount.Pack(zip, new[] { (Path.Combine(dir, "a"), "clash"), (Path.Combine(dir, "b"), "clash") });
        }
        catch (InvalidOperationException e) { said = e.Message; }
        // Not refused: the pack is mounted as the game mounts its own, to show what res:// then serves at that path.
        string served = said == null && ProjectSettings.LoadResourcePack(pack, replaceFiles: false) ? Godot.FileAccess.GetFileAsString("res://clash/same.gdshader") : null;
        Check(said != null && files.All(said.Contains) && said.Contains("res://clash/same.gdshader"),
            $"two folders putting a file at one packed path are refused, naming both and the path: {said ?? $"not refused; res://clash/same.gdshader serves {served}, the other file silently gone"}");
        if (said != null) Directory.Delete(dir, true); // a mounted pack stays open, so an unrefused run's folder goes on the next run
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }
}
