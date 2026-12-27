using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GalHack.Physics.Engine;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using Wildlife;
using Terrain = Wildlife.Terrain;

namespace Slice.Surface;

/// <summary>
/// The planet's own fauna, rolled by the wildlife generator from the planet's seed, living on squares of real ground round the
/// world's interest points (ARCHITECTURE.md 2: "Streaming, collision, wildlife, weather hazards and places run per point"). Each
/// square is a <see cref="LifePatch"/>: a wildlife sim in its own frame, its origin at its middle, positions converted on the way in
/// and out. Creatures read the planet's natural heights, baked on the patch's 2 m grid.
///
/// Points near one another share a square; no two squares overlap. A point well away from the middle of its square, or come
/// within the drawn distance of another's, lays the squares out again: the new ones are baked on workers (snapped to a 100 m grid,
/// so a place always gets the same animals), and swapped in together, every creature standing inside one carried across. What
/// lives on new ground is rolled by its ground cell, never by the way walked there. An undrawn world's patches step all the same
/// (ARCHITECTURE.md rule 12): only the drawn world draws, the patch round its camera.
/// </summary>
public partial class WildlifePatch : Node3D, ILookTargets
{
    const float Snap = 100f;

    public SurfaceZone Zone;

    /// <summary>The world's patches, one round each group of its points (<see cref="SetWorld"/>, <see cref="SetSpace"/>): never two over one spot.</summary>
    public IReadOnlyList<LifePatch> Patches => _patches;
    readonly List<LifePatch> _patches = new();

    /// <summary>
    /// The patch round the world's view focus, and its sim, frame and numbers: what the view draws, and what tests and readouts
    /// read. The simulation reads the patch at a point (<see cref="PatchAt"/>, <see cref="SimOf"/>) or every patch.
    /// </summary>
    public LifePatch Near => (Zone == null ? null : PatchAt(Zone.Focus())) ?? throw new InvalidOperationException($"wildlife {Name} was never given its world");
    public WildSim Sim => Near.Sim;
    public Vector3 Origin => Near.Origin;
    public Vector3 PatchLocal(Vector3 frame) => Near.PatchLocal(frame);
    public Vector3 FromPatch(Vector3 local) => Near.FromPatch(local);

    /// <summary>Everything that moves on this world, from the bestiary.</summary>
    public WorldLife Life => _life?.Value;
    public PlanetFauna Fauna => Life?.Fauna;
    public WildlifeView View { get; private set; }

    /// <summary>Wildlife's own synthesised calls: every wind-up is heard before it lands.</summary>
    public ProceduralAudio Audio { get; private set; }

    /// <summary>What's in the air from their throats.</summary>
    public SpitView Spit { get; private set; }

    /// <summary>The tells of the patch's ambushers and hunters: grit, shadows, scratching, rattles.</summary>
    public TellView Tells { get; private set; }

    /// <summary>The creatures' contact shapes round every sleeper of this world, fitted on its ticks.</summary>
    public CreatureBodies Bodies { get; private set; }

    /// <summary>Creatures living inside places and caves, each in a sim of its own anchored where it is (never swapped).</summary>
    public readonly List<DeepSite> Sites = new();

    /// <summary>The patches were laid out again: settlements find the patch they stand in and move their area and animals into it.</summary>
    public event Action Swapped;

    /// <summary>Whether a zone point is inside something built on the surface (the places standing; set by the game).</summary>
    public Func<Vector3, bool> SolidAt;

    /// <summary>Your standing with whoever holds the ground at a zone point (set by the game; nobody: 0).</summary>
    public Func<Vector3, float> StandingAt;

    /// <summary>
    /// The sleepers as this world's creatures see them: every sleeper whose world it is, found again each tick. Each is a target
    /// of the one patch whose square holds them, and of every place's and cave's sim (<see cref="DeepSite.FrameOf"/>).
    /// </summary>
    public IReadOnlyList<ITarget> Sleepers => _sleepers;
    readonly List<ITarget> _sleepers = new();
    readonly HashSet<ITarget> _known = new();
    readonly Dictionary<ITarget, LifePatch> _targetIn = new();

    /// <summary>Whether a target, as any of this world's sims sees it, is a sleeper.</summary>
    public bool IsSleeper(ITarget t) => _sleepers.Contains(t is FrameTarget f ? f.Inner : t);

    /// <summary>One connected sleeper's keeping of the life round them: where they are, and their refills' and the world's own kinds' upkeep.</summary>
    internal sealed class Keeping
    {
        public Slice.Player.Sleeper Sleeper;
        public LifePatch Patch;
        /// <summary>Where they are (zone frame), and whether on foot (a vessel's rider lays no patch out: <see cref="Plan"/>).</summary>
        public Vector3 At;
        public bool Walking, Seen;
        public float RefillClock, HauntClock, OwnClock;
        public Vector3 RefilledFrom, OwnLast, Heading;
        public bool Refilled;
        /// <summary>Its speed on the world's tick, and where it stood the tick before (<see cref="TrackTravel"/>).</summary>
        public Vector3 Velocity, LastAt;
        public bool Tracked;
    }

    readonly Dictionary<Slice.Player.Sleeper, Keeping> _keeping = new();
    /// <summary>This tick's keepings, in the game's order of its sleepers.</summary>
    readonly List<Keeping> _points = new();

    /// <summary>The world's wildlife time, s: its patches' sims', one clock (a new patch takes it on).</summary>
    public float Time => _patches.Count > 0 ? _patches[0].Sim.Time : 0f;

    /// <summary>Patches baked so far (the first counts).</summary>
    public int Baked { get; private set; }

    /// <summary>A creature lunged at a sleeper (<see cref="AttackEvent.Target"/>): hit or not, with its damage (wildlife's own scale, a share of 100).</summary>
    public event Action<AttackEvent> Attacked;

    /// <summary>What was thrown from a throat came down (hit someone or not).</summary>
    public event Action<Gob, bool> Splashed;

    /// <summary>A creature went for someone other than a sleeper (a townsperson out of town).</summary>
    public event Action<AttackEvent> Bitten;

    /// <summary>A creature started winding up an attack on a sleeper: the warning before any harm.</summary>
    public event Action<AttackEvent> Telegraphed;
    /// <summary>The ground shakes under something heavy (a stomp, a charge's footfalls), in the zone's frame.</summary>
    public event Action<QuakeEvent> Quaked;

    /// <summary>A creature died, and what killed it (a sleeper's target, another creature, or nothing).</summary>
    public event Action<Creature, ITarget> Died;

    /// <summary>One of the open country's people held at gunpoint tossed down goods (who, at whom, where to land in its patch's frame, how frightened); a Husk's body or held one rose a Husk (any sim).</summary>
    public event Action<Creature, ITarget, Vector3, float> Offered;
    public event Action<SeizeEvent> Turned;
    internal void RaiseTurned(SeizeEvent e) => Turned?.Invoke(e);

    bool _frozen;
    public bool Frozen
    {
        get => _frozen;
        set
        {
            _frozen = value;
            foreach (LifePatch p in _patches) p.Sim.Frozen = value;
        }
    }

    /// <summary>The world's fish, or null where its water is tainted.</summary>
    public Schools Fish { get; private set; }

    /// <summary>How livable this world is, 0..1.</summary>
    public float Livable { get; private set; } = 1f;

    PlanetWorld _planet;

    /// <summary>A square of a new layout: the patch kept for it, or the job baking its ground.</summary>
    sealed record Square(Vector3 Origin, float Half, float MadeFor, LifePatch Keep, TickJob<(Terrain, NavGrid, Vector3, List<(long, Obstacle)>)> Job);
    List<Square> _baking;

    Lazy<WorldLife> _life;

    /// <summary>What this world's life is (its conditions, from its layers and story), worked out once; worker-safe.</summary>
    WorldLife RollLife(PlanetWorld planet)
    {
        var rules = Zone.Data.Rules.Wildlife;
        Livable = rules.LivableOn(planet.Spec);
        var world = WorldConditions.Of(planet.Spec, rules.Alienness, climate: planet.Map.Climate);
        // What the suit reads on this world is what bodies here live with: its one oxygen figure, and its air at sea level read against the floor.
        world.Oxygen = (float)Zone.Oxygen;
        world.BadAir = !Zone.Breathable;
        var climate = Zone.Data.Rules.Climate;
        if (climate.RadiationByArchetype.TryGetValue(planet.Spec.Archetype.ToString(), out double radiation)) world.Radiation = (float)radiation;
        // Its depth in the galaxy: the Husks spread outward from the core. And a world whose roll has the Bloom's country is a Hollow world.
        world.Coreward = Math.Max(0f, planet.Depth);
        // What its layers say of what lives here: a Hollow world's fungus has its wildlife; its history
        // sets loose stock, feral packs and twisted predators, thins it out or twists it.
        PoiGenerator.Gen.WorldReading layers = planet.Reading;
        world.Bloom = layers.HollowWorld;
        world.Stock = layers.Stock;
        world.Working = layers.Working;
        world.Ferals = layers.Ferals;
        world.Predators = layers.Predators;
        world.Density = layers.Density;
        world.Mutagen = Math.Max(world.Mutagen, layers.Mutagen);
        // Its story: how it fell, its theme, who lives on it now, its eras and paint: what walks it beside its wild.
        Story(world, planet.Layers, planet.Profile, layers);
        // How much lives here is the world's own: its type's livability and what its layers say of it (a dead,
        // barren or poisoned world quiet, a rich one alive); where on it, its land decides (Richness).
        Livable *= Mathf.Lerp(1f, layers.Density, rules.LayerWeight);
        MeasureRichness();
        return Bestiary.Roll(Zone.Data.Wildlife, world);
    }

    Task<WorldLife> _rollingAhead;
    Task<(Terrain, NavGrid, Vector3, List<(long, Obstacle)>)> _bakingAhead;

    /// <summary>The world the life was rolled ahead for, and its generation then: <see cref="SetWorld"/> takes it only for that world, still current.</summary>
    (PlanetWorld Planet, PlanetSurface.World.Generation.Stamp Of) _ahead;

    /// <summary>
    /// Starts rolling a world's life on a worker ahead of <see cref="SetWorld"/>, and baking its first patch round its landing
    /// site: a world made while you are elsewhere (a warp's destination) then sets its life in its arrival's piece instead of
    /// rolling it and baking the patch on the main thread (most of a second each).
    /// </summary>
    public void RollAhead(PlanetWorld planet)
    {
        if (_life != null) return;
        _ahead = (planet, Zone.Generation.Now);
        Task<WorldLife> rolling = _rollingAhead = Zone.Generation.Run(_ => RollLife(planet));
        _life = new Lazy<WorldLife>(() => rolling.Result);
        Vector3 at = Snapped(new Vector3((float)planet.Landing.X, 0f, (float)planet.Landing.Y));
        float half = PatchHalf;
        _bakingAhead = Zone.Generation.Run(_ => Bake(planet, at, half, null));
    }

    /// <summary>Any life rolled ahead, and its first patch, are ready.</summary>
    public bool LifeReady => (_rollingAhead?.IsCompleted ?? true) && (_bakingAhead?.IsCompleted ?? true);

    public void SetWorld(PlanetWorld planet, Vector3 landing)
    {
        // Life rolled ahead for another world, or for one freed since: dropped.
        if (_ahead.Planet != null && (_ahead.Planet != planet || !_ahead.Of.Current)) (_life, _bakingAhead) = (null, null);
        _ahead = default;
        _life ??= new Lazy<WorldLife>(() => RollLife(planet));
        _planet = planet;
        _ = Life;
        // Fish in its waters, where the water is clean (decoration round the eye: Schools).
        if (Schools.Clean(planet.Spec.Archetype, Life.World, planet.Layers))
        {
            Fish = new Schools { Name = "Fish", Planet = planet, Seed = Life.Seed, Eye = () => Zone.Camera?.GlobalPosition ?? Zone.Focus() };
            AddChild(Fish);
        }
        Dress();
        // The first is baked here and now (or was, ahead, on a worker), without its woods: the next is baked with them as soon as it can be.
        Vector3 at = Snapped(landing);
        float half = PatchHalf;
        var job = _bakingAhead is { } ahead && ahead.Result.Item3 == at ? ahead : Task.FromResult(Bake(planet, at, half, null));
        _bakingAhead = null;
        _clearOf.Clear();
        _clearOf.Add(landing);
        SwapIn(new List<Square> { new(at, half, half, null, new TickJob<(Terrain, NavGrid, Vector3, List<(long, Obstacle)>)>(job, Zone.Tick, "a world's first wildlife square")) });
    }

    /// <summary>
    /// Space round a world: no ground to bake a patch of, and nothing living out in it yet (its roster is the world's: vacuum fauna
    /// is later), so its one patch is the same sim, empty, on flat nothing, and every sleeper in it is its target.
    /// </summary>
    public void SetSpace()
    {
        Dress();
        float half = Zone.Data.Rules.Wildlife.PatchHalfSize;
        var p = new LifePatch { Sim = new WildSim(Zone.Data.Wildlife, new Terrain(static (_, _) => 0f, half), new NavGrid(half, 3f)) { SpaceNav = Zone.Paths, Frozen = _frozen, ActivityCycles = true, Detail = View.Detail }, MadeFor = half };
        Rule(p.Sim);
        _patches.Add(p);
        Show(p, null);
    }

    /// <summary>
    /// A person's view as this world draws them (T2.4: each world's own, never one shared by every world): they dissolve in and
    /// out at the far edge as its creatures do, and their coming into view is its to count.
    /// </summary>
    public PersonView Dressed(PersonView view)
    {
        view.Fader = View.Fader;
        view.FarRange = View.PeopleFar;
        view.Arrives = d =>
        {
            PeopleCameIn++;
            PlanetSurface.Fx.PopLog.Note("person", "comes into view", d, 1.8f, 0f);
        };
        return view;
    }

    /// <summary>How many of this world's people have come into view built (its pop-in count).</summary>
    public int PeopleCameIn { get; private set; }

    /// <summary>The bodies, calls, spit and tells of the drawn patch's creatures, and the contact shapes of all of them, made once with its world.</summary>
    void Dress()
    {
        // People first, then threats, the harmless only near you and in sight, a few at a time (WildlifeView's tiers).
        View = new WildlifeView { Name = "Creatures", MostNew = 2, AmbientBudget = 24, ThreatsSleep = true, InView = p => Zone.Camera is not { } eye || _shown == null || eye.IsPositionInFrustum(_shown.FromPatch(p)) };
        View.Shown = (c, d, shown, jump) =>
        {
            PlanetSurface.Fx.PopLog.Note("creature", shown ? "comes into view" : "goes from view", d, c.Species.BodyLength, jump);
            if (shown && d < 90f && PlanetSurface.Fx.PopLog.On) GD.Print($"(came into view near: {c.Species.Name} at {d:F0} m, {c.Age:F1} s old, {(c.Species.Flies ? "a flyer" : "on the ground")}, kept {Kept(c)})");
        };
        View.Fader = (n, shows) =>
        {
            if (shows >= 1f) PlanetSurface.Fx.Fade.Clear(n);
            else PlanetSurface.Fx.Fade.Set(n, 0f, shows);
        };
        // Far off, a body stands on the far land as drawn, not the sim's finer ground under it (a far chunk is a coarser mesh).
        View.Lift = c =>
        {
            if (_shown == null || Zone.Streamer?.DrawnGround(_shown.FromPatch(c.Position)) is not float drawn) return 0f;
            return drawn - _shown.Sim.Terrain.Height(c.Position.X, c.Position.Z);
        };
        AddChild(View);
        Audio = new ProceduralAudio { Name = "Calls" };
        AddChild(Audio);
        View.Audio = Audio;
        Spit = new SpitView { Name = "Spit" };
        AddChild(Spit);
        Tells = new TellView { Name = "Tells", Audio = Audio };
        AddChild(Tells);
        Bodies = new CreatureBodies { Name = "CreatureBodies", Zone = Zone };
        Zone.AddChild(Bodies);
    }

    static Vector3 Snapped(Vector3 p) => new(MathF.Round(p.X / Snap) * Snap, 0f, MathF.Round(p.Z / Snap) * Snap);

    /// <summary>
    /// The ground and nav grid of a patch of the planet around a point, with its woods once their chunks are worked out
    /// (worker-safe: the generator's heights and the scatter's solids only).
    /// </summary>
    static (Terrain, NavGrid, Vector3, List<(long, Obstacle)>) Bake(PlanetWorld planet, Vector3 origin, float halfSize, Task<List<PlanetSurface.Terrain.FloraSolid>> woods)
    {
        float ox = origin.X, oz = origin.Z;
        // The ground itself, under water too: what is in water swims, wades or sinks (Locomotion.Swim). Pure generator reads: safe on a worker, and on several.
        float Height(float x, float z) => planet.Terrain.Natural(ox + x, oz + z);
        var terrain = new Terrain(Height, halfSize);
        var nav = new NavGrid(terrain.HalfSize, 3f);
        // Creatures keep out of the sea and the rivers, coming no nearer than the edge to drink (the water read row by row across the cores).
        int n = (int)MathF.Ceiling((2f * terrain.HalfSize - 3f) / 6f);
        var wet = new bool[n * n];
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            float z = -terrain.HalfSize + 3f + j * 6f;
            for (int i = 0; i < n; i++)
            {
                float x = -terrain.HalfSize + 3f + i * 6f;
                wet[j * n + i] = terrain.Height(x, z) < planet.Source.WaterLevel + 0.5f || planet.Source.WaterSurfaceAt(Mathx.WrapX(ox + x, planet.Width), Mathx.Wrap(oz + z, planet.Height), out _);
            }
        });
        for (int k = 0; k < wet.Length; k++)
            if (wet[k]) nav.AddObstacle(new Vector3(-terrain.HalfSize + 3f + k % n * 6f, 0f, -terrain.HalfSize + 3f + k / n * 6f), 3.5f);
        nav.Ground(terrain); // a height and slope a cell, here on the worker, not as the sim is made on the main thread
        return (terrain, nav, origin, Wood(planet, nav, origin, terrain.HalfSize, woods?.Result));
    }

    // ---- Points and layout ----------------------------------------------------------------------

    /// <summary>A zone point at its copy nearest a patch's middle.</summary>
    Vector3 Nearest(Vector3 zone, LifePatch p) => Nearest(zone, p.Origin);
    Vector3 Nearest(Vector3 zone, Vector3 to) => _planet != null ? _planet.NearestCopy(zone, to) : zone;

    /// <summary>The patch whose square holds a zone point, or null (off the ground: in space the one patch holds everything).</summary>
    public LifePatch Holder(Vector3 zone)
    {
        foreach (LifePatch p in _patches)
            if (p.Holds(Nearest(zone, p))) return p;
        return !Zone.HasGround && _patches.Count > 0 ? _patches[0] : null;
    }

    /// <summary>The patch at a zone point: the one holding it, else the nearest (null before the world is given its life).</summary>
    public LifePatch PatchAt(Vector3 zone)
    {
        if (Holder(zone) is { } held) return held;
        LifePatch best = null;
        float nearest = float.MaxValue;
        foreach (LifePatch p in _patches)
        {
            float d = p.Outside(Nearest(zone, p));
            if (d < nearest) (nearest, best) = (d, p);
        }
        return best;
    }

    /// <summary>A sleeper's spot in the frame of the patch that has them as its target (or the patch at the spot).</summary>
    public Vector3 LocalOf(ITarget sleeper, Vector3 zone)
    {
        LifePatch p = _targetIn.GetValueOrDefault(sleeper) ?? PatchAt(zone);
        return p == null ? zone : p.PatchLocal(Nearest(zone, p));
    }

    /// <summary>
    /// The world's sleepers found again (each tick, in the game's order): every sleeper whose world this is, a target here, and each
    /// connected one a point life is kept round. Places' and caves' sims see one come and go with it.
    /// </summary>
    void Gather()
    {
        _sleepers.Clear();
        _points.Clear();
        foreach (Keeping k in _keeping.Values) k.Seen = false;
        if (Zone.Game is { } game)
            foreach (Slice.Player.Sleeper s in game.Sleepers)
            {
                if (s.Body?.Zone != Zone) continue;
                _sleepers.Add(s.Target);
                if (!s.Connected) continue;
                if (!_keeping.TryGetValue(s, out Keeping k)) _keeping[s] = k = new Keeping { Sleeper = s };
                k.Seen = true;
                k.At = Slice.Worlds.WorldManager.PointAt(s.Body);
                k.Walking = s.Body.Body.Frame == null;
                _points.Add(k);
            }
        foreach (var (s, k) in _keeping)
            if (!k.Seen) _gone.Add(s);
        foreach (Slice.Player.Sleeper s in _gone) _keeping.Remove(s);
        _gone.Clear();
        foreach (ITarget t in _sleepers)
            if (_known.Add(t))
                foreach (DeepSite site in Sites) site.FrameOf(t);
        _left.Clear();
        foreach (ITarget t in _known)
            if (!_sleepers.Contains(t)) _left.Add(t);
        foreach (ITarget t in _left)
        {
            _known.Remove(t);
            foreach (DeepSite site in Sites) site.Forget(t);
            if (_targetIn.Remove(t, out LifePatch p)) p.Sim.Targets.Remove(t);
        }
        Assign();
    }

    readonly List<Slice.Player.Sleeper> _gone = new();
    readonly List<ITarget> _left = new();

    /// <summary>Each sleeper a target of the patch holding them, and each point kept by it.</summary>
    void Assign()
    {
        foreach (ITarget t in _sleepers)
        {
            LifePatch now = Holder(((Slice.Player.SleeperTarget)t).Sleeper.Body.WorldFeet), was = _targetIn.GetValueOrDefault(t);
            if (now == was) continue;
            was?.Sim.Targets.Remove(t);
            if (now == null) _targetIn.Remove(t);
            else
            {
                now.Sim.Targets.Add(t);
                _targetIn[t] = now;
            }
        }
        foreach (LifePatch p in _patches) p.Round.Clear();
        foreach (Keeping k in _points)
        {
            k.Patch = Holder(k.At);
            k.Patch?.Round.Add(k);
        }
    }

    /// <summary>
    /// The patches laid out again when they no longer fit the points, and a layout baked on workers swapped in on its tick, a fixed
    /// lead after it was laid out (<see cref="BakeLead"/>; T1.11), the tick waiting for any bake not done; its swap's work read
    /// ahead meanwhile, a few pieces a tick (<see cref="ReadAhead"/>; at once, and all of it, when <paramref name="now"/>). A point on
    /// foot lays them out when it is well off the middle of its square (half the one-point half from it), off every square, or within
    /// the drawn distance of a square not its own; a new spawn distance, or a patch baked without its woods, too.
    /// </summary>
    void Plan(bool now = false)
    {
        if (_baking != null)
        {
            long due = now ? Zone.Tick : _bakeDue;
            if (Zone.Tick < due)
            {
                ReadAhead(_baking, AheadPerTick);
                return;
            }
            ReadAhead(_baking, int.MaxValue);
            foreach (Square s in _baking) s.Job?.Taken(_bakeDue);
            List<Square> layout = _baking;
            _baking = null;
            _clearOf.Clear();
            foreach (Keeping k in _points) _clearOf.Add(k.At);
            SwapIn(layout);
            return;
        }
        if (!Zone.HasGround || _planet == null || _patches.Count == 0) return;
        float h = PatchHalf;
        if (!Wanted(h)) return;
        List<(Vector3 Origin, float Half)> squares = Lay(h);
        var next = new List<Square>(squares.Count);
        bool changed = squares.Count != _patches.Count;
        foreach (var (origin, half) in squares)
        {
            LifePatch same = null;
            foreach (LifePatch p in _patches)
                if (p.MadeFor == h && (p.Wooded || NoWoods) && p.Half == half && Nearest(origin, p).DistanceTo(p.Origin) < 1f) same = p;
            if (same != null)
            {
                next.Add(new Square(same.Origin, half, h, same, null));
                continue;
            }
            changed = true;
            var woods = NoWoods ? null : Zone.Scatter.Later(origin.ToNumerics(), half);
            PlanetWorld planet = _planet;
            next.Add(new Square(origin, half, h, null, Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("wildlife bake", () => Bake(planet, origin, half, woods)), BakeLead, "a wildlife square's bake")));
        }
        if (!changed) return;
        _baking = next;
        _bakeDue = Zone.Tick + BakeLead;
    }

    /// <summary>The patches fit the points on foot and none is still baking: life put down by a point lands in a patch that holds it (tests).</summary>
    public bool Settled => _baking == null && (_patches.Count == 0 || !Wanted(PatchHalf));

    /// <summary>Whether the patches no longer fit the points (see <see cref="Plan"/>).</summary>
    bool Wanted(float h)
    {
        foreach (LifePatch p in _patches)
            if (p.MadeFor != h || !p.Wooded && !NoWoods) return true;
        foreach (Keeping k in _points)
        {
            if (!k.Walking) continue;
            if (k.Patch == null || !k.Patch.Holds(Nearest(k.At, k.Patch), h * 0.5f)) return true;
            foreach (LifePatch q in _patches)
                if (q != k.Patch && q.Outside(Nearest(k.At, q)) < AroundYou) return true;
        }
        return false;
    }

    /// <summary>
    /// The squares for the points on foot (or, with none, for the patches as they are): each point its one-point half round it; points
    /// whose squares would overlap share one, their box padded by it; snapped to the grid, and merged until no two overlap.
    /// </summary>
    List<(Vector3, float)> Lay(float h)
    {
        var boxes = new List<(Vector3 Lo, Vector3 Hi)>();
        foreach (Keeping k in _points)
            if (k.Walking) boxes.Add((k.At, k.At));
        if (boxes.Count == 0)
            foreach (LifePatch p in _patches) boxes.Add((p.Origin, p.Origin));
        (Vector3 Origin, float Half) SquareOf((Vector3 Lo, Vector3 Hi) b)
        {
            Vector3 size = b.Hi - b.Lo;
            return (Snapped((b.Lo + b.Hi) * 0.5f), h + MathF.Ceiling(MathF.Max(size.X, size.Z) * 0.5f / 50f) * 50f);
        }
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int i = 0; i < boxes.Count && !merged; i++)
            for (int j = i + 1; j < boxes.Count && !merged; j++)
            {
                var (a, ha) = SquareOf(boxes[i]);
                var (b, hb) = SquareOf(boxes[j]);
                Vector3 bj = Nearest(b, a), by = bj - b;
                if (MathF.Abs(bj.X - a.X) >= ha + hb || MathF.Abs(bj.Z - a.Z) >= ha + hb) continue;
                boxes[i] = (boxes[i].Lo.Min(boxes[j].Lo + by), boxes[i].Hi.Max(boxes[j].Hi + by));
                boxes.RemoveAt(j);
                merged = true;
            }
        }
        return boxes.ConvertAll(b => SquareOf(b));
    }

    /// <summary>Where nothing new is put down near as the patches are swapped in (zone frame): the points, or the landing.</summary>
    readonly List<Vector3> _clearOf = new();

    /// <summary>
    /// A layout takes over: kept patches as they are, new ones made from their baked ground, every creature of a patch let go standing
    /// inside a new one carried across (herds and packs as herds and packs), and the new ground no old patch held populated.
    /// </summary>
    void SwapIn(List<Square> layout)
    {
        var old = new List<LifePatch>(_patches);
        var dropped = old.FindAll(o => !layout.Exists(s => s.Keep == o));
        var across = new Dictionary<Creature, Creature>();
        var herds = new Dictionary<Herd, (Herd Herd, LifePatch In)>();
        float time = 0f;
        foreach (LifePatch o in old) time = MathF.Max(time, o.Sim.Time);
        var made = new List<LifePatch>();
        _patches.Clear();
        foreach (Square s in layout)
        {
            if (s.Keep != null)
            {
                _patches.Add(s.Keep);
                continue;
            }
            var (terrain, nav, origin, trunks) = s.Job.Task.Result;
            LifePatch p = Make(terrain, nav, origin, trunks, s.MadeFor);
            p.Sim.Time = time;
            // What measurements read goes on adding up across patches: the first let go that it overlaps carries its counts on.
            if ((dropped.Find(o => p.Outside(Nearest(o.Origin, p)) < o.Half) ?? (dropped.Count > 0 ? dropped[0] : null)) is { } from)
                (p.Sim.Profile, p.Sim.ThinkMs, p.Sim.MoveMs, p.Sim.RigMs, p.Sim.Paths) = (from.Sim.Profile, from.Sim.ThinkMs, from.Sim.MoveMs, from.Sim.RigMs, from.Sim.Paths);
            foreach (LifePatch o in dropped) Carry(o, p, across, herds);
            _patches.Add(p);
            made.Add(p);
        }
        // The bodies no new patch took lie on where they are; those a new patch now holds come back into it; those rotted away
        // meanwhile are gone (their container's leftovers in a bag where they lay, as a body that rots in a patch).
        var moved = new Dictionary<Creature, Creature>();
        foreach (var (was, now) in across) if (was.Dead) moved[was] = now;
        foreach (LifePatch o in dropped)
            foreach (Creature c in o.Sim.Creatures)
                if (c.Dead && Carried(c) && !across.ContainsKey(c))
                {
                    _lying.Add(new Lying(c, o.FromPatch(c.Position), time));
                    moved[c] = null;
                }
        for (int i = _lying.Count - 1; i >= 0; i--)
        {
            Lying l = _lying[i];
            float later = time - l.Since;
            if (l.Was.DeadTime + later > WildSim.CorpseLasts)
            {
                l.Was.Removed = true;
                _lying.RemoveAt(i);
                moved.Remove(l.Was);
                continue;
            }
            if (made.Find(p => p.Holds(Nearest(l.At, p))) is not LifePatch home) continue;
            Vector3 local = home.PatchLocal(Nearest(l.At, home));
            if (!home.Sim.Terrain.Inside(local, 12f)) continue;
            moved[l.Was] = LayDown(home.Sim, l.Was, local, later);
            _lying.RemoveAt(i);
        }
        _rigsAhead.Clear();
        if (moved.Count > 0) BodiesMoved?.Invoke(moved);
        RemapPatrols(herds);
        Assign();
        foreach (LifePatch p in made)
        {
            SyncBases(p);
            if (Zone.HasLife) Populate(p, old, clear: Zone.Data.Rules.Wildlife.SafeRadius);
            Baked++;
        }
        Swapped?.Invoke();
        if (_shown == null || !_patches.Contains(_shown)) Show(PatchAt(Zone.Focus()), across);
    }

    /// <summary>A new patch's sim on its baked ground, wired to the world.</summary>
    LifePatch Make(Terrain terrain, NavGrid nav, Vector3 origin, List<(long, Obstacle)> trunks, float madeFor)
    {
        // Day and night: creatures go to rest sites in their off hours (wildlife's activity cycles).
        var sim = new WildSim(Zone.Data.Wildlife, terrain, nav) { SpaceNav = Zone.Paths, Frozen = _frozen, ActivityCycles = true, Detail = View.Detail };
        var p = new LifePatch { Sim = sim, Origin = origin, MadeFor = madeFor };
        foreach (Species s in Fauna.Species) if (CrossReactions.Keepable(s)) sim.Beasts.Add(s); // (what its people may keep on their side)
        TakeWoods(p, trunks);
        sim.SightLine = (a, b) => SightClear(p.FromPatch(a), p.FromPatch(b));
        // A band out here is of whoever holds the ground (the nearest living place's people): your standing with them moves its stance.
        sim.StandingAt = q => StandingAt?.Invoke(p.FromPatch(q)) ?? 0f;
        sim.GreetStyle = Gestures.FriendlyStyle(Life?.World.Seed ?? 0);
        // Places standing on the surface are solid to everything walking out there.
        // And so are the houses and farmsteads along the roads: nothing walks through their walls.
        // So are the bases' blocks (the sleepers' bunker among them): their walls, floors and roofs are not the ground's.
        sim.SolidAt = q => SolidAt != null && SolidAt(p.FromPatch(q)) || InHome(p.FromPatch(q)) || InBase(p.FromPatch(q));
        // Creatures see by the same light the eye does; scent goes with the weather.
        sim.LightAt = q => Zone.Light?.LightAt(p.FromPatch(q)) ?? 1f;
        // Its sounds are heard from its own frame (only the drawn world's are heard at all).
        sim.Clicked += c => Sound(p.Origin, a => a.Click(c));
        sim.Blocks = new Vessels.HullBlocks(this, () => p.Origin);
        sim.BreakBases = Zone.Data.Rules.Wildlife.BreakBases;
        sim.Battering += (c, b) => Sound(p.Origin, a => a.Batter(c, b.Point));
        sim.Broke += (c, b) => Sound(p.Origin, a => a.Batter(c, b.Point, landed: true));
        sim.Spat += g => Sound(p.Origin, a => a.Play("retch", g.Position, Math.Clamp(0.9f / MathF.Cbrt(Heft.Mass(g.From.Species) / 70f), 0.55f, 1.3f), RetchDb));
        sim.Splashed += (g, hit) => Splashed?.Invoke(g, hit);
        sim.Telegraph += e =>
        {
            Sound(p.Origin, a => a.Telegraph(e.Creature));
            Slice.Game.SoundCues.Cue(WorldOf(e.Creature), 1f);
            if (IsSleeper(e.Target)) Telegraphed?.Invoke(e);
        };
        sim.Warned += c => { Sound(p.Origin, a => a.Telegraph(c)); Slice.Game.SoundCues.Cue(WorldOf(c), 0.8f); };
        sim.Attacked += e => { if (IsSleeper(e.Target)) Attacked?.Invoke(e); else Bitten?.Invoke(e); };
        sim.Committed += e => { if (e.Creature.Move == AttackMove.Swipe) Sound(p.Origin, a => a.Whoosh(e.Creature, e.Creature.Position + Vector3.Up * e.Creature.Species.Body.LegLength)); };
        sim.Quaked += e =>
        {
            Sound(p.Origin, a => a.Quake(e));
            Quaked?.Invoke(e with { Position = p.FromPatch(e.Position) });
        };
        sim.Died += (c, killer) => Died?.Invoke(c, killer);
        sim.Offered += (c, to, at, fear) => Offered?.Invoke(c, to, at, fear);
        sim.Turned += RaiseTurned;
        sim.Seized += e => { if (IsSleeper(e.Victim)) Seized?.Invoke(e, sim); };
        sim.LetGo += e => { if (IsSleeper(e.Victim)) LetGo?.Invoke(e); };
        sim.Murmured += c => Sound(p.Origin, a => a.Murmur(c));
        Rule(sim);
        sim.WaterAt = (x, z) => _planet.WaterSurfaceAt(new Vector3(origin.X + x, 0f, origin.Z + z));
        // (Baked from the planet as it was made: where it has been dug since, as read ahead.)
        var dug = new List<(int, int, float)>();
        EditedColumns();
        foreach (var (column, masks) in _editedColumns)
        {
            if (!Under(column, origin, terrain.HalfSize, out Vector3 corner)) continue;
            int cx = (int)MathF.Floor(corner.X), cz = (int)MathF.Floor(corner.Z);
            foreach (var (x, z, top) in DugIn(column, masks)) dug.Add((cx + x, cz + z, top));
        }
        if (dug.Count > 0) terrain.Dug(dug);
        return p;
    }

    // ---- The swap's work read ahead ---------------------------------------------------------------

    /// <summary>
    /// Ticks from a layout laid out to its swap: a merged square's bake (±800 m) took about 18 ticks on this machine, so a lead
    /// with room for the minimum spec's stand-in under load.
    /// </summary>
    const int BakeLead = 45;

    /// <summary>The tick the layout being baked swaps in on.</summary>
    long _bakeDue;

    /// <summary>Pieces of the swap's work read ahead a tick (a chunk column's dug ground, or a creature's body).</summary>
    const int AheadPerTick = 4;

    const int Chunk = TerrainDigging.Terrain.ChunkStore.Size;

    /// <summary>
    /// The planet's dug ground by edited chunk column, as read: the removed masks it was read from (handed out never to change, so
    /// the same masks are the same ground) and each dug metre column's top, from the chunk column's corner.
    /// </summary>
    readonly Dictionary<(int X, int Z), (ulong[][] Masks, List<(int X, int Z, float Top)> Tops)> _dugRead = new();

    /// <summary>The removed masks of each edited chunk column as they stand (<see cref="EditedColumns"/>, filled again each time).</summary>
    readonly Dictionary<(int X, int Z), List<ulong[]>> _editedColumns = new();

    /// <summary>Bodies made ahead for the creatures a layout being baked will carry across (<see cref="ReadAhead"/>).</summary>
    readonly Dictionary<Creature, Rig> _rigsAhead = new();

    void EditedColumns()
    {
        foreach (List<ulong[]> masks in _editedColumns.Values) masks.Clear();
        TerrainDigging.Terrain.ChunkStore store = _planet.Terrain.Store;
        foreach (TerrainDigging.Terrain.Int3 ch in store.EditedChunks)
        {
            if (!_editedColumns.TryGetValue((ch.X, ch.Z), out List<ulong[]> masks)) _editedColumns[(ch.X, ch.Z)] = masks = new List<ulong[]>();
            masks.Add(store.RemovedMask(ch)); // (in the store's order, which only ever grows: the same each time)
        }
    }

    /// <summary>Whether a chunk column lies under a square (its corner in the square's frame).</summary>
    bool Under((int X, int Z) column, Vector3 origin, float half, out Vector3 corner)
    {
        corner = _planet.NearestCopy(new Vector3(column.X, 0f, column.Z) * Chunk, origin) - origin;
        return MathF.Abs(corner.X) < half + Chunk && MathF.Abs(corner.Z) < half + Chunk;
    }

    bool Fresh((int X, int Z) column, List<ulong[]> masks)
    {
        if (!_dugRead.TryGetValue(column, out var read) || read.Masks.Length != masks.Count) return false;
        for (int i = 0; i < masks.Count; i++)
            if (read.Masks[i] != masks[i]) return false;
        return true;
    }

    /// <summary>
    /// A chunk column's dug metre columns, read again if it has been dug since: where the top as it stands is under the undug
    /// ground, that top, so a hole has its own floor and its rim its own edge.
    /// </summary>
    List<(int X, int Z, float Top)> DugIn((int X, int Z) column, List<ulong[]> masks)
    {
        if (Fresh(column, masks)) return _dugRead[column].Tops;
        var tops = new List<(int, int, float)>();
        for (int z = 0; z < Chunk; z++)
        for (int x = 0; x < Chunk; x++)
        {
            float wx = column.X * Chunk + x + 0.5f, wz = column.Z * Chunk + z + 0.5f;
            float ground = _planet.Terrain.Top(wx, wz);
            if (ground < _planet.Terrain.Natural(wx, wz) - 0.05f) tops.Add((x, z, ground));
        }
        _dugRead[column] = (masks.ToArray(), tops);
        return tops;
    }

    /// <summary>What a patch let go will carry into a new one (<see cref="Carry"/>): the living and the dead alike, a body lying on where it fell.</summary>
    static bool Carried(Creature c) => !c.Removed && c.Species.Domestic == DomesticKind.None; // (a town's own animals are its to bring across)

    /// <summary>
    /// A body let go with its patch where no new one holds it: kept where it lies (zone frame) until a patch holds that spot again,
    /// its rot going on meanwhile from the patches' time when it was let go (T4.1: a kill walked away from and come back to lies where it fell).
    /// </summary>
    sealed record Lying(Creature Was, Vector3 At, float Since);

    readonly List<Lying> _lying = new();

    /// <summary>Tests: the bodies no patch holds now, lying where they fell.</summary>
    public int BodiesLying => _lying.Count;

    /// <summary>
    /// Bodies moved at a relay: each carried or brought back into a patch, the one it was to the one it is now; each let go to lie
    /// where no patch holds it, to null. What follows a body (its container) follows it here.
    /// </summary>
    public event Action<IReadOnlyDictionary<Creature, Creature>> BodiesMoved;

    /// <summary>
    /// A layout's swap work done ahead, at most <paramref name="most"/> pieces a tick while it bakes, so the swap itself only puts
    /// things down: the dug ground under its new squares read, and a body made for each creature that will come across into them.
    /// What it reads is read again at the swap if it has changed since, so how much was read ahead never changes what swaps in.
    /// </summary>
    void ReadAhead(List<Square> layout, int most)
    {
        bool Spent() => most-- <= 0;
        EditedColumns();
        foreach (Square s in layout)
        {
            if (s.Keep != null) continue;
            foreach (var (column, masks) in _editedColumns)
                if (Under(column, s.Origin, s.Half, out _) && !Fresh(column, masks))
                {
                    if (Spent()) return;
                    DugIn(column, masks);
                }
            foreach (LifePatch o in _patches)
            {
                if (layout.Exists(k => k.Keep == o)) continue;
                Vector3 shift = Nearest(o.Origin, s.Origin) - s.Origin;
                foreach (Creature c in o.Sim.Creatures)
                {
                    Vector3 local = c.Position + shift;
                    if (!Carried(c) || _rigsAhead.ContainsKey(c) || MathF.Abs(local.X) > s.Half || MathF.Abs(local.Z) > s.Half) continue;
                    if (Spent()) return;
                    _rigsAhead[c] = Rig.Create(c.Species, c);
                }
            }
        }
    }

    /// <summary>The creatures of a patch let go that stand inside a new one come across where they stand: the same ones, not others of their kind.</summary>
    void Carry(LifePatch from, LifePatch to, Dictionary<Creature, Creature> across, Dictionary<Herd, (Herd, LifePatch)> allHerds)
    {
        WildSim sim = to.Sim;
        Vector3 shift = Nearest(from.Origin, to) - to.Origin;
        var herds = new Dictionary<Herd, Herd>();
        var packs = new Dictionary<Pack, Pack>();
        var carried = new List<Creature>();
        var mine = new List<(Creature, Creature)>();
        foreach (Creature c in from.Sim.Creatures)
        {
            if (!Carried(c) || across.ContainsKey(c)) continue;
            Vector3 local = c.Position + shift;
            if (!sim.Terrain.Inside(local, 12f)) continue;
            if (c.Dead)
            {
                across[c] = LayDown(sim, c, local, 0f);
                continue;
            }
            Herd herd = null;
            if (c.Herd != null && !herds.TryGetValue(c.Herd, out herd))
            {
                herd = new Herd { Home = c.Herd.Home + shift, Goal = c.Herd.Goal + shift, Center = c.Herd.Center + shift, Spread = c.Herd.Spread, GoalTimer = c.Herd.GoalTimer, Party = c.Herd.Party };
                herds[c.Herd] = herd;
                allHerds.TryAdd(c.Herd, (herd, to));
                sim.Herds.Add(herd);
            }
            Pack pack = null;
            if (c.Pack != null && !packs.TryGetValue(c.Pack, out pack))
            {
                pack = new Pack { Home = c.Pack.Home + shift, Center = c.Pack.Center + shift };
                packs[c.Pack] = pack;
                sim.Packs.Add(pack);
            }
            Creature next = sim.Spawn(c.Species, local, herd, pack, asIs: true, _rigsAhead.Remove(c, out Rig made) ? made : null, c.Born); // the same one, by its ID, not another of its kind
            next.Home = c.Home + shift;
            next.Health = c.Health;
            next.Yaw = c.Yaw;
            if (c.Species.Flies)
            {
                // On the wing it stays on the wing, at its height and its speed; what stood stays standing.
                next.Position = local;
                next.Velocity = c.Velocity;
                next.Altitude = c.Altitude;
                next.Landed = c.Landed;
            }
            carried.Add(next);
            mine.Add((c, next));
            across[c] = next;
        }
        foreach (Creature c in carried) sim.AssignRest(new List<Creature> { c });
        // A kept beast comes across with its band (or stays its place's people's).
        foreach (var (was, now) in mine) now.Keeper = was.Keeper is Herd band ? herds.GetValueOrDefault(band) : was.Keeper;
    }

    /// <summary>
    /// A body put down in a patch's sim as the one it was (by its ID): dead where it lay (<paramref name="local"/>, the patch's frame),
    /// facing as it lay, its rot <paramref name="later"/> seconds on, what was eaten or taken from it gone still, posed lying at once.
    /// </summary>
    Creature LayDown(WildSim sim, Creature c, Vector3 local, float later)
    {
        Creature next = sim.Spawn(c.Species, local, null, null, asIs: true, _rigsAhead.Remove(c, out Rig made) ? made : null, c.Born);
        next.Position = local;
        next.Yaw = c.Yaw;
        next.Dead = true;
        next.Health = 0f;
        next.DeadTime = c.DeadTime + later;
        next.MeatLeft = c.MeatLeft;
        next.Harvested = c.Harvested;
        next.Home = local;
        next.Rig.Lie(sim, next);
        return next;
    }

    /// <summary>
    /// The new ground of a patch populated, cell by 100 m cell (each one no patch before it held): each cell's herds, packs, loners and
    /// giants rolled from the world's seed and the cell, so what lives on a stretch of ground never depends on the way walked to it.
    /// None close to a point; where patches stood before, only out of anyone's sight.
    /// </summary>
    void Populate(LifePatch p, List<LifePatch> before, float clear)
    {
        float edge = p.Half - 30f;
        bool carriedOver = before.Count > 0;
        // What each species could hold on a cell, less on a harsher world: the data's groups are for a patch of its own half.
        float dataSide = 2f * Zone.Data.Rules.Wildlife.PatchHalfSize;
        float density = Zone.Data.Rules.Wildlife.Density * Livable * Snap * Snap / (dataSide * dataSide);
        int most = MostOf(p);
        int cells = (int)MathF.Floor(edge / Snap);
        for (int cz = -cells; cz < cells; cz++)
        for (int cx = -cells; cx < cells; cx++)
        {
            Vector3 corner = new(cx * Snap, 0f, cz * Snap), middle = p.FromPatch(corner + new Vector3(Snap, 0f, Snap) * 0.5f);
            bool held = false;
            foreach (LifePatch o in before) held |= o.Holds(Nearest(middle, o));
            if (held) continue;
            Vector3 canon = _planet.Canonical(middle);
            long cell = CellKey(canon);
            var rng = Rng.For(Fauna.Seed, "population", cell);
            Slice.Game.WorldKey world = Zone.Game.Worlds.WorldKeyOf(Zone);
            foreach (Species s in Fauna.Species)
            {
                int groups = SpawnRules.Groups((s.Plan == BodyPlan.Giant ? 1 : 2) * density * s.Scarcity, rng);
                for (int g = 0; g < groups && p.Sim.Creatures.Count < most; g++)
                {
                    int count = GroupSize(s, rng);
                    float spread = p.Sim.GroupRadius(s, count);
                    float min = (s.Behaviour is Behaviour.Predator or Behaviour.PackHunter || s.Plan == BodyPlan.Giant ? clear * 2.5f : clear) + spread;
                    Vector3 at = default;
                    bool found = false;
                    for (int attempt = 0; attempt < 6 && !found; attempt++)
                    {
                        at = corner + new Vector3(rng.Range(0f, Snap), 0f, rng.Range(0f, Snap));
                        // Ground taken over from patches before is seen arriving: only where nobody is near or looking. And on ground that holds it.
                        found = FarFrom(p.FromPatch(at), min) && Open(p, s, at, spread) && (!carriedOver || Clear(p, at, spread)) && (attempt == 5 || Keep(s, p.FromPatch(at), rng));
                    }
                    if (!found) continue;
                    // Each one's ID from its spawn key: the cell, its kind, its group and its place in it.
                    int group = g;
                    p.Sim.Generate(n => Slice.Game.Seeds.Seed(world, 0, Slice.Game.Roll.Creature, cell, (long)s.Seed, group * 1024L + n),
                        () => p.Sim.SpawnGroup(s, p.Sim.FreeSpot(at, rng), count, carriedOver ? q => Clear(p, q, 0f) : null));
                }
            }
        }
    }

    /// <summary>A ground cell's key (canonical zone point): the same cell the same number, wherever it was reached from.</summary>
    static long CellKey(Vector3 canonical) => (long)MathF.Floor(canonical.X / Snap) * 1_000_003L + (long)MathF.Floor(canonical.Z / Snap);

    /// <summary>Whether a zone point is at least <paramref name="min"/> from every point kept clear of.</summary>
    bool FarFrom(Vector3 zone, float min)
    {
        foreach (Vector3 q in _clearOf)
            if (WildSim.Flat(Nearest(q, zone) - zone).Length() < min) return false;
        return true;
    }

    /// <summary>The most wild creatures one point's patch holds: the data's most, by how livable the world is, as its ground grows (the drawn patch's: tests).</summary>
    public int Most => MostOf(Near);

    /// <summary>The most a patch holds, by its ground.</summary>
    int MostOf(LifePatch p) => (int)MathF.Ceiling(Zone.Data.Rules.Wildlife.MostPerPatch * Livable * HoldScale(p.Half, Zone.Data.Rules.Wildlife.PatchHalfSize));

    /// <summary>The most one point's own patch holds: what each point's refills keep round it, whatever square it shares.</summary>
    int MostRound => (int)MathF.Ceiling(Zone.Data.Rules.Wildlife.MostPerPatch * Livable * HoldScale(PatchHalf, Zone.Data.Rules.Wildlife.PatchHalfSize));

    /// <summary>How many go about together: the species' own group, smaller on a harsher world.</summary>
    int GroupSize(Species s, Rng rng) => Math.Max(1, (int)MathF.Round(rng.Between(s.GroupMin, s.GroupMax) * Mathf.Lerp(0.5f, 1f, Math.Min(1f, Livable))));

    /// <summary>A spot a group may start at (patch frame): out of a base's zone, and for anything that walks, on dry land and off any place's ground (never inside its walls).</summary>
    bool Open(LifePatch p, Species s, Vector3 at, float spread) => !p.Sim.InBaseZone(at, spread) && (s.Flies || !p.Sim.Nav.Blocked(at) && !OnPlace(p.FromPatch(at), 3f) && !InHome(p.FromPatch(at) with { Y = float.MinValue }, 1.5f));

    /// <summary>Wild creatures alive in the drawn patch (not a town's own animals), and those within <paramref name="reach"/> of a point (its frame; tests).</summary>
    public int WildAlive(Vector3? near = null, float reach = float.MaxValue) => WildAlive(Near, near, reach);

    /// <summary>Wild creatures alive in a patch, and those within <paramref name="reach"/> of a point (patch frame).</summary>
    public int WildAlive(LifePatch p, Vector3? near = null, float reach = float.MaxValue)
    {
        int n = 0;
        foreach (Creature c in p.Sim.Creatures)
            if (Wild(c) && (near is not Vector3 q || WildSim.Flat(c.Position - q).Length() <= reach)) n++;
        return n;
    }

    /// <summary>One of the wild's own numbers: alive, not a town's, not one the world's haunts and homes keep.</summary>
    bool Wild(Creature c) => !c.Removed && !c.Dead && c.Species.Domestic == DomesticKind.None && c.Keeper == null && !Kept(c);

    /// <summary>How far round each point the land is kept lively, m (flat): the host's spawn distance.</summary>
    public float AroundYou => Zone.Settings.SpawnDistance;

    /// <summary>How far off a town's people count as near a sleeper, m: the spawn distance, never under 340 m (their bodies are drawn as far: <see cref="WildlifeView.PeopleFar"/>).</summary>
    public float PeopleFar => MathF.Max(340f, AroundYou);

    /// <summary>One point's patch half, m: the lively ring and its drop margin, so nothing in it is dropped when the patch moves on (never less than the data's).</summary>
    public float PatchHalf => MathF.Max(Zone.Data.Rules.Wildlife.PatchHalfSize, AroundYou + DropMargin);

    /// <summary>How far past the spawn distance what was made round a point is kept before it is let go, m.</summary>
    public const float DropMargin = 50f;

    /// <summary>How many more a patch holds than the data's: as its ground grows, at most six times (far life thins, it doesn't cost what near life does).</summary>
    static float HoldScale(float half, float data) => MathF.Min(half * half / (data * data), 6f);

    /// <summary>Groups brought back by <see cref="Refill"/>, and creatures let go far behind to make room (tests).</summary>
    public int Refilled { get; private set; }
    public int Retired { get; private set; }

    /// <summary>
    /// Keeps the land lively round a point as it goes, by the bestiary's spawner's rules: every few seconds, once it has moved on
    /// since the last time, if fewer wild creatures than the data's share of one point's most live within <see cref="AroundYou"/>
    /// of it, groups of the world's kinds (by how common each is) come back away from it and out of sight, never in a base's zone
    /// or, for a walker, in the water. To make room, what is far from every point of its patch and out of sight is let go, so one
    /// point's refills never thin another's. Someone standing still sees nothing appear round them. Each roll is the point's
    /// ground cell's and the clock's (never a running count): the same walk brings back the same.
    /// </summary>
    void Refill(Keeping k, float dt)
    {
        LifePatch p = k.Patch;
        if (_frozen || p == null || Fauna == null || Fauna.Species.Count == 0) return;
        SpawnRules spawning = p.Sim.Data.Spawning;
        if ((k.RefillClock += dt) < spawning.CheckSeconds) return;
        k.RefillClock = 0f;
        Vector3 here = Nearest(k.At, p), you = p.PatchLocal(here);
        if (k.Refilled && WildSim.Flat(Nearest(k.RefilledFrom, here) - here).Length() < spawning.StayPutRadius) return;
        // As many as the land round you holds: more in its rich country, fewer on bare rock and high ground.
        int want = (int)MathF.Ceiling(MostRound * Zone.Data.Rules.Wildlife.NearShare * Math.Clamp(Richness(here), 0.55f, 1.4f));
        float total = 0f;
        foreach (Species s in Fauna.Species) total += Weight(s);
        if (total <= 0f) return;
        long slot = (long)((Zone.Game?.Clock ?? 0.0) / spawning.CheckSeconds);
        ulong roll = Hash.Of((ulong)CellKey(_planet.Canonical(here)), (ulong)slot);
        // A few groups a check at most: the land fills in over the next stretch, not all at once.
        for (int g = 0; g < 3 && WildAlive(p, you, AroundYou) < want; g++)
        {
            if (WildAlive(p) >= MostOf(p) && !RetireFarthest(p)) return;
            var rng = Rng.For(Fauna.Seed, "refill", (long)Hash.Of(roll, (ulong)g));
            float pick = rng.Range(0f, total);
            Species s = Fauna.Species[^1];
            foreach (Species kind in Fauna.Species)
                if ((pick -= Weight(kind)) <= 0f) { s = kind; break; }
            if (!BringBack(p, s, GroupSize(s, rng), you, rng)) return;
            Refilled++;
            (k.RefilledFrom, k.Refilled) = (here, true);
        }
    }

    /// <summary>A group of a kind put down round you (patch frame): out of your way and sight, inside the patch, on open ground.</summary>
    bool BringBack(LifePatch p, Species s, int count, Vector3 you, Rng rng)
    {
        SpawnRules spawning = p.Sim.Data.Spawning;
        float spread = p.Sim.GroupRadius(s, count), edge = p.Half - 30f;
        for (int attempt = 0; attempt < 16; attempt++)
        {
            float a = rng.Range(0f, MathF.Tau), r = rng.Range(spawning.MinPlayerDistance + spread, MathF.Max(spawning.MinPlayerDistance + spread + 20f, AroundYou - spread));
            var at = new Vector3(you.X + MathF.Cos(a) * r, 0f, you.Z + MathF.Sin(a) * r);
            if (MathF.Abs(at.X) > edge || MathF.Abs(at.Z) > edge || !Open(p, s, at, spread) || !Clear(p, at, spread)) continue;
            // Each to its own ground: herds on the open, small things in scrub, hunters in the woods and hills.
            if (attempt < 15 && !Keep(s, p.FromPatch(at), rng)) continue;
            Vector3 spot = p.Sim.FreeSpot(at, rng);
            if (!s.Flies && (p.Sim.Nav.Blocked(spot) || OnPlace(p.FromPatch(spot), 3f))) continue;
            List<Creature> group = p.Sim.SpawnGroup(s, spot, count, q => Clear(p, q, 0f) && (s.Flies || !OnPlace(p.FromPatch(q), 1f)));
            if (group.Count == 0) continue;
            p.Sim.AssignRest(group);
            return true;
        }
        return false;
    }

    /// <summary>Lets go the wild creature farthest from every point of its patch, if it is well away from all of them and out of sight. False if none is.</summary>
    bool RetireFarthest(LifePatch p)
    {
        Creature far = null;
        float best = AroundYou + 20f;
        foreach (Creature c in p.Sim.Creatures)
        {
            if (!Wild(c) || c.Species.Plan == BodyPlan.Giant) continue;
            float d = float.MaxValue;
            foreach (Keeping k in p.Round) d = MathF.Min(d, WildSim.Flat(c.Position - p.PatchLocal(Nearest(k.At, p))).Length());
            if (d > best) { best = d; far = c; }
        }
        if (far == null) return false;
        p.Sim.Remove(far);
        Retired++;
        return true;
    }

    /// <summary>How likely a kind is to be the one that comes back: how common it is, giants half as often.</summary>
    static float Weight(Species s) => s.Domestic != DomesticKind.None ? 0f : s.Scarcity * (s.Plan == BodyPlan.Giant ? 0.5f : 1f);

    /// <summary>
    /// The bases where they stand (a structure counts while its core is in base mode; a capital vessel blocks nothing), each with its
    /// blocks' bounds in its own frame, m, as <see cref="Bases"/> last read them.
    /// </summary>
    readonly List<(Vessels.Vessel Base, System.Numerics.Vector3 Lo, System.Numerics.Vector3 Hi)> _bases = new();

    void ReadBases()
    {
        _bases.Clear();
        foreach (Vessels.Vessel v in Zone.Vessels)
        {
            GalHack.Structures.Structure s = v.Structure;
            if (!v.IsBase || s.Core == null || s.Count == 0) continue;
            var (min, max) = s.Bounds();
            var half = new System.Numerics.Vector3(s.Grid.CellSize * 0.5f);
            _bases.Add((v, PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, min) - half, PhysicsSandbox.Bridges.StructureBridge.CellCenter(s, max) + half));
        }
    }

    /// <summary>Whether a world point is within <paramref name="margin"/> of a base's footprint, up to its top: solid to anything walking, as a home is (<see cref="InHome"/>).</summary>
    bool InBase(Vector3 at, float margin = 0.3f)
    {
        foreach (var (v, lo, hi) in _bases)
        {
            System.Numerics.Vector3 l = v.Body.InParentToLocal(Zone.NearestCopy(at, v.Body.InParentPosition.ToGodot()).ToNumerics());
            if (l.X >= lo.X - margin && l.X <= hi.X + margin && l.Z >= lo.Z - margin && l.Z <= hi.Z + margin && l.Y < hi.Y) return true;
        }
        return false;
    }

    /// <summary>
    /// Tells a patch's sim where the bases stand, so nothing spawns within the data's clearance of one, measured from each footprint's
    /// edge (design 310). Run on every new patch and once a second.
    /// </summary>
    void SyncBases(LifePatch p)
    {
        p.Sim.Structures.Clear();
        p.Sim.Structures.AddRange(Bases(c => p.PatchLocal(Zone.NearestCopy(c, p.Origin))));
    }

    /// <summary>The bases' footprints, read again, each one's middle put in a sim's frame by <paramref name="local"/> (from the world's).</summary>
    public List<Wildlife.Structure> Bases(Func<Vector3, Vector3> local)
    {
        ReadBases();
        var bases = new List<Wildlife.Structure>();
        foreach (var (v, lo, hi) in _bases)
        {
            System.Numerics.Vector3 middle = (lo + hi) * 0.5f;
            Vector3 centre = v.ToWorld(middle), along = v.ToWorld(middle + System.Numerics.Vector3.UnitX) - centre;
            bases.Add(new Wildlife.Structure
            {
                Name = v.Name,
                Mode = CoreMode.Base,
                Center = local(centre),
                HalfExtents = new Vector2(MathF.Abs(hi.X - lo.X) * 0.5f, MathF.Abs(hi.Z - lo.Z) * 0.5f),
                Yaw = MathF.Atan2(-along.Z, along.X),
            });
        }
        return bases;
    }

    /// <summary>Every patch's bases read again (a base set down or taken up).</summary>
    public void SyncBases()
    {
        foreach (LifePatch p in _patches) SyncBases(p);
    }

    /// <summary>Waits for a layout being baked and swaps it in now (tests).</summary>
    public void FinishFollowing()
    {
        if (_baking == null) return;
        Plan(now: true);
    }

    /// <summary>Lines of sight cast through the world's collision so far, by every sim (measurements).</summary>
    public int SightRays { get; private set; }

    /// <summary>A line through what stands in the world, as everyone's eyes see it (<see cref="Mask.Sight"/>). For creatures' eyes; only from a physics step.</summary>
    public bool SightClear(Vector3 from, Vector3 to)
    {
        SightRays++;
        return Zone.Query.Clear(from, to, Mask.Sight);
    }

    /// <summary>
    /// A loud sound (zone frame), a shot, a blow, a blast or where one landed, heard as far as it is loud: whatever is in earshot,
    /// in any sim and any town standing (<see cref="Loud"/>), turns to it. Who made it (its source: a sleeper, by hand or by a
    /// structure's guns; a creature; a town's person; null the world) and which way it went: those it passes or lands by read it
    /// as being shot at.
    /// </summary>
    public void Noise(Vector3 at, float radius, Vector3 shotDir = default, object by = null)
    {
        foreach (LifePatch p in _patches)
            if (p.Outside(Nearest(at, p)) < radius) p.Sim.Noise(p.PatchLocal(Nearest(at, p)), radius, shotDir, TargetIn(p.Sim, by));
        foreach (DeepSite s in Sites) s.Sim.Noise(s.Local(at), radius, shotDir, s.Frame(by));
        Loud?.Invoke(at, radius, shotDir, by);
    }

    /// <summary>A loud sound made (zone frame, how far it carries, which way, who made it): the towns standing hear it (the game passes it on).</summary>
    public event Action<Vector3, float, Vector3, object> Loud;

    /// <summary>A gesture (zone frame), read by every band of people out here near enough to see it.</summary>
    public void Heard(PlayerGesture g, Vector3 eye, Vector3 look)
    {
        if (PatchAt(eye) is { } p) Brain.Gestured(p.Sim, g, p.PatchLocal(Nearest(eye, p)), look);
    }

    /// <summary>A sim of this world's (a patch's, a cave's, a place's): what falls in it comes down under the world's pull and lands by the sleeper's rule.</summary>
    public void Rule(WildSim sim)
    {
        sim.Arms = Zone.Arms.People.Arming; // its armed bodies fight with this world's weapons, into this world
        sim.Made = Zone.Game.Worlds.MadeIn(Zone); // a creature born in it takes this world's next made ID
        sim.Gravity = Zone.Physics.Zone.Strength;
        GalHack.Physics.PhysicsRules rules = Zone.Physics.Rules;
        sim.FallHurt = speed => Slice.Player.Survivor.FallShare(rules, speed);
        (sim.SwimShare, sim.WadeShare) = (rules.Water.SwimDepth, rules.Water.WadeDepth); // (as the sleeper swims and wades)
        // Its searches through a cave or a place on a worker, each way taken on its tick (T4.10: a path search never holds the tick;
        // one through a furnished tower first was 800 ms on the tick).
        SurfaceZone zone = Zone;
        sim.SearchLater = search => new SearchJob(zone.Later(_ => GalHack.Testing.AllocMeter.Measure("creature ways", search), SearchLead, "a creature's way through a cave or a place"), zone);
    }

    /// <summary>Ticks from a creature's search through a cave or a place asked for on a worker to the tick its way is taken.</summary>
    const int SearchLead = 12;

    /// <summary>A creature's search on a worker (<see cref="WildSim.SearchLater"/>), its answer taken on its tick.</summary>
    sealed class SearchJob : IPathJob
    {
        readonly TickJob<PathAnswer> _job;
        readonly SurfaceZone _zone;

        public SearchJob(TickJob<PathAnswer> job, SurfaceZone zone) => (_job, _zone) = (job, zone);

        public bool Taken(out PathAnswer answer)
        {
            answer = default;
            if (!_job.Taken(_zone.Tick)) return false;
            // (One that threw is reported, as every fault in the game's own work is, and found nothing, as a search cut short does.)
            if (_job.Task.IsFaulted) _zone.Fault("a creature's way through a cave or a place", _job.Task.Exception);
            answer = _job.Task.IsCompletedSuccessfully ? _job.Task.Result : new PathAnswer(System.Array.Empty<Vector3>(), false);
            return true;
        }
    }

    /// <summary>The ground dug or blasted away: the creatures' ground over it read again, so whatever stood there falls into the hole.</summary>
    public void Dug(IReadOnlyList<TerrainDigging.Terrain.RemovedCell> cells)
    {
        if (cells.Count == 0) return;
        foreach (LifePatch p in _patches)
        {
            Vector3 lo = new(float.MaxValue, 0f, float.MaxValue), hi = -lo;
            foreach (var c in cells)
            {
                Vector3 at = p.PatchLocal(_planet.NearestCopy(new Vector3(c.Cell.X, 0f, c.Cell.Z), p.Origin));
                (lo, hi) = (lo.Min(at), hi.Max(at + new Vector3(1f, 0f, 1f)));
            }
            if (lo.X > p.Half || lo.Z > p.Half || hi.X < -p.Half || hi.Z < -p.Half) continue;
            Reground(p, lo, hi);
            foreach (Creature c in p.Sim.Creatures)
                if (c.Position.X > lo.X - 3f && c.Position.X < hi.X + 3f && c.Position.Z > lo.Z - 3f && c.Position.Z < hi.Z + 3f) Locomotion.LookUnder(p.Sim, c);
        }
    }

    /// <summary>
    /// A patch's creatures' ground over a stretch (its frame) read again, a metre column at a time: where it has been dug, the column's
    /// top as it stands, so a hole has its own floor and its rim its own edge.
    /// </summary>
    void Reground(LifePatch p, Vector3 lo, Vector3 hi)
    {
        float ox = p.Origin.X, oz = p.Origin.Z;
        var dug = new List<(int, int, float)>();
        for (int z = (int)MathF.Floor(lo.Z); z < (int)MathF.Ceiling(hi.Z); z++)
            for (int x = (int)MathF.Floor(lo.X); x < (int)MathF.Ceiling(hi.X); x++)
            {
                float wx = ox + x + 0.5f, wz = oz + z + 0.5f;
                float ground = _planet.Terrain.Top(wx, wz);
                if (ground >= _planet.Terrain.Natural(wx, wz) - 0.05f) continue;
                dug.Add((x, z, ground));
            }
        if (dug.Count > 0) p.Sim.Terrain.Dug(dug);
    }

    /// <summary>
    /// Clear for something new to be put down (a patch's frame): of every sleeper (<see cref="WildSim.ClearOfPlayers"/>: no nearer
    /// than the least spawn distance, nowhere in front of them within the view distance), and further out the faster each point on
    /// the patch goes (<see cref="Lead"/>). From the sleepers on the tick, never the drawn view's camera (T2.4).
    /// </summary>
    bool Clear(LifePatch p, Vector3 at, float margin)
    {
        if (!p.Sim.ClearOfPlayers(at, margin)) return false;
        float least = p.Sim.Data.Spawning.MinPlayerDistance + margin;
        foreach (Keeping k in p.Round)
        {
            Vector3 to = WildSim.Flat(at - p.PatchLocal(Nearest(k.At, p)));
            float d = to.Length();
            if (d > 1e-3f && d < least + Lead(k, to / d)) return false;
        }
        return true;
    }

    /// <summary>
    /// The map wraps per thing (<see cref="SurfaceZone.Wrap"/>): a patch goes round with the first point it keeps, by whole maps,
    /// nothing rebuilt; what is being baked for the old copy is dropped and laid out again.
    /// </summary>
    public void Wrapped()
    {
        foreach (LifePatch p in _patches)
        {
            if (p.Round.Count == 0) continue;
            Keeping lead = p.Round[0];
            Vector3 now = Slice.Worlds.WorldManager.PointAt(lead.Sleeper.Body), went = now - lead.At;
            float w = (float)_planet.Width, h = (float)_planet.Height;
            if (MathF.Abs(went.X) < w * 0.5f && MathF.Abs(went.Z) < h * 0.5f) continue;
            p.Origin += new Vector3(Mathf.RoundToInt(went.X / w) * w, 0f, Mathf.RoundToInt(went.Z / h) * h);
            _baking = null; // baked for the old copy: the next tick lays them out again
        }
        if (_shown != null) Show(_shown, null);
    }

    public override void _EnterTree() => WorldQuery.Of(this).Add(this);
    public override void _ExitTree() => WorldQuery.Of(this).Remove(this);

    /// <summary>The first creature a look meets (zone frame), within reach, by its hit spheres: a patch's, or one living in a place or a cave.</summary>
    bool ILookTargets.Along(uint layers, Vector3 from, Vector3 dir, float reach, out LookTarget hit)
    {
        hit = default;
        bool living = (layers & GalHack.Physics.Layers.Creatures) != 0, dead = (layers & GalHack.Physics.Layers.Dead) != 0;
        if (!living && !dead || _patches.Count == 0) return false;
        Creature c = null;
        float distance = reach;
        foreach (LifePatch p in _patches)
        {
            if (p.Outside(Nearest(from, p)) > reach) continue;
            Creature d = p.Sim.Raycast(p.PatchLocal(Nearest(from, p)), dir, reach, out float dd, out _, living, dead);
            if (d == null) continue;
            c = d;
            reach = distance = dd;
        }
        foreach (DeepSite s in Sites)
        {
            Creature d = s.Sim.Raycast(s.Local(from), dir, reach, out float dd, out _, living, dead);
            if (d == null) continue;
            c = d;
            reach = distance = dd;
        }
        if (c == null) return false;
        hit = new LookTarget(distance, -dir, c);
        return true;
    }

    /// <summary>Every sim of the world, the patches' then the places' and caves': how many, and one by its index with its frame's origin.</summary>
    public int SimCount => _patches.Count + Sites.Count;
    public WildSim SimAt(int i, out Vector3 origin)
    {
        if (i < _patches.Count)
        {
            origin = _patches[i].Origin;
            return _patches[i].Sim;
        }
        DeepSite s = Sites[i - _patches.Count];
        origin = s.GlobalPosition;
        return s.Sim;
    }

    /// <summary>The sim a creature lives in (a patch's or a place's or cave's), and its frame's origin.</summary>
    public WildSim SimOf(Creature c, out Vector3 origin)
    {
        foreach (DeepSite s in Sites)
            if (s.Sim.Creatures.Contains(c)) { origin = s.GlobalPosition; return s.Sim; }
        // (One no longer in any, taken away: the first patch's, as it was the one patch's.)
        LifePatch home = PatchOf(c) ?? (_patches.Count > 0 ? _patches[0] : null);
        origin = home?.Origin ?? Vector3.Zero;
        return home?.Sim;
    }

    /// <summary>The patch a creature lives in, or null (one of a place's or a cave's, or one taken away).</summary>
    public LifePatch PatchOf(Creature c)
    {
        foreach (LifePatch p in _patches)
            if (p.Sim.Creatures.Contains(c)) return p;
        return null;
    }

    /// <summary>Where a creature is in the zone, whichever sim it lives in.</summary>
    public Vector3 WorldOf(Creature c)
    {
        SimOf(c, out Vector3 origin);
        return c.Position + origin;
    }

    /// <summary>What a hit is worth by where it landed (zone frame): on a head half as much again, on the body as it is.</summary>
    public float HitScale(Creature c, Vector3 point)
    {
        if (c.Rig == null) return 1f;
        SimOf(c, out Vector3 origin);
        Vector3 p = point - origin;
        float head = c.Species.Body.HeadSize * 0.6f;
        for (int i = 0; i < c.Rig.HitCount; i++)
        {
            Vector4 s = c.Rig.Hits[i];
            if (MathF.Abs(s.W - head) < 1e-3f && new Vector3(s.X, s.Y, s.Z).DistanceTo(p) < s.W * 1.1f) return 1.5f;
        }
        return 1f;
    }

    /// <summary>How loud something vomiting is (a Husk's maggots, a spitter's bile), dB: somewhat loud, heard across a yard.</summary>
    public const float RetchDb = 4f;

    /// <summary>Harm to a creature from a source (a sleeper, a creature, a town's person; null the world), in whichever sim it lives: it turns on them, and its death is theirs.</summary>
    public void Damage(Creature c, float amount, object source)
    {
        WildSim sim = SimOf(c, out _);
        sim?.Damage(c, amount, TargetIn(sim, source));
    }

    /// <summary>Whether a sim is one of the world's patches'.</summary>
    public bool IsPatch(WildSim sim)
    {
        foreach (LifePatch p in _patches)
            if (p.Sim == sim) return true;
        return false;
    }

    /// <summary>Who did something (a sleeper, a creature, a town's person), as the given sim sees them (a place's: <see cref="DeepSite.Frame"/>): null if they aren't in it.</summary>
    public ITarget TargetIn(WildSim sim, object by) => by switch
    {
        null => null,
        Slice.Player.Sleeper s => IsPatch(sim) ? (sim.Targets.Contains(s.Target) ? s.Target : null) : SiteOf(sim)?.FrameOf(s.Target),
        Creature o when sim.Creatures.Contains(o) => o.AsTarget,
        ITarget t when IsPatch(sim) => t,
        _ => IsPatch(sim) ? null : SiteOf(sim)?.Frame(by),
    };

    /// <summary>The place or cave a sim is, if it is one of theirs.</summary>
    public DeepSite SiteOf(WildSim sim)
    {
        foreach (DeepSite s in Sites) if (s.Sim == sim) return s;
        return null;
    }

    /// <summary>Plays one of wildlife's sounds for a sim whose frame starts at another origin.</summary>
    public void Sound(Vector3 origin, Action<ProceduralAudio> play)
    {
        if (Audio == null) return; // (an airless world has none)
        Vector3 own = Audio.Origin;
        Audio.Origin = origin;
        play(Audio);
        Audio.Origin = own;
    }

    /// <summary>A Husk has a sleeper by the head (in whichever sim), and let them go.</summary>
    public event Action<SeizeEvent, WildSim> Seized;
    public event Action<SeizeEvent> LetGo;
    internal void RaiseSeized(SeizeEvent e, WildSim sim) => Seized?.Invoke(e, sim);
    internal void RaiseLetGo(SeizeEvent e) => LetGo?.Invoke(e);

    /// <summary>A hold on a sleeper ended: no Husk in any sim (a patch's, a place's, a cave's) may seize them for a while.</summary>
    public void Spare(ITarget sleeper, float seconds)
    {
        foreach (LifePatch p in _patches) Seizing.Spare(p.Sim, sleeper, seconds);
        foreach (DeepSite s in Sites) Seizing.Spare(s.Sim, s.FrameOf(sleeper), seconds);
    }

    /// <summary>The first living worm mass along a ray (zone frame), within reach, in any place's sim.</summary>
    public WormMass RaycastMass(Vector3 from, Vector3 dir, float reach, out float distance, out WildSim sim)
    {
        WormMass best = null;
        distance = reach;
        sim = null;
        foreach (DeepSite s in Sites)
        {
            if (s.Sim.Masses.Count == 0) continue;
            WormMass m = WormMasses.Raycast(s.Sim, s.Local(from), dir, distance, out float d);
            if (m == null) continue;
            best = m;
            distance = d;
            sim = s.Sim;
        }
        return best;
    }

    internal void RaiseTelegraphed(AttackEvent e) => Telegraphed?.Invoke(e);
    internal void RaiseAttacked(AttackEvent e) => Attacked?.Invoke(e);
    internal void RaiseBitten(AttackEvent e) => Bitten?.Invoke(e);
    internal void RaiseDied(Creature c, ITarget killer) => Died?.Invoke(c, killer);

    float _baseSync;

    /// <summary>
    /// The world's tick, drawn or not (ARCHITECTURE.md rule 12): its sleepers found, the patches laid out round its points, life kept
    /// round each point, every patch stepped, and the creatures' contact shapes fitted round every sleeper.
    /// </summary>
    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.Arrived || _patches.Count == 0) return; // its world not yet arrived (its one readiness signal)
        float dt = (float)delta;
        Gather();
        Plan();
        if (_laidOutFor != AroundYou)
        {
            // How far creatures are about and drawn (people's bodies too): the spawn distance's, on the tick (Detail).
            _laidOutFor = AroundYou;
            View.FarDistance = AroundYou;
            View.MidDistance = View.AmbientDistance = MathF.Max(120f, AroundYou * 0.45f);
            View.PeopleFar = PeopleFar;
        }
        Vector2 wind = Zone.Weather.Wind2D;
        foreach (LifePatch p in _patches)
        {
            // Who is about, and how much each gets, from every sleeper on the world (Detail): never from the drawn view.
            p.Sim.Eyes.Clear();
            foreach (Keeping k in _points) p.Sim.Eyes.Add((p.PatchLocal(Nearest(k.At, p)), k.Sleeper.Target.Forward));
            p.Sim.Clock.Time01 = (float)Zone.TimeOfDay;
            p.Sim.Wind = new Vector3(wind.X, 0f, wind.Y);
            // Nothing new is put in anyone's sight nearer than just short of the spawn distance: on the tick, drawn or not (T2.4).
            p.Sim.Data.Spawning.ViewDistance = AroundYou - 30f;
        }
        if ((_baseSync += dt) >= 1f)
        {
            _baseSync = 0f;
            SyncBases();
        }
        TrackTravel(dt);
        if (Zone.HasLife)
            foreach (Keeping k in _points)
            {
                Refill(k, dt);
                Haunting(k, dt);
                Own(k, dt);
            }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (LifePatch p in _patches) p.Sim.Step(dt);
        StepMs += System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Bodies.KeepOff();
    }

    /// <summary>Main-thread time the patches' sims have taken so far, ms (measurements).</summary>
    public double StepMs { get; private set; }

    /// <summary>The spawn distance the view and the spawning were last laid out for, m.</summary>
    float _laidOutFor = -1f;

    /// <summary>The patch the view draws: the one round the camera.</summary>
    public LifePatch Shown => _shown;
    LifePatch _shown;

    /// <summary>The view, calls, spit and tells take up a patch (creatures carried into it keep their bodies), the node at its middle.</summary>
    void Show(LifePatch p, IReadOnlyDictionary<Creature, Creature> carried)
    {
        if (p == null) return;
        bool same = p == _shown;
        _shown = p;
        Position = p.Origin;
        if (Audio != null) Audio.Origin = p.Origin; // none on an airless world (nothing calls there)
        if (same) return;
        View.Bind(p.Sim, null, carried ?? new Dictionary<Creature, Creature>());
        Tells.Bind(p.Sim);
    }

    public override void _Process(double delta)
    {
        if (!Zone.Arrived || Zone.Camera == null || _patches.Count == 0) return; // its world not yet arrived (its one readiness signal), or nothing draws it
        if (!Zone.Drawing) return; // an undrawn world only simulates (ARCHITECTURE.md rule 12; SurfaceZone.Drawing, the one rule for a world that draws)
        Vector3 eye = Zone.Camera.GlobalPosition;
        if (PatchAt(eye) is { } at && at != _shown) Show(at, null);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        View.Sync(_shown.PatchLocal(Nearest(eye, _shown)));
        ViewMs += System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Spit.Sync(_shown.Sim);
    }

    /// <summary>Main-thread time the creatures' bodies have taken to keep up with the sim so far, ms (measurements).</summary>
    public double ViewMs { get; private set; }
}
