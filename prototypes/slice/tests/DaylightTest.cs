using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using static GalHack.Testing.Checks;
using Structure = GalHack.Structures.Structure;
using WeatherKind = Weather.Model.WeatherKind;

namespace Slice.Tests;

/// <summary>
/// Daylight in a structure standing on a world is its own grid's (<see cref="StructureSky"/>), wherever and whichever way it stands: a room with a
/// doorway a block wide is lit the same at any place off the world's whole metres, turned or leaning, a base or a craft, and the same one sealed is
/// black at each; its walls, an item and a sleeper in it are lit alike. Sunk in the ground, or shut by another structure's wall, it is dark but for
/// a doorway dug free. A wall in the open is lit to its foot. A craft that lifts off or sets down is drawn in no light between that is neither
/// what it was nor what it comes to. A look that finds nothing changed works nothing out, what is kept is what would be worked out anew, and one
/// structure's light that throws costs no other its own.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/DaylightTest.tscn
/// </summary>
public partial class DaylightTest : Node
{
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    /// <summary>Less than one step of the light's 255, squared as it is drawn.</summary>
    const float Black = 1e-5f;

    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    /// <summary>The headings, rolled from the world's seed, so that seed replays them.</summary>
    readonly Random _rng = Rolls.From(WorldChoice.Tested.Seed ^ 0xDA7u);

    public override void _Ready()
    {
        Backstop.Limit(12);
        ProcessPhysicsPriority = 100;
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
        GD.Print(Checks.Failures == 0 ? $"ALL PASSED ({Checks.Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Checks.Failures} CHECK(S) FAILED ({Checks.Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Checks.Failures == 0 ? 0 : 1);
    }

    SkyLight Light => _game.Zone.Light;
    static object Of(object of, string field) => of.GetType().GetField(field, Any).GetValue(of);

    /// <summary>
    /// A box seven wide, nine deep and three high inside, a doorway a block wide and two high in the middle of its z = 0 wall if it has one, and
    /// as big a gap in the wall facing it if asked; its long top edges and corners cut to slopes if asked.
    /// </summary>
    public static Structure Room(Catalogue cat, bool door, bool gap = false, bool shaped = false)
    {
        var s = new Structure(cat) { Name = "Room", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        ShapeDef slope = shaped ? cat.Shapes.First(d => d.Id == "slope") : null;
        for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) for (int z = 0; z <= 10; z++)
        {
            bool open = x == 0 && (y is 1 or 2) && (z == 0 && door || z == 10 && gap);
            if ((Math.Abs(x) == 4 || y is 0 or 4 || z is 0 or 10) && !open)
                s.Set(new Int3(x, y, z), shaped && y == 4 && Math.Abs(x) == 4 && z % 2 == 1 ? Building.Make(s, cat.Type("iron-plated"), slope, _rots[(z + x + 24) % 24]) : plate);
        }
        s.SetCore(new Int3(4, 5, 10), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    static readonly int[] _rots = Enumerable.Range(0, 24).ToArray();

    /// <summary>Spots about the room, half a metre and more off its walls, in its own metres.</summary>
    static readonly Vector3[] Spots = (from x in new[] { -3f, 0f, 3f } from y in new[] { 1f, 2f } from z in new[] { 1f, 2f, 4f, 6f, 9f } select new Vector3(x, y, z)).ToArray();
    static readonly int Near = Array.IndexOf(Spots, new Vector3(0f, 1f, 2f)), Far = Array.IndexOf(Spots, new Vector3(0f, 1f, 9f));

    /// <summary>How lit a spot in a structure is to a sleeper or a creature there.</summary>
    float At(Vessel v, Vector3 p) => Light.Openness(v.ToWorld(p.ToNumerics())) is var open ? open * open : 0f;

    /// <summary>And how lit its own blocks are drawn there.</summary>
    static float Walls(Vessel v, Vector3 p) => 1f - ((StructureSky)Of(v.View, "_lit")).DarkAt(p);

    /// <summary>And anything else in it (an item, a sleeper's body), as its shader reads the field: between the eight cells about the spot, solid ones left out.</summary>
    float Things(Vessel v, Vector3 p)
    {
        SkyField f = Light.Field;
        return Blend(f.Shown, 4, f.Solid, new Vector3(f.MinX, f.MinY, f.MinZ), v.ToWorld(p.ToNumerics())) is var lit ? lit * lit : 0f;
    }

    static float Blend(byte[] light, int stride, byte[] solid, Vector3 corner, Vector3 at)
    {
        Vector3 q = at - corner - Vector3.One * 0.5f, b = q.Floor(), t = q - b;
        float sum = 0f, air = 0f;
        for (int i = 0; i < 8; i++)
        {
            (int dx, int dy, int dz) = (i & 1, (i >> 1) & 1, i >> 2);
            float w = (dx == 1 ? t.X : 1f - t.X) * (dy == 1 ? t.Y : 1f - t.Y) * (dz == 1 ? t.Z : 1f - t.Z);
            (int x, int y, int z) = ((int)b.X + dx, (int)b.Y + dy, (int)b.Z + dz);
            if ((uint)x >= SkyField.SizeX || (uint)y >= SkyField.SizeY || (uint)z >= SkyField.SizeZ) return 1f;
            int c = SkyField.Index(x, y, z);
            if (solid[c] != 0) continue;
            sum += w * light[c * stride] / 255f;
            air += w;
        }
        return air > 0.02f ? sum / air : 0f;
    }

    /// <summary>The middles of the world's metres that are in the room, half a metre and more off its walls, in its own: where the field holds what a thing there is lit by.</summary>
    IEnumerable<Vector3> Metres(Vessel v)
    {
        Vector3 mid = v.ToWorld(new System.Numerics.Vector3(0f, 2f, 5f)).Floor() + Vector3.One * 0.5f;
        for (int x = -7; x <= 7; x++) for (int y = -7; y <= 7; y++) for (int z = -7; z <= 7; z++)
            if (v.Body.FromWorld((mid + new Vector3(x, y, z)).ToNumerics()).ToGodot() is var p && MathF.Abs(p.X) <= 3f && p.Y is >= 1f and <= 3f && p.Z is >= 1f and <= 9f) yield return p;
    }

    /// <summary>The same, on average any way, by the room's own light.</summary>
    static float Mean(Vessel v, Vector3 p)
    {
        var sky = (StructureSky)Of(v.View, "_lit");
        object[] ask = { p, null, null };
        typeof(StructureSky).GetMethod("Mean", Any, new[] { typeof(Vector3), typeof(float).MakeByRefType(), typeof(Vector3).MakeByRefType() }).Invoke(sky, ask);
        return (float)ask[1] / 255f is var lit ? lit * lit : 0f;
    }

    /// <summary>Waits till creatures see by a field asked for after now, with this structure's light in it, and its blocks are drawn in that.</summary>
    IEnumerable<int> Settled(Vessel v, bool must = true)
    {
        for (int i = 0; i < 3; i++) yield return 0;
        int floods = Light.Floods;
        bool There() => Light.Within(v) is { } lit && Of(v.View, "_lit") == lit && (float)Of(v.View, "_turned") >= 1f;
        for (int i = 0; i < 1200 && (Light.Floods < floods + 3 || !There()); i++) // (three can take over 300 ticks where the worker is slow)
        {
            if (Light.Floods < floods + 3) Light.Touch();
            yield return 0;
        }
        if (must && !There()) Fail($"set-up: no light was worked out for {v.Name}");
    }

    /// <summary>Waits till nothing is asked of the light and none of it is under way, however long its worker takes.</summary>
    IEnumerable<int> Rested()
    {
        for (int i = 0; i < 1800 && !Light.Rests; i++) yield return 0;
        if (!Light.Rests) Fail("set-up: the light never came to rest");
    }

    /// <summary>A structure stood here, this way round and leaning so far.</summary>
    Vessel Stand(Structure s, Vector3 at, float turn, float lean = 0f, bool craft = false)
    {
        Vessel v = Vessel.SpawnBase(_game.Zone, TestRows.Ours(s), at.ToNumerics(), turn);
        if (craft) v.SwitchMode(CoreMode.Flight);
        if (lean != 0f)
        {
            v.Body.InParentRotation = (new Basis(new Vector3(1f, 0f, 0.4f).Normalized(), lean) * new Basis(Vector3.Up, turn)).GetRotationQuaternion().ToNumerics();
            v.Binding.Teleport();
        }
        return v;
    }

    IEnumerable<int> Gone(params Vessel[] gone)
    {
        foreach (Vessel v in gone) _game.Zone.Remove(v);
        foreach (int x in _drive.Wait(2)) yield return x;
    }

    // ---- The same wherever it stands --------------------------------------------------------------

    IEnumerable<int> Anywhere(Vector3 corner)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        // Four places off the whole metres (none, half a one across, along, and both), at three headings (straight, halfway, any), the last leaning.
        var stands = (from way in new[] { (Turn: 0f, Lean: 0f), (Turn: MathF.PI / 4f, Lean: 0f), (Turn: (float)_rng.NextDouble() * MathF.Tau, Lean: 0.17f) }
            from off in new[] { new Vector3(0f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0f, 0.5f, 0.5f), new Vector3(0.5f, 0.5f, 0.5f) } select (way.Turn, way.Lean, Off: off)).ToList();
        var lit = new List<(string Where, float[] Levels)>();
        var shapes = new List<float[]>();
        float leak = 0f, apart = 0f, split = 0f;
        int fewest = int.MaxValue;
        string leaked = "", parted = "", splitAt = "";
        void Leaks(float level, string where) { if (level > leak) (leak, leaked) = (level, where); }
        for (int k = 0; k < stands.Count; k++)
        {
            var (turn, lean, off) = stands[k];
            bool craft = lean == 0f && k % 2 == 1; // (every other one a craft standing there)
            string where = $"{(craft ? "craft" : "base")} off by {off.X}, {off.Y}, {off.Z} at {Mathf.RadToDeg(turn):F0} degrees{(lean != 0f ? ", leaning" : "")}";
            foreach (string kind in k % 4 == 3 ? new[] { "door", "sealed", "shaped" } : new[] { "door", "sealed" })
            {
                Vessel v = Stand(Room(cat, door: kind != "sealed", shaped: kind == "shaped"), corner + off + Vector3.Up * (lean != 0f ? 1.6f : 0f), turn, lean, craft);
                foreach (int x in Settled(v)) yield return x;
                float[] levels = Spots.Select(p => At(v, p)).ToArray();
                if (kind == "door") lit.Add((where, levels));
                if (kind == "shaped") shapes.Add(levels);
                if (kind == "sealed") foreach (Vector3 p in Spots) Leaks(Math.Max(At(v, p), Math.Max(Walls(v, p), Things(v, p))), where);
                Vector3[] metres = Metres(v).ToArray();
                fewest = Math.Min(fewest, metres.Length);
                foreach (Vector3 p in metres)
                    if (Math.Max(MathF.Abs(At(v, p) - Walls(v, p)), MathF.Abs(Things(v, p) - Mean(v, p))) is var by && by > split) (split, splitAt) = (by, $"{p}, {where}, {kind}");
                foreach (int x in Gone(v)) yield return x;
            }
        }
        for (int i = 0; i < Spots.Length; i++)
            if (lit.Max(l => l.Levels[i]) - lit.Min(l => l.Levels[i]) is var by && by > apart) (apart, parted) = (by, $"{Spots[i]}: {string.Join(", ", lit.Select(l => l.Levels[i].ToString("F2")))}");
        float inside = lit.Min(l => l.Levels[Near]), bent = Enumerable.Range(0, Spots.Length).Max(i => shapes.Max(l => l[i]) - shapes.Min(l => l[i]));
        Check(inside > 0.1f && apart <= 0.1f, $"a room with a one-block doorway is lit the same at 4 places and 3 headings, one leaning, base or craft: at least {inside:F2} two metres in, no spot of {Spots.Length} more than {apart:F3} apart ({parted})");
        Check(leak < Black, $"and the same room sealed is black at each ({leak:F4}{(leaked == "" ? "" : $", {leaked}")})");
        Check(split <= 0.02f && fewest >= 60, $"its walls, an item and a sleeper at one spot are lit alike, at the middle of each of the {fewest} metres and more in it: within {split:F3} ({splitAt})");
        Check(shapes[0][Near] > 0.1f && bent <= 0.1f, $"one with slopes in its edges is lit the same at the 3 headings too ({shapes[0][Near]:F2} two metres in, {bent:F3} apart at the most)");
    }

    // ---- Dark where nothing comes in ----------------------------------------------------------------

    /// <summary>
    /// Up to four places round here for a room with its roof two metres down: far enough from each other and from here, no higher or lower than the light's
    /// field reaches from the sleeper with the room and its pit in it (a mesa's edge drops 40 m), and no ground over the room low enough to bare its roof.
    /// </summary>
    List<Vector3> Buriable(Vector3 ground)
    {
        SurfaceZone zone = _game.Zone;
        float eye = _game.Survivor.WorldEye().Y;
        // Five rows well apart first, then all between them: rough ground may have none in a row.
        var ways = (from z in new[] { 0f, -32f, -16f, 16f, -48f } from x in new[] { -36f, 36f, -46f, 46f, 0f } select (X: x, Z: z))
            .Concat(from z in Enumerable.Range(0, 17) from x in Enumerable.Range(0, 24) select (X: -46f + x * 4f, Z: -48f + z * 4f));
        var fit = new List<Vector3>();
        foreach (var (hx, hz) in ways)
        {
            if (MathF.Abs(hx) < 36f && hz is > -48f and < 16f) continue; // (by the sleeper, or where the others stood)
            Vector3 at = zone.Grounds.NaturalAt(ground.X + hx, ground.Z + hz);
            if (MathF.Abs(at.Y - eye) > 16f) continue;
            float lowest = Enumerable.Range(0, 32).Min(i => zone.Grounds.Natural(at.X + MathF.Cos(i * MathF.Tau / 16f) * (i < 16 ? 6f : 12f), at.Z + MathF.Sin(i * MathF.Tau / 16f) * (i < 16 ? 6f : 12f)));
            if (lowest >= at.Y - 1.5f) fit.Add(at);
        }
        // Four of them, whichever is taken first.
        var most = new List<Vector3>();
        for (int first = 0; first < fit.Count && most.Count < 4; first++)
        {
            var found = new List<Vector3> { fit[first] };
            foreach (Vector3 at in fit)
                if (found.Count < 4 && found.TrueForAll(p => new Vector2(p.X - at.X, p.Z - at.Z).Length() >= 30f)) found.Add(at);
            if (found.Count > most.Count) most = found;
        }
        return most;
    }

    /// <summary>
    /// Sunk in the ground, its roof at the surface: against rock all round, then its doorway onto a pit dug from the sky, the gap facing it against
    /// rock. Each in a hole of its own (a base gone leaves its hole), the second leaning.
    /// </summary>
    IEnumerable<int> Sunk(Vector3 ground)
    {
        SurfaceZone zone = _game.Zone;
        var levels = new List<float[]>();
        var holes = new List<string>();
        List<Vector3> places = Buriable(ground);
        if (places.Count < 4) { Fail($"set-up: ground for {places.Count} of 4 sunk rooms round {ground}, near enough level and in the light's reach"); yield break; }
        foreach (Vector3 place in places)
        {
            int k = levels.Count;
            Vector3 at = place + Vector3.Down * 7f;
            float turned = (float)_rng.NextDouble() * MathF.Tau;
            holes.Add($"{Mathf.RadToDeg(turned):F1} at {at}");
            Vessel v = Stand(Room(zone.Data.Catalogue, door: true, gap: true), at, turned, k == 1 ? 0.15f : 0f);
            for (int x = -4; x <= 4; x++) for (int y = 0; y <= 5; y++) for (int z = 0; z <= 10; z++) v.ClearGround(new Int3(x, y, z));
            if (k == 3)
                foreach (float off in new[] { -2.2f, -1f }) // (the second bares the doorway: from the first alone rock stands before it one time in eight, by how the metres fall)
                for (int up = 1; up <= 13; up++)
                {
                    Vector3 pit = v.ToWorld(new System.Numerics.Vector3(0f, up, off));
                    zone.Edits.Dig(new TerrainDigging.Terrain.Int3(Mathf.FloorToInt(pit.X), Mathf.FloorToInt(pit.Y), Mathf.FloorToInt(pit.Z)), 2f);
                }
            foreach (int x in Settled(v)) yield return x;
            Vector3 mid = v.ToWorld(new System.Numerics.Vector3(0f, 2f, 5f));
            if (!Light.Field.Holds(Mathf.FloorToInt(mid.X), Mathf.FloorToInt(mid.Y), Mathf.FloorToInt(mid.Z))) Fail($"set-up: a sunk room at {at} past the light's reach");
            levels.Add(Spots.Select(p => Math.Max(At(v, p), Math.Max(Walls(v, p), Things(v, p)))).ToArray());
            foreach (int x in Gone(v)) yield return x;
        }
        float by = levels[3][Near], rock = levels[3][Far], buried = levels.Take(3).Max(l => l.Max());
        Check(buried < Black, $"a room sunk in the ground with its doorway and a gap against rock is black, its walls and all in it, three holes, one leaning ({buried:F4}; turned {string.Join(", ", holes.Take(3))})");
        Check(by > 0.05f && rock < by * 0.6f, $"a pit dug down to its doorway lights it from there ({by:F2} two metres in, {rock:F2} by the gap facing it; turned {holes[3]})");
    }

    /// <summary>A doorway shut by another structure's wall stood against it lets nothing in, and lit again once that is gone.</summary>
    IEnumerable<int> Touching(Vector3 corner)
    {
        SurfaceZone zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        float most = 0f, least = 1f;
        var at = new List<string>();
        foreach (float turn in new[] { 0f, (float)_rng.NextDouble() * MathF.Tau })
        {
            Vector3 off = new((float)_rng.NextDouble(), 1.5f, (float)_rng.NextDouble());
            Vessel room = Stand(Room(cat, door: true), corner + off, turn);
            var wall = new Structure(cat) { Name = "Wall", Mode = CoreMode.Base };
            for (int x = -4; x <= 4; x++) for (int y = 0; y <= 4; y++) if (x != 0 || y != 4) wall.Set(new Int3(x, y, 0), Building.Make(wall, cat.Type("iron-plated")));
            wall.SetCore(new Int3(0, 4, 0), Building.Make(wall, cat.CoreType), Claim.Sleepers);
            wall.DirtyChunks.Clear();
            Vessel against = Stand(wall, room.ToWorld(new System.Numerics.Vector3(0f, 0f, -1f)), turn);
            foreach (int x in Settled(room)) yield return x;
            most = Math.Max(most, Spots.Max(p => Math.Max(At(room, p), Math.Max(Walls(room, p), Things(room, p)))));
            foreach (int x in Gone(against)) yield return x;
            foreach (int x in Settled(room)) yield return x;
            least = Math.Min(least, At(room, Spots[Near]));
            at.Add($"{Mathf.RadToDeg(turn):F0} degrees, off by {off.X:F2}, {off.Z:F2}");
            foreach (int x in Gone(room)) yield return x;
        }
        Check(most < Black && least > 0.1f, $"a room is black while another structure's wall stands against its doorway, and lit once that is gone ({most:F4} at the most, then {least:F2} at the least; {string.Join("; ", at)})");
    }

    /// <summary>A wall three high on a slab on the ground, in the open: its foot and the corner of two are lit as they are drawn, from the slab's top up.</summary>
    IEnumerable<int> Foot(Vector3 corner)
    {
        float worst = 1f;
        string where = "";
        foreach (var (off, turn, lean) in new[] { (0f, 0f, 0f), (0.5f, 0f, 0f), (0.25f, (float)_rng.NextDouble() * MathF.Tau, 0f), (0.25f, (float)_rng.NextDouble() * MathF.Tau, 0.15f) })
        {
            Vessel v = Stand(Slab(), corner + new Vector3(off, off, off), turn, lean);
            foreach (int x in Settled(v)) yield return x;
            var sky = (StructureSky)Of(v.View, "_lit");
            float high = Facing(sky, new Vector3(4f, 2.5f, 8.5f), Vector3.Forward);
            foreach (var (what, p, n) in new[] { ("the wall's foot", new Vector3(4f, 0.52f, 8.5f), Vector3.Forward), ("the floor by it", new Vector3(4f, 0.5f, 8.45f), Vector3.Up), ("the corner", new Vector3(8.45f, 0.55f, 8.5f), Vector3.Forward) })
                if (Facing(sky, p, n) / high is var share && share < worst) (worst, where) = (share, $"{what}, {high:F2} high up, off by {off}, at {Mathf.RadToDeg(turn):F0} degrees{(lean != 0f ? ", leaning" : "")}");
            foreach (int x in Gone(v)) yield return x;
        }
        Check(worst > 0.4f, $"a wall in the open is lit to its foot and in its corner, straight, off the metres, turned and leaning (at the least {worst:F2} of what it is higher up: {where})");
    }

    /// <summary>
    /// The foot of such a wall, 5 cm up, on bases turned off the world's metres and on leaning ones, each turn, lean and place the run's own: lit as the
    /// same wall is a metre and a half up. By the world's own metres, a base's wall that goes across them has a black band there.
    /// </summary>
    IEnumerable<int> FootAnyWay(Vector3 corner)
    {
        const int Stands = 4;
        foreach (bool leaning in new[] { false, true })
        {
            float worst = 1f, dimmest = 1f;
            string where = "";
            var ways = new List<string>();
            for (int k = 0; k < Stands; k++)
            {
                // (At least 10 degrees off the metres, in each quarter of the round in turn.)
                float turn = k * MathF.PI / 2f + Mathf.DegToRad(10f + 70f * (float)_rng.NextDouble()), lean = leaning ? Mathf.DegToRad(3f + 12f * (float)_rng.NextDouble()) : 0f;
                Vector3 off = new((float)_rng.NextDouble(), (float)_rng.NextDouble(), (float)_rng.NextDouble());
                ways.Add($"{Mathf.RadToDeg(turn):F0}{(leaning ? $" leaning {Mathf.RadToDeg(lean):F0}" : "")}");
                Vessel v = Stand(Slab(), corner + off, turn, lean);
                foreach (int x in Settled(v)) yield return x;
                for (float along = 1f; along <= 7f; along += 0.5f)
                    foreach (var (name, foot, n) in new[] { ("the wall ahead", new Vector3(along, 0.55f, 8.5f), Vector3.Forward), ("the wall beside", new Vector3(8.5f, 0.55f, along), Vector3.Left) })
                    {
                        float low = Drawn(v, foot, n), high = Drawn(v, foot + Vector3.Up * 1.45f, n);
                        dimmest = Math.Min(dimmest, high);
                        if (low / Math.Max(high, 0.01f) is var share && share < worst) (worst, where) = (share, $", at {foot} of {name}, {ways[^1]}");
                    }
                foreach (int x in Gone(v)) yield return x;
            }
            string how = $"(at the least {worst:F2} of what it is higher up, that at the least {dimmest:F2}{where}; {string.Join(", ", ways)} degrees)";
            if (leaning) Check(worst > 0.9f && dimmest > 0.3f, $"a wall in the open on a leaning base is lit 5 cm up as it is higher up, {Stands} bases {how}");
            else Check(worst > 0.9f && dimmest > 0.3f, $"a wall in the open on a base turned off the metres is lit 5 cm up as it is higher up, {Stands} bases {how}");
        }
    }

    /// <summary>Ten metres of slab with a wall three high along two of its sides.</summary>
    Structure Slab()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Slab", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++) for (int y = 0; y <= 3; y++) if ((y == 0 || x == 9 || z == 9) && x + y + z > 0) s.Set(new Int3(x, y, z), plate);
        s.SetCore(Int3.Zero, Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>How lit a face of a structure's blocks ends up on the screen (SkyLit's Own): by its own light alone where that was worked out from the world round it, else no lighter than the world's field has it.</summary>
    float Drawn(Vessel v, Vector3 p, Vector3 n)
    {
        var sky = (StructureSky)Of(v.View, "_lit");
        float own = Facing(sky, p, n);
        if (sky.Standing) return own;
        SkyField f = Light.Field;
        Vector3 way = (v.Node.GlobalBasis * n).Normalized(), q = v.ToWorld(p.ToNumerics()) + way - new Vector3(f.MinX, f.MinY, f.MinZ) - Vector3.One * 0.5f, low = q.Floor(), t = q - low;
        float sum = 0f, air = 0f;
        for (int i = 0; i < 8; i++)
        {
            (int dx, int dy, int dz) = (i & 1, i >> 1 & 1, i >> 2);
            int c = SkyField.Index((int)low.X + dx, (int)low.Y + dy, (int)low.Z + dz);
            if (f.Solid[c] != 0) continue;
            float w = (dx == 1 ? t.X : 1f - t.X) * (dy == 1 ? t.Y : 1f - t.Y) * (dz == 1 ? t.Z : 1f - t.Z);
            air += w;
            sum += w * (f.Shown[c * 4] + new Vector3(f.Shown[c * 4 + 1] - 127.5f, f.Shown[c * 4 + 2] - 127.5f, f.Shown[c * 4 + 3] - 127.5f).Dot(way)) / 255f;
        }
        float open = air > 0.02f ? Math.Clamp(sum / air, 0f, 1f) : 0f;
        return Math.Min(own, open * open);
    }

    /// <summary>How lit a face of its blocks is drawn by its own light, as their shader works it out (BlockMaterials' day_at).</summary>
    static float Facing(StructureSky sky, Vector3 p, Vector3 n)
    {
        byte[] shown = (byte[])Of(sky, "_shown"), air = (byte[])Of(sky, "_air");
        var (min, size) = ((Int3)Of(sky, "_min"), (Int3)Of(sky, "_size"));
        Vector3 at = p + n * 0.5f - new Vector3(min.X, min.Y, min.Z), low = at.Floor();
        float sum = 0f, by = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = (low + new Vector3(i & 1, i >> 1 & 1, i >> 2)).Clamp(Vector3.Zero, new Vector3(size.X - 1, size.Y - 1, size.Z - 1)), off = Vector3.One - (at - low - new Vector3(i & 1, i >> 1 & 1, i >> 2)).Abs();
            int k = ((int)c.Y * size.Z + (int)c.Z) * size.X + (int)c.X;
            if (air[k] == 0) continue;
            float w = off.X * off.Y * off.Z;
            by += w;
            sum += w * (shown[k * 4] + new Vector3(shown[k * 4 + 1] - 127.5f, shown[k * 4 + 2] - 127.5f, shown[k * 4 + 3] - 127.5f).Dot(n)) / 255f;
        }
        float lit = by > 0.002f ? Math.Clamp(sum / by, 0f, 1f) : 0f;
        return lit * lit;
    }

    // ---- Lifting off and setting down ----------------------------------------------------------------

    /// <summary>What its blocks are drawn in at some spots of a craft, tick by tick: its light as it turns, and the world's field where that has a say (SkyLit's Own).</summary>
    sealed class Watch
    {
        readonly DaylightTest _of;
        readonly Vessel _v;
        StructureSky _is, _was;
        SkyField _field;
        byte[] _now, _before, _nowSolid, _beforeSolid;
        Vector3 _nowAt, _beforeAt;
        public Watch(DaylightTest of, Vessel v) { (_of, _v) = (of, v); _is = _was = (StructureSky)Of(v.View, "_lit"); }

        public float[] Look(Vector3[] spots)
        {
            SkyLight light = _of.Light;
            if (Of(_v.View, "_lit") is StructureSky lit && lit != _is) (_was, _is) = (_is, lit);
            var at = (Vector3)Of(light, "_at"); // (a field chosen this tick is not drawn by till it is shown, the next frame)
            if (Of(light, "_toShow") == null && light.Field is { } f && (f != _field || at != _nowAt) && at == new Vector3(f.MinX, f.MinY, f.MinZ))
            {
                (_before, _beforeSolid, _beforeAt) = _now == null ? ((byte[])f.Open.Clone(), (byte[])f.Solid.Clone(), at) : (_now, _nowSolid, _nowAt);
                (_field, _now, _nowSolid, _nowAt) = (f, (byte[])f.Open.Clone(), (byte[])f.Solid.Clone(), at);
            }
            float turn = (float)Of(light, "_turn"), turned = (float)Of(_v.View, "_turned");
            if (turned < 1f && _was.Standing != _is.Standing) turn = _was.Standing ? 1f : 0f; // (its own light goes by the field without it)
            static float Field(byte[] open, byte[] solid, Vector3 corner, Vector3 p) => Blend(open, 1, solid, corner, p) is var o ? o * o : 0f;
            return spots.Select(p =>
            {
                Vector3 w = _v.ToWorld(p.ToNumerics());
                float open = Mathf.Lerp(Field(_before, _beforeSolid, _beforeAt, w), Field(_now, _nowSolid, _nowAt, w), turn);
                float One(StructureSky sky) => Math.Min(1f - sky.DarkAt(p), sky.Standing ? 1f : open);
                return Mathf.Lerp(One(_was), One(_is), turned);
            }).ToArray();
        }
    }

    // ---- What stands in its walls -------------------------------------------------------------------

    static readonly string[] InWalls = { "thruster-t3", "thruster-t2", "turret-minigun", "door-plain-3x3x1", "slope" };

    /// <summary>
    /// A room whole but for what stands in its outer walls, each closed towards it: thrusters, their nozzles out, one with its body well inside; a turret on
    /// its roof over a hole; a hangar door, shut; a slope let into the roof, its flat foot down. Plates in their places if <paramref name="plates"/>, and a
    /// window in its doorway if asked.
    /// </summary>
    static Structure WithInWalls(Catalogue cat, IEnumerable<string> what, bool window, bool plates = false)
    {
        Structure s = Room(cat, door: window);
        if (window) foreach (int y in new[] { 1, 2 }) s.Set(new Int3(0, y, 0), Building.Make(s, cat.Type("window-block")));
        int Turned(Dir local, Dir world, Dir local2, Dir world2) => _rots.First(r => Orientations.ToWorld(r, local) == world && Orientations.ToWorld(r, local2) == world2);
        void Put(string type, int rot, Int3 low)
        {
            Block b = Building.Make(s, cat.Type(type), rot: rot);
            var cells = s.CellsOf(Int3.Zero, b).ToList();
            var at = new Int3(low.X - cells.Min(c => c.X), low.Y - cells.Min(c => c.Y), low.Z - cells.Min(c => c.Z));
            var wall = s.CellsOf(at, b).Where(c => s.TryGet(c, out _)).ToList();
            if (plates) return;
            foreach (Int3 c in wall) s.Clear(c);
            if (Building.Place(s, at, b, Claim.Sleepers) is not PlaceError.None and var no) throw new InvalidOperationException($"set-up: {type} doesn't go in: {no}");
        }
        foreach (string k in what)
            if (k == "thruster-t3") Put(k, Turned(Dir.PosZ, Dir.NegZ, Dir.PosY, Dir.PosY), new Int3(-4 + 1, 1, window ? -4 : -2));
            else if (k == "thruster-t2") Put(k, Turned(Dir.PosZ, Dir.PosZ, Dir.PosY, Dir.PosY), new Int3(1, 1, 10));
            else if (k.StartsWith("door")) Put(k, Turned(Dir.PosZ, Dir.PosX, Dir.PosY, Dir.PosY), new Int3(4, 1, 5));
            else if (k == "slope")
            {
                Block slope = Building.Make(s, cat.Type("iron-plated"), cat.Shapes.First(d => d.Id == "slope"));
                slope.Rot = (byte)_rots.First(r => { slope.Rot = (byte)r; return s.Occludes(slope, Dir.NegY) && !s.Occludes(slope, Dir.PosY); });
                if (!plates) s.Set(new Int3(-2, 4, 8), slope);
            }
            else
            {
                if (!plates) for (int x = -1; x <= 1; x++) for (int z = 4; z <= 5; z++) s.Clear(new Int3(x, 4, z)); // (the third row holds the turret)
                Put(k, 0, new Int3(-1, 5, 4));
            }
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>
    /// Light passes no side of a block that is closed, whatever its others are: a room with no opening but what stands in its outer walls is black, to a
    /// sleeper, its walls and what is in it, where it stands and by its own light on the move; and one with a window is as lit as with plates there.
    /// </summary>
    IEnumerable<int> Closed(Vector3 corner)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        float turn = (float)_rng.NextDouble() * MathF.Tau;
        Vector3 at = corner + new Vector3(0.3f, 1f, 0.6f);
        // (By its own light: with open sky all round it.)
        static float[] Alone(Structure s) { var map = new CellMap(s); StructureSky sky = StructureSky.Of(map, standing: false).Flood(map); return Spots.Select(p => 1f - sky.DarkAt(p)).ToArray(); }
        var dark = new List<(string What, float Most)>();
        foreach (string what in InWalls)
        {
            Vessel v = Stand(WithInWalls(cat, new[] { what }, window: false), at, turn);
            foreach (int x in Settled(v)) yield return x;
            // (Not in the thruster's own body.)
            float most = Spots.Where(p => !v.Structure.TryGet(new Int3((int)p.X, (int)p.Y, (int)p.Z), out _)).Max(p => Math.Max(Math.Max(At(v, p), Walls(v, p)), Things(v, p)));
            dark.Add((what, Math.Max(most, Alone(v.Structure).Max())));
            foreach (int x in Gone(v)) yield return x;
        }
        var lit = new List<float[]>();
        foreach (bool plates in new[] { true, false })
        {
            Vessel v = Stand(WithInWalls(cat, InWalls, window: true, plates), at, turn);
            foreach (int x in Settled(v)) yield return x;
            lit.Add(Spots.Select(p => At(v, p)).Concat(Spots.Select(p => Walls(v, p))).Concat(Alone(v.Structure)).ToArray());
            foreach (int x in Gone(v)) yield return x;
        }
        float apart = lit[0].Zip(lit[1], (a, b) => MathF.Abs(a - b)).Max();
        Check(dark.TrueForAll(d => d.Most < Black), $"a room with no opening but what stands in its outer walls, closed towards it, is black by day, standing and on the move ({string.Join(", ", dark.Select(d => $"{d.What} {d.Most:F3}"))})");
        Check(lit[0][Near] > 0.1f && apart < 0.02f, $"and one with a window is as lit with them all in its walls as with plates there ({lit[0][Near]:F2} two metres in, {lit[1][Near]:F2} with them, {apart:F3} out at the most)");
    }

    /// <summary>
    /// A craft with a doorway lifts off, hangs over its place and sets down again: no spot in or on it is ever drawn darker or lighter than both what it was
    /// and what it comes to.
    /// </summary>
    IEnumerable<int> LiftOff(Vector3 corner)
    {
        Vessel v = Stand(Room(_game.Zone.Data.Catalogue, door: true), corner + new Vector3(0.3f, 1.5f, 0.6f), (float)_rng.NextDouble() * MathF.Tau, craft: true);
        foreach (int x in Settled(v)) yield return x;
        // In it, and half a metre off its hull outside.
        Vector3[] spots = Spots.Concat(new[] { new Vector3(-5f, 2f, 5f), new Vector3(5f, 2f, 5f), new Vector3(0f, 5f, 5f), new Vector3(0f, 1f, -1f), new Vector3(0f, 2f, 11f) }).ToArray();
        System.Numerics.Vector3 from = v.Body.InParentPosition;
        var watch = new Watch(this, v);
        float worst = 0f, own = 0f;
        string where = "";
        var rows = new List<float[]>();
        IEnumerable<int> Go(string what, float speed, int ticks)
        {
            rows.Clear();
            rows.Add(watch.Look(spots));
            for (int t = 0; t < ticks; t++)
            {
                v.Body.InParentPosition = from += new System.Numerics.Vector3(0f, speed / 60f, 0f); // STAGING: moved as a pilot would
                v.Body.InParentVelocity = new System.Numerics.Vector3(0f, speed, 0f);
                v.Binding.Teleport();
                yield return 0;
                rows.Add(watch.Look(spots));
            }
            float[] first = rows[0], last = rows[^1];
            for (int t = 0; t < rows.Count; t++)
                for (int i = 0; i < spots.Length; i++)
                    if (Math.Max(Math.Min(first[i], last[i]) - rows[t][i], rows[t][i] - Math.Max(first[i], last[i])) is var by && by > worst)
                        (worst, where) = (by, $"{spots[i]}, {t} ticks into {what}: {first[i]:F2}, then {rows[t][i]:F2}, in the end {last[i]:F2}");
        }
        foreach (int x in Go("lifting off", 1.5f, 120)) yield return x;
        bool flew = Light.Within(v) == null && !((StructureSky)Of(v.View, "_lit")).Standing;
        own = rows[^1][Near];
        foreach (int x in Go("setting down", -1.5f, 119)) yield return x;
        foreach (int x in Go("standing again", 0f, 90)) yield return x;
        bool stood = Light.Within(v) is { } lit && Of(v.View, "_lit") == lit;
        Check(flew && stood && own > 0.05f && worst < 0.02f, $"a craft that lifts off goes by its own light ({flew}) and by the world's once it stands again ({stood}), and none of {spots.Length} spots in and on it is darker or lighter on the way than at both ends ({worst:F3} at the most{(where == "" ? "" : ": " + where)})");
        foreach (int x in Gone(v)) yield return x;
    }

    /// <summary>
    /// A landed craft gets up on its legs, comes down onto them, or tips on them about its middle, slower than what counts as flying (<see cref="SkyLight.Stands"/>):
    /// its rooms are lit to who and what is in them as they were, wherever that leaves it.
    /// </summary>
    IEnumerable<int> Creep(Vector3 corner)
    {
        Vessel v = Stand(Room(_game.Zone.Data.Catalogue, door: true), corner + new Vector3(0.2f, 1.5f, 0.4f), (float)_rng.NextDouble() * MathF.Tau, craft: true);
        foreach (int x in Settled(v)) yield return x;
        float[] first = Spots.Select(p => At(v, p)).ToArray();
        (Int3 lo, Int3 hi) = v.Structure.Bounds();
        System.Numerics.Vector3 middle = new System.Numerics.Vector3(lo.X + hi.X, lo.Y + hi.Y, lo.Z + hi.Z) * 0.5f * v.Structure.Grid.CellSize, from = v.ToWorld(middle).ToNumerics();
        Quaternion stood = v.Body.InParentRotation.ToGodot();
        Vector3 about = new Vector3((float)_rng.NextDouble() - 0.5f, 0f, (float)_rng.NextDouble() - 0.5f).Normalized();
        float worst = 0f;
        string where = "";
        // From so high and so far tipped to so high and so far tipped, m and rad, in so many ticks; then still for a second: a change is seen by sooner.
        IEnumerable<int> Ease(string what, float up0, float up1, float tip0, float tip1, int ticks)
        {
            for (int t = 1; t <= ticks + 60; t++)
            {
                float k = Math.Min(1f, t / (float)ticks), rate = t <= ticks ? 60f / ticks : 0f;
                Quaternion tipped = new Quaternion(about, Mathf.Lerp(tip0, tip1, k)) * stood;
                Vector3 arm = tipped * middle.ToGodot(), spin = about * (tip1 - tip0) * rate;
                v.Body.InParentRotation = tipped.ToNumerics(); // STAGING: as its legs would move it
                v.Body.InParentPosition = from + (Vector3.Up * Mathf.Lerp(up0, up1, k) - arm).ToNumerics();
                v.Body.InParentAngularVelocity = spin.ToNumerics();
                v.Body.InParentVelocity = (Vector3.Up * (up1 - up0) * rate + spin.Cross(-arm)).ToNumerics();
                v.Binding.Teleport();
                yield return 0;
            }
            for (int i = 0; i < Spots.Length; i++)
                if (MathF.Abs(At(v, Spots[i]) - first[i]) is var by && by > worst) (worst, where) = (by, $"{Spots[i]}, {what}: {At(v, Spots[i]):F2} for {first[i]:F2}");
            foreach (Vector3 p in Metres(v))
                if (MathF.Abs(Things(v, p) - Mean(v, p)) is var by && by > worst) (worst, where) = (by, $"a thing at {p}, {what}: {Things(v, p):F2} for {Mean(v, p):F2}");
        }
        int slow = (int)(0.9f / GalHack.Physics.VesselController.RiseSpeed * 60f);
        foreach (int x in Ease("up", 0f, 0.9f, 0f, 0f, slow)) yield return x;
        foreach (int x in Ease("down again", 0.9f, 0f, 0f, 0f, slow)) yield return x;
        Check(worst < 0.02f && first[Near] > 0.1f, $"a landed craft that its legs lift 0.9 m and let down again, slower than flying, is lit in its rooms as before to who is there and to what is there ({worst:F3} out at the most: {where})");
        (worst, where) = (0f, "");
        float tip = Mathf.DegToRad(8f);
        foreach (int x in Ease("tipped", 0f, 0f, 0f, tip, 180)) yield return x;
        foreach (int x in Ease("level again", 0f, 0f, tip, 0f, 180)) yield return x;
        int floods = Light.Floods;
        foreach (int x in Ease("a degree", 0f, 0f, 0f, Mathf.DegToRad(1f), 60)) yield return x;
        floods = Light.Floods - floods;
        Check(worst < 0.02f && floods > 0, $"a landed craft that tips 8 degrees about its middle and back, slower than flying, is lit in its rooms as before to who is there and to what is there ({worst:F3} out at the most: {where}), and one that tips a single degree has its light worked out anew ({floods} times)");
        foreach (int x in Gone(v)) yield return x;
    }

    /// <summary>
    /// A craft that hovers and turns on the spot counts as standing (<see cref="SkyLight.Stands"/>) and has its light asked for again and again: a door or a gone block beside it has
    /// its own asked for on the next tick all the same, however few ticks after the craft's that is, and the craft's next only once its last is seen by. In ticks, whatever the worker does.
    /// </summary>
    IEnumerable<int> Beside(Vector3 corner)
    {
        Vessel v = Stand(Room(_game.Zone.Data.Catalogue, door: true), corner + new Vector3(0.2f, 1.5f, 0.4f), (float)_rng.NextDouble() * MathF.Tau, craft: true);
        foreach (int x in Settled(v)) yield return x;
        object flood = ((System.Collections.IEnumerable)Of(Light, "_floods")).Cast<object>().First();
        long Asked() => (long)Of(flood, "Started");
        int Pending() => ((System.Collections.ICollection)Of(flood, "Asked")).Count;
        System.Numerics.Vector3 at = v.Body.InParentPosition;
        Quaternion stood = v.Body.InParentRotation.ToGodot();
        const float Turns = 0.5f;
        float turned = 0f;
        void Turn()
        {
            turned += Turns / 60f;
            v.Body.InParentRotation = (new Quaternion(Vector3.Up, turned) * stood).ToNumerics(); // STAGING: as a pilot would turn it
            v.Body.InParentPosition = at;
            v.Body.InParentAngularVelocity = new System.Numerics.Vector3(0f, Turns, 0f);
            v.Body.InParentVelocity = default;
            v.Binding.Teleport();
        }
        IEnumerable<int> Till(Func<bool> done, int most) { for (int t = 0; t < most && !done(); t++) { Turn(); yield return 0; } }
        // Alone: how often it asks.
        const int Watched = 360;
        int asks = 0, behind = 0;
        string open = "";
        // STAGING: two asked for by us right before, the second while the first is under way. The count begins once neither is: it is of the craft's own.
        Light.Touch();
        for (int t = 0; t < 60 && Pending() == 0; t++) yield return 0;
        Light.Touch();
        foreach (int x in Rested()) yield return x;
        long last = Asked(), begun = _game.Zone.Tick;
        for (int t = 0; t < Watched; t++)
        {
            Turn();
            yield return 0;
            if (Asked() == last) continue;
            last = Asked();
            asks++;
            if (Pending() < 2) continue;
            behind = Math.Max(behind, Pending() - 1);
            open += $"; asked at {last - begun}, under way with it {string.Join(" and ", ((System.Collections.IEnumerable)Of(flood, "Asked")).Cast<object>().SkipLast(1).Select(a => (long)Of(a, "SeenOn") - SkyLight.SeenLead - begun))} (ticks from the count's start)";
        }
        // A change so many ticks after an ask of the craft's own, as many as a change after another change waits.
        const int Behind = SkyLight.SeenLead / 2;
        long latest = 0;
        int tried = 0;
        string when = "";
        for (int k = 0; k < Behind; k++)
        {
            foreach (int x in Till(() => Pending() == 0, 240)) yield return x;
            long before = Asked();
            foreach (int x in Till(() => Asked() != before, 240)) yield return x;
            long own = Asked();
            if (own == before) continue;
            for (int t = 0; t < k; t++) { Turn(); yield return 0; }
            if (Asked() != own) continue;
            long now = _game.Zone.Tick;
            if (k % 2 == 0) Light.DoorMoves(); else Light.Touch();
            foreach (int x in Till(() => Asked() != own, 60)) yield return x;
            long wait = Asked() == own ? 60 : Asked() - now;
            tried++;
            if (wait > latest) (latest, when) = (wait, $"{(k % 2 == 0 ? "a door" : "a block")}, {k} ticks after the craft's ask");
        }
        Check(tried == Behind && latest <= 1 && asks is > 0 and <= Watched / SkyLight.SeenLead && behind == 0,
            $"a change beside a craft that turns on the spot is asked for on the next tick, not queued behind the craft's own ask ({latest} ticks after at the latest: {when}; {tried} of {Behind} tried), and the craft asks only once its last is seen by ({asks} asks in {Watched} ticks, {behind} still under way at one{open})");
        foreach (int x in Gone(v)) yield return x;
    }

    /// <summary>A bay fifteen wide, eight high and seventeen deep inside, its whole z = -2 end open.</summary>
    static Structure Hall(Catalogue cat)
    {
        var s = new Structure(cat) { Name = "Bay", Mode = CoreMode.Base };
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        for (int x = -8; x <= 8; x++) for (int y = 0; y <= 9; y++) for (int z = -2; z <= 15; z++)
            if (Math.Abs(x) == 8 || y is 0 or 9 || z == 15) s.Set(new Int3(x, y, z), plate);
        s.SetCore(new Int3(0, 10, 15), Building.Make(s, cat.CoreType), Claim.Sleepers);
        s.DirtyChunks.Clear();
        return s;
    }

    /// <summary>
    /// A craft that stands in another structure's open bay is that one's: its node is in that one's space, by that one's metres. Its light is of where it is in the world all the same:
    /// what the same room has, fixed at that very place in that bay; and so once the bay has been moved and has stopped again.
    /// </summary>
    IEnumerable<int> InBay(Vector3 corner)
    {
        SurfaceZone zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        foreach (int x in Playthrough.ClearPad(zone, corner, Hall(cat))) yield return x;
        float turn = (float)_rng.NextDouble() * MathF.Tau, ground = corner.Y;
        for (int x = -18; x <= 18; x += 2) for (int z = -18; z <= 18; z += 2) ground = Math.Max(ground, zone.Grounds.NaturalAt(corner.X + x, corner.Z + z).Y);
        Vessel bay = Stand(Hall(cat), new Vector3(corner.X + 0.3f, ground + 1f, corner.Z + 0.6f), turn);
        var place = new System.Numerics.Vector3(0.2f, 1.02f, 2f);
        Vessel v = Stand(Room(cat, door: true), bay.ToWorld(place), turn + 0.1f, craft: true);
        v.Controller.PlaceLanded(v.Body, bay.Body.WorldPoint(place), GalHack.Physics.MathX.Heading(v.Body.WorldRotation));
        v.Binding.Teleport();
        for (int i = 0; i < 300 && !(v.Body.Frame == bay.Body && v.Controller.Frozen); i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        foreach (int x in Settled(v, must: false)) yield return x;
        // As it stands there, and once the bay has been moved, turned and has stopped again, the craft in it.
        var stood = new List<(Transform3D At, float[] There, float Things, bool Lit)>();
        foreach (bool moved in new[] { false, true })
        {
            if (moved)
            {
                bay.Body.InParentPosition += new System.Numerics.Vector3(3.4f, 0f, -2.7f);
                bay.Body.InParentRotation = new Basis(Vector3.Up, turn + 0.5f).GetRotationQuaternion().ToNumerics();
                bay.Binding.Teleport();
                foreach (int x in Settled(v, must: false)) yield return x;
            }
            Transform3D at = GodotMath.WorldTransformOf(v.Body);
            float apart = v.Node.GlobalPosition.DistanceTo(at.Origin);
            if (v.Body.Frame != bay.Body || !v.Controller.Frozen || apart < 10f || moved && at.Origin.DistanceTo(stood[0].At.Origin) < 1f)
                Fail($"set-up: the craft doesn't stand in the bay as its own{(moved ? ", moved with it" : "")} (held by {v.Body.Frame?.ToString() ?? "nobody"}, landed {v.Controller.Frozen}, its node {apart:F0} m from its place in the world)");
            bool lit = Light.Within(v) != null;
            stood.Add((at, Spots.Select(p => At(v, p)).ToArray(), lit ? Metres(v).Max(p => MathF.Abs(Things(v, p) - Mean(v, p))) : 1f, lit));
        }
        foreach (int x in Gone(v)) yield return x;
        // (The bay where it is now, then where it was.)
        for (int k = 1; k >= 0; k--)
        {
            var (at, there, things, lit) = stood[k];
            if (k == 0)
            {
                bay.Body.InParentPosition -= new System.Numerics.Vector3(3.4f, 0f, -2.7f);
                bay.Body.InParentRotation = new Basis(Vector3.Up, turn).GetRotationQuaternion().ToNumerics();
                bay.Binding.Teleport();
            }
            Vessel same = Stand(Room(cat, door: true), at.Origin, turn + 0.1f);
            same.Body.InParentRotation = at.Basis.GetRotationQuaternion().ToNumerics();
            same.Binding.Teleport();
            foreach (int x in Settled(same)) yield return x;
            float[] still = Spots.Select(p => At(same, p)).ToArray();
            int worst = Enumerable.Range(0, Spots.Length).MaxBy(i => MathF.Abs(there[i] - still[i]));
            float off = MathF.Abs(there[worst] - still[worst]);
            Check(lit && off < 0.02f && things < 0.02f && still[Near] > 0.1f,
                $"a craft standing in another structure's open bay{(k == 1 ? ", moved and turned with it," : "")} has the light of where it really is ({(lit ? "" : "NONE OF ITS OWN; ")}{off:F3} out at the most from the same room fixed there: {Spots[worst]}, {there[worst]:F2} for {still[worst]:F2}; what is in it {things:F3} off its walls)");
            foreach (int x in Gone(same)) yield return x;
        }
        foreach (int x in Gone(bay)) yield return x;
    }

    // ---- Once for each change --------------------------------------------------------------------------

    /// <summary>
    /// The light is worked out once for each change and not at all for none, and what a structure keeps from the last time, lit from the same, is to the
    /// byte what it is worked out anew from nothing: a door each way, a block gone, a force field down, a structure past its reach, the sleeper gone on.
    /// </summary>
    IEnumerable<int> Kept(Vector3 corner)
    {
        SurfaceZone zone = _game.Zone;
        Catalogue cat = zone.Data.Catalogue;
        // (Past where the doors look for a sleeper, who would have the game shut what is opened here.)
        FieldRig rig = FieldRig.Build(_game, zone.Grounds.NaturalAt(corner.X, corner.Z + 4f));
        Vessel v = rig.Room;
        Structure s = v.Structure;
        Int3 hole = new(3, 5, 4);
        var field = new ForceField(FieldRig.OpeningMin, FieldRig.OpeningMax, 2, "force-field-t1") { Strength = 1e6f };
        for (int i = 0; i < 4; i++) Building.Place(s, field.Corner(i), Building.Make(s, ForceFields.Emitter(cat), null, field.CornerRot(i)), Claim.None);
        s.Fields.Add(field);
        v.ApplyEdits();
        for (int i = 0; i < 300 && !field.Holding; i++) yield return 0;
        if (!field.Holding) { Fail("set-up: the field doesn't hold"); yield break; }
        foreach (int x in Settled(v)) yield return x;
        Vessel far = Stand(Room(cat, door: true), zone.Grounds.NaturalAt(corner.X + SkyField.SizeX, corner.Z), 0.3f);
        object flood = ((System.Collections.IEnumerable)Of(Light, "_floods")).Cast<object>().First();
        byte[] Lit() => new[] { "_open", "_shown", "_air" }.SelectMany(n => (byte[])Of(Light.Within(v), n)).ToArray();
        Block plate = Building.Make(s, cat.Type("iron-plated"));
        Vector3 stood = _game.Survivor.WorldFeet;
        var wrong = new List<string>();
        var said = new List<string>();
        int keeps = 0;
        foreach (var (what, change, floods, lets) in new (string, Action, int, bool)[]
        {
            ("nothing", () => { }, 0, false),
            ("a door opened", () => zone.Doors.Use(v, FieldRig.Door), 1, true),
            ("the door shut", () => zone.Doors.Use(v, FieldRig.Door), 1, true),
            ("a block gone from the roof", () => { s.Set(hole, default); v.ApplyEdits(); }, 1, true),
            ("the block back", () => { s.Set(hole, plate); v.ApplyEdits(); }, 1, true),
            ("a force field down", () => { field.Take(1e9f, 600f); s.AirChanged(); }, 1, true),
            ("a structure past its reach changed", () => { far.Structure.Set(far.Structure.Blocks().First().pos, default); far.ApplyEdits(); }, 0, false),
            ("the sleeper gone on 7 m", () => _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(stood.X + 7f, stood.Z) + Vector3.Up * 0.2f).ToNumerics()), 1, false),
        })
        {
            foreach (int x in _drive.Wait(70)) yield return x;
            foreach (int x in Rested()) yield return x;
            byte[] was = Lit();
            StructureSky before = Light.Within(v);
            int from = Light.Floods;
            change();
            foreach (int x in _drive.Wait(100)) yield return x; // (a field the leaves have done moving, the next look come round)
            foreach (int x in Rested()) yield return x;
            int worked = Light.Floods - from;
            byte[] now = Lit();
            bool changed = !now.AsSpan().SequenceEqual(was), kept = Light.Within(v) == before;
            if (kept && worked > 0) keeps++;
            flood.GetType().GetField("Lit", Any).SetValue(flood, new Dictionary<Vessel, StructureSky>()); // from nothing
            from = Light.Floods;
            Light.Touch();
            foreach (int x in Rested()) yield return x;
            bool same = now.AsSpan().SequenceEqual(Lit()), anew = Light.Within(v) != before;
            if (changed != lets || worked != floods || !same || !anew) wrong.Add(what);
            said.Add($"{what}: {worked} worked out, its light {(kept ? "kept" : "new")}{(changed ? " and another" : "")}, {(!anew ? "NEVER worked out anew" : same ? "as anew" : "NOT as anew")}");
        }
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(stood.X, stood.Z) + Vector3.Up * 0.2f).ToNumerics());
        Check(wrong.Count == 0 && keeps > 0, $"the light is worked out once for each change and not for none, and what a room keeps is what it would be anew (wrong: {(wrong.Count == 0 ? "none" : string.Join("; ", wrong))} | {string.Join(" | ", said)})");
        // Its worker late and several ticks to a frame (a loaded machine): whoever waits till it rests sees by the new light, not the one before.
        int stale = 0;
        for (int i = 0; i < 3; i++)
        {
            foreach (int x in Rested()) yield return x;
            StructureSky before = Light.Within(v);
            flood.GetType().GetField("Lit", Any).SetValue(flood, new Dictionary<Vessel, StructureSky>());
            Light.Held = () => System.Threading.Thread.Sleep(1600);
            Light.Touch();
            for (int t = 0; t < 600 && !Light.Rests; t++)
            {
                OS.DelayMsec(50);
                yield return 0;
            }
            Light.Held = null;
            if (Light.Within(v) == before) stale++;
            foreach (int x in _drive.Wait(10)) yield return x;
        }
        Check(stale == 0, $"the light rests only once its picture is shown, its worker late and several ticks to a frame ({stale} of 3 times it said so before)");
        foreach (int x in Gone(v, far)) yield return x;
    }

    /// <summary>STAGING: one structure's own light made to throw part way, its buffers spoilt: it is reported, costs no other structure its light, and that one is lit again at its next change.</summary>
    IEnumerable<int> Thrown(Vector3 corner)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        const string told = "the daylight in its rooms";
        Vessel first = Stand(Room(cat, door: true), corner, 0.3f), other = Stand(Room(cat, door: true), corner + new Vector3(16f, 0f, 0f), 0.3f);
        foreach (int x in Settled(first)) yield return x;
        object flood = ((System.Collections.IEnumerable)Of(Light, "_floods")).Cast<object>().First();
        float Off(Vessel v, float[] was) => Light.Within(v) == null ? 1f : Spots.Select((p, i) => MathF.Abs(At(v, p) - was[i])).Max();
        float[] one = Spots.Select(p => At(first, p)).ToArray(), two = Spots.Select(p => At(other, p)).ToArray();
        for (int i = 0; i < 600 && ((System.Collections.ICollection)Of(flood, "Asked")).Count > 0; i++) yield return 0;
        // (The biggest standing in the field comes first, so it is the one that throws: the sleeper's bunker, where that is near.)
        List<Vessel> lit = _game.Zone.Vessels.Where(v => Light.Within(v) != null).ToList();
        List<Vessel> Out() => lit.Where(v => Light.Within(v) == null).ToList();
        Checks.Plant(told);
        object day = Of(flood, "Inside");
        day.GetType().GetField("_found", Any).SetValue(day, Array.Empty<int>());
        flood.GetType().GetField("Lit", Any).SetValue(flood, new Dictionary<Vessel, StructureSky>()); // (none kept: each is worked out)
        int floods = Light.Floods;
        Light.Touch();
        for (int i = 0; i < 300 && Light.Floods == floods; i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        Vessel left = Out().Count == 1 ? Out()[0] : null;
        float kept = new[] { (first, one), (other, two) }.Where(r => r.Item1 != left).Max(r => Off(r.Item1, r.Item2));
        Light.Touch();
        for (int i = 0; i < 300 && Out().Count > 0; i++) yield return 0;
        foreach (int x in _drive.Wait(30)) yield return x;
        float back = Math.Max(Off(first, one), Off(other, two));
        int heard = Checks.Planted.Count(l => l.Contains(told));
        Check(heard == 1 && left != null && kept < 0.001f && Out().Count == 0 && back < 0.001f && one[Near] > 0.1f,
            $"a structure's daylight that throws is reported ({heard} time), that one alone of {lit.Count} is left out ({left?.Name ?? "none or more"}), the rest lit all the same (off by {kept:F3}), and the next time it is lit again (off by {back:F3})");
        foreach (int x in Gone(first, other)) yield return x;
    }

    IEnumerable<int> Scenario()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        var play = new Playthrough(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        SurfaceZone zone = _game.Zone;
        zone.Weather.Bridge.Calm = true;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        zone.Game.ClockScale = 0;
        Harness.TimeOfDay(zone, Staging.HighSun(_game));
        zone.Sky.Apply();
        Vector3 ground = play.FlatSpot(_game.Start, 70f, span: 24f);
        _game.Survivor.PlaceOutside((zone.Grounds.NaturalAt(ground.X, ground.Z - 16f) + Vector3.Up * 0.2f).ToNumerics());
        foreach (int x in _drive.UntilSettled(60)) yield return x;
        var corner = new Vector3(MathF.Round(ground.X), ground.Y + 1.5f, MathF.Round(ground.Z));

        // (The spot is clear of trees for five metres, and a craft's room reaches further: stood in a crown it is shoved, or can't rise.)
        foreach (int x in Playthrough.ClearPad(zone, corner, Room(zone.Data.Catalogue, door: true))) yield return x;
        var (loading, missed) = (Light.WorstFloodMs, Light.Late);
        foreach (int x in Anywhere(corner)) yield return x;
        foreach (int x in Touching(corner)) yield return x;
        foreach (int x in Closed(corner)) yield return x;
        foreach (int x in Foot(corner)) yield return x;
        foreach (int x in FootAnyWay(corner)) yield return x;
        foreach (int x in LiftOff(corner)) yield return x;
        foreach (int x in Creep(corner)) yield return x;
        foreach (int x in Beside(corner)) yield return x;
        foreach (int x in InBay(corner)) yield return x;
        foreach (int x in Thrown(corner)) yield return x;
        foreach (int x in Kept(corner)) yield return x;
        foreach (int x in Sunk(ground)) yield return x;
        GD.Print($"  worst: flood {Light.WorstFloodMs:F1} ms on its worker, upload {Light.WorstUploadMs:F2} ms, {Light.Late} late (till the first room stood: {loading:F1} ms, {missed} late)");
    }
}
