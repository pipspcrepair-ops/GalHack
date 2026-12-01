using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The ground's own meshes over each other (T1.7b slice 5): the far chunks' plants, a far chunk drawn again (its flora redone
/// after a felling, as a stop sets a base or a ship down, its old drawing fading out under the new), and the ground cover, all
/// as the streamer draws them round the start and gathered as the drawn scene's check gathers them. Every plant and tuft is
/// found where it is drawn, and none fights another or the ground: round the plants, and round the corners their drawings
/// stand on (a far chunk's at sea level, the cover's cell), where the check once piled every instance up (read back one at a
/// time, a headless run's renderer gives each instance as the identity).
/// </summary>
public partial class ZFightTest
{
    IEnumerable<int> TerrainCases(Random rng)
    {
        TerrainStreamer st = _game.Zone.Streamer;
        for (int i = 0; i < 60 * 60 && !(st.Settled && st.Pending == 0); i++) yield return 0;
        Vector3 feet = _game.Survivor.WorldFeet;
        Plants(st, feet, rng);
        Cover(st, feet, rng);
        foreach (int x in Redrawn(st, feet, rng)) yield return x;
    }

    /// <summary>How many faces of one mesh's instances (a plant's or a tuft's own, not the ground's) the check gathers round a point.</summary>
    static int FacesOf(TerrainStreamer st, Mesh mesh, Vector3 at, float within)
    {
        var scene = new CoplanarScene { Label = n => n is MultiMeshInstance3D m && m.Multimesh.Mesh == mesh ? "it" : "other" };
        scene.Gather(st, at, at, within);
        return scene.Faces.Count(f => scene.Sources[f.Source] == "it");
    }

    /// <summary>The fighting pairs round each point (the terrain's drawing gathered there as the drawn scene's check gathers it), and the first few by their sources.</summary>
    (int Pairs, string Seen) Fights(TerrainStreamer st, IEnumerable<Vector3> points)
    {
        int pairs = 0;
        string seen = "";
        foreach (Vector3 p in points)
        {
            var scene = new CoplanarScene();
            scene.Gather(st, p, p, 30f);
            List<Coplanar.Pair> fights = scene.Fighting(Depth);
            pairs += fights.Count;
            if (fights.Count > 0 && seen.Length < 200)
                seen += System.FormattableString.Invariant($" round ({p.X:F0}, {p.Y:F1}, {p.Z:F0}): {fights.Count}, the most between {Coplanar.BySource(scene.Faces, fights, s => scene.Sources[s])[0].Sources};");
        }
        return (pairs, seen);
    }

    /// <summary>The corners of the far chunks round a point, where their drawings stand (at sea level).</summary>
    static IEnumerable<Vector3> Corners(Vector3 at, float size, int rings)
    {
        for (int dz = -rings; dz <= rings; dz++)
            for (int dx = -rings; dx <= rings; dx++)
                yield return new Vector3(Mathf.Floor(at.X / size + dx) * size, 1.6f, Mathf.Floor(at.Z / size + dz) * size);
    }

    /// <summary>
    /// The far chunks' plants round the start: each of two dozen found where it is drawn (its own mesh's faces round its root), and
    /// nothing fights round them or round the corners of the far chunks there.
    /// </summary>
    void Plants(TerrainStreamer st, Vector3 feet, Random rng)
    {
        List<TerrainStreamer.PlantSighting> plants = st.FloraNear(feet, 200f).OrderBy(_ => rng.Next()).Take(24).ToList();
        int found = plants.Count(p => FacesOf(st, st.MeshOf(p), p.Root, 8f) > 0);
        var (pairs, seen) = Fights(st, Corners(feet, FarBuilder.Size, 2).Concat(plants.Select(p => p.Root + Vector3.Up * 1.6f)));
        Check(plants.Count > 0 && found == plants.Count && pairs == 0, $"the far chunks' plants round the start, drawn as the streamer draws them: each found where it is drawn ({found} of {plants.Count}), and none fights another or the ground, round them or the far chunks' corners ({pairs} pairs:{seen})");
    }

    /// <summary>
    /// The ground cover round the start: two dozen tufts each found where it is drawn, and nothing fights round them, the
    /// sleeper, or the cell the cover's drawing stands on.
    /// </summary>
    void Cover(TerrainStreamer st, Vector3 feet, Random rng)
    {
        List<(int Plant, Vector3 Root)> tufts = st.CoverNear(feet, 30f).OrderBy(_ => rng.Next()).Take(24).ToList();
        int found = tufts.Count(t => FacesOf(st, st.PlantMesh(t.Plant, 0), t.Root, 1f) > 0);
        Vector3 cell = new(Mathf.Floor(st.Focus.X / CoverBuilder.CellSize) * CoverBuilder.CellSize, 1.6f, Mathf.Floor(st.Focus.Z / CoverBuilder.CellSize) * CoverBuilder.CellSize);
        var (pairs, seen) = Fights(st, new[] { cell, feet + Vector3.Up * 1.6f }.Concat(tufts.Select(t => t.Root + Vector3.Up * 1.6f)));
        Check(tufts.Count > 0 && found == tufts.Count && pairs == 0, $"the ground cover round the start, drawn as the streamer draws it: each tuft found where it is drawn ({found} of {tufts.Count}), and none fights another or the ground, round them, the sleeper or the cover's cell ({pairs} pairs:{seen})");
    }

    /// <summary>
    /// A far chunk drawn again: the plants within 20 m of a far corner by the start felled (one with plants round it), as a stop
    /// sets a base or a ship down, so the chunks round it redo their flora and the old drawings fade out under the new. Gathered
    /// as each new drawing lands (both drawn) and once the fades are done, nothing fights round the corner or the felled ground.
    /// </summary>
    IEnumerable<int> Redrawn(TerrainStreamer st, Vector3 feet, Random rng)
    {
        Vector3 Ground(Vector3 c) => new(c.X, _game.Zone.Planet.Source.SurfaceHeight(c.X, c.Z) + 1.6f, c.Z);
        Vector3 corner = Corners(feet, FarBuilder.Size, 1).OrderBy(_ => rng.Next()).FirstOrDefault(c => st.FloraNear(Ground(c), 20f).Any()), ground = Ground(corner);
        var chunks = new HashSet<(int, int)>();
        foreach (TerrainStreamer.PlantSighting p in st.FloraNear(ground, 20f).ToList())
            if (_game.Zone.Planet.Felled.Add(p.Id))
            {
                st.Fell(p.Id);
                chunks.Add(FarBuilder.ChunkOfScatter(p.Id));
            }
        var redrawn = new HashSet<(int, int)>();
        int pairs = 0;
        string seen = "";
        void Applied(int fx, int fz, int lod, Node3D node) { if (chunks.Contains((fx, fz))) redrawn.Add((fx, fz)); }
        st.FarApplied += Applied;
        for (int i = 0, was = 0; i < 60 * 30 && redrawn.Count < chunks.Count; i++)
        {
            yield return 0;
            if (redrawn.Count == was) continue;
            was = redrawn.Count;
            var (n, s) = Fights(st, new[] { corner, ground });
            pairs += n;
            if (seen.Length < 200) seen += s;
        }
        st.FarApplied -= Applied;
        for (int i = 0; i < 60; i++) yield return 0;
        var (after, also) = Fights(st, new[] { corner, ground });
        pairs += after;
        if (seen.Length < 200) seen += also;
        Check(chunks.Count > 0 && redrawn.Count == chunks.Count && pairs == 0, $"far chunks drawn again, their flora redone after a felling by a far corner (the old drawings fading out under the new): none of their plants fights, as each lands or after ({redrawn.Count} of {chunks.Count} chunks redrawn, {pairs} pairs:{seen})");
    }
}
