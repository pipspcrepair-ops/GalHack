using System;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Terrain;
using Godot;
using GalHack.Testing;
using Planets.Gen;
using PlanetSurface.World;
using Archetype = Planets.Gen.Archetype;
using static GalHack.Testing.Checks;

namespace PlanetSurface;

/// <summary>Places with rooms below ground: never where water stands over their floors (T7.3).</summary>
public partial class SurfaceTest
{
    /// <summary>
    /// T7.3, issue 657: on fresh start worlds of every kind (a start set's anchor, its town and all, as a new game makes one), no
    /// place with rooms below ground stands where water (a river's, the sea's) within reach stands over a floor of them
    /// (<see cref="PlanetTerrainSource.Floods"/>, the one site check): every stamp that digs rooms under its pad, each start's
    /// seed printed. The town's underground runs (buried stamps) are a network under its streets, out to their outfalls by design,
    /// not a place set down: they are left out. Counted, so it never passes on none.
    /// --dug-worlds=N worlds (3 by default); --dug-seeds=seed:kind,... (kind temperate, swamp, ice, arid or lava) replays those starts.
    /// </summary>
    async Task DugChecks()
    {
        int worlds = 3;
        string[] replay = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--dug-worlds=")) worlds = int.Parse(arg["--dug-worlds=".Length..]);
            if (arg.StartsWith("--dug-seeds=")) replay = arg["--dug-seeds=".Length..].Split(',');
        }
        (Archetype, int)[] kinds = { (Archetype.Temperate, 0), (Archetype.Alien, 1), (Archetype.Ice, 0), (Archetype.Arid, 0), (Archetype.Lava, 0) };
        string[] names = { "temperate", "swamp", "ice", "arid", "lava" };
        var rand = Rolls.Of(nameof(DugChecks));
        int dug = 0;
        var wet = new System.Collections.Generic.List<string>();
        if (replay != null) worlds = replay.Length;
        for (int k = 0; k < worlds; k++)
        {
            var (a, v) = replay != null ? kinds[Array.IndexOf(names, replay[k].Split(':')[1])] : kinds[k % kinds.Length];
            ulong seed = replay != null ? ulong.Parse(replay[k].Split(':')[0]) : (ulong)rand.NextInt64(1, long.MaxValue);
            StartPlace start = StartPlace.Of(seed, PlanetSurface.Skies.Requirements.Start(0f).OfKind(a, v) with { WidthKm = PlanetSpec.StartWidthKm });
            PlanetSpec spec = start.Body.Spec;
            PlanetWorld w = await Task.Run(() => PlanetWorld.Build(spec, Main.Catalog, start.Context()));
            // The water as the places were sited by it: the land's own, no place's pad raised over a channel (a river's sheet is drawn there still).
            var bare = new PlanetTerrainSource(w.Map, bare: true);
            int here = 0;
            foreach (TerrainStamp st in w.Source.Stamps.Where(s => s.Shape != StampShape.Buried))
            {
                var floors = st.DugFloors().ToList();
                if (floors.Count == 0) continue;
                here++;
                if (bare.Floods(floors)) wet.Add($"{st.Name} at ({st.CenterX:F0}, {st.PadY}, {st.CenterZ:F0}), {floors.Count} floor cells, {Over(bare, floors, st.PadY)}, on start {seed}:{names[Array.IndexOf(kinds, (a, v))]} ({spec})");
            }
            dug += here;
            GD.Print($"      start {seed}:{names[Array.IndexOf(kinds, (a, v))]} ({spec}): {here} places with rooms below ground checked");
        }
        foreach (string s in wet) GD.Print($"      flooded: {s}");
        Check(dug > 0 && wet.Count == 0, $"no water stands over a floor below ground: {dug} places with rooms below ground on {worlds} worlds, {wet.Count} flooded{(wet.Count > 0 ? $" (the first: {wet[0]})" : "")}");
    }

    /// <summary>The worst water over a flooded place's floors: how far over its floor, and whether that is inside the room (under the ground floor's layer) or over it, in the earth.</summary>
    static string Over(PlanetTerrainSource bare, System.Collections.Generic.List<System.Numerics.Vector3> floors, int pad)
    {
        float worst = 0f, floorY = 0f, off = 0f, reach = PlanetTerrainSource.FloodReach;
        foreach (var f in floors)
            for (float x = f.X - reach; x <= f.X + reach; x += 2f)
            for (float z = f.Z - reach; z <= f.Z + reach; z += 2f)
            {
                float d2 = (x - f.X) * (x - f.X) + (z - f.Z) * (z - f.Z);
                if (d2 <= reach * reach && bare.WaterSurfaceAt(Mathx.WrapX(x, bare.Map.WidthMeters), Mathx.Wrap(z, bare.Map.HeightMeters), out float s) && s - f.Y > worst)
                    (worst, floorY, off) = (s - f.Y, f.Y, MathF.Sqrt(d2));
            }
        return $"water {worst:F1} m over a floor {pad - floorY:F0} m under its pad, {off:F0} m off ({(worst < pad - 1 - floorY ? "in the room's height" : "over the room, in the ground")})";
    }
}
