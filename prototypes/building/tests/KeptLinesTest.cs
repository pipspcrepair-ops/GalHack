using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Structures;
using GalHack.Structures.Presentation;
using GalHack.Testing;
using Godot;
using static GalHack.Testing.Checks;

namespace BlockBuilding;

/// <summary>
/// A structure keeps its block lines as last written (T4.10, "Saving and loading a big ship or wreck holds up a frame"): whatever is changed on it,
/// in any order, its next text is what it would be written from nothing. Structures and changes from the run's seed. Run with:
///   .\tools\test.ps1 -Project prototypes/building -Scene res://tests/KeptLinesTest.tscn
/// </summary>
public partial class KeptLinesTest : Node
{
    const int Hulls = 6, Changes = 400;
    static readonly Int3 Wide = new(24, 5, 9);
    Catalogue _cat;

    public override void _Ready()
    {
        // A throw fails the test and ends it: left to the engine, the scene would stay open and the run hang.
        try { Run(); }
        catch (Exception e) { GD.PushError(e.ToString()); Fail($"the test threw: {e.GetType().Name}: {e.Message}"); }
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        Backstop.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    static string Fresh(Structure s)
    {
        s.Lines = null;
        return Blueprint.Save(s);
    }

    void Run()
    {
        _cat = GameData.Catalogue;
        Random rand = Rolls.Of(nameof(KeptLinesTest));
        int stale = 0, again = 0, whole = 0;
        string first = null, unread = null;
        var made = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int h = 0; h < Hulls; h++)
        {
            Structure s = Hull(rand, out var places);
            string was = Fresh(s);
            Blueprint.BlockLines lines = s.Lines;
            if (Blueprint.Save(s) != was || s.Lines != lines) again++;
            for (int i = 0; i < Changes; i++)
            {
                var (what, change) = Change(s, rand, places);
                change();
                string kept = Blueprint.Save(s), fresh = Fresh(s);
                if (kept != fresh)
                {
                    stale++;
                    first ??= $"hull {h}, {what}: {Differs(kept, fresh)}";
                }
                // (Not every one alters the text: a block hit by nothing, a face painted what it was.)
                if (fresh != was) made[what] = made.GetValueOrDefault(what) + 1;
                was = fresh;
            }
            Structure back = Blueprint.LoadKept(was, _cat, out List<string> errors);
            if (errors.Count > 0 || Blueprint.Save(back) != was)
            {
                whole++;
                unread ??= errors.Count > 0 ? $"hull {h}: {errors.Count} errors, first {errors[0]}" : $"hull {h}: {Differs(Blueprint.Save(back), was)}";
            }
        }
        Check(again == 0, $"a structure nothing has changed on gives the same text, its block lines not written again ({again} of {Hulls} did not)");
        Check(stale == 0, $"after any change a structure's text is what it would be written from nothing ({stale} of {Hulls * Changes} not; {first ?? "none"})");
        Check(whole == 0, $"its text reads back to a structure that writes the same ({whole} of {Hulls} did not; {unread ?? "none"})");
        string[] never = Kinds.Where(k => made.GetValueOrDefault(k) == 0).ToArray();
        Check(never.Length == 0, $"every kind of change was seen in the text ({string.Join(", ", made.Select(m => $"{m.Key} {m.Value}"))}; never: {string.Join(", ", never)})");
    }

    static string Differs(string a, string b)
    {
        string[] x = a.Split('\n'), y = b.Split('\n');
        int i = 0;
        while (i < x.Length && i < y.Length && x[i] == y[i]) i++;
        return $"line {i + 1} kept '{x.ElementAtOrDefault(i)}', fresh '{y.ElementAtOrDefault(i)}'";
    }

    ulong _ids;

    static readonly string[] Kinds =
    {
        "health", "paint", "a door swung", "a light switched", "a light's colour", "items in a container", "food's age", "a device broken", "a block's record",
        "a covering", "a block placed", "a block taken away", "a name", "the core's gravity", "the core's claim", "a system off",
    };

    /// <summary>A floor with rows on it, a core and one of each block that has something of its own to say.</summary>
    Structure Hull(Random rand, out Dictionary<string, Int3> places)
    {
        var s = new Structure(_cat) { Name = "Kept" };
        BlockType plate = _cat.Type("iron-plated"), glass = _cat.Type("glass-plated");
        for (int x = 0; x < Wide.X; x++)
            for (int z = 0; z < Wide.Z; z++)
            {
                s.Set(new Int3(x, 0, z), Building.Make(s, rand.Next(9) == 0 ? glass : plate));
                if (z % 4 == 3 && rand.Next(5) > 0) s.Set(new Int3(x, 1, z), Building.Make(s, plate));
            }
        places = new Dictionary<string, Int3>();
        int at = 1;
        // (The locker in the middle of a row of plates: what it holds is written each time, its neighbours' lines kept.)
        Int3 row = new(rand.Next(4, Wide.X - 4), 1, 5);
        foreach (string id in new[] { "core", "door-plain-1x2x1", "light", "generator-t1", "container-t1", "shield-t1", "locker" })
        {
            BlockType t = _cat.Type(id);
            Int3 p = id == "locker" ? row : new(at, 1, 1);
            if (t.IsCore) s.SetCore(p, Building.Make(s, t), Claim.Sleepers);
            else // (turned whichever way holds on to the floor: a lamp only by its back)
            {
                var ways = Enumerable.Range(0, 24).Select(o => Building.Make(s, t, null, o)).Where(b => Building.Check(s, p, b) == PlaceError.None).ToList();
                if (ways.Count == 0) throw new InvalidOperationException($"SET-UP MISS: {id} goes in at {p} no way round: {Building.Check(s, p, Building.Make(s, t))}");
                Building.Place(s, p, ways[rand.Next(ways.Count)], Claim.Sleepers);
            }
            places[id] = p;
            at += 4;
        }
        for (int x = row.X - 3; x <= row.X + 3; x++)
            if (!s.TryGet(new Int3(x, 1, 5), out _)) s.Set(new Int3(x, 1, 5), Building.Make(s, plate));
        // Items by a block's own record: a container's and a locker's.
        foreach (Int3 p in new[] { places["container-t1"], places["locker"] })
            s.SetRecord(p, s.RecordAt(p) with { Held = new HeldItems { ["iron-ore"] = rand.Next(1, 90) } });
        return s;
    }

    (string What, Action Do) Change(Structure s, Random rand, Dictionary<string, Int3> places)
    {
        var blocks = s.Blocks().Select(b => b.pos).ToList();
        Int3 any = blocks[rand.Next(blocks.Count)];
        List<Int3> holders = blocks.Where(p => s.RecordAt(p).Held != null).ToList();
        Int3 Of(string id) => places[id];
        string what = Kinds[rand.Next(Kinds.Length)];
        return (what, what switch
        {
            "health" => () => { if (s.TryGet(any, out Block b)) s.SetHp(any, s.MaxHp(b) * (0.3f + 0.7f * rand.NextSingle())); },
            "paint" => () => Building.PaintFace(s, any, Dirs.All[rand.Next(6)], rand.Next(4) == 0 ? null : new Paint((uint)rand.Next(0x1000000), 0x202020, default, 0, 0)),
            "a door swung" => () => Building.Toggle(s, Of("door-plain-1x2x1")),
            "a light switched" => () => Building.Toggle(s, Of("light")),
            "a light's colour" => () => s.SetLight(Of("light"), LightSettings.Steady((uint)rand.Next(0x1000000))),
            "items in a container" => () => Held(s, holders, rand)?.Add(rand.Next(2) == 0 ? "iron-ore" : "sweet-berries", rand.Next(1, 9), 0),
            "food's age" => () => Held(s, holders, rand)?.Add("sweet-berries", 1, rand.NextDouble()),
            "a device broken" => () => { if (s.TryGet(Of("generator-t1"), out Block g)) s.SetHp(Of("generator-t1"), g.Broken ? s.MaxHp(g) : s.MaxHp(g) * 0.1f); },
            // (As the game gives them: no two blocks one ID, and an owner to a locker alone.)
            "a block's record" => () => s.SetRecord(any, s.RecordAt(any) with { Id = ++_ids, Owner = s.TryGet(any, out Block o) && s.TypeOf(o).IsLocker ? (ulong)rand.Next(1, 9) : 0 }),
            "a covering" => () => s.SetLining(any, Dirs.All[rand.Next(6)], new Lining((LiningKind)rand.Next(0, 4), rand.Next(2), rand.Next(4))),
            "a block placed" => () => s.Set(new Int3(rand.Next(Wide.X), 3, rand.Next(Wide.Z)), Building.Make(s, _cat.Type("iron-plated"))),
            "a block taken away" => () => { if (!places.ContainsValue(any) && s.RecordAt(any).Held == null && any.Y != 0) s.Clear(any); },
            "a name" => () => s.Name = $"Kept {rand.Next(1000)}",
            "the core's gravity" => () => Building.Toggle(s, Of("core")),
            "the core's claim" => () => { if (s.TryGet(Of("core"), out Block c)) s.SetCore(Of("core"), c, s.Claim.Ours ? Claim.None : Claim.Sleepers); },
            "a system off" => () => { if (!s.SystemsOff.Remove("shields")) s.SystemsOff.Add("shields"); },
            _ => throw new InvalidOperationException(what),
        });
    }

    static HeldItems Held(Structure s, List<Int3> holders, Random rand) => holders.Count == 0 ? null : s.RecordAt(holders[rand.Next(holders.Count)]).Held as HeldItems;
}
