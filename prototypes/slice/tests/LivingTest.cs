using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// The living fittings (T7.40, first styles; the owner's greyed sheet). On a fresh random world: every piece loads with its looks,
/// each form inside its box, standing on what it attaches to, no text, within the part budget; bunks stack two high under a 3 m
/// ceiling and three under a 4 m one with 1.0 m clear above each lower mattress, and three high is refused under 3 m; every table,
/// desk and counter size stands on its own legs or plinth; counters and desks meet flush end to end and turn a corner flush at their
/// L unit; a bench run of four has arms only at its ends and a wall screen bank of three a frame only at its ends; taking out a
/// middle piece re-forms both runs; every style keeps the piece's cells; a living fitting is priced and given back as one deco block.
/// Then a furnished cabin on a base, quarters, washroom, galley and mess, each read for its purpose from its fittings, walked through.
/// With --shots=DIR, each room lit and framed from inside, and every piece in a line-up beside the survivor.
///
/// Run: tools\test.ps1 -Project prototypes/slice -Scene res://tests/LivingTest.tscn
/// </summary>
public partial class LivingTest : Node
{
    Game.Game _game;
    Driver _drive;
    Catalogue _cat;
    string _shots;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        _shots = OS.GetCmdlineUserArgs().Where(a => a.StartsWith("--shots=")).Select(a => a["--shots=".Length..]).FirstOrDefault();
        if (_shots != null) System.IO.Directory.CreateDirectory(_shots);
        GalHack.Testing.Backstop.Limit(8);
        _run = Scenario().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Check(false, $"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        GD.Print($"-- {_game.World} --");
        _cat = _game.Zone.Data.Catalogue;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;

        Pieces();
        Bunks();
        Stands();
        Joined();
        Runs();
        Priced();
        foreach (int x in Cabin(play)) yield return x;
    }

    // ---- helpers ---------------------------------------------------------------------------------------

    IEnumerable<BlockType> Living => _cat.Types.Skip(1).Where(t => t.Living != null);

    /// <summary>The turn that sets a piece's front facing <paramref name="front"/>, upright.</summary>
    static int Facing(Dir front) => Enumerable.Range(0, Orientations.Count)
        .First(o => Orientations.ToWorld(o, Dir.NegZ) == front && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY);

    /// <summary>A block made with its footprint's low corner at <paramref name="low"/>: its anchor, and the block.</summary>
    (Int3 Anchor, Block Block) At(Structure s, string id, Int3 low, Dir front = Dir.NegZ)
    {
        BlockType t = _cat.Type(id);
        int rot = Facing(front);
        var (min, _) = Footprint.Box(t, rot);
        return (low - min, Building.Make(s, t, rot: rot));
    }

    /// <summary>Places a piece by the building rules (its footprint's low corner at <paramref name="low"/>) and says why not.</summary>
    PlaceError Put(Structure s, string id, Int3 low, Dir front = Dir.NegZ)
    {
        var (a, b) = At(s, id, low, front);
        return Building.Place(s, a, b, GalHack.Claims.Claim.None);
    }

    /// <summary>A slab of iron with a core: what pieces stand on, <paramref name="w"/> by <paramref name="d"/> at y 0, from (0, 0, 0).</summary>
    Structure Slab(int w, int d, int roof = 0)
    {
        var s = new Structure(_cat) { Name = "Living", Mode = CoreMode.Base };
        Block Iron() => Building.Make(s, _cat.Type("iron-plated"));
        s.Set(new Int3(-1, 0, -1), Building.Make(s, _cat.CoreType));
        for (int x = 0; x < w; x++)
            for (int z = 0; z < d; z++)
            {
                s.Set(new Int3(x, 0, z), Iron());
                if (roof > 0) s.Set(new Int3(x, roof, z), Iron());
            }
        return s;
    }

    /// <summary>A placed block's parts as boxes in the structure's metres (cell centres on whole numbers).</summary>
    static List<(N.Vector3 Min, N.Vector3 Max)> Boxes(Structure s, Int3 anchor)
    {
        if (!s.TryGetBlock(anchor, out Int3 a, out Block b)) return new();
        return s.LookOf(b).Parts.Select(p =>
        {
            N.Vector3 u = s.PointOf(a, b, p.Min), v = s.PointOf(a, b, p.Max);
            return (N.Vector3.Min(u, v), N.Vector3.Max(u, v));
        }).ToList();
    }

    int Form(Structure s, Int3 anchor) => s.TryGetBlock(anchor, out _, out Block b) ? b.Shape % s.TypeOf(b).FormCount : -1;

    // ---- the pieces ------------------------------------------------------------------------------------

    /// <summary>Every piece, in every style and form: inside its box, its parts standing on what it attaches to, no text, a budget of parts.</summary>
    void Pieces()
    {
        GD.Print("-- the pieces --");
        string[] wanted = { "bed", "double-bed", "table", "desk", "counter", "sink", "hob", "toilet", "basin", "shower", "bath", "locker", "cabinet",
            "chest", "shelf", "seat", "bench", "console", "screen", "medical-bed", "medical-stand", "curtain", "rug", "planter", "bin" };
        var functions = Living.Select(t => t.Function).ToHashSet();
        Check(wanted.All(functions.Contains), $"the living set is in the catalogue: missing {string.Join(", ", wanted.Where(f => !functions.Contains(f)))}");
        var sizes = new Dictionary<string, string[]>
        {
            ["table"] = new[] { "1x1x1", "2x1x1", "2x1x2", "3x1x1", "3x1x2", "3x1x3" }, ["desk"] = new[] { "1x1x1", "2x1x1" },
            ["counter"] = new[] { "1x1x1", "2x1x1", "2x1x2", "2x1x3" },
        };
        foreach (var (f, list) in sizes)
            Check(list.All(z => _cat.TryGetType($"{f}-{z}", out BlockType t) && t.Group == f), $"{f}: sizes {string.Join(", ", list)}, picked like a door's");

        int looks = 0;
        var outside = new List<string>();
        var floating = new List<string>();
        var texts = new List<string>();
        var heavy = new List<string>();
        foreach (BlockType t in Living)
            foreach (BlockType style in t.Styles ?? new[] { t })
                foreach (var (look, form) in (style.Forms ?? new[] { style }).Select((l, i) => (l, i)))
                {
                    looks++;
                    string name = $"{t.Id}/{style.StyleId}#{form}";
                    if (look.Parts.Concat(look.Detail).Any(p => p.Polygons.SelectMany(q => q.Points).Any(v => MathF.Abs(v.X) > 0.5001f || MathF.Abs(v.Y) > 0.5001f || MathF.Abs(v.Z) > 0.5001f)))
                        outside.Add(name);
                    if (look.Parts.Concat(look.Detail).Any(p => p.Finish?.Symbol is not (null or DeviceSymbol.None) || p.Finish?.Pattern == DetailPattern.Symbol)) texts.Add(name);
                    if (look.Parts.Count + look.Detail.Count > 64) heavy.Add($"{name} {look.Parts.Count + look.Detail.Count}");
                    if (!Grounded(t, look)) floating.Add(name);
                }
        Check(outside.Count == 0, $"every look of every piece ({looks}) lies inside its box: {string.Join(", ", outside.Take(6))}");
        Check(floating.Count == 0, $"every part stands on what the piece attaches to, through the parts it touches (nothing floats): {string.Join(", ", floating.Take(8))}");
        Check(texts.Count == 0, $"no piece carries a symbol or text: {string.Join(", ", texts)}");
        Check(heavy.Count == 0, $"every look keeps within the 64 drawn pieces: {string.Join(", ", heavy)}");
        Check(Living.All(t => t.Living.Roles.Length > 0 && t.Living.Use.Length > 0 && t.Power == 0 && t.Storage == 0), "each names its room roles and use faces, and is flavour only: no power, no storage");
    }

    /// <summary>Every part of a look reaches an attach face of its box through parts it touches (2 mm).</summary>
    static bool Grounded(BlockType t, BlockType look)
    {
        var parts = look.Parts;
        if (parts.Count == 0) return false;
        var on = new bool[parts.Count];
        var todo = new Queue<int>();
        for (int i = 0; i < parts.Count; i++)
            foreach (Dir d in Dirs.All)
            {
                if (!BlockType.Has(t.AttachFaces, d)) continue;
                N.Vector3 n = d.Normal();
                float reach = MathF.Max(N.Vector3.Dot(parts[i].Max, n), N.Vector3.Dot(parts[i].Min, n));
                if (reach > 0.5f - 0.004f) { on[i] = true; todo.Enqueue(i); break; }
            }
        const float e = 0.004f;
        while (todo.Count > 0)
        {
            Part a = parts[todo.Dequeue()];
            for (int j = 0; j < parts.Count; j++)
            {
                if (on[j]) continue;
                Part b = parts[j];
                if (a.Min.X - e <= b.Max.X && b.Min.X - e <= a.Max.X && a.Min.Y - e <= b.Max.Y && b.Min.Y - e <= a.Max.Y && a.Min.Z - e <= b.Max.Z && b.Min.Z - e <= a.Max.Z)
                {
                    on[j] = true;
                    todo.Enqueue(j);
                }
            }
        }
        return on.All(x => x);
    }

    /// <summary>Bunks: two high under a 3 m ceiling, three under a 4 m one, 1.0 m clear above each lower mattress; three refused under 3 m.</summary>
    void Bunks()
    {
        GD.Print("-- bunks --");
        foreach (int high in new[] { 3, 4 })
        {
            Structure s = Slab(3, 3, roof: high + 1);
            int placed = 0;
            PlaceError last = PlaceError.None;
            for (int level = 0; level < 4; level++)
            {
                last = Put(s, "bed", new Int3(1, 1 + level, 0));
                if (last != PlaceError.None) break;
                placed++;
            }
            int expect = high == 3 ? 2 : 3;
            Check(placed == expect && last is PlaceError.NoHeadroom or PlaceError.StackFull,
                $"under a {high} m ceiling the bunk goes {placed} high (wanted {expect}), the next refused ({last})");
            var forms = Enumerable.Range(0, placed).Select(l => Form(s, new Int3(1, 1 + l, 0))).ToArray();
            Check(forms.SequenceEqual(placed == 2 ? new[] { 1, 3 } : new[] { 1, 2, 4 }), $"each level is drawn as its place in the stack (forms {string.Join(" ", forms)})");
            // Mattresses: the long, wide parts; each level's top, and the lowest of the next level's over it.
            var levels = Enumerable.Range(0, placed).Select(l => Boxes(s, new Int3(1, 1 + l, 0))
                .Where(b => b.Max.Z - b.Min.Z > 1.7f && b.Max.X - b.Min.X > 0.8f).ToList()).ToArray();
            float floor = 0.5f;
            var tops = levels.Select(l => l.Max(b => b.Max.Y) - floor).ToArray();
            var clear = Enumerable.Range(0, placed - 1).Select(l => levels[l + 1].Min(b => b.Min.Y) - floor - tops[l]).ToArray();
            Check(tops.Zip(new[] { 0.45f, 1.6f, 2.75f }).All(p => MathF.Abs(p.First - p.Second) < 0.01f) && clear.All(c => c >= 0.999f),
                $"mattress tops {string.Join(", ", tops.Select(v => v.ToString("0.00")))} m, clear above each lower one {string.Join(", ", clear.Select(v => v.ToString("0.00")))} m");
        }
        Structure alone = Slab(3, 3, roof: 4);
        Check(Put(alone, "bed", new Int3(1, 1, 0)) == PlaceError.None && Form(alone, new Int3(1, 1, 0)) == 0, "a bed alone is a bed");
    }

    /// <summary>Every table, desk and counter size stands on its own legs or plinth, its top at working height.</summary>
    void Stands()
    {
        GD.Print("-- tables, desks and counters --");
        foreach (BlockType t in Living.Where(t => t.Function is "table" or "desk" or "counter"))
        {
            Structure s = Slab(5, 5);
            var (a, _) = At(s, t.Id, new Int3(1, 1, 1));
            PlaceError e = Put(s, t.Id, new Int3(1, 1, 1));
            var boxes = Boxes(s, a);
            float floor = 0.5f, top = boxes.Max(b => b.Max.Y) - floor;
            int feet = boxes.Count(b => b.Min.Y - floor < 0.002f);
            float want = t.Function == "counter" ? 0.9f : 0.75f;
            Check(e == PlaceError.None && feet >= 1 && MathF.Abs(top - want) < 0.01f && Grounded(t, s.LookOf(s.Get(a))),
                $"{t.Id} stands on its own ({feet} on the floor, top {top:0.00} m; {e})");
        }
    }

    /// <summary>Counters and desks meet flush end to end and turn a corner flush at their L unit.</summary>
    void Joined()
    {
        GD.Print("-- counters and desks: runs and corners --");
        foreach (string id in new[] { "counter-1x1x1", "desk-1x1x1" })
        {
            Structure s = Slab(6, 6);
            // A run along a back wall (fronts -z), its corner unit at the low-x end, and a run turned along the side wall (fronts +x).
            for (int x = 1; x <= 3; x++) Put(s, id, new Int3(x, 1, 4));
            Put(s, id, new Int3(0, 1, 4));
            for (int z = 2; z <= 3; z++) Put(s, id, new Int3(0, 1, z), Dir.PosX);
            Int3 corner = new(0, 1, 4);
            int form = Form(s, corner);
            Check(form is 4 or 5, $"{id}: the unit where the runs meet is the corner unit (form {form})");
            float height = id.StartsWith("counter") ? 0.9f : 0.75f;
            bool Flush(Int3 a, Int3 b)
            {
                // The tops of both meet on the face between them, along the same stretch of it.
                N.Vector3 d = (b - a).ToVector3();
                float plane = N.Vector3.Dot((a + b).ToVector3() * 0.5f, d);
                bool Meets(Int3 c) => Boxes(s, c).Any(x => MathF.Abs(x.Max.Y - 0.5f - height) < 0.01f
                    && (MathF.Abs(N.Vector3.Dot(x.Max, d) - plane) < 0.003f || MathF.Abs(N.Vector3.Dot(x.Min, d) - plane) < 0.003f));
                return Meets(a) && Meets(b);
            }
            Check(Flush(new Int3(1, 1, 4), new Int3(2, 1, 4)) && Flush(new Int3(2, 1, 4), new Int3(3, 1, 4)), $"{id}: end to end, their tops meet flush");
            Check(Flush(corner, new Int3(1, 1, 4)) && Flush(corner, new Int3(0, 1, 3)), $"{id}: the corner unit's top meets both runs flush");
        }
    }

    /// <summary>A bench run of four has arms only at its ends, a wall screen bank of three a frame only at its ends; a middle taken out re-forms both runs.</summary>
    void Runs()
    {
        GD.Print("-- runs --");
        Structure s = Slab(6, 3);
        for (int x = 0; x < 4; x++) Put(s, "bench", new Int3(x, 1, 1));
        int Arms() => Enumerable.Range(0, 6).Sum(x => Boxes(s, new Int3(x, 1, 1)).Count(b => b.Max.Y - b.Min.Y > 0.6f));
        Check(Arms() == 2, $"a bench run of four has arms only at its ends ({Arms()} arms)");
        s.Clear(new Int3(1, 1, 1));
        Check(Arms() == 4 && Form(s, new Int3(0, 1, 1)) == 0, $"taken out of the middle, both runs re-form with their own ends ({Arms()} arms)");
        s.Set(At(s, "bench", new Int3(1, 1, 1)).Anchor, At(s, "bench", new Int3(1, 1, 1)).Block);
        Check(Arms() == 2, "put back, it is one run again");

        Structure w = Slab(5, 3);
        for (int x = 0; x < 5; x++)
            for (int y = 1; y <= 3; y++) w.Set(new Int3(x, y, 2), Building.Make(w, _cat.Type("iron-plated")));
        for (int x = 1; x <= 3; x++) Check(Put(w, "screen", new Int3(x, 1, 1)) == PlaceError.None, $"a wall screen hangs on the wall ({x})");
        int Sides() => Enumerable.Range(0, 5).Sum(x => Boxes(w, new Int3(x, 1, 1)).Count(b => b.Max.X - b.Min.X < 0.03f && b.Max.Y - b.Min.Y > 0.9f));
        float centre = Boxes(w, new Int3(2, 1, 1)).Where(b => b.Max.X - b.Min.X > 0.5f && b.Max.Y - b.Min.Y > 0.9f).Select(b => (b.Min.Y + b.Max.Y) * 0.5f - 0.5f).DefaultIfEmpty().Max();
        Check(Sides() == 2 && MathF.Abs(centre - 1.4f) < 0.05f, $"a bank of three is framed only at its ends ({Sides()} side frames), centred {centre:0.00} m up");
        w.Clear(new Int3(2, 1, 1));
        Check(Sides() == 4, $"its middle taken out, each screen left is framed whole ({Sides()} side frames)");

        // Restyle in place: every style of every piece fills the same cells.
        var moved = Living.Where(t => Enumerable.Range(0, t.StyleCount).Any(k =>
        {
            var one = new Structure(_cat);
            return !one.CellsOf(Int3.Zero, Building.Make(one, t, style: k)).SequenceEqual(one.CellsOf(Int3.Zero, Building.Make(one, t)));
        })).Select(t => t.Id).ToList();
        Check(moved.Count == 0, $"every style keeps its piece's cells ({Living.Sum(t => t.StyleCount)} styles): {string.Join(", ", moved)}");
    }

    /// <summary>Any living fitting, any size, is placed and given back as one deco block, picked from the deco block's gallery.</summary>
    void Priced()
    {
        GD.Print("-- the deco block --");
        ItemCatalogue items = _game.Zone.Data.Items;
        var s = new Structure(_cat);
        foreach (string id in new[] { "bed", "table-3x1x3", "shower" })
        {
            Block b = Building.Make(s, _cat.Type(id));
            Bill back = BuildingBridge.ItemsOf(items, s, b);
            Check(BuildingBridge.ItemOf(items, s, b)?.Id == DecoCatalogue.UniversalItem && back[DecoCatalogue.UniversalItem] == 1, $"{id} is one deco block ({string.Join(", ", back.Ids)})");
        }
        var tool = _game.Builder;
        _game.Progress.AllOpen = true;
        var choices = tool.DecoChoices();
        Check(choices.Count(c => c.Living != null) == Living.Count(t => (t.Head ?? t) == t) && choices[0].Living != null, $"the deco block's gallery offers each living fitting ({choices.Count(c => c.Living != null)}), first");
        Check(!choices.Any(c => c.Piece?.Id is "single-bed" or "bunk-bed" or "wc"), "and not the deco pieces they stand for");
        tool.DecoPieceId = "block:table-1x1x1";
        Check(tool.TypeOf(DecoCatalogue.UniversalItem)?.Function == "table" && tool.Pages(_cat.Type("table-1x1x1")).Sum(p => p.Tiles.Count) == 6, "with a table picked, the deco block in hand is a table: its six sizes on the tile table");
        _game.Progress.AllOpen = false;
    }

    // ---- the cabin -------------------------------------------------------------------------------------

    static readonly Int3 Quarters = new(-3, 1, -2), Washroom = new(2, 1, -2), Galley = new(-3, 1, 2), Mess = new(1, 1, 3);

    /// <summary>
    /// A cabin on a base, 13 by 11 cells, 3 m inside, walled into four rooms with doors: quarters (a bunk two high, two lockers, a
    /// chest), a washroom (toilet, two basins, shower), a galley (a counter run turning a corner, sink, hob) and a mess (a table, a run
    /// of four benches, a bank of three wall screens). Each room lit; the core, a generator and its fuel outside the east wall.
    /// </summary>
    Structure Furnished()
    {
        var s = new Structure(_cat) { Name = "Cabin", Mode = CoreMode.Base };
        Block Make(string id, int rot = Orientations.Identity) => Building.Make(s, _cat.Type(id), rot: rot);
        for (int x = -6; x <= 7; x++)
            for (int z = -5; z <= 5; z++)
            {
                s.Set(new Int3(x, 0, z), Make("iron-plated"));
                if (x == 7) continue; // a strip outside the east wall for the core and its power
                s.Set(new Int3(x, 4, z), Make("iron-plated"));
                for (int y = 1; y <= 3; y++)
                    if (Math.Abs(x) == 6 || Math.Abs(z) == 5 || x == 0 || z == 0) s.Set(new Int3(x, y, z), Make("iron-plated"));
            }
        s.Set(new Int3(7, 1, 4), Building.Make(s, _cat.CoreType));
        s.Set(new Int3(7, 1, 1), Make("generator-t1"));
        s.Set(new Int3(7, 1, -2), Make("container-t1"));
        s.Set(new Int3(7, 1, -4), Make("capacitor-t1"));
        // Doors between the rooms: through x = 0 (turned) and through z = 0.
        int across = Facing(Dir.PosX);
        foreach (Int3 d in new[] { new Int3(0, 1, -2), new Int3(0, 1, 2) }) { s.Clear(d); s.Clear(d + Int3.UnitY); s.Set(d, Make("door-plain-1x2x1", across)); }
        foreach (Int3 d in new[] { new Int3(-3, 1, 0), new Int3(5, 1, 0) }) { s.Clear(d); s.Clear(d + Int3.UnitY); s.Set(d, Make("door-plain-1x2x1")); }
        // A light under the ceiling of each room.
        int up = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY);
        foreach (Int3 c in new[] { new Int3(-3, 3, -3), new Int3(3, 3, -3), new Int3(-3, 3, 3), new Int3(3, 3, 2) }) s.Set(c, Make("light", up));

        var refused = new List<string>();
        void P(string id, Int3 low, Dir front = Dir.NegZ) { if (Put(s, id, low, front) is var e and not PlaceError.None) refused.Add($"{id} at {low}: {e}"); }
        // Quarters: a bunk two high against the west wall (used from the room side), two lockers on the north wall, a chest.
        P("bed", new Int3(-5, 1, -4), Dir.PosZ); P("bed", new Int3(-5, 2, -4), Dir.PosZ);
        P("locker", new Int3(-3, 1, -4), Dir.PosZ); P("locker", new Int3(-2, 1, -4), Dir.PosZ);
        P("chest", new Int3(-1, 1, -1), Dir.NegX);
        // Washroom: toilet and two basins on the north wall, the shower in the corner.
        P("toilet", new Int3(1, 1, -4), Dir.PosZ); P("basin", new Int3(2, 1, -4), Dir.PosZ); P("basin", new Int3(3, 1, -4), Dir.PosZ);
        P("shower", new Int3(4, 1, -4), Dir.PosZ);
        // Galley: a run on the south wall (counter, sink, hob, counter), its corner unit, and a run up the west wall.
        P("counter-1x1x1", new Int3(-5, 1, 4)); P("counter-1x1x1", new Int3(-4, 1, 4)); P("sink", new Int3(-3, 1, 4)); P("hob", new Int3(-2, 1, 4)); P("counter-1x1x1", new Int3(-1, 1, 4));
        P("counter-1x1x1", new Int3(-5, 1, 3), Dir.PosX); P("counter-1x1x1", new Int3(-5, 1, 2), Dir.PosX);
        // Mess: a table, a run of four benches along it, a bank of three screens on the south wall.
        P("table-3x1x2", new Int3(2, 1, 2));
        for (int x = 1; x <= 4; x++) P("bench", new Int3(x, 1, 1), Dir.PosZ);
        for (int x = 2; x <= 4; x++) P("screen", new Int3(x, 1, 4));
        Check(refused.Count == 0, $"every piece goes in by the building rules: {string.Join("; ", refused)}");
        return s;
    }

    IEnumerable<int> Cabin(Playthrough play)
    {
        GD.Print("-- a furnished cabin --");
        if (_shots != null)
        {
            _game.ClockScale = 0;
            foreach (int x in Harness.Noon(_game.Zone)) yield return x;
        }
        Structure s = Furnished();
        // What each room is for, read from its fittings (doors shut: four rooms).
        var rooms = Rooms.Detect(s).Rooms;
        string PurposeAt(Int3 c) => rooms.FirstOrDefault(r => r.Cells.Contains(c)) is Room r ? RoomUse.Of(s, r) : null;
        var read = new[] { Quarters, Washroom, Galley, Mess }.Select(PurposeAt).ToArray();
        Check(read.SequenceEqual(new[] { "quarters", "washroom", "galley", "mess" }), $"each room is read for its purpose from its fittings: {string.Join(", ", read.Select(r => r ?? "none"))}");
        Check(Form(s, new Int3(-5, 1, 4)) is 4 or 5, "the galley's run turns the corner at its corner unit");
        // Every piece can be used: on a use side, open air, or a piece used from this side (a bench drawn up to a table). A corner
        // unit is used where its L opens.
        var blocked = new List<string>();
        foreach (var (p, b) in s.Blocks().ToList())
        {
            BlockType t = s.TypeOf(b);
            if (t.Living == null || t.Living.Join == JoinKind.Corner && b.Shape % t.FormCount >= 4) continue;
            var cells = s.CellsOf(p, b).ToList();
            bool UsedFrom(Int3 c, Int3 d) => s.TryGetBlock(c, out _, out Block o) && s.TypeOf(o).Living is Living l
                && l.Use.Any(u => Orientations.ToWorld(o.Rot, u).Vec() == -d);
            bool free = t.Living.Use.Any(u =>
            {
                Int3 d = Orientations.ToWorld(b.Rot, u).Vec();
                return cells.Select(c => c + d).Where(c => !cells.Contains(c)).Any(c => !s.Has(c) || UsedFrom(c, d));
            });
            if (!free) blocked.Add(t.Id);
        }
        Check(blocked.Count == 0, $"every piece has a use side open to the room: {string.Join(", ", blocked)}");

        Vector3 site = play.FlatSpot(_game.Start, 40f, span: 16f);
        float ground = _game.Zone.Grounds.Natural(site.X, site.Z);
        s.DirtyChunks.Clear();
        _game.Builder.FellUnder(s, new Transform3D(Basis.Identity, new Vector3(site.X, ground + 0.5f, site.Z))); // no tree grows through the cabin
        Vessel v = Vessel.SpawnBase(_game.Zone, s, new N.Vector3(site.X, ground + 0.5f, site.Z), 0f);
        v.Storage.Add("biofuel", 40);
        foreach (Int3 c in s.Blocks().Select(b => b.pos).ToList()) v.ClearGround(c);
        // Doors open, and walk the rooms.
        foreach (var (p, b) in s.Blocks().Where(x => s.TypeOf(x.block).IsDoor).ToList())
        {
            Block open = b;
            open.Flags |= BlockFlags.Open;
            s.Set(p, open);
        }
        v.ApplyEdits();
        Vector3 World(Int3 c) => v.ToWorld(StructureBridge.CellCenter(s, c));
        _game.Survivor.PlaceOutside(World(Quarters).ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x;
        // Room to room through the doors: the washroom, the mess, the galley, back to the quarters.
        var legs = new (Int3 Room, Int3[] Via)[]
        {
            (Washroom, new[] { new Int3(-1, 1, -2), new Int3(0, 1, -2), new Int3(1, 1, -2) }),
            (Mess, new[] { new Int3(4, 1, -1), new Int3(5, 1, -1), new Int3(5, 1, 0), new Int3(5, 1, 1), new Int3(5, 1, 3), new Int3(5, 1, 4), new Int3(1, 1, 4) }),
            (Galley, new[] { new Int3(1, 1, 2), new Int3(0, 1, 2), new Int3(-1, 1, 2) }),
            (Quarters, new[] { new Int3(-3, 1, 1), new Int3(-3, 1, 0), new Int3(-3, 1, -1) }),
        };
        foreach (var (room, via) in legs)
        {
            foreach (Int3 c in via.Append(room))
                foreach (int x in _drive.WalkTo(World(c), 0.45f, 20f, sprint: false, dig: false, hop: false)) yield return x;
            float off = (_game.Survivor.Body.Position.ToGodot() - World(room)).Length();
            Check(off < 1.2f, $"walked through the doors to the room at {room} ({off:0.0} m off)");
        }
        Check(v.Powered, $"the cabin's generator runs its lamps ({v.Power.Supply:0.###} MW)");
        if (_shots != null) foreach (int x in Pictures(v)) yield return x;
    }

    // ---- pictures --------------------------------------------------------------------------------------

    IEnumerable<int> Pictures(Vessel v)
    {
        Structure s = v.Structure;
        _game.Visor.Visible = false;
        Vector3 World(N.Vector3 c) => v.ToWorld(StructureBridge.CellCenter(s, Int3.Zero) + c * s.Grid.CellSize);
        // Each room from a corner, standing eye height, at its middle.
        var views = new (string Name, N.Vector3 Eye, N.Vector3 At)[]
        {
            ("quarters", new(-0.9f, 2.1f, -0.9f), new(-4.5f, 1.1f, -3.5f)),
            ("washroom", new(1.1f, 2.1f, -0.9f), new(4f, 1.3f, -3.8f)),
            ("galley", new(-1.2f, 2.1f, 1.2f), new(-4.8f, 0.9f, 3.8f)),
            ("mess", new(1.0f, 2.3f, 1.4f), new(4.5f, 1.3f, 4.2f)),
        };
        foreach (var (name, eye, at) in views)
        {
            Vector3 e = World(eye), a = World(at);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(a - e, Vector3.Up), e);
            foreach (int x in _drive.Wait(20)) yield return x;
            Shot($"living-{name}.png");
            foreach (int x in _drive.Wait(3)) yield return x;
        }

        // Every piece in a line-up, beside the survivor: rows against back walls on a slab.
        var heads = Living.Where(t => (t.Head ?? t) == t || t.Group != null).ToList();
        const int perRow = 6;
        int rows = (heads.Count + perRow - 1) / perRow;
        for (int r = 0; r < rows; r++)
        {
            // Each row its own small base on its own flat ground, seen from its front, the survivor at its left end.
            var line = new Structure(_cat) { Name = $"Line-up {r + 1}", Mode = CoreMode.Base };
            Block Iron() => Building.Make(line, _cat.Type("iron-plated"));
            for (int x = -3; x <= perRow * 3; x++)
            {
                for (int z = -4; z <= 0; z++) line.Set(new Int3(x, 0, z), Iron());
                for (int y = 1; y <= 3; y++) line.Set(new Int3(x, y, 1), Iron()); // the row's back wall
            }
            line.Set(new Int3(-3, 1, 0), Building.Make(line, _cat.CoreType));
            for (int k = 0; k < perRow && r * perRow + k < heads.Count; k++)
            {
                BlockType t = heads[r * perRow + k];
                var (min, max) = Footprint.Box(t, Orientations.Identity);
                Int3 low = new(k * 3, 1, -(max.Z - min.Z));
                if (t.Function == "curtain") line.Set(low + new Int3(0, 2, 0), Iron()); // hung from a beam
                var (a, b) = At(line, t.Id, low);
                line.Set(a, b);
            }
            Vector3 spot = new Playthrough(_game).FlatSpot(_game.Start, 60f, startAngle: r * 1.1f, span: 24f);
            float ground = _game.Zone.Grounds.Natural(spot.X, spot.Z);
            var frame = new Transform3D(Basis.Identity, new Vector3(spot.X, ground + 0.5f, spot.Z));
            line.DirtyChunks.Clear();
            _game.Builder.FellUnder(line, frame);
            Vessel lv = Vessel.SpawnBase(_game.Zone, line, frame.Origin.ToNumerics(), 0f);
            var (lo, hi) = line.Bounds();
            for (int x = lo.X; x <= hi.X; x++) // its blocks and the air over its floor: no ground left on a slope
                for (int y = lo.Y; y <= hi.Y; y++)
                    for (int z = lo.Z; z <= hi.Z; z++) lv.ClearGround(new Int3(x, y, z));
            lv.ApplyEdits();
            Vector3 L(float x, float y, float z) => lv.ToWorld(StructureBridge.CellCenter(line, Int3.Zero) + new N.Vector3(x, y, z));
            _game.Survivor.PlaceOutside(L(-1.2f, 1f, -1.5f).ToNumerics());
            Vector3 eye = L(6.5f, 4f, -13f), at = L(6.5f, 1.0f, -0.5f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(40)) yield return x;
            Shot($"living-pieces-{r + 1}.png");
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        _game.FixedCamera = null;
    }

    /// <summary>The view saved once this frame is drawn.</summary>
    void Shot(string name)
    {
        string file = System.IO.Path.Combine(_shots, name);
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GD.Print(GetViewport().GetTexture().GetImage().SavePng(file) == Error.Ok ? $"saved {file}" : $"could not save {file}");
        }
    }
}
