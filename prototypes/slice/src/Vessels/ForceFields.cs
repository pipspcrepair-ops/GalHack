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
using Structure = GalHack.Structures.Structure;
using FieldTier = Slice.Game.SliceRules.FieldTier;

namespace Slice.Vessels;

/// <summary>What a shot met on a force field.</summary>
public sealed record FieldHit(Vessel Vessel, ForceField Field);

/// <summary>
/// Force fields at work (design section 12), on every structure of its world (one a world, <see cref="SurfaceZone.Fields"/>):
/// each placed field's strength and regrowth (building's <see cref="ForceField"/> rule, its tier's numbers from slice.json), and
/// the field across every open outer door while the structure is powered (on its own power). Both hold the air (building's
/// rooms read them) and neither has a collider: people, vessels and objects pass through. Shots and
/// blasts meet a placed field (<see cref="Along"/>, <see cref="Blast"/>). Each is drawn as one sheet
/// with a generated shimmer, blue; shields, a different tech, are purple.
/// </summary>
/// <summary>A field emitter's block a look met: its structure and its cell.</summary>
public sealed record FieldPart(Vessel Vessel, Int3 Cell);

public partial class ForceFields : Node3D
{
    /// <summary>The world whose structures' fields these are: door fields are worked out near the sleepers in it, by its doors (only a structure with a door open has its outer doors' fields worked out).</summary>
    public SurfaceZone Zone;

    /// <summary>A force field's colour (shields, later, are purple).</summary>
    public static readonly Color Blue = new(0.3f, 0.66f, 1f);

    sealed class Look
    {
        public MeshInstance3D Mesh;
        public ShaderMaterial Material;
        public float Shown;
        public bool Seen;
    }

    readonly Dictionary<ForceField, Look> _fields = new();
    readonly Dictionary<(Vessel, Int3), Look> _doors = new();
    /// <summary>Each structure's open outer doors holding a field, as last worked out.</summary>
    readonly Dictionary<Vessel, int> _doorFields = new();

    /// <summary>Shots and blasts fields have taken (tests).</summary>
    public static int Hits { get; private set; }

    /// <summary>STAGING: fields' waits and regrowth at this many times play speed (tests), 1 in play.</summary>
    public float TimeScale = 1f;

    /// <summary>Open outer doors whose field is drawn now (tests).</summary>
    public int DoorsShown => System.Linq.Enumerable.Count(_doors.Values, l => IsInstanceValid(l.Mesh) && l.Mesh.Visible);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta * TimeScale;
        foreach (Look l in _fields.Values) l.Seen = false;
        foreach (Look l in _doors.Values) l.Seen = false;
        _doorFields.Clear();
        for (int n = 0; n < Zone.Vessels.Count; n++) // (by count: a field ending can drop a piece that hung on its emitter)
        {
            Vessel v = Zone.Vessels[n];
            if (!IsInstanceValid(v.Node)) continue;
            Structure s = v.Structure;
            bool powered = PoweredFor(v);
            if (s.DoorFields != powered)
            {
                s.DoorFields = powered;
                s.AirChanged();
            }
            for (int i = s.Fields.Count - 1; i >= 0; i--) Run(v, s.Fields[i], dt, powered);
            int held = 0;
            if (powered && Zone.Doors.AnyOpen(v) && Near(v))
                foreach (Int3 door in v.Rooms.FieldDoors) held += ShowDoor(v, door, dt) ? 1 : 0;
            _doorFields[v] = held;
            if (powered) v.Power.AddLoad(Draw(v)); // from its capacitors, like every device
        }
        Drop(_fields);
        Drop(_doors);
    }

    /// <summary>
    /// Is the power its fields draw there: its power on and its capacitors giving (they carry <see cref="Draw"/> with
    /// every other device's draw, and short of power every device gets the same share).
    /// </summary>
    public static bool PoweredFor(Vessel v) => !v.IsWreck && v.Powered;

    /// <summary>MW a structure's fields draw from the capacitors now: every tile of each placed field that holds, and each open outer door's field.</summary>
    public double Draw(Vessel v)
    {
        var rules = v.Zone.Data.Rules.ForceFields;
        double mw = _doorFields.GetValueOrDefault(v) * rules.DoorDraw;
        foreach (ForceField f in v.Structure.Fields) mw += f.Draw(rules.DrawPerTile);
        return mw;
    }

    /// <summary>Is a sleeper of its world near a structure (within its size and 60 m)?</summary>
    bool Near(Vessel v)
    {
        var (min, max) = v.Structure.Bounds();
        float reach = (max - min).ToVector3().Length() * v.Structure.Grid.CellSize * 0.6f + 60f;
        Vector3 at = v.Body.WorldPosition.ToGodot();
        return Zone.Doors.Feet().Any(f => at.DistanceTo(f) < reach);
    }

    static Catalogue _emitterOf;
    static BlockType _emitter;

    /// <summary>The bare emitter block a placed field's corners get: the catalogue's field emitter under no plating.</summary>
    public static BlockType Emitter(Catalogue c)
    {
        if (_emitterOf != c) (_emitter, _emitterOf) = (System.Linq.Enumerable.First(c.Types, t => t != null && t.IsFieldEmitter && !t.IsPlated), c);
        return _emitter;
    }

    static FieldTier TierOf(Vessel v, ForceField f) => v.Zone.Data.Rules.ForceFields.TierOf(f.Tier) ?? new FieldTier();

    /// <summary>
    /// A tick of one placed field: its strength run, its sheet drawn. One of its emitters destroyed
    /// destroys the rest and the field with them, for good: it takes a new component to place again.
    /// </summary>
    void Run(Vessel v, ForceField f, float dt, bool powered)
    {
        Structure s = v.Structure;
        if (!AllEmitters(s, f))
        {
            for (int i = 0; i < 4; i++)
                if (s.TryGet(f.Corner(i), out Block b) && s.TypeOf(b).IsFieldEmitter)
                {
                    RemoveResult r = Building.Remove(s, f.Corner(i), null);
                    v.ReleaseGround(f.Corner(i));
                    foreach (Structure piece in r.Wrecks) v.Sever(piece); // (what hung on it alone falls)
                }
            s.Fields.Remove(f);
            s.AirChanged();
            v.ApplyEdits();
            return;
        }
        FieldTier tier = TierOf(v, f);
        f.Strength = MathF.Min(f.Strength, tier.Strength); // (a blueprint's starts full, whatever its tier holds)
        f.Powered = powered && Enumerable.Range(0, 4).All(i => !s.Get(f.Corner(i)).Broken); // (a broken emitter holds nothing up)
        if (f.Tick(dt, tier.Strength, tier.RegrowSeconds)) s.AirChanged();
        Look l = LookFor(_fields, f, v);
        l.Mesh.Visible = f.Holding;
        if (!f.Holding) return;
        l.Mesh.Transform = Frame(s.Grid.CellSize, f.Min, f.Max, f.Axis, out Vector2 size);
        ((QuadMesh)l.Mesh.Mesh).Size = size;
        l.Material.SetShaderParameter("size", size);
        l.Material.SetShaderParameter("strength", f.Strength / tier.Strength);
        l.Material.SetShaderParameter("flash", f.Flash);
        if (l.Mesh.GetChildCount() == 0) Strips(l.Mesh, s, f);
    }

    static StandardMaterial3D _strip;

    /// <summary>
    /// The emitters' light: in each corner a strip along every side of its emitter that faces the field (an L's two arms, a wedge's
    /// slant, a curve's arc), read off the emitter's own form, so every style is lit along its own edge; on the sheet, so lit only
    /// while the field holds.
    /// </summary>
    static void Strips(MeshInstance3D sheet, Structure s, ForceField f)
    {
        _strip ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Blue };
        float cell = s.Grid.CellSize;
        N.Vector3 middle = (f.Min.ToVector3() + f.Max.ToVector3()) * 0.5f;
        var light = new SurfaceTool();
        light.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < 4; i++)
        {
            if (!s.TryGet(f.Corner(i), out Block b)) continue;
            Mat3 turn = Orientations.Matrix(b.Rot);
            N.Vector3 at = f.Corner(i).ToVector3() - middle;
            foreach (var (from, to, away) in Lit(s.LookOf(b)))
            {
                // Into the sheet's own frame: x and y its two sides, z its normal.
                Vector3 In(N.Vector3 p, bool way) { N.Vector3 q = turn.Apply(p) + (way ? N.Vector3.Zero : at); return new Vector3(Geometry.Get(q, f.U), Geometry.Get(q, f.V), 0f) * (way ? 1f : cell); }
                Vector3 a = In(from, false), z = In(to, false), n = In(away, true), along = (z - a).Normalized();
                var box = new BoxMesh { Size = new Vector3(a.DistanceTo(z), StripThick * cell, StripDeep * cell) };
                light.AppendFrom(box, 0, new Transform3D(new Basis(along, n, along.Cross(n)), (a + z + n * StripThick * cell) * 0.5f));
            }
        }
        sheet.AddChild(new MeshInstance3D { Name = "Emitter light", Mesh = light.Commit(), MaterialOverride = _strip, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    /// <summary>A light strip's thickness out from the emitter and its depth along the field's normal, in cells.</summary>
    const float StripThick = 0.01f, StripDeep = 0.04f;

    /// <summary>
    /// The sides of an emitter's form that face its field, each from end to end with its way out, in the emitter's own frame
    /// (its field toward +x and +y, the field's plane z = 0): those across that plane, inside the cell, with none of the form before them.
    /// </summary>
    public static List<(N.Vector3 From, N.Vector3 To, N.Vector3 Away)> Lit(BlockType emitter)
    {
        const float Edge = 0.499f, Off = 0.002f;
        var lit = new List<(N.Vector3, N.Vector3, N.Vector3)>();
        foreach (Part p in emitter.Parts)
            foreach (Polygon side in p.Polygons)
            {
                N.Vector3 n = side.Normal;
                if (MathF.Abs(n.Z) > 0.01f || n.X < -0.01f || n.Y < -0.01f) continue;
                N.Vector3 across = new(-n.Y, n.X, 0f), mid = side.Points.Aggregate(N.Vector3.Zero, (sum, q) => sum + q) / side.Points.Length;
                mid.Z = 0f;
                if (n.X > 0.99f && mid.X > Edge || n.Y > 0.99f && mid.Y > Edge) continue; // (an arm's end, on the next cell)
                if (emitter.Parts.Any(o => o != p && o.Polygons.All(face => N.Vector3.Dot(mid + n * Off - face.Points[0], face.Normal) < 0f))) continue; // (against another part)
                float lo = side.Points.Min(q => N.Vector3.Dot(q - mid, across)), hi = side.Points.Max(q => N.Vector3.Dot(q - mid, across));
                lit.Add((mid + across * lo, mid + across * hi, n));
            }
        return lit;
    }

    /// <summary>Do all four of a field's corners still hold their emitter?</summary>
    static bool AllEmitters(Structure s, ForceField f)
    {
        for (int i = 0; i < 4; i++)
            if (!s.TryGet(f.Corner(i), out Block b) || !s.TypeOf(b).IsFieldEmitter) return false;
        return true;
    }

    /// <summary>The field across an open outer door: in its leaves' plane, filling the doorway, fading in as the leaves draw back.</summary>
    bool ShowDoor(Vessel v, Int3 anchor, float dt)
    {
        Structure s = v.Structure;
        if (!s.TryGet(anchor, out Block b) || !s.TypeOf(b).IsDoor) return false;
        Look l = LookFor(_doors, (v, anchor), v);
        l.Shown = MathF.Min(1f, l.Shown + dt * 2.5f);
        l.Mesh.Transform = DoorSheet(s, anchor, b, out Vector2 size);
        ((QuadMesh)l.Mesh.Mesh).Size = size;
        l.Material.SetShaderParameter("size", size);
        l.Material.SetShaderParameter("strength", l.Shown);
        l.Mesh.Visible = true;
        return true;
    }

    Look LookFor<TKey>(Dictionary<TKey, Look> looks, TKey key, Vessel v)
    {
        if (!looks.TryGetValue(key, out Look l) || !IsInstanceValid(l.Mesh))
        {
            ShaderMaterial material = Material(Blue);
            var mesh = new MeshInstance3D { Name = "Force field", Mesh = new QuadMesh(), MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            v.Drawn.AddChild(mesh);
            looks[key] = l = new Look { Mesh = mesh, Material = material };
        }
        if (l.Mesh.GetParent() != v.Drawn) l.Mesh.Reparent(v.Drawn, false); // (gone with a section cut off)
        l.Seen = true;
        return l;
    }

    /// <summary>Sheets of fields gone this tick (taken down, lost, a door shut or its power out).</summary>
    static void Drop<TKey>(Dictionary<TKey, Look> looks)
    {
        List<TKey> gone = null;
        foreach (var (key, l) in looks)
            if (!l.Seen || !IsInstanceValid(l.Mesh)) (gone ??= new List<TKey>()).Add(key);
        if (gone == null) return;
        foreach (TKey key in gone)
        {
            if (IsInstanceValid(looks[key].Mesh)) looks[key].Mesh.QueueFree();
            looks.Remove(key);
        }
    }

    // ---- What meets a field ---------------------------------------------------------------------

    /// <summary>Harm to a placed field: it fizzles at zero (its emitters untouched) and the air it held goes at once.</summary>
    public static void Hit(Vessel v, ForceField f, float amount)
    {
        if (!f.Holding) return;
        Hits++;
        if (f.Take(amount, TierOf(v, f).RegrowDelay)) v.Structure.AirChanged();
    }

    /// <summary>An explosion: each field it reaches takes the most that comes to any cell of it.</summary>
    public static void Blast(Vessel v, BlastField blast)
    {
        Structure s = v.Structure;
        if (s.Fields.Count == 0) return;
        float cell = s.Grid.CellSize;
        N.Vector3 local = v.Body.InParentToLocal(blast.Centre) / cell;
        foreach (ForceField f in s.Fields.ToArray())
        {
            if (!f.Holding || f.DistanceTo(local) * cell >= blast.Radius) continue;
            // (what comes to its nearest point, a hair on the blast's side of it: the field itself fills the cell)
            N.Vector3 near = N.Vector3.Clamp(local, f.Min.ToVector3(), f.Max.ToVector3());
            float gap = N.Vector3.Distance(local, near);
            Hit(v, f, blast.At(v.Body.InParentPoint(N.Vector3.Lerp(near, local, gap > 0f ? MathF.Min(1f, 0.05f / gap) : 0f) * cell)));
        }
    }

    /// <summary>What a field that holds in a cell can still take, or 0 with none there.</summary>
    public static float StandsIn(Structure s, Int3 cell)
    {
        foreach (ForceField f in s.Fields)
            if (f.Holding && cell.X >= f.Min.X && cell.Y >= f.Min.Y && cell.Z >= f.Min.Z && cell.X <= f.Max.X && cell.Y <= f.Max.Y && cell.Z <= f.Max.Z) return f.Strength;
        return 0f;
    }

    /// <summary>The nearest placed field that holds along a ray (zone frame, unit direction) within reach, its distance and the face it was met on.</summary>
    public static FieldHit Along(SurfaceZone zone, Vector3 from, Vector3 dir, float reach, out float distance, out Vector3 normal)
    {
        distance = reach;
        normal = -dir;
        FieldHit best = null;
        foreach (Vessel v in zone.Vessels)
        {
            Structure s = v.Structure;
            if (s.Fields.Count == 0) continue;
            float cell = s.Grid.CellSize;
            N.Vector3 o = v.Body.InParentToLocal(from.ToNumerics()), d = MathX.Unrotate(v.Body.InParentRotation, dir.ToNumerics());
            foreach (ForceField f in s.Fields)
            {
                float along = Geometry.Get(d, f.Axis);
                if (!f.Holding || MathF.Abs(along) < 1e-6f) continue;
                float t = (f.Min[f.Axis] * cell - Geometry.Get(o, f.Axis)) / along;
                if (t < 0f || t >= distance) continue;
                N.Vector3 p = (o + d * t) / cell;
                if (MathF.Abs(Geometry.Get(p, f.U) - (f.Min[f.U] + f.Max[f.U]) * 0.5f) > f.Width * 0.5f
                    || MathF.Abs(Geometry.Get(p, f.V) - (f.Min[f.V] + f.Max[f.V]) * 0.5f) > f.Height * 0.5f) continue;
                distance = t;
                best = new FieldHit(v, f);
                normal = MathX.Rotate(v.Body.InParentRotation, Geometry.Set(N.Vector3.Zero, f.Axis, -MathF.Sign(along))).ToGodot();
            }
        }
        return best;
    }

    /// <summary>
    /// The nearest field emitter along a ray (zone frame, unit direction) within reach: its structure,
    /// cell, distance and face normal. Emitters have no collider (people, creatures and vessels pass
    /// through them, owner 16 Nov), so a look meets their parts here (the zone's: <see cref="FieldPart"/>).
    /// </summary>
    internal static bool EmitterAlong(SurfaceZone zone, Vector3 from, Vector3 dir, float reach, out Vessel vessel, out Int3 cell, out float distance, out Vector3 normal)
    {
        (vessel, cell, distance, normal) = (null, default, reach, -dir);
        foreach (Vessel v in zone.Vessels)
        {
            Structure s = v.Structure;
            if (s.Fields.Count == 0 || !IsInstanceValid(v.Node)) continue;
            float size = s.Grid.CellSize;
            N.Vector3 o = v.Body.InParentToLocal(from.ToNumerics()) / size, d = MathX.Unrotate(v.Body.InParentRotation, dir.ToNumerics());
            foreach (ForceField f in s.Fields)
                for (int i = 0; i < 4; i++)
                {
                    Int3 c = f.Corner(i);
                    if (!s.TryGet(c, out Block b) || !s.TypeOf(b).IsFieldEmitter) continue;
                    Mat3 m = Orientations.Matrix(b.Rot);
                    foreach (Part p in s.TypeOf(b).Parts)
                    {
                        N.Vector3 a = c.ToVector3() + m.Apply(p.Min), z = c.ToVector3() + m.Apply(p.Max);
                        if (!Slab(o, d, N.Vector3.Min(a, z), N.Vector3.Max(a, z), out float t, out int axis) || t * size >= distance) continue;
                        (vessel, cell, distance) = (v, c, t * size);
                        normal = MathX.Rotate(v.Body.InParentRotation, Geometry.Set(N.Vector3.Zero, axis, -MathF.Sign(Geometry.Get(d, axis)))).ToGodot();
                    }
                }
        }
        return vessel != null;
    }

    /// <summary>Where a ray from outside a box enters it ahead of its start: the distance and the axis of the face.</summary>
    static bool Slab(N.Vector3 o, N.Vector3 d, N.Vector3 lo, N.Vector3 hi, out float t, out int axis)
    {
        (t, axis) = (float.MinValue, 0);
        float far = float.MaxValue;
        for (int k = 0; k < 3; k++)
        {
            float ok = Geometry.Get(o, k), dk = Geometry.Get(d, k), l = Geometry.Get(lo, k), h = Geometry.Get(hi, k);
            if (MathF.Abs(dk) < 1e-9f)
            {
                if (ok < l || ok > h) return false;
                continue;
            }
            float t0 = (l - ok) / dk, t1 = (h - ok) / dk;
            if (t0 > t1) (t0, t1) = (t1, t0);
            if (t0 > t) (t, axis) = (t0, k);
            far = MathF.Min(far, t1);
        }
        return t <= far && t > 0f;
    }

    // ---- The look -------------------------------------------------------------------------------

    /// <summary>
    /// A sheet across cells <paramref name="min"/> to <paramref name="max"/> (inclusive, structure
    /// frame), through their middle along <paramref name="axis"/>, its edges on the cells' outer
    /// faces, flush with its emitters' outer edges: the quad's frame and size.
    /// </summary>
    public static Transform3D Frame(float cell, Int3 min, Int3 max, int axis, out Vector2 size)
    {
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        size = new Vector2((max[u] - min[u] + 1) * cell, (max[v] - min[v] + 1) * cell);
        Vector3 Unit(int a) => Geometry.Set(N.Vector3.Zero, a, 1f).ToGodot();
        return new Transform3D(new Basis(Unit(u), Unit(v), Unit(axis)), ((min.ToVector3() + max.ToVector3()) * 0.5f * cell).ToGodot());
    }

    /// <summary>An open door's sheet: exactly the shut leaf's span, so it meets the door's frame and sill on every side.</summary>
    public static Transform3D DoorSheet(Structure s, Int3 anchor, in Block b, out Vector2 size)
    {
        BlockType t = s.LookOf(b);
        N.Vector3 n = t.Size.ToVector3(), lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (Part half in t.Parts) if (half.ClosedOnly) (lo, hi) = (N.Vector3.Min(lo, half.Min * n), N.Vector3.Max(hi, half.Max * n)); // what is solid there only while shut
        N.Vector3 mid = (lo + hi) * 0.5f;
        float cell = s.Grid.CellSize;
        size = new Vector2(hi.X - lo.X, hi.Y - lo.Y) * cell;
        Mat3 m = Orientations.Matrix(b.Rot);
        return new Transform3D(new Basis(m.X.ToVector3().ToGodot(), m.Y.ToVector3().ToGodot(), m.Z.ToVector3().ToGodot()),
            (StructureBridge.BlockCenter(s, anchor, b) + m.Apply(new N.Vector3(mid.X, mid.Y, 0f)) * cell).ToGodot());
    }

    static Shader _shader;

    /// <summary>A field's generated shimmer in a colour: blue for a field (and a valid silhouette), red for one that can't go.</summary>
    public static ShaderMaterial Material(Color tint)
    {
        var m = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code } };
        m.SetShaderParameter("tint", tint);
        return m;
    }

    // A hexagonal lattice drifting under slow bands of light, bright at its edges, fainter as it weakens, flaring where it is hit.
    const string Code = @"
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;
uniform vec4 tint : source_color = vec4(0.3, 0.66, 1.0, 1.0);
uniform vec2 size = vec2(4.0);
uniform float strength = 1.0;
uniform float flash = 0.0;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
float hex(vec2 p) {
    const vec2 s = vec2(1.0, 1.7320508);
    vec4 c = floor(vec4(p, p - vec2(0.5, 1.0)) / s.xyxy) + 0.5;
    vec4 h = vec4(p - c.xy * s, p - (c.zw + 0.5) * s);
    vec2 g = abs(dot(h.xy, h.xy) < dot(h.zw, h.zw) ? h.xy : h.zw);
    return smoothstep(0.40, 0.49, max(dot(g, s * 0.5), g.x));
}
void fragment() {
    vec2 m = UV * size;
    float drift = noise(m * 0.6 + vec2(TIME * 0.15, -TIME * 0.1));
    float lattice = hex(m * 2.4 + vec2(0.0, TIME * 0.05));
    float band = pow(0.5 + 0.5 * sin(m.y * 2.2 - TIME * 1.8 + drift * 5.0), 6.0);
    vec2 e = min(UV, 1.0 - UV) * size;
    float edge = 1.0 - smoothstep(0.0, 0.3, min(e.x, e.y));
    float a = (0.07 + 0.22 * lattice + 0.12 * band + 0.08 * drift) * mix(0.3, 1.0, strength) + 0.45 * edge * strength;
    ALBEDO = tint.rgb * (1.0 + 1.5 * flash);
    ALPHA = clamp((a + flash * 0.5) * 0.75, 0.0, 1.0); // a quarter more see-through (owner, 16 Nov)
}
";
}
