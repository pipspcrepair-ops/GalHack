using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CapitalBase.Core;
using CapitalBase.World;
using GalHack.Claims;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using Slice.Surface;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;
using TInt3 = TerrainDigging.Terrain.Int3;

namespace Slice.Vessels;

/// <summary>
/// A structure lifted free of the ground it is keyed into (built into it, buried in it, or a wreck lying where it came
/// down): capital-base's clean lift-off (design, "Clean liftoff"). Only when its engines really lift it is the ground it is
/// embedded in cut along the straight climb (CutFree), crumbling away through the spool-up; once the terrain's colliders
/// match the cut the hull climbs straight up through it at the climb speed (LiftOff), then the pilot has it.
/// </summary>
public sealed partial class Vessel : ILiftHull
{
    /// <summary>
    /// The design's reference limits for a lift-off: up to 100 m of climb and 20,000 cells of ground cut, never bedrock.
    /// The clearance is a metre to each block's sides and over it (under it, only the bed that would stand in it): the ground's smooth faces stand up to a cell off
    /// the cells left whole, and at half a metre they met a hull's sides on the way up and wedged it (T1.16: canyon and barren starts).
    /// </summary>
    public static readonly CapitalRules.LiftoffData LiftRules = new() { MaxClimb = 100f, MaxCells = 20000, Margin = 1f, MinClimb = 3f, ClearBand = 3f, ClimbSpeed = 3f };

    /// <summary>
    /// Only its bare blocks, swept up the climb: what holds it in the ground, with nothing cut round it. Each is a hair under
    /// its size, so a block whose face lies on a cell's edge never reads the next column's ground as over it (a ship on its
    /// legs on a slope is standing, not keyed in).
    /// </summary>
    static readonly CapitalRules.LiftoffData Bare = new() { MaxClimb = LiftRules.MaxClimb, MaxCells = int.MaxValue, Margin = -0.05f, MinClimb = 0f, ClearBand = LiftRules.ClearBand };

    /// <summary>The lift-off under way, or the last one.</summary>
    public LiftOff Lifting { get; private set; }

    /// <summary>
    /// A lift-off under way: it flies the hull until the climb is done. A hover hull has no climb of its own (its plates hold it
    /// at their ride height over what is under it): cut free, its pilot has it.
    /// </summary>
    public bool LiftingOff => Lifting != null && Lifting.Phase switch
    {
        LiftOffPhase.Cutting => true,
        LiftOffPhase.Climbing => Structure.Mode != CoreMode.Hover,
        _ => false,
    };

    /// <summary>
    /// Keyed into the ground (capital-base's rule): its blocks' straight climb meets ground, inside them or over them (ground
    /// over any part of a block counts, though the cell's middle lies past its edge). A structure so set is held where it
    /// stands in Flight or Hover until lift-off cuts it free. Where a world has no ground nothing holds it.
    /// </summary>
    public bool KeyedIn() => Zone.HasGround && new CutAsk(this, Bare).Held();

    Body ILiftHull.Body => Body;
    HandlingFlight ILiftHull.Flight => Flight;

    /// <summary>
    /// Cut free, the ground's new collision there: it is held no longer, and climbs.
    /// </summary>
    void ILiftHull.Unpin() => (Controller.Held, _held, _moved) = (false, false, true);

    /// <summary>Came down on a planet as a wreck (<see cref="SpawnGroundWreck"/>): a wreck until a core claims it.</summary>
    public bool GroundWreck { get; private set; }

    /// <summary>
    /// Such a wreck that has never left the ground it came down in, nor anchored in it anew: that ground was never cut for its blocks (only for those put
    /// on since). Once it has flown it stands and lands as any craft of its mode does.
    /// </summary>
    public bool LiesAsItFell => GroundWreck && !_moved;
    bool _moved;

    /// <summary>
    /// A wreck lying where it came down on a planet: one fixed body, as a base is (nothing moves it, it walks like a
    /// base, the ground meets it), turned as it lies, with no core. Its colliders may come already worked out, off the main thread.
    /// </summary>
    public static Vessel SpawnGroundWreck(SurfaceZone zone, Structure s, N.Vector3 at, N.Quaternion rotation, List<ChunkColliders> colliders = null, ulong id = 0)
    {
        MassProperties mass = MassOf(s);
        Body body = zone.Physics.Register(new BodySpec
        {
            Kind = BodyKind.Vessel,
            Motion = GalHack.Physics.Motion.Fixed,
            Label = s.Name,
            Mass = mass.Mass,
            CenterOfMass = mass.CenterOfMass,
            DragArea = 1f,
            Integrity = HullPoints(zone, mass.Mass),
            Shape = StructureBridge.ShapeOf(s),
            Position = at,
            Rotation = rotation,
        });
        var vessel = new Vessel(zone, s, body, id) { GroundWreck = true };
        var node = new StaticBody3D { Name = s.Name.Replace(" ", "").Replace("(", "").Replace(")", "") };
        zone.AddChild(node);
        vessel.HullShapes = new StructureShapes(node);
        vessel.Binding = zone.Host.Bind(body, new FixedBinding(node, vessel.HullShapes));
        vessel.Furnish(drawLater: true, colliders);
        vessel.Binding.Teleport();
        vessel.Attach(zone);
        return vessel;
    }

    /// <summary>
    /// A core set into a wreck with no core claims it (design: "Any wreck with no core ... can be claimed by
    /// placing a core in it"): the core goes in the cell, the wreck is yours. Returns why not, or null.
    /// </summary>
    public string ClaimWith(Int3 cell)
    {
        if (Structure.Core != null) return $"{Name} · HAS A CORE";
        Block core = Building.Make(Structure, Zone.Data.Catalogue.Type("core"));
        PlaceError e = Building.Place(Structure, cell, core, Claim.Sleepers);
        if (e != PlaceError.None) return $"CORE WON'T SEAT · {e}";
        if (IsBase) ClearGround(cell); // (as for any block put on it by hand)
        ApplyEdits();
        Claimed();
        return null;
    }

    /// <summary>The spool-up: ticks of lift over which the cut crumbles, before the hull moves (design: "a few seconds").</summary>
    const int SpoolTicks = 180;

    /// <summary>
    /// The cut, asked of a worker at the first tick its engines lift it (a big hull's takes many frames), the ticks of lift it has had, those of them it waited
    /// for the cut, and the last ground it cut.
    /// </summary>
    CutPlan _cut;
    CutAsk _cutAsk;
    TickJob<(CutPlan Plan, double Ms)> _cutJob;
    int _spool, _cutFrom, _cutDone;
    GalHack.Terrain.PlanetEdit _cutLast;
    double _planMs;

    /// <summary>The pilot's hands on a held hull this tick: they strain it against the ground, never fly it.</summary>
    PilotInput? _strain;

    /// <summary>Its pilot's hands this tick, while it is held (the flight model judges what they do in <see cref="TickHeld"/>).</summary>
    public void Strain(PilotInput hands) => _strain = hands;

    /// <summary>
    /// Each tick it is held keyed into the ground: if its engines really lift it (the flight model's own step, its live power
    /// and fuel, its thrust against its weight here), the cut along its straight climb (asked for at the first such tick and worked
    /// out while the engines spool up, capital-base's: every terrain cell within the margin of a block anywhere along the climb, bedrock refusing) crumbles a
    /// share at a time through the rest of the spool-up; once it has all crumbled the hull climbs through it. With no lift nothing crumbles
    /// and the console says why; throttled down, the crumbling stops where it is. Dug at, built on or moved before any of it is cut, it is asked anew.
    /// </summary>
    void TickHeld(float dt)
    {
        PilotInput? hands = _strain;
        _strain = null;
        if (hands is not PilotInput input || !input.AnyThrust || Flight == null || Controller == null) return;
        if (!Flight.Lifts(Body, Controller.Zone, input, dt))
        {
            if ((ModeWarning ?? Controller.Stats.LiftWarning) is string why) Controller.Say(why);
            return;
        }
        if (_cut == null)
        {
            if (_refused > 0) return;
            if (_cutJob == null) _spool = 0;
            _spool++;
            if (_cutJob == null || _cutJob.There(Zone.Tick) && !_cutAsk.Still(this))
            {
                CutAsk ask = _cutAsk = new CutAsk(this, LiftRules);
                _cutJob = Zone.Later(_ =>
                {
                    var clock = Stopwatch.StartNew();
                    return (ask.Plan(), clock.Elapsed.TotalMilliseconds);
                }, CutLead + Structure.Count / CutBlocks, "a lift-off's cut");
                return;
            }
            if (!_cutJob.There(Zone.Tick)) return;
            (CutPlan plan, _planMs) = _cutJob.Task.Result;
            (_cutAsk, _cutJob) = (null, null);
            if (!plan.Ok || TrappedForHover(plan) is string)
            {
                Controller.Say(plan.Refusal ?? TrappedForHover(plan));
                _refused = 600; // asked again after a while: the player may have dug it out by hand
                return;
            }
            // (Never in less than half the spool-up, however often it was asked anew.)
            _spool = Math.Min(_spool, SpoolTicks / 2);
            (_cut, _cutFrom) = (plan, _spool);
        }
        _spool++;
        int due = (int)((long)_cut.Cells.Count * (_spool - _cutFrom) / (SpoolTicks - _cutFrom));
        if (due > _cutDone)
        {
            _cutLast = Zone.Edits.DigCells(_cut.Cells.GetRange(_cutDone, due - _cutDone));
            _cutDone = due;
            Crumble(_cutLast);
        }
        if (_spool < SpoolTicks) return;
        // Its bed is cut: the ground held flush off its faces goes with it, before the wait for the new collision. Drawn as if the cells its blocks stand in were
        // still solid, what of them stands out past a tilted hull's faces clung to it, and held it down.
        LetGoOfGround();
        _liftedFrom = null;
        Lifting = new LiftOff(this, _cut, _cutLast, _planMs);
        Body.Asleep = false;
        (_cut, _cutLast, _cutDone) = (null, null, 0);
    }

    /// <summary>What is planned or asked for of a cut goes: it stands somewhere else, or in another mode.</summary>
    void ForgetCut() => (_cut, _cutAsk, _cutJob, _cutLast, _cutDone) = (null, null, null, null, 0);

    /// <summary>
    /// Hover is a soft force (owner, 7 Dec: "It's trapped"): plates lift a hull only their ride height over what is under it.
    /// Keyed in deeper than that (the cut plan's climb, less its clear band: how far it must rise before every block's top is
    /// level with the ground that was over it), it can't lift off in Hover: nothing is cut, and the console says why. The
    /// player digs it out, or lifts it in Flight. Null when it isn't trapped.
    /// </summary>
    string TrappedForHover(CutPlan plan)
    {
        if (Structure.Mode != CoreMode.Hover || Flight.Stats is not { } stats) return null;
        float under = plan.Climb - LiftRules.ClearBand;
        return under > stats.RideHeight ? $"TRAPPED · TOO DEEP FOR HOVER · {under:F1} m UNDER · PLATES REACH {stats.RideHeight:F1} m" : null;
    }

    /// <summary>
    /// How long after its engines first lift it the cut is taken, ticks, and the blocks that take a tick more: by its size alone, so the same on every machine, and about three
    /// times what a worker needs for it (measured on a busy machine: 0.37 s for 119,000 blocks).
    /// </summary>
    const int CutLead = 5, CutBlocks = 2000;

    /// <summary>
    /// The cut along the straight climb from where a hull stands, under a set of rules (nothing is cut), asked on one tick: its blocks, where they are and the ground they
    /// could climb through are held as they are then, so a worker can plan it (<see cref="Plan"/>) whatever changes meanwhile (<see cref="Still"/>).
    /// </summary>
    sealed class CutAsk
    {
        readonly CapitalRules.LiftoffData _rules;
        readonly CellMap _blocks;
        readonly int _version;
        readonly N.Vector3 _origin;
        readonly N.Quaternion _turn;
        readonly GalHack.Terrain.Ground.AsNow _ground;

        public CutAsk(Vessel v, CapitalRules.LiftoffData rules)
        {
            (_rules, _blocks, _version, _origin, _turn) = (rules, new CellMap(v.Structure), v.Structure.Version, v.Body.WorldPoint(N.Vector3.Zero), v.Body.WorldRotation);
            if (_blocks.Count == 0) return;
            // The box it could climb through: its own, grown by the clearance (and by the foot of the wall round its bed), up as far as a climb is looked for.
            float room = rules.Margin > 0f ? rules.Margin + 2f : 1f;
            (N.Vector3 lo, N.Vector3 hi) = BoxOf(_blocks.Min, _blocks.Max);
            // The ground it stands in, through the world's Ground service (none there: nothing to cut).
            _ground = v.Zone.Grounds.Of(((lo + hi) * 0.5f).ToGodot())?.Now(lo - new N.Vector3(room), hi + new N.Vector3(room, room + rules.MaxClimb + rules.ClearBand + 2f, room));
        }

        N.Vector3 At(N.Vector3 local) => _origin + N.Vector3.Transform(local, _turn);

        /// <summary>The world's box round its cells from one to another, as it lies.</summary>
        (N.Vector3 Lo, N.Vector3 Hi) BoxOf(Int3 min, Int3 max)
        {
            N.Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            for (int k = 0; k < 8; k++)
            {
                N.Vector3 corner = At(new N.Vector3((k & 1) == 0 ? min.X - 0.5f : max.X + 0.5f, (k & 2) == 0 ? min.Y - 0.5f : max.Y + 0.5f, (k & 4) == 0 ? min.Z - 0.5f : max.Z + 0.5f) * _blocks.CellSize);
                (lo, hi) = (N.Vector3.Min(lo, corner), N.Vector3.Max(hi, corner));
            }
            return (lo, hi);
        }

        /// <summary>Whether the hull and the ground are as they were asked about: built on, moved or dug at, it must be asked anew.</summary>
        public bool Still(Vessel v) => v.Structure.Version == _version && v.Body.WorldPoint(N.Vector3.Zero) == _origin && v.Body.WorldRotation == _turn && _ground?.Still != false;

        /// <summary>
        /// The cut, each of its blocks a box. Any thread.
        /// </summary>
        public CutPlan Plan()
        {
            float cell = _blocks.CellSize;
            var boxes = new List<BlockBox>(_blocks.Count);
            var cells = new HashSet<Int3>(_blocks.Count);
            foreach (var (p, _) in _blocks.Cells()) cells.Add(p);
            foreach (Int3 p in cells) boxes.Add(new BlockBox(At(p.ToVector3() * cell), _turn, new N.Vector3(cell * 0.5f), cells.Contains(new Int3(p.X, p.Y - 1, p.Z))));
            return CutFree.Plan(boxes, _rules, Ground);
        }

        /// <summary>
        /// Whether any ground holds it, told at the first cell found: what its whole cut would say. Its lowest parts are asked first, and what stands over the ground not at all: a
        /// wreck of 40,000 blocks held by a corner asked after up to 73,000 cells of air before it came to the ground, 47 ms.
        /// </summary>
        public bool Held() => _ground != null && CutFree.Meets(LowestFirst(), _rules, Ground, _ground.Open);

        IEnumerable<BlockBox> LowestFirst()
        {
            float cell = _blocks.CellSize, round = MathF.Max(0f, _rules.Margin), over = round + _rules.MinClimb + MathF.Ceiling(MathF.Max(1f, _rules.ClearBand));
            var last = new Int3(Chunk.Size - 1, Chunk.Size - 1, Chunk.Size - 1);
            foreach (var (box, cells) in _blocks.ByChunk().Select(c => (Box: BoxOf(c.Origin, c.Origin + last), c.Cells)).OrderBy(c => c.Box.Lo.Y))
            {
                if (_ground.Open(TInt3.Floor(box.Lo - new N.Vector3(round)), TInt3.Floor(box.Hi + new N.Vector3(round, over, round)))) continue;
                foreach (Int3 p in cells) yield return new BlockBox(At(p.ToVector3() * cell), _turn, new N.Vector3(cell * 0.5f));
            }
        }

        TerrainDigging.Terrain.Verdict Ground(TInt3 c) => _ground?.Check(c, TerrainDigging.Terrain.EditKind.Tool) ?? TerrainDigging.Terrain.Verdict.AlreadyAir;
    }

    /// <summary>The ground falls away from the hull in grit and dust as it is cut.</summary>
    void Crumble(GalHack.Terrain.PlanetEdit edit)
    {
        int every = Math.Max(1, edit.Removed.Count / 8);
        for (int i = 0; i < edit.Removed.Count; i += every)
        {
            TInt3 c = edit.Removed[i].Cell;
            Zone.Dust.Puff(new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f), new Color(0.36f, 0.31f, 0.26f, 0.8f), 1.6f);
        }
    }

    /// <summary>Each tick while it climbs: capital-base's lift-off steps it against the surface's ground.</summary>
    void TickLift(float dt)
    {
        if (!LiftingOff || Flight == null) return;
        Lifting.Step(_ground ??= new SurfaceGround(this), dt);
    }

    SurfaceGround _ground;

    /// <summary>The surface as the ground a hull lifts off (its world's, read as it climbs): the terrain still rebuilding round the cut, the climb speed.</summary>
    sealed class SurfaceGround : ILiftGround
    {
        readonly Vessel _hull;
        public SurfaceGround(Vessel hull) => _hull = hull;
        int _ticks;
        /// <summary>The terrain streamer's queue, settling after the cut; it never empties while the land streams round a moving eye, so a second and a half at most.</summary>
        public int Pending => ++_ticks > 90 ? 0 : _hull.Zone.Streamer?.Pending ?? 0;
        public float ClimbSpeed => LiftRules.ClimbSpeed;
        public float TopSpeed(ILiftHull hull) => hull.Flight.Stats?.TopSpeed is float top && top > 0f ? top : 100f;
        public void Settle(ILiftHull hull) { }
    }
}
