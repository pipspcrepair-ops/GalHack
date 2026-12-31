using GalHack.Physics.Engine;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using GalHack.Structures;
using Godot;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using WeatherKind = Weather.Model.WeatherKind;
using TInt3 = TerrainDigging.Terrain.Int3;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// Dark is dark, on a fresh world: with no light source a sealed room and the depths of a cave read
/// next to nothing at noon and at midnight alike, a lamp lifts them, light rises toward a cave mouth,
/// the open sky still lights the open ground by day and by night, digging lets it in, and a worker of its
/// that throws is reported and stops nothing, as one held up does.
///
/// Run: .\tools\test.ps1 -Project prototypes/slice -Scene res://tests/DarkTest.tscn
/// </summary>
public partial class DarkTest : Node
{
    const int WatchdogMinutes = 10;
    const float NearZero = 0.01f;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    Game.Game _game;
    Driver _drive;

    public override void _Ready()
    {
        GalHack.Testing.Backstop.Limit(WatchdogMinutes);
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

    /// <summary>Stands the survivor at a spot and waits for the field to be built round it.</summary>
    IEnumerable<int> StandAt(Vector3 feet)
    {
        _game.Survivor.PlaceOutside(feet.ToNumerics());
        foreach (int x in _drive.UntilSettled()) yield return x;
        foreach (int x in Refreshed()) yield return x;
    }

    /// <summary>The longest the sky's light may take to come anew, s: a full machine's workers have taken over five for one job.</summary>
    const double MostLate = 60;

    /// <summary>Waits till creatures see by a field asked for after now (two may be asked for already), however late a busy machine brings it: what is judged by the one from before says nothing.</summary>
    IEnumerable<int> Refreshed()
    {
        int floods = Light.Floods;
        var waited = Stopwatch.StartNew();
        while (Light.Floods < floods + 3)
        {
            if (waited.Elapsed.TotalSeconds > MostLate) throw new InvalidOperationException($"SET-UP MISS: the sky's light came anew {Light.Floods - floods} times of 3 in {MostLate:F0} s");
            Light.Touch();
            yield return 0;
        }
    }

    /// <summary>
    /// A worker of the sky light's that throws is reported, once, and the next one runs: first a sleeper's flood, a buffer it keeps between
    /// runs spoiled, then the job for the land under the wider view. The light at the spots is after it what it was before.
    /// </summary>
    IEnumerable<int> Thrown(params Vector3[] spots)
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        const string flooding = "the sky light", land = "the land under the sky light";
        static int Heard(string told) => Checks.Planted.Count(l => l.Contains(told));
        float[] was = spots.Select(Light.Openness).ToArray();
        object flood = ((System.Collections.IEnumerable)typeof(SkyLight).GetField("_floods", Any).GetValue(Light)).Cast<object>().First();
        System.Reflection.FieldInfo Of(string name) => flood.GetType().GetField(name, Any);
        bool Asked() => ((System.Collections.ICollection)Of("Asked").GetValue(flood)).Count > 0;
        for (int i = 0; i < 600 && Asked(); i++) yield return 0;
        if (Asked()) { Fail("set-up: the sleeper's flood never rests"); yield break; }
        Checks.Plant(flooding);
        object day = Of("Day").GetValue(flood);
        day.GetType().GetField("_found", Any).SetValue(day, Array.Empty<int>());
        for (int i = 0; i < 240 && Heard(flooding) == 0; i++) { Light.Touch(); yield return 0; }
        int floods = Light.Floods;
        foreach (int x in Refreshed()) yield return x;
        float off = spots.Select((p, i) => MathF.Abs(Light.Openness(p) - was[i])).Max();
        Check(Heard(flooding) == 1 && Light.Floods >= floods + 2 && off < 0.001f && was.Max() > 0.1f,
            $"a sleeper's flood that throws is reported ({Heard(flooding)} time) and the next ones run ({Light.Floods - floods}), the light as it was (off by {off:F3} of {was.Max():F2})");

        System.Reflection.FieldInfo Land(string name) => typeof(SkyLight).GetField(name, Any);
        for (int i = 0; i < 1800 && Land("_groundJob").GetValue(Light) != null; i++) yield return 0;
        if (Land("_groundJob").GetValue(Light) != null) { Fail("set-up: the land's heights are never done"); yield break; }
        Checks.Plant(land);
        Land("_groundJob").SetValue(Light, System.Threading.Tasks.Task.FromException<(float[] Heights, float X, float Z)>(new InvalidOperationException("a planted job that throws")));
        foreach (int x in _drive.Wait(20)) yield return x;
        // Asked for again as if the sleeper had gone far: its rectangle is shown once the next one is done.
        Land("_groundRect").SetValue(Light, Vector4.Zero);
        Land("_groundX").SetValue(Light, 1e9f);
        bool Shown() => (Vector4)Land("_groundRect").GetValue(Light) != Vector4.Zero;
        for (int i = 0; i < 1800 && !Shown(); i++) yield return 0;
        Check(Heard(land) == 1 && Shown(), $"a job for the land under it that throws is reported ({Heard(land)} time), and the next one is shown ({Shown()})");
    }

    /// <summary>
    /// Past the sky light's field a coarse map of the land says what is buried (the shader's own sum, <see cref="SkyLit"/>): no open ground is by it, a cliff's
    /// foot either, and what is far under the land all round is.
    /// </summary>
    IEnumerable<int> FarLand()
    {
        for (int i = 0; i < 1800 && FarMap.Waits(Light); i++) yield return 0;
        if (FarMap.Waits(Light)) { Fail("set-up: the land's heights are never done"); yield break; }
        var far = new FarMap(Light);
        Vector4 rect = far.Rect;
        float Open(float x, float y, float z) => far.Open(new Vector3(x, y, z));
        var land = _game.Zone.Planet.Terrain;
        int spots = 0, cliffs = 0, black = 0, deep = 0, shown = 0;
        (float Open, Vector3 At) worst = (1f, default);
        for (float x = rect.X + 20.3f; x < rect.X + rect.Z - 20f; x += 6.7f)
            for (float z = rect.Y + 20.3f; z < rect.Y + rect.W - 20f; z += 6.7f)
            {
                float y = land.Natural(x, z), least = y, most = y;
                for (int k = 0; k < 8; k++)
                    foreach (float off in new[] { 8f, 16f, 23f })
                    {
                        float near = land.Natural(x + MathF.Cos(k * MathF.Tau / 8f) * off, z + MathF.Sin(k * MathF.Tau / 8f) * off);
                        (least, most) = (MathF.Min(least, near), off < 20f ? MathF.Max(most, near) : most);
                    }
                spots++;
                if (most - y > 12f) cliffs++;
                float open = Open(x, y + 1f, z);
                if (open < 0.5f) black++;
                if (open < worst.Open) worst = (open, new Vector3(x, y, z));
                deep++;
                if (Open(x, least - 14f, z) > 0.1f) shown++;
            }
        Check(black == 0 && spots > 10000, $"no open ground reads as buried by the far map of the land ({black} of {spots}, {cliffs} of them by a rise of over 12 m; {worst.Open:F2} the least, at {worst.At})");
        Check(shown * 100 < deep, $"and what is 14 m under all the land about it does ({shown} of {deep} don't)");
    }

    /// <summary>No field is left on its way: one asked for before a change comes as soon as its worker is done, late on a busy machine, and is taken for the change's own.</summary>
    IEnumerable<int> Rested(string before)
    {
        for (int i = 0; i < 600 && !Light.Rests; i++) yield return 0;
        if (!Light.Rests) Fail($"set-up: the sky's light never rests before {before}");
    }

    /// <summary>A door's field is held back from the picture for its leaves, however soon it is ready: the light doesn't run ahead of them.</summary>
    IEnumerable<int> DoorHeld()
    {
        foreach (int x in Refreshed()) yield return x;
        foreach (int x in Rested("the door moves")) yield return x;
        SkyField was = Light.Field;
        Light.DoorMoves();
        int ticks = 0;
        for (; ticks < 240 && Light.Field == was; ticks++) yield return 0;
        Check(Light.Field != was && ticks >= SkyLight.DoorLead, $"the light of a door that moves is drawn no sooner than {SkyLight.DoorLead} ticks after it began to ({(Light.Field == was ? "never" : ticks)})");
    }

    /// <summary>
    /// A field held up on its worker past the tick creatures should have had it (PLANNING, 23 Dec: nothing waits, they keep the old one, and
    /// it is counted): the ticks go on while it is held, with the light as it was, and it is taken once it is let go.
    /// </summary>
    IEnumerable<int> HeldUp(params Vector3[] spots)
    {
        foreach (int x in Refreshed()) yield return x;
        foreach (int x in _drive.Wait(SkyLight.SeenLead * 2)) yield return x; // (none asked for is on its way)
        float[] was = spots.Select(Light.Openness).ToArray();
        int late = Light.Late, floods = Light.Floods, ticks = 0, over = 0;
        using var let = new System.Threading.ManualResetEventSlim();
        const int Most = 5000; // ms: a game that waited for the worker still comes to its end
        Light.Held = () => { if (!let.Wait(Most)) System.Threading.Interlocked.Increment(ref over); };
        Light.Touch();
        for (; ticks < SkyLight.SeenLead + 30; ticks++) yield return 0;
        int counted = Light.Late - late, seen = Light.Floods - floods;
        float off = spots.Select((p, i) => MathF.Abs(Light.Openness(p) - was[i])).Max();
        bool held = System.Threading.Volatile.Read(ref over) == 0;
        Light.Held = null;
        let.Set();
        for (int i = 0; i < 240 && Light.Floods == floods; i++) yield return 0;
        Check(held && counted == 1 && seen == 0 && off == 0f && Light.Floods > floods && Light.WorstLate > 0,
            $"no tick waits for a field held up on its worker: {ticks} went by {(held ? "while it was held" : "only as it was let go")}, {counted} counted late, {seen} taken meanwhile, the light as it was (off by {off:F3}), and it is taken once done ({Light.Floods - floods}, {Light.WorstLate} ticks behind)");
        foreach (int x in Refreshed()) yield return x; // (none held is left to use the event)
    }

    float At(Vector3 p, double time)
    {
        Harness.TimeOfDay(_game.Zone, time);
        _game.Zone.Sky.Apply();
        return Light.LightAt(p);
    }

    /// <summary>
    /// A wall under the open sky is lit at its foot and in its corner as it is higher up, whether its blocks stand on the light's own metres or
    /// half a metre off them: the solid cells beside it are no dark of its own.
    /// </summary>
    IEnumerable<int> WallFoot(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        // A slab with two walls on it that meet in a corner, 4 m high.
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Foot\"\ngrid 1m\nmode base\ngravity off\nblock -6..6 0 -6..6 iron-plated\n"
            + "block -6..6 1..4 -6 iron-plated\nblock -6 1..4 -5..6 iron-plated\nblock 5 1 5 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the walls' blueprint doesn't load: {string.Join("; ", errors)}");
        float top = float.MinValue;
        var at = new Vector3(outside.X - 34f, 0f, outside.Z);
        for (int x = -9; x <= 9; x += 3) for (int z = -9; z <= 9; z += 3) top = MathF.Max(top, zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y);
        foreach (float off in new[] { 0f, 0.5f })
        {
            // Its blocks' middles in the middles of the light's cells, or on the lines between them.
            var set = new Vector3(MathF.Floor(at.X) + 0.5f + off, MathF.Floor(top) + 2.5f + off, MathF.Floor(at.Z) + 0.5f + off);
            Vessel walls = Vessel.SpawnBase(zone, TestRows.Ours(s), set.ToNumerics(), 0f);
            foreach (int x in Refreshed()) yield return x;
            Vector3 origin = walls.ToWorld(System.Numerics.Vector3.Zero), o = walls.ToWorld(s.CentreOf(new Int3(0, 0, 0), s.Get(new Int3(0, 0, 0)))) - origin;
            float slab = o.Y + 0.5f, wall = o.Z - 5.5f, side = o.X - 5.5f; // the slab's top, the two walls' faces
            float open = Light.Field.Facing(origin + new Vector3(o.X + 2f, slab + 3f, wall), Vector3.Back), least = 1f, corner = 1f;
            // From the slab's top (off the grid: from the light's next metre) up the wall, along the slab from its foot, and up the corner.
            for (float d = off == 0f ? 0.05f : 0.55f; d < 2f; d += 0.1f)
            {
                least = MathF.Min(least, Light.Field.Facing(origin + new Vector3(o.X + 2f, slab + d, wall), Vector3.Back));
                least = MathF.Min(least, Light.Field.Facing(origin + new Vector3(o.X + 2f, slab, wall + d), Vector3.Up));
                corner = MathF.Min(corner, Light.Field.Facing(origin + new Vector3(side + d, slab + 2f, wall), Vector3.Back));
            }
            string how = off == 0f ? "on the light's metres" : "half a metre off them";
            Check(open > 0.2f && least > open * 0.5f && corner > open * 0.5f, $"a wall {how} is lit at its foot and its corner under the open sky ({open:F2} high up, {least:F2} the least at its foot, {corner:F2} in its corner)");
            zone.Remove(walls);
            foreach (int x in Refreshed()) yield return x;
        }
    }

    /// <summary>
    /// In a room the sky lights through one side, floor and walls are as lit where they meet as they are out in the room: no black edge there, and no
    /// bright one either.
    /// </summary>
    IEnumerable<int> LitRoom(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        // 11 m across, 12 m deep and 4 m high, its front open.
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Lit room\"\ngrid 1m\nmode base\ngravity off\nblock -6..6 0 -6..6 iron-plated\n"
            + "block -6..6 5 -6..6 iron-plated\nblock -6 1..4 -6..6 iron-plated\nblock 6 1..4 -6..6 iron-plated\nblock -5..5 1..4 6 iron-plated\nblock 5 1 5 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the lit room's blueprint doesn't load: {string.Join("; ", errors)}");
        float top = float.MinValue;
        var at = new Vector3(outside.X - 34f, 0f, outside.Z);
        for (int x = -9; x <= 9; x += 3) for (int z = -9; z <= 9; z += 3) top = MathF.Max(top, zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y);
        foreach (float off in new[] { 0f, 0.5f })
        {
            var set = new Vector3(MathF.Floor(at.X) + 0.5f + off, MathF.Floor(top) + 2.5f + off, MathF.Floor(at.Z) + 0.5f + off);
            Vessel hall = Vessel.SpawnBase(zone, TestRows.Ours(s), set.ToNumerics(), 0f);
            foreach (int x in Refreshed()) yield return x;
            Vector3 o = hall.ToWorld(s.CentreOf(new Int3(0, 0, 0), s.Get(new Int3(0, 0, 0))));
            float floor = o.Y + 0.5f, side = o.X - 5.5f, near = off == 0f ? 0.05f : 0.55f, least = float.MaxValue, most = 0f, lit = 1f;
            // Three places from the front to the back: the floor by the wall against the floor 1.5 m off it, and the wall by the floor against the wall 1.5 m up.
            foreach (float z in new[] { -3f, 0f, 3f })
            {
                float ground = Light.Field.Facing(new Vector3(side + 1.5f, floor, o.Z + z), Vector3.Up), face = Light.Field.Facing(new Vector3(side, floor + 1.5f, o.Z + z), Vector3.Right);
                lit = MathF.Min(lit, MathF.Min(ground, face));
                foreach (float part in new[] { Light.Field.Facing(new Vector3(side + near, floor, o.Z + z), Vector3.Up) / ground, Light.Field.Facing(new Vector3(side, floor + near, o.Z + z), Vector3.Right) / face })
                    (least, most) = (MathF.Min(least, part), MathF.Max(most, part));
            }
            string how = off == 0f ? "on the light's metres" : "half a metre off them";
            Check(lit > 0.01f && least > 0.5f && most < 1.5f, $"in a room {how}, lit by its open front, floor and wall are as lit where they meet as out in the room ({least:F2} to {most:F2} of it; {lit:F2} the darkest of those)");
            zone.Remove(hall);
            foreach (int x in Refreshed()) yield return x;
        }
    }

    /// <summary>
    /// What is held or stands close under a roof or to a wall, facing it, is as lit as it is a metre and a half off: whatever is behind that wall, rock's own black
    /// or the day outside. And it gets there with no step: moved to it a centimetre at a time, its light never changes by a tenth at once.
    /// </summary>
    IEnumerable<int> CloseTo(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        // 11 m across, 12 m deep and 4 m high, its front open; its roof and one side two blocks thick, its back and its other side one.
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Close to\"\ngrid 1m\nmode base\ngravity off\nblock -7..6 0 -6..6 iron-plated\n"
            + "block -7..6 5..6 -6..6 iron-plated\nblock -7..-6 1..4 -6..6 iron-plated\nblock 6 1..4 -6..6 iron-plated\nblock -5..5 1..4 6 iron-plated\nblock 5 1 5 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the room's blueprint doesn't load: {string.Join("; ", errors)}");
        foreach (int x in Set(s, outside, 0f, 0f)) yield return x;
        Vessel hall = _set;
        Vector3 At(float x, float y, float z) => hall.ToWorld(new System.Numerics.Vector3(x, y, z));
        foreach (var (what, wall, to) in new[]
        {
            ("under a roof two blocks thick", new Vector3(1.3f, 4.5f, -1.2f), Vector3.Up), ("by a wall two blocks thick", new Vector3(-5.5f, 2.3f, -1.2f), Vector3.Left),
            ("by a wall one block thick, the day behind it", new Vector3(5.5f, 2.3f, -1.2f), Vector3.Right), ("by the back wall, the day behind it", new Vector3(1.3f, 2.3f, 5.5f), Vector3.Back),
        })
        {
            float off = 0f, least = float.MaxValue, most = 0f, step = 0f, last = -1f;
            for (int cm = 150; cm >= 1; cm--)
            {
                Vector3 p = wall - to * (cm * 0.01f);
                float lit = Light.Field.Facing(At(p.X, p.Y, p.Z), (At(p.X + to.X, p.Y + to.Y, p.Z + to.Z) - At(p.X, p.Y, p.Z)).Normalized());
                if (cm == 150) off = lit;
                (least, most) = (MathF.Min(least, lit), MathF.Max(most, lit));
                if (last >= 0f) step = MathF.Max(step, MathF.Abs(lit - last));
                last = lit;
            }
            Check(off > 0.005f && least > off * 0.4f && most < off * 2.5f, $"a thing close {what} is as lit as a metre and a half off it ({off:F3} there, {least:F3} to {most:F3} on the way to it)");
            Check(step < off * 0.1f, $"and nothing jumps as it is moved there {what} ({step:F4} the most in a centimetre, {off:F3} off it)");
        }
        zone.Remove(hall);
        foreach (int x in Refreshed()) yield return x;
    }

    /// <summary>How lit a surface is, and how lit it would be by the air a metre out alone, wherever that is (the rule before T7.34a).</summary>
    (float Lit, float Metre) Both(Vector3 p, Vector3 n)
    {
        var (light, air) = Light.Field.Says(p + n, n);
        float metre = air > 0.02f ? Math.Clamp(light / air, 0f, 1f) : 0f;
        return (Light.Field.Facing(p, n), metre * metre);
    }

    /// <summary>What one closed room, or all of them at one angle, shows: by the rule, and by the air a metre out alone.</summary>
    struct Told
    {
        public int Walls, Door, Shown, MetreShown, ByDoor, MetreByDoor, Corner, MetreCorner, Along, MetreAlong;
        public float Step;
        public void Add(in Told t)
        {
            (Walls, Door, Shown, MetreShown) = (Walls + t.Walls, Door + t.Door, Shown + t.Shown, MetreShown + t.MetreShown);
            (ByDoor, MetreByDoor, Corner, MetreCorner) = (ByDoor + t.ByDoor, MetreByDoor + t.MetreByDoor, Corner + t.Corner, MetreCorner + t.MetreCorner);
            (Along, MetreAlong, Step) = (Along + t.Along, MetreAlong + t.MetreAlong, MathF.Max(Step, t.Step));
        }
    }

    /// <summary>
    /// A closed room of walls one block thick with a shut door in one, the day outside, stood 16 ways on the light's metres at each angle: how much of a thing
    /// close to a wall or the door shows daylight to a head in the room, and how its light changes a centimetre at a time along that wall. A surface shows it
    /// over 0.02 of full light, which draws a grey thing at 14 of 255 by a bright day. All 16 together, against the air a metre out alone on the same spots,
    /// since one way of standing decides nothing. Not "none": the light is kept by the metre, so by a wall one block thick or a door that stands across its
    /// cells it can't always tell the one side from the other, nor go without a step where a surface's own spot has next to no air (T7.34a, the doors and corners' own row).
    /// </summary>
    IEnumerable<int> ThinRoom(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Thin room\"\ngrid 1m\nmode base\ngravity off\nblock -3..3 0 -4..4 iron-plated\nblock -3..3 5 -4..4 iron-plated\n"
            + "block -3 1..4 -4..4 iron-plated\nblock 3 1..4 -4..-1 iron-plated\nblock 3 1..4 1..4 iron-plated\nblock 3 3..4 0 iron-plated\nblock 3 1 0 door-plain-1x2x1 rot=+y+x\n"
            + "block -2..2 1..4 -4 iron-plated\nblock -2..2 1..4 4 iron-plated\nblock 3 6 4 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null || errors.Count > 0) throw new InvalidOperationException($"SET-UP MISS: the thin room's blueprint doesn't load: {string.Join("; ", errors)}");
        Told square = default;
        foreach (float turned in new[] { 0f, 10f, 45f })
        {
            var all = new Told();
            var rooms = new List<(float X, float Z, Told Told)>();
            for (int way = 0; way < 16; way++)
            {
                float dx = way / 4 * 0.25f, dz = way % 4 * 0.25f;
                foreach (int x in Set(s, outside, turned, 0f, dx, dz)) yield return x;
                Told told = Tell(_set);
                all.Add(told);
                rooms.Add((dx, dz, told));
                zone.Remove(_set);
            }
            foreach (int x in Refreshed()) yield return x;
            foreach (var (dx, dz, t) in rooms)
                GD.Print($"  turned {turned:F0}, {dx:F2} {dz:F2} off the metres, by the rule (a metre out alone): by the walls {100f * t.Shown / t.Walls:F2} % ({100f * t.MetreShown / t.Walls:F2}), by the door {100f * t.ByDoor / t.Door:F1} % ({100f * t.MetreByDoor / t.Door:F1}), steps by the corners {t.Corner} ({t.MetreCorner}), along {t.Along} ({t.MetreAlong}), {t.Step:F2} the most");
            if (turned == 0f) square = rooms[0].Told;
            string Worst(Func<Told, float> of) => $"{rooms.Max(q => of(q.Told)):F1}";
            // (Turned, a tenth of today's rule. Square but off the metres it reads a tenth itself, on volcanic and on canyon, so a quarter there: a limit that sits on the figure is no check.)
            Check(all.Shown * (turned == 0f ? 4 : 10) <= all.MetreShown && all.MetreShown > 0, $"in closed rooms of single blocks turned {turned:F0} degrees next to no daylight shows by the walls ({100f * all.Shown / all.Walls:F2} % of the {all.Walls} ways a thing can be seen, by the air a metre out alone {100f * all.MetreShown / all.Walls:F2} %; the worst room {Worst(t => 100f * t.Shown / t.Walls)} and {Worst(t => 100f * t.MetreShown / t.Walls)} %)");
            Check(all.ByDoor < all.MetreByDoor, $"less of it shows by their shut doors than by the air a metre out alone, turned {turned:F0} degrees ({100f * all.ByDoor / all.Door:F1} % against {100f * all.MetreByDoor / all.Door:F1}; the worst room {Worst(t => 100f * t.ByDoor / t.Door)} and {Worst(t => 100f * t.MetreByDoor / t.Door)} %)");
            Check(all.Corner < all.MetreCorner, $"in their corners fewer steps over 0.1 in a centimetre, turned {turned:F0} degrees ({all.Corner} against {all.MetreCorner}; the worst room {Worst(t => t.Corner)} and {Worst(t => t.MetreCorner)}; {all.Step:F2} the most)");
            Check(all.Along < all.MetreAlong, $"and along their walls fewer over 0.05, turned {turned:F0} degrees ({all.Along} against {all.MetreAlong}; the worst room {Worst(t => t.Along)} and {Worst(t => t.MetreAlong)})");
        }
        Check(square.Shown + square.ByDoor + square.Corner + square.Along == 0 && square.MetreShown > 0 && square.MetreByDoor > 0,
            $"a closed room square on the light's metres shows no daylight by its walls or its shut door, and no step ({square.Shown}, {square.ByDoor}, {square.Corner + square.Along}; by the air a metre out alone {square.MetreShown}, {square.MetreByDoor}, {square.MetreCorner + square.MetreAlong})");
    }

    /// <summary>The 26 ways a thing's side is turned here.</summary>
    static readonly Vector3[] Ways = Enumerable.Range(0, 27).Where(k => k != 13).Select(k => new Vector3(k % 3 - 1, k / 3 % 3 - 1, k / 9 - 1).Normalized()).ToArray();

    Told Tell(Vessel room)
    {
        const float Shows = 0.02f, Corner = 0.8f;
        var told = new Told();
        Vector3 At(float x, float y, float z) => room.ToWorld(new System.Numerics.Vector3(x, y, z));
        // Where a head can be: half a metre off the walls. It sees a surface turned to it, if not nearly edge on.
        var heads = new List<Vector3>();
        foreach (float x in new[] { -2f, -1f, 0f, 1f, 2f }) foreach (float y in new[] { 1.2f, 2.2f, 3.7f }) for (float z = -3f; z <= 3f; z++) heads.Add(At(x, y, z));
        bool Seen(Vector3 p, Vector3 n) => heads.Exists(h => (h - p).Normalized().Dot(n) > 0.2f);
        foreach (float off in new[] { 0.05f, 0.15f, 0.3f, 0.45f, 0.6f, 0.8f })
            for (int y = 0; y < 9; y++)
                for (int along = -10; along <= 10; along++)
                    foreach (Vector3 n in Ways)
                    {
                        Vector3 p = At(2.5f - off, 0.7f + y * 0.45f, along * 0.32f);
                        if (!Seen(p, n)) continue;
                        var (light, metre) = Both(p, n);
                        told.Walls++;
                        if (light > Shows) told.Shown++;
                        if (metre > Shows) told.MetreShown++;
                    }
        foreach (float off in new[] { 0.03f, 0.1f, 0.25f, 0.5f }) // (off the door's leaf, 0.4 m thick in the middle of the wall)
            for (int y = 0; y < 5; y++)
                for (int along = -4; along <= 4; along++)
                    foreach (Vector3 n in Ways)
                    {
                        Vector3 p = At(2.8f - off, 0.7f + y * 0.4f, along * 0.1f);
                        if (!Seen(p, n)) continue;
                        var (light, metre) = Both(p, n);
                        told.Door++;
                        if (light > Shows) told.ByDoor++;
                        if (metre > Shows) told.MetreByDoor++;
                    }
        // Along the wall from corner to corner, a centimetre at a time.
        foreach (float off in new[] { 0.05f, 0.15f, 0.3f, 0.45f, 0.6f })
            foreach (Vector3 n in Ways)
            {
                (float Lit, float Metre) last = Both(At(2.5f - off, 2.2f, -3.45f), n);
                for (int cm = -344; cm <= 345; cm++)
                {
                    var now = Both(At(2.5f - off, 2.2f, cm * 0.01f), n);
                    float step = MathF.Abs(now.Lit - last.Lit), metreStep = MathF.Abs(now.Metre - last.Metre);
                    last = now;
                    told.Step = MathF.Max(told.Step, step);
                    if (MathF.Abs(cm * 0.01f) <= 3.5f - Corner)
                    {
                        if (step > 0.05f) told.Along++;
                        if (metreStep > 0.05f) told.MetreAlong++;
                    }
                    else
                    {
                        if (step > 0.1f) told.Corner++;
                        if (metreStep > 0.1f) told.MetreCorner++;
                    }
                }
            }
        return told;
    }

    /// <summary>
    /// The ground round the foot of a wall that stands a little into it, over it or level with it, on a slope, has no black spot that isn't black by the air a
    /// metre out alone, next to none at all, and fewer sharp steps from light to dark than by that rule: no band along the foot. (Not none: where no spot up to a metre out has any air a hair-thin line is left,
    /// thinner than that rule's; it has its own row, T7.34.)
    /// </summary>
    IEnumerable<int> GroundAtFoot(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Foot\"\ngrid 1m\nmode base\ngravity off\nblock -7..7 0..3 0 iron-plated\nblock 7 4 0 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the wall's blueprint doesn't load: {string.Join("; ", errors)}");
        int seen = 0, dark = 0, metreDark = 0, newDark = 0, steps = 0, metreSteps = 0, metres = 0, black = 0, faces = 0, faceBlack = 0, faceSteps = 0, overRock = 0, cells = 0, cellsOff = 0, cellsAbove = 0, asked = 0, unseen = 0;
        float least = 1f;
        (int Feet, float Turned, float Up) best = default;
        float most = 0f, open = 1f;
        // The steepest ground near that a wall can stand on: along it the foot meets the light's metres at every height.
        Vector3 slope = outside;
        float steepest = 0f;
        for (int dx = -36; dx <= 36; dx += 4)
            for (int dz = -36; dz <= 36; dz += 4)
            {
                if (dx * dx + dz * dz < 18 * 18) continue;
                float High(float x, float z) => zone.Grounds.NaturalAt(outside.X + dx + x, outside.Z + dz + z).Y;
                // (All of the wall in the light's field, which is 32 m up and down from the eye: by a cliff the steepest ground lay 47 m under it.)
                bool In(float x, float z) => Light.Field.Holds(Mathf.FloorToInt(outside.X + dx + x), Mathf.FloorToInt(High(x, z)) - 6, Mathf.FloorToInt(outside.Z + dz + z))
                    && Light.Field.Holds(Mathf.FloorToInt(outside.X + dx + x), Mathf.FloorToInt(High(x, z)) + 10, Mathf.FloorToInt(outside.Z + dz + z));
                if (!In(-9f, -9f) || !In(9f, -9f) || !In(-9f, 9f) || !In(9f, 9f)) continue;
                float over = MathF.Abs(High(5f, 0f) - High(-5f, 0f)) + MathF.Abs(High(0f, 5f) - High(0f, -5f));
                if (over > steepest && over < 5f) (steepest, slope) = (over, new Vector3(outside.X + dx + 34f, 0f, outside.Z + dz)); // (Set stands it 34 m west of what it is given)
            }
        _slope = slope;
        if (steepest < 0.5f) throw new InvalidOperationException($"SET-UP MISS: no ground within 50 m, and in the light's field, slopes under a wall ({steepest:F2} m in ten at the most)");
        foreach (var (turned, up) in new[] { (23f, 0.1f), (23f, 0.6f), (45f, 0.35f), (45f, 0.85f), (68f, 0.1f), (68f, 0.6f), (113f, 0.35f), (113f, 0.85f) })
        {
            foreach (int x in Set(s, slope, turned, up)) yield return x;
            Vessel wall = _set;
            // The field flooded again from its own cells, with no structure's light put in it: what is open to the sky there is not black as it is drawn.
            SkyField drawn = Light.Field;
            var bare = new SkyField();
            bare.Clear(drawn.MinX, drawn.MinY, drawn.MinZ);
            drawn.Solid.CopyTo(bare.Solid, 0);
            drawn.Roofed.CopyTo(bare.Roofed, 0);
            bare.Flood(new DayFlood());
            Vector3 middle = wall.ToWorld(default);
            for (int x = -9; x <= 9; x++) for (int y = -4; y <= 6; y++) for (int z = -9; z <= 9; z++)
            {
                int cx = Mathf.FloorToInt(middle.X) + x, cy = Mathf.FloorToInt(middle.Y) + y, cz = Mathf.FloorToInt(middle.Z) + z, i = SkyField.Index(cx - drawn.MinX, cy - drawn.MinY, cz - drawn.MinZ);
                if (!drawn.Holds(cx, cy, cz) || drawn.Solid[i] != 0 || !bare.IsSky(i)) continue;
                metres++;
                if (drawn.Open[i] < 128) black++;
            }
            (float Lit, float Metre) On(float x, float z)
            {
                Vector3 at = wall.ToWorld(new System.Numerics.Vector3(x, 0f, z)), g = zone.Grounds.NaturalAt(at.X, at.Z);
                var n = new Vector3(zone.Grounds.NaturalAt(at.X - 0.25f, at.Z).Y - zone.Grounds.NaturalAt(at.X + 0.25f, at.Z).Y, 0.5f, zone.Grounds.NaturalAt(at.X, at.Z - 0.25f).Y - zone.Grounds.NaturalAt(at.X, at.Z + 0.25f).Y);
                return Both(g, n.Normalized());
            }
            for (float x = -7f; x <= 7f; x += 0.5f) foreach (float z in new[] { -4f, 4f }) open = MathF.Min(open, On(x, z).Lit);
            // Every centimetre outward and along (the dark by a wall's foot is a hand wide and less), and from each spot to the next.
            void Walk(Func<int, (float X, float Z)> spot, int spots)
            {
                (float Lit, float Metre) last = default;
                for (int i = 0; i < spots; i++)
                {
                    var (x, z) = spot(i);
                    var on = On(x, z);
                    seen++;
                    if (on.Lit < 0.1f) dark++;
                    if (on.Metre < 0.1f) metreDark++;
                    else if (on.Lit < 0.1f) newDark++;
                    most = MathF.Max(most, on.Metre - on.Lit);
                    if (i > 0 && MathF.Abs(on.Lit - last.Lit) > 0.1f) steps++;
                    if (i > 0 && MathF.Abs(on.Metre - last.Metre) > 0.1f) metreSteps++;
                    last = on;
                }
            }
            foreach (float side in new[] { -1f, 1f })
            {
                for (float x = -7.4f; x <= 7.4f; x += 0.08f) Walk(i => (x, (0.52f + i * 0.01f) * side), 109);
                for (float z = 0.52f; z <= 1.6f; z += 0.04f) Walk(i => (-7.4f + i * 0.01f, z * side), 1481);
            }
            // What creatures' sight is told of the air there, from the ground up: all of it is out in the open.
            for (float x = -7.4f; x <= 7.4f; x += 0.1f)
                foreach (float side in new[] { -1f, 1f })
                    for (float z = 0.52f; z <= 1.6f; z += 0.06f)
                    {
                        Vector3 at = wall.ToWorld(new System.Numerics.Vector3(x, 0f, z * side));
                        float ground = zone.Grounds.Face(at.X, at.Z);
                        foreach (float up1 in new[] { 0.02f, 0.1f, 0.25f, 0.5f, 0.9f, 1.4f })
                        {
                            float told1 = Light.Openness(at with { Y = ground + up1 });
                            asked++;
                            if (told1 < 0.1f) unseen++;
                            least = MathF.Min(least, told1);
                        }
                    }
            // The wall's own faces along the foot, from the ground as it is drawn up, in its own light: a metre whose middle is in the ground can be all there is
            // half a metre out from one, with the ground lower at the face itself.
            StructureSky own = Light.Field.Insides.Find(q => q.Of == wall).Sky ?? throw new InvalidOperationException("SET-UP MISS: the light's field hasn't the wall in it");
            foreach (float side in new[] { -1f, 1f })
            {
                var beside = new float[180];
                for (int i = 0; i <= 1480; i++)
                {
                    float x = -7.4f + i * 0.01f;
                    Vector3 at = wall.ToWorld(new System.Numerics.Vector3(x, 0f, 0.5f * side));
                    float ground = zone.Grounds.Face(at.X, at.Z) - at.Y, under = -1f;
                    for (int up1 = 0; up1 < beside.Length; up1++)
                    {
                        var p = new Vector3(x, -0.49f + up1 * 0.01f, 0.5f * side);
                        float lit = p.Y < ground + 0.005f ? -1f : own.Facing(p, new Vector3(0f, 0f, side));
                        if (lit >= 0f)
                        {
                            faces++;
                            if (own.Stops(p + new Vector3(0f, 0f, 0.5f * side))) overRock++;
                            if (lit < 0.1f) faceBlack++;
                            if (under >= 0f && MathF.Abs(lit - under) > 0.1f || beside[up1] >= 0f && i > 0 && MathF.Abs(lit - beside[up1]) > 0.1f) faceSteps++;
                        }
                        (under, beside[up1]) = (lit, lit);
                    }
                }
            }
            var told = Shown(own);
            (cells, cellsOff, cellsAbove) = (cells + told.Cells, cellsOff + told.Off, cellsAbove + told.Above);
            int feet = Feet(wall, own).Count();
            if (feet > best.Feet) best = (feet, turned, up);
            zone.Remove(wall);
            foreach (int x in Refreshed()) yield return x;
        }
        Check(black == 0 && metres > 1000, $"no metre of air open to the sky by a wall is black in the light ({black} of {metres}): where a structure has none of its own air it leaves the world's light as it is");
        if (open < 0.3f) throw new InvalidOperationException($"SET-UP MISS: the ground four metres off the wall isn't lit ({open:F2} the least)");
        Check(unseen == 0 && asked > 1000, $"and creatures' sight reads no spot of the air by a wall's foot, out in the open, as dark ({unseen} of {asked}, {least:F2} the least)");
        // (Ten: how many there are to go by, whatever the rule says of them, so a tenth of them is one. A world with fewer proves nothing.)
        if (metreDark < 10) throw new InvalidOperationException($"SET-UP MISS: no wall stood where its foot is dark a metre out ({metreDark} of {seen} spots, {steepest:F1} m of slope in ten)");
        Check(newDark == 0, $"no spot of the ground along a wall's foot is black that isn't by the air a metre out alone ({newDark} of {seen})");
        Check(dark * 10 <= metreDark, $"and next to none of it there is black ({dark} spots, {metreDark} by the air a metre out alone)");
        Check(steps < metreSteps, $"and it has fewer sharp steps from light to dark, a tenth and more in a centimetre ({steps}, {metreSteps} by the air a metre out alone)");
        GD.Print($"  for the record, {overRock} of the {faces} spots of the wall's faces have a metre of rock before them");
        Check(faceBlack == 0 && faces > 1000, $"no spot of the wall's own faces along its foot is black, the ground lower there than a metre out or not ({faceBlack} of {faces})");
        Check(cellsOff == 0 && cells > 1000, $"and what its blocks are drawn by holds what this sum goes by, cell for cell ({cellsOff} of {cells} not; {cellsAbove} of rock lit from the air over them)");
        Check(faceSteps == 0, $"nor is there a sharp step in their light, a tenth and more in a centimetre, from the lowest block to the one over it or beside it ({faceSteps})");
        // (PLANNING, 30 December: by the pictures of the darkest spots, soft shade by the wall. Out in the daylight a twentieth is nothing to see.)
        Check(most <= 0.3f, $"and no spot of the ground there is darker than by the air a metre out alone by more than 0.3 ({most:F2} at the most)");
        if (best.Feet == 0) throw new InvalidOperationException($"SET-UP MISS: no wall stood with a metre of ground before its blocks that has air right over it ({steepest:F1} m of slope in ten)");
        foreach (int x in Set(s, slope, best.Turned, best.Up)) yield return x;
        foreach (int x in Edited(_set)) yield return x;
        zone.Remove(_set);
        foreach (int x in Refreshed()) yield return x;
    }

    /// <summary>
    /// Rooms with no floor but the ground, sealed and let into a slope at any turn, are black to the foot of their walls inside, where the ground they stand
    /// on is uneven too: what shows of a wall over it is lit by the room's own air, never by the day behind the wall.
    /// </summary>
    IEnumerable<int> Cellars(Vector3 slope)
    {
        SurfaceZone zone = _game.Zone;
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Cellar\"\ngrid 1m\nmode base\ngravity off\nblock -4..4 4 -4..4 iron-plated\nblock -4..4 -5..3 -4 iron-plated\nblock -4..4 -5..3 4 iron-plated\nblock -4 -5..3 -3..3 iron-plated\nblock 4 -5..3 -3..3 iron-plated\nblock 4 5 4 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the cellar's blueprint doesn't load: {string.Join("; ", errors)}");
        int faces = 0, overRock = 0, turns = 0, asked = 0;
        float most = 0f, seen = 0f;
        foreach (var (turned, up) in new[] { (0f, 0.4f), (23f, 0.1f), (45f, 0.6f), (68f, 0.35f) })
        {
            foreach (int x in Set(s, slope, turned, up)) yield return x;
            Vessel cellar = _set;
            StructureSky own = Light.Field.Insides.Find(q => q.Of == cellar).Sky ?? throw new InvalidOperationException("SET-UP MISS: the light's field hasn't the cellar in it");
            turns++;
            foreach (Vector3 out1 in new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back })
                for (float along = -3.45f; along <= 3.45f; along += 0.05f)
                {
                    Vector3 foot = out1 * 3.5f + new Vector3(out1.Z, 0f, out1.X) * along, at = cellar.ToWorld(foot.ToNumerics());
                    float ground = zone.Grounds.Face(at.X, at.Z) - at.Y;
                    for (float y = MathF.Max(-5.4f, ground + 0.005f); y < 3.4f; y += y < ground + 1.2f ? 0.02f : 0.2f)
                    {
                        Vector3 p = foot with { Y = y };
                        faces++;
                        if (own.Stops(p - out1 * 0.5f)) overRock++;
                        most = MathF.Max(most, own.Facing(p, -out1));
                        // (And the air before it, as creatures' sight is told of it.)
                        foreach (float off in new[] { 0.02f, 0.2f, 0.45f })
                        {
                            Vector3 air = cellar.ToWorld((p - out1 * off).ToNumerics());
                            if (air.Y < zone.Grounds.Face(air.X, air.Z) + 0.005f) continue;
                            asked++;
                            seen = MathF.Max(seen, Light.Openness(air));
                        }
                    }
                }
            zone.Remove(cellar);
            foreach (int x in Refreshed()) yield return x;
        }
        GD.Print($"  for the record, {overRock} of the {faces} spots of the cellars' walls have a metre of rock before them");
        Check(most < NearZero && faces > 1000, $"a sealed room whose floor is uneven ground is black to the foot of its walls inside, {turns} let into a slope at any turn ({most:F4} at the most of {faces} spots)");
        Check(seen < NearZero && asked > 1000, $"and creatures' sight reads the air by those walls as dark ({seen:F4} at the most of {asked} spots)");
    }

    /// <summary>
    /// With the ground dug at a wall's foot, and then two blocks taken out of it from where the ground meets it up, its light is what it is worked out from nothing: the
    /// ground's foot is found anew, and nothing kept from before stands for it.
    /// </summary>
    IEnumerable<int> Edited(Vessel wall)
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        SurfaceZone zone = _game.Zone;
        StructureSky Own() => Light.Field.Insides.Find(q => q.Of == wall).Sky ?? throw new InvalidOperationException("SET-UP MISS: the light's field hasn't the wall in it");
        static byte[] All(StructureSky sky)
        {
            var size = (Int3)typeof(StructureSky).GetField("_size", Any).GetValue(sky);
            int layer = size.X * size.Z;
            var all = new List<byte>();
            var (light, air) = (new byte[layer * 4], new byte[layer]);
            for (int y = 0; y < size.Y; y++) { sky.Picture(y, light, air); all.AddRange(light); all.AddRange(air); }
            return all.ToArray();
        }
        if (!Feet(wall, Own()).Any()) throw new InvalidOperationException("SET-UP MISS: the ground's foot is lit nowhere before the wall's blocks, though it was as the wall stood there before");
        Int3 foot = Feet(wall, Own()).First();
        var told = new List<string>();
        bool same = true;
        byte[] was = All(Own());
        foreach (string what in new[] { "dug", "two blocks out" })
        {
            Vector3 at = wall.ToWorld(new System.Numerics.Vector3(foot.X, foot.Y, foot.Z));
            string where = $" at {foot}";
            if (what == "dug") zone.Edits.Dig(new TInt3(Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Y), Mathf.FloorToInt(at.Z)), 1f);
            else
            {
                // The block that has lit ground before it and the one over it: in the row dug at if there is one still, as far from there as can be. With none left it is the dug metre's own.
                Int3 taken = Feet(wall, Own()).OrderBy(c => c.Y == foot.Y ? 0 : 1).ThenBy(c => c.Y).ThenByDescending(c => Math.Abs(c.X - foot.X)).DefaultIfEmpty(foot).First();
                where = $" by {(LitFoot(Own(), taken) ? "lit ground" : "the dug metre")} at {taken}";
                for (int up = 0; up < 2; up++)
                {
                    var block = new Int3(taken.X, taken.Y + up, 0);
                    if (!wall.Structure.TryGet(block, out _)) throw new InvalidOperationException($"SET-UP MISS: the wall has no block at {block}");
                    wall.Structure.Clear(block);
                }
                wall.ApplyEdits();
            }
            foreach (int x in Refreshed()) yield return x;
            foreach (int x in _drive.Wait(5)) yield return x;
            foreach (int x in Refreshed()) yield return x;
            foreach (int x in Rested("the wall's light is asked anew")) yield return x;
            StructureSky by = Own();
            byte[] now = All(by);
            foreach (object one in (System.Collections.IEnumerable)typeof(SkyLight).GetField("_floods", Any).GetValue(Light)) one.GetType().GetField("Lit", Any).SetValue(one, new Dictionary<Vessel, StructureSky>()); // from nothing
            foreach (int x in Refreshed()) yield return x;
            foreach (int x in Rested("the wall's light is worked out from nothing")) yield return x;
            bool anew = Own() != by; // (the same one would match itself)
            int off = now.Zip(All(Own())).Count(p => p.First != p.Second), changed = now.Zip(was).Count(p => p.First != p.Second);
            same &= anew && off == 0 && changed > 0 && (what != "dug" || !LitFoot(Own(), foot));
            told.Add($"{what}{where}: {changed} bytes of {now.Length} other than before, {off} other than from nothing{(anew ? "" : " (NEVER worked out anew)")}{(what == "dug" ? $", the dug metre lit from over it {LitFoot(Own(), foot)}" : "")}");
            was = now;
        }
        Check(same, $"with the ground dug at a wall's foot, then two blocks of it taken out, its light is as worked out from nothing ({string.Join("; ", told)})");
    }

    /// <summary>A metre of ground lit from the air over it.</summary>
    static bool LitFoot(StructureSky sky, Int3 c) => sky.Stops(new Vector3(c.X, c.Y, c.Z)) && sky.Says(new Vector3(c.X, c.Y, c.Z), Vector3.Zero).Air > 0f;

    /// <summary>Where such a metre lies right before a block of <see cref="GroundAtFoot"/>'s wall that has another over it out of the ground, the lowest row first: on a steep slope the ground may meet no block of the lowest row but
    /// one higher up. (Not its two ends: the core stands on one.)</summary>
    IEnumerable<Int3> Feet(Vessel wall, StructureSky sky) => from y in Enumerable.Range(0, 3) from x in Enumerable.Range(-6, 13) from z in new[] { -1, 1 } let c = new Int3(x, y, z) where LitFoot(sky, c) && !InGround(wall, new Int3(x, y + 1, 0)) select c;

    /// <summary>Whether the metre of the world a structure's cell stands for is ground: taken out, a block there leaves rock.</summary>
    bool InGround(Vessel v, Int3 c)
    {
        Vector3 at = v.ToWorld(new System.Numerics.Vector3(c.X, c.Y, c.Z));
        return _game.Zone.Grounds.Solid(at.Floor() + Vector3.One * 0.5f);
    }

    /// <summary>What a structure's blocks are given to be drawn by holds the very light the sum here goes by (<see cref="StructureSky.Facing"/>), cell for cell.</summary>
    static (int Cells, int Off, int Above) Shown(StructureSky own)
    {
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var (min, size) = ((Int3)typeof(StructureSky).GetField("_min", Any).GetValue(own), (Int3)typeof(StructureSky).GetField("_size", Any).GetValue(own));
        var (light, air) = (new byte[size.X * size.Z * 4], new byte[size.X * size.Z]);
        int cells = 0, off = 0, above = 0;
        for (int y = 0; y < size.Y; y++)
        {
            own.Picture(y, light, air);
            for (int z = 0, i = 0; z < size.Z; z++) for (int x = 0; x < size.X; x++, i++)
            {
                var at = new Vector3(x + min.X, y + min.Y, z + min.Z);
                cells++;
                var (even, isAir) = own.Says(at, Vector3.Zero);
                float a = air[i] / 255f;
                if (a > 0f && own.Stops(at)) above++;
                bool same = MathF.Abs(a - isAir) < 1e-4f && MathF.Abs(light[i * 4] / 255f - even) < 1e-4f;
                for (int way = 0; way < 3; way++) same &= MathF.Abs((light[i * 4 + 1 + way] - 128f) / 255f * (isAir > 0f ? 1f : 0f) - (own.Says(at, new Vector3 { [way] = 1f }).Light - even)) < 1e-4f;
                if (!same) off++;
            }
        }
        return (cells, off, above);
    }

    Vessel _set;
    Vector3 _slope;

    /// <summary>Stands a structure west of the survivor, clear of the ground (<paramref name="up"/> 0) or so far over its middle's height, turned so many degrees and so far off the light's metres, and waits till the field has it.</summary>
    IEnumerable<int> Set(Structure s, Vector3 outside, float turned, float up, float dx = 0f, float dz = 0f)
    {
        SurfaceZone zone = _game.Zone;
        var at = new Vector3(outside.X - 34f, 0f, outside.Z);
        float top = float.MinValue;
        for (int x = -9; x <= 9; x += 3) for (int z = -9; z <= 9; z += 3) top = MathF.Max(top, zone.Grounds.NaturalAt(at.X + x, at.Z + z).Y);
        var set = new Vector3(MathF.Floor(at.X) + 0.5f + dx, up == 0f ? MathF.Floor(top) + 2.5f : zone.Grounds.NaturalAt(at.X, at.Z).Y + up, MathF.Floor(at.Z) + 0.5f + dz);
        _set = Vessel.SpawnBase(zone, TestRows.Ours(s), set.ToNumerics(), Mathf.DegToRad(turned));
        foreach (int x in Refreshed()) yield return x;
    }

    /// <summary>A sealed box of iron, a core inside: 10 m across inside, and nothing in it that lights.</summary>
    static string SealedRoom()
    {
        // The room it was on the 2 m grid, each of its cells two 1 m blocks a side: 10 m inside, 6 m floor to ceiling.
        var b = new StringBuilder("schema galhack.blueprint\nversion 1\nname \"Sealed\"\ngrid 1m\nmode base\ngravity off\n");
        for (int y = 0; y <= 4; y++)
        for (int z = -3; z <= 3; z++)
        for (int x = -3; x <= 3; x++)
            if (y == 0 || y == 4 || Math.Abs(x) == 3 || Math.Abs(z) == 3)
                b.Append($"block {2 * x}..{2 * x + 1} {2 * y}..{2 * y + 1} {2 * z}..{2 * z + 1} iron-plated\n");
        b.Append("block 4 2 4 core\n");
        return b.ToString();
    }

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        _game = new Game.Game { Interactive = false, World = WorldChoice.Tested, SkipIntro = true };
        AddChild(_game);
        _drive = new Driver(_game);
        var uploads = new ThreadWork();
        bool heard = false;
        foreach (int x in _drive.UntilPlaying())
        {
            if (!heard && _game.Zone is { Light: { } light }) (heard, light.Uploads) = (true, begins => { if (begins) uploads.Begin(); else uploads.End(); }); // (from the first)
            yield return x;
        }
        GD.Print($"world {_game.World}");
        SurfaceZone zone = _game.Zone;
        zone.Weather.Bridge.Calm = true;
        zone.Weather.Sim.Snap(WeatherKind.Clear);
        zone.Wildlife.Frozen = true;
        zone.Game.ClockScale = 0;

        // The open ground, by day and by night.
        Vector3 outside = _game.Bunker.Ahead(8f);
        outside = zone.Grounds.NaturalAt(outside.X, outside.Z) + Vector3.Up * 0.3f;
        foreach (int x in StandAt(outside)) yield return x;
        Check(Light.Field != null, $"a field was built ({Light.Floods} floods, last {Light.LastFloodMs:F1} ms)");
        double noon = Staging.HighSun(_game), midnight = Staging.HighSun(_game, highest: false);
        Vector3 air = outside + Vector3.Up * 2f;
        float dayOut = At(air, noon), nightOut = At(air, midnight);
        Check(Light.Openness(air) > 0.95f, $"open air is open to the sky ({Light.Openness(air):F2})");
        Check(dayOut > 0.5f, $"open ground is well lit at noon ({dayOut:F2})");
        Check(nightOut > 0.03f && nightOut < dayOut * 0.5f, $"and dim but not black at midnight ({nightOut:F3})");

        // A sealed room, at either hour, then with a lamp, then breached.
        Structure s = Blueprint.Load(SealedRoom(), zone.Data.Catalogue, out List<string> errors);
        Check(s != null, $"the sealed room's blueprint loads {string.Join("; ", errors)}");
        // Thirty metres off, on the first side where the ground is near your own height (up or down a steep hill it would be out of the light's reach) and doesn't
        // rise before its east wall, where its hole is made: against a hillside no day would come in by it. Never the north-west, where the shaft is dug further on, nor
        // the west, where the walls of the last checks stand.
        float Rise(Vector3 p) => new[] { 7f, 9f, 12f, 16f }.Max(d => zone.Grounds.NaturalAt(p.X + d, p.Z).Y) - p.Y;
        var sides = new[] { 0, 1, 2, 5, 6, 7 }.Select(i => outside + Vector3.Right.Rotated(Vector3.Up, i * Mathf.Pi / 4f) * 30f).Select(p => zone.Grounds.NaturalAt(p.X, p.Z)).ToArray();
        int side = Array.FindIndex(sides, p => MathF.Abs(p.Y - outside.Y) < 14f && Rise(p) < 4f);
        GD.Print($"  (set-up: the ground 30 m off, from the east round by the north but for the north-west and the west, over your own, and its rise to the east: {string.Join(", ", sides.Select(p => $"{p.Y - outside.Y:F0} m {Rise(p):F0} m"))}; the room stands on the {side + 1}. of them)");
        if (side < 0) { Fail("SET-UP MISS: no ground 30 m off is near enough your own height, and flat enough to its east, for the room"); yield break; }
        Vector3 site = sides[side];
        Vessel room = Vessel.SpawnBase(zone, TestRows.Ours(s), (site + Vector3.Up * 4f).ToNumerics(), 0f);
        foreach (int x in Refreshed()) yield return x;
        Vector3 centre = room.ToWorld(new System.Numerics.Vector3(0f, 2f * 2f, 0f));
        Vector3 wall = room.ToWorld(new System.Numerics.Vector3(5f, 2f * 2f, 0f));
        Check(Light.Field.Holds(Mathf.FloorToInt(centre.X), Mathf.FloorToInt(centre.Y), Mathf.FloorToInt(centre.Z)), "the room is inside the field");
        float noonIn = At(centre, noon), nightIn = At(centre, midnight);
        Check(noonIn < NearZero, $"a sealed room is black at noon ({noonIn:F4})");
        Check(nightIn < NearZero, $"and at midnight ({nightIn:F4})");
        Check(Mathf.Abs(noonIn - nightIn) < 0.001f, "the same at both hours");
        float within = 0f; // the light on its inside faces, right into their corners
        for (float u = -4.95f; u <= 4.96f; u += 0.9f)
        for (float h = 1.6f; h <= 7.4f; h += 0.7f)
            foreach (var (p, n) in new[] { (new Vector3(5f, h, u), Vector3.Left), (new Vector3(-5f, h, u), Vector3.Right), (new Vector3(u, h, 5f), Vector3.Forward), (new Vector3(u, h, -5f), Vector3.Back) })
                within = MathF.Max(within, Light.Field.Facing(room.ToWorld(p.ToNumerics()), n));
        Check(within < NearZero, $"and no daylight falls on its walls from inside ({within:F4} at the most)");

        // A vessel carries its dark with it, field or no field (flying, in orbit).
        StructureSky own = new StructureSky().Flood(new GalHack.Structures.CellMap(s));
        Check(own.DarkAt(new Vector3(0f, 4f, 0f)) > 0.99f, $"the room's own flood is dark inside ({own.DarkAt(new Vector3(0f, 4f, 0f)):F2})");
        Check(own.DarkAt(new Vector3(0f, 12f, 0f)) < 0.01f, "and open over its roof");
        Check(own.DarkAt(new Vector3(9f, 4f, 0f)) < 0.01f, "and outside its walls");

        var lamp = new OmniLight3D { LightEnergy = 1.5f, OmniRange = 8f };
        zone.AddChild(lamp); // (in the world it lights: a light outside every world lights none)
        lamp.GlobalPosition = centre + Vector3.Up * 2f;
        foreach (int x in _drive.Wait(2)) yield return x;
        float lit = At(centre, noon), farCorner = At(room.ToWorld(new System.Numerics.Vector3(4f, 3f, 4f)), noon);
        Check(lit > 0.2f, $"a lamp lights it ({lit:F2})");
        Check(farCorner < lit, $"and falls off with distance ({lit:F2} by it, {farCorner:F2} in the corner)");
        lamp.Free();
        foreach (int x in _drive.Wait(2)) yield return x;
        Check(At(centre, noon) < NearZero, "with the lamp gone it's black again");

        // A hole in the wall: daylight comes in, the most near the hole.
        for (int y = 2; y <= 5; y++) for (int x = 6; x <= 7; x++) for (int z = 0; z <= 1; z++) room.Structure.Clear(new Int3(x, y, z)); // the old 2 m cells (3, 1..2, 0)
        foreach (int x in Refreshed()) yield return x;
        foreach (int x in _drive.Wait(30)) yield return x;
        float byHole = At(wall, noon), farSide = At(room.ToWorld(new System.Numerics.Vector3(-4.4f, 4f, 0f)), noon);
        Check(byHole > 0.15f, $"a breach lets daylight in ({byHole:F2} beside it)");
        Check(farSide < byHole, $"and it fades across the room ({farSide:F3} on the far side)");
        foreach (int x in DoorHeld()) yield return x;
        foreach (int x in WallFoot(outside)) yield return x;
        foreach (int x in LitRoom(outside)) yield return x;
        foreach (int x in CloseTo(outside)) yield return x;
        foreach (int x in ThinRoom(outside)) yield return x;
        foreach (int x in GroundAtFoot(outside)) yield return x;
        foreach (int x in Cellars(_slope)) yield return x;
        foreach (int x in HeldUp(wall, centre)) yield return x;
        foreach (int x in Thrown(wall, centre)) yield return x;
        foreach (int x in FarLand()) yield return x;

        // A dug hole updates as you dig.
        Vector3 ground = zone.Grounds.NaturalAt(outside.X - 16f, outside.Z - 16f);
        var bottom = new Vector3(ground.X, ground.Y - 10f, ground.Z);
        foreach (int x in StandAt(ground + Vector3.Up * 0.5f)) yield return x;
        bool wasSolid = Light.Field.IsSolid(Mathf.FloorToInt(bottom.X), Mathf.FloorToInt(bottom.Y), Mathf.FloorToInt(bottom.Z));
        Check(wasSolid || Light.Openness(bottom) < NearZero, "ten metres down starts as dark rock");
        foreach (int x in Rested("the shaft is dug")) yield return x;
        int late = Light.Late;
        for (int d = 0; d <= 12; d += 2)
            zone.Edits.Dig(new TInt3(Mathf.FloorToInt(ground.X), Mathf.FloorToInt(ground.Y) - d, Mathf.FloorToInt(ground.Z)), 2f);
        for (int i = 0; i < 40; i++) yield return 0;
        for (int i = 0; i < 240 && Light.Late > late && !Light.Rests; i++) yield return 0; // (one its worker was late with is counted, and comes when it is done)
        Check(!Light.Field.IsSolid(Mathf.FloorToInt(bottom.X), Mathf.FloorToInt(bottom.Y), Mathf.FloorToInt(bottom.Z)), "a shaft dug down opens the field within 40 ticks");
        Check(Light.Openness(bottom) > 0.3f, $"and daylight falls down it ({Light.Openness(bottom):F2})");

        // A cave: rising toward its mouth, black in its depths at both hours.
        // (Nine points at the least: a third of the way in is past the three its mouth is read at.)
        const int CavePoints = 9;
        if (Staging.NearestCave(_game, CavePoints) is { } cave)
        {
            Vector3[] line = cave.Line;
            Vector3 deep = line[^1] + Vector3.Up * 0.5f;
            Vector3 feet = line[line.Length / 2];
            foreach (int x in StandAt(feet)) yield return x;
            float mouth = line.Take(3).Max(p => At(p + Vector3.Up * 1.5f, noon));
            float mid = At(line[line.Length / 3] + Vector3.Up * 0.5f, noon);
            float deepNoon = At(deep, noon), deepNight = At(deep, midnight);
            GD.Print($"  cave {line.Length} points, mouth {mouth:F3}, a third in {mid:F3}, deep {deepNoon:F4}");
            Check(mouth > 0.2f, $"daylight stands in a cave's mouth ({mouth:F2})");
            Check(mouth > mid, $"and falls off inward ({mouth:F2} to {mid:F3})");
            Check(deepNoon < NearZero, $"deep in the cave it's black at noon ({deepNoon:F4})");
            Check(deepNight < NearZero, $"and at midnight ({deepNight:F4})");
            _game.Torch.Visible = _game.Local.Lamp = true; // (the sleeper's own torch: creatures see by it, drawn or not)
            float torch = Light.LightAt(_game.Survivor.WorldEye() + _game.Survivor.WorldLook() * 1.5f);
            _game.Torch.Visible = _game.Local.Lamp = false;
            Check(torch > 0.2f, $"the head torch lights what's ahead ({torch:F2})");
        }
        else if (Staging.NearestCave(_game) is { } small) throw new InvalidOperationException($"SET-UP MISS: no cave near is long enough to ask how the light falls off in it (the nearest has {small.Line.Length} points of {CavePoints})");
        else GD.Print("  (no cave mouth on this world: the cave checks are skipped)");

        GD.Print($"  flood worst {Light.WorstFloodMs:F1} ms on its worker; upload worst {Light.WorstUploadMs:F2} ms on the main thread; {Light.Floods} floods");
        GD.Print($"  for the record, the longest upload by the clock: {uploads.LongestByClock}");
        // Other runs share the machine: a slow worker costs nothing, but the upload is on the frame. By its own work, which stands still while it waits for its
        // turn or for the collector; that it doesn't wait by itself, for the renderer, the middle one by the clock says.
        Check(uploads.Count == Light.Shown && uploads.Worst < 16.0, $"uploading the field stays inside a frame by its own work ({uploads.Worst:F2} ms the most of {uploads.Count})");
        Check(uploads.MiddleByClock < 16.0, $"and the middle one does by the clock ({uploads.MiddleByClock:F2} ms)");
    }
}
