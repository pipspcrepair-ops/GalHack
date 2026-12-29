using System.Collections.Generic;
using GalHack.Physics.Engine;
using Godot;
using PlanetSurface.Terrain;
using Slice.Orbit;
using Slice.Player;
using Slice.Surface;

namespace Slice.Worlds;

/// <summary>
/// Interest points (ARCHITECTURE.md 2): what keeps a world in play, found again every tick in one fixed order, so no
/// registration is kept to leak. A connected sleeper's world is occupied: it runs. A cabin's chain runs out to the world it is
/// in (<see cref="Survivor.Zone"/>), and steps with it, to any depth. A crossing the local sleeper holds makes its destination
/// a point too: prepared (parked, only its drawing streaming) until a jump wakes it under the tunnel. Every other world in play
/// parks the same tick. NPC vessels are never points. Every world streams its collision round its own points, and under the whole hull of a
/// craft that reaches past them (<see cref="GroundOn"/>),
/// and draws only where a view will look: the drawn world, and the destinations of the local sleeper's held crossings (<see cref="Drawing"/>).
/// </summary>
public partial class WorldManager
{
    readonly HashSet<SurfaceZone> _running = new(), _prepared = new(), _held = new(), _woken = new(), _drawing = new();
    bool _stopped;

    public override void _Ready() => ProcessPhysicsPriority = -50; // before every world's tick, and the game's input (-20)

    public override void _PhysicsProcess(double delta)
    {
        Settle();
        FreeGone();
        Ledger?.Pump(); // the commit queue moves on: a snapshot landed is done with, the next wanted starts on its worker
    }

    /// <summary>
    /// The worlds' points found and each world in play set by them: running if one is on it or a woken destination, prepared if it
    /// is only a destination, else parked. Each tick, and at once when a crossing moves the local sleeper.
    /// </summary>
    public void Settle()
    {
        if (_stopped) return; // the game is quitting: every world stays parked
        _running.Clear();
        _prepared.Clear();
        _held.Clear();
        _woken.Clear();
        _drawing.Clear();
        if (Game.Phase == Slice.Game.Phase.Playing)
        {
            foreach (Sleeper s in Game.Sleepers)
                if (s.Connected) _running.Add(s.Body.Zone);
        }
        else if (_systems.Count > 0 && Home.First != null) (Game.Holding ? _prepared : _running).Add(Home.First); // the start's load: its preparation
        if (Game.Spaceflight != null) Game.Spaceflight.HeldCrossings(_held, _woken); // (none till the start is made)
        _running.UnionWith(_woken);
        foreach (SurfaceZone z in _held)
            if (!_running.Contains(z)) _prepared.Add(z);
        _drawing.UnionWith(_held);
        if (Game.Drawn != null) _drawing.Add(Game.Drawn);
        foreach (SystemInPlay system in _systems)
        {
            if (system.Orbits.Count == 0 && system.First != null) Set(system.First);
            foreach (OrbitZone o in system.Orbits)
            {
                Set(o);
                foreach (Celestial c in o.Bodies)
                    if (c.Surface != null) Set(c.Surface);
            }
        }
    }

    void Set(SurfaceZone z)
    {
        if (!z.IsInsideTree()) return; // made, not in play yet
        bool runs = _running.Contains(z);
        z.Prepared = !runs && _prepared.Contains(z);
        z.Drawing = _drawing.Contains(z);
        OwnWorld world = OwnWorld.Of(z);
        if (runs) world.Run();
        else if (!world.Parked)
        {
            world.Park();
            Keep(); // a world parks: its things' records as they are now go into the commit queue (ARCHITECTURE.md 4c)
        }
    }

    /// <summary>Whether a world has a point on it now: an occupant or a crossing's destination.</summary>
    public bool Held(SurfaceZone z) => _running.Contains(z) || _prepared.Contains(z);

    /// <summary>The worlds whose drawing streams (ARCHITECTURE.md rule 12): the drawn world, and each held crossing's destination. An undrawn world streams collision only.</summary>
    public IReadOnlyCollection<SurfaceZone> Drawing => _drawing;

    /// <summary>
    /// The frame's room for putting meshes in shared by the worlds that draw (ARCHITECTURE.md 2b: "the drawn world half its room and the
    /// other running worlds split the rest, for meshes only"): the drawn world all of it when it draws alone, else half, the
    /// destinations streamed ahead the rest between them (all of it when the drawn world streams no ground, as an orbit). Collision
    /// lands on each world's ticks, on no share of this.
    /// </summary>
    public void ShareUploads(double room)
    {
        int ahead = 0;
        foreach (SurfaceZone z in _drawing)
            if (z != Game.Drawn && z.Streamer != null) ahead++;
        double drawn = ahead == 0 ? room : Game.Drawn?.Streamer != null ? room * 0.5 : 0;
        foreach (SurfaceZone z in _drawing)
            if (z.Streamer != null) z.Streamer.UploadBudgetMs = z == Game.Drawn ? drawn : (room - drawn) / ahead;
    }

    readonly Dictionary<SurfaceZone, List<TerrainStreamer.Interest>> _pointsOn = new();
    readonly Dictionary<SurfaceZone, List<Sleeper>> _sleepersOn = new();

    /// <summary>
    /// The connected sleepers on a world (to any cabin depth), in the game's order: who its places, caves and underworld stand round and
    /// keep their spawns out of sight of. One list per world, filled again on each read, nothing allocated.
    /// </summary>
    public IReadOnlyList<Sleeper> SleepersOn(SurfaceZone z)
    {
        if (!_sleepersOn.TryGetValue(z, out List<Sleeper> on)) _sleepersOn[z] = on = new();
        on.Clear();
        foreach (Sleeper s in Game.Sleepers)
            if (s.Connected && s.Body.Zone == z) on.Add(s);
        return on;
    }

    readonly Dictionary<SurfaceZone, List<TerrainStreamer.Interest>> _groundOn = new();

    /// <summary>
    /// Where a world streams its collision, read on its own ticks: round its interest points (<see cref="PointsOn"/>), and under the
    /// whole hull of a craft or a wreck that stands partly in the ground they keep (<see cref="UnderHull"/>), so none comes down half on ground
    /// that is solid and half on ground that isn't. One list per world, filled again each time, nothing allocated.
    /// </summary>
    public IReadOnlyList<TerrainStreamer.Interest> GroundOn(SurfaceZone z)
    {
        if (!_groundOn.TryGetValue(z, out List<TerrainStreamer.Interest> ground)) _groundOn[z] = ground = new();
        ground.Clear();
        foreach (TerrainStreamer.Interest p in PointsOn(z)) ground.Add(p);
        int points = ground.Count;
        foreach (Vessels.Vessel v in z.Vessels) UnderHull(z, v, ground, points);
        return ground;
    }

    /// <summary>
    /// A craft's hull reaching past the ground the first <paramref name="points"/> keep, though partly in it: points of its own over the
    /// hull's outline as it is turned now, in length and width, none further from the next than leaves the ground between them whole, each
    /// streaming ahead at its own part's speed, turn and all. A parked one keeps its ground too, so whatever wakes it finds it in, and one a structure holds, as it may stand out over its edge. One no
    /// longer than the points' reach, as every small craft flown is, adds none; nor does one inside another. A wreck is held by the land's own heights till all the ground under it is in
    /// (<see cref="SurfaceZone.Held"/>), so it never needs it at once; while it still falls it asks for none, as the plants it comes down through would turn solid inside it and throw it up. Its ground in, a hull keeps it a column further off, so somebody going to and fro at the edge of it doesn't have it built again and again.
    /// </summary>
    static void UnderHull(SurfaceZone z, Vessels.Vessel v, List<TerrainStreamer.Interest> ground, int points)
    {
        GalHack.Physics.Body b = v.Body;
        bool wreck = b.Motion == GalHack.Physics.Motion.Free;
        if (v.Structure.Count == 0 || (wreck ? b.Frame != null : v.Controller == null)) return;
        var (lo, hi) = Construction.StructureArea.Outline(v);
        const float Column = TerrainStreamer.Interest.Apart * 0.5f;
        bool partly = false, near = false, asks = !wreck || b.Asleep;
        for (int i = 0; i < points; i++)
        {
            var (min, max) = ground[i].Kept;
            if (lo.X >= min.X && lo.Y >= min.Y && hi.X <= max.X && hi.Y <= max.Y) return;
            partly |= lo.X < max.X && lo.Y < max.Y && hi.X > min.X && hi.Y > min.Y;
            near |= lo.X < max.X + Column && lo.Y < max.Y + Column && hi.X > min.X - Column && hi.Y > min.Y - Column;
        }
        if (!(partly && asks) && !(near && z.Streamer.CollidesUnder(new Vector3(lo.X, 0f, lo.Y), new Vector3(hi.X, 0f, hi.Y)))) return;
        bool still = wreck || v.Controller.Frozen && GalHack.Physics.PhysicsWorld.AtRest(b);
        Vector2 size = hi - lo;
        int nx = Mathf.Max(1, Mathf.CeilToInt(size.X / TerrainStreamer.Interest.Apart)), nz = Mathf.Max(1, Mathf.CeilToInt(size.Y / TerrainStreamer.Interest.Apart));
        for (int iz = 0; iz < nz; iz++)
        for (int ix = 0; ix < nx; ix++)
        {
            Vector3 at = new(lo.X + size.X * (ix + 0.5f) / nx, b.WorldPosition.Y, lo.Y + size.Y * (iz + 0.5f) / nz);
            ground.Add(new TerrainStreamer.Interest(at, 1, b.WorldPointVelocity(at.ToNumerics()).ToGodot(), still));
        }
    }

    /// <summary>
    /// A world's interest points, read on its own ticks (ARCHITECTURE.md 2: "Collision streams around every interest
    /// point"): each connected sleeper in it (to any cabin depth), at what they ride, how it moves, and whether they are held still
    /// (before play, at a set-down till the ground round them is in, in a vessel landed and frozen); before play, the start's own point
    /// on the start world. One list per world, filled again each time, nothing allocated.
    /// </summary>
    public IReadOnlyList<TerrainStreamer.Interest> PointsOn(SurfaceZone z)
    {
        if (!_pointsOn.TryGetValue(z, out List<TerrainStreamer.Interest> points)) _pointsOn[z] = points = new();
        points.Clear();
        bool playing = Game.Phase == Slice.Game.Phase.Playing;
        foreach (Sleeper s in SleepersOn(z)) points.Add(PointOf(s, !playing));
        if (Game.Local == null && z == Home.First) points.Add(new TerrainStreamer.Interest(z.IsBuilt ? Game.Start : Vector3.Zero, TerrainStreamer.Interest.Columns, Still: true));
        return points;
    }

    /// <summary>A sleeper's body as a collision point: their feet, or the bike or vessel they ride (the streamer reaches ahead along its way), keyed by who they are (the start's own point is key 0).</summary>
    static TerrainStreamer.Interest PointOf(Sleeper s, bool waiting)
    {
        Survivor b = s.Body;
        Vector3 at = PointAt(b), moving = b.OnBike is Vehicles.HoverBike bike ? bike.Velocity : b.Seated is Vessels.Vessel v ? v.Body.WorldVelocity.ToGodot() : b.Body.WorldVelocity.ToGodot();
        bool still = waiting || b.HeldAt != null || b.Seated?.Controller?.Frozen == true;
        return new TerrainStreamer.Interest(at, TerrainStreamer.Interest.Columns, moving, still, (ulong)s.Id + 1);
    }

    /// <summary>Where a sleeper's body is as a point (zone frame): their feet, or the bike or vessel they ride.</summary>
    public static Vector3 PointAt(Survivor b) => b.OnBike is Vehicles.HoverBike bike ? bike.Position : b.Seated is Vessels.Vessel v ? v.Body.WorldPosition.ToGodot() : b.WorldFeet;
}
