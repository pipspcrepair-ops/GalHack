using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DiegeticUi.Theme;
using GalHack.Structures;
using Godot;
using Slice.Construction;
using Slice.Game;
using Slice.Vessels;
using Paint = DiegeticUi.Theme.Paint;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// A craft's or a base's name on its console's title band is clear of the band's stripes and its mode's tag, whatever the name, the mode and the
/// screen's width (root-fix-tasks.md, T7.51): every stock craft's and base's, and names as long as a player may give, made of the seed's letters.
/// No world: a few seconds. With --shot=FILE, in a window, it saves the bands of the longest of them as the console draws them.
/// Run: .\tools\test.ps1 -Project prototypes\slice -Scene res://tests/TitleBandTest.tscn
/// </summary>
public partial class TitleBandTest : Node
{
    /// <summary>The widths of the screens in the game, px: the pilot's console, a machine's and the orrery's rim.</summary>
    static readonly int[] Widths = { 960, 640, 624 };

    public override async void _Ready()
    {
        GalHack.Testing.Backstop.Limit(3);
        Slice.Boot.ResourceMount.Mount();
        try
        {
            Run();
            if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shot=")) is { } shot) await ToSignal(Shown(shot["--shot=".Length..]), SceneTreeTimer.SignalName.Timeout);
        }
        catch (Exception e) { Fail($"scenario threw: {e}"); }
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    static string[] Stock() => Directory.GetFiles(GameData.Own("data/blueprints"), "*.gbp")
        .Select(f => Blueprint.Load(File.ReadAllText(f), GameData.Shared.Catalogue, out _).Name.ToUpperInvariant()).ToArray();

    /// <summary>A name as long as a player may give, of any letters, wide and narrow, in words.</summary>
    static string Given(Random rng) => string.Concat(Enumerable.Range(0, BlueprintLibrary.MaxName).Select(i => i % 9 == 8 ? ' ' : (char)('A' + rng.Next(26))));

    static void Run()
    {
        string[] stock = Stock(), tags = ModeFit.Modes.Select(ModeFit.Name).Append("BEACON").ToArray();
        Random rng = GalHack.Testing.Rolls.From(WorldChoice.Tested.Seed);
        string[] names = stock.Concat(new[] { "FRIGATE, OPEN BAY", new string('W', BlueprintLibrary.MaxName) }).Concat(Enumerable.Range(0, 40).Select(_ => Given(rng))).ToArray();
        List<string> over = new(), shrunk = new();
        float nearest = float.MaxValue;
        foreach (int width in Widths)
            foreach (string tag in tags)
                foreach (string name in names)
                {
                    Paint.Band band = Paint.BandOf(width, name, tag);
                    float clear = width - Mathf.Max(170, Paint.TextWidth(UiTheme.Display, 30, tag) + 48) - 66 - (band.Left + Paint.TextWidth(UiTheme.Display, band.Size, band.Title));
                    nearest = MathF.Min(nearest, clear);
                    if (clear < 8f) over.Add($"{name} by {tag} at {width}: {clear:F0} px");
                    // Drawn smaller only where it must be, and cut only at its smallest.
                    bool whole = band.Title == name;
                    if (!whole && !(band.Title.EndsWith("...") && band.Size == UiTheme.SizeLabel) || band.Size < UiTheme.SizeLabel
                        || band.Size < UiTheme.SizeTitle && Paint.TextWidth(UiTheme.Display, UiTheme.SizeTitle, name) < 0.9f * (band.Stripes - band.Left - 16f)) shrunk.Add($"{name} by {tag} at {width}: '{band.Title}' at {band.Size}");
                }
        Check(over.Count == 0, $"every name on a title band is clear of its stripes and its tag ({names.Length} names, {tags.Length} tags, {Widths.Length} widths; the nearest {nearest:F0} px off){Said(over)}");
        Check(shrunk.Count == 0, $"and is drawn whole and full size where it fits, smaller where it doesn't, and cut only then{Said(shrunk)}");
        List<string> cut = stock.Append("FRIGATE, OPEN BAY").Where(n => tags.Any(t => Paint.BandOf(Widths[0], n, t).Title != n)).ToList();
        Check(stock.Length > 0 && cut.Count == 0, $"every stock craft's and base's name reads whole on the pilot's console ({stock.Length} of them){Said(cut)}");
    }

    static string Said(List<string> wrong) => wrong.Count == 0 ? "" : $": {wrong.Count} wrong: {string.Join("; ", wrong.Take(6))}{(wrong.Count > 6 ? "; ..." : "")}";

    /// <summary>The longest stock name and a player's longest, by the longest tag, drawn as the console draws them.</summary>
    SceneTreeTimer Shown(string file)
    {
        var bands = new Bands { Names = new[] { "FRIGATE, OPEN BAY", Stock().MaxBy(n => n.Length), Given(new Random(7)), "SKIFF" }, Size = new Vector2(960, 400) };
        AddChild(bands);
        GetTree().CreateTimer(0.5).Timeout += () => GetViewport().GetTexture().GetImage().SavePng(file);
        return GetTree().CreateTimer(1.0);
    }

    sealed partial class Bands : Control
    {
        public string[] Names;

        public override void _Draw()
        {
            for (int i = 0; i < Names.Length; i++)
            {
                DrawSetTransform(new Vector2(0, i * 96));
                this.Header(960, Names[i], ModeFit.Name(ModeFit.Modes[i % ModeFit.Modes.Length]));
            }
        }
    }
}
