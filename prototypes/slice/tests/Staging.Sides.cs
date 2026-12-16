using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using Godot;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// The devices' sides in colour (F8 "Every component can be told from any side") and what they cost: the bunker's generator room from a
/// standing eye, each device square on from the sides that face the room; then a base of nothing but generators, capacitors and
/// life support, every style and tier turned four ways, at the lowest graphics settings. Prints each look's vertices and triangles, one full
/// chunk's and its redraw, and the frame with the base drawn and without it.
/// </summary>
public sealed partial class Staging
{
    static IEnumerable<(BlockType T, int Style)> SidesLooks(Catalogue cat) => cat.Types.Skip(1).Where(t => t.Function is "generator" or "capacitor" or "life-support")
        .SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => (t, k)));

    /// <summary>A base of nothing but generators, capacitors and life support: every style and tier, turned four ways, <paramref name="gap"/> blocks apart along a row (0: side against side). With how many, and how far it goes in x and z.</summary>
    public static (Structure S, int Devices, int Wide, int Deep) SidesBase(Catalogue cat, int gap = 1)
    {
        var s = new Structure(cat) { Name = "Devices", Mode = CoreMode.Base };
        int row = 0, devices = 0, wide = 0;
        foreach (int turn in new[] { 0, 1, 2, 3 })
        {
            Dir front = new[] { Dir.NegZ, Dir.NegX, Dir.PosZ, Dir.PosX }[turn];
            foreach (string kind in new[] { "generator", "capacitor", "life-support" })
            {
                int col = 0;
                foreach (var (t, style) in SidesLooks(cat).Where(l => l.T.Function == kind).OrderBy(l => l.Style).ThenBy(l => l.T.Cells))
                {
                    int rot = Enumerable.Range(0, Orientations.Count).First(r => Orientations.ToWorld(r, Dir.PosY) == Dir.PosY && Orientations.ToWorld(r, t.Front ?? Dir.NegZ) == front);
                    Int3 at = Footprint.AnchorFor(t, rot, new Int3(col, 1, row));
                    s.Set(at, Building.Make(s, t, rot: rot, style: style));
                    col += Footprint.Cells(at, t, rot).Max(c => c.X) - Footprint.Cells(at, t, rot).Min(c => c.X) + 1 + gap;
                    devices++;
                }
                wide = Math.Max(wide, col);
                row += 6;
            }
        }
        for (int x = -1; x <= wide; x++)
            for (int z = -2; z <= row; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(-1, 1, -2), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        return (s, devices, wide, row);
    }

    IEnumerable<int> DeviceSides()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        string Out(string tag) => System.IO.Path.ChangeExtension(_args.GetValueOrDefault("out", "sides.png"), null) + $"-{tag}.png";
        _game.Visor.Visible = false;

        // ---- what they cost, by the mesher alone
        static (int V, int T) Size(ChunkMeshData d) => (d.Opaque.VertexCount + d.Glass.VertexCount + d.Own.Values.Sum(o => o.VertexCount), (d.Opaque.Indices.Count + d.Glass.Indices.Count + d.Own.Values.Sum(o => o.Indices.Count)) / 3);
        foreach (var (t, style) in SidesLooks(cat))
        {
            var one = new Structure(cat);
            var (points, tris) = Size(ChunkMesher.BuildSingle(one, Building.Make(one, t, style: style)));
            GD.Print($"COST {t.Id} {(char)(65 + style)}: {points} vertices, {tris} triangles");
        }
        // One chunk full of the two smaller tiers, a walk between them, then a block set in it, over and over.
        var full = new Structure(cat) { Name = "Full chunk" };
        var looks = SidesLooks(cat).Where(l => l.T.Id.EndsWith("-t1") || l.T.Id.EndsWith("-t2")).ToList();
        int set = 0;
        var kept = new HashSet<Int3>();
        for (int y = 0; y < 15; y++)
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                    for (int k = 0; k < looks.Count; k++)
                    {
                        var (t, style) = looks[(set + k) % looks.Count];
                        var at = new Int3(x, y, z);
                        var cells = Footprint.Cells(at, t, Orientations.Identity).ToList();
                        if (cells.Any(c => c.X > 15 || c.Y > 14 || c.Z > 15 || kept.Contains(c) || full.Has(c))) continue;
                        full.Set(at, Building.Make(full, t, style: style));
                        foreach (Int3 c in cells) foreach (Dir d in Dirs.All) if (d.Axis() != 1) kept.Add(c + d.Vec());
                        set += k + 1;
                        break;
                    }
        BlockType iron = cat.Type("iron-plated");
        var data = new ChunkMeshData();
        double first = 0;
        var redraws = new List<(double Build, double Mesh)>();
        for (int i = 0; i < 41; i++)
        {
            var at = new Int3(i % 16, 15, 7);
            if (i % 2 == 0) full.Set(at, Building.Make(full, iron)); else full.Set(at - new Int3(1, 0, 0), default);
            long from = Stopwatch.GetTimestamp();
            ChunkMesher.Blocks(full, Int3.Zero, data);
            foreach (DeviceLook look in data.Devices.Select(d => d.Look).Distinct()) DeviceMesh.Of(look);
            double build = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            from = Stopwatch.GetTimestamp();
            using ArrayMesh mesh = ChunkMesher.ToMesh(data);
            if (i == 0) first = build;
            else redraws.Add((build, Stopwatch.GetElapsedTime(from).TotalMilliseconds));
            yield return 0;
        }
        ChunkMesher.Build(full, Int3.Zero, data);
        static double Middle(IEnumerable<double> of) { var l = of.Order().ToList(); return l[l.Count / 2]; }
        var (fv, ft) = Size(data);
        GD.Print($"COST full chunk: {full.Cells().Count(c => !c.Item2.IsFiller) - 1} devices, {fv} vertices, {ft} triangles; first draw {first:F1} ms, redraw as a block is placed {Middle(redraws.Select(r => r.Build)):F1} ms (worst {redraws.Max(r => r.Build):F1}), its blocks' mesh made {Middle(redraws.Select(r => r.Mesh)):F1} ms");

        // ---- the bunker's generator room
        Vessel ruin = _game.Bunker.Ruin;
        Structure s = ruin.Structure;
        foreach (int x in _drive.WalkTo(_game.Bunker.At(new Vector3(-2.3f, 0.5f, -1.5f)), 0.2f, 12f)) yield return x; // beside the room's door, which opens as you stand there
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (Node3D part in _game.Figure.GetChildren().OfType<Node3D>()) part.Visible = false;
        IEnumerable<int> From(string tag, Vector3 eye, Vector3 at)
        {
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(30)) yield return x;
            foreach (int x in Shot(Out(tag))) yield return x;
        }
        Vector3 B(float x, float y, float z) => _game.Bunker.At(new Vector3(x, y, z));
        foreach (int x in From("room-a", B(-4.8f, 2.1f, -2.2f), B(-7.6f, 1.6f, 1f))) yield return x;
        foreach (int x in From("room-b", B(-5.2f, 2.1f, 2.2f), B(-7.4f, 1.4f, -1.6f))) yield return x;
        foreach (var (cell, b) in s.Cells().Where(c => !c.Item2.IsFiller && s.TypeOf(c.Item2).Function is "generator" or "capacitor" or "life-support").ToList())
        {
            BlockType t = s.TypeOf(b);
            var cells = s.CellsOf(cell, b).ToList();
            foreach (Dir d in Dirs.All.Where(d => d.Axis() != 1))
            {
                var face = cells.Where(c => !cells.Contains(c + d.Vec())).ToList();
                if (!face.All(c => !s.Has(c + d.Vec()))) continue;
                int reach = 1;
                while (reach < 3 && face.All(c => !s.Has(c + d.Vec() * (reach + 1)))) reach++;
                N.Vector3 mid = face.Aggregate(N.Vector3.Zero, (a, c) => a + c.ToVector3()) / face.Count + d.Normal() * 0.5f;
                foreach (int x in From($"{t.Id}-{Orientations.ToLocal(b.Rot, d)}", ruin.ToWorld(mid + d.Normal() * (reach - 0.15f)), ruin.ToWorld(mid))) yield return x;
            }
        }
        foreach (Node3D part in _game.Figure.GetChildren().OfType<Node3D>()) part.Visible = true;

        // ---- a base full of them, at the lowest settings
        foreach (int x in _drive.ClimbOut(_game.Bunker)) yield return x;
        Harness.TimeOfDay(_game.Zone, Num("time", 0.42));
        _game.Zone.Weather.Sim.Snap(Weather.Model.WeatherKind.Clear);
        var (full2, devices, wide, row) = SidesBase(cat);
        Vector3 site = Play.FlatSpot(_game.Start, 60f, 2f, 0.8f);
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(full2), (site with { Y = _game.Zone.Grounds.Natural(site.X, site.Z) + 3f }).ToNumerics(), 0f);
        GameSettings g = _game.Settings;
        (g.Vsync, g.FpsCap, g.RenderScale, g.Shadows, g.Aa, g.GroundDetail, g.DetailDistance, g.TreeDistance, g.ShadowDistance) =
            (false, 0, GameSettings.MinScale, PlanetSurface.Skies.ShadowLevel.Low, AntiAliasing.Off, GameSettings.MinGround, DetailReach.Default, DetailReach.LeastTrees, PlanetSurface.Skies.SunShadows.DefaultReach);
        g.Changed();
        Vector3 over = v.ToWorld(new N.Vector3(-5f, 9f, -9f)), on = v.ToWorld(new N.Vector3(wide * 0.45f, 1f, row * 0.35f));
        _game.FixedCamera = new Transform3D(Basis.LookingAt(on - over, Vector3.Up), over);
        foreach (int x in _drive.UntilSettled(30)) yield return x;
        foreach (int x in _drive.Wait(300)) yield return x;
        foreach (int x in Shot(Out("base"))) yield return x;
        Rid view = _game.GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        var took = new Dictionary<bool, (double Wall, double Cpu, double Gpu, double Prims)>();
        foreach (bool shown in new[] { true, false, true, false })
        {
            v.Node.Visible = shown;
            foreach (int x in _drive.Wait(60)) yield return x;
            double cpu = 0, gpu = 0, prims = 0;
            int n = 0, from = Engine.GetFramesDrawn(), last = from;
            long at = Stopwatch.GetTimestamp();
            for (int i = 0; i < 300; i++)
            {
                yield return 0;
                int now = Engine.GetFramesDrawn();
                if (now == last) continue;
                last = now;
                n++;
                cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view);
                gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
                prims += Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
            }
            double wall = Stopwatch.GetElapsedTime(at).TotalMilliseconds / Math.Max(1, last - from);
            var had = took.GetValueOrDefault(shown);
            took[shown] = (had.Wall + wall / 2, had.Cpu + cpu / n / 2, had.Gpu + gpu / n / 2, had.Prims + prims / n / 2);
        }
        v.Node.Visible = true;
        GD.Print($"COST base of {devices} devices, lowest settings, {_game.World}: with it {Say(took[true])}; without it {Say(took[false])}");
        static string Say((double Wall, double Cpu, double Gpu, double Prims) t) => $"a frame every {t.Wall:F2} ms, the renderer's CPU {t.Cpu:F2} ms, the card {t.Gpu:F2} ms, {t.Prims / 1000:F0} thousand primitives";
    }
}
