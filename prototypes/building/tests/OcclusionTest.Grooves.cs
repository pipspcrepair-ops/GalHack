using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using GalHack.Testing;
using static GalHack.Testing.Checks;
using NVec = System.Numerics.Vector3;

namespace BlockBuilding;

/// <summary>The grooves between crimped devices (<see cref="Looks.Crimp"/>): nothing is seen through one, and a cut that opens over a block's edge shows its neighbour.</summary>
public partial class OcclusionTest
{
    /// <summary>
    /// Random clumps of devices, hull and shaped blocks across a chunk corner, some of it shot out and redrawn only where the structure
    /// says: a ray from outside at any of their edges meets the front of a face first, never the back of one through a gap.
    /// </summary>
    void Grooves()
    {
        Random rand = Rolls.From(RunSeed);
        // Every still, glassless device that fills its box, crimped or kept as built, its recesses with it: what stands in one shows no back either.
        var full = OcclusionCheck.EveryBlock(_cat).Select(b => b.block).Where(b => !_cat.Types[b.Type].IsArmor && !b.Open && _cat.Look(b) is { Transparent: false } t && t.Cells <= 27 && t.Cover.StopsLight
            && t.Parts.Concat(t.Detail).All(p => p.Style != PartStyle.Glass && p.Motion == null)).ToList();
        int crimped = full.Count(b => _cat.Look(b).Crimped);
        int rays = 0, through = 0;
        string worst = "";
        for (int clump = 0; clump < 40; clump++)
        {
            var s = new Structure(_cat);
            for (int x = -3; x <= 3; x++) for (int y = -3; y <= 3; y++) for (int z = -3; z <= 3; z++)
            {
                var at = new Int3(x, y, z);
                if (!s.Get(at).IsEmpty) continue;
                double roll = rand.NextDouble();
                Block b = roll < 0.6 ? full[rand.Next(full.Count)] : Building.Make(s, _cat.Type(roll < 0.75 ? "concrete-plated" : "iron-plated"), roll < 0.9 ? null : _cat.Shapes[rand.Next(_cat.Shapes.Count)]);
                b.Rot = (byte)rand.Next(Orientations.Count);
                if (Footprint.Cells(at, _cat.Types[b.Type], b.Rot).All(c => s.Get(c).IsEmpty)) s.Set(at, b);
                else s.Set(at, Building.Make(s, _cat.Type("iron-plated")));
            }
            var meshes = new Dictionary<Int3, ChunkMeshData>();
            void Redraw()
            {
                foreach (Int3 c in s.DirtyChunks)
                    if (s.Chunks.ContainsKey(c)) meshes[c] = ChunkMesher.Build(s, c, colliders: false);
                    else meshes.Remove(c);
                s.DirtyChunks.Clear();
            }
            Redraw();
            foreach (Int3 p in s.Blocks().Select(b => b.pos).OrderBy(_ => rand.Next()).Take(12).ToList()) { s.Clear(p); Redraw(); }

            var tris = Faces(meshes.Values);
            var cells = s.Cells().Select(c => c.pos).ToList();
            for (int k = 0; k < 1500; k++)
            {
                // From outside the clump, at a point within a crimp of one of a cell's edges.
                Int3 cell = cells[rand.Next(cells.Count)];
                float Near() => (rand.Next(2) * 2 - 1) * (0.5f - GalHack.Structures.Looks.Crimp * (float)rand.NextDouble());
                var aim = new Vector3(Near(), Near(), Near());
                if (rand.Next(3) > 0) aim[rand.Next(3)] = (float)rand.NextDouble() - 0.5f;
                aim += new Vector3(cell.X, cell.Y, cell.Z);
                Vector3 dir = new Vector3((float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f).Normalized(), from = aim; // (measured from where it aims, back as well as on: from far off, rounding alone misses a seam)
                (float near, bool back) = Met(tris, from, dir);
                rays++;
                if (near == float.MaxValue || !back) continue;
                through++;
                if (worst == "")
                {
                    Vector3 hit = from + dir * near;
                    string At(Vector3 p)
                    {
                        Block b = s.Get(new Int3((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z)));
                        return b.IsEmpty ? "nothing" : _cat.Types[b.Type].IsArmor ? $"{s.TypeOf(b).Id} {_cat.Shapes[b.Shape].Id}" : _cat.Look(b).Look;
                    }
                    worst = $", the first along {dir} at {hit}, from {At(hit - dir * 0.02f)} into {At(hit + dir * 0.02f)}";
                }
            }
        }
        Check(through == 0 && rays > 10000 && crimped > 5, $"nothing is seen through a groove: {rays} rays at the edges of clumps of {full.Count} devices ({crimped} crimped), hull and shaped blocks, {through} of them met the back of a face first{worst}");

        // Each of them on its own, over the whole of every side: what a clump's few rays at its edges seldom meet.
        int alone = 0, backs = 0;
        var shown = new SortedSet<string>();
        foreach (Block b in full)
        {
            var s = new Structure(_cat);
            s.Set(Int3.Zero, b);
            var tris = Faces(s.Chunks.Keys.ToList().Select(c => ChunkMesher.Build(s, c, colliders: false)));
            var cells = s.Cells().Select(c => c.pos).ToList();
            for (int k = 0; k < 20000; k++)
            {
                Int3 cell = cells[rand.Next(cells.Count)];
                var aim = new Vector3((float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f);
                aim[rand.Next(3)] = rand.Next(2) - 0.5f;
                Vector3 dir = new Vector3((float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f, (float)rand.NextDouble() - 0.5f).Normalized();
                alone++;
                if (!Met(tris, aim + new Vector3(cell.X, cell.Y, cell.Z), dir).Back) continue;
                backs++;
                shown.Add(_cat.Types[b.Type].Id);
            }
        }
        Check(backs == 0, $"nor into one of them alone: {alone} rays over all their sides, {backs} met the back of a face first{(backs > 0 ? " (" + string.Join(", ", shown) + ")" : "")}");
    }

    static List<(Vector3 A, Vector3 B, Vector3 C)> Faces(IEnumerable<ChunkMeshData> of)
    {
        var tris = new List<(Vector3 A, Vector3 B, Vector3 C)>();
        foreach (MeshBuffers m in of.Select(d => d.Opaque))
            for (int i = 0; i + 2 < m.Indices.Count; i += 3) tris.Add((m.Vertices[m.Indices[i]], m.Vertices[m.Indices[i + 1]], m.Vertices[m.Indices[i + 2]]));
        return tris;
    }

    /// <summary>The first face a ray through <paramref name="from"/> meets, coming from outside: how far along, and whether it is met from behind.</summary>
    static (float Near, bool Back) Met(List<(Vector3 A, Vector3 B, Vector3 C)> tris, Vector3 from, Vector3 dir)
    {
        (float near, bool back) = (float.MaxValue, false);
        foreach (var (a, b, c) in tris)
        {
            Vector3 e1 = b - a, e2 = c - a, h = dir.Cross(e2);
            float det = e1.Dot(h);
            if (MathF.Abs(det) < 1e-9f) continue;
            Vector3 o = from - a;
            float u = o.Dot(h) / det, v = dir.Dot(o.Cross(e1)) / det, t = e2.Dot(o.Cross(e1)) / det;
            bool behind = dir.Dot(e1.Cross(e2)) <= 0f; // (Godot's fronts wind clockwise)
            float hair = behind ? -1e-3f : 1e-4f; // a front is met at its very edge, a back only well inside it
            if (u < -hair || v < -hair || u + v > 1 + hair || t < -60f || t > near + 2e-4f) continue;
            if (t < near - 2e-4f) (near, back) = (t, behind);
            else back &= behind; // two meet there: a front one is seen
        }
        return (near, back);
    }

    /// <summary>The run's seed (<c>--seed</c>), which the queue draws fresh for each run: a failure is replayed with it.</summary>
    static ulong RunSeed => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed=")) is string s ? ulong.Parse(s["--seed=".Length..]) : (ulong)System.Random.Shared.NextInt64();

    /// <summary>
    /// A cut planted in a crimped device's side so that it opens over the block's edge: the hull beside it draws its face, and the hole
    /// check above is red for the same cut where the device still claims that side covered.
    /// </summary>
    void PlantedCut()
    {
        // Each asked on a catalogue of its own: a look is made once and kept.
        int Holes(bool cut, bool claimed)
        {
            Catalogue cat = GameData.Load();
            Block b = Building.Make(new Structure(cat), cat.Type("generator-t1"));
            BlockType t = cat.Look(b);
            foreach (Part p in t.Parts) p.Shown = null; // uncrimped: beside a lone crimped device the hull draws its whole face for the groove, hole or none
            t.Redrawn();
            if (cut)
            {
                NVec[] On(float x) => new NVec[] { new(x, -0.1f, -0.5f), new(x, 0.1f, -0.5f), new(x, 0.1f, 0.5f), new(x, -0.1f, 0.5f) }; // end to end of the side
                var (window, walls, floor) = Relief.Cut(On(0.5f), On(0.4f), NVec.UnitX);
                void Add(List<Polygon> of, bool mouth) => t.Detail.Add(new Part { Polygons = of, Window = mouth, Style = PartStyle.Dark, Mount = Dir.PosX, Min = of.SelectMany(p => p.Points).Aggregate(NVec.Min), Max = of.SelectMany(p => p.Points).Aggregate(NVec.Max) });
                Add(new List<Polygon> { window }, true);
                Add(walls, false);
                Add(new List<Polygon> { floor }, false);
                t.Redrawn();
                if (!claimed) t.Cover = (CoverGeometry.Hides(t, false), CoverGeometry.StopsLight(t, false));
            }
            var r = new OcclusionCheck.Result();
            OcclusionCheck.One(cat, cat.Type("iron-plated"), "planted", b, Dir.NegX, r);
            return r.Holes;
        }
        int uncut = Holes(false, false), shown = Holes(true, false), claimed = Holes(true, true);
        Check(uncut == 0 && shown == 0 && claimed == 1, $"a cut opening over a block's edge shows the neighbour: {shown} holes beside it; {claimed} were its side still held to cover, {uncut} uncut");
    }

    /// <summary>
    /// The hole check sees a block drawn by another chunk than the cube's: a harvester 16 cells wide, in every turn that stands its anchor
    /// over the chunk's edge, leaves no hole as it is, and is red for the faces it doesn't cover once it is held to cover them all.
    /// </summary>
    void PlantedClaim()
    {
        (int Asked, int Holes) Over(bool claimed)
        {
            Catalogue cat = GameData.Load();
            Block b = Building.Make(new Structure(cat), cat.Type("harvester-t2"));
            BlockType t = cat.Look(b);
            if (claimed) t.Cover = (t.Cover.Hides.Select(_ => (byte)0x3f).ToArray(), t.Cover.StopsLight);
            var r = new OcclusionCheck.Result();
            for (int rot = 0; rot < Orientations.Count; rot++)
                foreach (Dir d in Dirs.All)
                {
                    b.Rot = (byte)rot;
                    if (Structure.ChunkOf(OcclusionCheck.Beside(cat, b, d)) != Structure.ChunkOf(OcclusionCheck.At)) OcclusionCheck.One(cat, cat.Type("iron-plated"), "harvester-t2", b, d, r);
                }
            return (r.Cases, r.Holes);
        }
        var (asked, sound) = Over(false);
        var (_, planted) = Over(true);
        Check(asked > 0 && sound == 0 && planted > 0, $"a wide harvester drawn by the next chunk along is seen by the hole check: {sound} holes in {asked} cases as it is, {planted} were it held to cover every face");
    }
}
