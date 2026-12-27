using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Items;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using Slice.Construction;
using Slice.Game;
using Slice.Orbit;
using Slice.Surface;
using Slice.Vessels;
using TerrainDigging.Terrain;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// A base set down by PLACE on a slope has its rooms empty of earth, and no ground is gone but what its blocks and its rooms stand in: none past its walls, none over a buried roof, whatever
/// is open in them (a doorway, a window, a gap, a porch nearly shut) and however much of it is built (T4.5). The sleeper folds to another star and back, the world is put away and made again,
/// and on the first tick it is theirs the ground in and round every room is as they left it, a wall shot out or not. (What is dug by hand isn't kept yet, T3.2: a room is emptied by the
/// base's own blocks.)
///
/// The shortcuts, printed: the foot is set lower than PLACE's own, so that every room stands in earth; the ship set down whole (Harness).
/// Options: --part=place (no trip), --part=doors (how high PLACE sets a base, and its doors, alone), --cases=name,name, --shots=folder (-Window), --part=cost (what PLACE spends on the Outpost and on a hall 60 cells wide with a gap in it).
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/BaseRoomsTest.tscn
/// </summary>
public partial class BaseRoomsTest : FocusScene
{
    protected override double WatchdogMinutes => 45;

    Game.Game _game;
    Driver _drive;
    SurfaceZone Zone => _game.Zone;

    /// <summary>A base to set down: how deep its foot goes under the lowest ground, and the cells of it that are room, by its plan (null: those of its sealed rooms).</summary>
    sealed class Case
    {
        public string Name;
        public Structure Plan;
        public float Deep;
        public List<Int3> Room;
        /// <summary>Cells in a corner under a porch, more of whose faces are open than shut: no room.</summary>
        public HashSet<Int3> Corner;
        public ulong Id;
        /// <summary>How far out from it the ground is looked at again on coming back, m.</summary>
        public int Out = 3;
        /// <summary>The ground in and round it as it was left: over each point, the heights it has a face at, from its foot.</summary>
        public Dictionary<(int, int), List<float>> Left;
    }

    protected override IEnumerable<int> Scenario()
    {
        bool trip = Arg("part") == null;
        if ((trip ? World.WithNeighbour().FirstOrDefault() : World) is not { } world) { Fail("no start with a star in the fold drive's reach"); yield break; }
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = world, LedgerFolder = Path.Combine(OS.GetUserDataDir(), "base-rooms-zones") };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        Harness.Spare(_game, "the subject is the bases and the ground, never the sleeper's body");
        Quiet(_game);
        _game.Mode = GameMode.Creative;
        if (Arg("part") == "cost") { foreach (int x in Cost()) yield return x; yield break; }
        Vessel ship = null;
        int homeStar = _game.Spaceflight.StarHere;
        if (trip)
        {
            // The start's own system is only parked when they leave it, another star's is put away: to a world of another, of the start's kind if there is one in reach.
            foreach (int x in _drive.Harness.Ship(v => ship = v)) yield return x;
            var here = _game.Place.Body.Spec;
            var (star, body) = _game.Spaceflight.Stars.Galaxy.Neighbours(homeStar, (float)ship.Power.JumpReach(Spaceflight.FoldDrive))
                .SelectMany(s => _game.Worlds.Profile.System(s).Bodies.Where(b => b.Kind is OrbiterKind.Planet or OrbiterKind.Moon && b.Spec is { HighGravity: false } spec && spec.GravityScale <= here.GravityScale * 1.05f).Select(b => (Star: s, Body: b)))
                .OrderBy(w => w.Body.Spec.Archetype == here.Archetype && w.Body.Spec.Variant == here.Variant ? 0 : w.Body.Spec.Archetype == here.Archetype ? 1 : w.Body.Spec.Airless ? 3 : 2).FirstOrDefault();
            if (body == null) { Fail("SET-UP MISS: no star in reach has a world to land on"); yield break; }
            foreach (int x in _drive.Harness.FoldTo(star)) yield return x;
            foreach (int x in _drive.Harness.Arrive(_game.Spaceflight.SystemHere.Bodies.First(b => b.Anchor == body.Anchor))) yield return x;
            Quiet(_game);
            GD.Print($"  (the bases go down on {Zone.Name}: {body.Spec.Archetype} {body.Spec.Variant})");
        }

        if (Arg("part") == "doors") { foreach (int x in Doors(_ => { })) yield return x; yield break; }
        List<Case> cases = Cases().Where(c => Arg("cases") is not { } only || only.Split(',').Contains(c.Name)).ToList();
        var (earth, past, round) = (new List<string>(), new List<string>(), new List<string>());
        int emptied = 0;
        (_sheer, _against) = (new(), 0);
        foreach (Case c in cases)
        {
            foreach (int x in Placed(c, earth, past, round, n => emptied += n)) yield return x;
            if (c.Id == 0) yield break;
        }
        if (emptied < 100) Fail($"SET-UP MISS: only {emptied} cells of the rooms stood in the ground");
        Check(earth.Count == 0, $"a base set down by PLACE on a slope has no earth in its rooms ({cases.Count} bases, {emptied} cells of their rooms in the ground before{All(earth)})");
        Check(past.Count == 0, $"no ground is gone but what a base's blocks and rooms stand in, whatever is open or unbuilt in its walls ({cases.Count} bases{All(past)})");
        Check(round.Count == 0, $"the ground outside its walls and over a buried roof lies as it did, but for its edge at an opening ({cases.Count} bases{All(round)})");
        if (cases.Any(c => c.Corner != null))
        {
            if (_corner == 0) Fail("SET-UP MISS: the corners under the porches stood clear of the ground");
            else Check(_cornerGone == 0, $"the earth in a corner under a porch, more of it open than shut, stays: it is no room ({_corner} cells of the ground in four, {_cornerGone} gone)");
        }
        if (_against == 0) Fail("SET-UP MISS: no earth stood against an opening in a room");
        else Check(_sheer.Count == 0, $"earth against an opening in a room has its face there: nobody sees or walks in under the ground ({_against} open cells with earth before them{All(_sheer)})");
        if (cases.FirstOrDefault(c => c.Name == "shut") is { } shut) foreach (int x in Inside(shut)) yield return x;
        if (!trip) yield break;
        foreach (int x in Doors(cases.Add)) yield return x;

        // One wall block shot out of one, a whole wall out of another; a cellar dug by hand.
        foreach (var (name, cells) in new[] { ("shot", new[] { new Int3(4, 1, 0) }), ("wall gone", (from x in Enumerable.Range(1, 7) from y in Enumerable.Range(1, 3) select new Int3(x, y, 0)).ToArray()) })
            if (cases.FirstOrDefault(c => c.Name == name) is { } c)
            {
                Vessel v = Of(c, Zone);
                int blocks = v.Structure.BlockCount;
                foreach (Int3 cell in cells) v.Hits.Shot(cell, v.ToWorld(StructureBridge.CellCenter(v.Structure, cell)).ToNumerics(), N.Vector3.UnitZ, 1e7f, DamageType.Kinetic);
                foreach (int x in _drive.Wait(30)) yield return x;
                if (blocks - v.Structure.BlockCount != cells.Length) Fail($"SET-UP MISS: {blocks - v.Structure.BlockCount} blocks gone of the {cells.Length} shot out of \"{name}\"");
            }
        var cellar = new Case { Name = "cellar dug by hand", Room = (from x in Enumerable.Range(1, 4) from y in Enumerable.Range(-4, 4) from z in Enumerable.Range(1, 4) select new Int3(x, y, z)).ToList() };
        cellar.Id = LeftThereTest.Sunk(Zone, Stand(null, 0f) ?? throw new InvalidOperationException("SET-UP MISS: nowhere to dig a cellar")).Id;
        foreach (int x in _drive.Wait(60)) yield return x;
        cases.Add(cellar);
        foreach (Case c in cases)
        {
            c.Left = Ground(Of(c, Zone), c.Out);
            GD.Print($"  ({c.Name}, as it is left: {Said(Of(c, Zone), c)})");
        }
        foreach (int x in Shots(cellar, "before")) yield return x;

        WorldKey home = _drive.Harness.Here();
        SurfaceZone old = Zone;
        // Beside the ship first: the box by a road or a place may stand kilometres off, and nobody walks that far to board (meadow 413461257697197147, 3.4 km).
        N.Vector3 by = ship.Body.WorldPosition;
        _game.Survivor.PlaceOutside(new(by.X + 8f, Zone.Grounds.Natural(by.X + 8f, by.Z + 8f) + 0.2f, by.Z + 8f));
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        foreach (int x in _drive.Harness.FoldTo(homeStar)) yield return x;
        foreach (int x in _drive.Wait(120)) yield return x;
        if (IsInstanceValid(old)) { Fail("SET-UP MISS: at another star, the world they left wasn't put away"); yield break; }
        var back = new Dictionary<Case, (float Most, int Apart, int Columns, string Said)>();
        foreach (int x in _drive.Harness.Travel(home))
        {
            // The first tick the world is theirs to be in.
            if (back.Count == 0 && _game.Worlds.AllZones().FirstOrDefault(z => z != null && z.Arrived && _game.Worlds.WorldKeyOf(z).Equals(home)) is { } again)
            {
                if (again.Tick > 1) GD.Print($"  (the world looked at on its tick {again.Tick})");
                foreach (Case c in cases)
                    if (Of(c, again) is { } v) back[c] = Against(c, v);
            }
            yield return x;
        }
        foreach (Case c in cases.Where(c => back.ContainsKey(c))) GD.Print($"  ({c.Name}, back on it: {back[c].Said}; {back[c].Apart} of {back[c].Columns} points of the ground not as they were left, {back[c].Most:F2} m the most)");
        List<string> Not(IEnumerable<Case> of) => of.Where(c => !back.TryGetValue(c, out var b) || b.Apart > 0).Select(c => back.TryGetValue(c, out var b) ? $"{c.Name}: {b.Apart} of {b.Columns} points, {b.Most:F2} m the most" : $"{c.Name} isn't there").ToList();
        var whole = cases.Where(c => c.Name is not "shot" and not "wall gone" && c != cellar).ToList();
        List<string> wrong = Not(whole), shot = Not(cases.Where(c => c.Name == "shot"));
        Check(wrong.Count == 0, $"back from another star, on the first tick the world is theirs, the ground in and round every room of a base is as it was left ({whole.Count} bases{All(wrong)})");
        Check(shot.Count == 0, $"and so it is with a wall block shot out of one ({All(shot).TrimStart(':', ' ')})");
        Check(back.TryGetValue(cellar, out var dug) && Earth(cellar, Of(cellar, Zone)).Count == 0, $"a cellar dug by hand under a base comes back dug ({(back.ContainsKey(cellar) ? dug.Said : "it isn't there")})");
        foreach (int x in Shots(cellar, "after")) yield return x;
        if (cases.FirstOrDefault(c => c.Name == "shot") is { } holed) foreach (int x in Shots(holed, "after")) yield return x;
    }

    static string All(List<string> faults) => faults.Count == 0 ? "" : $": {string.Join("; ", faults.Take(8))}";

    static Vessel Of(Case c, SurfaceZone zone) => zone.Vessels.FirstOrDefault(v => v.Id == c.Id);

    // ---- The bases -----------------------------------------------------------------------------------

    IEnumerable<Case> Cases()
    {
        Structure outpost = TestRows.Ours(_game.Menu.Root.Blueprints.Library.Starters.First(e => e.Plan?.Name == "Outpost").Plan);
        yield return new Case { Name = "Outpost", Plan = outpost, Deep = 1.5f };
        Structure workshop = Blueprint.Load(File.ReadAllText(ProjectSettings.GlobalizePath("res://../manufacturing/data/blueprints/workshop.gbp")), Zone.Data.Catalogue, out _);
        yield return new Case { Name = "Workshop, buried", Plan = TestRows.Ours(workshop), Deep = workshop.Bounds().max.Y - workshop.Bounds().min.Y + 2f };
        foreach (var (name, deep) in new[] { ("shut", 1.5f), ("shot", 1.5f), ("wall gone", 1.5f), ("doorway", 2.5f), ("window", 2.5f), ("gap", 2.5f), ("porch", 2.5f), ("corner", 2.5f), ("half built", 1.5f) })
            yield return Box(name, deep);
    }

    /// <summary>A box of armour 9 cells square and 5 high with something open in its front wall, or half built, and what of it is room: inside its walls, with what is open in them.</summary>
    Case Box(string kind, float deep, int wide = 9, int high = 5)
    {
        Catalogue cat = Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = kind, Mode = CoreMode.Base };
        int w = wide - 1, h = high - 1;
        bool Open(int x, int y) => kind switch
        {
            "doorway" => x == 4 && y is 1 or 2 && x == 4,
            "window" => x == 4 && y == 2,
            "gap" => x is >= 2 and <= 5 && y is >= 1 and <= 3,
            "porch" => x is >= 1 and <= 7 && y is >= 1 and <= 3,
            _ => false,
        };
        for (int x = 0; x <= w; x++) for (int y = 0; y <= h; y++) for (int z = 0; z <= w; z++)
        {
            if (y != 0 && y != h && x != 0 && x != w && z != 0 && z != w || z == 0 && Open(x, y)) continue;
            if (kind == "half built" && (y == h || y > 0 && z == 0)) continue; // a floor and three walls
            s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        }
        if (kind == "porch") // built on in front of it, shut but for a doorway
            for (int x = 0; x <= w; x++) for (int y = 0; y <= h; y++) for (int z = -4; z < 0; z++)
                if ((y == 0 || y == h || x == 0 || x == w || z == -4) && !(z == -4 && x == 4 && y is 1 or 2 && z == -4 && x == 4)) s.Set(new Int3(x, y, z), Building.Make(s, cat.Type("iron-plated")));
        // A side's x along it and z out from it, as they lie on the front, the sides taken round.
        Int3 On(int side, int x, int y, int z)
        {
            for (; side > 0; side--) (x, z) = (w - z, x);
            return new(x, y, z);
        }
        if (kind == "corner") // shut, and along each side a porch open but for two posts at its middle and one by the wall at each end: the cells between them have something of it every way, ten of their faces shut and twelve open
            for (int side = 0; side < 4; side++) for (int x = 0; x <= w; x++) for (int y = 0; y <= h; y++) for (int z = -4; z < 0; z++)
                if (y == 0 || y == h || (x == 0 || x == w) && z == -1 || x - w / 2 is 0 or 1 && z == -4) s.Set(On(side, x, y, z), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(1, 1, w - 1), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        var room = new List<Int3>();
        if (kind != "half built")
            for (int x = 0; x <= w; x++) for (int y = 1; y < h; y++) for (int z = kind == "porch" ? -4 : 0; z < w; z++)
                if (!s.Has(new Int3(x, y, z)) && x > 0 && x < w) room.Add(new Int3(x, y, z));
        return new Case { Name = kind, Plan = s, Deep = deep, Room = room, Corner = kind == "corner" ? (from side in Enumerable.Range(0, 4) from x in new[] { w / 2, w / 2 + 1 } from y in Enumerable.Range(1, h - 1) select On(side, x, y, -1)).ToHashSet() : null };
    }

    /// <summary>A stand near the start with no level ground ahead for a plan (or, for none, open ground), well off every base there is.</summary>
    Vector3? Stand(Structure plan, float yaw)
    {
        for (int i = 0; i < 4000; i++)
        {
            float a = Rolled.NextSingle() * MathF.Tau, d = 60f + Rolled.NextSingle() * 1500f;
            Vector3 at = Zone.Grounds.NaturalAt(Zone.Start.X + MathF.Cos(a) * d, Zone.Start.Z + MathF.Sin(a) * d);
            if (Zone.Water != null && Zone.Water.LiquidAt(at.X, at.Z, out _) || Zone.Vessels.Any(v => MathX.Flat(v.Body.WorldPosition - at.ToNumerics()).Length() < 150f) || Zone.Planet.Source.StampsAt(at.X, at.Z).Any()) continue;
            if (plan == null || !PlaceOnLegsTest.LevelAhead(Zone, plan, at, yaw, out int dry) && dry >= 40 && PlaceOnLegsTest.LeastRise(Zone, plan, at, yaw) < Zone.Data.Rules.Build.BaseFall) return at;
        }
        return null;
    }

    /// <summary>The openings with earth before them that have no face of it, and how many have earth before them.</summary>
    List<string> _sheer = new();
    int _against, _turned;
    /// <summary>Cells of the ground in a porch's corner before the base was set down, and those of them gone.</summary>
    int _corner, _cornerGone;

    IEnumerable<int> Placed(Case c, List<string> earth, List<string> past, List<string> round, Action<int> stood)
    {
        // Each a quarter turn on from the last: whose a ground cell between two of its cells is goes by the way it is turned.
        float yaw = (_turned++ + Rolled.NextSingle() * 0.8f - 0.4f) * MathF.PI * 0.5f;
        if (Stand(c.Plan, yaw) is not { } from) { Fail($"SET-UP MISS: no slope near the start for {c.Name}"); yield break; }
        _game.Survivor.PlaceOutside((from + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
        foreach (int x in _drive.Wait(10)) yield return x;
        float fall = 0f;
        _game.Builder.BaseFoot = (low, top) => { fall = top - low; return low - c.Deep; };
        TickJobs.Reset();
        WholePlacement job = _game.Builder.PlaceWhole(c.Plan);
        for (int t = 0; t < 1800 && !job.Done; t++) yield return 0;
        _game.Builder.BaseFoot = null;
        if (job.Vessel is not { } v) { Fail($"SET-UP MISS: {c.Name} wasn't set down: {job.Why}"); yield break; }
        c.Id = v.Id;
        c.Room ??= v.Rooms.Sealed.SelectMany(r => r.Cells).Where(p => !v.Structure.Has(p)).ToList();
        for (int t = 0; t < 600 && v.PendingShapes > 0; t++) yield return 0;
        foreach (int x in _drive.Wait(5)) yield return x;

        ChunkStore undug = new(Zone.Planet.Terrain.Store.Base);
        Int3 At(TerrainDigging.Terrain.Int3 cell) => StructureBridge.CellAt(v.Structure, v.Body.FromWorld(new N.Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f)));
        // What of its rooms was in the ground, and what of the ground round it is gone.
        var (lo, hi) = Box(v, 8f);
        var (rooms, gone) = (c.Room.ToHashSet(), new List<Int3>());
        int buried = 0;
        for (int x = Mathf.FloorToInt(lo.X); x <= hi.X; x++) for (int y = Mathf.FloorToInt(lo.Y); y <= hi.Y; y++) for (int z = Mathf.FloorToInt(lo.Z); z <= hi.Z; z++)
        {
            var cell = Zone.Planet.Terrain.Canonical(new(x, y, z));
            if (!undug.IsSolid(cell)) continue;
            Int3 p = At(new(x, y, z));
            if (rooms.Contains(p)) buried++;
            if (c.Corner?.Contains(p) == true)
            {
                _corner++;
                if (Zone.Planet.Terrain.Store.IsRemoved(cell)) _cornerGone++;
            }
            if (Zone.Planet.Terrain.Store.IsRemoved(cell) && !rooms.Contains(p) && !v.Structure.Has(p) && !BeforeADoor(v, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f))) gone.Add(p);
        }
        stood(buried);
        if (gone.Count > 0) past.Add($"{c.Name}: {gone.Count} cells gone outside it, {string.Join(", ", gone.Take(6))}");
        List<string> left = Earth(c, v);
        if (left.Count > 0) earth.Add($"{c.Name}: {left[0]}");
        // The ground's top round it, out from its walls, and over its roof if that is under the ground: as the world made it.
        var (now, was) = (new GroundFaces(Zone, lo, hi), new GroundFaces(Zone, lo, hi, undug: true));
        var columns = v.Structure.Cells().Select(b => (b.pos.X, b.pos.Z)).ToHashSet();
        var (min, max) = v.Structure.Bounds();
        float roof = v.ToWorld(StructureBridge.CellCenter(v.Structure, max)).Y + 0.5f, most = 0f;
        int apart = 0, points = 0, over = 0, edges = 0;
        float edge = 0f;
        string worst = null;
        var spots = new List<string>();
        var mouths = c.Room.Where(p => Mouth(c, v, p)).ToList();
        for (int i = (min.X - 5) * 2; i <= (max.X + 5) * 2; i++) for (int j = (min.Z - 5) * 2; j <= (max.Z + 5) * 2; j++)
        {
            Vector3 p = v.ToWorld(new N.Vector3(i * 0.5f + 0.25f, 0f, j * 0.5f + 0.25f) + StructureBridge.CellCenter(v.Structure, Int3.Zero));
            bool within = columns.Contains((Mathf.RoundToInt(i * 0.5f + 0.25f), Mathf.RoundToInt(j * 0.5f + 0.25f)));
            if (was.At(p.X, p.Z) is not { Count: > 0 } before || within && before[^1] < roof + 0.3f) continue;
            points++;
            if (within) over++;
            float off = now.At(p.X, p.Z) is { Count: > 0 } after ? MathF.Abs(after[^1] - before[^1]) : 99f;
            if (off <= 0.02f || BeforeADoor(v, new Vector3(p.X, before[^1], p.Z), 1.5f)) continue; // (a ground cell's half past what is dug, and as far again as its slope reaches)
            // The earth's edge at an opening slopes into it a little, half a metre out from the wall at most and beside it.
            float u = i * 0.5f + 0.25f, w = j * 0.5f + 0.25f;
            bool brink = off < 0.25f && mouths.Any(m => MathF.Abs(u - m.X) < 3f && MathF.Abs(w - m.Z) < 3f) && columns.Any(c => MathF.Abs(u - c.X) < 1f && MathF.Abs(w - c.Z) < 1f);
            if (!brink)
            {
                if (off > most) worst = $"{u:F1} {w:F1}{(within ? ", over its roof" : "")}, {columns.Min(c => MathF.Max(MathF.Abs(u - c.Item1), MathF.Abs(w - c.Item2))) - 0.5f:F1} m from its walls, {before[^1]:F1} before";
                (apart, most) = (apart + 1, MathF.Max(most, off));
                spots.Add($"{u:F1},{w:F1}:{off:F2}");
            }
            else (edges, edge) = (edges + 1, MathF.Max(edge, off));
        }
        foreach (Int3 m in mouths)
            foreach (Dir d in Dirs.All)
            {
                if (m + d.Vec() is var p && (v.Structure.Has(p) || rooms.Contains(p))) continue;
                Vector3 Along(float by) => v.ToWorld(StructureBridge.CellCenter(v.Structure, m) + new N.Vector3(d.Vec().X, d.Vec().Y, d.Vec().Z) * by);
                if (new[] { 0.6f, 1.2f }.Any(by => Along(by) is var e && Natural(e) < e.Y + 0.3f)) continue; // (its top is under the cell's middle: open there)
                if (new[] { 0.6f, 1.2f }.Any(by => !Zone.Planet.Terrain.Store.IsSolid(Zone.Planet.Terrain.Canonical(TerrainDigging.Terrain.Int3.Floor(Along(by).ToNumerics()))))) continue;
                _against++;
                if (!now.Meets(Along(-1.4f), Along(1.2f))) _sheer.Add($"{c.Name}: {m}");
            }
        if (apart > 0)
        {
            GD.Print($"  (off at, by its own cells: {string.Join(" ", spots.Take(24))})");
        }
        if (apart > 0) round.Add($"{c.Name}: the ground's top not as it was at {apart} of {points} points, {most:F2} m the most, at {worst}");
        GD.Print($"  ({c.Name}: {v.Structure.BlockCount} blocks at {v.Body.WorldPosition.ToGodot():F1}, the ground under it falling {fall:F1} m; {buried} cells of its {c.Room.Count} of room were in the ground, {left.Count} hold earth; {gone.Count} cells gone outside; {over} points over its roof; at its openings {edges} points before the wall lie up to {edge:F2} m lower; worst tick {job.WorstTickMs:F1} ms, ground {job.GroundMs:F1} ms; {TickJobs.Report})");
        foreach (int x in Shots(c, "placed")) yield return x;
    }

    /// <summary>Whether a point lies on the way straight out of (or into) one of a base's doors, over its foot: cleared where earth stands before it (<see cref="Doors"/> has the rule itself).</summary>
    static bool BeforeADoor(Vessel v, Vector3 p, float more = 0f) => v.Structure.Blocks().Where(b => v.Structure.TypeOf(b.block).IsDoor).Any(b =>
    {
        var cells = v.Structure.CellsOf(b.pos, b.block).Select(c => v.ToWorld(StructureBridge.CellCenter(v.Structure, c))).ToList();
        Vector3 middle = cells.Aggregate(Vector3.Zero, (a, c) => a + c) / cells.Count, off = p - middle;
        Int3 way = Orientations.ToWorld(b.block.Rot, Dir.PosZ).Vec();
        Vector3 along = v.ToWorld(new N.Vector3(way.X, way.Y, way.Z)) - v.ToWorld(N.Vector3.Zero);
        float wide = cells.Max(c => MathF.Abs((c - middle).Dot(along.Cross(Vector3.Up)))) + 0.5f;
        return MathF.Abs(off.Dot(along)) < 25f && MathF.Abs(off.Dot(along.Cross(Vector3.Up))) < wide + 1.1f + more && p.Y > cells.Min(c => c.Y) - 0.85f; // (to the ground cell its foot is in: up to 0.8 m under it)
    });

    /// <summary>The box round a base in the world, with a margin.</summary>
    static (Vector3 Lo, Vector3 Hi) Box(Vessel v, float margin)
    {
        var (min, max) = v.Structure.Bounds();
        Vector3 a = v.ToWorld(StructureBridge.CellCenter(v.Structure, min)), b = v.ToWorld(StructureBridge.CellCenter(v.Structure, max));
        return (a.Min(b) - Vector3.One * margin, a.Max(b) + Vector3.One * margin);
    }

    // ---- The ground in them --------------------------------------------------------------------------

    /// <summary>Each cell of its rooms with a face of the ground in it, over its floor, or full of it.</summary>
    List<string> Earth(Case c, Vessel v)
    {
        var (lo, hi) = Box(v, 2f);
        var faces = new GroundFaces(v.Zone, lo, hi);
        var held = new List<string>();
        foreach (Int3 cell in c.Room.Where(p => !Mouth(c, v, p)))
        {
            Vector3 at = v.ToWorld(StructureBridge.CellCenter(v.Structure, cell));
            bool Face(float dx, float dz) => faces.At(at.X + dx, at.Z + dz).Any(y => y > at.Y - 0.48f && y < at.Y + 0.48f);
            if (Face(0f, 0f) || Face(0.2f, 0.2f) || Face(-0.2f, -0.2f)) held.Add($"the ground's face in {cell}");
            else if (v.Zone.Planet.Terrain.Store.IsSolid(v.Zone.Planet.Terrain.Canonical(TerrainDigging.Terrain.Int3.Floor(at.ToNumerics())))) held.Add($"{cell} full of earth");
        }
        return held;
    }

    /// <summary>A cell open in a wall straight to the outside: earth against it has its face there, in the wall's own thickness.</summary>
    static bool Mouth(Case c, Vessel v, Int3 cell) => Dirs.All.Any(d => cell + d.Vec() is var p && !v.Structure.Has(p) && !c.Room.Contains(p));

    string Said(Vessel v, Case c) => Earth(c, v) is { Count: > 0 } held ? $"earth in {held.Count} of its {c.Room.Count} cells of room" : "no earth in its rooms";

    /// <summary>The ground in and round a base: at each point half a metre apart, so far out from it, every height it has a face at.</summary>
    static Dictionary<(int, int), List<float>> Ground(Vessel v, int wide)
    {
        var (lo, hi) = Box(v, wide + 2f);
        var faces = new GroundFaces(v.Zone, lo, hi + Vector3.Up * 12f);
        var (min, max) = v.Structure.Bounds();
        var at = new Dictionary<(int, int), List<float>>();
        for (int i = (min.X - wide) * 2; i <= (max.X + wide) * 2; i++) for (int j = (min.Z - wide) * 2; j <= (max.Z + wide) * 2; j++)
        {
            Vector3 p = v.ToWorld(new N.Vector3(i * 0.5f + 0.25f, 0f, j * 0.5f + 0.25f));
            at[(i, j)] = faces.At(p.X, p.Z).Select(y => y - v.Body.WorldPosition.Y).ToList();
        }
        return at;
    }

    (float, int, int, string) Against(Case c, Vessel v)
    {
        float most = 0f;
        int apart = 0;
        Dictionary<(int, int), List<float>> now = Ground(v, c.Out);
        foreach (var (p, was) in c.Left)
        {
            List<float> there = now[p];
            float off = there.Count != was.Count ? 9.99f : was.Count == 0 ? 0f : was.Zip(there, (a, b) => MathF.Abs(a - b)).Max();
            if (off <= 0.02f) continue;
            apart++;
            // (A face more or less: how much higher or lower the ground stands there.)
            most = MathF.Max(most, off < 9f ? off : MathF.Abs((there.Count > 0 ? there[^1] : was[^1]) - (was.Count > 0 ? was[^1] : there[^1])));
        }
        return (most, apart, c.Left.Count, Said(v, c));
    }

    // ---- Somebody in it, and what it costs -------------------------------------------------------------

    /// <summary>Somebody who has got in among the earth of a base's room before it is emptied: they come down onto its floor, not thrown and not shut in.</summary>
    IEnumerable<int> Inside(Case shut)
    {
        Vessel gone = Of(shut, Zone);
        Zone.Remove(gone);
        yield return 0;
        shut.Id = 0;
        float yaw = Rolled.NextSingle() * MathF.Tau;
        if (Stand(shut.Plan, yaw) is not { } from) { Fail("SET-UP MISS: no second slope for the shut box"); yield break; }
        _game.Survivor.PlaceOutside((from + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(20)) yield return x;
        (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
        foreach (int x in _drive.Wait(10)) yield return x;
        // Its floor half a metre under half way between the lowest and the highest ground under it: that height crosses the box on any slope. (A metre under the
        // highest left hardly any earth in the room where only a corner of the box stood as high: volcanic 2339813752729968576.)
        _game.Builder.BaseFoot = (low, top) => (low + top) * 0.5f - 1.5f;
        WholePlacement job = _game.Builder.PlaceWhole(shut.Plan);
        for (int t = 0; t < 1800 && !job.Done && job.Vessel == null; t++) yield return 0;
        _game.Builder.BaseFoot = null;
        if (job.Vessel is not { } v) { Fail($"SET-UP MISS: the shut box wasn't set down: {job.Why}"); yield break; }
        shut.Id = v.Id;
        // The spot in its room with the least earth over the floor, but some.
        var spot = shut.Room.Where(p => p.Y == 1).Select(p => v.ToWorld(StructureBridge.CellCenter(v.Structure, p)))
            .Select(p => (At: p, Earth: Zone.Grounds.Natural(p.X, p.Z) - (p.Y - 0.5f))).Where(p => p.Earth is > 0.25f and < 1.1f).OrderByDescending(p => p.Earth).FirstOrDefault();
        if (spot.At == default) { Fail("SET-UP MISS: nowhere in the box somebody could stand on the earth in it"); yield break; }
        _game.Survivor.PlaceOutside(new N.Vector3(spot.At.X, spot.At.Y - 0.5f + spot.Earth + 0.05f, spot.At.Z)); // STAGING: in through the wall
        float most = 0f, aside = 0f, floor = spot.At.Y - 0.5f;
        Vector3 last = _game.Survivor.WorldFeet, first = last;
        for (int t = 0; t < 180; t++)
        {
            yield return 0;
            Vector3 now = _game.Survivor.WorldFeet;
            // (Down a step at once, and 5 cm more, is how anybody comes off one: CharacterBinding.)
            Vector3 by = last.Y - now.Y > 0f && last.Y - now.Y <= Zone.Physics.Rules.Walking.StepHeight + 0.06f ? new(now.X - last.X, 0f, now.Z - last.Z) : now - last;
            (most, aside, last) = (MathF.Max(most, by.Length() * 60f), MathF.Max(aside, new Vector2(now.X - first.X, now.Z - first.Z).Length()), now);
        }
        Check(job.Done && MathF.Abs(last.Y - floor) < 0.1f && most < 6f && aside < 0.5f,
            $"somebody standing on the earth in a base's room as it is emptied comes down onto its floor, not thrown and not shut in ({spot.Earth:F2} m of earth under them; {last.Y - floor:F2} m over the floor after, {most:F1} m/s at most but for a step down, {aside:F2} m aside)");
        foreach (int x in Shots(shut, "inside")) yield return x;
    }

    /// <summary>What setting one down spends on the ground, at PLACE's own height and at the lowest: the Outpost, and a hall 61 cells square and 13 high with a gap in its wall. Measured alone.</summary>
    IEnumerable<int> Cost()
    {
        var hall = Box("gap", 0f, 61, 13);
        foreach (var (name, plan, low) in new[] { ("the Outpost, PLACE's own height", Cases().First().Plan, false), ("the Outpost, at the lowest ground", Cases().First().Plan, true), ("the hall", hall.Plan, true) })
        {
            float yaw = Rolled.NextSingle() * MathF.Tau;
            if (Stand(plan, yaw) is not { } from) { Fail($"SET-UP MISS: no slope for {name}"); yield break; }
            _game.Survivor.PlaceOutside((from + Vector3.Up * 0.2f).ToNumerics());
            foreach (int x in _drive.UntilSettled(20)) yield return x;
            (_game.Survivor.Yaw, _game.Survivor.Pitch) = (yaw, 0f);
            foreach (int x in _drive.Wait(120)) yield return x;
            _game.Builder.BaseFoot = low ? (l, _) => l : null;
            TickJobs.Reset();
            WholePlacement job = _game.Builder.PlaceWhole(plan);
            var ticks = new List<double>();
            double before = 0;
            int began = 0, t = 0;
            for (; t < 3600 && !job.Done; t++)
            {
                yield return 0;
                if (job.Vessel != null && began == 0) (began, before) = (t, job.GroundMs);
                else if (began > 0) { ticks.Add(job.GroundMs - before); before = job.GroundMs; }
            }
            _game.Builder.BaseFoot = null;
            if (job.Vessel is not { } v) { Fail($"SET-UP MISS: {name} wasn't set down: {job.Why}"); yield break; }
            GD.Print($"cost: {name}: {plan.BlockCount} blocks; its ground cleared {t - began} ticks after it stood, {ticks.Sum():F1} ms in all, the worst tick {ticks.DefaultIfEmpty().Max():F1} ms ({string.Join(" ", ticks.Where(m => m > 0.05).Select(m => m.ToString("F1")))}); the worst tick of the whole placing {job.WorstTickMs:F1} ms; {TickJobs.ByName}");
            // Put back: the same call once more over what it cleared, step by step.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var parts = v.GroundParts();
            double blocks = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            v.ClearGround(rooms: true);
            GD.Print($"cost: {name}: its blocks in the ground found in {blocks:F1} ms ({parts.Sum(p => p.Count)}); the whole clearing done again at once {clock.Elapsed.TotalMilliseconds:F1} ms");
            foreach (int x in _drive.Wait(120)) yield return x;
            Zone.Remove(v);
            foreach (int x in _drive.Wait(60)) yield return x;
        }
    }

    // ---- Pictures ---------------------------------------------------------------------------------------

    /// <summary>--shots: a base from outside, and its room from a corner of it, the sleeper by the base so that the ground is drawn and solid.</summary>
    IEnumerable<int> Shots(Case c, string when)
    {
        if (Arg("shots") is not { } dir || DisplayServer.GetName() == "headless" || Of(c, Zone) is not { } v) yield break;
        Directory.CreateDirectory(dir);
        var (lo, hi) = Box(v, 0f);
        Vector3 mid = (lo + hi) * 0.5f, side = Zone.Grounds.NaturalAt(hi.X + 4f, mid.Z);
        if (when != "inside") _game.Survivor.PlaceOutside((side + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(40)) yield return x;
        foreach (int x in Harness.Noon(Zone, mid)) yield return x;
        foreach (long id in Zone.Streamer.FloraNear(mid, 25f).Select(p => p.Id).ToList()) // STAGING: nothing between
        {
            Zone.Planet.Felled.Add(id);
            Zone.Streamer.Fell(id);
        }
        var low = c.Room.Where(p => p.Y == c.Room.Min(q => q.Y)).ToList();
        Vector3 Cell(Int3 p) => v.ToWorld(StructureBridge.CellCenter(v.Structure, p));
        if (low.Count > 0)
        {
            Int3 near = low.MinBy(p => p.X + p.Z), far = low.MaxBy(p => p.X + p.Z);
            Vector3 eye = Cell(near) + Vector3.Up * 1.4f;
            var lamp = new OmniLight3D { OmniRange = 20f, LightEnergy = 2.5f, Position = eye + Vector3.Up * 0.3f }; // STAGING: the boxes have no lights
            Zone.AddChild(lamp);
            foreach (int x in Snap(eye, Cell(far), $"{dir}/{World.Kind}-{Slug(c.Name)}-{when}-room.png")) yield return x;
            // What is open in its front wall, from 3 m inside it.
            var open = c.Room.Where(p => Mouth(c, v, p) && !v.Structure.Has(p + Dir.NegZ.Vec())).ToList();
            if (open.Count > 0)
            {
                N.Vector3 middle = new(open.Average(p => (float)p.X), open.Min(p => p.Y) + 0.9f, open[0].Z);
                Vector3 In(float z, float y) => v.ToWorld((middle + new N.Vector3(0f, y, z)) * v.Structure.Grid.CellSize);
                lamp.Position = In(3f, 1f);
                foreach (int x in Snap(In(3.4f, 0.4f), In(0f, 0f), $"{dir}/{World.Kind}-{Slug(c.Name)}-{when}-opening.png")) yield return x;
            }
            lamp.QueueFree();
        }
        Vector3 off = Zone.Grounds.NaturalAt(hi.X + 9f, hi.Z + 9f) + Vector3.Up * 3f;
        foreach (int x in Snap(off, mid, $"{dir}/{World.Kind}-{Slug(c.Name)}-{when}.png")) yield return x;
    }

    static string Slug(string name) => string.Concat(name.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')).Replace("--", "-");

    IEnumerable<int> Snap(Vector3 eye, Vector3 at, string file)
    {
        _game.Visor.Visible = false;
        _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
        foreach (int x in _drive.Wait(45)) yield return x;
        GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        _game.FixedCamera = null;
        _game.Visor.Visible = true;
    }
}
