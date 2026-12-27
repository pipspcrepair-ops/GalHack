using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.World;
using N = System.Numerics;
using SInt3 = GalHack.Structures.Int3;
using Structure = GalHack.Structures.Structure;
using GalHack.Testing;
using static GalHack.Testing.Checks;

namespace PhysicsSandbox;

/// <summary>
/// Stepping down (T1.9, the bunker's stairs): down a flight of stairs at a walk, as the bunker's way in is walked (a block of
/// the stairs shape a metre up each metre, two half-metre treads each), on a base turned to three headings, the feet keep to
/// the treads, never dropping further than a step at once. Then up every way up (T7.38): each shape marked a step or a slope,
/// in the runs its pitch is built in, is walked up holding forward, never jumping. Then through every door, open, both ways.
/// (-- --steps runs only these.)
/// </summary>
public partial class PhysicsTest
{
    IEnumerable<int> StepsDown()
    {
        Catalogue cat = _w.Catalogue;
        Player p = _w.Player;
        float step = _w.Rules.Walking.StepHeight;
        const int Flight = 6;
        Orientations.TryParse("+y+z", out int rising); // as the bunker's: rising toward -z
        var drops = new List<string>();
        float worstDrop = 0f;
        foreach (float heading in new[] { 0f, 0.6f, 1.1f })
        {
            N.Vector3 at = _w.Ground(-110f, -110f) + N.Vector3.UnitY * 40f; // where the stand-on yard stands, clear of everything

            // Down the flight: from the deck at its head, W toward its foot, looking the way it goes.
            var s = new Structure(cat) { Name = "Flight", Mode = CoreMode.Base, GravityOn = true };
            BlockType steel = cat.Type("iron-plated");
            ShapeDef stairs = cat.Shape("stairs");
            s.Set(new SInt3(-3, 0, 0), Building.Make(s, cat.CoreType));
            for (int x = -1; x <= 1; x++)
            {
                for (int z = 0; z <= 4; z++) s.Set(new SInt3(x, 0, z), Building.Make(s, steel));
                for (int k = 1; k <= Flight; k++)
                {
                    for (int y = 0; y < k; y++) s.Set(new SInt3(x, y, -k), Building.Make(s, steel));
                    s.Set(new SInt3(x, k, -k), Building.Make(s, steel, stairs, rising));
                }
                for (int z = Flight + 1; z <= Flight + 4; z++)
                    for (int y = 0; y <= Flight; y++) s.Set(new SInt3(x, y, -z), Building.Make(s, steel));
            }
            s.DirtyChunks.Clear();
            Ship flight = Ship.SpawnBase(_w, s, at, heading);
            for (int i = 0; i < 5; i++) yield return 0;
            p.PlaceOutside(flight.Body.InParentPoint(new N.Vector3(0f, Flight + 0.55f, -(Flight + 3))));
            p.Yaw = heading + MathF.PI;
            p.Pitch = 0f;
            for (int i = 0; i < 30; i++) yield return 0;
            N.Vector3 start = flight.Body.InParentToLocal(p.Body.InParentPosition);
            bool onHead = p.Body.OnFloor && MathF.Abs(start.Y - (Flight + 0.5f)) < 0.1f;
            float left = start.Y, drop = 0f;
            int ticks = 0, aloft = 0;
            for (; ticks < 300 && flight.Body.InParentToLocal(p.Body.InParentPosition).Z < 2f; ticks++)
            {
                p.Legs.Move = new N.Vector2(0f, -1f);
                yield return 0;
                float y = flight.Body.InParentToLocal(p.Body.InParentPosition).Y;
                if (!p.Body.OnFloor) { aloft++; continue; }
                drop = MathF.Max(drop, left - y);
                left = y;
            }
            p.Legs.Move = N.Vector2.Zero;
            N.Vector3 end = flight.Body.InParentToLocal(p.Body.InParentPosition);
            bool atFoot = end.Z >= 2f && MathF.Abs(end.Y - 0.5f) < 0.1f;
            worstDrop = MathF.Max(worstDrop, drop);
            GD.Print($"    (heading {heading:F1}: down the flight from z {start.Z:F1} y {start.Y:F2} to z {end.Z:F1} y {end.Y:F2} in {ticks} ticks, {aloft} off its feet, the most dropped at once {drop:F2} m)");
            if (!onHead || !atFoot || drop > step) drops.Add($"heading {heading:F1}: {(onHead ? "" : "not stood on the head first; ")}{(atFoot ? "" : "never down on the foot's deck; ")}dropped {drop:F2} m at once");
            _w.Remove(flight);
        }
        foreach (string d in drops) GD.Print($"    {d}");
        Check(drops.Count == 0, $"down a flight of {Flight} stairs at a walk, at three headings: the feet keep to the treads, never dropping more than a step at once (worst {worstDrop:F2} m)");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// Every way up, as it is built: a pitch's shapes in their run (low, middle, high), a half-width one beside its mirror image.
    /// Every shape marked a way up must be in one.
    /// </summary>
    static readonly string[][] WayRuns =
    {
        new[] { "half" }, new[] { "quarter-kerb" }, new[] { "eighth" }, new[] { "chamfer-half" }, new[] { "rounded-half" }, new[] { "cylinder-short" },
        new[] { "stairs" }, new[] { "stairs-outer" }, new[] { "stairs-narrow" },
        new[] { "slope" }, new[] { "slope-2-low", "slope-2-high" }, new[] { "slope-3-low", "slope-3-mid", "slope-3-high" }, new[] { "ridge" },
        new[] { "slope-narrow" }, new[] { "slope-2-low-narrow", "slope-2-high-narrow" }, new[] { "slope-to-gentle" },
        new[] { "hip-45" }, new[] { "hip-1-2-low", "hip-1-2-high" }, new[] { "hip-1-3-low", "hip-1-3-middle", "hip-1-3-high" },
        new[] { "valley-1-2-low", "valley-1-2-high" }, new[] { "valley-1-3-low", "valley-1-3-middle", "valley-1-3-high" },
        new[] { "pyramid-low" },
    };

    /// <summary>The flights that turn: a flight of the shape, a landing block at its top tread's height, then the flight on at 90 degrees.</summary>
    static readonly string[] Turns = { "stairs", "slope" };

    /// <summary>
    /// Up every way up: each run on its own lane of a base, rising away from the deck it starts on, walked up holding forward along
    /// the lane's middle, then either side of it (a valley's slopes, an outer corner stair's tread). Pass: along one of them the feet
    /// reach the run's top on that line (within 8 cm), and the walker goes on over it, never jumping, never thrown up.
    /// </summary>
    IEnumerable<int> WaysUp()
    {
        Catalogue cat = _w.Catalogue;
        Player p = _w.Player;
        var listed = WayRuns.SelectMany(r => r).ToHashSet();
        var missing = cat.ShapeFamilies.SelectMany(f => f.Shapes).Where(x => x.Way != ShapeWay.None && !listed.Contains(x.Id)).Select(x => x.Id).ToList();
        var notWays = listed.Where(id => cat.Shape(id).Way == ShapeWay.None).ToList();
        Check(missing.Count == 0 && notWays.Count == 0, $"every shape marked a way up is walked here ({listed.Count}){(missing.Count > 0 ? "; not: " + string.Join(", ", missing) : "")}{(notWays.Count > 0 ? "; walked but not marked: " + string.Join(", ", notWays) : "")}");

        var s = new Structure(cat) { Name = "Ways up", Mode = CoreMode.Base, GravityOn = true };
        BlockType steel = cat.Type("iron-plated");
        Orientations.TryParse("+y+z", out int rising); // rising toward -z, the way the walker goes
        s.Set(new SInt3(-4, 0, 0), Building.Make(s, cat.CoreType));
        var lanes = new List<(string[] Run, int X, float[] Lines)>();
        for (int i = 0; i < WayRuns.Length; i++)
        {
            string[] run = WayRuns[i];
            int x0 = i * 4;
            for (int x = -2; x <= 2; x++)
                for (int z = -run.Length - 4; z <= 4; z++) s.Set(new SInt3(x0 + x, 0, z), Building.Make(s, steel));
            for (int k = 0; k < run.Length; k++)
            {
                Block b = Building.Make(s, steel, cat.Shape(run[k]), rising);
                s.Set(new SInt3(x0, 1, -1 - k), b);
                // A half-width shape (all of it on one side of the cell) beside its mirror image: one full-width way.
                if (cat.Shape(run[k]).Points.All(q => q.X <= 1e-4f)) s.Set(new SInt3(x0 - 1, 1, -1 - k), Building.MirrorBlock(s, b, 0));
            }
            // The lines across the lane, middle first (a narrow pair's joint is its middle).
            bool pair = cat.Shape(run[0]).Points.All(q => q.X <= 1e-4f);
            lanes.Add((run, x0, pair ? new[] { x0 - 0.5f } : new[] { x0, x0 - 0.25f, x0 + 0.25f }));
        }
        // An NPC routes up each one too: the nav grid (built from the shapes' own surfaces) has a node on the run's last shape, at
        // the height of its surface there, and joins the deck in front to it, both ways.
        NavGrid nav = NavGrid.Build(s);
        var unrouted = new List<string>();
        foreach (var (run, x0, _) in lanes)
        {
            var foot = new SInt3(x0, 1, 2);
            float surface = TopAt(s, x0, -run.Length, 2.49f, 0.4f);
            SInt3? top = new[] { 1, 2 }.Select(y => new SInt3(x0, y, -run.Length)).Where(nav.Floor.ContainsKey).Select(c => (SInt3?)c).FirstOrDefault();
            if (top is not SInt3 t || MathF.Abs(nav.Floor[t] - surface) > 0.06f || nav.FindPath(foot, t) == null || nav.FindPath(t, foot) == null)
                unrouted.Add($"{string.Join(" + ", run)} ({(top is SInt3 u ? $"node floor {nav.Floor[u]:F2}" : "no node")} on its surface at {surface:F2})");
        }
        Check(unrouted.Count == 0, $"an NPC routes up every way up and back, {lanes.Count} runs, on the nav grid{(unrouted.Count > 0 ? "; not: " + string.Join(", ", unrouted) : "")}");

        s.DirtyChunks.Clear();
        Ship yard = Ship.SpawnBase(_w, s, _w.Ground(-110f, -110f) + N.Vector3.UnitY * 40f, 0f); // where the flight stood
        for (int i = 0; i < 5; i++) yield return 0;

        var failed = new List<string>();
        foreach (var (run, x0, lines) in lanes)
        {
            // Up the lane's lines in turn, middle first, until one goes up and over: that is a way up.
            string name = string.Join(" + ", run), tried = "";
            bool walked = false;
            foreach (float line in lines)
            {
                float top = RunTop(s, line, run.Length);
                p.PlaceOutside(yard.Body.InParentPoint(new N.Vector3(line, 0.55f, 3f)));
                p.Yaw = 0f; // facing -z
                p.Pitch = 0f;
                for (int i = 0; i < 30; i++) yield return 0;
                float high = float.MinValue;
                int launches = 0, ticks = 0;
                bool over = false;
                for (; ticks < 600 && !over; ticks++)
                {
                    p.Legs.Move = new N.Vector2(0f, -1f);
                    yield return 0;
                    N.Vector3 at = yard.Body.InParentToLocal(p.Body.InParentPosition);
                    if (p.Body.OnFloor) high = MathF.Max(high, at.Y);
                    if (N.Vector3.Dot(p.Body.InParentVelocity, p.Body.InParentUp) > 4f) launches++;
                    over = at.Z < -run.Length - 1.5f;
                }
                p.Legs.Move = N.Vector2.Zero;
                GD.Print($"    ({name}: on the line x {line - x0:+0.00;-0.00}, the feet up to {high:F2} m of its top {top:F2} m, {(over ? "over it" : "stopped")} in {ticks} ticks{(launches > 0 ? $", thrown up {launches} ticks" : "")})");
                tried += $"{(tried.Length > 0 ? "; " : "")}x {line - x0:+0.00;-0.00}: feet {high:F2} of {top:F2} m{(over ? "" : ", stopped")}{(launches > 0 ? ", thrown up" : "")}";
                if (high >= top - 0.08f && over && launches == 0)
                {
                    walked = true;
                    break;
                }
            }
            if (!walked) failed.Add($"{name} ({tried})");
        }
        _w.Remove(yard);
        Check(failed.Count == 0, $"the sleeper walks up every way up, {lanes.Count} runs, holding forward, never jumping{(failed.Count > 0 ? "; not: " + string.Join(", ", failed) : "")}");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// A flight that turns (T7.38): two of the flight's shape rising toward -z, a landing block level with its top, then two more
    /// rising toward -x from the landing to a landing (a turn is built with a landing; no corner shape is a way up). An NPC routes from the deck at its foot to the landing and back, and the sleeper walks up it and back
    /// down holding forward, turning on the landing, on a line along the lane's middle or a quarter to either side; never jumping,
    /// never thrown up, never dropping more than a step at once.
    /// </summary>
    IEnumerable<int> TurningFlights()
    {
        Catalogue cat = _w.Catalogue;
        Player p = _w.Player;
        float step = _w.Rules.Walking.StepHeight;
        const int Run = 2, Corner = Run + 1, Top = 2 * Run; // the turn's landing is Run up and Run + 1 on; the top landing Top up
        Orientations.TryParse(Designer.Rot(Dir.PosY, Dir.PosZ), out int towardNegZ); // local +z (the rise) toward -z, +x toward -x
        Orientations.TryParse(Designer.Rot(Dir.PosY, Dir.PosX), out int towardNegX);
        var s = new Structure(cat) { Name = "Turns", Mode = CoreMode.Base, GravityOn = true };
        BlockType steel = cat.Type("iron-plated");
        s.Set(new SInt3(-4, 0, 6), Building.Make(s, cat.CoreType));
        void Column(int x, int top, int z, ShapeDef shape, int rot)
        {
            for (int y = 1; y < top; y++) s.Set(new SInt3(x, y, z), Building.Make(s, steel));
            s.Set(new SInt3(x, top, z), Building.Make(s, steel, shape, rot));
        }
        for (int i = 0; i < Turns.Length; i++)
        {
            int x0 = i * 12;
            ShapeDef flight = cat.Shape(Turns[i]);
            for (int x = x0 - Run - 4; x <= x0 + 2; x++)
                for (int z = -Corner - 2; z <= 4; z++) s.Set(new SInt3(x, 0, z), Building.Make(s, steel));
            for (int k = 1; k <= Run; k++) Column(x0, k, -k, flight, towardNegZ);
            for (int y = 1; y <= Run; y++) s.Set(new SInt3(x0, y, -Corner), Building.Make(s, steel));
            for (int j = 1; j <= Run; j++) Column(x0 - j, Run + j, -Corner, flight, towardNegX);
            for (int x = x0 - Run - 4; x <= x0 - Run - 1; x++)
                for (int z = -Corner - 1; z <= -Corner + 1; z++) s.Set(new SInt3(x, Top, z), Building.Make(s, steel));
        }

        NavGrid nav = NavGrid.Build(s);
        var unrouted = new List<string>();
        for (int i = 0; i < Turns.Length; i++)
        {
            SInt3 foot = new(i * 12, 1, 2), landing = new(i * 12 - Run - 3, Top + 1, -Corner);
            if (nav.FindPath(foot, landing) == null || nav.FindPath(landing, foot) == null)
                unrouted.Add($"{Turns[i]} (foot a node {nav.Nodes.ContainsKey(foot)}, landing {nav.Nodes.ContainsKey(landing)})");
        }
        Check(unrouted.Count == 0, $"an NPC routes up every turning flight to its landing and back down, {Turns.Length} flights, on the nav grid{(unrouted.Count > 0 ? "; not: " + string.Join(", ", unrouted) : "")}");

        s.DirtyChunks.Clear();
        Ship yard = Ship.SpawnBase(_w, s, _w.Ground(-110f, -110f) + N.Vector3.UnitY * 40f, 0f); // where the flight stood
        for (int i = 0; i < 5; i++) yield return 0;
        float landingTop = Top + 0.5f;
        var failed = new List<string>();
        for (int i = 0; i < Turns.Length; i++)
        {
            int x0 = i * 12;
            string name = Turns[i], tried = "";
            bool walked = false;
            foreach (float d in new[] { 0f, 0.25f, -0.25f })
            {
                // The walker's line: up the first flight at x0 + d, turning on the landing where it crosses the line up the second at z = -Corner + d.
                N.Vector2 deck = new(x0 + d, 3f), turn = new(x0 + d, -Corner + d), beyond = new(x0 - Run - 3f, -Corner + d);
                var up = new List<int>();
                foreach (int x in Walk(yard, deck, new[] { turn, beyond }, up)) yield return x;
                (float high, float drop, int launches, bool over) = (up[0] / 1000f, up[1] / 1000f, up[2], up[3] == 1);
                bool upOk = over && high >= landingTop - 0.08f && launches == 0;
                var down = new List<int>();
                if (upOk) foreach (int x in Walk(yard, beyond, new[] { turn, deck }, down)) yield return x;
                bool downOk = upOk && down[3] == 1 && MathF.Abs(down[4] / 1000f - 0.5f) < 0.1f && down[1] / 1000f <= step && down[2] == 0;
                GD.Print($"    ({name}: on the line {d:+0.00;-0.00}: up to {high:F2} m of the landing's {landingTop:F2} m{(over ? "" : ", stopped")}{(launches > 0 ? ", thrown up" : "")}" +
                    (upOk ? $"; back down {(down[3] == 1 ? "to the deck" : "stopped")}, the most dropped at once {down[1] / 1000f:F2} m{(down[2] > 0 ? ", thrown up" : "")})" : ")"));
                tried += $"{(tried.Length > 0 ? "; " : "")}{d:+0.00;-0.00}: up {high:F2} of {landingTop:F2}{(over ? "" : " stopped")}{(upOk ? (downOk ? "" : ", not back down") : "")}";
                if (downOk)
                {
                    walked = true;
                    break;
                }
            }
            if (!walked) failed.Add($"{name} ({tried})");
        }
        _w.Remove(yard);
        Check(failed.Count == 0, $"the sleeper walks up every turning flight and back down, {Turns.Length} flights, holding forward and turning on the landing, never jumping{(failed.Count > 0 ? "; not: " + string.Join(", ", failed) : "")}");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// Through every door, open (PLANNING, 12 Dec: a door's sill must not trip a walker): each size of door stands open in a wall on
    /// a deck. An NPC routes through each doorway both ways on the nav grid. The sleeper walks straight through each both ways,
    /// holding forward, never jumping. Pass: it comes out on the far side, never off its feet in the doorway, its speed and its
    /// feet's height across the doorway within what the same walk does on the plain deck either side (5 cm/s, 3 mm).
    /// </summary>
    IEnumerable<int> DoorsWalked()
    {
        Catalogue cat = _w.Catalogue;
        Player p = _w.Player;
        BlockType steel = cat.Type("iron-plated");
        IReadOnlyList<BlockType> doors = cat.VariantsOf(cat.Type("door-plain-1x2x1"));
        const int Lane = 7, Deck = 7;
        var s = new Structure(cat) { Name = "Doors", Mode = CoreMode.Base, GravityOn = true };
        for (int x = -2; x <= doors.Count * Lane; x++)
            for (int z = -Deck; z <= Deck; z++) s.Set(new SInt3(x, 0, z), Building.Make(s, x == -2 && z == -Deck ? cat.CoreType : steel));
        var placed = new List<string>();
        for (int i = 0; i < doors.Count; i++)
        {
            BlockType t = doors[i];
            int x0 = i * Lane;
            for (int x = x0 - 1; x <= x0 + t.Size.X; x++)
                for (int y = 1; y <= t.Size.Y + 1; y++)
                    if (x < x0 || x >= x0 + t.Size.X || y > t.Size.Y) s.Set(new SInt3(x, y, 0), Building.Make(s, steel));
            Block door = Building.Make(s, t);
            door.Flags |= BlockFlags.Open;
            if (Building.Place(s, new SInt3(x0, 1, 0), door, Claim.None) != PlaceError.None) placed.Add(t.Id);
        }
        Check(placed.Count == 0, $"every door size stands open in its wall ({doors.Count}){(placed.Count > 0 ? "; not: " + string.Join(", ", placed) : "")}");

        // An NPC's route through each doorway, both ways, by its door node.
        NavGrid nav = NavGrid.Build(s);
        var unrouted = new List<string>();
        for (int i = 0; i < doors.Count; i++)
        {
            int x = i * Lane + doors[i].Size.X / 2;
            SInt3 near = new(x, 1, -3), far = new(x, 1, 3);
            List<SInt3> there = nav.FindPath(near, far), back = nav.FindPath(far, near);
            if (there == null || back == null || !there.Any(c => c.Z == 0 && nav.Nodes.GetValueOrDefault(c) == NavKind.Door) || !back.Any(c => c.Z == 0 && nav.Nodes.GetValueOrDefault(c) == NavKind.Door))
                unrouted.Add($"{doors[i].Id} ({(there == null ? "no way there" : "")}{(back == null ? " no way back" : "")})");
        }
        Check(unrouted.Count == 0, $"an NPC routes through every open doorway both ways, by its door node ({doors.Count} sizes){(unrouted.Count > 0 ? "; not: " + string.Join(", ", unrouted) : "")}");

        s.DirtyChunks.Clear();
        Ship yard = Ship.SpawnBase(_w, s, _w.Ground(-110f, -110f) + N.Vector3.UnitY * 40f, 0f); // where the flights stood
        for (int i = 0; i < 5; i++) yield return 0;
        var tripped = new List<string>();
        for (int i = 0; i < doors.Count; i++)
        {
            BlockType t = doors[i];
            float xc = i * Lane + (t.Size.X - 1) * 0.5f;
            foreach (int way in new[] { 1, -1 })
            {
                p.PlaceOutside(yard.Body.InParentPoint(new N.Vector3(xc, 0.55f, -(Deck - 1.5f) * way)));
                p.Yaw = way > 0 ? MathF.PI : 0f; // yaw 0 faces -z
                p.Pitch = 0f;
                for (int k = 0; k < 30; k++) yield return 0;
                // The plain deck either side (once up to speed) against the doorway (the door's cell and a stride either side).
                float plainSlow = float.MaxValue, plainFast = 0f, plainLow = float.MaxValue, plainHigh = float.MinValue;
                float doorSlow = float.MaxValue, doorFast = 0f, doorLow = float.MaxValue, doorHigh = float.MinValue;
                int aloft = 0, launches = 0, ticks = 0;
                bool through = false;
                for (; ticks < 600 && !through; ticks++)
                {
                    p.Legs.Move = new N.Vector2(0f, -1f);
                    yield return 0;
                    N.Vector3 at = yard.Body.InParentToLocal(p.Body.InParentPosition), v = p.Body.InParentVelocity - p.Body.InParentUp * N.Vector3.Dot(p.Body.InParentVelocity, p.Body.InParentUp);
                    if (N.Vector3.Dot(p.Body.InParentVelocity, p.Body.InParentUp) > 4f) launches++;
                    through = at.Z * way > Deck - 2f && p.Body.OnFloor;
                    bool inDoor = MathF.Abs(at.Z) < 1.2f;
                    if (!p.Body.OnFloor) { if (inDoor) aloft++; continue; }
                    if (ticks < 30) continue;
                    float speed = v.Length();
                    if (inDoor) (doorSlow, doorFast, doorLow, doorHigh) = (MathF.Min(doorSlow, speed), MathF.Max(doorFast, speed), MathF.Min(doorLow, at.Y), MathF.Max(doorHigh, at.Y));
                    else (plainSlow, plainFast, plainLow, plainHigh) = (MathF.Min(plainSlow, speed), MathF.Max(plainFast, speed), MathF.Min(plainLow, at.Y), MathF.Max(plainHigh, at.Y));
                }
                p.Legs.Move = N.Vector2.Zero;
                string way2 = way > 0 ? "in" : "out";
                GD.Print($"    ({t.Id} {way2}: {(through ? "through" : "stopped")} in {ticks} ticks; speed {doorSlow:F2}-{doorFast:F2} m/s in the doorway, {plainSlow:F2}-{plainFast:F2} on the deck;"
                    + $" feet {doorLow:F3}-{doorHigh:F3} m in the doorway, {plainLow:F3}-{plainHigh:F3} on the deck; {aloft} ticks off its feet in the doorway{(launches > 0 ? $", thrown up {launches}" : "")})");
                if (!through || aloft > 0 || launches > 0 || doorSlow < plainSlow - 0.05f || doorFast > plainFast + 0.05f || doorHigh > plainHigh + 0.003f || doorLow < plainLow - 0.003f)
                    tripped.Add($"{t.Id} {way2}");
            }
        }
        _w.Remove(yard);
        Check(tripped.Count == 0, $"the sleeper walks through every open door both ways without a stop, a snag or a jump: its speed and feet in the doorway as on the deck ({doors.Count} sizes){(tripped.Count > 0 ? "; not: " + string.Join(", ", tripped) : "")}");
        p.PlaceOutside(_w.Ground(1.5f, 8.5f) + N.Vector3.UnitY * 0.05f);
        for (int i = 0; i < 10; i++) yield return 0;
    }

    /// <summary>
    /// The sleeper set down at <paramref name="from"/> (structure frame, on whatever is under it) and walked holding forward through
    /// each waypoint in turn, facing the next. Reports into <paramref name="result"/>: the highest feet on a floor and the most dropped at
    /// once (both in mm), ticks thrown up, 1 if it reached the last waypoint on its feet, and the feet's last height on a floor (mm).
    /// </summary>
    IEnumerable<int> Walk(Ship yard, N.Vector2 from, N.Vector2[] through, List<int> result)
    {
        Player p = _w.Player;
        p.PlaceOutside(yard.Body.InParentPoint(new N.Vector3(from.X, TopAt(yard.Structure, from.X, from.Y, 20f, 0f) + 0.05f, from.Y)));
        p.Pitch = 0f;
        for (int i = 0; i < 30; i++) yield return 0;
        float high = float.MinValue, drop = 0f, last = yard.Body.InParentToLocal(p.Body.InParentPosition).Y;
        int launches = 0, next = 0;
        for (int ticks = 0; ticks < 900 && next < through.Length; ticks++)
        {
            N.Vector3 at = yard.Body.InParentToLocal(p.Body.InParentPosition);
            N.Vector2 to = through[next] - new N.Vector2(at.X, at.Z);
            if (to.Length() < 0.15f) { next++; continue; }
            p.Yaw = MathF.Atan2(-to.X, -to.Y); // facing the waypoint (yaw 0 faces -z)
            p.Legs.Move = new N.Vector2(0f, -1f);
            yield return 0;
            at = yard.Body.InParentToLocal(p.Body.InParentPosition);
            if (N.Vector3.Dot(p.Body.InParentVelocity, p.Body.InParentUp) > 4f) launches++;
            if (!p.Body.OnFloor) continue;
            high = MathF.Max(high, at.Y);
            drop = MathF.Max(drop, last - at.Y);
            last = at.Y;
        }
        p.Legs.Move = N.Vector2.Zero;
        result.AddRange(new[] { (int)(MathF.Max(high, -1f) * 1000f), (int)(drop * 1000f), launches, next >= through.Length && p.Body.OnFloor ? 1 : 0, (int)(last * 1000f) });
    }

    /// <summary>The highest top of a run's shapes along a line (structure frame), on the deck's top at 0.5.</summary>
    static float RunTop(Structure s, float x, int length)
    {
        float top = 0.5f;
        for (float z = -0.5f; z >= -length - 0.5f; z -= 0.02f) top = MathF.Max(top, TopAt(s, x, z, 1.49f, 0.5f));
        return top;
    }
}
