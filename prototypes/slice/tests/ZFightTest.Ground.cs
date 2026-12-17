using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Deco;
using GalHack.Geometry;
using GalHack.Structures.Presentation;
using GalHack.Terrain;
using GalHack.Testing;
using Godot;
using PlanetSurface.Infra;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Places;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using NV3 = System.Numerics.Vector3;
using NV4 = System.Numerics.Vector4;
using PStructure = PoiGenerator.Gen.Structure;
using PInt3 = PoiGenerator.Gen.Int3;
using TInt3 = TerrainDigging.Terrain.Int3;
using TChunk = TerrainDigging.Terrain.ChunkMesh;

namespace Slice.Tests;

/// <summary>
/// The ground against what is set on it and into it (T1.7b slice 4), on cases set up directly on the world's own land and drawn
/// as the game draws them, the ground as the streamer meshes it: a yard's slab laid on a place's levelled pad at the ground's
/// height, flavour ruins with what they spilled round them, a base's floor set into a slope to the ground's height, and a missile silo's and an old mine's levels sunk below the
/// bedrock. None of them fights the ground.
/// </summary>
public partial class ZFightTest
{
    void GroundCases(Random rng)
    {
        PlanetWorld world = _game.Zone.Planet;
        Slab(world, rng);
        Ruins(world, rng);
        Floor(world, rng);
        Sunk(world, rng, "missile_silo");
        Sunk(world, rng, "old_mine");
    }

    /// <summary>A random point of the world's dry land that <paramref name="ok"/> takes, and the ground's height there.</summary>
    (double X, double Z, float Y)? Land(PlanetWorld world, Random rng, Func<double, double, float, bool> ok)
    {
        for (int t = 0; t < 4000; t++)
        {
            double x = rng.NextDouble() * world.Width, z = rng.NextDouble() * world.Height;
            float y = world.Source.SurfaceHeight(x, z);
            if (y > world.Source.WaterLevel + 2f && ok(x, z, y)) return (x, z, y);
        }
        return null;
    }

    /// <summary>The ground of a store round a box of world points as the streamer meshes it (cut at any structure standing in it), as nodes named Ground.</summary>
    static Node3D Ground(ChunkStore store, NV3 lo, NV3 hi)
    {
        var node = new Node3D { Name = "Ground" };
        foreach (TChunk m in GroundChunks(store, lo, hi))
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = m.Positions.Select(p => new Vector3(p.X, p.Y, p.Z)).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = m.Normals.Select(p => new Vector3(p.X, p.Y, p.Z)).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = m.Indices;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            node.AddChild(new MeshInstance3D { Mesh = mesh });
        }
        return node;
    }

    static IEnumerable<TChunk> GroundChunks(ChunkStore store, NV3 lo, NV3 hi)
    {
        var mesher = new SurfaceNetsMesher();
        TInt3 cl = ChunkStore.ChunkOf(new TInt3((int)MathF.Floor(lo.X), (int)MathF.Floor(lo.Y), (int)MathF.Floor(lo.Z)));
        TInt3 ch = ChunkStore.ChunkOf(new TInt3((int)MathF.Floor(hi.X), (int)MathF.Floor(hi.Y), (int)MathF.Floor(hi.Z)));
        for (int y = cl.Y; y <= ch.Y; y++)
            for (int z = cl.Z; z <= ch.Z; z++)
                for (int x = cl.X; x <= ch.X; x++)
                {
                    TChunk m = mesher.Build(store.CaptureNeighborhood(new TInt3(x, y, z)));
                    if (!m.IsEmpty) yield return m;
                }
    }

    /// <summary>Where a pair lies (the middle of its first face, in the frame its faces were gathered in), how it faces, how far apart and how big.</summary>
    static string Where(IReadOnlyList<Coplanar.Face> faces, Coplanar.Pair p)
    {
        Coplanar.Face f = faces[p.P];
        NV3 mid = (f.A + f.B + f.C) / 3f, n = Coplanar.Front(f);
        return System.FormattableString.Invariant($" ({mid.X:F2}, {mid.Y:F3}, {mid.Z:F2}) facing ({n.X:F2}, {n.Y:F2}, {n.Z:F2}), {p.Gap * 1000f:F2} mm apart over {p.Area * 1e4f:F1} cm2");
    }

    /// <summary>Pairs that fight between the ground (what the node named Ground holds) and the rest of what a holder draws, gathered round a point.</summary>
    List<string> GroundPairs(Node3D holder, Vector3 at, float within)
    {
        AddChild(holder);
        // Every chunk of the ground is one source, whatever its own node is called.
        var scene = new CoplanarScene { Label = n => n.GetParent()?.Name == "Ground" ? "Ground" : CoplanarScene.DefaultLabel(n) };
        scene.Gather(holder, at, at, within);
        bool G(Coplanar.Face f) => scene.Sources[f.Source] == "Ground";
        List<string> pairs = scene.Fighting(Float).Where(p => G(scene.Faces[p.P]) != G(scene.Faces[p.Q])).Select(p => Where(scene.Faces, p)).ToList();
        holder.QueueFree();
        return pairs;
    }

    /// <summary>
    /// A yard's slab laid on a place's levelled pad, off one side of its footprint on the pad's apron, at the ground's height as a
    /// tile lays what it puts on the ground (an abutment's top, a plate, a road's deck), drawn as the tile is cut and drawn.
    /// </summary>
    void Slab(PlanetWorld world, Random rng)
    {
        var pads = world.Pois.Where(p => p.Stamp is { Shape: StampShape.Pad, Apron: >= 4f }).Select(p => p.Stamp).ToList();
        if (pads.Count == 0) { Check(false, "the world has places on levelled pads to lay a slab by"); return; }
        int laid = 0, pairs = 0;
        string seen = "";
        for (int k = 0; k < 12; k++)
        {
            TerrainStamp s = pads[rng.Next(pads.Count)];
            int side = rng.Next(4);
            double x = side switch { 0 => s.MinX - 2.0, 1 => s.MaxX + 2.0, _ => s.MinX + rng.NextDouble() * (s.MaxX - s.MinX) };
            double z = side switch { 2 => s.MinZ - 2.0, 3 => s.MaxZ + 2.0, _ => s.MinZ + rng.NextDouble() * (s.MaxZ - s.MinZ) };
            double ox = Math.Floor(x / InfraLayer.TileSize) * InfraLayer.TileSize, oz = Math.Floor(z / InfraLayer.TileSize) * InfraLayer.TileSize;
            var b = new TileBuilder(world, ox, oz);
            float y = b.Ground(x, z);
            NV3 c = b.Local(x, y, z);
            b.Quad(c + new NV3(-0.75f, 0, -0.75f), c + new NV3(0.75f, 0, -0.75f), c + new NV3(0.75f, 0, 0.75f), c + new NV3(-0.75f, 0, 0.75f), DecoRgb.Hex("8d8a84"), DecoSurface.Matte);
            b.Cut();
            var holder = new Node3D();
            Node3D tile = b.ToNode("Infra");
            tile.Position = new Vector3((float)ox, 0f, (float)oz);
            holder.AddChild(tile);
            holder.AddChild(Ground(world.Terrain.Store, new NV3((float)x - 2f, y - 2f, (float)z - 2f), new NV3((float)x + 2f, y + 2f, (float)z + 2f)));
            List<string> fights = GroundPairs(holder, new Vector3((float)x, y, (float)z), 3f);
            pairs += fights.Count;
            laid++;
            if (fights.Count > 0 && seen.Length < 200) seen += System.FormattableString.Invariant($" at ({x:F1}, {z:F1}): {fights.Count}, e.g. {fights[0]}");
        }
        Check(laid > 0 && pairs == 0, $"a yard's slab laid on a place's levelled pad at the ground's height, cut and drawn as a tile is: none of it fights the ground ({pairs} pairs over {laid} slabs{seen})");
    }

    /// <summary>The world's flavour ruins, each spawned, meshed and set on its ground as its tile does: what decay spilled round them lies on the ground.</summary>
    void Ruins(PlanetWorld world, Random rng)
    {
        var all = InfraLayer.RuinPieces(world).ToList();
        if (all.Count == 0) { Check(false, "the world has flavour ruins to stand"); return; }
        int pairs = 0;
        string seen = "";
        foreach (InfraLayer.Piece piece in all)
        {
            double ox = Math.Floor(piece.X / InfraLayer.TileSize) * InfraLayer.TileSize, oz = Math.Floor(piece.Z / InfraLayer.TileSize) * InfraLayer.TileSize;
            var b = new TileBuilder(world, ox, oz);
            piece.Emit(b);
            b.Cut();
            var holder = new Node3D();
            Node3D tile = b.ToNode("Infra");
            tile.Position = new Vector3((float)ox, 0f, (float)oz);
            holder.AddChild(tile);
            // A ruin and its yard: 40 m round its middle takes in the biggest.
            var mid = new NV3((float)piece.X, b.Ground(piece.X, piece.Z), (float)piece.Z);
            holder.AddChild(Ground(world.Terrain.Store, mid - new NV3(40f, 16f, 40f), mid + new NV3(40f, 16f, 40f)));
            List<string> fights = GroundPairs(holder, new Vector3(mid.X, mid.Y, mid.Z), 40f);
            pairs += fights.Count;
            if (fights.Count > 0 && seen.Length < 200) seen += System.FormattableString.Invariant($" at ({piece.X:F0}, {piece.Z:F0}): {fights.Count}, e.g. {fights[0]}");
        }
        Check(pairs == 0, $"the world's flavour ruins stood on their ground as their tiles stand them, cut and drawn: none of what they hold or spilled fights the ground ({pairs} pairs over {all.Count} ruins{seen})");
    }
    /// <summary>
    /// A base's floor (a slab of steel blocks) set into a slope to the ground's height at its middle, the ground cleared and drawn
    /// flush against its blocks (terrain-digging's rule 4), and its blocks meshed as a base's are: the ground rising through the
    /// floor's top never fights it.
    /// </summary>
    void Floor(PlanetWorld world, Random rng)
    {
        GalHack.Structures.Catalogue cat = _game.Zone.Data.Catalogue;
        GalHack.Structures.BlockType steel = cat.Type("steel");
        const int N = 6;
        int floors = 0, pairs = 0;
        string seen = "";
        for (int k = 0; k < 6; k++)
        {
            // Gently sloping natural ground: the floor's top crosses it.
            if (Land(world, rng, (px, pz, _) => world.Source.StampWeight(px, pz) <= 0f && MathF.Abs(world.Source.SurfaceHeight(px + 3, pz) - world.Source.SurfaceHeight(px - 3, pz)) is > 0.05f and < 0.6f) is not { } spot)
            { Check(false, "the world has gently sloping land to set a floor into"); return; }
            var (x, z, y) = spot;
            var s = new GalHack.Structures.Structure(cat);
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                    s.Set(new GalHack.Structures.Int3(i, 0, j), GalHack.Structures.Building.Make(s, steel));
            // Cell (i, 0, j) is centred on (i, 0, j) of the base's frame; the floor's top at the ground's height in its middle.
            var origin = new NV3((float)x - (N - 1) / 2f, y - 0.5f, (float)z - (N - 1) / 2f);
            var store = new ChunkStore(new BaseCache(world.Source));
            foreach (var (c, _) in s.Blocks().ToList())
            {
                var at = origin + new NV3(c.X, c.Y, c.Z);
                store.ClearForStructure(new VolumeKey(1, c.X, c.Y, c.Z), StructureVolume.AxisAligned(at - new NV3(0.5f), at + new NV3(0.5f)));
            }
            // In a frame round the floor's middle, as the drawn scene's check gathers it.
            var mid = new NV3((float)x, y, (float)z);
            var faces = new List<Coplanar.Face>();
            foreach (GalHack.Structures.Int3 chunk in s.Chunks.Keys.ToList())
            {
                var built = new List<Coplanar.Face>();
                Faces(ChunkMesher.Build(s, chunk, colliders: false).Opaque, built);
                faces.AddRange(built.Select(f => f with { A = f.A + origin - mid, B = f.B + origin - mid, C = f.C + origin - mid }));
            }
            foreach (TChunk m in GroundChunks(store, mid - new NV3(N), mid + new NV3(N)))
                for (int i = 0; i + 2 < m.Indices.Length; i += 3)
                {
                    int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
                    faces.Add(new Coplanar.Face(m.Positions[a] - mid, m.Positions[b] - mid, m.Positions[c] - mid, m.Normals[a] + m.Normals[b] + m.Normals[c], Coplanar.Look(-7, NV4.One), 1));
                }
            var fights = Coplanar.Fighting(faces, _ => Coplanar.Reach.Structure, Float).Where(p => faces[p.P].Source != faces[p.Q].Source).ToList();
            pairs += fights.Count;
            floors++;
            if (fights.Count > 0 && seen.Length < 200) seen += $" ({x:F0}, {z:F0}): {fights.Count}, e.g. {Where(faces, fights[0])}";
        }
        Check(floors > 0 && pairs == 0, $"a base's floor set into a slope to the ground's height, the ground drawn flush against it: the ground rising through its top never fights it ({pairs} pairs over {floors} floors:{seen})");
    }

    /// <summary>
    /// A place dug deep (a missile silo, an old mine) stamped into the world's land as a place is (its rooms opened, its walls
    /// holding the ground back), its pad
    /// at the lowest ground round it so its deep levels lie under the bedrock, the ground meshed as the streamer meshes it and
    /// the silo as a place draws it: none of its faces fights the ground.
    /// </summary>
    void Sunk(PlanetWorld world, Random rng, string id)
    {
        PoiLibrary lib = Slice.Game.WorldChoice.Library;
        FamilyDef family = lib.Family(id);
        PoiInstance inst = null;
        for (int k = 0; k < 8 && inst == null; k++)
        {
            try { inst = PoiFactory.Generate(lib, family, rng.Next(family.Variants.Count), family.Rarity, PoiState.Abandoned, (ulong)rng.NextInt64()); }
            catch (Exception) { inst = null; }
            if (inst != null && inst.Layout.Occupied.Min.Y > -32) inst = null;
        }
        if (inst == null) { Check(false, $"a {id} with levels 32 m down is generated (8 tries)"); return; }
        CellMask occ = inst.Layout.Occupied;
        if (Land(world, rng, (x, z, _) => world.Source.StampWeight(x, z) <= 0f) is not { } spot) { Check(false, $"the world has dry land to stamp a {id} into"); return; }
        var (cx, cz, _) = spot;
        // Its pad at the lowest ground within 60 m: the bedrock lies 30 m under the lowest ground round it.
        float pad = float.MaxValue;
        for (int i = -6; i <= 6; i++)
            for (int j = -6; j <= 6; j++) pad = MathF.Min(pad, world.Source.SurfaceHeight(cx + i * 10, cz + j * 10));
        int padY = (int)MathF.Floor(pad), ox = (int)Math.Floor(cx) - occ.Min.X - occ.Size.X / 2, oz = (int)Math.Floor(cz) - occ.Min.Z - occ.Size.Z / 2;
        // Opened and walled as a place's stamp is (PoiSiting).
        int carveMin = PStructure.OpensFrom(occ), carveH = Math.Max(0, -carveMin);
        var carve = new bool[carveH * occ.Size.Z * occ.Size.X];
        var walls = new bool[carve.Length];
        for (int y = 0; y < carveH; y++)
            for (int z = 0; z < occ.Size.Z; z++)
                for (int x = 0; x < occ.Size.X; x++)
                {
                    var cell = new PInt3(occ.Min.X + x, carveMin + y, occ.Min.Z + z);
                    carve[(y * occ.Size.Z + z) * occ.Size.X + x] = PStructure.Opens(inst.Layout.Blocks, occ, cell);
                    walls[(y * occ.Size.Z + z) * occ.Size.X + x] = PStructure.OuterWall(inst.Layout.Blocks, occ, cell);
                }
        var stamp = new TerrainStamp(family.Name, ox + occ.Min.X, oz + occ.Min.Z, ox + occ.Min.X + occ.Size.X, oz + occ.Min.Z + occ.Size.Z, padY, 4f, 24f, world.Width, world.Height,
            ox + occ.Min.X, padY + carveMin, oz + occ.Min.Z, occ.Size.X, carveH, occ.Size.Z, carve) { Walls = walls };
        var store = new ChunkStore(new BaseCache(new PlanetTerrainSource(world.Map, new[] { stamp })));
        var origin = new NV3(ox, padY, oz);
        var faces = new List<Coplanar.Face>();
        foreach (PoiGenerator.Gen.ChunkMesh chunk in Mesher.Build(inst.Blocks, occ, Place.Options(inst.Blocks.Min, collision: false)))
            for (int si = 0; si < chunk.Surfaces.Length; si++)
            {
                if ((PoiGenerator.Gen.Surface)si == PoiGenerator.Gen.Surface.Glass) continue;
                MeshBuffer m = chunk.Surfaces[si];
                for (int t = 0; t + 2 < m.Indices.Count; t += 3)
                {
                    int i0 = m.Indices[t], i1 = m.Indices[t + 1], i2 = m.Indices[t + 2];
                    NV3 P(int i) => new(m.Positions[i * 3], m.Positions[i * 3 + 1], m.Positions[i * 3 + 2]);
                    NV3 Nm(int i) => new(m.Normals[i * 3], m.Normals[i * 3 + 1], m.Normals[i * 3 + 2]);
                    var col = new NV4(m.Colors[i0 * 4], m.Colors[i0 * 4 + 1], m.Colors[i0 * 4 + 2], m.Colors[i0 * 4 + 3]);
                    faces.Add(new Coplanar.Face(P(i0), P(i1), P(i2), Nm(i0) + Nm(i1) + Nm(i2), Coplanar.Look(si * 1000 + (int)m.Codes[i0 * 2], col), 0));
                }
            }
        int placeFaces = faces.Count;
        NV3 lo = origin + new NV3(occ.Min.X, occ.Min.Y, occ.Min.Z), hi = lo + new NV3(occ.Size.X, occ.Size.Y, occ.Size.Z);
        foreach (TChunk m in GroundChunks(store, lo - new NV3(2), hi + new NV3(2)))
            for (int i = 0; i + 2 < m.Indices.Length; i += 3)
            {
                int a = m.Indices[i], b = m.Indices[i + 1], c = m.Indices[i + 2];
                faces.Add(new Coplanar.Face(m.Positions[a] - origin, m.Positions[b] - origin, m.Positions[c] - origin, m.Normals[a] + m.Normals[b] + m.Normals[c], Coplanar.Look(-7, NV4.One), 1));
            }
        var fights = Coplanar.Fighting(faces, _ => Coplanar.Reach.Place, Float).Where(p => faces[p.P].Source != faces[p.Q].Source).ToList();
        int deep = fights.Count(p => faces[p.P].A.Y < -PlanetTerrainSource.BedrockDepth + 4);
        string seen = string.Join(";", fights.Take(3).Select(p => Where(faces, p)));
        Check(fights.Count == 0, $"a {id} stamped into the land, its levels down to {occ.Min.Y} m under its pad at the lowest ground round it, drawn against the ground as the streamer draws it: none of its faces fights the ground ({fights.Count} pairs, {deep} of them 26 m down or more; {placeFaces} faces of the place, {faces.Count - placeFaces} of the ground{(seen.Length > 0 ? $"; e.g. {seen}" : "")})");
    }
}
