using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PlanetSurface.Infra;
using PoiGenerator.Gen;
using Slice.Surface;
using Wildlife;
using PInt3 = PoiGenerator.Gen.Int3;
using WNav = Wildlife.NavGrid;
using WTerrain = Wildlife.Terrain;

namespace Slice.Places;

/// <summary>
/// What lives under its world's towns: their sewers, drains and galleries, each underground surveyed once on a worker when a sleeper on
/// the world first comes within the spawn distance of it, and filled cell by cell (<see cref="IncidentalFauna"/>) as a sleeper comes within
/// the spawn distance of the cell, in sims anchored where the cell
/// is, so a creature keeps to its tunnel for the whole game. A cell's sim stands (is drawn and stepped) only while a sleeper is within
/// reach, and at most three stand at once on the world.
/// </summary>
public partial class Underworld : Node3D
{
    public SurfaceZone Zone;
    PlaceFauna.Deep Deep => Zone.Places.Fauna;

    /// <summary>The undergrounds it serves: its own world's.</summary>
    public IReadOnlyList<UnderTown> Undergrounds => Zone.Planet.Undergrounds;

    sealed class Spot
    {
        public Vector3I Anchor;
        public WildSim Sim;
        public DeepSite Site;
        public ISolidSpace Space;
        /// <summary>Its fill on a worker, taken on its tick (null once taken).</summary>
        public TickJob<(WildSim Sim, List<IncidentalFauna.Made> Made)> Filling;
        public List<IncidentalFauna.Made> Made = new();
    }

    /// <summary>One underground: its open air and cells, surveyed once on a worker (none till a sleeper comes near it), and its cells filled so far.</summary>
    sealed class Network
    {
        public UnderBuilt Built;
        /// <summary>Its middle, and how far its corners lie from it.</summary>
        public Vector3 Middle;
        public float Reach;
        /// <summary>A sleeper is within the spawn distance of it, this look.</summary>
        public bool Near;
        /// <summary>Its survey on a worker, taken on its tick (null once taken), and what it found then.</summary>
        public TickJob<(HashSet<PInt3> Air, List<(int X, int Z)> Cells)> Survey;
        public (HashSet<PInt3> Air, List<(int X, int Z)> Cells)? Surveyed;
        public readonly Dictionary<(int, int), Spot> Spots = new();
    }

    List<Network> _networks;
    double _timer;

    const int MostStanding = 3;

    /// <summary>Ticks from a survey or a cell's fill asked for on a worker to the tick it is taken (the next look): on the world's tick, never when the worker is done (T1.11).</summary>
    const int Lead = 60;

    /// <summary>Everyone filled so far, with the role they were put down for (tests).</summary>
    public IEnumerable<IncidentalFauna.Made> All => Spots.SelectMany(s => s.Made);

    public int Standing => Spots.Count(s => s.Site != null);

    /// <summary>Whether an underground's survey has been started: once a sleeper came within the spawn distance of it (tests).</summary>
    public bool Surveyed(UnderBuilt built) => _networks?.Any(n => n.Built == built && (n.Survey != null || n.Surveyed != null)) == true;

    IEnumerable<Spot> Spots => _networks?.SelectMany(n => n.Spots.Values) ?? Enumerable.Empty<Spot>();

    /// <summary>The longest one look over the networks took on the main thread, ms, and that look's parts (tests).</summary>
    public double WorstMs { get; private set; }
    public string WorstSplit { get; private set; } = "";

    // The look's parts so far, ms: starting a cell's fill, standing a sim up.
    double _startMs, _raiseMs;

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn) return;
        _timer -= delta;
        if (_timer > 0) return;
        _timer = 1.0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int gcs = GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2);
        (_startMs, _raiseMs) = (0, 0);
        Look();
        double ms = clock.Elapsed.TotalMilliseconds;
        if (ms <= WorstMs) return;
        WorstMs = ms;
        WorstSplit = $"scan {ms - _startMs - _raiseMs:F2}, start {_startMs:F2}, raise {_raiseMs:F2} ms; {GC.CollectionCount(0) + GC.CollectionCount(1) + GC.CollectionCount(2) - gcs} collections; {Spots.Count()} cells filled";
    }

    void Look()
    {
        _networks ??= Undergrounds.Select(u => new Network
        {
            Built = u.Built,
            Middle = new Vector3((u.Built.Min.X + u.Built.Max.X + 1) * 0.5f, (u.Built.Min.Y + u.Built.Max.Y + 1) * 0.5f, (u.Built.Min.Z + u.Built.Max.Z + 1) * 0.5f),
            Reach = new Vector3(u.Built.Max.X - u.Built.Min.X + 1, u.Built.Max.Y - u.Built.Min.Y + 1, u.Built.Max.Z - u.Built.Min.Z + 1).Length() * 0.5f,
        }).ToList();
        // Nearer than the spawn distance a cell fills and its sim stands; past it and the wildlife's own drop margin, it is let go.
        float stand = Zone.Settings.SpawnDistance, free = stand + WildlifePatch.DropMargin;
        IReadOnlyList<Slice.Player.Sleeper> on = Zone.Game.Worlds.SleepersOn(Zone);
        // An underground is surveyed once a sleeper first comes within the spawn distance of it, and only its cells are looked over while one is.
        // An underground whose survey threw is reported, and left empty.
        foreach (Network n in _networks.ToList())
        {
            n.Near = PlaceFauna.Nearest(Zone.Planet, n.Middle, on).D - n.Reach < stand;
            if (n.Near && n.Survey == null && n.Surveyed == null)
            {
                UnderBuilt built = n.Built;
                n.Survey = Zone.Later(_ => { var air = IncidentalFauna.OpenAir(built); return (air, IncidentalFauna.Cells(built, air).ToList()); }, Lead, "an underground's survey");
            }
            if (n.Survey == null || !n.Survey.Taken(Zone.Tick)) continue;
            if (n.Survey.Task.IsFaulted)
            {
                Zone.Fault("surveying an underground", n.Survey.Task.Exception);
                _networks.Remove(n);
            }
            else n.Surveyed = n.Survey.Task.Result;
            n.Survey = null;
        }
        // At most one sim stood up a look: its bodies are built on the main thread.
        int standing = Standing;
        bool raised = false;
        foreach (Spot spot in Spots)
        {
            if (spot.Filling?.Taken(Zone.Tick) == true)
            {
                if (spot.Filling.Task.IsFaulted) Zone.Fault("filling an underground's cell", spot.Filling.Task.Exception);
                else (spot.Sim, spot.Made) = spot.Filling.Task.Result;
                spot.Filling = null;
            }
            var (at, d) = PlaceFauna.Nearest(Zone.Planet, Canon(spot.Anchor), on);
            if (spot.Site != null && d > free) { spot.Site.Release(); spot.Site = null; standing--; }
            else if (!raised && spot.Site == null && spot.Sim != null && d < stand && standing < MostStanding && spot.Made.Count > 0) { long t = System.Diagnostics.Stopwatch.GetTimestamp(); Raise(spot, at); _raiseMs += System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds; standing++; raised = true; }
            else if (spot.Site != null) spot.Site.Position = at;
        }
        if (Spots.Any(s => s.Filling != null)) return;
        // The cell nearest a sleeper that is within reach and not yet filled, of any underground surveyed.
        (Network, (int, int))? next = null;
        float best = stand;
        foreach (Network n in _networks)
        {
            if (!n.Near || n.Surveyed is not { } surveyed) continue;
            foreach (var key in surveyed.Cells)
            {
                if (n.Spots.ContainsKey(key)) continue;
                float d = PlaceFauna.Nearest(Zone.Planet, Canon(AnchorOf(n.Built, key)), on).D;
                if (d < best) { best = d; next = (n, key); }
            }
        }
        if (next is not { } pick) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Start(pick.Item1, pick.Item2);
        _startMs += System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    }

    static Vector3 Canon(Vector3I a) => new(a.X, a.Y, a.Z);

    static Vector3I AnchorOf(UnderBuilt built, (int X, int Z) key)
    {
        int y = (built.Min.Y + built.Max.Y) / 2;
        return new Vector3I(key.X * IncidentalFauna.Cell + IncidentalFauna.Cell / 2, y, key.Z * IncidentalFauna.Cell + IncidentalFauna.Cell / 2);
    }

    void Start(Network net, (int X, int Z) key)
    {
        var planet = Zone.Planet;
        UnderBuilt b = net.Built;
        Vector3I anchor = AnchorOf(b, key);
        var spot = new Spot { Anchor = anchor, Space = IncidentalFauna.Space(b, anchor) };
        float Height(float x, float z) => planet.Terrain.Natural(anchor.X + x, anchor.Z + z) - anchor.Y;
        net.Spots[key] = spot;
        float time = Zone.Wildlife.Time;
        PlaceFauna.Deep deep = Deep;
        Func<Vector3, bool> unseen = PlaceFauna.Fair(deep, deep.Seen, planet, Canon(anchor), spot.Space); // nothing put where anyone on the world would see it appear
        HashSet<PInt3> air = net.Surveyed.Value.Air;
        ulong seed = Zone.Planet.Spec.Seed ^ 0x5E3E;
        ISolidSpace space = spot.Space;
        spot.Filling = Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("underworld", () =>
        {
            // The sim and its ground are made here too: its terrain reads the planet at hundreds of points.
            var terrain = new WTerrain(Height, 40f);
            var sim = new WildSim(deep.Data, terrain, new WNav(terrain.HalfSize, 3f)) { Time = time, SpaceNav = deep.Paths, Made = deep.Made };
            List<IncidentalFauna.Made> made;
            lock (deep.Lock) made = IncidentalFauna.Fill(sim, b, air, space, anchor, key, deep, seed, unseen);
            return (sim, made);
        }), Lead, "an underground cell's fill");
    }

    void Raise(Spot spot, Vector3 at)
    {
        spot.Site = DeepSite.Create(Zone.Wildlife, spot.Sim, "Under");
        AddChild(spot.Site);
        spot.Site.GlobalPosition = at;
    }
}
