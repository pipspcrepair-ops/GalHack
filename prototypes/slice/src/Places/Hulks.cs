using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PlanetSurface.Poi;
using PoiGenerator.Gen;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using PoiRoom = Wildlife.PoiRoom;
using Int3 = GalHack.Structures.Int3;
using Block = GalHack.Structures.Block;

namespace Slice.Places;

/// <summary>
/// The crashed capital ships on the planet, as real vessels. A hulk's place (poi-generator's CapitalHull) is laid
/// out round a vessel plan: the ground cut away where the hull lies in it, its ramps and its yard. When the sleeper
/// comes within reach, each piece of the plan is built of the player's own blocks (HullVessel: its rooms dressed and
/// lit, damaged as the place's state and the crash say) on a worker, then set down in the hollow as a coreless wreck,
/// pitched as it came down. Its containers hold the salvage. A core set into one claims it; fixed, it lifts off and
/// flies. Once every sleeper is well past that reach a wreck nobody has claimed is let go of again (<see cref="Hulks.Leave"/>): one still as its plan
/// made it is made the same when somebody comes back, one play has changed is kept as it stands in the ledger, as a world left whole keeps it, and stands
/// again from its record.
/// </summary>
public partial class Hulks : Node
{
    public SurfaceZone Zone;
    /// <summary>Its world's places: the points they stand round.</summary>
    PoiPlaces Places => Zone.Places;

    public override void _Ready()
    {
        if (Zone == null) throw new InvalidOperationException($"{Name} was made without its world");
    }

    /// <summary>How near a hulk's place the sleeper comes before its vessel is built and set down, m.</summary>
    public float Reach = 1500f;

    /// <summary>
    /// How much further than <see cref="Reach"/> every sleeper is before a crash site's wrecks are let go of, m: so one going to and fro over the edge of its reach
    /// doesn't have them built and freed each time.
    /// </summary>
    public float Room = 600f;

    /// <summary>
    /// How much further out than <see cref="Reach"/> the wrecks of a site let go of before are asked for, m, and the ticks they have (<see cref="BuildLead"/>): its plan is built anew and what
    /// changed is read, seconds for a big one, where the first time its place's creatures had the plan built long before. At full speed they stand as near as the first time.
    /// </summary>
    const float Sooner = 400f;
    const int AgainLead = 600;

    /// <summary>The sites let go of so far (the same in every player's game, as what is down is).</summary>
    readonly HashSet<PoiSite> _wasDown = new();

    /// <summary>Each crash site set down, with its vessels still lying there (one freed or flown off leaves its list).</summary>
    public readonly Dictionary<PoiSite, List<Vessel>> Down = new();

    /// <summary>How long the last set-down took on the main thread (its pieces built and their collision worked out on a worker before), ms.</summary>
    public double LastSetDownMs { get; private set; }

    /// <summary>How much of the time it had the worker took for it: over 1, and in play a tick would have waited.</summary>
    public double LastBuiltShare { get; private set; }

    /// <summary>A hulk's vessel was set down.</summary>
    public event Action<PoiSite, Vessel> Set;

    /// <summary>Crash sites whose hulk faulted as it was built (reported): left as they were.</summary>
    readonly HashSet<PoiSite> _faulted = new();

    /// <summary>A hulk's pieces as its plan makes them, and by their place in the plan those the ledger answers for, read whole.</summary>
    sealed record Built(List<HullVessel.Result> Pieces, Dictionary<int, Slice.Worlds.WorldManager.Remembered> Kept, Dictionary<int, List<Int3>> Since, double Ms = 0);

    /// <summary>
    /// All of a site's standing up that asks for every block, on a worker: its pieces as the plan makes them, beside them the reading of what the ledger kept of those changed since
    /// (<paramref name="reads"/>, on workers of their own), each that will stand readied, and the cells built onto a kept one since it came down.
    /// </summary>
    static Built Ahead(CapitalHull.HullPlan plan, PoiState state, ulong seed, Decor decor, Dictionary<int, System.Threading.Tasks.Task<Slice.Worlds.WorldManager.Remembered>> reads)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        List<HullVessel.Result> pieces = HullSpace.Of(plan, state, seed, decor).Take();
        var kept = reads.ToDictionary(r => r.Key, r => r.Value.GetAwaiter().GetResult());
        var since = new Dictionary<int, List<Int3>>();
        for (int i = 0; i < pieces.Count; i++)
        {
            HullVessel.Result r = pieces[i];
            if (kept.TryGetValue(i, out var was) && was.Craft != null) since[i] = BuiltSince(was.Craft, r);
            else if (was is not { Kept.Destroyed: true }) r.Ready = Readied.Of(r.Structure);
        }
        return new(pieces, kept, since, clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>The cells of a wreck its plan didn't make: built on by hand since it came down.</summary>
    static List<Int3> BuiltSince(Structure s, HullVessel.Result plan) => s.Cells().Select(c => c.Item1).Where(c => !plan.Stood.Contains(c)).ToList();

    /// <summary>Hulks being built off the main thread, by site, each set down on its tick (<see cref="BuildLead"/>).</summary>
    readonly Dictionary<PoiSite, TickJob<Built>> _building = new();

    /// <summary>Ticks from a hulk's vessel asked for on a worker to the tick it is set down: on the world's tick, never when the worker is done (T1.11).</summary>
    const int BuildLead = 240;

    /// <summary>Every how many of its world's ticks it looks for crash sites near to build (on <see cref="SurfaceZone.Tick"/>, never a count of its own).</summary>
    const int LookEvery = 30;

    /// <summary>Wrecks set down still being dressed, a few pieces a tick.</summary>
    readonly Queue<IEnumerator<int>> _dressing = new();

    /// <summary>A piece's own ID: its site's, and its place in the plan.</summary>
    ulong PieceId(PoiSite site, int piece) => Slice.Game.Seeds.Seed(Zone.Game.Worlds.WorldKeyOf(Zone), site.Id, Slice.Game.Roll.Wreck, piece);

    /// <summary>Every wreck set down is dressed (tests: now, all of it).</summary>
    public void DressAll()
    {
        while (_dressing.TryDequeue(out var steps)) while (steps.MoveNext()) { }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.PlacesIn) return;
        LiftClear();
        if (_dressing.TryPeek(out var dressing) && !dressing.MoveNext()) _dressing.Dequeue();
        foreach (var (site, job) in _building)
        {
            if (!job.Taken(Zone.Tick)) continue;
            _building.Remove(site);
            if (job.Task.IsFaulted)
            {
                Zone.Fault($"building the hulk at {site.Origin} (hull seed {site.Layout.Seed})", job.Task.Exception);
                _faulted.Add(site); // kept as it was: never set down, and not tried again
                return;
            }
            SetDown(site, job.Task.Result);
            return; // one a tick at most: each is tens of thousands of blocks
        }
        if (Zone.Tick % LookEvery != 0) return;
        Written(all: false);
        LeaveOne();
        foreach (PoiSite site in Zone.Planet.Pois)
        {
            if (site.Layout == null || Down.ContainsKey(site) || _building.ContainsKey(site) || _faulted.Contains(site) || CapitalHull.Of(site.Layout) == null) continue;
            bool again = _wasDown.Contains(site);
            if (HowFar(site) > Reach + (again ? Sooner : 0f)) continue;
            CapitalHull.HullPlan plan = CapitalHull.Of(site.Layout);
            PoiState state = site.State;
            ulong seed = site.Layout.Seed;
            Decor decor = Zone.Decor;
            Written(); // (let go of a moment ago, by one put down far off and back)
            var reads = Enumerable.Range(0, plan.Pieces.Count).Select(i => (Piece: i, Read: Zone.Game.Worlds.Reads(Zone, PieceId(site, i)))).Where(r => r.Read != null)
                .ToDictionary(r => r.Piece, r => Zone.Generation.Run(_ => GalHack.Testing.AllocMeter.Measure("hulks", r.Read)));
            _building[site] = Zone.Later(_ => GalHack.Testing.AllocMeter.Measure("hulks", () => Ahead(plan, state, seed, decor, reads)), again ? AgainLead : BuildLead, "a hulk's vessel");
        }
    }

    /// <summary>How far a crash site is from the sleeper nearest it, in plan, m.</summary>
    float HowFar(PoiSite site)
    {
        var o = new Vector3(site.Origin.X, site.Origin.Y, site.Origin.Z);
        Vector3 at = Places.NearestPoint(o);
        return new Vector2(o.X - at.X, o.Z - at.Z).Length();
    }

    // ---- Let go of, with nobody near -----------------------------------------------------------------------------

    /// <summary>The records of wrecks let go of, still being written on workers: no structure in play has them any more, so nothing changes them meanwhile.</summary>
    readonly List<System.Threading.Tasks.Task<GalHack.Persistence.SaveRecord>> _records = new();

    /// <summary>
    /// The records of wrecks let go of, put into the ledger as they are written. All of them now, waiting for the last, for whoever asks the ledger what there is
    /// (<see cref="Slice.Worlds.WorldManager.Holders"/>).
    /// </summary>
    internal void Written(bool all = true)
    {
        for (int i = _records.Count - 1; i >= 0; i--)
        {
            if (!all && !_records[i].IsCompleted) continue;
            Zone.Game.Worlds.Ledger?.Keep(_records[i].GetAwaiter().GetResult());
            _records.RemoveAt(i);
        }
    }

    /// <summary>
    /// The first crash site everybody is well past (<see cref="Room"/>) and nothing holds in play is let go of, one a look: on the world's tick, so in every player's game at once. How far the
    /// freeing of the last has come, each machine's own, isn't asked.
    /// </summary>
    void LeaveOne()
    {
        if (_dressing.Count > 0) return;
        foreach (var (site, vessels) in Down)
        {
            if (vessels.Count == 0 || HowFar(site) <= Reach + Room || !vessels.TrueForAll(v => MayGo(v, vessels))) continue; // (one with nothing left lying there holds nothing)
            Leave(site, vessels);
            return;
        }
    }

    /// <summary>
    /// Whether a wreck may be let go of: nobody's, lying as it fell with all of it down, nothing in it or on it (a sleeper's own cryopod, somebody aboard, a craft, a piece of one or a hover bike
    /// at it: what stands on it would fall). Anything else stays in play as any structure does.
    /// </summary>
    bool MayGo(Vessel v, List<Vessel> site)
    {
        if (!v.IsDerelict || !v.LiesAsItFell || v.Lifting != null || v.Build != null || v.PendingShapes > 0 || v.PendingDecos > 0 || v.Parting) return false;
        if (v.Pods.Values.Any(p => Zone.Game.Sleepers.Any(s => s.Respawn.Home == p.Id || s.Respawn.Start == p.Id))) return false;
        if (Zone.Physics.Bodies.Any(b => b.Frame == v.Body || b.StandsOn == v.Body)) return false;
        Aabb box = v.HullShapes.Bounds;
        if (Zone.Vessels.Any(o => o != v && !site.Contains(o) && By(o.Body.WorldPosition, 2f * o.Body.Shape.Radius))) return false; // (its origin may be at one end of it)
        return !Zone.Bikes.All.Any(b => By(b.Position.ToNumerics(), Slice.Vehicles.HoverBike.HullMin.DistanceTo(Slice.Vehicles.HoverBike.HullMax))); // (a bike is no body of the physics')

        bool By(System.Numerics.Vector3 world, float reach)
        {
            Vector3 at = v.Body.FromWorld(world).ToGodot();
            return at.DistanceTo(at.Clamp(box.Position, box.End)) < reach + 1f;
        }
    }

    /// <summary>
    /// A crash site's wrecks out of play at once, unseen and met by nothing, and freed over the frames after; each as it stands goes into the ledger, one that is still its plan's own by
    /// that alone. From here on the site is one not set down yet.
    /// </summary>
    void Leave(PoiSite site, List<Vessel> vessels)
    {
        foreach (Vessel v in vessels.ToList()) // (each leaves the list as it leaves the world)
        {
            Slice.Orbit.Holder h = Zone.Game.Worlds.LeavingOf(v, Zone);
            Structure s = v.Structure;
            Zone.LetGo(v, Places.GoingDown);
            _records.Add(Zone.Generation.Run(_ => Slice.Worlds.WorldManager.RecordOf(h, s)));
        }
        Down.Remove(site);
        _wasDown.Add(site);
        GD.Print($"hulk: {site.Family.Name} '{site.Layout.Variant?.Name}' let go of, nobody within {Reach + Room:F0} m");
    }

    /// <summary>Every piece of a hulk's plan as a wreck, its dressing's looks made ready in its world's library (worker-safe).</summary>
    public static List<HullVessel.Result> Build(CapitalHull.HullPlan plan, Catalogue catalogue, PoiState state, ulong seed, Decor decor)
    {
        var pieces = plan.Pieces.Select((piece, i) => HullVessel.Build(plan, piece, catalogue, state, seed + (ulong)i * 7919UL, decor.Poi)).ToList();
        foreach (HullVessel.Dressing d in pieces.SelectMany(p => p.Decor)) decor.Meshes.Prepare(d.Look);
        foreach (HullVessel.Result r in pieces)
        {
            r.Stood = r.Structure.Cells().Select(c => c.Item1).ToHashSet();
        }
        return pieces;
    }

    readonly HashSet<(Vessel, ulong)> _excepted = new();

    /// <summary>
    /// A hulk lifting off rises through its own crash site: the ramps and cuttings dug to its ways in stand flush
    /// against its flanks, so while it climbs they are no obstacle to it (the ground itself is cut as the lift-off
    /// plans). Once it is clear they meet it again.
    /// </summary>
    void LiftClear()
    {
        foreach (var (site, vessels) in Down)
            foreach (Vessel v in vessels)
            {
                if (v.Lifting == null || v.Node is not PhysicsBody3D hull) continue;
                bool climbing = v.Lifting.Phase != CapitalBase.World.LiftOffPhase.Done;
                if (Places.PlaceOf(site) is not { } place) continue;
                foreach (Node n in place.GetChildren())
                {
                    if (n is not CollisionObject3D body) continue;
                    var key = (v, body.GetInstanceId());
                    if (climbing && _excepted.Add(key)) hull.AddCollisionExceptionWith(body);
                    else if (!climbing && _excepted.Remove(key) && IsInstanceValid(body)) hull.RemoveCollisionExceptionWith(body);
                }
            }
    }

    /// <summary>Builds and sets down a crash site's vessels now (also for tests).</summary>
    public List<Vessel> SetDown(PoiSite site) =>
        Down.TryGetValue(site, out var done) ? done : SetDown(site, new(CapitalHull.Of(site.Layout) is { } plan ? HullSpace.Of(plan, site.State, site.Layout.Seed, Zone.Decor).Take() : new(), new(), new()));

    List<Vessel> SetDown(PoiSite site, Built built)
    {
        List<HullVessel.Result> pieces = built.Pieces;
        if (Down.TryGetValue(site, out var done)) return done;
        var list = new List<Vessel>();
        Down[site] = list;
        var o = new Vector3(site.Origin.X, site.Origin.Y, site.Origin.Z);
        Vector3 origin = Zone.Planet.NearestCopy(o, Places.NearestPoint(o));
        Slice.Game.WorldKey world = Zone.Game.Worlds.WorldKeyOf(Zone);
        var rng = new Rng(Slice.Game.Seeds.Seed(world, site.Id, Slice.Game.Roll.Hulk));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < pieces.Count; i++)
        {
            HullVessel.Result r = pieces[i];
            CapitalHull.HullPiece piece = r.Piece;
            var at = (origin + new Vector3(piece.Origin.X, piece.Origin.Y, piece.Origin.Z)).ToNumerics();
            ulong id = PieceId(site, i);
            var plan = new Slice.Orbit.DerelictPlan { Name = r.Structure.Name, Structure = r.Structure, Position = at, Rotation = piece.Rotation, Door = r.Door, Hull = r };
            GalHack.Items.Bill hold = Hold(r.Structure, rng, site, Zone.Data.Items); // (rolled for every piece, so each keeps its own)
            if (Zone.Game.Worlds.KeptOf(Zone, id, out Vessel v, built.Kept.GetValueOrDefault(i))) // changed since it came down: as it was left, or not here at all
            {
                if (v == null) continue;
                v.Derelict = plan;
                if (!v.LiesAsItFell) continue; // flown or moved since: no longer the site's
                v.ClearGround(built.Kept.GetValueOrDefault(i)?.Craft == v.Structure ? built.Since[i] : BuiltSince(v.Structure, r)); // what was built on it since meets the ground as it did
            }
            else
            {
                v = Vessel.SpawnGroundWreck(Zone, r.Structure, at, piece.Rotation, r.Ready, id);
                if (!hold.IsEmpty) v.Storage.AddAll(hold);
                v.MadeBy(plan);
                _dressing.Enqueue(v.DressSteps(r.Decor, Zone.Decor).GetEnumerator());
            }
            r.Ready = null; // (it stands, and its plan is kept by it)
            list.Add(v);
            v.Attached.OnDetach(() => list.Remove(v)); // freed (or claimed and flown off), it is no longer the site's
            Set?.Invoke(site, v);
        }
        GD.Print($"hulk: {site.Family.Name} '{site.Layout.Variant?.Name}' ({site.State}) set down as {list.Count} wreck(s), {list.Sum(v => v.Structure.Count)} blocks, {list.Sum(v => v.PendingShapes)} collision chunks to build (one a tick, SurfaceZone.BuildShapes), {pieces.Sum(p => p.Decor.Count)} pieces of dressing, {clock.Elapsed.TotalMilliseconds:F0} ms on the main thread, {built.Ms:F0} on a worker before");
        LastSetDownMs = clock.Elapsed.TotalMilliseconds;
        LastBuiltShare = built.Ms / ((_wasDown.Contains(site) ? AgainLead : BuildLead) * 1000.0 / Engine.PhysicsTicksPerSecond);
        return list;
    }

    /// <summary>The holds' salvage: a few rolls of the wreck tables for the containers that came through, fewer the worse its state, its drives' materials with them (<see cref="Slice.Orbit.OrbitRules.Hold"/>).</summary>
    static GalHack.Items.Bill Hold(Structure s, Rng rng, PoiSite site, GalHack.Items.ItemCatalogue items)
    {
        int containers = s.Devices().Count(d => s.TypeOf(d.block).IsContainer);
        int rolls = Math.Min(24, containers / 12 + 2) * (site.State == PoiState.Ruined ? 1 : 2) / 2;
        var bill = new GalHack.Items.Bill();
        Slice.Orbit.OrbitRules.Shared.Hold(bill, rolls, i => i % 4 == 0 ? "military" : "salvage", site.Family.Tags, rng, items);
        return bill;
    }
}

/// <summary>
/// A crashed capital hulk's vessel as what lives in it meets it, in its place's frame (worker-safe, nothing set down
/// yet): the hull's pieces built once (<see cref="HullVessel"/>, the same wrecks <see cref="Hulks"/> sets down), each
/// lying turned and pitched as it came down, read a metre cell at a time; and their spaces as the population function
/// sees them: the holds, the engine room and the crawlways the nesters take, the rooms and the decks' corridors.
/// </summary>
public sealed class HullSpace
{
    /// <summary>The hull's pieces as built with it, till they are set down (<see cref="Take"/>): what the creatures meet is what is set down.</summary>
    List<HullVessel.Result> _built;
    readonly Func<List<HullVessel.Result>> _build;
    /// <summary>Each piece's spaces.</summary>
    readonly List<(CapitalHull.HullPiece Piece, List<HullVessel.Space> Spaces)> _spaces;
    /// <summary>
    /// Each piece as built, read once here on the worker before anything is set down: the cells that stop a body and its
    /// bounds. Once set down a wreck's structure is the main thread's to change (salvage, building, repair), so nothing
    /// here reads it again: what lives in it meets the wreck as it came down.
    /// </summary>
    readonly List<(HashSet<Int3> Solid, Int3 Lo, Int3 Hi, CapitalHull.HullPiece Piece)> _lying = new();
    /// <summary>The cells any piece covers, in the place's frame (max exclusive).</summary>
    public Vector3I Min { get; } = new(int.MaxValue, int.MaxValue, int.MaxValue);
    public Vector3I Max { get; } = new(int.MinValue, int.MinValue, int.MinValue);

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CapitalHull.HullPlan, HullSpace> Known = new();

    /// <summary>The hulk's vessel of a place (built the first time it is asked for), or null where the place is no hulk.</summary>
    public static HullSpace Of(PoiInstance inst, Decor decor) => CapitalHull.Of(inst.Layout) is { } plan ? Of(plan, inst.State, inst.Layout.Seed, decor) : null;

    /// <summary>A hull plan's vessel, built once whoever asks first (the place's creatures or the hulk set down).</summary>
    public static HullSpace Of(CapitalHull.HullPlan plan, PoiState state, ulong seed, Decor decor)
    {
        lock (Known) return Known.GetValue(plan, _ => new HullSpace(plan, state, seed, decor));
    }

    HullSpace(CapitalHull.HullPlan plan, PoiState state, ulong seed, Decor decor)
    {
        _build = () => Hulks.Build(plan, Slice.Game.GameData.Shared.Catalogue, state, seed, decor);
        _built = _build();
        _spaces = _built.Select(r => (r.Piece, r.Spaces)).ToList();
        foreach (HullVessel.Result r in _built)
        {
            Structure st = r.Structure;
            var (lo, hi) = st.Bounds();
            // Doors, chairs and stairs are gone up or through.
            _lying.Add((st.Blocks().Where(b => st.TypeOf(b.block) is var t && t.Collide != Collide.None && !t.IsDoor && t.Function != "chair" && !(t.IsArmor && st.ShapeOf(b.block).IsStairs))
                .Select(b => b.pos).ToHashSet(), lo, hi, r.Piece));
            for (int c = 0; c < 8; c++)
            {
                N.Vector3 at = Place(r.Piece, new N.Vector3((c & 1) == 0 ? lo.X - 0.5f : hi.X + 0.5f, (c & 2) == 0 ? lo.Y - 0.5f : hi.Y + 0.5f, (c & 4) == 0 ? lo.Z - 0.5f : hi.Z + 0.5f));
                Min = new Vector3I(Math.Min(Min.X, (int)MathF.Floor(at.X)), Math.Min(Min.Y, (int)MathF.Floor(at.Y)), Math.Min(Min.Z, (int)MathF.Floor(at.Z)));
                Max = new Vector3I(Math.Max(Max.X, (int)MathF.Ceiling(at.X)), Math.Max(Max.Y, (int)MathF.Ceiling(at.Y)), Math.Max(Max.Z, (int)MathF.Ceiling(at.Z)));
            }
        }
    }

    /// <summary>
    /// Its pieces to be set down (any thread): those built with it the first time, and each time after the same ones built anew from the plan. What is set down is play's to change, and
    /// goes when it is let go of: none is kept here.
    /// </summary>
    public List<HullVessel.Result> Take() => System.Threading.Interlocked.Exchange(ref _built, null) ?? _build();

    /// <summary>A point of a piece's structure frame (a cell's middle is its coordinates, metres) in the place's frame.</summary>
    static N.Vector3 Place(CapitalHull.HullPiece piece, N.Vector3 local) => piece.Origin + N.Vector3.Transform(local, piece.Rotation);

    /// <summary>A metre cell of the place's frame: solid (a block that stops a body), open (inside a piece's bounds, nothing standing there), or null (no piece there).</summary>
    public bool? Cell(int x, int y, int z)
    {
        if (x < Min.X || y < Min.Y || z < Min.Z || x >= Max.X || y >= Max.Y || z >= Max.Z) return null;
        var mid = new N.Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        foreach (var (solid, lo, hi, piece) in _lying)
        {
            var p = Int3.Round(N.Vector3.Transform(mid - piece.Origin, N.Quaternion.Inverse(piece.Rotation)));
            if (p.X < lo.X || p.Y < lo.Y || p.Z < lo.Z || p.X > hi.X || p.Y > hi.Y || p.Z > hi.Z) continue;
            return solid.Contains(p);
        }
        return null;
    }

    /// <summary>
    /// The pieces' spaces as the population function sees them, in the place's frame (the box each lies in, as it lies),
    /// indexed from <paramref name="first"/> and linked through their doors, stair cores and halls' walkways, their
    /// storeys their decks (the boarding door opens on deck 0). Dark: a wreck has no power.
    /// </summary>
    public List<PoiRoom> Rooms(int first)
    {
        var list = new List<PoiRoom>();
        foreach (var (piece, its) in _spaces)
        {
            int base_ = list.Count;
            var spaces = its.Where(s => s.Floor.Count >= 4).ToList();
            foreach (HullVessel.Space sp in spaces)
            {
                // Its box in the structure frame: its floor cells' span, from its walking level up its headroom.
                var bmin = new N.Vector3(sp.U0 - 0.5f, sp.Y - 0.5f, sp.V0 - piece.V0 - 0.5f);
                var bmax = new N.Vector3(sp.U1 + 0.5f, sp.Y - 0.5f + sp.Height, sp.V1 - piece.V0 + 0.5f);
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = -lo;
                for (int c = 0; c < 8; c++)
                {
                    N.Vector3 w = Place(piece, new N.Vector3((c & 1) == 0 ? bmin.X : bmax.X, (c & 2) == 0 ? bmin.Y : bmax.Y, (c & 4) == 0 ? bmin.Z : bmax.Z));
                    lo = lo.Min(new Vector3(w.X, w.Y, w.Z));
                    hi = hi.Max(new Vector3(w.X, w.Y, w.Z));
                }
                // Pitched, its floor stands at its middle's height (the box's lowest edge is under the deck).
                float floor = Place(piece, ((bmin + bmax) * 0.5f) with { Y = bmin.Y }).Y;
                ModuleKind kind = sp.Hall ? ModuleKind.Hall : sp.Purpose == "stair" ? ModuleKind.Stair : sp.Corridor ? ModuleKind.Corridor : ModuleKind.Room;
                list.Add(new PoiRoom
                {
                    Index = first + list.Count, Kind = PlaceFauna.KindOf(sp.Purpose, kind, true), Purpose = sp.Purpose,
                    Min = lo with { Y = MathF.Min(floor, hi.Y - 2f) }, Max = hi, Storey = sp.Deck, Depth = 0, Dark = true,
                });
            }
            void Link(int a, int b)
            {
                if (a == b || a < 0 || b < 0 || list[base_ + a].Links.Contains(first + base_ + b)) return;
                list[base_ + a].Links.Add(first + base_ + b);
                list[base_ + b].Links.Add(first + base_ + a);
            }
            int At(int deck, (int U, int V) c) => spaces.FindIndex(s => s.Deck == deck && s.Floor.Contains(c));
            for (int i = 0; i < spaces.Count; i++)
            {
                HullVessel.Space sp = spaces[i];
                // Through each doorway, to the space beyond its wall.
                foreach (var d in sp.Doors) Link(i, At(sp.Deck, (2 * d.Wall.U - d.Inside.U, 2 * d.Wall.V - d.Inside.V)));
                // Up a stair core, landing to landing; up from a hall's floor to its walkways.
                if (sp.Purpose == "stair") Link(i, spaces.FindIndex(s => s.Purpose == "stair" && s.Deck == sp.Deck + 1 && s.Floor.Overlaps(sp.Floor)));
                if (sp.Hall) Link(i, spaces.FindIndex(s => s.Corridor && s.Deck == sp.Deck + 1 && s.Floor.Overlaps(sp.Floor)));
            }
        }
        return list;
    }
}
