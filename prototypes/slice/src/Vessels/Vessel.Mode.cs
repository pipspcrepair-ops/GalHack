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
            Zone.Edits?.ReleaseStructures(Body.Id);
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

    /// <summary>Every block anchored at or under the ground meets it flush (terrain-digging's rule 4).</summary>
    public void ClearGround()
    {
        if (Zone.Edits == null) return;
        var parts = GroundParts().SelectMany(g => g).ToList();
        if (parts.Count > 0) Zone.Edits.ClearForStructure(parts); // one edit for them all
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

    /// <summary>The blocks at and under the ground, grouped by the 16 m column of ground they stand in (so clearing can go a column a tick).</summary>
    public List<List<(TerrainDigging.Terrain.VolumeKey, TerrainDigging.Terrain.StructureVolume)>> GroundParts()
    {
        var groups = new SortedDictionary<(int, int), List<(TerrainDigging.Terrain.VolumeKey, TerrainDigging.Terrain.StructureVolume)>>();
        // (Standing upright, the cells one over another stand on one spot of ground: its height is asked for once.)
        bool upright = N.Vector3.Transform(N.Vector3.UnitY, Body.InParentRotation).Y > 0.999999f;
        var heights = new Dictionary<(int, int), float>();
        foreach (var (p, _) in Structure.Cells())
        {
            Vector3 at = ToWorld(StructureBridge.CellCenter(Structure, p));
            if (!upright || !heights.TryGetValue((p.X, p.Z), out float height))
            {
                height = Zone.Grounds.Natural(at.X, at.Z);
                if (upright) heights[(p.X, p.Z)] = height;
            }
            if (at.Y - Structure.Grid.CellSize > height) continue;
            var key = ((int)MathF.Floor(at.X / 16f), (int)MathF.Floor(at.Z / 16f));
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
            list.Add((GroundKey(p), VolumeOf(p)));
        }
        return groups.Values.ToList();
    }

    /// <summary>
    /// A block of a base reaching into the ground: the cells whose centres lie inside it are cleared
    /// and its volume registered, so the ground meets its faces flush (terrain-digging's rule 4).
    /// </summary>
    public void ClearGround(Int3 cell) => Zone.Edits?.ClearForStructure(GroundKey(cell), VolumeOf(cell));

    /// <summary>A base's block gone from a cell: the ground it held off its faces lets go of it (nothing for a structure not a base).</summary>
    public void ReleaseGround(Int3 cell)
    {
        if (IsBase) Zone.Edits?.ReleaseStructure(GroundKey(cell));
    }

    TerrainDigging.Terrain.StructureVolume VolumeOf(Int3 cell) =>
        new(Body.InParentPoint(StructureBridge.CellCenter(Structure, cell)), Body.InParentRotation, new N.Vector3(Structure.Grid.CellSize));

    /// <summary>A block's hold on the ground.</summary>
    public TerrainDigging.Terrain.VolumeKey GroundKey(Int3 cell) => new(Body.Id, cell.X, cell.Y, cell.Z);
}
