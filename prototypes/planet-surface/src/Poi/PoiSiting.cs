using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Claims;
using GalHack.Terrain;
using Planets.Gen;
using PoiGenerator.Gen;
using TerrainDigging.Terrain;
using BuildContext = PlanetSurface.World.BuildContext;
using PBiome = PoiGenerator.Gen.Biome;
using GBiome = Planets.Gen.Biome;
using PInt3 = PoiGenerator.Gen.Int3;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace PlanetSurface.Poi;

/// <summary>The POI generator's authored data (kits, families, rosters, loot, logs), read in place from its prototype.</summary>
public sealed class PoiCatalog
{
    public readonly PoiLibrary Library;

    PoiCatalog(PoiLibrary library) => Library = library;

    /// <summary>Loads every *.kit and *.txt under the POI generator's data folder.</summary>
    public static PoiCatalog Load(string dataDir)
    {
        var files = new List<(string, string)>();
        foreach (string path in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
            if (path.EndsWith(".kit") || path.EndsWith(".txt"))
                files.Add((Path.GetFileName(path), File.ReadAllText(path)));
        return new PoiCatalog(PoiLibrary.Load(files));
    }
}

/// <summary>One point of interest placed on a planet and seated in its terrain.</summary>
public sealed class PoiSite
{
    /// <summary>
    /// Its ID (ARCHITECTURE.md 4): opaque, carrying no location, made from its cell under its world's key by the world it is set
    /// down in as that world arrives (<c>WorldManager.Identify</c>); 0 for a place no world holds (a test's). What it remembers, how it
    /// stands with you and what its caches roll are keyed by it.
    /// </summary>
    public ulong Id;
    public string Name = "";
    /// <summary>The world's main starport: the network's main node.</summary>
    public bool Primary;
    public FamilyDef Family;

    // ---- the place itself, built when first wanted ------------------------------------------------
    // A world sets its places down from their layouts (footprint, way in, gates); spawning one (its state, its
    // dressing, who is in it) and fitting it to the world waits until it is wanted, on whatever thread wants it,
    // and comes out the same from its seed whenever that is.

    /// <summary>
    /// The place as laid out: what the world is set down by. A part of a typed place (<see cref="Whole"/>) is laid out only when it is
    /// built (<see cref="Build"/>, both under one lock): a read never lays one out (null while <see cref="Pending"/>), so nothing that
    /// looks over a world's places makes their layouts (T2.6; <see cref="LaidUnasked"/> is the proof's).
    /// </summary>
    public Layout Layout
    {
        get => _layout;
        set => _layout = value;
    }
    Layout _layout;

    void LayOut()
    {
        lock (_building)
        {
            if (_layout != null || Lay == null) return;
            // A layout that throws leaves the place with none (the world is set down round it), and building the place throws
            // that fault, so whatever builds it reports it with its world: never a place gone with no word why.
            try { _layout = Lay(); }
            catch (Exception e) { _layoutFault = e; }
            Lay = null;
        }
    }
    Exception _layoutFault;
    /// <summary>Lays the place out, for one whose layout waits until it is wanted (null once laid).</summary>
    public Func<Layout> Lay;
    /// <summary>Its layout hasn't been made yet: it is made when the place is built.</summary>
    public bool Pending => _layout == null && Lay != null;
    /// <summary>
    /// It has a layout, or one waiting to be made when it is built: a place the game builds (the slice's PoiPlaces.Next starts only
    /// these, and anything that builds a place as the game would asks this). False for a place whose layout failed, and for one its
    /// siting carved into the ground itself (a buried one: no layout and nothing to make).
    /// </summary>
    public bool Laid => _layout != null || Lay != null;
    /// <summary>
    /// The cells its plan fills: what making it costs goes by these. A part of a typed place has those of the box it was planned with, for
    /// good: its own layout is made on a worker, so going by that would answer by how far the worker had got. (A control tower's cab stands
    /// out over its box, 140 cells past it.)
    /// </summary>
    public int Filled { get => _filled ??= Whole == null && _layout != null ? _layout.Modules.Sum(m => m.Shape.Occupied.Count) : 0; init => _filled = value; }
    int? _filled;
    /// <summary>A typed place's part its first build found laid out already: something other than its build laid it out (tests).</summary>
    public bool LaidUnasked { get; private set; }
    /// <summary>The load of the world it was set down on, which counts what is laid out or built unasked while it loads.</summary>
    public PlaceLoad Load = PlaceLoad.None;
    /// <summary>The typed place it is a part of (an airfield's terminal, a hangar, a fence run), or null.</summary>
    public TypedPlace Whole;
    public PoiState State;
    /// <summary>Who the world put in it (null where nobody is).</summary>
    public OccupancyRoll Occupancy;
    /// <summary>Spawns the place from its layout.</summary>
    public Func<PoiInstance> Make;
    /// <summary>What fits the spawned place to its world, in order (blasted, settled on the real ground, grown over).</summary>
    public readonly List<Action<PoiInstance>> Fit = new();
    /// <summary>Fires once a place is built (on the thread that built it).</summary>
    public static event Action<PoiSite> Made;
    readonly object _building = new();
    volatile PoiInstance _inst;

    /// <summary>The place, or null until it has been built. Its blocks may be let go while it doesn't stand (<see cref="DropGrid"/>): <see cref="Instance"/> has them.</summary>
    public PoiInstance Built => _inst;

    /// <summary>What of its ground has anything solid over it, or null until it has been built: made by its one first build, whoever wants it, and kept when its blocks go, so nothing makes them again to ask.</summary>
    public StoodOver Over => _over;
    volatile StoodOver _over;

    /// <summary>The fingerprint of the place's grid as first built (<see cref="BlockGrid.Print"/>): one made again must match it.</summary>
    public ulong GridPrint { get; private set; }

    /// <summary>
    /// The place, built now if it isn't yet, its blocks made again if they were let go (blocking): for whatever really needs its blocks.
    /// Null for a place its siting rule made (<see cref="Generated"/> false: no generator's place to build).
    /// </summary>
    public PoiInstance Instance
    {
        get
        {
            if (!Generated) return null;
            if (_inst == null) Load.Unasked();
            return Build();
        }
        set
        {
            // A place made whole already (a city's lots, a test's): its layout and state are its own.
            _inst = value;
            Layout = value?.Layout;
            State = value?.State ?? State;
        }
    }

    /// <summary>
    /// The place's blocks, built or made again if they were let go, for whatever reads them on any thread: the grid handed back is the
    /// caller's to hold, so <see cref="DropGrid"/> on the main thread lets the place's own go, never the one a worker is reading
    /// (reading <c>Instance.Blocks</c> twice could find it gone in between).
    /// </summary>
    public BlockGrid Grid()
    {
        if (_inst == null) Load.Unasked();
        if (_inst?.Blocks is { } held) return held;
        lock (_building) return Build().Blocks;
    }

    /// <summary>Builds the place (once; later calls wait for it or return it), its blocks made again if they were let go.</summary>
    public PoiInstance Build()
    {
        if (_inst is { Blocks: not null } done) return done;
        lock (_building)
        {
            if (_inst is { } built)
            {
                if (built.Blocks == null) Regrid(built);
                return built;
            }
            if (Whole != null && _layout != null) LaidUnasked = true;
            LayOut(); // wanted: built, so laid out first
            if (_layoutFault != null) throw new InvalidOperationException($"{Name} has no layout: it threw as it was laid out", _layoutFault);
            PoiInstance inst = Spawn();
            GridPrint = inst.Blocks.Print();
            _over = new StoodOver(inst.Blocks, inst.Layout);
            _inst = inst;
        }
        Made?.Invoke(this);
        return _inst;
    }

    PoiInstance Spawn()
    {
        PoiInstance inst = Make();
        foreach (Action<PoiInstance> f in Fit) f(inst);
        return inst;
    }

    /// <summary>
    /// The place's blocks made again from its plan and seed (its layout and spawn, never planned again), on whatever thread wants
    /// them; one that comes out unlike the first is counted against the world's load (<see cref="PlaceLoad.RegridsUnlike"/>).
    /// </summary>
    void Regrid(PoiInstance built)
    {
        BlockGrid again = Spawn().Blocks;
        Load.Regridded(again.Print() == GridPrint, Name);
        built.Blocks = again;
    }

    /// <summary>
    /// Lets the place's blocks go while it doesn't stand (they are most of what a built place holds, and a world builds every
    /// place in sight for its far drawing); everything else of it stays. A place made whole (a city's lot: no plan to spawn it
    /// from again) keeps them.
    /// </summary>
    public void DropGrid()
    {
        lock (_building)
            if (_inst != null && Make != null) _inst.Blocks = null;
    }

    /// <summary>World cell of the POI grid's origin: x and z canonical, y the pad surface.</summary>
    public TInt3 Origin;

    /// <summary>The cells the place occupies, above and below ground (anchored by the terrain).</summary>
    public CellBox Footprint;

    public TerrainStamp Stamp;

    /// <summary>Stamps that ground the place beyond its pad: a crater bowl, terraces, an approach cut, a tilt that half-buries a ruin, an impact furrow. Applied after the pad.</summary>
    public List<TerrainStamp> Extra = new();

    /// <summary>Every stamp this place lays, pad first.</summary>
    public IEnumerable<TerrainStamp> Stamps => Extra.Prepend(Stamp);

    /// <summary>A ruin sunk into rising ground (its back walls are meant to be in the earth; its rooms stay open).</summary>
    public bool HalfBuried;

    /// <summary>Where it was fitted: ridge, valley, hillside or flat, and how much ground was cut and filled.</summary>
    public string Siting = "";
    public float CutFill;

    /// <summary>The cell a visitor stands in outside the way in, in world cells.</summary>
    public TInt3 Entrance;

    /// <summary>A typed place's part: the cell of its way in, in world cells, by its plan and so before it is laid out (null for a run of fence, and for any other place).</summary>
    public TInt3? WayIn;

    public TInt3 World(PInt3 local) => new(Origin.X + local.X, Origin.Y + local.Y, Origin.Z + local.Z);

    // ---- what a road, rail or power network needs to join the place up (read-only) ----------

    /// <summary>Quarter turns about y the place was turned by when seated. Places sit as generated today (0); the field is here so a network never assumes it.</summary>
    public int Rotation;

    /// <summary>The middle of the footprint, in world metres (x, z canonical).</summary>
    public (double X, double Z) Center => ((Stamp.MinX + Stamp.MaxX) * 0.5, (Stamp.MinZ + Stamp.MaxZ) * 0.5);

    /// <summary>How much it matters to a network: city, spaceport, town, base, outpost, camp, site, wreck.</summary>
    public PoiTier Tier => Family.Tier;

    /// <summary>Held by a faction (its core is live, or its people are home): its own infrastructure works.</summary>
    public bool FactionHeld => Family.HasCore(State) || (Family.Faction != GalHack.Claims.Faction.None && State == PoiState.Active);

    /// <summary>A blast site's ground zero in world metres (its radii are in <c>Layout.Extras.Blast</c>): for the dead-zone ground tint and the world work.</summary>
    public (double X, double Z)? GroundZero => !Pending && Layout?.Extras.Blast is { } z ? (Origin.X + z.Center.X + 0.5, Origin.Z + z.Center.Z + 0.5) : null;

    /// <summary>A settlement's or civilian place's townsfolk data (spots, links, routes, people, animals, area), in local cells; null elsewhere.</summary>
    public Townsfolk Townsfolk => Instance.Townsfolk;

    /// <summary>The ways in a road can end at: the main entrance, fence gates, collapse breaches. World cells and the way out.</summary>
    public IReadOnlyList<PoiGate> Gates = Array.Empty<PoiGate>();

    /// <summary>What the world's plan wanted here, and why (null where a place stands without one).</summary>
    public PlannedPlace Planned;

    /// <summary>The plan the place was set down by (null on a world without one).</summary>
    public RegionPlan Plan;

    /// <summary>The want of its world's set it answers (the start's bunker, a test's place), or null for a place of the roll's plan.</summary>
    public PlanetSurface.Skies.PlaceWant Want;

    /// <summary>A place its siting rule made (siting buried: the sleepers' bunker), which whoever plays the world sets down; null for any other.</summary>
    public BuriedPlan Buried;

    /// <summary>
    /// The place generator's: laid out, built and drawn by the world's place layers. False for a place its siting rule made
    /// (<see cref="Buried"/>), which has no layout of the generator's.
    /// </summary>
    public bool Generated => Buried == null;
}

/// <summary>A way into a place, for a network to connect to: where you stand outside it, and which way is out (a fence gate gives the axis through it; 0, 0 when any way is).</summary>
public readonly record struct PoiGate(string Kind, TInt3 Cell, int OutX, int OutZ);

/// <summary>
/// One world's load (StartTest's counts): from its build until the game first plays there (<see cref="End"/>), a place built because
/// something read it unasked is counted. Each world's own, in its <see cref="PlanetSurface.World.BuildContext"/>.
/// </summary>
public sealed class PlaceLoad
{
    volatile bool _ended;
    int _unasked;

    /// <summary>A place set down by no world's build (a test's own): nothing counted.</summary>
    public static readonly PlaceLoad None = new() { _ended = true };

    public bool Loading => !_ended;

    /// <summary>Places built by a read of their <see cref="PoiSite.Instance"/> nobody asked for while it loaded: must stay 0.</summary>
    public int UnaskedBuilds => System.Threading.Volatile.Read(ref _unasked);

    /// <summary>The game plays there now: what is built from here on isn't counted.</summary>
    public void End() => _ended = true;

    /// <summary>Where the first unasked build came from (its stack), for the check that fails on it; null while there is none.</summary>
    public string FirstUnasked { get; private set; }

    internal void Unasked()
    {
        if (_ended) return;
        if (System.Threading.Interlocked.Increment(ref _unasked) == 1) FirstUnasked = Environment.StackTrace;
    }

    int _regrids, _unlike;

    /// <summary>Places whose blocks were made again after being let go, and how many came out unlike the first (must stay 0), the first such.</summary>
    public int Regrids => System.Threading.Volatile.Read(ref _regrids);
    public int RegridsUnlike => System.Threading.Volatile.Read(ref _unlike);
    public string FirstUnlike { get; private set; }

    internal void Regridded(bool alike, string site)
    {
        System.Threading.Interlocked.Increment(ref _regrids);
        if (!alike && System.Threading.Interlocked.Increment(ref _unlike) == 1) FirstUnlike = site;
    }
}

/// <summary>
/// Places POIs on a planet with the POI generator's own placement rules, then fits each one to
/// the real terrain and seats it:
/// 1. A placement map of the whole planet: biomes from the planet's own, faction territories,
///    and rich ground where the deposit map has a signature resource.
/// 2. The world's own layer roll (<see cref="WorldRoll"/>, lived on or not) decides its places, and
///    <see cref="RegionPlan"/> lays them out: its towns and what served them, its wrecks, the country
///    between, and the roll's share of places that don't belong (T2.6: one path for every world).
/// 3. Each place is then fitted within a short walk of its cell to ground that suits it, by its
///    family's siting: a garrison or an observatory on high ground with a view (ridge, peak), a
///    mine at the foot of a slope it can dig into (valley, hillside), an airfield on wide level
///    ground (open), a farm on the flattest (flat), a wreck wherever it came down (any). Cut and
///    fill are bounded everywhere; water, rivers and the seams are off limits.
/// 4. The pad: a <see cref="TerrainStamp"/> levels the footprint and an apron at the floor's
///    height (cutting high ground, filling low) and keeps rooms below ground open.
/// Deterministic from the planet seed.
/// </summary>
public static partial class PoiSiting
{
    public const double RegionSize = 3200;   // metres around the landing site (kept for callers; placement now covers the planet)
    const float CellSize = 40f;
    /// <summary>Placement cells over the whole planet, in metres.</summary>
    const float WorldCell = 160f;
    const float Apron = 4f;
    const float MaxCutFill = 16f;
    const double SearchRadius = RegionPlan.Settle;
    const double SeamMargin = 320;           // keeps POIs clear of the ghost band either side of a seam

    /// <summary>The layer type a world's kind links to (its <c>arch</c>: the generator's kind and variant, a barren body's by what it is made of).</summary>
    public static WorldLayer LinkedType(PoiLibrary lib, PlanetSpec spec, string variant) =>
        lib.Layers.FirstOrDefault(l => l.Kind == LayerKind.Type && l.Arch == $"{spec.Archetype.ToString().ToLowerInvariant()}.{variant.Replace(' ', '_')}");

    /// <summary>What the planet already is, for its world roll: the type its terrain is made as, its air by the breathing rule, and its warmth before any fall by its one temperature field.</summary>
    static WorldRoll.Given Given(PoiLibrary lib, PlanetSpec spec, string variant, BuildContext build)
    {
        var given = new WorldRoll.Given();
        // Its climate before its fall is its orbit's, its air's and its type's (ClimateField): the climate value of that word.
        given.Facts["temp"] = ClimateField.Of(spec).TempBefore;
        given.Facts["life"] = spec.Life == Life.None ? "none" : "some";
        // Its air by the one breathing rule (open, thin, foul or none: sealed-places-spec 1, the rule decides, not the kind's word).
        string air = PlanetSurface.World.BreathingRule.Shared.AirWord(spec);
        given.Set(LayerKind.Air, air);
        // Its type is the one its kind links to, unless its body's air rules that out (a heated moon with none): then rolled.
        if (LinkedType(lib, spec, variant) is { } type && type.Allowing("air", air)) given.Set(LayerKind.Type, type.Id);
        // What a new game or a test forces (the theme, the fall, mid-collapse or not).
        build.Force.Into(given);
        return given;
    }

    /// <summary>
    /// A world's one roll, lived on or not (a world nobody lived on rolls its wild layers): its places are laid out from it, and its
    /// flora, creatures, sky and sound read it. The same planet, profile, build and depth always roll the same. Null only without a library.
    /// </summary>
    public static WorldRoll LayersOf(PoiLibrary lib, PlanetSpec spec, WorldProfile profile, BuildContext build, float depth = -1f)
    {
        if (lib == null || profile == null) return null;
        return WorldRoll.Roll(lib, Hash.Of(spec.Seed, 0x4C41), spec.Archetype.ToString(), profile, Given(lib, spec, Archetypes.For(spec).VariantName, build), depth);
    }

    /// <summary>What a world's roll says its fall did to its climate (<see cref="ClimateShift.Of"/>): its temp0/temp and water0/water facts. None without a roll.</summary>
    public static ClimateShift ShiftOf(WorldRoll roll, PlanetSpec spec) => roll == null ? ClimateShift.None
        : ClimateShift.Of(ClimateField.Of(spec).BaseBeforeC, roll.Fact("temp0"), roll.Fact("temp"), roll.Fact("water0"), roll.Fact("water"));

    /// <summary>
    /// Deeper in the galaxy the finds are rarer: a place there is now and then one step rarer than it
    /// rolled (bigger, with better caches), up to one in three at the core. Nothing changes where the depth isn't known.
    /// </summary>
    static Rarity Deeper(Rarity r, float depth, ulong seed)
    {
        if (depth <= 0f || r >= Rarity.Exotic) return r;
        return new Rng(Hash.Of(seed, 0x44454550)).Chance(depth * 0.35f) ? r + 1 : r;
    }

    /// <param name="profile">the world's profile as its roll has it (<see cref="WorldProfile.With"/>)</param>
    /// <param name="roll">its one roll (<see cref="LayersOf"/>); null: no plan, only the wants</param>
    public static List<PoiSite> Place(PoiCatalog catalog, WorldMap map, PlanetTerrainSource bare, LandingSite landing, BuildContext build, WorldProfile profile, WorldRoll roll)
    {
        PlanetSurface.Skies.Requirements set = build.Set;
        LastPlanned = LastSkipped = LastUnseated = LastTyped = 0;
        LastTypedMs = 0;
        LastLayoutMs = LastSeatMs = 0;
        PoiLibrary lib = catalog.Library;
        PlanetSpec spec = map.Spec;
        // The whole planet as the planner sees it.
        int cellsX = Math.Max(8, (int)(map.WidthMeters / WorldCell)), cellsZ = Math.Max(4, (int)(map.HeightMeters / WorldCell));
        PlanetMap pmap = build.Times.Time("places: placement map", () => BuildPlacementMap(map, 0, 0, cellsX, cellsZ, WorldCell, Hash.Of(spec.Seed, 0x504F49)));
        LastPlanMs = LastSetDownMs = 0;
        var sites = new List<PoiSite>();
        // The places its set wants (a start's, a test's), each by its family's own rule, before the plan's: the roll and plan drew
        // nothing for them, so the plan's places only keep clear of them. A want whose rule needs what is laid (siting buried) is sited
        // last of all, on the finished ground (PlaceBuried).
        for (int n = 0; n < set.Places.Length; n++)
            if (!IsBuried(lib, set.Places[n]))
                sites.AddRange(Wanted(build, spec, n, (out string why) => SeatWanted(lib, set.Places[n], n, map, bare, landing, profile, build, sites, out why)));
        // Every world is laid out by the plan of its own roll, lived on or not (T2.6), and set down as it is planned (a plan with few
        // places sets down those, and none is a world with none).
        if (roll != null)
        {
            var settler = new Settler(lib, roll, map, bare, landing, profile, sites, build.Times);
            var planClock = System.Diagnostics.Stopwatch.StartNew();
            RegionPlan.Make(lib, new PlanetLand(map, bare, pmap), roll, profile, Hash.Of(spec.Seed, 0x4E41), (landing.X, landing.Y), settler.Settle);
            LastSetDownMs = settler.Ms;
            LastPlanMs = planClock.Elapsed.TotalMilliseconds - LastSetDownMs;
            build.Times.Add("places: plan", LastPlanMs);
            build.Times.Add("places: set down rest", LastSetDownMs - LastLayoutMs - LastSeatMs);
        }
        return sites;
    }

    /// <summary>
    /// The wants of a world's set whose rule needs what is laid (siting buried: the sleepers' bunker), sited last of all in the set's
    /// order, each on the finished ground among the places and all else laid on the world, the one before it too (the caller lays each
    /// one's ground before it asks for the next).
    /// </summary>
    /// <param name="n">which of the set's wants</param>
    /// <param name="stands">whether anything laid on the world stands within a distance of a point (x, z, metres)</param>
    public static PoiSite PlaceBuried(PoiCatalog catalog, WorldMap map, PlanetTerrainSource laid, LandingSite landing, BuildContext build, int n, IReadOnlyList<PoiSite> sites, Func<double, double, float, bool> stands) =>
        !IsBuried(catalog.Library, build.Set.Places[n]) ? null
        : Wanted(build, map.Spec, n, (out string why) => SeatBuried(catalog.Library.Families.First(f => f.Id == build.Set.Places[n].Family), map, laid, landing, PlanetSurface.World.BreathingRule.Shared.FreeAir(map.Spec), sites, stands, out why)).Single();

    static bool IsBuried(PoiLibrary lib, PlanetSurface.Skies.PlaceWant want) => lib.Families.FirstOrDefault(f => f.Id == want.Family)?.Buried == true;

    delegate List<PoiSite> Seating(out string why);

    /// <summary>One of a set's wants seated, timed and named in its build's phase; where none stands, <see cref="PlaceWantUnmet"/>.</summary>
    static List<PoiSite> Wanted(BuildContext build, PlanetSpec spec, int n, Seating seat)
    {
        PlanetSurface.Skies.PlaceWant want = build.Set.Places[n];
        string was = build.Phase, why = null;
        build.Phase = $"places: siting {want.Family}";
        List<PoiSite> made = build.Times.Time(build.Phase, () => seat(out why)) ?? throw new PlaceWantUnmet(spec, want, why);
        foreach (PoiSite s in made) s.Want = want;
        build.Phase = was;
        return made;
    }

    /// <summary>A world's set wants a place that cannot stand there (its want, and why): the world is never built. A start's game counts it no start.</summary>
    public sealed class PlaceWantUnmet : InvalidOperationException
    {
        public readonly PlanetSurface.Skies.PlaceWant Want;

        public PlaceWantUnmet(PlanetSpec spec, PlanetSurface.Skies.PlaceWant want, string why) : base($"{spec}: its set wants {want}, and none stands: {why}") => Want = want;
    }

    /// <summary>
    /// A wanted place (<see cref="PlanetSurface.Skies.PlaceWant"/>) set down by its family's own rule, nearest the landing site its
    /// band allows: a typed family planned as its type round a point of the band's near edge; any other laid out from a salt of its
    /// own and seated on the first ring of the band, outward, with room. Its state, variant, people and temper as asked, else as
    /// its family has them. Its parts, or null when none stands.
    /// </summary>
    static List<PoiSite> SeatWanted(PoiLibrary lib, PlanetSurface.Skies.PlaceWant want, int n, WorldMap map, PlanetTerrainSource bare, LandingSite landing,
        WorldProfile profile, BuildContext build, List<PoiSite> sites, out string why)
    {
        why = null;
        PlanetSurface.Skies.Requirements set = build.Set;
        FamilyDef family = lib.Families.FirstOrDefault(f => f.Id == want.Family) ?? throw new InvalidOperationException($"a wanted place: no family {want.Family}");
        if (want.Type != null && !family.Types.Contains(want.Type)) { why = $"{family.Id} is never a {want.Type}"; return null; }
        if (want.Mood != null && !family.Tags.Contains("settlement")) { why = $"{family.Id} is no settlement: only a settlement's people have a temper"; return null; }
        if (want.Variant is int asked && (asked < 0 || asked >= family.Variants.Count)) { why = $"{family.Id} has {family.Variants.Count} variants"; return null; }
        double w = map.WidthMeters, h = map.HeightMeters;
        // Its band as asked (none asked: anywhere); its search starting where it would stand first, 2 km out for a typed place, 700 m for one alone.
        double from = want.From ?? (family.Types.Count > 0 ? 2000 : 700);
        double Away(PoiSite p) => Dist(p.Center.X, p.Center.Z, landing.X, landing.Y, w, h);
        bool InBand(PoiSite p) => Away(p) >= (want.From ?? 0) && Away(p) <= want.To;
        PoiState state = want.State ?? (family.Core == CoreRule.Owned || family.Tags.Contains("settlement") ? PoiState.Active : PoiState.Abandoned);
        // Its spawn from a salt of its own; the first of that and its next rolls with the temper asked.
        ulong spawn = Hash.Of(map.Spec.Seed, 0xF0CE + n);
        if (want.Mood is Mood mood)
        {
            for (ulong k = 1; k < 64 && Dressing.MoodFor(spawn) != mood; k++) spawn = Hash.Of(Hash.Of(map.Spec.Seed, 0xF0CE + n), k);
            if (Dressing.MoodFor(spawn) != mood) { why = $"no spawn of temper {mood} in 64 rolls"; return null; }
        }
        int variant = want.Variant ?? (profile != null && family.Variants.Count > 1 ? profile.Variant(family, state, new Rng(spawn)) : 0);
        if (family.Types.Count > 0)
        {
            // (A typed place is built by people and served by their roads: never on a world nobody lived on, which lays none.)
            if (profile is not { Inhabited: true }) { why = "a typed place on a world nobody lived on"; return null; }
            // (Its search weighs the whole world's ground, nearest the point asked first: none there is none anywhere.)
            TypedPlace last = null;
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                TypedPlace typed = SeatTypeNear(lib, family, variant, state, spawn, profile, bare, map, Mathx.WrapX(landing.X + Math.Cos(a) * from, w), Mathx.Wrap(landing.Y + Math.Sin(a) * from, h), landing, sites, want.Type);
                if (typed == null) break;
                if (InBand(typed.Anchor)) return typed.Parts;
                last = typed;
            }
            why = last != null ? $"its {last.Sketch.Type.Id} stands only {Away(last.Anchor):F0} m from the landing site, out of its band" : $"no ground anywhere for its type ({LastTypedRejects})";
            return null;
        }
        TechLevel? age = profile == null || WorldProfile.Unbuilt(family) ? null : profile.LevelFor(family, state);
        Layout layout = PoiFactory.SpawnLayout(lib, family, variant, family.Rarity, Hash.Of(map.Spec.Seed, 0xF0CE + n), new LayoutHints(Dir.North, age, Ruin: profile?.Ruin), out why);
        if (layout == null) return null;
        var carving = new Carving(layout);
        // Rings 240 m apart from the band's near edge, twelve spots round each, out to its far edge or half the world; a spot taken
        // is one whose middle stands in the band (a seat moves a little to fit).
        double most = Math.Min(want.To, h / 2);
        for (double r = from; r <= most; r += 240)
            for (int k = 0; k < 12; k++)
            {
                double a = k * Math.PI / 6;
                if (Seat(layout, carving, state, family, bare, map, Mathx.WrapX(landing.X + Math.Cos(a) * r, w), Mathx.Wrap(landing.Y + Math.Sin(a) * r, h), landing, sites) is not { } site || !InBand(site)) continue;
                site.Occupancy = want.Occupancy;
                site.Make = () => PoiFactory.Spawn(lib, layout, state, spawn, profile, want.Occupancy);
                return new List<PoiSite> { site };
            }
        why = $"no ground for it from {from:F0} to {most:F0} m";
        return null;
    }

    /// <summary>Each blast site's own blast, at world scale: its crater is the place, its reach the land round it.</summary>
    public static List<Strike> SiteBlasts(IEnumerable<PoiSite> sites) =>
        sites.Where(s => s.GroundZero != null).Select(s => Strike.FromSite(s.GroundZero!.Value.X, s.GroundZero.Value.Z, s.Layout.Extras.Blast!, s.Family.Id)).ToList();

    /// <summary>
    /// Places inside a blast's reach take the blasted decay: roofs gone, the walls that faced ground
    /// zero stripped, interiors burnt, by how close they stand. Every blast is one record
    /// (<see cref="Strike"/>), so the decay, the dead ground and the map's craters agree. Where two
    /// reach a place, the nearer and harder one did it.
    /// </summary>
    public static void Blast(IReadOnlyList<PoiSite> sites, IReadOnlyList<Strike> blasts, double width, double height)
    {
        if (blasts.Count == 0) return;
        // Each place takes its blast on its own blocks only, when it is built: a nuclear war's city goes a building to a core.
        foreach (PoiSite o in sites)
        {
            if (o.GroundZero != null) continue; // a blast site is its own crater
            float best = 0f, bx = 0f, bz = 0f;
            Strike by = null;
            foreach (Strike b in blasts)
            {
                double dx = Mathx.WrapDelta(o.Center.X - b.X, width), dz = Mathx.WrapDelta(o.Center.Z - b.Z, height);
                float d = (float)Math.Sqrt(dx * dx + dz * dz), strength = b.Strength(d);
                if (strength <= best) continue;
                // Right overhead (an airburst over the place's middle): it came down on the whole place at once.
                (best, bx, bz) = d < 1f ? (strength, 0f, 1f) : (strength, (float)(-dx / d), (float)(-dz / d));
                by = b;
            }
            if (best < 0.05f) continue;
            // A big blast grades the place by each column's distance from ground zero: stumps on the near side, shells on the far.
            double ox = o.Origin.X + 0.5, oz = o.Origin.Z + 0.5;
            o.Fit.Add(inst =>
            {
                if (by.Flatten)
                    StateTransforms.Flattened(inst, (x, z) =>
                    {
                        double dx = Mathx.WrapDelta(ox + x - by.X, width), dz = Mathx.WrapDelta(oz + z - by.Z, height);
                        return by.Strength((float)Math.Sqrt(dx * dx + dz * dz));
                    });
                StateTransforms.Blast(inst, bx, bz, best, new Rng(Hash.Of(inst.SpawnSeed, 0xB1A57UL)));
            });
        }
    }

    /// <summary>The placement engine's view of the country: biome, territory and rich ground per 40 m cell.</summary>
    static PlanetMap BuildPlacementMap(WorldMap map, double x0, double z0, int width, int height, float cell, ulong seed)
    {
        int side = Math.Min(width, height);
        var pmap = new PlanetMap
        {
            Name = map.Spec.ToString(), Size = PlanetSize.Large, Width = width, Height = height, CellSize = cell,
            Biomes = new PBiome[width * height], Territory = new string[width * height], Deposit = new bool[width * height],
        };
        var rng = new Rng(seed);
        string[] factions = { "vharn", "meridian", "freeholders", "kessari" };
        var capitals = new List<(float x, float y, string f)>();
        foreach (string f in factions)
            for (int i = rng.Between(1, 2); i > 0; i--)
                capitals.Add((rng.Range(0.1f, 0.9f) * width, rng.Range(0.1f, 0.9f) * height, f));
        float reach = side * 0.32f;

        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double wx = Mathx.WrapX(x0 + (x + 0.5) * cell, map.WidthMeters), wz = Mathx.Wrap(z0 + (y + 0.5) * cell, map.HeightMeters);
            int k = pmap.Index(x, y);
            pmap.Biomes[k] = ToPoiBiome((GBiome)map.Biome[map.CellAt(wx, wz)], map.Def.Archetype);
            var nearest = capitals.OrderBy(c => (c.x - x) * (c.x - x) + (c.y - y) * (c.y - y)).First();
            float d = MathF.Sqrt((nearest.x - x) * (nearest.x - x) + (nearest.y - y) * (nearest.y - y));
            pmap.Territory[k] = d < reach ? nearest.f : "wild";
            int signature = 0, all = 0;
            foreach (Deposit dep in map.Deposits.InRect(wx - cell / 2, wz - cell / 2, wx + cell / 2, wz + cell / 2))
            {
                if (Math.Abs(Mathx.WrapDelta(dep.X - wx, map.WidthMeters)) > cell / 2 || Math.Abs(Mathx.WrapDelta(dep.Y - wz, map.HeightMeters)) > cell / 2) continue;
                all++;
                if (dep.Kind >= DepositKind.Magnesium) signature++;
            }
            pmap.Deposit[k] = signature > 0 || all >= 3;
        }
        return pmap;
    }

    /// <summary>The planet's biomes in the POI generator's six terms.</summary>
    public static PBiome ToPoiBiome(GBiome b, Archetype a) => b switch
    {
        GBiome.Grassland or GBiome.Meadow or GBiome.Forest or GBiome.PineForest or GBiome.Riverbank or GBiome.Jungle
            or GBiome.Rainforest or GBiome.Swamp or GBiome.Marsh or GBiome.Bog or GBiome.CloudForest or GBiome.Scrub or GBiome.Oasis => PBiome.Steppe,
        GBiome.Tundra or GBiome.Cliff or GBiome.RedRock or GBiome.MesaTop or GBiome.CrystalPlain or GBiome.CrystalSpires or GBiome.Sinter or GBiome.Basalt => PBiome.Rock,
        GBiome.Snow or GBiome.Glacier or GBiome.Snowfield or GBiome.IceTundra or GBiome.BlueIce or GBiome.HotSpring or GBiome.FrozenSea => PBiome.Ice,
        GBiome.Ash or GBiome.LavaField or GBiome.Obsidian or GBiome.Sulfur => PBiome.Ash,
        GBiome.FungalForest or GBiome.SporeMarsh or GBiome.Mycelium or GBiome.GlowMoss => PBiome.Fungal,
        GBiome.Chalk => PBiome.Desert,
        _ => a == Archetype.Ice ? PBiome.Ice : PBiome.Desert,
    };

    /// <summary>What ground a family looks for, from its data (siting): shape follows purpose.</summary>
    static string Preference(FamilyDef family) => family.Siting is { Length: > 0 } s ? s : "any";

    /// <summary>How near another place's ground a place <paramref name="half"/> across from its middle may stand: stamps never pile up.</summary>
    static double Gap(TerrainStamp o, double half) => Math.Max(140, Math.Max(o.ReachX, o.ReachZ) + half + Apron + 50);

    /// <summary>How far from the spot it was asked at a place's seat can feel another's ground: its widest search, half again, and the gap.</summary>
    public static double Felt(TerrainStamp o, double half) => SearchRadius * 3 + Gap(o, half);

    /// <summary>
    /// Where a layout opens the ground (<see cref="PoiGenerator.Gen.Structure.Opens"/>) and where its outer walls hold the ground back
    /// (<see cref="PoiGenerator.Gen.Structure.OuterWall"/>), layer by layer up from the lowest it may open at (<see cref="PoiGenerator.Gen.Structure.OpensFrom"/>), each
    /// layer z by x. Every seat a layout is tried at reads its layers below ground (the flooding check) and the one it takes reads them
    /// for its stamp's carve, so they are worked out once a layout, beside the other layouts, not once a try; a half-buried ruin's
    /// layers over the pad only when it is seated (<see cref="Reach"/>).
    /// </summary>
    sealed class Carving
    {
        readonly Layout _layout;
        public bool[] Opens = Array.Empty<bool>(), Walls = Array.Empty<bool>();

        /// <summary>Its layers below the pad.</summary>
        public readonly int Below;

        public Carving(Layout layout)
        {
            _layout = layout;
            Below = Math.Max(0, -PoiGenerator.Gen.Structure.OpensFrom(layout.Occupied));
            Reach(Below);
        }

        /// <summary>Works out its first <paramref name="layers"/>, those not yet.</summary>
        public void Reach(int layers)
        {
            CellMask occupied = _layout.Occupied;
            int per = occupied.Size.Z * occupied.Size.X, had = Opens.Length, from = PoiGenerator.Gen.Structure.OpensFrom(occupied);
            if (layers * per <= had) return;
            Array.Resize(ref Opens, layers * per);
            Array.Resize(ref Walls, layers * per);
            for (int i = had; i < Opens.Length; i++)
            {
                var cell = new PInt3(occupied.Min.X + i % occupied.Size.X, from + i / per, occupied.Min.Z + i / occupied.Size.X % occupied.Size.Z);
                Opens[i] = PoiGenerator.Gen.Structure.Opens(_layout.Blocks, occupied, cell);
                Walls[i] = PoiGenerator.Gen.Structure.OuterWall(_layout.Blocks, occupied, cell);
            }
        }
    }

    static PoiSite Seat(Layout layout, Carving carving, PoiState state, FamilyDef family, PlanetTerrainSource bare, WorldMap map, double wantX, double wantZ,
        LandingSite landing, List<PoiSite> others)
    {
        // Local extents: the occupied box (rooms above and below ground) on x and z.
        CellMask occupied = layout.Occupied;
        int lx0 = occupied.Min.X, lz0 = occupied.Min.Z, lx1 = occupied.Min.X + occupied.Size.X, lz1 = occupied.Min.Z + occupied.Size.Z;
        double halfX = (lx1 - lx0) * 0.5, halfZ = (lz1 - lz0) * 0.5;
        string want = Preference(family);
        // Nobody set anything heavy on sand: a town, a base, a port, anything big or tall looks for firm ground.
        bool heavy = PlanetSurface.World.Footing.Heavy(family.Tier, lx1 - lx0, lz1 - lz0, occupied.Min.Y + occupied.Size.Y);
        double width = map.WidthMeters, height = map.HeightMeters;

        // A big place looks further for its ground, a wider step at a time.
        double search = RegionPlan.Shift(Math.Max(halfX, halfZ));
        bool wide = search > SearchRadius;
        double step = wide ? 20 : 10;
        // Only the places that could crowd this one are looked at, and every spot is weighed side by side.
        // (A typed place crowds by its whole graded ground, once.)
        var close = others.Select(o => o.Whole?.Stamp ?? o.Stamp).Distinct().Where(t => Dist(wantX, wantZ, (t.MinX + t.MaxX) * 0.5, (t.MinZ + t.MaxZ) * 0.5, width, height)
                                      < search * 1.5 + Gap(t, Math.Max(halfX, halfZ))).ToList();
        int span = (int)Math.Floor(search / step + 1e-9) * 2 + 1;
        var found = new (double Score, double X, double Z, int Pad, float Cut, string Kind)[span * span];
        System.Threading.Tasks.Parallel.For(0, span * span, idx =>
        {
            found[idx].Score = double.MaxValue;
            double dx = -search + idx % span * step, dz = -search + idx / span * step;
            double cx = Mathx.WrapX(wantX + dx, width), cz = Mathx.Wrap(wantZ + dz, height);
            if (cx - halfX * 0.3 < SeamMargin || cx + halfX * 0.3 > width - SeamMargin || cz - halfZ * 0.3 < SeamMargin || cz + halfZ * 0.3 > height - SeamMargin) return;
            // Nothing stands in a polar cap, its apron neither.
            if (map.Spec.Polar(cz, halfZ + Apron)) return;
            // Keep the landing spot open, and keep places from crowding each other.
            if (Dist(cx, cz, landing.X, landing.Y, width, height) < Math.Max(160, Math.Max(halfX, halfZ) + 80)) return;
            bool crowded = false;
            foreach (TerrainStamp o in close)
                crowded |= Dist(cx, cz, (o.MinX + o.MaxX) * 0.5, (o.MinZ + o.MaxZ) * 0.5, width, height) < Gap(o, Math.Max(halfX, halfZ));
            if (crowded) return;
            // Ground across the footprint and apron.
            // (Its cut is at least half the ground's rise across it, whatever the pad: past twice the most, no seat.)
            var samples = new List<float>(16);
            float low = float.MaxValue, high = float.MinValue;
            for (double sz = -halfZ - Apron; sz <= halfZ + Apron + 0.01; sz += (halfZ + Apron) / 3)
            for (double sx = -halfX - Apron; sx <= halfX + Apron + 0.01; sx += (halfX + Apron) / 3)
            {
                GroundSample g = bare.Sampler.Sample(cx + sx, cz + sz, 2);
                if (bare.Wet(g, 2.5f)) return; // no seat where water stands
                (low, high) = (MathF.Min(low, g.Height), MathF.Max(high, g.Height));
                if (high - low > 2 * MaxCutFill) return;
                samples.Add(g.Height);
            }
            samples.Sort();
            float median = samples[samples.Count / 2];
            int pad = (int)MathF.Round(median);
            float cut = MathF.Max(samples[^1] - pad, pad - samples[0]);
            if (cut > MaxCutFill || bare.Sampler.AnyWetland(cx - halfX - Apron, cz - halfZ - Apron, cx + halfX + Apron, cz + halfZ + Apron)) return;
            // Sand only where no firm ground lies within the search at all (the middle of a dune sea).
            bool sandy = heavy && PlanetSurface.World.Footing.SandShare(map, cx, cz, halfX + Apron, halfZ + Apron) > 0.12f;

            // Prominence: higher than the ground 80 m around (a ridge) or lower (a valley).
            float ring = 0f;
            for (int a = 0; a < 8; a++)
                ring += bare.NaturalHeight(cx + Math.Cos(a * Math.PI / 4) * 80, cz + Math.Sin(a * Math.PI / 4) * 80);
            float prominence = pad - ring / 8f;

            double distance = Dist(cx, cz, wantX, wantZ, width, height);
            double score = want switch
            {
                "ridge" or "peak" => -prominence * 2.0 + cut * 1.5,                    // high ground with a view
                "hillside" => Math.Abs(cut - 8f) * 1.5 + Math.Abs(prominence) * 0.3,  // dug into a slope
                "open" => cut * 5.0 + Math.Abs(prominence) * 0.6,                     // runways and pads: wide, level, open
                "valley" => prominence * 2.0 + cut * 0.8 - Math.Min(cut, 8) * 0.6, // at the foot of a slope: some cut is the point
                "flat" => cut * 4.0,
                _ => cut * 2.0,
            };
            score += distance * 0.02;
            if (sandy) score += 100000;
            found[idx] = (score, cx, cz, pad, cut, prominence > 12 ? "ridge" : prominence < -12 ? "valley" : cut > 5 ? "hillside" : "flat");
        });
        double bestScore = double.MaxValue, bestX = 0, bestZ = 0;
        int bestPad = 0;
        float bestCut = 0;
        string bestKind = "";
        // The first best in the old order (row by row), so the same spot wins however the work was split; and none where water
        // stands over a floor of its rooms below ground (the one site check for rooms below ground, T7.3), carved as its stamp will be.
        int below = carving.Below;
        foreach (var f in found.Where(f => f.Score < double.MaxValue).OrderBy(f => f.Score))
        {
            int fx = (int)Math.Floor(f.X - (lx0 + halfX)) + lx0, fz = (int)Math.Floor(f.Z - (lz0 + halfZ)) + lz0;
            if (bare.Floods(TerrainStamp.DugFloors(carving.Opens, fx, f.Pad - below, fz, occupied.Size.X, below, occupied.Size.Z, f.Pad))) continue;
            (bestScore, bestX, bestZ, bestPad, bestCut, bestKind) = f;
            break;
        }
        if (bestScore == double.MaxValue) return null;

        // Origin so the occupied box is centred on the chosen spot; local y 0 is the pad surface.
        int ox = (int)Math.Floor(bestX - (lx0 + halfX)), oz = (int)Math.Floor(bestZ - (lz0 + halfZ));
        var origin = new TInt3(ox, bestPad, oz);
        var footprint = new CellBox(
            new TInt3(ox + lx0, bestPad + occupied.Min.Y, oz + lz0),
            new TInt3(ox + lx1, bestPad + Math.Max(occupied.Min.Y + occupied.Size.Y, layout.Blocks.Min.Y + layout.Blocks.Size.Y), oz + lz1));

        // Half-buried ruins: the ground rises across the footprint away from the way in, so the
        // building sinks into it toward the back. Every room stays open (carved up to the tilt's top).
        PInt3 outward = layout.EntranceFacing.Vec();
        bool ruin = state == PoiState.Ruined && family.Faction == GalHack.Claims.Faction.None && family.Site == null;
        float tilt = ruin ? 0.08f + (Hash.Of(77, origin.X, 0, origin.Z) % 100) / 1000f : 0f;
        double depthAlong = Math.Abs(outward.X) * (lx1 - lx0) + Math.Abs(outward.Z) * (lz1 - lz0);
        int buryTop = ruin ? (int)Math.Ceiling(tilt * depthAlong) + 1 : 0;
        // Rooms below the pad (and the floor layer, which sits in the ground) stay open.
        // ...and the ground layer under a floor drawn at the pad's height (Structure.Floored), wherever the place starts.
        int carveMin = PoiGenerator.Gen.Structure.OpensFrom(occupied);
        int carveH = Math.Max(0, -carveMin) + buryTop;
        bool[] carve = null, walls = null;
        // From the place as it is laid out, under the pad and over it (a half-buried ruin): where decay took an outer wall the ground it
        // held back comes up to where the wall stood and shows in the gap (carved by what stands, that gap opened a pit in the ground
        // outside, down into the rooms); its rooms stay open. (A place is built when it is wanted, long after its ground is laid.)
        if (carveH > 0)
        {
            carving.Reach(carveH);
            carve = carving.Opens.AsSpan(0, carveH * occupied.Size.Z * occupied.Size.X).ToArray();
            walls = carving.Walls.AsSpan(0, carve.Length).ToArray();
        }
        // Wide enough that cut and fill slopes stay walkable: the further the ground round the pad is
        // from the pad's height (a slope rising behind it, a drop below it), the longer the blend.
        // The blend has to take the whole difference between the pad and the ground at its outer
        // edge, so it grows until that difference fits at a walkable slope.
        float blend = Math.Clamp(bestCut * 2f + 8f, 10f, 120f);
        for (int pass = 0; pass < 4; pass++)
        {
            float edge = 0f;
            for (int k = 0; k < 48; k++)
                foreach (double f in new[] { 0.35, 0.7, 1.0 })
                {
                    double ang = k * Math.PI / 24;
                    double rx = Math.Cos(ang) * (halfX + Apron + blend * f), rz = Math.Sin(ang) * (halfZ + Apron + blend * f);
                    edge = MathF.Max(edge, MathF.Abs(bare.NaturalHeight(bestX + rx, bestZ + rz) - bestPad));
                }
            float wanted = Math.Clamp(edge * 1.8f, 10f, 120f);
            if (wanted <= blend) break;
            blend = wanted;
        }
        var stamp = new TerrainStamp(family.Name, ox + lx0, oz + lz0, ox + lx1, oz + lz1, bestPad, Apron, blend, width, height,
            ox + occupied.Min.X, bestPad + carveMin, oz + occupied.Min.Z, occupied.Size.X, carveH, occupied.Size.Z, carve)
        {
            Walls = walls, Surface = GroundFor(family, map.Def.Archetype), Wear = PoiInstance.AgeFor(family, state, layout.Extras.InSpace) switch { PoiGenerator.Gen.Age.New => 0.1f, PoiGenerator.Gen.Age.Preserved => 0.35f, _ => 0.85f },
        };

        // Grounding: shapes that sit the place in its land rather than on a flat pad.
        var extra = new List<TerrainStamp>();
        double fx0 = ox + lx0, fz0 = oz + lz0, fx1 = ox + lx1, fz1 = oz + lz1;
        if (ruin)
        {
            // The tilt hinges on the way in, not on the footprint's front edge: a wing can stand
            // forward of the door, and by the door the ground would already have risen over its sill.
            // The rise then starts a little past the way in, so the way in stays open.
            PInt3 door = layout.EntranceCell;
            int tx0 = outward.X < 0 ? Math.Max((int)fx0, ox + door.X + 1) : (int)fx0, tx1 = outward.X > 0 ? Math.Min((int)fx1, ox + door.X) : (int)fx1;
            int tz0 = outward.Z < 0 ? Math.Max((int)fz0, oz + door.Z + 1) : (int)fz0, tz1 = outward.Z > 0 ? Math.Min((int)fz1, oz + door.Z) : (int)fz1;
            double along = (ox + door.X + 0.5 - (tx0 + tx1) * 0.5) * -outward.X + (oz + door.Z + 0.5 - (tz0 + tz1) * 0.5) * -outward.Z;
            double halfAlong = Math.Abs(outward.X) * (tx1 - tx0) * 0.5 + Math.Abs(outward.Z) * (tz1 - tz0) * 0.5;
            extra.Add(new TerrainStamp(family.Name + " (half-buried)", tx0, tz0, tx1, tz1, bestPad, Apron, blend, width, height)
                { Shape = StampShape.Tilt, DirX = -outward.X, DirZ = -outward.Z, Grade = tilt, Shift = (float)Math.Max(0, along + halfAlong + 2.5) });
        }
        // A crater's bowl, so it shows in the far rings too (its rim is the place's own rubble).
        if (layout.Extras.Blast is { } blast)
        {
            int gx = ox + blast.Center.X, gz = oz + blast.Center.Z, rr = (int)Math.Ceiling(blast.Crater);
            extra.Add(new TerrainStamp(family.Name + " (crater)", gx - rr, gz - rr, gx + rr, gz + rr, bestPad, 0f, 16f, width, height)
                { Shape = StampShape.Bowl, Radius = blast.Crater, Depth = 6f, Rim = 0f });
        }
        // An impact gouge behind a wreck, ploughed out the way it came down.
        if (family.Tags.Contains("wreck"))
            extra.Add(new TerrainStamp(family.Name + " (furrow)", (int)fx0, (int)fz0, (int)fx1, (int)fz1, bestPad, 0f, 0f, width, height)
                { Shape = StampShape.Furrow, DirX = -outward.X, DirZ = -outward.Z, Length = 70f, Width = 14f, Depth = 3f });
        // Terraces stepping down the slope below a place on a hillside or in a valley.
        if (!ruin && bestKind is "hillside" or "valley" or "ridge")
        {
            (float dx, float dz) down = (0, 0);
            float lowest = float.MaxValue;
            foreach (var (dx, dz) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
            {
                float n = bare.NaturalHeight(bestX + dx * (halfX + Apron + 14), bestZ + dz * (halfZ + Apron + 14));
                if (n < lowest) { lowest = n; down = (dx, dz); }
            }
            float drop = bestPad - lowest;
            if (drop > 4f)
            {
                float across = Math.Abs(down.dz) * (float)(fx1 - fx0) + Math.Abs(down.dx) * (float)(fz1 - fz0);
                extra.Add(new TerrainStamp(family.Name + " (terraces)", (int)fx0, (int)fz0, (int)fx1, (int)fz1, bestPad, 0f, 0f, width, height)
                    { Shape = StampShape.Terraces, DirX = down.dx, DirZ = down.dz, Length = Math.Min(48f, drop / 1.5f * 6f), Width = across + 6f, Step = Math.Clamp(drop / 18f * 6f, 1f, 2.5f) });
            }
        }
        // An approach cut: a road bed out from the way in, into the hill or up onto a bank.
        {
            PInt3 ent = layout.EntranceCell;
            double ex = ox + ent.X + 0.5, ez = oz + ent.Z + 0.5;
            float ahead = bare.NaturalHeight(ex + outward.X * 24, ez + outward.Z * 24);
            float diff = ahead - bestPad;
            if (Math.Abs(diff) > 2.5f)
            {
                float len = Math.Clamp(Math.Abs(diff) / 0.35f, 10f, 40f);
                double fcx = (fx0 + fx1) * 0.5, fcz = (fz0 + fz1) * 0.5;
                float shift = (float)(-(ex - fcx) * outward.Z + (ez - fcz) * outward.X);
                extra.Add(new TerrainStamp(family.Name + " (approach)", (int)fx0, (int)fz0, (int)fx1, (int)fz1, bestPad, 0f, 0f, width, height)
                    { Shape = StampShape.Cut, DirX = outward.X, DirZ = outward.Z, Shift = shift, Length = len, Width = 7f, Grade = Math.Clamp(diff / len, -0.4f, 0.4f) });
            }
        }

        var gates = new List<PoiGate>();
        TInt3 W(PInt3 c) => new(ox + c.X, bestPad + c.Y, oz + c.Z);
        gates.Add(new PoiGate("entrance", W(layout.EntranceCell), outward.X, outward.Z));
        foreach (Marker m in layout.Extras.Markers.Where(m => m.Kind == "gate"))
            gates.Add(new PoiGate("gate", W(m.Cell), m.Note == "x" ? 1 : 0, m.Note == "z" ? 1 : 0));
        foreach (Breach b in layout.Extras.Breaches)
            gates.Add(new PoiGate("breach", W(b.SurfaceCell), 0, 0));
        PInt3 e = layout.EntranceCell;
        return new PoiSite
        {
            Name = family.Name, // the kind of place only: the layout's own name repeats across worlds and the state shows when you get there
            Family = family, Layout = layout, State = state, Origin = origin, Footprint = footprint, Stamp = stamp,
            Siting = bestKind, CutFill = bestCut, Entrance = new TInt3(ox + e.X, bestPad + e.Y, oz + e.Z), Gates = gates, Extra = extra, HalfBuried = ruin,
        };
    }

    /// <summary>
    /// What a place's ground is made of, by purpose: tarmac or concrete aprons where aircraft stood
    /// or a faction works, packed dirt for farms, settlements and gang camps, gravel for outposts,
    /// and the land's own ground for ruins and wrecks. A family can name its own (ground).
    /// </summary>
    public static StampSurface GroundFor(FamilyDef family, Archetype? world = null)
    {
        // On a desert world the land's own ground under a place is sand and trodden dirt, never a green patch.
        if (world == Archetype.Arid && GroundFor(family) == StampSurface.Natural) return StampSurface.Dirt;
        if (family.Ground is { Length: > 0 } g && Enum.TryParse(g, true, out StampSurface named)) return named;
        if (family.Tags.Contains("farm") || family.Tags.Contains("settlement") || family.Tags.Contains("gang")) return StampSurface.Dirt;
        if (family.Tags.Contains("alien") || family.Tags.Contains("wreck") || family.Tags.Contains("precursor")) return StampSurface.Natural;
        return family.Tier switch
        {
            PoiTier.Spaceport or PoiTier.City or PoiTier.Town or PoiTier.Base => StampSurface.Concrete,
            PoiTier.Outpost or PoiTier.Camp => StampSurface.Gravel,
            _ => StampSurface.Natural,
        };
    }

    static double Dist(double ax, double az, double bx, double bz, double w, double h)
    {
        double dx = Mathx.WrapDelta(ax - bx, w), dz = Mathx.WrapDelta(az - bz, h);
        return Math.Sqrt(dx * dx + dz * dz);
    }
}
