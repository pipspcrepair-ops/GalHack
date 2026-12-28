using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PlanetSurface.Poi;
using PhysicsSandbox.Bridges;
using Slice.Construction;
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
/// metre and a half by day, the torch on, into --dir (or beside a replay's pictures of what failed), led by --tag; --why=1 prints every pair's two nodes.
/// </summary>
public sealed partial class Staging
{
    IEnumerable<int> ZFightView()
    {
        Harness.TimeOfDay(_game.Zone, Num("time", 0.4));
        _game.Zone.Weather.Sim.Snap(WeatherKind.Clear);
        _game.Visor.Visible = false;
        bool check = _args.ContainsKey("check");
        string dir = _args.GetValueOrDefault("dir", FailShots ?? "."), tag = _args.GetValueOrDefault("tag", "zf");
        float radius = (float)Num("radius", 30);
        var totals = new Dictionary<string, int>();
        var worst = new List<(string Source, int Count, Vector3 At, Vector3[] Patch, Vector3 Normal, float Width, string Stop)>();
        int all = 0;

        // Round a stop's own point (where the sleeper was put, not where the step's physics left them: a seed counts the same faces every run).
        // The sleeper's own figure is left out, as the bodies of people and creatures are (checked piece by piece in ZFightTest's
        // bodies): its arms sway on the idle's clock, which runs from the game's start and so through every wait before, and its
        // soles come to rest a little differently each run, 1.6 to 1.7 mm over a deck's underside or clear of it.
        void Measure(string stop, Vector3? centre, float? within)
        {
            // What the stop before drew and gathered (up to 3 GB by a big wreck) goes now: the collector doesn't come round in the few seconds between stops.
            MemoryCensus.Collect();
            _game.Figure.Visible = false;
            Vector3 eye = centre ?? _game.GetViewport().GetCamera3D()?.GlobalPosition ?? _game.Survivor.WorldFeet;
            Vector3 at = eye;
            var scene = new CoplanarScene();
            foreach (Vessel v in _game.Zone.Vessels) if (Reaches(v, at, within ?? radius)) Harness.DrawnAfresh(v);
            scene.Gather(_game, at, eye, within ?? radius);
            List<Coplanar.Pair> pairs = scene.Fighting(CoplanarScene.Live(_game.Camera));
            var by = Coplanar.BySource(scene.Faces, pairs, s => scene.Sources[s]);
            all += pairs.Count;
            GD.Print($"ZFIGHT {stop}: {scene.Faces.Count} faces, {pairs.Count} pairs{(scene.Unread.Count > 0 ? $"; unread (no buffer this renderer keeps): {string.Join(", ", scene.Unread)}" : "")}");
            foreach (var (src, n) in by.Take(8))
            {
                GD.Print($"ZFIGHT   {n,6}  {src}");
                totals[src] = totals.GetValueOrDefault(src) + n;
            }
            foreach (var (src, n) in by.Take(3))
            {
                Coplanar.Pair p = pairs.Where(q => PairSources(scene, q) == src).MaxBy(q => q.Area);
                Coplanar.Face f = scene.Faces[p.P];
                Vector3[] patch = Shared(f, scene.Faces[p.Q]).Select(v => at + new Vector3(v.X, v.Y, v.Z)).ToArray();
                var nrm = Coplanar.Front(f);
                Vector3 where = patch.Aggregate((x, y) => x + y) / patch.Length;
                worst.Add((src, n, where, patch, new Vector3(nrm.X, nrm.Y, nrm.Z), p.Width, stop));
                GD.Print($"ZFIGHT   e.g. {src}: {p.Area * 1e4f:F1} cm2, {p.Gap * 1000f:F2} mm apart, {p.Width * 1000f:F1} mm wide (under a pixel past {p.Width / Coplanar.Pixel:F1} m) at {where}");
            }
            if (check) Check(pairs.Count == 0, $"no faces fight at {stop}: {pairs.Count} pairs{(by.Count > 0 ? $", the most between {by[0].Sources}" : "")}");
            if (_args.ContainsKey("why")) WhyDump(stop, at, eye, within ?? radius);
            _game.Figure.Visible = true;
        }

        // A place's stop, from inside its fullest room.
        IEnumerable<int> AtPlace(PoiSite site, string stop)
        {
            foreach (int x in GoTo(site, Gate(site) + Vector3.Up * 0.1f)) yield return x;
            foreach (int x in IntoRoom(site)) yield return x;
            Vector3 spot = Spot(site);
            foreach (int x in UntilQuiet(check, spot, radius)) yield return x;
            Measure(stop, spot, null);
        }

        // The start's own place.
        PoiSite home = Named();
        var homed = new Wanted("place near the start");
        if (home != null) { homed.Have(); foreach (int x in AtPlace(home, $"the start's place ({home.Family.Id})")) yield return x; }
        else homed.Lacked(_game.World.ToString());

        // Places: a city lot, the hulk, then the nearest of other families, one each, in whatever state they rolled; nearest
        // to the start's gate, so a seed visits the same places every run.
        var planet = _game.Zone.Planet;
        Vector3 from = home != null ? Gate(home) : _game.Survivor.WorldFeet;
        var stops = new List<(PoiSite Site, string Name)>();
        var lot = new Wanted("city lot");
        if (planet.Infra?.City is { Sites.Count: > 0 } city) { stops.Add((city.Sites.OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First(), "a city lot")); lot.Have(); }
        else lot.Lacked(_game.World.ToString());
        var hulked = new Wanted("capital hulk");
        PoiSite hulk = planet.Pois.Where(s => s.Family.Id == "crashed_freighter" && s.Instance != null).OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).FirstOrDefault();
        if (hulk != null) { stops.Add((hulk, "the capital hulk")); hulked.Have(); }
        else hulked.Lacked(_game.World.ToString());
        foreach (var g in planet.Pois.Where(s => s.Instance != null && s != home && stops.All(t => t.Site != s)).GroupBy(s => s.Family.Id)
                     .Select(g => g.OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).First()).OrderBy(s => _game.Zone.Places.DistanceTo(s, from)).ThenBy(s => s.Family.Id).Take((int)Num("families", 5)))
            stops.Add((g, "a place"));
        foreach (var (site, name) in stops)
            foreach (int x in AtPlace(site, $"{name} ({site.Family.Id} {site.Instance.State})")) yield return x;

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
            foreach (int x in UntilQuiet(check, c + Vector3.Up * 1.1f, radius)) yield return x;
            Measure($"a ruin ({ruin.Layout.Name} {ruin.State})", c + Vector3.Up * 1.1f, null);
        }
        else ruined.Lacked(_game.World.ToString());

        // What a player builds: a base and a ship of every block in every shape and every device, and the cargo containers stacked.
        Catalogue cat = _game.Zone.Data.Catalogue;
        // Each on its own ground, another way from the start than the one before (whose felled plants and cleared ground stay).
        foreach (int x in SetDown(EveryBlock(cat), false, 20f, 0f, "a base of every block and device", Measure)) yield return x;
        foreach (int x in SetDown(EveryBlock(cat), true, 20f, MathF.PI, "a ship of every block and device", Measure)) yield return x;
        foreach (int x in SetDown(Containers(cat), false, 20f, MathF.PI / 2f, "the cargo containers", Measure)) yield return x;

        // The hover bike, set down beside the sleeper.
        GiveBike();
        foreach (int x in Play.Select(1)) yield return x;
        foreach (int x in _drive.LookAt(_game.Survivor.WorldFeet + new Vector3(0f, -1f, 0f) + Flat(_game.Survivor.WorldLook()) * 2.5f, 6)) yield return x;
        foreach (int x in _drive.Click()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        Vector3 bike = _game.Survivor.WorldFeet + Vector3.Up * 1.6f;
        foreach (int x in UntilQuiet(check, bike, radius)) yield return x;
        Measure("the hover bike", bike, null);

        GD.Print($"ZFIGHT TOTAL {all} pairs");
        foreach (var kv in totals.OrderByDescending(k => k.Value).Take(15)) GD.Print($"ZFIGHT TOTAL {kv.Value,6}  {kv.Key}");
        if (DisplayServer.GetName() == "headless") yield break;

        // The worst cases over all stops, one per source, each framed from a metre and a half off its face.
        // --at=x,y,z,nx,ny,nz;... frames those spots instead (the same spots before and after a fix, on the same world).
        System.IO.Directory.CreateDirectory(dir);
        int shots = (int)Num("shots", 3), taken = 0;
        // Faces seen from below (ceilings, undersides, the ground from under it) are framed badly and seen rarely: told, not framed.
        foreach (var w in worst.Where(w => w.Normal.Y <= -0.5f)) GD.Print($"ZFIGHT not framed: {w.Source} at {w.Stop}: its largest patch is seen only from below");
        var spots = worst.Where(w => w.Normal.Y > -0.5f).GroupBy(w => w.Source).Select(g => g.MaxBy(w => w.Count)).OrderByDescending(w => w.Count).ToList();
        if (_args.TryGetValue("at", out string given))
            spots = given.Split(';').Select(s => s.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
                .Select(v => (Source: "given", Count: 0, At: new Vector3(v[0], v[1], v[2]), Patch: new[] { new Vector3(v[0], v[1], v[2]) }, Normal: new Vector3(v[3], v[4], v[5]), Width: 1f, Stop: "given")).ToList();
        foreach (var w in spots)
        {
            if (taken++ >= shots) break;
            GD.Print(System.FormattableString.Invariant($"ZFIGHT spot {w.At.X},{w.At.Y},{w.At.Z},{w.Normal.X:F2},{w.Normal.Y:F2},{w.Normal.Z:F2}"));
            GD.Print($"ZFIGHT shot {taken}: {w.Source} at {w.Stop}, {w.At}");
            foreach (int x in FrameSpot(w.At, w.Patch, w.Normal, w.Width, System.IO.Path.Combine(dir, $"{tag}-{taken}.png"))) yield return x;
        }
    }

    /// <summary>
    /// Until nothing drawn within <paramref name="within"/> of <paramref name="at"/> is still coming or going (ground, far rings,
    /// places' merged blocks, road and ruin tiles, the places there standing up or dressing rooms) for a second, so a stop
    /// counts what a seed draws there every run, not what streaming had reached (a minute at most; with
    /// <paramref name="check"/>, a stop that never settles fails). Only the places the stop counts are waited for: places stand
    /// one at a time, and a city's forty lots in build reach take longer than a stop waits.
    /// </summary>
    IEnumerable<int> UntilQuiet(bool check, Vector3 at, float within)
    {
        int quiet = 0;
        string moving = "";
        for (int i = 0; i < 60 * 60 && quiet < 60; i++)
        {
            moving = !_game.Zone.Streamer.Settled ? "ground" : _game.Zone.Streamer.Pending > 0 ? "ground's queue" : _game.Zone.Pois.MidPending ? "places' merged blocks"
                : _game.Zone.Infra.NearestBehind <= 400 ? "road tiles" : PlacesMoving(at, within);
            quiet = moving == "" ? quiet + 1 : 0;
            yield return 0;
        }
        if (check) Check(quiet >= 60, $"what is drawn round the stop settles before it is counted{(quiet >= 60 ? "" : $" (still moving: {moving})")}");
    }

    /// <summary>
    /// Whether any of a vessel's blocks can be within reach of a point (2 m over, for what a device's look holds out past its cells). One further
    /// off has no face in the count, so it isn't drawn again for it: a wreck of 103,000 blocks drawn again makes 2.3 GB of objects, and one stood
    /// in the world at every stop, however far off (the test held 19 GB).
    /// </summary>
    static bool Reaches(Vessel v, Vector3 at, float within)
    {
        var (lo, hi) = v.Structure.Bounds();
        Vector3 own = v.View.GlobalTransform.AffineInverse() * at;
        return (own - own.Clamp(new Vector3(lo.X, lo.Y, lo.Z), new Vector3(hi.X + 1, hi.Y + 1, hi.Z + 1))).Length() <= within + 2f;
    }

    /// <summary>What of the places within reach of a point is still moving: one not standing yet, or one dressing its rooms ("" if none).</summary>
    string PlacesMoving(Vector3 at, float within)
    {
        foreach (PoiSite s in _game.Zone.Planet.Pois)
        {
            if (s.Layout == null || _game.Zone.Places.DistanceTo(s, at) > within) continue;
            Place p = _game.Zone.Places.PlaceOf(s);
            if (p is not { Ready: true }) return "places standing up";
            if (p.Dressing) return "rooms dressing";
        }
        return "";
    }

    /// <summary>Where a place's stop is seen from: its fullest room's view, else its gate at eye height.</summary>
    Vector3 Spot(PoiSite site) => _game.Zone.Places.PlaceOf(site) is Place p && p.Memory.Rooms?.Count > 0 ? RoomView(p).Eye : Gate(site) + Vector3.Up * 1.6f;

    /// <summary>Into a place's fullest room once the place stands (its room is known then), looking along it (nothing if it has no rooms).</summary>
    IEnumerable<int> IntoRoom(PoiSite site)
    {
        for (int i = 0; i < 60 * 60 && _game.Zone.Places.PlaceOf(site) is not { Ready: true }; i++) yield return 0;
        if (_game.Zone.Places.PlaceOf(site) is not Place p || !(p.Memory.Rooms?.Count > 0)) yield break;
        var (_, eye, look) = RoomView(p);
        _game.Survivor.PlaceOutside((eye + Vector3.Down * 1.55f).ToNumerics());
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in _drive.LookAt(look, 10)) yield return x;
    }

    /// <summary>
    /// A structure set down near the start as a player's meets the ground, on any ground, measured whole once it is drawn, then
    /// taken away: a base founded where its core stands, the core's foot on the ground (<see cref="BuildTool.Founded"/>), level
    /// from there, every block of it at or under the ground clearing it flush (terrain-digging's rule 4); a landed ship standing on
    /// the highest ground under it (<see cref="Vessel.Settle"/>). On dry land with nothing else as far round as the stop is
    /// measured (<see cref="Playthrough.OpenSpot"/>), <paramref name="from"/> metres past that from the start, the way <paramref name="angle"/> first.
    /// </summary>
    IEnumerable<int> SetDown(Structure s, bool ship, float from, float angle, string stop, Action<string, Vector3?, float?> measure)
    {
        s.DirtyChunks.Clear();
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        var size = new Vector3(max.X - min.X + 1, max.Y - min.Y + 1, max.Z - min.Z + 1) * cell;
        float reach = size.Length() * 0.5f + 1f;
        Vector3 site = Play.OpenSpot(_game.Start, reach + from, reach, angle);
        Fell(site, reach + 4f);
        _game.Survivor.PlaceOutside((site + new Vector3(-size.X * 0.5f - 6f, 1f, -size.Z * 0.5f - 6f)).ToNumerics());
        foreach (int x in _drive.Wait(30)) yield return x;
        // Its footprint's middle over the spot.
        var mid = new System.Numerics.Vector3(min.X + max.X, min.Y + max.Y, min.Z + max.Z) * 0.5f * cell;
        Vector3 origin = site - new Vector3(mid.X, 0f, mid.Z);
        Vessel v;
        if (ship)
        {
            v = Vessel.Spawn(_game.Zone, s, (origin + Vector3.Up * (cell * (0.5f - min.Y))).ToNumerics(), 0f, landed: true);
            v.Settle();
        }
        else
        {
            Vector3 core = StructureBridge.CellCenter(s, s.Core.Value).ToGodot();
            Vector3 foot = _game.Zone.Grounds.NaturalAt(origin.X + core.X, origin.Z + core.Z);
            v = Vessel.SpawnBase(_game.Zone, s, (BuildTool.Founded(foot, cell) - core).ToNumerics(), 0f);
            // Every cell a block fills at or under the ground, not only its anchor (a big device's other cells left the ground
            // standing in it, in the plane of its top).
            v.ClearGround();
        }
        foreach (int x in _drive.Wait(60)) yield return x;
        foreach (int x in UntilQuiet(_args.ContainsKey("check"), v.ToWorld(mid), reach)) yield return x;
        measure(stop, v.ToWorld(mid), reach);
        _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(5)) yield return x;
    }

    /// <summary>
    /// What a player can build, on a steel floor, as a player could build it (the one placement check, <see cref="Building.Legal"/>,
    /// holds it: its core among the devices, every block held to it): every armour block in every shape in rows, each standing on a
    /// face of it that meets the floor; and every device beside one another with room about them, each given what it hangs from
    /// across the faces it attaches by (a wall behind a light, ladder or drill, a roof over a hover plate, a leg or a curtain, that
    /// roof on a post down to the floor). A hover plate or a leg hangs a cell clear of the floor.
    /// </summary>
    internal static Structure EveryBlock(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Every block" };
        BlockType steel = cat.Type("steel");
        var armour = cat.Types.Skip(1).Where(t => t.IsArmor).ToList();
        var devices = cat.Types.Skip(1).Where(t => !t.IsArmor).ToList();
        int shapes = cat.Shapes.Count;
        const int gap = 8, perRow = 8; // room about the biggest devices (7 cells) and what they hang from
        int rows = (devices.Count + perRow - 1) / perRow;
        int width = Math.Max(perRow * gap, shapes * 2), depth = armour.Count * 2 + rows * gap + 2;
        void Steel(Int3 c) => s.Set(c, Building.Make(s, steel));
        for (int x = -1; x <= width; x++)
            for (int z = -2; z <= depth; z++)
                Steel(new Int3(x, 0, z));
        for (int a = 0; a < armour.Count; a++)
            for (int k = 0; k < shapes; k++)
            {
                ShapeDef shape = cat.Shapes[k];
                int rot = Enumerable.Range(0, Orientations.Count).First(r => shape.Face(Orientations.ToLocal(r, Dir.NegY)) != Coverage.None);
                s.Set(new Int3(k * 2, 1, a * 2), Building.Make(s, armour[a], shape, rot));
            }
        int z0 = armour.Count * 2 + 2;
        for (int i = 0; i < devices.Count; i++)
        {
            BlockType t = devices[i];
            var c = new Int3(1 + (i % perRow) * gap, 1, z0 + (i / perRow) * gap);
            bool hangs = t.Function is "hover" or "gear";
            if (hangs) c += new Int3(0, 1, 0);
            var (lo, hi) = Footprint.Box(t, Orientations.Identity);
            lo += c;
            hi += c;
            s.Set(c, Building.Make(s, t));
            if (BlockType.Has(t.AttachFaces, Dir.NegY) && !hangs) continue;
            // What it hangs from: the cells across each face it attaches by, over its whole face, all held to the floor.
            foreach (Dir d in Dirs.All.Where(d => d != Dir.NegY && BlockType.Has(t.AttachFaces, d)))
            {
                Int3 n = d.Vec();
                for (int x = lo.X; x <= hi.X; x++)
                    for (int y = lo.Y; y <= hi.Y; y++)
                        for (int z = lo.Z; z <= hi.Z; z++)
                            if (new Int3(x, y, z) + n is var w && !s.Has(w) && !(w.X >= lo.X && w.X <= hi.X && w.Y >= lo.Y && w.Y <= hi.Y && w.Z >= lo.Z && w.Z <= hi.Z)) Steel(w);
                // A roof stands on a post beside it, down to the floor.
                if (d == Dir.PosY)
                    for (int y = 1; y <= hi.Y + 1; y++) Steel(new Int3(hi.X + 1, y, lo.Z));
            }
        }
        return s;
    }

    /// <summary>Every cargo container a player can build, two of each side by side and one stacked on them, on a steel floor, its core at the floor's end (a base is founded by its core).</summary>
    static Structure Containers(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Containers" };
        BlockType steel = cat.Type("steel");
        int x = 0;
        foreach (BlockType t in cat.Types.Skip(1).Where(t => t.IsContainer))
        {
            Int3 size = t.Size;
            for (int fx = -1; fx <= size.X * 2 + 1; fx++)
                for (int fz = -1; fz <= size.Z; fz++)
                    s.Set(new Int3(x + fx, 0, fz), Building.Make(s, steel));
            s.Set(new Int3(x, 1, 0), Building.Make(s, t));
            s.Set(new Int3(x + size.X, 1, 0), Building.Make(s, t));
            s.Set(new Int3(x, 1 + size.Y, 0), Building.Make(s, t));
            x += size.X * 2 + 2;
        }
        s.Set(new Int3(x - 1, 1, 0), Building.Make(s, cat.CoreType));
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

    /// <summary>The corners of what two faces in one plane both cover: one cut by the other's edges (a wall's triangle is metres long, what fights on it a hand's breadth).</summary>
    static List<System.Numerics.Vector3> Shared(Coplanar.Face a, Coplanar.Face b)
    {
        var part = new List<System.Numerics.Vector3> { a.A, a.B, a.C };
        var n = Coplanar.Front(b);
        foreach (var (p, q, r) in new[] { (b.A, b.B, b.C), (b.B, b.C, b.A), (b.C, b.A, b.B) })
        {
            var into = System.Numerics.Vector3.Cross(n, q - p);
            if (System.Numerics.Vector3.Dot(into, r - p) < 0f) into = -into;
            var left = new List<System.Numerics.Vector3>();
            for (int i = 0; i < part.Count; i++)
            {
                var (u, v) = (part[i], part[(i + 1) % part.Count]);
                float du = System.Numerics.Vector3.Dot(u - p, into), dv = System.Numerics.Vector3.Dot(v - p, into);
                if (du >= 0f) left.Add(u);
                if (du >= 0f != dv >= 0f) left.Add(u + (v - u) * (du / (du - dv)));
            }
            part = left;
        }
        return part.Count > 0 ? part : new() { a.A, a.B, a.C };
    }

    static string PairSources(CoplanarScene scene, Coplanar.Pair p)
    {
        string a = scene.Sources[scene.Faces[p.P].Source], b = scene.Sources[scene.Faces[p.Q].Source];
        return string.CompareOrdinal(a, b) <= 0 ? (a == b ? a : $"{a} / {b}") : $"{b} / {a}";
    }
}
