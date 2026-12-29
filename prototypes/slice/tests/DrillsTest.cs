using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Arms;
using GalHack.Claims;
using GalHack.Physics.Engine;
using GalHack.Testing;
using Godot;
using Planets.Look;
using PlanetSurface.Terrain;
using Slice.Game;
using Slice.Items;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using TerrainDigging.Terrain;
using Wildlife;
using static GalHack.Testing.Checks;
using N = System.Numerics;
using S = GalHack.Structures;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Tests;

/// <summary>
/// The two hand drills (owner, 29 Dec): the mining drill works by its head's touch, the plasma drill from a distance by a stream of plasma, neither by lightning.
/// On a fresh world, in a cutting made for it (set-up, printed): the mining drill clears what a sleeper standing there can touch (the ground at their feet, a
/// wall, its foot, a tunnel's roof, a slope), its head laid on the surface each time, and digs nothing a hand's breadth out of its reach, saying so once; a small
/// creature at the bottom of a one-cell pit is hit and the same one 3 m off in the open isn't; a tunnel dug by it is walked through upright; the plasma drill
/// digs ground 7 m off and none past 7.5; no lightning from either on ground, plant, block, person or creature; and a second sleeper's stream, grit and sound are there for the first.
///
/// Run: tools/test.ps1 -Project prototypes/slice -Scene res://tests/DrillsTest.tscn [-Extra '--seed=N','--part=reach|living|plasma|quiet|others|rock|slopes|times|colour|frames|press|look']
/// --part=look --shots=FOLDER (run windowed): the pictures.
/// --part=press (run windowed, by itself or before the other parts, '--part=press,frames'; [--order=sleeper-tool,mining-drill,plasma-drill]): what the first press of each tool costs,
/// the longest frame with its work and its drawing apart, a second press after a switch away and back, and the idle frames before each to judge it by.
/// press and frames print figures and check nothing, so a run of them alone ends with "no check ran".
/// </summary>
public partial class DrillsTest : FocusScene
{
    protected override double WatchdogMinutes => 15;

    const string Mining = ToolDrawings.MiningDrill, Plasma = ToolDrawings.PlasmaDrill, Sleeper = "sleeper-tool";

    Game.Game _game;
    Driver _drive;
    readonly List<string> _said = new();

    SleeperTool Tool => _game.Tool;
    ShotFx Fx => _game.Shots;
    SliceRules.ToolRules Rules => _game.Zone.Data.Rules.Tool;
    SliceRules.ToolTier Drill => Rules.Tiers[Mining];
    ChunkStore Store => _game.Zone.Planet.Terrain.Store;
    Vector3 Eye => _game.Survivor.WorldEye();
    static Vector3 Mid(TInt3 c) => new(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);
    bool Bare(TInt3 c) => _game.Zone.Planet.Terrain.Material(c) == CellMaterial.Air;

    protected override IEnumerable<int> Scenario()
    {
        foreach (int x in Begin()) yield return x;
        _game = Play.Game;
        _drive = Play.Drive;
        Quiet(_game);
        Harness.Spare(_game, "the subject is the drills, not the body");
        Harness.TimeOfDay(_game.Zone, 0.42);
        Tool.Said += (line, _) => _said.Add(line);
        foreach (string part in Arg("part")?.Split(',') ?? Usual)
        {
            _parts++;
            foreach (int x in Part(part)) yield return x;
        }
        _game.QueueFree();
        yield return 0;
    }

    /// <summary>The parts of a run that names none. (The pictures, the chips' drawn colour, the frame figures and the first presses' are of a window's: only when asked for.)</summary>
    static readonly string[] Usual = { "reach", "living", "plasma", "quiet", "rock", "others", "slopes", "times" };

    /// <summary>How many parts this run has begun.</summary>
    int _parts;

    /// <summary>A part by its name, most in a cutting of their own, whole again for it.</summary>
    IEnumerable<int> Part(string name) => name switch
    {
        "reach" => Cutting().Concat(Reach()),
        "living" => Cutting().Concat(Living()),
        "plasma" => Cutting().Concat(Range()),
        "quiet" => Cutting().Concat(NoLightning()),
        "rock" => Rock(),
        "others" => Cutting().Concat(Others()),
        "slopes" => Cutting().Concat(Slopes()),
        "times" => Hold(Sleeper).Concat(new OreTimes(Play).Hand()),
        "colour" => Cutting().Concat(Colour()),
        "frames" => Cutting().Concat(Frames()),
        "press" => FirstPress(),
        "look" => Cutting().Concat(Look()),
        _ => throw new ArgumentException($"no part called {name}"),
    };

    // ---- The place ---------------------------------------------------------------------------------

    /// <summary>The cutting's corner cell (its floor's, at the wall's middle): open 4 to each side and 12 out along +z, its wall on -z, sheer.</summary>
    TInt3 _at;
    const int Deep = 5, Wide = 4, Out = 12;

    /// <summary>A point in the cutting: across, up from its floor and out from its wall, m.</summary>
    Vector3 In(float across, float up, float off) => new(_at.X + 0.5f + across, _at.Y + up, _at.Z + off);

    /// <summary>Set-up: solid ground laid open with a sheer wall 5 m high, on flat land with no cave in it.</summary>
    IEnumerable<int> Cutting()
    {
        for (int k = 0; k < 24; k++)
        {
            Vector3 flat = Play.FlatSpot(_game.Start, 40f + 20f * k, Rolled.Next(6), span: 14f, dry: 3f);
            float low = float.MaxValue;
            for (int x = -Wide - 3; x <= Wide + 3; x++) for (int z = -8; z <= Out; z++) low = MathF.Min(low, _game.Zone.Grounds.Natural(flat.X + x, flat.Z + z));
            _at = new TInt3((int)MathF.Floor(flat.X), (int)MathF.Floor(low) - Deep, (int)MathF.Floor(flat.Z));
            bool firm = true;
            for (int x = -Wide - 1; x <= Wide + 1; x++) for (int z = -8; z <= Out; z++) for (int y = -4; y < Deep - 1; y++) firm &= !Bare(new TInt3(_at.X + x, _at.Y + y, _at.Z + z));
            if (firm) break;
            if (k == 23) throw new InvalidOperationException("SET-UP MISS: no solid flat ground for the cutting");
        }
        foreach (int x in StandAt(_game, In(0f, 0f, 6f))) yield return x; // (its ground loaded round them first)
        Clear(-Wide, Wide, 0, Deep + 6, 0, Out);
        foreach (int x in Stand(In(0f, 0f, 6f))) yield return x;
        GD.Print($"  (set-up: a cutting at {_at}, its wall {Deep} m high on -z)");
    }

    /// <summary>Set-up: the ground of a box of cells by the cutting's corner taken out.</summary>
    void Clear(int x0, int x1, int y0, int y1, int z0, int z1)
    {
        var gone = new List<TInt3>();
        for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) gone.Add(new TInt3(_at.X + x, _at.Y + y, _at.Z + z));
        _game.Zone.Edits.DigCells(gone.Where(c => !Bare(c)).ToList());
    }

    /// <summary>
    /// The sleeper put at a point, and left till they stand still on ground whose collision is built. They must then really stand there, by where their feet are: put again
    /// twice if not, and past that a set-up miss. The point's height is worked out only where the test cut the ground flat; elsewhere it is the ground's own (<see cref="OnGround"/>).
    /// </summary>
    IEnumerable<int> Stand(Vector3 feet)
    {
        for (int again = 0; again < 3; again++)
        {
            _game.Controls.ReleaseAll();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 40 || clock.Elapsed.TotalSeconds < 30 && !_game.Zone.Streamer.ReadyAround(feet, 1, needCollision: true); i++)
            {
                if (i < 25) _game.Survivor.PlaceOutside((feet + Vector3.Up * 0.05f).ToNumerics());
                yield return 0;
            }
            if (Stands(_game.Survivor.WorldFeet, feet)) yield break;
            GD.Print($"  (put at {feet}, they stand at {_game.Survivor.WorldFeet}: put there again)");
        }
        throw new InvalidOperationException($"SET-UP MISS: put at {feet} three times, they stand at {_game.Survivor.WorldFeet}");
    }

    /// <summary>Whether feet are where they were put: within half a metre across, and no more than the ground's drawn unevenness over it or under.</summary>
    static bool Stands(Vector3 are, Vector3 put) => new Vector2(are.X - put.X, are.Z - put.Z).Length() < 0.5f && MathF.Abs(are.Y - put.Y) < 0.6f;

    /// <summary>A point on the ground as it is there now, drawn and dug: for land the world grew, or a slope cut in it.</summary>
    Vector3 OnGround(Vector3 over) => over with { Y = _game.Zone.Grounds.Face(over.X, over.Z) };

    /// <summary>
    /// Asked before a drill's work is judged: it meets something ahead, by its own reading. If it doesn't, how far off that is from the hips says whose fault it is:
    /// past the drill's reach they were stood wrong, a set-up miss; within it, the drill's own, a failed check. (<paramref name="at"/>: the middle of a thing a look may pass by, measured whatever is met.)
    /// </summary>
    void Touches(string what, SleeperTool tool = null, Survivor who = null, Vector3? at = null)
    {
        (tool, who) = (tool ?? Tool, who ?? _game.Survivor);
        if (tool.Met != null && at == null) return;
        float reach = Rules.TierOf(tool.ItemId).Reach ?? float.NaN;
        float far = at is { } middle ? middle.DistanceTo(who.WorldHips()) : _game.Zone.Look(who, 12f, Mask.ShotStop, out LookHit hit) ? hit.Point.DistanceTo(who.WorldHips()) : float.NaN;
        if (!(far <= reach)) throw new InvalidOperationException($"SET-UP MISS: the {tool.ItemId} is stood out of touch of {what}: {far:F2} m from the hips, {reach:F2} m its reach, feet {who.WorldFeet}");
        if (tool.Met == null) Check(false, $"the {tool.ItemId} meets {what}, {far:F2} m from the hips and within its {reach:F2} m");
    }

    /// <summary>The trigger held on a point for so many ticks, and still held after.</summary>
    IEnumerable<int> Press(Vector3 at, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            _drive.Face(at);
            _game.Controls.Primary = true;
            yield return 0;
        }
    }

    IEnumerable<int> Hold(string tool)
    {
        if (_game.Pack[tool] == 0) _game.Pack.Add(tool, 1);
        if (_game.Pack.HandItem != tool) foreach (int x in CoreScanStage.Hold(Play, tool, _ => { })) yield return x;
        for (int i = 0; i < 3 && Tool.Mode != ToolMode.Gather; i++) foreach (int x in _drive.Tap(Key.Q)) yield return x;
        foreach (int x in _drive.Wait(3)) yield return x;
        if (_game.Pack.HandItem != tool) throw new InvalidOperationException($"SET-UP MISS: no {tool} in hand");
    }

    // ---- Where the mining drill reaches ----------------------------------------------------------------

    /// <summary>How the drawn head lies to what the drill says it touches, m: how far its nearest point stands off the surface (less than none: into it).</summary>
    float Gap()
    {
        if (Tool.Met is not { } met || _game.Hands.Shown is not { } shown) return float.NaN;
        Vector3 at = met.Drawn()();
        return shown.Turning.SelectMany(t => { Transform3D way = t.Part.GlobalTransform; return t.Part.Mesh.GetFaces().Select(v => (way * v - at).Dot(met.Normal)); }).Min();
    }

    const string Crouched = "crouched, ";
    const Key CrouchKey = Key.Ctrl;

    IEnumerable<int> Reach()
    {
        GD.Print("-- the mining drill's reach, standing --");
        foreach (int x in Hold(Mining)) yield return x;
        Clear(-4, -2, 0, 1, -4, -1); // (a tunnel two high off the wall)
        foreach (int x in Stand(In(0f, 0f, 6f))) yield return x;
        Clear(-4, -2, -2, -1, 8, 10); // (a pit three across and two deep, to stand in: one a cell across is drawn narrower, and holds a sleeper up off its floor)
        (string Place, Vector3 Feet, Func<Vector3> At)[] places =
        {
            ("the ground at the feet", In(3f, 0f, 7f), () => _game.Survivor.WorldFeet + new Vector3(0.05f, 0f, 0f)),
            ("the ground a step ahead", In(0f, 0f, 9f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.9f)),
            ("a wall before them", In(0f, 0f, 0.7f), () => Eye + Vector3.Forward),
            ("the foot of that wall", In(2f, 0f, 0.6f), () => In(2f, 0.1f, -0.1f)),
            ("a tunnel's roof", In(-3f, 0f, -2.5f), () => Eye + new Vector3(0f, 1f, -0.05f)),
            ("a tunnel's end", In(-3f, 0f, -3.4f), () => Eye + new Vector3(0f, -0.6f, -1f)),
            ("a pit's wall, from in it", In(-3f, -2f, 8.9f), () => Eye + new Vector3(0f, -0.5f, -1f)),
            ("a pit's floor, from in it", In(-3f, -2f, 10.2f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.1f)),
            (Crouched + "the ground", In(3f, 0f, 4f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.6f)),
            (Crouched + "a wall", In(3f, 0f, 0.9f), () => Eye + Vector3.Forward),
            (Crouched + "a tunnel's end", In(-3f, 0f, -3.4f), () => Eye + new Vector3(0f, -0.3f, -1f)),
        };
        float rate = Rules.GatherRate;
        foreach (var (place, feet, at) in places)
        {
            foreach (int x in Stand(feet)) yield return x;
            _game.Controls.Hold(CrouchKey, place.StartsWith(Crouched));
            foreach (int x in _drive.Wait(30)) yield return x;
            if (_game.Survivor.Crouched != place.StartsWith(Crouched)) throw new InvalidOperationException($"SET-UP MISS: not {(place.StartsWith(Crouched) ? "crouched" : "standing")} for {place}");
            foreach (int x in _drive.LookAt(at(), 10)) yield return x;
            // The head first, held on ground that doesn't give (set-up: the pace turned to nothing).
            Rules.GatherRate = 1e-6f;
            float largest = 0f;
            int thrown = 0;
            foreach (int x in Press(at(), 40))
            {
                foreach (var (where, size) in _game.Zone.Dust.Flying()) (largest, thrown) = (MathF.Max(largest, size / where.DistanceTo(Eye)), thrown + 1);
                yield return x;
            }
            Touches(place);
            float gap = Gap(), off = Tool.Met?.Distance ?? float.NaN;
            var arm = _game.Hands.Arm;
            Rules.GatherRate = rate;
            int before = Store.RemovedCount;
            Vector3 eye = Eye;
            float need = Tool.HasTarget ? Mid(Tool.Target).DistanceTo(eye) + 0.5f : float.NaN;
            int t = 0;
            foreach (int x in _drive.HoldPrimary(at(), 120, () => { t++; return Store.RemovedCount > before; })) yield return x;
            _game.Controls.ReleaseAll();
            Check(Store.RemovedCount > before, $"the mining drill digs {place}: {off:F2} m from the eye to its surface, the cell under it needs {need:F2} m, gone in {t / 60f:F2} s");
            Check(gap is > -0.012f and < 0.03f, $"and its head lies on it ({gap * 1000f:F0} mm off)");
            Figure own = CharacterModel.Sleeper.Figure;
            Check(arm.Fore + arm.Upper <= own.Forearm + own.UpperArm + 0.001f && arm.Fore + arm.Upper > 0.2f && arm.Short < 0.01f && arm.Seen < 0.2f,
                $"and the arm that holds it there is no longer than the sleeper's own ({arm.Fore + arm.Upper:F2} m of {own.Forearm + own.UpperArm:F2}, {arm.Short * 1000f:F0} mm short of the shoulder, which is {arm.Seen:F2} m inside the view's edge)");
            Check(thrown > 0 && largest < 0.06f, $"and none of its chips is drawn large before the eye (the largest {largest:F3} m a metre off)");
            foreach (int x in _drive.Wait(60)) yield return x;
        }
        foreach (int x in Survey()) yield return x;
        foreach (int x in HandsBreadth()) yield return x;
        foreach (int x in Tunnel()) yield return x;
    }

    /// <summary>Figures: over looks all ways from the flat, by the wall, in the tunnel and on ground cut to a slope, the furthest a cell touched ever lies (the drill's depth let out to 6 m, printed).</summary>
    IEnumerable<int> Survey()
    {
        float? depth = Drill.Depth;
        // The slope: the wall's top cut back a metre in two.
        for (int z = 1; z <= 7; z++) Clear(1, Wide, (z + 1) / 2, Deep + 4, -z, -z);
        Drill.Depth = 6f;
        var need = new List<(float Need, string Where)>();
        foreach (var (where, feet) in new[] { ("the flat", In(-1f, 0f, 8f)), ("the wall", In(-0.5f, 0f, 0.6f)), ("the tunnel", In(-3f, 0f, -2f)), ("the slope", OnGround(In(2.5f, 0f, -2.6f))), ("the slope's side", OnGround(In(1.3f, 0f, -1.6f))), ("up on the land", OnGround(In(-1f, 0f, -4f))) })
        {
            // (On the slope they are part of the way up it: neither on the floor nor on the land over it.)
            float up = feet.Y - _at.Y;
            if (where.Contains("slope") && up is not (> 0.5f and < Deep - 1f)) throw new InvalidOperationException($"SET-UP MISS: {where} is no slope at {feet}, {up:F2} m over the cutting's floor");
            foreach (int x in Stand(feet)) yield return x;
            GD.Print($"  (stood on {where}: {_game.Survivor.WorldFeet.Y - _at.Y:F2} m over the floor, {_game.Survivor.WorldFeet.Y - feet.Y:F2} m off the height asked)");
            int n = 0;
            float most = 0f, floor = 0f;
            foreach (float pitch in new[] { -88f, -72f, -58f, -45f, -30f, -10f, 15f, 45f, 80f })
                for (int k = 0; k < (MathF.Abs(pitch) > 80f ? 1 : 8); k++)
                {
                    float yaw = (k * 45f + pitch) * MathF.PI / 180f, p = pitch * MathF.PI / 180f;
                    Vector3 dir = new(MathF.Cos(p) * MathF.Cos(yaw), MathF.Sin(p), MathF.Cos(p) * MathF.Sin(yaw));
                    foreach (int x in _drive.LookAt(Eye + dir * 5f, 3)) yield return x;
                    if (Tool.Met is not { Ground: true } || !Tool.HasTarget) continue;
                    n++;
                    float far = Mid(Tool.Target).DistanceTo(Eye) + 0.5f;
                    if (pitch < -80f) floor = far;
                    most = MathF.Max(most, far);
                    need.Add((far, where));
                }
            GD.Print($"  DEPTH {where}: {n} looks touch ground, the cell touched needs {most:F2} m at most, {floor:F2} m straight down");
        }
        Drill.Depth = depth;
        var all = need.OrderBy(q => q.Need).ToList();
        if (all.Count == 0) all.Add((float.NaN, "nowhere"));
        Check(all.Count > 40 && all[^1].Need <= Depth + 1e-3f, $"no ground a sleeper touches lies deeper than the drill's pulse wears: {all.Count} looks, {all[all.Count / 2].Need:F2} m in the middle, {all[^1].Need:F2} m at most ({all[^1].Where}), {Depth} m given");
    }

    float Depth => Drill.Depth ?? Drill.Reach.Value;

    /// <summary>A hand's breadth out of touch it digs nothing and says so once; touching, it digs.</summary>
    IEnumerable<int> HandsBreadth()
    {
        // (The wall straight before the eye, a touch's length from the hips.)
        float reach = MathF.Sqrt(Drill.Reach.Value * Drill.Reach.Value - Survivor.HipsBelowEye * Survivor.HipsBelowEye);
        const float Spare = 0.1f;
        foreach (int x in Stand(In(-1f, 0f, reach + 0.6f))) yield return x;
        // (Set to the tenth by what it meets: the wall's drawn face lies a little off its cells'.)
        Vector3 ahead = new(0f, 0f, -1f);
        float To() => _game.Arms.Sweep(Eye.ToNumerics(), (Eye + ahead * 6f).ToNumerics(), _game.Local, _game.Local.Id, 0f, out ShotHit hit) ? hit.Distance : float.NaN;
        for (int i = 0; i < 4; i++)
        {
            _game.Survivor.PlaceOutside((_game.Survivor.WorldFeet + ahead * (To() - reach - Spare)).ToNumerics());
            foreach (int x in _drive.LookAt(Eye + ahead * 5f, 12)) yield return x;
        }
        float off = To();
        if (!(MathF.Abs(off - reach - Spare) < 0.03f)) throw new InvalidOperationException($"SET-UP MISS: stood {off:F2} m off the wall, {reach + Spare:F2} wanted, feet {_game.Survivor.WorldFeet}");
        int before = Store.RemovedCount, bolts = Fx.LightningBolts, pulses = Tool.Shots, sprays = _game.Zone.Dust.Sprays;
        _said.Clear();
        bool still = _game.Hands.HeadTurning == 0f;
        foreach (int x in _drive.HoldPrimary(Eye + ahead * 5f, 120)) yield return x;
        float turning = _game.Hands.HeadTurning;
        Check(Store.RemovedCount == before && Tool.Shots == pulses && Fx.LightningBolts == bolts && _game.Zone.Dust.Sprays == sprays && turning > 5f && still,
            $"a hand's breadth out of touch ({off:F2} m off the wall) its head turns ({turning:F0} rad/s, still before) and 2 s of it dig nothing ({Store.RemovedCount - before} cells, {Tool.Shots - pulses} pulses, {_game.Zone.Dust.Sprays - sprays} sprays of chips)");
        Check(_said.Count(l => l == "OUT OF RANGE") == 1, $"and it says why once ({string.Join(" / ", _said)})");
        foreach (int x in _drive.Wait(30)) yield return x;
        Check(_game.Hands.HeadTurning == 0f && _game.Hands.ReachedOut == 0f && _game.Arms.Sounds.Hears(Tool, ToolLoop.Drill) == null, "let go, it is still, silent and back in the hand");
        _game.Survivor.PlaceOutside((_game.Survivor.WorldFeet + ahead * Spare * 2f).ToNumerics());
        foreach (int x in _drive.LookAt(Eye + ahead * 5f, 12)) yield return x;
        before = Store.RemovedCount;
        off = To();
        Touches("the wall");
        int n = 0;
        foreach (int x in _drive.HoldPrimary(Eye + ahead * 5f, 60, () => { n++; return Store.RemovedCount > before; })) yield return x;
        Check(Store.RemovedCount > before, $"touching it ({off:F2} m) it digs ({n / 60f:F2} s to the first cell)");
        _game.Controls.ReleaseAll();
    }

    /// <summary>A tunnel into the wall by the mining drill alone, that a sleeper then walks through upright, there and back: level, or its floor a metre up or down in every two along (<paramref name="rise"/> 0, 1 or -1).</summary>
    IEnumerable<int> Tunnel(int across = -1, int rise = 0, int length = 7)
    {
        float Middle() => _at.X + 0.5f + across;
        int Step(float z) => Math.Max(0, (int)MathF.Floor((_at.Z - z) / 2f));
        float Floor(float z) => _at.Y + rise * Step(z);
        foreach (int x in Stand(In(across, 0f, 0.8f))) yield return x;
        // W held; and a hop at a step a stride doesn't take, as a player does.
        int hops = 0, held = 0;
        float from = float.NaN;
        IEnumerable<int> On(int n)
        {
            for (int i = 0; i < n; i++)
            {
                float z = _game.Survivor.WorldFeet.Z;
                held = MathF.Abs(z - from) < 0.005f ? held + 1 : 0;
                from = z;
                bool hop = held > 15;
                if (hop) { hops++; held = 0; }
                _game.Controls.Hold(Key.W, true);
                _game.Controls.Hold(Key.Space, hop);
                yield return 0;
            }
            _game.Controls.Hold(Key.W, false);
            _game.Controls.Hold(Key.Space, false);
        }
        int ticks = 0;
        for (; ticks < 60 * 60 && _game.Survivor.WorldFeet.Z > _at.Z - length; )
        {
            // The face from the roof down to the floor, on forward when there is nothing left to touch: what a player does.
            Vector3 eye = Eye;
            bool dug = false;
            foreach (float up in rise == 0 ? new[] { 1.8f, 1.2f, 0.5f } : rise > 0 ? new[] { 2.6f, 2f, 1.4f } : new[] { 2.2f, 1.5f, 0.8f, 0.3f })
            {
                float ahead = eye.Z - 0.9f;
                var face = new Vector3(Middle(), Floor(ahead) + up, ahead);
                foreach (int x in _drive.LookAt(face, 3)) { ticks++; yield return x; }
                bool Ours() { Vector3 mid = Mid(Tool.Target); return mid.Y > Floor(mid.Z) + (rise > 0 ? 1f : 0f) && mid.Y < Floor(mid.Z) + (rise == 0 ? 2f : 3f); } // (uphill the lowest is left to the pulse's own width, or it digs away the floor it is to climb)
                for (int i = 0; i < 90 && Tool.Met is { Ground: true } && Ours(); i++)
                {
                    dug = true;
                    foreach (int x in Press(face, 1)) { ticks++; yield return x; }
                }
            }
            if (dug) continue;
            _drive.Face(new Vector3(Middle(), eye.Y, eye.Z - 5f));
            foreach (int x in On(8)) { ticks++; yield return x; }
        }
        _game.Controls.ReleaseAll();
        Vector3 end = _game.Survivor.WorldFeet;
        int digging = hops;
        hops = 0;
        // Walked in from the mouth and back out to it, upright.
        foreach (int x in Stand(In(across, 0f, 2f))) yield return x;
        float least = float.MaxValue, far = 0f;
        var took = new int[2];
        var there = new bool[2];
        for (int way = 0; way < 2; way++)
        {
            for (; took[way] < 60 * 8 && !there[way]; took[way]++)
            {
                _drive.Face(new Vector3(Middle(), Eye.Y, Eye.Z + (way == 0 ? -5f : 5f)));
                least = MathF.Min(least, Eye.DistanceTo(_game.Survivor.WorldFeet));
                foreach (int x in On(1)) yield return x;
                far = MathF.Max(far, _at.Z - _game.Survivor.WorldFeet.Z);
                there[way] = way == 0 ? _game.Survivor.WorldFeet.Z <= _at.Z - length + 0.6f : _game.Survivor.WorldFeet.Z >= _at.Z + 1f;
            }
            _game.Controls.ReleaseAll();
            if (way == 0) end = _game.Survivor.WorldFeet;
        }
        float climbed = end.Y - _at.Y;
        Check(there[0] && there[1] && least > 1.5f && (rise == 0 ? hops == 0 : climbed * rise > 1f),
            $"a tunnel {length} m long {(rise == 0 ? "on the level" : rise > 0 ? "uphill" : "downhill")} dug by touch in {ticks / 60f:F0} s is walked through standing, there and back ({took[0] / 60f:F1} and {took[1] / 60f:F1} s, the eye never under {least:F2} m; {far:F1} m in, {climbed:F1} m up, {hops} hops, {digging} while digging)");
    }

    IEnumerable<int> Slopes()
    {
        GD.Print("-- tunnels dug uphill and down --");
        foreach (int x in Hold(Mining)) yield return x;
        foreach (int x in Tunnel(3, 1, 6)) yield return x;
        foreach (int x in Tunnel(-3, -1, 6)) yield return x;
    }

    // ---- The living ----------------------------------------------------------------------------------

    /// <summary>The middle of an animal's body as a shot meets it: a long-legged one carries it over half its height.</summary>
    Vector3 Heart(Creature c) => _game.Arms.Where(c, out System.Numerics.Vector3 mid) ? mid.ToGodot() : _game.Zone.Wildlife.WorldOf(c) + Vector3.Up * MathF.Max(0.1f, c.Species.BodyHeight * 0.5f);

    IEnumerable<int> Living()
    {
        GD.Print("-- a small creature, in a pit and in the open --");
        foreach (int x in Hold(Mining)) yield return x;
        WildlifePatch w = _game.Zone.Wildlife;
        Species small = CreatureShotTest.FaunaOf(_game).Species.Where(s => !s.Flies && !s.Husk && s.Rig == RigKind.Legged).OrderBy(s => s.Body.Size).First();
        // A pit a cell across, dug by the drill itself, straight down from beside it.
        foreach (int x in Stand(In(0f, 0f, 9.5f))) yield return x;
        TInt3 pit = new(_at.X + 1, _at.Y - 1, _at.Z + 9);
        int before = Store.RemovedCount;
        foreach (int x in _drive.HoldPrimary(Mid(pit) + Vector3.Up * 0.4f, 90, () => Bare(pit))) yield return x;
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.Wait(40)) yield return x;
        bool alone = Bare(pit);
        // (Its floor taken on down, set-up, to the deepest a pulse from here wears: the most a pit it made can be.)
        while (!Bare(pit) || GroundWork.Within(new TInt3(pit.X, pit.Y - 1, pit.Z), Eye, Depth)) { if (!Bare(pit)) _game.Zone.Edits.DigCells(new List<TInt3> { pit }); else pit = new TInt3(pit.X, pit.Y - 1, pit.Z); }
        foreach (int x in Stand(In(0f, 0f, 9.5f))) yield return x;
        foreach (var (where, at, hit) in new[] { ($"at the bottom of a pit a cell wide and {_at.Y - pit.Y} deep", Mid(pit) + Vector3.Down * 0.5f, true), ("3 m off on flat ground", In(0f, 0f, 6.5f), false), ("1.1 m off on flat ground", In(0f, 0f, 8.4f), true) })
        {
            Creature c = w.Sim.Spawn(small, w.PatchLocal(at));
            for (int i = 0; i < 20; i++) { c.Position = w.PatchLocal(at); yield return 0; }
            Vector3 Body() => Heart(c);
            float health = c.Health;
            for (int i = 0; i < 60; i++) { c.Position = w.PatchLocal(at); foreach (int x in Press(Body(), 1)) yield return x; }
            float gap = Eye.DistanceTo(Body());
            if (c.Health < health != hit) GD.Print($"  (the drill met {(Tool.Met is { } m ? m.ToString() : "nothing")}; eye {Eye}, body {Body()}, pit {pit})");
            Check(c.Health < health == hit, $"a {small.Name} ({small.Body.Size:F1} m) {where}, {gap:F2} m from the eye, is {(hit ? "hit" : "not hit")} by the mining drill ({health:F0} to {c.Health:F0}{(alone ? "" : "; the pit was not dug by hand")})");
            c.Removed = true;
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(20)) yield return x;
        }
    }

    // ---- The plasma drill's range ---------------------------------------------------------------------

    IEnumerable<int> Range()
    {
        GD.Print("-- the plasma drill's range --");
        foreach (int x in Hold(Plasma)) yield return x;
        foreach (var (off, digs) in new[] { (6.45f, true), (7.65f, false) })
        {
            // (Set to the tenth by what the look meets: a drawn wall lies a little off its cells.)
            foreach (int x in Stand(In(digs ? 2.5f : -2.5f, 0f, off))) yield return x;
            float To() => _game.Arms.Sweep(Eye.ToNumerics(), (Eye + Vector3.Forward * 12f).ToNumerics(), _game.Local, _game.Local.Id, 0f, out ShotHit met) ? met.Distance : float.NaN;
            for (int i = 0; i < 4; i++)
            {
                _game.Survivor.PlaceOutside((_game.Survivor.WorldFeet + Vector3.Forward * (To() - off)).ToNumerics());
                foreach (int x in _drive.LookAt(Eye + Vector3.Forward * 5f, 12)) yield return x;
            }
            Vector3 at = Eye + Vector3.Forward * 5f;
            float far = _game.Arms.Sweep(Eye.ToNumerics(), (Eye + Vector3.Forward * 12f).ToNumerics(), _game.Local, _game.Local.Id, 0f, out ShotHit hit) ? hit.Distance : float.NaN;
            if (!(MathF.Abs(far - off) < 0.05f)) throw new InvalidOperationException($"SET-UP MISS: stood {far:F2} m off the wall, {off:F2} wanted, feet {_game.Survivor.WorldFeet}");
            float to = Tool.HasTarget ? Mid(Tool.Target).DistanceTo(Eye) + 0.5f : float.NaN;
            int before = Store.RemovedCount, bolts = Fx.LightningBolts;
            int streams = Fx.Plasmas;
            float up = 0f;
            foreach (int x in _drive.HoldPrimary(at, 120, () => { up = MathF.Max(up, Fx.DrawnPlasma(Tool)?.Up ?? 0f); return digs && Store.RemovedCount > before && up > 0.99f; })) yield return x;
            var drawn = Fx.DrawnPlasma(Tool);
            Check(Store.RemovedCount > before == digs, $"the plasma drill {(digs ? "digs" : "digs nothing")} at a wall {far:F2} m off ({Store.RemovedCount - before} cells{(digs ? $", the first of them {to - 1f:F2} to {to:F2} m from the eye" : "")})");
            Check(Fx.Plasmas == streams + 1 && up > 0.99f && Fx.LightningBolts == bolts, $"by one steady stream, fully up ({up:F2}), and no bolt");
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(20)) yield return x;
            Check(Fx.DrawnPlasma(Tool) == null && _game.Arms.Sounds.Hears(Tool, ToolLoop.Plasma) == null, "let go, the stream and its sound are gone");
        }
    }

    // ---- No lightning -----------------------------------------------------------------------------------

    IEnumerable<int> NoLightning()
    {
        GD.Print("-- no lightning from either drill, whatever it is on --");
        WildlifePatch w = _game.Zone.Wildlife;
        Species small = CreatureShotTest.FaunaOf(_game).Species.Where(s => !s.Flies && !s.Husk && s.Rig == RigKind.Legged).OrderBy(s => MathF.Abs(s.Body.Size - 1f)).First();
        foreach (string tool in new[] { Mining, Plasma, Sleeper })
        {
            foreach (int x in Hold(tool)) yield return x;
            foreach (string on in new[] { "ground", "block", "creature", "person", "plant" })
            {
                // (Each tool on its own third of the floor, and its own hole in the ground well behind the rest.)
                float across = tool == Mining ? -3f : tool == Plasma ? 0f : 3f;
                foreach (int x in Stand(In(across, 0f, on == "ground" ? 10.8f : 5f))) yield return x;
                Vector3 before = In(across, 0f, 3.9f);
                Func<Vector3> at = () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.8f);
                Func<float> left = () => -100f * Store.RemovedCount - Tool.ChippedCells;
                Vessel row = null;
                Color painted = default;
                Creature c = null;
                if (on == "block")
                {
                    row = TestRows.Row(_game, Claim.Of(Faction.Reavers), true, -MathF.PI / 2f, out S.Int3[] cells, turn: MathF.PI / 2f, exact: In(across - 1f, 1f, 3.4f));
                    S.Int3 cell = cells[0];
                    foreach (int x in _drive.Wait(20)) yield return x;
                    row.Structure.TryGetBlock(cell, out _, out S.Block plate);
                    painted = S.Presentation.ChunkMesher.Rgb(row.Structure.Palette[plate.Paint[S.Dir.PosY]].Base);
                    Vector3 mid = TestRows.Centre(row, cell);
                    if (tool == Mining)
                    {
                        // Its hull a hand's breadth out of touch first: nothing.
                        foreach (int x in Stand(new Vector3(mid.X, _at.Y, mid.Z + 0.5f + Drill.Reach.Value + 0.1f))) yield return x;
                        foreach (int x in _drive.LookAt(mid, 6)) yield return x;
                        bool faced = _game.Zone.Look(Eye, (mid - Eye).Normalized(), 6f, Mask.ShotStop, out LookHit hull) && hull.Vessel == row;
                        float whole = row.Structure.Blocks().Sum(b => b.block.Hp), away = faced ? hull.Point.DistanceTo(_game.Survivor.WorldHips()) : float.NaN;
                        foreach (int x in Press(mid, 60)) yield return x;
                        _game.Controls.ReleaseAll();
                        float still = row.Structure.Blocks().Sum(b => b.block.Hp);
                        Check(away > Drill.Reach + 0.05f && away < Drill.Reach + 0.6f && still == whole, $"out of touch of a hull, {away:F2} m from the hips, the mining drill takes nothing off it ({whole:F0} points before, {still:F0} after)");
                    }
                    // Up to it, within a drill's touch.
                    foreach (int x in Stand(new Vector3(mid.X, _at.Y, mid.Z + 1.2f))) yield return x;
                    at = () => TestRows.Centre(row, cell);
                    left = () => row.Structure.Blocks().Sum(b => b.block.Hp);
                }
                else if (on is "creature" or "person")
                {
                    Species kind = on == "creature" ? small : w.Life.People.Person((ulong)Rolled.NextInt64(), PersonRole.Worker, Occupancy.Friendly);
                    c = w.Sim.Spawn(kind, w.PatchLocal(before));
                    at = () => on == "person" ? w.WorldOf(c) + Vector3.Up * kind.Figure.Height * 0.62f : Heart(c);
                    left = () => c.Health;
                }
                else if (on == "plant")
                {
                    if (Play.Lifeless($"the {tool} on a plant")) continue;
                    // (A lava rock is one too, and wide: they stand off its side, not on it. The first of the nearest with a side they are within the mining drill's touch of, by where they stand.)
                    Vector3? by = null;
                    foreach (TerrainStreamer.PlantSighting p in PlantsBy().Take(12))
                        for (int side = 0; side < 4 && by == null; side++)
                        {
                            float wide = Across(p);
                            foreach (int x in StandAt(_game, p.Root + Vector3.Right.Rotated(Vector3.Up, side * MathF.PI / 2f) * MathF.Max(0.9f, wide * 0.5f + 0.5f))) yield return x;
                            Vector3 low = p.Root + Vector3.Up * 0.35f, dir = (low - Eye).Normalized();
                            float far = wide <= 0f ? low.DistanceTo(_game.Survivor.WorldHips()) : Solid(p, dir) is { } d ? (Eye + dir * d).DistanceTo(_game.Survivor.WorldHips()) : float.NaN;
                            if (far < Drill.Reach - 0.1f) by = low;
                            else GD.Print($"  (a {p.Kind} {wide:F1} m wide, from side {side + 1}: {far:F2} m from the hips; the next)");
                        }
                    if (by is not { } stem) throw new InvalidOperationException($"SET-UP MISS: of the {PlantsBy().Count} plants within 700 m not yet cut, none of the nearest 12 has a side to stand by for the {tool}");
                    at = () => stem;
                    left = () => Tool.BlockHealth?.Hp ?? 0f;
                }
                foreach (int x in _drive.LookAt(at(), 6)) yield return x;
                if (tool != Sleeper) Touches($"the {on}", at: on is "creature" or "person" ? at() : null);
                (int bolts, int arcs, int lit, int crackles, int thunder) Count() => (Fx.LightningBolts, Fx.LightningArcs, Fx.LightningFlashes, _game.Arms.Sounds.PlayedShared[(int)CombatSound.Crackle], _game.Arms.Sounds.PlayedShared[(int)CombatSound.Thunder]);
                var was = Count();
                int pulses = Tool.Shots, sprays = _game.Zone.Dust.Sprays;
                float had = left();
                for (int i = 0; i < 60 && (c == null || c.Health > 0f); i++)
                {
                    if (c != null) c.Position = w.PatchLocal(before);
                    foreach (int x in Press(at(), 1)) yield return x;
                }
                float has = left();
                var now = Count();
                bool worked = Tool.Shots > pulses && has < had;
                var spray = _game.Zone.Dust.LastSpray;
                int thrown = _game.Zone.Dust.Sprays - sprays;
                Color[] wants = on == "ground" ? new[] { CellMaterial.Soil, CellMaterial.Rock, CellMaterial.DeepRock }.Select(m => _game.Zone.Planet.GroundColor(m, spray.At)).ToArray()
                    : on == "block" ? new[] { painted } : new[] { spray.Of };
                bool flesh = on is "creature" or "person";
                if (tool == Mining) Check(flesh ? thrown == 0 : thrown > 0 && wants.Any(w0 => w0.ToHtml(false) == spray.Of.ToHtml(false)),
                    $"the rollers throw {(flesh ? "no chips off" : "chips off")} a {on} ({thrown} sprays{(flesh ? "" : $" of #{spray.Of.ToHtml(false)}")})");
                if (!worked) GD.Print($"  ({tool} on a {on}: it met {(Tool.Met is { } m ? $"{m.On?.GetType().Name ?? "nothing"} at {m.At}, {m.Distance:F2} m" : "nothing")}; aimed at {at()}, eye {Eye})");
                if (tool == Sleeper) Check(worked && now.bolts > was.bolts && now.crackles > was.crackles, $"the Sleeper tool on a {on}: lightning as ever ({now.bolts - was.bolts} bolts, {now.crackles - was.crackles} crackles)");
                else Check(worked && now == was, $"the {tool} on a {on}: {Tool.Shots - pulses} pulses ({had:F1} to {has:F1}) and no lightning ({now.bolts - was.bolts} bolts, {now.arcs - was.arcs} arcs, {now.lit - was.lit} flashes, {now.crackles - was.crackles} crackles, {now.thunder - was.thunder} thunderclaps)");
                _game.Controls.ReleaseAll();
                if (row != null) _game.Zone.Remove(row);
                if (c != null) c.Removed = true;
                foreach (int x in _drive.Wait(15)) yield return x;
            }
        }
    }

    static bool Stone(TerrainStreamer.PlantSighting p) => p.Kind is Flora.Rock or Flora.LavaRock && p.Scale is > 0.7f and < 3f;
    static bool Crystal(TerrainStreamer.PlantSighting p) => p.Kind is Flora.Crystal or Flora.IceShard && p.Scale is > 0.7f and < 3f;
    static bool Tree(TerrainStreamer.PlantSighting p) => TreeFx.IsTree(p.Kind) && p.Scale > 0.8f;

    /// <summary>How many pulses <see cref="OffMiddle"/> gives what it is at.</summary>
    const int Worked = 2;

    /// <summary>Whether nothing has worn it, and it has more points than either drill's pulses will take off it: it is there to the end, and all that goes from it is the drill's doing.</summary>
    bool Whole(TerrainStreamer.PlantSighting p)
    {
        var (hp, max) = _game.Zone.PlantHealth(p);
        return hp == max && max > 1.1f * Worked * MathF.Max(Due(Mining), Due(Plasma));
    }

    /// <summary>What a pulse of a drill takes off a plant, by its tier.</summary>
    float Due(string id) => Rules.Lightning.BlockPerSecond * Rules.ShotInterval * Rules.TierOf(id).Shot;

    /// <summary>All of a sort that stand near and are not yet mined, whole and large enough to work at or not, the nearest first.</summary>
    List<TerrainStreamer.PlantSighting> AllStanding(Func<TerrainStreamer.PlantSighting, bool> which)
    {
        Vector3 from = _game.Survivor.WorldFeet;
        return _game.Zone.Streamer.FloraNear(from, 700f).Where(p => which(p) && !_game.Zone.Planet.Felled.Contains(p.Id) && _game.Zone.Places.PlaceAt(p.Root) == null).OrderBy(p => p.Root.DistanceTo(from)).ToList();
    }

    /// <summary>Whether <see cref="Beside"/> found a side of the last one to stand beside.</summary>
    bool _beside;

    /// <summary>What a look from the eye meets of a plant's own solid: how far off, or null.</summary>
    float? Solid(TerrainStreamer.PlantSighting of, Vector3 dir) =>
        _game.Zone.Look(Eye, dir, 6f, Mask.ShotStop, out LookHit hit) && hit.Vessel == null && hit.Collider == null && _game.Arms.PlantMet(hit.Rid, hit.Shape, hit.Point, out TerrainStreamer.PlantSighting met) && met.Id == of.Id ? hit.Distance : null;

    /// <summary>
    /// Each drill at a rock, a crystal and a tree that stand on the land, its work well off their middle: mined wherever the drill is on it, worn once a pulse by the one figure
    /// its tier gives, chips off it; and past its edge, or a hand's breadth out of touch, not at all. A world with none of a sort near its start says so by name.
    /// </summary>
    IEnumerable<int> Rock()
    {
        GD.Print("-- a rock, a crystal and a tree standing on the land --");
        var none = new List<string>();
        foreach (var (what, which) in new (string, Func<TerrainStreamer.PlantSighting, bool>)[] { ("rock", Stone), ("crystal", Crystal), ("tree", Tree) })
        {
            bool any = false;
            IEnumerable<int> Near() // (set-up: on over the land till whole ones of the sort stand near)
            {
                any |= AllStanding(which).Count > 0;
                for (int hop = 1; !AllStanding(which).Any(Whole) && hop < 5; hop++)
                {
                    foreach (int x in StandAt(_game, Play.FlatSpot(_game.Start, 500f * hop, Rolled.Next(6)))) yield return x;
                    for (int t = 0; t < 1200 && (t < 120 || !_game.Zone.Streamer.Settled); t++) yield return 0;
                    any |= AllStanding(which).Count > 0;
                }
                if (any && !AllStanding(which).Any(Whole)) throw new InvalidOperationException($"SET-UP MISS: no {what} near that nothing has worn, with more than the {Worked * Due(Plasma):F1} points the drills take");
            }
            foreach (int x in Near()) yield return x;
            if (!any) { none.Add(what); continue; }
            float rate = Rules.GatherRate;
            Rules.GatherRate = 1e-6f; // (set-up: the ground holds, or what stands on it would go with it)
            if (what == "rock") foreach (int x in Boulder(none)) yield return x;
            foreach (string id in new[] { Mining, Plasma })
            {
                // (The nearest whole one a sleeper can stand beside: one low in the ground, or on ice, may have no side for it.)
                foreach (int x in Near()) yield return x;
                _beside = false;
                foreach (TerrainStreamer.PlantSighting one in AllStanding(which).Where(Whole).Take(6))
                {
                    foreach (int x in OffMiddle(what, one, id)) yield return x;
                    if (_beside) break;
                }
                if (!_beside) throw new InvalidOperationException($"SET-UP MISS: none of the six nearest of the sort has a side to stand beside for the {id} ({what})");
            }
            Rules.GatherRate = rate;
        }
        foreach (string what in none) GD.Print($"SKIPPED {what}: none stands near the start");
    }

    /// <summary>How wide a plant's solid is at its widest, m; 0 with none known.</summary>
    float Across(TerrainStreamer.PlantSighting p) => _game.Zone.Streamer.SolidsNear(p.Root, 4f).Where(o => o.solid.Id == p.Id).Select(o => 2f * MathF.Max(o.solid.Extents.X, o.solid.Extents.Z)).DefaultIfEmpty(0f).Max();

    /// <summary>A boulder wider than the drill's touch, stood beside at one side: its far side, in plain view and out of touch, isn't mined from there.</summary>
    IEnumerable<int> Boulder(List<string> none)
    {
        foreach (int x in Hold(Mining)) yield return x;
        foreach (TerrainStreamer.PlantSighting big in AllStanding(Stone).Where(p => Whole(p) && Across(p) > Drill.Reach).Take(6))
        {
            foreach (int x in Beside("boulder", big)) yield return x;
            if (!_beside) continue;
            Vector3 straight = (big.Root + Vector3.Up * 0.5f * big.Scale - Eye).Normalized(), side = straight.Cross(Vector3.Up).Normalized();
            float From(Vector3 dir) => Solid(big, dir) is { } d ? (Eye + dir * d).DistanceTo(_game.Survivor.WorldHips()) : 0f;
            Vector3 far = Enumerable.Range(-20, 41).SelectMany(k => Enumerable.Range(-10, 31).Select(q => straight.Rotated(side, q * 0.03f).Rotated(Vector3.Up, k * 0.04f))).MaxBy(From);
            float off = From(far);
            if (off < Drill.Reach + 0.1f) continue; // (all of it that is in view from here is within touch)
            Vector3 there = Eye + far * Solid(big, far).Value;
            float had = _game.Zone.PlantHealth(big).Hp;
            foreach (int x in _drive.LookAt(there, 10)) yield return x;
            foreach (int x in Press(there, 60)) yield return x;
            _game.Controls.ReleaseAll();
            bool stands = !_game.Zone.Planet.Felled.Contains(big.Id);
            Check(stands && _game.Zone.PlantHealth(big).Hp == had, $"a boulder {Across(big):F1} m wide isn't mined at its far side, {off:F2} m from the hips, from beside it ({had:F1} points before, {(stands ? _game.Zone.PlantHealth(big).Hp : 0f):F1} after)");
            yield break;
        }
        none.Add("boulder wider than the touch");
    }

    /// <summary>The ways the look goes from where <see cref="Beside"/> has them stand: onto the plant's side, and just past its edge.</summary>
    Vector3 _on, _past;

    /// <summary>Set-up: the sleeper put on the ground beside a plant, within the mining drill's touch of it (<see cref="_beside"/>: whether it has such a side).</summary>
    IEnumerable<int> Beside(string what, TerrainStreamer.PlantSighting plant)
    {
        Vector3 aim = plant.Root + Vector3.Up * (what == "tree" ? 1.2f : 0.5f * plant.Scale);
        // (How far a look meets it from the hips, which is how the drill's touch goes; none: not at all.)
        float FromHips(Vector3 dir) => Solid(plant, dir) is { } d ? (Eye + dir * d).DistanceTo(_game.Survivor.WorldHips()) : float.MaxValue;
        bool Near(float within) => Enumerable.Range(-6, 13).Any(k => FromHips((aim - Eye).Normalized().Rotated(Vector3.Up, k * 0.05f)) < within);
        // From a side nothing else stands on, on the ground beside it and not up on it: one with a side of it within touch, and an edge to look past.
        _beside = false;
        for (int side = 0; side < 8 && !_beside; side++)
        {
            foreach (int x in StandAt(_game, plant.Root + Vector3.Back.Rotated(Vector3.Up, side * MathF.PI / 4f) * (plant.Scale + 2.5f))) yield return x;
            if (!Near(6f)) continue;
            // Walked up to it until it is within touch, as a player goes.
            for (int i = 0; i < 300 && !Near(Drill.Reach.Value - 0.2f); i++)
            {
                _drive.Face(aim);
                _game.Controls.Hold(Key.W, true);
                yield return 0;
            }
            _game.Controls.ReleaseAll();
            Vector3 was = Vector3.Zero;
            for (int i = 0, still = 0; i < 240 && still < 15; i++) { still = was.DistanceTo(Eye) < 0.002f ? still + 1 : 0; was = Eye; yield return 0; } // (till they stand still: ice slides)
            if (_game.Zone.Look(_game.Survivor.WorldFeet + Vector3.Up * 0.3f, Vector3.Down, 0.8f, Mask.ShotStop, out LookHit under) && under.Collider == null && _game.Arms.PlantMet(under.Rid, under.Shape, under.Point, out _)) continue;
            Vector3 straight = (aim - Eye).Normalized();
            // (A crystal is several shards, with gaps between: each way the look can go, by hundredths of a radian, that meets it within touch.)
            var meet = Enumerable.Range(-80, 161).Where(k => FromHips(straight.Rotated(Vector3.Up, k * 0.01f)) < Drill.Reach - 0.05f).ToList();
            var firm = meet.Where(k => Enumerable.Range(k - 3, 7).All(meet.Contains)).ToList();
            if (firm.Count == 0) firm = meet.Where(k => meet.Contains(k - 1) && meet.Contains(k + 1)).ToList();
            if (firm.Count == 0) continue;
            _on = straight.Rotated(Vector3.Up, firm[^1] * 0.01f);
            int last = Enumerable.Range(-80, 240).Last(k => Solid(plant, straight.Rotated(Vector3.Up, k * 0.01f)) != null);
            _past = straight.Rotated(Vector3.Up, last * 0.01f + 0.08f);
            _beside = last < 150;
        }
        if (!_beside) GD.Print($"  (no side of this {what} to stand beside, within touch and with an edge to look past: {plant.Kind}, {plant.Scale:F1} big; the next)");
    }

    IEnumerable<int> OffMiddle(string what, TerrainStreamer.PlantSighting plant, string id)
    {
        foreach (int x in Hold(id)) yield return x;
        foreach (int x in Beside(what, plant)) yield return x;
        if (!_beside) yield break;
        float Hp() => _game.Zone.Planet.Felled.Contains(plant.Id) ? 0f : _game.Zone.PlantHealth(plant).Hp;
        float FromHips(Vector3 dir) => Solid(plant, dir) is { } d ? (Eye + dir * d).DistanceTo(_game.Survivor.WorldHips()) : float.MaxValue;
        Vector3 on = _on, past = _past;
        float off = Solid(plant, on).Value;
        Vector3 at = Eye + on * off, beyond = Eye + past * 4f;
        Vector3 axis = plant.Root - at;
        float aside = new Vector2(axis.X, axis.Z).Length();
        foreach (int x in _drive.LookAt(beyond, 10)) yield return x;
        float had = Hp(), max = _game.Zone.PlantMax(plant);
        // (Past it from wherever the eye is that tick: on ice a sleeper slides, and a look at a point that stands still would come onto it.)
        Vector3 eye = Eye;
        int swung = 0, on0 = Tool.Shots;
        bool Clear() => Enumerable.Range(-4, 9).All(k => Solid(plant, past.Rotated(Vector3.Up, k * 0.01f)) == null);
        for (int i = 0; i < 60; i++)
        {
            for (int k = 0; k < 60 && !Clear(); k++, swung++) past = past.Rotated(Vector3.Up, 0.02f);
            foreach (int x in Press(Eye + past * 4f, 1)) yield return x;
        }
        GD.Print($"  (the eye moved {eye.DistanceTo(Eye):F2} m meanwhile, the look was turned on {swung} times, {Tool.Shots - on0} pulses, met last {(Tool.Met is { } m ? m.Ground ? "ground" : m.Plant is { } p ? $"{p.Plant} ({(p.Id == plant.Id ? "it" : "another")})" : "else" : "nothing")})");
        _game.Controls.ReleaseAll();
        Check(Hp() == had && !_game.Zone.Planet.Felled.Contains(plant.Id), $"the {id} past the edge of a {what} takes nothing off it ({plant.Kind}, {plant.Scale:F1} big: {had:F1} points before, {Hp():F1} after a second of it)");
        foreach (int x in _drive.LookAt(at, 10)) yield return x;
        float meets = Tool.Met?.Distance ?? float.NaN;
        int pulses = Tool.Shots, sprays = _game.Zone.Dust.Sprays;
        for (int i = 0; i < 120 && Tool.Shots < pulses + Worked && Hp() > 0f; i++) foreach (int x in Press(at, 1)) yield return x;
        _game.Controls.ReleaseAll();
        int landed = Tool.Shots - pulses;
        float due = Due(id), took = had - Hp();
        Check(landed > 0 && MathF.Abs(took - MathF.Min(had, due * landed)) < 0.01f * max + 0.01f && (id == Plasma || _game.Zone.Dust.Sprays == sprays + landed),
            $"the {id} on the side of a {what}, {aside:F2} m off its middle, mines it: {took:F2} of its {max:F1} points in {landed} pulses, {due:F2} a pulse due, met at {meets:F2} m, {_game.Zone.Dust.Sprays - sprays} sprays of chips");
        if (id == Plasma) yield break;
        // Stepped back a hand's breadth out of touch, by its own measure, from the hips: nothing.
        float From() => FromHips((at - Eye).Normalized());
        for (int i = 0; i < 200 && !(From() > Drill.Reach + 0.1f); i++)
        {
            _drive.Face(at);
            _game.Controls.Hold(Key.S, true);
            yield return 0;
        }
        _game.Controls.ReleaseAll();
        foreach (int x in _drive.LookAt(at, 20)) yield return x;
        float away = From();
        had = Hp();
        foreach (int x in Press(at, 60)) yield return x;
        _game.Controls.ReleaseAll();
        Check(away > Drill.Reach + 0.05f && away < Drill.Reach + 0.6f && Hp() == had && !_game.Zone.Planet.Felled.Contains(plant.Id), $"and out of touch of the {what}, {away:F2} m from the hips, nothing ({had:F1} points before, {Hp():F1} after)");
    }

    /// <summary>The plants about the start that are not yet cut, the nearest first.</summary>
    List<TerrainStreamer.PlantSighting> PlantsBy()
    {
        Vector3 from = In(0f, Deep, 0f);
        return _game.Zone.Streamer.FloraNear(from, 700f).Where(p => p.Root.DistanceTo(from) >= 18f && p.Scale >= 0.6f && !_game.Zone.Planet.Felled.Contains(p.Id)).OrderBy(p => p.Root.DistanceTo(from)).ToList();
    }

    // ---- What another sleeper sees and hears --------------------------------------------------------------

    IEnumerable<int> Others()
    {
        GD.Print("-- another sleeper's drills, seen and heard by the first --");
        foreach (int x in Stand(In(2.5f, 0f, 5f))) yield return x;
        Slice.Player.Sleeper b = null;
        foreach (int x in _drive.Harness.AddSleeper(_drive.Harness.Here(), In(-1f, 0f, 1.2f), s => b = s)) yield return x;
        var tool = new SleeperTool(b, new Slice.Construction.BuildTool(b, _game));
        foreach (string id in new[] { Mining, Plasma })
        {
            tool.ItemId = id;
            Vector3 feet = In(-1f, 0f, id == Mining ? 0.9f : 4f);
            for (int i = 0; i < 40; i++) { b.Body.PlaceOutside((feet + Vector3.Up * 0.05f).ToNumerics()); yield return 0; }
            foreach (int x in _drive.Wait(15)) yield return x;
            if (!Stands(b.Body.WorldFeet, feet)) throw new InvalidOperationException($"SET-UP MISS: the other sleeper, put at {feet}, stands at {b.Body.WorldFeet}");
            (b.Body.Yaw, b.Body.Pitch) = (0f, -0.15f);
            foreach (int x in _drive.LookAt(In(-1f, 1.2f, 0f), 5)) yield return x;
            int before = Store.RemovedCount, bursts = _game.Zone.Dust.Bursts, sprays = _game.Zone.Dust.Sprays, bolts = Fx.LightningBolts;
            ToolLoop loop = id == Mining ? ToolLoop.Bite : ToolLoop.Plasma;
            float heard = 0f, seen = 0f;
            bool bit = false;
            Vector3 from = default;
            for (int i = 0; i < 60; i++)
            {
                tool.Tick(1f / 60f, true);
                if (i == 0) Touches("the wall", tool, b.Body);
                // (A mining drill is through soft ground in a tick or two, and runs on in the hole: biting or turning free, one drill is heard.)
                foreach (ToolLoop one in new[] { loop, id == Mining ? ToolLoop.Drill : loop })
                {
                    if (_game.Arms.Sounds.Hears(tool, one) is not { } sound) continue;
                    bit |= one == loop;
                    if (sound.Up >= heard) (heard, from) = (sound.Up, sound.At);
                }
                if (Fx.DrawnPlasma(tool) is { } stream) seen = MathF.Max(seen, stream.Up);
                yield return 0;
            }
            Check(Store.RemovedCount > before && _game.Zone.Dust.Bursts > bursts && bit && heard > 0.99f && from.DistanceTo(_game.Survivor.WorldEye()) < 12f && Fx.LightningBolts == bolts && (id == Mining ? _game.Zone.Dust.Sprays > sprays : seen > 0.99f),
                $"another sleeper's {id}: {Store.RemovedCount - before} cells and {_game.Zone.Dust.Bursts - bursts} bursts of grit, {_game.Zone.Dust.Sprays - sprays} sprays of chips, its sound up to {heard:F2} from {from.DistanceTo(_game.Survivor.WorldEye()):F1} m off{(id == Plasma ? $", its stream up to {seen:F2}" : "")}, no bolt");
            for (int i = 0; i < 30; i++) { tool.Tick(1f / 60f, false); yield return 0; }
            Check(_game.Arms.Sounds.Hears(tool, loop) == null && _game.Arms.Sounds.Hears(tool, ToolLoop.Drill) == null && Fx.DrawnPlasma(tool) == null, $"and gone when they let go of the {id}");
        }
    }

    // ---- What it costs to draw ------------------------------------------------------------------------------

    IEnumerable<int> Frames()
    {
        GD.Print("-- a frame's time with each tool at work on the wall (figures) --");
        Rid view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        float rate = Rules.GatherRate;
        Rules.GatherRate = 1e-6f; // (set-up: the wall holds)
        int turns = 0;
        foreach (int turn in new[] { 0, 1 })
            foreach (string tool in new[] { Sleeper, Mining, Plasma })
            {
                foreach (int x in Hold(tool)) yield return x;
                foreach (int x in Stand(In(0f, 0f, 0.9f))) yield return x;
                foreach (int x in _drive.HoldPrimary(Eye + Vector3.Forward, 60)) yield return x;
                var cpu = new List<double>();
                var gpu = new List<double>();
                for (int i = 0; i < 240; i++)
                {
                    foreach (int x in Press(Eye + Vector3.Forward, 1)) yield return x;
                    cpu.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000 + RenderingServer.ViewportGetMeasuredRenderTimeCpu(view));
                    gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
                }
                cpu.Sort();
                gpu.Sort();
                GD.Print($"  FRAME {tool} (turn {turn + 1}): processor {cpu[120]:F2} ms in the middle, {cpu[228]:F2} at the 95th; graphics {gpu[120]:F2} and {gpu[228]:F2}");
                turns++;
            }
        Rules.GatherRate = rate;
        if (turns != 6) throw new InvalidOperationException($"SET-UP MISS: {turns} turns timed of 6");
    }

    // ---- The chips' colour ---------------------------------------------------------------------------------

    /// <summary>The chips as they are drawn against the ground they are off, read from the picture: of its colour, whatever the light.</summary>
    IEnumerable<int> Colour()
    {
        GD.Print("-- the chips' colour in the picture --");
        foreach (int x in Hold(Mining)) yield return x;
        float rate = Rules.GatherRate;
        Rules.GatherRate = 1e-6f; // (set-up: the ground holds)
        Harness.TimeOfDay(_game.Zone, Harness.SunHour(_game.Zone, highest: false));
        foreach (int x in _drive.Wait(90)) yield return x; // (set-up: by night, so one white lamp lights the ground and the chips alike)
        foreach (var (what, feet, at) in new (string, Vector3, Func<Vector3>)[]
        {
            ("wall", In(1.5f, 0f, 1.1f), () => Eye + new Vector3(0f, -0.1f, -1f)),
            ("ground", In(1.5f, 0f, 9f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.45f)),
            ("land", In(0f, Deep + 1f, Out + 4f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.45f)),
        })
        {
            foreach (int x in what == "land" ? StandAt(_game, feet) : Stand(feet)) yield return x;
            foreach (int x in _drive.LookAt(at(), 30)) yield return x;
            Camera3D camera = GetViewport().GetCamera3D();
            var lamp = new OmniLight3D { OmniRange = 8f, LightEnergy = 0.6f }; // (set-up: a white lamp at the eye)
            _game.Zone.AddChild(lamp);
            lamp.GlobalPosition = Eye + Vector3.Up * 0.2f;
            foreach (int x in _drive.Wait(10)) yield return x;
            // What it is off: a patch about the look, clear of the reticle and the tool.
            Image bare = GetViewport().GetTexture().GetImage();
            Vector2 view = GetViewport().GetVisibleRect().Size, scale = new(bare.GetWidth() / view.X, bare.GetHeight() / view.Y);
            var ground = new List<Color>();
            for (int i = 0; i < 400; i++) ground.Add(bare.GetPixel((int)(bare.GetWidth() * (0.36f + 0.1f * (i % 20) / 20f)), (int)(bare.GetHeight() * (0.36f + 0.12f * (i / 20) / 20f))).SrgbToLinear());
            if (!Tool.HasTarget || Tool.Met is not { } on) throw new InvalidOperationException($"SET-UP MISS: the drill touches no ground at the {what}");
            Color paint = _game.Zone.Planet.GroundColor(_game.Zone.Planet.Terrain.Material(Tool.Target), on.At);
            var chips = new List<Color>();
            for (int shot = 0; shot < 12; shot++)
            {
                foreach (int x in Press(at(), 10)) yield return x;
                Image now = GetViewport().GetTexture().GetImage();
                foreach (var (p, size) in _game.Zone.Dust.Flying())
                {
                    if (size < 0.012f || camera.IsPositionBehind(p)) continue;
                    Vector2 q = camera.UnprojectPosition(p) * scale;
                    // (Left of the tool, where nothing of it lies over them.)
                    if (q.X < 4 || q.Y < 4 || q.X > bare.GetWidth() * 0.46f || q.Y > bare.GetHeight() * 0.75f) continue;
                    chips.Add(now.GetPixel((int)q.X, (int)q.Y).SrgbToLinear());
                }
            }
            lamp.QueueFree();
            static Color Middle(List<Color> of) => new(of.Select(c => c.R).Order().ElementAt(of.Count / 2), of.Select(c => c.G).Order().ElementAt(of.Count / 2), of.Select(c => c.B).Order().ElementAt(of.Count / 2));
            static float Sum(Color c) => c.R + c.G + c.B;
            if (chips.Count < 20) throw new InvalidOperationException($"SET-UP MISS: {chips.Count} chips in clear view off the {what}");
            Color a = Middle(ground), b = Middle(chips);
            _game.Controls.ReleaseAll();
            if (Arg("shots") != null) Picture($"colour-{what}.png");
            // (A chip is the rock broken fresh: a wall's beds and the varnish of its weathering, drawn over the rock's own colour, aren't on it. So by hue it is
            // the ground as drawn there or the ground's own colour, whichever is nearer, and by light the ground as drawn.)
            float Apart(Color of) => MathF.Max(MathF.Abs(of.R / Sum(of) - b.R / Sum(b)), MathF.Max(MathF.Abs(of.G / Sum(of) - b.G / Sum(b)), MathF.Abs(of.B / Sum(of) - b.B / Sum(b))));
            float drawn = Apart(a), own = Apart(paint.SrgbToLinear()), light = Sum(b) / Sum(a);
            Check(MathF.Min(drawn, own) < 0.06f && light is > 0.4f and < 2.2f, $"the chips off the {what} are of its colour as drawn: #{b.LinearToSrgb().ToHtml(false)} on #{a.LinearToSrgb().ToHtml(false)}, {drawn:F3} apart in hue ({own:F3} from its own colour, #{paint.ToHtml(false)}), {light:F2} times as light ({chips.Count} chips)");
        }
        Rules.GatherRate = rate;
    }

    // ---- Pictures ---------------------------------------------------------------------------------------------

    readonly List<string> _pictures = new();

    void Picture(string name)
    {
        string folder = Arg("shots") ?? throw new InvalidOperationException("--part=look wants --shots=FOLDER");
        System.IO.Directory.CreateDirectory(folder);
        string file = System.IO.Path.Combine(folder, name);
        GetViewport().GetTexture().GetImage().SavePng(file);
        _pictures.Add(file);
        GD.Print($"  (picture: {name})");
    }

    IEnumerable<int> Look()
    {
        float rate = Rules.GatherRate;
        // The models by themselves, large, before the cutting's far end in the light.
        foreach (string id in new[] { Mining, Plasma })
        {
            ItemModel model = HeldTool.Build(_game.Zone.Data.Items.Item(id));
            var stand = new Node3D();
            _game.Zone.AddChild(stand);
            stand.AddChild(model.Root);
            model.Root.Transform = new Transform3D(Basis.FromScale(Vector3.One * 5f), Vector3.Zero);
            stand.GlobalPosition = In(1.5f, 2.6f, 5f);
            foreach (int x in Stand(In(-3f, 0f, 11f))) yield return x;
            foreach (var (side, from) in new[] { ("front", new Vector3(1.55f, 0.75f, -1.75f)), ("back", new Vector3(1.5f, 0.8f, 1.45f)) })
            {
                Vector3 middle = stand.GlobalPosition + new Vector3(0f, 0.05f, -0.35f);
                _game.FixedCamera = new Transform3D(Basis.Identity, middle + from).LookingAt(middle, Vector3.Up);
                foreach (int x in _drive.Wait(12)) yield return x;
                Picture($"model-{id}-{side}.png");
            }
            _game.FixedCamera = null;
            stand.QueueFree();
        }
        // The arm at a wall, at the ground, at the foot of the wall and at a tunnel's roof (the ground held, for a steady picture).
        Clear(-4, -2, 0, 1, -4, -1);
        foreach (int x in Hold(Mining)) yield return x;
        Rules.GatherRate = 1e-6f;
        foreach (var (name, feet, at) in new (string, Vector3, Func<Vector3>)[]
        {
            ("arm-wall", In(1.5f, 0f, 1.15f), () => Eye + new Vector3(0f, -0.1f, -1f)),
            ("arm-ground", In(1.5f, 0f, 9f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.45f)),
            ("arm-step", In(1.5f, 0f, 9f), () => _game.Survivor.WorldFeet + new Vector3(0f, 0f, -0.9f)),
            ("arm-foot", In(1.5f, 0f, 0.8f), () => In(1.5f, 0.1f, -0.1f)),
            ("arm-roof", In(-3f, 0f, -1.2f), () => Eye + new Vector3(0f, 1f, -0.7f)),
        })
        {
            foreach (int x in Stand(feet)) yield return x;
            foreach (int x in Press(at(), 45)) yield return x;
            GD.Print($"  (arm: {_game.Hands.Arm})");
            Picture($"{name}.png");
            _game.Controls.ReleaseAll();
            foreach (int x in _drive.Wait(20)) yield return x;
        }
        Rules.GatherRate = rate;
        // At work on a boulder out on the land, on its sunny side.
        TerrainStreamer.PlantSighting rock = AllStanding(Stone).Cast<TerrainStreamer.PlantSighting?>().FirstOrDefault() ?? throw new InvalidOperationException("SET-UP MISS: no rock standing within 700 m");
        DirectionalLight3D sun = GetTree().Root.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>().Where(l => l.IsVisibleInTree()).OrderByDescending(l => l.LightEnergy).First();
        Vector3 to = sun.GlobalBasis.Z;
        to = new Vector3(to.X, 0f, to.Z).Normalized();
        GD.Print($"  (a boulder {rock.Scale:F1} big at {rock.Root}, the sun toward {to})");
        IEnumerable<int> Facing(Vector3 way, float off)
        {
            foreach (int x in StandAt(_game, rock.Root + way * (rock.Scale + off))) yield return x;
            foreach (int x in _drive.LookAt(rock.Root + Vector3.Up * 0.5f * rock.Scale, 12)) yield return x;
        }
        Vector3 aim = rock.Root + Vector3.Up * 0.5f * rock.Scale;
        Vector3 round = to.Rotated(Vector3.Up, 0.6f);
        _game.Zone.Data.Rules.Plants.Boulder = 1e6f; // (set-up: the rock holds, for a steady picture)
        foreach (int x in Hold(Mining)) yield return x;
        foreach (int x in Facing(round, 0.45f)) yield return x;
        Picture("mining-rest.png");
        foreach (int x in Press(aim, 40)) yield return x;
        GD.Print($"  (on {Tool.Met?.Distance:F2} m, a plant ahead {Tool.BlockHealth})");
        Picture("mining-rock.png");
        // From the side: the chips as anyone else there sees them.
        Vector3 bite = Tool.Met?.At ?? aim, across0 = round.Cross(Vector3.Up);
        _game.FixedCamera = new Transform3D(Basis.Identity, bite + across0 * 2.2f + round * 0.6f + Vector3.Up * 0.5f).LookingAt(bite + round * 0.3f, Vector3.Up);
        foreach (int x in Press(aim, 25)) yield return x;
        Picture("mining-side.png");
        _game.FixedCamera = null;
        _game.Controls.ReleaseAll();
        Rules.GatherRate = 1e-6f; // (set-up: the ground holds, for a steady picture)
        foreach (int x in Stand(OnGround(_game.Survivor.WorldFeet + round * 4f))) yield return x;
        Vector3 ground = _game.Survivor.WorldFeet - round * 0.6f;
        foreach (int x in Press(ground, 50)) yield return x;
        Picture("mining-ground.png");
        _game.Controls.ReleaseAll();
        foreach (int x in Hold(Plasma)) yield return x;
        foreach (int x in Facing(round, 4f)) yield return x;
        aim = rock.Root + Vector3.Up * 0.35f * rock.Scale;
        foreach (int x in Press(aim, 60)) yield return x;
        Picture("plasma-eyes.png");
        Vector3 me = _game.Survivor.WorldFeet, half = (me + aim) * 0.5f + Vector3.Up * 0.8f, across = (aim - me).Normalized().Cross(Vector3.Up).Normalized();
        _game.FixedCamera = new Transform3D(Basis.Identity, half + across * 3.6f + Vector3.Up * 0.7f).LookingAt(half, Vector3.Up);
        foreach (int x in Press(aim, 20)) yield return x;
        Picture("plasma-side.png");
        _game.FixedCamera = null;
        _game.Controls.ReleaseAll();
        Rules.GatherRate = rate;
        if (_pictures.Count != 15 || _pictures.Any(f => new System.IO.FileInfo(f).Length < 20000)) throw new InvalidOperationException($"SET-UP MISS: {_pictures.Count} pictures taken, or one blank");
    }
}
