using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Player;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using TInt3 = TerrainDigging.Terrain.Int3;
using CellMaterial = TerrainDigging.Terrain.CellMaterial;
using Verdict = TerrainDigging.Terrain.Verdict;

namespace Slice.Start;

/// <summary>
/// Where every game starts: a small cryopod chamber buried at the start site, where the sleeper
/// slept through the collapse, a century or two ago, sealed in ever since. Theirs is the only pod
/// that worked; the other sleepers died in theirs.
/// A stairwell, its top end fallen open to the sky, climbs from the chamber's door to the
/// surface. The chamber is a ruin: each pod has its numbered locker on the side walls (the working
/// pod's holds the starting kit; the others stay sealed until their sleepers wake, which on a co-op
/// world a joining player's will), but it is too small and
/// broken to live in as it is, but it is built of ordinary blocks: build onto it, make it part of
/// your first base, or take it apart for materials (each block refunds its bill).
///
/// It is a fixed structure on the 1 m grid (the slice's own blocks: steel walls, lights)
/// set into rooms dug out of the terrain through the terrain's edit API before any ground
/// streams in, so the floor, walls and stairs are always solid and the ground around them is
/// whole. The site is searched near the generator's landing site on any seed: dry, above the
/// sea, deep enough for earth over the roof, nothing in the way of the stairs, and the
/// stairwell turned to face a place in view from its top (a ruin, a wreck, an abandoned works) 300 to
/// 1,200 m off: a call to adventure.
/// </summary>
public sealed class Bunker : ILookTargets
{
    // ---- The shape, in 1 m cells: x starboard, y up, -z out of the door ----------------------------
    // Halved from the 0.5 m cells it was first built in, so the room keeps its size; the stairs
    // rise a cell per cell, each cell a stairs block of two 0.5 m steps (the riser they always had).

    /// <summary>Room: interior x -3..3, y 1..3, z -2..2 (7 x 3 x 5 m); walls round it; the door in the -z wall.</summary>
    const int RoomX = 4, RoomZ = 3, RoomTop = 4;
    /// <summary>Stairwell interior x -1..0 (2 m clear, two stairs blocks side by side), walls either side; each cell 1 m up and 1 m deep.</summary>
    const int WellLo = -1, WellHi = 0;
    const float Cell = 1f;
    /// <summary>The stairwell's middle across, and its half-width to the outer faces of its walls, m.</summary>
    const float WellMid = (WellLo + WellHi) * 0.5f * Cell, WellOuter = (WellHi - WellLo + 1) * 0.5f * Cell + Cell;
    /// <summary>The top of a floor block over its centre: half a cell.</summary>
    const float Floor = Cell * 0.5f;
    /// <summary>
    /// A roofed step's roof, in cells over the step: 3 m over its upper tread, so a walker stepping up
    /// the next 0.5 m riser lifts clear of it (at 3 cells, 2 m over the upper tread stopped every step).
    /// </summary>
    const int RoofAbove = 4;
    /// <summary>How far the top tread stands over a whole metre (the ground dug level outside it lies on one).</summary>
    const float TreadAbove = 0.02f;

    /// <summary>Earth over the roof, at least, m; on the rough rung, the earth and how uneven the ground over the room may be (lowest to highest), m.</summary>
    const float Cover = 1.75f, RoughCover = 1.2f, RoughUneven = 4.5f;

    /// <summary>The stairs come up this far over the sea at least, m, and the top tread stands at most this far under the ground there.</summary>
    const float StairsOverSea = 1.5f, TreadUnder = 0.3f;

    public Vessel Ruin { get; private set; }
    public int Steps { get; private set; }
    public float Heading { get; private set; }
    public N.Vector3 Origin { get; private set; }

    public Vector3 RoomCentre => At(new Vector3(0f, Floor, 0f));
    /// <summary>Where a sleeper stands in a cryopod (feet), facing out, and just outside it in the room.</summary>
    internal Vector3 PodStand(float x) => At(new Vector3(x, Floor, 1.75f));
    internal Vector3 PodFront(float x) => At(new Vector3(x, Floor, 0.6f));
    public Vector3 Door => At(new Vector3(WellMid, Floor, -RoomZ * Cell));
    /// <summary>The top step, and the ground a few metres beyond it (outside).</summary>
    public Vector3 StairTop => At(new Vector3(WellMid, Floor + Steps * Cell, StepZ(Steps) - Floor));
    public Vector3 Outside => At(new Vector3(WellMid, Floor + Steps * Cell, StepZ(Steps) - 4f));
    /// <summary>The walk from a cryopod to the open air, waypoint by waypoint (and back in, reversed).</summary>
    public IReadOnlyList<Vector3> WayOut(CryoPod from)
    {
        var w = new List<Vector3> { from.Front, At(new Vector3(0f, Floor, -1.2f)), Door, At(new Vector3(WellMid, Floor, StepZ(0))) };
        for (int k = 4; k < Steps; k += 4) w.Add(At(new Vector3(WellMid, Floor + k * Cell, StepZ(k) - Floor)));
        w.Add(StairTop);
        w.Add(Outside);
        return w;
    }

    /// <summary>Where a site's stairs come out: on the ground a few metres beyond the top step.</summary>
    public static Vector3 ExitOf(Site site) =>
        (site.Origin + MathX.Rotate(MathX.Yaw(site.Heading), new N.Vector3(WellMid, Floor + site.Steps * Cell, StepZ(site.Steps) - 4f))).ToGodot();

    /// <summary>Whether a point (at any height) is over the bunker's chamber or stairwell, or within a margin of them.</summary>
    public bool Over(Vector3 p, float margin) => OverSite(new Site(Origin, Heading, Steps, Landmark, 0f, Poi), p, margin);

    /// <summary>
    /// How far round the bunker nothing wild is put down, or lives in rock that opens onto it, m:
    /// the same as a base's clearance (the data's), so the start is quiet.
    /// </summary>
    public const float KeepClear = 80f;

    /// <summary>
    /// The bunker's footprint as a flat rectangle (chamber and stairwell together): its middle, the
    /// direction of its own X, and its half sizes along X and Z. Wildlife keeps the base clearance off it.
    /// </summary>
    public (Vector3 Centre, Vector3 Along, float HalfX, float HalfZ) Footprint()
    {
        float z0 = StepZ(Steps) - 0.5f, z1 = RoomZ * Cell + Floor, hx = RoomX * Cell + Floor; // the stairwell is narrower than the room
        Vector3 mid = At(new Vector3(0f, 0f, (z0 + z1) * 0.5f));
        return (mid, At(new Vector3(1f, 0f, (z0 + z1) * 0.5f)) - mid, hx, (z1 - z0) * 0.5f);
    }

    /// <summary>Whether a point is down in the bunker: its chamber or its stairwell, below the ground's surface.</summary>
    public bool Inside(Vector3 p, SurfaceZone zone)
    {
        N.Vector3 l = MathX.Unrotate(MathX.Yaw(Heading), p.ToNumerics() - Origin);
        bool room = MathF.Abs(l.X) <= RoomX * Cell + Floor && MathF.Abs(l.Z) <= RoomZ * Cell + Floor && l.Y > -0.5f && l.Y < RoomTop * Cell + Floor;
        bool stairs = MathF.Abs(l.X - WellMid) <= WellOuter && l.Z < -RoomZ * Cell && l.Z > StepZ(Steps) - 0.5f && l.Y > -0.5f
                      && p.Y < zone.Grounds.Natural(p.X, p.Z) - 0.8f;
        return room || stairs;
    }

    /// <summary>The place the stairs face, in view 300 to 1,200 m off, and the point on it they look at.</summary>
    public PlanetSurface.Poi.PoiSite Poi { get; private set; }
    public Vector3? Landmark { get; private set; }

    /// <summary>The four pods by slot, and their lockers by the same slot (a joining sleeper's pod and locker come alive together).</summary>
    public readonly List<CryoPod> Pods = new();
    public readonly List<BunkerLocker> Lockers = new();

    /// <summary>The order sleepers take the pods, by slot: the one numbered 3 on its glass first (the start's), then 2, 4 and 1.</summary>
    static readonly int[] WakeOrder = { 2, 1, 3, 0 };

    /// <summary>The next pod no sleeper has woken in, by <see cref="WakeOrder"/>. Past four sleepers it fails loudly: co-op is four (owner decision 4).</summary>
    public CryoPod NextPod() => WakeOrder.Select(i => Pods[i]).FirstOrDefault(p => p.Sleeper == null)
        ?? throw new InvalidOperationException("a fifth sleeper: the bunker has four cryopods, one for each sleeper (owner decision 4)");

    /// <summary>The locker whose container this is, or null.</summary>
    public BunkerLocker LockerHolding(Slice.Items.Lootable loot) => loot == null ? null : Lockers.FirstOrDefault(l => l.Loot == loot);

    /// <summary>A sealed locker a look meets within reach: a ball round its door's middle.</summary>
    bool ILookTargets.Along(uint layers, Vector3 eye, Vector3 dir, float reach, out LookTarget hit)
    {
        hit = default;
        if ((layers & Layers.Usable) == 0) return false;
        foreach (BunkerLocker l in Lockers)
        {
            if (!l.Sealed) continue;
            Vector3 c = At(l.Front);
            float along = (c - eye).Dot(dir);
            if (along < 0f || along >= reach || (eye + dir * along - c).Length() > 0.75f) continue;
            hit = new LookTarget(along, -dir, l);
            reach = along;
        }
        return hit.Thing != null;
    }
    const float PodX = 0.75f;

    /// <summary>The z of a step's middle (step 0 is the landing at the door).</summary>
    static float StepZ(int k) => -(RoomZ + 1 + k) * Cell;

    /// <summary>A point in the bunker's own frame (metres; x starboard, y up from the floor block's centre, -z out of the door) in the world.</summary>
    public Vector3 At(Vector3 local) => (Origin + MathX.Rotate(MathX.Yaw(Heading), local.ToNumerics())).ToGodot();

    /// <summary>A point on the ground beyond the way out: this far on from it, and to starboard.</summary>
    public Vector3 Ahead(float metres, float side = 0f) => At(new Vector3(side, Floor + Steps * Cell, StepZ(Steps) - 4f - metres));

    // ---- Finding a site --------------------------------------------------------------------------

    /// <summary>A site found: where the room's floor centre goes, which way the stairs climb, and how many steps.</summary>
    public readonly record struct Site(N.Vector3 Origin, float Heading, int Steps, Vector3? Landmark, float FromLanding, PlanetSurface.Poi.PoiSite Poi = null);

    /// <summary>
    /// Where a start belongs: the nearest temperate country to a point, with plants and trees
    /// about (a planet has tundra and desert too). The point itself on a world without any.
    /// </summary>
    public static Vector3 TemperateNear(SurfaceZone zone, Vector3 near)
    {
        PlanetSurface.World.PlanetWorld planet = zone.Planet;
        bool Green(float x, float z)
        {
            double wx = Planets.Gen.Mathx.WrapX(x, planet.Width), wz = Planets.Gen.Mathx.Wrap(z, planet.Height);
            return Planets.Look.BiomeLook.FloraOf(planet.Palette.BiomeAt(wx, wz)).Any(r => r.Density >= 0.25f && r.Kind is Planets.Look.Flora.Broadleaf or Planets.Look.Flora.JungleTree);
        }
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
                if (green >= 6) return new Vector3(x, near.Y, z);
            }
        }
        return near;
    }

    /// <summary>
    /// The most candidates one search puts to the site's checks (each a spot and a heading tried by <see cref="Fit"/>), over every rung
    /// and round every place, in both passes: its work has this bound on every world. When they run out, the best site found so far
    /// wins. Set from the most the unbounded search tried on 50 fresh worlds (989,153; T1.13, 2 Dec).
    /// </summary>
    public const int Budget = 1_000_000;

    /// <summary>
    /// Searches outward from a point (the generator's landing site) for a place to dig the
    /// bunker: the first ring that has one wins, and on it the stairs that face a place in view best. A place in view outranks the
    /// ladder, and only with no such site in reach (a world with no place to face) does it go without (<see cref="Within"/>).
    /// Wherever its world's air breathes freely, a standing eye over the way out does too (DESIGN: a start site is chosen where the
    /// air breathes freely wherever its world's air allows it): free air outranks the whole ladder, and only with no such site in
    /// reach does it go without. The site in any air is found first, so a start is in hand whatever the budget leaves; the search
    /// for free air follows unless every way out the first took already breathed freely (then it would take the same ones).
    /// <paramref name="tried"/>: how many candidates it tried, never more than <see cref="Budget"/>.
    /// </summary>
    public static Site? FindSite(SurfaceZone zone, Vector3 near, out int tried, int maxRings = 130)
    {
        float free = FreeCeiling(zone);
        var hunt = new Hunt();
        Site? site = Within(zone, near, maxRings, hunt);
        if (site != null && free > float.NegativeInfinity && hunt.Highest > free)
        {
            hunt.Ceiling = free;
            site = Within(zone, near, maxRings, hunt) ?? site;
        }
        tried = Budget - hunt.Left;
        return site;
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
        public bool Breathes(Vector3 exit) => exit.Y + Survivor.EyeHeight <= Ceiling;

        /// <summary>A site taken at its spot (every check passed): the standing eye over its way out counts toward the highest taken.</summary>
        public Site Took(Site site)
        {
            Highest = MathF.Max(Highest, ExitOf(site).Y + Survivor.EyeHeight);
            return site;
        }

        /// <summary>
        /// Whether no way out dug at a spot can bring a standing eye under the ceiling: its ground, less the deepest a way out stands
        /// under it (<see cref="Sunk"/>), plus a standing eye, is over it. Read from the ground alone, before anything is fitted there.
        /// </summary>
        public bool Over(SurfaceZone zone, Vector3 spot) => Ceiling < float.PositiveInfinity && zone.Grounds.Natural(spot.X, spot.Z) - Sunk + Survivor.EyeHeight > Ceiling;
    }

    /// <summary>
    /// The highest a standing eye breathes freely, m, worked out once from the world's air, which only thins with height
    /// (<see cref="WorldRules.ThicknessAt"/>): the last float height its air is free at. Minus infinity where it isn't free even as
    /// low as a standing eye over any way out can be (toxic, or too thin).
    /// </summary>
    static float FreeCeiling(SurfaceZone zone)
    {
        float lo = zone.Planet.Source.WaterLevel + StairsOverSea - TreadUnder + Survivor.EyeHeight, hi = zone.Physics.Zone.Ceiling; // no air at all at the air's ceiling
        if (!FreeAir(zone, new Vector3(0f, lo, 0f))) return float.NegativeInfinity;
        while (true)
        {
            float mid = lo + (hi - lo) * 0.5f;
            if (mid <= lo || mid >= hi) return lo;
            if (FreeAir(zone, new Vector3(0f, mid, 0f))) lo = mid;
            else hi = mid;
        }
    }

    /// <summary>The air itself breathes freely at a point (the weather's heat and cold come and go).</summary>
    static bool FreeAir(SurfaceZone zone, Vector3 at) => zone.AirAt(at) is var (oxygen, toxic) && zone.Data.Breathing.Oxygen.FreelyBreathable(oxygen, toxic, hardAir: 0);

    /// <summary>
    /// The deepest a way out can stand under its spot's ground, m (<see cref="Fit"/>): the room's ground falling away round the spot as
    /// far as the rough rung lets it, the rough rung's earth over the roof (with its unevenness, deeper than the strict rung's), the room
    /// less the first step up out of it, and the top tread rounded down and set a metre lower.
    /// </summary>
    const float Sunk = RoughUneven + RoughCover + (RoomTop - 1) * Cell + 1.5f;

    /// <summary>
    /// A site by the search's ladder (strict, rough, knife-edge), a standing eye over its way out under the hunt's ceiling: facing a
    /// place in view, then, where no site on the ladder sees one, the ladder again facing any way.
    /// </summary>
    static Site? Within(SurfaceZone zone, Vector3 near, int maxRings, Hunt hunt)
    {
        foreach (bool unseen in new[] { false, true })
        {
            hunt.Unseen = unseen;
            if (Ladder(zone, near, maxRings, hunt) is Site site) return site;
        }
        return null;
    }

    static Site? Ladder(SurfaceZone zone, Vector3 near, int maxRings, Hunt hunt)
    {
        // Strict first (deep under even ground, well above the sea); then, on low wet worlds
        // (a swamp), shallower under rougher ground.
        (hunt.Climb, hunt.AlongSides) = (1.2f, false);
        Site? site = Search(zone, near, maxRings, strict: true, hunt) ?? Search(zone, near, maxRings, strict: false, hunt) ?? AroundPlaces(zone, near, hunt);
        if (site != null) return site;
        // Rough country all round: walkable ways that climb up to 38 degrees (still well inside
        // what a person walks up).
        hunt.Climb = Loosest.Climb;
        site = Search(zone, near, maxRings, strict: false, hunt) ?? AroundPlaces(zone, near, hunt);
        if (site != null) return site;
        // Knife-edge country: better ways along steep sides than no start at all.
        hunt.AlongSides = Loosest.AlongSides;
        return Search(zone, near, maxRings, strict: false, hunt) ?? AroundPlaces(zone, near, hunt);
    }

    /// <summary>The ladder's last rung: ways that climb up to 38 degrees, along steep sides, facing any way; in any air.</summary>
    static Hunt Loosest => new() { Climb = 1.6f, AlongSides = true, Unseen = true };

    /// <summary>
    /// The last resort, for a world whose places are all out of sight from round the landing
    /// site: round each place itself (nearest the landing site first), 400 to 1,100 m off it, on
    /// any side, wherever a bunker fits with that place in view.
    /// </summary>
    static Site? AroundPlaces(SurfaceZone zone, Vector3 near, Hunt hunt)
    {
        if (hunt.Unseen) return null;
        foreach (var (poi, target) in PoisNear(zone, near, 0f, 12000f))
            for (float r = 350f; r <= 1150f; r += 100f)
            for (int i = 0; i < 36; i++)
            {
                float a = i * MathF.Tau / 36f;
                var p = new Vector3(target.X + MathF.Cos(a) * r, 0f, target.Z + MathF.Sin(a) * r);
                if (!Open(zone, p, strict: false, hunt)) continue;
                float toward = MathF.Atan2(-(target.X - p.X), -(target.Z - p.Z));
                foreach (float turn in new[] { 0f, 0.6f, -0.6f })
                {
                    if (!hunt.Take()) return null;
                    if (Fit(zone, p, toward + turn, strict: false) is not (N.Vector3 origin, int steps)) continue;
                    var site = new Site(origin, toward + turn, steps, target, new Vector2(p.X - near.X, p.Z - near.Z).Length(), poi);
                    if (Keeps(zone, site, hunt).All(k => k.Kept)) return hunt.Took(site);
                }
            }
        return null;
    }

    static Site? Search(SurfaceZone zone, Vector3 near, int maxRings, bool strict, Hunt hunt)
    {
        for (int ring = 0; ring < maxRings && hunt.Left > 0; ring++)
        {
            float r = ring * 14f;
            int around = ring == 0 ? 1 : 8 + ring * 2;
            Site? best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < around && hunt.Left > 0; i++)
            {
                float a = i * MathF.Tau / around + ring * 0.37f;
                var p = new Vector3(near.X + MathF.Cos(a) * r, 0f, near.Z + MathF.Sin(a) * r);
                if (!Open(zone, p, strict, hunt)) continue;
                foreach (var (poi, target, toward) in Facing(zone, p, hunt))
                {
                    Site? found = null;
                    foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.3f, -1.3f })
                    {
                        if (!hunt.Take()) break;
                        float heading = toward + turn;
                        if (Fit(zone, p, heading, strict) is not (N.Vector3 origin, int steps)) continue;
                        var site = new Site(origin, heading, steps, target, r, poi);
                        if (!Keeps(zone, site, hunt).All(k => k.Kept)) continue;
                        WalkableWays(zone, site, hunt, out bool towardPlace);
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
    /// The ways the stairs may face from a spot, each turned a little either way. A call to adventure: a place (no faction holds
    /// anything on a start world) in view from the way out, 300 to 1,200 m off, nearest first; with the hunt <see cref="Hunt.Unseen"/>,
    /// the eight compass points, facing nothing.
    /// </summary>
    static IEnumerable<(PlanetSurface.Poi.PoiSite poi, Vector3? target, float toward)> Facing(SurfaceZone zone, Vector3 p, Hunt hunt) => hunt.Unseen
        ? Enumerable.Range(0, 8).Select(k => ((PlanetSurface.Poi.PoiSite)null, (Vector3?)null, k * MathF.Tau / 8f))
        : PoisNear(zone, p, 260f, 1260f).Select(f => (f.poi, (Vector3?)f.target, MathF.Atan2(-(f.target.X - p.X), -(f.target.Z - p.Z))));

    /// <summary>
    /// Whether a spot is worth any candidate, read from its ground alone before anything is fitted there: the ground over the room is
    /// never higher than the spot's own (the room's middle), so ground too low for the room to stand over the sea rules out every
    /// heading (<see cref="RoomFloor"/>, as <see cref="Fit"/> reads it); and no way out dug there may bring a standing eye under the
    /// hunt's ceiling (<see cref="Hunt.Over"/>).
    /// </summary>
    static bool Open(SurfaceZone zone, Vector3 spot, bool strict, Hunt hunt) => RoomFloor(zone, zone.Grounds.Natural(spot.X, spot.Z), strict) != null && !hunt.Over(zone, spot);

    /// <summary>
    /// The site rules a site fitted to its ground keeps besides <see cref="Fit"/>'s, in order, each read only once the one before it is
    /// kept: the place in view 300 to 1,200 m from the way out (none, with the hunt <see cref="Hunt.Unseen"/>), a standing eye there under the hunt's ceiling, the place in clear view,
    /// nothing in the way of digging it, and somewhere to go (walkable 60 m in three directions at the hunt's rung).
    /// </summary>
    static IEnumerable<(string Rule, bool Kept)> Keeps(SurfaceZone zone, Site site, Hunt hunt)
    {
        Vector3 exit = ExitOf(site);
        bool unseen = hunt.Unseen && site.Landmark == null;
        float d = site.Landmark is Vector3 target ? new Vector2(target.X - exit.X, target.Z - exit.Z).Length() : float.NaN;
        yield return (unseen ? "facing no place" : $"a place 300 to 1,200 m from the way out ({d:F0} m)", unseen || d is >= 300f and <= 1200f);
        yield return ($"a standing eye over the way out under the air's ceiling ({exit.Y + Survivor.EyeHeight:F1} m, ceiling {hunt.Ceiling:F1} m)", hunt.Breathes(exit));
        yield return ("the place in clear view from the way out", unseen || site.Landmark is Vector3 place && LineOfSight(zone, exit + Vector3.Up * 1.6f, place));
        yield return ("nothing in the way of digging it (bedrock, the world's edge, a town's underground, water over it)", Diggable(zone, site));
        int ways = WalkableWays(zone, site, hunt, out _);
        yield return ($"walkable {WalkOut:F0} m in three directions ({ways}, climbing {hunt.Climb} m in 2 m{(hunt.AlongSides ? ", along steep sides" : "")})", ways >= 3);
    }

    /// <summary>
    /// Every site rule a found site keeps, each named with what it read: its ground fits a bunker as <see cref="Fit"/> fitted it (on the
    /// strict rung or the rough one), and <see cref="Keeps"/> on the ladder's last rung, in any air.
    /// </summary>
    public static IEnumerable<(string Rule, bool Kept)> Rules(SurfaceZone zone, Site site)
    {
        var spot = new Vector3(site.Origin.X, 0f, site.Origin.Z);
        bool fits = new[] { true, false }.Any(strict => Fit(zone, spot, site.Heading, strict) is (N.Vector3 origin, int steps) && origin == site.Origin && steps == site.Steps);
        yield return ($"its ground fits a bunker of {site.Steps} steps: dry, over the sea, earth over the roof, a level way out, nothing of the planet's on it", fits);
        foreach (var rule in Keeps(zone, site, Loosest)) yield return rule;
    }

    /// <summary>The ruins, wrecks and abandoned places within a distance band of a point, nearest first, each with the point to look at (most of the way up it).</summary>
    static IEnumerable<(PlanetSurface.Poi.PoiSite poi, Vector3 target)> PoisNear(SurfaceZone zone, Vector3 p, float from, float to)
    {
        var found = new List<(PlanetSurface.Poi.PoiSite, Vector3, float)>();
        foreach (PlanetSurface.Poi.PoiSite site in zone.Planet.Pois)
        {
            if (site.State == PoiGenerator.Gen.PoiState.Active) continue; // nobody holds anything on a start world
            var lo = site.Footprint.Min;
            var hi = site.Footprint.Max;
            float tall = MathF.Max(4f, hi.Y - site.Origin.Y);
            var c = new Vector3((lo.X + hi.X) * 0.5f, site.Origin.Y + tall * 0.6f, (lo.Z + hi.Z) * 0.5f);
            c = zone.Planet.NearestCopy(c, p);
            float d = new Vector2(c.X - p.X, c.Z - p.Z).Length();
            if (d >= from && d <= to) found.Add((site, c, d));
        }
        foreach (var (site, c, _) in found.OrderBy(f => f.Item3)) yield return (site, c);
    }

    /// <summary>How far a walk out from a way out must reach in a direction to count, m.</summary>
    public const float WalkOut = 60f;

    /// <summary>The directions from the way out a person can walk 60 m (see <see cref="WalkableWays"/>).</summary>
    public readonly List<Vector3> Ways = new();

    /// <summary>
    /// In how many of eight directions a person can walk 60 m out from a site's way out: over
    /// ground that is really there (no cave mouth), no slope or step too steep to walk up and no
    /// drop to fall down (the rung's climb over 2 m, along the way and to either side of it unless the rung lets a way run along steep
    /// sides: a line level along a cliff's face is no path), no sea or lava, no water deeper than wading, and
    /// not back over the bunker. Also whether one of them heads within 50 degrees of the place in view; each direction added to
    /// <paramref name="ways"/> if given.
    /// </summary>
    static int WalkableWays(SurfaceZone zone, Site site, Hunt rung, out bool towardPlace, List<Vector3> ways = null)
    {
        towardPlace = false;
        Vector3 exit = ExitOf(site);
        int count = 0;
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.Tau / 8f;
            var dir = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            if (!Walkable(zone, site, exit, dir, rung)) continue;
            count++;
            ways?.Add(dir);
            if (site.Landmark is Vector3 l)
            {
                Vector3 to = l - exit;
                to.Y = 0f;
                if (to.LengthSquared() > 1f && dir.Dot(to.Normalized()) > MathF.Cos(50f * MathF.PI / 180f)) towardPlace = true;
            }
        }
        return count;
    }

    static bool Walkable(SurfaceZone zone, Site site, Vector3 exit, Vector3 dir, Hunt rung)
    {
        float last = exit.Y, climb = rung.Climb, sea = zone.Planet.Source.WaterLevel;
        var side = new Vector3(-dir.Z, 0f, dir.X) * 2f;
        for (float d = 2f; d <= WalkOut; d += 2f)
        {
            Vector3 p = exit + dir * d;
            float h = zone.Grounds.Natural(p.X, p.Z);
            if (h < sea + 1.5f || MathF.Abs(h - last) > climb) return false;
            if (!rung.AlongSides && (MathF.Abs(zone.Grounds.Natural(p.X + side.X, p.Z + side.Z) - h) > climb || MathF.Abs(zone.Grounds.Natural(p.X - side.X, p.Z - side.Z) - h) > climb)) return false;
            if (zone.Planet.Source.WaterSurfaceAt(Planets.Gen.Mathx.WrapX(p.X, zone.Planet.Width), Planets.Gen.Mathx.Wrap(p.Z, zone.Planet.Height), out float surface) && surface - h > 0.5f) return false;
            var under = new TInt3((int)MathF.Floor(p.X), (int)MathF.Floor(h - 0.6f), (int)MathF.Floor(p.Z));
            if (zone.Grounds.Material(under) == CellMaterial.Air) return false; // the ground isn't really there
            if (OverSite(site, p, 2f)) return false;
            last = h;
        }
        return true;
    }

    /// <summary>Whether a point (at any height) is over a site's chamber or stairwell, or within a margin of them.</summary>
    static bool OverSite(Site site, Vector3 p, float margin)
    {
        N.Vector3 l = MathX.Unrotate(MathX.Yaw(site.Heading), p.ToNumerics() - site.Origin);
        bool room = MathF.Abs(l.X) <= RoomX * Cell + Floor + margin && MathF.Abs(l.Z) <= RoomZ * Cell + Floor + margin;
        bool stairs = MathF.Abs(l.X - WellMid) <= WellOuter + margin && l.Z <= -RoomZ * Cell && l.Z >= StepZ(site.Steps) - 0.5f - margin;
        return room || stairs;
    }

    /// <summary>Whether the ground leaves a clear line from an eye to a point (the last stretch, round the place itself, aside).</summary>
    public static bool LineOfSight(SurfaceZone zone, Vector3 eye, Vector3 target)
    {
        Vector3 d = target - eye;
        float len = d.Length();
        for (float t = 3f; t < len - 20f; t += 5f)
        {
            Vector3 q = eye + d * (t / len);
            if (zone.Grounds.Natural(q.X, q.Z) > q.Y - 0.5f) return false;
        }
        return true;
    }

    /// <summary>The place the way out looks at is still in view from it.</summary>
    public bool SeesPoi(SurfaceZone zone) => Landmark is Vector3 l && LineOfSight(zone, Outside + Vector3.Up * 1.6f, l);

    /// <summary>How far a site keeps from anything the planet stood on the ground, round the bunker and its way out, m.</summary>
    const float ClearBy = 12f;

    /// <summary>Tests: false searches without keeping clear of the planet's own things (to count what they would have crowded).</summary>
    public static bool KeepsClear = true;

    /// <summary>What of the planet's (places, ruins, wrecks, roads, rail, power, town, city) stands on or by this bunker: its chamber, stairwell and a few metres of the way out.</summary>
    public IEnumerable<string> Crowding(SurfaceZone zone) => Crowding(zone, z => At(new Vector3(0f, 0f, z)), Steps);

    /// <summary>What stands on or by a bunker of this many steps, given its frame (a point on its axis, by z): the planet lays it all out before the bunker has a site, so the search asks.</summary>
    static IEnumerable<string> Crowding(SurfaceZone zone, Func<float, Vector3> onAxis, int steps)
    {
        var (mid, radius) = Circle(onAxis, steps);
        return zone.Planet.Occupants(mid.X, mid.Z, radius);
    }

    /// <summary>The circle round the chamber, the stairwell and 5 m of the way out (and the sky over them), with the margin.</summary>
    static (Vector3 Mid, float Radius) Circle(Func<float, Vector3> onAxis, int steps)
    {
        float z0 = StepZ(steps) - 5f, z1 = RoomZ * Cell + Floor;
        return (onAxis((z0 + z1) * 0.5f), MathF.Sqrt(MathF.Pow(RoomX * Cell + Floor, 2) + MathF.Pow((z1 - z0) * 0.5f, 2)) + ClearBy);
    }

    /// <summary>
    /// Keeps the site's circle clear of everything the streaming ground and the world's dressing set down, whatever its reach:
    /// a trunk, a crown, a boulder or a stall whose reach comes into it is never placed (see <c>PlanetTerrainSource.Reserved</c>).
    /// Before any ground streams in, and so for every chunk built or rebuilt after.
    /// </summary>
    public static void Reserve(SurfaceZone zone, Site site)
    {
        var (mid, radius) = Circle(z => (site.Origin + MathX.Rotate(MathX.Yaw(site.Heading), new N.Vector3(0f, 0f, z))).ToGodot(), site.Steps);
        zone.Planet.Source.Reserves = new[] { ((double)mid.X, (double)mid.Z, radius) };
    }

    /// <summary>How far over the sea the room's floor stands at least, m (lower on the rough rung).</summary>
    static float AboveSea(SurfaceZone zone, bool strict) => zone.Planet.Source.WaterLevel + (strict ? 2f : 0.6f);

    /// <summary>The room's floor block's centre under ground this low over the room (the earth over the roof, then the room), or null where that floor would not stand over the sea.</summary>
    static float? RoomFloor(SurfaceZone zone, float lo, bool strict)
    {
        float floor = lo - (strict ? Cover : RoughCover) - RoomTop * Cell - Floor;
        return floor - Floor < AboveSea(zone, strict) ? null : floor;
    }

    /// <summary>The room's floor height and the steps to the surface for a spot and a heading, if the ground there will do.</summary>
    static (N.Vector3 origin, int steps)? Fit(SurfaceZone zone, Vector3 p, float heading, bool strict)
    {
        float sea = zone.Planet.Source.WaterLevel, aboveSea = AboveSea(zone, strict), uneven = strict ? 3f : RoughUneven;
        N.Quaternion turn = MathX.Yaw(heading);
        Vector3 At(float x, float z) => p + MathX.Rotate(turn, new N.Vector3(x, 0f, z)).ToGodot();
        // The ground over the room: no lower than the sea allows, not too uneven.
        float lo = float.MaxValue, hi = float.MinValue;
        for (float x = -RoomX * Cell; x <= RoomX * Cell + 0.01f; x += 1f)
        for (float z = -RoomZ * Cell; z <= RoomZ * Cell + 0.01f; z += 1f)
        {
            Vector3 g = At(x, z);
            float h = zone.Grounds.Natural(g.X, g.Z);
            lo = MathF.Min(lo, h);
            hi = MathF.Max(hi, h);
        }
        if (hi - lo > uneven || RoomFloor(zone, lo, strict) is not float floor) return null;
        // Steps up until the tread is at the ground's height where it stands.
        for (int k = 1; k <= 30; k++)
        {
            Vector3 g = At(0f, StepZ(k));
            float ground = zone.Grounds.Natural(g.X, g.Z);
            float tread = floor + Floor + k * Cell;
            if (ground < sea + StairsOverSea) return null; // the stairs would come up in water
            if (tread < ground - TreadUnder) continue;
            // The top tread a hair over a whole metre: the terrain's cells are whole metres, so
            // the ground dug level outside it meets it flush (a tread between two cell levels
            // left a lip or a slot in front of it). Raised or lowered, whichever still fits.
            foreach (float top in new[] { MathF.Round(tread) + TreadAbove, MathF.Round(tread) + (MathF.Round(tread) + TreadAbove > tread ? -1f : 1f) + TreadAbove })
            {
                float shifted = floor + (top - tread);
                if (shifted - Floor < aboveSea || top < ground - TreadUnder) continue;
                // Out: the ground beyond the top is open, not a wall of earth, and not a drop.
                bool level = true;
                for (float d = 1f; d <= 4f && level; d += 1f)
                {
                    Vector3 b = At(0f, StepZ(k) - d);
                    float beyond = zone.Grounds.Natural(b.X, b.Z);
                    // Level with the top step, so you walk out, and back in, without a climb.
                    level = MathF.Abs(beyond - top) <= 0.5f && beyond >= 1.5f;
                }
                if (!level) continue;
                // Nothing stands on the bunker or over its way out: no place, hulk, ruin or wreck
                // (the planet laid them out knowing only the landing site, not where the bunker goes).
                if (KeepsClear && Crowding(zone, z => At(0f, z), k).Any()) continue;
                Vector3 c = At(0f, 0f);
                return (new N.Vector3(c.X, shifted, c.Z), k);
            }
            return null;
        }
        return null;
    }

    /// <summary>The middle of each of its floor's cells (the room's, the stairwell's: a step's lower tread), in the world.</summary>
    public IEnumerable<Vector3> Floors() => FloorsOf(Origin, Heading, Steps).Select(f => f.ToGodot());

    static IEnumerable<N.Vector3> FloorsOf(N.Vector3 origin, float heading, int steps)
    {
        N.Quaternion turn = MathX.Yaw(heading);
        N.Vector3 At(float x, float y, float z) => origin + MathX.Rotate(turn, new N.Vector3(x, y, z));
        for (int x = 1 - RoomX; x < RoomX; x++)
        for (int z = 1 - RoomZ; z < RoomZ; z++)
            yield return At(x * Cell, Floor, z * Cell);
        for (int k = 0; k <= steps; k++)
        for (int x = WellLo; x <= WellHi; x++)
            yield return At(x * Cell, MathF.Max(Floor, k * Cell), StepZ(k));
    }

    /// <summary>No bedrock, anchor or world's edge anywhere the bunker is dug, no town's underground in the way, and no water standing over it (the one site check for rooms below ground).</summary>
    static bool Diggable(SurfaceZone zone, Site site)
    {
        GalHack.Terrain.Ground terrain = zone.Planet.Terrain;
        foreach (TInt3 c in CellsFor(zone, site))
        {
            Verdict v = terrain.Check(c, TerrainDigging.Terrain.EditKind.Tool);
            if (v is Verdict.Bedrock or Verdict.OutsideWorld) return false;
        }
        return !MeetsUnderTown(zone, site) && !zone.Planet.Source.Floods(FloorsOf(site.Origin, site.Heading, site.Steps));
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PoiGenerator.Gen.UnderBuilt, HashSet<PoiGenerator.Gen.Int3>> _underCells = new();

    /// <summary>
    /// Whether the bunker (a metre of margin round it) would be dug into the ruined town's underground
    /// network, whose blocks stand apart from the terrain: its walls would cut across the stairwell,
    /// and a walker would stop on a step that is not there.
    /// </summary>
    static bool MeetsUnderTown(SurfaceZone zone, Site site)
    {
        PoiGenerator.Gen.UnderBuilt built = zone.Planet.StartTown?.Under?.Built;
        if (built == null) return false;
        HashSet<PoiGenerator.Gen.Int3> taken;
        lock (_underCells) taken = _underCells.GetValue(built, b => new HashSet<PoiGenerator.Gen.Int3>(b.Occupied));
        foreach (TInt3 c in CellsFor(zone, site))
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (taken.Contains(new PoiGenerator.Gen.Int3(c.X + dx, c.Y + dy, c.Z + dz))) return true;
        return false;
    }


    // ---- Building it -----------------------------------------------------------------------------

    /// <summary>The bunker as blueprint text (the slice's blueprint format), for a number of steps.</summary>
    public static string Blueprint(int steps, Func<int, bool> buried)
    {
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

        // Floor, with the dead power core at its centre.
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

        // The stairwell: a landing at the door, then a stairs block up each metre (two 0.5 m steps,
        // the riser the stairs always had), the ground outside meeting the top one's upper tread.
        // Under the open sky its roof has fallen in; below ground it is roofed over.
        for (int k = 0; k <= steps; k++)
        {
            int z = -(RoomZ + 1 + k);
            string paint = k % 2 == 0 ? "floor" : "wall";
            b.AppendLine(k == 0 ? $"block {WellLo - 1}..{WellHi + 1} 0 {z} steel paint={paint}" : $"block {WellLo - 1}..{WellHi + 1} 0..{k - 1} {z} steel paint={paint}");
            if (k >= 1) b.AppendLine($"block {WellLo}..{WellHi} {k} {z} stairs rot=+y+z paint={paint}");
            bool roofed = buried(k);
            int wallTop = roofed ? k + RoofAbove - 1 : k + 1;
            b.AppendLine($"block {WellLo - 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            b.AppendLine($"block {WellHi + 1} {(k == 0 ? 1 : k)}..{wallTop} {z} steel paint=wall");
            if (roofed) b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {k + RoofAbove} {z} steel paint=wall");
        }
        // A ramp off the top step's front edge, sunk into the ground outside: the way out meets the
        // ground on a slope you walk down, never a lip where the ground rounds off into the cut.
        b.AppendLine($"block {WellLo - 1}..{WellHi + 1} {steps} {-(RoomZ + 2 + steps)} steel slope paint=floor");
        return b.ToString();
    }

    /// <summary>
    /// Digs the bunker's rooms out of the ground at a site and sets its structure into them,
    /// before any ground streams in. Throws if the blueprint is bad.
    /// </summary>
    public static Bunker Dig(SurfaceZone zone, Site site)
    {
        var bunker = new Bunker { Origin = site.Origin, Heading = site.Heading, Steps = site.Steps, Landmark = site.Landmark, Poi = site.Poi };
        Structure s = GalHack.Structures.Blueprint.Load(Blueprint(site.Steps, k => Buried(zone, site, k)), zone.Data.Catalogue, out List<string> errors);
        if (errors.Count > 0 || s == null) throw new InvalidOperationException("the bunker's blueprint: " + string.Join("; ", errors));
        s.DirtyChunks.Clear();
        var solid = CellsFor(zone, site).Where(c => zone.Grounds.Material(c) != CellMaterial.Air).ToList();
        if (solid.Count > 0) zone.Edits.DigCells(solid);
        bunker.Ruin = Vessel.SpawnBase(zone, s, site.Origin, site.Heading);
        bunker.Ruin.IsRuin = true;
        WalkableWays(zone, site, new Hunt(), out _, bunker.Ways);
        bunker.Furnish(zone);
        zone.Query.Add(bunker);
        // Its fittings cast the sun's shadow only as far as the decorations' rule (it lies underground: 150 casters in every split).
        GalHack.Deco.Engine.DecoShadows.TrackAll(bunker.Ruin.Node);
        return bunker;
    }

    static float GroundOver(SurfaceZone zone, Site site, int k)
    {
        Vector3 g = (site.Origin + MathX.Rotate(MathX.Yaw(site.Heading), new N.Vector3(0f, 0f, StepZ(k)))).ToGodot();
        return zone.Grounds.Natural(g.X, g.Z);
    }

    /// <summary>A step is roofed while there is earth over its roof; nearer the top its roof has fallen in.</summary>
    static bool Buried(SurfaceZone zone, Site site, int k) => site.Origin.Y + (k + RoofAbove) * Cell + Floor + 0.6f < GroundOver(zone, site, k) - 0.5f;

    /// <summary>
    /// The terrain cells the bunker takes: the structure's whole volume (walls too) and a margin
    /// round it, so no ground pokes into a room; over the open steps and the way out, everything
    /// up to the sky.
    /// </summary>
    static HashSet<TInt3> CellsFor(SurfaceZone zone, Site site)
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
        // A hair round the structure only: the walls (half a metre thick) take any ground that
        // rounds into them, and no slot is left beside them to fall into.
        const float m = 0.05f;
        float floorY = site.Origin.Y, lo = WellMid - WellOuter, hi = WellMid + WellOuter;
        Box(new N.Vector3(-RoomX * Cell - Floor - m, -Floor - m, -RoomZ * Cell - Floor - m), new N.Vector3(RoomX * Cell + Floor + m, RoomTop * Cell + Floor + m, RoomZ * Cell + Floor + m));
        for (int k = 0; k <= site.Steps; k++)
        {
            float zc = StepZ(k), half = Floor;
            bool roofed = Buried(zone, site, k);
            float top = roofed ? (k + RoofAbove) * Cell + Floor : (k + 1) * Cell + Floor;
            // The top step's front meets the ground outside: no margin there, or the cells just
            // in front of its riser would be dug out to the floor and leave a slot to catch a foot.
            // The top step: dug only from its stairs block up. Under it the ground can stay (the steps
            // below are solid to the floor), and cells dug there that reach past its riser left a slot
            // in front of it; over its lower tread the ground's cell (centred 2 cm under the tread) goes.
            bool last = k == site.Steps;
            float bottom = last ? k * Cell - Floor : -Floor - m;
            Box(new N.Vector3(lo - m, bottom, zc - half - (last ? 0f : m)), new N.Vector3(hi + m, top + m, zc + half + m));
            // Under the open sky, the way up: clear above the step, the walls' width, to the sky.
            if (!roofed) Box(new N.Vector3(lo, k * Cell + Floor, zc - half), new N.Vector3(hi, GroundOver(zone, site, k) - floorY + 3f, zc + half));
        }
        // The way out: clear above the top step's height for a few metres beyond it.
        float tread = site.Steps * Cell + Floor;
        Box(new N.Vector3(lo, tread, StepZ(site.Steps) - 5f), new N.Vector3(hi, GroundOver(zone, site, site.Steps) - floorY + 3f, StepZ(site.Steps)));
        return cells;
    }

    /// <summary>The cells the dig could not take (bedrock, anchors): the bunker's rooms must be clear of all of them.</summary>
    public int Blocked(SurfaceZone zone)
    {
        int blocked = 0;
        foreach (Vector3 p in Pods.SelectMany(pod => WayOut(pod).Append(pod.Stand)).Append(RoomCentre))
            for (float up = 0.5f; up < 1.9f; up += 0.6f)
            {
                var c = new TInt3((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y + up), (int)MathF.Floor(p.Z));
                if (zone.Grounds.Material(c) != CellMaterial.Air) blocked++;
            }
        return blocked;
    }

    // ---- The chamber's insides: cryopods and light --------------------------------------------

    void Furnish(SurfaceZone zone)
    {
        Node3D at = Ruin.Node;
        // Four pods along the back wall, numbered 1 to 4 from port; the sleeper's is the third.
        float[] pods = { -2.25f, -0.75f, PodX, 2.25f }; // metres across the room, whatever its cells
        for (int slot = 0; slot < pods.Length; slot++)
        {
            var pod = new CryoPod { Name = $"Cryopod {slot + 1}", Slot = slot, X = pods[slot], Bunker = this, World = zone };
            at.AddChild(pod);
            pod.Position = new Vector3(pods[slot], Floor, 1.8f);
            Pods.Add(pod);
            zone.Pods.Add(pod);
        }
        // Their lockers flank the room, two against each side wall; each is tied to its pod by slot.
        for (int slot = 0; slot < pods.Length; slot++)
        {
            bool port = slot < 2;
            var locker = new BunkerLocker { Name = $"Locker {slot + 1}", Slot = slot, Port = port };
            at.AddChild(locker);
            float side = port ? -1f : 1f, z = slot % 2 == 0 ? -0.75f : 0.25f;
            float wall = RoomX * Cell - Floor; // the inner face of the side wall
            locker.Position = new Vector3(side * (wall - BunkerLocker.Depth / 2f - 0.01f), Floor + 0.01f, z);
            locker.RotationDegrees = new Vector3(0f, port ? -90f : 90f, 0f);
            float front = wall - BunkerLocker.Depth - 0.04f;
            locker.Front = new Vector3(side * front, Floor + 1f, z);
            locker.Stand = new Vector3(side * (front - 1f), Floor, z);
            Lockers.Add(locker);
        }
        // Each locker stays sealed until its pod's sleeper wakes (CryoPod.Wake).
        // Long sealed: dust lying on the floor in drifts, and motes hanging in the lamplight.
        var dustNoise = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 11 } };
        var dust = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.52f, 0.47f, 0.40f, 0.55f), AlbedoTexture = dustNoise, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 1f, Uv1Scale = new Vector3(2f, 2f, 1f),
        };
        foreach (var (x, z, w, d) in new[] { (-1.6f, -0.6f, 3.2f, 2.2f), (1.9f, 0.6f, 2.2f, 1.6f), (0f, -2.0f, 1.6f, 0.6f), (-2.6f, 1.6f, 1.4f, 1.0f) })
            at.AddChild(new MeshInstance3D { Name = "Dust", Mesh = new PlaneMesh { Size = new Vector2(w, d) }, Position = new Vector3(x, 0.268f, z), MaterialOverride = dust, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        at.AddChild(new CpuParticles3D
        {
            Name = "Motes", Position = new Vector3(0f, 1.6f, 0f), Amount = 60, Lifetime = 12f, Preprocess = 12f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(3f, 1.3f, 2f),
            Gravity = new Vector3(0f, -0.01f, 0f), InitialVelocityMin = 0.01f, InitialVelocityMax = 0.04f, Spread = 180f,
            Mesh = new QuadMesh { Size = new Vector2(0.012f, 0.012f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.85f, 0.75f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled } },
        });
        // Dim emergency light: red at the door, the working pod's cold glow, a lamp over the locker.
        at.AddChild(new OmniLight3D { Name = "Emergency", Position = new Vector3(0f, 2.6f, -2f), LightColor = new Color(1f, 0.25f, 0.18f), LightEnergy = 1.2f, OmniRange = 7f, ShadowEnabled = true });
        at.AddChild(new OmniLight3D { Name = "Lamp", Position = new Vector3(-2.2f, 2.8f, 0f), LightColor = new Color(1f, 0.9f, 0.75f), LightEnergy = 0.9f, OmniRange = 6f });
        at.AddChild(new OmniLight3D { Name = "Stairs", Position = new Vector3(0f, 2.2f, StepZ(Math.Max(1, Steps / 2))), LightColor = new Color(1f, 0.6f, 0.3f), LightEnergy = 0.7f, OmniRange = 6f });
    }
}

/// <summary>
/// A cryopod: an upright capsule against the bunker's back wall, its glass front a lid that
/// swings outward and slides back along its side. Each is the wake point of its own sleeper (owner decision 4): one a sleeper has
/// woken in works (cold blue light, a lid that opens with F) and its locker answers; the others are dark, frosted, with their
/// sleepers slumped inside, until a sleeper wakes in them.
/// </summary>
public partial class CryoPod : Node3D
{
    /// <summary>Its ID, what a sleeper's respawn choices hold (set by the game as the bunker is made).</summary>
    public PodId Id;

    /// <summary>The world holding it (its one World field), the bunker it stands in, and where across the room it stands, m.</summary>
    public SurfaceZone World;
    public Bunker Bunker;
    public float X;

    /// <summary>The sleeper it is the wake point of, or null: a dead pod.</summary>
    public Sleeper Sleeper { get; private set; }
    public bool Alive => Sleeper != null;

    /// <summary>Its place in the row (0 to 3): the number on its glass less one, and its locker's slot.</summary>
    public int Slot;
    public bool Open { get; private set; }

    /// <summary>Where a sleeper stands in it (feet), facing out, and just outside it in the room, where they wake again.</summary>
    public Vector3 Stand => Bunker.PodStand(X);
    public Vector3 Front => Bunker.PodFront(X);
    public BunkerLocker Locker => Bunker.Lockers[Slot];
    /// <summary>Its locker's door (the middle of it) and where to stand to open it.</summary>
    public Vector3 LockerDoor => Bunker.At(Locker.Front);
    public Vector3 LockerStand => Bunker.At(Locker.Stand);

    /// <summary>A sleeper is in it or just in front of it (a pod takes one waking sleeper at a time).</summary>
    public bool Busy(IEnumerable<Sleeper> sleepers) =>
        sleepers.Any(s => !s.Suit.Dead && s.Body.Zone == World && (s.Body.WorldFeet.DistanceTo(Stand) < 0.6f || s.Body.WorldFeet.DistanceTo(Front) < 0.6f));

    Node3D _lid;
    CollisionShape3D _lidCollider;
    StandardMaterial3D _glass;
    Label3D _number;
    readonly List<Node> _look = new();
    float _swing;

    /// <summary>
    /// A sleeper wakes in it for the first time: it comes alive for them, and its locker answers, holding <paramref name="locker"/>
    /// (their kit, the Sleepers' claim, labelled with them).
    /// </summary>
    public void Wake(Sleeper sleeper, Slice.Items.Lootable locker)
    {
        Sleeper = sleeper;
        Locker.Unseal(locker);
        if (IsNodeReady()) Look();
    }

    public override void _Ready()
    {
        var shell = new StandardMaterial3D { AlbedoColor = new Color("8d99ae"), Roughness = 0.5f, Metallic = 0.5f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color("1b263b"), Roughness = 0.7f };
        _glass = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        // Back, sides, roof and base (the pod's local z: +z against the wall, -z the glass front).
        // Every part stands clear of its neighbours' faces: the roof and base lip out past the
        // sides, the back sits between them, nothing shares a plane with the floor or the glass.
        AddChild(Box(new Vector3(0.86f, 2.1f, 0.06f), new Vector3(0f, 1.1f, 0.41f), shell));
        AddChild(Box(new Vector3(0.06f, 2.16f, 0.9f), new Vector3(-0.47f, 1.1f, 0f), shell));
        AddChild(Box(new Vector3(0.06f, 2.16f, 0.9f), new Vector3(0.47f, 1.1f, 0f), shell));
        AddChild(Box(new Vector3(1.04f, 0.12f, 0.98f), new Vector3(0f, 2.2f, 0f), dark));
        AddChild(Box(new Vector3(1.04f, 0.05f, 0.98f), new Vector3(0f, 0.04f, 0f), dark));
        var body = new StaticBody3D { Name = "Shell", CollisionLayer = Layers.Props, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.06f, 2.2f, 0.9f) }, Position = new Vector3(-0.47f, 1.1f, 0f) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.06f, 2.2f, 0.9f) }, Position = new Vector3(0.47f, 1.1f, 0f) });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.95f, 0.12f, 0.9f) }, Position = new Vector3(0f, 2.2f, 0f) });
        _lidCollider = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.9f, 2.1f, 0.06f) }, Position = new Vector3(0f, 1.1f, -0.45f) };
        body.AddChild(_lidCollider);
        AddChild(body);
        // The lid hinges on the port side.
        _lid = new Node3D { Name = "Lid", Position = new Vector3(-0.45f, 0f, -0.45f) };
        _lid.AddChild(Box(new Vector3(0.86f, 2.04f, 0.03f), new Vector3(0.45f, 1.1f, 0f), _glass));
        // Its number, stencilled on the glass and standing just off it.
        _number = new Label3D
        {
            Name = "Number", Text = (Slot + 1).ToString(), Font = DiegeticUi.Theme.UiTheme.Display, FontSize = 96, OutlineSize = 0, PixelSize = 0.0022f,
            Position = new Vector3(0.45f, 1.72f, -0.024f), RotationDegrees = new Vector3(0f, 180f, 0f), Shaded = false, DoubleSided = false,
        };
        _lid.AddChild(_number);
        AddChild(_lid);
        Look();
    }

    /// <summary>How it looks, alive or dead: its glass, its number's light, its status lamp, and a slumped sleeper in a dead one.</summary>
    void Look()
    {
        foreach (Node n in _look) n.QueueFree();
        _look.Clear();
        _glass.AlbedoColor = Alive ? new Color(0.55f, 0.85f, 1f, 0.22f) : new Color(0.8f, 0.85f, 0.9f, 0.7f);
        _glass.Roughness = Alive ? 0.05f : 0.8f;
        _number.Modulate = Alive ? new Color("cfefff") : new Color(0.25f, 0.28f, 0.32f);
        if (Alive)
        {
            _look.Add(new OmniLight3D { Name = "Glow", Position = new Vector3(0f, 1.9f, -0.1f), LightColor = new Color(0.45f, 0.8f, 1f), LightEnergy = 1.4f, OmniRange = 3.5f });
            _look.Add(Box(new Vector3(0.5f, 0.05f, 0.016f), new Vector3(0f, 2.2f, -0.5f), new StandardMaterial3D { AlbedoColor = new Color("48cae4"), EmissionEnabled = true, Emission = new Color("48cae4"), EmissionEnergyMultiplier = 2f }));
        }
        else
        {
            // A failed pod: its status lamp dead red, its glass furred with dust and frost.
            _look.Add(Box(new Vector3(0.5f, 0.05f, 0.016f), new Vector3(0f, 2.2f, -0.5f), new StandardMaterial3D { AlbedoColor = new Color("6a040f"), EmissionEnabled = true, Emission = new Color("9d0208"), EmissionEnergyMultiplier = 0.4f }));
            // Its sleeper, slumped against the back (the sleeper's own figure, in grey).
            Node3D sleeper = Slice.Player.CharacterModel.Build();
            sleeper.Name = "Sleeper";
            sleeper.Position = new Vector3(0f, 0.06f, 0.1f);
            sleeper.Rotation = new Vector3(0.12f, Mathf.Pi, 0.08f);
            sleeper.Scale = Vector3.One * 0.95f;
            Grey(sleeper);
            _look.Add(sleeper);
        }
        foreach (Node n in _look) AddChild(n);
    }

    /// <summary>Opens the lid (it swings out and slides back along the pod's side over a second and a half); the way out is clear at once.</summary>
    public void OpenLid()
    {
        if (Open) return;
        Open = true;
        _lidCollider.Disabled = true;
    }

    /// <summary>Where the lid's hinge stands shut, and where it ends up: just outside the port side wall, the glass along it.</summary>
    static readonly Vector3 HingeShut = new(-0.45f, 0f, -0.45f), HingeStowed = new(-0.53f, 0f, 0.45f);

    public override void _Process(double delta)
    {
        if (!Open || _swing >= 1f) return;
        _swing = MathF.Min(1f, _swing + (float)delta / 1.5f);
        // First it swings outward on its hinge until it stands square to the front, never into the pod;
        // then it steps clear of the side wall and slides back along it into its stowed place.
        const float SwingPart = 0.45f;
        if (_swing < SwingPart)
        {
            float u = _swing / SwingPart;
            _lid.Rotation = new Vector3(0f, Mathf.Pi / 2f * (1f - MathF.Pow(1f - u, 3f)), 0f);
            _lid.Position = HingeShut;
            return;
        }
        float v = (_swing - SwingPart) / (1f - SwingPart);
        _lid.Rotation = new Vector3(0f, Mathf.Pi / 2f, 0f);
        _lid.Position = new Vector3(
            Mathf.Lerp(HingeShut.X, HingeStowed.X, MathF.Min(1f, v * 8f)), 0f,
            Mathf.Lerp(HingeShut.Z, HingeStowed.Z, v * v * (3f - 2f * v)));
    }

    static MeshInstance3D Box(Vector3 size, Vector3 at, Material m) =>
        new() { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m };

    /// <summary>A dead sleeper: every part grey and on the main render layer (the sleeper's own figure is hidden in first person).</summary>
    static void Grey(Node n)
    {
        if (n is GeometryInstance3D g)
        {
            g.Layers = 1;
            g.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.34f, 0.38f), Roughness = 0.9f };
        }
        foreach (Node c in n.GetChildren()) Grey(c);
    }
}

/// <summary>
/// A pod's locker: a tall, narrow steel locker on the chamber's side wall, its door with vents
/// near the top and a handle, its number stencilled on the door and a small lamp saying whether
/// it is sealed (red) or open to you (green). It is tied to its pod by <see cref="Slot"/>: a
/// locker stays sealed until its sleeper wakes, so on a co-op world a joining player's pod and
/// locker come alive together. Local -z faces the room; every part stands clear of the next.
/// </summary>
public partial class BunkerLocker : Node3D
{
    public const float Width = 0.5f, Height = 1.9f, Depth = 0.42f;

    public int Slot;
    public bool Port;
    /// <summary>Where its door's middle is (chamber local), and where to stand to open it.</summary>
    public Vector3 Front, Stand;

    public bool Sealed => Loot == null;
    public Slice.Items.Lootable Loot { get; private set; }
    public int Number => Slot + 1;

    Node3D _hinge;
    MeshInstance3D _lamp;
    float _swing, _target;

    static StandardMaterial3D Lamp(Color c) => new() { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 1.8f };

    public override void _Ready()
    {
        var steel = new StandardMaterial3D { AlbedoColor = new Color("5f666d"), Roughness = 0.55f, Metallic = 0.6f };
        var door = new StandardMaterial3D { AlbedoColor = new Color("737b83"), Roughness = 0.5f, Metallic = 0.55f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color("15181c"), Roughness = 0.8f };
        AddChild(Box(new Vector3(Width, Height, Depth), new Vector3(0f, Height / 2f, 0f), steel));
        const float doorW = Width - 0.04f, doorH = Height - 0.06f, doorT = 0.02f;
        float face = -Depth / 2f - 0.004f - doorT; // the door's front, 4 mm of shadow gap off the body
        _hinge = new Node3D { Name = "Door", Position = new Vector3(-doorW / 2f, 0f, -Depth / 2f - 0.004f) };
        AddChild(_hinge);
        void OnDoor(MeshInstance3D part) => _hinge.AddChild(part);
        OnDoor(Box(new Vector3(doorW, doorH, doorT), new Vector3(doorW / 2f, Height / 2f, -doorT / 2f), door));
        // Vents near the top: dark slats standing a few millimetres proud of the door.
        for (int i = 0; i < 5; i++)
            OnDoor(Box(new Vector3(doorW * 0.56f, 0.012f, 0.006f), new Vector3(doorW / 2f, Height - 0.2f - i * 0.032f, -doorT - 0.005f), dark));
        // The handle, and the small lamp above it.
        OnDoor(Box(new Vector3(0.03f, 0.16f, 0.03f), new Vector3(doorW - 0.07f, Height * 0.5f, -doorT - 0.016f), dark));
        _lamp = Box(new Vector3(0.05f, 0.025f, 0.008f), new Vector3(doorW - 0.07f, Height * 0.5f + 0.13f, -doorT - 0.006f), Lamp(Sealed ? new Color("c1121f") : new Color("38b000")));
        OnDoor(_lamp);
        // Its number, stencilled on the door, standing just off it.
        _hinge.AddChild(new Label3D
        {
            Name = "Number", Text = Number.ToString(), Font = DiegeticUi.Theme.UiTheme.Display, FontSize = 96, OutlineSize = 0, PixelSize = 0.002f,
            Position = new Vector3(doorW / 2f, Height * 0.72f, -doorT - 0.006f), RotationDegrees = new Vector3(0f, 180f, 0f),
            Modulate = new Color(0.9f, 0.88f, 0.8f), Shaded = true, DoubleSided = false,
        });
        var body = new StaticBody3D { Name = "Body", CollisionLayer = Layers.Props, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(Width, Height, Depth + 0.06f) }, Position = new Vector3(0f, Height / 2f, -0.03f) });
        AddChild(body);
    }

    /// <summary>Its sleeper woke: the locker answers now, holding this container.</summary>
    public void Unseal(Slice.Items.Lootable loot)
    {
        Loot = loot;
        if (_lamp != null) _lamp.MaterialOverride = Lamp(new Color("38b000"));
    }

    /// <summary>The door swings open (it stays open once it has been).</summary>
    public void Swing() => _target = 1f;

    public override void _Process(double delta)
    {
        if (_swing >= _target) return;
        _swing = MathF.Min(_target, _swing + (float)delta * 1.6f);
        _hinge.Rotation = new Vector3(0f, -1.7f * (1f - MathF.Pow(1f - _swing, 3f)), 0f);
    }

    static MeshInstance3D Box(Vector3 size, Vector3 at, Material m) =>
        new() { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = m };
}
