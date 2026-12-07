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
using PRng = PoiGenerator.Gen.Rng;
using GHash = Planets.Gen.Hash;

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
    public string Name = "";
    /// <summary>The world's main starport: the network's main node.</summary>
    public bool Primary;
    public FamilyDef Family;

    // ---- the place itself, built when first wanted ------------------------------------------------
    // A world sets its places down from their layouts (footprint, way in, gates); spawning one (its state, its
    // dressing, who is in it) and fitting it to the world waits until it is wanted, on whatever thread wants it,
    // and comes out the same from its seed whenever that is.

    /// <summary>
    /// The place as laid out: what the world is set down by. A part of a typed place (<see cref="Whole"/>) is laid out when first
    /// wanted, off the load: when it is built, or read; a read while its world loads is counted (<see cref="PlaceLoad.Layouts"/>).
    /// </summary>
    public Layout Layout
    {
        get
        {
            if (_layout == null && Lay != null) LayOut(counted: true);
            return _layout;
        }
        set => _layout = value;
    }
    Layout _layout;

    void LayOut(bool counted)
    {
        lock (_building)
        {
            if (_layout != null || Lay == null) return;
            if (counted) Load.Laid();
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
    /// <summary>Its layout hasn't been made yet: a load path reading it would make it, so it leaves it be.</summary>
    public bool Pending => _layout == null && Lay != null;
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

    /// <summary>The fingerprint of the place's grid as first built (<see cref="BlockGrid.Print"/>): one made again must match it.</summary>
    public ulong GridPrint { get; private set; }

    /// <summary>The place, built now if it isn't yet, its blocks made again if they were let go (blocking): for whatever really needs its blocks.</summary>
    public PoiInstance Instance
    {
        get
        {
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
            LayOut(counted: false); // wanted: built, so laid out first
            if (_layoutFault != null) throw new InvalidOperationException($"{Name} has no layout: it threw as it was laid out", _layoutFault);
            PoiInstance inst = Spawn();
            GridPrint = inst.Blocks.Print();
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

    /// <summary>Works its stamp's opened cells out again, after something took more of it down.</summary>
    public Action Recarve;

    /// <summary>A ruin sunk into rising ground (its back walls are meant to be in the earth; its rooms stay open).</summary>
    public bool HalfBuried;

    /// <summary>Where it was fitted: ridge, valley, hillside or flat, and how much ground was cut and filled.</summary>
    public string Siting = "";
    public float CutFill;

    /// <summary>The cell a visitor stands in outside the way in, in world cells.</summary>
    public TInt3 Entrance;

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
    public (double X, double Z)? GroundZero => !Pending && Layout.Extras.Blast is { } z ? (Origin.X + z.Center.X + 0.5, Origin.Z + z.Center.Z + 0.5) : null;

    /// <summary>A settlement's or civilian place's townsfolk data (spots, links, routes, people, animals, area), in local cells; null elsewhere.</summary>
    public Townsfolk Townsfolk => Instance.Townsfolk;

    /// <summary>The ways in a road can end at: the main entrance, fence gates, collapse breaches. World cells and the way out.</summary>
    public IReadOnlyList<PoiGate> Gates = Array.Empty<PoiGate>();

    /// <summary>What the world's plan wanted here, and why (null where a place stands without one).</summary>
    public PlannedPlace Planned;

    /// <summary>The plan the place was set down by (null on a world without one).</summary>
    public RegionPlan Plan;
}

/// <summary>A way into a place, for a network to connect to: where you stand outside it, and which way is out (a fence gate gives the axis through it; 0, 0 when any way is).</summary>
public readonly record struct PoiGate(string Kind, TInt3 Cell, int OutX, int OutZ);

/// <summary>
/// One world's load (StartTest's counts): from its build until the game first plays there (<see cref="End"/>), a place laid out
/// or built because something read it unasked is counted. Each world's own, in its <see cref="PlanetSurface.World.BuildContext"/>.
/// </summary>
public sealed class PlaceLoad
{
    volatile bool _ended;
    int _unasked, _layouts;

    /// <summary>A place set down by no world's build (a test's own): nothing counted.</summary>
    public static readonly PlaceLoad None = new() { _ended = true };

    public bool Loading => !_ended;

    /// <summary>Places built by a read of their <see cref="PoiSite.Instance"/> nobody asked for while it loaded: must stay 0.</summary>
    public int UnaskedBuilds => System.Threading.Volatile.Read(ref _unasked);

    /// <summary>Layouts made while it loaded, by anything (a typed place's parts must make none).</summary>
    public int Layouts => System.Threading.Volatile.Read(ref _layouts);

    /// <summary>The game plays there now: what is built from here on isn't counted.</summary>
    public void End() => _ended = true;

    /// <summary>Where the first unasked build came from (its stack), for the check that fails on it; null while there is none.</summary>
    public string FirstUnasked { get; private set; }

    internal void Unasked()
    {
        if (_ended) return;
        if (System.Threading.Interlocked.Increment(ref _unasked) == 1) FirstUnasked = Environment.StackTrace;
    }
    internal void Laid() { if (!_ended) System.Threading.Interlocked.Increment(ref _layouts); }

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
/// 2. <see cref="WorldPlacement"/> scatters places evenly over all of it (the planet is a torus)
///    and picks each one from the planet's themed set by biome and territory, with a few outliers
///    that don't belong. The nearest half are seated first, then an even spread to the far side.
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
    /// <summary>How many places a planet gets at most: spread over all of it, nearest the landing site first.</summary>
    public static int MaxSites = 14;
    /// <summary>Tests and screenshots: also place one of this family near the landing site.</summary>
    public static string ForceFamily;
    /// <summary>Tests and screenshots: the state and layout of the forced family, when they matter.</summary>
    public static PoiState? ForceState;
    public static int? ForceVariant;
    /// <summary>Tests: who is in the forced place.</summary>
    public static OccupancyRoll ForceOccupancy;
    /// <summary>Tests: more families each seated near the landing site as the forced one is (its state and occupancy too), so a test stages several places on one world.</summary>
    public static string[] ForceMore = Array.Empty<string>();
    const float Apron = 4f;
    const float MaxCutFill = 16f;
    const double SearchRadius = 140;
    const double SeamMargin = 320;           // keeps POIs clear of the ghost band either side of a seam

    /// <summary>
    /// What the planet already is, for its world roll: the type its terrain was made as, and the air its record has; and
    /// what its set says its ground never holds, barred before the roll (every value that brings one).
    /// </summary>
    static WorldRoll.Given Given(PoiLibrary lib, PlanetSpec spec, string variant, BuildContext build)
    {
        var given = new WorldRoll.Given();
        string arch = $"{spec.Archetype.ToString().ToLowerInvariant()}.{variant.Replace(' ', '_')}";
        if (lib.Layers.FirstOrDefault(l => l.Kind == LayerKind.Type && l.Arch == arch) is { } type) given.Set(LayerKind.Type, type.Id);
        string air = spec.Air.Kind switch
        {
            Planets.Gen.AirKind.Thin => "thin",
            Planets.Gen.AirKind.Ash or Planets.Gen.AirKind.Sulfurous => "foul",
            Planets.Gen.AirKind.Exotic => null,
            Planets.Gen.AirKind.None => "none",
            _ => "open",
        };
        if (air != null) given.Set(LayerKind.Air, air);
        string[] without = build.Set.GroundWithout;
        foreach (WorldLayer l in lib.Layers)
            if (new[] { l.Poi, l.Regions, l.Hub, l.Industry, l.Plant, l.Farm }.Any(d => without.Any(d.ContainsKey))) given.Without(l.Kind, l.Id);
        // What a new game or a test forces (the theme, the fall, mid-collapse or not).
        build.Force.Into(given);
        return given;
    }

    /// <summary>
    /// A lived-in world's roll, as its places are laid out from it: the same planet, profile, build
    /// and depth always roll the same. Null for a world nobody ever lived on, or a library with no layers.
    /// </summary>
    public static WorldRoll RollOf(PoiLibrary lib, WorldMap map, WorldProfile profile, BuildContext build, float depth = -1f) =>
        profile is not { Inhabited: true } ? null : LayersOf(lib, map, profile, build, depth);

    /// <summary>
    /// Any world's roll, lived on or not: the same as <see cref="RollOf"/> where there is one, and for a
    /// world nobody lived on, its wild layers (its flora, creatures, sky and sound read them). Null only without a library.
    /// </summary>
    public static WorldRoll LayersOf(PoiLibrary lib, WorldMap map, WorldProfile profile, BuildContext build, float depth = -1f)
    {
        if (lib == null || profile == null) return null;
        PlanetSpec spec = map.Spec;
        return WorldRoll.Roll(lib, GHash.Of(spec.Seed, 0x4C41), spec.Archetype.ToString(), profile, build.Set.NoFactionGround, Given(lib, spec, map.Def.VariantName, build), depth);
    }

    /// <summary>
    /// Deeper in the galaxy the finds are rarer: a place there is now and then one step rarer than it
    /// rolled (bigger, with better caches), up to one in three at the core. Nothing changes where the depth isn't known.
    /// </summary>
    static Rarity Deeper(Rarity r, float depth, ulong seed)
    {
        if (depth <= 0f || r >= Rarity.Exotic) return r;
        return new PRng(GHash.Of(seed, 0x44454550)).Chance(depth * 0.35f) ? r + 1 : r;
    }

    public static List<PoiSite> Place(PoiCatalog catalog, WorldMap map, PlanetTerrainSource bare, LandingSite landing, BuildContext build, WorldProfile profile = null, float depth = -1f)
    {
        PlanetSurface.Skies.Requirements set = build.Set;
        LastPlanned = LastSkipped = LastUnseated = LastTyped = 0;
        LastTypedMs = 0;
        LastLayoutMs = LastSeatMs = 0;
        PoiLibrary lib = catalog.Library;
        PlanetSpec spec = map.Spec;
        // The whole planet as the placement engine sees it, and the theme its kind of world has.
        int cellsX = Math.Max(8, (int)(map.WidthMeters / WorldCell)), cellsZ = Math.Max(4, (int)(map.HeightMeters / WorldCell));
        PlanetMap pmap = BuildPlacementMap(map, 0, 0, cellsX, cellsZ, WorldCell, GHash.Of(spec.Seed, 0x504F49));
        ThemeDef theme = ThemeParser.For(lib, spec.Archetype.ToString(), map.Def.VariantName.Replace(' ', '_'), set.NoFactionGround);
        // A world that was ever lived in is laid out by its plan; only the wild is scattered.
        WorldRoll roll = RollOf(lib, map, profile, build, depth);
        if (roll != null) profile = profile with { Barred = roll.Barred, Ruin = RuinAge.Of(roll), Paint = WorldReading.Of(roll).Paint };
        RegionPlan plan = null;
        var planClock = System.Diagnostics.Stopwatch.StartNew();
        if (roll != null) plan = RegionPlan.Make(lib, new PlanetLand(map, bare, pmap), roll, profile, GHash.Of(spec.Seed, 0x4E41), (landing.X, landing.Y), set.StartTown, set.NoFactionGround);
        LastPlanMs = planClock.Elapsed.TotalMilliseconds;
        LastSetDownMs = 0;
        var sites = new List<PoiSite>();
        // (A typed place is built by people and served by their roads: never on a world nobody lived on, which lays none.)
        if (ForceFamily != null && profile is { Inhabited: true } && lib.Families.FirstOrDefault(f => f.Id == ForceFamily) is { Types.Count: > 0 } forcedType)
        {
            // A typed screenshot's subject: sited by its own rule, from a kilometre or two out round the landing site.
            PoiState state = ForceState ?? (set.StartTown ? PoiState.Ruined : PoiState.Abandoned);
            for (int k = 0; k < 8 && sites.Count == 0; k++)
            {
                double a = k * Math.PI / 4;
                TypedPlace typed = SeatTypeNear(lib, forcedType, 0, state, GHash.Of(map.Spec.Seed, 0xF0CE), profile, bare, map, Mathx.WrapX(landing.X + Math.Cos(a) * 2000, map.WidthMeters), Mathx.Wrap(landing.Y + Math.Sin(a) * 2000, map.HeightMeters), landing, sites);
                if (typed != null) sites.AddRange(typed.Parts);
            }
        }
        else if (ForceFamily != null && lib.Families.FirstOrDefault(f => f.Id == ForceFamily) is { Types.Count: 0 } forced) SeatForced(forced, 0);
        for (int n = 0; n < ForceMore.Length; n++)
            if (lib.Families.FirstOrDefault(f => f.Id == ForceMore[n]) is { Types.Count: 0 } more) SeatForced(more, n + 1);
        // A forced family's place (a screenshot's or a test's subject): the first spot round the landing site, from 700 m out, where it
        // can be seated clear of those already there, the nth forced one's layout from a salt of its own.
        void SeatForced(FamilyDef forced, int n)
        {
            PoiState state = set.NoFactionGround && ThemeDef.FactionOwned(forced) ? PoiState.Ruined : forced.Core == CoreRule.Owned || forced.Tags.Contains("settlement") ? PoiState.Active : PoiState.Abandoned;
            state = ForceState ?? state;
            int forcedVariant = ForceVariant ?? (profile != null && forced.Variants.Count > 1 ? profile.Variant(forced, state, new PRng(7)) : 0);
            TechLevel? forcedAge = profile == null || WorldProfile.Unbuilt(forced) ? null : profile.LevelFor(forced, state);
            Layout forcedLayout = PoiFactory.SpawnLayout(lib, forced, forcedVariant, forced.Rarity, GHash.Of(map.Spec.Seed, 0xF0CE + n), new LayoutHints(Dir.North, forcedAge, Ruin: profile?.Ruin), out string why);
            if (forcedLayout == null) Godot.GD.PushWarning($"forced place skipped: {why}");
            // A start world's settlements near the landing site are never hostile (as Make has it below): the forced one too.
            ulong forcedSpawn = set.StartTown && forced.Tags.Contains("settlement") ? NeverHostile(7) : 7;
            bool seated = false;
            for (int k = 0; forcedLayout != null && k < 60 && !seated; k++)
            {
                double a = k * Math.PI / 6, r = 700 + k / 12 * 240;
                PoiSite site = Seat(forcedLayout, state, forced, bare, map, Mathx.WrapX(landing.X + Math.Cos(a) * r, map.WidthMeters), Mathx.Wrap(landing.Y + Math.Sin(a) * r, map.HeightMeters), landing, sites);
                if (site == null) continue;
                site.Occupancy = ForceOccupancy;
                site.Make = () => PoiFactory.Spawn(lib, forcedLayout, state, forcedSpawn, profile, ForceOccupancy);
                sites.Add(site);
                seated = true;
            }
        }
        // The first of a spawn seed and its next rolls whose mood isn't hostile: a start world's near settlements.
        static ulong NeverHostile(ulong seed)
        {
            ulong s = seed;
            for (ulong k = 1; k < 32 && Dressing.MoodFor(s) == Mood.Hostile; k++) s = PoiGenerator.Gen.Hash.Combine(seed, k);
            return s;
        }
        if (plan is { Places.Count: >= 4 })
        {
            var setDown = System.Diagnostics.Stopwatch.StartNew();
            SetDown(lib, plan, roll, map, bare, landing, profile, set, sites);
            LastSetDownMs = setDown.Elapsed.TotalMilliseconds;
            if (sites.Count > 0) return sites;
        }
        // Only the wild is scattered: a world with a plan never needs the scatter worked out.
        var world = WorldPlacement.Place(lib, pmap, theme, GHash.Of(spec.Seed, 0x504C4143), profile: profile);
        var placed = world.Pois.Where(p => !p.Family.Space).ToList();
        // Spread over the whole planet, but the landing site's country gets its share first.
        double Away(PlacedPoi p) => Dist(p.X, p.Z, landing.X, landing.Y, map.WidthMeters, map.HeightMeters);
        var byDistance = placed.OrderBy(Away).ToList();
        // A bigger world gets more, at the region plan's rate (area to three quarters, against a 16 x 8 km world).
        int most = (int)Math.Round(MaxSites * Math.Max(1.0, Math.Pow(map.WidthMeters * map.HeightMeters / (16000.0 * 8000.0), 0.75)));
        int near = most / 2;
        var far = byDistance.Skip(near).ToList();
        int stride = Math.Max(1, far.Count / Math.Max(1, most - near));
        var spread = far.Where((_, i) => i % stride == 0).ToList();
        // Nearest half, then an even spread out to the far side, then the rest in case some can't be seated.
        var order = byDistance.Take(near).Concat(spread).Concat(far.Except(spread)).ToList();
        // The ports come first and don't count against the rest: the main one above all, an exodus world's crowd round it.
        var ports = placed.Where(IsPort).OrderByDescending(p => p.Primary).ToList();
        order = ports.Concat(order.Where(p => !IsPort(p))).ToList();
        static bool IsPort(PlacedPoi p) => p.Primary || p.Port != null || p.Family.Tags.Contains("scrappy") || p.Family.Tags.Contains("exodus") || p.Family.Tags.Contains("evacuation");
        int budget = most + ports.Count;
        // Each place laid out side by side, a batch at a time, then seated in order: the same places as one by one. Spawning waits.
        (Layout Layout, ulong Seed, OccupancyRoll Occ)? Make(PlacedPoi p)
        {
            if (p.Family.Types.Count > 0) return null; // (sited from its sketch, below)
            int variant = p.Family.Variants.IndexOf(p.Variant);
            ulong spawnSeed = p.SpawnSeed;
            if (set.StartTown)
            {
                // A start world: any blast site lies far from the bunker, and the settlements near it are never hostile.
                if (p.Family.Tags.Contains("radiation") && Away(p) < 3000) return null;
                // No living settlement near the start: the bunker sits at the edge of a ruined town by the
                // landing site, and survivors live further out (never hostile in the near country).
                if (p.Family.Tags.Contains("settlement") && Away(p) < 3000) return null;
                if (p.Family.Tags.Contains("settlement") && Away(p) < 4000) spawnSeed = NeverHostile(p.SpawnSeed);
            }
            // Who is in it follows the world's theme and fall here as on a planned world.
            OccupancyRoll occ = roll != null && OccupancyLayer.Applies(p.Family, p.State) ? OccupancyLayer.Roll(roll.Occupancy, p.Family, spawnSeed, null, OccupancyLayer.Peopled(roll, profile) && OccupancyLayer.Livable(p.Family, p.State)) with { Tags = roll.Tags } : null;
            TechLevel? age = profile == null || WorldProfile.Unbuilt(p.Family) ? null : profile.LevelFor(p.Family, p.State);
            Layout built = PoiFactory.SpawnLayout(lib, p.Family, variant, Deeper(p.Rarity, depth, spawnSeed), spawnSeed, new LayoutHints(Dir.North, age, Ruin: profile?.Ruin), out string whyNot);
            if (built == null) { Godot.GD.PushWarning($"place skipped: {whyNot}"); return null; }
            return (built, spawnSeed, occ);
        }
        int cap = budget + (ForceFamily != null ? 1 : 0) + ForceMore.Length;
        const int Batch = 16;
        for (int at = 0; at < order.Count && sites.Count < cap; at += Batch)
        {
            var chunk = order.Skip(at).Take(Batch).ToList();
            var madeHere = new (Layout Layout, ulong Seed, OccupancyRoll Occ)?[chunk.Count];
            System.Threading.Tasks.Parallel.For(0, chunk.Count, i => madeHere[i] = Make(chunk[i]));
            for (int c = 0; c < chunk.Count && sites.Count < cap; c++)
            {
                PlacedPoi p = chunk[c];
                if (p.Family.Types.Count > 0)
                {
                    TypedPlace typed = SeatTypeNear(lib, p.Family, Math.Max(0, p.Family.Variants.IndexOf(p.Variant)), p.State, p.SpawnSeed, profile, bare, map, Mathx.WrapX(p.X, map.WidthMeters), Mathx.Wrap(p.Z, map.HeightMeters), landing, sites);
                    if (typed != null) sites.AddRange(typed.Parts);
                    continue;
                }
                if (madeHere[c] is not { } made) continue;
                PoiSite site = Seat(made.Layout, p.State, p.Family, bare, map, Mathx.WrapX(p.X, map.WidthMeters), Mathx.Wrap(p.Z, map.HeightMeters), landing, sites);
                // The main port stands somewhere: if its spot won't take it, the next good ground round it. So do its crowd, nearer in.
                int retries = p.Primary ? 64 : IsPort(p) ? 12 : 0;
                for (int k = 0; site == null && k < retries; k++)
                {
                    double a = k * 2.399963, r = 300 + (p.Primary ? 90 : 60) * k;
                    site = Seat(made.Layout, p.State, p.Family, bare, map, Mathx.WrapX(p.X + Math.Cos(a) * r, map.WidthMeters), Mathx.Wrap(p.Z + Math.Sin(a) * r, map.HeightMeters), landing, sites);
                }
                if (site == null) continue;
                site.Primary = p.Primary;
                site.Occupancy = made.Occ;
                site.Make = () => PoiFactory.Spawn(lib, made.Layout, p.State, made.Seed, profile, made.Occ);
                sites.Add(site);
            }
        }
        return sites;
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
                StateTransforms.Blast(inst, bx, bz, best, new PRng(PoiGenerator.Gen.Hash.Combine(inst.SpawnSeed, 0xB1A57UL)));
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
        var rng = new PRng(seed);
        string[] factions = { "vharn", "meridian", "freeholders", "kessari" };
        var capitals = new List<(float x, float y, string f)>();
        foreach (string f in factions)
            for (int i = rng.Between(1, 2); i > 0; i--)
                capitals.Add((rng.Float(0.1f, 0.9f) * width, rng.Float(0.1f, 0.9f) * height, f));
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
            or GBiome.Rainforest or GBiome.Swamp or GBiome.CloudForest or GBiome.Scrub or GBiome.Oasis => PBiome.Steppe,
        GBiome.Tundra or GBiome.Cliff or GBiome.RedRock or GBiome.MesaTop or GBiome.CrystalPlain or GBiome.CrystalSpires or GBiome.Sinter or GBiome.Basalt => PBiome.Rock,
        GBiome.Snow or GBiome.Glacier or GBiome.Snowfield or GBiome.IceTundra or GBiome.BlueIce or GBiome.HotSpring or GBiome.FrozenSea => PBiome.Ice,
        GBiome.Ash or GBiome.LavaField or GBiome.Obsidian or GBiome.Sulfur => PBiome.Ash,
        GBiome.FungalForest or GBiome.SporeMarsh or GBiome.Mycelium or GBiome.GlowMoss => PBiome.Fungal,
        GBiome.Chalk => PBiome.Desert,
        _ => a == Archetype.Ice ? PBiome.Ice : PBiome.Desert,
    };

    /// <summary>What ground a family looks for, from its data (siting): shape follows purpose.</summary>
    static string Preference(FamilyDef family) => family.Siting is { Length: > 0 } s ? s : "any";

    static PoiSite Seat(Layout layout, PoiState state, FamilyDef family, PlanetTerrainSource bare, WorldMap map, double wantX, double wantZ,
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
        bool wide = Math.Max(halfX, halfZ) > 100;
        double search = wide ? SearchRadius * 2 : SearchRadius, step = wide ? 20 : 10;
        // Only the places that could crowd this one are looked at, and every spot is weighed side by side.
        // (A typed place crowds by its whole graded ground, once.)
        var close = others.Select(o => o.Whole?.Stamp ?? o.Stamp).Distinct().Where(t => Dist(wantX, wantZ, (t.MinX + t.MaxX) * 0.5, (t.MinZ + t.MaxZ) * 0.5, width, height)
                                      < search * 1.5 + Math.Max(140, Math.Max(t.ReachX, t.ReachZ) + Math.Max(halfX, halfZ) + Apron + 50)).ToList();
        int span = (int)Math.Floor(search / step + 1e-9) * 2 + 1;
        var found = new (double Score, double X, double Z, int Pad, float Cut, string Kind)[span * span];
        System.Threading.Tasks.Parallel.For(0, span * span, idx =>
        {
            found[idx].Score = double.MaxValue;
            double dx = -search + idx % span * step, dz = -search + idx / span * step;
            double cx = Mathx.WrapX(wantX + dx, width), cz = Mathx.Wrap(wantZ + dz, height);
            if (cx - halfX * 0.3 < SeamMargin || cx + halfX * 0.3 > width - SeamMargin || cz - halfZ * 0.3 < SeamMargin || cz + halfZ * 0.3 > height - SeamMargin) return;
            // Keep the landing spot open, and keep places from crowding each other.
            if (Dist(cx, cz, landing.X, landing.Y, width, height) < Math.Max(160, Math.Max(halfX, halfZ) + 80)) return;
            bool crowded = false;
            foreach (TerrainStamp o in close)
                crowded |= Dist(cx, cz, (o.MinX + o.MaxX) * 0.5, (o.MinZ + o.MaxZ) * 0.5, width, height)
                           < Math.Max(140, Math.Max(o.ReachX, o.ReachZ) + Math.Max(halfX, halfZ) + Apron + 50); // stamps never pile up
            if (crowded) return;
            // Sand only where no firm ground lies within the search at all (the middle of a dune sea).
            bool sandy = heavy && PlanetSurface.World.Footing.SandShare(map, cx, cz, halfX + Apron, halfZ + Apron) > 0.12f;

            // Ground across the footprint and apron.
            var samples = new List<float>(16);
            bool wet = false;
            for (double sz = -halfZ - Apron; sz <= halfZ + Apron + 0.01; sz += (halfZ + Apron) / 3)
            for (double sx = -halfX - Apron; sx <= halfX + Apron + 0.01; sx += (halfX + Apron) / 3)
            {
                GroundSample g = bare.Sampler.Sample(cx + sx, cz + sz, 2);
                if (bare.Wet(g, 2.5f)) wet = true;
                samples.Add(g.Height);
            }
            if (wet) return;
            samples.Sort();
            float median = samples[samples.Count / 2];
            int pad = (int)MathF.Round(median);
            float cut = MathF.Max(samples[^1] - pad, pad - samples[0]);
            if (cut > MaxCutFill) return;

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
        int below = Math.Max(0, -PoiGenerator.Gen.Structure.OpensFrom(occupied));
        var dug = new bool[below * occupied.Size.Z * occupied.Size.X];
        for (int i = 0; i < dug.Length; i++)
            dug[i] = PoiGenerator.Gen.Structure.Opens(layout.Blocks, occupied, new PInt3(occupied.Min.X + i % occupied.Size.X, i / (occupied.Size.X * occupied.Size.Z) - below, occupied.Min.Z + i / occupied.Size.X % occupied.Size.Z));
        foreach (var f in found.Where(f => f.Score < double.MaxValue).OrderBy(f => f.Score))
        {
            int fx = (int)Math.Floor(f.X - (lx0 + halfX)) + lx0, fz = (int)Math.Floor(f.Z - (lz0 + halfZ)) + lz0;
            if (bare.Floods(TerrainStamp.DugFloors(dug, fx, f.Pad - below, fz, occupied.Size.X, below, occupied.Size.Z, f.Pad))) continue;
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
        float tilt = ruin ? 0.08f + (PoiGenerator.Gen.Hash.Cell(new PInt3(origin.X, 0, origin.Z), 77) % 100) / 1000f : 0f;
        double depthAlong = Math.Abs(outward.X) * (lx1 - lx0) + Math.Abs(outward.Z) * (lz1 - lz0);
        int buryTop = ruin ? (int)Math.Ceiling(tilt * depthAlong) + 1 : 0;
        // Rooms below the pad (and the floor layer, which sits in the ground) stay open.
        // ...and the ground layer under a floor drawn at the pad's height (Structure.Floored), wherever the place starts.
        int carveMin = PoiGenerator.Gen.Structure.OpensFrom(occupied);
        int carveH = Math.Max(0, -carveMin) + buryTop;
        bool[] carve = null, walls = null;
        PoiSite seated = null;   // (the site, once made: carving reads it as built, where it has been)
        // Under the pad, from the place as it was built: where decay took a wall the ground it held back comes up to where the wall
        // stood and shows in the gap; carved by what stands now, that gap opened a pit in the ground outside, down into the rooms.
        // Over the pad (a half-buried ruin) from the place as it stands: its rooms stay open, a gap in the wall with them.
        void Recarve()
        {
            if (carve == null) return;
            for (int y = 0; y < carveH; y++)
            for (int z = 0; z < occupied.Size.Z; z++)
            for (int x = 0; x < occupied.Size.X; x++)
            {
                var cell = new PInt3(occupied.Min.X + x, carveMin + y, occupied.Min.Z + z);
                int i = (y * occupied.Size.Z + z) * occupied.Size.X + x;
                BlockGrid by = cell.Y < 0 || seated?.Built is not { } built ? layout.Blocks : built.Blocks;
                carve[i] = PoiGenerator.Gen.Structure.Opens(by, occupied, cell);
                walls[i] = PoiGenerator.Gen.Structure.OuterWall(by, occupied, cell);
            }
        }
        if (carveH > 0)
        {
            carve = new bool[carveH * occupied.Size.Z * occupied.Size.X];
            walls = new bool[carve.Length];
            Recarve();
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
        return seated = new PoiSite
        {
            Name = family.Name, // the kind of place only: the layout's own name repeats across worlds and the state shows when you get there
            Family = family, Layout = layout, State = state, Origin = origin, Footprint = footprint, Stamp = stamp,
            Recarve = Recarve, Siting = bestKind, CutFill = bestCut, Entrance = new TInt3(ox + e.X, bestPad + e.Y, oz + e.Z), Gates = gates, Extra = extra, HalfBuried = ruin,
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
