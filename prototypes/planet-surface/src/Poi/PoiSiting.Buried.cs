using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GalHack.Physics;
using GalHack.Terrain;
using Planets.Gen;
using PoiGenerator.Gen;
using N = System.Numerics;
using TInt3 = TerrainDigging.Terrain.Int3;
using CellBox = TerrainDigging.Terrain.CellBox;
using Verdict = TerrainDigging.Terrain.Verdict;

namespace PlanetSurface.Poi;

/// <summary>
/// A place its siting rule makes where it finds its site (siting buried: the sleepers' bunker): a small chamber buried in the ground,
/// its stairwell climbing from the chamber's door to the surface, the top end fallen open to the sky, and turned to face a place in
/// view 300 to 1,200 m off (a call to adventure). Its structure is blueprint text, the slice's own format (<see cref="Blueprint"/>),
/// which whoever plays the world sets down as the Sleepers' base; its stamp carves its rooms out of the ground (<see cref="PoiSite.Stamp"/>).
/// In its own frame, metres in 1 m cells: x starboard, y up from the floor block's centre, -z out of the door.
/// </summary>
public sealed record BuriedPlan(N.Vector3 Origin, float Heading, int Steps, N.Vector3? Landmark, PoiSite Facing, float FromLanding)
{
    /// <summary>Room: interior x -3..3, y 1..3, z -2..2 (7 x 3 x 5 m); walls round it; the door in the -z wall.</summary>
    public const int RoomX = 4, RoomZ = 3, RoomTop = 4;
    /// <summary>Stairwell interior x -1..0 (2 m clear, two stairs blocks side by side), walls either side; each cell 1 m up and 1 m deep.</summary>
    public const int WellLo = -1, WellHi = 0;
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

    /// <summary>Its structure as blueprint text (the slice's format): the chamber, the stairwell roofed where earth stands over it, the sleepers' core and life support.</summary>
    public string Blueprint { get; init; } = "";

    /// <summary>The directions from the way out a person can walk 60 m (<see cref="PoiSiting.WalkOut"/>), each a unit vector.</summary>
    public IReadOnlyList<N.Vector3> Ways { get; init; } = Array.Empty<N.Vector3>();

    /// <summary>How many candidates its search put to the site's checks (never more than <see cref="PoiSiting.Budget"/>).</summary>
    public int Tried { get; init; }

    /// <summary>The z of a step's middle (step 0 is the landing at the door).</summary>
    public static float StepZ(int k) => -(RoomZ + 1 + k) * Cell;

    /// <summary>A point in its own frame, in the world.</summary>
    public N.Vector3 At(N.Vector3 local) => Origin + MathX.Rotate(MathX.Yaw(Heading), local);

    /// <summary>Where its stairs come out: on the ground a few metres beyond the top step.</summary>
    public N.Vector3 Exit => At(new N.Vector3(WellMid, Floor + Steps * Cell, StepZ(Steps) - 4f));

    /// <summary>Whether a point (at any height) is over its chamber or stairwell, or within a margin of them.</summary>
    public bool Over(N.Vector3 p, float margin) => PoiSiting.OverSite(Origin, Heading, Steps, p, margin);

    /// <summary>The middle of each of its floor's cells (the room's, the stairwell's: a step's lower tread), in the world.</summary>
    public IEnumerable<N.Vector3> Floors() => PoiSiting.FloorsOf(Origin, Heading, Steps);
}

public static partial class PoiSiting
{
    // ---- The buried rule: a want whose site needs what stands (the sleepers' bunker) --------------------------------------
    // Sited on the bare ground once the world's other places are seated: dry, above the sea, deep enough for earth over the roof,
    // nothing standing on it or over its way out, walkable ground round the way out, and the stairs turned to face a place in view
    // from their top. What is planned round the places after it (roads, towns, ruins, strikes, undergrounds, ore tells, the dressing)
    // keeps clear of it as of any place: its stamp's reach and clear circle (TerrainStamp.Clear).

    /// <summary>Earth over the roof, at least, m; on the rough rung, the earth and how uneven the ground over the room may be (lowest to highest), m.</summary>
    const float Cover = 1.75f, RoughCover = 1.2f, RoughUneven = 4.5f;

    /// <summary>The stairs come up this far over the sea at least, m, and the top tread stands at most this far under the ground there.</summary>
    const float StairsOverSea = 1.5f, TreadUnder = 0.3f;

    /// <summary>How far the top tread stands over a whole metre (the ground dug level outside it lies on one).</summary>
    const float TreadAbove = 0.02f;

    /// <summary>The lowest a standing eye over any way out can be, over the sea: the world's free air is asked from there up.</summary>
    public const float LowestEye = StairsOverSea - TreadUnder + BuriedPlan.Eye;

    /// <summary>
    /// The most candidates one search puts to the site's checks (each a spot and a heading tried by <see cref="Fit"/>), over every rung
    /// and round every place, in both passes: its work has this bound on every world. When they run out, the best site found so far
    /// wins. Set from the most the unbounded search tried on 50 fresh worlds (989,153; T1.13, 2 Dec).
    /// </summary>
    public const int Budget = 1_000_000;

    /// <summary>How far a walk out from a way out must reach in a direction to count, m.</summary>
    public const float WalkOut = 60f;

    /// <summary>How far a site keeps from anything the world stands on the ground, round the chamber and its way out, m: its stamp's clear margin.</summary>
    const int ClearBy = 12;

    /// <summary>
    /// A wanted place of a family whose rule is siting buried, on the bare ground among the places seated so far: the search
    /// (<see cref="Within"/>) from the nearest temperate country to the landing site, its site's carve as its stamp, its structure
    /// as blueprint text. Its one site, or null (with why) where none stands.
    /// </summary>
    static List<PoiSite> SeatBuried(FamilyDef family, WorldMap map, PlanetTerrainSource bare, LandingSite landing, float freeAir, List<PoiSite> sites, out string why)
    {
        var world = new BuriedGround(map, bare, sites);
        N.Vector3 near = world.TemperateNear(new N.Vector3((float)landing.X, 0f, (float)landing.Y));
        BuriedPlan plan = world.Find(near, freeAir, out int tried);
        if (plan == null)
        {
            why = $"no ground for it within {130 * 14} m of {near.X:F0}, {near.Z:F0} ({tried} of {Budget} candidates tried)";
            return null;
        }
        why = null;
        var ways = new List<N.Vector3>();
        world.WalkableWays(plan, new Hunt(), out _, ways);
        plan = plan with { Blueprint = Blueprint(plan.Steps, k => world.Roofed(plan, k)), Ways = ways, Tried = tried };
        var (stamp, footprint) = world.Carve(plan, family.Name);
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

    /// <summary>
    /// Every site rule a buried site of a world keeps, each named with what it read (tests): its ground fits it as <see cref="Fit"/>
    /// fitted it (on the strict rung or the rough one), and <see cref="BuriedGround.Keeps"/> on the ladder's last rung, in any air;
    /// read on the world's bare ground among its other places, as it was sited.
    /// </summary>
    public static IEnumerable<(string Rule, bool Kept)> BuriedRules(PlanetSurface.World.PlanetWorld world, PoiSite site)
    {
        var ground = new BuriedGround(world.Map, new PlanetTerrainSource(world.Map, bare: true), world.Pois.Where(p => p != site).ToList());
        return ground.Rules(site.Buried);
    }

    /// <summary>
    /// One search under way: the height a standing eye over a way out must keep to, the candidates left, the highest such eye over a
    /// way out it took, and the ladder's rung it is on (how steep a walkable way may climb, and whether it may run along steep sides).
    /// </summary>
    sealed class Hunt
    {
        public float Ceiling = float.PositiveInfinity, Highest = float.NegativeInfinity;
        public int Left = Budget;

        /// <summary>The steepest rise or fall a walkable way may have over 2 m, m (31 degrees; 38 on rough worlds).</summary>
        public float Climb = 1.2f;

        /// <summary>The last resort: a way may run along a slope too steep to stand on.</summary>
        public bool AlongSides;

        /// <summary>No place in view: the stairs face any way, with no place to face (a world may have no places).</summary>
        public bool Unseen;

        /// <summary>Takes a candidate from what is left of the budget, if anything is.</summary>
        public bool Take()
        {
            if (Left == 0) return false;
            Left--;
            return true;
        }

        /// <summary>Whether the air at a way out does: a standing eye over it no higher than the ceiling.</summary>
        public bool Breathes(N.Vector3 exit) => exit.Y + BuriedPlan.Eye <= Ceiling;

        /// <summary>A site taken at its spot (every check passed): the standing eye over its way out counts toward the highest taken.</summary>
        public BuriedPlan Took(BuriedPlan site)
        {
            Highest = MathF.Max(Highest, site.Exit.Y + BuriedPlan.Eye);
            return site;
        }
    }

    /// <summary>The ladder's last rung: ways that climb up to 38 degrees, along steep sides, facing any way; in any air.</summary>
    static Hunt Loosest => new() { Climb = 1.6f, AlongSides = true, Unseen = true };

    /// <summary>
    /// The deepest a way out can stand under its spot's ground, m (<see cref="Fit"/>): the room's ground falling away round the spot as
    /// far as the rough rung lets it, the rough rung's earth over the roof (with its unevenness, deeper than the strict rung's), the room
    /// less the first step up out of it, and the top tread rounded down and set a metre lower.
    /// </summary>
    const float Sunk = RoughUneven + RoughCover + (BuriedPlan.RoomTop - 1) * BuriedPlan.Cell + 1.5f;

    /// <summary>Whether a point (at any height) is over a site's chamber or stairwell, or within a margin of them.</summary>
    internal static bool OverSite(N.Vector3 origin, float heading, int steps, N.Vector3 p, float margin)
    {
        N.Vector3 l = MathX.Unrotate(MathX.Yaw(heading), p - origin);
        bool room = MathF.Abs(l.X) <= BuriedPlan.RoomX * BuriedPlan.Cell + BuriedPlan.Floor + margin && MathF.Abs(l.Z) <= BuriedPlan.RoomZ * BuriedPlan.Cell + BuriedPlan.Floor + margin;
        bool stairs = MathF.Abs(l.X - BuriedPlan.WellMid) <= BuriedPlan.WellOuter + margin && l.Z <= -BuriedPlan.RoomZ * BuriedPlan.Cell
                      && l.Z >= BuriedPlan.StepZ(steps) - 0.5f - margin;
        return room || stairs;
    }

    internal static IEnumerable<N.Vector3> FloorsOf(N.Vector3 origin, float heading, int steps)
    {
        N.Quaternion turn = MathX.Yaw(heading);
        N.Vector3 At(float x, float y, float z) => origin + MathX.Rotate(turn, new N.Vector3(x, y, z));
        for (int x = 1 - BuriedPlan.RoomX; x < BuriedPlan.RoomX; x++)
        for (int z = 1 - BuriedPlan.RoomZ; z < BuriedPlan.RoomZ; z++)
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
        const int RoomX = BuriedPlan.RoomX, RoomZ = BuriedPlan.RoomZ, RoomTop = BuriedPlan.RoomTop, WellLo = BuriedPlan.WellLo, WellHi = BuriedPlan.WellHi;
        var b = new StringBuilder();
        b.AppendLine("schema galhack.blueprint");
        b.AppendLine("version 1");
        b.AppendLine("name \"Cryo Bunker\"");
        b.AppendLine("grid 1m");
        b.AppendLine("mode capital");
        b.AppendLine("gravity off");
        b.AppendLine("paint wall base=5c677d grime=3");
        b.AppendLine("paint floor base=33415c grime=3");
        b.AppendLine("paint band base=0a9396 accent=1b263b pattern=stripes grime=3");
        b.AppendLine("paint hazard base=f4a100 accent=2b2d42 pattern=hazard grime=3");

        // Floor, with the sleepers' power core at its centre.
        b.AppendLine($"block -{RoomX}..-1 0 -{RoomZ}..{RoomZ} steel paint=floor");
        b.AppendLine($"block 1..{RoomX} 0 -{RoomZ}..{RoomZ} steel paint=floor");
        b.AppendLine($"block 0 0 -{RoomZ}..-1 steel paint=floor");
        b.AppendLine($"block 0 0 1..{RoomZ} steel paint=floor");
        b.AppendLine("block 0 0 0 core claim=sleepers"); // the sleepers' own: build onto it, or take it apart whole
        // Walls and roof.
        b.AppendLine($"block -{RoomX} 1..{RoomTop - 1} -{RoomZ - 1}..{RoomZ - 1} steel paint=wall");
        b.AppendLine($"block {RoomX} 1..{RoomTop - 1} -{RoomZ - 1}..{RoomZ - 1} steel paint=wall");
        b.AppendLine($"block -{RoomX}..{RoomX} 1..{RoomTop - 1} {RoomZ} steel paint=band");
        b.AppendLine($"block -{RoomX}..{WellLo - 1} 1..{RoomTop - 1} -{RoomZ} steel paint=wall");
        b.AppendLine($"block {WellHi + 1}..{RoomX} 1..{RoomTop - 1} -{RoomZ} steel paint=wall");
        b.AppendLine($"block {WellLo}..{WellHi} {RoomTop - 1} -{RoomZ} steel paint=hazard");
        b.AppendLine($"block -{RoomX}..{RoomX} {RoomTop} -{RoomZ}..{RoomZ} steel paint=wall");
        // Its life support, high in the corner by the door, clear of the pods, the lockers and the way out.
        b.AppendLine($"block {RoomX - 1} {RoomTop - 1} -{RoomZ - 1} life-support-pod");

        // The stairwell: a landing at the door, then a stairs block up each metre (two 0.5 m steps,
        // the riser the stairs always had), the ground outside meeting the top one's upper tread.
        // Under the open sky its roof has fallen in; below ground it is roofed over.
        for (int k = 0; k <= steps; k++)
        {
            int z = -(RoomZ + 1 + k);
            string paint = k % 2 == 0 ? "floor" : "wall";
            b.AppendLine(k == 0 ? $"block {WellLo - 1}..{WellHi + 1} 0 {z} steel paint={paint}" : $"block {WellLo - 1}..{WellHi + 1} 0..{k - 1} {z} steel paint={paint}");
            if (k >= 1) b.AppendLine($"block {WellLo}..{WellHi} {k} {z} stairs rot=+y+z paint={paint}");
            bool roof = roofed(k);
            int wallTop = roof ? k + BuriedPlan.RoofAbove - 1 : k + 1;
            b.AppendLine($"block {WellLo - 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            b.AppendLine($"block {WellHi + 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            if (roof) b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {k + BuriedPlan.RoofAbove} {z} steel paint=wall");
        }
        // A ramp off the top step's front edge, sunk into the ground outside: the way out meets the
        // ground on a slope you walk down, never a lip where the ground rounds off into the cut.
        b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {steps} {-(RoomZ + 2 + steps)} steel slope paint=floor");
        return b.ToString();
    }

    /// <summary>
    /// The bare ground a buried site is searched on, among the places seated so far: heights, the sea, what is dug and flooded, the
    /// biomes, and what stands (each seated place's stamps, as far as they reach).
    /// </summary>
    sealed class BuriedGround
    {
        readonly WorldMap _map;
        readonly PlanetTerrainSource _bare;
        readonly IReadOnlyList<PoiSite> _sites;
        readonly double _w, _h;
        readonly float _sea;
        Ground _ground;

        public BuriedGround(WorldMap map, PlanetTerrainSource bare, IReadOnlyList<PoiSite> sites)
        {
            (_map, _bare, _sites) = (map, bare, sites);
            (_w, _h) = (map.WidthMeters, map.HeightMeters);
            _sea = bare.WaterLevel;
        }

        /// <summary>The bare ground's height at a point (any copy: it wraps).</summary>
        public float Height(float x, float z) => _bare.SurfaceHeight(Mathx.WrapX(x, _w), Mathx.Wrap(z, _h));

        /// <summary>Its cells' rules (bedrock, the world's edge), made when first asked.</summary>
        Ground Terrain => _ground ??= new Ground(_bare);

        N.Vector3 OnGround(N.Vector3 p) => new(p.X, Height(p.X, p.Z), p.Z);

        /// <summary>
        /// Where a start belongs: the nearest temperate country to a point, with plants and trees about (a planet has tundra and desert
        /// too). The point itself on a world without any.
        /// </summary>
        public N.Vector3 TemperateNear(N.Vector3 near)
        {
            bool Green(float x, float z) => Planets.Look.BiomeLook.FloraOf((Planets.Gen.Biome)_map.Biome[_map.CellAt(Mathx.WrapX(x, _w), Mathx.Wrap(z, _h))])
                .Any(r => r.Density >= 0.25f && r.Kind is Planets.Look.Flora.Broadleaf or Planets.Look.Flora.JungleTree);
            for (int ring = 0; ring <= 100; ring++)
            {
                float r = ring * 40f;
                int around = ring == 0 ? 1 : 8 + ring * 2;
                for (int i = 0; i < around; i++)
                {
                    float a = i * MathF.Tau / around;
                    float x = near.X + MathF.Cos(a) * r, z = near.Z + MathF.Sin(a) * r;
                    if (!Green(x, z)) continue;
                    int green = 0;
                    for (int k = 0; k < 8; k++)
                        if (Green(x + MathF.Cos(k * MathF.Tau / 8f) * 90f, z + MathF.Sin(k * MathF.Tau / 8f) * 90f)) green++;
                    if (green >= 6) return new N.Vector3(x, near.Y, z);
                }
            }
            return near;
        }

        /// <summary>
        /// Searches outward from a point for a site: the first ring that has one wins, and on it the stairs that face a place in view
        /// best. A place in view outranks the ladder, and only with no such site in reach does it go without (<see cref="Within"/>).
        /// Wherever its world's air breathes freely, a standing eye over the way out does too (DESIGN: a start site is chosen where the
        /// air breathes freely wherever its world's air allows it): free air outranks the whole ladder, and only with no such site in
        /// reach does it go without. The site in any air is found first, so a site is in hand whatever the budget leaves; the search
        /// for free air follows unless every way out the first took already breathed freely (then it would take the same ones).
        /// </summary>
        /// <param name="free">the highest a standing eye breathes freely on the world, m (<see cref="PlanetSurface.World.BuildContext.FreeAir"/>)</param>
        /// <param name="tried">how many candidates it tried, never more than <see cref="Budget"/></param>
        public BuriedPlan Find(N.Vector3 near, float free, out int tried, int maxRings = 130)
        {
            var hunt = new Hunt();
            BuriedPlan site = Within(near, maxRings, hunt);
            if (site != null && free > float.NegativeInfinity && hunt.Highest > free)
            {
                hunt.Ceiling = free;
                site = Within(near, maxRings, hunt) ?? site;
            }
            tried = Budget - hunt.Left;
            return site;
        }

        /// <summary>
        /// Whether no way out dug at a spot can bring a standing eye under the ceiling: its ground, less the deepest a way out stands
        /// under it (<see cref="Sunk"/>), plus a standing eye, is over it. Read from the ground alone, before anything is fitted there.
        /// </summary>
        bool Over(Hunt hunt, N.Vector3 spot) => hunt.Ceiling < float.PositiveInfinity && Height(spot.X, spot.Z) - Sunk + BuriedPlan.Eye > hunt.Ceiling;

        /// <summary>
        /// A site by the search's ladder (strict, rough, knife-edge), a standing eye over its way out under the hunt's ceiling: facing a
        /// place in view, then, where no site on the ladder sees one, the ladder again facing any way.
        /// </summary>
        BuriedPlan Within(N.Vector3 near, int maxRings, Hunt hunt)
        {
            foreach (bool unseen in new[] { false, true })
            {
                hunt.Unseen = unseen;
                if (Ladder(near, maxRings, hunt) is { } site) return site;
            }
            return null;
        }

        BuriedPlan Ladder(N.Vector3 near, int maxRings, Hunt hunt)
        {
            // Strict first (deep under even ground, well above the sea); then, on low wet worlds (a swamp), shallower under rougher ground.
            (hunt.Climb, hunt.AlongSides) = (1.2f, false);
            BuriedPlan site = Search(near, maxRings, strict: true, hunt) ?? Search(near, maxRings, strict: false, hunt) ?? AroundPlaces(near, hunt);
            if (site != null) return site;
            // Rough country all round: walkable ways that climb up to 38 degrees (still well inside what a person walks up).
            hunt.Climb = Loosest.Climb;
            site = Search(near, maxRings, strict: false, hunt) ?? AroundPlaces(near, hunt);
            if (site != null) return site;
            // Knife-edge country: better ways along steep sides than no site at all.
            hunt.AlongSides = Loosest.AlongSides;
            return Search(near, maxRings, strict: false, hunt) ?? AroundPlaces(near, hunt);
        }

        /// <summary>
        /// The last resort, for a world whose places are all out of sight from round the start: round each place itself (nearest first),
        /// 400 to 1,100 m off it, on any side, wherever a site fits with that place in view.
        /// </summary>
        BuriedPlan AroundPlaces(N.Vector3 near, Hunt hunt)
        {
            if (hunt.Unseen) return null;
            foreach (var (poi, target) in PoisNear(near, 0f, 12000f))
                for (float r = 350f; r <= 1150f; r += 100f)
                for (int i = 0; i < 36; i++)
                {
                    float a = i * MathF.Tau / 36f;
                    var p = new N.Vector3(target.X + MathF.Cos(a) * r, 0f, target.Z + MathF.Sin(a) * r);
                    if (!Open(p, strict: false, hunt)) continue;
                    float toward = MathF.Atan2(-(target.X - p.X), -(target.Z - p.Z));
                    foreach (float turn in new[] { 0f, 0.6f, -0.6f })
                    {
                        if (!hunt.Take()) return null;
                        if (Fit(p, toward + turn, strict: false) is not (N.Vector3 origin, int steps)) continue;
                        var site = new BuriedPlan(origin, toward + turn, steps, target, poi, new N.Vector2(p.X - near.X, p.Z - near.Z).Length());
                        if (Keeps(site, hunt).All(k => k.Kept)) return hunt.Took(site);
                    }
                }
            return null;
        }

        BuriedPlan Search(N.Vector3 near, int maxRings, bool strict, Hunt hunt)
        {
            for (int ring = 0; ring < maxRings && hunt.Left > 0; ring++)
            {
                float r = ring * 14f;
                int around = ring == 0 ? 1 : 8 + ring * 2;
                BuriedPlan best = null;
                float bestScore = float.MaxValue;
                for (int i = 0; i < around && hunt.Left > 0; i++)
                {
                    float a = i * MathF.Tau / around + ring * 0.37f;
                    var p = new N.Vector3(near.X + MathF.Cos(a) * r, 0f, near.Z + MathF.Sin(a) * r);
                    if (!Open(p, strict, hunt)) continue;
                    foreach (var (poi, target, toward) in Facing(p, hunt))
                    {
                        BuriedPlan found = null;
                        foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.3f, -1.3f })
                        {
                            if (!hunt.Take()) break;
                            float heading = toward + turn;
                            if (Fit(p, heading, strict) is not (N.Vector3 origin, int steps)) continue;
                            var site = new BuriedPlan(origin, heading, steps, target, poi, r);
                            if (!Keeps(site, hunt).All(k => k.Kept)) continue;
                            WalkableWays(site, hunt, out bool towardPlace);
                            float score = steps + MathF.Abs(turn) * 6f + (towardPlace ? 0f : 8f);
                            if (score < bestScore)
                            {
                                bestScore = score;
                                best = site;
                            }
                            found = hunt.Took(site);
                            break;
                        }
                        if (found != null || hunt.Left == 0) break;
                    }
                }
                if (best != null) return best;
            }
            return null;
        }

        /// <summary>
        /// The ways the stairs may face from a spot, each turned a little either way. A call to adventure: a place in view from the way
        /// out, 300 to 1,200 m off, nearest first; with the hunt <see cref="Hunt.Unseen"/>, the eight compass points, facing nothing.
        /// </summary>
        IEnumerable<(PoiSite poi, N.Vector3? target, float toward)> Facing(N.Vector3 p, Hunt hunt) => hunt.Unseen
            ? Enumerable.Range(0, 8).Select(k => ((PoiSite)null, (N.Vector3?)null, k * MathF.Tau / 8f))
            : PoisNear(p, 260f, 1260f).Select(f => (f.poi, (N.Vector3?)f.target, MathF.Atan2(-(f.target.X - p.X), -(f.target.Z - p.Z))));

        /// <summary>
        /// Whether a spot is worth any candidate, read from its ground alone before anything is fitted there: the ground over the room is
        /// never higher than the spot's own (the room's middle), so ground too low for the room to stand over the sea rules out every
        /// heading (<see cref="RoomFloor"/>, as <see cref="Fit"/> reads it); and no way out dug there may bring a standing eye under the
        /// hunt's ceiling (<see cref="Over"/>).
        /// </summary>
        bool Open(N.Vector3 spot, bool strict, Hunt hunt) => RoomFloor(Height(spot.X, spot.Z), strict) != null && !Over(hunt, spot);

        /// <summary>
        /// The site rules a site fitted to its ground keeps besides <see cref="Fit"/>'s, in order, each read only once the one before it
        /// is kept: the place in view 300 to 1,200 m from the way out (none, with the hunt <see cref="Hunt.Unseen"/>), a standing eye there
        /// under the hunt's ceiling, the place in clear view, nothing in the way of digging it, and somewhere to go (walkable 60 m in three
        /// directions at the hunt's rung).
        /// </summary>
        IEnumerable<(string Rule, bool Kept)> Keeps(BuriedPlan site, Hunt hunt)
        {
            N.Vector3 exit = site.Exit;
            bool unseen = hunt.Unseen && site.Landmark == null;
            float d = site.Landmark is N.Vector3 target ? new N.Vector2(target.X - exit.X, target.Z - exit.Z).Length() : float.NaN;
            yield return (unseen ? "facing no place" : $"a place 300 to 1,200 m from the way out ({d:F0} m)", unseen || d is >= 300f and <= 1200f);
            yield return ($"a standing eye over the way out under the air's ceiling ({exit.Y + BuriedPlan.Eye:F1} m, ceiling {hunt.Ceiling:F1} m)", hunt.Breathes(exit));
            yield return ("the place in clear view from the way out", unseen || site.Landmark is N.Vector3 place && LineOfSight(Height, exit + N.Vector3.UnitY * BuriedPlan.Eye, place));
            yield return ("nothing in the way of digging it (bedrock, the world's edge, water over it)", Diggable(site));
            int ways = WalkableWays(site, hunt, out _);
            yield return ($"walkable {WalkOut:F0} m in three directions ({ways}, climbing {hunt.Climb} m in 2 m{(hunt.AlongSides ? ", along steep sides" : "")})", ways >= 3);
        }

        /// <summary>Every site rule a found site keeps (<see cref="BuriedRules"/>).</summary>
        public IEnumerable<(string Rule, bool Kept)> Rules(BuriedPlan site)
        {
            var spot = new N.Vector3(site.Origin.X, 0f, site.Origin.Z);
            bool fits = new[] { true, false }.Any(strict => Fit(spot, site.Heading, strict) is (N.Vector3 origin, int steps) && origin == site.Origin && steps == site.Steps);
            yield return ($"its ground fits a bunker of {site.Steps} steps: dry, over the sea, earth over the roof, a level way out, nothing of the planet's on it", fits);
            foreach (var rule in Keeps(site, Loosest)) yield return rule;
        }

        /// <summary>The places seated so far that nobody holds (ruins, wrecks, abandoned places) within a distance band of a point, nearest first, each with the point to look at (most of the way up it).</summary>
        IEnumerable<(PoiSite poi, N.Vector3 target)> PoisNear(N.Vector3 p, float from, float to)
        {
            var found = new List<(PoiSite, N.Vector3, float)>();
            foreach (PoiSite site in _sites)
            {
                if (site.State == PoiState.Active) continue; // a call to adventure is to a place nobody holds
                var lo = site.Footprint.Min;
                var hi = site.Footprint.Max;
                float tall = MathF.Max(4f, hi.Y - site.Origin.Y);
                float cx = (lo.X + hi.X) * 0.5f, cz = (lo.Z + hi.Z) * 0.5f;
                var c = new N.Vector3(p.X + (float)Mathx.WrapDelta(cx - p.X, _w), site.Origin.Y + tall * 0.6f, p.Z + (float)Mathx.WrapDelta(cz - p.Z, _h));
                float d = new N.Vector2(c.X - p.X, c.Z - p.Z).Length();
                if (d >= from && d <= to) found.Add((site, c, d));
            }
            foreach (var (site, c, _) in found.OrderBy(f => f.Item3)) yield return (site, c);
        }

        /// <summary>
        /// In how many of eight directions a person can walk 60 m out from a site's way out: over ground that is really there (no
        /// cave), no slope or step too steep to walk up and no drop to fall down (the rung's climb over 2 m, along the way and to
        /// either side of it unless the rung lets a way run along steep sides: a line level along a cliff's face is no path), no sea or
        /// lava, no water deeper than wading, and not back over the site. Also whether one of them heads within 50 degrees of the place
        /// in view; each direction added to <paramref name="ways"/> if given.
        /// </summary>
        public int WalkableWays(BuriedPlan site, Hunt rung, out bool towardPlace, List<N.Vector3> ways = null)
        {
            towardPlace = false;
            N.Vector3 exit = site.Exit;
            int count = 0;
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.Tau / 8f;
                var dir = new N.Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                if (!Walkable(site, exit, dir, rung)) continue;
                count++;
                ways?.Add(dir);
                if (site.Landmark is N.Vector3 l)
                {
                    var to = new N.Vector3(l.X - exit.X, 0f, l.Z - exit.Z);
                    if (to.LengthSquared() > 1f && N.Vector3.Dot(dir, N.Vector3.Normalize(to)) > MathF.Cos(50f * MathF.PI / 180f)) towardPlace = true;
                }
            }
            return count;
        }

        bool Walkable(BuriedPlan site, N.Vector3 exit, N.Vector3 dir, Hunt rung)
        {
            float last = exit.Y, climb = rung.Climb;
            var side = new N.Vector3(-dir.Z, 0f, dir.X) * 2f;
            for (float d = 2f; d <= WalkOut; d += 2f)
            {
                N.Vector3 p = exit + dir * d;
                float h = Height(p.X, p.Z);
                if (h < _sea + 1.5f || MathF.Abs(h - last) > climb) return false;
                if (!rung.AlongSides && (MathF.Abs(Height(p.X + side.X, p.Z + side.Z) - h) > climb || MathF.Abs(Height(p.X - side.X, p.Z - side.Z) - h) > climb)) return false;
                if (_bare.WaterSurfaceAt(Mathx.WrapX(p.X, _w), Mathx.Wrap(p.Z, _h), out float surface) && surface - h > 0.5f) return false;
                // The ground isn't really there (a cave under it).
                if (_bare.CellDensity((int)Mathx.WrapX(MathF.Floor(p.X), _w), (int)MathF.Floor(h - 0.6f), (int)Mathx.Wrap(MathF.Floor(p.Z), _h)) <= 0f) return false;
                if (site.Over(p, 2f)) return false;
                last = h;
            }
            return true;
        }

        /// <summary>
        /// What of the places seated so far stands on or by a site of this many steps, given its frame (a point on its axis, by z), or the
        /// street grid a town's or a hamlet's hub among them lays later (<see cref="TownGridSize"/>): kept off as a place is, so no street moves for it.
        /// </summary>
        bool Crowded(Func<float, N.Vector3> onAxis, int steps)
        {
            var (mid, radius) = Circle(onAxis, steps);
            foreach (PoiSite p in _sites)
            {
                double grid = p.Planned != null && p.Plan?.GridOf(p.Planned) is { } size ? size.Reach : 0;
                foreach (TerrainStamp s in p.Stamps)
                {
                    double dx = Math.Max(Math.Abs(Mathx.WrapDelta((s.MinX + s.MaxX) * 0.5 - mid.X, _w)) - s.ReachX - grid, 0);
                    double dz = Math.Max(Math.Abs(Mathx.WrapDelta((s.MinZ + s.MaxZ) * 0.5 - mid.Z, _h)) - s.ReachZ - grid, 0);
                    if (dx * dx + dz * dz < (double)radius * radius) return true;
                }
            }
            return false;
        }

        /// <summary>The circle round the chamber, the stairwell and 5 m of the way out (and the sky over them), with the margin.</summary>
        static (N.Vector3 Mid, float Radius) Circle(Func<float, N.Vector3> onAxis, int steps)
        {
            float z0 = BuriedPlan.StepZ(steps) - 5f, z1 = BuriedPlan.RoomZ * BuriedPlan.Cell + BuriedPlan.Floor;
            return (onAxis((z0 + z1) * 0.5f), MathF.Sqrt(MathF.Pow(BuriedPlan.RoomX * BuriedPlan.Cell + BuriedPlan.Floor, 2) + MathF.Pow((z1 - z0) * 0.5f, 2)) + ClearBy);
        }

        /// <summary>How far over the sea the room's floor stands at least, m (lower on the rough rung).</summary>
        float AboveSea(bool strict) => _sea + (strict ? 2f : 0.6f);

        /// <summary>The room's floor block's centre under ground this low over the room (the earth over the roof, then the room), or null where that floor would not stand over the sea.</summary>
        float? RoomFloor(float lo, bool strict)
        {
            float floor = lo - (strict ? Cover : RoughCover) - BuriedPlan.RoomTop * BuriedPlan.Cell - BuriedPlan.Floor;
            return floor - BuriedPlan.Floor < AboveSea(strict) ? null : floor;
        }

        /// <summary>The room's floor height and the steps to the surface for a spot and a heading, if the ground there will do.</summary>
        (N.Vector3 origin, int steps)? Fit(N.Vector3 p, float heading, bool strict)
        {
            float aboveSea = AboveSea(strict), uneven = strict ? 3f : RoughUneven;
            N.Quaternion turn = MathX.Yaw(heading);
            N.Vector3 At(float x, float z) => p + MathX.Rotate(turn, new N.Vector3(x, 0f, z));
            // The ground over the room: no lower than the sea allows, not too uneven.
            float lo = float.MaxValue, hi = float.MinValue;
            for (float x = -BuriedPlan.RoomX * BuriedPlan.Cell; x <= BuriedPlan.RoomX * BuriedPlan.Cell + 0.01f; x += 1f)
            for (float z = -BuriedPlan.RoomZ * BuriedPlan.Cell; z <= BuriedPlan.RoomZ * BuriedPlan.Cell + 0.01f; z += 1f)
            {
                N.Vector3 g = At(x, z);
                float h = Height(g.X, g.Z);
                lo = MathF.Min(lo, h);
                hi = MathF.Max(hi, h);
            }
            if (hi - lo > uneven || RoomFloor(lo, strict) is not float floor) return null;
            // Steps up until the tread is at the ground's height where it stands.
            for (int k = 1; k <= 30; k++)
            {
                N.Vector3 g = At(0f, BuriedPlan.StepZ(k));
                float ground = Height(g.X, g.Z);
                float tread = floor + BuriedPlan.Floor + k * BuriedPlan.Cell;
                if (ground < _sea + StairsOverSea) return null; // the stairs would come up in water
                if (tread < ground - TreadUnder) continue;
                // The top tread a hair over a whole metre: the terrain's cells are whole metres, so the ground dug level outside it meets
                // it flush (a tread between two cell levels left a lip or a slot in front of it). Raised or lowered, whichever still fits.
                foreach (float top in new[] { MathF.Round(tread) + TreadAbove, MathF.Round(tread) + (MathF.Round(tread) + TreadAbove > tread ? -1f : 1f) + TreadAbove })
                {
                    float shifted = floor + (top - tread);
                    if (shifted - BuriedPlan.Floor < aboveSea || top < ground - TreadUnder) continue;
                    // Out: the ground beyond the top is open, not a wall of earth, and not a drop.
                    bool level = true;
                    for (float d = 1f; d <= 4f && level; d += 1f)
                    {
                        N.Vector3 b = At(0f, BuriedPlan.StepZ(k) - d);
                        float beyond = Height(b.X, b.Z);
                        // Level with the top step, so you walk out, and back in, without a climb.
                        level = MathF.Abs(beyond - top) <= 0.5f && beyond >= 1.5f;
                    }
                    if (!level) continue;
                    // Nothing seated stands on it or over its way out.
                    if (Crowded(z => At(0f, z), k)) continue;
                    N.Vector3 c = At(0f, 0f);
                    return (new N.Vector3(c.X, shifted, c.Z), k);
                }
                return null;
            }
            return null;
        }

        float GroundOver(BuriedPlan site, int k)
        {
            N.Vector3 g = site.At(new N.Vector3(0f, 0f, BuriedPlan.StepZ(k)));
            return Height(g.X, g.Z);
        }

        /// <summary>A step is roofed while there is earth over its roof; nearer the top its roof has fallen in.</summary>
        public bool Roofed(BuriedPlan site, int k) => site.Origin.Y + (k + BuriedPlan.RoofAbove) * BuriedPlan.Cell + BuriedPlan.Floor + 0.6f < GroundOver(site, k) - 0.5f;

        /// <summary>No bedrock or world's edge anywhere the site is dug, and no water standing over it (the one site check for rooms below ground).</summary>
        bool Diggable(BuriedPlan site)
        {
            foreach (TInt3 c in CellsFor(site))
                if (Terrain.Check(c, TerrainDigging.Terrain.EditKind.Tool) is Verdict.Bedrock or Verdict.OutsideWorld) return false;
            return !_bare.Floods(site.Floors());
        }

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
            Box(new N.Vector3(-BuriedPlan.RoomX * Cell - Floor - m, -Floor - m, -BuriedPlan.RoomZ * Cell - Floor - m),
                new N.Vector3(BuriedPlan.RoomX * Cell + Floor + m, BuriedPlan.RoomTop * Cell + Floor + m, BuriedPlan.RoomZ * Cell + Floor + m));
            for (int k = 0; k <= site.Steps; k++)
            {
                float zc = BuriedPlan.StepZ(k), half = Floor;
                bool roofed = Roofed(site, k);
                float top = roofed ? (k + BuriedPlan.RoofAbove) * Cell + Floor : (k + 1) * Cell + Floor;
                // The top step: dug only from its stairs block up. Under it the ground can stay (the steps below are solid to the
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
        /// The site's stamp: its cells carved out of the ground (<see cref="CellsFor"/>), the surface over them left as it is, and its
        /// clear circle (<see cref="ClearBy"/> round them) that nothing set down as the ground streams in reaches into.
        /// </summary>
        public (TerrainStamp Stamp, CellBox Footprint) Carve(BuriedPlan site, string name)
        {
            HashSet<TInt3> cells = CellsFor(site);
            int x0 = cells.Min(c => c.X), y0 = cells.Min(c => c.Y), z0 = cells.Min(c => c.Z);
            int sx = cells.Max(c => c.X) - x0 + 1, sy = cells.Max(c => c.Y) - y0 + 1, sz = cells.Max(c => c.Z) - z0 + 1;
            var carve = new bool[sx * sy * sz];
            foreach (TInt3 c in cells) carve[((c.Y - y0) * sz + c.Z - z0) * sx + c.X - x0] = true;
            int cx = (int)Mathx.WrapX(x0, _w), cz = (int)Mathx.Wrap(z0, _h);
            return (TerrainStamp.Buried(name, cx, cz, sx, sz, y0, sy, carve, _w, _h, ClearBy), new CellBox(new TInt3(cx, y0, cz), new TInt3(cx + sx, y0 + sy, cz + sz)));
        }
    }
}
