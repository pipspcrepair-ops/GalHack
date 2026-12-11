using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Godot;
using Planets.Gen;
using PlanetSurface.World;

namespace PlanetSurface;

/// <summary>
/// A fingerprint of what a world is built from, for proving a speed-up changed nothing:
/// --only=Dump --dump=FILE --seeds=1,2,3 [--dsize=16] [--modes=plain,crowded,start]
/// builds each seed in each mode and writes, per world, one hash for each part (<see cref="WorldPrint"/>). Run it on both sides of a
/// change and compare the files.
/// </summary>
public partial class SurfaceTest
{
    async Task DumpChecks()
    {
        string file = null, seedArg = "1", modeArg = "plain,crowded,start";
        int km = 16;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--dump=")) file = arg["--dump=".Length..];
            else if (arg.StartsWith("--seeds=")) seedArg = arg["--seeds=".Length..];
            else if (arg.StartsWith("--dsize=")) km = int.Parse(arg["--dsize=".Length..]);
            else if (arg.StartsWith("--modes=")) modeArg = arg["--modes=".Length..];
        }
        if (file == null) return;
        var kinds = new[] { Archetype.Temperate, Archetype.Arid, Archetype.Ice };
        var lines = new List<string>();
        int n = 0;
        foreach (string s in seedArg.Split(','))
            foreach (string mode in modeArg.Split(','))
            {
                ulong seed = ulong.Parse(s);
                var spec = PlanetSpec.Roll(seed, kinds[n++ % kinds.Length], 0, km);
                var force = mode == "crowded" ? new PoiGenerator.Gen.WorldForce { Population = 7, PopulationNow = PoiGenerator.Gen.PopulationNow.Settled } : null;
                BuildContext context;
                if (mode == "start")
                {
                    StartPlace place = StartPlace.Of(spec.Seed, PlanetSurface.Skies.Requirements.Start(0f).OfKind(spec.Archetype, spec.Variant) with { WidthKm = spec.WidthKm });
                    (spec, context) = (place.Body.Spec, place.Context(force));
                }
                else context = new BuildContext { Force = force };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                PlanetWorld w = await Task.Run(() => PlanetWorld.Build(spec, Main.Catalog, context));
                double secs = clock.Elapsed.TotalSeconds;
                var sb = new StringBuilder($"{spec.Seed} {km} km {spec.Archetype} {mode}: {w.Profile} | ");
                foreach (WorldPrint.Part part in WorldPrint.Of(w)) sb.Append($"{part.Name}[{part.Count}]={part.Hash} ");
                lines.Add(sb.ToString());
                GD.Print($"      dumped {lines[^1][..Math.Min(lines[^1].Length, 120)]} ... {secs:F1} s ({PlanetWorld.LastTimes})");
            }
        File.WriteAllLines(file, lines);
    }
}
