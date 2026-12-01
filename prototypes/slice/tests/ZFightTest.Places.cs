using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Geometry;
using GalHack.Items;
using GalHack.Testing;
using Godot;
using PoiGenerator;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using static GalHack.Testing.Checks;
using Block = PoiGenerator.Gen.Block;
using Int3 = PoiGenerator.Gen.Int3;
using GenSurface = PoiGenerator.Gen.Surface;
using Material = PoiGenerator.Gen.Material;

namespace Slice.Tests;

/// <summary>
/// A place's own meshes against each other, on cases set up directly and drawn as the game draws a place (a cube of it a
/// mesh, its water a mesh of its own) and the engine keeps them (T1.7b slice 3): two faces in two chunks of one cube shaded a
/// hair apart, a floor whose top is a cube's edge with tiles fallen on it in the cube over it, city lots where they meet,
/// and a place's standing water with a scrap's top, and a piece of its dressing, at its level.
/// </summary>
public partial class ZFightTest
{
    static readonly Coplanar.Depth Float = new(true, 0.05f);

    void PlaceCases(Random rng)
    {
        Shades(rng);
        Seam(rng);
        Lots(rng);
        WaterOver(rng);
        DressingInWater(rng);
    }

    /// <summary>
    /// City lots of the kinds a city lays out, composed as it asks for them (lot line to lot line, facing their street) and
    /// left as a city falls: each place draws nothing past its lot's lines, where the next lot's place draws its own (and the
    /// street its verge). A lot's litter and weeds lay in the next lot's yard, and where both lots put something in one
    /// cell the two fought (two house lots' weeds, one stem in the other).
    /// </summary>
    void Lots(Random rng)
    {
        PoiLibrary lib = WorldChoice.Library;
        string[] kinds = { "house", "terrace", "midrise", "tower", "works" };
        int lots = 0, past = 0;
        string seen = "";
        for (int k = 0; k < 24; k++)
        {
            string kind = kinds[rng.Next(kinds.Length)];
            FamilyDef family = lib.Family("city_" + kind);
            int w = kind switch { "house" => rng.Next(10, 13), "terrace" => rng.Next(9, 18), "midrise" => rng.Next(12, 16), "tower" => rng.Next(17, 19), _ => rng.Next(17, 21) }, d = 17;
            int storeys = kind switch { "tower" => rng.Next(8, 20), "midrise" => rng.Next(4, 9), "terrace" => rng.Next(2, 4), "house" => rng.Next(1, 3), _ => 1 };
            var lot = new CityLot(kind, w, d, storeys, rng.Next(1 << 12), (float)rng.NextDouble());
            PoiGenerator.Gen.Layout layout = PoiFactory.TryLayout(lib, family, rng.Next(family.Variants.Count), family.Rarity, (ulong)rng.NextInt64(), new LayoutHints(Dir.North, (TechLevel)rng.Next(3), lot), out _);
            if (layout == null) continue;
            PoiInstance inst = PoiFactory.Spawn(lib, layout, rng.Next(2) == 0 ? PoiState.Abandoned : PoiState.Ruined, (ulong)rng.NextInt64());
            lots++;
            // Facing north, the lot is cells 0 to 2w - 1 across and 0 to 2d - 1 back (a face on its line is its own).
            int outside = 0;
            foreach (ChunkMesh c in Mesher.Build(inst.Blocks, inst.Layout.Occupied, Place.Options(inst.Blocks.Min, collision: false)))
                foreach (MeshBuffer m in c.Surfaces)
                    for (int t = 0; t + 2 < m.Indices.Count; t += 3)
                    {
                        float x = 0f, z = 0f;
                        for (int e = 0; e < 3; e++) { x += m.Positions[m.Indices[t + e] * 3] / 3f; z += m.Positions[m.Indices[t + e] * 3 + 2] / 3f; }
                        if (x < -0.1f || x > 2 * w + 0.1f || z < -0.1f || z > 2 * d + 0.1f) outside++;
                    }
            if (outside == 0) continue;
            past++;
            if (seen.Length < 200) seen += $" {kind} {inst.State} ({outside})";
        }
        Check(lots > 0 && past == 0, $"city lots composed as the city asks for them draw nothing past their lot lines, where the next lot draws its own ({past} of {lots} did:{seen})");
    }

    /// <summary>
    /// Two faces of a place laid one on the other in two chunks of one cube, out in the place, shaded a hair either side of
    /// one byte (the one under rounds up to it, the one over down; as two drifts of dust in a ruin are): drawn, the engine
    /// keeps each colour in its byte, cut off, so they are two colours on the screen, and the cut must take them as two.
    /// </summary>
    void Shades(Random rng)
    {
        int bad = 0;
        for (int k = 0; k < 20; k++)
        {
            var a = new ChunkMesh { Chunk = new Int3(0, 0, 0) };
            var b = new ChunkMesh { Chunk = new Int3(1, 0, 0) };
            float x = rng.Next(-300, 300) + 15.8f, y = rng.Next(-20, 60), z = rng.Next(-300, 300) + 0.2f;
            int n = rng.Next(40, 220);
            Flat(a.Surfaces[(int)GenSurface.Matte], x, z, x + 0.4f, z + 0.3f, y, (n - 0.3f) / 255f);
            Flat(b.Surfaces[(int)GenSurface.Matte], x + 0.1f, z + 0.1f, x + 0.5f, z + 0.4f, y + 0.001f, (n + 0.3f) / 255f);
            MeshCut.Apply(new[] { a, b });
            bad += DrawnPlace(new[] { new List<ChunkMesh> { a, b } }, null, new Vector3(x, y, z)) > 0 ? 1 : 0;
        }
        Check(bad == 0, $"two faces in two chunks of one cube, one laid on the other and shaded a hair apart about a byte, are cut as the engine draws them: none fight ({bad} of 20 fought)");
    }

    /// <summary>A flat quad facing up at <paramref name="y"/>, as the place mesher lays one, in one shade.</summary>
    static void Flat(MeshBuffer buf, float x0, float z0, float x1, float z1, float y, float shade)
    {
        int i0 = buf.VertexCount;
        foreach (var (x, z) in new[] { (x0, z1), (x1, z1), (x1, z0), (x0, z0) }) buf.Vertex(new V3(x, y, z), new V3(0, 1, 0), shade, shade, shade, 1f);
        buf.Indices.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
    }

    /// <summary>
    /// A ground floor's room in a place, its floor's top a cube's edge (the floor's blocks in the cube under it, at ground
    /// level), ceiling tiles fallen on it in the cube over it: each cube meshed as the place meshes it, and drawn, none of
    /// the tiles lying on the floor fights it (each cube was cut alone, so a tile a millimetre over the floor in the next one was left on it).
    /// </summary>
    void Seam(Random rng)
    {
        const int S = 12, G = Place.GroupSize;
        // Somewhere in a place's ground floor, inside one cube's column.
        Int3 cube = new(rng.Next(-8, 8), 0, rng.Next(-8, 8)), at = new(cube.X * G + rng.Next(G - S), 0, cube.Z * G + rng.Next(G - S));
        var grid = new BlockGrid(at + new Int3(0, -2, 0), new Int3(S, 6, S));
        var occupied = new CellMask(grid.Min, grid.Size);
        var floor = new Block(BlockType.Cube, Material.Concrete, new Rgb((byte)rng.Next(90, 200), (byte)rng.Next(90, 200), (byte)rng.Next(90, 200)), Role.Floor);
        for (int x = 0; x < S; x++)
            for (int z = 0; z < S; z++)
            {
                grid.Set(at + new Int3(x, -1, z), floor);
                for (int y = 0; y < 3; y++) occupied[at + new Int3(x, y, z)] = true;
                grid.Set(at + new Int3(x, 0, z), Debris.Of(Material.Ceramic, new Rgb(0xcc, 0xc8, 0xbc), Debris.Tiles, Dirs.Horizontal[rng.Next(4)]));
            }
        // The cube the floor is in, and the one over it, each meshed alone as a place stands them.
        var cubes = new List<List<ChunkMesh>>();
        foreach (int ky in new[] { -1, 0 })
        {
            Int3 min = new Int3(cube.X, ky, cube.Z) * G;
            cubes.Add(Mesher.Build(new ChunkWindow(grid, min, G), occupied, Place.Options(min, collision: false)));
        }
        int pairs = DrawnPlace(cubes, null, new Vector3(at.X + S / 2f, 0f, at.Z + S / 2f));
        Check(pairs == 0, $"tiles fallen on a ground floor, the floor's top a cube's edge: each cube meshed as the place does, none of them fights the floor ({pairs} pairs over {S * S} cells)");
    }

    /// <summary>
    /// A water works' standing water with a scrap of litter set in one of its wet cells, the scrap's middle sheet's top at the
    /// water's level (a hand over the floor): the water is drawn round it and nothing fights, seen as the place draws its
    /// cube of blocks and its water.
    /// </summary>
    void WaterOver(Random rng)
    {
        if (Works(rng, out Int3 wet) is not { } inst) return;
        inst.Blocks.Set(wet, new Block(BlockType.Scatter, Material.Cloth, new Rgb(0x8a, 0x80, 0x70), Role.Debris));
        int pairs = DrawnPlace(new[] { CubeOf(inst, wet) }, MeshBuild.Water(inst), new Vector3(wet.X + 0.5f, wet.Y + 0.5f, wet.Z + 0.5f), 2f);
        Check(pairs == 0, $"a scrap of litter set in a water works' standing water, its sheet's top at the water's level: the water is drawn round it, nothing fights ({pairs} pairs at {wet} in {inst.Layout.Name})");
    }

    /// <summary>
    /// A piece of a room's dressing standing in a water works' water, a face of it at the water's level as a room sets it down
    /// (on the floor, the room lifted its hair off it), facing up or down (the water is seen from both sides): the water is drawn
    /// round it and nothing fights, seen as the place draws its cube, its water and its dressing (a sewage works' rusted barrels'
    /// feet in its channels fought its water's underside, 52 pairs).
    /// </summary>
    void DressingInWater(Random rng)
    {
        Decor decor = Decor.Shared;
        float level = StandingWater.Depth - DecoPlanView.Lift;
        bool AtWater(DecoMeshData m) => m.Surfaces.Where((_, s) => (DecoSurface)s != DecoSurface.Glass).Any(d =>
            Enumerable.Range(0, d.Positions.Count / 3).Any(t => MathF.Abs(d.Normals[t * 3].Y) > 0.999f && Enumerable.Range(0, 3).Min(k => d.Positions[t * 3 + k].Y) <= level + 2e-4f
            && Enumerable.Range(0, 3).Max(k => d.Positions[t * 3 + k].Y) >= level - 2e-4f
            && System.Numerics.Vector3.Cross(d.Positions[t * 3 + 1] - d.Positions[t * 3], d.Positions[t * 3 + 2] - d.Positions[t * 3]).Length() > 8e-4f)); // (a face of 4 cm2 or more, either way, crossing the level or on it)
        // Every look a room stands on its floor, in every state, fall, cover and age it may be in: those with such a face.
        var looks = new List<DecoPlacement>();
        foreach (DecoPiece p in decor.Forge.Catalogue.Pieces.Where(p => p.Mount == DecoMount.Floor))
            foreach (DecoState st in p.States)
                foreach (DecoFall fall in st == DecoState.Knocked ? p.Falls : new[] { DecoFall.None })
                    foreach (DecoCover cover in st == DecoState.Overgrown ? new[] { DecoCover.Vines, DecoCover.Bloom } : st == DecoState.Buried ? new[] { DecoCover.Snow } : new[] { DecoCover.Vines })
                        foreach (DecoAge age in Enum.GetValues<DecoAge>())
                        {
                            var look = new DecoPlacement { Piece = p.Id, State = st, Fall = fall, Cover = cover, Palette = p.Palette, Age = age, X = 0.5f, Z = 0.5f };
                            if (AtWater(decor.Forge.Mesh(look.Look))) looks.Add(look);
                        }
        if (looks.Count == 0) { Check(false, "a look a room stands on its floor has a face at the water's level, to set in the water"); return; }
        if (Works(rng, out Int3 wet) is not { } inst) return;
        var room = new PlaceRoom { Module = 0, Corner = wet, Plan = new DecoPlan() };
        DecoPlacement pl = looks[rng.Next(looks.Count)];
        pl.Yaw = 90 * rng.Next(4);
        room.Plan.Placements.Add(pl);
        // Drawn as the place draws its water (laid among its blocks and its dressing on its worker) and a room's dressing.
        var more = new Node3D();
        more.AddChild(MeshBuild.Water(StandingWater.Of(inst, Place.DressingFaces(new[] { room }, new Dictionary<int, HashSet<int>>(), decor.Forge)), MeshBuild.StillWater()));
        var dressed = new Node3D { Position = new Vector3(room.Corner.X, room.Corner.Y + room.Floor + DecoPlanView.Lift, room.Corner.Z) };
        dressed.AddChild(DecoNode.Create(decor.Meshes, pl.Look, new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(pl.Yaw)), new Vector3(pl.X, pl.Y, pl.Z)), collide: false, lights: false));
        more.AddChild(dressed);
        int pairs = DrawnPlace(new[] { CubeOf(inst, wet) }, more, new Vector3(wet.X + 0.5f, wet.Y + 0.5f, wet.Z + 0.5f), 2f);
        Check(pairs == 0, $"a piece of a room's dressing standing in a water works' water, a face of it at the water's level: the water is drawn round it, nothing fights ({pairs} pairs: {pl} at {wet} in {inst.Layout.Name})");
    }

    /// <summary>A fresh water works with standing water, and one of its wet cells (eight tries; none fails).</summary>
    PoiInstance Works(Random rng, out Int3 wet)
    {
        PoiLibrary lib = WorldChoice.Library;
        FamilyDef works = lib.Family("water_works");
        wet = default;
        for (int k = 0; k < 8; k++)
        {
            PoiInstance p = PoiFactory.Generate(lib, works, rng.Next(works.Variants.Count), works.Rarity, PoiState.Abandoned, (ulong)rng.NextInt64());
            var cells = StandingWater.Cells(p).ToList();
            if (cells.Count == 0) continue;
            wet = cells[rng.Next(cells.Count)];
            return p;
        }
        Check(false, "a water works holds standing water (8 tries)");
        return null;
    }

    /// <summary>The cube of a place a cell is in, meshed as the place meshes it.</summary>
    static List<ChunkMesh> CubeOf(PoiInstance inst, Int3 cell)
    {
        Int3 min = new Int3(Down(cell.X, Place.GroupSize), Down(cell.Y, Place.GroupSize), Down(cell.Z, Place.GroupSize)) * Place.GroupSize;
        return Mesher.Build(new ChunkWindow(inst.Blocks, min, Place.GroupSize), inst.Layout.Occupied, Place.Options(min, collision: false));
    }

    static int Down(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;

    /// <summary>
    /// A place's cubes drawn as the game draws them, each cube's chunks merged into one mesh, with any other node of it (its
    /// water), gathered round a point as the drawn scene's check gathers them: the pairs that fight.
    /// </summary>
    int DrawnPlace(IEnumerable<IReadOnlyList<ChunkMesh>> cubes, Node3D more, Vector3 at, float within = float.PositiveInfinity)
    {
        var materials = new BlockMaterials(1.6f);
        var holder = new Node3D();
        AddChild(holder);
        foreach (IReadOnlyList<ChunkMesh> cube in cubes)
        {
            var mesh = new ArrayMesh();
            MeshBuild.Surface[] merged = MeshBuild.Merge(cube);
            for (int s = 0; s < merged.Length; s++) MeshBuild.AddSurface(mesh, merged[s], materials.BySurface[s]);
            holder.AddChild(new MeshInstance3D { Mesh = mesh });
        }
        if (more != null) holder.AddChild(more);
        var scene = new CoplanarScene();
        scene.Gather(holder, at, at, within);
        int pairs = scene.Fighting(Float).Count;
        holder.QueueFree();
        return pairs;
    }
}
