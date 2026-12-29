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

    /// <summary>Waits till creatures see by a field asked for after now (two may be asked for already).</summary>
    IEnumerable<int> Refreshed()
    {
        int floods = Light.Floods;
        for (int i = 0; i < 240 && Light.Floods < floods + 3; i++)
        {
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

    /// <summary>
    /// By a wall that stands a little into the ground, over it or level with it, on a slope, no metre of air open to the sky is black in the world's light: where
    /// a structure has none of its own air about a spot it has nothing to say of it (StructureSky.Knows; canyon 5356451215407175189 had one by such a wall).
    /// </summary>
    IEnumerable<int> GroundAtFoot(Vector3 outside)
    {
        SurfaceZone zone = _game.Zone;
        Structure s = Blueprint.Load("schema galhack.blueprint\nversion 1\nname \"Foot\"\ngrid 1m\nmode base\ngravity off\nblock -7..7 0..3 0 iron-plated\nblock 7 4 0 core\n", zone.Data.Catalogue, out List<string> errors);
        if (s == null) throw new InvalidOperationException($"SET-UP MISS: the wall's blueprint doesn't load: {string.Join("; ", errors)}");
        int metres = 0, black = 0;
        // The steepest ground near that a wall can stand on: along it the foot meets the light's metres at every height.
        Vector3 slope = outside;
        float steepest = 0f;
        for (int dx = -36; dx <= 36; dx += 4)
            for (int dz = -36; dz <= 36; dz += 4)
            {
                if (dx * dx + dz * dz < 18 * 18) continue;
                float High(float x, float z) => zone.Grounds.NaturalAt(outside.X + dx + x, outside.Z + dz + z).Y;
                float over = MathF.Abs(High(5f, 0f) - High(-5f, 0f)) + MathF.Abs(High(0f, 5f) - High(0f, -5f));
                if (over > steepest && over < 5f) (steepest, slope) = (over, new Vector3(outside.X + dx + 34f, 0f, outside.Z + dz)); // (Set stands it 34 m west of what it is given)
            }
        if (steepest < 0.5f) throw new InvalidOperationException($"SET-UP MISS: no ground within 50 m slopes under a wall ({steepest:F2} m in ten at the most)");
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
            zone.Remove(wall);
            foreach (int x in Refreshed()) yield return x;
        }
        Check(black == 0 && metres > 1000, $"no metre of air open to the sky by a wall is black in the light ({black} of {metres}): where a structure has none of its own air it leaves the world's light as it is");
    }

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

    Vessel _set;

    IEnumerable<int> Scenario()
    {
        string[] args = OS.GetCmdlineUserArgs();
        _game = new Game.Game { Interactive = false, World = WorldChoice.Tested, SkipIntro = true };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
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
        foreach (int x in GroundAtFoot(outside)) yield return x;
        foreach (int x in HeldUp(wall, centre)) yield return x;
        foreach (int x in Thrown(wall, centre)) yield return x;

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
        if (Staging.NearestCave(_game) is { } cave)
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
        else GD.Print("  (no cave mouth on this world: the cave checks are skipped)");

        GD.Print($"  flood worst {Light.WorstFloodMs:F1} ms on its worker; upload worst {Light.WorstUploadMs:F2} ms on the main thread; {Light.Floods} floods");
        // Other runs share the machine: a slow worker costs nothing, but the upload is on the frame.
        Check(Light.WorstUploadMs < 16f, $"uploading the field stays inside a frame ({Light.WorstUploadMs:F2} ms)");
    }
}
