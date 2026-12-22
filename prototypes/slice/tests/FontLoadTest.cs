using System;
using System.Collections.Generic;
using System.IO;
using DiegeticUi.Theme;
using Godot;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The game's own faces always draw (root-fix-tasks.md, T3.4: "The game's fonts sometimes don't load"): after a start, each of the
/// theme's faces holds a real face of its own file, measures text unlike Godot's plain fallback, and a font that can't be read throws
/// with its path (and, in a run, stops it) rather than falling back quietly.
///
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/FontLoadTest.tscn -Window [-Extra '--shots=DIR' (a picture of the start)]
/// -- --fontroot=res://nowhere: the red run, the fonts taken away: the run must stop, naming the first path (exit 1).
/// </summary>
public partial class FontLoadTest : FocusScene
{
    protected override double WatchdogMinutes => 5;

    protected override IEnumerable<int> Scenario()
    {
        if (Arg("fontroot") is { } gone) UiTheme.FontRoot = gone; // the fonts taken away: the first face asked for stops the run
        foreach (int x in Begin()) yield return x;
        foreach (int x in Play.Drive.Wait(60)) yield return x;

        Font plain = ThemeDB.FallbackFont;
        string sample = "Hull 100  Oxygen 21%";
        const string sample2 = "WQmwiIl 0123456789 {}";
        float plainWidth = plain.GetStringSize(sample, HorizontalAlignment.Left, -1, 26).X, plainWidth2 = plain.GetStringSize(sample2, HorizontalAlignment.Left, -1, 26).X;
        var faces = new (string Name, Func<Font> Get)[]
        {
            ("Display", () => UiTheme.Display), ("Label", () => UiTheme.Label), ("Heavy", () => UiTheme.Heavy), ("Body", () => UiTheme.Body),
            ("Mono", () => UiTheme.Mono), ("Display3D", () => UiTheme.Display3D), ("Label3D", () => UiTheme.Label3D),
        };
        var drawn = new List<string>();
        var wrong = new List<string>();
        foreach (var (name, get) in faces)
        {
            Font f = get();
            float w = f.GetStringSize(sample, HorizontalAlignment.Left, -1, 26).X;
            float w2 = f.GetStringSize(sample2, HorizontalAlignment.Left, -1, 26).X;
            FontFile file = f as FontFile ?? (f as FontVariation)?.BaseFont as FontFile;
            if (file == null || file.GetFaceCount() < 1 || file.Data.Length < 1000 || (Math.Abs(w - plainWidth) < 0.5f && Math.Abs(w2 - plainWidth2) < 0.5f)) wrong.Add($"{name} (width {w:F1} against the plain face's {plainWidth:F1})");
            else drawn.Add($"{name} {file.GetFontName()} {w:F0}");
        }
        Check(wrong.Count == 0, $"each of the theme's {faces.Length} faces holds its own file's face and measures text unlike Godot's plain face ({string.Join("; ", drawn)}){(wrong.Count == 0 ? "" : ": plain or empty: " + string.Join(", ", wrong))}");

        // Another run starting in this user folder clears the packs of runs that ended, never a running game's, however old it is: Godot
        // opens the pack afresh for each file it reads, so a pack cleared under a running game fails every font and shader read after.
        string pack = Slice.Boot.ResourceMount.PackPath;
        string folder = Path.GetDirectoryName(pack);
        string ended = Path.Combine(folder, "mounted-2000000000.zip");
        File.WriteAllText(ended, "x");
        File.SetLastWriteTimeUtc(ended, DateTime.UtcNow.AddHours(-3));
        File.SetLastWriteTimeUtc(pack, DateTime.UtcNow.AddHours(-3)); // this run's pack, three hours into a long session
        Slice.Boot.ResourceMount.ClearEnded(folder);
        string readBack = null;
        try { readBack = $"{UiTheme.LoadFont("res://fonts/Oxanium/Oxanium-Variable.ttf").GetFontName()}"; } catch (Exception e) { readBack = "threw: " + e.Message; }
        Check(File.Exists(pack) && !File.Exists(ended) && readBack == "Oxanium ExtraLight",
            $"a run starting clears the packs of ended runs and leaves a running game's, three hours old or not (own pack {(File.Exists(pack) ? "kept" : "CLEARED")}, ended run's {(File.Exists(ended) ? "kept" : "cleared")}; a font read after: {readBack})");
        File.SetLastWriteTimeUtc(pack, DateTime.UtcNow);

        // An ended run's number can be a process of Windows' own by now, which says nothing of itself: starting goes on, that pack left
        // for a later start. (Number 4 is always the System process; in a folder of its own, or it would stop other runs starting here.)
        string apart = Path.Combine(folder, $"clear-{System.Environment.ProcessId}");
        Directory.CreateDirectory(apart);
        string taken = Path.Combine(apart, "mounted-4.zip"), free = Path.Combine(apart, "mounted-2000000000.zip");
        File.WriteAllText(taken, "x");
        File.WriteAllText(free, "x");
        string stopped = null;
        try { Slice.Boot.ResourceMount.ClearEnded(apart); } catch (Exception e) { stopped = $"{e.GetType().Name}: {e.Message}"; }
        Check(stopped == null && File.Exists(taken) && !File.Exists(free),
            $"a run starts though an ended run's number is one of Windows' own processes now ({stopped ?? "nothing thrown"}; its pack {(File.Exists(taken) ? "left" : "cleared")}, one whose number nothing has {(File.Exists(free) ? "left" : "cleared")})");
        Directory.Delete(apart, recursive: true);

        // The failure itself: a font that can't be read throws with its path, and what Godot said and where the pack is.
        UiTheme.StopOnFontFailure = false;
        string missing = "res://fonts/Gone/Gone-Regular.ttf";
        string notAFace = "res://fonts/Michroma/OFL.txt";
        string said1 = Said(missing), said2 = Said(notAFace);
        UiTheme.StopOnFontFailure = true;
        Check(said1 != null && said1.Contains(missing) && said1.Contains("will not open") && said1.Contains("Pack "),
            $"a font file missing from the pack throws, naming its path, Godot's error and the pack ({said1 ?? "it did not throw"})");
        Check(said2 != null && said2.Contains(notAFace) && said2.Contains("no face"), $"a file with no face Godot can read throws, naming its path ({said2 ?? "it did not throw"})");

        if (Arg("shots") is { } dir)
        {
            Directory.CreateDirectory(dir);
            foreach (int x in Play.Drive.Wait(30)) yield return x;
            string file = Path.Combine(dir, $"{Name}-{World.Seed}.png");
            GetViewport().GetTexture().GetImage().SavePng(file);
            GD.Print($"  (picture: {file})");
        }
    }

    static string Said(string path)
    {
        try { UiTheme.LoadFont(path); return null; }
        catch (FileLoadException e) { return e.Message; }
    }
}
