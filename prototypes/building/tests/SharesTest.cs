using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using static GalHack.Testing.Checks;

namespace BlockBuilding;

/// <summary>
/// A chunk drawn in shares on several hands (<see cref="ChunkMesher.Blocks"/>) comes to the very mesh one hand draws, and the bytes it is
/// handed to the engine as are the ones the engine itself makes of the same faces: on the stock craft and on structures of random blocks,
/// linings, glass, devices and damage, over chunk edges. Run with:
///   .\tools\test.ps1 -Project prototypes/building -Scene res://tests/SharesTest.tscn
/// </summary>
public partial class SharesTest : Node
{
    const int Rolled = 10;
    Catalogue _cat;

    public override void _Ready()
    {
        // A throw fails the test and ends it: left to the engine, the scene would stay open and the run hang.
        try { Run(); }
        catch (Exception e) { GD.PushError(e.ToString()); Fail($"the test threw: {e.GetType().Name}: {e.Message}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        _cat = GameData.Catalogue;
        Random rand = Rolls.Of(nameof(SharesTest));
        string stock = ProjectSettings.GlobalizePath("res://../slice/data/blueprints");
        var all = Directory.GetFiles(stock, "*.gbp").Order().Select(f => (Name: Path.GetFileNameWithoutExtension(f), Of: Blueprint.Load(File.ReadAllText(f), _cat, out _))).ToList();
        for (int i = 0; i < Rolled; i++) all.Add(($"rolled {i}", Roll(rand)));

        int chunks = 0, corners = 0, glass = 0, sheets = 0, devices = 0, worn = 0, surfaces = 0, moved = 0;
        var unlike = new List<string>();
        var bytes = new List<string>();
        ChunkMeshData one = new(), shared = new();
        foreach (var (name, s) in all)
        {
            for (int pass = 0; pass < 2; pass++) // (as it is made, then with some of it hit, a block here and there gone)
            {
                if (pass == 1) Hit(s, rand);
                foreach (Int3 c in s.Chunks.Keys.ToList())
                {
                    ChunkMesher.Blocks(s, c, one, colliders: false);
                    ChunkMesher.Blocks(s, c, shared, colliders: false, each: GalHack.Crew.Run);
                    chunks++;
                    (corners, glass, devices) = (corners + one.Opaque.VertexCount, glass + one.Glass.VertexCount, devices + one.Devices.Count);
                    if (Unlike(one, shared) is string what) unlike.Add($"{name}, chunk {c}{(pass == 1 ? ", hit" : "")}: {what}");
                    // Its devices' faces in it too, for the moving ones: some stand still among them.
                    foreach (var (look, at) in one.Devices) one.Add(DeviceMesh.Of(look), at, s.Grid.CellSize);
                    foreach (MeshBuffers b in one.Own.Values.Prepend(one.Glass).Prepend(one.Opaque))
                    {
                        if (b.VertexCount == 0) continue;
                        surfaces++;
                        if (b.Move1.Count > 0) moved++;
                        if (Told(b) is string which) bytes.Add($"{name}, chunk {c}, {b.VertexCount} corners: {which}");
                    }
                }
            }
            sheets += s.Blocks().Sum(b => Dirs.All.Count(d => s.LiningAt(b.pos, d).Kind != LiningKind.None));
            worn += s.Blocks().Count(b => Damage.Bucket(b.block.Hp, _cat.MaxHp(b.block)) > 0);
        }
        if (glass < 200 || sheets < 500 || devices < 200 || worn < 100 || moved < 10) throw new InvalidOperationException($"SET-UP MISS: {glass} corners of glass, {sheets} faces lined, {devices} devices, {worn} blocks worn, {moved} surfaces that move");
        GD.Print($"  ({all.Count} structures, {chunks} chunks drawn both ways, {corners} corners, {glass} of glass; {sheets} faces lined, {devices} devices, {worn} blocks worn; {surfaces} surfaces, {moved} with moving pieces)");
        Check(unlike.Count == 0, $"a chunk drawn in shares is the mesh one hand draws, corner for corner ({unlike.Count} of {chunks} not; {unlike.FirstOrDefault() ?? "-"})");
        Check(bytes.Count == 0, $"a surface's bytes are the ones the engine makes of the same faces ({bytes.Count} of {surfaces} not; {bytes.FirstOrDefault() ?? "-"})");
    }

    /// <summary>What two drawings of a chunk differ in, if they do.</summary>
    static string Unlike(ChunkMeshData a, ChunkMeshData b) => Unlike(a.Opaque, b.Opaque) is string o ? "solid " + o : Unlike(a.Glass, b.Glass) is string g ? "glass " + g
        : !a.Devices.SequenceEqual(b.Devices) ? "devices" : !a.Smoking.SequenceEqual(b.Smoking) ? "what smokes" : !a.Ajar.SetEquals(b.Ajar) ? "open doors" : null;

    static string Unlike(MeshBuffers a, MeshBuffers b) => !Same(a.Vertices, b.Vertices) ? $"corners ({a.VertexCount} and {b.VertexCount})" : !Same(a.Normals, b.Normals) ? "normals" : !Same(a.Colors, b.Colors) ? "colours"
        : !Same(a.UVs, b.UVs) || !Same(a.UV2s, b.UV2s) ? "patterns" : !Same(a.Indices, b.Indices) ? "triangles" : !Same(a.Move1, b.Move1) || !Same(a.Move2, b.Move2) ? "motion" : null;

    /// <summary>Bit for bit.</summary>
    static bool Same<T>(List<T> a, List<T> b) where T : struct => MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(a)).SequenceEqual(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(b)));

    /// <summary>What of a surface as it is handed over isn't what the engine makes of the same lists.</summary>
    static string Told(MeshBuffers b)
    {
        var ours = ChunkMesher.Mesh(new Godot.Collections.Array { b.Surface(null, GalHack.Crew.Run) });
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = b.Vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = b.Normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = b.Colors.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = b.UVs.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = b.UV2s.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = b.Indices.ToArray();
        bool moves = b.Move1.Count == b.VertexCount * 4;
        if (moves) (arrays[(int)Mesh.ArrayType.Custom1], arrays[(int)Mesh.ArrayType.Custom2]) = (b.Move1.ToArray(), b.Move2.ToArray());
        var theirs = new ArrayMesh();
        theirs.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, moves ? MeshBuffers.MoveFormat : 0);
        using Godot.Collections.Dictionary mine = RenderingServer.MeshGetSurface(ours.GetRid(), 0), its = RenderingServer.MeshGetSurface(theirs.GetRid(), 0);
        // (Given lists, the engine adds tangents of its own after each normal, which none of our shaders reads: they are left out.)
        const long Tangent = (long)Mesh.ArrayFormat.FormatTangent;
        bool added = (its["format"].AsInt64() & Tangent) != 0;
        foreach (string whole in new[] { "primitive", "format", "vertex_count", "index_count" })
            if (mine[whole].AsInt64() != (whole == "format" ? its[whole].AsInt64() & ~Tangent : its[whole].AsInt64())) return $"{whole} {mine[whole]}, the engine's {its[whole]}";
        foreach (string list in new[] { "vertex_data", "attribute_data", "index_data" })
        {
            byte[] m = mine[list].AsByteArray(), t = its[list].AsByteArray();
            if (t.Length == 0) return $"SET-UP MISS: the engine gives no {list} back";
            if (added && list == "vertex_data") t = t.Where((_, i) => i < b.VertexCount * 12 || (i - b.VertexCount * 12) % 8 < 4).ToArray();
            if (m.Length != t.Length) return $"{list} of {m.Length} bytes, the engine's {t.Length}";
            int off = Enumerable.Range(0, m.Length).Count(i => m[i] != t[i]);
            if (off > 0) return $"{off} of {m.Length} bytes of {list}, the first at {Enumerable.Range(0, m.Length).First(i => m[i] != t[i])}";
        }
        Aabb a = mine["aabb"].AsAabb(), z = its["aabb"].AsAabb();
        return a.IsEqualApprox(z) ? null : $"box {a}, the engine's {z}";
    }

    /// <summary>A structure of random blocks over a few chunks: plates in every shape, faces covered, glass in every frame, devices, and paint.</summary>
    Structure Roll(Random rand)
    {
        var s = new Structure(_cat);
        Int3 from = new(rand.Next(-30, 10), rand.Next(-30, 10), rand.Next(-30, 10)), size = new(rand.Next(10, 26), rand.Next(4, 12), rand.Next(10, 26));
        string[] solid = { "iron-plated", "iron-plated", "glass-plated" };
        BlockType[] stand = _cat.Types.Where(t => t is { IsArmor: false, IsCore: false } && t.Size == new Int3(1, 1, 1)).ToArray();
        for (int x = 0; x < size.X; x++)
            for (int y = 0; y < size.Y; y++)
                for (int z = 0; z < size.Z; z++)
                {
                    Int3 at = from + new Int3(x, y, z);
                    bool shell = x == 0 || y == 0 || z == 0 || x == size.X - 1 || y == size.Y - 1 || z == size.Z - 1;
                    double roll = rand.NextDouble();
                    if (shell ? roll < 0.06 : roll < 0.86) continue;
                    BlockType t = !shell && rand.Next(3) == 0 ? stand[rand.Next(stand.Length)] : _cat.Type(solid[rand.Next(solid.Length)]);
                    Block b = Building.Make(s, t);
                    b.Rot = (byte)rand.Next(Orientations.Count);
                    if (t.IsArmor && rand.Next(4) == 0) b.Shape = (byte)rand.Next(_cat.Shapes.Count);
                    foreach (Dir d in Dirs.All) if (rand.Next(6) == 0) b.Paint[d] = s.Palette.Intern(new Paint((uint)rand.Next(1 << 24), (uint)rand.Next(1 << 24), default, 0, (byte)rand.Next(3)));
                    s.Set(at, b);
                }
        LiningKind[] kinds = Enum.GetValues<LiningKind>().Where(k => k != LiningKind.None).ToArray();
        foreach (var (p, _) in s.Blocks().ToList())
            foreach (Dir d in Dirs.All)
                if (rand.Next(3) == 0) s.SetLining(p, d, new Lining(kinds[rand.Next(kinds.Length)], rand.Next(2), rand.Next(3)));
        return s;
    }

    /// <summary>Some of its blocks worn, dented and holed, and a few shot out.</summary>
    void Hit(Structure s, Random rand)
    {
        foreach (var (p, b) in s.Blocks().ToList())
        {
            if (b.IsFiller || rand.Next(8) != 0) continue;
            if (_cat.Types[b.Type].IsArmor && rand.Next(6) == 0) s.Clear(p);
            else s.SetHp(p, _cat.MaxHp(b) * (0.05f + 0.9f * rand.NextSingle()));
        }
    }
}
