using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Geometry;
using GalHack.Structures;
using GalHack.Testing;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Terrain;
using PlanetSurface.World;
using Slice.Vessels;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;

namespace Slice.Tests;

/// <summary>
/// The ground under a founded base (T1.7b). On a fresh world, on natural land with plants, one site a slope where the world has
/// one: a base founded where its core stands (its foot on the ground, level from there, every block at or under the ground clearing
/// it) takes what is rooted in its blocks, near and far, founded and when a block is added, and what stands up into a block clear of
/// the ground, and leaves what stands beside and under them;
/// nothing it drew fights; a save and load keeps the same plants gone. And what clearing a base of 1,000 blocks costs on 4 cores.
/// What stands in a block is read by the check's own sum, from what is drawn and from far chunks built fresh, never from the clearing's.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/FoundedTest.tscn [-Extra '--seed=N','--type=K']
/// </summary>
public partial class FoundedTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    Game.Game _game;
    PlanetWorld Planet => _game.Zone.Planet;
    TerrainStreamer Streamer => _game.Zone.Streamer;

    protected override IEnumerable<int> Scenario()
    {
        PlanetWorld.SaveDirectory = $"user://founded-{System.Environment.ProcessId}"; // a save of its own
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        Quiet(_game);
        var sites = new List<(string What, Vector3 At)>();
        if (Site(slope: false) is { } gentle) sites.Add(("level ground", gentle));
        if (Site(slope: true) is { } steep) sites.Add(("a slope", steep));
        if (sites.Count < 2) { Fail($"set-up: natural land for a base, level and sloping ({sites.Count} of 2 found)"); yield break; }
        foreach (var (what, at) in sites)
            foreach (int x in Founded(what, at)) yield return x;
        foreach (int x in SaveAndLoad()) yield return x;
        foreach (int x in Cost()) yield return x;
    }

    /// <summary>Natural dry land near the start for a base 9 m wide, level or sloping, the one of those rolled with the most plants on it.</summary>
    Vector3? Site(bool slope)
    {
        Vector3? best = null;
        int most = -1, tried = 0;
        for (int t = 0; t < 4000 && tried < 60; t++)
        {
            float a = Rolled.NextSingle() * MathF.Tau, r = 60f + Rolled.NextSingle() * 240f;
            Vector3 at = _game.Zone.Grounds.NaturalAt(_game.Start.X + MathF.Cos(a) * r, _game.Start.Z + MathF.Sin(a) * r);
            float low = float.MaxValue, high = float.MinValue;
            bool ok = true;
            for (int i = -2; i <= 2 && ok; i++)
                for (int j = -2; j <= 2 && ok; j++)
                {
                    double x = at.X + i * 4.0, z = at.Z + j * 4.0;
                    float y = Planet.Source.SurfaceHeight(x, z);
                    (low, high) = (MathF.Min(low, y), MathF.Max(high, y));
                    ok = Planet.Source.StampWeight(x, z) <= 0f && !Planet.Source.WaterSurfaceAt(x, z, out _);
                }
            if (!ok || low < Planet.Source.WaterLevel + 1f || (slope ? high - low is < 2.5f or > 7f : high - low > 1.5f)) continue;
            if (_game.Zone.Vessels.Any(v => v.Body.InParentPosition.ToGodot().DistanceTo(at) < 30f)) continue;
            tried++;
            int n = Streamer.FloraNear(at, 5f).Count();
            if (n > most) (most, best) = (n, at);
        }
        return best;
    }

    /// <summary>A base of steel blocks founded by its core: the core's cell on the ground, a floor two deep (or more) under it and a wall round the edge.</summary>
    Vessel Found(Vector3 foot, float turn, int half, int deep, out List<Int3> cells)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new GalHack.Structures.Structure(cat) { Name = "Founded" };
        BlockType steel = cat.Type("steel");
        for (int y = -deep; y < 0; y++)
            for (int x = -half; x <= half; x++)
                for (int z = -half; z <= half; z++) s.Set(new Int3(x, y, z), Building.Make(s, steel));
        for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++)
                if (Math.Abs(x) == half || Math.Abs(z) == half) s.Set(new Int3(x, 0, z), Building.Make(s, steel));
        s.Set(new Int3(0, 0, 0), Building.Make(s, cat.Type("core")));
        s.DirtyChunks.Clear();
        N.Quaternion q = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, turn);
        N.Vector3 core = StructureBridge.CellCenter(s, s.Core.Value);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, foot.ToNumerics() + N.Vector3.UnitY * s.Grid.CellSize * 0.5f - N.Vector3.Transform(core, q), turn);
        cells = s.Cells().Select(c => c.Item1).ToList();
        return v;
    }

    /// <summary>A point's place from a block: how far outside its sides (0 inside), and whether the block reaches into the 2.5 m of ground under the point that holds roots.</summary>
    (float Out, bool Takes) Against(Vessel v, Int3 cell, Vector3 root)
    {
        N.Vector3 centre = StructureBridge.CellCenter(v.Structure, cell), l = v.Body.InParentToLocal(root.ToNumerics()) - centre;
        float half = v.Structure.Grid.CellSize * 0.5f, dx = MathF.Max(0f, MathF.Abs(l.X) - half), dz = MathF.Max(0f, MathF.Abs(l.Z) - half);
        float under = Planet.Source.SurfaceHeight(root.X, root.Z) - v.Body.InParentPoint(centre).Y; // the surface over the block's middle
        return (MathF.Sqrt(dx * dx + dz * dz), under > -half + 0.01f && under < half + 2.5f - 0.01f);
    }

    bool Inside(Vessel v, List<Int3> cells, Vector3 root) => cells.Any(c => Against(v, c, root) is { Out: 0f, Takes: true });

    float Foot(in TerrainStreamer.PlantSighting p) =>
        MathF.Max(p.Plant >= 0 ? Planet.Flora.Book.Plants[p.Plant].FootRadius : 0f, FarBuilder.FootRadius(p.Kind)) * p.Scale;

    /// <summary>Every plant a far chunk's fresh build lays out round a point at one level of detail, the world's record of what is gone read as a new visit reads it.</summary>
    List<Vector3> Fresh(Vector3 at, float within, int lod)
    {
        var roots = new List<Vector3>();
        TileGrid grid = FarBuilder.Tiles(Planet.Width, Planet.Height);
        var chunks = new HashSet<(int, int)>();
        foreach (float dx in new[] { -within, within })
            foreach (float dz in new[] { -within, within })
                chunks.Add(((int)(TileGrid.Mod(at.X + dx, Planet.Width) / FarBuilder.Size), (int)(TileGrid.Mod(at.Z + dz, Planet.Height) / FarBuilder.Size)));
        foreach (var (fx, fz) in chunks)
        {
            var job = new FarJob { Fx = fx, Fz = fz, Lod = lod, SpanX = (int)grid.SpanX(fx), SpanZ = (int)grid.SpanZ(fz) };
            FarBuilder.Build(job, Planet.Source, Planet.Palette, new HashSet<long>(), Planet.Felled);
            Vector3 corner = grid.Copy(fx, fz, at);
            foreach (FloraBatch b in job.Flora)
                for (int i = 0; i < b.Count; i++)
                {
                    var root = new Vector3(corner.X + b.Buffer[i * 16 + 3], b.Buffer[i * 16 + 7], corner.Z + b.Buffer[i * 16 + 11]);
                    if (new Vector2(root.X - at.X, root.Z - at.Z).Length() <= within) roots.Add(root);
                }
        }
        return roots;
    }

    readonly List<(Vessel Base, List<Int3> Cells)> _bases = new();

    IEnumerable<int> Founded(string what, Vector3 site)
    {
        Section = what;
        foreach (int x in StandAt(_game, site + new Vector3(9f, 0f, 0f))) yield return x;
        foreach (int x in Drawn()) yield return x;
        var plants = Streamer.FloraNear(site, 12f).ToList();
        var cover = Streamer.CoverNear(site, 12f).Select(c => c.Root).ToList();
        float turn = Rolled.NextSingle() * MathF.Tau;
        Vessel v = Found(site, turn, 4, 2, out List<Int3> cells);
        v.ClearGround();
        _bases.Add((v, cells));
        foreach (int x in Drawn()) yield return x;
        int stood = plants.Count(p => Inside(v, cells, p.Root)), tufts = cover.Count(c => Inside(v, cells, c));
        bool barren = Planet.Flora.Book.Barren;
        if (!barren && stood + tufts == 0) { Fail("set-up: plants where the base is set"); yield break; }
        GD.Print($"  ({what}: {stood} plants and {tufts} tufts rooted in the base's blocks before it stood; the world grows none: {barren})");
        Standing("founded", v, cells, site);
        List<TerrainStreamer.PlantSighting> beside = Beside(v, cells, plants);
        var now = Streamer.FloraNear(site, 12f).Select(p => p.Id).ToHashSet();
        var tuftsNow = Streamer.CoverNear(site, 12f).Select(c => Spot(c.Root)).ToHashSet();
        var tuftsBeside = cover.Where(c => cells.Min(k => Against(v, k, c).Out) is > 0.01f and < 2f).ToList();
        int gone = beside.Count(p => !now.Contains(p.Id)), tuftsGone = tuftsBeside.Count(c => !tuftsNow.Contains(Spot(c)));
        Check(gone == 0 && tuftsGone == 0, $"what roots just outside the blocks still stands ({beside.Count} plants within 3 m of them, {gone} gone; {tuftsBeside.Count} tufts within 2 m, {tuftsGone} gone)");
        Ground(v, cells, site);

        // A block added later that only clips the ground (every cell it holds lies over the surface: it digs none), where the nearest plant or
        // tuft it can stand over grows, however sparse the world; on a world that grows none, against the base's side.
        Int3? Clips(Vector3 root)
        {
            float cell = v.Structure.Grid.CellSize;
            N.Vector3 l = (v.Body.InParentToLocal(root.ToNumerics() with { Y = Planet.Source.SurfaceHeight(root.X, root.Z) }) - StructureBridge.CellCenter(v.Structure, new Int3(0, 0, 0))) / cell;
            var c = new Int3((int)MathF.Round(l.X), (int)MathF.Floor(l.Y + 0.5f), (int)MathF.Round(l.Z));
            if (l.Y + 0.5f - c.Y < 0.05f) return null;
            var volume = new StructureVolume(v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, c)), v.Body.InParentRotation, new N.Vector3(cell));
            return volume.CellsInside().All(k => k.Y + 0.5f > Planet.Source.SurfaceHeight(k.X + 0.5, k.Z + 0.5) + 0.1f) ? c : null;
        }
        List<Vector3> clipped = Growing(site).Select(g => g.Root).Where(p => cells.All(c => Against(v, c, p).Out > 0.01f) && Clips(p) != null)
            .OrderBy(p => p.DistanceSquaredTo(site)).ToList();
        if (clipped.Count == 0 && !barren) { Fail("set-up: a plant or tuft near the base for a block that only clips the ground"); yield break; }
        Int3 added = clipped.Count > 0 ? Clips(clipped[0]).Value : new Int3(5, -1, 0);
        v.ClearGround(added);
        cells.Add(added);
        foreach (int x in Drawn()) yield return x;
        Standing("with a block added", v, cells, clipped.Count > 0 ? clipped[0] : site);
        foreach (int x in Over(v, cells, site)) yield return x;
        Section = "";
    }

    /// <summary>What grows round a point, plants to 150 m and tufts to 12 m: which it is, where it roots, and how tall it stands at the least and the most (a tuft's scale isn't told).</summary>
    List<((long Id, Vector3I Spot) Key, Vector3 Root, float Low, float High)> Growing(Vector3 at)
    {
        var all = new List<((long, Vector3I), Vector3, float, float)>();
        foreach (TerrainStreamer.PlantSighting p in Streamer.FloraNear(at, 150f))
        {
            float tall = (p.Plant >= 0 ? Planet.Flora.Book.Plants[p.Plant].Height : FarBuilder.KindSize[p.Kind].Height) * p.Scale;
            all.Add(((p.Id, default), p.Root, tall, tall));
        }
        foreach (var (plant, root) in Streamer.CoverNear(at, 12f))
            all.Add(((0, Spot(root)), root, Planet.Flora.Book.Plants[plant].Height * 0.72f * 0.8f, Planet.Flora.Book.Plants[plant].Height * 1.28f * 1.25f));
        return all;
    }

    /// <summary>Two blocks of the base's grid set clear of the ground where plants or tufts root: one they stand up into, and one they stand clear under.</summary>
    IEnumerable<int> Over(Vessel v, List<Int3> cells, Vector3 site)
    {
        float size = v.Structure.Grid.CellSize;
        // How far a cell's bottom stands over the ground where something roots, m; and the lowest cell there whose bottom is this far over it.
        float Gap(Int3 cell, Vector3 root) => v.Body.InParentPoint(StructureBridge.CellCenter(v.Structure, cell)).Y - size * 0.5f - Planet.Source.SurfaceHeight(root.X, root.Z);
        Int3 Above(Vector3 root, float gap)
        {
            N.Vector3 l = (v.Body.InParentToLocal(root.ToNumerics() with { Y = Planet.Source.SurfaceHeight(root.X, root.Z) + gap }) - StructureBridge.CellCenter(v.Structure, new Int3(0, 0, 0))) / size;
            return new Int3((int)MathF.Round(l.X), (int)MathF.Ceiling(l.Y + 0.5f), (int)MathF.Round(l.Z));
        }
        var growing = Growing(site).Where(g => cells.All(c => Against(v, c, g.Root).Out > 0.01f)).ToList();
        // The cell most of them share, the lowest of those.
        Int3? Most(IEnumerable<Int3> at) => at.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Y).Select(g => (Int3?)g.Key).FirstOrDefault();
        Int3? into = Most(growing.Where(g => Gap(Above(g.Root, 0.02f), g.Root) + 0.05f < g.Low).Select(g => Above(g.Root, 0.02f)));
        Int3? under = Most(growing.Select(g => Above(g.Root, g.High + 0.05f)).Where(c => into is not { } i || c.X != i.X || c.Z != i.Z));
        if (!Planet.Flora.Book.Barren && (into == null || under == null)) { Fail("set-up: something growing that stands up into a block clear of the ground, and something that stands under one"); yield break; }
        var set = new[] { into, under }.OfType<Int3>().ToList();
        foreach (Int3 c in set) v.ClearGround(c);
        cells.AddRange(set);
        foreach (int x in Drawn()) yield return x;
        var now = Growing(site).Select(g => g.Key).ToHashSet();
        var reach = growing.Where(g => set.Any(c => Against(v, c, g.Root).Out == 0f && Gap(c, g.Root) + 0.02f < g.Low)).ToList();
        var clear = growing.Where(g => set.Any(c => Against(v, c, g.Root).Out == 0f) && set.All(c => Against(v, c, g.Root).Out > 1.5f || Gap(c, g.Root) > g.High + 0.02f)).ToList();
        int stand = reach.Count(g => now.Contains(g.Key)), gone = clear.Count(g => !now.Contains(g.Key));
        Check(stand == 0 && gone == 0, $"a block clear of the ground takes what stands up into it ({stand} of {reach.Count} standing) and leaves what stands under it ({gone} of {clear.Count} gone)");
    }

    /// <summary>Those of some plants that root beside the blocks: within 3 m, their feet clear of every one.</summary>
    List<TerrainStreamer.PlantSighting> Beside(Vessel v, List<Int3> cells, IEnumerable<TerrainStreamer.PlantSighting> plants) =>
        plants.Where(p => cells.Min(c => Against(v, c, p.Root).Out) is var d && d > Foot(p) + 0.02f && d < 3f).ToList();

    static Vector3I Spot(Vector3 p) => new((int)MathF.Round(p.X * 100f), 0, (int)MathF.Round(p.Z * 100f));

    /// <summary>Waited for: the ground, the plants and the cover drawn again as they now stand, the old drawings faded out.</summary>
    IEnumerable<int> Drawn()
    {
        var clock = Stopwatch.StartNew();
        for (int still = 0; still < 90 && clock.Elapsed.TotalSeconds < 90; still = Streamer.Settled && Streamer.Pending == 0 ? still + 1 : 0) yield return 0;
    }

    /// <summary>Nothing rooted in a block stands: as drawn round the sleeper, as the world knows it, or far off at any level of detail.</summary>
    void Standing(string when, Vessel v, List<Int3> cells, Vector3 site)
    {
        int near = 0, drawn = 0, tufts = Streamer.CoverNear(site, 14f).Count(c => Inside(v, cells, c.Root));
        near = Streamer.FloraNear(site, 14f).Count(p => Inside(v, cells, p.Root));
        foreach (Node n in Streamer.FindChildren("*", "MultiMeshInstance3D", true, false))
        {
            var m = (MultiMeshInstance3D)n;
            if (!m.IsVisibleInTree() || m.Multimesh is not { } mm || mm.InstanceCount == 0) continue;
            int count = mm.VisibleInstanceCount >= 0 ? mm.VisibleInstanceCount : mm.InstanceCount, stride = 12 + (mm.UseColors ? 4 : 0) + (mm.UseCustomData ? 4 : 0);
            Vector3 origin = m.GlobalPosition;
            if (new Vector2(origin.X - site.X, origin.Z - site.Z).Length() > 400f) continue;
            float[] b = mm.Buffer;
            for (int i = 0; i < count && (i + 1) * stride <= b.Length; i++)
            {
                var root = new Vector3(origin.X + b[i * stride + 3], origin.Y + b[i * stride + 7], origin.Z + b[i * stride + 11]);
                if (new Vector2(root.X - site.X, root.Z - site.Z).Length() < 14f && Inside(v, cells, root)) drawn++;
            }
        }
        Check(near == 0 && drawn == 0 && tufts == 0, $"{when}: no plant, tree or cover rooted in a block stands, near ({near} plants and {tufts} tufts standing, {drawn} drawn)");
        int[] far = Enumerable.Range(0, 3).Select(lod => Fresh(site, 14f, lod).Count(r => Inside(v, cells, r))).ToArray();
        Check(far.Sum() == 0, $"{when}: nor far, at any level of detail, nor for a new visit that reads the world's record ({string.Join(", ", far)} standing at levels 0 to 2)");
    }

    /// <summary>What is drawn round the base fights nowhere, the ground its blocks cut with itself among it (DigTest holds it to finer folds).</summary>
    void Ground(Vessel v, List<Int3> cells, Vector3 site)
    {
        var scene = new CoplanarScene();
        Vector3 eye = site + Vector3.Up * 1.6f;
        scene.Gather(Streamer, eye, eye, 9f);
        Harness.DrawnAfresh(v);
        scene.Gather(v.Drawn, eye, eye, 9f);
        List<Coplanar.Pair> fights = scene.Fighting(CoplanarScene.Live(_game.Camera));
        string seen = string.Join(", ", fights.GroupBy(p => $"{scene.Sources[scene.Faces[p.P].Source]} / {scene.Sources[scene.Faces[p.Q].Source]}").Select(g => $"{g.Count()} {g.Key}").Take(4));
        if (fights.Count > 0) seen += $", e.g. {Say(scene.Faces, fights[0])}";
        Check(fights.Count == 0, $"the base, its ground and what grows round it, drawn: nothing fights ({fights.Count} pairs {seen})");
    }

    /// <summary>A pair's two faces, how far apart and how big.</summary>
    static string Say(IReadOnlyList<Coplanar.Face> faces, Coplanar.Pair p) =>
        $"{faces[p.P].A} {faces[p.P].B} {faces[p.P].C} on {faces[p.Q].A} {faces[p.Q].B} {faces[p.Q].C}, {p.Gap * 1000f:F2} mm apart over {p.Area * 1e4f:F3} cm2";

    /// <summary>The world's record saved, forgotten and read back, and everything laid out again from it: the same plants gone, and no others.</summary>
    IEnumerable<int> SaveAndLoad()
    {
        Section = "saved and loaded";
        var before = Planet.Felled.ToHashSet();
        Planet.SaveFelled();
        Planet.Felled.Clear();
        bool read = Planet.LoadFelled();
        Streamer.RefreshFelled();
        foreach (int x in Drawn()) yield return x;
        if (!read || !Planet.Felled.SetEquals(before)) { Fail("set-up: the record of what is gone comes back as it was saved"); yield break; }
        (Vessel v, List<Int3> cells) = _bases[^1]; // the one the sleeper stands by
        Standing("read back", v, cells, v.Body.InParentPosition.ToGodot());
        Section = "";
    }

    /// <summary>A base of 1,000 blocks at and under the ground cleared in one call, the process held to 4 cores.</summary>
    IEnumerable<int> Cost()
    {
        Section = "cost";
        Vector3? spot = null;
        for (int t = 0; t < 40 && spot == null; t++)
            if (Site(slope: false) is { } at && _bases.All(b => b.Base.Body.InParentPosition.ToGodot().DistanceTo(at) > 40f)) spot = at;
        if (spot is not { } site) { Fail("set-up: room for a base of 1,000 blocks"); yield break; }
        foreach (int x in StandAt(_game, site + new Vector3(16f, 0f, 0f))) yield return x;
        foreach (int x in Drawn()) yield return x;
        using Process me = Process.GetCurrentProcess();
        IntPtr all = me.ProcessorAffinity;
        me.ProcessorAffinity = (IntPtr)0xF;
        Vessel v = Found(site, Rolled.NextSingle() * MathF.Tau, 9, 3, out List<Int3> cells);
        for (int i = 0; i < 10; i++) yield return 0;
        int parts = v.GroundParts().Sum(g => g.Count), felled = Planet.Felled.Count;
        var clock = Stopwatch.StartNew();
        v.ClearGround();
        double whole = clock.Elapsed.TotalMilliseconds;
        felled = Planet.Felled.Count - felled;
        for (int i = 0; i < 30; i++) yield return 0;
        // Finding what is rooted in one block, over a base's worth of them.
        var volumes = v.GroundParts().SelectMany(g => g).Select(p => p.Item2).Take(200).ToList();
        clock.Restart();
        foreach (StructureVolume volume in volumes) Streamer.Uproot(new[] { volume });
        double one = clock.Elapsed.TotalMilliseconds / volumes.Count;
        clock.Restart();
        Streamer.Uproot(v.GroundParts().SelectMany(g => g).Select(p => p.Item2));
        double roots = clock.Elapsed.TotalMilliseconds;
        me.ProcessorAffinity = all;
        foreach (int x in Drawn()) yield return x;
        GD.Print($"  (measured on 4 cores: a base of {cells.Count} blocks founded at once, {parts} of them at or under the ground, cleared in {whole:F1} ms, {felled} plants and tufts taken; finding what roots in them {roots:F1} ms, in one block {one:F2} ms)");
        Section = "";
    }
}
