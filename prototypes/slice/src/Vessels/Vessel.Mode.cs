using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Items.Bridge;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using ShipHandling.Handling;
using Slice.Surface;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace Slice.Vessels;

/// <summary>
/// What a mode needs fitted, for the console's warning. A warning is all it is: nothing refuses a
/// mode, and a flying ship switched to a mode it isn't fitted for simply loses lift.
/// </summary>
public static class ModeFit
{
    public static string Name(CoreMode mode) => mode switch
    {
        CoreMode.Base => "BASE MODE",
        CoreMode.Hover => "HOVER MODE",
        _ => "FLIGHT MODE",
    };

    /// <summary>Every structure's core has all three modes.</summary>
    public static readonly CoreMode[] Modes = Enum.GetValues<CoreMode>();

    /// <summary>
    /// What's missing for a mode to hold a structure up and move it, or nothing. Base Mode needs
    /// nothing; Hover a command chair, hover plates with enough lift, thrusters and a capacitor bank that gives all it runs at
    /// once there (<see cref="StructureStats.AtOnceMW"/>); Flight a command chair, thrusters with enough upward thrust and that bank. <paramref name="carried"/> is
    /// the tonnes parked on it, which its lift has to carry too.
    /// </summary>
    public static List<string> Missing(Structure s, CoreMode mode, Tunables tunables, float gravity, float carried = 0f)
    {
        var missing = new List<string>();
        if (mode == CoreMode.Base) return missing;
        var spec = new StructureVessel(s, tunables, mode);
        HandlingStats stats = HandlingModel.Compute(spec, new FlightConditions(gravity, true), tunables, carried);
        StructureStats power = StructureStats.Compute(s);
        if (!s.Devices().Any(b => s.TypeOf(b.block).IsCommandChair)) missing.Add("command chair");
        if (mode == CoreMode.Hover)
        {
            if (spec.HoverEngines.Count == 0) missing.Add("hover plates");
            else if (!stats.CanLiftOff) missing.Add($"+{-stats.LiftMargin:F0} kN HOVER LIFT");
        }
        if (spec.Thrusters.Count == 0) missing.Add("thrusters");
        else if (power.AtOnceMW(mode, gravity, carried) - power.BankMW is > 1e-9 and var lacks) missing.Add($"+{lacks:F2} MW CAPACITOR"); // every device draws from the bank
        else if (mode != CoreMode.Hover && !stats.CanLiftOff) missing.Add($"+{-stats.LiftMargin:F0} kN UP THRUST");
        return missing;
    }

    /// <summary>The console's line for what's missing, or null when nothing is.</summary>
    public static string Warning(CoreMode mode, List<string> missing) =>
        missing.Count == 0 ? null : $"{Name(mode)} NEEDS: {string.Join(", ", missing).ToUpperInvariant()}";
}

/// <summary>
/// A core's mode on the body in the world. One value changes and no block does: a structure
/// anchors (Base Mode: a fixed body, walked on in the zone's world, nothing moves it), flies
/// (Flight Mode: the same hull as any vessel, on the flight model) or rides its hover plates near
/// the ground (Hover Mode: a hover tank, a land carrier, a mobile base). Nothing refuses a switch. A flying structure set to Base Mode cuts its engines,
/// falls until it lands and anchors there; in space it comes to rest and anchors as a station.
/// </summary>
public sealed partial class Vessel
{
    /// <summary>What a mode lacks on this structure, here (empty: nothing).</summary>
    public List<string> MissingFor(CoreMode mode) => ModeFit.Missing(Structure, mode, Zone.Data.Handling, Zone.Physics.Zone.Strength, Units.Tonnes(Body.Carried));

    /// <summary>The console's warning for the mode it is in, or null: worked out again only when the build or the mode changes.</summary>
    public string ModeWarning
    {
        get
        {
            var key = (Structure.Version, Structure.Mode, Body.Carried);
            if (key != _warned)
            {
                _warned = key;
                _warning = ModeFit.Warning(Structure.Mode, MissingFor(Structure.Mode));
            }
            return _warning;
        }
    }

    (int, CoreMode, float) _warned = (-1, CoreMode.Base, 0f);
    string _warning;

    /// <summary>In Base Mode but not anchored yet: still falling or coming to rest.</summary>
    public bool Unanchored => Structure.Mode == CoreMode.Base && !IsBase;

    /// <summary>Base Mode's cells of ground are still held off its faces: let go once it has lifted away.</summary>
    N.Vector3? _liftedFrom;

    /// <summary>The metres a hull rises off its footings before the ground it held is let go.</summary>
    const float LetGoAfter = 1f;

    /// <summary>Keyed into the ground: held where it stands (its controller doesn't simulate it) until lift-off has cut it free.</summary>
    bool _held;
    int _refused;

    /// <summary>Held keyed into the ground, or lifting off: its pilot's hands don't fly it (held, they strain it: <see cref="Strain"/>).</summary>
    public bool Held => _held || LiftingOff;

    /// <summary>Changes the core's mode, whatever the structure is doing. Every block stays exactly as it was.</summary>
    public void SwitchMode(CoreMode mode)
    {
        if (Structure.Core == null || Structure.Mode == mode) return;
        // The look doesn't change, so nothing is remeshed and nothing nearby is woken.
        var dirty = new HashSet<Int3>(Structure.DirtyChunks);
        Building.SetCoreMode(Structure, mode);
        Structure.DirtyChunks.Clear();
        Structure.DirtyChunks.UnionWith(dirty);
        if (IsBase && mode != CoreMode.Base) TakeFlight();
        RefreshLegs();
        TickMode();
    }

    /// <summary>Each tick: a craft nobody flies does what its mode does (<see cref="LeftAlone"/>), a structure in Base Mode anchors once it has come to rest, and a hull that has left its footings lets go of them.</summary>
    public void TickMode()
    {
        LeftAlone();
        // Keyed into the ground, it is held where it stands until lift-off has cut it free and it climbs (the ground crumbles first).
        if (_held)
        {
            if (_refused > 0) _refused--;
            if (Lifting == null) TickHeld(1f / 60f);
            else if (Lifting.Phase != CapitalBase.World.LiftOffPhase.Cutting) (Controller.Held, _held, _moved) = (false, false, true); // cut free: it climbs
        }
        TickLift(1f / 60f);
        if (_liftedFrom is N.Vector3 from && N.Vector3.DistanceSquared(Body.InParentPosition, from) > LetGoAfter * LetGoAfter)
        {
            _liftedFrom = null;
            LetGoOfGround();
        }
        if (!Unanchored || Controller == null) return;
        bool afloat = Zone.Physics.GravityAt(Body).LengthSquared() < 1e-6f;
        if (Controller.Frozen || afloat && Body.InParentVelocity.Length() < 0.2f)
        {
            Anchor();
            return;
        }
        // Nobody flies a falling base: no autopilot holds its course. In space it is brought to rest.
        if (Flight.Input.Seated == false) Flight.Input = PilotInput.Station;
    }

    /// <summary>A fixed structure becomes a hull on the flight model, landed where it stands until its pilot lifts it off.</summary>
    void TakeFlight()
    {
        if (Binding is FreeBinding) return;
        if (Binding is FixedBinding anchored)
        {
            SwapBody(new HullBinding(new CharacterBody3D { Name = anchored.Static.Name }, HullShapes));
            _liftedFrom = Body.InParentPosition;
        }
        Body.Kind = BodyKind.Vessel;
        Body.Motion = GalHack.Physics.Motion.Kinematic;
        Body.DragArea = StructureBridge.DragArea(Structure);
        Spec = new StructureVessel(Structure, Zone.Data.Handling);
        Flight = new HandlingFlight(Spec, Zone.Data.Handling);
        _legsKey = LegsKey();
        N.Quaternion rotation = Body.InParentRotation;
        Body.Controller = NewController();
        Controller.PlaceLanded(Body, Body.InParentPosition, MathX.Heading(rotation));
        Body.InParentRotation = rotation;
        // Switching mode never moves it (T1.16). Keyed into the ground, it stays held there until it lifts off.
        (Lifting, _cut, _cutLast, _cutDone) = (null, null, null, 0);
        Controller.Held = _held = KeyedIn();
        _moved |= !_held;
        Binding.Teleport();
        FollowPilot();
        Fx.Setup(this);
    }

    /// <summary>A hull at rest becomes a fixed structure where it stands: no more physics, and the ground keeps off its faces.</summary>
    void Anchor()
    {
        if (Binding is not HullBinding hull) return;
        Zone.Physics.Unpark(Body);
        SwapBody(new FixedBinding(new StaticBody3D { Name = hull.Hull.Name }));
        Body.Kind = BodyKind.Base;
        Body.Motion = GalHack.Physics.Motion.Fixed;
        Body.Controller = null;
        Body.InParentVelocity = N.Vector3.Zero;
        Body.InParentAngularVelocity = N.Vector3.Zero;
        Body.Asleep = false;
        Binding.Teleport();
        Spec = null;
        Flight = null;
        _liftedFrom = null;
        (_held, _moved) = (false, true);
        ClearGround();
        Fx.Setup(this);
    }

    /// <summary>Every block anchored at or under the ground meets it flush (terrain-digging's rule 4). With its <paramref name="rooms"/>, they are emptied of it too (<see cref="ClearGroundInSteps"/>).</summary>
    public void ClearGround(bool rooms = false)
    {
        if (Zone.Edits == null) return;
        var parts = GroundParts(rooms ? ToEmpty(Rooms) : null).SelectMany(g => g).ToList();
        if (parts.Count > 0) Zone.Edits.ClearForStructure(parts, rooms ? _inward : null); // one edit for them all
        if (!rooms) return;
        foreach (var before in BeforeDoors()) Zone.Edits.ClearAndLetGo(before);
        LetGoAt(_openings);
    }

    /// <summary>
    /// A base set down whole, or put back where it was: its blocks clear the ground they stand in and its rooms are emptied of it, by the one call (T4.5). Only what is inside a room
    /// goes, never past its walls, and the ground over a buried roof stays; then the ground before its doors (<see cref="BeforeDoors"/>). A step at a time: its rooms and what it stands in found,
    /// a 16 m column of it cleared a step, a door's way out a step, its openings.
    /// </summary>
    public IEnumerable<int> ClearGroundInSteps()
    {
        if (Zone.Edits == null) yield break;
        // Its rooms as its air has them, if it has asked for them already; all there is behind a hole in one on the worker too, as that costs many times what finding the rooms does.
        RoomReport known = _roomsJob == null && Structure.Openings == _roomsVersion ? _rooms : null;
        CellMap cells = known == null ? new CellMap(Structure) : null;
        var (min, max) = Structure.Bounds();
        int box = (max.X - min.X + 3) * (max.Y - min.Y + 3) * (max.Z - min.Z + 3);
        TickJob<List<Int3>> found = Zone.Later(_ => ToEmpty(known ?? GalHack.Structures.Rooms.Detect(cells)), EmptyLead + box / EmptyCells, "a base's rooms to empty");
        while (Zone.Arrived ? !found.Taken(Zone.Tick) : !found.Task.IsCompleted) yield return 0; // (a world still being made has no ticks yet)
        if (!Zone.Vessels.Contains(this)) yield break; // (taken down meanwhile)
        var columns = GroundParts(found.Task.Result);
        yield return 0;
        foreach (var column in columns)
        {
            Zone.Edits.ClearForStructure(column, _inward);
            yield return 0;
        }
        while (Zone.Infra?.Planning is { IsCompleted: false }) yield return 0; // (where the roads go, which a door's way out keeps off: long made but in a world still being made)
        foreach (var before in BeforeDoors())
        {
            Zone.Edits.ClearAndLetGo(before);
            yield return 0;
        }
        LetGoAt(_openings);
    }

    /// <summary>
    /// How long after a base is set down its rooms are emptied, ticks, and the cells of the box round it that take a tick more: by its size alone, so the same on every machine, and long
    /// enough for the worker to have found them whole, holes and all.
    /// </summary>
    const int EmptyLead = 5, EmptyCells = 2000;

    /// <summary>Every cell of a base's rooms (building's flood fill, the one its air uses), what is in line with a hole in one too, but none of a corner under a porch, more of whose faces are open than shut.</summary>
    static List<Int3> ToEmpty(RoomReport rooms) => rooms.Rooms.Select(r => r.Whole()).Where(w => w.Open <= w.Shut).SelectMany(w => w.Cells).Distinct().ToList();

    /// <summary>
    /// The cells of its rooms the ground is held out of, as its blocks hold it off their faces. Dug and let go of, the ground a floor's own blocks cleared would be drawn as it
    /// lay, up to 0.6 m over the floor: a cell is dug by its middle.
    /// </summary>
    readonly HashSet<Int3> _emptied = new();

    /// <summary>Those of them with nothing of the base on one side or more: in a doorway with no door, a window's hole, a gap in a wall.</summary>
    readonly List<Int3> _openings = new();

    /// <summary>The ground's cells with their middle on an edge where two of its outer walls meet inwards (an L's inside corner): they stay, as those on its outer faces do.</summary>
    readonly HashSet<TerrainDigging.Terrain.Int3> _inward = new();

    /// <summary>
    /// Where a room is open straight onto earth, the ground is let go of at that opening, as where a block is taken off, and is the side of a hole, standing in the wall's own thickness:
    /// held, the earth would end at the room's edge with nothing drawn or solid, a way in under the ground.
    /// </summary>
    void LetGoAt(IEnumerable<Int3> openings)
    {
        var by = openings.SelectMany(c => from x in Enumerable.Range(-1, 3) from y in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) select c + new Int3(x, y, z)).Where(c => _emptied.Contains(c) && !Structure.Has(c)).Distinct().ToList();
        var go = new HashSet<Int3>();
        var cut = new Dictionary<Int3, TerrainDigging.Terrain.StructureVolume>();
        var store = Zone.Planet.Terrain.Store;
        foreach (Int3 c in by)
            foreach (TerrainDigging.Terrain.Int3 dug in Zone.Edits.Held(GroundKey(c))?.CellsInside() ?? new())
                foreach (Int3 d in Dirs.All.Select(d => d.Vec()))
                {
                    TerrainDigging.Terrain.Int3 beside = new(dug.X + d.X, dug.Y + d.Y, dug.Z + d.Z);
                    if (!store.IsSolid(Zone.Planet.Terrain.Canonical(beside))) continue;
                    N.Vector3 face = (dug.Center + beside.Center) * 0.5f, half = new(0.45f);
                    if (Structure.Has(StructureBridge.CellAt(Structure, Body.InParentToLocal(face)))) continue; // (a wall stands between)
                    go.UnionWith(by.Where(o => VolumeOf(o).BoundsOverlap(face - half, face + half)));
                    // The rest of the cell goes on holding the ground a floor's own blocks cleared from being drawn over the floor: it draws back past the dug cell, no more.
                    if (Back(cut.TryGetValue(c, out var less) ? less : Zone.Edits.Held(GroundKey(c)).Value, dug.Center, beside.Center - dug.Center) is { } rest) cut[c] = rest;
                    else go.Add(c);
                }
        foreach (Int3 c in go)
        {
            _emptied.Remove(c);
            cut.Remove(c);
            Zone.Edits.ReleaseStructure(GroundKey(c));
        }
        if (cut.Count > 0) Zone.Edits.ClearForStructure(cut.Select(c => (GroundKey(c.Key), c.Value)).ToList());
    }

    /// <summary>A volume with its side towards <paramref name="way"/> drawn back to just past a point in it, or null where that leaves none of it.</summary>
    TerrainDigging.Terrain.StructureVolume? Back(TerrainDigging.Terrain.StructureVolume v, N.Vector3 past, N.Vector3 way)
    {
        N.Vector3 to = v.Local(v.Center + way), at = v.Local(past), lo = -v.Half, hi = v.Half;
        int k = MathF.Abs(to.X) >= MathF.Max(MathF.Abs(to.Y), MathF.Abs(to.Z)) ? 0 : MathF.Abs(to.Y) >= MathF.Abs(to.Z) ? 1 : 2;
        if (to[k] > 0f) hi[k] = MathF.Min(hi[k], at[k] - Hair);
        else lo[k] = MathF.Max(lo[k], at[k] + Hair);
        if (hi[k] - lo[k] < 0.1f) return null;
        N.Vector3 mid = (lo + hi) * 0.5f;
        return new TerrainDigging.Terrain.StructureVolume(v.Center + v.AxisX * mid.X + v.AxisY * mid.Y + v.AxisZ * mid.Z, Body.InParentRotation, hi - lo);
    }

    /// <summary>All the ground it held off its faces and out of its rooms let go of: it has lifted away, or is gone.</summary>
    public void LetGoOfGround()
    {
        _emptied.Clear();
        _openings.Clear();
        Zone.Edits?.ReleaseStructures(Body.Id);
    }

    /// <summary>The same for some of its cells (those put on a hulk where it lies: the rest of it lies in the ground as it fell).</summary>
    public void ClearGround(IEnumerable<Int3> cells)
    {
        if (Zone.Edits == null) return;
        var parts = cells.Where(AtGround).Select(p => (GroundKey(p), VolumeOf(p))).ToList();
        if (parts.Count > 0) Zone.Edits.ClearForStructure(parts);
    }

    /// <summary>Does a cell of it stand at or under the ground's natural height?</summary>
    bool AtGround(Int3 p)
    {
        Vector3 at = ToWorld(StructureBridge.CellCenter(Structure, p));
        return at.Y - Structure.Grid.CellSize <= Zone.Grounds.Natural(at.X, at.Z);
    }

    /// <summary>
    /// How far inside its outer faces a base set down whole stops clearing, m: less than anybody sees. Half of it is a whole number of the steps a float has at a world's far side, so a face two
    /// cells share stays on the very same spot for both, and every ground cell between them is one's or the other's.
    /// </summary>
    const float Hair = 1f / 64f;

    /// <summary>
    /// The blocks at and under the ground, grouped by the 16 m column of ground they stand in (so clearing can go a column a tick), and with them the cells of its
    /// <paramref name="rooms"/> to be emptied, if any are given.
    /// </summary>
    public List<List<(TerrainDigging.Terrain.VolumeKey, TerrainDigging.Terrain.StructureVolume)>> GroundParts(List<Int3> rooms = null)
    {
        var groups = new SortedDictionary<(int, int), List<(TerrainDigging.Terrain.VolumeKey, TerrainDigging.Terrain.StructureVolume)>>();
        // (Standing upright, the cells one over another stand on one spot of ground: its height is asked for once.)
        bool upright = N.Vector3.Transform(N.Vector3.UnitY, Body.InParentRotation).Y > 0.999999f;
        var heights = new Dictionary<(int, int), float>();
        var room = (rooms ?? new()).ToHashSet();
        bool Outside(Int3 p) => !room.Contains(p) && !Structure.Has(p);
        if (rooms != null)
        {
            _emptied.Clear();
            _openings.Clear();
            _inward.Clear();
        }
        foreach (var (p, inRoom) in Structure.Cells().Select(c => (c.pos, false)).Concat((rooms ?? new()).Select(c => (c, true))))
        {
            Vector3 at = ToWorld(StructureBridge.CellCenter(Structure, p));
            if (!upright || !heights.TryGetValue((p.X, p.Z), out float height))
            {
                height = Zone.Grounds.Natural(at.X, at.Z);
                if (upright) heights[(p.X, p.Z)] = height;
            }
            if (at.Y - Structure.Grid.CellSize > height) continue;
            if (inRoom && _emptied.Add(p) && Structure.Has(p)) continue; // (a machine or a ladder in a room clears its own)
            var key = ((int)MathF.Floor(at.X / 16f), (int)MathF.Floor(at.Z / 16f));
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
            if (rooms == null)
            {
                list.Add((GroundKey(p), VolumeOf(p)));
                continue;
            }
            // Set down whole, no further out than its walls: a ground cell with its middle on their outer face stays (a hair inside, as whose it is goes by the way the base is turned).
            N.Vector3 lo = new(Structure.Grid.CellSize * -0.5f), hi = -lo;
            bool open = false;
            foreach (Dir d in Dirs.All)
                if (Outside(p + d.Vec()))
                {
                    N.Vector3 inset = new N.Vector3(d.Vec().X, d.Vec().Y, d.Vec().Z) * Hair;
                    (lo, hi) = (N.Vector3.Max(lo, lo - inset), N.Vector3.Min(hi, hi - inset));
                    open = true;
                    foreach (Dir beside in Dirs.All)
                        if (d.Vec().Y == 0 && beside.Vec() is { Y: 0 } b && b.X * d.Vec().X + b.Z * d.Vec().Z == 0 && !Outside(p + b) && !Outside(p + d.Vec() + b)) Inward(p, d.Vec() + b);
                }
            if (open && inRoom) _openings.Add(p);
            list.Add((GroundKey(p), new(Body.InParentPoint(StructureBridge.CellCenter(Structure, p) + (lo + hi) * 0.5f), Body.InParentRotation, hi - lo)));
        }
        return groups.Values.ToList();

        // The block across the edge has nothing outside it to stop short of, and would take them where the base is turned so that they are its.
        void Inward(Int3 p, Int3 to)
        {
            N.Vector3 edge = Body.InParentPoint(StructureBridge.CellCenter(Structure, p) + new N.Vector3(to.X, 0f, to.Z) * (Structure.Grid.CellSize * 0.5f));
            var cell = TerrainDigging.Terrain.Int3.Floor(edge);
            if (MathF.Abs(cell.Center.X - edge.X) > Hair || MathF.Abs(cell.Center.Z - edge.Z) > Hair) return;
            for (int y = -1; y <= 1; y++)
                if (new TerrainDigging.Terrain.Int3(cell.X, cell.Y + y, cell.Z) is var at && MathF.Abs(at.Center.Y - edge.Y) <= Structure.Grid.CellSize * 0.5f) _inward.Add(at);
        }
    }

    /// <summary>
    /// A block of a base reaching into the ground: the cells whose centres lie inside it are cleared
    /// and its volume registered, so the ground meets its faces flush (terrain-digging's rule 4).
    /// </summary>
    public void ClearGround(Int3 cell) => Zone.Edits?.ClearForStructure(GroundKey(cell), VolumeOf(cell));

    /// <summary>A base's block gone from a cell: the ground it held off its faces lets go of it (nothing for a structure not a base, nor for one that stood in a room emptied of ground).</summary>
    public void ReleaseGround(Int3 cell)
    {
        if (!IsBase || Zone.Edits == null || _emptied.Contains(cell)) return;
        Zone.Edits.ReleaseStructure(GroundKey(cell));
        if (_emptied.Count > 0) LetGoAt(new[] { cell }); // (a hole in a room's wall)
    }

    TerrainDigging.Terrain.StructureVolume VolumeOf(Int3 cell) =>
        new(Body.InParentPoint(StructureBridge.CellCenter(Structure, cell)), Body.InParentRotation, new N.Vector3(Structure.Grid.CellSize));

    /// <summary>A block's hold on the ground.</summary>
    public TerrainDigging.Terrain.VolumeKey GroundKey(Int3 cell) => new(Body.Id, cell.X, cell.Y, cell.Z);
}
