using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GalHack.Deco;
using GalHack.Items;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using PlanetSurface.World;
using PoiGenerator.Gen;
using Slice.Game;
using Slice.Places;
using Slice.Surface;
using GalHack.Testing;
using Structure = GalHack.Structures.Structure;
using Building = GalHack.Structures.Building;
using Block = GalHack.Structures.Block;
using BlockType = GalHack.Structures.BlockType;
using Dir = GalHack.Structures.Dir;
using Dirs = GalHack.Structures.Dirs;
using Int3 = GalHack.Structures.Int3;
using PInt3 = PoiGenerator.Gen.Int3;
using PDir = PoiGenerator.Gen.Dir;
using PType = PoiGenerator.Gen.BlockType;
using NV2 = System.Numerics.Vector2;
using NV3 = System.Numerics.Vector3;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Backs go to a wall (owner, 24 Dec: "make sure the back end of the shower is facing a wall!!", "Having the back facing out is against our
/// design principles"; T7.40): which sides stand to one is in the data with each piece ("backs"), what a wall is in <see cref="Backs"/>.
/// First the check itself on a made-up room, then every place it can stand up without the game: the ready-made craft and bases, the start
/// bunker, craft and hulks rolled from the run's seed, a place of every family (the run's world's own where it has one) and the rooms the tests
/// stage. Each piece out is named with its cell, side and place. Furniture and the machines are held apart: furniture's back is to a wall, a
/// machine's never faces out into a room; one hidden against another machine or a shaped block of the hull, or outside any room, is counted. Showers have a
/// check of their own over every place looked at and are named in no other, so nothing known of another piece covers one (PLANNING, 27 Dec). A bed stands right with its head or either long side to a wall ("backsAny"). The decorations library's pieces
/// say which side is their front but not which have a plain back, so they are counted, by role, and hold nothing up.
///
/// Run: tools\test.ps1 -Project prototypes\slice -Scene res://tests/BacksTest.tscn [-Extra '--seed=N'] (--also=PATH: a blueprint more)
/// </summary>
public partial class BacksTest : Node
{
    /// <summary>What Planning or the owner let stay, by name: the place, the piece, a cell (the piece's low corner, or the open one past its back), its side in its own frame (null: any) and why.</summary>
    static readonly (string Place, string Type, Int3 At, Dir? Side, string Why)[] Let =
    {
        ("frigate-wide", "capacitor-t2", new(10, 2, 5), null, "the drive room's small capacitor, hard against the gyro's side (PLANNING, 24 Dec)"),
        ("frigate-wide", "container-t3", new(-27, 2, -13), null, "the workshop's big container (PLANNING, 24 Dec)"),
        ("frigate-wide", "container-t3", new(-27, 2, -9), null, "the workshop's big container (PLANNING, 24 Dec)"),
        ("frigate-wide", null, new(-20, 2, -9), null, "the bay's corner cell, cut off behind the valve set and the counter (PLANNING, 25 Dec)"),
    };

    /// <summary>The test files that name a piece with a back and stage no room this can stand up without the game, and what they do with it.</summary>
    static readonly Dictionary<string, string> NoRoom = new()
    {
        ["RespawnTest.Lockers.cs"] = "a locker built in play on an open deck", ["RespawnTest.Settings.cs"] = "a pod and a locker built in play on an open deck",
        ["SeatedTest.cs"] = "a desk and its seat, no floor", ["Staging.Locker.cs"] = "two lockers built in play against a wall", ["Staging.Sides.cs"] = "pods pictured from every side on an open deck",
        ["Staging.Displays.cs"] = "a blueprint from outside the game, its displays' and screens' backs looked at there",
        ["BoardingTest.cs"] = "a pod put in and taken away in play, in a cabin and on a ledge",
        ["BlueprintCargoTest.cs"] = "a locker and a fridge on a small craft's open deck, a plate to each one's back",
        ["GreySheetTest.Cryopod.cs"] = "a sheet of single pieces", ["GreySheetTest.Booth.cs"] = "a sheet of single pieces",
    };

    /// <summary>One kind of place: its pieces with a back looked at, the sides out, and those let stay.</summary>
    sealed class Tally
    {
        public int Places, Pieces, Machines, Kept, Behind, Shaped, Outside;
        public readonly List<(string Where, Backs.Out Out)> Furniture = new(), Devices = new();
        public readonly HashSet<string> Bad = new();
    }

    readonly HashSet<int> _met = new();
    readonly SortedDictionary<string, int[]> _deco = new(StringComparer.Ordinal); // role: looked at, no wall at the room's edge, out on the floor
    readonly SortedDictionary<string, int> _behind = new(StringComparer.Ordinal); // what stands behind the ones no wall holds
    int _decoMoved;
    int _showers, _looked; // the showers met, and the places looked at
    readonly List<string> _showersOut = new(); // each tiled side of one that stands to no wall
    Catalogue _cat;

    public override void _Ready()
    {
        Backstop.Limit(9);
        var clock = Stopwatch.StartNew();
        try { Run(); }
        catch (Exception e) { Check(false, $"the test threw: {e}"); }
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    void Run()
    {
        _cat = GameData.Shared.Catalogue;
        var unstated = _cat.Types.Skip(1).Where(t => t.Living != null && !t.BacksStated).Select(t => t.Id).ToList();
        Check(unstated.Count == 0, $"every piece of furniture says which of its sides stand to a wall (\"backs\", [] for none): {string.Join(", ", unstated)}");
        GD.Print($"  (machines that say nothing of a back, so none is looked for: {string.Join(", ", _cat.Types.Skip(1).Where(t => !t.IsArmor && !t.BacksStated && t.Living == null).Select(t => t.Id))})");
        var used = _cat.Types.Skip(1).Where(t => t.StandsToWall && t.UseFaces == 0).Select(t => t.Id).ToList();
        Check(used.Count == 0, $"every piece that stands to a wall says which sides it is used from (\"use\"): {string.Join(", ", used.DefaultIfEmpty("-"))}");
        Itself();

        Random rng = Rolls.Of(nameof(BacksTest));
        Hold("the ready-made craft and bases", ReadyMade());
        Hold("the start bunker", new[] { ("bunker", Blueprint.Load(PoiSiting.Blueprint(BuriedPlan.StepsUp, _ => true), _cat, out _)) });
        Hold("craft rolled from the seed", Craft(rng));
        Hold("hulks rolled from the seed", Hulks(rng));
        Hold("the rooms the tests stage", Staged());
        Unlisted();
        Generated(rng);
        Check(_showers > 0 && _showersOut.Count == 0, $"no shower's tiled side faces out: {_showers} showers in the {_looked} places looked at, {_showersOut.Count} sides out: {string.Join("; ", _showersOut.DefaultIfEmpty("none"))}");

        GD.Print("  decorations with their back to no wall, by role (looked at / no whole wall at the room's edge / out on the floor), where a wall arrangement sets that role's pieces along one:");
        foreach (var (role, n) in _deco.OrderByDescending(d => d.Value[1] + d.Value[2])) GD.Print($"    {role}: {n[0]} / {n[1]} / {n[2]}");
        GD.Print($"    in all {_deco.Values.Sum(n => n[0])} / {_deco.Values.Sum(n => n[1])} / {_deco.Values.Sum(n => n[2])}; {_decoMoved} more fallen or shoved out of place since, left out of the count");
        GD.Print($"    points behind them with no wall, by what is there in the generated places: {string.Join(", ", _behind.OrderByDescending(b => b.Value).Take(14).Select(b => $"{b.Key} {b.Value}"))}");
        for (int i = 0; i < Let.Length; i++)
            GD.Print($"  let stay by name: {Let[i].Place}, {Let[i].Type ?? "any piece"} at {Let[i].At}: {Let[i].Why}{(_met.Contains(i) ? "" : "; not met this run")}");
    }

    // ---- the check itself ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A made-up room, 5 by 5 inside: a shower in its corner with its solid flank out in the room is named, that side alone; turned the
    /// other way round it stands to both walls. Then what holds a back and what doesn't: a cabinet at glass, at a shut door, at a
    /// machine, out on the floor, and back to back with another.
    /// </summary>
    void Itself()
    {
        BlockType shower = _cat.Type("shower"), cabinet = _cat.Type("cabinet");
        Structure Room(string wall = "iron-plated")
        {
            var s = new Structure(_cat) { Name = "Made-up room", Mode = CoreMode.Base };
            for (int x = 0; x <= 6; x++)
                for (int z = 0; z <= 6; z++)
                    for (int y = 0; y <= 4; y++)
                        if (y is 0 or 4 || x is 0 or 6 || z is 0 or 6) s.Set(new Int3(x, y, z), Building.Make(s, _cat.Type(z == 6 && y is >= 1 and <= 3 ? wall : "iron-plated")));
            return s;
        }
        void Put(Structure s, BlockType t, Int3 low, Dir front)
        {
            var (a, b) = LivingTest.At(s, t, low, LivingTest.Facing(front));
            s.Set(a, b);
        }
        // In the corner of the +x and -z walls: fronted +z, its tiled flank (its +x) faces -x, out into the room; fronted -x, both its tiled sides stand to the walls.
        Structure wrong = Room(), right = Room();
        Put(wrong, shower, new Int3(4, 1, 1), Dir.PosZ);
        Put(right, shower, new Int3(4, 1, 1), Dir.NegX);
        var named = Backs.Of(wrong).ToList();
        var none = Backs.Of(right).ToList();
        Check(named.Count == 1 && named[0].Type == shower && named[0].At == new Int3(4, 1, 1) && named[0].Side == Dir.PosX && named[0].World == Dir.NegX && none.Count == 0,
            $"a shower with its solid side out in a made-up room is named, and turned right it passes: {Said(named)}; turned: {Said(none)}");

        int Out(string wall, Int3 low, Dir front, Action<Structure> also = null)
        {
            Structure s = Room(wall);
            also?.Invoke(s);
            Put(s, cabinet, low, front);
            return Backs.Of(s).Count(o => o.Type == cabinet);
        }
        int wallHeld = Out("iron-plated", new(3, 1, 5), Dir.NegZ), glass = Out("glass-plated", new(3, 1, 5), Dir.NegZ);
        int door = Out("iron-plated", new(3, 1, 5), Dir.NegZ, s => { s.Clear(new Int3(3, 1, 6)); s.Clear(new Int3(3, 2, 6)); s.Set(new Int3(3, 1, 6), Building.Make(s, _cat.Type("door-plain-1x2x1"))); });
        int machine = Out("iron-plated", new(3, 1, 3), Dir.NegZ, s => Put(s, _cat.Type("container-t1"), new Int3(3, 1, 4), Dir.NegZ)), floor = Out("iron-plated", new(3, 1, 3), Dir.NegZ);
        int like = Out("iron-plated", new(3, 1, 3), Dir.NegZ, s => Put(s, cabinet, new Int3(3, 1, 4), Dir.PosZ)), front = Out("iron-plated", new(3, 1, 4), Dir.NegZ, s => Put(s, cabinet, new Int3(3, 1, 5), Dir.NegZ));
        Check((wallHeld, glass, door, machine, floor, like, front) == (0, 1, 1, 1, 1, 0, 1),
            $"a wall holds a cabinet's back ({wallHeld} out) and so does another back to back ({like}); glass ({glass}), a shut door ({door}), a machine ({machine}), open floor ({floor}) and another's front ({front}) don't");

        // The placing rule itself: a piece out on the floor goes to a wall, a turned one is turned back, one in a doorway is moved off it, and where there is no wall it isn't set.
        var set = new List<string>();
        foreach (BlockType t in _cat.Types.Skip(1).Where(t => (t.StandsToWall && t.UseFaces != 0) && t.Size.X <= 3 && t.Size.Z <= 3 && t.Size.Y <= 3))
        {
            var floor5 = Enumerable.Range(1, 5).SelectMany(x => Enumerable.Range(1, 5).Select(z => new Int3(x, 1, z))).ToList();
            foreach (Int3 low in new[] { new Int3(2, 1, 2), new Int3(3, 1, 1) })
                foreach (Dir way in new[] { Dir.PosX, Dir.NegZ })
                {
                    Structure s = Room();
                    s.Clear(new Int3(3, 1, 0));
                    s.Clear(new Int3(3, 2, 0));
                    s.Set(new Int3(3, 1, 0), Building.Make(s, _cat.Type("door-plain-1x2x1")));
                    bool down = Backs.Put(s, t, low, way, 0, floor5) != null;
                    if (!down || Backs.Of(s).Any(o => o.Type == t) || s.Has(new Int3(3, 1, 1))) set.Add($"{t.Id} asked for at {low} looking {way}: {(down ? "stands wrong" : "not set")}");
                }
            var yard = new Structure(_cat) { Name = "Yard", Mode = CoreMode.Base };
            foreach (Int3 c in floor5) yard.Set(c + Dir.NegY.Vec(), Building.Make(yard, _cat.Type("iron-plated")));
            if (Backs.Put(yard, t, new Int3(2, 1, 2), Dir.NegZ, 0, floor5) != null) set.Add($"{t.Id} set where no wall is");
        }
        Check(set.Count == 0, $"the placing rule sets every piece with a back to a wall, clear of the door, and none where no wall is: {string.Join("; ", set.DefaultIfEmpty("-").Take(6))}");

        // Every bed there is: its head or either long side is enough, the whole length of it and to a wall; its foot, half a side, a pane or another bed isn't.
        var beds = _cat.Types.Skip(1).Where(t => t.BackAnyFaces != 0).ToList();
        var wrongly = new List<string>();
        foreach (BlockType bed in beds)
        {
            int w = bed.Size.X;
            void Lies(string how, bool stands, string wall, Int3 low, Dir faces, Action<Structure> also = null)
            {
                Structure s = Room(wall);
                also?.Invoke(s);
                Put(s, bed, low, faces);
                if (Backs.Of(s).Any(o => o.Type == bed && o.At == low) == stands) wrongly.Add($"{bed.Id} {how} {(stands ? "is named" : "passes")}");
            }
            Lies("with its head to a wall", true, "iron-plated", new(2, 1, 4), Dir.NegZ);
            Lies("with its +x side to a wall", true, "iron-plated", new(6 - w, 1, 3), Dir.NegZ);
            Lies("with its -x side to a wall", true, "iron-plated", new(1, 1, 3), Dir.NegZ);
            Lies("with its foot to a wall", false, "iron-plated", new(2, 1, 4), Dir.PosZ);
            Lies("free in the room", false, "iron-plated", new(2, 1, 2), Dir.NegZ);
            Lies("with half its side to a wall", false, "iron-plated", new(6 - w, 1, 3), Dir.NegZ, s => s.Clear(new Int3(6, 1, 3)));
            Lies("with its side to glass", false, "glass-plated", new(2, 1, 6 - w), Dir.NegX);
            Lies("beside another bed", false, "iron-plated", new(2, 1, 2), Dir.NegZ, s => Put(s, bed, new Int3(2 + w, 1, 2), Dir.NegZ));
        }
        Check(beds.Count > 0 && wrongly.Count == 0, $"a bed stands right with its head or either long side to a wall, all its length, and in no other way ({string.Join(", ", beds.Select(t => t.Id))}): {string.Join("; ", wrongly.DefaultIfEmpty("none wrong"))}");
    }

    static string Said(IEnumerable<Backs.Out> outs) => string.Join("; ", outs.Select(o => o.ToString()).DefaultIfEmpty("none"));

    // ---- structures ----------------------------------------------------------------------------------------------------

    /// <summary>Every back of a kind of place's structures: each one out printed, then the furniture's and the machines' held apart.</summary>
    void Hold(string kind, IEnumerable<(string Name, Structure S)> places)
    {
        GD.Print($"-- {kind} --");
        var tally = new Tally();
        foreach (var (name, s) in places)
        {
            tally.Places++;
            _looked++;
            RoomReport rooms = Rooms.Detect(s);
            foreach (var (_, b) in s.Devices())
                if (s.TypeOf(b).IsShower) _showers++;
                else if (s.TypeOf(b) is { StandsToWall: true } t) { if (t.Living != null) tally.Pieces++; else tally.Machines++; }
            foreach (Backs.Out o in Backs.Of(s))
            {
                if (o.Type.IsShower) // (never let stay by name)
                {
                    _showersOut.Add($"{name}: {o}");
                    GD.Print($"  OUT  {name}: {o}");
                    continue;
                }
                int let = Array.FindIndex(Let, l => l.Place == name && (l.Type == null || l.Type == o.Type.Id) && (l.At == o.At || o.Open.Contains(l.At)) && (l.Side == null || l.Side == o.Side));
                if (let >= 0) { _met.Add(let); tally.Kept++; continue; }
                if (o.Type.Living == null)
                {
                    string sees = Sees(s, rooms, o);
                    if (sees != "room")
                    {
                        if (sees == "machine") tally.Behind++; else if (sees == "shaped") tally.Shaped++; else { tally.Outside++; GD.Print($"  (outside)  {name}: {o}"); }
                        continue;
                    }
                }
                (o.Type.Living != null ? tally.Furniture : tally.Devices).Add((name, o));
                tally.Bad.Add(name);
                GD.Print($"  OUT  {name}: {o}");
            }
            Decos(s);
        }
        GD.Print($"  {kind}: {tally.Places} places, {tally.Pieces} pieces of furniture and {tally.Machines} machines with a back; out: {Met(tally.Furniture)} and {Met(tally.Devices)}, in {tally.Bad.Count} places; {tally.Kept} let stay; machines backed by no wall yet out in no room: {tally.Behind} hard against another machine, {tally.Shaped} against a shaped block, {tally.Outside} open to no room");
        Check(tally.Places > 0 && tally.Furniture.Count == 0, $"no furniture's back or solid side faces out in {kind}: {Share(Met(tally.Furniture), tally.Pieces)}: {Names(tally.Furniture)}");
        Check(tally.Places > 0 && tally.Devices.Count == 0, $"no machine's back faces out in {kind}: {Share(Met(tally.Devices), tally.Machines)}: {Names(tally.Devices)}");
    }

    /// <summary>What a machine's back that no wall holds is open to: a "room" (its bare air, a pane or a door), else the "outside", another "machine" or a "shaped" block.</summary>
    static string Sees(Structure s, RoomReport rooms, Backs.Out o)
    {
        var seen = o.Open.Select(c => !s.TryGetBlock(c, out _, out Block b) ? rooms.At(c) != null ? "room" : "outside"
            : s.TypeOf(b) is var t && (t.IsDoor || t.Transparent) ? "room" : t.IsArmor ? "shaped" : "machine").ToHashSet();
        return new[] { "room", "outside", "machine", "shaped" }.First(seen.Contains);
    }

    /// <summary>The pieces out, one with two sides out once.</summary>
    static int Met(List<(string Where, Backs.Out Out)> outs) => outs.Select(o => (o.Where, o.Out.At)).Distinct().Count();

    /// <summary>How many are out, and their share, rounded up (so one out never reads as none).</summary>
    static string Share(int outs, int of) => $"{outs} of {of} out, {(of == 0 ? 0 : (100 * outs + of - 1) / of)} in a hundred";

    static string Names(List<(string Where, Backs.Out Out)> outs) => outs.Count == 0 ? "none" : string.Join("; ", outs.GroupBy(o => o.Where).Select(g => $"{g.Key}: {string.Join(", ", g.Select(o => $"{o.Out.Type.Id} {o.Out.At} {o.Out.Side.Name()}"))}"));

    /// <summary>Every blueprint in the prototypes' data (the slice's are the game's own), and one named on the command line.</summary>
    IEnumerable<(string, Structure)> ReadyMade()
    {
        var paths = Directory.GetDirectories(GameData.PrototypesRoot).Select(d => Path.Combine(d, "data", "blueprints")).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.gbp"))
            .Concat(OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--also=")).Select(a => a[7..]));
        foreach (string path in paths.OrderBy(p => p, StringComparer.Ordinal))
        {
            Structure s = Blueprint.Load(File.ReadAllText(path), _cat, out List<string> errors);
            if (errors.Count > 0) GD.Print($"  {path}: {errors.Count} lines not read: {string.Join("; ", errors.Take(3))}");
            if (s != null) yield return (Path.GetFileNameWithoutExtension(path), s);
        }
    }

    /// <summary>A trader's or a scout's craft in every body plan it comes in.</summary>
    IEnumerable<(string, Structure)> Craft(Random rng)
    {
        foreach (CraftRole role in Enum.GetValues<CraftRole>())
            foreach (CraftForm form in Enum.GetValues<CraftForm>())
            {
                int seed = rng.Next();
                if (SmallCraft.Roll(_cat, role, CraftStyle.Freeholder, seed, 9.81f, out string why, form: form) is { } s) yield return ($"{role} {form} {seed}", s);
                else GD.Print($"  no {role} {form} of seed {seed}: {why}");
            }
    }

    /// <summary>Two capital hulls, dressed as a world's are, their decorations with them.</summary>
    IEnumerable<(string, Structure)> Hulks(Random rng)
    {
        PoiLibrary lib = WorldChoice.Library;
        var sites = lib.Sites.Values.Where(s => s.Parts.Count > 0 && s.Parts[0].Arg("what") == "capital").ToList();
        for (int n = 0; n < 2; n++)
        {
            var site = sites[rng.Next(sites.Count)];
            ulong seed = (ulong)rng.NextInt64();
            CapitalHull.HullPlan plan = CapitalHull.Plan(lib.Kits[site.Style], WorldProfile.Parse(site.Parts[0].Arg("tech", "mid")), CapitalHull.SpecOf(site.Parts[0]), seed);
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                HullVessel.Result r = HullVessel.Build(plan, plan.Pieces[i], _cat, PoiState.Abandoned, seed + (ulong)i * 7919UL, Decor.Shared.Poi);
                foreach (HullVessel.Dressing d in r.Decor)
                    if (Judged(d.Look.Piece) is { } piece && Shoved(d.Look.Fall, null, d.Yaw) is false)
                        Count(piece, piece.Roles[0], new NV2(d.At.X, d.At.Z), d.Yaw, piece.Depth, d.At.Y, (p, to) => (Holds(r.Structure, p, to), false));
                yield return ($"{plan.Role} hull {seed} piece {i + 1}", r.Structure);
            }
        }
    }

    /// <summary>The rooms the tests stand up with furniture, a pod or a booth in them, as they stand them.</summary>
    IEnumerable<(string, Structure)> Staged()
    {
        foreach (Structure s in LivingTest.RoomsOf(_cat)) yield return ($"LivingTest {s.Name}", s);
        foreach (Structure s in GreySheetTest.RoomsOf(_cat)) yield return ($"GreySheetTest {s.Name}", s);
        yield return ("ShowerTest Wash house", ShowerTest.HouseOf(_cat));
        yield return ("FridgeTest Larder", FridgeTest.LarderOf(_cat, "Heated", true));
        yield return ("FridgeTest Galley", FridgeTest.GalleyOf(_cat, CoreMode.Base));
        yield return ("ReplicatorTest Galley", ReplicatorTest.GalleyOf(_cat, CoreMode.Base));
        yield return ("ContainersTest deck", ContainersTest.PlanOf(_cat, "Five stores", false, true));
        yield return ("ColdStoreTest base", ColdStoreTest.PlanOf(_cat, false, out _, out _, out _));
        yield return ("ColdStoreTest tender", ColdStoreTest.SmallOf(_cat));
        yield return ("HoldingTest deck", HoldingTest.RoomOf(_cat));
        foreach (Structure s in DisplayTest.RoomsOf(_cat)) yield return ($"DisplayTest {s.Name}", s);
        yield return ("BoothTest base", BoothTest.BaseOf(_cat));
        yield return ("RespawnTest pod's cabin", RespawnTest.PodRoom(_cat, "Tilted pod", false, false, new(0, 1, 3), new(3, 1, 1)));
        yield return ("BlastTest hut", BlastTest.HutOf(_cat, "Under a roof", true, false));
        yield return ("VesselToolsTest comms base", VesselToolsTest.CommsBaseOf(_cat, null, true));
    }

    /// <summary>A test that sets a piece with a back and is neither stood up above nor named in <see cref="NoRoom"/> is a staged room nobody looks at.</summary>
    void Unlisted()
    {
        string ids = string.Join("|", _cat.Types.Skip(1).Where(t => t.StandsToWall && (t.Living != null || t.IsCryopod || t.IsHealingBooth)).Select(t => Regex.Escape(t.Id)));
        var sets = new Regex($"\\b(?:Type|P|Put|Make)\\((?:s, )?\"(?:{ids})\"");
        string[] stood = { "BacksTest", "LivingTest", "GreySheetTest", "ShowerTest", "FridgeTest", "ReplicatorTest", "ContainersTest", "ColdStoreTest", "HoldingTest", "DisplayTest", "DisplayTest.Edits", "DisplayTest.Diagram", "BoothTest", "RespawnTest", "BlastTest", "VesselToolsTest" };
        var unknown = Directory.GetFiles(ProjectSettings.GlobalizePath("res://tests"), "*.cs").Where(f => sets.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName)
            .Where(f => !NoRoom.ContainsKey(f) && !stood.Contains(Path.GetFileNameWithoutExtension(f))).ToList();
        Check(unknown.Count == 0, $"every test that stages a piece with a back is looked at here, or named with why not: {string.Join(", ", unknown)}");
    }

    // ---- generated places ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A place of every family the generator lays out, the run's world's own where it has one, else one laid out fresh, its rooms dressed as
    /// the game dresses them. Its consoles, lockers and beds are the generator's own blocks, left where the library dresses no room;
    /// a console or a locker backs onto a wall (<see cref="PieceFacing"/>) and a bed stands by the one rule for beds, the bed's own in the data. Its decorations are counted.
    /// </summary>
    void Generated(Random rng)
    {
        GD.Print("-- generated places --");
        PoiLibrary lib = WorldChoice.Library;
        WorldChoice choice = WorldChoice.Tested;
        StartPlace start = choice.Place();
        PlanetWorld world = PlanetWorld.Build(start.Body.Spec, SurfaceZone.PoiCatalog, start.Context());
        GD.Print($"  world {choice}: {world.Pois.Count} places");
        int looked = 0, own = 0, places = 0, fell = 0, along = 0;
        var outs = new List<string>();
        Dir[] back1 = { Dir.PosZ }, bedSides = Backs.Sides(_cat.Type("bed").BackAnyFaces).ToArray();
        foreach (FamilyDef f in lib.Laid.OrderBy(f => f.Id, StringComparer.Ordinal))
        {
            ulong layoutSeed = (ulong)rng.NextInt64(), spawnSeed = (ulong)rng.NextInt64();
            var state = (PoiState)rng.Next(4);
            Backstop.Stage($"{f.Id} dressed");
            PoiSite site = world.Pois.FirstOrDefault(p => p.Family.Id == f.Id && p.Generated && p.Laid && p.Build() != null);
            if (site != null) own++;
            else if (PoiFactory.TryLayout(lib, f, 0, f.Rarity, layoutSeed, null, out string why) is { } layout) site = new PoiSite { Instance = PoiFactory.Spawn(lib, layout, state, spawnSeed), Family = f, Name = f.Id };
            else { GD.Print($"  {f.Id} (layout {layoutSeed}): no layout ({why})"); continue; }
            places++;
            _looked++;
            var memory = new PlaceMemory(site);
            memory.Rooms = Decor.Shared.Plan(memory);
            PoiInstance inst = memory.Inst;
            PoiInstance whole = null; // the same place before its years, where one of its walls may have gone since
            foreach (var (p, b) in inst.Blocks.Blocks().Where(x => x.Block.Type is PType.Terminal or PType.Locker or PType.Bed && x.Block.Facing.IsHorizontal()).ToList())
            {
                PDir back = b.Type == PType.Bed ? b.Facing : b.Facing.Opposite();
                PInt3 past = p + back.Vec();
                // (whoever sleeps in a ward's bed is its head half; two rows of them lie heads together)
                bool slept = b.Type == PType.Bed && PoiGenerator.Gen.Seats.Slept(inst.Blocks, p);
                if (slept) past += back.Vec();
                if (slept && inst.Blocks.Get(past) is { Type: PType.Remains } mate && mate.Facing == back.Opposite()) { looked++; continue; }
                if (b.Type == PType.Bed && inst.Blocks.Get(past).Type == PType.Bed) continue; // (its foot half: the head's is judged)
                looked++;
                // The sides that would do, in the piece's own frame (its back or head +z), each with the cells past the whole of it.
                bool bed = b.Type == PType.Bed;
                var cells = new List<PInt3> { p };
                if (bed && inst.Blocks.Get(p - back.Vec()).Type == PType.Bed) cells.Add(p - back.Vec());
                if (slept) cells.Add(p + back.Vec());
                bool Side(PoiInstance at, Dir d) => d == Dir.PosZ ? Holds(at, past) : cells.All(c => Holds(at, c + back.RotateCw(d == Dir.PosX ? 1 : 3).Vec()));
                bool Stands(PoiInstance at) => (bed ? bedSides : back1).Any(d => Side(at, d));
                if (bed && !Holds(inst, past) && Stands(inst)) along++;
                if (Stands(inst) || !bed && inst.Blocks.Get(past) is var o && o.Type == b.Type && o.Facing == b.Facing.Opposite()) continue;
                if (inst.State != PoiState.Active && Stands(whole ??= PoiFactory.Spawn(lib, inst.Layout, PoiState.Active, spawnSeed))) { fell++; continue; }
                outs.Add($"{inst.Layout.Name} ({f.Id}, {inst.State}): {b.Type} at {p}, {(bed ? "no long side to a wall, its head" : "its back")} to {back}: {Called(inst, past)} behind");
                GD.Print($"  OUT  {outs[^1]}");
            }
            foreach (PlaceRoom room in memory.Rooms.Values)
            {
                var gone = memory.DecoTaken.GetValueOrDefault(room.Module);
                var all = room.Plan.Placements;
                for (int i = 0; i < all.Count; i++)
                {
                    DecoPlacement pl = all[i];
                    if (gone?.Contains(i) == true || pl.Support >= 0 || Judged(pl.Piece) is not { } piece) continue;
                    if (Shoved(pl.Fall, pl.Note, pl.Yaw)) { _decoMoved++; continue; }
                    Count(piece, pl.Role ?? piece.Roles[0], new NV2(pl.X, pl.Z), pl.Yaw, piece.Depth, room.Floor + pl.Y, (p, to) =>
                    {
                        var c = new PInt3(room.Corner.X + (int)MathF.Floor(p.X), room.Corner.Y + (int)MathF.Floor(p.Y), room.Corner.Z + (int)MathF.Floor(p.Z));
                        bool like = all.Where((q, k) => k != i && q.Support < 0 && gone?.Contains(k) != true && q.Role == pl.Role).Any(q =>
                            MathF.Cos((q.Yaw - pl.Yaw) * MathF.PI / 180f) < -0.95f && DecoLayout.Footprint(Decor.Shared.Forge, q).Contains(new NV2(p.X, p.Z)));
                        bool held = like || Holds(inst, c), past = p.X < 0 || p.Z < 0 || p.X > room.Room.Width || p.Z > room.Room.Depth;
                        if (!held) { string what = $"{Called(inst, c)}{(past ? " past the edge" : " on the floor")}"; _behind[what] = _behind.GetValueOrDefault(what) + 1; }
                        return (held, past);
                    });
                }
            }
        }
        GD.Print($"  generated places: {places} ({own} of the run's world, a family each), {looked} of the generator's own consoles, lockers and beds looked at, {outs.Count} out; {along} beds stand by a long side and not the head; {fell} more whose wall fell with the years");
        Check(places > 0 && looked > 0 && outs.Count == 0, $"no console's or locker's back faces out, and no bed stands free, among the generator's own blocks: {Share(outs.Count, looked)}: {(outs.Count == 0 ? "none" : string.Join("; ", outs))}");
    }

    static string Called(PoiInstance inst, PInt3 c) => inst.Blocks.Get(c) is var b && !b.IsAir && BlockInfo.IsTransparent(b.Material) ? $"glass {b.Type}" : $"{b.Type}";

    /// <summary>What the generator backs a piece onto (<see cref="PieceFacing.Wall"/>), less what isn't a wall to the eye: a pane, a lattice, a door, a post and glass somebody can be behind. (Rooms cut in ice are walled in glass with the ground behind it.)</summary>
    static bool Holds(PoiInstance inst, PInt3 c) => PieceFacing.Wall(inst.Blocks, inst.Layout.Occupied, c, inst.Layout.Extras.InSpace)
        && inst.Blocks.Get(c) is var b && b.Type is not (PType.Pane or PType.Lattice or PType.SealedDoor or PType.Pillar or PType.Rib) && (b.IsAir || !BlockInfo.IsTransparent(b.Material) || Buried(inst, c));

    /// <summary>Whether glass ends in something solid, going on from the open side of it: at most eight metres of it.</summary>
    static bool Buried(PoiInstance inst, PInt3 glass)
    {
        bool Clear(PInt3 c) => BlockInfo.IsTransparent(inst.Blocks.Get(c).Material) && !inst.Blocks.Get(c).IsAir;
        bool Solid(PInt3 c) => inst.Blocks.Get(c) is var b && (b.IsAir ? c.Y <= PoiGenerator.Gen.Assembler.GroundY && !inst.Layout.Occupied[c] && !inst.Layout.Extras.InSpace : BlockInfo.IsFullCube(b.Type));
        return PoiGenerator.Gen.Dirs.Horizontal.Any(d => !Solid(glass - d.Vec()) && Enumerable.Range(1, 8).Select(k => glass + d.Vec() * k).SkipWhile(Clear).Take(1).Any(Solid));
    }

    // ---- decorations ---------------------------------------------------------------------------------------------------

    /// <summary>The piece, if it is one an arrangement sets along a wall (the library's own word for a piece that backs onto one), else null.</summary>
    static DecoPiece Judged(string id) => Decor.Shared.Catalogue.Piece(id) is { } p && (IsShower(p) || Decor.Shared.Poi.Arrangements.BacksOnWall(p)) ? p : null;

    static bool IsShower(DecoPiece p) => p.Id.Contains("shower", StringComparison.OrdinalIgnoreCase); // (none in the library yet)

    /// <summary>The years moved it: it lies fallen, a moment left it elsewhere, or it stands askew.</summary>
    static bool Shoved(DecoFall fall, string note, float yaw) => fall != DecoFall.None || note != null && !note.StartsWith("still running") || MathF.Abs(yaw / 90f - MathF.Round(yaw / 90f)) > 0.1f;

    static bool Holds(Structure s, NV3 p, NV2 to) => Backs.Wall(s, Int3.Round(p), Dirs.Closest(new NV3(to.X, 0, to.Y)));

    /// <summary>The pieces set on a structure, as its blueprint has them.</summary>
    void Decos(Structure s)
    {
        foreach (DecoRecord r in s.Decos)
        {
            if (r.On != Dir.PosY || Judged(r.Piece) is not { } piece) continue;
            var (x, _, z) = piece.Cells;
            var (fx, fz) = r.Turns % 2 == 0 ? (x, z) : (z, x);
            Count(piece, piece.Roles[0], new NV2(r.At.X + (fx - 1) / 2f, r.At.Z + (fz - 1) / 2f), r.Turns * 90f, z, r.At.Y - 0.5f, (p, to) => (Holds(s, p, to), false));
        }
    }

    /// <summary>
    /// Counts a piece by its role: whether a wall stands within 0.3 m of its back, at its middle and near both ends, low and at its top.
    /// <paramref name="ask"/> is told a point behind it and the way from there to the piece, and says whether a wall is there and whether that is past the room's edge.
    /// </summary>
    void Count(DecoPiece piece, string role, NV2 at, float yaw, float depth, float foot, Func<NV3, NV2, (bool Wall, bool Edge)> ask)
    {
        if (!_deco.TryGetValue(role, out int[] n)) _deco[role] = n = new int[3];
        n[0]++;
        NV2 back = DecoGeo.Yaw(new NV2(0, 1), yaw), side = new(-back.Y, back.X);
        bool held = true, edge = false;
        foreach (float a in new[] { -0.4f, 0f, 0.4f })
            foreach (float h in new[] { 0.2f, MathF.Max(0.2f, piece.Height - 0.1f) })
            {
                NV2 p = at + back * (depth / 2f + 0.3f) + side * (a * piece.Width);
                var (wall, past) = ask(new NV3(p.X, foot + h, p.Y), -back);
                (held, edge) = (held && wall, edge || past);
            }
        if (!held) n[edge ? 1 : 2]++;
        if (!IsShower(piece)) return;
        _showers++;
        if (!held) _showersOut.Add($"{piece.Id} set as a decoration at {at.X:F1}, {at.Y:F1}, no wall behind it");
    }
}
