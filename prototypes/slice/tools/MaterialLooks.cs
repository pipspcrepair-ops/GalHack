using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Slice.Tools;

/// <summary>What a material's surface is like: its two tones, and what lies in it or was done to it.</summary>
public sealed record Matter(string Base, string Dark)
{
    /// <summary>Its worn edges' tone; null: a little lighter than the base.</summary>
    public string Edge;
    /// <summary>The tone of its veins and flecks.</summary>
    public string Vein = "ffffff";
    public float Grain = 3f, Bump = 0.35f, Veins, VeinScale = 1.5f, Flecks, Layers, Streak, Metal, Rough = 0.85f, Glow, Lit, Rings, Bark, Grid, Stars, Clear;
}

/// <summary>
/// Raw and refined materials, each drawn as what it is (decisions.md: materials get detailed pictures of their own): solids cut from planes with
/// worn edges, in one surface that takes grain, veins, layers and sheen. An ore and its bar share a colour. For their pictures only
/// (<see cref="PictureStudio"/>): nothing of this is drawn in play.
/// </summary>
public static partial class MaterialLooks
{
    const string Surface = """
        shader_type spatial;
        render_mode cull_back;
        // (One setting a line: a picture's print reads them so, PicturePrint.)
        uniform vec3 base : source_color;
        uniform vec3 dark : source_color;
        uniform vec3 edge : source_color;
        uniform vec3 vein : source_color;
        uniform float grain;
        uniform float bump;
        uniform float veins;
        uniform float vein_scale;
        uniform float flecks;
        uniform float layers;
        uniform float streak;
        uniform float metal;
        uniform float rough;
        uniform float glow;
        uniform float lit;
        uniform float rings;
        uniform float bark;
        uniform float grid;
        uniform float stars;
        uniform float solid;
        uniform float seed;
        varying vec3 p; varying vec3 n; varying float worn;
        void vertex() { p = VERTEX; n = NORMAL; worn = 1.0 - COLOR.r; }
        float cell(vec3 q) { q = fract(q * 0.3183099 + vec3(0.71, 0.113, 0.419)); q *= 17.0; return fract(q.x * q.y * q.z * (q.x + q.y + q.z)); }
        float noise(vec3 q) {
            vec3 i = floor(q), f = fract(q); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(cell(i), cell(i + vec3(1, 0, 0)), f.x), mix(cell(i + vec3(0, 1, 0)), cell(i + vec3(1, 1, 0)), f.x), f.y),
                       mix(mix(cell(i + vec3(0, 0, 1)), cell(i + vec3(1, 0, 1)), f.x), mix(cell(i + vec3(0, 1, 1)), cell(i + vec3(1, 1, 1)), f.x), f.y), f.z);
        }
        float many(vec3 q) { return noise(q) * 0.5 + noise(q * 2.03 + 7.1) * 0.27 + noise(q * 4.1 + 3.7) * 0.15 + noise(q * 8.3 + 1.9) * 0.08; }
        vec3 lie(vec3 q) {
            if (bark > 0.0 && abs(n.y) < 0.8) return vec3(atan(q.z, q.x) * bark, q.y * 1.1, 0.0);
            return q * vec3(mix(1.0, 0.08, streak), 1.0, 1.0);
        }
        float vein_at(vec3 q) {
            if (veins <= 0.0) return 0.0;
            float r = abs(many(q * vein_scale + seed + 9.0) * 2.0 - 1.0), w = veins * 0.16 * (0.4 + 1.2 * noise(q * 3.0 + seed));
            return (1.0 - smoothstep(w * 0.75, w, r)) * smoothstep(0.36, 0.42, noise(q * 1.7 + seed + 20.0));
        }
        float height(vec3 q) { return many(lie(q) * grain * 1.8 + seed) + vein_at(q) * 0.12 + (layers > 0.0 ? 0.25 * sin(q.y * layers + many(q * 2.0 + seed) * 5.0) : 0.0); }
        // Stars held in dark glass: four sheets of them, each deeper and fainter than the one before, seen along the eye's own way as the
        // surface bends it, so each face shows its own; gathered here and thin there, and no two of a size.
        vec3 starlight(vec3 eye) {
            vec3 way = normalize(p - eye), a = normalize(cross(normalize(-eye), vec3(0.0, 1.0, 0.0))), b = cross(a, normalize(-eye));
            vec3 into = normalize(way - 0.5 * n), sum = vec3(0.0);
            for (int k = 0; k < 4; k++) {
                float far = float(k), wide = 0.27 * pow(0.6, far), core = 0.021 * pow(0.68, far);
                vec3 at = p + into * (0.04 + 0.12 * far);
                float t = 0.5 + far * 1.3 + seed;
                vec2 uv = mat2(vec2(cos(t), sin(t)), vec2(-sin(t), cos(t))) * vec2(dot(at, a), dot(at, b)) / wide;
                for (int near = 0; near < 9; near++) { // (a star lies anywhere in its own square, so those of the squares round this one shine in here too)
                    vec2 square = floor(uv) + vec2(float(near % 3 - 1), float(near / 3 - 1));
                    vec3 id = vec3(square, far * 7.0 + floor(seed * 13.0)) + 0.37;
                    float thick = noise(vec3(square * wide * 3.2, seed + 4.0));
                    if (cell(id) > 0.2 + 0.75 * smoothstep(0.3, 0.7, thick)) continue;
                    float size = core * mix(0.6, 1.3, cell(id + 3.1)), warm = cell(id + 5.7);
                    float off = length(uv - square - vec2(cell(id + 8.3), cell(id + 11.9))) * wide;
                    float lit_by = smoothstep(size * 1.25, size * 0.55, off) + 0.4 * pow(max(0.0, 1.0 - off / (size * 3.2)), 2.0);
                    vec3 hue = warm < 0.2 ? vec3(1.0, 0.8, 0.58) : warm < 0.45 ? vec3(1.0, 0.72, 0.95) : warm < 0.75 ? vec3(0.66, 0.84, 1.0) : vec3(1.0);
                    sum += hue * lit_by * pow(0.72, far) * mix(0.55, 1.0, cell(id + 17.3));
                }
            }
            return sum;
        }
        void fragment() {
            float m = many(lie(p) * grain + seed);
            vec3 c = mix(dark, base, smoothstep(0.3, 0.6, m));
            if (layers > 0.0) c = mix(c, dark * 0.75, 0.65 * smoothstep(0.35, 0.8, sin(p.y * layers + many(p * 2.0 + seed) * 5.0)));
            if (rings > 0.0) { float d = length(p.xz) * (1.0 + 0.12 * noise(p * 5.0 + seed)); c = mix(c, dark, 0.8 * smoothstep(0.1, 0.8, sin(d * rings))); }
            if (grid > 0.0) {
                vec2 g = fract(p.xz * grid), line = step(vec2(0.86), g);
                c = mix(mix(c, 0.55 + 0.45 * cos(6.28 * (p.x * 0.55 + p.z * 0.4 + vec3(0.0, 0.33, 0.62))), 0.35), dark * 0.7, max(line.x, line.y));
            }
            float v = vein_at(p);
            if (flecks > 0.0) { vec3 k = floor(p * flecks); v = max(v, step(0.8, cell(k + seed)) * (1.0 - smoothstep(0.24, 0.36, length(fract(p * flecks) - 0.5)))); }
            c = mix(c, vein, v);
            c = mix(c, edge, worn * (0.3 + 0.4 * smoothstep(0.35, 0.6, m)));
            float h = height(p), e = 0.02;
            vec3 slope = vec3(height(p + vec3(e, 0, 0)) - h, height(p + vec3(0, e, 0)) - h, height(p + vec3(0, 0, e)) - h) / e;
            vec3 nn = normalize(normalize(n) - bump * 0.35 * (slope - dot(slope, n) * n));
            vec3 seen = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(nn, 0.0)).xyz);
            NORMAL = seen;
            ALBEDO = c;
            ROUGHNESS = mix(rough, 0.35, v * step(0.01, metal + glow));
            SPECULAR = 0.5;
            // A metal gives back the room it lies in: a bright band where it faces up and to the light, dark under it.
            float up = seen.y * 0.75 - seen.x * 0.35 + 0.1 * (m - 0.5);
            float band = smoothstep(0.35, 0.62, up) * (1.0 - 0.6 * smoothstep(0.7, 0.95, up)), under = smoothstep(0.1, -0.5, up);
            float shine = max(metal, v * step(0.01, metal));
            ALBEDO = c * (1.0 - 0.45 * shine * under);
            float rim = pow(1.0 - clamp(dot(seen, VIEW), 0.0, 1.0), 3.0);
            EMISSION = mix(c, vec3(1.0), 0.35) * shine * band * 0.45 + mix(c, vec3(0.8, 0.9, 1.0), 0.5) * rim * 0.12 + vein * v * glow + c * lit;
            if (stars > 0.0) EMISSION += stars * starlight((inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz);
            /*CLEAR*/
        }
        """;

    static readonly Shader Closed = new() { Code = Surface }, Clear = new() { Code = Surface.Replace("/*CLEAR*/", "ALPHA = mix(solid, 1.0, clamp(rim * 1.4 + v + worn * 0.6, 0.0, 1.0));") };


    static ShaderMaterial Made(Matter m, float seed)
    {
        var made = new ShaderMaterial { Shader = m.Clear > 0f ? Clear : Closed };
        Color b = new(m.Base);
        foreach (var (name, value) in new (string, Variant)[]
        {
            ("base", b), ("dark", new Color(m.Dark)), ("edge", m.Edge == null ? b.Lightened(0.35f) : new Color(m.Edge)), ("vein", new Color(m.Vein)), ("grain", m.Grain), ("bump", m.Bump), ("veins", m.Veins), ("vein_scale", m.VeinScale),
            ("flecks", m.Flecks), ("layers", m.Layers), ("streak", m.Streak), ("metal", m.Metal), ("rough", m.Rough), ("glow", m.Glow), ("lit", m.Lit), ("rings", m.Rings), ("bark", m.Bark), ("grid", m.Grid), ("stars", m.Stars), ("solid", 1f - m.Clear), ("seed", seed),
        }) made.SetShaderParameter(name, value);
        return made;
    }

    // ---- Solids -----------------------------------------------------------------------------

    /// <summary>The solid these planes leave (each by the way it faces and how far out it lies), its edges worn off by <paramref name="edge"/>; a worn face's colour is black, for the surface to lighten.</summary>
    static ArrayMesh Cut(IEnumerable<(Vector3 Way, float Off)> sides, float edge, Vector3 size)
    {
        var planes = sides.Select(s => (Way: s.Way.Normalized(), s.Off)).ToList();
        int whole = planes.Count;
        if (edge > 0f)
            for (int i = 0; i < whole; i++)
            {
                var face = Side(planes, i, whole);
                for (int k = 0; k < face.Count; k++)
                {
                    int j = face[k].With;
                    if (j <= i || j >= whole) continue;
                    Vector3 a = face[k].At, b = face[(k + 1) % face.Count].At, way = (planes[i].Way + planes[j].Way).Normalized();
                    if (a.DistanceTo(b) > 0.02f && planes[i].Way.Dot(planes[j].Way) < 0.96f) planes.Add((way, way.Dot((a + b) / 2f) - edge));
                }
            }
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < planes.Count; i++)
        {
            var at = Side(planes, i, planes.Count).Select(c => c.At * size).ToArray();
            if (at.Length < 3) continue;
            Vector3 n = (planes[i].Way / size).Normalized();
            for (int k = 1; k + 1 < at.Length; k++)
            {
                bool turned = (at[k] - at[0]).Cross(at[k + 1] - at[0]).Dot(n) > 0f; // (Godot's front faces are clockwise)
                foreach (Vector3 c in turned ? new[] { at[0], at[k + 1], at[k] } : new[] { at[0], at[k], at[k + 1] })
                {
                    tool.SetNormal(n);
                    tool.SetColor(i < whole ? Colors.White : Colors.Black);
                    tool.AddVertex(c);
                }
            }
        }
        return tool.Commit();
    }

    /// <summary>The corners of one plane's face, each with the plane its next edge is shared with.</summary>
    static List<(Vector3 At, int With)> Side(List<(Vector3 Way, float Off)> planes, int i, int count)
    {
        var (way, off) = planes[i];
        Vector3 u = way.Cross(MathF.Abs(way.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized(), v = way.Cross(u);
        var face = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(c => (At: way * off + (u * c.Item1 + v * c.Item2) * 4f, With: -1)).ToList();
        for (int j = 0; j < count && face.Count > 0; j++)
        {
            if (j == i) continue;
            var (cut, far) = planes[j];
            var next = new List<(Vector3, int)>();
            for (int k = 0; k < face.Count; k++)
            {
                var a = face[k];
                var b = face[(k + 1) % face.Count];
                float da = cut.Dot(a.At) - far, db = cut.Dot(b.At) - far;
                if (da <= 0f) next.Add(a);
                if (da <= 0f != db <= 0f) next.Add((a.At.Lerp(b.At, da / (da - db)), da <= 0f ? j : a.With));
            }
            face = next;
        }
        return face;
    }

    static float R(Random dice, float a, float b) => a + (b - a) * (float)dice.NextDouble();
    static Vector3 Way(Random dice) { while (true) { var v = new Vector3(R(dice, -1, 1), R(dice, -1, 1), R(dice, -1, 1)); if (v.Length() is > 0.2f and < 1f) return v.Normalized(); } }
    static readonly Vector3[] Six = { Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward };

    /// <summary>A piece of broken rock.</summary>
    static ArrayMesh Rock(Random dice, Vector3 size, int splits = 17, float rough = 0.28f, float edge = 0.018f) =>
        Cut(Six.Select(w => ((w + Way(dice) * 0.25f).Normalized(), R(dice, 0.85f, 1f))).Concat(Enumerable.Range(0, splits).Select(_ => (Way(dice), R(dice, 1f - rough, 1f)))), edge, size);

    /// <summary>A block, its sides drawn in towards its top by <paramref name="draw"/>.</summary>
    static ArrayMesh Block(float x, float y, float z, float edge = 0.014f, float draw = 0f) =>
        Cut(new[] { (Vector3.Up, y / 2), (Vector3.Down, y / 2) }.Concat(new[] { (Vector3.Right, x), (Vector3.Left, x), (Vector3.Back, z), (Vector3.Forward, z) }.Select(s =>
        {
            Vector3 way = (s.Item1 + Vector3.Up * (draw / y)).Normalized();
            return (way, way.Dot(s.Item1 * (s.Item2 - draw) / 2f));
        })), edge, Vector3.One);

    /// <summary>A six-sided crystal standing on y 0, its point cut by slanting faces of unequal size.</summary>
    static ArrayMesh Crystal(Random dice, float wide, float high, float edge = 0.012f, float point = 1.1f) =>
        Cut(Enumerable.Range(0, 6).SelectMany(i =>
        {
            float a = MathF.Tau * i / 6f + R(dice, -0.12f, 0.12f);
            Vector3 side = new(MathF.Cos(a), 0.05f, MathF.Sin(a)), tip = new(MathF.Cos(a), point * R(dice, 0.7f, 1.3f), MathF.Sin(a));
            return new[] { (side.Normalized(), wide * R(dice, 0.8f, 1f)), (tip.Normalized(), tip.Normalized().Dot(new Vector3(0f, high, 0f))) };
        }).Append((Vector3.Down, 0f)), edge, Vector3.One);

    static Mesh Rod(float r, float h, int round = 20, float top = -1f) => new CylinderMesh { TopRadius = top < 0f ? r : top, BottomRadius = r, Height = h, RadialSegments = round };
    static Mesh Ball(float r, float h, int round = 20) => new SphereMesh { Radius = r, Height = h, RadialSegments = round, Rings = round / 2 };

    // ---- The looks --------------------------------------------------------------------------

    /// <summary>The material's look, by its item's id; one without a look of its own stops whatever asks for it.</summary>
    public static Node3D Of(string id)
    {
        var root = new Node3D();
        int seedOf = id.Aggregate(17, (h, c) => (h * 31 + c) & 0xfffff);
        var dice = new Random(seedOf);
        Node3D into = root;
        void Add(Mesh mesh, Matter m, Vector3 at, Vector3? turn = null) =>
            into.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Made(m, R(dice, 0f, 40f)), Position = at, RotationDegrees = turn ?? Vector3.Zero });
        void Group(Vector3 turn, Action draw, Vector3? at = null)
        {
            Node3D was = into;
            into = new Node3D { RotationDegrees = turn, Position = at ?? Vector3.Zero };
            was.AddChild(into);
            draw();
            into = was;
        }
        void Heap(Matter m)
        {
            Add(Rock(dice, new(0.54f, 0.48f, 0.48f)), m, new(-0.1f, 0.06f, 0.14f), new(8, 20, 10));
            Add(Rock(dice, new(0.33f, 0.29f, 0.31f)), m, new(0.42f, -0.17f, -0.16f), new(0, 60, -12));
            Add(Rock(dice, new(0.25f, 0.21f, 0.25f)), m, new(-0.34f, -0.24f, -0.38f), new(10, 5, 0));
            Add(Rock(dice, new(0.1f, 0.08f, 0.1f), 6), m, new(0.1f, -0.36f, -0.46f));
        }
        void Tall(Matter m)
        {
            Add(Rock(dice, new(0.42f, 0.68f, 0.4f)), m, new(-0.02f, 0.06f, 0f), new(0, 25, 14));
            Add(Rock(dice, new(0.21f, 0.17f, 0.2f), 10), m, new(0.42f, -0.42f, -0.2f));
            Add(Rock(dice, new(0.17f, 0.13f, 0.17f), 10), m, new(-0.34f, -0.46f, -0.32f), new(0, 70, 0));
            Add(Rock(dice, new(0.08f, 0.06f, 0.08f), 6), m, new(0.12f, -0.52f, -0.44f));
        }
        void Slabs(Matter m)
        {
            Add(Rock(dice, new(0.68f, 0.24f, 0.5f), 12, 0.2f), m, new(0f, -0.24f, 0.02f), new(0, 15, 4));
            Add(Rock(dice, new(0.5f, 0.2f, 0.42f), 12, 0.2f), m, new(0.05f, 0.06f, 0.04f), new(6, -30, -10));
            Add(Rock(dice, new(0.3f, 0.15f, 0.27f), 12, 0.2f), m, new(-0.08f, 0.32f, 0.02f), new(-6, 40, 8));
        }
        void Nuggets(Matter m, float size)
        {
            foreach (var (x, y, z, s) in new[] { (-0.38f, -0.3f, 0.14f, 1f), (0f, -0.28f, 0.24f, 1.2f), (0.4f, -0.3f, 0.1f, 1f), (-0.2f, -0.3f, -0.28f, 1.05f), (0.2f, -0.3f, -0.3f, 1f), (0.56f, -0.36f, -0.24f, 0.6f), (-0.54f, -0.36f, -0.2f, 0.65f), (-0.16f, 0f, 0.04f, 1.1f), (0.22f, -0.02f, -0.02f, 1f), (0.02f, 0.25f, 0.04f, 0.9f), (0.02f, -0.38f, -0.56f, 0.5f) })
                Add(Rock(dice, new Vector3(1f, 0.85f, 1f) * size * s, 12), m, new(x, y, z), new(R(dice, -30, 30), R(dice, 0, 360), R(dice, -30, 30)));
        }
        void Cluster(Matter m, params (float X, float Z, float Wide, float High, float LeanX, float LeanZ)[] all)
        {
            foreach (var c in all) Add(Crystal(dice, c.Wide, c.High), m, new(c.X, -0.42f, c.Z), new(c.LeanX, R(dice, 0, 60), c.LeanZ));
        }
        var standing = new[] { (0f, 0.06f, 0.17f, 1.02f, 2f, -5f), (0.22f, 0f, 0.13f, 0.72f, -6f, -24f), (-0.22f, 0.02f, 0.13f, 0.66f, 4f, 24f), (0.06f, -0.2f, 0.11f, 0.5f, -24f, -8f), (-0.14f, -0.2f, 0.09f, 0.36f, -26f, 22f), (0.27f, -0.16f, 0.08f, 0.32f, -20f, -36f) };
        void Bars(Matter m, Matter stamp)
        {
            // Two cast bars, one across the other's back: the lip of the mould round the top, and a mark pressed into it.
            void Bar()
            {
                Add(Block(1.08f, 0.3f, 0.5f, 0.014f, 0.07f), m, Vector3.Zero);
                Add(Block(0.8f, 0.012f, 0.25f, 0.004f), stamp, new(0, 0.147f, 0));
                foreach (float x in new[] { -0.22f, 0f, 0.22f }) Add(Block(0.13f, 0.012f, 0.13f, 0.004f), m, new(x, 0.153f, 0), new(0, 45, 0));
            }
            Group(new(0, 8, 0), Bar, new(0, -0.18f, 0));
            Group(new(0, -16, 0), Bar, new(0.02f, 0.14f, 0.02f));
        }
        void Logs(float r, float along, Matter bark, Matter end)
        {
            foreach (var (z, y, t) in new[] { (-0.25f, -0.2f, 10f), (0.25f, -0.2f, 80f), (0f, 0.22f, 40f) })
                Group(new(0, 0, 90), () => { Add(Rod(r, along), bark, Vector3.Zero, new(0, t, 0)); Add(Rod(r * 0.86f, along + 0.02f), end, Vector3.Zero, new(0, t, 0)); }, new(R(dice, -0.05f, 0.05f), y, z));
        }
        switch (id)
        {
            // ---- raw
            case "iron-ore": Heap(new("9a5638", "5a2d1e") { Edge = "c98a66", Vein = "c4c9ce", Veins = 0.6f, VeinScale = 1.9f, Metal = 0.01f, Bump = 0.6f, Flecks = 0f }); break;
            case "copper-ore": Tall(new("5f9582", "35594e") { Edge = "a9d2c0", Vein = "e08a4c", Veins = 0.8f, VeinScale = 1.7f, Metal = 0.01f, Bump = 0.6f }); break;
            case "silicon-ore":
                Add(Rock(dice, new(0.62f, 0.2f, 0.46f), 14), new("8f8b86", "5f5c5a") { Bump = 0.6f, Flecks = 9f, Vein = "d8d6d0" }, new(0, -0.38f, 0));
                Cluster(new("e2dfd6", "a9aebc") { Edge = "ffffff", Grain = 1.6f, Bump = 0.1f, Rough = 0.15f, Metal = 0.3f }, (0f, 0.08f, 0.2f, 0.82f, 0f, 4f), (0.3f, 0f, 0.17f, 0.56f, -4f, -22f), (-0.3f, 0.02f, 0.17f, 0.6f, 6f, 20f), (0.1f, -0.24f, 0.14f, 0.4f, -26f, -6f), (-0.18f, -0.24f, 0.12f, 0.34f, -24f, 18f));
                break;
            case "carbon-ore": Nuggets(new("4a4954", "232229") { Edge = "b6b5c6", Bump = 0.25f, Rough = 0.25f, Metal = 0.5f, Layers = 26f }, 0.27f); break;
            case "burnstone":
                Tall(new("d3c23a", "8f7d22") { Edge = "fbf3a0", Bump = 0.55f, Grain = 4f, Flecks = 8f, Vein = "f8f2a6" });
                foreach (var (x, y, z, s) in new[] { (0.12f, 0.42f, -0.2f, 0.09f), (-0.14f, 0.12f, -0.34f, 0.08f), (0.22f, 0.02f, -0.3f, 0.1f), (0.02f, -0.2f, -0.38f, 0.07f), (0.3f, 0.28f, 0f, 0.07f) })
                    Add(Rock(dice, Vector3.One * s, 6, 0.2f, 0.06f), new("f4e85c", "d1bf34") { Edge = "fffbd0", Rough = 0.2f, Bump = 0.05f }, new(x, y, z), new(R(dice, 0, 90), R(dice, 0, 90), 0));
                break;
            case "cobalt-ore": Slabs(new("6b7386", "3a4258") { Edge = "a3aeca", Vein = "3f86f2", Veins = 0.75f, VeinScale = 1.9f, Bump = 0.6f, Layers = 14f, Glow = 0.25f }); break;
            case "magnesium-ore":
                // Leaves of pale stone standing out of the dark rock they grow in.
                Add(Rock(dice, new(0.6f, 0.2f, 0.42f), 14), new("6b5a4c", "40352c") { Edge = "a08a76", Bump = 0.6f }, new(0, -0.4f, 0));
                foreach (var (x, z, a, h) in new[] { (-0.36f, 0.04f, 34f, 0.42f), (-0.2f, -0.06f, 20f, 0.56f), (-0.04f, 0.04f, 7f, 0.66f), (0.12f, -0.05f, -7f, 0.6f), (0.27f, 0.05f, -20f, 0.5f), (0.4f, -0.04f, -34f, 0.36f) })
                    Add(Rock(dice, new(0.06f, h, 0.34f), 12, 0.25f, 0.05f), new("e3dccb", "a39a86") { Edge = "ffffff", Bump = 0.4f, Grain = 3f, Rough = 0.5f }, new(x, -0.32f + h * 0.55f, z), new(0, R(dice, -8, 8), a));
                break;
            case "neodymium-ore": Tall(new("6f4d59", "43303a") { Edge = "c795a6", Vein = "ffb3cb", Veins = 0.5f, VeinScale = 2f, Metal = 0.01f, Bump = 0.5f, Layers = 12f }); break;
            case "gold-ore":
                Heap(new("655e56", "39342f") { Edge = "a19788", Vein = "ffcf30", Veins = 0.9f, VeinScale = 1.9f, Metal = 0.01f, Bump = 0.6f });
                foreach (var (x, y, z, s) in new[] { (0.02f, 0.28f, -0.28f, 0.15f), (-0.26f, 0.12f, -0.32f, 0.11f), (0.24f, 0.02f, -0.3f, 0.12f), (0.46f, -0.02f, -0.36f, 0.09f), (0.12f, -0.34f, -0.5f, 0.09f) })
                    Add(Rock(dice, new Vector3(1f, 0.8f, 1f) * s, 14, 0.3f, 0.06f), new("ffc926", "c98712") { Edge = "fff0a0", Metal = 1f, Rough = 0.3f, Bump = 0.3f, Grain = 6f }, new(x, y, z));
                break;
            case "gravium-ore": Heap(new("75629c", "47396a") { Edge = "c9b5f5", Vein = "a07cff", Veins = 0.6f, VeinScale = 2f, Glow = 0.8f, Bump = 0.55f }); break;
            case "emberite-ore": Tall(new("38292a", "191214") { Edge = "80584c", Vein = "ff4a12", Veins = 0.5f, VeinScale = 1.8f, Glow = 1.3f, Bump = 0.6f }); break;
            case "starsilver-ore": Slabs(new("8fa3c4", "5f7398") { Edge = "dbe8ff", Vein = "ffffff", Veins = 0.4f, VeinScale = 2.2f, Glow = 0.6f, Metal = 0.01f, Bump = 0.45f, Flecks = 11f, Grain = 2f }); break;
            case "ice":
                var frost = new Matter("bfe2f0", "86bfd8") { Edge = "ffffff", Vein = "f6fcff", Veins = 0.5f, VeinScale = 2.4f, Flecks = 8f, Grain = 1.8f, Bump = 0.12f, Rough = 0.12f, Metal = 0.35f };
                Add(Block(0.64f, 0.58f, 0.6f, 0.03f), frost, new(-0.12f, 0f, 0.08f), new(6, 20, 4));
                Add(Block(0.42f, 0.36f, 0.38f, 0.025f), frost with { Base = "d9f0f8" }, new(0.36f, -0.13f, -0.24f), new(-6, 52, 10));
                Add(Block(0.28f, 0.24f, 0.26f, 0.02f), frost, new(-0.36f, -0.2f, -0.36f), new(0, 10, -8));
                Add(Rock(dice, new(0.09f, 0.07f, 0.09f), 6), frost, new(0.02f, -0.27f, -0.44f));
                break;
            case "stone":
                var grey = new Matter("9d9a93", "67645f") { Edge = "b9b6ae", Bump = 0.3f, Grain = 3.4f, Flecks = 11f, Vein = "4d4a47", Rough = 0.95f };
                foreach (var (x, y, z, sx, sy, b) in new[] { (-0.16f, 0f, 0.1f, 0.44f, 0.36f, "9d9a93"), (0.36f, -0.12f, -0.14f, 0.31f, 0.24f, "b3aea3"), (-0.3f, -0.2f, -0.36f, 0.23f, 0.17f, "8a8984"), (0.12f, -0.27f, -0.42f, 0.13f, 0.1f, "a8a49b") })
                    Add(Rock(dice, new(sx, sy, sx), 60, 0.07f, 0.02f), grey with { Base = b }, new(x, y, z), new(0, R(dice, 0, 90), R(dice, -10, 10)));
                break;
            case "biomass":
                // A sheaf of cut plants: long leaves with a rib down each, some seed heads, twine round the middle.
                for (int i = 0; i < 15; i++)
                {
                    float at = (i - 7) / 7f, back = (i % 3 - 1) * 0.1f, high = 0.8f - 0.16f * MathF.Abs(at) + R(dice, -0.08f, 0.08f);
                    string b = (i % 4) switch { 0 => "9db84c", 1 => "6d9238", 2 => "4f7a34", _ => "b59a52" };
                    Group(new(R(dice, -6, 6), R(dice, -30, 30), -at * 30f), () =>
                    {
                        Add(Cut(new[] { (new Vector3(1, 0.18f, 0), 0.07f), (new Vector3(-1, 0.18f, 0), 0.07f), (new Vector3(1, -0.1f, 0), 0.08f), (new Vector3(-1, -0.1f, 0), 0.08f), (new Vector3(0, 0, 1), 0.018f), (new Vector3(0.35f, 0, -1), 0.02f), (new Vector3(-0.35f, 0, -1), 0.02f), (Vector3.Up, high), (Vector3.Down, 0.5f) }, 0.008f, Vector3.One),
                            new(b, new Color(b).Darkened(0.4f).ToHtml(false)) { Bark = 0f, Grain = 5f, Bump = 0.2f }, Vector3.Zero);
                        if (i % 5 == 2) Add(Ball(0.05f, 0.24f, 10), new("d8b45a", "8f6a2c") { Flecks = 26f, Vein = "f2dc94", Bump = 0.8f, Grain = 9f }, new(0, high * 0.62f, 0));
                    }, new(at * 0.13f, -0.08f, back));
                }
                foreach (float y in new[] { -0.17f, -0.12f, -0.07f }) Add(new TorusMesh { InnerRadius = 0.2f, OuterRadius = 0.265f, Rings = 24, RingSegments = 8 }, new("a57f48", "6c4d28") { Grain = 9f, Bump = 0.6f }, new(0, y, 0), new(R(dice, -4, 4), 0, R(dice, -4, 4)));
                break;
            case "pentaxite": Cluster(new("3fc6c0", "17757c") { Edge = "c8fffa", Grain = 1.6f, Bump = 0.08f, Rough = 0.15f, Metal = 0.4f, Lit = 0.1f }, standing); Add(Rock(dice, new(0.4f, 0.13f, 0.34f), 10), new("4b6a6c", "2b3f42") { Bump = 0.6f }, new(0, -0.44f, 0)); break;
            case "fold-crystal-raw": Cluster(new("ab78da", "6a3f9c") { Edge = "f0d8ff", Grain = 1.6f, Bump = 0.08f, Rough = 0.2f, Metal = 0.4f, Lit = 0.08f }, standing); Add(Rock(dice, new(0.56f, 0.2f, 0.48f), 14), new("6c5e74", "3f3547") { Bump = 0.6f, Vein = "ab78da", Veins = 0.8f }, new(0, -0.42f, 0)); break;
            case "rimefire-crystal": Cluster(new("3d8bff", "1445c4") { Edge = "d0ecff", Grain = 1.6f, Bump = 0.08f, Rough = 0.12f, Lit = 0.35f }, standing); Add(Rock(dice, new(0.54f, 0.18f, 0.46f), 14), new("e4f3fa", "a5c8da") { Edge = "ffffff", Bump = 0.5f, Grain = 5f, Flecks = 12f }, new(0, -0.42f, 0)); break;
            case "voidglass-shard":
                var night = new Matter("4a3aa8", "1f1558") { Edge = "a394ff", Stars = 1f, Grain = 1.4f, Bump = 0.06f, Rough = 0.6f };
                Group(new(0, 20, -18), () => Add(Cut(new[] { (new Vector3(1, 0.32f, 0.3f), 0.2f), (new Vector3(-1, 0.22f, 0.4f), 0.2f), (new Vector3(0.3f, 0.2f, -1), 0.13f), (new Vector3(-0.6f, 0.1f, -1), 0.15f), (new Vector3(0, 0, 1), 0.12f), (new Vector3(0.5f, -1, 0), 0.4f), (new Vector3(-0.7f, -1, -0.2f), 0.44f) }, 0.016f, Vector3.One), night, Vector3.Zero), new(0.08f, 0f, 0f));
                Group(new(0, 60, 32), () => Add(Cut(new[] { (new Vector3(1, 0.4f, 0.3f), 0.17f), (new Vector3(-1, 0.3f, 0.4f), 0.17f), (new Vector3(0.3f, 0.3f, -1), 0.13f), (new Vector3(-0.6f, 0.1f, -1), 0.1f), (new Vector3(0, 0, 1), 0.09f), (new Vector3(0.3f, -1, 0), 0.24f) }, 0.014f, Vector3.One), night, Vector3.Zero), new(-0.34f, -0.24f, -0.1f));
                Add(Rock(dice, new(0.08f, 0.05f, 0.08f), 5, 0.4f), night, new(0.3f, -0.44f, -0.24f));
                break;
            case "stormcore-nodule":
                Add(Rock(dice, new(0.52f, 0.5f, 0.5f), 26, 0.14f), new("4a5061", "262a36") { Edge = "8d95aa", Vein = "fff45c", Veins = 0.2f, VeinScale = 1.1f, Glow = 1.4f, Bump = 0.6f }, Vector3.Zero);
                Add(Rock(dice, new(0.17f, 0.13f, 0.16f), 8), new("4a5061", "262a36") { Edge = "8d95aa", Bump = 0.6f }, new(0.44f, -0.38f, -0.3f));
                break;
            case "meat":
                // A cut across the leg: marbled red in a rim of fat, skin round it, the bone's end in its middle with its marrow.
                Group(new(-32, 0, 10), () =>
                {
                    Vector3 slab = new(1f, 1f, 0.82f);
                    Add(Cut(Enumerable.Range(0, 22).Select(i => { float a = MathF.Tau * i / 22f; return (new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), 0.58f + 0.03f * MathF.Sin(a * 3f)); }).Concat(new[] { (Vector3.Up, 0.12f), (Vector3.Down, 0.12f) }), 0.03f, slab), new("f3dcb4", "e0bd8c") { Edge = "fbecd0", Grain = 2.5f, Rough = 0.5f, Bump = 0.1f }, Vector3.Zero);
                    Add(Cut(Enumerable.Range(0, 22).Select(i => { float a = MathF.Tau * i / 22f; return (new Vector3(MathF.Cos(a), 0, MathF.Sin(a)), 0.5f + 0.035f * MathF.Sin(a * 3f)); }).Concat(new[] { (Vector3.Up, 0.135f), (Vector3.Down, 0.1f) }), 0.02f, slab), new("c8362f", "8e1f20") { Edge = "e0685c", Vein = "f6cfc0", Veins = 0.75f, VeinScale = 2.6f, Grain = 4f, Rough = 0.35f, Bump = 0.25f }, Vector3.Zero);
                    Add(Rod(0.15f, 0.29f), new("f6efdf", "d8c8aa") { Grain = 6f }, new(0.06f, 0, 0.04f));
                    Add(Rod(0.085f, 0.3f), new("d89a86", "a85c50") { Grain = 9f, Bump = 0.5f }, new(0.06f, 0, 0.04f));
                });
                break;
            case "hide":
                Vector3[] skin = new (float X, float Z)[]
                {
                    (0.1f, -0.66f), (0.15f, -0.46f), (0.32f, -0.44f), (0.56f, -0.6f), (0.64f, -0.46f), (0.42f, -0.24f), (0.36f, -0.1f), (0.4f, 0.04f), (0.35f, 0.18f), (0.46f, 0.3f), (0.66f, 0.46f), (0.54f, 0.58f), (0.3f, 0.46f), (0.12f, 0.5f), (0.04f, 0.72f),
                    (-0.06f, 0.5f), (-0.28f, 0.47f), (-0.5f, 0.62f), (-0.62f, 0.48f), (-0.42f, 0.3f), (-0.37f, 0.16f), (-0.42f, 0.02f), (-0.35f, -0.12f), (-0.44f, -0.26f), (-0.66f, -0.44f), (-0.54f, -0.58f), (-0.3f, -0.42f), (-0.14f, -0.47f), (-0.1f, -0.64f),
                }.Select(v => new Vector3(v.X, 0f, v.Z)).ToArray();
                Group(new(-40, -20, 0), () =>
                {
                    Add(Flat(skin, 0.05f), new("e6c79c", "b8915f") { Grain = 6f }, Vector3.Zero);
                    Add(Flat(skin.Select(v => v * 0.9f).ToArray(), 0.03f), new("9a653a", "5e3a20") { Grain = 7f, Bump = 0.9f, Streak = 0f }, new(0, 0.03f, 0));
                    Add(Flat(skin.Select(v => new Vector3(v.X * 0.46f, 0f, v.Z * 0.8f)).ToArray(), 0.02f), new("6e4426", "3f2614") { Grain = 7f, Bump = 0.9f }, new(0, 0.05f, 0));
                    Add(Flat(skin.Select(v => new Vector3(v.X * 0.16f, 0f, v.Z * 0.74f)).ToArray(), 0.02f), new("40281a", "22140c") { Grain = 7f, Bump = 0.9f }, new(0, 0.065f, 0));
                });
                break;
            case "rare-tissue":
                Group(new(0, 0, -24), () =>
                {
                    Add(Rod(0.265f, 0.6f, 28), new("d24b80", "7d1f49") { Vein = "ffb7d2", Veins = 1.1f, VeinScale = 2.4f, Glow = 0.25f, Rough = 0.12f, Metal = 0.35f, Bump = 0.1f }, Vector3.Zero);
                    Add(Rod(0.285f, 0.6f, 28), new("f6dbe6", "d9b4c4") { Clear = 0.82f, Rough = 0.05f, Metal = 0.8f, Bump = 0f }, Vector3.Zero);
                    Add(Block(0.05f, 0.44f, 0.012f, 0.004f), new("ffffff", "ffffff") { Lit = 0.5f }, new(-0.08f, 0, -0.29f), new(0, 15, 0));
                    foreach (float y in new[] { -0.4f, 0.4f })
                    {
                        Add(Rod(0.32f, 0.2f, 28), Metal("c9d0d6", "8d959d", "ffffff"), new(0, y, 0));
                        foreach (float g in new[] { -0.05f, 0.05f }) Add(Rod(0.324f, 0.022f, 28), new("4c545c", "343a41"), new(0, y + g, 0));
                    }
                });
                break;
            case "wood":
                Logs(0.25f, 1.05f, new("80593a", "3f2817") { Edge = "a87c56", Bark = 3.6f, Grain = 1f, Bump = 0.9f, Rough = 0.95f }, new("dcb47c", "a87642") { Rings = 95f, Grain = 5f, Bump = 0.15f });
                break;
            // ---- refined
            case "iron-bar": Bars(Metal("7f868d", "565c63", "cdd3d8"), Metal("6d747b", "4d535a", "9aa1a8")); break;
            case "copper-bar": Bars(Metal("cf7440", "93471f", "ffc199"), Metal("a4542a", "763716", "e09162")); break;
            case "cobalt-bar": Bars(Metal("3f74cf", "24478f", "a9cbff"), Metal("2c55a3", "1c386f", "6f9ce6")); break;
            case "neodymium-bar": Bars(Metal("cb93a6", "93606f", "ffdde8"), Metal("a36c7d", "774b58", "dba7b7")); break;
            case "gold-bar": Bars(Metal("f2bd24", "b87c10", "fff2a8"), Metal("c98f14", "93620a", "f6cf5c")); break;
            case "gravium-ingot": Bars(Metal("8a6ad2", "56409a", "dccdff") with { Vein = "c9acff", Veins = 0.12f, VeinScale = 2f, Glow = 0.9f }, Metal("634aa6", "443178", "a48be4")); break;
            case "starsilver-bar": Bars(Metal("dcebff", "a9c4ee", "ffffff") with { Vein = "8fc4ff", Flecks = 9f, Glow = 0.4f, Lit = 0.12f }, Metal("a9c8f6", "86a8de", "ffffff")); break;
            case "emberite": Bars(new("3e2a2a", "1e1415") { Edge = "9a5a48", Vein = "ff5416", Veins = 0.4f, VeinScale = 1.9f, Glow = 1.4f, Bump = 0.4f, Metal = 0.3f, Rough = 0.5f }, new("ff6a1c", "e03a08") { Lit = 0.9f }); break;
            case "silicon-wafer":
                for (int i = 0; i < 3; i++)
                    Group(new(-24, 20, 0), () =>
                    {
                        Add(Rod(0.54f, 0.03f, 48), Metal("7a8398", "4d566b", "dfe6f5"), Vector3.Zero);
                        Add(Rod(0.5f, 0.036f, 48), new("8ba0cf", "4a5b8c") { Grid = 7f, Metal = 0.8f, Rough = 0.1f, Bump = 0f }, Vector3.Zero);
                    }, new(0.1f * i - 0.1f, 0.2f * i - 0.2f, 0));
                break;
            case "graphite":
                foreach (var (z, y) in new[] { (-0.21f, -0.17f), (0.21f, -0.17f), (0f, 0.19f) })
                    Group(new(0, 0, 90), () =>
                    {
                        Add(Cut(Enumerable.Range(0, 6).Select(i => (new Vector3(MathF.Cos(MathF.Tau * i / 6f), 0, MathF.Sin(MathF.Tau * i / 6f)), 0.18f)).Concat(new[] { (Vector3.Up, 0.54f), (Vector3.Down, 0.54f) }), 0.018f, Vector3.One), new("716e7b", "45434e") { Edge = "c9c6d4", Bark = 5f, Grain = 1.2f, Bump = 0.15f, Metal = 0.9f, Rough = 0.35f }, Vector3.Zero);
                        Add(Rod(0.1f, 1.09f), new("2a2830", "17161b") { Rings = 120f }, Vector3.Zero);
                    }, new(0, y, z));
                break;
            case "glass": Pane(new("8fd3c8", "74bcb1") { Edge = "bfeee6", Clear = 0.52f, Rough = 0.6f, Bump = 0f, Grain = 0.5f }, new("2f8f83", "1f6f66") { Edge = "9fe3d8", Lit = 0.22f, Bump = 0f, Grain = 1f }); break;
            case "voidglass": Pane(new("3a2d86", "1a1244") { Edge = "8d7df0", Stars = 1f, Rough = 0.6f, Bump = 0f, Grain = 1.8f }, new("7a68ea", "5a49c8") { Edge = "b3a6ff", Lit = 0.25f, Bump = 0f, Grain = 1f }); break;
            case "polymer":
                for (int layer = 0; layer < 4; layer++)
                    for (int count = new[] { 16, 11, 6, 1 }[layer], k = 0; k < count; k++)
                    {
                        float round = MathF.Tau * k / count + layer * 0.4f, far = new[] { 0.52f, 0.36f, 0.19f, 0f }[layer];
                        string b = dice.Next(3) switch { 0 => "f4efe2", 1 => "bcd9e6", _ => "e6d9bd" };
                        Add(new CapsuleMesh { Radius = 0.098f, Height = 0.27f, RadialSegments = 14, Rings = 5 }, new(b, new Color(b).Darkened(0.22f).ToHtml(false)) { Grain = 1.5f, Bump = 0f, Rough = 0.15f, Metal = 0.5f }, new(MathF.Cos(round) * far, -0.3f + 0.17f * layer, MathF.Sin(round) * far), new(dice.Next(50, 130), dice.Next(360), 0));
                    }
                break;
            case "ceramic":
                // Square glazed tiles, white with a drawn border: a short stack and one stood against it.
                var glaze = new Matter("f3f1ea", "dcd8cc") { Edge = "ffffff", Grain = 1.2f, Bump = 0.03f, Rough = 0.1f, Metal = 0.5f };
                var clay = new Matter("c98f6c", "9a6446") { Grain = 6f };
                void Tile() { Add(Block(0.84f, 0.05f, 0.84f, 0.01f), clay, new(0, -0.05f, 0)); Add(Block(0.84f, 0.06f, 0.84f, 0.016f), glaze, Vector3.Zero); foreach (var (x, z, a, b) in new[] { (0f, -0.32f, 0.68f, 0.045f), (0f, 0.32f, 0.68f, 0.045f), (-0.32f, 0f, 0.045f, 0.68f), (0.32f, 0f, 0.045f, 0.68f) }) Add(Block(a, 0.066f, b, 0f), new("4d86a8", "356a8c") { Rough = 0.1f }, new(x, 0, z)); Add(Block(0.24f, 0.066f, 0.24f, 0f), new("4d86a8", "356a8c") { Rough = 0.1f }, Vector3.Zero, new(0, 45, 0)); }
                foreach (var (y, t) in new[] { (-0.4f, 0f), (-0.27f, 7f), (-0.14f, -4f) }) Group(new(0, t, 0), Tile, new(0, y, 0.04f));
                Group(new(-58, 6, 0), Tile, new(-0.02f, 0.22f, 0.2f));
                break;
            case "concrete-mix":
                // A paper sack, square at its corners and full, its top folded over and stitched; a little spilt beside it.
                var paper = new Matter("c9b795", "a08e6c") { Edge = "e6d8ba", Grain = 5f, Bump = 0.4f, Rough = 0.95f };
                Group(new(0, 22, 0), () =>
                {
                    Add(Cut(new[] { (new Vector3(1, 0.1f, 0), 0.36f), (new Vector3(-1, 0.1f, 0), 0.36f), (new Vector3(0, 0.22f, 1), 0.27f), (new Vector3(0, 0.22f, -1), 0.27f), (new Vector3(1, -0.4f, 0), 0.42f), (new Vector3(-1, -0.4f, 0), 0.42f), (Vector3.Down, 0.44f), (Vector3.Up, 0.48f), (new Vector3(0, 1, 1.1f), 0.42f), (new Vector3(0, 1, -1.1f), 0.42f) }, 0.035f, Vector3.One), paper, Vector3.Zero);
                    Add(Block(0.62f, 0.12f, 0.1f, 0.015f), paper with { Base = "b8a581" }, new(0, 0.5f, 0));
                    for (int i = 0; i < 9; i++) Add(Block(0.035f, 0.014f, 0.11f, 0f), new("8a3a2c", "6c2b20"), new(-0.26f + i * 0.065f, 0.5f, -0.001f));
                    Add(Block(0.56f, 0.24f, 0.02f, 0f), new("6e7378", "565b60") { Grain = 5f }, new(0, 0.0f, -0.272f), new(12.4f, 0, 0));
                    foreach (float x in new[] { -0.13f, 0.11f }) Add(Block(0.17f, 0.09f, 0.02f, 0f), new("d8d4ca", "c2beb4"), new(x, 0.0f, -0.279f), new(12.4f, 0, 0));
                });
                Add(Rod(0.25f, 0.24f, 20, 0.03f), new("a5a49f", "7d7c78") { Grain = 12f, Bump = 0.8f, Flecks = 22f, Vein = "6a6966" }, new(0.4f, -0.32f, -0.36f));
                break;
            case "magnesium-powder":
                var tray = Metal("767d88", "4c525c", "c4cad3") with { Streak = 0f };
                Add(Rod(0.5f, 0.14f, 36, 0.58f), tray, new(0, -0.3f, 0));
                Add(new TorusMesh { InnerRadius = 0.545f, OuterRadius = 0.6f, Rings = 36, RingSegments = 10 }, tray, new(0, -0.23f, 0));
                Add(Rod(0.53f, 0.16f, 36, 0.38f), new("dfe1e6", "aeb2bb") { Grain = 9f, Bump = 0.7f, Flecks = 20f, Vein = "ffffff" }, new(0, -0.16f, 0));
                Add(Rod(0.38f, 0.32f, 36, 0.05f), new("eceef2", "bcc0c9") { Grain = 9f, Bump = 0.7f, Flecks = 20f, Vein = "ffffff" }, new(0, 0.08f, 0));
                foreach (var (x, z) in new[] { (0.62f, -0.3f), (0.5f, -0.46f), (-0.3f, -0.62f) }) Add(Rock(dice, Vector3.One * 0.045f, 5), new("e4e6ea", "b4b8c0"), new(x, -0.35f, z));
                break;
            case "fold-crystal":
                var fold = new Matter("8c3ff0", "4a16a0") { Edge = "f2d6ff", Vein = "ffd9ff", Lit = 0.3f, Grain = 1.3f, Bump = 0.05f, Rough = 0.06f, Metal = 0.6f };
                void Gem(float wide, float up, float down) => Add(Cut(Enumerable.Range(0, 6).SelectMany(i => { float a = MathF.Tau * (i + 0.5f) / 6f; Vector3 w = new(MathF.Cos(a), 0, MathF.Sin(a)); return new[] { (w, wide), ((w + Vector3.Up * wide * 1.15f / up).Normalized(), (w + Vector3.Up * wide * 1.15f / up).Normalized().Y * up), ((w + Vector3.Down * wide * 1.15f / down).Normalized(), (w + Vector3.Up * wide * 1.15f / down).Normalized().Y * down) }; }), 0.014f, Vector3.One), fold, Vector3.Zero);
                Group(new(0, 15, -14), () => Gem(0.27f, 0.68f, 0.5f));
                Group(new(0, 60, -34), () => Gem(0.13f, 0.32f, 0.24f), new(0.4f, -0.24f, -0.12f));
                break;
            case "stormcore":
                // The nodule charged: its shell in plates off the light inside, in a cage: a foot to stand on, four straps, a belt, and a cap with the contact it is drawn from.
                Add(Ball(0.4f, 0.8f, 32), new("fff16a", "ffd91a") { Lit = 0.9f, Bump = 0f }, Vector3.Zero);
                foreach (var (x, y, z) in new[] { (0.75f, 0.35f, -0.8f), (-0.85f, 0.45f, -0.6f), (-0.1f, -0.45f, -1f), (0.95f, -0.5f, -0.1f), (-0.95f, -0.5f, 0f), (0f, 0.9f, -0.35f) })
                    Add(Rock(dice, new Vector3(0.19f, 0.18f, 0.19f), 14, 0.15f), new("454b5c", "2c313d") { Edge = "9aa3bb", Bump = 0.4f }, new Vector3(x, y, z).Normalized() * 0.29f);
                Foot(-0.5f, -1f);
                Foot(0.5f, 1f);
                foreach (float k in new[] { 0f, 180f }) // the cups it sits between
                    Group(new(k, 0, 0), () => Add(Turned((0.2f, -0.5f), (0.2f, -0.43f), (0.27f, -0.37f), (0.27f, -0.345f), (0.25f, -0.33f), (0.2f, -0.33f)), Dark, Vector3.Zero));
                Add(Turned((0.16f, 0.65f), (0.16f, 0.685f), (0.145f, 0.7f), (0f, 0.7f)), new("ece6d8", "cfc7b4") { Edge = "ffffff" }, Vector3.Zero);
                Add(Turned((0.09f, 0.7f), (0.09f, 0.77f), (0.072f, 0.788f), (0f, 0.788f)), Copper, Vector3.Zero);
                for (int k = 0; k < 4; k++)
                    Strap(9.8f + 90f * k, Enumerable.Range(0, 25).Select(i => (i - 12) / 12f * 0.93f).Select(a => (0.575f * MathF.Cos(a) + 0.02f, 0.62f * MathF.Sin(a))).ToArray(), true);
                Add(Turned((0.555f, -0.035f), (0.6f, -0.035f), (0.612f, -0.023f), (0.612f, 0.023f), (0.6f, 0.035f), (0.555f, 0.035f), (0.555f, -0.035f)), Steel, Vector3.Zero);
                for (int k = 0; k < 4; k++) Group(new(0, 9.8f + 90f * k, 0), () => { Add(Block(0.09f, 0.13f, 0.17f, 0.014f), Bright, new(0.615f, 0, 0)); Add(Rod(0.034f, 0.03f, 6), Dark, new(0.665f, 0, 0), new(0, 0, 90)); });
                break;
            case "rimefire":
                // Stilled: one clear stone stood in the same maker's foot, frost where the cold runs down into it, three straps up to a collar that grips it.
                Group(new(0, 15, 0), () =>
                {
                    Add(Crystal(dice, 0.31f, 1.34f, 0.016f, 1.3f), new("4b95ff", "1c55dc") { Edge = "bfe2ff", Lit = 0.35f, Rough = 0.5f, Grain = 1.3f, Bump = 0.04f }, new(0, -0.52f, 0));
                    Add(Rock(dice, new(0.29f, 0.11f, 0.29f), 26, 0.16f), new("e8f6fd", "b4d9ec") { Edge = "ffffff", Bump = 0.5f, Grain = 5f, Lit = 0.1f }, new(0, -0.47f, 0)); // the frost lying in the foot
                });
                Foot(-0.5f, -1f);
                for (int k = 0; k < 4; k++) Strap(9.8f + 90f * k, Enumerable.Range(0, 17).Select(i => i / 16f).Select(t => (0.365f + 0.06f * MathF.Sin(MathF.PI * t), -0.5f + 0.56f * t)).ToArray(), true);
                Add(Turned((0.29f, 0.0f), (0.35f, 0.0f), (0.362f, 0.012f), (0.362f, 0.098f), (0.35f, 0.11f), (0.302f, 0.11f), (0.29f, 0.098f), (0.29f, 0f)), Steel, Vector3.Zero);
                Add(Turned((0.363f, 0.04f), (0.37f, 0.045f), (0.37f, 0.065f), (0.363f, 0.07f)), Copper, Vector3.Zero);
                break;
            default: throw new KeyNotFoundException($"the material '{id}' has no look of its own: draw one in MaterialLooks");
        }
        return root;

        void Pane(Matter m, Matter side)
        {
            // Two thick panes, one leant on the other: their cut sides deep in colour, a corner chipped, the one seen through the other. No light drawn on them.
            void One()
            {
                const float X = 0.43f, Y = 0.5f, T = 0.05f, W = 0.022f;
                Add(Cut(new[] { (Vector3.Right, X - W), (Vector3.Left, X - W), (Vector3.Up, Y - W), (Vector3.Down, Y - W), (Vector3.Forward, T), (Vector3.Back, T) }, 0f, Vector3.One), m, Vector3.Zero);
                foreach (float k in new[] { -1f, 1f })
                {
                    Add(Block(W, 2f * Y, 2f * T + 0.004f, 0.008f), side, new(k * (X - W / 2f), 0, 0));
                    Add(Block(2f * (X - W), W, 2f * T + 0.004f, 0.008f), side, new(0, k * (Y - W / 2f), 0));
                }
            }
            Group(new(4, -20, 0), One, new(0.14f, 0.04f, 0.24f));
            Group(new(-6, -20, 3), One, new(-0.08f, -0.04f, -0.06f));
            foreach (Node pane in root.GetChildren()) foreach (MeshInstance3D part in pane.GetChildren()) part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }

        // What holds a charged thing, one maker's: a turned foot, straps bolted to it by their lugs.
        void Foot(float y, float way)
        {
            Group(new(way < 0f ? 180 : 0, 0, 0), () =>
            {
                Add(Turned((0f, 0f), (0.345f, 0f), (0.36f, 0.015f), (0.36f, 0.075f), (0.345f, 0.09f), (0.27f, 0.09f), (0.255f, 0.105f), (0.255f, 0.135f), (0.24f, 0.15f), (0f, 0.15f)), Steel, Vector3.Zero);
                Add(Turned((0.362f, 0.032f), (0.368f, 0.036f), (0.368f, 0.054f), (0.362f, 0.058f)), Dark, Vector3.Zero);
            }, new(0, y, 0));
        }
        void Strap(float turn, (float R, float Y)[] path, bool top)
        {
            Group(new(0, turn, 0), () =>
            {
                Vector3[] at = path.Select(q => new Vector3(q.R, q.Y, 0)).ToArray();
                Add(Swept(at, 0.045f, 0.13f, 0.01f), Steel, Vector3.Zero);
                Add(Swept(at.Select((q, i) => q + Out(at, i) * 0.034f).ToArray(), 0.03f, 0.05f, 0.008f), Dark, Vector3.Zero); // its spine
                foreach (var (end, on) in new[] { (at[0], true), (at[^1], top) })
                {
                    if (!on) continue;
                    Add(Block(0.11f, 0.14f, 0.17f, 0.014f), Bright, end + new Vector3(0.012f, 0, 0));
                    Add(Rod(0.036f, 0.03f, 6), Dark, end + new Vector3(0.075f, 0, 0), new(0, 0, 90));
                }
            });
        }
    }

    static Matter Metal(string b, string d, string e) => new(b, d) { Edge = e, Grain = 2.6f, Bump = 0.12f, Streak = 0.9f, Metal = 1f, Rough = 0.35f };
    static readonly Matter Steel = Metal("8b939f", "565e6a", "e2e8ef"), Bright = Metal("b9c1cb", "7c8490", "ffffff"), Dark = Metal("4a505b", "2b3038", "9aa2ae"), Copper = Metal("d98a4e", "9c5a2c", "ffd9b5");

    static Vector3 Out(Vector3[] path, int i)
    {
        Vector3 on = (path[Math.Min(i + 1, path.Length - 1)] - path[Math.Max(i - 1, 0)]).Normalized();
        return new Vector3(on.Y, -on.X, 0f); // for a path going up, away from the axis
    }

    static void Face(SurfaceTool tool, Vector3[] p, Vector3[] n, bool worn)
    {
        for (int k = 1; k + 1 < p.Length; k++)
        {
            int[] order = (p[k] - p[0]).Cross(p[k + 1] - p[0]).Dot(n[0] + n[k]) > 0f ? new[] { 0, k + 1, k } : new[] { 0, k, k + 1 };
            foreach (int o in order) { tool.SetNormal(n[o]); tool.SetColor(worn ? Colors.Black : Colors.White); tool.AddVertex(p[o]); }
        }
    }

    /// <summary>A part turned on a lathe: this outline (how far out, how high) taken round the upright axis; its short slanting faces are its worn edges.</summary>
    static ArrayMesh Turned(params (float R, float Y)[] line)
    {
        const int Round = 48;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 At((float R, float Y) q, int i) { float a = MathF.Tau * i / Round; return new(q.R * MathF.Cos(a), q.Y, q.R * MathF.Sin(a)); }
        for (int k = 0; k + 1 < line.Length; k++)
        {
            var (a, b) = (line[k], line[k + 1]);
            var n = new Vector2(b.Y - a.Y, a.R - b.R).Normalized();
            bool worn = MathF.Abs(n.X) is > 0.2f and < 0.98f;
            for (int i = 0; i < Round; i++)
            {
                Vector3 N(int j) { float t = MathF.Tau * j / Round; return new(n.X * MathF.Cos(t), n.Y, n.X * MathF.Sin(t)); }
                Face(tool, new[] { At(a, i), At(a, i + 1), At(b, i + 1), At(b, i) }, new[] { N(i), N(i + 1), N(i + 1), N(i) }, worn);
            }
        }
        return tool.Commit();
    }

    /// <summary>A flat bar bent along a path in the plane z 0: this thick outward, this wide across, its long edges worn.</summary>
    static ArrayMesh Swept(Vector3[] path, float thick, float wide, float edge)
    {
        float t = thick / 2f, w = wide / 2f;
        var round = new[] { new Vector2(t, -w + edge), new Vector2(t, w - edge), new Vector2(t - edge, w), new Vector2(-t + edge, w), new Vector2(-t, w - edge), new Vector2(-t, -w + edge), new Vector2(-t + edge, -w), new Vector2(t - edge, -w) };
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 P(int i, int k) => path[i] + Out(path, i) * round[k % 8].X + Vector3.Back * round[k % 8].Y;
        for (int i = 0; i + 1 < path.Length; i++)
            for (int k = 0; k < 8; k++)
            {
                Vector2 side = round[(k + 1) % 8] - round[k], n = new Vector2(side.Y, -side.X).Normalized();
                Vector3 N(int j) => (Out(path, j) * n.X + Vector3.Back * n.Y).Normalized();
                Face(tool, new[] { P(i, k), P(i, k + 1), P(i + 1, k + 1), P(i + 1, k) }, new[] { N(i), N(i), N(i + 1), N(i + 1) }, k % 2 == 1);
            }
        foreach (var (i, way) in new[] { (0, -1f), (path.Length - 1, 1f) })
        {
            Vector3 o = Out(path, i), n = new Vector3(-o.Y, o.X, 0f) * way;
            Face(tool, Enumerable.Range(0, 8).Select(k => P(i, k)).ToArray(), Enumerable.Repeat(n, 8).ToArray(), false);
        }
        return tool.Commit();
    }

    /// <summary>A plate of this outline (every corner of it seen from its middle), about y 0.</summary>
    static ArrayMesh Flat(Vector3[] round, float thick)
    {
        Vector3 up = Vector3.Up * thick / 2f;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            foreach (Vector3 p in (b - a).Cross(c - a).Dot(n) > 0f ? new[] { a, c, b } : new[] { a, b, c }) { tool.SetNormal(n); tool.SetColor(Colors.White); tool.AddVertex(p); }
        }
        for (int i = 0; i < round.Length; i++)
        {
            Vector3 a = round[i], b = round[(i + 1) % round.Length], n = (b - a).Cross(Vector3.Up).Normalized();
            if (n.Dot(a + b) < 0f) n = -n;
            Tri(up, a + up, b + up, Vector3.Up);
            Tri(a - up, b - up, b + up, n);
            Tri(a - up, b + up, a + up, n);
        }
        return tool.Commit();
    }
}
