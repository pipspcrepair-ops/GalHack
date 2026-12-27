using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Testing;
using Godot;
using PlanetSurface.Terrain;
using static GalHack.Testing.Checks;
using NV4 = System.Numerics.Vector4;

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

    /// <summary>
    /// Every plant of the world's herbarium, each of its meshes as the engine keeps it (its colours a byte a channel) and draws
    /// it, from both sides: none of its own faces fight (a fork's tube backing into the branch it grows from, as wide and as
    /// many-sided where they meet, lay over it).
    /// </summary>
    void Herbarium()
    {
        TerrainStreamer st = _game.Zone.Streamer;
        var tally = new Tally("every plant", Depth);
        var clock = new System.Diagnostics.Stopwatch();
        int all = 0;
        foreach (GalHack.Plants.Plant p in _game.Zone.Planet.Flora.Book.Plants)
            for (int v = 0; v < p.Near.Length; v++)
            {
                Godot.Collections.Array arrays = st.PlantMesh(p.Index, v).SurfaceGetArrays(0);
                Vector3[] at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                Color[] colours = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
                var faces = new List<Coplanar.Face>();
                for (int t = 0; t + 2 < at.Length; t += 3)
                {
                    Vector3 front = normals[t] + normals[t + 1] + normals[t + 2];
                    Color k = colours[t];
                    var f = new Coplanar.Face(N(at[t]), N(at[t + 1]), N(at[t + 2]), N(front), Coplanar.Look(0, new NV4(k.R, k.G, k.B, k.A)), t / 3);
                    faces.Add(f);
                    faces.Add(f with { Front = -f.Front });
                }
                tally.Add($"{p.Family}/{p.Form} v{v}", faces, TerrainStreamer.FloraLayerReach(p.Large ? TerrainStreamer.LargeLayer : TerrainStreamer.SmallLayer));
                // What the sculptor's cut costs a world as it rolls its plants: the same search, over the mesh as drawn.
                clock.Start();
                Coplanar.Cut(faces, faces.Select(f => f.Source).ToList(), drawn: Enumerable.Range(0, faces.Count).Select(i => i & ~1).ToList());
                clock.Stop();
                all += faces.Count / 2;
            }
        GD.Print($"    the plants' cut, searched again over every plant as drawn: {clock.Elapsed.TotalMilliseconds:F0} ms for {tally.Pieces} meshes, {all} triangles");
        tally.Report();
    }

    /// <summary>How many faces of one mesh's instances (a plant's or a tuft's own, not the ground's) the check gathers round a point.</summary>
    static int FacesOf(TerrainStreamer st, Mesh mesh, Vector3 at, float within)
    {
        var scene = new CoplanarScene { Label = n => n is MultiMeshInstance3D m && m.Multimesh.Mesh == mesh ? "it" : "other" };
        scene.Gather(st, at, at, within);
        return scene.Faces.Count(f => scene.Sources[f.Source] == "it");
    }

    /// <summary>
    /// The fighting pairs round the points (the terrain's drawing gathered round each as the drawn scene's check gathers it), each
    /// pair once however many points see it, and the first few points by their sources.
    /// </summary>
    (int Pairs, string Seen) Fights(TerrainStreamer st, IEnumerable<Vector3> points)
    {
        var pairs = new HashSet<(Vector3I, Vector3I, Vector3I)>();
        string seen = "";
        foreach (Vector3 p in points)
        {
            var scene = new CoplanarScene();
            scene.Gather(st, p, p, 30f);
            List<Coplanar.Pair> fights = scene.Fighting(Depth);
            // Where each face of a pair lies in the world, to the millimetre, and the side it is seen from.
            Vector3I Mm(System.Numerics.Vector3 v) => new((int)MathF.Round(v.X * 1000f), (int)MathF.Round(v.Y * 1000f), (int)MathF.Round(v.Z * 1000f));
            Vector3I At(Coplanar.Face x) => Mm(new System.Numerics.Vector3(p.X, p.Y, p.Z) + (x.A + x.B + x.C) / 3f);
            foreach (Coplanar.Pair f in fights) pairs.Add((At(scene.Faces[f.P]), At(scene.Faces[f.Q]), Mm(Coplanar.Front(scene.Faces[f.P]))));
            if (fights.Count > 0 && seen.Length < 200)
                seen += System.FormattableString.Invariant($" round ({p.X:F0}, {p.Y:F1}, {p.Z:F0}): {fights.Count}, the most between {Coplanar.BySource(scene.Faces, fights, s => scene.Sources[s])[0].Sources};");
        }
        return (pairs.Count, seen);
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
        if (plants.Count == 0) new GalHack.Testing.Wanted("plants on the far chunks round the start").Lacked(_game.World.ToString());
        Check(found == plants.Count && pairs == 0, $"the far chunks' plants round the start, drawn as the streamer draws them: each found where it is drawn ({found} of {plants.Count}), and none fights another or the ground, round them or the far chunks' corners ({pairs} pairs:{seen})");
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
        if (tufts.Count == 0) new GalHack.Testing.Wanted("ground cover round the start").Lacked(_game.World.ToString());
        Check(found == tufts.Count && pairs == 0, $"the ground cover round the start, drawn as the streamer draws it: each tuft found where it is drawn ({found} of {tufts.Count}), and none fights another or the ground, round them, the sleeper or the cover's cell ({pairs} pairs:{seen})");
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
