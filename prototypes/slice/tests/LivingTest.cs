using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Items;
using GalHack.Items.Bridge;
using GalHack.Physics.Engine;
using GalHack.Stars;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using PlanetSurface.Skies;
using Slice.Game;
using Slice.Orbit;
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

        if (OS.GetCmdlineUserArgs().Contains("--part=chart")) // the bridge's table alone
        {
            foreach (int x in Bridge(play)) yield return x;
            yield break;
        }
        Pieces();
        Bunks();
        Stands();
        Joined();
        Runs();
        Priced();
        Eras();
        foreach (int x in Cabin(play)) yield return x;
    }

    // ---- helpers ---------------------------------------------------------------------------------------

    IEnumerable<BlockType> Living => _cat.Types.Skip(1).Where(t => t.Living != null);

    /// <summary>The turn that sets a piece's front facing <paramref name="front"/>, upright.</summary>
    internal static int Facing(Dir front) => Enumerable.Range(0, Orientations.Count)
        .First(o => Orientations.ToWorld(o, Dir.NegZ) == front && Orientations.ToWorld(o, Dir.PosY) == Dir.PosY);

    /// <summary>A block made with its footprint's low corner at <paramref name="low"/>: its anchor, and the block.</summary>
    (Int3 Anchor, Block Block) At(Structure s, string id, Int3 low, Dir front = Dir.NegZ, int style = 0) => At(s, _cat.Type(id), low, Facing(front), style);

    /// <summary>A block of <paramref name="t"/> turned by <paramref name="rot"/>, made with its footprint's low corner at <paramref name="low"/>: its anchor, and the block.</summary>
    internal static (Int3 Anchor, Block Block) At(Structure s, BlockType t, Int3 low, int rot, int style = 0, ShapeDef shape = null)
    {
        var (min, _) = Footprint.Box(t, rot);
        return (low - min, Building.Make(s, t, shape, rot, style));
    }

    /// <summary>Places a piece by the building rules (its footprint's low corner at <paramref name="low"/>) and says why not.</summary>
    PlaceError Put(Structure s, string id, Int3 low, Dir front = Dir.NegZ, int style = 0)
    {
        var (a, b) = At(s, id, low, front, style);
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
        string[] wanted = { "bed", "double-bed", "table", "desk", "counter", "sink", "hob", "replicator", "refrigeration", "fridge", "toilet", "basin", "shower", "bath", "locker", "cabinet",
            "chest", "shelf", "seat", "bench", "console", "screen", "medical-bed", "medical-stand", "curtain", "rug", "planter", "bin", "holo-table" };
        var functions = Living.Select(t => t.Function).ToHashSet();
        Check(wanted.All(functions.Contains), $"the living set is in the catalogue: missing {string.Join(", ", wanted.Where(f => !functions.Contains(f)))}");
        var sizes = new Dictionary<string, string[]>
        {
            ["table"] = new[] { "1x1x1", "2x1x1", "2x1x2", "3x1x1", "3x1x2", "3x1x3" }, ["desk"] = new[] { "1x1x1", "2x1x1" },
            ["counter"] = new[] { "1x1x1", "2x1x1", "2x1x2", "2x1x3" },
        };
        foreach (var (f, list) in sizes)
            Check(list.All(z => _cat.TryGetType($"{f}-{z}", out BlockType t) && t.Group == f), $"{f}: sizes {string.Join(", ", list)}, picked like a door's");

        int looks = 0, tables = 0;
        var outside = new List<string>();
        var floating = new List<string>();
        var texts = new List<string>();
        var heavy = new List<string>();
        var raised = new List<string>();
        var bare = new List<string>(); // ship tables, desks and cabinets whose top a coat of paint would leave as it was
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
                    // A piece set on the floor stands on it: some solid part reaches the bottom of its box (a locker's body, a table's legs),
                    // unless it is a run's middle unit, carried by the units either side (a desk's legs stand only where its top ends).
                    bool carried = t.Living.Join is JoinKind.Run or JoinKind.Corner && form == 3;
                    if (BlockType.Has(t.AttachFaces, Dir.NegY) && !carried && !look.Parts.Any(p => p.Min.Y < -0.5f + 0.002f)) raised.Add(name);
                    if (t.Function is "table" or "desk" or "cabinet" && style.StyleId is "b" or "c" or "d")
                    {
                        // (What is looked down on: every upward face at the piece's height, a cup or a joint's line apart.)
                        var ups = look.Parts.Concat(look.Detail).SelectMany(p => (p.Shown ?? p.Polygons).Where(q => q.Normal.Y > 0.999f).Select(q => (p.Style, q.Points[0].Y, Wide: Flat(q.Points)))).ToList();
                        float widest = ups.Max(q => q.Wide);
                        ups.RemoveAll(q => q.Wide < 0.3f * widest);
                        if (ups.Where(q => q.Y > ups.Max(o => o.Y) - 0.02f).Any(q => q.Style != PartStyle.Body)) bare.Add(name);
                        tables++;
                    }
                }
        static float Flat(IReadOnlyList<N.Vector3> p) => 0.5f * MathF.Abs(Enumerable.Range(0, p.Count).Sum(i => p[i].X * p[(i + 1) % p.Count].Z - p[(i + 1) % p.Count].X * p[i].Z));
        Check(tables > 0 && bare.Count == 0, $"every ship table's, desk's and cabinet's top ({tables} looks) takes paint, as its body does: {string.Join(", ", bare.Take(8))}");
        Check(outside.Count == 0, $"every look of every piece ({looks}) lies inside its box: {string.Join(", ", outside.Take(6))}");
        Check(floating.Count == 0, $"every part stands on what the piece attaches to, through the parts it touches (nothing floats): {string.Join(", ", floating.Take(8))}");
        Check(raised.Count == 0, $"every piece set on the floor touches it (lockers' bodies, legs, plinths): {string.Join(", ", raised.Take(8))}");
        Check(texts.Count == 0, $"no piece carries a symbol or text: {string.Join(", ", texts)}");
        Check(heavy.Count == 0, $"every look keeps within the 64 drawn pieces: {string.Join(", ", heavy)}");
        string[] devices = { "replicator", "refrigeration", "fridge" };
        Check(Living.All(t => t.Living.Roles.Length > 0 && t.Living.Use.Length > 0 && (t.Storage > 0) == (t.HoldsOwn || t.IsFridge) && (t.Cold > 0) == (t.Function is "refrigeration" or "fridge")
                && (t.Power < 0) == devices.Contains(t.Function)),
            "each names its room roles and use faces; what holds things holds its own, or is a fridge (its cold store's), only the fridges cold; only the galley devices draw power");
        Check(new[] { "replicator-galley", "replicator-advanced", "refrigeration" }.All(id => Dirs.All.Where(d => BlockType.Has(_cat.Type(id).AirtightFaces, d)).SequenceEqual(new[] { Dir.PosZ })) && _cat.Type("fridge").AirtightFaces == 0,
            "the replicators and refrigeration seal their back face only; the fridge seals nothing");
    }

    /// <summary>Every part of a look reaches an attach face of its box through parts it touches (2 mm).</summary>
    static bool Grounded(BlockType t, BlockType look) => Grounded(t, look.Parts);

    static bool Grounded(BlockType t, IReadOnlyList<Part> parts) => parts.Count > 0 && Floating(t, parts).Count == 0;

    /// <summary>Which of <paramref name="parts"/> reach no attach face of <paramref name="t"/>'s box through parts they touch (2 mm): what floats.</summary>
    internal static List<int> Floating(BlockType t, IReadOnlyList<Part> parts)
    {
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
        return Enumerable.Range(0, parts.Count).Where(i => !on[i]).ToList();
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
            var fittings = Building.Refusals(s).Where(r => r.Rule is PlaceError.NoHeadroom or PlaceError.StackFull).Select(r => $"{r.At}: {r.Rule}").ToList();
            Check(fittings.Count == 0, $"the {placed}-high bunk passes the whole-structure placement check, each lower level's headroom inside the stack: {string.Join("; ", fittings)}");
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
            if (id.StartsWith("desk")) Knees(s, new[] { corner, new Int3(1, 1, 4), new Int3(2, 1, 4), new Int3(3, 1, 4), new Int3(0, 1, 2), new Int3(0, 1, 3) });
        }
    }

    /// <summary>
    /// Every desk cell in a run, its corner too, leaves a sitter's knees room (owner, 13 Dec): at least 0.6 m clear along the run and
    /// 0.6 m clear under its top, measured 0.35 m out from its back wall through the cell's middle; and the space under its top is
    /// open (owner: "minimal blockage of the legs under the desk"), nothing from the floor to the apron in front of the back
    /// stretcher, away from the legs at the run's ends.
    /// </summary>
    void Knees(Structure s, Int3[] cells)
    {
        var boxes = cells.SelectMany(c => Boxes(s, c)).ToList();
        bool Free(N.Vector3 p) => !boxes.Any(b => p.X > b.Min.X - 1e-3f && p.X < b.Max.X + 1e-3f && p.Y > b.Min.Y - 1e-3f && p.Y < b.Max.Y + 1e-3f && p.Z > b.Min.Z - 1e-3f && p.Z < b.Max.Z + 1e-3f);
        float Span(N.Vector3 p, N.Vector3 d) { float r = 0; while (r < 3 && Free(p + d * (r + 0.01f))) r += 0.01f; return r; }
        var tight = new List<string>();
        foreach (Int3 c in cells)
        {
            s.TryGetBlock(c, out _, out Block b);
            N.Vector3 f = Orientations.ToWorld(b.Rot, s.LookOf(b).Front ?? Dir.NegZ).Normal(), x = N.Vector3.Cross(N.Vector3.UnitY, f);
            N.Vector3 floor = c.ToVector3() - f * 0.15f - N.Vector3.UnitY * 0.5f;
            float high = Span(floor, N.Vector3.UnitY);
            float wide = new[] { 0.15f, 0.4f, 0.59f }.Min(h => { N.Vector3 p = floor + N.Vector3.UnitY * h; return Free(p) ? Span(p, x) + Span(p, -x) : 0; });
            if (high < 0.6f || wide < 0.6f) tight.Add($"{c} form {Form(s, c)}: {wide:0.00} m wide, {high:0.00} m clear");
            int shut = 0;
            for (float u = 0.1f; u < 0.95f; u += 0.1f)
                for (float d = 0.1f; d < 0.65f; d += 0.1f)
                    foreach (float h in new[] { 0.02f, 0.2f, 0.4f, 0.6f, 0.64f })
                        if (!Free(c.ToVector3() + x * (u - 0.5f) - f * (0.5f - d) + N.Vector3.UnitY * (h - 0.5f))) shut++;
            if (shut > 0) tight.Add($"{c} form {Form(s, c)}: {shut} points under its top blocked");
        }
        Check(tight.Count == 0, $"desk: every cell in the run and its corner has 0.6 m of knee room each way, open beneath ({string.Join("; ", tight)})");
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
        Check(choices.Count(c => c.Living != null) == Living.Count(t => t.Flavour && (t.Head ?? t) == t) && choices[0].Living != null && !choices.Any(c => c.Living?.IsLocker == true)
                && BuildingBridge.ItemOf(items, s, Building.Make(s, _cat.Type("locker")))?.Id is string own && own != DecoCatalogue.UniversalItem,
            $"the deco block's gallery offers each flavour living fitting ({choices.Count(c => c.Living != null)}), first; not the personal locker, placed from an item of its own");
        Check(!choices.Any(c => c.Piece?.Id is "single-bed" or "bunk-bed" or "wc"), "and not the deco pieces they stand for");
        tool.DecoPieceId = "block:table-1x1x1";
        var tables = _cat.VariantsOf(_cat.Type("table-1x1x1"));
        Check(tool.TypeOf(DecoCatalogue.UniversalItem)?.Function == "table" && tool.Pages(_cat.Type("table-1x1x1")).Sum(p => p.Tiles.Count) == tables.Sum(t => t.StyleCount) && tables.Count == 6,
            $"with a table picked, the deco block in hand is a table: its six sizes in each of their styles on the tile table ({tables.Count} sizes)");
        _game.Progress.AllOpen = false;
    }

    // ---- whose places: the era of each style ---------------------------------------------------------------

    /// <summary>The makers whose places are furnished: the old civilisation's three tech levels, then the factions.</summary>
    static readonly string[] Makers = { "old-low", "old-mid", "old-high", "freeholders", "meridian", "exchange", "reavers", "vharn", "kessari" };

    /// <summary>
    /// Furnishing picks a style only of the place's maker (Catalogue.StyleFor, the one pick): a high-tech room never gets a mid-tech
    /// style, and its galley cooks with a replicator, not the oven; the gaps (a room's need with no style of a maker) are printed.
    /// </summary>
    void Eras()
    {
        GD.Print("-- whose places: eras --");
        Check(Living.All(t => (t.Styles ?? new[] { t }).All(st => st.Makers.Length > 0)), "every living style names whose places it furnishes");
        var roles = Living.SelectMany(t => t.Living.Roles).Distinct().ToList();
        var wrong = roles.SelectMany(r => _cat.Furnishing(r, "old-high")).Where(p => !(p.Type.Styles ?? new[] { p.Type })[p.Style].Makers.Contains("old-high")).Select(p => p.Type.Id).ToList();
        Check(wrong.Count == 0, $"a high-tech place is never furnished with another era's style: {string.Join(", ", wrong)}");
        var highCook = _cat.Furnishing("cook", "old-high").Select(p => p.Type.Function).ToHashSet();
        var midCook = _cat.Furnishing("cook", "old-mid").Select(p => p.Type.Function).ToHashSet();
        Check(highCook.Contains("replicator") && !highCook.Contains("hob") && midCook.Contains("hob") && !midCook.Contains("replicator"),
            $"a high-tech galley cooks with a replicator, never the oven ({string.Join(", ", highCook)}); a modern one with the hob ({string.Join(", ", midCook)})");
        RoomUse galley = _cat.RoomUses.First(u => u.Purpose == "galley");
        Check(galley.Needs.All(n => _cat.Furnishing(n.Role, "old-high").Any()), $"a high-tech galley's needs are met: {string.Join(", ", galley.Needs.Select(n => $"{n.Role} {string.Join("/", _cat.Furnishing(n.Role, "old-high").Select(p => p.Type.Id))}"))}");
        Check(Catalogue.StyleFor(_cat.Type("hob"), "old-high") < 0 && Catalogue.StyleFor(_cat.Type("hob"), "old-mid") == 0, "the hob and front oven is modern only (old civilisation, mid tech)");
        foreach (string maker in Makers)
        {
            var gaps = _cat.RoomUses.SelectMany(u => u.Needs.Where(n => !_cat.Furnishing(n.Role, maker).Any()).Select(n => $"{u.Purpose}: {n.Role}")).ToList();
            GD.Print($"  gaps, {maker}: {(gaps.Count == 0 ? "none" : string.Join("; ", gaps))}");
        }
    }

    // ---- the cabin -------------------------------------------------------------------------------------

    static readonly Int3 Quarters = new(-3, 1, -2), Washroom = new(2, 1, -2), Galley = new(-3, 1, 2), Mess = new(1, 1, 3);

    /// <summary>
    /// A cabin on a base, 13 by 11 cells, 3 m inside, walled into four rooms with doors: quarters (a bunk two high, two lockers, a
    /// chest), a washroom (toilet, two basins, shower), a high-tech galley (a counter run turning a corner, sink, T2 replicator,
    /// refrigeration, fridge) and a mess (a table, a run
    /// of two benches and two seats at it, a bank of three wall screens). Each room lit; the core, a generator and its fuel outside the east wall.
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
        // Each piece in a style of its room's maker, by the one pick (the cabin is modern; its galley high tech).
        string maker = "old-mid";
        void P(string id, Int3 low, Dir front = Dir.NegZ)
        {
            int style = Catalogue.StyleFor(_cat.Type(id), maker);
            if (style < 0) refused.Add($"{id}: no style of {maker}'s");
            else if (Put(s, id, low, front, style) is var e and not PlaceError.None) refused.Add($"{id} at {low}: {e}");
        }
        // Quarters: a bunk two high against the west wall (used from the room side), two lockers on the north wall, a chest.
        P("bed", new Int3(-5, 1, -4), Dir.PosZ); P("bed", new Int3(-5, 2, -4), Dir.PosZ);
        P("locker", new Int3(-3, 1, -4), Dir.PosZ); P("locker", new Int3(-2, 1, -4), Dir.PosZ);
        P("chest", new Int3(-1, 1, -1), Dir.NegX);
        // Washroom: toilet and two basins on the north wall, the shower in the corner, both its tiled sides to the walls, its door clear of the basin.
        P("toilet", new Int3(1, 1, -4), Dir.PosZ); P("basin", new Int3(2, 1, -4), Dir.PosZ); P("basin", new Int3(3, 1, -4), Dir.PosZ);
        P("shower", new Int3(4, 1, -4), Dir.NegX);
        // Galley, high tech: a run on the south wall (counter, sink, replicator, refrigeration), its corner unit, and a run up the
        // west wall (a counter, the fridge under it).
        maker = "old-high";
        P("counter-1x1x1", new Int3(-5, 1, 4)); P("counter-1x1x1", new Int3(-4, 1, 4)); P("sink", new Int3(-3, 1, 4)); P("replicator-galley", new Int3(-2, 1, 4)); P("refrigeration", new Int3(-1, 1, 4));
        P("counter-1x1x1", new Int3(-5, 1, 3), Dir.PosX); P("fridge", new Int3(-5, 1, 2), Dir.PosX);
        maker = "old-mid";
        // Mess: a table, a run of two benches along it, two seats at its end, a bank of three screens on the south wall.
        P("table-2x1x2", new Int3(3, 1, 2));
        for (int x = 3; x <= 4; x++) P("bench", new Int3(x, 1, 1), Dir.PosZ);
        P("seat", new Int3(2, 1, 2), Dir.PosX); P("seat", new Int3(2, 1, 3), Dir.PosX);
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
        // The skirting connects: along the run each unit's foot (the parts on the floor) reaches the face it shares with its neighbour.
        var joints = new (Int3 A, Int3 B)[] { (new(-5, 1, 4), new(-4, 1, 4)), (new(-4, 1, 4), new(-3, 1, 4)), (new(-3, 1, 4), new(-2, 1, 4)),
            (new(-2, 1, 4), new(-1, 1, 4)), (new(-5, 1, 4), new(-5, 1, 3)), (new(-5, 1, 3), new(-5, 1, 2)) };
        bool Reaches(Int3 c, Int3 toward)
        {
            N.Vector3 d = (toward - c).ToVector3();
            float face = N.Vector3.Dot(c.ToVector3(), d) + 0.5f;
            return Boxes(s, c).Any(b => b.Min.Y < c.Y - 0.5f + 0.002f && MathF.Max(N.Vector3.Dot(b.Max, d), N.Vector3.Dot(b.Min, d)) >= face - 0.002f);
        }
        var gaps = joints.Where(j => !Reaches(j.A, j.B) || !Reaches(j.B, j.A)).Select(j => $"{j.A}-{j.B}").ToList();
        Check(gaps.Count == 0, $"the plinth runs on through every joint of the run, the replicator and refrigeration flush in it: gaps at {string.Join(", ", gaps)}");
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

        Vessel v = Stage(s, play.FlatSpot(_game.Start, 40f, span: 16f));
        v.Storage.Add("biofuel", 40);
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
            float off = (_game.Survivor.WorldFeet - World(room)).Length();
            Check(off < 1.2f, $"walked through the doors to the room at {room} ({off:0.0} m off)");
        }
        Check(v.Powered, $"the cabin's generator runs its lamps ({v.Power.Supply:0.###} MW)");
        foreach (int x in Bridge(play)) yield return x;
        if (_shots != null) foreach (int x in Pictures(v)) yield return x;
    }

    Vessel _bridge;

    /// <summary>
    /// A high-tech bridge on a base (9 by 9 cells, 3 m inside): the holo-table in its middle, a bank of wall screens. Read as a
    /// bridge; the table shows the sky's system; E on a world of it sets the map's target and the visor marks it; E on its pedestal
    /// is the jump key for the base, refused as J refuses a structure with no warp drive.
    /// </summary>
    Structure BridgeRoom()
    {
        var s = new Structure(_cat) { Name = "Bridge", Mode = CoreMode.Base };
        Block Make(string id, int rot = Orientations.Identity) => Building.Make(s, _cat.Type(id), rot: rot);
        for (int x = -5; x <= 6; x++)
            for (int z = -5; z <= 5; z++)
            {
                s.Set(new Int3(x, 0, z), Make("iron-plated"));
                if (x == 6) continue;
                s.Set(new Int3(x, 4, z), Make("iron-plated"));
                for (int y = 1; y <= 3; y++)
                    if (Math.Abs(x) == 5 || Math.Abs(z) == 5) s.Set(new Int3(x, y, z), Make("iron-plated"));
            }
        s.Set(new Int3(6, 1, 4), Building.Make(s, _cat.CoreType));
        s.Set(new Int3(6, 1, 1), Make("generator-t1"));
        s.Set(new Int3(6, 1, -2), Make("container-t1"));
        s.Set(new Int3(6, 1, -4), Make("capacitor-t1"));
        int up = Enumerable.Range(0, Orientations.Count).First(o => Orientations.ToWorld(o, Dir.PosZ) == Dir.PosY);
        foreach (Int3 c in new[] { new Int3(-2, 3, -2), new Int3(2, 3, -2), new Int3(-2, 3, 2), new Int3(2, 3, 2) }) s.Set(c, Make("light", up));
        var refused = new List<string>();
        void P(string id, Int3 low, Dir front = Dir.NegZ)
        {
            int style = Catalogue.StyleFor(_cat.Type(id), "old-high");
            if (style < 0) refused.Add($"{id}: no high-tech style");
            else if (Put(s, id, low, front, style) is var e and not PlaceError.None) refused.Add($"{id} at {low}: {e}");
        }
        P("holo-table", new Int3(-1, 1, -1));
        for (int x = -2; x <= 2; x++) P("screen", new Int3(x, 1, -4), Dir.PosZ);
        Check(refused.Count == 0, $"the bridge is furnished in high-tech styles by the one pick: {string.Join("; ", refused)}");
        return s;
    }

    /// <summary>The rooms this test furnishes, for the check on backs (BacksTest).</summary>
    internal static List<Structure> RoomsOf(Catalogue cat)
    {
        var made = new LivingTest { _cat = cat };
        try { return new List<Structure> { made.Furnished(), made.BridgeRoom() }; }
        finally { made.Free(); }
    }

    /// <summary>The bridge (<see cref="BridgeRoom"/>) set down and used.</summary>
    IEnumerable<int> Bridge(Playthrough play)
    {
        GD.Print("-- a bridge: the holo-table --");
        Structure s = BridgeRoom();
        var rooms = Rooms.Detect(s).Rooms;
        string purpose = rooms.FirstOrDefault(r => r.Cells.Contains(new Int3(0, 1, -3))) is Room room ? RoomUse.Of(s, room) : null;
        Check(purpose == "bridge", $"a room with a holo-table is read as a bridge ({purpose ?? "none"})");

        Vessel v = _bridge = Stage(s, play.FlatSpot(_game.Start, 70f, startAngle: 2.6f, span: 16f));
        v.Storage.Add("biofuel", 40);
        Vector3 World(Int3 c) => v.ToWorld(StructureBridge.CellCenter(s, c));
        _game.Survivor.PlaceOutside(World(new Int3(0, 1, -3)).ToNumerics());
        foreach (int x in _drive.Wait(40)) yield return x;
        GalHack.Orrery.HoloTable table = _game.HoloTables.FirstOrDefault(t => t.Carrier == v).Table;
        Check(table != null, "the holo-table's light hangs over its block");
        if (table == null) yield break;
        HoloTableChecks.MatchesSky(_game, table, "on a base");
        foreach (int x in Distances(table)) yield return x;

        // E on a world of the projection: the map's target, marked on the visor.
        _game.Spaceflight.Target = null;
        // A world the sky draws (the visor can mark it), the first along its own look from here (no other in front of it), or from
        // another side of the table: from one side the few drawn may all stand behind others.
        Vector3 eye = _game.Survivor.WorldEye();
        var drawn = HoloTableChecks.DrawnAll(_game, table).ToList();
        var body = drawn.FirstOrDefault(b => table.Pick(eye, table.Shown(b) - eye) == b);
        foreach (Int3 side in new[] { new Int3(3, 1, 0), new Int3(0, 1, 3), new Int3(-3, 1, 0) })
        {
            if (body != null || drawn.Count == 0) break;
            _game.Survivor.PlaceOutside(World(side).ToNumerics());
            foreach (int x in _drive.Wait(20)) yield return x;
            eye = _game.Survivor.WorldEye();
            body = drawn.FirstOrDefault(b => table.Pick(eye, table.Shown(b) - eye) == b);
        }
        if (body == null) Fail($"the sky draws no world of the system to pick ({drawn.Count} drawn, each behind another from every side of the table)");
        else
        {
            foreach (int x in _drive.LookAt(table.Shown(body), 6)) yield return x;
            Check(_game.UsePrompt() == "E  Set course", $"looking at a world of the projection, E sets course ({_game.UsePrompt()})");
            foreach (int x in _drive.Tap(Key.E)) yield return x;
            foreach (int x in _drive.Wait(3)) yield return x;
            HoloTableChecks.Picked(_game, body, "on a base");
        }

        // E on the pedestal: the jump key, for the base: refused, as J refuses it.
        string said = null;
        void Heard(string text, Color _) => said = text;
        _game.Said += Heard;
        foreach (int x in _drive.LookAt(table.ToGlobal(new Vector3(0, 0.45f, 0.75f)), 6)) yield return x;
        string prompt = _game.UsePrompt();
        foreach (int x in _drive.Tap(Key.E)) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        _game.Said -= Heard;
        string refusal = body == null ? "NO TARGET" : _game.Spaceflight.Route((PlanetSurface.Skies.Orbiter)body.Key, v).Refusal;
        Check(prompt == "E  Jump" && said != null && said == refusal && _game.Spaceflight.Jumping == null,
            $"E on the pedestal is the jump key for the base, refused as J refuses a structure with no warp drive ({prompt}: {said ?? "nothing said"}; the route says {refusal})");
    }

    /// <summary>
    /// The distances over a chart's worlds stand clear of each other from every side at a standing sleeper's eye height: on this
    /// system's chart, and on the most crowded of 240 systems', hung over the same table.
    /// </summary>
    IEnumerable<int> Distances(GalHack.Orrery.HoloTable table)
    {
        StarSystem crowded = null;
        foreach (StarKind kind in Enum.GetValues<StarKind>())
            for (int i = 0; i < 240 / Enum.GetValues<StarKind>().Length; i++)
            {
                StarSystem one = StarSystem.Generate(kind, (ulong)Rolls.Of(nameof(Distances)).NextInt64(), Requirements.None);
                if (crowded == null || one.Bodies.Count > crowded.Bodies.Count) crowded = one;
            }
        var full = new GalHack.Orrery.HoloTable { Name = "Crowded", Map = new SystemOrrery(_game, crowded), Pedestal = false, Transform = table.Transform, Visible = false };
        table.GetParent().AddChild(full);
        foreach (var (chart, name) in new[] { (table, "this system"), (full, "the most crowded system") })
        {
            (table.Visible, full.Visible) = (chart == table, chart == full);
            int sides = 0;
            string bad = null, least = null, lit = null;
            foreach (int k in Enumerable.Range(0, 12))
            {
                float a = k * Mathf.Tau / 12;
                Vector3 mid = chart.ToGlobal(new Vector3(0, GalHack.Orrery.HoloTable.HoloY, 0));
                Vector3 eye = chart.ToGlobal(new Vector3(Mathf.Sin(a) * 1.75f, Slice.Player.Survivor.EyeHeight, Mathf.Cos(a) * 1.75f));
                _game.FixedCamera = new Transform3D(Basis.LookingAt(mid - eye, Vector3.Up), eye);
                foreach (int x in _drive.Wait(45)) yield return x;
                sides++;
                bad ??= HoloTableChecks.Crossed(chart, _game.Camera) is { } c ? $"{k * 30}°: {c}" : null;
                lit ??= HoloTableChecks.OnStar(chart, _game.Camera) is { } o ? $"{k * 30}°: {o}" : null;
                least ??= HoloTableChecks.Missing(chart) is { } m ? $"{k * 30}°: {m}" : null;
                if (_shots != null && k % 3 == 0)
                {
                    Shot($"chart-{(chart == table ? "here" : "crowded")}-{k * 30}.png");
                    foreach (int x in _drive.Wait(3)) yield return x;
                }
            }
            Check(bad == null, $"{name}: no two distances on the chart lie over each other from {sides} sides at a standing sleeper's eyes ({chart.Map.Bodies.Count} bodies; {bad ?? "none"})");
            Check(lit == null, $"{name}: no distance on the chart lies over its star's disc from {sides} sides at a standing sleeper's eyes ({lit ?? "none"})");
            Check(least == null, $"{name}: every world round the star has its distance over it, near it ({least ?? "all"})");
        }
        full.QueueFree();
        table.Visible = true;
        _game.FixedCamera = null;
        foreach (int x in _drive.Wait(3)) yield return x;
    }

    /// <summary>
    /// Sets a base down on the ground at <paramref name="spot"/>: no tree through it, and no ground left anywhere in its bounds, its
    /// blocks' cells and the air in its rooms alike (on a slope or a rough world the ground would rise through its floors).
    /// </summary>
    Vessel Stage(Structure s, Vector3 spot)
    {
        float ground = _game.Zone.Grounds.Natural(spot.X, spot.Z);
        var frame = new Transform3D(Basis.Identity, new Vector3(spot.X, ground + 0.5f, spot.Z));
        s.DirtyChunks.Clear();
        _game.Builder.FellUnder(s, frame);
        Vessel v = Vessel.SpawnBase(_game.Zone, s, frame.Origin.ToNumerics(), 0f);
        var (lo, hi) = s.Bounds();
        for (int x = lo.X; x <= hi.X; x++)
            for (int y = lo.Y; y <= hi.Y; y++)
                for (int z = lo.Z; z <= hi.Z; z++) v.ClearGround(new Int3(x, y, z));
        v.ApplyEdits();
        return v;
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
            ("mess", new(5.3f, 2.6f, 1.2f), new(2.4f, 0.7f, 3.0f)),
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
            Vessel lv = Stage(line, new Playthrough(_game).FlatSpot(_game.Start, 60f, startAngle: r * 1.1f, span: 24f));
            Vector3 L(float x, float y, float z) => lv.ToWorld(StructureBridge.CellCenter(line, Int3.Zero) + new N.Vector3(x, y, z));
            _game.Survivor.PlaceOutside(L(-1.2f, 1f, -1.5f).ToNumerics());
            Vector3 eye = L(6.5f, 4f, -13f), at = L(6.5f, 1.0f, -0.5f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(40)) yield return x;
            Shot($"living-pieces-{r + 1}.png");
            foreach (int x in _drive.Wait(3)) yield return x;
        }
        if (_bridge != null)
        {
            Structure b = _bridge.Structure;
            Vector3 B(float x, float y, float z) => _bridge.ToWorld(StructureBridge.CellCenter(b, Int3.Zero) + new N.Vector3(x, y, z) * b.Grid.CellSize);
            Vector3 eye = B(3.6f, 2.5f, 3.4f), at = B(-0.3f, 1.0f, -1.0f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(30)) yield return x;
            Shot("living-bridge.png");
            foreach (int x in _drive.Wait(3)) yield return x;
            eye = B(0f, 2.3f, -3.6f); at = B(0f, 1.1f, -0.2f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt(at - eye, Vector3.Up), eye);
            foreach (int x in _drive.Wait(20)) yield return x;
            Shot("living-bridge-rim.png");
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
