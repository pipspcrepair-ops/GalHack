using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using GalHack.Physics;
using GalHack.Terrain;
using Planets.Gen;
using PoiGenerator.Gen;
using N = System.Numerics;
using TInt3 = TerrainDigging.Terrain.Int3;
using CellBox = TerrainDigging.Terrain.CellBox;

namespace PlanetSurface.Poi;

/// <summary>
/// A place its siting rule makes where it finds its site (siting buried: the sleepers' bunker): a few small rooms buried in a block of
/// ground it brings with it (owner, 13 Dec: "pre-enclosed in a block of terrain, so it can be placed anywhere"), its stairwell climbing
/// from its front door to the open, the top end fallen open to the sky, and turned to face the nearest place nobody holds 300 to
/// 1,200 m off (a call to adventure). Its structure is blueprint text, the slice's own format (<see cref="Blueprint"/>), which whoever
/// plays the world sets down as the Sleepers' base; its stamp carves its rooms out of the ground and lays its block round them, a low
/// mound of the world's own ground (<see cref="PoiSite.Stamp"/>, <see cref="PoiSiting.RisesOf"/>).
/// In its own frame, metres in 1 m cells: x starboard, y up from the floor block's centre, -z out of the door.
/// </summary>
public sealed record BuriedPlan(N.Vector3 Origin, float Heading, int Steps, N.Vector3? Landmark, PoiSite Facing, float FromLanding)
{
    /// <summary>
    /// One of its rooms: its floor's cells, first and last across (x) and along (z), 3 m high; its walls, floor and roof the cells
    /// round them, shared where rooms stand side by side.
    /// </summary>
    public readonly record struct Room(int X0, int X1, int Z0, int Z1)
    {
        public bool Holds(int x, int z) => x >= X0 && x <= X1 && z >= Z0 && z <= Z1;

        /// <summary>Its floor's cells.</summary>
        public IEnumerable<(int X, int Z)> Cells()
        {
            for (int x = X0; x <= X1; x++)
            for (int z = Z0; z <= Z1; z++)
                yield return (x, z);
        }

        /// <summary>
        /// Its ceiling lights' cells: one to every 4 m each way (one at least), each at the middle of its share, so they stand the same
        /// about the room's centre lines whatever its size; where a middle falls between two cells, a pair side by side.
        /// </summary>
        public IEnumerable<(int X, int Z)> Lights()
        {
            static IEnumerable<int> Along(int lo, int hi)
            {
                int cells = hi - lo + 1, n = Math.Max(1, (cells + 2) / 4);
                for (int i = 0; i < n; i++)
                {
                    // The middle of share i, in 2n-ths of a cell from the first cell's middle.
                    int at = (2 * i + 1) * cells - n, down = at / (2 * n), rest = at % (2 * n);
                    if (rest <= n) yield return lo + down;
                    if (rest >= n) yield return lo + down + 1;
                }
            }
            foreach (int x in Along(X0, X1))
            foreach (int z in Along(Z0, Z1))
                yield return (x, z);
        }

        /// <summary>Its outside, walls and all, in the bunker's own frame, m.</summary>
        public Box Walls => new((X0 - 1) * Cell - Floor, (X1 + 1) * Cell + Floor, (Z0 - 1) * Cell - Floor, (Z1 + 1) * Cell + Floor);
    }

    /// <summary>A flat box in its own frame, m: its sides across (x) and along (z).</summary>
    public readonly record struct Box(float X0, float X1, float Z0, float Z1)
    {
        public bool Holds(N.Vector3 p, float margin) => p.X >= X0 - margin && p.X <= X1 + margin && p.Z >= Z0 - margin && p.Z <= Z1 + margin;
    }

    /// <summary>A doorway, 2 m wide and high: the lowest of its cells, and whether it goes through a side wall (its cells run along z) or a front one (across x).</summary>
    public readonly record struct Doorway(int X, int Z, bool Side)
    {
        public bool Holds(int x, int z) => Side ? x == X && z >= Z && z <= Z + 1 : z == Z && x >= X && x <= X + 1;
    }

    /// <summary>The roof's cell over a floor block's: every room 3 m high.</summary>
    public const int RoomTop = 4;

    /// <summary>
    /// The plan of its rooms, the one list: its walls, floor and roof, its carve, the mound over it, its site's checks and what furnishes
    /// it all read it, so a room is one entry here and its door one in <see cref="Doors"/>. The cryopods' room; to port of it the
    /// generator's, to starboard the bunks'.
    /// </summary>
    public static readonly Room[] Rooms = { new(-3, 3, -2, 2), new(-8, -5, -2, 2), new(5, 8, -2, 2) };

    /// <summary>The doorways from the cryopods' room: to the foot of its stairs, to the generator's room and to the bunks'.</summary>
    public static readonly Doorway Out = new(WellLo, WellZ, false), ToGenerator = new(-4, -2, true), ToBunks = new(4, -2, true);

    /// <summary>Its doorways, each in a wall, its door shut.</summary>
    public static readonly Doorway[] Doors = { Out, ToGenerator, ToBunks };

    /// <summary>All its rooms with their walls, in its own frame, m.</summary>
    public static readonly Box Extent = new(Rooms.Min(r => r.Walls.X0), Rooms.Max(r => r.Walls.X1), Rooms.Min(r => r.Walls.Z0), Rooms.Max(r => r.Walls.Z1));

    /// <summary>
    /// Its four cryopods along the back wall, their cells across the room numbered 1 to 4 from port, and the row's cells back from the
    /// middle (against the back wall, facing the room); and the cells before them, the pods' own (1x3x2 blocks, anchored there), kept clear.
    /// </summary>
    public static readonly int[] Pods = { -2, -1, 1, 2 };
    public const int PodZ = 2, PodFront = PodZ - 1;
    /// <summary>Its Life Support's cell across the room: in the pods' row, in the gap between the middle two.</summary>
    public const int LifeX = 0;
    /// <summary>
    /// Their four lockers (1x2x1 blocks), each its pod's by slot (x, z): two against each side wall, the even slot's nearer the door,
    /// used from the room (port's facing +x, starboard's -x), clear of the pods and the doorways.
    /// </summary>
    public static readonly (int X, int Z)[] Lockers = { (-3, 0), (-3, 1), (3, 0), (3, 1) };
    /// <summary>Its solar panels' pole: the cell over the generator's room it goes up from, off the roof and out of the earth over it.</summary>
    public static readonly (int X, int Z) Pole = (-7, 0);
    /// <summary>
    /// Stairwell interior x -1..0 (2 m clear, two stairs blocks side by side), walls either side; each cell 1 m up and 1 m deep, out from
    /// the wall its doorway stands in (the cell along, z, of the cryopods' room's front wall).
    /// </summary>
    public const int WellLo = -1, WellHi = 0, WellZ = -3;
    public const float Cell = 1f;
    /// <summary>The stairwell's middle across, and its half-width to the outer faces of its walls, m.</summary>
    public const float WellMid = (WellLo + WellHi) * 0.5f * Cell, WellOuter = (WellHi - WellLo + 1) * 0.5f * Cell + Cell;
    /// <summary>The top of a floor block over its centre: half a cell.</summary>
    public const float Floor = Cell * 0.5f;
    /// <summary>
    /// A roofed step's roof, in cells over the step: 3 m over its upper tread, so a walker stepping up the next 0.5 m riser lifts
    /// clear of it (at 3 cells, 2 m over the upper tread stopped every step).
    /// </summary>
    public const int RoofAbove = 4;
    /// <summary>A standing eye over the floor, m (a sleeper's: the slice's Survivor.EyeHeight).</summary>
    public const float Eye = 1.6f;

    /// <summary>
    /// The steps up from the chamber's door to its way out: the chamber is sunk this far into the ground, its roof level with the
    /// ground outside, and the rest of its earth is the mound it brings with it.
    /// </summary>
    public const int StepsUp = RoomTop;

    /// <summary>
    /// How far the top tread stands over the ground's level at the way out, a whole metre (the terrain's cells are whole metres, so
    /// the ground levelled outside it meets it flush; a tread between two cell levels left a lip or a slot in front of it).
    /// </summary>
    public const float TreadAbove = 0.02f;

    /// <summary>Its structure as blueprint text (the slice's format): the chamber, the stairwell roofed where earth stands over it, the sleepers' core, its power and its life support.</summary>
    public string Blueprint { get; init; } = "";

    /// <summary>The directions from the way out a person can walk 60 m (<see cref="PoiSiting.WalkOut"/>), each a unit vector.</summary>
    public IReadOnlyList<N.Vector3> Ways { get; init; } = Array.Empty<N.Vector3>();

    /// <summary>How long its siting took, ms: a measure of the build, never read by it.</summary>
    public double SitingMs { get; init; }

    /// <summary>The z of a step's middle (step 0 is the landing at the door).</summary>
    public static float StepZ(int k) => (WellZ - 1 - k) * Cell;

    /// <summary>A point in its own frame, in the world.</summary>
    public N.Vector3 At(N.Vector3 local) => Origin + MathX.Rotate(MathX.Yaw(Heading), local);

    /// <summary>The ground's level at its way out, a whole metre: the top tread stands <see cref="TreadAbove"/> over it.</summary>
    public float Level => Origin.Y + Floor + Steps * Cell - TreadAbove;

    /// <summary>Where its stairs come out, on the ground a few metres beyond the top step: in its own frame, and in the world.</summary>
    public N.Vector3 WayOut => new(WellMid, Floor + Steps * Cell, StepZ(Steps) - 4f);
    public N.Vector3 Exit => At(WayOut);

    /// <summary>Whether a point (at any height) is over its rooms or stairwell, or within a margin of them.</summary>
    public bool Over(N.Vector3 p, float margin) => PoiSiting.OverSite(Origin, Heading, Steps, p, margin);

    /// <summary>Whether a point (at any height) is on the ground its block brings (its mound and the level ground at its way out, out to where they ease into the land), or within a margin of it.</summary>
    public bool OnMound(N.Vector3 p, float margin) => PoiSiting.RisesOf(this).Any(r => r.Reaches(p.X - r.X, p.Z - r.Z, margin));

    /// <summary>The middle of each of its floor's cells (its rooms', the stairwell's: a step's lower tread), in the world.</summary>
    public IEnumerable<N.Vector3> Floors() => PoiSiting.FloorsOf(Origin, Heading, Steps);
}

public static partial class PoiSiting
{
    // ---- The buried rule: a want whose site needs what is laid (the sleepers' bunker) --------------------------------------
    // Sited last of all (owner, 16 Dec: "the bunker placement comes last"), on the finished ground once everything that shapes it or
    // stands on it is laid, and its own ground laid over that. Spots in rings out from the landing site over the whole world, in a fixed
    // order. Its chamber is sunk a room's height into the ground and brings the rest of its block with it (its rises), cut into a slope's
    // high side and built up on its low one, so three things alone refuse a spot: a polar cap, a way out that isn't on dry land, and
    // anything laid within its block's reach. Free air, gentle ground and an easy walk out are wished for, in that order
    // (BuriedGround.Find). A world with no spot is no start (Game.NextStart passes it over).

    /// <summary>Earth over the roof, m: the mound's top over it, and how far its top runs on past the rooms' back and side walls.</summary>
    public const float Cover = 1.75f;

    /// <summary>
    /// The mound's flat top in the site's own frame, m: across all its rooms with their walls and the cover past them, and from their
    /// front wall (where the stairwell leaves it) back over their back wall and the cover past that.
    /// </summary>
    static readonly BuriedPlan.Box Mound = new(BuriedPlan.Extent.X0 - Cover, BuriedPlan.Extent.X1 + Cover, BuriedPlan.Extent.Z0, BuriedPlan.Extent.Z1 + Cover);

    /// <summary>The ground levelled at the way out: this long beyond the top step, and this far either side of the stairwell's walls, m.</summary>
    const float Yard = 5f, YardSide = 1f;

    /// <summary>The far end of the levelled ground at the way out, in the site's own z.</summary>
    static readonly float YardEnd = BuriedPlan.StepZ(BuriedPlan.StepsUp) - BuriedPlan.Floor - Yard;

    /// <summary>Gentle: the land under it (its mound's top and its way out's ground) stands at most this far off its way out's level, m; wished for.</summary>
    const float Gentle = 2.5f;

    /// <summary>Its way out's ground stands this far over the sea at least, m, built up where the land doesn't.</summary>
    const float StairsOverSea = 1.5f;

    /// <summary>The lowest a standing eye over any way out can be, over the sea: the world's free air is asked from there up.</summary>
    public const float LowestEye = StairsOverSea + BuriedPlan.TreadAbove + BuriedPlan.Eye;

    /// <summary>
    /// The spots it looks at: rings out from the landing site over the whole world, each ring's spots and the next ring this far apart
    /// near it, and a twentieth of the ring's radius farther out (so a ring has some 126 spots however far out it is).
    /// </summary>
    const float RingStep = 14f, RingSpread = 0.05f;

    /// <summary>How far a walk out from a way out must reach in a direction to count, m, and the steepest rise or fall over 2 m on it (31 degrees).</summary>
    public const float WalkOut = 60f;
    const float Climb = 1.2f;

    /// <summary>How far round its cells nothing set down as the ground streams in (a crown, a boulder, the dressing) reaches, m: its stamp's clear margin.</summary>
    const int ClearBy = 12;

    /// <summary>
    /// The block a site brings with it, laid over the land in order (<see cref="TerrainStamp.Rise"/>): its way out's ground, cut and
    /// filled to the way out's level and eased back to the land as far as its block reaches; the mound over its rooms, raised to
    /// <see cref="Cover"/> over the roof (<see cref="Mound"/>), so cut ground is made up again over them; then the way out's ground
    /// again, clear of the mound, easing back no further than the stairwell's length, so it never cuts into the earth over the rooms.
    /// The block reaches the same on every site: where the land stands further off it, its banks are as much steeper.
    /// </summary>
    public static TerrainStamp.Rise[] RisesOf(BuriedPlan site)
    {
        N.Vector3 along = MathX.Rotate(MathX.Yaw(site.Heading), N.Vector3.UnitX);
        N.Vector3 room = site.At(new N.Vector3((Mound.X0 + Mound.X1) * 0.5f, 0f, (Mound.Z0 + Mound.Z1) * 0.5f));
        float top = site.Origin.Y + BuriedPlan.RoomTop * BuriedPlan.Cell + BuriedPlan.Floor + Cover, most = TerrainStamp.Rise.Run * (top - site.Level + Gentle);
        float front = BuriedPlan.StepZ(site.Steps) - BuriedPlan.Floor;
        N.Vector3 apron = site.At(new N.Vector3(BuriedPlan.WellMid, 0f, (front + YardEnd) * 0.5f));
        var yard = new TerrainStamp.Rise(apron.X, apron.Z, along.X, along.Z, BuriedPlan.WellOuter + YardSide, (front - YardEnd) * 0.5f, site.Level, true, most);
        return new[]
        {
            yard,
            new TerrainStamp.Rise(room.X, room.Z, along.X, along.Z, (Mound.X1 - Mound.X0) * 0.5f, (Mound.Z1 - Mound.Z0) * 0.5f, top, false, most),
            yard with { Most = MathF.Min(most, Mound.Z0 - front) },
        };
    }

    /// <summary>How far from its own middle a site's block reaches at most, m (the same for every site).</summary>
    static readonly float Reach = RisesOf(new BuriedPlan(N.Vector3.Zero, 0f, BuriedPlan.StepsUp, null, null, 0f))
        .Max(r => MathF.Sqrt((float)(r.X * r.X + r.Z * r.Z)) + MathF.Sqrt(r.HalfX * r.HalfX + r.HalfZ * r.HalfZ) + r.Most);

    /// <summary>
    /// A wanted place of a family whose rule is siting buried, on a world's finished ground among all laid on it
    /// (<see cref="BuriedGround.Find"/>): its site's carve and block as its stamp, its structure as blueprint text. Its one site, or
    /// null (with why) where none stands.
    /// </summary>
    /// <param name="stands">whether anything laid on the world stands within a distance of a point (x, z, metres)</param>
    static List<PoiSite> SeatBuried(FamilyDef family, WorldMap map, PlanetTerrainSource laid, LandingSite landing, float freeAir, IReadOnlyList<PoiSite> sites, Func<double, double, float, bool> stands, out string why)
    {
        var clock = Stopwatch.StartNew();
        var world = new BuriedGround(map, laid, sites, stands, freeAir);
        var near = new N.Vector3((float)landing.X, 0f, (float)landing.Y);
        BuriedPlan plan = world.Find(near, out string tally);
        if (plan == null)
        {
            why = $"no ground for it anywhere on the world, out from {near.X:F0}, {near.Z:F0} ({tally})";
            return null;
        }
        why = null;
        var ways = new List<N.Vector3>();
        world.WalkableWays(plan, ways);
        plan = plan with { Blueprint = Blueprint(plan.Steps, k => world.Roofed(plan, k)), Ways = ways };
        var (stamp, footprint) = world.Carve(plan, family.Name);
        plan = plan with { SitingMs = clock.Elapsed.TotalMilliseconds };
        var lo = new TInt3((int)MathF.Floor(plan.Origin.X), (int)MathF.Floor(plan.Origin.Y), (int)MathF.Floor(plan.Origin.Z));
        N.Vector3 exit = plan.Exit;
        var site = new PoiSite
        {
            Name = family.Name, Family = family, State = PoiState.Active, Siting = "buried", Buried = plan, Stamp = stamp,
            Origin = new TInt3((int)Mathx.WrapX(lo.X, map.WidthMeters), lo.Y, (int)Mathx.Wrap(lo.Z, map.HeightMeters)),
            Footprint = footprint,
            Entrance = new TInt3((int)Mathx.WrapX(MathF.Floor(exit.X), map.WidthMeters), (int)MathF.Floor(exit.Y), (int)Mathx.Wrap(MathF.Floor(exit.Z), map.HeightMeters)),
        };
        return new List<PoiSite> { site };
    }

    /// <summary>Whether a point (at any height) is over a site's rooms or stairwell, or within a margin of them.</summary>
    internal static bool OverSite(N.Vector3 origin, float heading, int steps, N.Vector3 p, float margin)
    {
        N.Vector3 l = MathX.Unrotate(MathX.Yaw(heading), p - origin);
        foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
            if (r.Walls.Holds(l, margin)) return true;
        return MathF.Abs(l.X - BuriedPlan.WellMid) <= BuriedPlan.WellOuter + margin && l.Z <= BuriedPlan.WellZ * BuriedPlan.Cell
               && l.Z >= BuriedPlan.StepZ(steps) - 0.5f - margin;
    }

    internal static IEnumerable<N.Vector3> FloorsOf(N.Vector3 origin, float heading, int steps)
    {
        N.Quaternion turn = MathX.Yaw(heading);
        N.Vector3 At(float x, float y, float z) => origin + MathX.Rotate(turn, new N.Vector3(x, y, z));
        foreach (var (x, z) in BuriedPlan.Rooms.SelectMany(r => r.Cells()))
            yield return At(x * BuriedPlan.Cell, BuriedPlan.Floor, z * BuriedPlan.Cell);
        for (int k = 0; k <= steps; k++)
        for (int x = BuriedPlan.WellLo; x <= BuriedPlan.WellHi; x++)
            yield return At(x * BuriedPlan.Cell, MathF.Max(BuriedPlan.Floor, k * BuriedPlan.Cell), BuriedPlan.StepZ(k));
    }

    /// <summary>Whether the ground (a height at a point) leaves a clear line from an eye to a point (the last stretch, round the place itself, aside).</summary>
    public static bool LineOfSight(Func<float, float, float> ground, N.Vector3 eye, N.Vector3 target)
    {
        N.Vector3 d = target - eye;
        float len = d.Length();
        for (float t = 3f; t < len - 20f; t += 5f)
        {
            N.Vector3 q = eye + d * (t / len);
            if (ground(q.X, q.Z) > q.Y - 0.5f) return false;
        }
        return true;
    }

    /// <summary>The bunker as blueprint text (the slice's blueprint format), for a number of steps, each step roofed or open to the sky.</summary>
    public static string Blueprint(int steps, Func<int, bool> roofed)
    {
        const int RoomTop = BuriedPlan.RoomTop, WellLo = BuriedPlan.WellLo, WellHi = BuriedPlan.WellHi;
        var b = new StringBuilder();
        b.AppendLine("schema galhack.blueprint");
        b.AppendLine("version 1");
        b.AppendLine("name \"Bunker\"");
        b.AppendLine("grid 1m");
        b.AppendLine("mode capital");
        b.AppendLine("gravity off");
        b.AppendLine("paint wall base=5c677d grime=3");
        b.AppendLine("paint floor base=33415c grime=3");
        b.AppendLine("paint band base=0a9396 accent=1b263b pattern=stripes grime=3");
        b.AppendLine("paint hazard base=f4a100 accent=2b2d42 pattern=hazard grime=3");

        // Its rooms' floor, walls and roof (BuriedPlan.Rooms), the cells round each room's air, in runs across: the back walls banded, the
        // wall over the way out hazard-striped; its doors in their doorways, shut: every room is sealed. The sleepers' power core is in
        // the floor at its centre.
        b.AppendLine("block 0 0 0 core claim=sleepers"); // the sleepers' own: build onto it, or take it apart whole
        foreach (var d in BuriedPlan.Doors) b.AppendLine($"block {d.X} 1 {d.Z} door-plain-2x2x1{(d.Side ? " rot=+y+x" : "")}");
        var rooms = BuriedPlan.Rooms;
        string Wall(int x, int y, int z) =>
            (x, y, z) == (0, 0, 0) || !rooms.Any(r => (r with { X0 = r.X0 - 1, X1 = r.X1 + 1, Z0 = r.Z0 - 1, Z1 = r.Z1 + 1 }).Holds(x, z)) ? null
            : y == 0 ? "floor" : y == RoomTop ? "wall"
            : rooms.Any(r => r.Holds(x, z)) ? null
            : y <= 2 && BuriedPlan.Doors.Any(d => d.Holds(x, z)) ? null
            : BuriedPlan.Out.Holds(x, z) ? "hazard" : rooms.Any(r => z == r.Z1 + 1) ? "band" : "wall";
        for (int y = 0; y <= RoomTop; y++)
        for (int z = rooms.Min(r => r.Z0) - 1; z <= rooms.Max(r => r.Z1) + 1; z++)
        for (int x = rooms.Min(r => r.X0) - 1, end = rooms.Max(r => r.X1) + 1; x <= end; x++)
        {
            if (Wall(x, y, z) is not { } paint) continue;
            int from = x;
            while (x < end && Wall(x + 1, y, z) == paint) x++;
            b.AppendLine($"block {from}..{x} {y} {z} steel paint={paint}");
        }
        // Steel fills the back corners of the cryopods' room, behind the lockers where nobody could reach.
        foreach (int x in new[] { -3, 3 }) b.AppendLine($"block {x} 1..{RoomTop - 1} 2 steel paint=band");
        // What it runs on, in the generator's room: the generator in the back corner with the container of its fuel on top, both facing the
        // front; its capacitor against the front wall, facing it.
        b.AppendLine("block -8 1 1 generator-t1");
        b.AppendLine("block -8 2 1 container-t1");
        b.AppendLine("block -7 1 -2 capacitor-t1 rot=+y+z");
        // The bunks' room: two stacks of two in its outer corners, one along the front wall and one along the outer, their heads and far sides
        // to the walls (T7.40), a cabinet between them; a table with its two seats and a shelf along the inner wall; a rug before the cabinet.
        for (int y = 1; y <= 2; y++)
        {
            b.AppendLine($"block 7 {y} -2 bed rot=+y-x");
            b.AppendLine($"block 8 {y} 1 bed");
        }
        b.AppendLine("block 8 1 0 cabinet rot=+y-x");
        b.AppendLine("block 5 1 0 shelf rot=+y+x");
        b.AppendLine("block 5 1 1 table-2x1x1 rot=+y+x");
        b.AppendLine("block 6 1 1..2 seat rot=+y-x");
        b.AppendLine("block 6..7 1 -1..0 rug");
        // Its two solar panels, side by side over the generator's room, high enough to walk under: a steel footing off the roof up through
        // the earth (the ground closes against it: nothing is dug out for it), two pipes, a tee under the one and its arm's elbow under the other.
        var (px, pz) = BuriedPlan.Pole;
        b.AppendLine($"block {px} {RoomTop + 1}..{RoomTop + 2} {pz} steel paint=wall");
        b.AppendLine($"block {px} {RoomTop + 3}..{RoomTop + 4} {pz} steel pipe paint=wall");
        b.AppendLine($"block {px} {RoomTop + 5} {pz} steel pipe-tee rot=+y-x paint=wall");
        b.AppendLine($"block {px + 1} {RoomTop + 5} {pz} steel pipe-elbow rot=-y+x paint=wall");
        foreach (int x in new[] { px - 1, px + 1 }) b.AppendLine($"block {x} {RoomTop + 6} {pz - 1} solar-t1");
        // Its Life Support, between the middle two pods, facing the room.
        b.AppendLine($"block {BuriedPlan.LifeX} 1 {BuriedPlan.PodZ} life-support-t1");
        // Its four cryopods along the back wall, facing the room, numbered 1 to 4 from port (BuriedPlan.Pods).
        foreach (int x in BuriedPlan.Pods) b.AppendLine($"block {x} 1 {BuriedPlan.PodFront} cryopod");
        // Their lockers, one a pod by slot, against the side walls (BuriedPlan.Lockers).
        foreach (var (x, z) in BuriedPlan.Lockers) b.AppendLine($"block {x} 1 {z} locker rot=+y{(x < 0 ? "+x" : "-x")}");

        // Its lights, on the ceilings, warm, about the middle of each room (BuriedPlan.Room.Lights).
        foreach (var (x, z) in rooms.SelectMany(r => r.Lights()))
            b.AppendLine($"block {x} {RoomTop - 1} {z} light rot=+z-y light=ffe3b0:steady");

        // The stairwell: a landing at the door, then a block in the stairs shape up each metre (two 0.5 m
        // steps, the riser the stairs always had), the ground outside meeting the top one's upper tread.
        // Under the open sky its roof has fallen in; below ground it is roofed over, a pair of orange lights across the end of the roof.
        for (int k = 0; k <= steps; k++)
        {
            int z = BuriedPlan.WellZ - 1 - k;
            string paint = k % 2 == 0 ? "floor" : "wall";
            b.AppendLine(k == 0 ? $"block {WellLo - 1}..{WellHi + 1} 0 {z} steel paint={paint}" : $"block {WellLo - 1}..{WellHi + 1} 0..{k - 1} {z} steel paint={paint}");
            if (k >= 1) b.AppendLine($"block {WellLo}..{WellHi} {k} {z} steel stairs rot=+y+z paint={paint}");
            bool roof = roofed(k);
            int wallTop = roof ? k + BuriedPlan.RoofAbove - 1 : k + 1;
            b.AppendLine($"block {WellLo - 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            b.AppendLine($"block {WellHi + 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            if (roof) b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {k + BuriedPlan.RoofAbove} {z} steel paint=wall");
            if (roof && !roofed(k + 1)) b.AppendLine($"block {WellLo}..{WellHi} {wallTop} {z} light rot=+z-y light=ffb066:steady");
        }
        // A ramp off the top step's front edge, sunk into the ground outside: the way out meets the
        // ground on a slope you walk down, never a lip where the ground rounds off into the cut.
        b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {steps} {BuriedPlan.WellZ - 2 - steps} steel slope paint=floor");
        return b.ToString();
    }

    /// <summary>The finished ground a buried site is sited on: heights, the sea, rivers and the air's free height, the places it may face, and whether anything laid stands by a spot.</summary>
    sealed class BuriedGround
    {
        readonly WorldMap _map;
        readonly PlanetTerrainSource _laid;
        readonly Func<double, double, float, bool> _stands;
        readonly List<(PoiSite Site, float X, float Y, float Z)> _faced = new();
        readonly double _w, _h;
        readonly float _sea, _free;

        /// <param name="free">the highest a standing eye breathes freely on the world, m, or minus infinity where it nowhere does (<see cref="PlanetSurface.World.WorldRules.FreeAir"/>)</param>
        public BuriedGround(WorldMap map, PlanetTerrainSource laid, IReadOnlyList<PoiSite> sites, Func<double, double, float, bool> stands, float free)
        {
            (_map, _laid, _stands, _free) = (map, laid, stands, free);
            (_w, _h) = (map.WidthMeters, map.HeightMeters);
            _sea = laid.WaterLevel;
            // What a way out may face, a call to adventure: a place of the plan's nobody holds (no building of a city's), each with the
            // point to look at (most of the way up it).
            foreach (PoiSite site in sites)
            {
                if (site.State == PoiState.Active || site.Siting == "city") continue;
                var (lo, hi) = (site.Footprint.Min, site.Footprint.Max);
                _faced.Add((site, (lo.X + hi.X) * 0.5f, site.Origin.Y + MathF.Max(4f, hi.Y - site.Origin.Y) * 0.6f, (lo.Z + hi.Z) * 0.5f));
            }
        }

        /// <summary>The laid ground's height at a point (any copy: it wraps).</summary>
        public float Height(float x, float z) => _laid.SurfaceHeight(Mathx.WrapX(x, _w), Mathx.Wrap(z, _h));

        /// <summary>The ground at a point once a site's block is laid over it (<see cref="RisesOf"/>).</summary>
        float Ground(TerrainStamp.Rise[] block, float x, float z) => TerrainStamp.Raised(block, Height(x, z), x, z, _w, _h);

        /// <summary>
        /// The spot a site takes, out from a point in rings over the whole world (the nearest first, each ring in a fixed order). Refused:
        /// in a polar cap, its way out not on dry land, or anything laid within its block's reach. Of the rest the first that has all it
        /// wishes for, else the best seen: the nearest to breathing freely at its way out, then the gentlest ground, then one a person
        /// walks out from (<see cref="WalkOut"/>), the earlier of two as good. Its stairs face the nearest place nobody holds 300 to
        /// 1,200 m off, else straight out from the point. Null where every spot is refused, with how many each rule refused (<paramref name="tally"/>).
        /// </summary>
        public BuriedPlan Find(N.Vector3 near, out string tally)
        {
            int caps = 0, wet = 0, taken = 0;
            BuriedPlan best = null;
            (float Choked, float Steep, int Shut) least = default;
            float farthest = (float)Math.Sqrt(_w * _w + _h * _h) * 0.5f;
            for (float r = 0f; r <= farthest; r += MathF.Max(RingStep, r * RingSpread))
            {
                int around = r == 0f ? 1 : (int)MathF.Ceiling(MathF.Tau * r / MathF.Max(RingStep, r * RingSpread));
                for (int i = 0; i < around; i++)
                {
                    float a = i * MathF.Tau / around + r * 0.0264f;
                    var spot = new N.Vector3(near.X + MathF.Cos(a) * r, 0f, near.Z + MathF.Sin(a) * r);
                    if (_map.Spec.Polar(Mathx.Wrap(spot.Z, _h))) { caps++; continue; }
                    if (At(spot, near, r) is not { } site) { wet++; continue; }
                    // (The dearer questions are asked only of a spot that could still be the best.)
                    var wish = Wish(site, best == null ? null : least);
                    if (best != null && wish.CompareTo(least) >= 0) continue;
                    if (_stands(Mathx.WrapX(spot.X, _w), Mathx.Wrap(spot.Z, _h), Reach)) { taken++; continue; }
                    wish.Shut = Directions.Any(dir => Walkable(site, dir)) ? 0 : 1;
                    if (best != null && wish.CompareTo(least) >= 0) continue;
                    BuriedPlan dry = AboveWater(site);
                    if (dry != site)
                    {
                        // (Built up out of the water: how it stands now.)
                        (site, wish) = (dry, Wish(dry, best == null ? null : least));
                        wish.Shut = Directions.Any(dir => Walkable(site, dir)) ? 0 : 1;
                        if (best != null && wish.CompareTo(least) >= 0) continue;
                    }
                    (best, least) = (site, wish);
                    if (wish is (0f, 0f, 0)) { tally = null; return Seen(site); }
                }
            }
            tally = $"{caps} spots in a polar cap, {wet} with a way out not on dry land, {taken} by something laid";
            return best == null ? null : Seen(best);
        }

        /// <summary>
        /// What a site falls short of what it wishes for, the way out's walk left unasked: how far a standing eye at its way out is over
        /// the free-air ceiling, m (0 where the world's air is free nowhere: any will do), and how far past <see cref="Gentle"/> the land
        /// under its mound's top and its way out's ground (the corners and middle first, then every 2 m) stands off its way out's level;
        /// read no further than it takes to be no better than <paramref name="least"/>.
        /// </summary>
        (float Choked, float Steep, int Shut) Wish(BuriedPlan site, (float Choked, float Steep, int Shut)? least)
        {
            static IEnumerable<(float X, float Z)> Points()
            {
                yield return (0f, 0f);
                foreach (float x in new[] { Mound.X0, Mound.X1 })
                foreach (float z in new[] { Mound.Z1, YardEnd })
                    yield return (x, z);
                for (float x = Mound.X0; x <= Mound.X1 + 0.01f; x += 2f)
                for (float z = YardEnd; z <= Mound.Z1 + 0.01f; z += 2f)
                    yield return (x, z);
            }
            float choked = float.IsNegativeInfinity(_free) ? 0f : MathF.Max(0f, site.Exit.Y + BuriedPlan.Eye - _free), steep = 0f;
            if (least is { } l && choked > l.Choked) return (choked, 0f, 0);
            foreach (var (x, z) in Points())
            {
                N.Vector3 p = site.At(new N.Vector3(x, 0f, z));
                steep = MathF.Max(steep, MathF.Abs(Height(p.X, p.Z) - site.Level) - Gentle);
                if (steep > 0f && least is { } best && choked == best.Choked && steep > best.Steep) break;
            }
            return (choked, steep, 0);
        }

        /// <summary>
        /// The site a spot takes: its room's middle there, its stairs facing the nearest place nobody holds 300 to 1,200 m off (else
        /// straight out from the point the rings go round), the way out's ground level at the whole metre nearest the land there. Null
        /// where its way out isn't on dry land (in a river, or under the sea).
        /// </summary>
        BuriedPlan At(N.Vector3 spot, N.Vector3 near, float fromNear)
        {
            var (poi, target) = Facing(spot, 260f, 1260f);
            N.Vector3 to = poi != null ? target - spot : spot - near;
            float heading = to.X == 0f && to.Z == 0f ? 0f : MathF.Atan2(-to.X, -to.Z);
            N.Vector3 exit = spot + MathX.Rotate(MathX.Yaw(heading), new N.Vector3(BuriedPlan.WellMid, 0f, BuriedPlan.StepZ(BuriedPlan.StepsUp) - 4f));
            GroundSample land = _laid.Ground(Mathx.WrapX(exit.X, _w), Mathx.Wrap(exit.Z, _h), 1);
            if (_laid.Wet(land, 0f)) return null;
            float level = MathF.Max(MathF.Round(land.Height), MathF.Ceiling(_sea + StairsOverSea));
            var origin = new N.Vector3(spot.X, level + BuriedPlan.TreadAbove - BuriedPlan.Floor - BuriedPlan.StepsUp * BuriedPlan.Cell, spot.Z);
            return new BuriedPlan(origin, heading, BuriedPlan.StepsUp, poi != null ? target : null, poi, fromNear);
        }

        /// <summary>A site found: the place it faces kept as its landmark only where it is in clear view from the way out, 300 to 1,200 m off.</summary>
        BuriedPlan Seen(BuriedPlan site)
        {
            N.Vector3 exit = site.Exit;
            bool seen = site.Landmark is N.Vector3 place && new N.Vector2(place.X - exit.X, place.Z - exit.Z).Length() is >= 300f and <= 1200f
                        && LineOfSight(Height, exit + N.Vector3.UnitY * BuriedPlan.Eye, place);
            return seen ? site : site with { Landmark = null, Facing = null };
        }

        /// <summary>
        /// A site with its floor over all the water its block meets: the sea wherever its sheet lies, under the shore too
        /// (<see cref="WorldMap.IsSea"/>), and a river's surface in its channel, wherever the block changes the ground or within a river
        /// sheet's reach of its floors (<see cref="PlanetTerrainSource.FloodReach"/>). Where the land is too low for that the block
        /// stands as many whole metres higher, and its rises build the ground up to it.
        /// </summary>
        BuriedPlan AboveWater(BuriedPlan site)
        {
            while (true)
            {
                TerrainStamp.Rise[] block = RisesOf(site);
                float most = site.Origin.Y + BuriedPlan.Floor - PlanetTerrainSource.ShoreRise, top = most;
                for (float dz = -Reach; dz <= Reach; dz += 2f)
                for (float dx = -Reach; dx <= Reach; dx += 2f)
                {
                    var p = new N.Vector3(site.Origin.X + dx, 0f, site.Origin.Z + dz);
                    double x = Mathx.WrapX(p.X, _w), z = Mathx.Wrap(p.Z, _h);
                    GroundSample g = _laid.Ground(x, z, 1);
                    float water = MathF.Max(_map.IsSea(x, z) ? _sea : float.NegativeInfinity, g.InWater ? g.Level - SurfaceSampler.RiverDrop : float.NegativeInfinity);
                    if (water > top && (site.Over(p, PlanetTerrainSource.FloodReach) || TerrainStamp.Raised(block, g.Height, p.X, p.Z, _w, _h) != g.Height)) top = water;
                }
                if (top == most) return site;
                site = site with { Origin = site.Origin + N.Vector3.UnitY * MathF.Ceiling(top - most) };
            }
        }

        /// <summary>The nearest place a way out may face within a distance band of a point, with the point to look at; none: null.</summary>
        (PoiSite Poi, N.Vector3 Target) Facing(N.Vector3 p, float from, float to)
        {
            (PoiSite, N.Vector3) nearest = default;
            float least = float.MaxValue;
            foreach (var (site, x, y, z) in _faced)
            {
                float dx = (float)Mathx.WrapDelta(x - p.X, _w), dz = (float)Mathx.WrapDelta(z - p.Z, _h), d = MathF.Sqrt(dx * dx + dz * dz);
                if (d < from || d > to || d >= least) continue;
                (nearest, least) = ((site, new N.Vector3(p.X + dx, y, p.Z + dz)), d);
            }
            return nearest;
        }

        /// <summary>
        /// The directions of eight from a site's way out a person can walk 60 m in, added to <paramref name="ways"/>: over ground that is
        /// really there (no cave), no slope or step steeper than <see cref="Climb"/> over 2 m along the way or to either side of it, no
        /// sea or lava, no water deeper than wading, and not back over the site; on the ground as its block leaves it.
        /// </summary>
        public void WalkableWays(BuriedPlan site, List<N.Vector3> ways) => ways.AddRange(Directions.Where(dir => Walkable(site, dir)));

        /// <summary>The eight directions a walk out is tried in, in order.</summary>
        static readonly N.Vector3[] Directions = Enumerable.Range(0, 8).Select(i => new N.Vector3(MathF.Cos(i * MathF.Tau / 8f), 0f, MathF.Sin(i * MathF.Tau / 8f))).ToArray();

        bool Walkable(BuriedPlan site, N.Vector3 dir)
        {
            N.Vector3 exit = site.Exit;
            TerrainStamp.Rise[] block = RisesOf(site);
            float last = exit.Y;
            var side = new N.Vector3(-dir.Z, 0f, dir.X) * 2f;
            for (float d = 2f; d <= WalkOut; d += 2f)
            {
                N.Vector3 p = exit + dir * d;
                float land = Height(p.X, p.Z), h = Ground(block, p.X, p.Z);
                if (h < _sea + 1.5f || MathF.Abs(h - last) > Climb) return false;
                if (MathF.Abs(Ground(block, p.X + side.X, p.Z + side.Z) - h) > Climb || MathF.Abs(Ground(block, p.X - side.X, p.Z - side.Z) - h) > Climb) return false;
                if (_laid.WaterSurfaceAt(Mathx.WrapX(p.X, _w), Mathx.Wrap(p.Z, _h), out float surface) && surface - h > 0.5f) return false;
                // The ground isn't really there (a cave under it; none undercuts the block's own ground).
                if (h == land && _laid.CellDensity((int)Mathx.WrapX(MathF.Floor(p.X), _w), (int)MathF.Floor(h - 0.6f), (int)Mathx.Wrap(MathF.Floor(p.Z), _h)) <= 0f) return false;
                if (site.Over(p, 2f)) return false;
                last = h;
            }
            return true;
        }

        float GroundOver(BuriedPlan site, int k)
        {
            N.Vector3 g = site.At(new N.Vector3(0f, 0f, BuriedPlan.StepZ(k)));
            return Ground(RisesOf(site), g.X, g.Z);
        }

        /// <summary>A step is roofed while there is earth over its roof; nearer the top its roof has fallen in.</summary>
        public bool Roofed(BuriedPlan site, int k) => site.Origin.Y + (k + BuriedPlan.RoofAbove) * BuriedPlan.Cell + BuriedPlan.Floor + 0.6f < GroundOver(site, k) - 0.5f;

        /// <summary>
        /// The terrain cells the site takes: the structure's whole volume (walls too) and a hair round it, so no ground pokes into a
        /// room; over the open steps and the way out, everything up to the sky.
        /// </summary>
        HashSet<TInt3> CellsFor(BuriedPlan site)
        {
            N.Quaternion turn = MathX.Yaw(site.Heading);
            var cells = new HashSet<TInt3>();
            void Box(N.Vector3 lo, N.Vector3 hi)
            {
                float r = (hi - lo).Length() * 0.5f + 1f;
                N.Vector3 mid = site.Origin + MathX.Rotate(turn, (lo + hi) * 0.5f);
                for (int z = (int)MathF.Floor(mid.Z - r); z <= mid.Z + r; z++)
                for (int y = (int)MathF.Floor(mid.Y - r); y <= mid.Y + r; y++)
                for (int x = (int)MathF.Floor(mid.X - r); x <= mid.X + r; x++)
                {
                    N.Vector3 local = MathX.Unrotate(turn, new N.Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - site.Origin);
                    if (local.X < lo.X || local.Y < lo.Y || local.Z < lo.Z || local.X > hi.X || local.Y > hi.Y || local.Z > hi.Z) continue;
                    cells.Add(new TInt3(x, y, z));
                }
            }
            // A hair round the structure only: the walls (half a metre thick) take any ground that rounds into them, and no slot is
            // left beside them to fall into.
            const float m = 0.05f;
            const float Cell = BuriedPlan.Cell, Floor = BuriedPlan.Floor;
            float floorY = site.Origin.Y, lo = BuriedPlan.WellMid - BuriedPlan.WellOuter, hi = BuriedPlan.WellMid + BuriedPlan.WellOuter;
            foreach (BuriedPlan.Room r in BuriedPlan.Rooms)
                Box(new N.Vector3(r.Walls.X0 - m, -Floor - m, r.Walls.Z0 - m), new N.Vector3(r.Walls.X1 + m, BuriedPlan.RoomTop * Cell + Floor + m, r.Walls.Z1 + m));
            for (int k = 0; k <= site.Steps; k++)
            {
                float zc = BuriedPlan.StepZ(k), half = Floor;
                bool roofed = Roofed(site, k);
                float top = roofed ? (k + BuriedPlan.RoofAbove) * Cell + Floor : (k + 1) * Cell + Floor;
                // The top step: dug only from its stair up. Under it the ground can stay (the steps below are solid to the
                // floor), and cells dug there that reach past its riser left a slot in front of it; over its lower tread the ground's
                // cell (centred 2 cm under the tread) goes. Its front meets the ground outside: no margin there.
                bool last = k == site.Steps;
                float bottom = last ? k * Cell - Floor : -Floor - m;
                Box(new N.Vector3(lo - m, bottom, zc - half - (last ? 0f : m)), new N.Vector3(hi + m, top + m, zc + half + m));
                // Under the open sky, the way up: clear above the step, the walls' width, to the sky.
                if (!roofed) Box(new N.Vector3(lo, k * Cell + Floor, zc - half), new N.Vector3(hi, GroundOver(site, k) - floorY + 3f, zc + half));
            }
            // The way out: clear above the top step's height for a few metres beyond it.
            float tread = site.Steps * Cell + Floor;
            Box(new N.Vector3(lo, tread, BuriedPlan.StepZ(site.Steps) - 5f), new N.Vector3(hi, GroundOver(site, site.Steps) - floorY + 3f, BuriedPlan.StepZ(site.Steps)));
            return cells;
        }

        /// <summary>
        /// The site's stamp: its cells carved out of the ground (<see cref="CellsFor"/>), its block laid round them (<see cref="RisesOf"/>),
        /// and its clear circle (<see cref="ClearBy"/> round its cells) that nothing set down as the ground streams in reaches into.
        /// </summary>
        public (TerrainStamp Stamp, CellBox Footprint) Carve(BuriedPlan site, string name)
        {
            HashSet<TInt3> cells = CellsFor(site);
            int x0 = cells.Min(c => c.X), y0 = cells.Min(c => c.Y), z0 = cells.Min(c => c.Z);
            int sx = cells.Max(c => c.X) - x0 + 1, sy = cells.Max(c => c.Y) - y0 + 1, sz = cells.Max(c => c.Z) - z0 + 1;
            var carve = new bool[sx * sy * sz];
            foreach (TInt3 c in cells) carve[((c.Y - y0) * sz + c.Z - z0) * sx + c.X - x0] = true;
            int cx = (int)Mathx.WrapX(x0, _w), cz = (int)Mathx.Wrap(z0, _h);
            // Its panels' footing comes up through the mound: no tuft roots near enough to lean into it.
            N.Vector3 pole = site.At(new N.Vector3(BuriedPlan.Pole.X, 0f, BuriedPlan.Pole.Z) * BuriedPlan.Cell);
            return (TerrainStamp.Buried(name, cx, cz, sx, sz, y0, sy, carve, _w, _h, ClearBy, RisesOf(site), (pole.X, pole.Z, 0.5f * MathF.Sqrt(2f) * BuriedPlan.Cell + PlanetSurface.Terrain.CoverBuilder.Reach)), new CellBox(new TInt3(cx, y0, cz), new TInt3(cx + sx, y0 + sy, cz + sz)));
        }
    }
}
