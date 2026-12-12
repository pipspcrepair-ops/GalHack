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
/// wrecks open and shut with E, the same two leaves sliding apart, the same prompt (a wreck's dead door forced by hand), and on
/// structures that aren't wrecks they open for the sleepers in the world as they come up and shut behind them ("doors open for
/// the player faction on their own"). The block's own Open flag (building's) stays the truth for rooms, pathing and collision:
/// opening flips it at once so the way is clear while the leaves draw back; shutting flips it as the leaves meet, so nobody is
/// shut inside one.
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
        public Node3D Root;
        public MeshInstance3D A, B;
        public float Open, Target;
        public float Half;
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
    int _tick;
    static StandardMaterial3D _body, _band;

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
            s = Begin(v, cell, open);
        }
        s.Target = open ? 1f : 0f;
        if (open && !IsOpen(v, cell)) Flip(v, cell); // the way is clear at once
        Zone.Sfx.Play(PlanetSurface.Fx.Sfx.Sound.Clank, v.ToWorld(Centre(v, cell)), 1.1f, -14f);
        if (open) Opened++;
        else Shut++;
    }

    static void Flip(Vessel v, Int3 cell)
    {
        Building.Toggle(v.Structure, cell);
        v.ApplyEdits();
    }

    /// <summary>The two leaves, drawn while they move: each half of the block's leaf, drawing back into the frame.</summary>
    Slide Begin(Vessel v, Int3 cell, bool opening)
    {
        v.Structure.TryGet(cell, out Block b);
        float size = v.Structure.Grid.CellSize;
        _body ??= new StandardMaterial3D { AlbedoColor = new Color("f4a100"), Roughness = 0.6f, Metallic = 0.3f };
        _band ??= new StandardMaterial3D { AlbedoColor = new Color("2b2d42"), Roughness = 0.7f };
        Mat3 m = Orientations.Matrix(b.Rot);
        var basis = new Basis(m.X.ToVector3().ToGodot(), m.Y.ToVector3().ToGodot(), m.Z.ToVector3().ToGodot());
        var root = new Node3D { Name = "Door leaves", Transform = new Transform3D(basis, Centre(v, cell).ToGodot()) };
        v.Node.AddChild(root);
        // A door spanning several cells has leaves as wide and tall as all of them.
        Int3 n = SizeOf(v, cell);
        float half = 0.44f * size * n.X;
        // The block's leaf: x -0.44..0.44, y -0.5..0.46, z -0.1..0.1 of a cell (of the whole door).
        var leaf = new BoxMesh { Size = new Vector3(half, 0.96f * size * n.Y, 0.2f * size * n.Z) };
        var a = new MeshInstance3D { Mesh = leaf, MaterialOverride = _body };
        var c = new MeshInstance3D { Mesh = leaf, MaterialOverride = _body };
        root.AddChild(a);
        root.AddChild(c);
        var s = new Slide { Vessel = v, Cell = cell, Root = root, A = a, B = c, Half = half, Open = opening ? 0f : 1f };
        _slides[(v, cell)] = s;
        Pose(s, size);
        return s;
    }

    static void Pose(Slide s, float size)
    {
        // Sliding apart into the frame: each leaf narrows toward its side as it goes.
        float w = MathF.Max(0.02f, 1f - s.Open), y = -0.02f * size;
        s.A.Scale = new Vector3(w, 1f, 1f);
        s.B.Scale = new Vector3(w, 1f, 1f);
        s.A.Position = new Vector3(-s.Half * (0.5f + s.Open * 0.5f), y, 0f);
        s.B.Position = new Vector3(s.Half * (0.5f + s.Open * 0.5f), y, 0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        foreach (var (key, s) in _slides.ToList())
        {
            if (!GodotObject.IsInstanceValid(s.Root) || !s.Vessel.Structure.TryGet(s.Cell, out _))
            {
                if (GodotObject.IsInstanceValid(s.Root)) s.Root.QueueFree();
                _slides.Remove(key);
                continue;
            }
            // The block is the truth: opening flips it at once, so leaves opening on a shut block were shut from outside them (a
            // hand on the structure, a build edit) and follow it. Shutting on someone: it opens again (a door never shuts on anyone).
            if (s.Target > 0.5f && !IsOpen(s.Vessel, s.Cell)) s.Target = 0f;
            if (s.Target < 0.5f && InWay(s.Vessel, s.Cell))
            {
                s.Target = 1f;
                if (!IsOpen(s.Vessel, s.Cell)) Flip(s.Vessel, s.Cell);
            }
            s.Open = Mathf.MoveToward(s.Open, s.Target, dt * 2.5f);
            Pose(s, s.Vessel.Structure.Grid.CellSize);
            if (s.Open != s.Target) continue;
            if (s.Target < 0.5f && IsOpen(s.Vessel, s.Cell)) Flip(s.Vessel, s.Cell); // the leaves have met: solid again
            s.Root.QueueFree();
            _slides.Remove(key);
        }
        if (++_tick % 6 != 0) return;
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
                foreach (var (cell, block) in v.Structure.Blocks())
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
