#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace PoiGenerator.Gen;

/// <summary>Which network a stretch of the underground belongs to: what it's built of and what runs in it.</summary>
public enum UnderKind : byte { Sewer, Drain, Service, Metro }

/// <summary>What a space underground is, for creatures and tests.</summary>
public enum UnderSpaceKind : byte { Tunnel, Junction, Sump, Hall, Shaft, Stairs, Outfall }

/// <summary>A tunnel along a map axis, one column a metre, each with its own walk level (at most one metre from the next).</summary>
public sealed class UnderRun
{
    public UnderKind Kind;
    /// <summary>The first column, and the map-axis step to the next (one of them plus or minus one, the other zero).</summary>
    public int X, Z, DirX, DirZ;
    /// <summary>The cell your feet are in, column by column.</summary>
    public int[] Floors = Array.Empty<int>();
    public int HalfWidth = 2, Height = 3;
    /// <summary>Its top corners filled, for the arched look of a sewer or a tube.</summary>
    public bool Arched;
    /// <summary>A running tunnel: track down it, or a maglev's guideway.</summary>
    public bool Track;

    public int Length => Floors.Length;
    public (int X, int Z) Column(int i) => (X + DirX * i, Z + DirZ * i);
    /// <summary>Whether a column is in its bore, or within a margin either side of it.</summary>
    public bool Holds(int x, int z, int margin)
    {
        int i = (x - X) * DirX + (z - Z) * DirZ, across = (x - X) * DirZ - (z - Z) * DirX;
        return i >= 0 && i < Length && Math.Abs(across) <= HalfWidth + margin;
    }
}

/// <summary>A room underground: a junction chamber, a sump, a station hall. Its open interior, inclusive.</summary>
public sealed class UnderRoom
{
    public UnderSpaceKind Kind;
    public UnderKind Network;
    public Int3 Min, Max;
    /// <summary>Standing water over its floor.</summary>
    public bool Flooded;
}

/// <summary>A way up: a ladder shaft to the surface (or from one level to another), or a flight of stairs.</summary>
public sealed class UnderShaft
{
    public UnderKind Network;
    /// <summary>The foot of the ladder, the cell your feet are in at the bottom.</summary>
    public Int3 Foot;
    /// <summary>First cell above the last rung: where you step off (on the surface, the ground's level).</summary>
    public int TopY;
    /// <summary>To the surface, its lowest cell open to the sky: a metre under the lowest ground round its head, which covers what's below.</summary>
    public int SkyFrom;
    /// <summary>Which way the climber faces: the rungs sit on the wall behind that. Step off the top this way.</summary>
    public Dir Facing = Dir.North;
    /// <summary>Reaches the sky: the surface round its top is opened and it counts as a way in.</summary>
    public bool ToSurface = true;
}

/// <summary>A flight of stairs from a street down to a station: X, Z the column of its top tread, stepping down toward Down.</summary>
public sealed class UnderStairs
{
    public int X, Z;
    public Dir Down = Dir.East;
    /// <summary>The ground's level at the top, and the walk level at the foot.</summary>
    public int TopY, FootY;
    public int HalfWidth = 1;
}

/// <summary>A metro station: a hall with an island platform and two track beds along a map axis. Y is the track bed's walk level.</summary>
public sealed class UnderStation
{
    public int X, Z, DirX, DirZ, Y, HalfLength = 30;
    public const int HalfSpan = 8, PlatformHalf = 3, Height = 7, Track = 5;
}

/// <summary>Where a drain comes out: a culvert's headwall in a bank, its mouth facing along Dir from the pipe's last column.</summary>
public sealed class UnderOutfall
{
    public int X, Z, DirX, DirZ, Y;
    public const int Mouth = 1, Height = 3, Wall = 4;
    /// <summary>
    /// The ground laid level with its floor in front: a square Laid metres each side of a point Out metres out from the
    /// headwall, blending into the land over Blend metres more, so the blend ends at the headwall and the bank it holds
    /// back keeps its cover. The pipe only comes out where all of that is clear (<see cref="UnderSite.Avoid"/>).
    /// </summary>
    public const int Laid = 6, Blend = 9, Out = Laid + Blend + 1;
}

/// <summary>A dead end where the roof came in.</summary>
public sealed record UnderCollapse(int X, int Y, int Z, int DirX, int DirZ, int HalfWidth, int Height);

/// <summary>Everything planned under a town. <see cref="Underground.Build"/> turns it into blocks, a pure function of the plan.</summary>
public sealed class UnderPlan
{
    public TechLevel Tech;
    public ulong Seed;
    public readonly List<UnderRun> Runs = new();
    public readonly List<UnderRoom> Rooms = new();
    public readonly List<UnderShaft> Shafts = new();
    public readonly List<UnderStairs> Stairs = new();
    public readonly List<UnderStation> Stations = new();
    public readonly List<UnderOutfall> Outfalls = new();
    public readonly List<UnderCollapse> Collapses = new();
    /// <summary>Where the sewers and the drain gather (a sump), for the outfall pipe to leave from.</summary>
    public Int3 Sump;

    public bool HasMetro => Stations.Count > 0;
    /// <summary>Whether this world's builders ran a metro at all: none on a low-tech world.</summary>
    public static bool Metro(TechLevel t) => t != TechLevel.Low;
}

/// <summary>
/// A space a creature can use: a room, or a stretch of tunnel, as a box. Mirrors the wildlife
/// prototype's PoiRoom (see the planet surface's README) so its population function can run here.
/// </summary>
public sealed class UnderSpace
{
    public int Index;
    public UnderSpaceKind Kind;
    public UnderKind Network;
    /// <summary>The open interior, world cells inclusive.</summary>
    public Int3 Min, Max;
    /// <summary>Metres below the nearest way in.</summary>
    public int Depth;
    public bool Dark = true, Wet;
    public readonly List<int> Links = new();
}

/// <summary>The blocks of a plan, in world cells.</summary>
public sealed class UnderBuilt
{
    public readonly UnderPlan Plan;
    public readonly Dictionary<Int3, Block> Blocks = new();
    /// <summary>Cells inside the tunnels: air, or something you can walk through or stand on.</summary>
    public readonly HashSet<Int3> Open = new();
    /// <summary>Cells open to the sky: above the ground and in front of a mouth (never lined), and a way up's top, as far down as the ground doesn't cover it (lined like the rest of it).</summary>
    public readonly HashSet<Int3> Daylight = new();
    public readonly List<UnderSpace> Spaces = new();
    /// <summary>Cells to stand on at the surface end of each way in, for walk tests: outside the tunnels, in the open.</summary>
    public readonly List<Int3> WaysIn = new();
    /// <summary>Open cells with water standing over their floor (a sewer's run, a flooded drain): drawn as a surface, never a block.</summary>
    public readonly HashSet<Int3> Water = new();
    public Int3 Min, Max;

    public UnderBuilt(UnderPlan plan) => Plan = plan;

    /// <summary>Every cell the network takes out of the ground.</summary>
    public IEnumerable<Int3> Occupied => Blocks.Keys.Concat(Open.Where(c => !Blocks.ContainsKey(c))).Concat(Daylight.Where(c => !Blocks.ContainsKey(c) && !Open.Contains(c)));

    /// <summary>Whether a cell is rock to something walking in the network: nothing open there.</summary>
    public bool Solid(Int3 p) => Blocks.TryGetValue(p, out Block b) ? BlockInfo.Collides(b.Type) : !Open.Contains(p) && !Daylight.Contains(p);
}

/// <summary>A sparse window onto the blocks with y shifted below ground level, for the grid walker and tests (everything not occupied is rock there).</summary>
public sealed class UnderView : IBlockStructure
{
    readonly UnderBuilt _b;
    public readonly int Shift;
    public Int3 Min { get; }
    public Int3 Size { get; }

    public UnderView(UnderBuilt b)
    {
        _b = b;
        Shift = b.Max.Y + 3;
        Min = b.Min + new Int3(-1, -Shift - 1, -1);
        Size = b.Max - b.Min + new Int3(3, 3, 3);
    }

    public Int3 Local(Int3 world) => world + new Int3(0, -Shift, 0);
    public Int3 World(Int3 local) => local + new Int3(0, Shift, 0);
    public bool InBounds(Int3 p)
    {
        Int3 l = p - Min;
        return (uint)l.X < (uint)Size.X && (uint)l.Y < (uint)Size.Y && (uint)l.Z < (uint)Size.Z;
    }
    public Block Get(Int3 p) => _b.Blocks.TryGetValue(World(p), out Block c) ? c : Block.Air;
    public void Set(Int3 p, Block b) => _b.Blocks[World(p)] = b;
    public int CountBlocks() => _b.Blocks.Count;

    /// <summary>The mask of everything the network occupies, in the view's frame.</summary>
    public CellMask Mask()
    {
        var m = new CellMask(Min, Size);
        foreach (Int3 c in _b.Occupied) m[Local(c)] = true;
        return m;
    }
}

/// <summary>
/// The streets a town or a city laid, as the underground planner needs them: lines on the map's axes every <see cref="PitchA"/> metres
/// along and <see cref="PitchU"/> across from a middle node, the stretches of them laid node to node, and the heights that matter.
/// Row 0 through the middle node is the main street. A town's is that, its side streets off one side and its back street; a city's, the
/// streets round its middle.
/// </summary>
public sealed class UnderSite
{
    /// <summary>The middle node's cell and the main street's direction (a map axis); across is (-AlongZ, AlongX).</summary>
    public int X, Z, AlongX = 1, AlongZ;
    /// <summary>Metres from one line to the next, along and across.</summary>
    public int PitchA = 110, PitchU = 110;
    /// <summary>The stretches laid: from node (A, B) to (A + 1, B) along, or to (A, B + 1) across.</summary>
    public IReadOnlySet<(int A, int B, bool Along)> Streets = new HashSet<(int A, int B, bool Along)>();
    public TechLevel Tech = TechLevel.Mid;
    /// <summary>How long ago and how hard the world fell: where roofs came in and chambers stand flooded.</summary>
    public RuinAge Ruin = RuinAge.Default;
    public ulong Seed;
    /// <summary>The ground's height at a cell (any copy of the planet): the street's deck where one runs.</summary>
    public Func<int, int, float> Ground = (_, _) => 40f;
    /// <summary>Cells a pipe must keep out from under (a place's pad, water).</summary>
    public Func<int, int, bool> Avoid = (_, _) => false;

    public (int X, int Z) At(int along, int across) => (X + AlongX * along - AlongZ * across, Z + AlongZ * along + AlongX * across);

    /// <summary>The main street: row 0's stretches unbroken either side of the middle node, as its first and last node (equal: none laid).</summary>
    public (int From, int To) Main
    {
        get
        {
            int a0 = 0, a1 = 0;
            while (Streets.Contains((a0 - 1, 0, true))) a0--;
            while (Streets.Contains((a1, 0, true))) a1++;
            return (a0, a1);
        }
    }

    /// <summary>The side (+1 or -1 across) more of the streets off the main street run: the back, where the service gallery runs; the stairs come down on the other.</summary>
    public int BackSide
    {
        get
        {
            var (a0, a1) = Main;
            int plus = 0, minus = 0;
            for (int a = a0; a <= a1; a++)
            {
                if (Streets.Contains((a, 0, false))) plus++;
                if (Streets.Contains((a, -1, false))) minus++;
            }
            return minus > plus ? -1 : 1;
        }
    }

    /// <summary>The street off the middle node on the back side: the middle crossing, under which a metro's station lies and off whose sewer its service shaft comes.</summary>
    public bool Crossing => Streets.Contains(BackSide > 0 ? (0, 0, false) : (0, -1, false));

    /// <summary>A metro where the builders ran one, and the main street has its middle crossing.</summary>
    public bool Metro => UnderPlan.Metro(Tech) && Crossing && Main.From < 0 && Main.To > 0;
}

/// <summary>
/// What runs under a town or a city (design doc "Infrastructure", underground networks): sewers out
/// under its streets from the main sewer, storm drains under the streets that close a loop, a sump
/// at the lowest edge node, a drainage pipe downhill to an outfall
/// culvert, a service gallery beside the main sewer, and on worlds that had one a metro station deep
/// under the main street with its running tunnels. Carved and walkable end to end, dark, with water
/// in the low parts, in the materials of the world's old tech level: brick sewers and no metro on a
/// low-tech world, concrete on a mid one, composite and maglev tubes on a high one.
/// Everything is on the map's axes, as a surveyed town's streets are, in one-metre blocks.
/// </summary>
public static class Underground
{
    /// <summary>Cover over a sewer's walk level under the deck, metres.</summary>
    public const int Cover = 7;
    /// <summary>
    /// How far round its line what hangs on a sewer reaches (a chamber, the sump, the gallery, a manhole's passage, the
    /// station's hall), metres: the deck it keeps its cover under is the lowest ground that far round, not its centre line's.
    /// </summary>
    public const int Reach = 9;
    const int SewerHalf = 2, SewerHeight = 4, DrainHalf = 2, DrainHeight = 3, JunctionHalf = 5, JunctionHeight = 5, SumpHalf = 6, SumpHeight = 6;
    /// <summary>How far off the main street's centre the service gallery and the station stairs run, metres.</summary>
    public const int GalleryAcross = 5, EntranceAcross = 11;
    /// <summary>How far out along the middle crossing's sewer the metro's service passage leaves it, metres: each sewer out from a node is level that far and two more.</summary>
    const int ServicePassage = 13;
    /// <summary>The pipe to the outfall: how far it may reach, and its fall (one metre in this many).</summary>
    public const int OutfallReach = 700, OutfallFall = 80;

    // ---- planning ---------------------------------------------------------------------------

    /// <summary>Lots the streets must leave free, as along and across ranges in street-grid metres: the manholes, the station's stairs and its service passage come up through them.</summary>
    public static IEnumerable<(int A0, int A1, int U0, int U1)> Reserved(UnderSite s)
    {
        foreach (var (a, hs) in Manholes(s))
            yield return (a - 5, a + 5, Math.Min(hs * 5, hs * (ManholeAcross + 5)), Math.Max(hs * 5, hs * (ManholeAcross + 5)));
        if (!s.Metro) yield break;
        int back = s.BackSide, side = -back;
        yield return (-s.PitchA - 1, -s.PitchA + 41, Math.Min(side * 6, side * 16), Math.Max(side * 6, side * 16));
        yield return (-3, 11, Math.Min(back * 9, back * 17), Math.Max(back * 9, back * 17));
    }

    /// <summary>How far off the street's centre a manhole comes up: past the carriageway, on the footpath.</summary>
    public const int ManholeAcross = 8;

    /// <summary>
    /// The sewer's ways up, as along and side: one near each end of the main sewer, a third mid-block on a long one. The
    /// front one is at the far end from the station's stairs, which come up on that side at the near end of the middle block.
    /// </summary>
    public static IEnumerable<(int Along, int Side)> Manholes(UnderSite s)
    {
        var (m0, m1) = s.Main;
        int front = -s.BackSide, a0 = m0 * s.PitchA, a1 = m1 * s.PitchA;
        yield return (a1 - 12, front);
        yield return (a0 + 12, s.BackSide);
        if (a1 - a0 >= 240) yield return ((int)Math.Floor((m0 + m1) / 2.0) * s.PitchA + s.PitchA / 2, front);
    }

    public static UnderPlan Plan(UnderSite s)
    {
        var plan = new UnderPlan { Tech = s.Tech, Seed = s.Seed };
        // The lowest ground within r of a cell: what a level keeps its cover under.
        float Low(int x, int z, int r)
        {
            float lo = float.MaxValue;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                    lo = MathF.Min(lo, s.Ground(x + dx, z + dz));
            return lo;
        }
        int Deck(int along, int across)
        {
            var (x, z) = s.At(along, across);
            return (int)MathF.Floor(Low(x, z, Reach));
        }

        // How the years kept it: chambers standing flooded on a wet world, roofs come in on an old one (the one decay reading every place uses).
        var years = new Rng(Hash.Of(s.Seed, 0xC011A95EUL));
        bool Floods() => years.Chance(s.Ruin.Water * 0.6f);

        // The main sewer: follows the main street at its cover, a ramp at a time, level through each node and where each
        // manhole's passage joins it (a passage joins a run only where it is level: none steps off a ramp's side).
        var (m0, m1) = s.Main;
        int a0 = m0 * s.PitchA, a1 = m1 * s.PitchA, Hold = JunctionHalf + 2;
        var holes = Manholes(s).Select(m => m.Along).ToList();
        bool Level(int along) => ((along - a0) % s.PitchA) is var k && (k <= Hold || k >= s.PitchA - Hold) || holes.Any(h => Math.Abs(along - h) <= 2);
        int[] main = Track(a1 - a0 + 1, i => Deck(a0 + i, 0) - Cover, i => Level(a0 + i));
        int Main(int along) => main[along - a0];
        var first = s.At(a0, 0);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Sewer, X = first.X, Z = first.Z, DirX = s.AlongX, DirZ = s.AlongZ, Floors = main, HalfWidth = SewerHalf, Height = SewerHeight, Arched = true });

        // Every other street, nearest the main street first: a sewer out from a node already dug to one not yet, following the street at
        // its cover from the level it leaves; a storm drain between two nodes already dug, level where it joins each and sloping between,
        // where its slope will go (a drain closes a loop: where its roof came in, the way round is by the streets either side).
        var level = new Dictionary<(int A, int B), int>();
        for (int a = m0; a <= m1; a++) level[(a, 0)] = Main(a * s.PitchA);
        // Each node's ways out along what was dug, and what each is.
        var ways = new Dictionary<(int A, int B), List<(int DA, int DB, UnderKind Kind)>>();
        void Link((int A, int B) p, (int A, int B) q, UnderKind k)
        {
            foreach (var (n, d) in new[] { (p, (q.A - p.A, q.B - p.B)), (q, (p.A - q.A, p.B - q.B)) })
            {
                if (!ways.TryGetValue(n, out var l)) ways[n] = l = new();
                l.Add((d.Item1, d.Item2, k));
            }
        }
        for (int a = m0; a < m1; a++) Link((a, 0), (a + 1, 0), UnderKind.Sewer);
        const int Flat = 6;
        var left = s.Streets.Where(t => !(t.Along && t.B == 0 && t.A >= m0 && t.A < m1))
            .OrderBy(t => t.Along ? Math.Abs(t.B) : Math.Min(Math.Abs(t.B), Math.Abs(t.B + 1))).ThenBy(t => Math.Abs(t.A)).ThenBy(t => t.A).ThenBy(t => t.B).ThenBy(t => t.Along).ToList();
        for (bool more = true; more;)
        {
            more = false;
            foreach (bool closing in new[] { false, true })
                foreach (var t in left.ToList())
                {
                    (int A, int B) p = (t.A, t.B), q = t.Along ? (t.A + 1, t.B) : (t.A, t.B + 1);
                    bool hp = level.ContainsKey(p), hq = level.ContainsKey(q);
                    if (closing ? !(hp && hq) : hp == hq) continue;
                    left.Remove(t);
                    more = true;
                    var (from, to) = hq && !hp ? (q, p) : (p, q);
                    int da = to.A - from.A, db = to.B - from.B, n = (da != 0 ? s.PitchA : s.PitchU) + 1;
                    int fa = from.A * s.PitchA, fu = from.B * s.PitchU;
                    int DeckAt(int i) => Deck(fa + da * i, fu + db * i);
                    int[] floors;
                    UnderKind kind;
                    if (!closing)
                    {
                        floors = Track(n, i => DeckAt(i) - Cover, i => i <= ServicePassage + 2 || i >= n - 10, level[from]);
                        level[to] = floors[^1];
                        kind = UnderKind.Sewer;
                    }
                    else
                    {
                        int y0 = level[from], y1 = level[to];
                        if (Math.Abs(y1 - y0) > n - 1 - 2 * Flat) continue;
                        floors = new int[n];
                        for (int i = 0; i < n; i++)
                            floors[i] = y0 + (int)MathF.Round((y1 - y0) * Math.Clamp((i - Flat) / (float)(n - 1 - 2 * Flat), 0f, 1f));
                        // Between its joins it keeps under the ground, however the street above goes.
                        for (int i = Flat; i < n - Flat; i++) floors[i] = Math.Min(floors[i], DeckAt(i) - DrainHeight - 2);
                        for (int pass = 0; pass < 2; pass++)
                        {
                            for (int i = Flat; i <= n - 1 - Flat; i++) floors[i] = Math.Min(floors[i], floors[i - 1] + 1);
                            for (int i = n - 1 - Flat; i >= Flat; i--) floors[i] = Math.Min(floors[i], floors[i + 1] + 1);
                        }
                        kind = UnderKind.Drain;
                        if (years.Chance(s.Ruin.Wear * 0.5f))
                        {
                            int i = n / 2;
                            var (x0, z0) = s.At(fa + da * i, fu + db * i);
                            var (x1, z1) = s.At(fa + da * (i + 1), fu + db * (i + 1));
                            var (dx, dz) = s.At(da, db);
                            (dx, dz) = (dx - s.X, dz - s.Z);
                            plan.Collapses.Add(new UnderCollapse(x0, floors[i], z0, dx, dz, DrainHalf, DrainHeight));
                            plan.Collapses.Add(new UnderCollapse(x1, floors[i + 1], z1, -dx, -dz, DrainHalf, DrainHeight));
                        }
                    }
                    var start = s.At(fa, fu);
                    var (ux, uz) = s.At(da, db);
                    bool sewer = kind == UnderKind.Sewer;
                    plan.Runs.Add(new UnderRun
                    {
                        Kind = kind, X = start.X, Z = start.Z, DirX = ux - s.X, DirZ = uz - s.Z, Floors = floors,
                        HalfWidth = sewer ? SewerHalf : DrainHalf, Height = sewer ? SewerHeight : DrainHeight, Arched = true,
                    });
                    Link(from, to, kind);
                }
        }
        // A chamber where streets meet: a junction's under sewers, a drain's smaller where a drain joins.
        foreach (var (node, ks) in ways.OrderBy(l => l.Key.A).ThenBy(l => l.Key.B))
        {
            if (ks.Count < 2) continue;
            bool drain = ks.Any(k => k.Kind == UnderKind.Drain);
            AddJunction(plan, s, node.A * s.PitchA, node.B * s.PitchU, level[node], UnderSpaceKind.Junction, drain ? UnderKind.Drain : UnderKind.Sewer,
                drain ? 3 : JunctionHalf, drain ? 4 : JunctionHeight, Floods());
        }

        // A couple of manholes, off the carriageway on the footpath, each up a short side passage from the main sewer.
        foreach (var (along, side) in Manholes(s))
        {
            int y = Main(along);
            var from = s.At(along, 0);
            var flat = new int[ManholeAcross + 2];
            Array.Fill(flat, y);
            plan.Runs.Add(new UnderRun { Kind = UnderKind.Sewer, X = from.X, Z = from.Z, DirX = -s.AlongZ * side, DirZ = s.AlongX * side, Floors = flat, HalfWidth = 1, Height = 3 });
            var (mx, mz) = s.At(along, side * ManholeAcross);
            plan.Shafts.Add(new UnderShaft { Network = UnderKind.Sewer, Foot = new Int3(mx, y, mz), TopY = (int)MathF.Round(s.Ground(mx, mz)), SkyFrom = (int)MathF.Round(Low(mx, mz, 1)) - 1, Facing = Dir.East });
        }

        // The sump: the lowest node at the edge of the streets, where it all gathers; the outfall pipe leaves from it, outward, by a side no street takes.
        var ends = new List<(int A, int B, int Y, List<(int DA, int DB)> Out)>();
        foreach (var (node, y) in level.OrderBy(l => l.Key.A).ThenBy(l => l.Key.B))
        {
            var outs = new[] { (0, 1), (0, -1), (1, 0), (-1, 0) }
                .Where(d => node.A * s.PitchA * d.Item1 + node.B * s.PitchU * d.Item2 > 0 && !ways[node].Any(k => (k.DA, k.DB) == d)).ToList();
            if (outs.Count > 0) ends.Add((node.A, node.B, y, outs));
        }
        if (ends.Count > 0)
        {
            var sump = ends.OrderBy(e => e.Y).ThenBy(e => e.A * s.PitchA).ThenBy(e => e.B * s.PitchU).First();
            AddJunction(plan, s, sump.A * s.PitchA, sump.B * s.PitchU, sump.Y, UnderSpaceKind.Sump, UnderKind.Sewer, SumpHalf, SumpHeight, true);
            var sumpAt = s.At(sump.A * s.PitchA, sump.B * s.PitchU);
            plan.Sump = new Int3(sumpAt.X, sump.Y, sumpAt.Z);
            AddOutfall(plan, s, plan.Sump, sump.Out.Select(o => { var (x, z) = s.At(o.DA, o.DB); return (x - s.X, z - s.Z); }).ToList(), Low);
        }

        // The service gallery beside the main sewer on worlds that ran one, from the first node with a street off it on the back to the last, opening into each chamber.
        int back = s.BackSide;
        var crossed = Enumerable.Range(m0, m1 - m0 + 1).Where(a => s.Streets.Contains(back > 0 ? (a, 0, false) : (a, -1, false))).ToList();
        if (s.Tech != TechLevel.Low && crossed.Count >= 2)
        {
            int g0 = crossed[0] * s.PitchA, g1 = crossed[^1] * s.PitchA;
            int[] floors = Enumerable.Range(g0, g1 - g0 + 1).Select(Main).ToArray();
            var g = s.At(g0, back * GalleryAcross);
            plan.Runs.Add(new UnderRun { Kind = UnderKind.Service, X = g.X, Z = g.Z, DirX = s.AlongX, DirZ = s.AlongZ, Floors = floors, HalfWidth = 1, Height = 3 });
        }

        // The metro, where the world's builders had one.
        if (s.Metro) AddMetro(plan, s, main, a0, a1, Low);
        return plan;
    }

    /// <summary>
    /// A walk level along a run: as near a wanted level as the steps allow, a metre at a time, a ramp at
    /// most every other metre and none where it must stay level. It looks ahead and behind, keeping
    /// under the lowest level wanted nearby, so a run that can't follow a steep street stays in the ground.
    /// </summary>
    static int[] Track(int n, Func<int, int> want, Func<int, bool> level, int? start = null)
    {
        const int Look = 16;
        var raw = new int[n];
        for (int i = 0; i < n; i++) raw[i] = want(i);
        int Low(int i)
        {
            int lo = int.MaxValue;
            for (int k = Math.Max(0, i - Look); k <= Math.Min(n - 1, i + Look); k++) lo = Math.Min(lo, raw[k]);
            return lo;
        }
        var o = new int[n];
        int y = start ?? Low(0), since = 9;
        for (int i = 0; i < n; i++)
        {
            since++;
            if (since >= 2 && !level(i) && (i == 0 || !level(i - 1)))
            {
                int t = Low(i);
                if (t > y) { y++; since = 0; }
                else if (t < y) { y--; since = 0; }
            }
            o[i] = y;
        }
        return o;
    }

    /// <summary>A bore keeps its cover where the lowest ground over it (and its lining) stands two metres over its top open cell.</summary>
    static bool Covered(Func<int, int, int, float> low, int x, int z, int half, int y, int height) => low(x, z, half + 1) >= y + height + 1;

    static void AddJunction(UnderPlan plan, UnderSite s, int along, int across, int y, UnderSpaceKind kind, UnderKind network, int half, int height, bool flooded)
    {
        var (x, z) = s.At(along, across);
        plan.Rooms.Add(new UnderRoom { Kind = kind, Network = network, Min = new Int3(x - half, y, z - half), Max = new Int3(x + half, y + height - 1, z + half), Flooded = flooded });
    }

    static Dir FacingOf(int dx, int dz) => dx > 0 ? Dir.East : dx < 0 ? Dir.West : dz > 0 ? Dir.South : Dir.North;

    /// <summary>
    /// The drainage pipe: leaves the sump, by one of the ways out of town no street takes, the shortest way that the ground falls
    /// away to it, and comes out there through a culvert's headwall. If no way fits, it ends in a fall of rock.
    /// </summary>
    static void AddOutfall(UnderPlan plan, UnderSite s, Int3 sump, List<(int DX, int DZ)> outs, Func<int, int, int, float> low)
    {
        (int Len, int DirX, int DirZ, int X, int Z)? best = null;
        int sx = sump.X, sz = sump.Z;
        foreach (var (dx, dz) in outs)
        {
            for (int d = SumpHalf + 4; d <= OutfallReach; d++)
            {
                int cx = sx + dx * d, cz = sz + dz * d, y = sump.Y - 1 - d / OutfallFall;
                // It keeps out of every other bore, its lining and theirs apart: never down a drain's own line.
                if (y < 1 || s.Avoid(cx, cz) || plan.Runs.Any(r => r.Holds(cx, cz, UnderOutfall.Mouth + 1))) break;
                // Under the bank the pipe has its cover; where that gives out, the headwall stands at the last column that had it,
                // if the ground it lays in front is clear.
                if (Covered(low, cx, cz, UnderOutfall.Mouth, y, UnderOutfall.Height)) continue;
                int len = d - 1;
                if (len >= SumpHalf + 12 && (best == null || len < best.Value.Len) && Clear(s, cx - dx, cz - dz, dx, dz)) best = (len, dx, dz, cx - dx, cz - dz);
                break;
            }
        }
        if (best == null)
        {
            // Nowhere to go: a short stub, the first way out, as far as it keeps its cover, that ends where the roof came in.
            var (dx, dz) = outs[0];
            int n = SumpHalf + 1;
            while (n < SumpHalf + 24 && Covered(low, sx + dx * n, sz + dz * n, UnderOutfall.Mouth, sump.Y, UnderOutfall.Height)) n++;
            var stub = new int[n];
            Array.Fill(stub, sump.Y);
            plan.Runs.Add(new UnderRun { Kind = UnderKind.Drain, X = sx, Z = sz, DirX = dx, DirZ = dz, Floors = stub, HalfWidth = UnderOutfall.Mouth, Height = UnderOutfall.Height, Arched = true });
            plan.Collapses.Add(new UnderCollapse(sx + dx * (n - 1), sump.Y, sz + dz * (n - 1), dx, dz, UnderOutfall.Mouth, UnderOutfall.Height));
            return;
        }
        var b = best.Value;
        var floors = new int[b.Len + 1];
        for (int i = 0; i <= b.Len; i++) floors[i] = sump.Y - (i <= SumpHalf ? 0 : 1 + i / OutfallFall);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Drain, X = sx, Z = sz, DirX = b.DirX, DirZ = b.DirZ, Floors = floors, HalfWidth = UnderOutfall.Mouth, Height = UnderOutfall.Height, Arched = true });
        plan.Outfalls.Add(new UnderOutfall { X = b.X, Z = b.Z, DirX = b.DirX, DirZ = b.DirZ, Y = floors[^1] });
    }

    /// <summary>Whether the ground a culvert lays in front of its headwall at x, z, facing dx, dz, is clear, looked at every two metres.</summary>
    static bool Clear(UnderSite s, int x, int z, int dx, int dz)
    {
        const int Far = UnderOutfall.Out + UnderOutfall.Laid + UnderOutfall.Blend, Side = UnderOutfall.Laid + UnderOutfall.Blend;
        for (int a = 1; a <= Far; a += 2)
            for (int w = -Side; w <= Side; w += 2)
                if (s.Avoid(x + dx * a - dz * w, z + dz * a + dx * w)) return false;
        return true;
    }

    /// <summary>
    /// A station under the main street and its running tunnels, deep enough to pass under the sewers.
    /// Stairs come down beside the street to a doorway in the hall's wall; a service shaft joins it to
    /// the sewers; both tunnels run out until the sewers come too low, their cover gives out or they are
    /// past the town, and end where their roofs came in.
    /// </summary>
    static void AddMetro(UnderPlan plan, UnderSite s, int[] main, int a0, int a1, Func<int, int, int, float> low)
    {
        const int Half = 30, Under = UnderStation.Height + 4;
        int MainAt(int along) => main[Math.Clamp(along - a0, 0, main.Length - 1)];
        int y = int.MaxValue;
        for (int a = -Half - 2; a <= Half + 2; a++) y = Math.Min(y, MainAt(a) - Under);
        var c = s.At(0, 0);
        plan.Stations.Add(new UnderStation { X = c.X, Z = c.Z, DirX = s.AlongX, DirZ = s.AlongZ, Y = y, HalfLength = Half });

        // Running tunnels, one a track, from each end of the hall on out of town.
        foreach (int dir in new[] { -1, 1 })
            foreach (int track in new[] { -1, 1 })
            {
                var (ax, az) = s.At(dir * Half, track * UnderStation.Track);
                int n = 0;
                int reach = (dir > 0 ? a1 : -a0) + 60 - Half + (dir * track > 0 ? 12 : 0);
                while (n < reach && MainAt(dir * (Half + n)) >= y + 7)
                {
                    var (tx, tz) = s.At(dir * (Half + n), track * UnderStation.Track);
                    if (!Covered(low, tx, tz, 2, y, 5)) break;
                    n++;
                }
                if (n < 8) continue;
                var floors = new int[n];
                Array.Fill(floors, y);
                plan.Runs.Add(new UnderRun { Kind = UnderKind.Metro, X = ax, Z = az, DirX = s.AlongX * dir, DirZ = s.AlongZ * dir, Floors = floors, HalfWidth = 2, Height = 5, Arched = true, Track = true });
                plan.Collapses.Add(new UnderCollapse(ax + s.AlongX * dir * (n - 1), y, az + s.AlongZ * dir * (n - 1), s.AlongX * dir, s.AlongZ * dir, 2, 5));
            }

        // The stairs: down beside the street on the side away from the gallery, between the crossings,
        // to a level passage and a doorway in the hall's wall onto the track bed.
        int side = -s.BackSide, u = side * EntranceAcross;
        int TopAlong = -s.PitchA + 5;
        int topY = (int)MathF.Round(s.Ground(s.At(TopAlong, u).X, s.At(TopAlong, u).Z));
        int flight = topY - y;
        var top = s.At(TopAlong, u);
        plan.Stairs.Add(new UnderStairs { X = top.X, Z = top.Z, Down = FacingOf(s.AlongX, s.AlongZ), TopY = topY, FootY = y, HalfWidth = 1 });
        int foot = TopAlong + flight, door = Math.Clamp(foot + 3, -Half + 4, Half - 4);
        if (door <= foot + 1) door = foot + 2;
        var from = s.At(foot, u);
        var level = new int[door - foot + 2];
        Array.Fill(level, y);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Metro, X = from.X, Z = from.Z, DirX = s.AlongX, DirZ = s.AlongZ, Floors = level, HalfWidth = 1, Height = 3 });
        var at = s.At(door, u);
        var through = new int[EntranceAcross - UnderStation.HalfSpan + 1];
        Array.Fill(through, y);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Metro, X = at.X, Z = at.Z, DirX = s.AlongZ * side, DirZ = -s.AlongX * side, Floors = through, HalfWidth = 1, Height = 3 });

        // The service shaft: a passage off the middle crossing's cross sewer, a ladder down, a doorway into the hall.
        const int Along = 7;
        int b = s.BackSide;
        UnderRun arm = plan.Runs.First(r => r.Kind == UnderKind.Sewer && r.DirX == -s.AlongZ * b && r.DirZ == s.AlongX * b && r.X == c.X && r.Z == c.Z);
        int passageY = arm.Floors[ServicePassage];
        var start = s.At(0, b * ServicePassage);
        var stub = new int[Along + 1];
        Array.Fill(stub, passageY);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Service, X = start.X, Z = start.Z, DirX = s.AlongX, DirZ = s.AlongZ, Floors = stub, HalfWidth = 1, Height = 3, Arched = true });
        var shaftFoot = s.At(Along, b * ServicePassage);
        var into = new int[ServicePassage - UnderStation.HalfSpan + 1];
        Array.Fill(into, y);
        plan.Runs.Add(new UnderRun { Kind = UnderKind.Service, X = shaftFoot.X, Z = shaftFoot.Z, DirX = s.AlongZ * b, DirZ = -s.AlongX * b, Floors = into, HalfWidth = 1, Height = 3 });
        plan.Shafts.Add(new UnderShaft { Network = UnderKind.Service, Foot = new Int3(shaftFoot.X, y, shaftFoot.Z), TopY = passageY, Facing = Dir.East, ToSurface = false });
    }

    // ---- building ---------------------------------------------------------------------------

    static (Material Mat, Rgb Wall, Rgb Floor, Rgb Roof) Lining(UnderKind k, TechLevel t) => (k, t) switch
    {
        (UnderKind.Sewer or UnderKind.Drain, TechLevel.Low) => (Material.Ceramic, new Rgb(0x6e, 0x44, 0x36), new Rgb(0x4a, 0x38, 0x30), new Rgb(0x62, 0x3e, 0x32)),
        (UnderKind.Sewer or UnderKind.Drain, TechLevel.High) => (Material.Alloy, new Rgb(0x7a, 0x82, 0x86), new Rgb(0x56, 0x5c, 0x60), new Rgb(0x70, 0x78, 0x7c)),
        (UnderKind.Sewer or UnderKind.Drain, _) => (Material.Concrete, new Rgb(0x72, 0x72, 0x6a), new Rgb(0x56, 0x56, 0x50), new Rgb(0x68, 0x68, 0x62)),
        (UnderKind.Metro, TechLevel.High) => (Material.Alloy, new Rgb(0xa0, 0xaa, 0xb0), new Rgb(0x70, 0x76, 0x7a), new Rgb(0x96, 0xa0, 0xa6)),
        (UnderKind.Metro, _) => (Material.Concrete, new Rgb(0x86, 0x86, 0x7e), new Rgb(0x60, 0x60, 0x5a), new Rgb(0x7a, 0x7a, 0x72)),
        (_, TechLevel.High) => (Material.Alloy, new Rgb(0x88, 0x90, 0x96), new Rgb(0x60, 0x66, 0x6a), new Rgb(0x80, 0x88, 0x8e)),
        _ => (Material.Concrete, new Rgb(0x7a, 0x7a, 0x72), new Rgb(0x5c, 0x5c, 0x56), new Rgb(0x72, 0x72, 0x6a)),
    };

    sealed class B
    {
        public readonly UnderBuilt U;
        public readonly Dictionary<Int3, UnderKind> Owner = new();
        public B(UnderBuilt u) => U = u;
        public void Open(Int3 p, UnderKind k)
        {
            if (U.Open.Add(p)) Owner[p] = k;
        }
    }

    /// <param name="plan">What to build.</param>
    /// <param name="ground">The ground's height, if known: lining that stands clear of it (a sewer crossing a gully) gets open air round it, so it's drawn.</param>
    public static UnderBuilt Build(UnderPlan plan, Func<int, int, float>? ground = null)
    {
        var u = new UnderBuilt(plan);
        var b = new B(u);
        foreach (UnderRun r in plan.Runs) CarveRun(b, r);
        foreach (UnderRoom r in plan.Rooms)
            for (int y = r.Min.Y; y <= r.Max.Y; y++)
                for (int z = r.Min.Z; z <= r.Max.Z; z++)
                    for (int x = r.Min.X; x <= r.Max.X; x++)
                        b.Open(new Int3(x, y, z), r.Network);
        foreach (UnderStation s in plan.Stations) CarveStation(b, s);
        foreach (UnderStairs s in plan.Stairs) CarveStairs(b, s);
        foreach (UnderShaft s in plan.Shafts) CarveShaft(b, s);
        foreach (UnderOutfall o in plan.Outfalls) CarveOutfall(b, o);
        Line(b);
        Arch(b, plan.Runs.Where(r => r.Arched));
        foreach (UnderRun r in plan.Runs) DressRun(b, r);
        foreach (UnderRoom r in plan.Rooms) DressRoom(b, r);
        foreach (UnderStation s in plan.Stations) DressStation(b, s);
        foreach (UnderStairs s in plan.Stairs) DressStairs(b, s);
        foreach (UnderShaft s in plan.Shafts) DressShaft(b, s);
        foreach (UnderOutfall o in plan.Outfalls) DressOutfall(b, o);
        foreach (UnderCollapse c in plan.Collapses) DressCollapse(b, c);
        Stain(u);
        if (ground != null) Exposed(u, ground);
        Spaces(u);
        Bounds(u);
        return u;
    }

    /// <summary>Marks the air round any lining that stands above the ground, so the mesher draws its outside.</summary>
    static void Exposed(UnderBuilt u, Func<int, int, float> ground)
    {
        var heights = new Dictionary<(int, int), float>();
        float At(int x, int z)
        {
            if (!heights.TryGetValue((x, z), out float g)) heights[(x, z)] = g = ground(x, z);
            return g;
        }
        foreach (Int3 c in u.Blocks.Keys.ToList())
        {
            if (u.Open.Contains(c)) continue;
            foreach (Dir d in Dirs.All)
            {
                Int3 n = c + d.Vec();
                if (n.Y >= At(n.X, n.Z) && !u.Open.Contains(n) && !u.Blocks.ContainsKey(n)) u.Daylight.Add(n);
            }
        }
    }

    static void Bounds(UnderBuilt u)
    {
        Int3 lo = new(int.MaxValue, int.MaxValue, int.MaxValue), hi = new(int.MinValue, int.MinValue, int.MinValue);
        foreach (Int3 c in u.Occupied)
        {
            lo = Int3.Min(lo, c);
            hi = Int3.Max(hi, c);
        }
        u.Min = lo;
        u.Max = hi;
    }

    static (int X, int Z) Across(UnderRun r) => (Math.Abs(r.DirZ), Math.Abs(r.DirX));

    static void CarveRun(B b, UnderRun r)
    {
        var (lx, lz) = Across(r);
        for (int i = 0; i < r.Length; i++)
        {
            var (x, z) = r.Column(i);
            int y = r.Floors[i];
            for (int w = -r.HalfWidth; w <= r.HalfWidth; w++)
                for (int v = 0; v < r.Height; v++)
                {
                    if (r.Arched && v == r.Height - 1 && Math.Abs(w) == r.HalfWidth) continue;
                    b.Open(new Int3(x + lx * w, y + v, z + lz * w), r.Kind);
                }
        }
    }

    static void CarveStation(B b, UnderStation s)
    {
        int lx = Math.Abs(s.DirZ), lz = Math.Abs(s.DirX);
        for (int a = -s.HalfLength; a <= s.HalfLength; a++)
            for (int w = -UnderStation.HalfSpan; w <= UnderStation.HalfSpan; w++)
                for (int v = 0; v < UnderStation.Height; v++)
                    b.Open(new Int3(s.X + s.DirX * a + lx * w, s.Y + v, s.Z + s.DirZ * a + lz * w), UnderKind.Metro);
    }

    static void CarveStairs(B b, UnderStairs s)
    {
        Int3 d = s.Down.Vec();
        int lx = Math.Abs(d.Z), lz = Math.Abs(d.X);
        int n = s.TopY - s.FootY;
        // A tread a metre down each metre on, its head clear; the landing at the foot.
        for (int k = 0; k <= n + 1; k++)
            for (int w = -s.HalfWidth; w <= s.HalfWidth; w++)
            {
                int feet = Math.Max(s.FootY, s.TopY - 1 - k);
                for (int v = 0; v < 4; v++)
                {
                    Int3 c = new(s.X + d.X * k + lx * w, feet + v, s.Z + d.Z * k + lz * w);
                    if (c.Y < s.TopY) b.Open(c, UnderKind.Metro);
                    // The flight's top metre is in the open as much as the air over it.
                    if (c.Y >= s.TopY - 1) b.U.Daylight.Add(c);
                }
            }
        // Open air round the head of the flight, so what stands there is seen, and the approach clear.
        for (int k = -4; k <= 4; k++)
            for (int w = -s.HalfWidth - 3; w <= s.HalfWidth + 3; w++)
                for (int v = 0; v < 3; v++)
                    b.U.Daylight.Add(new Int3(s.X + d.X * k + lx * w, s.TopY + v, s.Z + d.Z * k + lz * w));
    }

    static void CarveShaft(B b, UnderShaft s)
    {
        for (int y = s.Foot.Y; y < s.TopY; y++)
            for (int dz = 0; dz < 2; dz++)
                for (int dx = 0; dx < 2; dx++)
                    b.Open(new Int3(s.Foot.X + dx, y, s.Foot.Z + dz), s.Network);
        if (!s.ToSurface) return;
        // Its top, as far down as the ground round it doesn't cover, is in the open.
        for (int y = s.SkyFrom; y < s.TopY; y++)
            for (int dz = 0; dz < 2; dz++)
                for (int dx = 0; dx < 2; dx++)
                    b.U.Daylight.Add(new Int3(s.Foot.X + dx, y, s.Foot.Z + dz));
        // The hole in the street and the air over it: you step off onto the ground beside it.
        for (int v = 0; v < 3; v++)
            for (int dz = -1; dz <= 2; dz++)
                for (int dx = -1; dx <= 2; dx++)
                    b.U.Daylight.Add(new Int3(s.Foot.X + dx, s.TopY + v, s.Foot.Z + dz));
    }

    static void CarveOutfall(B b, UnderOutfall o)
    {
        // The cut in front of the headwall, open to the sky out to the ground it lays: a slab with wing walls either side.
        int lx = Math.Abs(o.DirZ), lz = Math.Abs(o.DirX);
        for (int a = 1; a <= UnderOutfall.Blend; a++)
            for (int w = -UnderOutfall.Wall - 1; w <= UnderOutfall.Wall + 1; w++)
                for (int v = 0; v < UnderOutfall.Height + 6; v++)
                    b.U.Daylight.Add(new Int3(o.X + o.DirX * a + lx * w, o.Y + v, o.Z + o.DirZ * a + lz * w));
        // The air over the headwall, so its top shows.
        for (int a = -1; a <= 0; a++)
            for (int w = -UnderOutfall.Wall - 1; w <= UnderOutfall.Wall + 1; w++)
                for (int v = UnderOutfall.Height + 3; v < UnderOutfall.Height + 5; v++)
                    b.U.Daylight.Add(new Int3(o.X + o.DirX * a + lx * w, o.Y + v, o.Z + o.DirZ * a + lz * w));
    }

    /// <summary>A one-block skin of wall, floor and roof round every open cell, its corners sealed.</summary>
    static void Line(B b)
    {
        UnderBuilt u = b.U;
        void Put(Int3 n, UnderKind k, Role role)
        {
            if (u.Open.Contains(n) || u.Daylight.Contains(n) || u.Blocks.ContainsKey(n)) return;
            var (mat, wall, floor, roof) = Lining(k, u.Plan.Tech);
            Rgb col = role switch { Role.Floor => floor, Role.Roof => roof, _ => wall };
            // Courses of brick or the shutter lines of poured concrete, and a century of damp.
            float course = 0.92f + 0.1f * ((n.Y + ((n.X + n.Z) & 1) * (mat == Material.Ceramic ? 1 : 0)) & 1) + 0.03f * (Hash.Of(71, n.X, n.Y, n.Z) % 4);
            u.Blocks[n] = new Block(BlockType.Cube, mat, col.Scale(course), role);
        }
        // Floors and roofs first, so a corner cell takes the role of what it mostly is.
        foreach (Int3 p in u.Open.ToList())
        {
            UnderKind k = b.Owner[p];
            Put(p + Int3.Down, k, Role.Floor);
            Put(p + Int3.Up, k, Role.Roof);
        }
        foreach (Int3 p in u.Open.ToList())
        {
            UnderKind k = b.Owner[p];
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (dx != 0 || dy != 0 || dz != 0)
                            Put(p + new Int3(dx, dy, dz), k, Role.Wall);
        }
    }

    /// <summary>
    /// Arched bores' top corners as slopes, not square steps: each corner of the lining turned into a hung chamfer (its full
    /// height at the wall), so the section reads as the round pipe or the vault it is, in planes the mesher draws and collides as built.
    /// A slope only stands against solid wall that stays solid: where another bore crosses or meets it, or its back is another
    /// bore's corner turning to a slope, the corner stays a square one. Every bore's corners are weighed on the lining before any turns.
    /// </summary>
    static void Arch(B b, IEnumerable<UnderRun> runs)
    {
        var corners = new Dictionary<Int3, Dir>();
        foreach (UnderRun r in runs)
        {
            var (lx, lz) = Across(r);
            for (int i = 0; i < r.Length; i++)
            {
                var (x, z) = r.Column(i);
                foreach (int side in new[] { -1, 1 })
                {
                    Int3 c = new(x + lx * side * r.HalfWidth, r.Floors[i] + r.Height - 1, z + lz * side * r.HalfWidth);
                    if (b.U.Open.Contains(c) || !b.U.Blocks.TryGetValue(c, out Block old) || old.Type != BlockType.Cube) continue;
                    Dir out_ = FacingOf(lx * side, lz * side);
                    if (b.U.Open.Contains(c + out_.Vec()) || !b.U.Blocks.TryGetValue(c + out_.Vec(), out Block back) || back.Type != BlockType.Cube) continue;
                    corners[c] = out_;
                }
            }
        }
        foreach (var (c, facing) in corners)
        {
            if (corners.ContainsKey(c + facing.Vec())) continue;
            Block old = b.U.Blocks[c];
            old.Type = BlockType.Chamfer;
            old.Facing = facing;
            b.U.Blocks[c] = old;
        }
    }

    /// <summary>
    /// A century of damp on the lining of a sewer or a drain: the course at the water's edge gone dark and green, streaks down the
    /// walls from the joints above, and a pale bloom of salts here and there. Colour only, and a pure function of the cell.
    /// </summary>
    static void Stain(UnderBuilt u)
    {
        // Each block at the water's edge darkens once, however much water it touches (a floor under a flooded chamber went black).
        var wet = new HashSet<Int3>();
        foreach (Int3 p in u.Water)
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        Int3 c = new(p.X + dx, p.Y + dy, p.Z + dz);
                        if (!u.Blocks.TryGetValue(c, out Block b) || b.Type is not (BlockType.Cube or BlockType.Chamfer) || b.Role == Role.Floor && dy >= 0 || !wet.Add(c)) continue;
                        b.Color = new Rgb((byte)(b.Color.R * 0.62f), (byte)(b.Color.G * 0.74f), (byte)(b.Color.B * 0.56f));
                        u.Blocks[c] = b;
                    }
        foreach (var (c, b0) in u.Blocks.ToList())
        {
            if (b0.Type is not (BlockType.Cube or BlockType.Chamfer) || b0.Role is not (Role.Wall or Role.Roof) || b0.Material is Material.Alloy) continue;
            uint h = (uint)Hash.Of(87, c.X, c.Y, c.Z);
            Block b = b0;
            // A streak runs down a few metres of wall from a joint; salts bloom pale.
            if (h % 11 == 0 || Hash.Of(89, c.X, 0, c.Z) % 9 == 0 && c.Y % 5 != 0) b.Color = b.Color.Scale(0.8f);
            else if (h % 29 == 1) b.Color = b.Color.Lerp(new Rgb(0xc4, 0xc0, 0xb0), 0.35f);
            else continue;
            u.Blocks[c] = b;
        }
    }
    /// <summary>Water standing in a channel's floor: a surface over the cell (<see cref="UnderBuilt.Water"/>), never a block.</summary>
    static void Water(UnderBuilt u, Int3 p, UnderKind k)
    {
        if (!u.Blocks.ContainsKey(p)) u.Water.Add(p);
    }

    static void DressRun(B b, UnderRun r)
    {
        UnderBuilt u = b.U;
        var (lx, lz) = Across(r);
        Dir forward = FacingOf(r.DirX, r.DirZ);
        // Ramps at every step in the floor: rising toward whichever column is higher.
        var rampAt = new HashSet<int>();
        for (int i = 0; i + 1 < r.Length; i++)
        {
            int up = r.Floors[i + 1] - r.Floors[i];
            if (up == 0) continue;
            int col = up > 0 ? i : i + 1;
            int y = Math.Min(r.Floors[i], r.Floors[i + 1]);
            Dir rises = up > 0 ? forward : forward.Opposite();
            rampAt.Add(col);
            var (x, z) = r.Column(col);
            var (mat, _, floor, _) = Lining(r.Kind, u.Plan.Tech);
            for (int w = -r.HalfWidth; w <= r.HalfWidth; w++)
            {
                Int3 c = new(x + lx * w, y, z + lz * w);
                if (u.Open.Contains(c) && !u.Blocks.ContainsKey(c))
                    u.Blocks[c] = new Block(BlockType.Ramp, mat, floor.Scale(1.05f), Role.Traverse, rises);
            }
        }
        // Water along the invert, over the whole floor at the low points of a run; ribs and props.
        for (int i = 0; i < r.Length; i++)
        {
            if (rampAt.Contains(i)) continue;
            var (x, z) = r.Column(i);
            int y = r.Floors[i];
            bool low = r.Kind is UnderKind.Sewer or UnderKind.Drain && LowPoint(r, i);
            for (int w = -r.HalfWidth; w <= r.HalfWidth; w++)
            {
                Int3 c = new(x + lx * w, y, z + lz * w);
                if (!u.Open.Contains(c) || u.Blocks.ContainsKey(c)) continue;
                uint h = (uint)Hash.Of(73, c.X, c.Y, c.Z);
                if (r.Kind is UnderKind.Sewer or UnderKind.Drain)
                {
                    if (w == 0 || low || (Math.Abs(w) == 1 && h % 3 == 0)) Water(u, c, r.Kind);
                    else if (h % 37 == 0) u.Blocks[c] = new Block(BlockType.Scatter, Material.Scrap, new Rgb(0x4a, 0x42, 0x38), Role.Debris);
                    else if (Math.Abs(w) == r.HalfWidth && h % 29 == 0) u.Blocks[c] = new Block(BlockType.Rubble, Material.Concrete, new Rgb(0x56, 0x50, 0x48), Role.Debris);
                }
                else if (r.Track) DressTrackCell(u, c, w);
                else if (h % 31 == 0) u.Blocks[c] = new Block(BlockType.Scatter, Material.Scrap, new Rgb(0x50, 0x4a, 0x40), Role.Debris);
            }
            if (r.Track && u.Plan.Tech == TechLevel.High)
            {
                // A maglev tube: the guideway beam down the middle, a walkway either side of it.
                Int3 c = new(x, y, z);
                if (u.Open.Contains(c)) u.Blocks[c] = new Block(BlockType.Cube, Material.Alloy, new Rgb(0x6c, 0x74, 0x7a), Role.Floor);
            }
            // A rib every few metres, a brick ring or a cast segment joint; a cable tray or pipes in the gallery.
            if (i % 6 == 3 && r.Kind != UnderKind.Service) Ring(u, r, x, z, y, lx, lz);
            if (r.Kind == UnderKind.Service && r.HalfWidth == 1)
            {
                Int3 tray = new(x + lx * 1, y + 2, z + lz * 1);
                if (u.Open.Contains(tray) && !u.Blocks.ContainsKey(tray) && Hash.Of(75, i / 7, 0, r.X) % 4 != 0)
                    u.Blocks[tray] = new Block(BlockType.Sign, Material.Steel, new Rgb(0x44, 0x46, 0x4a), Role.Decor, FacingOf(-lx, -lz));
                Int3 pipe = new(x - lx * 1, y + 2, z - lz * 1);
                if (u.Open.Contains(pipe) && !u.Blocks.ContainsKey(pipe))
                    u.Blocks[pipe] = new Block(BlockType.Sign, Material.Rust, new Rgb(0x6a, 0x46, 0x30), Role.Decor, FacingOf(lx, lz));
            }
        }
    }

    /// <summary>Whether a column lies at a low point of its run: nothing lower for ten metres either way.</summary>
    static bool LowPoint(UnderRun r, int i)
    {
        int y = r.Floors[i];
        int lo = Math.Max(0, i - 10), hi = Math.Min(r.Length - 1, i + 10);
        if (r.Floors[lo] <= y || r.Floors[hi] <= y) return false;
        for (int k = lo; k <= hi; k++) if (r.Floors[k] < y) return false;
        return true;
    }

    static void DressTrackCell(UnderBuilt u, Int3 c, int w)
    {
        if (u.Plan.Tech == TechLevel.High) return;
        // Rails and sleepers read from the floor beneath: rails run dark, sleepers cross them.
        Int3 f = c + Int3.Down;
        if (!u.Blocks.TryGetValue(f, out Block b) || b.Type != BlockType.Cube) return;
        bool rail = Math.Abs(w) == 1;
        bool sleeper = (c.X + c.Z) % 2 == 0;
        b.Color = rail ? new Rgb(0x3a, 0x34, 0x30) : sleeper ? new Rgb(0x3e, 0x34, 0x2a) : b.Color.Scale(0.8f);
        u.Blocks[f] = b;
    }

    static void Ring(UnderBuilt u, UnderRun r, int x, int z, int y, int lx, int lz)
    {
        for (int w = -r.HalfWidth - 1; w <= r.HalfWidth + 1; w++)
            for (int v = -1; v <= r.Height; v++)
            {
                Int3 c = new(x + lx * w, y + v, z + lz * w);
                if (u.Blocks.TryGetValue(c, out Block b) && b.Type == BlockType.Cube && !u.Open.Contains(c))
                {
                    b.Color = b.Color.Scale(0.82f);
                    u.Blocks[c] = b;
                }
            }
    }

    static void DressRoom(B b, UnderRoom r)
    {
        UnderBuilt u = b.U;
        // Four square piers in a big enough chamber, and the floor awash in a sump.
        int w = r.Max.X - r.Min.X, d = r.Max.Z - r.Min.Z;
        var (mat, wall, _, _) = Lining(r.Network, u.Plan.Tech);
        for (int z = r.Min.Z; z <= r.Max.Z; z++)
            for (int x = r.Min.X; x <= r.Max.X; x++)
            {
                Int3 c = new(x, r.Min.Y, z);
                bool edgeX = Math.Min(x - r.Min.X, r.Max.X - x) == 2, edgeZ = Math.Min(z - r.Min.Z, r.Max.Z - z) == 2;
                if (w >= 8 && d >= 8 && edgeX && edgeZ && !u.Blocks.ContainsKey(c))
                {
                    for (int y = r.Min.Y; y <= r.Max.Y; y++)
                        u.Blocks[new Int3(x, y, z)] = new Block(BlockType.Cube, mat, wall.Scale(0.95f - 0.08f * ((y - r.Min.Y) & 1)), Role.Wall);
                    continue;
                }
                if (u.Blocks.ContainsKey(c)) continue;
                uint h = (uint)Hash.Of(77, c.X, c.Y, c.Z);
                if (r.Flooded || h % 3 != 0) Water(u, c, r.Network);
            }
    }

    static void DressStation(B b, UnderStation s)
    {
        UnderBuilt u = b.U;
        int lx = Math.Abs(s.DirZ), lz = Math.Abs(s.DirX);
        var (mat, wall, floor, _) = Lining(UnderKind.Metro, u.Plan.Tech);
        Rgb tile = u.Plan.Tech == TechLevel.High ? new Rgb(0xc0, 0xc8, 0xcc) : new Rgb(0xb8, 0xb0, 0x98);
        Rgb edge = new(0xa8, 0x8a, 0x30);
        Dir forward = FacingOf(s.DirX, s.DirZ);
        Int3 At(int a, int w, int v) => new(s.X + s.DirX * a + lx * w, s.Y + v, s.Z + s.DirZ * a + lz * w);
        int top = s.HalfLength - 2;
        for (int a = -s.HalfLength; a <= s.HalfLength; a++)
        {
            // The platform: a metre above the track beds, its edges painted, ramped at each end.
            for (int w = -UnderStation.PlatformHalf; w <= UnderStation.PlatformHalf; w++)
            {
                Int3 c = At(a, w, 0);
                if (Math.Abs(a) < top)
                    u.Blocks[c] = new Block(BlockType.Cube, mat, Math.Abs(w) == UnderStation.PlatformHalf ? edge : floor.Scale(1.2f + 0.08f * ((a + w) & 1)), Role.Floor);
                else if (Math.Abs(a) == top)
                    u.Blocks[c] = new Block(BlockType.Ramp, mat, floor.Scale(1.2f), Role.Traverse, a < 0 ? forward : forward.Opposite());
            }
            // Tiled wall panels along both sides of the hall, a station's one bit of colour, blackened by age.
            foreach (int side in new[] { -1, 1 })
                for (int v = 1; v <= 3; v++)
                {
                    Int3 c = At(a, side * (UnderStation.HalfSpan + 1), v);
                    if (u.Blocks.TryGetValue(c, out Block w) && w.Type == BlockType.Cube)
                    {
                        uint h = (uint)Hash.Of(79, c.X, c.Y, c.Z);
                        w.Material = h % 5 == 0 ? mat : Material.Ceramic;
                        w.Color = h % 5 == 0 ? wall.Scale(0.8f) : tile.Scale(0.7f + 0.2f * (v == 2 ? 1 : 0) + 0.03f * (h % 4));
                        u.Blocks[c] = w;
                    }
                }
            // Rails on the track beds; piers down the platform's edge every eight metres.
            for (int w = UnderStation.PlatformHalf + 1; w <= UnderStation.HalfSpan; w++)
                foreach (int side in new[] { -1, 1 })
                    DressTrackCell(u, At(a, side * w, 0), w - UnderStation.Track);
            if (Math.Abs(a) < top - 2 && (a & 7) == 0)
                foreach (int side in new[] { -1, 1 })
                    for (int v = 1; v < UnderStation.Height; v++)
                        u.Blocks[At(a, side * (UnderStation.PlatformHalf - 1), v)] = new Block(BlockType.Cube, mat, wall.Scale(0.9f), Role.Wall);
            if (Math.Abs(a) < top - 1 && (a & 7) == 4)
                u.Blocks[At(a, 0, 1)] = new Block(BlockType.Bench, Material.Steel, new Rgb(0x5a, 0x4a, 0x3a), Role.Prop);
        }
        // A maglev's guideways on a high-tech world, and rubble where a century of damp brought the ceiling down.
        for (int a = -s.HalfLength; a <= s.HalfLength; a += 1)
            foreach (int side in new[] { -1, 1 })
            {
                Int3 c = At(a, side * UnderStation.Track, 0);
                // Stopped short of the hall's ends, so a walker can cross the beds round the platform's end.
                if (u.Plan.Tech == TechLevel.High && Math.Abs(a) < top) u.Blocks[c] = new Block(BlockType.Cube, Material.Alloy, new Rgb(0x6c, 0x74, 0x7a), Role.Floor);
                Int3 c2 = At(a, side * UnderStation.HalfSpan, 0);
                if (Hash.Of(81, c2.X, c2.Y, c2.Z) % 11 == 0 && !u.Blocks.ContainsKey(c2))
                    u.Blocks[c2] = new Block(BlockType.Rubble, Material.Concrete, wall.Scale(0.7f), Role.Debris);
            }
    }

    static void DressStairs(B b, UnderStairs s)
    {
        UnderBuilt u = b.U;
        Int3 d = s.Down.Vec();
        int lx = Math.Abs(d.Z), lz = Math.Abs(d.X);
        var (mat, wall, floor, _) = Lining(UnderKind.Metro, u.Plan.Tech);
        int n = s.TopY - s.FootY;
        // Treads: the top one's upper face level with the ground at the head of the flight.
        for (int k = 0; k < n; k++)
            for (int w = -s.HalfWidth; w <= s.HalfWidth; w++)
            {
                Int3 c = new(s.X + d.X * k + lx * w, s.TopY - 1 - k, s.Z + d.Z * k + lz * w);
                u.Blocks[c] = new Block(BlockType.Stair, mat, floor.Scale(1.1f), Role.Traverse, s.Down.Opposite());
            }
        // A low wall either side of the opening, so you see it coming.
        for (int k = 0; k <= 3; k++)
            foreach (int side in new[] { -1, 1 })
            {
                Int3 c = new(s.X + d.X * k + lx * side * (s.HalfWidth + 1), s.TopY, s.Z + d.Z * k + lz * side * (s.HalfWidth + 1));
                u.Blocks[c] = new Block(BlockType.Cube, mat, wall, Role.Wall);
            }
        u.WaysIn.Add(new Int3(s.X - d.X * 2, s.TopY, s.Z - d.Z * 2));
    }

    static void DressShaft(B b, UnderShaft s)
    {
        UnderBuilt u = b.U;
        Rgb steel = new(0x4e, 0x44, 0x3c);
        // Rungs from the foot to the top, against the wall behind the climber.
        for (int y = s.Foot.Y; y < s.TopY; y++)
            u.Blocks[new Int3(s.Foot.X, y, s.Foot.Z)] = new Block(BlockType.Ladder, Material.Steel, steel, Role.Traverse, s.Facing);
        if (!s.ToSurface) return;
        // The kerb round the hole on its two far sides, you come at it from the corner the rungs are in.
        Int3 f = new(s.Foot.X, s.TopY, s.Foot.Z);
        Rgb kerb = new(0x9a, 0x80, 0x34);
        foreach (Int3 k in new[] { new Int3(2, 0, 0), new Int3(2, 0, 1), new Int3(0, 0, 2), new Int3(1, 0, 2) })
            u.Blocks[f + k] = new Block(BlockType.Rail, Material.Steel, kerb, Role.Decor, k.X == 2 ? Dir.East : Dir.South);
        u.WaysIn.Add(f + new Int3(-1, 0, 0));
    }

    static void DressOutfall(B b, UnderOutfall o)
    {
        UnderBuilt u = b.U;
        int lx = Math.Abs(o.DirZ), lz = Math.Abs(o.DirX);
        var (mat, wall, floor, _) = Lining(UnderKind.Drain, u.Plan.Tech);
        Int3 At(int a, int w, int v) => new(o.X + o.DirX * a + lx * w, o.Y + v, o.Z + o.DirZ * a + lz * w);
        // The headwall: taller than the mouth, with a capping course.
        for (int w = -UnderOutfall.Wall; w <= UnderOutfall.Wall; w++)
            for (int v = -1; v < UnderOutfall.Height + 3; v++)
            {
                Int3 c = At(0, w, v);
                if (Math.Abs(w) <= UnderOutfall.Mouth && v >= 0 && v < UnderOutfall.Height) continue;
                u.Blocks[c] = new Block(BlockType.Cube, mat, wall.Scale(v == UnderOutfall.Height + 2 ? 1.15f : 0.95f), Role.Wall);
            }
        // The apron and its wing walls, stepping down as they run out: the floor of the whole cut, out to the ground it lays.
        for (int a = 1; a <= UnderOutfall.Blend; a++)
        {
            for (int w = -UnderOutfall.Wall; w <= UnderOutfall.Wall; w++)
            {
                Int3 c = At(a, w, -1);
                u.Blocks[c] = new Block(BlockType.Cube, mat, floor.Scale(0.9f + 0.06f * ((a + w) & 1)), Role.Floor);
                if (Math.Abs(w) <= 1 || Hash.Of(83, c.X, c.Y, c.Z) % 4 == 0) Water(u, At(a, w, 0), UnderKind.Drain);
            }
            foreach (int side in new[] { -1, 1 })
                for (int v = 0; v < UnderOutfall.Height + 2 - a / 2; v++)
                {
                    Int3 c = At(a, side * UnderOutfall.Wall, v);
                    u.Blocks[c] = new Block(BlockType.Cube, mat, wall.Scale(0.9f), Role.Wall);
                }
        }
        // What's left of the bars across the mouth: the middle ones rusted through and gone.
        foreach (int side in new[] { -1, 1 })
            for (int v = 0; v < 2; v++)
                u.Blocks[At(0, side * UnderOutfall.Mouth, v)] = new Block(BlockType.Rail, Material.Rust, new Rgb(0x5a, 0x38, 0x24), Role.Decor, FacingOf(o.DirX, o.DirZ));
        // You come to it off the ground it lays, at the cut's end.
        u.WaysIn.Add(At(UnderOutfall.Blend, 0, 0));
    }

    static void DressCollapse(B b, UnderCollapse c)
    {
        UnderBuilt u = b.U;
        int lx = Math.Abs(c.DirZ), lz = Math.Abs(c.DirX);
        var col = new Rgb(0x5a, 0x54, 0x4c);
        // A plug of fallen roof, sloping up across the last metres of the bore.
        for (int a = -3; a <= 0; a++)
            for (int w = -c.HalfWidth; w <= c.HalfWidth; w++)
                for (int v = 0; v < c.Height; v++)
                {
                    if (v > a + 3) continue;
                    Int3 p = new(c.X + c.DirX * a + lx * w, c.Y + v, c.Z + c.DirZ * a + lz * w);
                    if (u.Open.Contains(p)) u.Blocks[p] = new Block(BlockType.Rubble, Material.Rock, col.Scale(0.85f + 0.05f * (Hash.Of(85, p.X, p.Y, p.Z) % 4)), Role.Debris);
                }
    }

    // ---- spaces for creatures ----------------------------------------------------------------

    static void Spaces(UnderBuilt u)
    {
        UnderPlan plan = u.Plan;
        var list = u.Spaces;
        void Add(UnderSpaceKind kind, UnderKind net, Int3 lo, Int3 hi, bool wet) =>
            list.Add(new UnderSpace { Index = list.Count, Kind = kind, Network = net, Min = lo, Max = hi, Wet = wet });
        foreach (UnderRoom r in plan.Rooms) Add(r.Kind, r.Network, r.Min, r.Max, true);
        foreach (UnderStation s in plan.Stations)
        {
            int lx = Math.Abs(s.DirZ), lz = Math.Abs(s.DirX);
            Int3 a = new(s.X - s.DirX * s.HalfLength - lx * UnderStation.HalfSpan, s.Y, s.Z - s.DirZ * s.HalfLength - lz * UnderStation.HalfSpan);
            Int3 b = new(s.X + s.DirX * s.HalfLength + lx * UnderStation.HalfSpan, s.Y + UnderStation.Height - 1, s.Z + s.DirZ * s.HalfLength + lz * UnderStation.HalfSpan);
            Add(UnderSpaceKind.Hall, UnderKind.Metro, Int3.Min(a, b), Int3.Max(a, b), false);
        }
        // Each run, in stretches of about twenty metres.
        foreach (UnderRun r in plan.Runs)
        {
            var (lx, lz) = Across(r);
            for (int i = 0; i < r.Length; i += 20)
            {
                int j = Math.Min(r.Length - 1, i + 19);
                var (ax, az) = r.Column(i);
                var (bx, bz) = r.Column(j);
                int lo = int.MaxValue, hi = int.MinValue;
                for (int k = i; k <= j; k++) { lo = Math.Min(lo, r.Floors[k]); hi = Math.Max(hi, r.Floors[k]); }
                Int3 a = new(ax - lx * r.HalfWidth, lo, az - lz * r.HalfWidth), b = new(bx + lx * r.HalfWidth, hi + r.Height - 1, bz + lz * r.HalfWidth);
                Add(UnderSpaceKind.Tunnel, r.Kind, Int3.Min(a, b), Int3.Max(a, b), r.Kind is UnderKind.Sewer or UnderKind.Drain);
            }
        }
        foreach (UnderShaft s in plan.Shafts)
            Add(UnderSpaceKind.Shaft, s.Network, s.Foot, new Int3(s.Foot.X + 1, s.TopY - 1, s.Foot.Z + 1), false);
        foreach (UnderStairs s in plan.Stairs)
        {
            Int3 d = s.Down.Vec();
            int n = s.TopY - s.FootY;
            Int3 a = new(s.X, s.FootY, s.Z), b = new(s.X + d.X * n, s.TopY, s.Z + d.Z * n);
            Add(UnderSpaceKind.Stairs, UnderKind.Metro, Int3.Min(a, b), Int3.Max(a, b), false);
        }
        foreach (UnderOutfall o in plan.Outfalls)
        {
            Int3 at = new(o.X, o.Y, o.Z);
            Add(UnderSpaceKind.Outfall, UnderKind.Drain, at, at + new Int3(0, UnderOutfall.Height - 1, 0), true);
        }
        // Links: spaces whose boxes touch; depth: metres below the highest of the network's ways in.
        int top = plan.Shafts.Where(s => s.ToSurface).Select(s => s.TopY).DefaultIfEmpty(0).Max();
        foreach (UnderSpace s in list) s.Depth = Math.Max(0, top - s.Min.Y);
        for (int i = 0; i < list.Count; i++)
            for (int j = i + 1; j < list.Count; j++)
            {
                UnderSpace a = list[i], b = list[j];
                if (a.Max.X + 1 < b.Min.X || b.Max.X + 1 < a.Min.X || a.Max.Y + 1 < b.Min.Y || b.Max.Y + 1 < a.Min.Y || a.Max.Z + 1 < b.Min.Z || b.Max.Z + 1 < a.Min.Z) continue;
                a.Links.Add(j);
                b.Links.Add(i);
            }
    }
}
