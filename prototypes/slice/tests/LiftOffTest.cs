using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CapitalBase.Core;
using CapitalBase.World;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Testing;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using static GalHack.Testing.Checks;

namespace Slice.Tests;

/// <summary>
/// T1.16: nothing moves a structure but its own thrust, gravity or a hit. On a fresh world of the tested kind: the sleeper
/// bunker, given a command chair, a generator, a container with fuel and a gyro, is switched to Flight and stays where it is,
/// buried, reading 0 m/s; with no thrusters its lift-off is refused and nothing is cut. Given thrusters, its pilot lifts off:
/// the ground is cut along the straight climb and crumbles before the hull moves, and the hull climbs under its own thrust out
/// of its crater (DESIGN.md, Clean liftoff). Then a ship put down inside a building with its pilot seated (how it got in is
/// T4.8's): neither the building nor its pilot standing up moves it. With --shots=DIR (a windowed run) each scene is shot from
/// outside, framed on the hull; with --turns only the turning scenes are played, which come first.
/// </summary>
public partial class LiftOffTest : Node
{
    Game.Game _game;
    Driver _drive;
    IEnumerator<int> _run;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    string _shots;

    public override void _Ready()
    {
        ProcessPhysicsPriority = 100;
        Backstop.Limit(20);
        _shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--shots="))?[8..];
        _run = Scenarios().GetEnumerator();
    }

    public override void _PhysicsProcess(double delta)
    {
        bool more;
        try { more = _run.MoveNext(); }
        catch (Exception e)
        {
            Fail($"scenario threw: {e}");
            more = false;
        }
        if (more) return;
        GD.Print(Failures == 0 ? $"ALL PASSED ({Passes} checks in {_clock.Elapsed.TotalSeconds:F1} s)" : $"{Failures} CHECK(S) FAILED ({Passes} passed)");
        SetPhysicsProcess(false);
        Wildlife.Shutdown.Quit(this, Failures == 0 ? 0 : 1);
    }

    IEnumerable<int> Scenarios()
    {
        _game = new Game.Game { Interactive = false, SkipIntro = true, Mode = GalHack.Items.GameMode.Creative, World = WorldChoice.Tested };
        AddChild(_game);
        _drive = new Driver(_game);
        foreach (int x in _drive.UntilPlaying()) yield return x;
        _game.Zone.Weather.Bridge.Calm = true;
        _game.Zone.Wildlife.Frozen = true;
        if (OS.GetCmdlineUserArgs().Contains("--cut")) // the big wreck's cut alone, on the piece it has in the whole scene (Leaning takes the first roll)
        {
            Rolls.Of(nameof(Hulk)).NextInt64();
            foreach (int x in BigCut()) yield return x;
            yield break;
        }
        if (OS.GetCmdlineUserArgs().Contains("--flown")) // the big wreck claimed and flown, alone (with --huge, the biggest there is after it)
        {
            Told();
            foreach (int x in BigFlown()) yield return x;
            yield break;
        }
        bool ships = OS.GetCmdlineUserArgs().Contains("--ships"); // the two long ships, and the one that only stands there, alone
        if (!ships) foreach (int x in Leaning()) yield return x;
        foreach (int x in LongShip(25f)) yield return x;
        foreach (int x in LongShip(0f)) yield return x;
        foreach (int x in Standing()) yield return x;
        if (ships) yield break;
        foreach (int x in BigCut()) yield return x;
        Told();
        foreach (int x in BigFlown()) yield return x;
        foreach (int x in Hovering(0.5f, new Vector3(-30f, 0f, 40f), lean: 6f)) yield return x;
        if (OS.GetCmdlineUserArgs().Contains("--leaning")) yield break; // those alone
        foreach (int x in Turned()) yield return x;
        foreach (int x in Reshaped()) yield return x;
        if (OS.GetCmdlineUserArgs().Contains("--turns")) yield break; // the turns alone
        foreach (int x in Bunker()) yield return x;
        // Hover is a soft force: a base buried within its plates' ride height lifts off on them, one buried past it is trapped.
        foreach (int x in Hovering(0.5f, new Vector3(-30f, 0f, 10f))) yield return x;
        foreach (int x in Hovering(5f, new Vector3(-30f, 0f, -20f))) yield return x;
        foreach (int x in StandUp()) yield return x;
    }

    /// <summary>The rotation that points a thruster's thrust straight up the structure.</summary>
    static int UpRot(Catalogue cat, string id)
    {
        int best = 0;
        double most = 0;
        for (int r = 0; r < 24; r++)
        {
            var s = new Structure(cat) { Mode = CoreMode.Flight };
            s.Set(new Int3(8, 0, 0), Building.Make(s, cat.CoreType));
            s.Set(new Int3(9, 0, 0), Building.Make(s, cat.Type("generator-t1")));
            s.Set(new Int3(0, 0, 0), Building.Make(s, cat.Type(id), null, r));
            double up = StructureStats.Compute(s).Thrust[(int)Dir.PosY];
            if (up > most) (best, most) = (r, up);
        }
        return best;
    }

    /// <summary>Places a block on a live structure at the first of the cells that takes it.</summary>
    static bool Put(Structure s, string id, IEnumerable<Int3> cells, int rot = 0)
    {
        foreach (Int3 c in cells)
            if (Building.Place(s, c, Building.Make(s, s.Catalogue.Type(id), null, rot), Claim.Sleepers) == PlaceError.None) return true;
        return false;
    }

    /// <summary>A cell of ground that stands (through the world's Ground service).</summary>
    bool Solid(TerrainDigging.Terrain.Int3 cell) => _game.Zone.Grounds.Check(cell, TerrainDigging.Terrain.EditKind.Tool) != TerrainDigging.Terrain.Verdict.AlreadyAir;

    /// <summary>Solid ground cells in a box round a hull (from under its keel to well over the surface): what a cut takes.</summary>
    int Ground(Vessel v)
    {
        var (lo, hi) = v.Structure.Bounds();
        float cell = v.Structure.Grid.CellSize, minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
        for (int k = 0; k < 8; k++)
        {
            Vector3 c = v.ToWorld(new N.Vector3((k & 1) == 0 ? lo.X - 0.5f : hi.X + 0.5f, (k & 2) == 0 ? lo.Y - 0.5f : hi.Y + 0.5f, (k & 4) == 0 ? lo.Z - 0.5f : hi.Z + 0.5f) * cell);
            (minX, minY, minZ) = (MathF.Min(minX, c.X), MathF.Min(minY, c.Y), MathF.Min(minZ, c.Z));
            (maxX, maxY, maxZ) = (MathF.Max(maxX, c.X), MathF.Max(maxY, c.Y), MathF.Max(maxZ, c.Z));
        }
        int n = 0;
        for (int y = (int)MathF.Floor(minY) - 2; y <= (int)MathF.Ceiling(maxY) + 12; y++)
            for (int z = (int)MathF.Floor(minZ) - 2; z <= (int)MathF.Ceiling(maxZ) + 2; z++)
                for (int x = (int)MathF.Floor(minX) - 2; x <= (int)MathF.Ceiling(maxX) + 2; x++)
                    if (Solid(new TerrainDigging.Terrain.Int3(x, y, z))) n++;
        return n;
    }

    /// <summary>The pilot's thrust held up for some ticks, watching the hull and the ground: (moved, fastest, cells cut).</summary>
    IEnumerable<int> Throttle(Vessel v, int ticks, N.Vector3 was, Action<float, float, int> seen)
    {
        int before = Ground(v);
        float most = 0f, fastest = 0f;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < ticks && v.Lifting == null; i++)
        {
            yield return 0;
            most = MathF.Max(most, N.Vector3.Distance(v.Body.InParentPosition, was));
            fastest = MathF.Max(fastest, v.Body.InParentVelocity.Length());
        }
        _game.Controls.Hold(Key.Space, false);
        seen(most, fastest, before - Ground(v));
    }

    /// <summary>Switched into a mode with no lift: nothing moves, nothing reads a speed, the ground stays whole; throttled up, nothing is cut and the console says why.</summary>
    IEnumerable<int> NoLift(Vessel v, CoreMode mode, string what)
    {
        N.Vector3 was = v.Body.InParentPosition;
        N.Quaternion turned = v.Body.InParentRotation;
        int ground = Ground(v);
        v.SwitchMode(mode);
        float most = 0f, fastest = 0f;
        for (int i = 0; i < 300; i++)
        {
            yield return 0;
            most = MathF.Max(most, N.Vector3.Distance(v.Body.InParentPosition, was));
            fastest = MathF.Max(fastest, v.Body.InParentVelocity.Length());
        }
        int cut = ground - Ground(v);
        Check(s(v).Mode == mode && most < 0.01f && fastest < 0.05f && cut == 0 && MathF.Abs(N.Quaternion.Dot(v.Body.InParentRotation, turned)) > 0.99999f,
            $"{what} switched to {mode} with no lift stays keyed in where it is, reads 0 m/s and the ground stays whole (moved {most:F2} m in 5 s, fastest {fastest:F2} m/s, {cut} cells cut)");
        if (_game.Survivor.Seated != v) _game.Survivor.Sit(v);
        foreach (int x in Throttle(v, 120, was, (m, f, c) => (most, fastest, cut) = (m, f, c))) yield return x;
        string said = v.Controller?.ConsoleMessage ?? "";
        Check(_game.Survivor.Seated == v && v.Lifting == null && cut == 0 && most < 0.01f && fastest < 0.05f && said.Length > 0,
            $"{what} in {mode}, throttled up with no lift: nothing is cut, it stays, and the console says why ('{said}', {cut} cells cut, moved {most:F2} m)");
    }

    static Structure s(Vessel v) => v.Structure;

    /// <summary>The lift margin the flight physics itself weighs it by, kN (after its numbers catch up with the build).</summary>
    IEnumerable<int> Margin(Vessel v, Action<float> got)
    {
        v.ApplyEdits();
        foreach (int x in _drive.Wait(3)) yield return x;
        got(v.Flight?.Stats?.LiftMargin ?? float.NaN);
    }

    /// <summary>
    /// Throttled up with lift: the ground along the climb crumbles a share at a time through the spool-up while the hull stays
    /// put, stops crumbling when the throttle comes off, and once it has crumbled the hull climbs out of its crater.
    /// </summary>
    IEnumerable<int> Lift(Vessel v, string what, Dictionary<Int3, float> surface, float margin)
    {
        N.Vector3 was = v.Body.InParentPosition;
        int start = Ground(v);
        float most = 0f, fastest = 0f;
        int cut = 0;
        foreach (int x in Throttle(v, 60, was, (m, f, c) => (most, fastest, cut) = (m, f, c))) yield return x;
        int partway = cut;
        foreach (int x in _drive.Wait(60)) yield return x;
        int idle = start - Ground(v) - partway;
        Check(partway > 0 && idle == 0 && v.Lifting == null && most < 0.01f && fastest < 0.05f,
            $"{what}, with lift ({margin:+0} kN past its weight): the ground crumbles through the spool-up while the hull stays put, and stops when the throttle comes off ({partway} cells in 1 s, {idle} more in the 1 s after; moved {most:F2} m)");
        foreach (int x in Throttle(v, 600, was, (m, f, c) => (most, fastest, cut) = (m, f, c))) yield return x;
        LiftOff lift = v.Lifting;
        int left = lift?.Plan.Cells.Count(c => Solid(c)) ?? -1;
        Check(lift != null && lift.Plan.Ok && left == 0 && most < 0.01f,
            $"{what}: once the spool-up has crumbled the whole cut, before the hull moves, it lifts off ({lift?.Plan.Cells.Count ?? 0} cells planned, {left} left, a {lift?.Plan.Climb ?? 0:F1} m climb; moved {most:F2} m; said '{v.Controller?.ConsoleMessage}')");
        if (lift == null) yield break;
        GD.Print($"  (the cut: {lift.Plan.Cells.Count} cells, their sum {lift.Plan.Cells.Aggregate(17UL, (h, c) => h * 1000003UL + (ulong)(uint)(c.X * 73856093 ^ c.Y * 19349663 ^ c.Z * 83492791)):x}, a {lift.Plan.Climb:F2} m climb)");
        // How deep anything of the ground is in it on its way up, at the most: as it leaves the bed it lay in, up to half a metre up, and from there on; and the most its
        // movement changes from one tick to the next as it leaves its bed (its engines change it by a cm or so; ground standing in it throws it).
        float caught = 0f, freed = 0f, thrown = 0f;
        string caughtIn = "nothing";
        N.Vector3 last = was, moved = N.Vector3.Zero;
        void Leaving()
        {
            N.Vector3 step = v.Body.InParentPosition - last;
            float jump = N.Vector3.Distance(step, moved);
            (last, moved) = (v.Body.InParentPosition, step);
            if (last.Y - was.Y > 0.5f || lift.Phase == LiftOffPhase.Cutting) return;
            thrown = MathF.Max(thrown, jump);
            freed = MathF.Max(freed, Sunk(v, out _));
        }
        foreach (int x in Shot($"{what.Replace(' ', '-')}-3-cut"))
        {
            yield return x;
            Leaving(); // (it may climb already while its picture is taken)
        }
        // The world's dressing that stood on the ground the cut took (a banner, a table, a fence) went with it: nothing hangs on in the air.
        var world = _game.Zone.Planet;
        int over = 0, standing = 0;
        foreach (var it in world.Dress.Items)
        {
            if (it.Site == PoiGenerator.Gen.DressSite.Wall) continue;
            var (ax, az) = it.Across;
            double half = it.Site == PoiGenerator.Gen.DressSite.Span ? it.Length / 2 : 0;
            bool on = false;
            foreach (double k in new[] { 0, -1, 1 })
            {
                double fx = it.X + ax * half * k, fz = it.Z + az * half * k;
                Vector3 foot = world.NearestCopy(new Vector3((float)fx, 0f, (float)fz), v.Body.InParentPosition.ToGodot());
                float top = world.Terrain.Natural(fx, fz);
                on |= lift.Plan.Cells.Any(c => c.X == (int)MathF.Floor(foot.X) && c.Z == (int)MathF.Floor(foot.Z) && c.Y + 1 >= top - 1.5f);
            }
            if (!on) continue;
            over++;
            if (!world.Felled.Contains(PlanetSurface.Infra.InfraLayer.DressId(it))) standing++;
        }
        Check(standing == 0, $"{what}: nothing of the world's dressing is left standing on the ground the cut took ({over} pieces stood over it, {standing} left)");
        bool hover = s(v).Mode == CoreMode.Hover;
        for (int i = 0; i < 60 * 60 && (lift.Phase == LiftOffPhase.Cutting || lift.Phase == LiftOffPhase.Climbing && !hover); i++)
        {
            yield return 0;
            Leaving();
        }
        IEnumerable<int> Rising(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Leaving();
                if (i % 5 == 0 && v.Body.InParentPosition.Y - was.Y > 0.5f && Sunk(v, out string into) is var deep && deep > caught) (caught, caughtIn) = (deep, into);
                yield return 0;
            }
        }
        if (hover) // cut free, its pilot has it: up on its plates as they take it
        {
            _game.Controls.Hold(Key.Space);
            foreach (int x in Rising(300)) yield return x;
            _game.Controls.Hold(Key.Space, false);
        }
        Check(freed < 0.05f && thrown < 0.05f,
            $"{what}: as it leaves the bed it lay in, the ground doesn't push it: none of it stands in the hull (at most {freed * 100f:F0} cm) and no tick throws it (its movement changes by {thrown * 100f:F1} cm a tick at most)");
        float gained = v.Body.InParentPosition.Y - was.Y, clear = float.MaxValue;
        foreach (var (p, _) in s(v).Cells())
            if (surface.TryGetValue(p, out float top)) clear = MathF.Min(clear, v.ToWorld(StructureBridge.CellCenter(s(v), p)).Y - s(v).Grid.CellSize * 0.5f - top);
        if (hover)
            Check(_game.Survivor.Seated == v && gained > 0.5f && caught < 0.05f,
                $"{what}: cut free, its pilot has it and its plates lift it, catching on nothing on the way ({caught * 100f:F0} cm in {caughtIn}; {gained:F1} m up of a {lift.Plan.Climb:F1} m climb to clear its crater, ride height {v.Flight?.Stats?.RideHeight:F1} m; its lowest block {clear:F1} m over the top of the ground that was over it)");
        else
            Check(lift.Phase == LiftOffPhase.Done && lift.Stalls == 0 && gained >= lift.Plan.Climb - 0.1f && clear > 0f,
                $"{what}: under its own thrust it climbs straight up out of its crater ({gained:F1} m gained of a {lift.Plan.Climb:F1} m climb, its lowest block {clear:F1} m over the top of the ground that was over it, {lift.Stalls} stalls, {lift.Sideways:F2} m sideways)");
    }

    /// <summary>
    /// The top of the ground over each block before anything is cut (the top of the highest solid cell in its column, within
    /// the climb's limit): what "out of its crater" is measured against.
    /// </summary>
    Dictionary<Int3, float> Surface(Vessel v)
    {
        var surface = new Dictionary<Int3, float>();
        foreach (var (p, _) in s(v).Cells())
        {
            Vector3 c = v.ToWorld(StructureBridge.CellCenter(s(v), p));
            int x = (int)MathF.Floor(c.X), z = (int)MathF.Floor(c.Z), top = int.MinValue;
            for (int y = (int)MathF.Floor(c.Y); y < c.Y + Vessel.LiftRules.MaxClimb; y++)
                if (Solid(new TerrainDigging.Terrain.Int3(x, y, z))) top = y;
            if (top != int.MinValue) surface[p] = top + 1f;
        }
        return surface;
    }

    /// <summary>
    /// The bunker as the owner fitted it: a command chair, a generator, a container with fuel and a gyro on its core. Switched to
    /// Hover and to Flight with nothing to lift it, it stays keyed in; given thrusters to just under its weight nothing is cut;
    /// one more and it lifts off.
    /// </summary>
    IEnumerable<int> Bunker()
    {
        Vessel v = _game.Bunker.Ruin;
        Structure st = v.Structure;
        GD.Print($"-- the bunker: {st.Count} blocks, core {st.Core != null} --");
        IEnumerable<Int3> Floor() { for (int x = -3; x <= 3; x++) for (int z = -2; z <= 2; z++) yield return new Int3(x, 1, z); }
        bool fitted = Put(st, "command-chair", Floor().OrderBy(c => Math.Abs(c.X) + Math.Abs(c.Z)))
            & Put(st, "generator-t1", Floor().Reverse()) & Put(st, "container-t1", Floor().Reverse()) & Put(st, "gyro-t1", Floor());
        v.ApplyEdits();
        int fuel = v.Storage.Add("biofuel", 40);
        foreach (int x in _drive.Wait(10)) yield return x;
        Dictionary<Int3, float> surface = Surface(v);
        Vector3 site = v.ToWorld(N.Vector3.Zero);
        float ground = _game.Zone.Grounds.Top(site.X, site.Z);
        Frame(site, ground);
        foreach (int x in Shot("bunker-1-base")) yield return x;

        // Both modes in turn, Hover first unless --first=flight (each the first switch out of Base on some run).
        bool flightFirst = OS.GetCmdlineUserArgs().Contains("--first=flight");
        foreach (CoreMode mode in flightFirst ? new[] { CoreMode.Flight, CoreMode.Hover, CoreMode.Flight } : new[] { CoreMode.Hover, CoreMode.Flight })
            foreach (int x in NoLift(v, mode, "the bunker")) yield return x;
        foreach (int x in Shot("bunker-2-flight")) yield return x;

        // Thrusters set into the ground beside it, as the build tool would: big ones while far short, then small ones, to just over its weight.
        var round = new List<Int3>();
        for (int y = 0; y <= 6; y++) for (int x = -7; x <= 7; x++) for (int z = -6; z <= 6; z++) round.Add(new Int3(x, y, z));
        int big = UpRot(st.Catalogue, "thruster-t4"), small = UpRot(st.Catalogue, "thruster-t1"), thrusters = 0;
        float margin = float.NaN;
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        Int3? last = null;
        while (thrusters < 80 && margin <= 0f)
        {
            bool far = margin < -14000f;
            last = Place(st, far ? "thruster-t4" : "thruster-t1", round, far ? big : small);
            if (last == null) break;
            thrusters++;
            foreach (int x in Margin(v, m => margin = m)) yield return x;
        }
        int gyros = st.Blocks().Count(b => st.TypeOf(b.block).Function == "gyro");
        Check(fitted && fuel > 0 && gyros > 0 && thrusters > 0 && margin > 0f && v.Powered,
            $"the bunker fitted: a command chair, a generator, {fuel} fuel in its container, {gyros} gyro(s) and {thrusters} thrusters facing up, powered (lift margin {margin:+0;-0} kN by the flight model's own numbers)");
        if (last is not Int3 tipping) yield break;

        // The last small thruster off: just under its weight.
        Building.Remove(st, tipping, null);
        float under = float.NaN;
        foreach (int x in Margin(v, m => under = m)) yield return x;
        float most = 0f, fastest = 0f;
        int cut = 0;
        foreach (int x in Throttle(v, 120, v.Body.InParentPosition, (m, f, c) => (most, fastest, cut) = (m, f, c))) yield return x;
        string said = v.Controller?.ConsoleMessage ?? "";
        Check(under < 0f && cut == 0 && v.Lifting == null && most < 0.01f && said.Length > 0,
            $"the bunker, thrust just under its weight ({under:+0;-0} kN): throttled up, nothing is cut, it stays, and the console says why ('{said}', {cut} cells cut)");

        // Back on: just over.
        Put(st, "thruster-t1", new[] { tipping }, small);
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        foreach (int x in Lift(v, "the bunker", surface, margin)) yield return x;
        Frame(site, ground);
        foreach (int x in Shot("bunker-4-out")) yield return x;
        _game.Survivor.StandUp();
    }

    /// <summary>Places a block at the first of the cells that takes it, and says where.</summary>
    static Int3? Place(Structure s, string id, IEnumerable<Int3> cells, int rot)
    {
        foreach (Int3 c in cells)
            if (Building.Place(s, c, Building.Make(s, s.Catalogue.Type(id), null, rot), Claim.Sleepers) == PlaceError.None) return c;
        return null;
    }

    /// <summary>
    /// Open, even ground near a point (no spire, overhang or bank within 5 m: the ground's top and its undug height within 2.5 m of each
    /// other all round): the first of rings of spots round it, out to 110 m, with the highest and lowest ground within 3 m; null if none.
    /// </summary>
    (Vector3 At, float High, float Low)? OpenGround(Vector3 near)
    {
        for (int k = 0; k < 64; k++)
        {
            Vector3 spot = near + (k == 0 ? Vector3.Zero : new Vector3(MathF.Cos(k * 0.785f), 0f, MathF.Sin(k * 0.785f)) * (14f * (1 + k / 8)));
            float high = float.MinValue, low = float.MaxValue, most = float.MinValue, least = float.MaxValue;
            for (int x = -5; x <= 5; x++)
                for (int z = -5; z <= 5; z++)
                {
                    float top = _game.Zone.Grounds.Top(spot.X + x, spot.Z + z), natural = _game.Zone.Grounds.Natural(spot.X + x, spot.Z + z);
                    (most, least) = (MathF.Max(most, MathF.Max(top, natural)), MathF.Min(least, MathF.Min(top, natural)));
                    if (Math.Abs(x) <= 3 && Math.Abs(z) <= 3) (high, low) = (MathF.Max(high, top), MathF.Min(low, top));
                }
            if (most - least <= 2.5f) return (spot, high, low);
        }
        return null;
    }

    /// <summary>
    /// A hover base built into the ground beside the start, its top <paramref name="under"/> m under the ground (its blocks in
    /// the ground, earth over it): switched to Hover with no power it stays keyed in. Powered, its plates (3 m of ride height)
    /// lift it: buried within their reach it is cut free and comes out on them, catching on nothing; buried past it, it is trapped: nothing is cut,
    /// it stays at 0 m/s and the console says so. Set in tilted by <paramref name="lean"/> degrees (a longer one), its plates turn it to the
    /// ground under them as it comes up.
    /// </summary>
    IEnumerable<int> Hovering(float under, Vector3 off, float lean = 0f)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var b = new Structure(cat) { Name = "Move Hover" };
        // Every block goes on by the placement check: a deck, a plate under each corner of it (a plate hangs under what it lifts), its devices on top, and capacitors for all it runs at once.
        void Put(int x, int y, int z, string id)
        {
            if (Building.Place(b, new Int3(x, y, z), Building.Make(b, cat.Type(id)), Claim.Sleepers) is var no and not PlaceError.None)
                throw new InvalidOperationException($"the buried hover base's {id} doesn't go on at ({x}, {y}, {z}): {no}");
        }
        int half = lean > 0f ? 3 : 2;
        Building.Place(b, Int3.Zero, Building.Make(b, cat.CoreType), Claim.Sleepers);
        foreach (var (x, z) in Enumerable.Range(-half, 2 * half + 1).SelectMany(x => Enumerable.Range(-2, 5).Select(z => (x, z))).Where(c => c != (0, 0)).OrderBy(c => Math.Abs(c.x) + Math.Abs(c.z))) Put(x, 0, z, "iron-plated");
        foreach (int x in new[] { -half, half - 1 })
            foreach (int z in new[] { -2, 1 }) Put(x, -1, z, "hover-t2");
        Put(2, 1, 1, "generator-t1");
        Put(-2, 1, 1, "container-t1");
        Put(0, 1, -1, "command-chair");
        Put(2, 1, -2, "thruster-t1");
        b.Mode = CoreMode.Hover; // (its bank is for what it runs there)
        CoreCraft.Bank(b, cat);
        b.DirtyChunks.Clear();
        Vector3 at = _game.Start + off;
        if (OpenGround(_game.Start + off) is not { } open) { Fail($"set-up: no open, even ground for a buried hover base round {_game.Start + off}"); yield break; }
        (at, float high, float low) = open;
        // Buried within reach: its top that far under the highest ground over it. Past reach: that far under the lowest.
        float ground = under < 3f ? high : low;
        at.Y = ground - under - 1.5f; // its floor's middle; its top 1.5 m over that
        Vessel v = Vessel.SpawnBase(_game.Zone, b, at.ToNumerics(), 0f);
        if (lean > 0f)
        {
            v.Body.InParentRotation = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, Mathf.DegToRad(lean));
            v.Binding.Teleport();
        }
        v.ClearGround(); // its blocks set into the ground, as the build tool sets them
        v.Storage.Add("biofuel", 40);
        v.PowerOn = false;
        foreach (int x in _drive.Wait(10)) yield return x;
        Dictionary<Int3, float> surface = Surface(v);
        Frame(at, ground);
        string what = lean > 0f ? "a hover base buried tilted within its plates' reach" : under < 3f ? "a hover base buried within its plates' reach" : "a hover base buried past its plates' reach";
        foreach (int x in NoLift(v, CoreMode.Hover, what)) yield return x;
        v.PowerOn = true;
        float margin = float.NaN;
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        GD.Print($"  (powered: lift margin {margin:+0;-0} kN by the flight model's own numbers, ride height {v.Flight?.Stats?.RideHeight:F1} m)");
        if (!(margin > 0f && v.Powered))
        {
            Fail($"set-up: the buried hover base's plates don't lift it (lift margin {margin:+0;-0} kN, powered {v.Powered})");
            yield break;
        }
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        if (under < 3f) foreach (int x in Lift(v, what, surface, margin)) yield return x;
        if (lean > 0f)
        {
            foreach (int x in _drive.Wait(180)) yield return x;
            foreach (int x in Shot("hover-tilted-out")) yield return x;
            GD.Print($"  (it lay at {lean:F0}° and hovers at {Mathf.RadToDeg(MathX.Angle(MathX.Up(v.Body.WorldRotation), N.Vector3.UnitY)):F1}°, as the ground under its plates and its own hole lie)");
        }
        if (under >= 3f)
        {
            float most = 0f, fastest = 0f;
            int cut = 0;
            foreach (int x in Throttle(v, 180, v.Body.InParentPosition, (m, f, c) => (most, fastest, cut) = (m, f, c))) yield return x;
            string said = v.Controller?.ConsoleMessage ?? "";
            Check(cut == 0 && v.Lifting == null && most < 0.01f && fastest < 0.05f && said.Contains("TRAPPED"),
                $"{what}, throttled up with its plates' lift (+{margin:F0} kN): it is trapped, nothing is cut, it stays at 0 m/s, and the console says so ('{said}', {cut} cells cut, moved {most:F2} m, fastest {fastest:F2} m/s)");
        }
        _game.Survivor.StandUp();
    }

    /// <summary>
    /// A ship come to rest inside a building, its pilot seated, as the owner's was once the building's collision stood round it
    /// (how it got in is T4.8's: here it is put there, landed, with the pilot in the chair). Its pilot stands up.
    /// </summary>
    IEnumerable<int> StandUp()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Move Skiff", Mode = CoreMode.Flight };
        Building.Place(s, Int3.Zero, Building.Make(s, cat.CoreType), Claim.Sleepers);
        List<Int3> floor = Enumerable.Range(-2, 5).SelectMany(x => Enumerable.Range(-2, 5).Select(z => new Int3(x, 0, z))).OrderBy(c => Math.Abs(c.X) + Math.Abs(c.Z)).ToList(), deck = floor.Select(c => c + Int3.UnitY).ToList();
        bool fitted = floor.Skip(1).All(c => Put(s, "iron-plated", new[] { c })) & Put(s, "command-chair", deck) & Put(s, "generator-t1", deck) & Put(s, "container-t1", deck) & Put(s, "thruster-t1", deck);
        CoreCraft.Bank(s, cat);
        if (!fitted) { Fail("set-up: the ship's devices don't go on it"); yield break; }
        s.DirtyChunks.Clear();
        Vector3 pad = _game.Start + new Vector3(30f, 0f, 0f);
        pad.Y = _game.Zone.Grounds.Top(pad.X, pad.Z);
        Vessel v = Vessel.Spawn(_game.Zone, s, (pad + Vector3.Up * 3f).ToNumerics(), 0f, landed: true);
        v.Storage.Add("biofuel", 40);
        foreach (int x in _drive.Wait(10)) yield return x;
        if (!_game.Survivor.Sit(v))
        {
            Fail("set-up: the pilot could not sit in the ship");
            yield break;
        }

        // A building, solid, standing round the ship's middle: its deck 2 m up inside it.
        var b = new Structure(cat) { Name = "Move Building" };
        for (int x = -1; x <= 1; x++)
            for (int y = 0; y <= 3; y++)
                for (int z = -1; z <= 1; z++) b.Set(new Int3(x, y, z), Building.Make(b, cat.Type("iron-plated")));
        b.Set(new Int3(0, 4, 0), Building.Make(b, cat.CoreType));
        b.DirtyChunks.Clear();
        Vessel.SpawnBase(_game.Zone, b, pad.ToNumerics() + new N.Vector3(0f, 0.5f, 0f), 0f);
        foreach (int x in _drive.Wait(10)) yield return x;
        N.Vector3 inside = pad.ToNumerics() + new N.Vector3(0f, 2.5f, 0f);
        v.Controller.PlaceLanded(v.Body, inside, 0f);
        v.Binding.Teleport();
        N.Vector3 last = v.Body.InParentPosition;
        float step = 0f;
        IEnumerable<int> Watch(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                yield return 0;
                step = MathF.Max(step, N.Vector3.Distance(v.Body.InParentPosition, last));
                last = v.Body.InParentPosition;
            }
        }
        foreach (int x in Watch(60)) yield return x;
        Frame(inside.ToGodot(), pad.Y);
        foreach (int x in Shot("standup-1-seated")) yield return x;
        _game.Survivor.StandUp();
        foreach (int x in Watch(120)) yield return x;
        foreach (int x in Shot("standup-2-stood")) yield return x;
        Check(step < 0.05f && _game.Survivor.Seated == null,
            $"a pilot who stands up does not move the ship, nor does the building it is in (its largest step in a tick {step:F2} m, {N.Vector3.Distance(v.Body.InParentPosition, inside):F2} m from where it was, {v.Body.InParentPosition.Y - inside.Y:+0.00;-0.00} m up)");
    }

    /// <summary>
    /// A long wreck lying tilted, claimed and switched to fly: held in its ground only by ground that is in or over its blocks. Clear of the
    /// ground its pilot has it at once, though it could swing into the ground as it levels; its low end in the ground, it is held.
    /// </summary>
    IEnumerable<int> Leaning()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        Vector3 pad = new Playthrough(_game).FlatSpot(_game.Start, 30f, span: 12f), from = _game.Survivor.WorldFeet;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X, pad.Z + 9f) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        if (!_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true)) { Fail($"set-up: the ground at {pad} never came in solid"); yield break; }
        const float lean = 25f;
        N.Quaternion leant = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, Mathf.DegToRad(lean));
        foreach (var (what, over, held) in new[] { ("clear of the ground", 0.3f, false), ("its low end in the ground", -2f, true) })
        {
            var s = new Structure(cat) { Name = "Leaning Hull" };
            for (int x = -12; x <= 12; x++)
                for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
            s.DirtyChunks.Clear();
            // Its lowest point this far over the ground under it.
            float cell = s.Grid.CellSize, corner = cell * 0.5f * (MathF.Cos(Mathf.DegToRad(lean)) + MathF.Sin(Mathf.DegToRad(lean)));
            float up = s.Cells().Max(c =>
            {
                Vector3 at = N.Vector3.Transform(StructureBridge.CellCenter(s, c.Item1), leant).ToGodot();
                return new[] { -corner, 0f, corner }.Max(dx => _game.Zone.Grounds.Top(pad.X + at.X + dx, pad.Z + at.Z)) - (at.Y - corner);
            });
            Vessel v = Vessel.SpawnGroundWreck(_game.Zone, s, new N.Vector3(pad.X, up + over, pad.Z), leant);
            string why = v.ClaimWith(new Int3(0, 1, 0));
            v.SwitchMode(CoreMode.Flight);
            bool was = v.Held;
            if (_shots != null)
            {
                Vector3 mid = v.Body.WorldPosition.ToGodot(), eye = mid + new Vector3(3f, 4f, 17f);
                _game.FixedCamera = new Transform3D(Basis.LookingAt((mid - eye).Normalized(), Vector3.Up), eye);
                foreach (int x in Shot(held ? "leaning-in-the-ground" : "leaning-clear")) yield return x;
                _game.FixedCamera = null;
            }
            Check(why == null && was == held, held
                ? $"a long wreck tilted, its low end in the ground, claimed and switched to fly is held there (held {was}{(why == null ? "" : ", " + why)}; {lean:F0}°, {-over:F1} m in)"
                : $"a long wreck tilted, clear of the ground, claimed and switched to fly isn't held by ground it could only swing into (held {was}{(why == null ? "" : ", " + why)}; {lean:F0}°, {over:F1} m over it)");
            _game.Zone.Remove(v);
            yield return 0;
        }
        // A crashed ship's biggest piece, lying level and lying tilted: tens of thousands of blocks. However it lies its ground takes as long to ask, only what is in and over each block
        // being asked about (tilted, each was once asked about all it could swing through: nine seconds and more, minutes for a warship's wreck). What is over that is the same for both, its new body's.
        Structure big = Hulk();
        var times = new List<double>();
        bool taken = true;
        foreach (float roll in new[] { 0f, 10f })
        {
            N.Quaternion laid = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, Mathf.DegToRad(roll));
            float top = big.Cells().Max(c => { Vector3 at = N.Vector3.Transform(StructureBridge.CellCenter(big, c.Item1), laid).ToGodot(); return _game.Zone.Grounds.Top(pad.X + at.X, pad.Z + at.Z) - at.Y; });
            Vessel hulk = Vessel.SpawnGroundWreck(_game.Zone, big, new N.Vector3(pad.X, top - 3f, pad.Z), laid);
            Block core = Building.Make(big, cat.Type("core"));
            Int3 free = big.Cells().SelectMany(c => new[] { new Int3(c.Item1.X, c.Item1.Y + 1, c.Item1.Z), new Int3(c.Item1.X + 1, c.Item1.Y, c.Item1.Z) }).First(c => Building.Check(big, c, core) == PlaceError.None);
            taken &= hulk.ClaimWith(free) == null;
            double start = PlanetSurface.FrameProbe.Cycles();
            hulk.SwitchMode(CoreMode.Flight);
            times.Add((PlanetSurface.FrameProbe.Cycles() - start) / PlanetSurface.FrameProbe.CyclesPerMs);
            taken &= hulk.Held;
            _game.Zone.Remove(hulk);
            Building.SetCoreMode(big, CoreMode.Base);
            big.Clear(free); // a wreck again, for the next
            yield return 0;
        }
        Check(taken && times[1] - times[0] < 1500, $"a big wreck in the ground, claimed and switched to fly, takes no longer lying tilted than lying level ({big.Count} blocks, held {taken}: level {times[0]:F0} ms, tilted {times[1]:F0} ms of the main thread's own time, at most 1500 more)");
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>
    /// A long ship lying in the ground, level or tilted with its low end in it, lifted off by its pilot: the ground cut is what its straight climb meets, and it
    /// climbs out of it at the angle it lay at, its pilot levelling it once it is up (nothing levels a flying hull by itself).
    /// </summary>
    IEnumerable<int> LongShip(float lean)
    {
        string what = lean > 0f ? "a long ship lying tilted" : "a long ship lying level", shot = lean > 0f ? "tilted" : "level";
        Vector3 pad = new Playthrough(_game).FlatSpot(_game.Start, lean > 0f ? 30f : 75f, span: 12f), from = _game.Survivor.WorldFeet;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X, pad.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        var (s, seat, fitted) = LongHull();
        foreach (int x in Playthrough.ClearPad(_game.Zone, pad, s)) yield return x; // (its ends reach under the trees round the spot, and it came up into a crown)
        N.Quaternion leant = N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, Mathf.DegToRad(lean));
        float up = s.Cells().Max(c => { Vector3 at = N.Vector3.Transform(StructureBridge.CellCenter(s, c.Item1), leant).ToGodot(); return _game.Zone.Grounds.Top(pad.X + at.X, pad.Z + at.Z) - at.Y; });
        Vessel v = Vessel.SpawnGroundWreck(_game.Zone, s, new N.Vector3(pad.X, up - 2f, pad.Z), leant);
        N.Vector3 lay = v.Body.WorldPosition;
        string why = v.ClaimWith(seat);
        int fuel = v.Storage.Add("biofuel", 40);
        Dictionary<Int3, float> surface = Surface(v);
        v.SwitchMode(CoreMode.Flight);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        float margin = float.NaN;
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        if (why != null || !fitted || fuel == 0 || !v.Held || !(margin > 0f)) { Fail($"set-up: {what} isn't one that lies held in the ground and can lift ({why ?? "claimed"}, fitted {fitted}, {fuel} fuel, held {v.Held}, lift margin {margin:F0} kN)"); yield break; }
        Vector3 mid = v.Body.WorldPosition.ToGodot(), eye = mid + new Vector3(4f, 9f, 24f);
        _game.FixedCamera = new Transform3D(Basis.LookingAt((mid - eye).Normalized(), Vector3.Up), eye);
        foreach (int x in Shot($"{shot}-1-lying")) yield return x;
        _game.Survivor.Sit(v);
        float Leans() => Mathf.RadToDeg(MathX.Angle(MathX.Up(v.Body.WorldRotation), N.Vector3.UnitY));
        float was = Leans();
        foreach (int x in Lift(v, what, surface, margin)) yield return x;
        foreach (int x in Shot($"{shot}-4-out")) yield return x;
        float now = Leans(), sunk = Sunk(v, out string into);
        Check(v.Lifting is { Phase: LiftOffPhase.Done } lift && MathF.Abs(now - was) < 0.5f && lift.Sideways < 0.5f && sunk < 0.05f,
            $"{what} comes out of the ground at the angle it lay at, straight up and touching nothing ({was:F1}° before, {now:F1}° after, {v.Lifting?.Sideways ?? -1f:F2} m aside, {sunk * 100f:F0} cm in {into}; {v.Lifting?.Plan.Cells.Count ?? 0} m³ cut)");
        foreach (int x in LetDown(v, what, lay)) yield return x;
        foreach (int x in Shot($"{shot}-5-down")) yield return x;
        _game.Survivor.StandUp();
        _game.FixedCamera = null;
        _game.Zone.Remove(v);
        yield return 0;
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>A deck 25 m long with jets every way (twice its weight up, its weight every other way) and no core: the cell one goes in, and whether all of it went on.</summary>
    (Structure Hull, Int3 Seat, bool Fitted) LongHull()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        float gravity = _game.Zone.Physics.Zone.Strength;
        // A deck 25 m long, its devices along the middle of it, and jets every way: twice its weight up, its weight every other way (it climbs across its own floor).
        var s = new Structure(cat) { Name = "Tilted Hull", Mode = CoreMode.Flight };
        for (int x = -12; x <= 12; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        var seat = new Int3(0, 1, 0);
        s.SetCore(seat, Building.Make(s, cat.CoreType), Claim.Sleepers);
        List<Int3> deck = Enumerable.Range(1, 3).SelectMany(y => Enumerable.Range(-12, 25).OrderBy(Math.Abs).SelectMany(x => new[] { 0, -1, 1, -2, 2 }.Select(z => new Int3(x, y, z)))).ToList();
        bool fitted = Put(s, "command-chair", deck) & Put(s, "container-t1", deck) & Put(s, "gyro-t1", deck) & Put(s, "generator-t1", deck) & Put(s, "generator-t1", deck);
        int Pushing(Dir way) => Enumerable.Range(0, 24).First(r => Orientations.ToWorld(r, Dir.NegZ) == way);
        for (int k = 0; k < 60; k++)
        {
            StructureStats st = StructureStats.Compute(s);
            var short_ = Dirs.All.Where(d => st.Thrust[(int)d] < st.Mass * gravity * (d == Dir.PosY ? 2.0 : 1.0)).ToList();
            if (short_.Count == 0) break;
            fitted &= Put(s, "thruster-t2", deck, Pushing(short_[0]));
        }
        CoreCraft.Bank(s, cat);
        Building.SetCoreMode(s, CoreMode.Base);
        s.Clear(seat); // a wreck has none: it is claimed below
        s.DirtyChunks.Clear();
        return (s, seat, fitted);
    }

    /// <summary>
    /// Cut free and climbed clear, a hull is let down again on the spot it lay on by its pilot: it settles in the hole it left, thrown by nothing on the way and
    /// unharmed, and no more ground goes for it.
    /// </summary>
    IEnumerable<int> LetDown(Vessel v, string what, N.Vector3 lay)
    {
        float harm = v.Body.Damage, thrown = 0f, most = 0f;
        int blocks = v.Structure.Count, ground = _game.Zone.Edits.Terrain.Store.RemovedCount;
        N.Vector3 last = v.Body.WorldPosition, moved = N.Vector3.Zero;
        bool first = true;
        for (int i = 0; i < 40 * 60 && v.Controller is { Frozen: false }; i++)
        {
            // Down a metre a second, hands off once it touches.
            float sinks = v.Body.InParentVelocity.Y;
            bool down = v.Body.OnFloor || v.Controller.Gear?.Attached == true;
            _game.Controls.Hold(Key.Ctrl, !down && sinks > -0.8f);
            _game.Controls.Hold(Key.Space, !down && sinks < -1.4f);
            yield return 0;
            N.Vector3 step = v.Body.WorldPosition - last;
            // (Upward: what stands in it or bounces it; its jets and its touching down slow a sinking hull.)
            if (!first && step.Y > MathF.Max(0f, moved.Y)) thrown = MathF.Max(thrown, step.Y - MathF.Max(0f, moved.Y));
            (last, moved, first) = (v.Body.WorldPosition, step, false);
        }
        _game.Controls.ReleaseAll();
        N.Vector3 rests = v.Body.WorldPosition;
        for (int i = 0; i < 180; i++)
        {
            yield return 0;
            most = MathF.Max(most, N.Vector3.Distance(v.Body.WorldPosition, rests));
        }
        float sunk = Sunk(v, out string into), aside = MathX.Flat(rests - lay).Length();
        Check(v.Controller?.Frozen == true && thrown < 0.05f && most < 0.02f && sunk < 0.05f && v.Body.Damage - harm < 1e-5f && v.Structure.Count == blocks && _game.Zone.Edits.Terrain.Store.RemovedCount == ground,
            $"{what}, let down again where it lay: it settles in its own hole, thrown by nothing and unharmed ({rests.Y - lay.Y:F2} m over where it lay, {aside:F1} m aside, at rest {v.Controller?.Frozen}, thrown up {thrown * 100f:F1} cm in a tick at most, {most * 100f:F1} cm moved in the 3 s after, {sunk * 100f:F0} cm in {into}, damage {v.Body.Damage - harm:F5}, {blocks - v.Structure.Count} blocks lost, {_game.Zone.Edits.Terrain.Store.RemovedCount - ground} cells dug)");
    }

    /// <summary>A hull that only stands on the ground, its belly on the highest of it, flies off with nothing cut: it isn't in the ground at all.</summary>
    IEnumerable<int> Standing()
    {
        Vector3 pad = new Playthrough(_game).FlatSpot(_game.Start, 120f, span: 12f), from = _game.Survivor.WorldFeet;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X, pad.Z + 14f) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        var (s, seat, fitted) = LongHull();
        foreach (int x in Playthrough.ClearPad(_game.Zone, pad, s)) yield return x; // (its ends reach under the trees round the spot, and it came up into a crown)
        float high = s.Cells().Max(c => { Vector3 at = StructureBridge.CellCenter(s, c.Item1).ToGodot(); return Enumerable.Range(0, 9).Max(k => _game.Zone.Grounds.Top(pad.X + at.X + (k % 3 - 1) * 0.5f, pad.Z + at.Z + (k / 3 - 1) * 0.5f)); });
        Vessel v = Vessel.SpawnGroundWreck(_game.Zone, s, new N.Vector3(pad.X, high + 0.5f + 0.01f, pad.Z), N.Quaternion.Identity);
        string why = v.ClaimWith(seat);
        int fuel = v.Storage.Add("biofuel", 40), before = _game.Zone.Edits.Terrain.Store.RemovedCount;
        v.SwitchMode(CoreMode.Flight);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
        float margin = float.NaN;
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        if (why != null || !fitted || fuel == 0 || !(margin > 0f)) { Fail($"set-up: the ship standing on the ground can't fly ({why ?? "claimed"}, fitted {fitted}, {fuel} fuel, lift margin {margin:+0;-0} kN)"); yield break; }
        bool held = v.Held;
        _game.Survivor.Sit(v);
        N.Vector3 was = v.Body.WorldPosition;
        _game.Controls.Hold(Key.Space);
        for (int i = 0; i < 300; i++) yield return 0;
        _game.Controls.Hold(Key.Space, false);
        int dug = _game.Zone.Edits.Terrain.Store.RemovedCount - before;
        Check(!held && v.Lifting == null && dug == 0 && v.Body.WorldPosition.Y - was.Y > 1f, $"a long ship that only stands on the ground flies off with nothing cut (held {held}, {dug} cells dug, {v.Body.WorldPosition.Y - was.Y:F1} m up in 5 s)");
        _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        yield return 0;
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>
    /// A crashed liner's biggest piece, fitted with engines that lift it: its pilot throttles up, and working out what to cut round so many blocks stops no tick. While it is
    /// worked out its ground is dug at and it is built on, down in the ground: the cut is the one for the hull and the ground as they are by then.
    /// </summary>
    IEnumerable<int> BigCut()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        float gravity = _game.Zone.Physics.Zone.Strength;
        Vector3 from = _game.Survivor.WorldFeet;
        Structure big = Hulk(OS.GetCmdlineUserArgs().Contains("--huge")); // (--huge: the biggest liner's piece, by hand: over twice the blocks)
        // On open land that lies as level as any near under the whole of it, not only under its middle: a long hull over one narrow rock has no ground beside it.
        var (low, high) = big.Bounds();
        Vector3 one = StructureBridge.CellCenter(big, low).ToGodot(), other = StructureBridge.CellCenter(big, high).ToGodot(), middle = (one + other) / 2f, half = (other - one) / 2f;
        float Spread(Vector3 g)
        {
            float least = float.MaxValue, most = float.MinValue;
            for (float x = -half.X - 6f; x <= half.X + 6f; x += 4f)
                for (float z = -half.Z - 6f; z <= half.Z + 6f; z += 4f)
                {
                    float y = _game.Zone.Grounds.Natural(g.X + x, g.Z + z);
                    (least, most) = (MathF.Min(least, y), MathF.Max(most, y));
                }
            return most - least;
        }
        var play = new Playthrough(_game);
        Vector3 pad = default;
        float spread = float.MaxValue;
        for (int i = 0; i < 48 && spread > 6f; i++)
        {
            Vector3 spot = play.OpenSpot(_game.Start, 60f + i / 6 * 45f, half.Z + 8f, i % 6 * MathF.Tau / 6f);
            float across = Spread(spot);
            if (across < spread) (pad, spread) = (spot, across);
        }
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X + half.X + 8f, pad.Z) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        // Its core, a chair and a bank over its highest blocks, and on its sides (their exhausts under them, a face that holds nothing) the biggest thrusters there is room for,
        // till it lifts half as much again as its weight.
        List<Int3> tops = big.Cells().Select(c => c.Item1 + Int3.UnitY).Where(p => !big.Has(p)).OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(p.X) + Math.Abs(p.Z)).ToList();
        List<Int3> sides = big.Cells().SelectMany(c => new[] { Int3.UnitX, -Int3.UnitX, Int3.UnitZ, -Int3.UnitZ }.Where(d => !big.Has(c.Item1 + d)).SelectMany(d => Enumerable.Range(1, 5).Select(k => c.Item1 + d * k)))
            .Where(p => !big.Has(p)).Distinct().OrderByDescending(p => p.Y).ThenBy(p => Math.Abs(p.X) + Math.Abs(p.Z)).ToList();
        var jets = new[] { "thruster-t5", "thruster-t4", "thruster-t3", "thruster-t2" }.ToList();
        int pushesUp = Enumerable.Range(0, 24).First(q => Orientations.ToWorld(q, Dir.NegZ) == Dir.PosY);
        string missing = null;
        double lifts = 0; // (their own, as fitted: a hull's reads nothing till its bank feeds them)
        Building.SetCoreMode(big, CoreMode.Flight);
        Int3 seat = tops.First(p => Building.Check(big, p, Building.Make(big, cat.Type("core"))) == PlaceError.None);
        big.SetCore(seat, Building.Make(big, cat.CoreType), Claim.Sleepers);
        if (!Put(big, "command-chair", tops)) missing = "a chair";
        for (int k = 0; k < 120 && missing == null; k++)
        {
            StructureStats st = StructureStats.Compute(big);
            if (lifts < 1.5 * st.Mass * gravity)
            {
                // (One with no room left on it is not looked for again.)
                while (jets.Count > 0 && !Put(big, jets[0], sides, pushesUp)) jets.RemoveAt(0);
                if (jets.Count == 0) missing = $"thrusters ({lifts:F0} kN for {st.Mass * gravity:F0} of weight)";
                else lifts += cat.Type(jets[0]).Thrust;
            }
            else if (st.BankMW < st.AtOnceMW(CoreMode.Flight, gravity)) missing = Put(big, "capacitor-t3", tops) || Put(big, "capacitor-t1", tops) ? null : $"a bank ({st.BankMW:F0} of {st.AtOnceMW(CoreMode.Flight, gravity):F0} MW)";
            else break;
        }
        Building.SetCoreMode(big, CoreMode.Base);
        big.Clear(seat); // a wreck has none: it is claimed below
        big.DirtyChunks.Clear();
        GD.Print($"-- a big wreck fitted to fly: {big.Count} blocks, {string.Join(", ", big.Blocks().Where(b => !b.block.IsFiller && big.TypeOf(b.block).Id.StartsWith("thruster-t")).GroupBy(b => big.TypeOf(b.block).Id).Select(g => $"{g.Count()} {g.Key}"))} --");
        float top = big.Cells().Max(c => { Vector3 at = StructureBridge.CellCenter(big, c.Item1).ToGodot(); return _game.Zone.Grounds.Top(pad.X - middle.X + at.X, pad.Z - middle.Z + at.Z) - at.Y; });
        // A row of blocks out from its side, as far as it takes: the last with two metres of ground over it, and nothing else of it over that ground or beside it, so only the
        // new block's climb takes it. It lies as deep as that asks for.
        var columns = big.Cells().Select(c => (c.Item1.X, c.Item1.Z)).ToHashSet();
        bool Alone(Int3 p) => !Enumerable.Range(-2, 5).Any(x => Enumerable.Range(-2, 5).Any(z => columns.Contains((p.X + x, p.Z + z))));
        var rows = big.Cells().OrderBy(c => c.Item1.Y).SelectMany(c => new[] { Int3.UnitX, -Int3.UnitX, Int3.UnitZ, -Int3.UnitZ }.Where(d => !big.Has(c.Item1 + d)).Select(d => (At: c.Item1, d)))
            .Select(q => (q.At, q.d, Far: Enumerable.Range(1, 24).TakeWhile(k => !big.Has(q.At + q.d * k)).FirstOrDefault(k => k > 2 && Alone(q.At + q.d * k)))).Where(q => q.Far > 0).ToList();
        var lies = new N.Vector3(pad.X - middle.X, top, pad.Z - middle.Z);
        TerrainDigging.Terrain.Int3 Ground(Int3 p) => TerrainDigging.Terrain.Int3.Floor(lies + StructureBridge.CellCenter(big, p));
        (Int3 root, Int3 way, int far) = (default, default, 0);
        for (int deep = 3; deep <= 5 && far == 0; deep++) // (much deeper, and one so long has more ground over it than a lift-off may cut)
        {
            lies.Y = top - deep;
            (root, way, far) = rows.FirstOrDefault(q => Solid(Ground(q.At + q.d * q.Far + Int3.UnitY * 2)) && Building.Check(big, q.At + q.d, Building.Make(big, cat.Type("iron-plated"))) == PlaceError.None);
        }
        Vessel v = Vessel.SpawnGroundWreck(_game.Zone, big, lies, N.Quaternion.Identity);
        string why = v.ClaimWith(seat);
        v.SwitchMode(CoreMode.Flight);
        lies = v.Body.WorldPoint(N.Vector3.Zero);
        float margin = float.NaN;
        foreach (int x in Margin(v, m => margin = m)) yield return x;
        if (why != null || missing != null || !v.Held || !(margin > 0f) || far == 0) { Fail($"set-up: the big wreck isn't one that lies held in the ground, can lift and has ground beside it to build in ({why ?? "claimed"}, no room for {missing ?? "nothing"}, held {v.Held}, lift margin {margin:F0} kN, {big.Count} blocks, {rows.Count} rows to build, {top - lies.Y:F0} m down, {spread:F1} m of rise under it)"); yield break; }
        _game.Survivor.Sit(v);
        foreach (int x in _drive.Wait(60)) yield return x;
        int built = 0;
        PlaceError refused = PlaceError.None;
        N.Vector3 was = v.Body.WorldPosition;
        var dug = new List<TerrainDigging.Terrain.Int3>();
        int ticks = 0;
        float most = 0f;
        int steps = Engine.MaxPhysicsStepsPerFrame;
        Engine.MaxPhysicsStepsPerFrame = 1; // (a frame read is one tick's)
        var frames = new Frames { Split = new SystemSplit(_game, _game.Zone) };
        AddChild(frames);
        _game.Controls.Hold(Key.Space);
        for (; ticks < 900 && v.Lifting == null; ticks++)
        {
            v.Power.ChargeMJ = v.Power.CapacityMJ;
            yield return 0;
            frames.Tick = ticks;
            most = MathF.Max(most, N.Vector3.Distance(v.Body.WorldPosition, was));
            if (ticks == 10)
            {
                // Dug at, over its own blocks; built on, down in the ground.
                Int3 over = big.Cells().Select(c => c.Item1).First(p => !big.Has(p + Int3.UnitY) && Solid(Ground(p + Int3.UnitY)));
                dug = _game.Zone.Edits.DigCells(new[] { Ground(over + Int3.UnitY) }).Removed.Select(c => c.Cell).ToList();
                for (; built < far && (refused = Building.Place(big, root + way * (built + 1), Building.Make(big, cat.Type("iron-plated")), Claim.Sleepers)) == PlaceError.None; built++) { }
                v.ApplyEdits();
                frames.From = Engine.GetPhysicsFrames() + 2; // (the test's own digging and building, and what the hull does about it)
                yield return 0;
            }
        }
        _game.Controls.Hold(Key.Space, false);
        Engine.MaxPhysicsStepsPerFrame = steps;
        frames.Split.Leave();
        frames.QueueFree();
        CutPlan plan = v.Lifting?.Plan;
        Int3 end = root + way * far;
        int stands = Enumerable.Range(1, 12).Count(k => !big.Has(end + Int3.UnitY * k) && Solid(Ground(end + Int3.UnitY * k)));
        Check(plan is { Ok: true } && frames.Worst < 33.4 && most < 0.01f,
            $"a big wreck's pilot throttles up: what to cut round it is worked out with no tick stopped for it ({big.Count} blocks {top - lies.Y:F0} m down, {plan?.Cells.Count ?? 0} cells; the longest tick {frames.Worst:F1} ms of the main thread's own time, at tick {frames.At} of {ticks}: {frames.What}; not in it, the wreck's own drawing, {frames.Drawing:F1} ms at the most, and the collector, {frames.Collecting:F1}; {TickJobs.LateByName}{(plan == null ? $"; it never lifted off, its console: {v.Controller.ConsoleMessage}" : "")})");
        Check(plan != null && built == far && dug.Count > 0 && !plan.Cells.Any(dug.Contains) && stands == 0,
            $"dug at and built on while its cut is worked out, it is cut free as it is by then: none of what was dug, all of what is over the new blocks ({dug.Count} dug, {plan?.Cells.Count(dug.Contains) ?? -1} of them in the cut; {stands} cells left over the last of {far} new blocks, {built} of them built{(built < far ? $", the next refused: {refused}" : "")})");
        // Asked of tens of thousands of cells at once, on a worker: a little garbage for each stops every thread for a quarter of a second.
        GalHack.Terrain.Ground ground = _game.Zone.Grounds.Of(pad);
        List<TerrainDigging.Terrain.Int3> under = Enumerable.Range(0, 1000).Select(k => TerrainDigging.Terrain.Int3.Floor(new N.Vector3(pad.X + k % 10, pad.Y - 4f - k / 100, pad.Z + k / 10 % 10))).ToList();
        int digs = under.Count(c => ground.Check(c, TerrainDigging.Terrain.EditKind.Tool) == TerrainDigging.Terrain.Verdict.Removable);
        long made = GC.GetAllocatedBytesForCurrentThread();
        foreach (TerrainDigging.Terrain.Int3 c in under) ground.Check(c, TerrainDigging.Terrain.EditKind.Tool);
        made = GC.GetAllocatedBytesForCurrentThread() - made;
        Check(digs > 500 && made < 1000, $"asking the ground whether a cell can be dug leaves nothing for the collector ({made} bytes for {under.Count} cells, {digs} of them solid)");
        _game.Survivor.StandUp();
        _game.Zone.Remove(v);
        yield return 0;
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>
    /// Each frame's work as the frame ends and the longest of it, two things told apart, for they are there whatever a lift-off does: what a big wreck
    /// takes to be drawn, and the memory collector's stops (T4.10 has both).
    /// </summary>
    sealed partial class Frames : Node
    {
        public SystemSplit Split;
        public ulong From;
        public int Tick, At;
        public double Worst, Drawing, Collecting;
        public string What = "";

        public Frames() { ProcessPriority = 2_000_001; }

        public override void _Process(double delta)
        {
            if (Engine.GetPhysicsFrames() < From) return;
            double drawing = Split.LastOf(nameof(GalHack.Physics.Engine.Drawn)), collecting = Split.LastOf(nameof(GcPacer)), own = Split.LastOf() - drawing - collecting;
            (Drawing, Collecting) = (Math.Max(Drawing, drawing), Math.Max(Collecting, collecting));
            if (own > Worst) (Worst, At, What) = (own, Tick, Split.LastFrame(4));
        }
    }

    /// <summary>
    /// A crashed liner's biggest piece, 3 m down in the ground, its shapes all in the world and somebody beside it: claimed, switched to fly and taken away. It is a fixed body and becomes
    /// a craft's, so all its thousands of shapes go to another body at once: handed over as one list, no tick is stopped for it (T2.7: moved one by one they took 3 s).
    /// </summary>
    IEnumerable<int> BigFlown()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        Vector3 from = _game.Survivor.WorldFeet, pad = new Playthrough(_game).FlatSpot(_game.Start, 30f, span: 12f);
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X, pad.Z + 9f) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        var clock = new TickClock { Name = "Whole ticks", Share = () => StructureShapes.SpentMs, Waits = () => _game.Zone.Streamer.Arrivals.WaitTotalMs + TickJobs.TotalMs };
        AddChild(clock);
        foreach (bool huge in OS.GetCmdlineUserArgs().Contains("--huge") ? new[] { false, true } : new[] { false })
        {
            Structure big = Hulk(huge);
            for (int k = 0; k < 4 && !huge && big.Count < 40000; k++) // (a small liner's biggest piece is 37,000 to 47,000 blocks)
                if (Hulk() is var other && other.Count > big.Count) big = other;
            float top = big.Cells().Max(c => { Vector3 at = StructureBridge.CellCenter(big, c.Item1).ToGodot(); return _game.Zone.Grounds.Top(pad.X + at.X, pad.Z + at.Z) - at.Y; });
            Vessel hulk = Vessel.SpawnGroundWreck(_game.Zone, big, new N.Vector3(pad.X, top - 3f, pad.Z), N.Quaternion.Identity);
            for (int i = 0; i < 60 * 120 && hulk.PendingShapes > 0; i++) yield return 0;
            foreach (int x in _drive.Wait(120)) yield return x;
            int shapes = hulk.HullShapes.ShapeCount;
            if (hulk.PendingShapes > 0 || shapes < 1000) { Fail($"set-up: the wreck's shapes never came in ({shapes}, {hulk.PendingShapes} chunks to come)"); break; }
            Block core = Building.Make(big, cat.Type("core"));
            Int3 free = big.Cells().SelectMany(c => new[] { new Int3(c.Item1.X, c.Item1.Y + 1, c.Item1.Z), new Int3(c.Item1.X + 1, c.Item1.Y, c.Item1.Z) }).First(c => Building.Check(big, c, core) == PlaceError.None);
            clock.From();
            foreach (int x in _drive.Wait(60)) yield return x;
            string beside = $"beside it, nothing done, the longest tick {clock.Worst:F1} ms";

            yield return 0;
            clock.From();
            string why = hulk.ClaimWith(free);
            foreach (int x in _drive.Wait(60)) yield return x;
            GD.Print($"  (claimed: the longest tick {clock.Worst:F1} ms, tick {clock.At}: {clock.What}; the first four {clock.First()}. What is left in it without the shapes is mostly its rooms, found the first time: T4.10's row)");
            string took = $"{big.Count} blocks, {shapes} shapes; {beside}";
            if (huge) GD.Print($"  (the biggest there is, {took}; claimed, its shapes took {clock.WorstShare:F1} ms of a tick at most)");
            else Check(why == null && clock.WorstShare < 6, $"a big wreck in the ground, its shapes all in and somebody beside it, is claimed: its shapes take no more than 6 ms of any tick ({clock.WorstShare:F1} at most{(why == null ? "" : ", " + why)}; {took})");

            // Where a line down on it meets it, before and after.
            var (lo, hi) = big.Bounds();
            List<float> Tops() => Enumerable.Range(0, 81).Select(i =>
            {
                Vector3 at = hulk.ToWorld(new N.Vector3(Mathf.Lerp(lo.X, hi.X, (i % 9 + 0.5f) / 9f), hi.Y + 3f, Mathf.Lerp(lo.Z, hi.Z, (i / 9 + 0.5f) / 9f)) * big.Grid.CellSize);
                return WorldQuery.Of(_game.Zone).Ray(at, at + Vector3.Down * (hi.Y - lo.Y + 6f) * big.Grid.CellSize, Mask.Hulls, out QueryHit hit) && _game.Zone.Host.BodyOf(hit.Collider) == hulk.Body ? hit.Point.Y : float.NaN;
            }).ToList();
            List<float> was = Tops();
            foreach (int x in _drive.Wait(20)) yield return x; // (ticks before one frame count as one: the lines down on it aren't the switch's)
            PlanetSurface.Terrain.SolidQueue arrivals = _game.Zone.Streamer.Arrivals;
            arrivals.ResetStats();
            TickJobs.Reset();
            clock.From();
            hulk.SwitchMode(CoreMode.Flight);
            foreach (int x in _drive.Wait(60)) yield return x;
            List<float> now = Tops();
            int met = was.Count(y => !float.IsNaN(y)), off = Enumerable.Range(0, was.Count).Count(i => float.IsNaN(was[i]) != float.IsNaN(now[i]) || MathF.Abs(was[i] - now[i]) > 0.01f);
            string flown = $"the longest tick {clock.Worst:F1} ms, tick {clock.At}: {clock.What}; the first four {clock.First()}; its shapes {clock.WorstShare:F1}; ticks that waited for a worker's solids {arrivals.Waits}{(arrivals.Waits > 0 ? $", {arrivals.WaitWorstMs:F1} ms at most, for {arrivals.WorstWaitFor}" : "")}, for another answer {TickJobs.Waits}{(TickJobs.Waits > 0 ? $": {TickJobs.ByName}" : "")}";
            if (huge) GD.Print($"  (the biggest there is, switched to fly: {flown})");
            else Check(hulk.Held && hulk.Binding is HullBinding && clock.Worst < 33.4, $"claimed, it is switched to fly, and no tick is stopped for it ({flown}; {took})");
            Check(met > 20 && off == 0 && HullSolids.Amiss(hulk.HullShapes, hulk.Binding.Collider) == "",
                $"and the craft it has become is met where the wreck was ({met} of 81 lines down on it meet it, {off} other than before; the engine has {(HullSolids.Amiss(hulk.HullShapes, hulk.Binding.Collider) is { Length: > 0 } amiss ? amiss.ToUpperInvariant() : "every shape of it")})");

            yield return 0;
            clock.From();
            _game.Zone.Remove(hulk);
            foreach (int x in _drive.Wait(60)) yield return x;
            string went = $"the longest tick {clock.Worst:F1} ms, tick {clock.At}: {clock.What}; the first four {clock.First()}";
            if (huge) GD.Print($"  (the biggest there is, taken away: {went})");
            else Check(clock.Worst < 33.4, $"and taken out of the world, it stops no tick either ({went}; {took})");
            foreach (int x in Pressed(big, huge)) yield return x;
        }
        clock.QueueFree();
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>
    /// Whether the ground holds a hull is told from how high the ground stands under it, and is what its whole cut says, asked of every cell of the ground: a hull of plates with gaps in it, set
    /// down on this world's own ground at random, holes dug in it, deep in it, clear of it, level and tilted, and let down to touch it within a few cm.
    /// </summary>
    void Told()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var rng = Rolls.Of(nameof(Told));
        var s = new Structure(cat) { Name = "Plates", Mode = CoreMode.Flight };
        for (int k = 0; k < 420; k++) s.Set(new Int3(rng.Next(-11, 12), rng.Next(-2, 4), rng.Next(-20, 21)), Building.Make(s, cat.Type("iron-plated")));
        s.SetCore(new Int3(0, 5, 0), Building.Make(s, cat.CoreType), Claim.Sleepers);
        List<N.Vector3> cells = s.Cells().Select(c => StructureBridge.CellCenter(s, c.Item1)).ToList();
        float cell = s.Grid.CellSize;
        Vessel v = Vessel.Spawn(_game.Zone, s, (_game.Start + Vector3.Up * 60f).ToNumerics(), 0f, landed: true, stood: true); // (plates apart from each other: all that is asked of it is where they are)
        var bare = new CapitalRules.LiftoffData { MaxClimb = Vessel.LiftRules.MaxClimb, MaxCells = int.MaxValue, Margin = -0.05f, MinClimb = 0f, ClearBand = Vessel.LiftRules.ClearBand };
        N.Vector3 stood = v.Body.InParentPosition;
        N.Quaternion level = v.Body.InParentRotation;
        int held = 0, free = 0, touching = 0, touchingHeld = 0, wrong = 0;
        for (int i = 0; i < 240; i++)
        {
            Vector3 at = _game.Start + new Vector3(rng.Next(-90, 91) + rng.NextSingle(), 0f, rng.Next(-90, 91) + rng.NextSingle());
            at.Y = _game.Zone.Grounds.Top(at.X, at.Z);
            if (i % 12 == 0) _game.Zone.Edits.Dig(TerrainDigging.Terrain.Int3.Floor(at.ToNumerics()), 3f);
            N.Quaternion turn = i % 3 == 0 ? level
                : N.Quaternion.Normalize(N.Quaternion.CreateFromYawPitchRoll(rng.NextSingle() * 6f, (rng.NextSingle() - 0.5f) * 1.2f, (rng.NextSingle() - 0.5f) * 1.2f));
            float up = rng.NextSingle() * 34f - 6f;
            bool touches = i % 2 == 0;
            if (touches)
            {
                for (up = 40f; up > -6f && !Whole(up);) up -= 1f;
                for (up += 1f; up > -6f && !Whole(up);) up -= 0.05f;
                up += (rng.NextSingle() - 0.25f) * 0.1f;
            }
            bool all = Whole(up);
            (v.Body.InParentPosition, v.Body.InParentRotation) = (at.ToNumerics() + new N.Vector3(0f, up, 0f), turn);
            if (all) held++; else free++;
            if (touches) touching++;
            if (touches && all) touchingHeld++;
            if (v.KeyedIn() != all) wrong++;

            bool Whole(float over)
            {
                var boxes = cells.Select(c => new BlockBox(at.ToNumerics() + new N.Vector3(0f, over, 0f) + N.Vector3.Transform(c, turn), turn, new N.Vector3(cell * 0.5f))).ToList();
                return CutFree.Plan(boxes, bare, c => _game.Zone.Grounds.Check(c, TerrainDigging.Terrain.EditKind.Tool)) is var plan && (!plan.Ok || plan.Cells.Count > 0 || plan.DeepestBurial > 0f);
            }
        }
        (v.Body.InParentPosition, v.Body.InParentRotation) = (stood, level);
        _game.Zone.Remove(v);
        Check(wrong == 0 && held > 40 && free > 40 && touchingHeld > 20 && touching - touchingHeld > 20,
            $"whether the ground holds a hull is told as its whole cut tells it, wherever it is set ({wrong} of 240 told otherwise: {held} held and {free} not; {touching} just touching it, {touchingHeld} of them held)");
    }

    /// <summary>
    /// The same hull hung in the air with its long side half a metre from a wall and turned at it, as the flight rules turn one, a little a tick: its end comes to the wall and is pressed
    /// at it from then on, and where it would turn to is asked with no tick stopped for it (of each of its shapes, three times over, it took 60 ms and more).
    /// </summary>
    IEnumerable<int> Pressed(Structure big, bool huge)
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var (lo, hi) = big.Bounds();
        float cell = big.Grid.CellSize, side = (hi.X + 0.5f) * cell, half = MathF.Max(-lo.Z, hi.Z) * cell + 2f;
        Vector3 at = _game.Start + new Vector3(0f, 0f, 30f);
        at.Y = Enumerable.Range(-12, 25).SelectMany(x => Enumerable.Range(-12, 25).Select(z => _game.Zone.Grounds.Top(at.X + x * half / 12f, at.Z + z * half / 12f))).Max() + 20f - lo.Y * cell;
        var wall = new Structure(cat) { Name = "Wall", Mode = CoreMode.Base };
        for (int z = -(int)half - 4; z <= (int)half + 4; z++)
            for (int y = lo.Y - 2; y <= hi.Y + 2; y++)
                for (int x = 0; x <= 1; x++) wall.Set(new Int3(x, y, z), Building.Make(wall, cat.Type("iron-plated")));
        wall.SetCore(new Int3(2, 0, 0), Building.Make(wall, cat.CoreType), Claim.Sleepers);
        wall.DirtyChunks.Clear();
        big.DirtyChunks.Clear();
        Vessel stands = Vessel.SpawnBase(_game.Zone, wall, (at + Vector3.Right * (side + 0.5f + 0.5f * cell)).ToNumerics(), 0f);
        Vessel v = Vessel.Spawn(_game.Zone, big, at.ToNumerics(), 0f, landed: true, stood: true); // (a wreck's blocks stand as they came down)
        v.Controller.PlaceLanded(v.Body, at.ToNumerics(), 0f);
        v.Binding.Teleport();
        foreach (int x in _drive.Wait(60)) yield return x;
        N.Quaternion was = v.Body.InParentRotation;
        var steps = new List<double>();
        for (int i = 0; i < 120; i++)
        {
            v.Body.InParentRotation = N.Quaternion.Normalize(v.Body.InParentRotation * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, 0.01f));
            yield return 0;
            steps.Add(_game.Zone.Host.LastStepMs);
        }
        float turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(N.Quaternion.Dot(was, v.Body.InParentRotation)))) * 180f / MathF.PI, deep = Sunk(v, out string what);
        if (_shots != null)
        {
            Vector3 eye = at + new Vector3(-half * 0.6f, half * 0.7f, half * 1.2f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((at - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in Shot("pressed-at-a-wall")) yield return x;
            _game.FixedCamera = null;
        }
        string said = $"{big.Count} blocks, {v.HullShapes.ShapeCount} shapes; the physics' longest step {steps.Max():F1} ms, the {steps.IndexOf(steps.Max()) + 1}th, half of them under {steps.Order().ElementAt(60):F1}; turned {turned:F1} of 69 degrees, {deep * 100f:F1} cm in {what} at the end";
        if (huge) GD.Print($"  (the biggest there is, pressed at a wall as it turns: {said})");
        else Check(turned is > 0.1f and < 20f && deep < 0.05f && steps.Max() < 30, $"a big hull turned at a wall stops at it, and pressed on, no tick is stopped to ask where it would turn to ({said})");
        _game.Zone.Remove(v);
        _game.Zone.Remove(stands);
        yield return 0;
    }

    /// <summary>The biggest piece of a crashed liner, as the game's own crash sites are made.</summary>
    Structure Hulk(bool huge = false)
    {
        ulong seed = (ulong)Rolls.Of(nameof(Hulk)).NextInt64();
        var lib = WorldChoice.Library;
        var part = lib.Sites.Values.First(q => q.Parts.Count > 0 && q.Parts[0].Arg("what") == "capital");
        var plan = PoiGenerator.Gen.CapitalHull.Plan(lib.Kits[part.Style], PoiGenerator.Gen.WorldProfile.Parse(part.Parts[0].Arg("tech", "mid")), new PoiGenerator.Gen.CapitalHull.Spec("liner", huge ? "huge" : "small", "long"), seed);
        return Slice.Places.Hulks.Build(plan, _game.Zone.Data.Catalogue, PoiGenerator.Gen.PoiState.Abandoned, seed, _game.Zone.Decor).MaxBy(r => r.Structure.Count).Structure;
    }

    /// <summary>
    /// A turn is swept too: a landed ship on open ground is turned a little each tick, rolling its side down into the ground (as a
    /// kick, a crash or a level-off would turn it). The turn stops where its side meets the ground; it never sinks in.
    /// </summary>
    IEnumerable<int> Turned()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        var s = new Structure(cat) { Name = "Turn Skiff", Mode = CoreMode.Flight };
        for (int x = -3; x <= 3; x++)
            for (int z = -2; z <= 2; z++) s.Set(new Int3(x, 0, z), Building.Make(s, cat.Type("iron-plated")));
        s.Set(new Int3(0, 1, 0), Building.Make(s, cat.CoreType));
        s.DirtyChunks.Clear();
        // On flat ground with nothing standing on it, over the highest of it under it, clear of it: what it then meets, its turn brings it to.
        Vector3 pad = new Playthrough(_game).FlatSpot(_game.Start, 30f, span: 8f);
        pad.Y = Enumerable.Range(-4, 9).SelectMany(x => Enumerable.Range(-4, 9).Select(z => _game.Zone.Grounds.Top(pad.X + x, pad.Z + z))).Max();
        // (The sleeper goes along: the ground is solid only round one.)
        Vector3 from = _game.Survivor.WorldFeet;
        _game.Survivor.PlaceOutside((_game.Zone.Grounds.NaturalAt(pad.X, pad.Z + 9f) + Vector3.Up * 0.2f).ToNumerics());
        for (int i = 0; i < 60 * 60 && !_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true); i++) yield return 0;
        if (!_game.Zone.Streamer.ReadyAround(pad, 1, needCollision: true)) { Fail($"set-up: the ground at {pad} never came in solid"); yield break; }
        Vessel v = Vessel.Spawn(_game.Zone, s, (pad + Vector3.Up * 1f).ToNumerics(), 0f, landed: true);
        foreach (int x in _drive.Wait(30)) yield return x;
        float deepest = 0f;
        string into = "";
        N.Quaternion was = v.Body.InParentRotation;
        for (int i = 0; i < 60; i++)
        {
            v.Body.InParentRotation = N.Quaternion.Normalize(v.Body.InParentRotation * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitZ, 0.03f));
            yield return 0;
            float sunk = Sunk(v, out string what);
            if (sunk > deepest) (deepest, into) = (sunk, $" in {what} at the {i + 1}th step");
        }
        float turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(N.Quaternion.Dot(was, v.Body.InParentRotation)))) * 180f / MathF.PI;
        Check(deepest < 0.05f && turned is > 1f and < 90f, $"a ship turned on open ground, its side rolling into it, stops against the ground and never goes into it (deepest {deepest * 100f:F1} cm{into}, turned {turned:F1}° of 103°)");
        if (deepest >= 0.05f && _shots != null)
        {
            Vector3 mid = v.Body.WorldPosition.ToGodot(), eye = mid + new Vector3(2f, 4f, 11f);
            _game.FixedCamera = new Transform3D(Basis.LookingAt((mid - eye).Normalized(), Vector3.Up), eye);
            foreach (int x in Shot("turned-into-the-ground")) yield return x;
            _game.FixedCamera = null;
        }
        _game.Zone.Remove(v);
        _game.Survivor.PlaceOutside(from.ToNumerics());
    }

    /// <summary>
    /// A hull turns by the shapes it has now, whatever edit made them, though it holds as many as before. A row of blocks on a longer arm,
    /// in the air by a post that hangs over the arm's end, is turned towards the post: something on the arm's end stops at it, and the row
    /// by itself goes past it, or stops too where the hull stands nearer. Before each edit it is turned as it stands, so what it was is what
    /// it last went by. In every case what the edit left is what must stop at the post.
    /// </summary>
    IEnumerable<int> Reshaped()
    {
        Catalogue cat = _game.Zone.Data.Catalogue;
        BlockType plate = cat.Type("iron-plated");
        N.Vector3 at = (_game.Start + new Vector3(0f, 0f, 30f)).ToNumerics();
        // Clear of the land and all that grows on it within its reach, so the post is all there is to meet.
        at.Y = Enumerable.Range(-9, 19).SelectMany(x => Enumerable.Range(-9, 19).Select(z => _game.Zone.Grounds.Top(at.X + x, at.Z + z))).Max() + 40f;
        var post = new Structure(cat) { Name = "Turn Post", Mode = CoreMode.Base };
        for (int y = 0; y <= 2; y++) post.Set(new Int3(0, y, 0), Building.Make(post, plate));
        post.SetCore(new Int3(0, 3, 0), Building.Make(post, cat.CoreType), Claim.Sleepers);
        post.DirtyChunks.Clear();
        // Its near side 4.8 m off, its foot 0.35 m over the middle of the row: a whole block on the arm's end meets it, a slope falling away outward goes under it.
        Vessel stands = Vessel.SpawnBase(_game.Zone, post, at + new N.Vector3(0f, 0.85f, -5.3f), 0f);

        var bar = new Structure(cat) { Name = "Turn Bar", Mode = CoreMode.Flight };
        void Set(int x, int y, ShapeDef shape = null, string turn = "+y-z") =>
            bar.Set(new Int3(x, y, 0), Building.Make(bar, plate, shape, Orientations.TryParse(turn, out int rot) ? rot : throw new ArgumentException(turn)));
        for (int x = 0; x <= 5; x++) Set(x, -1);
        bar.SetCore(new Int3(0, 0, 0), Building.Make(bar, cat.CoreType), Claim.Sleepers);
        for (int x = 1; x <= 4; x++) Set(x, 0);
        bar.DirtyChunks.Clear();
        Vessel v = Vessel.Spawn(_game.Zone, bar, at, 0f, landed: true);
        foreach (int x in _drive.Wait(10)) yield return x;
        if (_shots != null) _game.FixedCamera = new Transform3D(Basis.LookingAt(new Vector3(-5f, -5f, -6f).Normalized(), Vector3.Up), at.ToGodot() + new Vector3(7f, 6f, 4f));

        var end = new Int3(5, 0, 0);
        ShapeDef slope = cat.Shape("slope");
        void Crash()
        {
            // As a crash hurts it (the world's one damage path), struck on the end's face: enough to finish a worn block, not a whole one.
            float perRaw = (float)StructureStats.Compute(bar).MaxHp / v.Body.Integrity;
            N.Vector3 face = v.Body.InParentPoint(StructureBridge.CellCenter(bar, end) + N.Vector3.UnitX * 0.5f);
            _game.Zone.Physics.Hurt(v.Body, bar.MaxHp(bar.Get(new Int3(4, 0, 0))) * 0.3f / perRaw, face, N.Vector3.Transform(-N.Vector3.UnitX, v.Body.InParentRotation));
        }
        const float nearer = 0.6f; // m, so the row without its end block still reaches the post
        (string What, Action Before, Action Edit, float Nearer)[] edits =
        {
            ("a block set on the end of a row", null, () => Set(5, 0), 0f),
            ("a block taken off the end of a row", () => Set(2, 1), () => bar.Clear(end), nearer),
            ("a slope turned round", () => Set(5, 0, slope, "+y+x"), () => { bar.Clear(end); Set(5, 0, slope, "+y-x"); }, 0f),
            ("one block taken off and another set elsewhere", () => { bar.Clear(end); bar.Clear(new Int3(4, 0, 0)); }, () => { bar.Clear(new Int3(2, 1, 0)); Set(5, 0); }, 0f),
            ("a worn end block crushed by a crash, which leaves no mark", () => { Set(4, 0); bar.Set(end, bar.Get(end) with { Hp = 1f }); }, Crash, nearer),
        };
        float deepest = 0f, turned = 0f;
        foreach (var (what, before, edit, near) in edits)
        {
            N.Vector3 stand = at - N.Vector3.UnitZ * near;
            if (before != null) { before(); v.ApplyEdits(); }
            foreach (int x in Turn(stand)) yield return x;
            if (deepest > 0.05f || turned > 100f != (near == 0f)) Fail($"set-up: before the edit ({what}) it doesn't {(near == 0f ? "turn past" : "stop at")} the post ({Says()})");
            int shapes = v.HullShapes.ShapeCount, blocks = bar.Count;
            edit();
            if (edit == Crash) for (int i = 0; i < 30 && bar.Count == blocks; i++) yield return 0;
            else v.ApplyEdits();
            if (v.HullShapes.ShapeCount != shapes || edit == Crash && bar.Count != blocks - 1) Fail($"set-up: {what} doesn't leave as many shapes as before ({shapes}, then {v.HullShapes.ShapeCount}; {blocks} blocks, then {bar.Count})");
            foreach (int x in Turn(stand, $"turn-{what.Replace(' ', '-').Replace(",", "")}")) yield return x;
            Check(deepest < 0.05f && turned is > 60f and < 90f,
                $"a hull edited to as many shapes as it had turns by the shape it has now, and stops with it at the post: {what} ({Says()}; {shapes} shapes before and after)");
        }
        if (_shots != null) _game.FixedCamera = null;
        _game.Zone.Remove(v);
        _game.Zone.Remove(stands);

        string Says() => $"deepest {deepest * 100f:F1} cm, turned {turned:F1}° of 103°";

        // Turned as the flight rules turn it, a little a tick; how far is read off its body in the engine, which is what everything meets.
        IEnumerable<int> Turn(N.Vector3 stand, string shot = null)
        {
            v.Controller.PlaceLanded(v.Body, stand, 0f);
            v.Binding.Teleport();
            deepest = 0f;
            for (int i = 0; i < 60; i++)
            {
                v.Body.InParentRotation = N.Quaternion.Normalize(v.Body.InParentRotation * N.Quaternion.CreateFromAxisAngle(N.Vector3.UnitY, 0.03f));
                yield return 0;
                deepest = MathF.Max(deepest, Sunk(v, out _));
                if (i == 50 && shot != null) foreach (int x in Shot(shot)) yield return x; // (on the post, if it goes on to it)
            }
            turned = Mathf.RadToDeg(v.Node.GlobalBasis.GetRotationQuaternion().GetAngle());
        }
    }

    /// <summary>How deep a hull's deepest shape lies in the ground or a place or another hull, m, and in <paramref name="what"/>.</summary>
    float Sunk(Vessel v, out string what)
    {
        what = "nothing";
        var space = _game.Zone.GetWorld3D().DirectSpaceState;
        float most = 0f;
        foreach (var (shape, at) in HullSolids.Standing(v.HullShapes))
            {
                var q = new PhysicsShapeQueryParameters3D { Shape = shape, Transform = at, CollisionMask = Layers.World | Layers.Hull, Margin = 0f };
                q.Exclude = new Godot.Collections.Array<Rid> { v.Binding.Collider.GetRid() };
                var points = space.CollideShape(q, 16);
                float deep = 0f;
                for (int i = 0; i + 1 < points.Count; i += 2) deep = MathF.Max(deep, points[i].DistanceTo(points[i + 1]));
                if (deep <= most) continue;
                most = deep;
                what = string.Join(" and ", space.IntersectShape(q, 8).Select(h => h["collider"].AsGodotObject() is Node n ? $"{n.GetPath()} ({n.GetType().Name})" : "a body with no node").Distinct());
            }
        return most;
    }

    /// <summary>From outside, 22 m off and 8 m up, looking at a point.</summary>
    void Frame(Vector3 at, float ground)
    {
        Vector3 eye = at + new Vector3(16f, 0f, 16f);
        eye.Y = MathF.Max(_game.Zone.Grounds.Top(eye.X, eye.Z), ground) + 8f;
        Vector3 look = new(at.X, MathF.Max(at.Y, ground - 2f), at.Z);
        _game.FixedCamera = new Transform3D(Basis.LookingAt(look - eye, Vector3.Up), eye);
    }

    /// <summary>A shot into --shots, in a windowed run.</summary>
    IEnumerable<int> Shot(string name)
    {
        if (_shots == null || DisplayServer.GetName() == "headless") yield break;
        foreach (int x in _drive.Wait(8)) yield return x;
        string file = System.IO.Path.Combine(_shots, $"{name}.png");
        bool done = false;
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GetViewport().GetTexture().GetImage().SavePng(file);
            done = true;
        }
        for (int i = 0; i < 30 && !done; i++) yield return 0;
        GD.Print($"  (shot {file}: {(done ? "saved" : "not drawn")})");
    }
}
