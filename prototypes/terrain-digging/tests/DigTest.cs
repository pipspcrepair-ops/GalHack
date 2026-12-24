using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using TerrainDigging.Terrain;
using NVector3 = System.Numerics.Vector3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace TerrainDigging;

/// <summary>
/// Headless proof of the digging rules. Run with:
///   godot --headless --path prototypes/terrain-digging res://tests/DigTest.tscn
/// Exits 0 if every check passes, 1 if any fails. Every check drives the pure terrain core
/// directly: no scene.
/// </summary>
public partial class DigTest : Node
{
    const int Seed = 1977;

    string _saveDir;

    public override void _Ready()
    {
        _saveDir = ProjectSettings.GlobalizePath("res://saves/test");
        RunAll();
    }

    void RunAll()
    {
        var total = Stopwatch.StartNew();
        try
        {
            // "-- --flush" runs only the flush-contact checks (quick, headless), for working on them.
            bool flushOnly = OS.GetCmdlineUserArgs().Contains("--flush");
            if (flushOnly)
            {
                Section("Blocks meet the ground flush");
                TestFlushContact();
                TestFlushSeams();
                TestFlushRemoval();
                TestFlushDeterminism();
                TestManyBlocks();
                TestFlushAtPlanetScale();
                TestBasesLeaveNoFold();
                TestClipTiming();
            }
            else RunEverything();
        }
        catch (Exception e)
        {
            Fail($"exception: {e}");
        }
        finally
        {
            try
            {
                if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        GD.Print("");
        GD.Print(Checks.Failures == 0
            ? $"ALL PASSED ({Checks.Total} checks in {total.Elapsed.TotalSeconds:F1} s)"
            : $"{Checks.Failures} OF {Checks.Total} CHECK(S) FAILED");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    void RunEverything()
    {
        Section("Terrain core");
        TestRemoveOnly();
        TestBedrock();
        TestDigAnywhere();
        TestBlocksClearTerrain();
        TestCraterCap();
        TestWaterStaysPut();
        TestGeneratorCaves();
        TestFloatingIsland();
        Section("Edit log, replication and saves");
        TestReplication();
        TestRoundTrip();
        TestAtomicSave();
        TestLoadAudit();
        Section("Mesher");
        TestSeams();
        TestMeshTimingSingleThread();
        Section("Blocks meet the ground flush");
        TestFlushContact();
        TestFlushSeams();
        TestFlushRemoval();
        TestFlushDeterminism();
        TestManyBlocks();
        TestFlushAtPlanetScale();
        TestBasesLeaveNoFold();
        TestClipTiming();
    }

    // ---- Terrain core -----------------------------------------------------------------

    /// <summary>Rule 1: a thousand random operations of every kind, and solid cells never increase.</summary>
    void TestRemoveOnly()
    {
        var store = NewStore();
        var rng = new Random(20261104);
        var region = new CellBox(new Int3(-48, -40, -48), new Int3(48, 64, 48));
        int initial = store.CountSolid(region);
        int increased = 0, misaccounted = 0, removedTotal = 0;
        var kinds = new int[6];

        for (int op = 0; op < 1000; op++)
        {
            Int3 at = RandomSurfaceCell(store, rng, 40);
            at = new Int3(at.X, at.Y - rng.Next(0, 34), at.Z); // some deep enough to hit bedrock
            var box = new CellBox(at - new Int3(7, 7, 7), at + new Int3(8, 8, 8));
            int before = store.CountSolid(box);

            int kind = rng.Next(100) switch { < 55 => 0, < 70 => 1, < 80 => 2, < 90 => 3, < 95 => 4, _ => 5 };
            kinds[kind]++;
            int removed = kind switch
            {
                0 => store.Dig(at, (float)rng.NextDouble() * 3f).Removed.Count,
                1 => store.DigCells(ChunkStore.BoxCells(CellBox.FromSize(at, new Int3(rng.Next(1, 4), rng.Next(1, 4), rng.Next(1, 4))))).Removed.Count,
                2 => store.Crater(at.Center, (float)rng.NextDouble() * 9f).Removed.Count,
                3 => store.PlaceStructure(CellBox.FromSize(at, new Int3(2, 2, 2))) is { Verdict: PlaceVerdict.Placed } p ? p.Cleared.Removed.Count : 0,
                4 => store.ApplyDiff(RandomDiff(store, rng, at)).Applied,
                _ => store.DigCells(new[] { at, at, at }).Removed.Count, // duplicates in one edit
            };
            int after = store.CountSolid(box);
            if (after > before) increased++;
            if (before - after != removed) misaccounted++;
            removedTotal += removed;
        }

        int final = store.CountSolid(region);
        Check(increased == 0 && misaccounted == 0 && final <= initial,
            $"remove-only: 1000 random edits never added a solid cell ({removedTotal:N0} removed; " +
            $"{kinds[0]} digs, {kinds[1]} boxes, {kinds[2]} craters, {kinds[3]} blocks, {kinds[4]} diffs, {kinds[5]} duplicates)");
        Check(initial - final == removedTotal && store.RemovedCount == removedTotal,
            $"every removal is accounted for: {initial:N0} → {final:N0} solid cells in a 96×104×96 m region");
    }

    EditLog RandomDiff(ChunkStore store, Random rng, Int3 near)
    {
        // A replicated diff: mostly real removals, some repeats, never anything else.
        var log = new EditLog();
        for (int i = 0; i < 12; i++)
        {
            var cell = new Int3(near.X + rng.Next(-2, 3), near.Y + rng.Next(-2, 3), near.Z + rng.Next(-2, 3));
            CellMaterial m = store.BaseMaterialAt(cell);
            if (m != CellMaterial.Air && m != CellMaterial.Bedrock) log.Add(cell);
        }
        return log;
    }

    /// <summary>Rule 2: bedrock about 30 m below the original surface refuses every kind of edit.</summary>
    void TestBedrock()
    {
        var store = NewStore();
        int checkedColumns = 0, wrongDepth = 0;
        Int3 sample = default;
        for (int x = -60; x <= 60; x += 15)
            for (int z = -60; z <= 60; z += 15)
            {
                float h = store.Source.SurfaceHeight(x + 0.5f, z + 0.5f);
                int y = (int)MathF.Floor(h);
                while (store.BaseMaterialAt(new Int3(x, y, z)) != CellMaterial.Bedrock) y--;
                float depth = h - (y + 0.5f);
                if (depth < 29f || depth > 31.5f) wrongDepth++;
                checkedColumns++;
                sample = new Int3(x, y, z);
            }
        Check(wrongDepth == 0, $"bedrock starts 30 m below the original surface ({checkedColumns} columns checked)");

        EditResult dig = store.DigCells(new[] { sample });
        Check(dig.Headline == Verdict.Bedrock && dig.Removed.Count == 0 && store.IsSolid(sample),
            $"the tool is refused on bedrock at {sample} (result: {dig.Headline})");

        EditResult crater = store.Crater(sample.Center, ChunkStore.MaxCraterRadius);
        bool bedrockIntact = ChunkStore.SphereCells(sample, 4f).All(c => store.BaseMaterialAt(c) != CellMaterial.Bedrock || store.IsSolid(c));
        Check(crater.Bedrock > 0 && bedrockIntact, $"a crater at bedrock depth leaves bedrock intact ({crater.Bedrock} bedrock cells refused, {crater.Removed.Count} rock removed)");

        PlaceResult block = store.PlaceStructure(CellBox.FromSize(sample - new Int3(0, 0, 0), new Int3(2, 2, 2)));
        Check(block.Verdict == PlaceVerdict.Bedrock, $"a block can't be placed into bedrock (result: {block.Verdict})");
    }

    /// <summary>
    /// Rule 3, dig anywhere: the tool, craters and building all cut the ground under and right
    /// next to a structure and a POI, as in Empyrion, and the structure stays exactly where it was.
    /// </summary>
    void TestDigAnywhere()
    {
        var store = NewStore();
        Int3 top = SurfaceCell(store, 30, 34);
        var box = CellBox.FromSize(new Int3(top.X, top.Y, top.Z), new Int3(2, 2, 2));
        PlaceResult placed = store.PlaceStructure(box);
        Check(placed.Verdict == PlaceVerdict.Placed, $"block placed at {box.Min} for the dig-anywhere test");
        int id = placed.Structure.Id;
        StructureVolume volume = store.Volumes[VolumeKey.ForBlock(id)];

        Int3 under = new(box.Min.X, box.Min.Y - 1, box.Min.Z);
        Int3 beside = new(box.Max.X, box.Min.Y - 1, box.Min.Z);
        Int3 deep = new(box.Min.X + 1, box.Min.Y - 6, box.Min.Z + 1);
        var dug = new[] { under, beside, deep }.Select(c => (c, r: store.DigCells(new[] { c }))).ToList();
        Check(dug.All(t => t.r.Removed.Count == 1 && !store.IsSolid(t.c)), "the tool digs the ground under, beside and 6 m below a block");

        // Tunnel right under it: a 2 m passage across its whole footprint, a cell below its base.
        var tunnel = new List<Int3>();
        for (int x = box.Min.X - 3; x < box.Max.X + 3; x++)
            for (int y = box.Min.Y - 3; y < box.Min.Y - 1; y++)
                for (int z = box.Min.Z; z < box.Max.Z; z++)
                    tunnel.Add(new Int3(x, y, z));
        int solidBefore = tunnel.Count(store.IsSolid);
        EditResult t = store.DigCells(tunnel);
        bool stays = store.Structures.Count == 1 && store.Structures[0] == placed.Structure && store.Volumes[VolumeKey.ForBlock(id)].Equals(volume);
        Check(t.Removed.Count == solidBefore && solidBefore > 0 && tunnel.All(c => !store.IsSolid(c)) && stays,
            $"a tunnel dug right under the block takes all {solidBefore} cells, and the block stays exactly where it was built");

        EditResult crater = store.Crater(new NVector3(box.Max.X + 1.5f, box.Min.Y, box.Min.Z + 1f), ChunkStore.MaxCraterRadius);
        int besideCut = crater.Removed.Count(r => r.Cell.X == box.Max.X && r.Cell.Z >= box.Min.Z && r.Cell.Z < box.Max.Z);
        int underCut = crater.Removed.Count(r => r.Cell.Y < box.Min.Y && r.Cell.X >= box.Min.X && r.Cell.X < box.Max.X && r.Cell.Z >= box.Min.Z && r.Cell.Z < box.Max.Z);
        Check(besideCut > 0 && underCut > 0 && crater.Refused == crater.Bedrock && store.Structures[0] == placed.Structure,
            $"a crater beside the block cuts right up to it ({besideCut} cells against its face) and under it ({underCut}); the block stays put");

        PoiSite poi = store.Source.PointsOfInterest[0];
        Int3 poiGround = new(poi.Footprint.Min.X + 2, poi.Footprint.Min.Y + 1, poi.Footprint.Min.Z + 2);
        while (!store.IsSolid(poiGround)) poiGround -= Int3.Up;
        EditResult poiDig = store.DigCells(new[] { poiGround, poiGround - Int3.Up, poiGround - Int3.Up * 2 });
        Check(poiDig.Removed.Count == 3, $"ground under the {poi.Name} POI digs like any other ({poiDig.Removed.Count} cells)");
        EditResult poiCrater = store.Crater(poiGround.Center + new NVector3(0f, 1f, 0f), 3f);
        Check(poiCrater.Removed.Count > 0 && poiCrater.Refused == 0, $"a crater cuts into the POI's ground ({poiCrater.Removed.Count} cells)");
        PlaceResult poiBlock = store.PlaceStructure(CellBox.FromSize(poiGround + new Int3(3, 0, 0), new Int3(2, 2, 2)));
        Check(poiBlock.Verdict == PlaceVerdict.Placed, $"a block can be built into the POI's ground ({poiBlock.Verdict})");

        // Only bedrock holds, under a block too.
        Int3 rock = new(box.Min.X, box.Min.Y, box.Min.Z);
        while (store.BaseMaterialAt(rock) != CellMaterial.Bedrock) rock -= Int3.Up;
        EditResult bedrock = store.DigCells(new[] { rock });
        Check(bedrock.Headline == Verdict.Bedrock && store.IsSolid(rock), $"bedrock under the block still refuses the tool ({rock})");
    }

    /// <summary>Rule 4: placing a block removes the terrain inside it.</summary>
    void TestBlocksClearTerrain()
    {
        var store = NewStore();
        Int3 top = SurfaceCell(store, -18, 40);
        var box = CellBox.FromSize(new Int3(top.X, top.Y - 1, top.Z), new Int3(2, 2, 2));
        int before = store.CountSolid(box);
        PlaceResult r = store.PlaceStructure(box);
        Check(r.Verdict == PlaceVerdict.Placed && before > 0 && store.CountSolid(box) == 0 && r.Cleared.Removed.Count == before,
            $"placing a half-sunk block clears the {before} solid cells inside it");
        Check(store.PlaceStructure(CellBox.FromSize(box.Min + new Int3(1, 0, 0), new Int3(2, 2, 2))).Verdict == PlaceVerdict.Overlaps,
            "a block can't overlap another block");
        var neighbour = CellBox.FromSize(box.Min + new Int3(2, 0, 0), new Int3(2, 2, 2));
        int neighbourSolid = store.CountSolid(neighbour);
        PlaceResult n = store.PlaceStructure(neighbour);
        Check(n.Verdict == PlaceVerdict.Placed && store.CountSolid(neighbour) == 0,
            $"a block next to a block clears its own ground ({neighbourSolid} cells)");
    }

    /// <summary>Rule 10: crash and liftoff craters are capped spheres, remove-only.</summary>
    void TestCraterCap()
    {
        var store = NewStore();
        Int3 top = SurfaceCell(store, 50, -10);
        NVector3 center = top.Center;
        EditResult r = store.Crater(center, 40f);
        float farthest = r.Removed.Count == 0 ? 0 : r.Removed.Max(c => NVector3.Distance(c.Cell.Center, center));
        Check(r.Removed.Count > 0 && r.Removed.Count <= ChunkStore.MaxCraterCells && farthest <= ChunkStore.MaxCraterRadius + 0.01f,
            $"a 40 m crater request is capped: {r.Removed.Count} cells (cap {ChunkStore.MaxCraterCells}), none beyond {ChunkStore.MaxCraterRadius} m");
    }

    /// <summary>Rule 6: water is static. A pit dug beside a lake stays dry.</summary>
    void TestWaterStaysPut()
    {
        var store = NewStore();
        Int3 shore = default, lake = default;
        bool found = false;
        for (int r = 0; r < 60 && !found; r++)
            for (int dx = -r; dx <= r && !found; dx++)
            {
                int x = (int)SimpleTerrainSource.LakeCenter.X + dx, z = (int)SimpleTerrainSource.LakeCenter.Y - r;
                if (!store.IsWaterColumn(x, z) && store.IsWaterColumn(x, z + 1))
                {
                    shore = new Int3(x, 0, z);
                    lake = new Int3(x, 0, z + 1);
                    found = true;
                }
            }
        if (!found)
        {
            Fail("no lake shore found for the water test");
            return;
        }

        float level = store.Source.WaterLevel;
        int top = (int)MathF.Floor(store.Source.SurfaceHeight(shore.X + 0.5f, shore.Z + 0.5f));
        var pit = new CellBox(new Int3(shore.X - 1, (int)level - 4, shore.Z - 2), new Int3(shore.X + 2, top + 2, shore.Z + 1));
        // Only land columns: a hole in the lake bed is under the (static) lake, as it should be.
        EditResult dug = store.DigCells(ChunkStore.BoxCells(pit).Where(c => !store.IsWaterColumn(c.X, c.Z)));
        int wet = dug.Removed.Count(c => store.IsWater(c.Cell));
        var lakeCell = new Int3(lake.X, (int)level - 1, lake.Z);
        Check(dug.Removed.Count > 0 && wet == 0 && (store.IsWater(lakeCell) || store.IsSolid(lakeCell)),
            $"a pit dug 4 m below the water line beside the lake stays dry ({dug.Removed.Count} cells, {wet} wet)");
    }

    /// <summary>
    /// Rule 5: no terrain physics. An island carved free of the ground keeps every cell: carving
    /// takes exactly the cells dug, and nothing falls or caves in after.
    /// </summary>
    void TestFloatingIsland()
    {
        var store = NewStore();
        Int3 top = SurfaceCell(store, 26, 12);
        var island = new CellBox(new Int3(top.X, top.Y - 3, top.Z), new Int3(top.X + 3, top.Y - 1, top.Z + 3));
        var shell = island.Grow(2, 2, 6);
        int removed = store.RemovedCount;
        EditResult carved = store.DigCells(ChunkStore.BoxCells(shell).Where(c => !island.Contains(c)));
        int solid = store.CountSolid(island);
        Check(solid == island.Volume && store.CountSolid(shell) == solid && store.RemovedCount == removed + carved.Removed.Count,
            $"a {solid}-cell island carved free of the ground keeps every cell, alone in its {shell.Volume}-cell shell: nothing falls or caves in ({carved.Removed.Count} cells carved round it, every one counted)");
    }

    /// <summary>Rule 9: caves come from the generator (and only player tools change terrain).</summary>
    void TestGeneratorCaves()
    {
        var store = NewStore();
        int caveCells = 0;
        for (int x = -60; x < 60; x++)
            for (int z = -10; z < 60; z++)
            {
                float h = store.Source.SurfaceHeight(x + 0.5f, z + 0.5f);
                for (int y = (int)h - 18; y < (int)h - 3; y++)
                    if (store.BaseMaterialAt(new Int3(x, y, z)) == CellMaterial.Air) caveCells++;
            }
        Check(caveCells > 500 && store.RemovedCount == 0,
            $"the generator carves caves ({caveCells:N0} open cells 3–18 m underground) with no player edits");
    }

    // ---- Edit log, replication, saves -------------------------------------------------

    /// <summary>Rule 8: the same edits on two separate terrain instances give identical chunks.</summary>
    void TestReplication()
    {
        var a = NewStore();
        var rng = new Random(77);
        var diffs = new List<EditLog>();
        for (int i = 0; i < 400; i++)
        {
            Int3 at = RandomSurfaceCell(a, rng, 56) - new Int3(0, rng.Next(0, 4), 0);
            EditResult r = i % 25 == 0 ? a.Crater(at.Center, 4f) : a.Dig(at, 1.42f);
            diffs.Add(r.ToDiff());
        }
        var merged = new EditLog();
        foreach (EditLog d in diffs) merged.Merge(d);
        byte[] wire = merged.Serialize();

        // B: a fresh process, as far as the terrain knows. Its own source, its own base cache.
        var b = NewStore();
        ApplyReport report = b.ApplyDiff(EditLog.Deserialize(wire));

        // C: the individual diffs, shuffled, some delivered twice.
        var c = NewStore();
        foreach (EditLog d in diffs.OrderBy(_ => rng.Next()).Concat(diffs.Take(50))) c.ApplyDiff(d);

        var chunks = new HashSet<Int3>();
        foreach (Int3 cell in merged.Cells()) ChunkStore.AddDirty(cell, chunks);
        int cellDiff = 0, meshDiff = 0;
        var meshA = new SurfaceNetsMesher();
        var meshB = new SurfaceNetsMesher();
        foreach (Int3 chunk in chunks)
        {
            ulong ha = a.ChunkHash(chunk);
            if (ha != b.ChunkHash(chunk) || ha != c.ChunkHash(chunk)) cellDiff++;
            ulong ma = meshA.Build(a.CaptureNeighborhood(chunk)).ComputeHash();
            if (ma != meshB.Build(b.CaptureNeighborhood(chunk)).ComputeHash() || ma != meshB.Build(c.CaptureNeighborhood(chunk)).ComputeHash()) meshDiff++;
        }
        Check(report.Invalid.Count == 0 && cellDiff == 0 && meshDiff == 0 && a.EditStateHash() == b.EditStateHash() && a.EditStateHash() == c.EditStateHash(),
            $"replication: 400 edits applied to separate instances give identical hashes for all {chunks.Count} touched chunks (cells and meshes)");
        Info($"merged log: {merged.CellCount:N0} cells in {merged.ChunkCount} chunks = {wire.Length:N0} bytes ({(double)wire.Length / merged.CellCount:F2} bytes/cell); " +
             $"order-shuffled and duplicated diffs converge too");
    }

    /// <summary>The edit log has exactly one byte form: it round-trips byte for byte.</summary>
    void TestRoundTrip()
    {
        var store = NewStore();
        var rng = new Random(5);
        for (int i = 0; i < 200; i++) store.Dig(RandomSurfaceCell(store, rng, 50), 1.42f);
        // One fully dug chunk exercises the bitset encoding.
        var dense = CellBox.FromSize(new Int3(-64, 0, -64), new Int3(16, 16, 16));
        store.DigCells(ChunkStore.BoxCells(dense));

        EditLog log = store.ExportEdits();
        byte[] first = log.Serialize();
        EditLog back = EditLog.Deserialize(first);
        byte[] second = back.Serialize();
        Check(first.AsSpan().SequenceEqual(second) && back.ContentEquals(log),
            $"edit log round-trips byte for byte ({log.CellCount:N0} cells, {log.ChunkCount} chunks, {first.Length:N0} bytes)");

        byte[] empty = new EditLog().Serialize();
        Check(EditLog.Deserialize(empty).Serialize().AsSpan().SequenceEqual(empty), $"an empty log round-trips ({empty.Length} bytes)");

        byte[] save = TerrainSave.Encode(SaveData.From(store, 9));
        Check(TerrainSave.Encode(TerrainSave.Decode(save)).AsSpan().SequenceEqual(save), $"a save file round-trips byte for byte ({save.Length:N0} bytes)");
    }

    /// <summary>Rule 11: a crash between writing the temp file and swapping it in loses nothing.</summary>
    void TestAtomicSave()
    {
        string path = Path.Combine(_saveDir, "crash.ghs");
        var store = NewStore();
        var rng = new Random(11);
        for (int i = 0; i < 60; i++) store.Dig(RandomSurfaceCell(store, rng, 40), 1.42f);
        store.PlaceStructure(CellBox.FromSize(SurfaceCell(store, 10, 40), new Int3(2, 2, 2)));
        ulong hashA = store.EditStateHash();
        SaveReport first = TerrainSave.Save(store, path, 1);
        Check(first.Ok, $"saved state A ({first.Cells} cells, {first.Bytes:N0} bytes, {first.Milliseconds:F1} ms)");

        for (int i = 0; i < 60; i++) store.Dig(RandomSurfaceCell(store, rng, 40), 1.42f);
        ulong hashB = store.EditStateHash();
        bool crashed = false;
        try
        {
            TerrainSave.Save(store, path, 2, SaveCrashPoint.AfterTempWritten);
        }
        catch (SimulatedCrashException)
        {
            crashed = true;
        }
        LoadResult afterCrash = TerrainSave.Load(path, NewStore().Base);
        Check(crashed && File.Exists(TerrainSave.TempPath(path)) && afterCrash.Ok && afterCrash.Data.Sequence == 1 && afterCrash.Store.EditStateHash() == hashA,
            "killed after the temp file was written, before the swap: the old save is intact and loads");

        // A crash halfway through writing the temp file leaves garbage there: still harmless.
        File.WriteAllBytes(TerrainSave.TempPath(path), new byte[] { 0x47, 0x48, 0x53 });
        Check(TerrainSave.Load(path, NewStore().Base).Ok, "a torn temp file from an earlier crash doesn't affect loading");

        SaveReport second = TerrainSave.Save(store, path, 3);
        LoadResult latest = TerrainSave.Load(path, NewStore().Base);
        LoadResult backup = TerrainSave.Load(TerrainSave.BackupPath(path), NewStore().Base);
        Check(second.Ok && latest.Ok && latest.Store.EditStateHash() == hashB && backup.Ok && backup.Store.EditStateHash() == hashA,
            "the next save swaps in cleanly and keeps the previous one as .bak");
    }

    /// <summary>Rule 11: the load audit refuses corrupted saves rather than silently dropping edits.</summary>
    void TestLoadAudit()
    {
        string path = Path.Combine(_saveDir, "audit.ghs");
        var store = NewStore();
        var rng = new Random(23);
        for (int i = 0; i < 80; i++) store.Dig(RandomSurfaceCell(store, rng, 40), 1.42f);
        store.PlaceStructure(CellBox.FromSize(SurfaceCell(store, -30, 44), new Int3(2, 2, 2)));
        SaveData good = SaveData.From(store, 4);
        byte[] bytes = TerrainSave.Encode(good);
        BaseCache baseCache = NewStore().Base;

        string Refusal(byte[] data)
        {
            File.WriteAllBytes(path, data);
            LoadResult r = TerrainSave.Load(path, baseCache);
            return r.Ok ? null : r.Error;
        }

        byte[] flipped = (byte[])bytes.Clone();
        flipped[bytes.Length / 2] ^= 0x10;
        string e1 = Refusal(flipped);
        Check(e1 != null, $"a flipped bit is refused: \"{e1}\"");

        string e2 = Refusal(bytes[..(bytes.Length * 2 / 3)]);
        Check(e2 != null, $"a truncated file is refused: \"{e2}\"");

        // A buggy writer that dropped a chunk but kept the header: every checksum is valid.
        var lossy = SaveData.From(store, 4);
        Int3 dropped = lossy.Edits.Chunks.First();
        var trimmed = new EditLog();
        foreach (Int3 cell in lossy.Edits.Cells())
            if (ChunkStore.ChunkOf(cell) != dropped) trimmed.Add(cell);
        lossy.Edits = trimmed;
        string e3 = Refusal(TerrainSave.Encode(lossy));
        Check(e3 != null, $"a save that silently lost a chunk of edits is refused: \"{e3}\"");

        // An edit that can't exist on this terrain (bedrock), again with valid checksums.
        var impossible = SaveData.From(store, 4);
        Int3 bedrock = SurfaceCell(store, 0, 0) - new Int3(0, 34, 0);
        impossible.Edits.Add(bedrock);
        impossible.RemovedCells++;
        string e4 = Refusal(TerrainSave.Encode(impossible));
        Check(e4 != null, $"a save with an edit on bedrock is refused: \"{e4}\"");

        var buried = SaveData.From(store, 4);
        buried.Structures.Add(new Structure(999, CellBox.FromSize(SurfaceCell(store, 40, 40) - new Int3(0, 6, 0), new Int3(2, 2, 2))));
        string e5 = Refusal(TerrainSave.Encode(buried));
        Check(e5 != null, $"a save with a structure buried in terrain is refused: \"{e5}\"");

        // The main save is corrupt, the backup is fine: loading falls back to it and says so.
        File.WriteAllBytes(TerrainSave.BackupPath(path), bytes);
        File.WriteAllBytes(path, flipped);
        LoadResult fallback = TerrainSave.LoadLatest(path, baseCache);
        Check(fallback.Ok && fallback.Store.EditStateHash() == good.StateHash && fallback.Error != null,
            "with a corrupt save and a good backup, loading uses the backup and reports why");
    }

    // ---- Mesher -----------------------------------------------------------------------

    /// <summary>Chunk seams: shared vertices match bit for bit and no edge is left open.</summary>
    void TestSeams()
    {
        var store = NewStore();
        // The corner where eight chunks meet, near the surface, dug through in every direction.
        const int X = 16, Z = 16;
        float h = store.Source.SurfaceHeight(X, Z);
        int cy = (int)MathF.Round(h / ChunkStore.Size) * ChunkStore.Size;
        var corner = new Int3(X, cy, Z);
        var cells = new List<Int3>(ChunkStore.SphereCells(corner, 3.2f));
        for (int y = cy - 4; y < (int)h + 2; y++)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    cells.Add(new Int3(X + dx, y, Z + dz));
        for (int x = X - 9; x < X + 9; x++) cells.Add(new Int3(x, cy + 1, Z));
        EditResult dug = store.DigCells(cells);

        Int3 c0 = ChunkStore.ChunkOf(corner) - Int3.One;
        var meshes = new List<ChunkMesh>();
        var mesher = new SurfaceNetsMesher();
        for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
                for (int x = 0; x < 2; x++)
                    meshes.Add(mesher.Build(store.CaptureNeighborhood(c0 + new Int3(x, y, z)), recordCubes: true));

        int shared = 0, mismatched = 0;
        foreach (ChunkMesh a in meshes)
            foreach (ChunkMesh b in meshes)
            {
                if (a == b) continue;
                var byCube = new Dictionary<Int3, int>();
                for (int i = 0; i < b.Cubes.Length; i++) byCube[b.Cubes[i]] = i;
                for (int i = 0; i < a.Cubes.Length; i++)
                {
                    if (!byCube.TryGetValue(a.Cubes[i], out int j)) continue;
                    shared++;
                    if (!SameBits(a.Positions[i], b.Positions[j]) || !SameBits(a.Normals[i], b.Normals[j]) || a.Materials[i] != b.Materials[j])
                        mismatched++;
                }
            }
        Check(shared > 0 && mismatched == 0,
            $"seams: {shared / 2} vertices shared across the 8 chunks around {corner} match bit for bit ({dug.Removed.Count} cells dug across the borders)");

        // Weld by exact position: an edge used by one triangle only would be a crack.
        var edges = new Dictionary<(NVector3, NVector3), int>();
        int triangles = 0;
        foreach (ChunkMesh m in meshes)
            for (int t = 0; t < m.Indices.Length; t += 3)
            {
                triangles++;
                for (int e = 0; e < 3; e++)
                {
                    NVector3 p = m.Positions[m.Indices[t + e]], q = m.Positions[m.Indices[t + (e + 1) % 3]];
                    var key = Less(p, q) ? (p, q) : (q, p);
                    edges[key] = edges.GetValueOrDefault(key) + 1;
                }
            }
        NVector3 lo = ChunkStore.ChunkOrigin(c0).ToVector() + NVector3.One * 1.5f;
        NVector3 hi = ChunkStore.ChunkOrigin(c0 + new Int3(2, 2, 2)).ToVector() - NVector3.One * 1.5f;
        bool Inside(NVector3 v) => v.X > lo.X && v.Y > lo.Y && v.Z > lo.Z && v.X < hi.X && v.Y < hi.Y && v.Z < hi.Z;
        int interior = 0, open = 0;
        foreach (((NVector3 p, NVector3 q), int count) in edges)
        {
            if (!Inside(p) || !Inside(q)) continue;
            interior++;
            if (count == 1) open++;
        }
        Check(interior > 0 && open == 0, $"no cracks: all {interior:N0} interior edges of {triangles:N0} triangles are closed across the seams");

        // Godot draws clockwise triangles as front faces: check every triangle faces out of the ground.
        int inward = 0, faces = 0;
        foreach (ChunkMesh m in meshes)
            for (int t = 0; t < m.Indices.Length; t += 3)
            {
                NVector3 a = m.Positions[m.Indices[t]], b = m.Positions[m.Indices[t + 1]], c = m.Positions[m.Indices[t + 2]];
                NVector3 n = m.Normals[m.Indices[t]] + m.Normals[m.Indices[t + 1]] + m.Normals[m.Indices[t + 2]];
                NVector3 cross = NVector3.Cross(b - a, c - a);
                if (cross.LengthSquared() < 1e-10f) continue;
                faces++;
                if (NVector3.Dot(cross, n) > 0f) inward++;
            }
        Check(inward * 100 < faces, $"triangle winding agrees with the normals ({faces - inward:N0} of {faces:N0} outward)");
    }

    static bool SameBits(NVector3 a, NVector3 b) =>
        BitConverter.SingleToInt32Bits(a.X) == BitConverter.SingleToInt32Bits(b.X) &&
        BitConverter.SingleToInt32Bits(a.Y) == BitConverter.SingleToInt32Bits(b.Y) &&
        BitConverter.SingleToInt32Bits(a.Z) == BitConverter.SingleToInt32Bits(b.Z);

    static bool Less(NVector3 a, NVector3 b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;

    /// <summary>Remesh cost on one thread, with nothing else running: the low-end PC baseline.</summary>
    void TestMeshTimingSingleThread()
    {
        var store = NewStore();
        var rng = new Random(3);
        var chunks = new HashSet<Int3>();
        for (int i = 0; i < 300; i++)
        {
            EditResult r = store.Dig(RandomSurfaceCell(store, rng, 100), 1.42f);
            chunks.UnionWith(r.DirtyChunks);
        }
        var mesher = new SurfaceNetsMesher();
        // Generation is a one-off cost, not a remesh: build every base chunk the meshes will read.
        foreach (Int3 c in chunks)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        store.Base.Get(c + new Int3(dx, dy, dz));
        foreach (Int3 c in chunks.Take(20)) mesher.Build(store.CaptureNeighborhood(c)); // warm up the JIT

        var stats = new Stats();
        int triangles = 0;
        foreach (Int3 c in chunks)
        {
            long t0 = Stopwatch.GetTimestamp();
            ChunkMesh m = mesher.Build(store.CaptureNeighborhood(c));
            stats.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
            triangles += m.TriangleCount;
        }
        Info($"single-thread remesh of {stats.Count} dug chunks: avg {stats.Average:F3} ms, max {stats.Max:F3} ms ({triangles / Math.Max(1, stats.Count)} triangles/chunk)");
        Check(stats.Average < 5.0, $"single-thread remesh averages well under 5 ms ({stats.Average:F3} ms)");
    }

    // ---- Helpers ----------------------------------------------------------------------

    static ChunkStore NewStore() => new(new SimpleTerrainSource(Seed));

    static Int3 SurfaceCell(ChunkStore store, int x, int z) => new(x, store.TopSolid(x, z), z);

    static Int3 RandomSurfaceCell(ChunkStore store, Random rng, int range)
    {
        int x = rng.Next(-range, range), z = rng.Next(-range, range);
        return new Int3(x, (int)MathF.Floor(store.Source.SurfaceHeight(x + 0.5f, z + 0.5f)), z);
    }

    static NVector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);

    static void Section(string name) => GD.Print($"\n== {name}");
    static void Info(string what) => GD.Print($"      {what}");


    void Fail(string what)
    {
        Checks.Total++;
        Checks.Failures++;
        GD.PrintErr($"FAIL  {what}");
    }
}
