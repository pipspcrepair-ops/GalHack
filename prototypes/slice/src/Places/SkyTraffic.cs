using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using GalHack.Terrain;
using Godot;
using PlanetSurface.Poi;
using PhysicsSandbox.Bridges;
using Planets.Gen;
using PoiGenerator.Gen;
using Slice.Surface;
using Slice.Vehicles;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Places;

/// <summary>
/// A world's sky (design, "The journey to the core"). How much traffic a
/// world has is its own (T2.6; F6 replaces this ruling): one lone ship where its roll is settled and it has stops (two at
/// least, somewhere to fly between), none anywhere else. That ship, one generated Freeholder vessel (<see cref="SmallCraft"/>, never a stock blueprint), comes in
/// from out of sight to a settlement or port near the world's start or first point, flies between the world's places and lands at the
/// inhabited ones for a while, a scout circling the places it looks at on the way. Its lights are on at night; far off it is
/// drawn as a cheap stand-in. Trading at its stops waits for the trade system: <see cref="Stopped"/> is where that hooks in.
/// </summary>
public partial class SkyTraffic : Node
{
    public SurfaceZone Zone;

    public override void _Ready()
    {
        if (Zone == null) throw new InvalidOperationException($"{Name} was made without its world");
    }

    /// <summary>Who holds the pilot role aboard.</summary>
    public const string PilotName = "skyship-pilot";

    /// <summary>The highest it flies, m: under the 1,060 m altitude cap.</summary>
    public const float Ceiling = 1030f;

    /// <summary>How far from the start its stops lie, m: the sleeper sees it come and go.</summary>
    public float RouteReach = 5000f;

    /// <summary>Beyond this from the eye it is drawn as its stand-in, m.</summary>
    public float StandInFrom = 900f;

    public Skyship Ship { get; private set; }

    /// <summary>It came down at a place and stands there a while: where a trade at its stop would open.</summary>
    public event Action<Skyship, PoiSite> Stopped;

    /// <summary>Why there is no ship where its world's roll gives one: a fault, never the world having none (tests).</summary>
    public string Missing { get; private set; }

    /// <summary>Its traffic is worked out from its world: a ship, none, or a fault (<see cref="Missing"/>).</summary>
    public bool Rolled { get; private set; }

    /// <summary>The stops it would put down at (tests).</summary>
    public int StopCount => _stops?.Count ?? 0;

    List<PoiSite> _settled, _looks, _stops;
    StandIn _standIn;
    Rng _rng;
    bool _settledOnCollision, _night, _drawn;
    int _tick;
    Vector3 _start;

    /// <summary>What its ticks (and a town's walk of its people out on runs) are timed by, ms: the wall clock, or (tests) the main thread's own time, which the OS's other work never adds to.</summary>
    public static Func<double> Clock = () => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>What its last tick cost, ms: the pilot, and every tenth tick its upkeep (tests).</summary>
    public double LastTickMs { get; private set; }

    /// <summary>A garbage collection ran during its last tick.</summary>
    public bool LastTickCollected { get; private set; }

    /// <summary>Its worst tick since it spawned, ms, and what it was doing then (tests).</summary>
    public double WorstMs { get; private set; }
    public string WorstWhat { get; private set; } = "";

    /// <summary>The longest a spot search took in one tick, ms (tests).</summary>
    public double SearchWorstMs { get; private set; }

    /// <summary>The one step of a search that took the main thread the longest, ms, and what it was doing.</summary>
    public (double Ms, string Doing) SearchWorstStep { get; private set; }

    /// <summary>
    /// The places searches have asked what stands in them, and those of them not all built yet, each once (a typed one by its first part), with how long the build took the
    /// worker, ms, and how many ticks past its own the answer came (tests).
    /// </summary>
    public int PlacesAsked { get; private set; }
    public readonly List<(PoiSite Site, double Ms, long Late)> PlacesBuilt = new();

    List<GalHack.Structures.Int3> _lamps = new();
    int _firstLamp = -1;

    /// <summary>Each frame, its lamps' far points where its lamps are drawn now, lit while they are (none once it is a wreck).</summary>
    public override void _Process(double delta)
    {
        if (Ship == null || _firstLamp < 0 || Zone.Pois?.Far is not { } far) return;
        Vessel v = Ship.Vessel;
        if (!GodotObject.IsInstanceValid(v.Node)) return;
        Transform3D at = v.DrawTransform;
        Structure s = v.Structure;
        float cell = s.Grid.CellSize;
        for (int i = 0; i < _lamps.Count; i++)
        {
            GalHack.Structures.Int3 p = _lamps[i];
            bool lit = s.TryGet(p, out GalHack.Structures.Block b) && s.TypeOf(b).IsLight && !b.Off && Ship.Phase != SkyPhase.Wrecked;
            N.Vector3 out_ = Orientations.Matrix(b.Rot).Apply(new N.Vector3(0, 0, -0.6f));
            Vector3 local = (new Vector3(p.X, p.Y, p.Z) + new Vector3(out_.X, out_.Y, out_.Z)) * cell;
            LightSettings l = s.LightAt(p);
            far.SetLamp(_firstLamp + i, at * local, GalHack.Structures.Presentation.ChunkMesher.Rgb(l.Color), lit ? 1.4f : 0f, l.Anim == LightAnim.Strobe);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn || Ship == null && Rolled) return;
        double start = Clock();
        int gcs = GC.CollectionCount(0);
        string what;
        if (Ship == null) what = Coming();
        else
        {
            what = Ship.Phase.ToString();
            Ship.Tick((float)delta);
            if (++_tick % 10 == 0) { Upkeep(); what += " + upkeep"; }
        }
        LastTickMs = Clock() - start;
        // A collection that fell in its tick is the whole game's garbage, not its own work: it is told apart (tests).
        LastTickCollected = GC.CollectionCount(0) != gcs;
        if (!LastTickCollected && LastTickMs > WorstMs) (WorstMs, WorstWhat) = (LastTickMs, $"{what}{(Ship == null ? "" : $" to {Ship.Phase}")}, searching {SearchWorstMs:F1} ms at most");
    }

    // ---- The ship ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Its ship on the way in: what it is, whose place it stands by, what standing it up takes, worked out on a worker, and then the spot being looked for there. Null before its roll.
    /// </summary>
    (CraftRole Role, PoiSite Home, TickJob<(Structure Craft, Readied Ready)> Made, SpotSearch Spot)? _coming;

    /// <summary>Whose place its ship comes in to, from its roll on (tests).</summary>
    public PoiSite Home => _coming?.Home;

    /// <summary>The search for where it comes in to land (tests).</summary>
    internal SpotSearch Came => _coming?.Spot;

    /// <summary>The world's roll, once, then its ship readied, its spot looked for as any flight's is, a little each tick, and the ship on its way in to it.</summary>
    string Coming()
    {
        if (_coming is not { } c)
        {
            Roll();
            return "rolled";
        }
        // (The search reads the craft too: not while the worker is at it.)
        if (!c.Made.There(Zone.Tick)) return "being readied";
        if (c.Spot == null)
        {
            if (c.Made.Task.IsFaulted) Zone.Fault("readying a visiting ship", c.Made.Task.Exception);
            if (c.Made.Task.IsFaulted || c.Made.Task.Result.Craft == null)
            {
                (_coming, Rolled, Missing) = (null, true, c.Made.Task.IsFaulted ? "it couldn't be readied" : "no roll met its needs");
                return "none came";
            }
            Structure craft = c.Made.Task.Result.Craft;
            _standIn = new StandIn { Name = "StandIn", Visible = false };
            AddChild(_standIn);
            _standIn.Build(craft);
            _coming = c with { Spot = Search(c.Home, craft, null, 0, ComingLead - RoadsLead) };
            return "its stand-in built";
        }
        if (!Advance(c.Spot)) return "its spot looked for";
        Rolled = true;
        if (c.Spot.Spot is { } at) FlyIn(c.Made.Task.Result.Craft, c.Made.Task.Result.Ready, c.Role, c.Home, at);
        else Missing = "no clear ground by its home";
        return "come in";
    }

    void Roll()
    {
        Rolled = true; // (until a ship of its own is found to be coming)
        _rng = new Rng(Slice.Game.Seeds.Seed(Zone.Game.Worlds.WorldKeyOf(Zone), 0, Slice.Game.Roll.Traffic)); // the world's own: site 0
        _start = Zone.Places.NearestPoint(Zone.Start); // where the world's sleeper is (its start's own point before play)
        Stops();
        if (!Zone.Planet.Reading.Settled || _stops.Count < 2) return; // none: a valid answer
        CraftRole role = _rng.Below(2) == 0 ? CraftRole.Trader : CraftRole.Scout;
        float gravity = Zone.Physics.Zone.Strength;
        // Its home: the nearest inhabited place to the start that isn't on top of it.
        PoiSite home = _stops.OrderBy(p => (_settled.Contains(p) ? 0f : 1500f) + (Distance(p, _start) < 400f ? 1e6f : Distance(p, _start))).First();
        // (Its rolls are the worker's too, and the world's numbers with them: nothing else here asks for one till it is there.)
        Catalogue catalogue = Zone.Data.Catalogue;
        _coming = (role, home, Zone.Later(_ =>
        {
            Structure s = null;
            for (int i = 0; i < 8 && s == null; i++) s = SmallCraft.Roll(catalogue, role, CraftStyle.Freeholder, _rng.Below(int.MaxValue), gravity);
            if (s == null) return (null, null);
            GalHack.Structures.Building.Legal(s);
            return (s, Readied.Of(s));
        }, RoadsLead, "a visiting ship"), null);
        Rolled = false;
    }

    /// <summary>
    /// In the air on its way to its spot, on the far side of it from the sleeper: as far from them as its stops lie, or half its world round, where
    /// it is too small to be seen turning up.
    /// </summary>
    void FlyIn(Structure s, Readied made, CraftRole role, PoiSite home, LandingSpot down)
    {
        N.Vector3 spot = down.At, off = MathX.Flat(spot - Zone.Places.NearestPoint(spot.ToGodot()).ToNumerics());
        float d = off.Length(), far = MathF.Min(RouteReach, 0.45f * (float)Math.Min(Zone.Planet.Width, Zone.Planet.Height));
        N.Vector3 out_ = d > 1f ? off / d : N.Vector3.UnitX, from = spot + out_ * MathF.Max(far - d, 600f);
        from.Y = Skyship.Height(this, from, -out_, role);
        // Its blocks are drawn over the frames after this, and it is its stand-in till they all are; what it collides with is there at once, as it flies from its first tick.
        Vessel v = Vessel.Spawn(Zone, s, from, SkyPilot.HeadingOf(-out_), landed: false, drawLater: true, ready: made);
        v.BuildPendingShapes(int.MaxValue);
        v.Roles.Sat(PilotName, v.Chairs.First());
        Stock(v, role);
        Ship = new Skyship(this, v, role, home, down, _rng.Next());
        v.Wrapped += Ship.Shift; // its route is bound to its ship, round the map with it
        RemoveChild(_standIn);
        v.Drawn.AddChild(_standIn);
        Seen(v);
        // Its lamps carry at night as a lived-in place's do: far points, its real lights handing off to them.
        v.View.HandOff = true;
        _lamps = s.Blocks().Where(b => s.TypeOf(b.block).IsLight).Select(b => b.pos).ToList();
        _firstLamp = Zone.Pois?.Far?.AddLamps(_lamps.Count) ?? -1;
        GD.Print($"skyship: a {role} ({s.BlockCount} blocks, {StructureStats.Compute(s).Mass:F0} t) on its way in to {home.Family.Name}, {Distance(home, _start):F0} m from the start, from {MathX.Flat(from - spot).Length():F0} m off it");
    }

    /// <summary>Its holds: usable goods for a trader, a little for a scout; its generator fuel (CraftNeeds' minutes of its own hover) in core storage, its capacitor charged.</summary>
    void Stock(Vessel v, CraftRole role)
    {
        var items = Zone.Data.Items;
        var bill = new GalHack.Items.Bill();
        for (int i = 0; i < (role == CraftRole.Trader ? 4 : 1); i++)
            foreach (var (item, least, most) in Slice.Orbit.OrbitRules.Shared.LootFor(i % 2 == 0 ? "scrap" : "salvage"))
                if (items.Has(item) && _rng.Between(least, most) is int n && n > 0) bill.Add(item, n);
        if (items.TryGet("fuel-pack", out var pack) && pack.FuelUnits > 0)
            bill.Add(pack.Id, (int)Math.Ceiling(CraftNeeds.Default.FuelMJ(StructureStats.Compute(v.Structure), Zone.Physics.Zone.Strength) / (pack.FuelUnits * v.Power.Rules.FuelUnitMJ)));
        v.Storage.AddAll(bill);
        v.Power.ChargeMJ = v.Power.CapacityMJ;
    }

    /// <summary>The daylight where a ship is that its lights come on below, and go off over: apart, so they don't flicker at dusk.</summary>
    public const float LightsBelow = 0.3f, LightsOver = 0.4f;

    /// <summary>
    /// A few times a second: its lights by the daylight, its stand-in by the distance, and a landed hull set on the ground's collision once it streams in.
    /// </summary>
    void Upkeep()
    {
        Vessel v = Ship.Vessel;
        if (!GodotObject.IsInstanceValid(v.Node)) return;
        float day = PlanetSurface.Skies.SkyRig.DaylightOf(Zone.ToSunAt(v.Body.WorldPosition.ToGodot()).Y); // the world's day there, not the sky's at the eye
        if (_night ? day > LightsOver : day < LightsBelow) _night = !_night;
        if (Ship.Phase != SkyPhase.Wrecked && v.LightsOn != _night) v.LightsOn = _night;
        Seen(v);
        if (Ship.Phase != SkyPhase.Landed) _settledOnCollision = false;
        else if (!_settledOnCollision && v.Controller is { Frozen: true } && Collides(v.Body.WorldPosition))
        {
            _settledOnCollision = true;
            v.Settle();
        }
    }

    /// <summary>Drawn as its stand-in far off, and as it comes in till every block of it is drawn: it is never seen half there.</summary>
    void Seen(Vessel v)
    {
        _drawn |= v.View.Waiting == 0;
        bool far = !_drawn || v.Body.WorldPosition.ToGodot().DistanceTo(Zone.Places.EyeAt()) > StandInFrom;
        if (far) _standIn.Build(v.Structure);
        _standIn.Visible = far;
        v.View.Visible = !far;
    }

    public void Landed(Skyship ship) => Stopped?.Invoke(ship, ship.At);

    /// <summary>What it runs from: the sleeper on the world nearest it.</summary>
    public N.Vector3 Threat(N.Vector3 from) => Zone.Places.NearestPoint(from.ToGodot()).ToNumerics();

    // ---- Places ---------------------------------------------------------------------------------------------

    /// <summary>The inhabited places (or towns, ports and cities), the places a scout looks at (anything bigger than a shed), and the stops it puts down at.</summary>
    void Stops()
    {
        Growth = Zone.Planet.Flora.Book.Plants.Select(p => Zone.Planet.Flora.HeightRange(p)?.Max ?? 0f).DefaultIfEmpty().Max();
        var wholes = new HashSet<object>();
        var sites = Zone.Planet.Pois.Where(p => p.Whole == null || wholes.Add(p.Whole)).Where(p => p.Stamp != null).ToList();
        _settled = sites.Where(p => p.Occupancy != null || p.Tier >= PoiTier.Town).ToList();
        _looks = sites.Where(p => p.Tier >= PoiTier.Site && !p.Family.Id.StartsWith("flavour_")).ToList();
        // Where it puts down: the inhabited places within its reach of the start; where they are few, the nearest other places too.
        _stops = _settled.Where(p => Distance(p, _start) < RouteReach).ToList();
        foreach (PoiSite p in _looks.Where(p => !_stops.Contains(p)).OrderBy(p => Distance(p, _start)))
            if (_stops.Count < 4) _stops.Add(p);
        if (_stops.Count < 2) _stops = _settled.Concat(_looks).Distinct().ToList();
        _roofs = sites.Select(s => (s.Center.X, s.Center.Z, MathF.Max(s.Stamp.MaxX - s.Stamp.MinX, s.Stamp.MaxZ - s.Stamp.MinZ) * 0.5f + 60f, s.Origin.Y + Buildings(s))).ToArray();
    }

    /// <summary>A place's middle in the frame, nearest a point.</summary>
    public N.Vector3 CentreOf(PoiSite p, N.Vector3 near)
    {
        var (x, z) = p.Center;
        return Zone.Planet.NearestCopy(new Vector3((float)x, p.Origin.Y, (float)z), near.ToGodot()).ToNumerics();
    }

    float Distance(PoiSite p, Vector3 from) => MathX.Flat(CentreOf(p, from.ToNumerics()) - from.ToNumerics()).Length();

    /// <summary>
    /// Where to go next: a place it isn't at, near it, and within its reach of the start (running, away from the
    /// sleeper too). One of the few best, at random.
    /// </summary>
    public PoiSite NextStop(Skyship ship, bool lands, bool awayFromThreat = false)
    {
        N.Vector3 p = ship.Vessel.Body.WorldPosition, threat = Threat(p);
        List<PoiSite> pool = lands || _looks.Count < 2 ? _stops : _looks;
        var ranked = pool.Where(s => s != ship.At && s != ship.Bound).Select(s =>
        {
            N.Vector3 c = CentreOf(s, p);
            float score = MathX.Flat(c - p).Length() + MathF.Max(0f, Distance(s, _start) - RouteReach) * 3f;
            if (awayFromThreat) score -= MathX.Flat(c - threat).Length() * 0.5f;
            return (s, score);
        }).OrderBy(x => x.score).Take(4).ToList();
        return ranked.Count == 0 ? null : ranked[_rng.Below(ranked.Count)].s;
    }

    /// <summary>
    /// Where a hull means to put down: where its origin comes to rest there, the heading it stands on, the most left under one of its feet, m
    /// (<see cref="Standing.On"/>), whether trees stand in its reach, so that it fells what it comes down through, on a bridge its deck's height there,
    /// and whether it is inside a place (<see cref="Yard"/>).
    /// </summary>
    public readonly record struct LandingSpot(N.Vector3 At, float Heading, float Gap = 0f, bool Wooded = false, float? Deck = null, bool InPlace = false);

    /// <summary>A search for a clear spot to put down by a place, worked a little each tick (<see cref="Advance"/>) so no frame pays for all of it.</summary>
    public sealed class SpotSearch
    {
        public PoiSite Site;
        public bool Done;
        public LandingSpot? Spot;

        /// <summary>What its last step was at, for <see cref="SearchWorstStep"/>.</summary>
        internal string Doing = "waiting for the roads' plan";
        internal IEnumerator<bool> Steps;
        /// <summary>No spot's trees are read before this tick of the world.</summary>
        internal long From;
        /// <summary>The roads' plan, on the tick the search starts, or as soon after as its worker is done: what stands beside the roads is known before it looks.</summary>
        internal TickJob<Dictionary<long, List<PlanetSurface.Infra.InfraLayer.Piece>>> Roads;
        internal List<N.Vector3> But;
        /// <summary>How far round its rings of spots are turned: the world's roll as it starts.</summary>
        public float? Turn { get; internal set; }
        /// <summary>What it looks for a spot for.</summary>
        internal Structure Craft;
        /// <summary>What a spot has to leave less than under a foot, in place of the craft's own (tests).</summary>
        internal float? Past;
        /// <summary>The place whose open ground it looks at, at most one a search, and the spots there it could stand on.</summary>
        internal Yard Yard;
        internal List<LandingSpot> Yards = new();
        /// <summary>The place it had built to ask what stands there, a typed one's first part (tests).</summary>
        public PoiSite Built => Yards.Count > 0 ? Yard?.Builds.FirstOrDefault() : null;
    }

    /// <summary>
    /// Starts looking for a spot by a place: dry, away from other hulls, rocks and whatever stands there (<see cref="LandingGround"/>). One clear of trees whose ground its
    /// legs can stand on: in the place's own open ground, or the nearest round it, a road's or a bridge's as good as any, or where the place has no room, in the nearest other's
    /// there; with none, the nearest such ground with trees on it; with none of that either, the one that leaves the least under a foot, if its size allows that
    /// (<see cref="Standing.Past"/>).
    /// </summary>
    /// <param name="but">Spots it has been turned away from: it looks elsewhere.</param>
    public SpotSearch FindSpot(PoiSite site, Vessel ship, IEnumerable<N.Vector3> but = null) => Search(site, ship.Structure, ship, 0, 0, but);

    /// <summary>A search done again with no limit on what is left under a foot (tests: what the limit alone turns away).</summary>
    internal SpotSearch Unlimited(SpotSearch q, Vessel ship)
    {
        SpotSearch again = Search(q.Site, q.Craft, ship, 0, 0, q.But);
        (again.Turn, again.Past) = (q.Turn, float.PositiveInfinity);
        return again;
    }

    /// <param name="roads">Ticks from now it starts on.</param>
    /// <param name="woods">Ticks from now before which no spot's trees are read.</param>
    SpotSearch Search(PoiSite site, Structure s, Vessel self, int roads, int woods, IEnumerable<N.Vector3> but = null)
    {
        var q = new SpotSearch { Site = site, Craft = s, From = Zone.Tick + woods, Roads = Asked(Zone.Infra.Planning, Zone.Tick + roads, "the roads' plan"), But = but?.ToList() ?? new() };
        q.Steps = Candidates(q, site, s, self).GetEnumerator();
        return q;
    }

    /// <summary>Steps a search takes in a tick (a spot's trees asked for, or read): a count, never a time (T1.11), so where a ship sets down is the seed's.</summary>
    const int StepsPerTick = 24;

    /// <summary>
    /// Ticks from a spot's trees asked for to the tick they are read on. They come of the ground's own finest build, up to four chunks of it, and
    /// nobody waits the lead out: a ship stands at its stop, or holds over it, while it looks.
    /// </summary>
    const int WoodsLead = 120;

    /// <summary>The same as a world lets its ship in: every worker is on the ground and the places round whoever has just come.</summary>
    const int ComingLead = 600;

    /// <summary>
    /// Ticks from a world's ship rolled to its search's start, when what standing it up takes is there and the roads' plan is read: a worker makes that as the world is set up, so it is
    /// long done by then; the ship waits for either that isn't, never a tick.
    /// </summary>
    const int RoadsLead = 120;

    /// <summary>How far out from a place's edge a ship looks for its spot, m: on the ground round it, or in the open ground of another place.</summary>
    public const float RoundIt = 260f;

    /// <summary>Ways a hull is turned on a spot, an eighth of a turn apart: half round, as its feet lie much the same with its nose where its tail was.</summary>
    const int Headings = 4;

    /// <summary>Spots whose trees are asked for together, so a wooded place's many are not each waited out in turn.</summary>
    const int SpotsAhead = 8;

    /// <summary>Works a search on by this many steps (a tick's); true once it is done (found, or nowhere fits).</summary>
    public bool Advance(SpotSearch q, int steps = StepsPerTick)
    {
        double start = Clock(), was = start;
        for (int i = 0; i < steps && !q.Done; i++)
        {
            if (!q.Steps.MoveNext()) q.Done = true;
            double now = Clock();
            if (now - was > SearchWorstStep.Ms) SearchWorstStep = (now - was, q.Doing);
            was = now;
        }
        SearchWorstMs = Math.Max(SearchWorstMs, was - start);
        return q.Done;
    }

    /// <summary>What every answer a search asks its workers for is held back by on its way (tests: workers that don't come round to it).</summary>
    internal Func<Task> Held;

    /// <summary>An answer a search asks a worker for. No tick ever waits for one: the ship flies on, or stays where it is, till it is there (<see cref="TickJob{T}.There"/>).</summary>
    TickJob<T> Asked<T>(Task<T> answer, long due, string what) =>
        new(Held == null ? answer : Held().ContinueWith(_ => answer, TaskScheduler.Default).Unwrap(), due, what);

    IEnumerable<bool> Candidates(SpotSearch q, PoiSite site, Structure s, Vessel self)
    {
        while (!q.Roads.There(Zone.Tick)) yield return false;
        q.Doing = "its hull measured, its ground asked for";
        N.Vector3 c = MathX.Flat(CentreOf(site, self?.Body.WorldPosition ?? _start.ToNumerics()));
        float r = Radius(s), half = MathF.Max(site.Stamp.MaxX - site.Stamp.MinX, site.Stamp.MaxZ - site.Stamp.MinZ) * 0.5f, turn = q.Turn ??= (float)(_rng.Float() * Math.Tau);
        // The open spots round it and how it would stand on each, a few at a time and as far out as it has to look, on a worker: a hull's whole underside is a lot of
        // ground to look at.
        var stands = new Standing(s, new StructureVessel(s, Zone.Data.Handling).Legs, Zone.Data.Rules.Build.CraftGap);
        (var planet, var infra, var hulls, float furthest) = (Zone.Planet, Zone.Infra, Hulls(self), half + RoundIt);
        hulls.AddRange(q.But.Select(b => (b, r)));
        IEnumerator<LandingSpot?> looks = null;
        // What the scatter grows at each spot it could stand on, worked out for its chunks as the terrain does, never streamed in: read on its
        // tick, a fixed lead on, whether its chunks were worked out already or not, and in the order the spots were told.
        var asked = new Queue<(LandingSpot At, TickJob<List<PlanetSurface.Terrain.FloraSolid>> Woods)>();
        LandingSpot? wooded = null;
        foreach (bool _ in InPlace(own: true)) yield return false;
        if (q.Spot != null) yield break;
        bool another = q.Yards.Count == 0; // (one place a search)
        for (var ground = Look(); ground != null;)
        {
            while (!ground.There(Zone.Tick)) yield return false;
            q.Doing = "its ground told, spots' trees asked for";
            (List<LandingSpot> spots, bool more) = ground.Task.Result;
            ground = more ? Look() : null; // (the next few looked at while these ones' trees are waited for)
            foreach (LandingSpot spot in spots)
            {
                // (Every spot that fits is told before the first that doesn't.)
                if (spot.Gap > 0f && another)
                {
                    another = false;
                    foreach (bool _ in InPlace(own: false)) yield return false;
                    if (q.Spot != null) yield break;
                }
                if (spot.Gap > 0f && wooded != null) { ground = null; break; }
                Ask(spot);
                yield return false;
            }
            while (asked.Count > 0)
            {
                if (First()) yield break;
                yield return false;
            }
        }
        if (another) foreach (bool _ in InPlace(own: false)) yield return false;
        q.Spot ??= wooded;

        void Ask(in LandingSpot spot) => asked.Enqueue((spot, Asked(Zone.Scatter.Later(spot.At, r + CrownReach), Math.Max(q.From, Zone.Tick + WoodsLead), "a landing spot's trees")));

        // The open ground of the place itself, or of the nearest other with room.
        IEnumerable<bool> InPlace(bool own)
        {
            List<PoiSite> sites = own ? new() { site } : Yard.Round(planet, site, furthest);
            // (One that play has changed is read as it stands, a row a step: its plan and its seed are no word for it.)
            var read = new Dictionary<PoiSite, Yard>();
            foreach (PoiSite p in sites)
            {
                if (p.Whole != null || !Zone.Places.Changed(p)) continue;
                Yard yard = read[p] = Yard.Of(planet, p, r, planned: false);
                for (int row = 0; row < yard?.Rows; row++)
                {
                    yard.Read(p, Zone.Places.PlaceOf(p).Inst.Blocks, row);
                    yield return false;
                }
            }
            foreach (bool _ in InYard(q, () => Room(stands, sites.Select(p => read.TryGetValue(p, out Yard y) ? y : Yard.Of(planet, p, r)).Where(y => y != null),
                y => new LandingGround(planet, infra, hulls, c, furthest + r, s.Grid.CellSize * 0.5f, y), c, furthest))) yield return false;
            foreach (LandingSpot spot in q.Yards)
            {
                Ask(spot);
                yield return false;
            }
            while (asked.Count > 0)
            {
                if (First()) yield break;
                yield return false;
            }
        }

        TickJob<(List<LandingSpot> Spots, bool More)> Look() => Asked(Task.Run(() =>
        {
            looks ??= Standable(stands, new LandingGround(planet, infra, hulls, c, furthest + r, s.Grid.CellSize * 0.5f), c, half + r + 10f, furthest, turn, r, q.Past ?? stands.Past).GetEnumerator();
            var told = new List<LandingSpot>();
            for (int i = 0; i < LooksEach && told.Count < SpotsAhead; i++)
                if (!looks.MoveNext()) return (told, false);
                else if (looks.Current is { } spot) told.Add(spot);
            return (told, true);
        }), Zone.Tick + GroundLead, "a landing's ground");

        // The first of those asked for, once its tick has come: the spot if nothing grows there, else it is passed over.
        bool First()
        {
            q.Doing = "a spot's trees read";
            var (at, woods) = asked.Peek();
            if (at.Gap > 0f && wooded != null)
            {
                q.Spot = wooded;
                return true;
            }
            if (!woods.There(Zone.Tick)) return false;
            asked.Dequeue();
            if (at.InPlace && Zone.Places.Obstructs(at.At, r)) return false;
            Grown grown = GrownAt(at.At, r, woods.Task.Result, at.Deck);
            if (grown == Grown.Rocks) return false;
            at = at with { Wooded = grown == Grown.Trees };
            if (at is { Wooded: true, Gap: 0f })
            {
                wooded ??= at;
                return false;
            }
            q.Spot = at;
            return true;
        }
    }

    /// <summary>
    /// Finds the place with room by its plan and the spots there a hull can stand on, then asks on a worker what it is built with and leaves those that nothing stands on: a place its plan
    /// has no room in is never built to ask, and one that has been built, by whoever wanted it, is asked by the map that left (<see cref="PoiSite.Over"/>). Its ticks are its plan's (<see cref="PoiPlaces.LeadOf(int)"/>), and as many more as whatever
    /// a sleeper is walking up to may take first. No tick waits for the build: a ship flies on, or holds where it is, till the worker is done, and never goes elsewhere because it was slow.
    /// The spots are picked before it and it only leaves some out, so the ship comes down on the same one whenever the answer comes.
    /// </summary>
    IEnumerable<bool> InYard(SpotSearch q, Func<(Yard, List<LandingSpot>)> look)
    {
        q.Doing = "a place's plan and build";
        var plan = Asked(Task.Run(look), Zone.Tick + GroundLead, "a landing's places by their plans");
        while (!plan.There(Zone.Tick)) yield return false;
        (q.Yard, q.Yards) = plan.Task.Result;
        if (q.Yards.Count == 0 || q.Yard.Builds.Count == 0) yield break;
        IReadOnlyList<PoiSite> parts = q.Yard.Builds;
        long start = Zone.Tick + GiveWay, due = start + PoiPlaces.LeadOf(parts.Sum(p => p.Filled));
        while (Zone.Places.Working && Zone.Tick < start) yield return false;
        Yard yard = q.Yard;
        List<LandingSpot> spots = q.Yards;
        TickJob<(List<LandingSpot> Open, double BuildMs)> built = Zone.Later(_ =>
        {
            bool there = parts.All(p => p.Over != null);
            double from = Clock();
            yard.AsBuilt();
            return (spots.Where(s => yard.Open(Mathx.WrapX(s.At.X, Zone.Planet.Width), Mathx.Wrap(s.At.Z, Zone.Planet.Height))).ToList(), there ? 0 : Clock() - from);
        }, (int)(due - Zone.Tick), "a landing's place");
        while (!built.There(Zone.Tick)) yield return false;
        if (built.Task.IsFaulted)
        {
            Zone.Fault($"building {parts[0].Name} at {parts[0].Origin} for a ship to land in", built.Task.Exception);
            q.Yards = new();
            yield break;
        }
        var (open, ms) = built.Task.Result;
        PlacesAsked++;
        if (ms > 0) PlacesBuilt.Add((parts[0], ms, Zone.Tick - built.Due));
        // (What play has changed is asked as it stands too, as each spot is picked: PoiPlaces.Obstructs. The blocks of one it built go as those of any other the game builds do: PoiLayer.Keeps.)
        q.Yards = open;
    }

    /// <summary>Ticks a search gives whatever place a sleeper is walking up to before its own is built: the most one is given on a worker.</summary>
    const int GiveWay = PoiPlaces.MostLead;

    /// <summary>The first of some places with a spot in its open ground a hull can stand on, by their plans, and the best few there, no further off than any spot round the place it is bound for. Worker-safe.</summary>
    static (Yard, List<LandingSpot>) Room(Standing stands, IEnumerable<Yard> near, Func<Yard, LandingGround> round, N.Vector3 c, float furthest)
    {
        foreach (Yard yard in near)
        {
            LandingGround land = round(yard);
            var open = new List<LandingSpot>();
            foreach (N.Vector3 at in yard.Spots(c).Where(p => (p - c).Length() < furthest).Take(YardLooks))
            {
                if (land.Taken(at, yard.Hull)) continue;
                if (Best(stands, land, new Candidate(at, N.Vector3.UnitZ, null), land.FloorAt(at, yard.Hull)) is { Gap: 0f } fits) open.Add(fits with { InPlace = true });
                if (open.Count == SpotsAhead) break;
            }
            if (open.Count > 0) return (yard, open);
        }
        return (null, new());
    }

    /// <summary>Spots of a place's open ground a search looks at, at most.</summary>
    internal const int YardLooks = 200;

    /// <summary>
    /// The open spots round a place a hull can stand on, whatever grows there, one look at a time (null: that one is none): those where every foot reaches its ground and
    /// its hull is clear of it, ring by ring outward, sixteen a ring and along the bridges' decks as far out as that; then the best <see cref="Rough"/> of the rest, the
    /// least left under a foot first (never by a bridge's deck: a foot off that hangs in the air). On the undug ground, as nobody is near. Worker-safe.
    /// </summary>
    /// <param name="past">What is left under a foot has to be less than this.</param>
    static IEnumerable<LandingSpot?> Standable(Standing stands, LandingGround land, N.Vector3 c, float nearest, float furthest, float turn, float r, float past)
    {
        // Those that don't fit, by the least that can be left there till that is known to be left, then by what is.
        var rough = new PriorityQueue<(Candidate Spot, LandingSpot? Known), (float Gap, int Order)>();
        int order = 0;
        for (float ring = nearest; ring < furthest; ring += 14f)
            foreach (Candidate o in Enumerable.Range(0, 16).Select(k => turn + k * MathF.Tau / 16f).Select(a => new N.Vector3(MathF.Cos(a), 0f, MathF.Sin(a))).Select(out_ => new Candidate(c + out_ * ring, out_, null))
                .Concat(land.OnDecks(c, ring, ring + 14f).Select(d => new Candidate(d.At, d.Along, SkyPilot.HeadingOf(d.Along))))) // (its nose down the bridge, or it stands off its sides)
            {
                order++;
                LandingSpot? fits = null;
                if (!land.Taken(o.At, r))
                {
                    Underfoot floor = land.FloorAt(o.At, r);
                    float least = Turns(stands, o, floor).Min(t => t.Least);
                    LandingSpot? best = least > 0f ? null : Best(stands, land, o, floor);
                    if (best is { Gap: 0f }) fits = best;
                    else if (!floor.ByDeck && (best?.Gap ?? least) < past) rough.Enqueue((o, best), (best?.Gap ?? least, order));
                }
                yield return fits;
            }
        for (int told = 0; told < Rough && rough.TryDequeue(out var next, out var at);)
        {
            if (next.Known != null) told++;
            else if (Best(stands, land, next.Spot, land.FloorAt(next.Spot.At, r)) is { } best && best.Gap < past) rough.Enqueue((next.Spot, best), (best.Gap, at.Order));
            yield return next.Known;
        }
    }

    /// <summary>The ways it may stand on a spot, its nose away from the place or turned from there, with the least each can leave under a foot.</summary>
    static IEnumerable<(float Heading, float Least)> Turns(Standing stands, Candidate o, Underfoot floor) =>
        (o.Along is { } along ? new[] { along } : Enumerable.Range(0, Headings).Select(h => SkyPilot.HeadingOf(o.Out) + h * MathF.PI / Headings))
        .Select(h => (h, stands.LeastOn(floor, new Basis(Vector3.Up, h), o.At.X, o.At.Z)));

    /// <summary>The way that leaves the least there; null where it can't stand at all.</summary>
    static LandingSpot? Best(Standing stands, LandingGround land, Candidate o, Underfoot floor)
    {
        LandingSpot? best = null;
        foreach (var (heading, least) in Turns(stands, o, floor).OrderBy(t => t.Least))
        {
            if (least >= (best?.Gap ?? float.PositiveInfinity)) break;
            if (stands.On(floor, new Basis(Vector3.Up, heading), o.At.X, o.At.Z, best?.Gap) is var (y, gap)) best = new(o.At with { Y = y }, heading, gap, Deck: land.DeckAt(o.At));
        }
        return best;
    }

    /// <summary>A spot a search asks its ground of: which way is out from the place, and on a bridge the one heading it can stand on.</summary>
    readonly record struct Candidate(N.Vector3 At, N.Vector3 Out, float? Along);

    /// <summary>Spots that don't fit a search is told of: enough that one of them has no rock on it.</summary>
    const int Rough = 32;

    /// <summary>Open spots a worker looks at the ground of in one go, at most (<see cref="SpotsAhead"/> it can stand on end it sooner).</summary>
    const int LooksEach = 48;

    /// <summary>Ticks from a landing's ground asked of a worker to the tick it is taken on: a few tenths of a second's work, and nobody waits the lead out (<see cref="WoodsLead"/>).</summary>
    internal const int GroundLead = 120;

    /// <summary>
    /// Whether a spot it means to put down on is still clear, asked as it hovers there: of another hull that has come since it was picked, of what has been built in a place, and of rocks. Its ground, what
    /// stands on it and its trees (<see cref="InTheWay"/>) are as they were then; who is under it is asked apart (<see cref="SomeoneUnder"/>).
    /// </summary>
    public bool Clear(in LandingSpot spot, Vessel self)
    {
        float r = Radius(self.Structure);
        return !LandingGround.HullNear(Zone.Planet, Hulls(self), spot.At, r) && !(spot.InPlace && Zone.Places.Obstructs(spot.At, r)) && !(Zone.Scatter.Near(spot.At, r + CrownReach) is { } near && GrownAt(spot.At, r, near, spot.Deck) == Grown.Rocks);
    }

    /// <summary>The ground a ship may put down on round a point, as its search has it (tests).</summary>
    public LandingGround GroundRound(N.Vector3 at, float reach, Vessel self) => new(Zone.Planet, Zone.Infra, Hulls(self), at, reach, self.Structure.Grid.CellSize * 0.5f);

    /// <summary>
    /// Whether anybody is where a ship would come down: a sleeper or one of a town's people, up and about or not, within a pace of its hull as it will stand there, under
    /// it. They make way in their own time: it waits for them (<see cref="Skyship"/>).
    /// </summary>
    public bool SomeoneUnder(in LandingSpot spot, Vessel self)
    {
        var (lo, hi) = self.Structure.Bounds();
        float cell = self.Structure.Grid.CellSize, top = self.Body.WorldPosition.Y, foot = spot.At.Y + Lowest(self) - UnderBy;
        Vector3 at = spot.At.ToGodot(), least = new Vector3(lo.X - 0.5f, 0f, lo.Z - 0.5f) * cell - new Vector3(Pace, 0f, Pace), most = new Vector3(hi.X + 0.5f, 0f, hi.Z + 0.5f) * cell + new Vector3(Pace, 0f, Pace);
        Basis turned = new Basis(Vector3.Up, spot.Heading).Inverse();
        foreach (Slice.Player.Sleeper s in Zone.Sleepers)
            if (Under(s.Body.WorldFeet)) return true;
        foreach (Town town in Zone.Places.Towns)
            foreach (Town.Person p in town.People)
                if (!p.Dead && !p.Gone && Under(town.World(p.Pos))) return true;
        return false;

        bool Under(Vector3 feet)
        {
            feet = Zone.Planet.NearestCopy(feet, at);
            Vector3 p = turned * (feet - at);
            return p.X > least.X && p.X < most.X && p.Z > least.Z && p.Z < most.Z && feet.Y > foot && feet.Y < top;
        }
    }

    /// <summary>How near its hull's sides somebody is still under it, m; and how far under its lowest foot as it stands there (the ground falling away: deeper is a tunnel's, a cellar's or under a bridge).</summary>
    const float Pace = 1f, UnderBy = 1.5f;

    /// <summary>The lowest of a craft from its origin, its legs all the way out, m.</summary>
    internal static float Lowest(Vessel v)
    {
        float low = (v.Structure.Bounds().min.Y - 0.5f) * v.Structure.Grid.CellSize;
        foreach (GearLeg leg in v.Spec.Legs) low = MathF.Min(low, leg.Hip.Y - leg.Length);
        return low;
    }

    /// <summary>
    /// The trees still standing that a ship comes down through onto a spot (<see cref="InTheWayLater"/>), the last to be met first, each with how high its origin is
    /// over where it comes to rest as its hull or a leg meets it.
    /// </summary>
    public List<(long Plant, N.Vector3 Root, float Meets)> InTheWay(Vessel v, Task<List<(long Plant, N.Vector3 Root, float Top)>> asked)
    {
        float low = Lowest(v);
        return Zone.Scatter.Standing(asked).Select(t => (t.Plant, t.Root, t.Top - low)).OrderBy(t => t.Item3).ThenBy(t => t.Plant).ToList();
    }

    /// <summary>Those trees asked of a worker, a flight ahead of the landing: up to over the tallest there are.</summary>
    public Task<List<(long Plant, N.Vector3 Root, float Top)>> InTheWayLater(Vessel v, in LandingSpot at) =>
        Zone.InTheWayLater(v.Structure, new Transform3D(new Basis(Vector3.Up, at.Heading), at.At.ToGodot()), Growth * 1.5f, v.Spec.Legs);

    /// <summary>Where every other hull is and how far off its middle another keeps: a wreck's own reach, more for one that may fly.</summary>
    List<(N.Vector3 At, float Keep)> Hulls(Vessel self) =>
        Zone.Vessels.Where(v => v != self).Select(v => (v.Body.WorldPosition, v.IsWreck ? Radius(v.Structure) : MathF.Max(25f, Radius(v.Structure))))
            .Concat(Zone.Devices.Where(d => d.HeldBy == null).Select(d => (d.At.Origin.ToNumerics(), DeviceReach)))
            .Concat(Zone.Bikes.All.Where(b => !b.Ridden).Select(b => (b.Position.ToNumerics(), -HoverBike.HullMin.Z))).ToList(); // (a ridden one is its rider's to move: SomeoneUnder)

    /// <summary>How far out from its middle a device set down on the ground (a constructor, a climate pod) reaches, m.</summary>
    const float DeviceReach = 1f;

    /// <summary>How far round a spot the scatter is looked at: a crown reaches out over its trunk.</summary>
    const float CrownReach = 12f;

    /// <summary>What the scatter has within a hull's reach of a spot: nothing, plants that can be felled alone, or something that can't (a rock, a crystal).</summary>
    enum Grown { Nothing, Trees, Rocks }

    /// <param name="deck">On a bridge, its deck's height: what grows wholly under it is in nobody's way.</param>
    Grown GrownAt(N.Vector3 p, float r, List<PlanetSurface.Terrain.FloraSolid> near, float? deck = null)
    {
        var planet = Zone.Planet;
        Grown grown = Grown.Nothing;
        double cx = Mathx.WrapX(p.X, planet.Width), cz = Mathx.Wrap(p.Z, planet.Height);
        foreach (var s in near)
        {
            float dx = (float)Mathx.WrapDelta(s.Center.X - cx, planet.Width), dz = (float)Mathx.WrapDelta(s.Center.Z - cz, planet.Height);
            float reach = r + 1.5f + ScatterSolids.Reach(s);
            if (dx * dx + dz * dz >= reach * reach || planet.Felled.Contains(s.Id)) continue;
            if (s.Center.Y + s.Extents.Length() * (s.IsCanopy ? s.Scale : 1f) < deck) continue;
            if (!(PlanetSurface.Terrain.FarBuilder.Solids.Of(s.Kind)?.Wood > 0)) return Grown.Rocks;
            grown = Grown.Trees;
        }
        return grown;
    }

    /// <summary>Its reach round its middle on the ground, m.</summary>
    static float Radius(Structure s)
    {
        var (lo, hi) = s.Bounds();
        return 0.5f * new Vector2(hi.X - lo.X + 1, hi.Z - lo.Z + 1).Length() * s.Grid.CellSize + 1.5f;
    }

    /// <summary>The highest thing on the way ahead but for what grows there (<see cref="Growth"/>): the ground (or the sea) every 40 m, and over a place its buildings' allowance.</summary>
    public float HighestAhead(N.Vector3 from, N.Vector3 dir, float ahead)
    {
        float top = float.MinValue, sea = Zone.Planet.Source.WaterLevel;
        for (float d = 0f; d <= ahead + 1f; d += 40f)
        {
            N.Vector3 q = from + dir * d;
            top = MathF.Max(top, MathF.Max(Zone.Grounds.Natural(q.X, q.Z), sea));
        }
        var planet = Zone.Planet;
        double fx = Mathx.WrapX(from.X, planet.Width), fz = Mathx.Wrap(from.Z, planet.Height);
        foreach (var (x, z, reach, roof) in _roofs)
        {
            if (roof <= top) continue;
            float rx = (float)Mathx.WrapDelta(x - fx, planet.Width), rz = (float)Mathx.WrapDelta(z - fz, planet.Height);
            if (MathF.Abs(rx) > ahead + reach || MathF.Abs(rz) > ahead + reach) continue;
            float along = Math.Clamp(rx * dir.X + rz * dir.Z, 0f, ahead);
            float sx = rx - dir.X * along, sz = rz - dir.Z * along;
            if (sx * sx + sz * sz < reach * reach) top = roof;
        }
        return top;
    }

    /// <summary>Every place's middle (canonical), its reach and how high its buildings may stand: what the way ahead is held over.</summary>
    (double X, double Z, float Reach, float Roof)[] _roofs;

    /// <summary>How high its tallest tree may stand over the ground, m: whatever flies low over land it doesn't know keeps over that.</summary>
    public float Growth { get; private set; }

    /// <summary>The height a place's buildings may reach over its pad, m: a city's towers stand tall.</summary>
    static float Buildings(PoiSite s) => s.Tier >= PoiTier.City ? 90f : s.Tier >= PoiTier.Town ? 40f : 25f;

    public bool Collides(N.Vector3 p) => Zone.Streamer.CollidesAt(p.ToGodot());
}
