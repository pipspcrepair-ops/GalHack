using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using Godot;
using PhysicsSandbox.Bridges;
using Slice.Surface;
using N = System.Numerics;

namespace Slice.Vessels;


/// <summary>
/// One door system with the places' doors, one a world (<see cref="SurfaceZone.Doors"/>): door blocks on its bases, vessels and
/// wrecks open and shut with E, the block's own leaf sliding apart into its frame, the same prompt (a wreck's dead door forced by hand), and on
/// structures that aren't wrecks they open for the sleepers in the world as they come up and shut behind them ("doors open for
/// the player faction on their own"). The block's own Open flag (building's) stays the truth for rooms, pathing and collision:
/// opening flips it at once so the way is clear while the leaves draw back; shutting flips it as the leaves meet, so nobody is
/// shut inside one. What moves is the structure's to draw (<see cref="GalHack.Structures.Structure.AjarAt"/>): this only says how far open each door is.
/// </summary>
public partial class BlockDoors : Node3D, ILookTargets
{
    /// <summary>A door block a look met: its structure and its cell.</summary>
    public sealed record Door(Vessel Vessel, Int3 Cell);

    /// <summary>The world whose doors these are.</summary>
    public SurfaceZone Zone;

    /// <summary>Where the sleepers in its world stand (feet): doors open for them and never shut on them.</summary>
    public Func<IEnumerable<Vector3>> Feet;

    public const float OpenRange = 2.6f, ShutRange = 3.4f;

    sealed class Slide
    {
        public Vessel Vessel;
        public Int3 Cell;
        public float Open, Target;
    }

    sealed class Known
    {
        public int Version = -1;
        public readonly List<Int3> Doors = new();
    }

    readonly Dictionary<(Vessel, Int3), Slide> _slides = new();
    readonly Dictionary<Vessel, Known> _known = new();
    /// <summary>Doors you shut by hand while beside them: they stay shut until you have stepped away.</summary>
    readonly HashSet<(Vessel, Int3)> _heldShut = new();

    /// <summary>How near the nearest sleeper's middle is to a door's, m (infinity with nobody in the world).</summary>
    float Nearest(Vessel v, Int3 cell)
    {
        Vector3 c = v.ToWorld(Centre(v, cell));
        float d = float.PositiveInfinity;
        foreach (Vector3 feet in Feet()) d = MathF.Min(d, c.DistanceTo(feet + Vector3.Up * 0.9f));
        return d;
    }

    /// <summary>Whether anyone is in a door's doorway or its leaves' way.</summary>
    bool InWay(Vessel v, Int3 cell) => Nearest(v, cell) < Reach(v, cell) + Slice.Player.Survivor.Radius + 0.1f;

    /// <summary>A door's middle, structure metres: all of it, when it spans several cells.</summary>
    static N.Vector3 Centre(Vessel v, Int3 cell) =>
        v.Structure.TryGetBlock(cell, out Int3 anchor, out Block b) ? StructureBridge.BlockCenter(v.Structure, anchor, b) : StructureBridge.CellCenter(v.Structure, cell);

    /// <summary>A door's size in cells, in its own frame (one cell for most).</summary>
    static Int3 SizeOf(Vessel v, Int3 cell) => v.Structure.TryGet(cell, out Block b) ? v.Structure.TypeOf(b).Size : GalHack.Structures.Footprint.One;

    /// <summary>Half a door's widest side, m.</summary>
    static float Reach(Vessel v, Int3 cell)
    {
        Int3 n = SizeOf(v, cell);
        return v.Structure.Grid.CellSize * 0.5f * Math.Max(n.X, Math.Max(n.Y, n.Z));
    }

    /// <summary>
    /// Every how many of its world's ticks the doors look for sleepers near: on the world's own tick (<see cref="SurfaceZone.Tick"/>,
    /// counted from its arrival), never a count of this node's own, which began while the world was still being made on a worker, so
    /// its phase was the machine's (T2.12: a bunker's door opened some ticks apart in two runs of one seed, and its shapes with it).
    /// </summary>
    const int LookEvery = 6;

    /// <summary>Times a door has opened or shut for you (tests).</summary>
    public int Opened { get; private set; }
    public int Shut { get; private set; }

    public static bool IsOpen(Vessel v, Int3 cell) => v.Structure.TryGet(cell, out Block b) && v.Structure.TypeOf(b).IsDoor && b.Open;

    public override void _Ready() => Feet ??= () => Zone.Sleepers.Select(s => s.Body.WorldFeet);

    /// <summary>E on a door block: open or shut it (a wreck's dead door forced by hand). True if it was a door.</summary>
    public bool Use(Vessel v, Int3 cell)
    {
        if (!v.Structure.TryGetBlock(cell, out cell, out Block b) || !v.Structure.TypeOf(b).IsDoor) return false;
        bool open = Opening(v, cell);
        Set(v, cell, !open);
        if (open) _heldShut.Add((v, cell));
        else _heldShut.Remove((v, cell));
        return true;
    }

    /// <summary>Open, or opening (its leaves drawing back): what E, the prompt and opening for the sleepers all read. Never while the block is shut (opening flips it at once).</summary>
    public bool Opening(Vessel v, Int3 cell) => IsOpen(v, cell) && (!_slides.TryGetValue((v, cell), out Slide s) || s.Target > 0.5f);

    public override void _EnterTree() => WorldQuery.Of(this).Add(this);
    public override void _ExitTree() => WorldQuery.Of(this).Remove(this);

    /// <summary>The door block a look meets within reach, open or shut (an open one has no collision for a ray to meet): a ball as wide as the door round its middle.</summary>
    bool ILookTargets.Along(uint layers, Vector3 eye, Vector3 dir, float reach, out LookTarget hit)
    {
        hit = default;
        if ((layers & Layers.Usable) == 0) return false;
        Door best = null;
        float nearest = reach;
        foreach (var (v, k) in _known)
        {
            if (v.Body.Kind == BodyKind.Wreck) continue; // (a hulk lying on a planet keeps its doors working)
            foreach (Int3 cell in k.Doors)
            {
                Vector3 c = v.ToWorld(Centre(v, cell));
                float along = (c - eye).Dot(dir);
                if (along < 0f || along > nearest || (eye + dir * along - c).Length() > Reach(v, cell)) continue;
                nearest = along;
                best = new Door(v, cell);
            }
        }
        if (best == null) return false;
        hit = new LookTarget(nearest, -dir, best);
        return true;
    }

    void Set(Vessel v, Int3 cell, bool open)
    {
        if (!_slides.TryGetValue((v, cell), out Slide s))
        {
            if (IsOpen(v, cell) == open) return;
            _slides[(v, cell)] = s = new Slide { Vessel = v, Cell = cell, Open = open ? 0f : 1f };
            v.Structure.SetAjar(cell, (s.Open, s.Open));
        }
        Head(s, open);
        if (open && !IsOpen(v, cell)) Flip(v, cell); // the way is clear at once
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, v.ToWorld(Centre(v, cell)), 1.1f, -14f);
        if (open) Opened++;
        else Shut++;
    }

    /// <summary>Sends a door's leaves open or shut, and the light that comes through it with them.</summary>
    void Head(Slide s, bool open)
    {
        s.Target = open ? 1f : 0f;
        s.Vessel.Structure.SetShutting(s.Cell, !open);
        if (SkyLight.Stands(s.Vessel)) Zone.Light?.DoorMoves();
    }

    static void Flip(Vessel v, Int3 cell)
    {
        Building.Toggle(v.Structure, cell);
        v.ApplyEdits();
    }

    /// <summary>A door's leaves have stopped: it stands as its block does.</summary>
    static void Stop(GalHack.Structures.Structure of, Int3 cell)
    {
        of.SetAjar(cell, null);
        of.SetShutting(cell, false);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Zone.Arrived) return; // its world not yet arrived (its one readiness signal): no tick of its own yet
        float dt = (float)delta;
        foreach (var (key, s) in _slides.ToList())
        {
            GalHack.Structures.Structure of = s.Vessel.Structure;
            if (!GodotObject.IsInstanceValid(s.Vessel.Node) || !of.TryGet(s.Cell, out Block b) || !of.TypeOf(b).IsDoor)
            {
                Stop(of, s.Cell);
                _slides.Remove(key);
                continue;
            }
            // The block is the truth: opening flips it at once, so leaves opening on a shut block were shut from outside them (a
            // hand on the structure, a build edit) and follow it. Shutting on someone: it opens again (a door never shuts on anyone).
            if (s.Target > 0.5f && !IsOpen(s.Vessel, s.Cell)) Head(s, false);
            if (s.Target < 0.5f && (s.Open > 0f || IsOpen(s.Vessel, s.Cell)) && InWay(s.Vessel, s.Cell))
            {
                Head(s, true);
                if (!IsOpen(s.Vessel, s.Cell)) Flip(s.Vessel, s.Cell);
            }
            float was = s.Open;
            s.Open = Mathf.MoveToward(s.Open, s.Target, dt * 2.5f);
            of.SetAjar(s.Cell, (was, s.Open));
            if (s.Open != s.Target) continue;
            if (s.Target < 0.5f && IsOpen(s.Vessel, s.Cell)) Flip(s.Vessel, s.Cell); // the leaves have met: solid again
            if (was != s.Open) continue; // (the last of its way is drawn over this tick)
            Stop(of, s.Cell);
            _slides.Remove(key);
        }
        if (Zone.Tick % LookEvery != 0) return;
        foreach (Vessel v in Zone.Vessels)
        {
            if (v.Body.Kind == BodyKind.Wreck || v.Structure.Count == 0) continue; // your own bases and vessels, and hulks on the ground
            var (min, max) = v.Structure.Bounds();
            float reach = (max - min).ToVector3().Length() * v.Structure.Grid.CellSize * 0.6f + ShutRange + 2f;
            Vector3 at = v.Body.WorldPosition.ToGodot();
            if (!Feet().Any(f => at.DistanceTo(f) <= reach)) continue;
            if (!_known.TryGetValue(v, out Known k)) _known[v] = k = new Known();
            if (k.Version != v.Structure.Version)
            {
                k.Version = v.Structure.Version;
                k.Doors.Clear();
                foreach (var (cell, block) in v.Structure.Devices())
                    if (v.Structure.TypeOf(block).IsDoor) k.Doors.Add(cell);
            }
            foreach (Int3 cell in k.Doors)
            {
                float d = Nearest(v, cell);
                bool open = Opening(v, cell);
                if (d > ShutRange) _heldShut.Remove((v, cell));
                if (d < OpenRange && !open && !_heldShut.Contains((v, cell))) Set(v, cell, true);
                else if (d > ShutRange && open) Set(v, cell, false);
            }
        }
    }

    /// <summary>Is any door on a structure near a sleeper standing open? Only then are its outer doors' force fields worked out (the rooms' <see cref="RoomReport.FieldDoors"/>).</summary>
    public bool AnyOpen(Vessel v)
    {
        if (!_known.TryGetValue(v, out Known k)) return false;
        foreach (Int3 cell in k.Doors)
            if (IsOpen(v, cell)) return true;
        return false;
    }
}
