using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Planets.Gen;
using Planets.Look;
using PlanetSurface.Skies;
using Slice.Game;
using GalHack.Testing;

namespace Slice.Tests;

/// <summary>
/// The climate's proof sheet: worlds with air of different kinds from the run's systems (no seed pinned; give the same --seed to see one
/// world twice), each one's map as a picture and its figures: its highest land, where its snow starts away from the poles, and its land's
/// biomes by share. Run it on two builds to set a change beside the old.
///   .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/ClimateSheet.tscn -Extra '--side=after','--out=DIR'
/// </summary>
public partial class ClimateSheet : Node
{
    const int Worlds = 8, Width = 768;

    public override void _Ready()
    {
        Backstop.Limit(10);
        string[] args = OS.GetCmdlineUserArgs();
        string side = args.FirstOrDefault(a => a.StartsWith("--side="))?[7..] ?? "now";
        string dir = args.FirstOrDefault(a => a.StartsWith("--out="))?[6..] ?? ProjectSettings.GlobalizePath("user://climate-sheet");
        Directory.CreateDirectory(dir);

        var picked = new List<PlanetSpec>();
        var seen = new HashSet<string>();
        foreach (WorldChoice world in WorldChoice.Tested.Rerolls().Take(60))
            foreach (Orbiter b in Starts.Of(world).System.Bodies.Where(b => b.Spec != null && b.Spec.Air.Present))
                if (picked.Count < Worlds && seen.Add(Archetypes.For(b.Spec).VariantName)) picked.Add(b.Spec);

        int n = 0;
        foreach (PlanetSpec spec in picked)
        {
            n++;
            string name = $"{spec.Archetype}-{Archetypes.For(spec).VariantName.Replace(' ', '_')}";
            WorldMap map = PlanetGenerator.Generate(spec);
            byte[] picture = ColorMap.Build(map, ArchetypeLook.For(spec), Width).Composite();
            Image.CreateFromData(Width, Width / 2, false, Image.Format.Rgb8, picture).SavePng(Path.Combine(dir, $"{n}-{name}-{side}.png"));

            var land = Enumerable.Range(0, map.Count).Where(k => (map.Flags[k] & CellFlags.Water) == 0).ToList();
            bool Snowy(int k) => (Biome)map.Biome[k] is Biome.Snow or Biome.Snowfield or Biome.Glacier or Biome.BlueIce;
            // Away from the poles: within 60° of the equator (the middle half and a third of the rows).
            bool Mid(int k) => Math.Abs(k / map.Width - map.Height / 2.0) < map.Height / 2.0 * 60 / 90;
            var midSnow = land.Where(k => Mid(k) && Snowy(k)).Select(k => map.AboveSea(k)).OrderBy(h => h).ToList();
            var high = land.Where(k => map.AboveSea(k) > 600).ToList();
            string snowLine = midSnow.Count == 0 ? "no snow within 60°" : $"snow within 60° from {midSnow[Math.Min(midSnow.Count - 1, midSnow.Count / 20)]:F0} m (5th percentile, {midSnow.Count} cells)";
            string biomes = string.Join(", ", land.GroupBy(k => (Biome)map.Biome[k]).OrderByDescending(g => g.Count()).Take(7).Select(g => $"{g.Key} {100.0 * g.Count() / land.Count:F0}%"));
            GD.Print($"{side} {n} {name} {spec.WidthKm} km seed {spec.Seed}: highest {land.Select(k => map.AboveSea(k)).DefaultIfEmpty(0).Max():F0} m; {snowLine};"
                + $" {(high.Count == 0 ? "no land over 600 m" : $"{100.0 * high.Count(Snowy) / high.Count:F0}% of land over 600 m snowy")}; land {biomes}");
        }
        GD.Print($"SHEET DONE ({picked.Count} worlds to {dir})");
        Backstop.Quit(this, picked.Count > 0 ? 0 : 1);
    }
}
