using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Deco;
using GalHack.Deco.Engine;
using GalHack.Terrain;
using Godot;
using Planets.Gen;
using PlanetSurface.World;
using PoiGenerator.Gen;
using NV = System.Numerics.Vector3;

namespace PlanetSurface.Infra;

/// <summary>
/// Draws what stands on the infrastructure network: bridges and viaducts (deck, parapets, piers,
/// abutments; long-neglected ones with a span or two fallen into the valley), tunnel portals
/// (some tunnels flooded), railway track on its ballast, and maglev guideways on their pylons. The
/// planet is cut into 256 m tiles; the tiles near the camera are built on workers (plain mesh data
/// and collision triangles) and turned into nodes one per frame, at the copy of the planet nearest
/// the camera, as the POI layer does. Deterministic: the same planet draws the same pieces. What of them is solid arrives
/// apart from the drawing, on the world's ticks (InfraLayer.Solids.cs).
/// </summary>
public partial class InfraLayer : Node3D
{
    public const float TileSize = PlanetSurface.Terrain.TileGrid.MapTile;
    /// <summary>
    /// Tiles within this distance of the camera are built; past it plus a margin they are freed. As far as
    /// the far rings reach, corners included: a pad shows in the far ground, and what stands on it must be there already.
    /// </summary>
    public static float Radius => PlanetSurface.Terrain.DetailReach.InfraRadius;

    /// <summary>One thing to draw, in the tile its middle falls in.</summary>
    public abstract partial class Piece
    {
        /// <summary>A world point (canonical or continuous) the piece is drawn round: it decides the tile.</summary>
        public double X, Z;
        public abstract void Emit(TileBuilder b);
    }

    /// <summary>
    /// A piece that can be taken away for good (an ore tell, the world's dressing): drawn and made solid apart from the tile's own, under its
    /// id (<see cref="TileBuilder.Part"/>), and drawn again without it once it is in the world's felled (<see cref="UpdateBreakables"/>).
    /// </summary>
    public abstract class BreakablePiece : Piece
    {
        public override void Emit(TileBuilder b) => Into(b.Breakables ??= new TileBuilder(b.World, b.OriginX, b.OriginZ) { Whole = b.Whole });

        /// <summary>Draws it into a tile's breakables (nothing if it is gone).</summary>
        public abstract void Into(TileBuilder b);
    }

    sealed class Tile
    {
        public int Ix, Iz;
        public Node3D Node;
        /// <summary>Its build on a worker, let go once its steps are taken (the builder's mesh data isn't held by a standing tile).</summary>
        public Task<TileBuilder> Building;
        /// <summary>Left behind: a build no worker has begun isn't done, one under way stops at its next piece.</summary>
        public readonly System.Threading.CancellationTokenSource Off = new();
        /// <summary>What is still to be made of it on the main thread: its mesh, each extra (a wreck site, a ruin).</summary>
        public Queue<Func<Node3D>> Steps;
        public bool Done => Node != null && Steps != null && Steps.Count == 0;
        /// <summary>A tell here was broken: its rocks are built again, and this is that job.</summary>
        public bool BreakablesStale;
        public Task<TileBuilder> BreakablesJob;
        public readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    }

    /// <summary>Main-thread time a frame may spend making tiles' nodes, ms (at least one step a frame).</summary>
    public static double FrameBudgetMs = 1.5;
    /// <summary>The same with an unfinished tile close enough to see into, and how close that is: one step a frame there is seconds of buildings arriving in view.</summary>
    public static double NearBudgetMs = 6;
    public const float NearTiles = 600f;
    /// <summary>How long ahead of a moving camera tiles are started, s, and the most that comes to, m.</summary>
    const float LeadSeconds = 4f, LeadMost = 600f;
    /// <summary>The camera's own speed and way, m/s (a game sets it): tiles load ahead of it.</summary>
    public Vector3 Heading;
    /// <summary>The same with nobody watching: the game holds its loading screen (and its world) until everything near the start stands.</summary>
    public const double HurryBudgetMs = 14;
    /// <summary>Behind a loading screen: tiles take what they need.</summary>
    public bool Hurry;
    /// <summary>The slowest frame of this layer's own main-thread work, ms, and the most it made in one frame (tests).</summary>
    public double WorstMainMs;
    /// <summary>Unfinished tiles (with something in them) and how close the nearest is, m (infinity: none); each finished tile's seconds from start to standing and how far off it was by then. Measurements read these.</summary>
    public int TilesBehind { get; private set; }
    public double NearestBehind { get; private set; } = double.PositiveInfinity;
    public readonly List<(double Seconds, double Distance)> TileLog = new();
    /// <summary>The longest single step on the main thread, ms, and what it was.</summary>
    public double WorstStepMs;
    public string WorstStep = "";

    PlanetWorld _world;
    Task<Dictionary<long, List<Piece>>> _planning;
    Dictionary<long, List<Piece>> _pieces;
    readonly Dictionary<long, Tile> _tiles = new();
    /// <summary>The map in tiles (<see cref="TileSize"/>).</summary>
    PlanetSurface.Terrain.TileGrid _grid;

    /// <summary>Extra kinds of piece other systems add (power lines, wrecks, ruins, ore tells): called on the planning worker.</summary>
    public static readonly List<Func<PlanetWorld, IEnumerable<Piece>>> Sources = new();

    public bool Planned => _pieces != null;

    /// <summary>The plan on its worker, for a simulation to take on a tick of its own.</summary>
    public Task<Dictionary<long, List<Piece>>> Planning => _planning;

    /// <summary>Every planned piece by tile: the plan's worker is waited for if it isn't done (the world's ticks read it as soon as they run).</summary>
    Dictionary<long, List<Piece>> Pieces => _pieces ??= _planning.Result;

    /// <summary>
    /// Whether any planned piece (a pole, a wreck site, a ruin, an ore tell) is drawn round a point within a reach of
    /// this one (canonical x, z), whether or not its tile stands: what a hull setting down keeps clear of. The plan is
    /// waited for if it isn't done, so the answer is the world's and never the machine's; with no world, everywhere counts as taken.
    /// </summary>
    public bool PieceNear(double x, double z, double reach)
    {
        if (_world == null) return true;
        Dictionary<long, List<Piece>> pieces = Pieces;
        int i0 = (int)Math.Floor((x - reach) / TileSize), i1 = (int)Math.Floor((x + reach) / TileSize);
        int j0 = (int)Math.Floor((z - reach) / TileSize), j1 = (int)Math.Floor((z + reach) / TileSize);
        for (int j = j0; j <= j1; j++)
        for (int i = i0; i <= i1; i++)
        {
            var (ii, jj) = _grid.Canonical(i, j);
            if (!pieces.TryGetValue(Key(ii, jj), out var list)) continue;
            foreach (Piece p in list)
                if (Math.Abs(Mathx.WrapDelta(p.X - x, _world.Width)) < reach && Math.Abs(Mathx.WrapDelta(p.Z - z, _world.Height)) < reach) return true;
        }
        return false;
    }

    public int TileCount => _tiles.Count;
    public int PieceCount => _pieces?.Values.Sum(l => l.Count) ?? 0;
    public bool Built => _pieces != null && _tiles.Values.All(t => t.Done);

    public void Build(PlanetWorld world)
    {
        Clear();
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off; // nothing here moves but by whole planets at a seam
        _world = world;
        (_worldName, _worldSeed) = (GetParent()?.Name ?? Name, world.Spec.Seed);
        _grid = new PlanetSurface.Terrain.TileGrid(TileSize, world.Width, world.Height);
        _planning = Task.Run(() => Plan(world));
    }

    public void Clear()
    {
        foreach (Tile t in _tiles.Values)
        {
            t.Node?.QueueFree();
            t.Off.Cancel();
        }
        _tiles.Clear();
        ClearSolids();
        _pieces = null;
        _planning = null;
        _world = null;
    }

    /// <summary>Every piece on the planet, by tile.</summary>
    public static Dictionary<long, List<Piece>> Plan(PlanetWorld world)
    {
        var pieces = new List<Piece>();
        Planets.Gen.BuildTimes times = world.Context?.Times ?? new Planets.Gen.BuildTimes();
        times.Time("infra pieces: network", () => pieces.AddRange(NetworkPieces(world)));
        foreach (var source in Sources) times.Time($"infra pieces: {source.Method.DeclaringType?.Name}.{source.Method.Name}", () => pieces.AddRange(source(world)));
        var grid = new PlanetSurface.Terrain.TileGrid(TileSize, world.Width, world.Height);
        var byTile = new Dictionary<long, List<Piece>>();
        foreach (Piece p in pieces)
        {
            var (i, j) = grid.Of(p.X, p.Z);
            long key = Key(i, j);
            if (!byTile.TryGetValue(key, out var list)) byTile[key] = list = new List<Piece>();
            list.Add(p);
        }
        return byTile;
    }

    static long Key(int ix, int iz) => PlanetSurface.Terrain.TileGrid.Key(ix, iz);

    /// <summary>The tiles, nearest first, each frame (kept, so sorting them allocates nothing).</summary>
    readonly List<(double Reach, long Key, Tile Tile)> _byReach = new();

    /// <summary>A tile's pieces emitted on a worker, its drawing cut against the ground (<paramref name="cut"/>) or its collision only (the world's ticks), until it is left behind (<paramref name="off"/>).</summary>
    Task<TileBuilder> Emit(int ix, int iz, List<Piece> list, bool cut, System.Threading.CancellationToken off)
    {
        double ox = ix * TileSize, oz = iz * TileSize;
        PlanetWorld world = _world;
        return Task.Run(() => GalHack.Testing.AllocMeter.Measure("roads and ruins", () =>
        {
            var b = new TileBuilder(world, ox, oz);
            foreach (Piece p in list)
            {
                off.ThrowIfCancellationRequested();
                p.Emit(b);
            }
            return cut ? b.Cut() : b;
        }), off);
    }

    Tile StartTile(int ix, int iz, List<Piece> list)
    {
        var tile = new Tile { Ix = ix, Iz = iz };
        tile.Building = Emit(ix, iz, list, cut: true, tile.Off.Token);
        return tile;
    }

    public override void _Process(double delta)
    {
        if (_world == null) return;
        if (_pieces == null && (_planning == null || !_planning.IsCompleted)) return;
        Dictionary<long, List<Piece>> pieces = Pieces;
        if (GalHack.View.Viewer.Of(this) is not { } eye) return; // no viewer: nothing to stand round
        Vector3 camera = eye.GlobalPosition;
        double cx = Mathx.WrapX(camera.X, _world.Width), cz = Mathx.Wrap(camera.Z, _world.Height);
        // Where the camera is heading: what stands there is in before it arrives.
        Vector3 lead = new Vector3(Heading.X, 0f, Heading.Z) * LeadSeconds;
        lead = lead.LimitLength(LeadMost);
        double ax = Mathx.WrapX(cx + lead.X, _world.Width), az = Mathx.Wrap(cz + lead.Z, _world.Height);
        double Reach(Tile t) => Math.Min(_grid.Distance(t.Ix, t.Iz, cx, cz), _grid.Distance(t.Ix, t.Iz, ax, az));
        int r = (int)Math.Ceiling((Radius + lead.Length()) / TileSize) + 1;
        int ci = (int)(cx / TileSize), cj = (int)(cz / TileSize);
        // Start the tiles in reach that have something in them.
        for (int dj = -r; dj <= r; dj++)
        for (int di = -r; di <= r; di++)
        {
            var (ix, iz) = _grid.Canonical(ci + di, cj + dj);
            long key = Key(ix, iz);
            if (_tiles.ContainsKey(key) || !pieces.TryGetValue(key, out var list)) continue;
            if (Math.Min(_grid.Distance(ix, iz, cx, cz), _grid.Distance(ix, iz, ax, az)) > Radius) continue;
            _tiles[key] = StartTile(ix, iz, list);
        }
        // Finished tiles become nodes a step at a time (the mesh, each wreck site or ruin), within a
        // small budget a frame, nearest first; tiles far out are freed.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var drop = new List<long>();
        int steps = 0;
        double budget = Hurry ? HurryBudgetMs : FrameBudgetMs;
        TilesBehind = 0;
        NearestBehind = double.PositiveInfinity;
        _byReach.Clear();
        foreach (var (key, tile) in _tiles) _byReach.Add((Reach(tile), key, tile));
        _byReach.Sort(static (a, b) => a.Reach.CompareTo(b.Reach));
        foreach (var (_, key, tile) in _byReach)
        {
            bool waiting = !tile.Done;
            if (waiting)
            {
                TilesBehind++;
                NearestBehind = Math.Min(NearestBehind, _grid.Distance(tile.Ix, tile.Iz, cx, cz));
            }
            double seen = Reach(tile);
            if (!tile.Done && seen < NearTiles) budget = Math.Max(budget, NearBudgetMs);
            if (seen > Radius + TileSize)
            {
                drop.Add(key);
                continue;
            }
            if (!tile.Done && (tile.Node != null || tile.Building.IsCompleted) && (steps == 0 || watch.Elapsed.TotalMilliseconds < budget))
            {
                if (tile.Node == null)
                {
                    tile.Node = new Node3D { Name = $"Infra {tile.Ix},{tile.Iz}" };
                    tile.Steps = tile.Building.Result.Steps();
                    tile.Building = null;
                    AddChild(tile.Node);
                }
                while (tile.Steps.Count > 0 && (steps == 0 || watch.Elapsed.TotalMilliseconds < budget))
                {
                    long stepStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    Node3D part = tile.Steps.Dequeue()();
                    if (part != null && part.GetParent() == null) tile.Node.AddChild(part);
                    double stepMs = System.Diagnostics.Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;
                    if (stepMs > WorstStepMs)
                    {
                        WorstStepMs = stepMs;
                        WorstStep = part?.Name ?? "a block chunk";
                    }
                    if (part is DecoPlanView wreck && wreck.HasMeta("wreck"))
                    {
                        foreach (DecoNode gone in wreck.Nodes.Where(n => !n.Visible)) gone.QueueFree();
                        wreck.Nodes.RemoveAll(n => !n.Visible);
                    }
                    steps++;
                }
            }
            if (waiting && tile.Done && TileLog.Count < 4096) TileLog.Add((tile.Clock.Elapsed.TotalSeconds, _grid.Distance(tile.Ix, tile.Iz, cx, cz)));
            if (tile.Done) UpdateBreakables(tile, key);
            if (tile.Node != null)
            {
                // Written only when it changes: a same-spot write still tells every body and mesh under the node.
                // Far out (a long detail distance) it sinks over the round world's horizon with the land under it.
                Vector3 at = _grid.Copy(tile.Ix, tile.Iz, camera);
                at.Y = -PlanetSurface.Terrain.TerrainStreamer.RoundSink((float)_grid.Distance(tile.Ix, tile.Iz, cx, cz));
                if (tile.Node.Position != at) tile.Node.Position = at;
            }
        }
        WorstMainMs = Math.Max(WorstMainMs, watch.Elapsed.TotalMilliseconds);
        foreach (long key in drop)
        {
            _tiles[key].Node?.QueueFree();
            _tiles[key].Off.Cancel();
            _tiles.Remove(key);
        }
    }

    /// <summary>Swaps a tile's tells for a build without the ones broken since, and starts that build when one is due.</summary>
    void UpdateBreakables(Tile tile, long key)
    {
        if (tile.BreakablesJob is { IsCompleted: true })
        {
            TileBuilder built = tile.BreakablesJob.Result;
            tile.BreakablesJob = null;
            if (tile.Node.GetNodeOrNull("Breakables") is Node old)
            {
                old.Name = "Breakables gone"; // the old node stays in the tree to the end of the frame
                old.QueueFree();
            }
            if (built.HasContent) tile.Node.AddChild(built.ToNode("Breakables"));
        }
        if (!tile.BreakablesStale || tile.BreakablesJob != null || !Pieces.TryGetValue(key, out var pieces)) return;
        tile.BreakablesStale = false;
        tile.BreakablesJob = Task.Run(() => BreakablesOf(tile, pieces));
    }

    // ---- the network's own pieces ---------------------------------------------------------------

    static IEnumerable<Piece> NetworkPieces(PlanetWorld world)
    {
        InfraNetwork net = world.Infra;
        if (net == null) yield break;
        foreach (InfraStructure s in net.Structures)
        {
            if (s.Route.Maglev) continue;
            if (s.Kind == RoadSpan.Bridge)
            {
                for (int k = s.First; k < s.Last; k++)
                    yield return new BridgeStretch { Structure = s, K = k, X = s.Route.X[k], Z = s.Route.Z[k] };
                yield return new Abutment { Structure = s, AtStart = true, X = s.Route.X[s.First], Z = s.Route.Z[s.First] };
                yield return new Abutment { Structure = s, AtStart = false, X = s.Route.X[s.Last], Z = s.Route.Z[s.Last] };
            }
            else
            {
                yield return new Portal { Structure = s, AtStart = true, X = s.Route.X[s.First], Z = s.Route.Z[s.First] };
                yield return new Portal { Structure = s, AtStart = false, X = s.Route.X[s.Last], Z = s.Route.Z[s.Last] };
                if (s.Flooded)
                    for (int k = s.First; k < s.Last; k++)
                        yield return new FloodStretch { Structure = s, K = k, X = s.Route.X[k], Z = s.Route.Z[k] };
            }
        }
        foreach (WreckSite w in net.Wrecks)
        {
            var (mx, mz) = w.World(w.Width / 2, w.Length / 2);
            yield return new WreckPiece { Site = w, X = mx, Z = mz };
        }
        Planets.Gen.BuildTimes times = world.Context?.Times ?? new Planets.Gen.BuildTimes();
        foreach (Piece p in times.Time("infra pieces: ruins", () => RuinPieces(world).ToList())) yield return p;
        foreach (Piece p in times.Time("infra pieces: ores", () => OrePieces(world).ToList())) yield return p;
        foreach (Piece p in times.Time("infra pieces: under", () => UnderPieces(world).ToList())) yield return p;
        foreach (Piece p in times.Time("infra pieces: seawalls", () => SeawallPieces(world).ToList())) yield return p;
        foreach (Piece p in times.Time("infra pieces: dress", () => DressPieces(world).ToList())) yield return p;
        PowerLines power = net.Power;
        for (int i = 0; i < power.Poles.Count; i++)
            if (power.Poles[i].Role != PowerRole.Plant) yield return new PolePiece { Lines = power, Index = i, X = power.Poles[i].X, Z = power.Poles[i].Z };
        foreach (PowerWire wire in power.Wires)
            yield return new WirePiece { Lines = power, Wire = wire, X = power.Poles[wire.A].X, Z = power.Poles[wire.A].Z };
        foreach (ServiceDrop drop in power.Drops)
            yield return new DropPiece { Lines = power, Drop = drop, X = power.Poles[drop.Pole].X, Z = power.Poles[drop.Pole].Z };
        // A station at each end of a line: a platform, a shelter and the buffers the track stops at.
        foreach (InfraRoute r in net.Routes)
        {
            if (r.Kind != RouteKind.Rail || r.Count < 16) continue;
            if (r.From != null) yield return new Station { Route = r, AtStart = true, X = r.X[0], Z = r.Z[0] };
            if (r.To != null) yield return new Station { Route = r, AtStart = false, X = r.X[^1], Z = r.Z[^1] };
        }
        // A train standing on the line brings its own track: the line's is left out under it.
        var underTrains = new HashSet<(int, int)>();
        foreach (WreckSite w in net.Wrecks)
            if (w.Route != null && w.Route.Kind == RouteKind.Rail && w.First >= 0)
                for (int k = w.First; k <= w.Last; k++) underTrains.Add((w.Route.Id, k));
        foreach (InfraRoute r in net.Routes)
        {
            if (r.Kind != RouteKind.Rail) continue;
            for (int k = 0; k + 1 < r.Count; k++)
            {
                if (underTrains.Contains((r.Id, k))) continue;
                if (r.Maglev) yield return new Guideway { Route = r, K = k, X = r.X[k], Z = r.Z[k] };
                else yield return new Track { Route = r, K = k, X = r.X[k], Z = r.Z[k] };
            }
        }
    }

    // ---- colours ----------------------------------------------------------------------------------

    internal static readonly DecoRgb Concrete = DecoRgb.Hex("8d8a84"), ConcreteDark = DecoRgb.Hex("6c6a66"), Timber = DecoRgb.Hex("6b5038"),
        TimberDark = DecoRgb.Hex("4a3826"), Steel = DecoRgb.Hex("6a4a3a"), SteelDark = DecoRgb.Hex("4c3a32"), Composite = DecoRgb.Hex("b8bcc0"),
        Ballast = DecoRgb.Hex("5f5a52"), Rail = DecoRgb.Hex("5a4438"), Sleeper = DecoRgb.Hex("4d3c2c"), SleeperConcrete = DecoRgb.Hex("7c7a74"),
        Water = DecoRgb.Hex("2c4a52"), Stone = DecoRgb.Hex("7a7268");

    // ---- bridges ----------------------------------------------------------------------------------

    /// <summary>One 4 m stretch of a bridge: its deck slab and parapets, a pier every fifth point; or, fallen, its deck lying broken below.</summary>
    sealed class BridgeStretch : Piece
    {
        public InfraStructure Structure;
        public int K;

        Stand Across
        {
            get
            {
                InfraRoute r = Structure.Route;
                return Stand.Between(r.X[K], r.Z[K], r.X[K + 1], r.Z[K + 1], r.HalfWidth + 0.3, 0.05);
            }
        }

        /// <summary>Its deck, if it still stands: ground like any other to land on.</summary>
        public Deck? Deck => Structure.Fallen.Contains(K) ? null : new(Across, Structure.Route.Y[K], Structure.Route.Y[K + 1], Thick);

        float Thick => Structure.Build switch { "timber" => 0.45f, "steel" => 0.9f, _ => 1.1f };

        /// <summary>Fallen, what lies of it on the ground below; standing, nothing but its deck (<see cref="Deck"/>) and what is under that.</summary>
        protected override IEnumerable<Stand> StandsOn(PlanetWorld world) => Structure.Fallen.Contains(K) ? base.StandsOn(world) : Array.Empty<Stand>();

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Structure.Route;
            NV a = b.Local(r.X[K], r.Y[K], r.Z[K]), c = b.Local(r.X[K + 1], r.Y[K + 1], r.Z[K + 1]);
            (DecoRgb deck, DecoRgb dark, DecoSurface surface) = Structure.Build switch
            {
                "timber" => (Timber, TimberDark, DecoSurface.Matte),
                "steel" => (Concrete, Steel, DecoSurface.Matte),
                _ => (Composite, ConcreteDark, DecoSurface.Matte),
            };
            float half = r.HalfWidth + 0.3f, thick = Thick;
            NV along = c - a;
            float len = along.Length();
            if (len < 1e-3f) return;
            NV dir = along / len, side = NV.Normalize(new NV(-dir.Z, 0, dir.X)), up = NV.Normalize(NV.Cross(side, dir));
            if (up.Y < 0) up = -up;
            bool fallen = Structure.Fallen.Contains(K);
            if (!fallen)
            {
                NV mid = (a + c) * 0.5f - up * (thick * 0.5f);
                // A little overlap so stretches meet without a gap.
                b.Box(mid, dir * (len * 0.5f + 0.05f), up * (thick * 0.5f), side * half, deck, surface, collide: true);
                // Parapets or rails along both edges, broken here and there on a neglected bridge.
                ulong h = Hash.Of((ulong)r.Id * 7919UL + (ulong)K, 0xB41D);
                for (int s = -1; s <= 1; s += 2)
                {
                    if (!r.Kept && (h >> (s > 0 ? 3 : 9) & 7) == 0) continue;
                    NV edge = (a + c) * 0.5f + side * (s * (half - 0.15f));
                    if (Structure.Build == "timber")
                    {
                        b.Box(edge + up * 0.95f, dir * (len * 0.5f), up * 0.06f, side * 0.06f, dark, DecoSurface.Matte, collide: false);
                        b.Box(edge + up * 0.5f, dir * 0.07f, up * 0.5f, side * 0.07f, dark, DecoSurface.Matte, collide: false);
                    }
                    else
                    {
                        // A kerb along the deck, a post at each stretch's start and two rails: a guard rail you can see through.
                        DecoRgb rail = Structure.Build == "steel" ? Steel : ConcreteDark;
                        b.Box(edge + up * 0.12f, dir * (len * 0.5f + 0.02f), up * 0.12f, side * 0.16f, Composite, DecoSurface.Matte, collide: true);
                        b.Box(edge - dir * (len * 0.5f) + up * 0.55f, dir * 0.07f, up * 0.55f, side * 0.07f, rail, DecoSurface.Metal, collide: true);
                        b.Box(edge + up * 1.04f, dir * (len * 0.5f + 0.02f), up * 0.05f, side * 0.06f, rail, DecoSurface.Metal, collide: true);
                        b.Box(edge + up * 0.58f, dir * (len * 0.5f + 0.02f), up * 0.04f, side * 0.04f, rail, DecoSurface.Metal, collide: true);
                    }
                }
            }
            else
            {
                // The fallen deck lies broken on the ground below, draped over whatever it came down on.
                b.Drape((a + c) * 0.5f, new NV(dir.X, 0, dir.Z) * (len * 0.46f), side * (half * 0.9f), thick, deck, surface);
            }
            // A pier every fifth point (20 m), standing on the ground below (under a fallen span too).
            if ((K - Structure.First) % 5 == 0 && K > Structure.First)
            {
                float ground = b.Ground(r.X[K], r.Z[K]);
                float top = a.Y - thick;
                if (top - ground > 0.5f)
                {
                    float h = top - ground + 1.5f;
                    NV foot = new(a.X, ground - 1.5f + h * 0.5f, a.Z);
                    if (Structure.Build == "timber")
                    {
                        // A timber trestle: posts and a cross brace.
                        for (int s = -1; s <= 1; s += 2)
                            b.Box(foot + side * (s * half * 0.7f), dir * 0.18f, NV.UnitY * (h * 0.5f), side * 0.18f, dark, DecoSurface.Matte, collide: true);
                        NV x0 = new(a.X, ground, a.Z), x1 = new(a.X, top, a.Z);
                        b.Beam(x0 + side * (half * 0.7f), x1 - side * (half * 0.7f), 0.12f, dark);
                        b.Beam(x0 - side * (half * 0.7f), x1 + side * (half * 0.7f), 0.12f, dark);
                    }
                    else
                    {
                        // A hammerhead pier: two round columns on plinths under a cap beam that takes the deck.
                        DecoRgb col = Structure.Build == "steel" ? Concrete : Composite;
                        float cap = 0.6f;
                        for (int s = -1; s <= 1; s += 2)
                        {
                            NV at = new NV(a.X, ground, a.Z) + side * (s * half * 0.5f);
                            b.Box(at - NV.UnitY * 0.6f, dir * 1.1f, NV.UnitY * 0.8f, side * 1.1f, ConcreteDark, DecoSurface.Matte, collide: true);
                            b.Column(at, 0.6f, top - cap - ground, col, DecoSurface.Matte, collide: true);
                        }
                        b.Box(new NV(a.X, top - cap * 0.5f, a.Z), dir * 0.8f, NV.UnitY * (cap * 0.5f), side * (half * 0.95f), col, DecoSurface.Matte, collide: true);
                    }
                }
            }
        }
    }

    /// <summary>A bridge's end: a block from its deck down into the bank, so the deck never ends in the air.</summary>
    sealed class Abutment : Piece
    {
        public InfraStructure Structure;
        public bool AtStart;

        /// <summary>Nothing: its top lies level with the deck's end and the road's.</summary>
        protected override IEnumerable<Stand> StandsOn(PlanetWorld world) => Array.Empty<Stand>();

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Structure.Route;
            int k = AtStart ? Structure.First : Structure.Last, n = AtStart ? Math.Min(r.Count - 1, k + 1) : Math.Max(0, k - 1);
            NV a = b.Local(r.X[k], r.Y[k], r.Z[k]), c = b.Local(r.X[n], r.Y[n], r.Z[n]);
            NV dir = NV.Normalize(new NV(c.X - a.X, 0, c.Z - a.Z)), side = new(-dir.Z, 0, dir.X);
            float ground = Math.Min(b.Ground(r.X[k], r.Z[k]), a.Y);
            float h = a.Y - ground + 2.5f;
            b.Box(new NV(a.X, a.Y - h * 0.5f - 0.05f, a.Z), dir * 1.6f, NV.UnitY * (h * 0.5f), side * (r.HalfWidth + 0.8f),
                Structure.Build == "timber" ? Stone : ConcreteDark, DecoSurface.Matte, collide: true);
        }
    }

    // ---- tunnels -----------------------------------------------------------------------------------

    /// <summary>A tunnel mouth: a face wall round the bore, pillars and a lintel, set into the slope.</summary>
    sealed class Portal : Piece
    {
        public InfraStructure Structure;
        public bool AtStart;

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Structure.Route;
            int k = AtStart ? Structure.First : Structure.Last, outward = AtStart ? -1 : 1;
            // The face stands forward of the mouth, in the cutting, with a covered box back to the bore:
            // the raw edge where the bore meets the slope is behind it, and so is the far ring's ramp.
            int boxPoints = (int)Math.Ceiling(TerrainStamp.MouthBox / InfraNetwork.Spacing);
            int w = Math.Clamp(k + outward * boxPoints, 0, r.Count - 1);
            NV mouth = b.Local(r.X[k], r.Y[k], r.Z[k]), wall = b.Local(r.X[w], r.Y[w], r.Z[w]);
            NV flat = new(mouth.X - wall.X, 0, mouth.Z - wall.Z);
            if (flat.LengthSquared() < 1e-6f) return;
            float boxLength = flat.Length() + 3f;
            NV into = NV.Normalize(flat), side = new(-into.Z, 0, into.X), up = NV.UnitY;
            float bore = r.HalfWidth + 1.2f, height = r.Kind == RouteKind.Rail ? 7f : 6.5f;
            // Dressed stone, or timber framing on a low-tech track; cast concrete; composite panels.
            DecoRgb col = r.Tech == TechLevel.Low ? (r.Kind == RouteKind.Track ? PoleWood : Stone) : r.Tech == TechLevel.Mid ? Concrete : Composite;
            float capped = height + 2.4f, half = bore + 2.4f;
            // The face: piers either side of the opening, the lintel over it, a coping a little proud.
            foreach (int s in new[] { -1, 1 })
                b.Box(wall + side * (s * (bore + 1.2f)) + up * (capped * 0.5f - 0.75f), into * 0.7f, up * (capped * 0.5f + 0.75f), side * 1.2f, col, DecoSurface.Matte, collide: true);
            b.Box(wall + up * (height + 1.2f), into * 0.7f, up * 1.2f, side * half, col, DecoSurface.Matte, collide: true);
            b.Box(wall + up * (capped + 0.2f), into * 1f, up * 0.2f, side * (half + 0.35f), col, DecoSurface.Matte, collide: true);
            // The covered box from the face back into the hill: walls and roof over the raw cut.
            NV box = wall + into * (boxLength * 0.5f);
            foreach (int s in new[] { -1, 1 })
                b.Box(box + side * (s * (bore + 0.3f)) + up * (height * 0.5f), into * (boxLength * 0.5f), up * (height * 0.5f + 0.4f), side * 0.3f, col, DecoSurface.Matte, collide: true);
            b.Box(box + up * (height + 0.3f), into * (boxLength * 0.5f), up * 0.4f, side * (bore + 0.6f), col, DecoSurface.Matte, collide: true);
            // Wing walls down each side of the cutting, on its edge as it narrows, as high as the bank they hold.
            for (int j = 0; j < 4; j++)
            {
                int p = w + outward * j, q = p + outward;
                if (p < 0 || q < 0 || p >= r.Count || q >= r.Count || r.Span[Math.Min(p, q)] != RoadSpan.Ground) break;
                NV pa = b.Local(r.X[p], r.Y[p], r.Z[p]), pb = b.Local(r.X[q], r.Y[q], r.Z[q]);
                NV along = new(pb.X - pa.X, 0, pb.Z - pa.Z);
                float len = along.Length();
                if (len < 1e-3f) break;
                NV dir = along / len, across = new(-dir.Z, 0, dir.X);
                float far = Math.Clamp((j + 0.5f) * InfraNetwork.Spacing / TerrainStamp.MouthFade, 0f, 1f);
                float edge = r.HalfWidth + (bore + TerrainStamp.MouthRoom - r.HalfWidth) * (1f - far) + 0.35f;
                foreach (int s in new[] { -1, 1 })
                {
                    double gx = (r.X[p] + r.X[q]) * 0.5 + across.X * s * (edge + 2.5f), gz = (r.Z[p] + r.Z[q]) * 0.5 + across.Z * s * (edge + 2.5f);
                    float tall = Math.Clamp(b.Ground(gx, gz) - Math.Min(r.Y[p], r.Y[q]) + 0.4f, 0.5f, capped);
                    NV c = (pa + pb) * 0.5f + across * (s * edge) + up * (tall * 0.5f - 0.75f);
                    b.Box(c, dir * (len * 0.5f + 0.25f), up * (tall * 0.5f + 0.75f), across * 0.35f, col, DecoSurface.Matte, collide: true);
                }
            }
        }
    }

    /// <summary>Standing water in a neglected tunnel's low middle.</summary>
    /// <summary>The water standing on a stretch of a flooded tunnel, if any.</summary>
    public static bool FloodLevel(InfraStructure s, int k, PlanetTerrainSource source, out float level)
    {
        InfraRoute r = s.Route;
        float deck = Math.Min(r.Y[k], r.Y[k + 1]);
        level = Math.Min(r.Y[s.First], r.Y[s.Last]) - 0.3f;
        if (s.Flooded && level <= deck + 0.05f) level = deck + 0.45f;
        if (level <= deck) return false;
        // Only in the bore: where the ground dips over the tunnel's line (or its bore never opened) there's no water to hold.
        float over = float.MaxValue;
        foreach (int i in new[] { k, k + 1 })
            over = Math.Min(over, source.SurfaceHeight(Mathx.WrapX(r.X[i], source.Width), Mathx.Wrap(r.Z[i], source.Height)));
        return over >= level + PlanetTerrainSource.TunnelRoof;
    }

    sealed class FloodStretch : Piece
    {
        public InfraStructure Structure;
        public int K;

        public override void Emit(TileBuilder b)
        {
            if (!FloodLevel(Structure, K, b.World.Source, out float level)) return;
            InfraRoute r = Structure.Route;
            NV a = b.Local(r.X[K], level, r.Z[K]), c = b.Local(r.X[K + 1], level, r.Z[K + 1]);
            NV dir = c - a;
            if (dir.LengthSquared() < 1e-6f) return;
            NV side = NV.Normalize(new NV(-dir.Z, 0, dir.X)) * (r.HalfWidth + 1.1f);
            b.Quad(a - side, a + side, c + side, c - side, Water, DecoSurface.Glass, 0.8f);
        }
    }

    // ---- power lines -------------------------------------------------------------------------------

    internal static readonly DecoRgb PoleWood = DecoRgb.Hex("4f3d2c"), PylonSteel = DecoRgb.Hex("6e7072"), Insulator = DecoRgb.Hex("a8b4b8"), WireDark = DecoRgb.Hex("1e2024"),
        PoleConcrete = DecoRgb.Hex("8c8a84"), PoleComposite = DecoRgb.Hex("cfd3d6"), Conduit = DecoRgb.Hex("b9bec2");

    internal static readonly DecoRgb PylonConcrete = DecoRgb.Hex("8a8a86");
    /// <summary>How far a pylon leg's end sinks below the ground under its foot.</summary>
    internal const float PylonSink = 1f;

    /// <summary>The four feet of a standing pylon: world x, z, and the height each leg's lower end is drawn at (a little below the ground under it).</summary>
    public static (double X, double Z, float Y)[] PylonFeet(PowerPole p, Func<double, double, float> ground)
    {
        var xz = p.FeetXZ();
        var feet = new (double X, double Z, float Y)[4];
        for (int i = 0; i < 4; i++) feet[i] = (xz[i].X, xz[i].Z, ground(xz[i].X, xz[i].Z) - PylonSink);
        return feet;
    }

    /// <summary>A pole or pylon, standing, or fallen flat along the line.</summary>
    sealed class PolePiece : Piece
    {
        public PowerLines Lines;
        public int Index;

        public override void Emit(TileBuilder b)
        {
            PowerPole p = Lines.Poles[Index];
            NV foot = b.Local(p.X, p.Ground, p.Z), side = new(p.SideX, 0, p.SideZ), along = new(-p.SideZ, 0, p.SideX);
            float h = p.Height;
            if (p.Role == PowerRole.Substation)
            {
                SubstationYard(b, p, foot, side, along);
                return;
            }
            if (p.Fallen)
            {
                // Lying along the line, its foot snapped off at the stump, and along the ground, however it falls away.
                b.Box(foot + NV.UnitY * 0.4f, NV.UnitX * 0.14f, NV.UnitY * 0.4f, NV.UnitZ * 0.14f, p.Pylon ? PylonSteel : PoleWood, DecoSurface.Matte, collide: true);
                NV flat = NV.Normalize(along + side * 0.25f);
                NV top = foot + flat * h;
                top.Y = b.Ground(p.X + flat.X * h, p.Z + flat.Z * h);
                NV lieDir = NV.Normalize(top - foot), lieSide = NV.Normalize(NV.Cross(NV.UnitY, lieDir)), lieUp = NV.Normalize(NV.Cross(lieDir, lieSide));
                if (lieUp.Y < 0) lieUp = -lieUp;
                NV mid = foot + lieDir * (h * 0.5f) + lieUp * (p.Pylon ? 0.7f : 0.1f);
                float length = (top - foot).Length();
                if (p.Pylon) b.Box(mid, lieDir * (length * 0.5f), lieUp * 0.9f, lieSide * 1.4f, PylonSteel, DecoSurface.Metal, collide: true);
                else
                {
                    b.Box(mid, lieDir * (length * 0.5f), lieUp * 0.13f, lieSide * 0.13f, PoleWood, DecoSurface.Matte, collide: true);
                    b.Box(foot + lieDir * (length - 0.4f) + lieUp * 0.3f, lieDir * 0.07f, lieUp * 0.07f, lieSide * 1.25f, PoleWood, DecoSurface.Matte, collide: true);
                }
                return;
            }
            if (!p.Pylon)
            {
                // By the old world's era: a timber pole, a concrete pole with a steel arm, a slim composite mast carrying conduit.
                TechLevel era = b.World.Profile.Before;
                DecoRgb pole = era switch { TechLevel.Low => PoleWood, TechLevel.Mid => PoleConcrete, _ => PoleComposite };
                float thick = era == TechLevel.High ? 0.09f : 0.13f;
                b.Box(foot + NV.UnitY * (h * 0.5f - 0.6f), NV.UnitX * thick, NV.UnitY * (h * 0.5f + 0.6f), NV.UnitZ * thick, pole, DecoSurface.Matte, collide: true);
                b.Box(foot + NV.UnitY * (h - 0.45f), along * 0.07f, NV.UnitY * 0.07f, side * 1.3f, era == TechLevel.Low ? PoleWood : era == TechLevel.Mid ? PylonSteel : PoleComposite, era == TechLevel.Mid ? DecoSurface.Metal : DecoSurface.Matte, collide: true);
                if (era == TechLevel.High) b.Box(foot + NV.UnitY * (h * 0.55f), NV.UnitX * (thick + 0.01f), NV.UnitY * 0.05f, NV.UnitZ * (thick + 0.01f), PylonSteel, DecoSurface.Metal, collide: false);
                for (int k = 0; k < Lines.WiresOn(p); k++)
                {
                    var a = p.Anchor(k, Lines.WiresOn(p));
                    b.Box(b.Local(a.X, a.Y - 0.1f, a.Z), NV.UnitX * 0.05f, NV.UnitY * 0.1f, NV.UnitZ * 0.05f, Insulator, DecoSurface.Matte, collide: false);
                }
                return;
            }
            // A lattice pylon: four legs tapering up, braced in tiers, and two crossarms.
            float baseHalf = h * 0.13f, topHalf = 0.9f;
            int tiers = Math.Max(4, (int)(h / 6f));
            // Each leg runs down to the ground under its own foot (sunk a little), with a concrete footing round it.
            var feet = PylonFeet(p, b.Ground);
            NV[] bottom = new NV[4];
            for (int i = 0; i < 4; i++) bottom[i] = b.Local(feet[i].X, feet[i].Y, feet[i].Z);
            NV TopOf(NV c) => foot + new NV(c.X - foot.X, 0, c.Z - foot.Z) * (topHalf / baseHalf) + NV.UnitY * h;
            for (int i = 0; i < 4; i++)
            {
                float gy = bottom[i].Y + PylonSink;
                b.Box(new NV(bottom[i].X, gy - 0.1f, bottom[i].Z), NV.UnitX * 0.55f, NV.UnitY * 0.5f, NV.UnitZ * 0.55f, PylonConcrete, DecoSurface.Matte, collide: true);
                b.Beam(bottom[i], TopOf(bottom[i]), 0.16f, PylonSteel, collide: true);
                NV n0 = bottom[i], n1 = bottom[(i + 1) % 4];
                for (int tier = 0; tier < tiers; tier++)
                {
                    float t0 = tier / (float)tiers, t1 = (tier + 1) / (float)tiers;
                    NV a0 = NV.Lerp(n0, TopOf(n0), t0), b1 = NV.Lerp(n1, TopOf(n1), t1);
                    b.Beam(a0, b1, 0.05f, PylonSteel);
                    b.Beam(NV.Lerp(n0, TopOf(n0), t1), NV.Lerp(n1, TopOf(n1), t1), 0.05f, PylonSteel);
                }
            }
            for (int arm = 0; arm < 2; arm++)
            {
                NV at = foot + NV.UnitY * (h - 2f - arm * 4f);
                b.Box(at, along * 0.25f, NV.UnitY * 0.25f, side * (Lines.WiresOn(p) / 2 * 4.2f + 0.6f), PylonSteel, DecoSurface.Metal, collide: true);
            }
            for (int k = 0; k < Lines.WiresOn(p); k++)
            {
                var a = p.Anchor(k, Lines.WiresOn(p));
                b.Box(b.Local(a.X, a.Y + 0.6f, a.Z), NV.UnitX * 0.08f, NV.UnitY * 0.6f, NV.UnitZ * 0.08f, Insulator, DecoSurface.Matte, collide: false);
            }
        }
    }

    internal static readonly DecoRgb Transformer =DecoRgb.Hex("5b6458"), Fence = DecoRgb.Hex("8e9294"), Bushing = DecoRgb.Hex("7a4a32");

    /// <summary>
    /// A substation: a concrete slab on the ground (its foot down to the lowest corner), a fence round it with a gate,
    /// the tall steel gantry the high-voltage line lands on at one end, two transformers in the middle, and the low
    /// gantry the town's lines leave from at the other end.
    /// </summary>
    static void SubstationYard(TileBuilder b, PowerPole p, NV foot, NV side, NV along)
    {
        float ha = Substation.HalfAlong, hc = Substation.HalfAcross;
        float lo = float.MaxValue;
        foreach (int i in new[] { -1, 1 })
            foreach (int j in new[] { -1, 1 })
                lo = Math.Min(lo, b.Ground(p.X - p.SideZ * ha * i + p.SideX * hc * j, p.Z + p.SideX * ha * i + p.SideZ * hc * j));
        float depth = p.Ground - lo + 0.5f;
        b.Box(foot - NV.UnitY * (depth * 0.5f), along * ha, NV.UnitY * (depth * 0.5f), side * hc, PylonConcrete, DecoSurface.Matte, collide: true);
        // The fence: posts round the slab's edge and two rails, a gap for the gate on the low end.
        for (int edge = 0; edge < 4; edge++)
        {
            bool longSide = edge < 2;
            float sgn = edge % 2 == 0 ? 1 : -1, half = longSide ? ha : hc;
            NV o = longSide ? side * (hc - 0.2f) * sgn : along * (ha - 0.2f) * sgn, dir = longSide ? along : side, thin = longSide ? side : along;
            int posts = (int)(half * 2 / 2.6f);
            for (int k = 0; k <= posts; k++)
            {
                float t = -half + 0.2f + (half * 2 - 0.4f) * k / posts;
                if (edge == 3 && Math.Abs(t) < 1.8f) continue;
                b.Box(foot + o + dir * t + NV.UnitY * 1.1f, NV.UnitX * 0.04f, NV.UnitY * 1.1f, NV.UnitZ * 0.04f, Fence, DecoSurface.Metal, collide: true);
            }
            foreach (float y in new[] { 1.1f, 2.15f })
                if (edge == 3)
                    foreach (float s2 in new[] { -1f, 1f })
                        b.Box(foot + o + dir * (s2 * (half + 1.8f) * 0.5f) + NV.UnitY * y, dir * ((half - 1.8f) * 0.5f), NV.UnitY * 0.025f, thin * 0.025f, Fence, DecoSurface.Metal, collide: false);
                else b.Box(foot + o + NV.UnitY * y, dir * (half - 0.2f), NV.UnitY * 0.025f, thin * 0.025f, Fence, DecoSurface.Metal, collide: false);
        }
        // The tall gantry: two steel legs and a beam, insulators hanging where the line lands.
        foreach (float c in new[] { -5f, 5f })
            b.Box(foot + along * Substation.HighAt + side * c + NV.UnitY * (Substation.High * 0.5f), along * 0.22f, NV.UnitY * (Substation.High * 0.5f), side * 0.22f, PylonSteel, DecoSurface.Metal, collide: true);
        b.Box(foot + along * Substation.HighAt + NV.UnitY * (Substation.High + 0.2f), along * 0.2f, NV.UnitY * 0.2f, side * 5.2f, PylonSteel, DecoSurface.Metal, collide: true);
        for (int k = 0; k < 6; k++)
        {
            var a = p.Anchor(k, 6);
            b.Box(b.Local(a.X, a.Y + 0.3f, a.Z), NV.UnitX * 0.07f, NV.UnitY * 0.3f, NV.UnitZ * 0.07f, Insulator, DecoSurface.Matte, collide: false);
        }
        // Two transformers on plinths, finned, with bushings on top.
        foreach (float c in new[] { -2.4f, 2.4f })
        {
            NV t = foot + side * c + along * 0.2f;
            b.Box(t + NV.UnitY * 0.15f, along * 1.5f, NV.UnitY * 0.15f, side * 1.2f, PylonConcrete, DecoSurface.Matte, collide: true);
            b.Box(t + NV.UnitY * 1.5f, along * 1.2f, NV.UnitY * 1.2f, side * 0.9f, Transformer, DecoSurface.Metal, collide: true);
            for (int f = -3; f <= 3; f++)
                b.Box(t + along * (f * 0.33f) + side * (c > 0 ? 1.0f : -1.0f) + NV.UnitY * 1.35f, along * 0.03f, NV.UnitY * 0.9f, side * 0.12f, Transformer, DecoSurface.Metal, collide: false);
            for (int k = -1; k <= 1; k++)
                b.Box(t + along * (k * 0.5f) + NV.UnitY * 3.0f, NV.UnitX * 0.08f, NV.UnitY * 0.3f, NV.UnitZ * 0.08f, Bushing, DecoSurface.Matte, collide: false);
        }
        // The low gantry the town's lines leave from.
        foreach (float c in new[] { -2.2f, 2.2f })
            b.Box(foot + along * Substation.LowAt + side * c + NV.UnitY * (Substation.Low * 0.5f), along * 0.14f, NV.UnitY * (Substation.Low * 0.5f), side * 0.14f, PylonSteel, DecoSurface.Metal, collide: true);
        b.Box(foot + along * Substation.LowAt + NV.UnitY * (Substation.Low + 0.12f), along * 0.12f, NV.UnitY * 0.12f, side * 2.4f, PylonSteel, DecoSurface.Metal, collide: true);
        for (int k = 0; k < 3; k++)
        {
            var a = p.Anchor(k, 3);
            b.Box(b.Local(a.X, a.Y + 0.3f, a.Z), NV.UnitX * 0.05f, NV.UnitY * 0.3f, NV.UnitZ * 0.05f, Insulator, DecoSurface.Matte, collide: false);
        }
    }

    /// <summary>A house's service drop: one thin wire from its pole's bracket to the fixing on its wall, or down where it broke.</summary>
    sealed class DropPiece : Piece
    {
        public PowerLines Lines;
        public ServiceDrop Drop;

        public override void Emit(TileBuilder b)
        {
            PowerPole p = Lines.Poles[Drop.Pole];
            var pts = Lines.DropPath(Drop, b.Ground).Select(q => b.Local(q.X, q.Y, q.Z)).ToList();
            bool sleek = b.World.Profile.Before == TechLevel.High;
            b.Cable(pts, sleek ? 0.022f : 0.012f, sleek ? Conduit : WireDark);
            // The bracket on the pole, and the fixing on the wall where the wire still holds.
            if (!p.Fallen)
            {
                var a = p.DropAnchor(Drop.Fixing.X, Drop.Fixing.Z);
                b.Box(b.Local(a.X, a.Y + 0.06f, a.Z), NV.UnitX * 0.04f, NV.UnitY * 0.08f, NV.UnitZ * 0.04f, Insulator, DecoSurface.Matte, collide: false);
            }
            if (Drop.State is DropState.Strung or DropState.FromHouse)
                b.Box(b.Local(Drop.Fixing.X, Drop.Fixing.Y, Drop.Fixing.Z), NV.UnitX * 0.06f, NV.UnitY * 0.06f, NV.UnitZ * 0.06f, Insulator, DecoSurface.Matte, collide: false);
        }
    }

    /// <summary>A wire: strung with its sag between two standing poles, or hanging from the one that holds it down to the ground.</summary>
    sealed class WirePiece : Piece
    {
        public PowerLines Lines;
        public PowerWire Wire;

        /// <summary>As far as its far pole.</summary>
        public override double Far(PlanetWorld world)
        {
            double dx = Mathx.WrapDelta(Lines.Poles[Wire.B].X - X, world.Width), dz = Mathx.WrapDelta(Lines.Poles[Wire.B].Z - Z, world.Height);
            return Math.Sqrt(dx * dx + dz * dz) + 12;
        }

        public override void Emit(TileBuilder b)
        {
            bool pylon = Lines.Poles[Wire.A].Pylon, sleek = !pylon && b.World.Profile.Before == TechLevel.High;
            // A high world's street lines are sheathed conduit, pale and thick; the rest bare dark wire.
            float radius = pylon ? 0.04f : sleek ? 0.045f : 0.022f;
            var pts = Lines.Path(Wire, b.Ground).Select(p => b.Local(p.X, p.Y, p.Z)).ToList();
            b.Cable(pts, radius, sleek ? Conduit : WireDark);
        }
    }

    // ---- railways ----------------------------------------------------------------------------------

    /// <summary>One 4 m stretch of railway: sleepers on the ballast and two rails (a few sleepers gone on a long-neglected line).</summary>
    sealed class Track : Piece
    {
        public InfraRoute Route;
        public int K;

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Route;
            NV a = b.Local(r.X[K], r.Y[K], r.Z[K]), c = b.Local(r.X[K + 1], r.Y[K + 1], r.Z[K + 1]);
            NV along = c - a;
            float len = along.Length();
            if (len < 1e-3f) return;
            NV dir = along / len, side = NV.Normalize(new NV(-dir.Z, 0, dir.X));
            bool concrete = r.Tech != TechLevel.Low;
            for (int i = 0; i < 6; i++)
            {
                ulong h = Hash.Of((ulong)r.Id * 104729UL + (ulong)(K * 6 + i), 0x51EE);
                if (r.Wear > 0.6f && h % 9 == 0) continue;
                NV p = a + dir * (len * (i + 0.5f) / 6f) + NV.UnitY * 0.12f;
                b.Box(p, dir * 0.13f, NV.UnitY * 0.09f, side * 1.3f, concrete ? SleeperConcrete : Sleeper, DecoSurface.Matte, collide: false);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                NV off = side * (s * 0.72f) + NV.UnitY * 0.28f;
                b.Box((a + c) * 0.5f + off, dir * (len * 0.5f + 0.02f), NV.UnitY * 0.08f, side * 0.04f, Rail, DecoSurface.Metal, collide: false);
            }
        }
    }

    /// <summary>The end of a line: the track stops at a buffer, beside a platform with a roof over part of it. All of it stands in the ground.</summary>
    sealed class Station : Piece
    {
        public InfraRoute Route;
        public bool AtStart;

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Route;
            int k = AtStart ? 0 : r.Count - 1, step = AtStart ? 1 : -1, far = Math.Clamp(k + step * 12, 0, r.Count - 1);
            NV a = b.Local(r.X[k], r.Y[k], r.Z[k]), c = b.Local(r.X[far], r.Y[far], r.Z[far]);
            NV along = new(c.X - a.X, 0, c.Z - a.Z);
            float length = along.Length();
            if (length < 1f) return;
            NV dir = along / length, side = new(-dir.Z, 0, dir.X);
            DecoRgb body = r.Tech == TechLevel.Low ? Timber : r.Tech == TechLevel.Mid ? Concrete : Composite, dark = r.Tech == TechLevel.Low ? TimberDark : ConcreteDark;
            float deck = (r.Y[k] + r.Y[far]) * 0.5f;
            // Buffers across the end of the track.
            b.Box(a + NV.UnitY * 0.45f, dir * 0.3f, NV.UnitY * 1.2f, side * 1.5f, dark, DecoSurface.Matte, collide: true);
            foreach (int s in new[] { -1, 1 })
            {
                // The platform beside the track on the one side, its back wall on the other way.
                if (s < 0) continue;
                NV mid = a + dir * (length * 0.5f) + side * (r.HalfWidth + 2.2f);
                float low = MathF.Min(deck, b.Ground(b.OriginX + mid.X, b.OriginZ + mid.Z)) - 1.5f, top = deck + 0.9f;
                mid.Y = (low + top) * 0.5f;
                b.Box(mid, dir * (length * 0.5f), NV.UnitY * ((top - low) * 0.5f), side * 2.2f, body, DecoSurface.Matte, collide: true);
                // The shelter: posts on the platform, and a roof on them.
                NV foot = new(mid.X, top, mid.Z);
                foreach (float along2 in new[] { -9f, -3f, 3f, 9f })
                    foreach (float across in new[] { -1.6f, 1.6f })
                        b.Box(foot + dir * along2 + side * across + NV.UnitY * 1.5f, dir * 0.12f, NV.UnitY * 1.5f, side * 0.12f, dark, DecoSurface.Matte, collide: true);
                b.Box(foot + NV.UnitY * 3.1f, dir * 10.5f, NV.UnitY * 0.12f, side * 2.3f, body, DecoSurface.Matte, collide: true);
            }
        }
    }

    /// <summary>A maglev's guideway: a beam high on pylons over everything between its stations.</summary>
    sealed class Guideway : Piece
    {
        public InfraRoute Route;
        public int K;

        public override void Emit(TileBuilder b)
        {
            InfraRoute r = Route;
            bool raised = r.Span[K] == RoadSpan.Bridge;
            float lift = raised ? 7f : 0.8f;
            NV a = b.Local(r.X[K], r.Y[K] + lift, r.Z[K]), c = b.Local(r.X[K + 1], r.Y[K + 1] + lift, r.Z[K + 1]);
            NV along = c - a;
            float len = along.Length();
            if (len < 1e-3f) return;
            NV dir = along / len, side = NV.Normalize(new NV(-dir.Z, 0, dir.X));
            b.Box((a + c) * 0.5f, dir * (len * 0.5f + 0.03f), NV.UnitY * 0.8f, side * 1.3f, Composite, DecoSurface.Matte, collide: true);
            if (raised && K % 6 == 0)
            {
                float ground = b.Ground(r.X[K], r.Z[K]);
                float h = a.Y - 0.8f - ground + 1f;
                if (h > 0.5f) b.Box(new NV(a.X, ground - 1f + h * 0.5f, a.Z), dir * 0.9f, NV.UnitY * (h * 0.5f), side * 0.9f, Composite, DecoSurface.Matte, collide: true);
            }
        }
    }
}

/// <summary>A tile's mesh data and collision triangles, built on a worker, in the tile's own frame (its corner at the origin).</summary>
public sealed partial class TileBuilder
{
    public readonly PlanetWorld World;
    public readonly double OriginX, OriginZ;
    public readonly DecoMeshData Mesh = new();
    public readonly List<Vector3> Collision = new();
    /// <summary>Godot nodes a piece wants added as they are (deco placements and the like): made on the main thread.</summary>
    public readonly List<Func<Node3D>> Extra = new();

    /// <summary>What the faces being added now go with (a tell's id: it can be broken away), or 0 for the tile's own <see cref="Collision"/>.</summary>
    public long Part;
    /// <summary>Collision faces that go with something that can be taken away, by its id (tile's frame).</summary>
    public readonly Dictionary<long, List<Vector3>> PartFaces = new();
    /// <summary>Block chunks' collision, each where its blocks stand (tile's frame).</summary>
    public readonly List<(Vector3 At, PoiGenerator.Gen.ChunkMesh Chunk)> BlockSolids = new();
    /// <summary>Wrecked vehicles, each a body of its own (the tool takes them apart): its id, site and place in the plan, its look and mesh (its boxes collide), and where it stands (tile's frame).</summary>
    public readonly List<(long Id, WreckSite Site, int Index, GalHack.Deco.DecoLook Look, GalHack.Deco.DecoMeshData Mesh, Transform3D At)> Wrecks = new();

    /// <summary>The list faces go into now (<see cref="Part"/>).</summary>
    List<Vector3> Faces => Part == 0 ? Collision : PartFaces.TryGetValue(Part, out var held) ? held : PartFaces[Part] = new List<Vector3>();
    /// <summary>The tile's ore tells, on their own: a broken one takes its rock and collider with it, and the rest of the tile stands.</summary>
    public TileBuilder Breakables;
    public bool HasContent => Mesh.Triangles > 0;

    /// <summary>What has been taken away is put in all the same: a piece measured, not drawn (<see cref="InfraLayer.Piece.Stands"/>).</summary>
    public bool Whole;

    /// <summary>Whether something of this id has been taken away, and is left out.</summary>
    public bool Gone(long id) => !Whole && World.Felled.Contains(id);

    /// <summary>Every corner of what it draws and of what it makes solid (its own frame).</summary>
    public IEnumerable<Vector3> Points() => Collision.Concat(PartFaces.Values.SelectMany(f => f))
        .Concat(Mesh.Surfaces.SelectMany(s => s.Positions).Select(v => new Vector3(v.X, v.Y, v.Z)))
        .Concat(BlockSolids.SelectMany(s => Enumerable.Range(0, s.Chunk.Collision.Count / 3).Select(i => s.At + new Vector3(s.Chunk.Collision[i * 3], s.Chunk.Collision[i * 3 + 1], s.Chunk.Collision[i * 3 + 2]))))
        .Concat(Wrecks.SelectMany(w => w.Mesh.Surfaces.SelectMany(s => s.Positions).Select(v => w.At * new Vector3(v.X, v.Y, v.Z))))
        .Concat(Breakables?.Points() ?? Enumerable.Empty<Vector3>());

    /// <summary>
    /// What the tile lays on what (markings on roads, plates on pads, a tell's rocks on each other) cut into it, its tells' too, and
    /// what of it lies on the ground as drawn cut away, merged with the ground: no two faces fight.
    /// </summary>
    public TileBuilder Cut()
    {
        DecoCut.Apply(Mesh, floor: false, ground: GroundUnder(Mesh.AllTriangles()));
        Breakables?.Cut();
        return this;
    }

    /// <summary>How far off the ground's height a face may lie and still be looked for on the ground as drawn (m): the drawn ground strays from the height's rule a little between its cells.</summary>
    const float NearGround = 0.5f;

    /// <summary>The ground as drawn (<see cref="GroundIn"/>) under those of the faces given (the tile's frame) that come near it.</summary>
    public List<GalHack.Geometry.Coplanar.Face> GroundUnder(IEnumerable<(NV A, NV B, NV C)> faces)
    {
        var heights = new Dictionary<(int, int), float>();
        var boxes = new List<(NV Lo, NV Hi)>();
        foreach (var (a, b, c) in faces)
        {
            // Only what faces up, as the ground does, can lie on it (a deco face winds counter-clockwise seen from outside):
            // a piece's undersides rest on it, unseen.
            if (NV.Cross(b - a, c - a).Y <= 0f) continue;
            NV lo = NV.Min(a, NV.Min(b, c)), hi = NV.Max(a, NV.Max(b, c)), mid = (a + b + c) / 3f;
            var cell = ((int)MathF.Floor(mid.X), (int)MathF.Floor(mid.Z));
            if (!heights.TryGetValue(cell, out float g)) heights[cell] = g = Ground(OriginX + cell.Item1 + 0.5, OriginZ + cell.Item2 + 0.5);
            if (lo.Y <= g + NearGround && hi.Y >= g - NearGround) boxes.Add((lo, hi));
        }
        return GroundIn(boxes);
    }

    /// <summary>
    /// The ground as the streamer draws it (<see cref="Terrain.VoxelMeshing.Undug"/>) within the cut's reach of any of these boxes
    /// (the tile's frame), in the tile's frame and facing as drawn: what is set on the ground is cut against its floor.
    /// </summary>
    public List<GalHack.Geometry.Coplanar.Face> GroundIn(IEnumerable<(NV Lo, NV Hi)> boxes)
    {
        const int S = TerrainDigging.Terrain.ChunkStore.Size;
        var near = new Dictionary<TerrainDigging.Terrain.Int3, List<(NV Lo, NV Hi)>>();
        foreach (var (lo, hi) in boxes)
            // A chunk draws the ground half a cell past its own cells (its corners are the cells' middles): a cell further, to be sure.
            for (int cy = FloorDiv((int)MathF.Floor(lo.Y) - 1, S); cy <= FloorDiv((int)MathF.Floor(hi.Y) + 1, S); cy++)
                for (int cz = FloorDiv((int)Math.Floor(OriginZ + lo.Z) - 1, S); cz <= FloorDiv((int)Math.Floor(OriginZ + hi.Z) + 1, S); cz++)
                    for (int cx = FloorDiv((int)Math.Floor(OriginX + lo.X) - 1, S); cx <= FloorDiv((int)Math.Floor(OriginX + hi.X) + 1, S); cx++)
                    {
                        var key = new TerrainDigging.Terrain.Int3(cx, cy, cz);
                        if (!near.TryGetValue(key, out var inChunk)) near[key] = inChunk = new();
                        inChunk.Add((lo, hi));
                    }
        var ground = new List<GalHack.Geometry.Coplanar.Face>();
        const float M = GalHack.Geometry.Coplanar.Laid;
        var from = new NV((float)OriginX, 0f, (float)OriginZ);
        foreach (var (chunk, inChunk) in near)
        {
            TerrainDigging.Terrain.ChunkMesh m = Terrain.VoxelMeshing.Undug(World.Terrain.Store.Base.Source, chunk);
            for (int i = 0; i + 2 < m.Indices.Length; i += 3)
            {
                NV a = m.Positions[m.Indices[i]] - from, b = m.Positions[m.Indices[i + 1]] - from, c = m.Positions[m.Indices[i + 2]] - from;
                NV lo = NV.Min(a, NV.Min(b, c)), hi = NV.Max(a, NV.Max(b, c));
                foreach (var (blo, bhi) in inChunk)
                {
                    if (lo.X > bhi.X + M || hi.X < blo.X - M || lo.Y > bhi.Y + M || hi.Y < blo.Y - M || lo.Z > bhi.Z + M || hi.Z < blo.Z - M) continue;
                    ground.Add(new(a, b, c, m.Normals[m.Indices[i]] + m.Normals[m.Indices[i + 1]] + m.Normals[m.Indices[i + 2]], -1, -1));
                    break;
                }
            }
        }
        return ground;
    }

    static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;

    public TileBuilder(PlanetWorld world, double ox, double oz)
    {
        World = world;
        OriginX = ox;
        OriginZ = oz;
    }

    /// <summary>A world point (any copy) in the tile's frame, the short way round the seams.</summary>
    public NV Local(double x, float y, double z) =>
        new((float)Mathx.WrapDelta(x - OriginX, World.Width), y, (float)Mathx.WrapDelta(z - OriginZ, World.Height));

    /// <summary>The ground's height at a world point (stamps applied: what the player walks on, before digging).</summary>
    public float Ground(double x, double z) => World.Source.SurfaceHeight(Mathx.WrapX(x, World.Width), Mathx.Wrap(z, World.Height));

    /// <summary>A box from its centre and three half-axes (any orientation), with its faces wound outward.</summary>
    public void Box(NV centre, NV ax, NV ay, NV az, DecoRgb color, DecoSurface surface, bool collide)
    {
        Span<NV> v = stackalloc NV[8];
        for (int i = 0; i < 8; i++)
            v[i] = centre + ((i & 1) != 0 ? ax : -ax) + ((i & 2) != 0 ? ay : -ay) + ((i & 4) != 0 ? az : -az);
        ReadOnlySpan<int> faces = stackalloc int[] { 0, 2, 6, 4, 1, 5, 7, 3, 0, 4, 5, 1, 2, 3, 7, 6, 0, 1, 3, 2, 4, 6, 7, 5 };
        for (int f = 0; f < 6; f++)
        {
            NV p0 = v[faces[f * 4]], p1 = v[faces[f * 4 + 1]], p2 = v[faces[f * 4 + 2]], p3 = v[faces[f * 4 + 3]];
            Quad(p0, p1, p2, p3, color, surface, 1f, centre, collide);
        }
    }

    /// <summary>
    /// A flat slab laid on the ground, bending with it: a grid of points each on the ground under it, its
    /// top a thickness above and its edges down into the ground, solid on top.
    /// </summary>
    public void Drape(NV centre, NV along, NV across, float thick, DecoRgb color, DecoSurface surface)
    {
        int nx = Math.Clamp((int)MathF.Ceiling(along.Length()), 1, 8), nz = Math.Clamp((int)MathF.Ceiling(across.Length()), 1, 8);
        NV Top(int i, int j)
        {
            NV p = centre + along * (2f * i / nx - 1f) + across * (2f * j / nz - 1f);
            p.Y = Ground(OriginX + p.X, OriginZ + p.Z) + thick * 0.5f;
            return p;
        }
        for (int j = 0; j < nz; j++)
        for (int i = 0; i < nx; i++)
            Quad(Top(i, j), Top(i + 1, j), Top(i + 1, j + 1), Top(i, j + 1), color, surface, collide: true);
        void Edge(NV p, NV q)
        {
            NV m = (p + q) * 0.5f;
            Quad(p, q, q - NV.UnitY * (thick + 0.3f), p - NV.UnitY * (thick + 0.3f), color, surface, 1f, new NV(centre.X, m.Y, centre.Z));
        }
        for (int i = 0; i < nx; i++) { Edge(Top(i, 0), Top(i + 1, 0)); Edge(Top(i, nz), Top(i + 1, nz)); }
        for (int j = 0; j < nz; j++) { Edge(Top(0, j), Top(0, j + 1)); Edge(Top(nx, j), Top(nx, j + 1)); }
    }

    /// <summary>A cable along a polyline (drawn as thin tubes), in the tile's frame.</summary>
    public void Cable(List<NV> pts, float radius, DecoRgb color)
    {
        foreach (DecoPart part in DecoCables.Tubes(pts, radius, DecoSlot.Dark))
            DecoEmit.Part(Mesh, part, (_, _, _) => color, _ => DecoSurface.Matte);
    }

    /// <summary>A round column standing on a point: a prism of <paramref name="sides"/> flats (each a quad, drawn and collided as built), capped on top.</summary>
    public void Column(NV foot, float radius, float height, DecoRgb color, DecoSurface surface, bool collide, int sides = 16)
    {
        if (height <= 0.05f) return;
        NV top = foot + NV.UnitY * height;
        NV P(int i, float y) { float t = MathF.Tau * i / sides; return new NV(foot.X + MathF.Cos(t) * radius, y, foot.Z + MathF.Sin(t) * radius); }
        for (int i = 0; i < sides; i++)
        {
            NV a0 = P(i, foot.Y), a1 = P(i + 1, foot.Y), b1 = P(i + 1, top.Y), b0 = P(i, top.Y);
            Quad(a0, a1, b1, b0, color, surface, 1f, new NV(foot.X, (foot.Y + top.Y) * 0.5f, foot.Z), collide);
            Mesh.AddTriangle(surface, top, b1, b0, color, Coat(color, surface, 1f));
        }
    }

    /// <summary>Timber and composite the tile's own pieces are built of; the rest of the matte is concrete and stone.</summary>
    static readonly HashSet<DecoRgb> Woods = new() { InfraLayer.Timber, InfraLayer.TimberDark, InfraLayer.Sleeper, InfraLayer.PoleWood },
        Composites = new() { InfraLayer.Composite, InfraLayer.PoleComposite, InfraLayer.Insulator, InfraLayer.Conduit };

    /// <summary>
    /// What a tile piece's opaque face is drawn as (<see cref="DecoFinishes.Code"/>): steel on metal, then by what it is built of,
    /// weathered; a given alpha under 1 (glass's clarity, a code already made) is kept.
    /// </summary>
    static float Coat(DecoRgb color, DecoSurface surface, float alpha)
    {
        if (alpha < 1f || surface is not (DecoSurface.Matte or DecoSurface.Metal)) return alpha;
        DecoFinish f = surface == DecoSurface.Metal ? DecoFinish.Steel : Woods.Contains(color) ? DecoFinish.Wood : Composites.Contains(color) ? DecoFinish.Plastic : DecoFinish.Stone;
        return DecoFinishes.Code(f, 3, false);
    }

    /// <summary>A box of collision only (its faces into the tile's collision, nothing drawn).</summary>
    public void CollisionBox(NV centre, NV ax, NV ay, NV az)
    {
        Span<NV> v = stackalloc NV[8];
        for (int i = 0; i < 8; i++)
            v[i] = centre + ((i & 1) != 0 ? ax : -ax) + ((i & 2) != 0 ? ay : -ay) + ((i & 4) != 0 ? az : -az);
        ReadOnlySpan<int> faces = stackalloc int[] { 0, 2, 6, 4, 1, 5, 7, 3, 0, 4, 5, 1, 2, 3, 7, 6, 0, 1, 3, 2, 4, 6, 7, 5 };
        for (int f = 0; f < 6; f++)
            foreach (int k in new[] { 0, 1, 2, 0, 2, 3 })
            {
                NV p = v[faces[f * 4 + k]];
                Faces.Add(new Vector3(p.X, p.Y, p.Z));
            }
    }

    /// <summary>A thin square beam between two points.</summary>
    public void Beam(NV from, NV to, float half, DecoRgb color, bool collide = false)
    {
        NV d = to - from;
        float len = d.Length();
        if (len < 1e-3f) return;
        NV y = d / len;
        NV helper = MathF.Abs(y.Y) < 0.95f ? NV.UnitY : NV.UnitX;
        NV x = NV.Normalize(NV.Cross(helper, y)), z = NV.Cross(x, y);
        Box((from + to) * 0.5f, y * (len * 0.5f), x * half, z * half, color, DecoSurface.Matte, collide);
    }

    /// <summary>A quad (two triangles), wound to face away from <paramref name="inside"/> when given.</summary>
    public void Quad(NV a, NV b, NV c, NV d, DecoRgb color, DecoSurface surface, float alpha = 1f, NV? inside = null, bool collide = false)
    {
        NV n = NV.Cross(b - a, c - a);
        if (inside is NV o && NV.Dot(n, (a + c) * 0.5f - o) < 0) (b, d) = (d, b);
        else if (inside == null && n.Y < 0) (b, d) = (d, b);
        alpha = Coat(color, surface, alpha);
        Mesh.AddTriangle(surface, a, b, c, color, alpha);
        Mesh.AddTriangle(surface, a, c, d, color, alpha);
        if (!collide) return;
        // Godot's collision faces wind the other way round from the deco mesh (it swaps them for drawing).
        foreach (NV p in new[] { a, c, b, a, d, c }) Faces.Add(new Vector3(p.X, p.Y, p.Z));
    }

    /// <summary>
    /// Block meshes as a node of their own: one mesh for the whole structure, a draw a material (a mesh a chunk was a
    /// draw a chunk and material, and the roads' ruins were most of what the renderer had to draw), its arrays merged
    /// here off the main thread and handed over a material to a step there; their colliders a chunk each in <see cref="BlockSolids"/>.
    /// </summary>
    public void Blocks(string name, Vector3 at, List<PoiGenerator.Gen.ChunkMesh> meshes, Func<Godot.Material[]> materials)
    {
        Node3D node = null;
        ArrayMesh mesh = null;
        PoiGenerator.MeshBuild.Surface[] surfaces = PoiGenerator.MeshBuild.Merge(meshes);
        Extra.Add(() =>
        {
            node = new Node3D { Name = name, Position = at };
            node.AddChild(new MeshInstance3D { Name = "Blocks", Mesh = mesh = new ArrayMesh() });
            return node;
        });
        for (int s = 0; s < surfaces.Length; s++)
        {
            if (surfaces[s] == null) continue;
            int k = s;
            Extra.Add(() =>
            {
                PoiGenerator.MeshBuild.AddSurface(mesh, surfaces[k], materials()[k]);
                return null;
            });
        }
        foreach (PoiGenerator.Gen.ChunkMesh chunk in meshes)
            if (chunk.Collision.Count > 0) BlockSolids.Add((at, chunk));
    }

    /// <summary>The tile's nodes as steps for the main thread: its mesh, then each extra. A step may return nothing (it added to a node of its own). Drawing only: its solids arrive on the world's ticks.</summary>
    public Queue<Func<Node3D>> Steps()
    {
        var steps = new Queue<Func<Node3D>>();
        if (Mesh.Triangles > 0) steps.Enqueue(() => new MeshInstance3D { Mesh = DecoGodot.ToMesh(Mesh), Name = "Mesh" });
        if (Breakables is { HasContent: true }) steps.Enqueue(() => Breakables.ToNode("Breakables"));
        foreach (var make in Extra) steps.Enqueue(make);
        return steps;
    }

    /// <summary>The whole tile's drawing as one node at once (screenshots and tests).</summary>
    public Node3D ToNode(string name)
    {
        var node = new Node3D { Name = name };
        foreach (var make in Steps())
            if (make() is Node3D part && part.GetParent() == null) node.AddChild(part);
        return node;
    }
}
