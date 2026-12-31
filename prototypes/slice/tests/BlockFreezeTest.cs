using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using GalHack.Geometry;
using GalHack.Items;
using GalHack.Structures;
using GalHack.Testing;
using GalHack.Physics.Engine;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface;
using Slice.Construction;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Int3 = GalHack.Structures.Int3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Tests;

/// <summary>
/// Placing, taking and breaking a block never freezes the game (root-fix-tasks.md, T4.10; #752): the worst frame from the click until it
/// has settled stays inside a 60 fps frame, by the paths play uses (the build tool, a shot), on a structure of any size, standing or
/// flying, one edit at a time, a run of them, and four structures edited in one tick; and all that is worked out only round an edit (the
/// pieces cut loose, the rooms, the light, the weight and the totals) comes to what a full recount of the structure does. Timed on the
/// minimum spec's stand-in at the lowest preset: run it quiet.
/// </summary>
public partial class BlockFreezeTest : FocusScene
{
    protected override double WatchdogMinutes => 14;

    /// <summary>A frame at 60 fps, ms.</summary>
    const double Frame = 1000.0 / 60;

    /// <summary>How long after a click anything it set off may still land, ticks (the light is asked for at most every quarter second, then flooded).</summary>
    const int Settled = 50;

    /// <summary>Between two clicks of someone clicking as fast as they can, ticks.</summary>
    const int Click = 6;

    /// <summary>Cores' worth of work other programs may do while a try is timed: over it, a frame that waited for a core can't be told from a slow one. (The machine at rest, a browser and a chat open: up to 1 of its 16.) A stall of the game's own, on a worker, a lock or the collector, leaves the others' work low and is judged.</summary>
    const double Others = 2;

    Game.Game _game;
    Meter _meter;
    Random _clicks; // where a structure's edits land: its own dice, so a try made again elsewhere (the warm-up's, spoilt) never moves them
    Catalogue Cat => _game.Zone.Data.Catalogue;

    protected override IEnumerable<int> Scenario()
    {
        Engine.MaxFps = 60;
        var args = new Dictionary<string, string> { ["screen"] = "0" }; // (headless: no screen to pick)
        MinSpec.Apply(args, always: true);
        foreach (int x in Begin(settings: args["settings"])) yield return x;
        _game = Play.Game;
        Quiet(_game);
        AddChild(_meter = new Meter() { Split = new SystemSplit(this, _game, _game.Zone), Names = Arg("says") != null }); // (--says=1: every worst frame names what it was)

        Pieces();
        foreach (int x in Timed()) yield return x;
        if (Arg("only") is null or "doors") foreach (int x in ByDoors()) yield return x;
        if (Arg("only") == "doors") yield break;
        foreach (int x in AtOnce()) yield return x;
        if (Arg("only") != null) yield break;
        foreach (int x in Ring()) yield return x;
        foreach (int x in Recount()) yield return x;
    }

    /// <summary>One edit of each kind, three times over, then a run of them, on structures from a few blocks to thousands; the sleeper aboard those with rooms.</summary>
    IEnumerable<int> Timed()
    {
        var list = new List<(string Name, Func<Vessel> Make, float Half, bool Rooms)>
        {
            ("warm-up", () => Base(Hall(5, false)), 21f, true), // (the code's first runs, compiled as they come: not judged)
            ("the bunker", () => _game.Bunker.Ruin, 0f, false),
            ("a new base", () => Base(Plate()), 3f, false),
            ("a base", () => Base(Hall(2, false)), 9f, true),
            ("a big base", () => Base(Hall(5, false)), 21f, true),
            ("a frigate", () => Ship(_game.Zone.Data.Blueprint("frigate.gbp")), 14f, false),
            ("a ship", () => Ship(Hall(2, true)), 9f, true),
            ("a big ship", () => Ship(Hall(5, true)), 21f, true),
            ("a base packed with devices", () => Base(Packed(Cat, true)), 12f, false),
            ("the same in plain blocks", () => Base(Packed(Cat, false)), 12f, false),
            ("a base of panelled rooms", () => Base(Panelled()), 12f, false),
        };
        // (--plan=<file>: a craft of a plan's own, edited where its drawing is fullest.)
        if (Arg("plan") is string file)
        {
            Structure Its() => Blueprint.Load(System.IO.File.ReadAllText(file), Cat, out _);
            var (low, high) = Its().Bounds();
            list.Add(("a craft of its own plan", () => Ship(Its()), Math.Max(Math.Max(high.X, -low.X), Math.Max(high.Z, -low.Z)) + 1f, false));
        }
        // (--only=bunker, a quick look at one of them: the warm-up, it and the four at once, nothing else.)
        string only = Arg("only");
        if (only != null) list.RemoveAll(l => l.Name != "warm-up" && !l.Name.EndsWith(only));
        var typical = new Dictionary<string, double>();
        var loaded = new HashSet<string>(); // (those with a figure taken with other programs about)
        foreach (var (name, make, half, rooms) in list)
        {
            if (half > 0f) foreach (int x in Site(half)) yield return x;
            else foreach (int x in Come(_game.Bunker.Outside)) yield return x;
            Vessel v = make();
            _clicks = Rolls.Of($"edits on {name}");
            int before = _loaded, missed = _misses;
            _within = null;
            if (name is "a base of panelled rooms" or "a craft of its own plan")
            {
                var full = v.Structure.Chunks.Keys.Select(c => (At: c, Corners: GalHack.Structures.Presentation.ChunkMesher.Blocks(v.Structure, c, colliders: false).Opaque.VertexCount)).MaxBy(c => c.Corners);
                _within = full.At;
                GD.Print($"  ({name}: {v.Structure.BlockCount} blocks in {v.Structure.Chunks.Count} chunks; edited in chunk {full.At}, {full.Corners} corners drawn)");
            }
            foreach (int x in Still(30)) yield return x;
            int middle = half > 9f ? 0 : 4; // (of a room: Hall)
            if (rooms) _game.Survivor.PlaceAboard(v, StructureBridge.CellCenter(v.Structure, new Int3(middle, 0, middle)) - N.Vector3.UnitY * 0.5f);
            foreach (int x in Still(90)) yield return x;

            // (A new base goes to its core in a shot or two: another is laid for the next.)
            IEnumerable<int> Whole()
            {
                if (v.Structure.BlockCount > 5) yield break;
                _game.Zone.Remove(v);
                v = make();
                foreach (int x in Still(60)) yield return x;
            }
            var worst = new Dictionary<string, List<double>>();
            // (the warm-up cuts a piece loose too, which a break may do: the first wreck made compiles its own code)
            foreach (string act in new[] { "place", "place", "place", "take", "take", "take", "break", "break", "break" }.Concat(name == "warm-up" ? new[] { "arm", "arm" } : Array.Empty<string>()))
            {
                if (!worst.TryGetValue(act, out List<double> of)) worst[act] = of = new List<double>();
                foreach (int x in Judged($"{act} a block on {name}", () => Do(v, act), of, ready: Whole, judged: name != "warm-up")) yield return x;
            }
            string says = string.Join(", ", worst.Select(w => $"{w.Key} {string.Join("/", w.Value.Select(ms => ms.ToString("F1")))}"));
            string over = Over();
            if (name == "warm-up")
            {
                _game.Zone.Remove(v);
                continue;
            }

            var run = new List<double>();
            _clicks = Rolls.Of($"fast clicks on {name}");
            foreach (int x in Judged($"click fast on {name}", () => Do(v, "place"), run, clicks: 16, then: i => Do(v, i % 8 < 4 ? "place" : "take"))) yield return x;
            List<double> all = worst.Values.SelectMany(w => w).OrderBy(ms => ms).ToList();
            typical[name] = all.ElementAtOrDefault(all.Count / 2);
            if (_loaded > before || _misses > missed) loaded.Add(name);
            if (_misses == missed) Check(all.Count > 0 && all[^1] < Frame, $"a block placed, taken or broken on {name} of {v.Structure.BlockCount} blocks never holds a frame {Frame:F1} ms (worst frames {says}{over})");
            if (run.Count == 1) Check(run[0] < Frame, $"nor do blocks placed and taken on {name} as fast as hands click (worst frame {run.FirstOrDefault():F1} ms{Over()})");
            if (half > 0f) _game.Zone.Remove(v);
            foreach (int x in Still(20)) yield return x;
        }
        if (only != null) yield break;
        // (Figures taken with other programs about can't be set one against another: a miss, never a pass.)
        foreach (string what in new[] { "base", "ship" })
            if (loaded.Contains($"a {what}") || loaded.Contains($"a big {what}")) Fail($"SET-UP MISS: other programs were about, so no telling what an edit costs a {what} 6 times the size ({typical[$"a {what}"]:F1} ms, {typical[$"a big {what}"]:F1} ms)");
            else Check(typical[$"a big {what}"] < typical[$"a {what}"] + 4, $"an edit costs a {what} 6 times the size no more ({typical[$"a {what}"]:F1} ms, {typical[$"a big {what}"]:F1} ms)");
        var (packed, plain) = (typical["a base packed with devices"], typical["the same in plain blocks"]);
        if (loaded.Contains("a base packed with devices") || loaded.Contains("the same in plain blocks")) Fail($"SET-UP MISS: other programs were about, so no telling what an edit beside devices costs against plain blocks ({packed:F1} ms, {plain:F1} ms)");
        else Check(packed < plain + 4, $"an edit beside devices costs what it does with plain blocks in their place ({packed:F1} ms, {plain:F1} ms)");
    }

    /// <summary>A block put down against each door there is, every size in every style: the chunk it is in is drawn again, that door's frame and all.</summary>
    IEnumerable<int> ByDoors()
    {
        foreach (int x in Site(14f)) yield return x;
        var (s, doors) = Doors();
        Vessel v = Base(s);
        foreach (int x in Still(120)) yield return x;
        BlockType steel = Cat.Type("steel");
        var worst = new List<(string Door, double Ms)>();
        foreach (Int3 door in doors)
        {
            Block d = s.Get(door);
            BlockType type = s.TypeOf(d);
            Int3 over = door + Footprint.Box(type, d.Rot).min + new Int3(0, type.Size.Y, 0);
            var of = new List<double>();
            IEnumerable<int> Open() // (a try that was spoilt left its block there)
            {
                if (!s.Has(over)) yield break;
                _game.Builder.Remove(v, over);
                foreach (int x in Still(Settled)) yield return x;
            }
            foreach (int x in Judged($"place a block by {type.Id} {(char)('a' + d.Shape)}", () =>
            {
                if (_problem.Invoke(_game.Builder, new object[] { v, over, Building.Make(s, steel) }) is string no) { GD.Print($"  (over {type.Id} {(char)('a' + d.Shape)}: {no})"); return null; }
                _game.Pack.Add(Play.BlockItem(steel.Id), 1);
                return () => { if (!(bool)_tryPlace.Invoke(_game.Builder, new object[] { v, over, Building.Make(s, steel), true, -1 })) Fail($"set-up: no block goes over the door at {door}"); };
            }, of, ready: Open)) yield return x;
            if (of.Count > 0) worst.Add(($"{type.Id} {(char)('a' + d.Shape)}", of[0]));
        }
        Check(worst.Count == doors.Count && worst.Count >= 20 && worst.All(w => w.Ms < Frame), $"nor does a block put down beside a door hold a frame, whatever the door's size and style ({worst.Count} doors; worst frames {string.Join(", ", worst.OrderByDescending(w => w.Ms).Take(5).Select(w => $"{w.Door} {w.Ms:F1}"))} ms{Over()})");
        _game.Zone.Remove(v);
    }

    /// <summary>A wall for each style, every size of door in it between steel posts, open above: laid round its middle, so that it stands clear of the sleeper beside it whichever way it is turned.</summary>
    (Structure S, List<Int3> Doors) Doors()
    {
        var s = new Structure(Cat) { Name = "Doors", Mode = CoreMode.Base };
        Block steel = Building.Make(s, Cat.Type("steel"));
        List<BlockType> sizes = Cat.Types.Skip(1).Where(t => t.IsDoor).ToList();
        int wide = sizes.Sum(t => t.Size.X + 1), styles = sizes.Max(t => t.StyleCount), left = -wide / 2, back = -styles * 3;
        for (int x = 0; x <= wide; x++) for (int z = 0; z <= styles * 6; z++) s.Set(new Int3(left + x, -1, back + z), steel);
        s.SetCore(new Int3(left, 0, -back), Building.Make(s, Cat.CoreType), GalHack.Claims.Claim.Sleepers);
        var doors = new List<Int3>();
        for (int k = 0; k < styles; k++)
        {
            int x = left, z = back + k * 6;
            foreach (BlockType t in sizes)
            {
                for (int y = 0; y <= t.Size.Y; y++) { s.Set(new Int3(x, y, z), steel); s.Set(new Int3(x + t.Size.X + 1, y, z), steel); }
                if (k < t.StyleCount)
                {
                    Int3 at = new Int3(x + 1, 0, z) - Footprint.Box(t, Orientations.Identity).min;
                    s.Set(at, Building.Make(s, t, rot: Orientations.Identity, style: k));
                    doors.Add(at);
                }
                x += t.Size.X + 1;
            }
        }
        s.DirtyChunks.Clear();
        return (s, doors);
    }

    /// <summary>Four structures, four edits, one tick.</summary>
    IEnumerable<int> AtOnce()
    {
        var all = new List<Vessel> { _game.Bunker.Ruin };
        foreach (int x in Site(9f)) yield return x;
        all.Add(Base(Hall(2, false)));
        _site = Play.FlatSpot(_site, 24f, Rolled.NextSingle() * 6f, 1f, span: 9f);
        all.Add(Ship(Hall(2, true)));
        _site = Play.FlatSpot(_site, 48f, Rolled.NextSingle() * 6f, 1f, span: 5f);
        all.Add(Base(Hall(1, false)));
        foreach (int x in Still(120)) yield return x;
        var worst = new List<double>();
        foreach (string act in new[] { "place", "take", "break" })
            foreach (int x in Judged($"{act} a block on each of four structures", () =>
            {
                List<Action> acts = all.Select(v => Do(v, act)).ToList();
                return acts.Contains(null) ? null : () => { foreach (Action go in acts) go(); };
            }, worst)) yield return x;
        Check(worst.Count == 3 && worst.Max() < Frame, $"four blocks on four structures in one tick hold the frame (worst {worst.DefaultIfEmpty().Max():F1} ms{Over()})");
        foreach (Vessel v in all.Skip(1)) _game.Zone.Remove(v);
    }

    /// <summary>The worst there is for finding what came loose: a ring, opened by one block, still joined the whole way round.</summary>
    IEnumerable<int> Ring()
    {
        foreach (int x in Site(21f)) yield return x;
        var s = new Structure(Cat) { Name = "Ring" };
        Block steel = Building.Make(s, Cat.Type("steel"));
        for (int x = -20; x <= 20; x++)
            for (int z = -20; z <= 20; z++)
                if (Math.Max(Math.Abs(x), Math.Abs(z)) == 20) for (int y = 0; y < 12; y++) if (y < 2 || (x, z) is not (0, 20)) s.Set(new Int3(x, y, z), steel);
        // (one column thick where it is cut: two blocks, taken one at a time)
        s.SetCore(new Int3(-19, 0, 0), Building.Make(s, Cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        Vessel v = Base(s);
        foreach (int x in Still(90)) yield return x;
        // Opened and, should the machine have been busy, put back and opened again.
        var ms = new List<double>();
        int blocks = s.BlockCount;
        foreach (int x in Judged("open a ring", () =>
        {
            foreach (int y in new[] { 0, 1 }) if (!s.Has(new Int3(0, y, 20))) s.Set(new Int3(0, y, 20), steel);
            return () => { foreach (int y in new[] { 1, 0 }) _game.Builder.Remove(v, new Int3(0, y, 20)); };
        }, ms)) yield return x;
        bool whole = s.BlockCount == blocks - 2 && Connectivity.Pieces(s).Count == 1; // (none but the two taken has left it)
        Check(whole && ms.Count == 1 && ms[0] < Frame, $"a ring of {s.BlockCount} blocks cut open stays one piece and holds the frame ({ms.FirstOrDefault():F1} ms, {blocks - s.BlockCount} gone)");
        _game.Zone.Remove(v);
    }

    /// <summary>What came loose, by what each chunk remembers of itself, against the whole structure walked cell by cell: hundreds of holes of every size, in halls and in a lattice that falls apart.</summary>
    void Pieces()
    {
        int edits = 0, cut = 0;
        string wrong = null;
        foreach (Structure s in new[] { Hall(2, false), Lattice(), Lattice(), Lattice() })
        {
            Connectivity.SplitOff(s);
            for (int i = 0; i < 150 && s.Count > 20 && wrong == null; i++, edits++)
            {
                List<Int3> cells = s.Cells().Select(c => c.pos).ToList();
                Int3 at = cells[Rolled.Next(cells.Count)];
                int reach = Rolled.Next(3);
                foreach (Int3 p in cells)
                    if (Math.Abs(p.X - at.X) + Math.Abs(p.Y - at.Y) + Math.Abs(p.Z - at.Z) <= reach && (p != s.Core || Rolled.Next(40) == 0)) s.Clear(p);
                for (int k = Rolled.Next(3); k > 0 && s.Has(at) == false; k--) s.Set(at + Dirs.All[Rolled.Next(6)].Vec(), Building.Make(s, Cat.Type("steel")));
                // Walked: from each cell no walk has come to, all that is joined to it.
                var known = new List<HashSet<Int3>>();
                foreach (Int3 p in s.Cells().Select(c => c.pos)) if (!known.Exists(w => w.Contains(p))) known.Add(Connectivity.Reachable(s, p));
                string Of(IEnumerable<IEnumerable<Int3>> pieces) => string.Join(" ", pieces.Select(p => string.Join(",", p.Select(c => c.ToString()).OrderBy(c => c, StringComparer.Ordinal))).OrderBy(p => p, StringComparer.Ordinal));
                Int3? core = s.Core;
                int count = s.Count, largest = known.Max(p => p.Count);
                string there = Of(known);
                List<Structure> found = Connectivity.SplitOff(s);
                cut += found.Count;
                if (Of(found.Append(s).Select(p => p.Cells().Select(c => c.pos))) != there) wrong = $"edit {i} of a structure of {count} cells: {found.Count + 1} pieces found, {known.Count} there";
                else if (core is Int3 c ? !s.Has(c) : s.Count != largest) wrong = $"edit {i} of a structure of {count} cells: the piece of {s.Count} stayed, not {(core != null ? "the core's" : $"the largest, of {largest}")}";
                else if (found.Zip(found.Skip(1)).Any(p => p.First.Count < p.Second.Count)) wrong = $"edit {i} of a structure of {count} cells: the wrecks don't come largest first";
            }
        }
        if (wrong == null && cut < 50) Fail($"set-up: {cut} pieces came loose in {edits} edits");
        Check(wrong == null, $"the pieces {edits} edits cut loose ({cut}) are those the whole structure walked finds ({wrong ?? "every one"})");
    }

    /// <summary>A base edited every way there is for a while, its every answer against the same structure's, made afresh.</summary>
    IEnumerable<int> Recount()
    {
        foreach (int x in Site(9f)) yield return x;
        Vessel v = Base(Hall(2, false));
        Structure s = v.Structure;
        _game.Survivor.PlaceAboard(v, StructureBridge.CellCenter(s, new Int3(4, 0, 4)) - N.Vector3.UnitY * 0.5f);
        foreach (int x in Still(60)) yield return x;
        int edits = 0, wrecks = 0, rooms = v.Rooms.Sealed.Count();
        var wrong = new SortedSet<string>(StringComparer.Ordinal);
        for (int round = 0; round < 8; round++)
        {
            for (int i = 0; i < 12; i++)
            {
                string act = new[] { "place", "take", "break", "device", "arm" }[Rolled.Next(5)];
                int held = _game.Zone.Vessels.Count;
                Action go = Do(v, act);
                if (go == null) continue;
                go();
                edits++;
                foreach (int x in Still(2)) yield return x;
                wrecks += Math.Max(0, _game.Zone.Vessels.Count - held);
            }
            v.SwitchMode(round % 2 == 0 ? CoreMode.Flight : CoreMode.Base);
            foreach (int x in Still(Settled)) yield return x;

            Structure copy = Copy(s);
            void Same(string what, bool same) { if (!same) wrong.Add(what); }
            StructureStats a = StructureStats.Compute(s), b = StructureStats.Compute(copy);
            Same("blocks", a.Blocks == b.Blocks && a.Components == b.Components && a.Containers == b.Containers && a.Generators == b.Generators && a.Lights == b.Lights && a.Thrusters == b.Thrusters);
            Same("power", Near(a.PowerOut, b.PowerOut) && Near(a.PowerUse, b.PowerUse) && Near(a.BankMJ, b.BankMJ) && Near(a.CapacitorMJ, b.CapacitorMJ));
            Same("toughness", Near(a.MaxHp, b.MaxHp));
            Same("life support", Near(a.LifeSupportAir, b.LifeSupportAir));
            var (m, n) = (StructureBridge.Mass(s), StructureBridge.Mass(copy));
            Same("mass", Near(a.Mass, b.Mass) && Near(m.Mass, n.Mass) && (m.CenterOfMass - n.CenterOfMass).Length() < 1e-3f && (v.Body.CenterOfMass - n.CenterOfMass).Length() < 1e-3f);
            Same("bounds", s.Bounds() == copy.Bounds());
            static string RoomsOf(RoomReport r) => string.Join(";", r.Rooms.Select(x => $"{x.Sealed} {x.Cells.Count} {string.Join(",", x.Cells.Select(c => c.ToString()).OrderBy(c => c, StringComparer.Ordinal))}").OrderBy(x => x, StringComparer.Ordinal));
            Same("rooms and their air", RoomsOf(v.Rooms) == RoomsOf(Rooms.Detect(copy)) && v.Rooms.Rooms.All(r => r.Cells.All(c => v.Rooms.At(c) == r)));
            // (Its own light: where it stands the world's is drawn in its stead.)
            Func<Slice.Surface.StructureSky> world = v.View.SkySource;
            v.View.SkySource = null;
            foreach (int x in Still(2)) yield return x;
            for (int t = 0; t < 240 && !v.View.Relit; t++) yield return 0;
            Same("light", Lit(_sky.GetValue(v.View)).SequenceEqual(Lit(new Slice.Surface.StructureSky().Flood(new CellMap(copy)))));
            v.View.SkySource = world;
            Same("pieces", Connectivity.Pieces(copy).Count == 1);
        }
        if (edits < 60 || wrecks == 0 || rooms == 0) Fail($"set-up: {edits} edits, {wrecks} pieces cut loose, {rooms} sealed rooms to begin with");
        Check(wrong.Count == 0, $"after {edits} mixed edits, {wrecks} pieces cut loose and 8 changes of mode, all that is known of a base is what a full recount finds ({(wrong.Count == 0 ? "all of it" : "not its " + string.Join(", ", wrong))})");
        _game.Zone.Remove(v);
    }

    static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-4 * Math.Max(1, Math.Abs(b));

    static readonly FieldInfo _sky = typeof(StructureMesh).GetField("_sky", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo _open = typeof(Slice.Surface.StructureSky).GetField("_open", BindingFlags.NonPublic | BindingFlags.Instance);
    static byte[] Lit(object sky) => (byte[])_open.GetValue(sky);

    /// <summary>The same structure, made block by block: nothing known of it.</summary>
    Structure Copy(Structure s)
    {
        var c = new Structure(Cat) { Name = s.Name, Mode = s.Mode, CargoMass = s.CargoMass, DoorFields = s.DoorFields };
        foreach (var (p, b) in s.Blocks()) if (p != s.Core) c.Set(p, b);
        if (s.Core is Int3 core) c.SetCore(core, s.Get(core), s.Claim);
        return c;
    }

    Vector3 _site;

    /// <summary>Somewhere flat and new for a structure this far across from its middle, the sleeper beside it.</summary>
    IEnumerable<int> Site(float half)
    {
        _site = Play.FlatSpot(_game.Start, 70f, Rolled.NextSingle() * 6f, 1f, span: half);
        foreach (int x in Come(_site + new Vector3(half + 4f, 0f, 0f))) yield return x;
    }

    /// <summary>
    /// The sleeper at a spot, until the world has nothing of its own left to build there: an edit is timed where someone has been a
    /// while. (A wreck of 23,000 blocks set down as they arrive takes a frame of its own, edit or none.)
    /// </summary>
    IEnumerable<int> Come(Vector3 to)
    {
        foreach (int x in StandAt(_game, to)) yield return x;
        int calm = 0;
        for (int t = 0; t < 3600 && calm < 120; t++)
        {
            calm = _game.Zone.Generation.Idle ? calm + 1 : 0;
            foreach (int x in Still(1)) yield return x;
        }
        if (calm < 120) Fail("set-up: the world never stopped building round the site");
    }

    /// <summary>
    /// One edit (or <paramref name="clicks"/> of them, each next from <paramref name="then"/>), its worst frame from the click until it has settled; <paramref name="ready"/> first. The first try in calm
    /// decides it, fast or slow; one the runtime's compiling made slow is made again. With other programs about (<see cref="Meter.Spoilt"/>) a slow frame may be theirs, but they only ever add to one:
    /// once the test has waited its <see cref="Patience"/> for them, a try that held the frame counts, unless one of this edit's has not. After that only a try in calm can tell, and none is a miss: a hitch
    /// of the game's own that comes one time in three is never put down to them till a lucky try. Each of those is printed, held or not. (<paramref name="judged"/> false: run for its code to be compiled, no more.)
    /// </summary>
    IEnumerable<int> Judged(string what, Func<Action> edit, List<double> of, int clicks = 1, Func<int, Action> then = null, Func<IEnumerable<int>> ready = null, bool judged = true)
    {
        string why = null;
        int slow = 0, held = 0;
        for (int t = 0; t < 16; t++)
        {
            if (ready != null) foreach (int x in ready()) yield return x;
            if (edit() is not Action go) { Fail($"set-up: nowhere to {what}"); yield break; }
            foreach (int x in Still(1)) yield return x; // (finding a place goes through every block, and is no part of the click)
            _meter.Open();
            go();
            for (int i = 1; i < clicks; i++)
            {
                foreach (int x in Still(Click - 1)) yield return x;
                Action next = then(i);
                foreach (int x in Still(1)) yield return x;
                next?.Invoke();
            }
            foreach (int x in Still(Settled)) yield return x;
            double ms = _meter.Close();
            why = _meter.Spoilt;
            bool others = why?.StartsWith("other programs") == true;
            if (ms >= Frame || _meter.Names) GD.Print($"  ({what}: {(_meter.Names ? $"{ms:F1} ms; " : "")}{_meter.Says}{(why != null ? "; again, " + why : "")})");
            else if (others) GD.Print($"  ({what}: {ms:F1} ms at the most, {why})");
            if (others && ms >= Frame) slow++;
            else if (others) held++;
            bool counts = others && ms < Frame && slow == 0 && _waited >= Patience;
            if (why == null || counts || others && !judged)
            {
                if (counts) _loaded++;
                of.Add(ms);
                if (ms >= Frame) _over.Add(_meter.Most);
                yield break;
            }
            foreach (int x in Still(120)) yield return x;
            if (others) foreach (int x in Alone()) yield return x;
        }
        _misses++; // (said once, here: the run fails by it, and what else there is to tell is still told)
        Fail($"SET-UP MISS: never a clean try to {what}: {why}{(slow > 0 ? $" ({slow} tries over the frame and {held} under it with other programs about, and none in calm to say whose that is)" : "")}");
    }

    /// <summary>
    /// A try was spoilt: waits till other programs have left the machine be for three seconds together, <see cref="Patience"/> in all the test at most.
    /// </summary>
    IEnumerable<int> Alone()
    {
        double before = _waited;
        for (int calm = 0; calm < 3 && _waited < Patience;)
        {
            double had = Meter.OtherPrograms();
            long since = Stopwatch.GetTimestamp();
            foreach (int x in Still(60)) yield return x;
            double took = Stopwatch.GetElapsedTime(since).TotalSeconds;
            _waited += took;
            calm = Meter.OtherPrograms() - had < Others * took ? calm + 1 : 0;
        }
        if (_waited - before > 5) GD.Print($"  (waited {_waited - before:F0} s for other programs to leave the machine be, {_waited:F0} in all)");
    }

    /// <summary>How long the test waits for other programs in all, s.</summary>
    const double Patience = 60;
    double _waited;

    /// <summary>Tries counted with other programs about, and edits no try could tell of.</summary>
    int _loaded, _misses;

    /// <summary>What took the most of each frame over the limit since the last time it was asked, for a check's own words: a known failure is known by what it was.</summary>
    string Over()
    {
        string says = _over.Count == 0 ? "" : $"; over it, most of each: {string.Join(", ", _over)}";
        _over.Clear();
        return says;
    }

    readonly List<string> _over = new();

    static IEnumerable<int> Still(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            MinSpec.Hold();
            yield return 0;
        }
    }

    static readonly MethodInfo _tryPlace = typeof(BuildTool).GetMethod("TryPlace", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly MethodInfo _problem = typeof(BuildTool).GetMethod("Problem", BindingFlags.NonPublic | BindingFlags.Instance);

    /// <summary>The chunk edits land in, where only one's are timed.</summary>
    Int3? _within;

    /// <summary>One edit by the path play takes, its place rolled, ready to make: a steel block placed, taken or shot away, a device of several cells placed, or an arm of three blocks built out and shot off at its root. Null if there is nowhere.</summary>
    Action Do(Vessel v, string act)
    {
        Structure s = v.Structure;
        bool Place(Int3 at, Block b) => (bool)_tryPlace.Invoke(_game.Builder, new object[] { v, at, b, true, -1 });
        Action Shoot(Int3 at) => () => v.Hits.Shot(at, v.Body.InParentPoint(StructureBridge.CellCenter(s, at)), N.Vector3.UnitY, 1e6f, DamageType.Kinetic);
        var armour = s.Blocks().Where(b => s.TypeOf(b.block).IsArmor && s.ShapeOf(b.block).IsCube && (_within == null || Structure.ChunkOf(b.pos) == _within)).Select(b => b.pos).ToList();
        if (armour.Count == 0 && act == "place") armour.Add(s.Core.Value); // (shot down to its core)
        for (int t = 0; t < 400 && armour.Count > 0; t++)
        {
            Int3 on = armour[_clicks.Next(armour.Count)];
            if (s.Name == PackedName && (!Beside(on) || act is "take" or "break" && Building.WouldSever(s, on, out _))) continue; // (beside a device, cutting none loose)
            List<Dir> open = Dirs.All.Where(d => !s.Has(on + d.Vec())).ToList();
            if (open.Count == 0) continue;
            if (act == "take") return () => _game.Builder.Remove(v, on);
            if (act == "break") return Shoot(on);
            Int3 way = open[_clicks.Next(open.Count)].Vec(), at = on + way;
            BlockType type = Cat.Type(act == "device" ? "generator-t2" : "steel");
            if (_problem.Invoke(_game.Builder, new object[] { v, at, Building.Make(s, type) }) != null) continue; // (a rule, the ground or a body in its way)
            _game.Pack.Add(Play.BlockItem(type.Id), act == "arm" ? 3 : 1);
            if (act != "arm") return () => { if (!Place(at, Building.Make(s, type))) Fail($"set-up: a {type.Id} goes on {s.Name} at {at}"); };
            if (s.Has(at + way) || s.Has(at + way + way)) continue;
            return () =>
            {
                for (int i = 0; i < 3; i++) if (!Place(at + way * i, Building.Make(s, type))) return; // (the ground, or a body, is in its way)
                Shoot(at)();
            };
        }
        return null;
    }

    /// <summary>A loose weave of steel a cell or two thick, full of holes: most blocks out of it cut something off.</summary>
    Structure Lattice()
    {
        var s = new Structure(Cat) { Name = "Lattice" };
        s.SetCore(Int3.Zero, Building.Make(s, Cat.CoreType), GalHack.Claims.Claim.Sleepers);
        var cells = new List<Int3> { Int3.Zero };
        while (cells.Count < 700)
        {
            Int3 p = cells[Rolled.Next(cells.Count)], way = Dirs.All[Rolled.Next(6)].Vec();
            for (int i = 0; i < 5; i++)
            {
                p += way;
                if (s.Has(p)) break;
                s.Set(p, Building.Make(s, Cat.Type("steel")));
                cells.Add(p);
            }
        }
        return s;
    }

    /// <summary>A few blocks off a core.</summary>
    Structure Plate()
    {
        var s = new Structure(Cat) { Name = "New base" };
        for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) s.Set(new Int3(x, -1, z), Building.Make(s, Cat.Type("steel")));
        Building.Place(s, Int3.Zero, Building.Make(s, Cat.CoreType), GalHack.Claims.Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>Rooms by rooms, 7 m square and 3 high, doorways between them, on a floor two deep, roofed, each with its light and a device: every room sealed from outside.</summary>
    Structure Hall(int rooms, bool flies)
    {
        var s = new Structure(Cat) { Name = flies ? "Hall ship" : "Hall" };
        BlockType steel = Cat.Type("steel");
        int half = rooms * 4;
        Block wall = Building.Make(s, steel);
        for (int x = -half; x <= half; x++)
            for (int z = -half; z <= half; z++)
            {
                bool wx = (x + half) % 8 == 0, wz = (z + half) % 8 == 0, rim = Math.Abs(x) == half || Math.Abs(z) == half;
                foreach (int y in new[] { -2, -1, 3 }) s.Set(new Int3(x, y, z), wall);
                for (int y = 0; y < 3; y++)
                    if ((wx || wz) && (rim || y == 2 || !(wx ? (z + half) % 8 == 4 : (x + half) % 8 == 4))) s.Set(new Int3(x, y, z), wall);
            }
        string[] kit = { "container-t1", "generator-t1", "capacitor-t1", "command-chair" };
        int n = 0;
        for (int i = 0; i < rooms; i++)
            for (int j = 0; j < rooms; j++)
            {
                var corner = new Int3(i * 8 - half + 1, 0, j * 8 - half + 1);
                Building.Place(s, corner + new Int3(0, 1, 3), Building.Make(s, Cat.Type("light"), null, Orientations.Identity), GalHack.Claims.Claim.None);
                s.Set(corner + new Int3(1, 0, 1), Building.Make(s, Cat.Type(kit[n++ % kit.Length])));
            }
        s.Set(new Int3(half - 2, 0, half - 2), Building.Make(s, Cat.CoreType));
        s.SetCore(new Int3(half - 2, 0, half - 2), s.Get(new Int3(half - 2, 0, half - 2)), GalHack.Claims.Claim.Sleepers);
        if (flies)
        {
            s.Mode = CoreMode.Flight;
            for (int x = -half; x <= half; x += 4) s.Set(new Int3(x, 0, half + 1), Building.Make(s, Cat.Type("thruster-t1")));
        }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>One chunk full of small rooms, doorways and windows between them, one room after another in the heavy wall panels until as much is drawn as in the wide frigate's fullest chunk.</summary>
    Structure Panelled()
    {
        var s = new Structure(Cat) { Name = "Panelled", Mode = CoreMode.Base };
        Block wall = Building.Make(s, Cat.Type("iron-plated")), pane = Building.Make(s, Cat.Type("glass-plated"));
        const int Room = 5;
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
                for (int z = 0; z < 16; z++)
                {
                    int sides = (x % Room == 0 ? 1 : 0) + (y % Room == 0 ? 1 : 0) + (z % Room == 0 ? 1 : 0);
                    if (sides == 0) continue;
                    bool upright = sides == 1 && y % Room != 0, middle = (x % Room == 0 ? z : x) % Room == 2;
                    if (upright && middle && y % Room < 3) continue; // (a doorway)
                    s.Set(new Int3(x, y, z), upright && y % Room == 3 && (x + z) % 3 == 0 ? pane : wall);
                }
        s.SetCore(new Int3(1, 1, 1), Building.Make(s, Cat.CoreType), GalHack.Claims.Claim.Sleepers);
        const int Full = 60000;
        for (int room = 0; room < 27 && GalHack.Structures.Presentation.ChunkMesher.Blocks(s, default, colliders: false).Opaque.VertexCount < Full; room++)
        {
            var from = new Int3(room % 3 * Room, room / 9 * Room, room / 3 % 3 * Room);
            for (int x = 1; x < Room; x++)
                for (int y = 1; y < Room; y++)
                    for (int z = 1; z < Room; z++)
                        foreach (Dir d in Dirs.All)
                        {
                            Int3 at = from + new Int3(x, y, z), wallAt = at + d.Vec();
                            if (!s.Has(at) && s.Has(wallAt) && s.Get(wallAt).Type == wall.Type) s.SetLining(wallAt, d.Opposite(), new Lining(LiningKind.Heavy));
                        }
        }
        s.DirtyChunks.Clear();
        return s;
    }

    const string PackedName = "Packed";

    /// <summary>The cells devices stand in, in a packed base (<see cref="Packed"/>).</summary>
    static readonly HashSet<Int3> _devices = new();
    static bool Beside(Int3 p) => Dirs.All.Any(d => _devices.Contains(p + d.Vec()));

    /// <summary>
    /// One chunk, four steel decks of devices: rows side against side, a walk between, turned every way, the small power devices and life
    /// support in every style with every third some other kind; or (<paramref name="devices"/> false) steel in the same cells.
    /// </summary>
    internal static Structure Packed(Catalogue cat, bool devices)
    {
        var s = new Structure(cat) { Name = PackedName, Mode = CoreMode.Base };
        Block steel = Building.Make(s, cat.Type("steel"));
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
                for (int z = 0; z < 16; z++)
                    if (y % 4 == 0 || x is 0 or 15 && z is 0 or 15) s.Set(new Int3(x, y, z), steel);
        s.SetCore(new Int3(1, 1, 0), Building.Make(s, cat.CoreType), GalHack.Claims.Claim.Sleepers);
        static List<(BlockType Type, int Style)> Looks(IEnumerable<BlockType> of) => of.SelectMany(t => Enumerable.Range(0, t.StyleCount).Select(k => (t, k))).ToList();
        var sided = Looks(cat.Types.Skip(1).Where(t => t.Function is "generator" or "capacitor" or "life-support" && t.Cells <= 8));
        var others = Looks(cat.Types.Skip(1).Where(t => !t.IsArmor && !t.IsCore && t.Function is not ("generator" or "capacitor" or "life-support") && t.Cells <= 6));
        var mix = Enumerable.Range(0, Math.Max(sided.Count, others.Count)).SelectMany(i => new[] { sided[2 * i % sided.Count], sided[(2 * i + 1) % sided.Count], others[i % others.Count] }).ToList();
        _devices.Clear();
        int n = 0;
        for (int deck = 0; deck < 16; deck += 4)
            for (int z = 0, deep = 0; z < 16; z += deep + 1, deep = 0)
                for (int y = deck + 1; y < deck + 4; y++)
                    for (int x = 0; x < 16; x++)
                        for (int k = 0; k < 12; k++)
                        {
                            var (t, style) = mix[(n + k) % mix.Count];
                            int rot = Enumerable.Range(0, Orientations.Count).Where(r => Orientations.ToWorld(r, Dir.PosY) == Dir.PosY).ElementAt(n % 4);
                            Int3 at = new Int3(x, y, z) - Footprint.Box(t, rot).min;
                            var cells = Footprint.Cells(at, t, rot).ToList();
                            if (cells.Any(c => c.X > 15 || c.Y > deck + 3 || c.Z > Math.Min(15, z + 2) || s.Has(c))) continue;
                            Block b = Building.Make(s, t, rot: rot, style: style);
                            if (Building.Check(s, at, b) != PlaceError.None) continue;
                            s.Set(at, b);
                            _devices.UnionWith(cells);
                            deep = Math.Max(deep, cells.Max(c => c.Z) - z + 1);
                            n += k + 1;
                            break;
                        }
        while (Building.Refusals(s) is { Count: > 0 } refused) // (one a later neighbour stands in the way of)
            foreach (var (at, _) in refused)
            {
                _devices.ExceptWith(s.CellsOf(at, s.Get(at)));
                s.Clear(at);
            }
        if (!devices) foreach (Int3 c in _devices) { s.Clear(c); s.Set(c, steel); }
        s.DirtyChunks.Clear();
        return s;
    }

    Vessel Base(Structure s)
    {
        Vessel v = Vessel.SpawnBase(_game.Zone, s, _site.ToNumerics() + N.Vector3.UnitY * 0.5f, Rolled.NextSingle() * MathF.Tau);
        v.ClearGround();
        return v;
    }

    Vessel Ship(Structure s)
    {
        float low = (s.Bounds().min.Y - 0.5f) * s.Grid.CellSize, top = _site.Y;
        var (min, max) = s.Bounds();
        for (int x = min.X; x <= max.X; x += 2) for (int z = min.Z; z <= max.Z; z += 2) top = MathF.Max(top, _game.Zone.Grounds.Top(_site.X + x, _site.Z + z));
        return Vessel.Spawn(_game.Zone, s, new N.Vector3(_site.X, top - low + 0.1f, _site.Z), 0f, landed: true);
    }

    /// <summary>
    /// Each frame's cost to the main thread, ms: its CPU from one frame's last callback to the next's (the engine's own step and draw in
    /// it), or its callbacks' own time by the clock where that is longer (they waited for a worker).
    /// </summary>
    sealed partial class Meter : Node
    {
        ulong _at;
        double _worst, _others, _ours, _elseAt, _ownAt, _jitAt, _jitElseAt, _heldAt;
        (int Young, int Middle, int Full) _collections;
        long _opened, _frameAt;
        FrameProbe _probe;

        /// <summary>The frame by the game's systems, once there is a game: a frame over its limit names what ran in it.</summary>
        public SystemSplit Split;
        /// <summary>Every worst frame names what ran in it, not only one over the limit.</summary>
        public bool Names;

        // (After the split's end marker, which closes the frame it is asked for.)
        public Meter() { ProcessPriority = 2_000_001; }
        public override void _Ready() => _probe = new FrameProbe(this);
        public void Open()
        {
            Split?.MarkNew(); // (what was set down since)
            (_worst, _others, Spoilt, _opened) = (0, Elsewhere(out _ours), null, Stopwatch.GetTimestamp());
        }
        public double Close()
        {
            double took = Stopwatch.GetElapsedTime(_opened).TotalSeconds, others = (Elsewhere(out double ours) - _others) / took;
            if (others >= Others) Spoilt = $"other programs took {others:F1} cores ({(ours - _ours) / took:F1} the game's own)";
            return _worst;
        }

        /// <summary>
        /// Why what it timed says nothing of the edit, or null: other programs had the machine, all through or in a burst over its
        /// worst frame (they share the cores' own halves too, so even its CPU time is more), or that frame was over only by the runtime's
        /// compiling, on the main thread or on another it stood still for (two threads that come to the same new code together: one compiles
        /// it, the other waits), which it does once for each piece of code and not for the next edit. Tried again, a frame that is the edit's
        /// own is over again.
        /// </summary>
        public string Spoilt { get; private set; }

        /// <summary>The system that took the most of the worst frame, and its ms.</summary>
        public string Most => _most is { Length: > 0 } ? _most : "nothing named";
        string _most;

        /// <summary>What the worst frame was.</summary>
        public string Says { get; private set; } = "";

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool QueryProcessCycleTime(nint process, out ulong cycles);

        /// <summary>CPU time every other program has had so far, s.</summary>
        public static double OtherPrograms() => Elsewhere(out _);

        /// <summary>CPU time every other program has had so far, s (the kernel's time counts the idle), and all the game's threads.</summary>
        static double Elsewhere(out double own)
        {
            GetSystemTimes(out long idle, out long kernel, out long user);
            QueryProcessCycleTime(-1, out ulong cycles);
            own = cycles / FrameProbe.CyclesPerMs / 1000;
            return (kernel + user - idle) / 1e7 - own;
        }

        public override void _Process(double delta)
        {
            ulong now = FrameProbe.Cycles();
            double cpu = (now - _at) / FrameProbe.CyclesPerMs, ms = Math.Max(cpu, _probe.LastMs);
            double wall = Stopwatch.GetElapsedTime(_frameAt).TotalSeconds, others = Elsewhere(out double own), jit = System.Runtime.JitInfo.GetCompilationTime(currentThread: true).TotalMilliseconds,
                elsewhere = System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds - jit;
            double held = GC.GetTotalPauseDuration().TotalMilliseconds;
            var collections = (Young: GC.CollectionCount(0), Middle: GC.CollectionCount(1), Full: GC.CollectionCount(2));
            if (ms > _worst)
            {
                double game = (own - _ownAt) * 1000, theirs = (others - _elseAt) * 1000;
                double awaited = Math.Clamp(elsewhere - _jitElseAt, 0, Math.Max(0, _probe.LastMs - _probe.LastCpuMs)); // (off its core, while others compiled: no more than either)
                (_worst, Says, Spoilt) = (ms, $"{cpu:F1} ms of CPU, its callbacks {_probe.LastMs:F1} ms, {_probe.LastCpuMs:F1} of it CPU; all the game's threads {game:F1} ms, other programs {theirs:F0}; "
                    + $"the collector held everything for {held - _heldAt:F1} ms of it ({collections.Full - _collections.Full} full of {collections.Young - _collections.Young} collections), {jit - _jitAt:F1} ms compiling, {elsewhere - _jitElseAt:F1} on its other threads{((Names || ms >= Frame) && Split != null ? $"; most of it in {Split.LastFrame(4)}" : "")}", null);
                _most = ms >= Frame ? Split?.LastFrame(1) : null;
                if (ms >= Frame && theirs >= Others * wall * 1000) Spoilt = "other programs held it up";
                else if (ms >= Frame && ms - (jit - _jitAt) - awaited < Frame) Spoilt = $"the runtime compiled for {jit - _jitAt:F1} ms of it{(awaited > 0 ? $" and it stood still {awaited:F1} ms for another thread's compiling" : "")}";
            }
            (_frameAt, _elseAt, _ownAt, _jitAt, _jitElseAt, _heldAt, _collections) = (Stopwatch.GetTimestamp(), others, own, jit, elsewhere, held, collections);
            _at = FrameProbe.Cycles(); // (none of the asking here is the next frame's)
        }
    }
}
