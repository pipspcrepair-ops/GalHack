#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace PoiGenerator.Gen;

/// <summary>What a stretch of a world was for: a settlement zone (a cluster's land), or a part of one.</summary>
public enum RegionKind : byte { Town, Port, Hamlet, Industry, Farmland, Wilderness, Zone }

/// <summary>A region: where it is, how far it reaches, what it was for, and the town it belonged to.</summary>
public sealed class Region
{
    public int Index;
    public RegionKind Kind;
    public double X, Z, Radius;
    /// <summary>The town it served (its own index for a town or a port; a hamlet's or a shanty town's seat; a zone's seat), or -1.</summary>
    public int Town = -1;
}

/// <summary>
/// The street grid a town's or a hamlet's hub has (the planet lays it, InfraNetwork.TownGrid): a main street <see cref="Blocks"/> blocks of
/// <see cref="Block"/> m either side of its middle, <see cref="Off"/> m out from the hub's gate, its side streets <see cref="Arm"/> m to one side.
/// </summary>
public readonly record struct TownGridSize(int Blocks, double Arm)
{
    public const double Block = 110, Off = 34;
    /// <summary>What a street keeps round its line, m: its half-width, the margin a road keeps off a pad and one routing cell (16 m).</summary>
    public const double Kept = 24;
    /// <summary>The main street's half-length, m.</summary>
    public double Half => Blocks * Block;
    /// <summary>The farthest any of its streets reaches past its hub's own ground, m, with what they keep: what keeps clear of a planned town.</summary>
    public double Reach => Off + Math.Sqrt(Half * Half + Arm * Arm) + Kept;
    /// <summary>A region's grid: a town's three blocks a side, a hamlet's one; none for any other region.</summary>
    public static TownGridSize? Of(RegionKind kind) => kind switch { RegionKind.Town => new(3, 220), RegionKind.Hamlet => new(1, 110), _ => null };
}

/// <summary>A place the plan wants, with its reason: nothing stands anywhere without one.</summary>
public sealed class PlannedPlace
{
    public int Index;
    public string Family = "";
    /// <summary>Where it stands: where the plan put it, then, once the planet has seated it, its seated middle.</summary>
    public double X, Z;
    /// <summary>How far its ground reaches from its middle, m: a hub's street grid's, else its family's (<see cref="PoiLibrary.Reach"/>).</summary>
    public double Reach;
    public int Region = -1;
    /// <summary>What it's there for: hub, need, industry, plant, depot, farm, camp, fill or break.</summary>
    public string Role = "";
    /// <summary>The place it served, or -1.</summary>
    public int Serves = -1;
    public string Why = "";
    /// <summary>One of the share of places that break from the theme.</summary>
    public bool Breaks;
    public bool Primary;
    public Starport? Port;
    /// <summary>The seated place, once the planet has set it down (the planet's own type).</summary>
    public object? Seated;
    /// <summary>Its own draws: what is planned round it and how it is set down (its state, variant, people); planned again, it keeps them.</summary>
    public ulong Seed;
}

/// <summary>A connection the plan wants, and why: a road, a railway or a power line.</summary>
public sealed record PlannedLink(int A, int B, string Kind, string Why);

/// <summary>The land as the planner sees it, in metres. Plain numbers, so a plan can be made without a planet.</summary>
public interface ILand
{
    double Width { get; }
    double Depth { get; }
    /// <summary>How far each polar cap reaches in from the north and south edges (the world's own value): nothing is planned in it.</summary>
    double Cap { get; }
    float Height(double x, double z);
    bool Wet(double x, double z);
    /// <summary>Height and wetness together, where one look at the ground gives both.</summary>
    (float Height, bool Wet) Ground(double x, double z) => (Height(x, z), Wet(x, z));
    /// <summary>Rich ground: where a mine would go.</summary>
    bool Rich(double x, double z);
}

/// <summary>
/// The step before any place is set down: what each part of a world was for. Settlement zones first (L38): clusters of towns
/// and their hamlets where a town would be, real wilderness between; each town with what it needed to run and what it lived on
/// round it as its satellites: a sewage works downhill of it, water uphill, the plant that fed its lines, the depot its railway
/// ended at, its farmland; the port by a seat, its camps round it; then out in the wild between the zones the wrecks, the alien
/// and Precursor places and a share of places that break from the theme. Every place has a reason and most have a connection,
/// so what's where can be read off the land, and everything else stays empty. From the world's rolled layers, deterministic
/// from its seed.
/// </summary>
public sealed class RegionPlan
{
    public readonly List<Region> Regions = new();
    public readonly List<PlannedPlace> Places = new();
    public readonly List<PlannedLink> Links = new();
    public WorldRoll Roll = null!;
    double _w, _h;

    /// <summary>How far edge to edge the placement grid keeps from a seam.</summary>
    const double Margin = 420;

    public PlannedPlace? ByRole(string role) => Places.FirstOrDefault(p => p.Role == role);

    /// <summary>The street grid a planned place lays round it: a town's or a hamlet's hub's; none for any other place.</summary>
    public TownGridSize? GridOf(PlannedPlace p) => p.Role == "hub" && p.Region >= 0 ? TownGridSize.Of(Regions[p.Region].Kind) : null;

    /// <summary>The most places that break from the theme a world of so many places has (at least one): its roll's share of them.</summary>
    public static int BreaksAllowed(int places, float share) => Math.Max(1, (int)Math.Round(places * share));

    public double Dist(double ax, double az, double bx, double bz)
    {
        double dx = Math.Abs(ax - bx), dz = Math.Abs(az - bz);
        dx = Math.Min(dx, _w - dx);
        dz = Math.Min(dz, _h - dz);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>The part of a settlement zone at a point (a town, its works, its fields...): the nearest whose reach holds it, or null between them.</summary>
    public Region? RegionAt(double x, double z) =>
        Regions.Where(r => r.Kind != RegionKind.Zone && Dist(r.X, r.Z, x, z) <= r.Radius).OrderBy(r => Dist(r.X, r.Z, x, z) / r.Radius).FirstOrDefault();

    /// <summary>How far seating looks round a planned spot for the ground a place's layout fits, m (twice it for a place over 200 m across).</summary>
    public const double Settle = 140;

    /// <summary>How far seating may move a place of this reach from its planned spot, m (<see cref="Settle"/>).</summary>
    public static double Shift(double reach) => reach > 100 ? 2 * Settle : Settle;

    /// <summary>The most satellites a seat has (L40: 2 to 10).</summary>
    public const int MostSatellites = 10;

    /// <summary>The share of a zone's civil minor places out in its country, away from its settlements: the middle of L38's 20 to 25% beyond 1.5 km (75 to 80% in or by a settlement).</summary>
    public const double Country = 0.225;

    /// <summary>The most hamlets round one town (L40: a town's ring holds 2 to 10 satellites, and room for what it had).</summary>
    public const int HamletsPerTown = 3;

    /// <summary>How clumped a world's settlements stand, as Clark-Evans' R: the middle of L38's 0.45 to 0.8 (DF r6).</summary>
    public const double Clump = 0.625;

    /// <summary>The settlement zone a spot lies in (the nearest whose reach holds it), or null out in the wild.</summary>
    public Region? ZoneAt(double x, double z) =>
        Regions.Where(r => r.Kind == RegionKind.Zone && Dist(r.X, r.Z, x, z) <= r.Radius).OrderBy(r => Dist(r.X, r.Z, x, z)).FirstOrDefault();

    /// <summary>The share of a world's dry land its settlement zones are planned over (L38; DF r6: 25 to 30%): each zone's room, its country spread to fill it (<see cref="CountrySpot"/>).</summary>
    public const double ZoneShare = 0.275;

    /// <summary>
    /// How near two planned places' middles may stand, from their reaches: a quarter of the smaller one's footprint between their
    /// edges, in place of a flat gap, so neighbouring settlements stand 1.25 footprints apart or more (L39: at least 0.75, usually
    /// 1 to 2; 17 r5) and two small places about Seat's own ground gap.
    /// </summary>
    public static double Spacing(double a, double b) => Math.Max(Least, a + b + 0.5 * Math.Min(a, b));

    /// <summary>The least two planned places' middles keep apart, m: seating's gap between two small places (PoiSiting.Gap, 140), a quarter more as <see cref="Spacing"/> adds.</summary>
    public const double Least = 175;

    /// <summary>
    /// Where a satellite stands round its seat (L40; place-patterns 4.2 M7, DF r7), as distances between their middles from the seat's
    /// reach and its own: its edge 100 to 500 m from the seat's edge; a big seat's ring reaches one more of the seat's own reach out.
    /// </summary>
    public static (double Lo, double Hi) Ring(double seat, double own) => (seat + own + 100, seat + own + Math.Max(500, seat));

    /// <summary>Values of a world's roll that leave many with nothing: refugees on the roads, rationing, a people walking away.</summary>
    static readonly HashSet<string> Uprooted = new() { "road_camps", "soup_kitchens", "ration_shelves", "luggage", "queue_slips" };
    static readonly HashSet<string> Poor = new() { "subsistence", "famine", "economic_collapse", "slide", "supply_cutoff", "drought", "tide_of_refugees" };

    /// <summary>
    /// How many shanty towns a world wants: one where people survive, two more where its fall left many
    /// with nothing, one more where it is poor; none where nobody survives (tests read the rule too).
    /// </summary>
    public static int ShantiesWanted(WorldRoll roll, WorldProfile profile)
    {
        if (!profile.Inhabited || roll.Fact("people") == "none" || profile.Current == PopulationNow.None) return 0;
        bool uprooted = roll.Tags.Any(Uprooted.Contains), poor = profile.Current is PopulationNow.Survivors or PopulationNow.Outposts || roll.Rolled.Any(l => Poor.Contains(l.Id));
        return 1 + (uprooted ? 2 : 0) + (poor ? 1 : 0);
    }

    /// <summary>
    /// A world's plan. Big things go first (L42): the civil places are planned, then <paramref name="settle"/> seats them (each seat
    /// before its satellites, which ring where it stood) and gives back those that stood; the zones are fitted round what stood, then
    /// the wild between them is planned and settled in turn. Settling moves a place's <see cref="PlannedPlace.X"/> and Z to where it stood.
    /// </summary>
    public static RegionPlan Make(PoiLibrary lib, ILand land, WorldRoll roll, WorldProfile profile, ulong seed, (double X, double Z) landing,
        Func<RegionPlan, IReadOnlyList<PlannedPlace>, IEnumerable<PlannedPlace>> settle)
    {
        var plan = new RegionPlan { Roll = roll, _w = land.Width, _h = land.Depth };
        new Planner(plan, lib, land, roll, profile, Hash.Of(seed, 0x4E610AUL), landing, settle).Run();
        return plan;
    }

    sealed class Planner
    {
        readonly RegionPlan _p;
        readonly PoiLibrary _lib;
        readonly ILand _land;
        readonly WorldRoll _roll;
        readonly WorldProfile _profile;
        readonly ulong _seed;
        /// <summary>The draws of the step under way (<see cref="From"/>), and how many places it has added.</summary>
        Rng _r = null!;
        ulong _unit;
        int _added;
        readonly (double X, double Z) _landing;
        readonly Func<RegionPlan, IReadOnlyList<PlannedPlace>, IEnumerable<PlannedPlace>> _settle;
        /// <summary>Open country (a dry middle, level round it) and dry land, on the planner's 240 m grid.</summary>
        readonly List<(double X, double Z)> _open = new(), _dry = new();
        /// <summary>Each planned place's satellites so far, by its index.</summary>
        readonly List<int> _satellites = new();
        /// <summary>The planned places as they were made: the zones' towns (each zone's first, its seat, in <see cref="_seats"/>), the hamlets, the ports, the depots, the works.</summary>
        readonly List<PlannedPlace> _towns = new(), _seats = new(), _hamlets = new(), _shanties = new(), _ports = new(), _depots = new(), _works = new();
        /// <summary>The clusters' towns: those villages stand round (a lone town stays alone).</summary>
        readonly List<PlannedPlace> _hosts = new();
        /// <summary>The places that stood once settled; those settled, stood or not (a place planned again is settled afresh).</summary>
        readonly HashSet<PlannedPlace> _stood = new(), _settled = new();
        /// <summary>Each town's zone.</summary>
        readonly Dictionary<PlannedPlace, Region> _zoneOf = new();
        /// <summary>How many hamlets stand round the clusters' towns.</summary>
        int _hamletsWanted;
        /// <summary>Open spots counted by 720 m buckets, for <see cref="Suits"/>.</summary>
        readonly Dictionary<(int, int), List<(double X, double Z)>> _buckets = new();
        int _bx, _bz;
        const double Cell = 240;

        /// <summary>
        /// How many places a world of this size and these people wants, against a 16 x 8 km world of
        /// a hundred thousand (the size the counts in the world-layer data are written for): its towns,
        /// hamlets, fields, wrecks and the cap all grow with it. Area raised to three quarters, so a
        /// big world is fuller than a small one but never dozens of times slower to build.
        /// </summary>
        double Scale
        {
            get
            {
                double area = _land.Width * _land.Depth / (16000.0 * 8000.0);
                double people = _profile.Inhabited ? Math.Clamp(0.4 + _profile.Population * 0.12, 0.5, 1.6) : 0.5;
                return Math.Pow(area, 0.75) * people;
            }
        }
        int MaxPlaces => Math.Max(34, (int)Math.Round(34 * Scale));

        /// <summary>A region count from the roll, for this world's size and people (never none where the roll had some).</summary>
        int Count(string kind)
        {
            float rolled = _roll.Regions.GetValueOrDefault(kind);
            int n = (int)Math.Round(rolled * Scale);
            return rolled >= 0.5f ? Math.Max(1, n) : n;
        }

        public Planner(RegionPlan p, PoiLibrary lib, ILand land, WorldRoll roll, WorldProfile profile, ulong seed, (double, double) landing,
            Func<RegionPlan, IReadOnlyList<PlannedPlace>, IEnumerable<PlannedPlace>> settle)
        {
            (_p, _lib, _land, _roll, _profile, _seed, _landing, _settle) = (p, lib, land, roll, profile, seed, landing, settle);
        }

        /// <summary>What a step draws from: the plan's steps and each place's own.</summary>
        enum Step { Ground, Town, Port, Hamlet, Shanty, Serve, Camps, Fill, Country, Again, Pick, Wild }

        /// <summary>
        /// The draws from here on are this step's own (the plan's, or a place's from its <see cref="PlannedPlace.Seed"/>), so no step's
        /// draws shift another's: a place a want displaced, planned again, moves only what is planned round it.
        /// </summary>
        void From(ulong seed, Step step, long n = 0, long round = 0)
        {
            _unit = Hash.Of(seed, (long)step + 1, n, round);
            _r = new Rng(_unit);
            _added = 0;
        }

        double Wrap(double v, double size) => (v % size + size) % size;

        /// <summary>What a square of ground is: its relief over its dry ground, whether its middle is wet and whether any of it is.</summary>
        readonly record struct Square(float Relief, bool WetMiddle, bool AnyWet);

        /// <summary>
        /// Whether ground reaching this far north and south of a latitude, and as far again as seating may move it (<see cref="Shift"/>),
        /// runs into either polar cap (decisions.md "Polar caps": nothing planned in it).
        /// </summary>
        bool Capped(double z, double reach) => z - reach - Shift(reach) < _land.Cap || z + reach + Shift(reach) > _land.Depth - _land.Cap;

        /// <summary>A square of ground, read on a 5 by 5 grid; null where it runs into a seam or a polar cap.</summary>
        Square? Survey(double x, double z, double half)
        {
            if (x < Margin + half * 0.4 || x > _land.Width - Margin - half * 0.4 || z < Margin + half * 0.4 || z > _land.Depth - Margin - half * 0.4 || Capped(z, half)) return null;
            float lo = float.MaxValue, hi = float.MinValue;
            bool middle = false, any = false;
            for (int a = -2; a <= 2; a++)
                for (int b = -2; b <= 2; b++)
                {
                    double sx = x + a * half / 2, sz = z + b * half / 2;
                    var (h, wet) = _land.Ground(Wrap(sx, _land.Width), Wrap(sz, _land.Depth));
                    if (wet)
                    {
                        any = true;
                        middle |= a == 0 && b == 0;
                        continue;
                    }
                    lo = MathF.Min(lo, h);
                    hi = MathF.Max(hi, h);
                }
            return new Square(hi >= lo ? hi - lo : 0f, middle, any);
        }

        /// <summary>
        /// The plan, biggest first (L42), each seat settled before what is planned round it: the settlement zones with their towns; the
        /// ports, hamlets and shanty towns round the towns that stood; what each town and hamlet had, the port's camps and the rest of
        /// the theme's places; what found no ground planned afresh; then the zones' reach round what stood; then the wild, out between
        /// them, settled.
        /// </summary>
        public void Run()
        {
            // Read side by side (a big world has tens of thousands of spots), kept in the same order.
            int rows = (int)Math.Ceiling((_land.Depth - 2 * Margin) / Cell), cols = (int)Math.Ceiling((_land.Width - 2 * Margin) / Cell);
            var ground = new byte[Math.Max(0, rows) * Math.Max(0, cols)];
            System.Threading.Tasks.Parallel.For(0, ground.Length, i =>
            {
                double x = Margin + i % cols * Cell, z = Margin + i / cols * Cell;
                if (x >= _land.Width - Margin || z >= _land.Depth - Margin) return;
                // Dry land (a dry middle); open country where the dry ground round it is level too (it may run down to a lake).
                if (Survey(x, z, Cell) is { WetMiddle: false } sq) ground[i] = (byte)(sq.Relief < 26 ? 2 : 1);
            });
            for (int i = 0; i < ground.Length; i++)
            {
                var at = (Margin + i % cols * Cell, Margin + i / cols * Cell);
                if (ground[i] > 0) _dry.Add(at);
                if (ground[i] == 2) _open.Add(at);
            }
            if (_open.Count == 0) return;
            _bx = Math.Max(1, (int)(_land.Width / 720));
            _bz = Math.Max(1, (int)(_land.Depth / 720));
            foreach (var o in _open)
            {
                var key = Bucket(o.X, o.Z);
                if (!_buckets.TryGetValue(key, out var list)) _buckets[key] = list = new List<(double, double)>();
                list.Add(o);
            }
            // Each seat stands before what is planned round it: the towns, then the ports and villages round them, then what each had.
            Zones();
            int from = _p.Places.Count;
            PlannedPlace? main = Ports();
            Hamlets();
            Shanties();
            Settle(from);
            Strays();
            from = _p.Places.Count;
            foreach (PlannedPlace t in _towns.Concat(_hamlets).Where(_stood.Contains).ToList())
            {
                From(t.Seed, Step.Serve);
                Serve(_p.Regions[t.Region], t);
            }
            if (main != null && _stood.Contains(main))
            {
                From(main.Seed, Step.Camps);
                Camps(main);
            }
            Fill();
            Settle(from);
            Again();
            Links(main);
            Strays();
            Reach();
            from = _p.Places.Count;
            Wild();
            Settle(from);
        }

        /// <summary>How many times a place that found no ground is planned afresh.</summary>
        const int Rounds = 3;

        /// <summary>A batch of places settled (those planned since <paramref name="from"/>, or <paramref name="batch"/>).</summary>
        void Settle(int from, List<PlannedPlace>? batch = null)
        {
            batch ??= _p.Places.Skip(from).ToList();
            _stood.UnionWith(_settle(_p, batch));
            _settled.UnionWith(batch);
        }

        /// <summary>A place settled that found no ground.</summary>
        bool Lost(PlannedPlace p) => _settled.Contains(p) && !_stood.Contains(p);

        /// <summary>A place that found no ground planned again where <paramref name="at"/> is: the same place (its index, family, role, seat and draws), its spot and its own region new.</summary>
        void Move(PlannedPlace p, (double X, double Z) at)
        {
            // (Its own region is the one planned at its spot; a place planned in its seat's keeps that.)
            if (p.Region >= 0 && _p.Regions[p.Region] is var r && r.X == p.X && r.Z == p.Z) (r.X, r.Z) = at;
            (p.X, p.Z) = at;
            _settled.Remove(p);
        }

        /// <summary>
        /// Each satellite that found no ground round a seat that stood is planned afresh round it, each place of a zone's country out in
        /// its zone, and each major place (a town, a port on its own) left with fewer than two gets more of the theme's places (L40), settled in turn, a few rounds (rolled
        /// again, never left out of its ring).
        /// </summary>
        void Again()
        {
            for (int round = 1; round <= Rounds; round++)
            {
                int from = _p.Places.Count;
                var again = new List<PlannedPlace>();
                foreach (PlannedPlace p in _p.Places.Where(p => Lost(p) && p.Serves >= 0 && !_ports.Contains(p) && _stood.Contains(_p.Places[p.Serves])).ToList())
                {
                    From(p.Seed, Step.Again, 0, round);
                    if (Near(_p.Places[p.Serves], p.Family, null, p.Reach) is not { } s) continue;
                    Move(p, s);
                    again.Add(p);
                }
                foreach (PlannedPlace p in _hamlets.Where(Lost).ToList())
                {
                    From(p.Seed, Step.Again, 0, round);
                    if (_towns.FirstOrDefault(t => t.Region == _p.Regions[p.Region].Town) is not { } town || !_stood.Contains(town)
                        || Village(new[] { town }, p.Family, null, p.Reach, own: true) is not ({ }, var s)) continue;
                    Move(p, s);
                    again.Add(p);
                }
                foreach (var (p, seat) in _country.Where(c => Lost(c.Place)).ToList())
                {
                    From(p.Seed, Step.Again, 0, round);
                    if (CountrySpot(seat, p.Family) is not { } s) continue;
                    Move(p, s);
                    again.Add(p);
                }
                // (Every major place: each town, and each port that stands on its own, out of any town's ring.)
                foreach (PlannedPlace t in _towns.Concat(_ports.Where(p => p.Serves < 0 && _stood.Contains(p))))
                    // (A few picks each: on scant ground a smaller place may stand where the first could not.)
                    for (int n = _p.Places.Count(p => p.Serves == t.Index && !Lost(p)), picks = 0; n < 2 && picks < 6; picks++)
                    {
                        From(t.Seed, Step.Pick, picks, round);
                        if (Choose(_roll.Poi) is { } id && Near(t, id) is { } s && Add(id, s.X, s.Z, null, "fill", "part of the town's country", t.Index) is { } p)
                        {
                            _p.Links.Add(new PlannedLink(p.Index, t.Index, "track", "a track out to it"));
                            n++;
                        }
                    }
                again.AddRange(_p.Places.Skip(from));
                if (again.Count == 0) return;
                Settle(0, again);
            }
        }

        /// <summary>
        /// A place that stood out of its seat's ring, or one with no seat out of every zone, has a zone of its own where it stood, so its
        /// zone holds it and what rings it. (Only a typed place can: it is sited by its own rule over the whole world's ground; a zone
        /// none stands in then has no reach, <see cref="Reach"/>.) The zones that hold something then share the land
        /// alike as planned (<see cref="ZoneReach"/>), till <see cref="Reach"/> fits them round what stood.
        /// </summary>
        void Strays()
        {
            foreach (PlannedPlace p in _p.Places.Where(p => _stood.Contains(p) && !_strayed.Contains(p)).ToList())
                if (p.Serves >= 0 ? _p.Places[p.Serves] is var seat && _p.Dist(seat.X, seat.Z, p.X, p.Z) > Ring(seat.Reach, p.Reach).Hi : _p.ZoneAt(p.X, p.Z) == null)
                {
                    AddRegion(RegionKind.Zone, p.X, p.Z, 1);
                    _strayed.Add(p);
                }
            // The zones the land's share is planned over, so many now (a zone none stood in has none).
            var zones = _p.Regions.Where(r => r.Kind == RegionKind.Zone && r.Radius > 0).ToList();
            foreach (Region zone in zones) zone.Radius = ZoneReach(zones.Count);
        }

        readonly HashSet<PlannedPlace> _strayed = new();

        Region AddRegion(RegionKind kind, double x, double z, double radius, int town = -1)
        {
            var r = new Region { Index = _p.Regions.Count, Kind = kind, X = x, Z = z, Radius = radius, Town = town };
            _p.Regions.Add(r);
            return r;
        }

        /// <summary>
        /// A planned place, naming its seat (-1: none); none past its seat's most satellites (L40), nor a civil one past the world's cap
        /// (the wild's count is its roll's own, never what the civil plan left: <see cref="Wild"/>).
        /// </summary>
        PlannedPlace? Add(string family, double x, double z, Region? region, string role, string why, int serves, bool wild = false)
        {
            if (!wild && _p.Places.Count >= MaxPlaces || serves >= 0 && _satellites[serves] >= MostSatellites) return null;
            if (Aged(family) is not { } aged) return null;
            var place = new PlannedPlace { Index = _p.Places.Count, Family = aged.Id, X = x, Z = z, Region = region?.Index ?? -1, Role = role, Why = why, Serves = serves, Reach = ReachOf(aged), Seed = Hash.Of(_unit, 0x5EEDL, _added++) };
            _p.Places.Add(place);
            _satellites.Add(0);
            if (serves >= 0) _satellites[serves]++;
            return place;
        }

        /// <summary>A family's reach on this world (<see cref="PoiLibrary.Reach"/>).</summary>
        double ReachOf(FamilyDef f) => _lib.Reach(f, _land.Width, _land.Depth);

        /// <summary>
        /// The family a place of <paramref name="family"/> planned next is set down as: a place whose tech the world never had gives way
        /// to its age's own (a launch field to a caravan camp). Its spot is sought for this one, so its ring and gaps are its own.
        /// </summary>
        FamilyDef? Aged(string family) => _profile.ForAge(_lib, _lib.Family(family), Hash.Of(_unit, 0xA6E5L, _added));

        /// <summary>How far a village at a spot is from being a neighbour to the nearest of <paramref name="villages"/> (L39: 0.4 to 1 km apart): none inside that, more the further out of it.</summary>
        float Neighbourly(IEnumerable<PlannedPlace> villages, double x, double z) =>
            villages.Select(v => _p.Dist(v.X, v.Z, x, z)).DefaultIfEmpty(700).Min() is var d ? (float)(Math.Max(0, 400 - d) / 5 + Math.Max(0, d - 1000) / 20) : 0f;

        /// <summary>A region kind's street grid's reach (a town's, a hamlet's).</summary>
        static double GridReach(RegionKind kind) => TownGridSize.Of(kind)!.Value.Reach;

        /// <summary>Wild kinds: what nobody living built (a wreck, an alien or Precursor place). They stand out in the wild, never in a zone.</summary>
        bool Wild(string id) => WorldProfile.Unbuilt(_lib.Family(id));

        /// <summary>
        /// Whether the old world ran railways: where its roads and lines did (an infra layer's rail style), and where its
        /// industry needed one (a trade that names a depot: the mines and works shipped by rail).
        /// </summary>
        bool Railed => _roll.Rail != "none" || _roll.Depot != null;

        /// <summary>Could this family stand on this world at all? A plan never asks for a place the world's tech or past rules out.</summary>
        bool Stands(string id)
        {
            FamilyDef f = _lib.Family(id);
            if (f.Space) return false;
            float[] w = _profile.StateWeights(f);
            if (_roll.States is { } s)
                for (int i = 0; i < w.Length; i++) w[i] = f.StateWeights[i] > 0f && _profile.Fits(f, (PoiState)i) ? s[i] : 0f;
            return w.Any(v => v > 0f) || _profile.StateWeights(f).Any(v => v > 0f);
        }

        /// <summary>One of a table's places the world can stand, in its age's form, never a wild kind (a zone's places are civil; the wild draws its own, <see cref="Wild"/>).</summary>
        string? Choose(Dictionary<string, float> table)
        {
            // What the world's layers ask for, each in its age's own form where its tech doesn't fit.
            var fit = new Dictionary<string, float>();
            // (Past the world's cap on places lived in, none that could only be lived in: every one planned counts, as one that found no
            // ground is planned again.)
            bool full = _p.Places.Count(p => !_shanties.Contains(p) && LivedOnly(p.Family)) >= _profile.LivingCap;
            foreach (var (id, w) in table)
                if (_profile.ForAge(_lib, _lib.Family(id), Hash.Of(id)) is { } aged && Stands(aged.Id) && !Wild(aged.Id) && !(full && LivedOnly(aged.Id)))
                    fit[aged.Id] = fit.GetValueOrDefault(aged.Id) + w;
            return _roll.Pick(fit, _r);
        }

        readonly Dictionary<string, bool> _livedOnly = new();

        /// <summary>Whether a family could only stand lived in on this world (every state its odds allow is a living one), as the settler rolls it.</summary>
        bool LivedOnly(string id)
        {
            if (_livedOnly.TryGetValue(id, out bool only)) return only;
            FamilyDef f = _lib.Family(id);
            float[] w = _profile.StateWeights(f);
            if (_roll.States is { } s && Enumerable.Range(0, w.Length).Any(i => w[i] > 0f && s[i] > 0f))
                w = Enumerable.Range(0, w.Length).Select(i => w[i] > 0f ? s[i] : 0f).ToArray();
            return _livedOnly[id] = !WorldProfile.Unbuilt(f) && w.Any(v => v > 0f) && Enumerable.Range(0, w.Length).Where(i => w[i] > 0f).All(i => WorldProfile.Living(f, (PoiState)i));
        }

        /// <summary>Whether a place of this reach may stand here: at <see cref="Spacing"/> from every planned place, and off the landing.</summary>
        bool Clear(double x, double z, double edge)
        {
            foreach (PlannedPlace o in _p.Places)
                if (!Lost(o) && _p.Dist(o.X, o.Z, x, z) < Spacing(edge, o.Reach)) return false;
            return _p.Dist(_landing.X, _landing.Z, x, z) > edge + 260;
        }

        /// <summary>
        /// The best spot in a ring round a point for a family: level, clear at its reach (its own ground's half-width unless
        /// <paramref name="edge"/> says more), and however <paramref name="prefer"/> scores it (lower is better; infinite: never).
        /// </summary>
        (double X, double Z)? Spot(double cx, double cz, double r0, double r1, string family, Func<double, double, float>? prefer = null, double edge = 0)
        {
            if (Aged(family) is not { } aged) return null;
            double half = ReachOf(aged);
            edge = Math.Max(edge, half);
            (double, double)? best = null;
            float bestScore = float.MaxValue;
            double start = _r.Float() * Math.PI * 2;
            for (int n = 0; n < 72; n++)
            {
                double a = start + n * 2.399963, t = (n + 0.5) / 72.0, r = r0 + (r1 - r0) * Math.Sqrt(t);
                double x = Wrap(cx + Math.Cos(a) * r, _land.Width), z = Wrap(cz + Math.Sin(a) * r, _land.Depth);
                // (Each spot's draw taken whether it is used or not, so what stands near one spot shifts no other's.)
                float draw = _r.Float();
                // A place's square: dry all over, level enough, clear of the rest.
                if (Capped(z, edge) || Survey(x, z, half) is not { AnyWet: false } sq || sq.Relief > 24 || !Clear(x, z, edge)) continue;
                float score = sq.Relief + (prefer?.Invoke(x, z) ?? 0f) + draw * 4f;
                if (score < bestScore) { bestScore = score; best = (x, z); }
            }
            return best;
        }

        /// <summary>The best spot for a satellite of <paramref name="seat"/>: in its seat's ring (<see cref="Ring"/>), however <paramref name="prefer"/> scores it.</summary>
        (double X, double Z)? Near(PlannedPlace seat, string family, Func<double, double, float>? prefer = null, double edge = 0)
        {
            if (Aged(family) is not { } aged) return null;
            var (lo, hi) = Ring(seat.Reach, Math.Max(edge, ReachOf(aged)));
            return Spot(seat.X, seat.Z, lo, hi, family, prefer, edge);
        }

        (int, int) Bucket(double x, double z) => ((int)(Wrap(x, _land.Width) / _land.Width * _bx) % _bx, (int)(Wrap(z, _land.Depth) / _land.Depth * _bz) % _bz);

        /// <summary>
        /// How well a spot suits a town: how many open spots lie under the street grid a town lays there (its reach). Level ground past
        /// what its streets cover adds nothing, so every spot a whole town fits on suits it alike, wherever on the map it lies.
        /// </summary>
        int Suits(double x, double z)
        {
            var (cx, cz) = Bucket(x, z);
            int n = 0;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                    if (_buckets.TryGetValue((((cx + a) % _bx + _bx) % _bx, ((cz + b) % _bz + _bz) % _bz), out var list))
                        foreach (var o in list) if (_p.Dist(o.X, o.Z, x, z) < GridReach(RegionKind.Town)) n++;
            return n;
        }

        /// <summary>A zone's reach where so many hold the share of the dry land between them, alike.</summary>
        double ZoneReach(int zones) => Math.Sqrt(ZoneShare * _dry.Count * Cell * Cell / (zones * Math.PI));

        /// <summary>The town or hamlet a world's old heart stood in, or whatever else of its roll's places its tech can stand (none: no town stands there).</summary>
        string? Hub() => Choose(_roll.Hub) ?? Choose(_roll.Farm) ?? Choose(_roll.Poi) ?? Choose(_roll.Industry);

        /// <summary>
        /// The settlement zones (L38; DF r6, r8), their towns and hamlets. A zone is a cluster of 2 to 4 towns (3 where they can be), a
        /// footprint or so apart (L39: 0.7 to 1.3 km), hamlets round them; or a lone town. How many towns stand alone is set from the
        /// world's dry land and settlements so they clump as the lesson's middle has it (<see cref="Clump"/>, Clark-Evans' R: the mean
        /// distance to the nearest over half the square root of the land each has): in a cluster a town stands its spacing from the
        /// next and a village its town's ring, a lone town as far as the nearest other zone as they would be seeded, so the more land
        /// each settlement has, the more stand alone. A cluster has a town for every three hamlets at least (<see cref="HamletsPerTown"/>,
        /// so a town keeps room in its ring for what it had), and a lone settlement is a town: where the roll's towns are too few for
        /// that, its hamlets grew into them. Each zone is seeded where a town would be, where its whole grid lies on open ground (<see cref="Suits"/>), a zone's width from
        /// the others so real wilderness lies between, the clusters first (on land too small for every zone, lone towns are the ones
        /// left out); its first town at its heart, its seat. The towns are settled first, a town that found no ground planned afresh in
        /// its zone; a zone's first that stood is its seat, and a zone none stood in is left empty.
        /// </summary>
        void Zones()
        {
            int rolled = Count("town"), all = rolled + Count("hamlet"), shanties = ShantiesWanted(_roll, _profile);
            if (all == 0) return;
            double town = GridReach(RegionKind.Town), hamlet = GridReach(RegionKind.Hamlet);
            // (With the settlements among the theme's places, the rest Fill sets round the towns as villages: their share of its picks.)
            double picks = _roll.Poi.Values.Sum(), gathered = picks > 0 ? Math.Max(2, all) * _roll.Poi.Where(kv => _lib.Family(kv.Key).Tags.Contains("settlement")).Sum(kv => kv.Value) / picks : 0;
            double settlements = all + shanties + gathered;
            // Clark-Evans: a settlement's nearest at random is half the square root of the land each has; in a cluster a town's nearest
            // is the next town (Spacing), a village's its town's ring or the next village (L39: 0.4 to 1 km); a lone town's, the nearest
            // other zone as the zones would be seeded.
            double random = 0.5 * Math.Sqrt(_dry.Count * Cell * Cell / settlements), inTown = Spacing(town, town), inVillage = Math.Min(Ring(town, hamlet).Lo, 700);
            From(_seed, Step.Ground);
            // The spots a town suits best first; among equals, in an order drawn (never the order the ground was read in, nor by where on the map).
            // (A zone's heart is a town's: its streets off the polar caps.)
            var ground = _open.Select(o => (o.X, o.Z, Suit: Suits(o.X, o.Z), Draw: _r.Float())).Where(o => !Capped(o.Z, town)).OrderByDescending(o => o.Suit).ThenBy(o => o.Draw).Select(o => (o.X, o.Z)).ToList();
            List<(double X, double Z)> Seed(int count)
            {
                double apart = 2 * ZoneReach(count);
                var at = new List<(double X, double Z)>();
                foreach (var o in ground)
                {
                    if (at.Count == count) break;
                    if (at.All(z => _p.Dist(z.X, z.Z, o.X, o.Z) >= apart) && Clear(o.X, o.Z, town)) at.Add(o);
                }
                return at;
            }
            static int Groups(int rest) => rest == 0 ? 0 : Math.Clamp((int)Math.Round(rest / 3.0), (rest + 3) / 4, Math.Max(1, rest / 2));
            // The clusters' towns with so many settlements alone: the roll's that are left, and a town for every three hamlets at least.
            int Clustered(int lone) => Math.Min(all - lone, Math.Max(rolled - lone, (all - lone + HamletsPerTown) / (HamletsPerTown + 1)));
            // How many stand alone: as many as bring the settlements' nearest distances, as the zones would stand, nearest the lesson's
            // clumping (more of them as the world has more land each).
            int lone = 0;
            var seeded = new List<(double X, double Z)>();
            double off = double.MaxValue;
            for (int l = 0; l <= all; l++)
            {
                int ct = Clustered(l), g = Groups(ct);
                var at = Seed(g + l);
                double sum = ct * inTown + (all - l - ct + shanties + gathered) * inVillage;
                for (int k = g; k < at.Count; k++)
                    sum += at.Where((_, i) => i != k).Select(c => _p.Dist(c.X, c.Z, at[k].X, at[k].Z)).DefaultIfEmpty(random).Min();
                double o = Math.Abs(sum / (settlements * random) - Clump);
                if (o < off) (lone, seeded, off) = (l, at, o);
            }
            int rest = Clustered(lone), groups = Groups(rest);
            _hamletsWanted = all - lone - rest;
            var sizes = Enumerable.Range(0, groups).Select(g => rest / groups + (g < rest % groups ? 1 : 0)).Concat(Enumerable.Repeat(1, lone)).ToList();
            double reach = ZoneReach(sizes.Count);
            // On land too small for every zone, lone towns are the ones left out.
            var zones = seeded.Select((o, k) => (Zone: AddRegion(RegionKind.Zone, o.X, o.Z, reach), Size: sizes[k], Towns: new List<PlannedPlace>())).ToList();
            for (int k = 0; k < zones.Count; k++)
                for (int t = 0; t < zones[k].Size; t++)
                {
                    From(_seed, Step.Town, k, t);
                    Town(zones[k].Zone, zones[k].Towns, t == 0);
                }
            Settle(0);
            // A town that found no ground is planned afresh in its zone, a few rounds.
            for (int round = 1; round <= Rounds; round++)
            {
                var again = new List<PlannedPlace>();
                foreach (var z in zones)
                    foreach (PlannedPlace t in z.Towns.Where(Lost).ToList())
                    {
                        From(t.Seed, Step.Again, 0, round);
                        if (TownSpot(z.Zone, z.Towns.Where(o => !Lost(o)).ToList(), t.Family, false) is not { } s) continue;
                        Move(t, s);
                        again.Add(t);
                    }
                if (again.Count == 0) break;
                Settle(0, again);
            }
            for (int k = 0; k < zones.Count; k++)
            {
                var (zone, _, mine) = zones[k];
                mine.RemoveAll(Lost);
                if (mine.Count == 0)
                {
                    zone.Radius = 0;
                    continue;
                }
                zone.Town = mine[0].Region;
                _seats.Add(mine[0]);
                foreach (PlannedPlace t in mine) _zoneOf[t] = zone;
                _towns.AddRange(mine);
                if (k < groups) _hosts.AddRange(mine);
            }
        }

        /// <summary>
        /// A town of a zone: its first at the zone's heart (<paramref name="heart"/>), the next a town's spacing out from one that stands
        /// (L39: 0.7 to 1.3 km), where a town suits best; where none stands yet, anywhere in its zone.
        /// </summary>
        void Town(Region zone, List<PlannedPlace> mine, bool heart)
        {
            if (Hub() is not { } hub || TownSpot(zone, mine, hub, heart) is not { } s) return;
            double town = GridReach(RegionKind.Town);
            Region region = AddRegion(RegionKind.Town, s.X, s.Z, 900);
            region.Town = region.Index;
            if (Add(hub, s.X, s.Z, region, "hub", "the heart of a town", -1) is not { } place) return;
            // (A hub's reach is the street grid it lays, GridOf.)
            place.Reach = town;
            mine.Add(place);
        }

        /// <summary>Where a town of a zone stands: its first at the zone's heart, the next a town's spacing out from one that stands, else anywhere in its zone.</summary>
        (double X, double Z)? TownSpot(Region zone, List<PlannedPlace> mine, string hub, bool heart)
        {
            double town = GridReach(RegionKind.Town);
            float Open(double x, double z) => -0.5f * Suits(x, z);
            return heart ? (zone.X, zone.Z)
                : mine.Count > 0 ? mine.OrderBy(_ => _r.Float()).Select(from => Spot(from.X, from.Z, 2 * town, 2.8 * town, hub, Open, town)).FirstOrDefault(s => s != null)
                : Spot(zone.X, zone.Z, 0, zone.Radius, hub, Open, town);
        }

        /// <summary>
        /// The hamlets, each round a cluster's town that stood (<see cref="Village"/>): a satellite that names its seat (L40, DF r7).
        /// </summary>
        void Hamlets()
        {
            double hamlet = GridReach(RegionKind.Hamlet);
            for (int n = 0; n < _hamletsWanted; n++)
            {
                From(_seed, Step.Hamlet, n);
                if (Hub() is not { } hub || Village(_hosts, hub, null, hamlet, own: true) is not ({ } seat, var s)) continue;
                // (Its region names the town it grew by; it is no satellite of it.)
                Region region = AddRegion(RegionKind.Hamlet, s.X, s.Z, 500, seat.Region);
                if (Add(hub, s.X, s.Z, region, "hub", "a hamlet of its town's zone", -1) is not { } place) break;
                place.Reach = hamlet;
                _hamlets.Add(place);
                _zoneOf[place] = _zoneOf[seat];
            }
        }

        /// <summary>
        /// A village's seat and spot: round whichever of <paramref name="seats"/> has the spot nearest its zone's other villages (L39: 0.4
        /// to 1 km), however <paramref name="prefer"/> scores it too; on a tie, the seat with the fewest satellites. A settlement of its
        /// own (<paramref name="own"/>, a hamlet: no lesson makes it a satellite) stands past its town's satellite ring, out one footprint of
        /// its own, and in no town's ring, by as far as seating may move it (<see cref="Shift"/>); else it is the seat's satellite, in its ring.
        /// </summary>
        (PlannedPlace Seat, (double X, double Z) At)? Village(IEnumerable<PlannedPlace> seats, string family, Func<double, double, float>? prefer, double edge = 0, bool own = false)
        {
            (PlannedPlace, (double, double))? best = null;
            float bestScore = float.MaxValue;
            foreach (PlannedPlace seat in seats.OrderBy(h => _satellites[h.Index]))
            {
                Region? zone = _zoneOf.GetValueOrDefault(seat);
                var villages = _hamlets.Concat(_shanties).Where(v => !Lost(v) && _zoneOf.GetValueOrDefault(v.Serves >= 0 ? _p.Places[v.Serves] : v) == zone).ToList();
                float Score(double x, double z) => Neighbourly(villages, x, z) + (prefer?.Invoke(x, z) ?? 0f)
                                                   + (own && _towns.Any(t => !Lost(t) && _p.Dist(t.X, t.Z, x, z) < Ring(t.Reach, edge).Hi + Shift(edge)) ? float.PositiveInfinity : 0f);
                double hi = Ring(seat.Reach, edge).Hi + Shift(edge);
                var at = own ? Spot(seat.X, seat.Z, hi, hi + 2 * edge, family, Score, edge) : _satellites[seat.Index] < MostSatellites ? Near(seat, family, Score, edge) : null;
                if (at == null || Score(at.Value.X, at.Value.Z) >= bestScore) continue;
                (best, bestScore) = ((seat, at.Value), Score(at.Value.X, at.Value.Z));
            }
            return best;
        }

        /// <summary>What a town had, round it as its satellites (<see cref="Near"/>): its needs, what it lived on, what fed it, where its railway ended, the land that fed it.</summary>
        void Serve(Region town, PlannedPlace hub)
        {
            float h0 = _land.Height(town.X, town.Z);
            bool isTown = town.Kind == RegionKind.Town;
            foreach (string need in isTown ? _roll.Needs.AsEnumerable() : Array.Empty<string>())
            {
                Func<double, double, float>? prefer = need switch
                {
                    // Sewage runs downhill, water comes from up the hill.
                    "sewage_works" => (x, z) => (_land.Height(x, z) - h0) * 0.8f,
                    "water_works" => (x, z) => (h0 - _land.Height(x, z)) * 0.5f,
                    _ => null,
                };
                if (Stands(need) && Near(hub, need, prefer) is { } s)
                    Serves(need, s, town, "need", need == "sewage_works" ? "takes the town's sewage" : need == "water_works" ? "the town's water" : "feeds the town's streets", hub, "road");
            }
            if (isTown)
            {
                // Its first works in the town's ring; the rest round its works, an estate (so a works town keeps its ring to 10, L40).
                int lived = 1 + (_roll.RegionCount("industry") > 0 ? Count("industry") / Math.Max(1, Count("town")) : 0);
                var estate = new List<PlannedPlace>();
                for (int n = 0; n < lived; n++)
                {
                    if (Choose(_roll.Industry) is not { } id) break;
                    Func<double, double, float>? rich = _lib.Family(id).Tags.Contains("mine") ? (x, z) => _land.Rich(x, z) ? -14f : 0f : null;
                    foreach (PlannedPlace by in estate.Count == 0 ? new List<PlannedPlace> { hub } : estate)
                    {
                        if (Near(by, id, rich) is not { } s) continue;
                        Region works = AddRegion(RegionKind.Industry, s.X, s.Z, 500, town.Index);
                        if (Serves(id, s, works, "industry", "what the town lived on", by, _profile.Before == TechLevel.Low ? "road" : "highway") is { } w)
                        {
                            estate.Add(w);
                            _works.Add(w);
                        }
                        break;
                    }
                }
                // Where only the port had power, no plant fed a town's lines (PowerLines strings none to it).
                if (_roll.Power is not ("none" or "port_only") && Choose(_roll.Plant) is { } plant && Near(hub, plant) is { } ps)
                {
                    PlannedPlace? pp = Serves(plant, ps, town, "plant", "feeds the town's lines", hub, "road");
                    if (pp != null) _p.Links.Add(new PlannedLink(pp.Index, hub.Index, "power", "the plant feeds its town"));
                }
                // A world that ran railways has a depot at each town's end of the line: its trade's own, or else a rail yard its roll names
                // (a railway with nowhere built for it to end was never laid).
                string? depot = _roll.Depot ?? _roll.Named.Where(id => _lib.Family(id).Tags.Contains("rail") && Stands(id)).OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
                if (Railed && depot != null && _profile.Before != TechLevel.High && Stands(depot) && Near(hub, depot) is { } ds
                    && Serves(depot, ds, town, "depot", "where the town's railway ends", hub, "road") is { } d)
                    _depots.Add(d);
            }
            // Farmland lies round the town, on the most level ground going.
            int fields = Count("farmland");
            if (fields > 0 && Choose(_roll.Farm) != null)
            {
                int perTown = Math.Max(1, (int)Math.Ceiling(fields / (double)Math.Max(1, Count("town") + Count("hamlet"))));
                for (int n = 0; n < perTown; n++)
                {
                    if (Choose(_roll.Farm) is not { } farm) break;
                    if (Near(hub, farm) is not { } s) continue;
                    Region land = AddRegion(RegionKind.Farmland, s.X, s.Z, 800, town.Index);
                    Serves(farm, s, land, "farm", "fed the town", hub, _profile.Before == TechLevel.Low ? "track" : "road");
                }
            }
        }

        PlannedPlace? Serves(string family, (double X, double Z) at, Region region, string role, string why, PlannedPlace hub, string link)
        {
            PlannedPlace? p = Add(family, at.X, at.Z, region, role, why, hub.Index);
            if (p != null) _p.Links.Add(new PlannedLink(p.Index, hub.Index, link, why));
            return p;
        }

        /// <summary>The seats a place may stand round: the zones' towns, or on a world with none, its ports.</summary>
        List<PlannedPlace> Seats() => _towns.Count > 0 ? _towns : _ports;

        /// <summary>The port by a zone's seat (each lesser one by the next zone's), or where no zone has room, a zone of its own; the main one.</summary>
        PlannedPlace? Ports()
        {
            FamilyDef? port = _profile.PortFamily(_lib);
            var seats = _seats;
            PlannedPlace? main = null;
            From(_seed, Step.Port);
            if (port != null)
            {
                // A port by a town is its satellite, and names it (L40).
                (double X, double Z, int Seat)? By(int from, FamilyDef f)
                {
                    for (int k = 0; k < seats.Count; k++)
                        if (_satellites[seats[(from + k) % seats.Count].Index] < MostSatellites && Near(seats[(from + k) % seats.Count], f.Id) is { } s)
                            return (s.X, s.Z, seats[(from + k) % seats.Count].Index);
                    return null;
                }
                (double X, double Z, int Seat)? at = By(0, port);
                if (at == null && _open.Select(o => (o.X, o.Z, Draw: _r.Float())).Where(o => Clear(o.X, o.Z, ReachOf(port)) && !Capped(o.Z, ReachOf(port)) && !_p.Regions.Any(r => r.Kind == RegionKind.Zone && _p.Dist(r.X, r.Z, o.X, o.Z) < 2 * r.Radius))
                                       .Select(o => (o.X, o.Z, Suit: Suits(o.X, o.Z), o.Draw)).OrderByDescending(o => o.Suit).ThenBy(o => o.Draw).FirstOrDefault() is { } own && own != default)
                {
                    at = (own.X, own.Z, -1);
                    AddRegion(RegionKind.Zone, own.X, own.Z, ZoneReach(1));
                }
                if (at is { } here)
                {
                    Region region = AddRegion(RegionKind.Port, here.X, here.Z, 1100);
                    region.Town = region.Index;
                    main = Add(port.Id, here.X, here.Z, region, "port", "the world's main port", here.Seat);
                    if (main != null) _ports.Add(main);
                }
                if (main != null)
                {
                    main.Primary = true;
                    main.Port = _profile.Starport;
                    for (int k = 0; k < _profile.SecondaryPorts; k++)
                    {
                        From(_seed, Step.Port, k + 1);
                        Starport lesser = (Starport)Math.Max((int)Starport.E, (int)_profile.Starport - _r.Between(1, 2));
                        FamilyDef lesserFam = _profile.LesserPort(_lib, port);
                        if ((seats.Count > 0 ? By(k + 1, lesserFam) : Near(main, lesserFam.Id) is { } m ? (m.X, m.Z, main.Index) : null) is { } s
                            && Add(lesserFam.Id, s.X, s.Z, null, "port", "a lesser port", s.Seat) is { } p)
                        {
                            p.Port = lesser;
                            _ports.Add(p);
                            _p.Links.Add(new PlannedLink(p.Index, main.Index, "road", "a road between ports"));
                        }
                    }
                }
            }
            return main;
        }

        /// <summary>The main port's camps and pads round where it stood, on a world that ran for it.</summary>
        void Camps(PlannedPlace main)
        {
            FamilyDef? scrappy = _lib.Families.FirstOrDefault(f => f.Tags.Contains("scrappy")), camp = _lib.Families.FirstOrDefault(f => f.Tags.Contains("evacuation"));
            int pads = Math.Max(_profile.ScrappyPorts, _roll.RegionCount("scrappy_pad")), camps = Math.Max(_profile.EvacuationCamps, _roll.RegionCount("camp"));
            void Crowd(FamilyDef? f, int count, string why)
            {
                for (int k = 0; f != null && k < count; k++)
                    if (Near(main, f.Id) is { } s && Add(f.Id, s.X, s.Z, _p.Regions[main.Region], "camp", why, main.Index) is { } p)
                        _p.Links.Add(new PlannedLink(p.Index, main.Index, "track", why));
            }
            Crowd(scrappy, pads, "a pad thrown up when the queue stopped moving");
            Crowd(camp, camps, "where the queue slept");
        }

        /// <summary>Highways joining the towns that stood, by the nearest, and to the port; the railway, if the world had one.</summary>
        void Links(PlannedPlace? main)
        {
            if (main != null && !_stood.Contains(main)) main = null;
            // Towns joined to each other and to the port: each to the nearest two joined before it, a tree plus a loop at each (L43).
            var hubs = _towns.ToList();
            if (main != null) hubs.Add(main);
            var joined = new List<PlannedPlace>();
            string big = _profile.Before == TechLevel.Low ? "road" : "highway";
            foreach (PlannedPlace h in hubs.OrderBy(h => h.Primary ? 0 : 1).ThenBy(h => h.Index))
            {
                foreach (PlannedPlace near in joined.OrderBy(j => _p.Dist(j.X, j.Z, h.X, h.Z)).Take(2))
                {
                    // The port is the network's main node, whatever the world's roads are like.
                    bool rural = _roll.Road == "track" && !h.Primary && !near.Primary;
                    _p.Links.Add(new PlannedLink(near.Index, h.Index, rural ? "track" : big, "between towns"));
                }
                joined.Add(h);
            }
            // The railway: from a depot to the next depot, and on to the port. Every line ends somewhere that was built for it.
            if (!Railed) return;
            var depots = _depots.Where(_stood.Contains).ToList();
            for (int k = 0; k + 1 < depots.Count; k++)
                _p.Links.Add(new PlannedLink(depots[k].Index, depots[k + 1].Index, "rail", "the line between the towns' depots"));
            if (main != null && depots.Count > 0)
                _p.Links.Add(new PlannedLink(depots.OrderBy(d => _p.Dist(d.X, d.Z, main.X, main.Z)).First().Index, main.Index, "rail", "the line to the port"));
            foreach (PlannedPlace works in _works.Where(_stood.Contains))
                if (depots.OrderBy(d => _p.Dist(d.X, d.Z, works.X, works.Z)).FirstOrDefault() is { } d)
                    _p.Links.Add(new PlannedLink(d.Index, works.Index, "rail", "a spur from the depot to the works"));
        }

        /// <summary>
        /// Shanty towns: survivors' shacks of salvage (the survivor hamlet's kit, laid out by the architect)
        /// where survivors would gather: round an old town's edge, by water. One on a world where people survive,
        /// more where its fall left many with nothing and where it is poor; none where nobody does. Each names
        /// the town it gathered round, the one with the best spot for it.
        /// </summary>
        void Shanties()
        {
            const string shack = "survivor_hamlet";
            int n = ShantiesWanted(_roll, _profile);
            // Round the clusters' towns, so a lone town stays alone; where every town stands alone, round them.
            var seats = _hosts.Count > 0 ? _hosts : Seats();
            if (n == 0 || seats.Count == 0 || !_lib.Families.Any(f => f.Id == shack) || !Stands(shack)) return;
            // Water near: the lowest, wettest ground round a spot is where people draw it.
            float ByWater(double x, double z)
            {
                int wet = 0;
                for (int a = 0; a < 8; a++)
                    if (_land.Wet(Wrap(x + Math.Cos(a * Math.PI / 4) * 260, _land.Width), Wrap(z + Math.Sin(a * Math.PI / 4) * 260, _land.Depth))) wet++;
                return -4f * Math.Min(wet, 3);
            }
            // A neighbour to the other villages too (L39: 0.4 to 1 km): round whichever town has the best spot for it.
            for (int i = 0; i < n; i++)
            {
                From(_seed, Step.Shanty, i);
                if (Village(seats, shack, ByWater) is not ({ } seat, var s)) continue;
                Region region = AddRegion(RegionKind.Hamlet, s.X, s.Z, 350, seat.Region);
                if (Add(shack, s.X, s.Z, region, "shanty", "survivors' shacks at an old town's edge", seat.Index) is { } p) _shanties.Add(p);
            }
        }

        /// <summary>A blast site: a crater with its ring of flattened ruins.</summary>
        bool Blast(string id) => _lib.Family(id) is { } f && f.Tier == PoiTier.Site && f.Tags.Contains("radiation");

        /// <summary>
        /// The rest of the theme's places round the settlements they'd have stood by, each round the seat with the fewest satellites, until
        /// every town has two at least (L40). Then the zones' country: of the civil minor places, a
        /// share (<see cref="Country"/>) stands out in a zone away from its settlements, as far as seating may move either clear of 1.5 km.
        /// </summary>
        void Fill()
        {
            int want = Math.Max(2, _towns.Count + _hamlets.Count);
            var hubs = Seats();
            for (int k = 0; k < 3 * want && (k < want || _towns.Any(t => _satellites[t.Index] < 2)); k++)
            {
                From(_seed, Step.Fill, k);
                if (Choose(_roll.Poi) is not { } id) break;
                if (hubs.Count == 0) continue;
                // (A settlement among them stands by a cluster's town, as a village does.)
                PlannedPlace near = (_lib.Family(id).Tags.Contains("settlement") && _hosts.Count > 0 ? _hosts : hubs).MinBy(h => _satellites[h.Index])!;
                // A blast site was the town's own strike: it lies just outside it.
                bool blast = Blast(id);
                if (Near(near, id) is { } s
                    && Add(id, s.X, s.Z, _p.Regions[near.Region], "fill", blast ? "where the strike on the town came down" : "part of the town's country", near.Index) is { } p)
                    _p.Links.Add(new PlannedLink(p.Index, near.Index, "track", "a track out to it"));
            }
            Countryside(0);
            _planned = _p.Places.Count;
        }

        /// <summary>
        /// The zones' country brought to its share (<see cref="Country"/>) of the civil minor places that are planned and not lost: those
        /// already that far out count (a works estate's, a big seat's ring's), the rest out in a zone, the seats in turn. Run as the plan is
        /// set out and again each round places are planned afresh (<see cref="Again"/>), so what found no ground leaves the share whole.
        /// </summary>
        void Countryside(int round)
        {
            var settled = _towns.Concat(_hamlets).Concat(_shanties).Where(p => !Lost(p)).ToList();
            var minor = _p.Places.Where(p => !Lost(p) && !settled.Contains(p) && !_ports.Contains(p) && !_lib.Family(p.Family).Tags.Contains("settlement")).ToList();
            int far = minor.Count(p => settled.All(h => _p.Dist(h.X, h.Z, p.X, p.Z) > 1500)), all = minor.Count;
            for (int k = 0; _seats.Count > 0 && far < Country * all && k < 4 * Math.Max(2, settled.Count); k++)
            {
                From(_seed, Step.Country, k, round);
                if (Afield(_seats[k % _seats.Count], Choose(_roll.Poi)) != null)
                {
                    far++;
                    all++;
                }
            }
        }

        /// <summary>How many places the plan set out before any that found no ground was planned again (the share of breaks is of these).</summary>
        int _planned;

        /// <summary>The zones' country: each place out in its seat's zone, with the seat whose zone it stands in.</summary>
        readonly List<(PlannedPlace Place, PlannedPlace Seat)> _country = new();

        /// <summary>One of the theme's places out in a seat's zone, clear of its settlements by 1.5 km as far as seating may move either.</summary>
        PlannedPlace? Afield(PlannedPlace seat, string? id)
        {
            if (id == null || CountrySpot(seat, id) is not { } s || Add(id, s.X, s.Z, null, "fill", "out in the town's country", -1) is not { } p) return null;
            _p.Links.Add(new PlannedLink(p.Index, seat.Index, "track", "a track out to it"));
            _country.Add((p, seat));
            return p;
        }

        /// <summary>A spot out in a seat's zone, clear of its settlements by 1.5 km as far as seating may move either, as far from all planned there as it can be.</summary>
        (double X, double Z)? CountrySpot(PlannedPlace seat, string id)
        {
            Region zone = _p.Regions.First(r => r.Kind == RegionKind.Zone && r.Town == seat.Region);
            var settled = _towns.Concat(_hamlets).Concat(_shanties).Where(p => !Lost(p)).ToList();
            // (Spread over its zone as the wild is over the world: each as far from what is planned there as it can be.)
            var planned = _p.Places.Where(p => !Lost(p) && _p.Dist(zone.X, zone.Z, p.X, p.Z) <= zone.Radius).ToList();
            return Spot(zone.X, zone.Z, 0, zone.Radius - ReachOf(_lib.Family(id)) - RegionPlan.Settle, id, (x, z) => settled.Any(h => _p.Dist(h.X, h.Z, x, z) < 1500 + 2 * RegionPlan.Settle)
                ? float.PositiveInfinity : -(float)planned.Select(p => _p.Dist(p.X, p.Z, x, z)).DefaultIfEmpty(0).Min());
        }

        /// <summary>
        /// Each zone's reach: out to the edge of the farthest place that stood in it (each place in the zone it's nearest), so its land
        /// is what its settlements, their satellites and its country cover, and the zones' share of the land comes from that; a zone
        /// nothing stood in has none.
        /// </summary>
        void Reach()
        {
            var zones = _p.Regions.Where(r => r.Kind == RegionKind.Zone).ToList();
            if (zones.Count == 0) return;
            var need = new double[zones.Count];
            foreach (PlannedPlace p in _stood)
            {
                int k = Enumerable.Range(0, zones.Count).MinBy(i => _p.Dist(zones[i].X, zones[i].Z, p.X, p.Z));
                need[k] = Math.Max(need[k], _p.Dist(zones[k].X, zones[k].Z, p.X, p.Z) + p.Reach);
            }
            for (int i = 0; i < zones.Count; i++) zones[i].Radius = need[i];
        }

        /// <summary>
        /// The wild, out between the zones on one even rule of its own (DF r6, as Dwarf Fortress spreads its caves): the wrecks, the
        /// theme's wild kinds (as many, against the civil places planned, as the theme's odds give them) and the share of places that
        /// break from the theme, each on the open ground outside every zone, as far out of every zone as seating may move it
        /// (<see cref="Shift"/>): in its own drawn order, the first spot as far from anything as an even share of the dry land puts
        /// places, else the furthest; so a place planned elsewhere moves only the wild round it.
        /// </summary>
        void Wild()
        {
            var wild = new List<(string Family, string Role, string Why, bool Breaks)>();
            for (int k = 0, n = Count("wreck_field"); k < n; k++) wild.Add(("crashed_freighter", "wreck", "it came down here", false));
            // The theme's odds, each kind in its age's form the world can stand: its wild kinds' share of them is their share of its places.
            var kinds = new Dictionary<string, float>();
            float all = 0f;
            foreach (var (id, w) in _roll.Poi)
                if (_profile.ForAge(_lib, _lib.Family(id), Hash.Of(id)) is { } aged && Stands(aged.Id))
                {
                    all += w;
                    if (Wild(aged.Id)) kinds[aged.Id] = kinds.GetValueOrDefault(aged.Id) + w;
                }
            float share = all > 0f ? kinds.Values.Sum() / all : 0f;
            From(_seed, Step.Wild);
            for (int k = 0, n = share < 1f ? (int)Math.Round(_planned * share / (1f - share)) : 0; k < n; k++)
                if (_roll.Pick(kinds, _r) is { } id) wild.Add((id, "wild", "nobody's, out in the wild", false));
            int breaks = BreaksAllowed(_planned + wild.Count, _roll.Break);
            var known = new HashSet<string>(_p.Places.Take(_planned).Select(p => p.Family).Concat(kinds.Keys));
            // On a world a war struck, its blasts came down on what they aimed at: never one out in the empty land.
            bool war = _roll.All(LayerKind.Fall).Any(f => _lib.Strikes.For(f.Id) != null);
            var strangers = _lib.Families.Where(f => !f.Space && !f.Tags.Contains("flavour") && !f.Tags.Contains("scrappy") && !f.Tags.Contains("evacuation") && f.Tier != PoiTier.Spaceport
                                                     && !known.Contains(f.Id) && !f.Tags.Contains("grand") && Stands(f.Id) && !(war && Blast(f.Id))).ToList();
            for (int k = 0; k < breaks && strangers.Count > 0; k++)
                wild.Add((strangers[Math.Max(0, _r.PickWeighted(strangers.Select(f => 1f + (int)f.Rarity * 0.8f + f.Ominous * 2f).ToList()))].Id, "break", "nobody planned this", true));
            var zones = _p.Regions.Where(r => r.Kind == RegionKind.Zone).ToList();
            bool Out(double x, double z, double edge) => zones.All(r => _p.Dist(r.X, r.Z, x, z) > r.Radius + edge);
            var ground = Enumerable.Range(0, _open.Count).Where(i => Out(_open[i].X, _open[i].Z, 0)).ToList();
            var planned = _p.Places.Where(p => !Lost(p)).ToList();
            var far = _open.Select(o => planned.Select(p => _p.Dist(p.X, p.Z, o.X, o.Z)).DefaultIfEmpty(double.MaxValue).Min()).ToArray();
            // How far apart the places stand where each has an even share of the dry land.
            double even = Cell * Math.Sqrt(_open.Count / (Math.PI * Math.Max(1, _planned + wild.Count)));
            for (int k = 0; k < wild.Count; k++)
            {
                var (family, role, why, odd) = wild[k];
                From(_seed, Step.Wild, k + 1);
                double reach = ReachOf(_lib.Family(family)), half = reach + Shift(reach);
                PlannedPlace? placed = null;
                // (A draw for every open spot, out of the zones or not, so a zone's reach shifts no draw.)
                var draw = _open.Select(_ => _r.Float()).ToArray();
                foreach (int i in ground.OrderBy(i => far[i] >= even ? draw[i] : 2 - far[i] / even).Take(6))
                    if (Spot(_open[i].X, _open[i].Z, 0, 700, family, (x, z) => Out(x, z, half) ? 0f : float.PositiveInfinity) is { } s
                        && (placed = Add(family, s.X, s.Z, null, role, why, -1, wild: true)) != null) break;
                if (placed == null) continue;
                placed.Breaks = odd;
                foreach (int i in ground) far[i] = Math.Min(far[i], _p.Dist(placed.X, placed.Z, _open[i].X, _open[i].Z));
            }
        }
    }
}
