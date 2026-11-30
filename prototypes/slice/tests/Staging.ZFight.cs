using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using Slice.Places;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// Z-fighting in the drawn game (--view=zfight; ZFightTest runs it as a check, Screenshot forces a city and a capital
/// hulk): the sleeper stands at the start's place, a city lot, the hulk, places of other families, a flavour ruin, a
/// base and a ship of every block in every shape and every device, a stack of every cargo container and beside the
/// hover bike, and at each every drawn opaque face within --radius metres (30) goes through <see cref="Coplanar"/>: a
/// pair fights where the depth buffer can't tell its faces apart as far off as both are drawn and seen
/// (<see cref="CoplanarScene.Fighting"/>). Pairs are printed by source, worst first ("ZFIGHT" lines); --check=1 makes
/// each stop a check that fails on any pair. In a window the worst --shots (3) pairs over all stops are framed from a
/// metre and a half by day into --dir, led by --tag; --why=1 prints every pair's two nodes.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> ZFightView()
    {
        _game.Zone.Sky.TimeOfDay = Num("time", 0.4);
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        bool check = _args.ContainsKey("check");
        string dir = _args.GetValueOrDefault("dir", "."), tag = _args.GetValueOrDefault("tag", "zf");
        float radius = (float)Num("radius", 30);
        var totals = new Dictionary<string, int>();
        var worst = new List<(string Source, int Count, Vector3 At, Vector3 Normal, string Stop)>();
        int all = 0;

        // Round a stop's own point (where the sleeper was put, not where the step's physics left them: a seed counts the same faces every run).
        void Measure(string stop, Vector3? centre, float? within)
        {
            Vector3 eye = centre ?? _game.GetViewport().GetCamera3D()?.GlobalPosition ?? _game.Survivor.WorldFeet;
            Vector3 at = eye;
            var scene = new CoplanarScene();
            scene.Gather(_game, at, eye, within ?? radius);
            List<Coplanar.Pair> pairs = scene.Fighting(CoplanarScene.Live(_game.Camera));
            var by = Coplanar.BySource(scene.Faces, pairs, s => scene.Sources[s]);
            all += pairs.Count;
            GD.Print($"ZFIGHT {stop}: {scene.Faces.Count} faces, {pairs.Count} pairs");
            foreach (var (src, n) in by.Take(8))
            {
                GD.Print($"ZFIGHT   {n,6}  {src}");
                totals[src] = totals.GetValueOrDefault(src) + n;
            }
            foreach (var (src, n) in by.Take(3))
            {
                Coplanar.Pair p = pairs.Where(q => PairSources(scene, q) == src).MaxBy(q => q.Area);
                Coplanar.Face f = scene.Faces[p.P];
                var mid = (f.A + f.B + f.C) / 3f;
                var nrm = Coplanar.Front(f);
                Vector3 where = at + new Vector3(mid.X, mid.Y, mid.Z);
                worst.Add((src, n, where, new Vector3(nrm.X, nrm.Y, nrm.Z), stop));
                GD.Print($"ZFIGHT   e.g. {src}: {p.Area * 1e4f:F1} cm2, {p.Gap * 1000f:F2} mm apart at {where}");
            }
            if (check) Check(pairs.Count == 0, $"no faces fight at {stop}: {pairs.Count} pairs{(by.Count > 0 ? $", the most between {by[0].Sources}" : "")}");
            if (_args.ContainsKey("why")) WhyDump(stop, at, eye, within ?? radius);
        }

        // The start's own place, from inside its fullest room.
        PoiSite home = Named();
        foreach (int x in GoTo(home, Gate(home) + Vector3.Up * 0.1f)) yield return x;
        foreach (int x in IntoRoom(home)) yield return x;
        foreach (int x in UntilQuiet(check)) yield return x;
        Measure($"the start's place ({home.Family.Id})", Spot(home), null);

        // Places: a city lot, the hulk, then the nearest of other families, one each, in whatever state they rolled; nearest
        // to the start's gate, so a seed visits the same places every run.
        var planet = _game.Zone.Planet;
        Vector3 from = Gate(home);
        var stops = new List<(PoiSite Site, string Name)>();
        var lot = new Wanted("city lot");
        if (planet.Infra?.City is { Sites.Count: > 0 } city) { stops.Add((city.Sites.OrderBy(s => _game.Places.DistanceTo(s, from)).First(), "a city lot")); lot.Have(); }
        else lot.Lacked(_game.World.ToString());
        var hulked = new Wanted("capital hulk");
        PoiSite hulk = planet.Pois.Where(s => s.Family.Id == "crashed_freighter" && s.Instance != null).OrderBy(s => _game.Places.DistanceTo(s, from)).FirstOrDefault();
        if (hulk != null) { stops.Add((hulk, "the capital hulk")); hulked.Have(); }
        else hulked.Lacked(_game.World.ToString());
        foreach (var g in planet.Pois.Where(s => s.Instance != null && s != home && stops.All(t => t.Site != s)).GroupBy(s => s.Family.Id)
                     .Select(g => g.OrderBy(s => _game.Places.DistanceTo(s, from)).First()).OrderBy(s => _game.Places.DistanceTo(s, from)).ThenBy(s => s.Family.Id).Take((int)Num("families", 5)))
            stops.Add((g, "a place"));
        foreach (var (site, name) in stops)
        {
            foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
            foreach (int x in IntoRoom(site)) yield return x;
            foreach (int x in UntilQuiet(check)) yield return x;
            Measure($"{name} ({site.Family.Id} {site.Instance.State})", Spot(site), null);
        }

        // A flavour ruin, from its middle.
        var ruin = planet.Infra?.Ruins.OrderBy(r => planet.NearestCopy(new Vector3((float)r.Center.X, from.Y, (float)r.Center.Z), from).DistanceTo(from)).FirstOrDefault();
        var ruined = new Wanted("flavour ruin");
        if (ruin != null)
        {
            ruined.Have();
            Vector3 c = planet.NearestCopy(new Vector3((float)ruin.Center.X, ruin.OriginY + 0.5f, (float)ruin.Center.Z), from);
            _game.Survivor.PlaceOutside(c.ToNumerics());
            foreach (int x in _drive.UntilSettled()) yield return x;
            foreach (int x in _drive.Wait(240)) yield return x;
            foreach (int x in UntilQuiet(check)) yield return x;
            Measure($"a ruin ({ruin.Layout.Name} {ruin.State})", c + Vector3.Up * 1.1f, null);
        }
        else ruined.Lacked(_game.World.ToString());

        // What a player builds: a base and a ship of every block in every shape and every device, and the cargo containers stacked.
        Catalogue cat = _game.Zone.Data.Catalogue;
        foreach (int x in SetDown(EveryBlock(cat), false, "a base of every block and device", Measure)) yield return x;
        foreach (int x in SetDown(EveryBlock(cat), true, "a ship of every block and device", Measure)) yield return x;
        foreach (int x in SetDown(Containers(cat), false, "the cargo containers", Measure)) yield return x;

        // The hover bike, set down beside the sleeper.
        GiveBike();
        foreach (int x in Play.Select(1)) yield return x;
        foreach (int x in _drive.LookAt(_game.Survivor.WorldFeet + new Vector3(0f, -1f, 0f) + Flat(_game.Survivor.WorldLook()) * 2.5f, 6)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in UntilQuiet(check)) yield return x;
        Measure("the hover bike", _game.Survivor.WorldFeet + Vector3.Up * 1.6f, null);

        GD.Print($"ZFIGHT TOTAL {all} pairs");
        foreach (var kv in totals.OrderByDescending(k => k.Value).Take(15)) GD.Print($"ZFIGHT TOTAL {kv.Value,6}  {kv.Key}");
        if (DisplayServer.GetName() == "headless") yield break;

        // The worst cases over all stops, one per source, each framed from a metre and a half off its face.
        // --at=x,y,z,nx,ny,nz;... frames those spots instead (the same spots before and after a fix, on the same world).
        System.IO.Directory.CreateDirectory(dir);
        int shots = (int)Num("shots", 3), taken = 0;
        // Faces seen from below (ceilings, undersides) are framed badly and seen rarely: floors and walls first.
        var spots = worst.Where(w => w.Normal.Y > -0.5f).GroupBy(w => w.Source).Select(g => g.MaxBy(w => w.Count)).OrderByDescending(w => w.Count).ToList();
        if (_args.TryGetValue("at", out string given))
            spots = given.Split(';').Select(s => s.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                .Select(v => (Source: "given", Count: 0, At: new Vector3(v[0], v[1], v[2]), Normal: new Vector3(v[3], v[4], v[5]), Stop: "given")).ToList();
        foreach (var w in spots)
        {
            if (taken++ >= shots) break;
            GD.Print(System.FormattableString.Invariant($"ZFIGHT spot {w.At.X},{w.At.Y},{w.At.Z},{w.Normal.X:F2},{w.Normal.Y:F2},{w.Normal.Z:F2}"));
            GD.Print($"ZFIGHT shot {taken}: {w.Source} at {w.Stop}, {w.At}");
            foreach (int x in FrameSpot(w.At, w.Normal, System.IO.Path.Combine(dir, $"{tag}-{taken}.png"))) yield return x;
        }
    }

    /// <summary>
    /// Until nothing drawn round the eye is still coming or going (ground, far rings, places' merged blocks, road and ruin
    /// tiles, places standing up, rooms dressing) for a second, so a stop counts what a seed draws there every run, not
    /// what streaming had reached (a minute at most; with <paramref name="check"/>, a stop that never settles fails).
    /// </summary>
    IEnumerable<int> UntilQuiet(bool check)
    {
        int quiet = 0;
        string moving = "";
        for (int i = 0; i < 60 * 60 && quiet < 60; i++)
        {
            moving = !_game.Zone.Streamer.Settled ? "ground" : _game.Zone.Streamer.Pending > 0 ? "ground's queue" : _game.Zone.Pois.MidPending ? "places' merged blocks"
                : _game.Zone.Infra.NearestBehind <= 400 ? "road tiles" : !_game.Places.Idle ? "places standing up" : _game.Places.Standing.Any(p => p.Dressing) ? "rooms dressing" : "";
            quiet = moving == "" ? quiet + 1 : 0;
            yield return 0;
        }
        if (check) Check(quiet >= 60, $"what is drawn round the stop settles before it is counted{(quiet >= 60 ? "" : $" (still moving: {moving})")}");
    }

    /// <summary>Where a place's stop is seen from: its fullest room's view, else its gate at eye height.</summary>
    Vector3 Spot(PoiSite site) => _game.Places.PlaceOf(site) is Place p && p.Memory.Rooms?.Count > 0 ? RoomView(p).Eye : Gate(site) + Vector3.Up * 1.6f;

    /// <summary>Into a place's fullest room, looking along it (nothing if it has no rooms).</summary>
    IEnumerable<int> IntoRoom(PoiSite site)
    {
        if (_game.Places.PlaceOf(site) is not Place p || !(p.Memory.Rooms?.Count > 0)) yield break;
        var (_, eye, look) = RoomView(p);
        _game.Survivor.PlaceOutside((eye + Vector3.Down * 1.55f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in _drive.LookAt(look, 10)) yield return x;
    }

    /// <summary>A structure set down on clear flat ground near the start, as a base or a landed ship, measured whole once it is drawn, then taken away.</summary>
    IEnumerable<int> SetDown(Structure s, bool ship, string stop, Action<string, Vector3?, float?> measure)
    {
        s.DirtyChunks.Clear();
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        var size = new Vector3(max.X - min.X + 1, max.Y - min.Y + 1, max.Z - min.Z + 1) * cell;
        Vector3 site = Play.FlatSpot(_game.Start, ship ? 140f : 70f, ship ? 2.4f : 0.4f, 0.5f, span: MathF.Max(10f, size.X * 0.6f));
        Fell(site, size.Length() * 0.6f + 4f);
        _game.Survivor.PlaceOutside((site + new Vector3(-size.X * 0.5f - 6f, 1f, -size.Z * 0.5f - 6f)).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 corner = site - new Vector3(size.X * 0.5f + min.X * cell, 0f, size.Z * 0.5f + min.Z * cell);
        var at = (corner + Vector3.Up * (cell * (0.5f - min.Y) + 0.05f)).ToNumerics();
        Vessel v = ship ? Vessel.Spawn(_game.Zone, s, at, 0f, landed: true) : Vessel.SpawnBase(_game.Zone, s, at, 0f);
        foreach (var (c, _) in s.Blocks().ToList()) v.ClearGround(c);
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in UntilQuiet(_args.ContainsKey("check"))) yield return x;
        var mid = new System.Numerics.Vector3(min.X + max.X, min.Y + max.Y, min.Z + max.Z) * 0.5f * cell;
        measure(stop, v.ToWorld(mid), size.Length() * 0.5f + 1f);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// What a player can build, on a steel floor: every armour block in every shape in rows, and every device beside one
    /// another with room about them, each given what it hangs from (a wall behind a light or ladder, a block over a hover plate or leg).
    /// </summary>
    internal static Structure EveryBlock(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Every block" };
        BlockType steel = cat.Type("steel");
        var armour = cat.Types.Skip(1).Where(t => t.IsArmor).ToList();
        var devices = cat.Types.Skip(1).Where(t => !t.IsArmor).ToList();
        int shapes = cat.Shapes.Count;
        const int gap = 7, perRow = 8; // room for the biggest devices (6 cells)
        int rows = (devices.Count + perRow - 1) / perRow;
        int width = Math.Max(perRow * gap, shapes * 2), depth = armour.Count * 2 + rows * gap + 2;
        for (int x = -1; x <= width; x++)
            for (int z = -2; z <= depth; z++)
                s.Set(new Int3(x, 0, z), Building.Make(s, steel));
        for (int a = 0; a < armour.Count; a++)
            for (int k = 0; k < shapes; k++)
                s.Set(new Int3(k * 2, 1, a * 2), Building.Make(s, armour[a], cat.Shapes[k]));
        int z0 = armour.Count * 2 + 2;
        for (int i = 0; i < devices.Count; i++)
        {
            BlockType t = devices[i];
            var c = new Int3(1 + (i % perRow) * gap, 1, z0 + (i / perRow) * gap);
            if (t.IsLight || t.IsLadder) s.Set(c + new Int3(0, 0, 1), Building.Make(s, steel));
            if (t.Function is "hover" or "gear")
            {
                c += new Int3(0, 1, 0);
                s.Set(c + new Int3(0, 1, 0), Building.Make(s, steel));
            }
            s.Set(c, Building.Make(s, t));
        }
        return s;
    }

    /// <summary>Every cargo container a player can build, two of each side by side and one stacked on them, on a steel floor.</summary>
    static Structure Containers(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Containers" };
        BlockType steel = cat.Type("steel");
        int x = 0;
        foreach (BlockType t in cat.Types.Skip(1).Where(t => t.IsContainer))
        {
            Int3 size = t.Size;
            for (int fx = -1; fx <= size.X * 2; fx++)
                for (int fz = -1; fz <= size.Z; fz++)
                    s.Set(new Int3(x + fx, 0, fz), Building.Make(s, steel));
            s.Set(new Int3(x, 1, 0), Building.Make(s, t));
            s.Set(new Int3(x + size.X, 1, 0), Building.Make(s, t));
            s.Set(new Int3(x, 1 + size.Y, 0), Building.Make(s, t));
            x += size.X * 2 + 2;
        }
        return s;
    }

    /// <summary>--why=1: every fighting pair at a stop, each face's node, look (a deco piece's) and corners in its node's frame ("WHY" lines).</summary>
    void WhyDump(string stop, Vector3 at, Vector3 eye, float r)
    {
        static string F(Vector3 v) => System.FormattableString.Invariant($"({v.X:F4},{v.Y:F4},{v.Z:F4})");
        var why = new CoplanarScene { Label = n => n.GetPath().ToString() };
        why.Gather(_game, at, eye, r);
        foreach (Coplanar.Pair p in why.Fighting(CoplanarScene.Live(_game.Camera)))
        {
            Coplanar.Face a = why.Faces[p.P], b = why.Faces[p.Q];
            string Side(Coplanar.Face f)
            {
                string path = why.Sources[f.Source];
                Node n = _game.GetNodeOrNull(path);
                string look = n?.GetParent() is GalHack.Deco.Engine.DecoNode dn ? dn.Look.ToString() : n?.GetType().Name;
                Transform3D inv = n is Node3D n3 ? n3.GlobalTransform.AffineInverse() : Transform3D.Identity;
                Vector3 L(System.Numerics.Vector3 v) => inv * (at + new Vector3(v.X, v.Y, v.Z));
                return $"{path} || {look} local [{F(L(f.A))} {F(L(f.B))} {F(L(f.C))}]";
            }
            var mid = (a.A + a.B + a.C) / 3f;
            var nr = Coplanar.Front(a);
            GD.Print(System.FormattableString.Invariant($"WHY {stop} | gap {p.Gap * 1000f:F3} mm area {p.Area * 1e4f:F2} cm2 n ({nr.X:F3},{nr.Y:F3},{nr.Z:F3}) at {F(at + new Vector3(mid.X, mid.Y, mid.Z))} | {Side(a)} | {Side(b)}"));
        }
    }

    static string PairSources(CoplanarScene scene, Coplanar.Pair p)
    {
        string a = scene.Sources[scene.Faces[p.P].Source], b = scene.Sources[scene.Faces[p.Q].Source];
        return string.CompareOrdinal(a, b) <= 0 ? (a == b ? a : $"{a} / {b}") : $"{b} / {a}";
    }
}
