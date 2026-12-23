using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalHack.Physics;
using GalHack.Physics.Engine;
using GalHack.Structures;
using ShipHandling.Handling;
using GVector3 = Godot.Vector3;
using N = System.Numerics;
using Structure = GalHack.Structures.Structure;

namespace PhysicsSandbox.Bridges;

/// <summary>
/// The bridge between building's structure core and the shared physics module: a structure's
/// mass and centre of mass, its per-chunk colliders, the room a body needs, its interior (for
/// boarding), and the handling model's view of its components. Pure translation, no rules.
/// </summary>
public static class StructureBridge
{
    public static Structure LoadBlueprint(string path, Catalogue catalogue)
    {
        Structure s = Blueprint.Load(File.ReadAllText(path), catalogue, out List<string> errors);
        if (errors.Count > 0 || s == null)
            throw new InvalidDataException($"{Path.GetFileName(path)}: {string.Join("; ", errors)}");
        s.DirtyChunks.Clear();
        return s;
    }

    public static float CellSize(Structure s) => s.Grid.CellSize;

    /// <summary>A cell's centre in the structure's frame, metres. Cell (0,0,0) is centred on the origin.</summary>
    public static N.Vector3 CellCenter(Structure s, Int3 p) => p.ToVector3() * s.Grid.CellSize;

    /// <summary>A block's centre in the structure's frame, metres: the middle of all its cells when it spans several.</summary>
    public static N.Vector3 BlockCenter(Structure s, Int3 anchor, in Block b) => s.CentreOf(anchor, b) * s.Grid.CellSize;

    /// <summary>The cell a structure-frame point falls in.</summary>
    public static Int3 CellAt(Structure s, N.Vector3 local) => Int3.Round(local / s.Grid.CellSize);

    /// <summary>Total mass (kg) and centre of mass, from every block's own mass at its cell, plus cargo at the containers.</summary>
    public static MassProperties Mass(Structure s)
    {
        var sums = new MassSums();
        var containers = new List<N.Vector3>();
        foreach (var (key, chunk) in s.Chunks)
        {
            Weight own = chunk.Counted((s, key), Weigh);
            sums.Add(own.Blocks);
            containers.AddRange(own.Containers);
        }
        float cargo = Units.Kilograms((float)(s.CargoSu * s.Catalogue.CargoMassPerSu));
        if (cargo > 0f)
            foreach (N.Vector3 c in containers) sums.Add(c, cargo / containers.Count);
        return sums.About(s.Grid.CellSize);
    }

    /// <summary>What a chunk's blocks weigh, and where its containers are.</summary>
    sealed record Weight(MassSums Blocks, List<N.Vector3> Containers);

    static Weight Weigh(Chunk chunk, (Structure S, Int3 Key) of)
    {
        var w = new Weight(new MassSums(), new List<N.Vector3>());
        foreach (ushort i in chunk.Filled)
        {
            Block b = chunk.Cells[i];
            if (b.IsFiller) continue;
            Int3 p = Structure.ChunkOrigin(of.Key) + Chunk.At(i);
            w.Blocks.Add(MassPoint(of.S, p, b), Units.Kilograms(of.S.StatsOf(b).Mass));
            if (of.S.TypeOf(b).IsContainer) w.Containers.Add(BlockCenter(of.S, p, b));
        }
        return w;
    }

    /// <summary>
    /// Where a block's own mass sits: a full cell's middle, but a fitting (a lamp plate on a wall's face) is where its parts are, so
    /// a lamp cut off lies as the thin plate it is and its centre of mass is inside it, not a cell's width away. A door weighs at its
    /// middle however it stands: its leaf slides into its frame either side, and a swing moves no mass.
    /// </summary>
    static N.Vector3 MassPoint(Structure s, Int3 p, Block b)
    {
        BlockType t = s.LookOf(b);
        N.Vector3 centre = BlockCenter(s, p, b);
        if (t.IsArmor || t.IsDoor || (s.IsSolid(b) && t.Collide != Collide.Parts) || t.Parts == null || t.Parts.Count == 0) return centre;
        float volume = 0f;
        N.Vector3 sum = N.Vector3.Zero;
        foreach (Part part in t.Parts)
        {
            N.Vector3 size = part.Max - part.Min;
            float v = MathF.Max(1e-6f, MathF.Abs(size.X * size.Y * size.Z));
            sum += (part.Min + part.Max) * 0.5f * v;
            volume += v;
        }
        N.Vector3 local = sum / volume;
        return centre + Orientations.Matrix(b.Rot).Apply(local * t.Size.ToVector3()) * s.Grid.CellSize; // parts span the whole footprint
    }

    /// <summary>Colliders for some of a structure's chunks (all of them when <paramref name="chunks"/> is null).</summary>
    public static List<ChunkColliders> Colliders(Structure s, IEnumerable<Int3> chunks = null, bool fittings = false)
    {
        var list = new List<ChunkColliders>();
        foreach (Int3 c in chunks ?? s.Chunks.Keys)
            list.Add(ChunkColliders(s, c, fittings));
        return list;
    }

    /// <summary>
    /// One chunk: full cells (cubes, cell-colliding components) merged into boxes; a convex hull per part of each shaped
    /// block; part boxes for components that collide by their parts; each door on its own (<see cref="DoorCollider"/>: a swing
    /// switches it and leaves the chunk's be). Ladders and lights don't collide, while they hang on something you walk through: a body that is loose
    /// (a wreck, cut off and free) asks for <paramref name="fittings"/>, and every part of them then collides in its real shape,
    /// so a lamp cut off a wall lies on the ground instead of falling through it.
    /// </summary>
    public static ChunkColliders ChunkColliders(Structure s, Int3 chunk, bool fittings = false)
    {
        var result = new ChunkColliders { Chunk = new ChunkKey(chunk.X, chunk.Y, chunk.Z) };
        float cell = s.Grid.CellSize;
        if (s.Chunks.TryGetValue(chunk, out Chunk data))
        {
            var solid = new bool[StructureCollision.ChunkSize * StructureCollision.ChunkSize * StructureCollision.ChunkSize];
            var merged = new HashSet<Int3>();
            Int3 origin = Structure.ChunkOrigin(chunk);
            for (int i = 0; i < Chunk.Volume; i++)
            {
                Block b = data.Cells[i];
                if (b.IsEmpty) continue;
                var local = new Int3(i & Chunk.Mask, (i >> Chunk.Bits) & Chunk.Mask, i >> (2 * Chunk.Bits));
                Int3 p = origin + local;
                BlockType t = s.LookOf(b);
                Mat3 rot = Orientations.Matrix(b.Rot);
                if (t.IsDoor)
                {
                    if (!b.IsFiller) result.Doors.Add(Door(s, p, b));
                    continue;
                }
                if (!s.IsSolid(b))
                {
                    if (!fittings || t.IsArmor || t.Parts == null) continue;
                    foreach (Part part in t.Parts)
                    {
                        if (!part.Shows(b)) continue; // as the block stands (a door's leaf, a cryopod's lid, a mode's piece)
                        N.Vector3 a = rot.Apply(part.Min), z = rot.Apply(part.Max);
                        N.Vector3 min = N.Vector3.Min(a, z), max = N.Vector3.Max(a, z);
                        result.Boxes.Add(new BoxCollider((p.ToVector3() + (min + max) * 0.5f) * cell, (max - min) * cell));
                    }
                    continue;
                }
                if (t.IsArmor && !s.ShapeOf(b).IsCube)
                {
                    // Shaped blocks: a convex hull per part, each over a straight run of the same shape and
                    // turn along the axis the shape is a prism on (a roof edge of slopes is one hull, not
                    // sixteen). Convex hulls cost far more than boxes to sweep.
                    if (!merged.Add(p)) continue;
                    ShapeDef shape = s.ShapeOf(b);
                    Int3 last = p;
                    if (ExtrusionAxis(shape) is int axis)
                    {
                        Int3 step = rot.Apply(Int3.Zero.With(axis, 1));
                        if (step.X + step.Y + step.Z < 0) step = -step;
                        for (Int3 q = p + step; Structure.ChunkOf(q) == chunk && s.TryGet(q, out Block n) && n.Type == b.Type
                             && n.Shape == b.Shape && n.Rot == b.Rot && !merged.Contains(q); q += step)
                        {
                            merged.Add(q);
                            last = q;
                        }
                    }
                    foreach (ShapePart part in shape.Parts)
                        result.Hulls.Add(new HullCollider(Hull(part, p, last, rot, cell)));
                }
                else if (!t.IsArmor && t.Collide == Collide.Parts)
                {
                    // A block spanning several cells: its parts, stretched over all of them, from the anchor only.
                    if (b.IsFiller) continue;
                    foreach (Part part in t.Parts)
                    {
                        if (!part.Shows(b)) continue; // as the block stands (a door's leaf, a cryopod's lid, a mode's piece)
                        N.Vector3 a = rot.Apply(Footprint.PartPoint(t, part.Min)), z = rot.Apply(Footprint.PartPoint(t, part.Max));
                        N.Vector3 min = N.Vector3.Min(a, z), max = N.Vector3.Max(a, z);
                        result.Boxes.Add(new BoxCollider((p.ToVector3() + (min + max) * 0.5f) * cell, (max - min) * cell));
                    }
                }
                else solid[local.X + 16 * (local.Y + 16 * local.Z)] = true;
            }
            StructureCollision.AddBoxes(result, result.Chunk, solid, cell);
        }
        result.Hash = StructureCollision.Hash(result);
        return result;
    }

    /// <summary>A shaped block's part from one cell to another in line with it, corner by corner. (On its own: its lambdas in the loop over the cells made a closure for every cell there is.)</summary>
    static N.Vector3[] Hull(ShapePart part, Int3 first, Int3 last, Mat3 rot, float cell) =>
        part.Points.Select(q => (first.ToVector3() + rot.Apply(q)) * cell)
            .Concat(last == first ? Enumerable.Empty<N.Vector3>() : part.Points.Select(q => (last.ToVector3() + rot.Apply(q)) * cell))
            .ToArray();

    /// <summary>A plate this thin (m) is walked over as the deck it lies on: a body's feet would be lifted off the deck to clear it.</summary>
    const float Plate = 0.005f;
    static bool Underfoot(BoxCollider x) => MathF.Min(x.Size.X, MathF.Min(x.Size.Y, x.Size.Z)) < Plate;

    /// <summary>A door's own colliders: shut, all its cells; open, its frame as it is drawn (its jambs and head; its sill lies flat on the deck, and nothing meets it).</summary>
    static DoorCollider Door(Structure s, Int3 p, in Block b)
    {
        BlockType t = s.LookOf(b);
        Mat3 rot = Orientations.Matrix(b.Rot);
        float cell = s.Grid.CellSize;
        BoxCollider Over(N.Vector3 lo, N.Vector3 hi)
        {
            N.Vector3 a = rot.Apply(Footprint.PartPoint(t, lo)), z = rot.Apply(Footprint.PartPoint(t, hi)), min = N.Vector3.Min(a, z), max = N.Vector3.Max(a, z);
            return new BoxCollider((p.ToVector3() + (min + max) * 0.5f) * cell, (max - min) * cell);
        }
        return new DoorCollider((p.X, p.Y, p.Z), Over(new N.Vector3(-0.5f), new N.Vector3(0.5f)),
            t.Parts.Where(x => !x.ClosedOnly).Select(x => Over(x.Min, x.Max)).Where(x => !Underfoot(x)).ToArray(), b.Open);
    }

    /// <summary>The doors swung since last asked, each one's own collision switched to how it stands now in every one of <paramref name="shapes"/>: all that a swing does to a body.</summary>
    public static List<(Int3 Anchor, Block Door)> Swing(Structure s, params StructureShapes[] shapes)
    {
        var swung = new List<(Int3, Block)>();
        foreach (Int3 p in s.Swung)
        {
            if (!s.TryGet(p, out Block b) || b.IsFiller || !s.TypeOf(b).IsDoor) continue;
            Int3 c = Structure.ChunkOf(p);
            foreach (StructureShapes on in shapes) on.Swing(new ChunkKey(c.X, c.Y, c.Z), (p.X, p.Y, p.Z), b.Open);
            swung.Add((p, b));
        }
        s.Swung.Clear();
        return swung;
    }

    static readonly Dictionary<ShapeDef, int?> Extrusions = new();

    /// <summary>
    /// The block-local axis a shape is a prism along (every point of every part sits on one of the
    /// two cell faces of that axis, with its twin on the other), or null. Runs along it stay convex.
    /// </summary>
    static int? ExtrusionAxis(ShapeDef shape)
    {
        lock (Extrusions)
        {
            if (Extrusions.TryGetValue(shape, out int? known)) return known;
            int? found = null;
            for (int axis = 0; axis < 3 && found == null; axis++)
            {
                bool prism = true;
                foreach (ShapePart part in shape.Parts)
                    foreach (N.Vector3 q in part.Points)
                    {
                        float c = Geometry.Get(q, axis);
                        N.Vector3 twin = Geometry.Set(q, axis, -c);
                        prism &= MathF.Abs(MathF.Abs(c) - 0.5f) < 1e-4f && part.Points.Any(o => N.Vector3.DistanceSquared(o, twin) < 1e-8f);
                    }
                if (prism) found = axis;
            }
            Extrusions[shape] = found;
            return found;
        }
    }

    /// <summary>
    /// The room a structure body needs, for stuck checks: feet at its keel, as tall as it is,
    /// as wide as half its larger horizontal extent.
    /// </summary>
    public static StuckShape ShapeOf(Structure s)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        float bottom = (min.Y - 0.5f) * cell, top = (max.Y + 0.5f) * cell;
        float radius = MathF.Max(max.X - min.X + 1, max.Z - min.Z + 1) * cell * 0.5f;
        return new StuckShape(top - bottom, radius, -bottom);
    }

    /// <summary>A rough drag area: frontal area times a bluff-body drag coefficient.</summary>
    public static float DragArea(Structure s)
    {
        var (min, max) = s.Bounds();
        float cell = s.Grid.CellSize;
        return (max.X - min.X + 1) * (max.Y - min.Y + 1) * cell * cell * Body.DragCoefficient;
    }

    /// <summary>Every box that makes up a loose structure's shape, structure frame, metres: solid cells whole, fittings and parts as their parts.</summary>
    public static IEnumerable<(N.Vector3 Min, N.Vector3 Max)> ShapeBoxes(Structure s)
    {
        float cell = s.Grid.CellSize;
        foreach (var (p, b) in s.Blocks())
        {
            N.Vector3 centre = CellCenter(s, p);
            BlockType t = s.LookOf(b);
            if (s.IsSolid(b) && t.Collide != Collide.Parts)
            {
                yield return (centre - new N.Vector3(cell * 0.5f), centre + new N.Vector3(cell * 0.5f));
                continue;
            }
            Mat3 rot = Orientations.Matrix(b.Rot);
            foreach (Part part in t.Parts)
            {
                if (!part.Shows(b)) continue; // as the block stands (a door's leaf, a cryopod's lid, a mode's piece)
                N.Vector3 lo = rot.Apply(part.Min), hi = rot.Apply(part.Max);
                yield return (centre + N.Vector3.Min(lo, hi) * cell, centre + N.Vector3.Max(lo, hi) * cell);
            }
        }
    }

    /// <summary>The size of the box round a loose structure's real shape, m: what the wind meets (<see cref="Body.WindArea"/>).</summary>
    public static N.Vector3 DragBox(Structure s)
    {
        N.Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var (lo, hi) in ShapeBoxes(s))
        {
            min = N.Vector3.Min(min, lo);
            max = N.Vector3.Max(max, hi);
        }
        return max.X >= min.X ? max - min : N.Vector3.Zero;
    }

    /// <summary>Where the first command chair's seat is (structure frame, metres), or the origin if there is none.</summary>
    public static N.Vector3 SeatOf(Structure s)
    {
        foreach (var (p, b) in s.Blocks())
            if (s.TypeOf(b).IsCommandChair) return SeatPoint(s, p, b);
        return N.Vector3.Zero;
    }

    /// <summary>Where a chair's sitter rests and where their eyes are (structure frame, metres), from the chair's data.</summary>
    public static N.Vector3 SeatPoint(Structure s, Int3 anchor, in Block b) => s.PointOf(anchor, b, s.TypeOf(b).Seat) * s.Grid.CellSize;
    public static N.Vector3 EyePoint(Structure s, Int3 anchor, in Block b) => s.PointOf(anchor, b, s.TypeOf(b).Eye) * s.Grid.CellSize;
}

/// <summary>
/// The handling model's view of a structure: its mass, and its thrusters, gyros, hover pads and
/// landing legs as component data. Thrust, torque, hover lift, ride height and leg length are each
/// block's own, from the building data. Mass is the structure's whole mass, so the handling
/// model's thrust / mass is exactly the build's.
/// </summary>
public sealed class StructureVessel : IVesselStructure
{
    readonly Structure _s;
    readonly Tunables _t;
    readonly CoreMode? _as;
    int _version = -1;
    CoreMode _mode;

    readonly List<ThrusterSpec> _thrusters = new();
    readonly List<GyroSpec> _gyros = new();
    readonly List<HoverEngineSpec> _hover = new();
    readonly List<GearSpec> _gear = new();
    float _mass;
    bool _hoverMode;
    GVector3 _cockpit;

    /// <param name="asMode">Reads the structure as if its core were in this mode, to ask what that mode would do; null: its own mode.</param>
    public StructureVessel(Structure structure, Tunables tunables, CoreMode? asMode = null)
    {
        _s = structure;
        _t = tunables;
        _as = asMode;
        Refresh();
    }

    public Structure Structure => _s;
    public string Name => _s.Name;

    public bool HoverMode { get { Refresh(); return _hoverMode; } }
    public float HullMass { get { Refresh(); return _mass; } }
    public float CargoMass => 0f;
    public IReadOnlyList<ThrusterSpec> Thrusters { get { Refresh(); return _thrusters; } }
    public IReadOnlyList<GyroSpec> Gyros { get { Refresh(); return _gyros; } }
    public IReadOnlyList<HoverEngineSpec> HoverEngines { get { Refresh(); return _hover; } }
    public IReadOnlyList<GearSpec> LandingGear { get { Refresh(); return _gear; } }
    public IReadOnlyList<HullBlock> Blocks => Array.Empty<HullBlock>();
    public GVector3 Cockpit { get { Refresh(); return _cockpit; } }
    public int Revision => _s.Version;

    /// <summary>Hover plate positions for the shared hover controller: the bottom face of each plate (none outside Hover Mode).</summary>
    public N.Vector3[] HoverPoints => HoverEngines.Select(h => new N.Vector3(h.Position.X, h.Position.Y, h.Position.Z)).ToArray();

    /// <summary>Landing pads for the shared gear, each on the bottom face of its block. They stay folded in Hover Mode.</summary>
    public GearLeg[] Legs => HoverMode ? Array.Empty<GearLeg>() : LandingGear.Select(g => new GearLeg(new N.Vector3(g.Position.X, g.Position.Y, g.Position.Z), g.Length)).ToArray();

    void Refresh()
    {
        CoreMode mode = _as ?? _s.Mode;
        if (_version == _s.Version && _mode == mode) return;
        _version = _s.Version;
        _mode = mode;
        _thrusters.Clear();
        _gyros.Clear();
        _hover.Clear();
        _gear.Clear();

        StructureStats stats = StructureStats.Compute(_s);
        _mass = (float)stats.Mass;
        float cell = _s.Grid.CellSize;
        // Base Mode leaves its thrusters idle; hover plates lift in Hover Mode and do nothing in any other. Both need a
        // core with power that can fly it (StructureStats.PoweredForFlight: never the core's own charge): with its generator gone and
        // no capacitor a hover vessel has no lift and goes down (into water by its density).
        bool running = mode != CoreMode.Base && stats.HasCore && stats.PoweredForFlight;
        bool hovering = mode == CoreMode.Hover;
        _cockpit = GVector3.Zero;

        foreach (var (p, b) in _s.Working())
        {
            BlockType t = _s.TypeOf(b);
            N.Vector3 centre = StructureBridge.BlockCenter(_s, p, b);
            GVector3 at = new GVector3(centre.X, centre.Y, centre.Z);
            GVector3 underside = at + GVector3.Down * (cell * 0.5f * Footprint.WorldSize(t, b.Rot).Y);
            if (t.IsThruster)
            {
                // A thruster's exhaust leaves through its back (+Z), pushing the structure toward its local -Z.
                N.Vector3 push = Orientations.ToWorld(b.Rot, Dir.NegZ).Normal();
                _thrusters.Add(new ThrusterSpec(t.Id, at, new GVector3(push.X, push.Y, push.Z),
                    running ? t.Thrust : 0f, 0f));
            }
            else if (t.Function == "gyro") _gyros.Add(new GyroSpec(t.Id, at, t.Torque, 0f));
            else if (t.Function == "hover" && hovering) _hover.Add(new HoverEngineSpec(t.Id, underside, running ? t.Lift : 0f, t.RideHeight, 0f));
            else if (t.Function == "gear") _gear.Add(new GearSpec(t.Id, underside, t.LegLength, 0f));
            else if (t.IsCommandChair)
            {
                N.Vector3 eye = StructureBridge.EyePoint(_s, p, b);
                _cockpit = new GVector3(eye.X, eye.Y, eye.Z);
            }
        }

        _hoverMode = hovering;
    }
}

/// <summary>
/// Which air cells are inside a structure: covered above and floored below in the same column,
/// and walled on at least three of the four sides. A doorway counts as inside (it has a wall
/// either side and the cabin behind it), the deck outside does not. Inside, a rider's down is the
/// core's; outside it is on the outer hull.
/// </summary>
public sealed class InteriorMap
{
    readonly Structure _s;

    public InteriorMap(Structure structure) => _s = structure;

    /// <summary>Is a cell inside? Looked along its own rays when asked: whoever is aboard asks for the cell they stand in, never for the whole structure.</summary>
    public bool IsInterior(Int3 p)
    {
        if (_s.Count == 0 || _s.Has(p)) return false;
        var (min, max) = _s.Bounds();
        if (!Hits(p, Dir.PosY, min, max) || !Hits(p, Dir.NegY, min, max)) return false;
        return (Hits(p, Dir.PosX, min, max) ? 1 : 0) + (Hits(p, Dir.NegX, min, max) ? 1 : 0)
            + (Hits(p, Dir.PosZ, min, max) ? 1 : 0) + (Hits(p, Dir.NegZ, min, max) ? 1 : 0) >= 3;
    }

    /// <summary>How many there are.</summary>
    public int Count => Cells().Count();

    /// <summary>Every inside cell.</summary>
    public IEnumerable<Int3> Cells()
    {
        if (_s.Count == 0) yield break;
        var (min, max) = _s.Bounds();
        for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
                for (int x = min.X; x <= max.X; x++)
                    if (IsInterior(new Int3(x, y, z))) yield return new Int3(x, y, z);
    }

    /// <summary>A structure-frame point is in an interior cell (solid blocks count as inside, so walls don't break it).</summary>
    public bool Contains(N.Vector3 local)
    {
        Int3 c = StructureBridge.CellAt(_s, local);
        return IsInterior(c) || _s.TryGet(c, out Block b) && _s.IsSolid(b);
    }


    /// <summary>
    /// Whether a structure-frame point is in the structure by what is under it: over one of its blocks, no higher than its top. A bay whose
    /// mouths stand open is in it to the end of its floor, and so is a deck with no roof, a ledge or a walled yard, where
    /// <see cref="Contains"/>, which is about whose gravity and air there is, wants three walls. What a vessel holds up (<c>PhysicsWorld.IsWithin</c>).
    /// </summary>
    public static bool Over(Structure s, N.Vector3 local)
    {
        if (s.Count == 0) return false;
        Int3 c = StructureBridge.CellAt(s, local);
        var (min, max) = s.Bounds();
        if (c.X < min.X || c.X > max.X || c.Z < min.Z || c.Z > max.Z || c.Y > max.Y) return false;
        for (Int3 q = c - Int3.UnitY; q.Y >= min.Y; q -= Int3.UnitY)
            if (s.Has(q)) return true;
        return false;
    }

    /// <summary>Is there a block somewhere along this axis ray within the structure's bounds?</summary>
    bool Hits(Int3 p, Dir d, Int3 lo, Int3 hi)
    {
        Int3 step = d.Vec();
        for (Int3 q = p + step; q.X >= lo.X && q.X <= hi.X && q.Y >= lo.Y && q.Y <= hi.Y && q.Z >= lo.Z && q.Z <= hi.Z; q += step)
            if (_s.Has(q)) return true;
        return false;
    }
}

/// <summary>
/// Keeps bodies out of a structure's blocks (stuck-safety after structure edits): a point is
/// inside if it is inside a block's real shape, exactly as it collides (<see cref="Structure.SolidAt"/>):
/// the air over a half block, a slope or a stair's step is open, so standing on one is never being
/// inside it. It keeps out everything in the zone's world and its own riders (inside or on its hull:
/// a block placed where someone stands); a rider rescued from its own ship's blocks stays aboard. A
/// structure never rescues itself, and riders of other ships are their ships' business.
/// </summary>
public sealed class StructureField : IStuckField
{
    public readonly Body Body;
    public readonly Structure Structure;

    public StructureField(Body body, Structure structure)
    {
        Body = body;
        Structure = structure;
    }

    public string Name => $"structure {Structure.Name}";

    public Body Owner => Body;

    public bool Applies(Body body) =>
        body.Kind is not (BodyKind.Vessel or BodyKind.Wreck) && (body.Frame == null ? body != Body : body.Frame == Body);

    public bool Holds(N.Vector3 point) => InteriorMap.Over(Structure, Body.ToLocal(point));

    /// <summary>To the farthest corner of its blocks, and a block over.</summary>
    public float Reach
    {
        get
        {
            if (_reachOf == Structure.Version) return _reach;
            var (min, max) = Structure.Count == 0 ? default : Structure.Bounds();
            _reach = (N.Vector3.Max(N.Vector3.Abs(min.ToVector3()), N.Vector3.Abs(max.ToVector3())) + new N.Vector3(1.5f)).Length() * Structure.Grid.CellSize;
            _reachOf = Structure.Version;
            return _reach;
        }
    }

    float _reach;
    int _reachOf = -1;

    public bool IsSolid(Body body, N.Vector3 point) => Structure.SolidAt(Body.ToLocal(point) / Structure.Grid.CellSize);

    /// <summary>Inside: any point on the body's core axis (a radius in from each end) is in a block.</summary>
    public bool IsInside(Body body, N.Vector3 feet, StuckShape shape)
    {
        float bottom = shape.Radius, top = MathF.Max(shape.Height - shape.Radius, shape.Radius);
        int steps = Math.Max(1, (int)MathF.Ceiling((top - bottom) / 0.25f));
        for (int i = 0; i <= steps; i++)
            if (IsSolid(body, feet + N.Vector3.UnitY * (bottom + (top - bottom) * i / steps))) return true;
        return false;
    }

    public bool Fits(Body body, N.Vector3 feet, StuckShape shape)
    {
        float ring = shape.Radius + 0.1f;
        for (float y = 0.1f; y <= shape.Height; y += 0.25f)
        {
            N.Vector3 a = feet + N.Vector3.UnitY * y;
            if (IsSolid(body, a) || IsSolid(body, a + new N.Vector3(ring, 0, 0)) || IsSolid(body, a - new N.Vector3(ring, 0, 0))
                || IsSolid(body, a + new N.Vector3(0, 0, ring)) || IsSolid(body, a - new N.Vector3(0, 0, ring)))
                return false;
        }
        return true;
    }

    /// <summary>Something to stand on within a step's reach below the feet (a thin plate counts).</summary>
    public bool Supports(Body body, N.Vector3 feet)
    {
        for (float d = 0.05f; d <= 0.3f; d += 0.05f)
            if (IsSolid(body, feet - N.Vector3.UnitY * d)) return true;
        return false;
    }

    /// <summary>The top of the highest block's real shape in a column, to within 2 cm.</summary>
    public float TopAt(Body body, float x, float z)
    {
        // Straight down through the structure from well above it (only rescues ask, so a fine step is cheap enough).
        var (min, max) = Structure.Bounds();
        float cell = Structure.Grid.CellSize, fine = 0.02f;
        float above = (max.Y + 2) * cell, below = (min.Y - 1) * cell;
        N.Vector3 top = Body.ToParent(new N.Vector3(0, above, 0)), bottom = Body.ToParent(new N.Vector3(0, below, 0));
        for (float y = MathF.Max(top.Y, bottom.Y); y >= MathF.Min(top.Y, bottom.Y); y -= fine)
            if (IsSolid(body, new N.Vector3(x, y, z))) return y + fine;
        return float.NegativeInfinity;
    }

    public bool TryFindOpen(Body body, N.Vector3 feet, StuckShape shape, out N.Vector3 openFeet)
    {
        openFeet = default;
        return false;
    }
}
