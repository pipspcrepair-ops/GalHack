using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Game;
using Slice.Surface;
using Slice.Vessels;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Construction;

/// <summary>A whole blueprint being set down in Creative: under way over a few ticks, then placed (or not, and why).</summary>
public sealed class WholePlacement
{
    public Structure Plan;

    /// <summary>The cargo it comes with (<see cref="Construction.Cargo"/>), or null, empty.</summary>
    public IReadOnlyList<CargoLot> Cargo;
    public Vessel Vessel;
    public string Why;
    public bool Done;

    /// <summary>What it cost: finding the spot, building the body, clearing the plants and ground (ms), and the most any one tick spent on it, and on finding the spot.</summary>
    public double SiteMs, SpawnMs, GroundMs, WorstTickMs, SiteTickMs;

    /// <summary>Plants felled from under it.</summary>
    public int Felled;

    /// <summary>Placed or given up.</summary>
    public event Action<WholePlacement> Finished;

    internal IEnumerator<bool> Steps;
    internal void Finish() => Finished?.Invoke(this);
}

/// <summary>
/// Creative's PLACE on the BLUEPRINTS tab: a whole structure at once, in front of you, on clear
/// ground. Its heading snaps to the quarter turn nearest the way you face and its spot to its own
/// grid; the spot is the nearest ahead that is dry, clear of places and other structures, and whose ground it can stand on: a craft on
/// its legs, every foot on its own ground and its hull clear of it (<see cref="Standing"/>), a base where it is level enough. With no such
/// ground ahead, the best of the rest: where the least is left under a foot, or the ground falls the least under a base, and no more than
/// <see cref="SliceRules.BuildRules.BaseFall"/>. Pressed on a bridge, a craft
/// goes on its deck where it fits there. The plants it stands on are felled. A base meets the ground: its blocks clear what they overlap, as a base's always do, and nothing is added under it.
///
/// It keeps to the frame's budget: the search runs a few milliseconds a tick, the plants are felled in
/// the next, the body is built in one out of what a worker has made ready meanwhile, its look is drawn over the next frames, and a base's
/// ground is cleared a column a tick after.
/// </summary>
public sealed partial class BuildTool
{
    /// <summary>How far ahead the search for a spot goes, beyond the structure's own size, m.</summary>
    public const float SiteReach = 60f;

    /// <summary>What the search may spend in one tick, ms.</summary>
    public const double SiteBudgetMs = 4.0;

    /// <summary>The ticks a blueprint's own blocks are taken after it is pressed, at the soonest; a big ship's come when the worker has them.</summary>
    const int ReadyLead = 6;

    /// <summary>The whole placement under way, or the last one.</summary>
    public WholePlacement Placing { get; private set; }

    WholePlacementRunner _runner;

    /// <summary>Starts setting a whole blueprint down (Creative): it runs over the next few ticks; <see cref="WholePlacement.Finished"/> says how it went.</summary>
    /// <param name="cargo">What it comes with aboard, each lot in its own hold; null for an empty one, whatever its plan says its holds held.</param>
    public WholePlacement PlaceWhole(Structure plan, IReadOnlyList<CargoLot> cargo = null)
    {
        var job = new WholePlacement { Plan = plan, Cargo = cargo };
        job.Steps = Whole(job).GetEnumerator();
        Placing = job;
        if (_runner == null)
        {
            _runner = new WholePlacementRunner { Name = "WholePlacement", Tool = this };
            _view.AddChild(_runner);
        }
        return job;
    }

    /// <summary>Each tick: the placement under way takes its step.</summary>
    internal void Advance()
    {
        WholePlacement job = Placing;
        if (job == null || job.Done) return;
        var clock = Stopwatch.StartNew();
        bool more = job.Steps.MoveNext();
        job.WorstTickMs = Math.Max(job.WorstTickMs, clock.Elapsed.TotalMilliseconds);
        if (more) return;
        job.Done = true;
        job.Finish();
    }

    IEnumerable<bool> Whole(WholePlacement job)
    {
        Structure plan = job.Plan;
        Transform3D? frame = null;
        string why = null;
        // Its own blocks, and what standing it up asks of each of them, on a worker while the spot is looked for: a third of a second on a tick for a ship of 20,000.
        TickJob<(Structure S, Readied Ready)> made = Zone.Later(_ =>
        {
            Structure own = Building.Legal(Copy(plan));
            return (own, Readied.Of(own));
        }, ReadyLead, "a blueprint placed whole");
        var clock = Stopwatch.StartNew();
        void Spent()
        {
            double ms = clock.Elapsed.TotalMilliseconds;
            (job.SiteMs, job.SiteTickMs) = (job.SiteMs + ms, Math.Max(job.SiteTickMs, ms));
        }
        foreach (bool _ in Site(plan, (f, w) => { frame = f; why = w; }))
        {
            Spent();
            yield return true;
            clock.Restart();
        }
        Spent();
        if (frame is not Transform3D at)
        {
            job.Why = why;
            Said?.Invoke($"{plan.Name} · {why}", Tones.Caution);
            yield break;
        }
        // The plants it will stand on go first, as a cut plant goes (felled for good, collider and all): set down into a
        // tree, a hull is pushed up onto it, and comes down when woken.
        var way = Zone.HasGround ? Zone.InTheWayLater(plan, at, HeadRoom) : null;
        while (way is { IsCompleted: false }) yield return true;
        clock.Restart();
        job.Felled = FellUnder(plan, at, way);
        job.GroundMs = clock.Elapsed.TotalMilliseconds;
        yield return true;
        while (!made.There(Zone.Tick)) yield return true;
        // The body now; its colliders and its look over the next ticks and frames.
        clock.Restart();
        (Structure s, Readied ready) = made.Task.GetAwaiter().GetResult(); // (one that threw throws here)
        N.Vector3 origin = at.Origin.ToNumerics();
        float heading = MathX.Heading(at.Basis.GetRotationQuaternion().ToNumerics());
        Vessel v = s.Mode == CoreMode.Base
            ? Vessel.SpawnBase(Zone, s, origin, heading, drawLater: true, ready: ready)
            : Vessel.Spawn(Zone, s, origin, heading, landed: true, drawLater: true, turned: at.Basis.GetRotationQuaternion().ToNumerics(), ready: ready);
        job.SpawnMs = clock.Elapsed.TotalMilliseconds;
        job.Vessel = v;
        foreach (CargoLot lot in job.Cargo ?? Array.Empty<CargoLot>()) v.PutIn(lot.At, lot.Items);
        Placed += s.BlockCount;
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Place, at.Origin, 0.6f, 0f);
        Said?.Invoke($"{s.Name} placed", Tones.Good);
        Started?.Invoke(v);
        // Its look from the next tick on: the frame it is stood up in has its power, its tables and its first collision to make already.
        v.View?.SetProcess(false);
        yield return true;
        if (GodotObject.IsInstanceValid(v.View)) v.View.SetProcess(true);
        if (!v.IsBase) yield break;
        // A base meets the ground flush and its rooms are empty of it: the blocks and rooms at and under it clear it, a 16 m column of ground a tick.
        using IEnumerator<int> steps = v.ClearGroundInSteps().GetEnumerator();
        for (bool more = true; more;)
        {
            yield return true;
            clock.Restart();
            more = steps.MoveNext();
            job.GroundMs += clock.Elapsed.TotalMilliseconds;
        }
    }

    /// <summary>
    /// The height a base's foot is set down at, from the lowest and the highest ground under it (T4.5, the owner, 25 Dec): its lowest cells' middles half way between the two, to the
    /// nearest whole metre: the ground goes by its own cells, a metre each, and what is dug before a door lies flush with its foot. Or to the whole metre on the other side of half way, where that
    /// leaves fewer doors to crouch through. Never under the lowest, where its foot is on level ground.
    /// </summary>
    /// <param name="crouched">How many of its doors somebody has to crouch through with its foot at a height.</param>
    internal static float FootOf(float low, float top, float cell, Func<float, int> crouched = null)
    {
        float half = (low + top - cell) * 0.5f;
        if (half <= low) return low;
        float near = MathF.Round(half), other = near > half ? near - 1f : near + 1f;
        if (near < low) return other;
        return crouched != null && other >= low && crouched(other) < crouched(near) ? other : near;
    }

    /// <summary>The height a base's foot is set down at with its origin over a point, from the lowest and the highest ground under it there and what lies before its doors.</summary>
    internal float FootAt(Structure plan, List<WayOut> ways, Basis basis, Vector3 origin, float low, float top)
    {
        float cell = plan.Grid.CellSize, bottom = plan.Bounds().min.Y;
        float Ground(float x, float z) => origin + basis * (new Vector3(x, 0f, z) * cell) is var p ? Zone.Grounds.Natural(p.X, p.Z) : 0f;
        return FootOf(low, top, cell, foot => ways.Count(w => w.Crouched(foot + (w.Foot - bottom) * cell, Ground)));
    }

    /// <summary>Tests' own height for a base's foot, in place of <see cref="FootOf"/>.</summary>
    internal Func<float, float, float> BaseFoot;

    /// <summary>Head room kept clear over a structure set down whole, m: a crown hanging lower would stop a vessel lifting off.</summary>
    const float HeadRoom = 4f;

    /// <summary>
    /// Fells every plant rooted under a structure's footprint where it will stand (a metre round it too), and every tree
    /// whose trunk or crown reaches into that box or the head room over it (vessels collide with flora), all in one go: each
    /// felling by itself walks every column that has streamed in. Returns how many.
    /// </summary>
    /// <param name="way">What is in its way there, asked of a worker before (<see cref="Slice.Surface.SurfaceZone.InTheWayLater"/>); asked here if null.</param>
    internal int FellUnder(Structure plan, Transform3D frame, System.Threading.Tasks.Task<List<(long Plant, N.Vector3 Root, float Top)>> way = null)
    {
        if (!Zone.HasGround) return 0; // nothing grows without ground
        var (min, max) = plan.Bounds();
        float cell = plan.Grid.CellSize, margin = 1f;
        Vector3 lo = new Vector3(min.X, min.Y, min.Z) * cell - Vector3.One * (cell * 0.5f + margin);
        Vector3 hi = new Vector3(max.X, max.Y, max.Z) * cell + Vector3.One * (cell * 0.5f + margin);
        Vector3 mid = frame * ((lo + hi) * 0.5f);
        float reach = new Vector2(hi.X - lo.X, hi.Z - lo.Z).Length() * 0.5f;
        Transform3D toLocal = frame.AffineInverse();
        var gone = new Dictionary<long, N.Vector3>();
        foreach (var plant in new List<PlanetSurface.Terrain.TerrainStreamer.PlantSighting>(Zone.Streamer.FloraNear(mid, reach)))
        {
            Vector3 at = toLocal * plant.Root;
            if (at.X >= lo.X && at.X <= hi.X && at.Z >= lo.Z && at.Z <= hi.Z) gone[plant.Id] = plant.Root.ToNumerics();
        }
        // By the scatter, not the colliders: a tree is solid only near a body, and a long plan's far end is past that.
        foreach (var (plant, root, _) in way == null ? Zone.InTheWay(plan, frame, HeadRoom) : Zone.Scatter.Standing(way)) gone[plant] = root;
        int was = Zone.Planet.Felled.Count;
        Zone.Uproot(gone.Select(p => (p.Key, p.Value)));
        return Zone.Planet.Felled.Count - was;
    }

    /// <summary>
    /// The nearest spot ahead where a whole blueprint can stand, with none the best of the others its size allows, or false and why there is none at all
    /// ("WATER AHEAD", "SOMETHING IN THE WAY", "NO LEVEL GROUND AHEAD", "NO GROUND AHEAD"). All at once: the tab's PLACE spreads it over ticks.
    /// </summary>
    public bool FindSite(Structure plan, out Transform3D frame, out string why)
    {
        Transform3D? found = null;
        string reason = null;
        foreach (bool _ in Site(plan, (f, w) => { found = f; reason = w; }, budgetMs: double.MaxValue)) { }
        frame = found ?? default;
        why = reason;
        return found != null;
    }

    /// <summary>
    /// The first few spots of a search looked at, the plan turned to a slope it can stand on and to one a little too steep for it, both made up, and the plants in its way asked for,
    /// whatever comes of it (<see cref="Vessel.WarmUp"/>): the first placement would wait for that code to be compiled.
    /// </summary>
    internal void WarmUp(Structure plan)
    {
        foreach (bool _ in Site(plan, (_, _) => { }, budgetMs: 0).Take(4)) { }
        Standing stands = StandingOf(plan);
        foreach (float steep in new[] { stands.MostTurn * 0.5f, stands.MostTurn * 1.3f })
        {
            float rise = MathF.Tan(steep);
            Func<float, float, float> slope = (x, _) => x * rise;
            stands.Turned(new Underfoot(slope, slope, slope, (p, _) => p.Y < p.X * rise, false), Basis.Identity, 0f, 0f, stands.MostTurn);
        }
        Zone.InTheWay(plan, new Transform3D(Basis.Identity, Zone.Start), HeadRoom);
    }

    /// <summary>The search, yielding whenever it has spent the tick's budget; it ends by reporting the spot, or why there is none.</summary>
    IEnumerable<bool> Site(Structure plan, Action<Transform3D?, string> result, double budgetMs = SiteBudgetMs)
    {
        if (plan == null || plan.Count == 0)
        {
            result(null, "NOTHING TO PLACE");
            yield break;
        }
        var (min, max) = plan.Bounds();
        float cell = plan.Grid.CellSize;
        Vector3 lo = new Vector3(min.X, min.Y, min.Z) * cell - Vector3.One * cell * 0.5f;
        Vector3 hi = new Vector3(max.X, max.Y, max.Z) * cell + Vector3.One * cell * 0.5f;
        Vector3 centre = (lo + hi) * 0.5f;
        bool isBase = plan.Mode == CoreMode.Base;
        float feet = Feet(plan);
        Standing stands = isBase ? null : StandingOf(plan);
        List<WayOut> ways = isBase ? WayOut.Of(plan).ToList() : null;

        float look = _survivor.Heading;
        float quarter = Mathf.Pi * 0.5f;
        var basis = new Basis(Vector3.Up, MathF.Round(look / quarter) * quarter);
        var lookBasis = new Basis(Vector3.Up, look);
        Vector3 ahead = lookBasis * Vector3.Forward, side = lookBasis * Vector3.Right;
        float sx = hi.X - lo.X, sz = hi.Z - lo.Z;
        float radius = 0.5f * MathF.Sqrt(sx * sx + sz * sz);
        // The unevenness it may have under it, a share of its size within limits: ground a base still counts as level, and how high over the lowest
        // ground what lies under it isn't in its way.
        float uneven = isBase ? Math.Clamp(0.1f * radius, 0.5f, 2.5f) : stands.Most;
        float step = MathF.Max(cell, MathF.Max(sx, sz) / 8f);
        Vector3 from = _survivor.WorldFeet;
        int water = 0, blocked = 0, steep = 0;
        // On a bridge, its deck is the ground ahead for a craft (a base clears the ground it stands on, and a deck is not ground), down its middle, as it is
        // seldom much wider than a craft: by a quarter turn, or where none of those stands there, turned the way the bridge runs. What lies under the bridge comes last.
        bool onBridge = !isBase && Underfoot.OnBridge(Zone, from);
        Transform3D? beneath = null;
        Underfoot ground = Underfoot.Ground(Zone);
        // The best so far where nothing fits, and how far it is from fitting: the most left under a foot, or under a base past what counts as level.
        Transform3D? best = null;
        float? least = null;
        // The dry spots no legs of a craft's take up with it level, and how much each leaves under a foot: with none that do, it is turned to the slope on one of these (T4.5).
        List<(Vector3 At, float Least)> slopes = stands is { Legs.Count: > 0 } ? new() : null;
        var clock = Stopwatch.StartNew();
        for (float d = radius + 3f; d <= radius + SiteReach; d += MathF.Max(2f, cell))
            foreach (float s in new[] { 0f, -0.7f, 0.7f, -1.4f, 1.4f })
            {
                if (clock.Elapsed.TotalMilliseconds > budgetMs)
                {
                    yield return false;
                    clock.Restart();
                }
                Vector3 at = from + ahead * d + side * (s * radius);
                // The footprint's middle goes there: the core (the origin) sits wherever that puts it, snapped to the grid.
                Vector3 origin = at - basis * new Vector3(centre.X, 0f, centre.Z);
                origin.X = MathF.Round(origin.X / cell) * cell;
                origin.Z = MathF.Round(origin.Z / cell) * cell;
                float wide = Math.Max(stands?.Reach ?? 0f, radius);
                if (onBridge && s == 0f && Underfoot.Middle(Zone, from, at, radius) is var (middle, along))
                    foreach (Basis turn in new[] { 0, 1, -1, 2 }.Select(q => basis.Rotated(Vector3.Up, q * quarter)).Append(new(Vector3.Up, SkyPilot.HeadingOf((along.Dot(ahead) < 0f ? -along : along).ToNumerics()))))
                    {
                        Vector3 on = middle - turn * new Vector3(centre.X, 0f, centre.Z);
                        Underfoot deck = Underfoot.Here(Zone, from, on.X, on.Z, wide, stands.Pad);
                        if (stands.On(deck, turn, on.X, on.Z) is not (var over, 0f)) continue;
                        // (Its hull is clear of the rails where it stands: what is asked is what else is there.)
                        var there = new Transform3D(turn, on with { Y = over });
                        if (stands.Clears(deck, turn, there.Origin) && !Blocked(there, lo, hi, deck.Foot(middle.X, middle.Z) + PlanetSurface.Infra.InfraLayer.RailTop + 0.15f - over, below: false))
                        {
                            result(there, null);
                            yield break;
                        }
                        blocked++;
                    }
                bool under = onBridge && Underfoot.Here(Zone, from, origin.X, origin.Z, wide, stands.Pad).ByDeck;
                if (under && beneath != null) continue;
                if (!Dry(origin, basis, lo, hi, step, out float top, out float low))
                {
                    water++;
                    continue;
                }
                if (float.IsInfinity(low)) continue; // no ground there (space)
                float off;
                if (isBase)
                {
                    if (top - low > _rules.BaseFall)
                    {
                        steep++;
                        continue;
                    }
                    off = MathF.Max(0f, top - low - uneven);
                    if (off >= least) continue;
                    origin.Y = (BaseFoot?.Invoke(low, top) ?? FootAt(plan, ways, basis, origin, low, top)) + feet;
                }
                else if (slopes != null && !under)
                {
                    if (stands.On(ground, basis, origin.X, origin.Z, Standing.Any) is not var (level, _))
                    {
                        slopes.Add((origin, stands.LeastOn(ground, basis, origin.X, origin.Z)));
                        continue;
                    }
                    (origin.Y, off) = (level, 0f);
                }
                // (Ground that falls no more than it may leave under a foot is level enough for it, whatever a foot finds between two looks at it.)
                else if (stands.On(ground, basis, origin.X, origin.Z, (under ? null : least) ?? (top - low > stands.Most ? stands.Past : null)) is var (y, gap)) (origin.Y, off) = (y, gap);
                else
                {
                    steep++;
                    continue;
                }
                var candidate = new Transform3D(basis, origin);
                // (Under a bridge, all of it under the deck.)
                if (!isBase && !stands.Clears(Underfoot.Here(Zone, origin with { Y = low }, origin.X, origin.Z, wide, stands.Pad), basis, origin) || Blocked(candidate, lo, hi, isBase ? MathF.Min(top, low + uneven) + 0.15f - origin.Y : Footing(candidate, lo, hi, step, uneven)))
                {
                    blocked++;
                    continue;
                }
                if (under)
                {
                    beneath ??= candidate;
                    continue;
                }
                (best, least) = (candidate, off);
                if (off > 0f) continue;
                result(best, null);
                yield break;
            }
        // None stands level: turned to the slope on the spot that takes the least turn to have every foot down, or that leaves the least under one.
        Standing.Stance? turned = null;
        // (Those that leave the least first: the others are soon passed over then.)
        foreach (var (spot, _) in slopes?.OrderBy(s => s.Least).ToList() ?? new())
        {
            Standing.Stance? found = null;
            foreach (bool _ in stands.Turning(ground, basis, spot.X, spot.Z, stands.MostTurn, turned, s => found = s))
                if (clock.Elapsed.TotalMilliseconds > budgetMs)
                {
                    yield return false;
                    clock.Restart();
                }
            if (found is not { } stance)
            {
                steep++;
                continue;
            }
            if (clock.Elapsed.TotalMilliseconds > budgetMs) // (what lies under and about the whole of it is as much again)
            {
                yield return false;
                clock.Restart();
            }
            var candidate = new Transform3D(stance.Turned, spot with { Y = stance.Y });
            float wide = Math.Max(stands.Reach, radius);
            if (!stands.Clears(Underfoot.Here(Zone, candidate.Origin, spot.X, spot.Z, wide, stands.Pad), stance.Turned, candidate.Origin) || Blocked(candidate, lo, hi, Footing(candidate, lo, hi, step, uneven)))
            {
                blocked++;
                continue;
            }
            (best, turned) = (candidate, stance);
        }
        best ??= beneath;
        result(best, best != null ? null : blocked + water + steep == 0 ? "NO GROUND AHEAD" : blocked >= Math.Max(water, steep) ? "SOMETHING IN THE WAY" : water > steep ? "WATER AHEAD" : "NO LEVEL GROUND AHEAD");
    }

    /// <summary>How far the structure's lowest point (its hull, or its legs' feet when it lands on them) is below its origin, m.</summary>
    float Feet(Structure plan)
    {
        float feet = StructureBridge.ShapeOf(plan).FeetBelowOrigin;
        if (plan.Mode is CoreMode.Base or CoreMode.Hover) return feet;
        var spec = new StructureVessel(plan, Zone.Data.Handling);
        foreach (ShipHandling.Handling.GearSpec g in spec.LandingGear) feet = MathF.Max(feet, -g.Position.Y + g.Length);
        return feet;
    }

    /// <summary>The natural ground under a footprint, its highest and lowest; false where any of it is under water.</summary>
    bool Dry(Vector3 origin, Basis basis, Vector3 lo, Vector3 hi, float step, out float top, out float low)
    {
        top = float.MinValue;
        low = float.MaxValue;
        int nx = Math.Max(1, (int)MathF.Ceiling((hi.X - lo.X) / step)), nz = Math.Max(1, (int)MathF.Ceiling((hi.Z - lo.Z) / step));
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                Vector3 p = origin + basis * new Vector3(Mathf.Lerp(lo.X, hi.X, i / (float)nx), 0f, Mathf.Lerp(lo.Z, hi.Z, j / (float)nz));
                if (Zone.Water != null && Zone.Water.LiquidAt(p.X, p.Z, out _)) return false;
                float h = Zone.Grounds.Natural(p.X, p.Z);
                (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
            }
        return true;
    }

    /// <summary>
    /// How high over its origin, in its own frame, what lies on the ground under a craft isn't in its way: as high as the ground there, or so far over the lowest of it. The ground it stands on,
    /// as it is now: over a place's rooms dug into the ground, the ground as it was lies over the craft's top, and nothing of the place was asked about.
    /// </summary>
    float Footing(Transform3D frame, Vector3 lo, Vector3 hi, float step, float uneven)
    {
        float top = float.MinValue, low = float.MaxValue;
        Transform3D own = frame.AffineInverse();
        int nx = Math.Max(1, (int)MathF.Ceiling((hi.X - lo.X) / step)), nz = Math.Max(1, (int)MathF.Ceiling((hi.Z - lo.Z) / step));
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                Vector3 p = frame * new Vector3(Mathf.Lerp(lo.X, hi.X, i / (float)nx), 0f, Mathf.Lerp(lo.Z, hi.Z, j / (float)nz));
                float h = (own * p with { Y = Zone.Grounds.Face(p.X, p.Z) }).Y;
                (top, low) = (MathF.Max(top, h), MathF.Min(low, h));
            }
        return MathF.Min(top, low + uneven) + 0.15f;
    }

    /// <summary>
    /// Is anything solid (a place, a structure, a device) inside the box the structure will fill, above its footing? Never the ground: a craft
    /// stands clear of it, and a base's blocks clear it. Below the footing (a base's lowest blocks, which go into the ground, a craft's belly between its legs) a loose thing isn't in its way
    /// and anything built is, a room under the ground too: but where it stands on a bridge, whose deck and rails are there (<paramref name="below"/>).
    /// </summary>
    bool Blocked(Transform3D frame, Vector3 lo, Vector3 hi, float floor, bool below = true)
    {
        Vector3 size = hi - lo, mid = (lo + hi) * 0.5f;
        float bottom = Math.Clamp(floor, lo.Y, hi.Y);
        // Plants don't count (they are on layers of their own): they are felled once it stands. The ground is left out of the asking, not of what is told: under a big craft its faces were
        // the first 256 met on uneven land, and the building it stood in was never heard of.
        List<Rid> ground = Zone.Streamer?.GroundBodies(frame * mid, size.Length() * 0.5f);
        if (hi.Y - bottom >= 0.1f && Meets(bottom, hi.Y, Mask.Site)) return true;
        // (Clear of what its floor only lies on, or its walls only stand against.)
        if (below && bottom - lo.Y > 0.2f && Meets(lo.Y, bottom, Mask.Built, 0.1f)) return true;
        // You are not built into it.
        Vector3 you = frame.AffineInverse() * _survivor.WorldFeet;
        return you.X > lo.X - 1f && you.X < hi.X + 1f && you.Z > lo.Z - 1f && you.Z < hi.Z + 1f && you.Y < hi.Y + 1f;

        // Whether anything is in its box from one height to another, that much smaller.
        bool Meets(float from, float to, Mask what, float less = 0f) => Zone.Query.Overlaps(new BoxShape3D { Size = size with { Y = to - from } - Vector3.One * less },
            frame * new Transform3D(Basis.Identity, mid with { Y = (from + to) * 0.5f }), what, 1, without: ground).Count > 0;
    }

    /// <summary>A plan's blocks, force fields, paint and lights on a new structure of its own, its core set down by the sleeper: the Sleepers'. New blocks: their settings come with them (<see cref="BlockRecord.Settings"/>), none of the plan's identity (IDs, owners, contents).</summary>
    internal Structure Copy(Structure plan)
    {
        Structure s = HalfBuilt.Like(plan);
        foreach (var (p, b) in plan.Blocks())
        {
            if (p == plan.Core) s.SetCore(p, b, Claim.Sleepers);
            else s.Set(p, b);
            s.SetRecord(p, plan.RecordAt(p).Settings);
            MadeYours(s, p, b);
        }
        foreach (ForceField f in plan.Fields) s.Fields.Add(f.Fresh());
        foreach (DecoRecord d in plan.Decos) s.Decos.Add(d.Copy());
        s.DirtyChunks.Clear();
        return s;
    }
}

/// <summary>Ticks the whole placement under way (a child of the zone).</summary>
public partial class WholePlacementRunner : Node
{
    public BuildTool Tool;
    public override void _PhysicsProcess(double delta) => Tool?.Advance();
}
