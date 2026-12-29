using System;
using System.Collections.Generic;
using System.Linq;
using GalHack.Geometry;
using GalHack.Structures;
using Godot;
using N = System.Numerics;

/// <summary>Draws today's looks and the drafts, in grey, and works out their sweep, their clashes and their corners.</summary>
public partial class Main : Node
{
    const string Out = "F:/Galhack test/ship-guns/mini/out/";
    sealed class Model { public string Name; public BlockType T; public List<Part> Parts; public Aiming? Aim; public bool Turret; public N.Vector3 Size; public N.Vector3 F, U, R; }
    /// <summary>A drawn triangle's part and corners, metres from the box's middle, the gun pointing along +z.</summary>
    readonly record struct Tri(Part Of, N.Vector3 A, N.Vector3 B, N.Vector3 C, N.Vector3 Na, N.Vector3 Nb, N.Vector3 Nc);

    static N.Vector3 World(Model m, N.Vector3 q) => new(N.Vector3.Dot(q, m.R), N.Vector3.Dot(q, m.U), N.Vector3.Dot(q, m.F));

    static Model Make(Catalogue cat, string name)
    {
        bool turret = name.StartsWith("tur");
        BlockType t = cat.Type(turret ? "turret-minigun" : "gun-gatling");
        Dir front = t.Front ?? Dir.NegZ;
        var m = new Model { Name = name, T = t, Turret = turret, Size = new(t.Size.X, t.Size.Y, t.Size.Z), F = front.Normal(), U = N.Vector3.UnitY };
        m.R = N.Vector3.Cross(m.U, m.F);
        if (name.EndsWith("today")) { var (p, d, _, _, _) = Looks.Make(turret ? "turret-minigun" : "gun-gatling", t, front); m.Parts = p.Concat(d).ToList(); }
        else m.Parts = Looks.Draft(name, t, front);
        PartMotion? yaw = null, pitch = null;
        foreach (Part p in m.Parts) if (p.Motion is { Kind: MotionKind.Yaw } y) yaw = y; else if (p.Motion is { Kind: MotionKind.Pitch } q) pitch = q;
        if (yaw is PartMotion a && pitch is PartMotion b) m.Aim = new Aiming(a, b);
        return m;
    }

    /// <summary>As the game's mesher cuts it: what lies on a face is cut out of the face under it.</summary>
    static List<Tri> Drawn(Model m)
    {
        var tris = new List<Tri>();
        foreach (var group in m.Parts.GroupBy(p => p.Motion is PartMotion q && q.Kind != MotionKind.Pulse ? q : (PartMotion?)null))
        {
            var faces = new List<Coplanar.Face>(); var part = new List<int>(); var win = new List<bool>(); var of = new List<Tri>();
            foreach (Part p in group)
                foreach (Polygon q in p.Shown ?? p.Polygons)
                {
                    N.Vector3 At(int i) => World(m, q.Points[i] * m.Size);
                    N.Vector3 Nm(int i) => N.Vector3.Normalize(World(m, (q.Normals == null ? q.Normal : q.Normals[i]) / m.Size));
                    for (int i = 1; i + 1 < q.Points.Length; i++)
                    {
                        faces.Add(new(At(0), At(i), At(i + 1), N.Vector3.Normalize(World(m, q.Normal / m.Size)), p.GetHashCode(), p.GetHashCode()));
                        part.Add(faces.Count - 1); win.Add(p.Window); of.Add(new(p, At(0), At(i), At(i + 1), Nm(0), Nm(i), Nm(i + 1)));
                    }
                }
            var cut = Coplanar.Cut(faces, part, flush: win);
            for (int f = 0; f < of.Count; f++)
            {
                if (win[f]) continue;
                if (!cut.TryGetValue(f, out var pieces)) { tris.Add(of[f]); continue; }
                Tri t = of[f];
                N.Vector3 B(N.Vector3 w, N.Vector3 a, N.Vector3 b, N.Vector3 c) => a * w.X + b * w.Y + c * w.Z;
                foreach (var pc in pieces) tris.Add(new(t.Of, B(pc.A, t.A, t.B, t.C), B(pc.B, t.A, t.B, t.C), B(pc.C, t.A, t.B, t.C), N.Vector3.Normalize(B(pc.A, t.Na, t.Nb, t.Nc)), N.Vector3.Normalize(B(pc.B, t.Na, t.Nb, t.Nc)), N.Vector3.Normalize(B(pc.C, t.Na, t.Nb, t.Nc))));
            }
        }
        return tris;
    }

    const float Pv = 1.05f - 1.5f; // the pivot from the box's middle
    static N.Vector3 Aimed(Part p, N.Vector3 v, float pitch, float yaw)
    {
        int by = p.Motion?.AimedBy ?? 0;
        if (by == 2) { float c = MathF.Cos(pitch), s = MathF.Sin(pitch), y = v.Y - Pv, z = v.Z; v = new(v.X, Pv + y * c + z * s, z * c - y * s); }
        if (by > 0) { float c = MathF.Cos(yaw), s = MathF.Sin(yaw); v = new(v.X * c + v.Z * s, v.Y, v.Z * c - v.X * s); }
        return v;
    }

    static float Grey(uint c) { float r = (c >> 16 & 255) / 255f, g = (c >> 8 & 255) / 255f, b = (c & 255) / 255f; return 0.3f * r + 0.59f * g + 0.11f * b; }

    static ArrayMesh Mesh(Model m, List<Tri> tris, float pitch, float yaw, int black)
    {
        var st = new SurfaceTool[] { new(), new() };
        bool[] any = new bool[2];
        foreach (var s in st) s.Begin(Godot.Mesh.PrimitiveType.Triangles);
        foreach (Tri t in tris)
        {
            uint col = t.Of.Finish?.Color ?? 0x9aa3b1;
            bool lit = t.Of.Style == PartStyle.Glow, still = (t.Of.Motion?.AimedBy ?? 0) == 0 && m.Turret;
            float g = Grey(col);
            Color c = black > 0 ? (still ? new Color(0.62f, 0.62f, 0.62f) : new Color(0.05f, 0.05f, 0.05f)) : lit || col == 0x33d0e0 ? new Color(0.16f, 0.78f, 0.86f) : new Color(g, g, g);
            int k = lit || black > 0 ? 1 : 0; any[k] = true;
            void V(N.Vector3 v, N.Vector3 n) { v = Aimed(t.Of, v, pitch, yaw); n = Aimed(t.Of, n + new N.Vector3(0, (t.Of.Motion?.AimedBy ?? 0) == 2 ? Pv : 0, 0), pitch, yaw) - new N.Vector3(0, (t.Of.Motion?.AimedBy ?? 0) == 2 ? Pv : 0, 0); st[k].SetColor(c); st[k].SetNormal(new Vector3(n.X, n.Y, n.Z)); st[k].AddVertex(new Vector3(v.X, v.Y, v.Z)); }
            N.Vector3 w = N.Vector3.Cross(t.B - t.A, t.C - t.A);
            bool turn = N.Vector3.Dot(w, t.Na + t.Nb + t.Nc) > 0; // (the engine's front faces wind clockwise)
            V(t.A, t.Na); if (turn) { V(t.C, t.Nc); V(t.B, t.Nb); } else { V(t.B, t.Nb); V(t.C, t.Nc); }
        }
        var mesh = new ArrayMesh();
        for (int k = 0; k < 2; k++) if (any[k])
        {
            st[k].Commit(mesh);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.75f, Metallic = 0.0f, MetallicSpecular = 0.35f, ShadingMode = k == 1 ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel, CullMode = black > 0 ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back });
        }
        return mesh;
    }

    async System.Threading.Tasks.Task Shot(string file, ArrayMesh mesh, int w, int h, Vector3 from, Vector3 at, float fov, float ortho, bool flat, int ss = 3)
    {
        var view = new SubViewport { Size = new Vector2I(w, h) * ss, TransparentBg = true, OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once, Msaa3D = Viewport.Msaa.Msaa4X, PositionalShadowAtlasSize = 4096 };
        view.AddChild(new MeshInstance3D { Mesh = mesh });
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.86f, 0.88f, 0.92f), AmbientLightEnergy = 0.55f, SsaoEnabled = !flat, SsaoRadius = 0.35f, SsaoIntensity = 2.2f };
        view.AddChild(new WorldEnvironment { Environment = env });
        AddChild(view);
        if (!flat)
        {
            var sun = new DirectionalLight3D { LightEnergy = 1.25f, ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 40f, ShadowBias = 0.02f, ShadowNormalBias = 0.8f, ShadowOpacity = 0.8f };
            view.AddChild(sun); sun.LookAtFromPosition(new Vector3(2.4f, 3.6f, 1.4f), Vector3.Zero);
        }
        var cam = new Camera3D { Current = true, Near = 0.1f, Far = 60 };
        if (ortho > 0) { cam.Projection = Camera3D.ProjectionType.Orthogonal; cam.Size = ortho; } else cam.Fov = fov;
        view.AddChild(cam); cam.LookAtFromPosition(from, at, MathF.Abs((from - at).Normalized().Y) > 0.99f ? new Vector3(0, 0, -1) : Vector3.Up);
        for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image img = view.GetTexture().GetImage(); img.Resize(w, h, Image.Interpolation.Lanczos);
        img.SavePng(Out + file + ".png");
        view.QueueFree();
    }

    // ---- the figures

    static void Sweep(Model m, List<Tri> tris)
    {
        if (!m.Turret)
        {
            var all = tris.SelectMany(t => new[] { t.A, t.B, t.C }).ToList(); N.Vector3 h = m.Size / 2; h = new(MathF.Abs(World(m, h).X), h.Y, MathF.Abs(World(m, h).Z));
            float spinOut = 0; // the rotary, all round its line
            var rot = tris.Where(t => t.Of.Motion is { Kind: MotionKind.Spin }).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
            float by = rot.Count > 0 ? (rot.Min(v => v.Y) + rot.Max(v => v.Y)) / 2 : 0; foreach (var v in rot) spinOut = MathF.Max(spinOut, MathF.Sqrt(v.X * v.X + (v.Y - by) * (v.Y - by)));
            var up = all.Where(v => v.Y > -0.5f + 0.101f).ToList();
            GD.Print($"SWEEP {m.Name}: past the box by {MathF.Max(0, all.Max(v => MathF.Max(MathF.Abs(v.X) - h.X, MathF.Max(MathF.Abs(v.Y) - h.Y, MathF.Abs(v.Z) - h.Z)))) * 1000:F1} mm; above its mount, to the sides {(h.X - up.Max(v => MathF.Abs(v.X))) * 1000:F0} mm, to the top {(h.Y - all.Max(v => v.Y)) * 1000:F0} mm; the spinning part {(0.5f - MathF.Abs(by) - spinOut) * 1000:F0} mm");
            return;
        }
        // Every bearing: a point at (x, z) sweeps a circle, so its worst reach across is hypot(x, z). Every elevation: exact, at the ends of the arc and wherever it passes level or upright.
        const float lo = -10 * MathF.PI / 180, hi = 80 * MathF.PI / 180;
        float side = 9, top = 9; string whoS = "", whoT = ""; float low = 9;
        void Try(Part p, float x, float y, float z)
        {
            float r = MathF.Sqrt(x * x + z * z);
            if (1.5f - r < side) { side = 1.5f - r; whoS = $"{p.Motion?.Kind} ({x:F2}, {y + 1.5f:F2}, {z:F2})"; }
            if (1.5f - y < top) { top = 1.5f - y; whoT = $"{p.Motion?.Kind} at {y + 1.5f:F2}"; }
            low = MathF.Min(low, y + 1.5f);
        }
        foreach (Tri t in tris) foreach (var v in new[] { t.A, t.B, t.C })
        {
            int by = t.Of.Motion?.AimedBy ?? 0;
            if (by == 0) continue;
            if (by == 1) { Try(t.Of, v.X, v.Y, v.Z); continue; }
            bool spin = t.Of.Motion is { Kind: MotionKind.Spin }; float rr = MathF.Sqrt(v.X * v.X + (v.Y - Pv) * (v.Y - Pv));
            for (int s = 0; s < (spin ? 72 : 1); s++)
            {
                float x = spin ? rr * MathF.Cos(s * MathF.Tau / 72) : v.X, y = spin ? rr * MathF.Sin(s * MathF.Tau / 72) : v.Y - Pv;
                float q = MathF.Sqrt(y * y + v.Z * v.Z), a = MathF.Atan2(y, v.Z);
                var at = new List<float> { a + lo, a + hi };
                for (int k = -4; k <= 4; k++) if (k * MathF.PI / 2 > a + lo && k * MathF.PI / 2 < a + hi) at.Add(k * MathF.PI / 2);
                foreach (float e in at) Try(t.Of, x, Pv + q * MathF.Sin(e), q * MathF.Cos(e));
            }
        }
        GD.Print($"SWEEP {m.Name}: every bearing, -10 to 80 degrees: sides {side * 1000:F0} mm to spare [{whoS}], top {top * 1000:F0} mm [{whoT}], lowest moving point {low:F3} (the plate's top 0.200)");
    }

    static bool Cross(in Tri p, in Tri q)
    {
        static bool Seg(N.Vector3 a, N.Vector3 b, N.Vector3 t0, N.Vector3 t1, N.Vector3 t2)
        {
            N.Vector3 n = N.Vector3.Cross(t1 - t0, t2 - t0); float da = N.Vector3.Dot(n, a - t0), db = N.Vector3.Dot(n, b - t0), l = n.Length(); if (l < 1e-9f) return false;
            if (da * db >= 0 || MathF.Min(MathF.Abs(da), MathF.Abs(db)) / l < 1e-3f) return false;
            N.Vector3 x = a + (b - a) * (da / (da - db));
            return N.Vector3.Dot(n, N.Vector3.Cross(t1 - t0, x - t0)) > 0 && N.Vector3.Dot(n, N.Vector3.Cross(t2 - t1, x - t1)) > 0 && N.Vector3.Dot(n, N.Vector3.Cross(t0 - t2, x - t2)) > 0;
        }
        return Seg(p.A, p.B, q.A, q.B, q.C) || Seg(p.B, p.C, q.A, q.B, q.C) || Seg(p.C, p.A, q.A, q.B, q.C) || Seg(q.A, q.B, p.A, p.B, p.C) || Seg(q.B, q.C, p.A, p.B, p.C) || Seg(q.C, q.A, p.A, p.B, p.C);
    }

    /// <summary>What the barrels' group runs through in the head as it tilts, and the parts' numbers, to tell a shaft in its bearing from a clash.</summary>
    static void Clash(Model m, List<Tri> tris)
    {
        if (!m.Turret) return;
        var still = tris.Where(t => (t.Of.Motion?.AimedBy ?? 0) < 2).ToArray(); var moving = tris.Where(t => (t.Of.Motion?.AimedBy ?? 0) == 2).ToArray();
        var hits = new Dictionary<(int, int), (int Deg, N.Vector3 At, int N)>();
        for (int d = -10; d <= 80; d += 5)
        {
            var mv = moving.Select(t => t with { A = Aimed(t.Of, t.A, d * MathF.PI / 180, 0), B = Aimed(t.Of, t.B, d * MathF.PI / 180, 0), C = Aimed(t.Of, t.C, d * MathF.PI / 180, 0) }).ToArray();
            foreach (var a in mv)
            {
                var lo = N.Vector3.Min(a.A, N.Vector3.Min(a.B, a.C)); var hi = N.Vector3.Max(a.A, N.Vector3.Max(a.B, a.C));
                foreach (var b in still)
                {
                    if (MathF.Max(b.A.X, MathF.Max(b.B.X, b.C.X)) < lo.X || MathF.Min(b.A.X, MathF.Min(b.B.X, b.C.X)) > hi.X || MathF.Max(b.A.Y, MathF.Max(b.B.Y, b.C.Y)) < lo.Y || MathF.Min(b.A.Y, MathF.Min(b.B.Y, b.C.Y)) > hi.Y || MathF.Max(b.A.Z, MathF.Max(b.B.Z, b.C.Z)) < lo.Z || MathF.Min(b.A.Z, MathF.Min(b.B.Z, b.C.Z)) > hi.Z) continue;
                    if (!Cross(a, b)) continue;
                    var key = (m.Parts.IndexOf(a.Of), m.Parts.IndexOf(b.Of)); var c = (a.A + a.B + a.C) / 3 + new N.Vector3(0, 1.5f, 0);
                    hits[key] = hits.TryGetValue(key, out var h) ? (h.Deg, h.At, h.N + 1) : (d, c, 1);
                }
            }
        }
        GD.Print($"CLASH {m.Name}: {hits.Count} pairs {string.Join("; ", hits.OrderByDescending(h => h.Value.N).Take(8).Select(h => $"{h.Key.Item1}x{h.Key.Item2} from {h.Value.Deg} deg at ({h.Value.At.X:F2}, {h.Value.At.Y:F2}, {h.Value.At.Z:F2}) n{h.Value.N}"))}");
    }

    static void Fights(Model m, List<Tri> tris)
    {
        var faces = tris.Select(t => new Coplanar.Face(t.A, t.B, t.C, t.Na + t.Nb + t.Nc, m.Parts.IndexOf(t.Of), m.Parts.IndexOf(t.Of))).ToList();
        var bad = Coplanar.Find(faces);
        GD.Print($"PLANES {m.Name}: {bad.Count} pairs in one plane {string.Join("; ", bad.Select(b => (faces[b.P].Source, faces[b.Q].Source)).Distinct().Take(8))}");
    }

    public override async void _Ready()
    {
        try
        {
            string[] names = { "tur-today", "tur-a", "tur-b", "tur-c", "gun-today", "gun-a", "gun-b", "gun-c" };
            var args = OS.GetCmdlineUserArgs().Where(a => !a.StartsWith("--")).ToArray();
            bool outline = args.Contains("outline"), nopics = args.Contains("nopics");
            var only = args.Where(a => a != "outline" && a != "nopics").ToArray();
            var cat = Catalogue.LoadGameFrom("G:/GalHack-wt/coldstore");
            foreach (string name in names.Where(n => only.Length == 0 || only.Contains(n)))
            {
                Model m = Make(cat, name);
                var tris = Drawn(m);
                GD.Print($"COUNT {name}: {m.Parts.Sum(p => (p.Shown ?? p.Polygons).Sum(q => q.Points.Length))} corners, {m.Parts.Count} pieces");
                Sweep(m, tris); Clash(m, tris); Fights(m, tris);
                if (nopics) continue;
                float mid = m.Turret ? -0.5f : 0f, d2r = MathF.PI / 180;
                ArrayMesh lit = Mesh(m, tris, 0, 0, 0), black = Mesh(m, tris, 0, 0, 1);
                float o = m.Turret ? 3.2f : 4.2f; // metres across every flat view
                foreach (var (v, dir) in new[] { ("front", new Vector3(0, 0, 1)), ("side", new Vector3(1, 0, 0)), ("top", new Vector3(0, 1, 0)) })
                {
                    int w = !m.Turret && v == "front" ? 340 : 680, h = m.Turret ? (v == "top" ? 680 : 480) : v == "front" ? 340 : 200;
                    float size = m.Turret ? o * h / w : v == "front" ? 1.25f : o * h / w;
                    Vector3 at = v == "top" ? Vector3.Zero : new Vector3(0, m.Turret ? -1.5f + size / 2 - 0.08f : 0, 0);
                    await Shot($"{name}-{v}-black", black, w, h, at + dir * 8, at, 0, size, true);
                    if (!outline) await Shot($"{name}-{v}", lit, w, h, at + dir * 8, at, 0, size, false);
                }
                Vector3 look = m.Turret ? new Vector3(0.95f, 0.55f, 1.2f) : new Vector3(1.25f, 0.62f, 1.0f);
                Vector3 c = new(0, m.Turret ? -0.62f : 0f, m.Turret ? 0.12f : 0.15f);
                await Shot($"{name}-34", lit, 690, 500, c + look.Normalized() * (m.Turret ? 7.4f : 7.6f), c, 27, 0, false);
                Vector3 behind = m.Turret ? new Vector3(-0.95f, 0.6f, -1.2f) : new Vector3(-1.25f, 0.62f, -1.0f);
                await Shot($"{name}-back", lit, 690, 500, c + behind.Normalized() * (m.Turret ? 7.4f : 7.6f), c, 27, 0, false);
                if (outline) continue;
                if (m.Turret) await Shot($"{name}-up", Mesh(m, tris, 65 * d2r, 0, 0), 345, 380, new Vector3(0, -0.1f, 0) + look.Normalized() * 8.6f, new Vector3(0, -0.1f, 0), 25, 0, false);
                // As the owner sees it 15 m off: a 1440p screen, the game's 75 degree view, cut out pixel for pixel.
                float h15 = 2 * 15 * MathF.Tan(37.5f * d2r); int px = 300;
                await Shot($"{name}-15m", lit, 345, px, c + look.Normalized() * 15, c, 2 * MathF.Atan(MathF.Tan(37.5f * d2r) * px / 1440f) / d2r, 0, false);
            }
            GD.Print("MINI DONE");
        }
        catch (Exception e) { GD.PrintErr("MINI THREW " + e); }
        GetTree().Quit();
    }
}
