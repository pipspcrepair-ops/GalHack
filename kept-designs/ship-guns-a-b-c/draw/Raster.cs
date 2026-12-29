using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using GalHack.Structures;
using N = System.Numerics;

/// <summary>A plain picture-maker: one light with a soft shadow, a soft darkening in the corners, greys. No engine, so no queue.</summary>
public static partial class Prog
{
    sealed class Scene { public N.Vector3[] V, Nm; public float[] G; public byte[] Kind; public bool[] Mount; } // three corners a triangle; a grey a triangle; 0 lit, 1 light band, 2 the plate in an outline

    static Scene Pose(Model m, List<Tri> tris, float pitch, float yaw)
    {
        var s = new Scene { V = new N.Vector3[tris.Count * 3], Nm = new N.Vector3[tris.Count * 3], G = new float[tris.Count], Kind = new byte[tris.Count], Mount = new bool[tris.Count] };
        for (int i = 0; i < tris.Count; i++)
        {
            Tri t = tris[i]; uint col = t.Of.Finish?.Color ?? 0x9aa3b1; int by = t.Of.Motion?.AimedBy ?? 0;
            s.G[i] = Grey(col); float low = MathF.Max(t.A.Y, MathF.Max(t.B.Y, t.C.Y)) + m.Size.Y / 2; s.Kind[i] = (byte)(t.Of.Style == PartStyle.Glow || col == 0x33d0e0 ? 1 : 0); s.Mount[i] = low < (m.Turret ? 0.505f : 0.101f);
            N.Vector3 o = new(0, by == 2 ? Pv : 0, 0);
            var v = new[] { t.A, t.B, t.C }; var n = new[] { t.Na, t.Nb, t.Nc };
            for (int k = 0; k < 3; k++) { s.V[i * 3 + k] = Aimed(t.Of, v[k], pitch, yaw); s.Nm[i * 3 + k] = Aimed(t.Of, n[k] + o, pitch, yaw) - o; }
        }
        return s;
    }

    readonly record struct Eye(N.Vector3 From, N.Vector3 R, N.Vector3 U, N.Vector3 F, float Tan, float Ortho)
    {
        public static Eye Look(N.Vector3 from, N.Vector3 at, float fov, float ortho)
        {
            N.Vector3 f = N.Vector3.Normalize(at - from), up = MathF.Abs(f.Y) > 0.99f ? new(ortho > 0 && fov < 0 ? -1 : 0, 0, fov < 0 ? 0 : 1) : N.Vector3.UnitY, r = N.Vector3.Normalize(N.Vector3.Cross(f, up));
            return new(from, r, N.Vector3.Cross(r, f), f, MathF.Tan(fov * MathF.PI / 360), ortho);
        }
        /// <summary>Across and up in half heights, and the depth.</summary>
        public N.Vector3 To(N.Vector3 p) { p -= From; float z = N.Vector3.Dot(p, F), k = Ortho > 0 ? 2 / Ortho : 1 / (z * Tan); return new(N.Vector3.Dot(p, R) * k, N.Vector3.Dot(p, U) * k, z); }
    }

    static void Raster(Scene s, Eye e, int w, int h, float[] depth, int[] who, N.Vector2[] bary, bool cull)
    {
        Array.Fill(depth, float.MaxValue); if (who != null) Array.Fill(who, -1);
        int n = s.G.Length; var p = new N.Vector3[n * 3];
        Parallel.For(0, n * 3, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { var q = e.To(s.V[i]); p[i] = new(w / 2f + q.X * h / 2f, h / 2f - q.Y * h / 2f, q.Z); });
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 4 }, band =>
        {
            int y0b = h * band / 16, y1b = h * (band + 1) / 16;
            for (int t = 0; t < n; t++)
            {
                N.Vector3 a = p[t * 3], b = p[t * 3 + 1], c = p[t * 3 + 2];
                if (cull) { var fn = N.Vector3.Cross(s.V[t * 3 + 1] - s.V[t * 3], s.V[t * 3 + 2] - s.V[t * 3]); var sn = s.Nm[t * 3] + s.Nm[t * 3 + 1] + s.Nm[t * 3 + 2]; if (N.Vector3.Dot(fn, sn) < 0) fn = -fn; if (N.Vector3.Dot(fn, e.Ortho > 0 ? e.F : s.V[t * 3] - e.From) >= 0) continue; }
                float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X); if (MathF.Abs(area) < 1e-9f) continue;
                int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)))), x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X)))), y0 = Math.Max(y0b, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), y1 = Math.Min(y1b - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f, wb = ((px - a.X) * (c.Y - a.Y) - (py - a.Y) * (c.X - a.X)) / area, wc = ((b.X - a.X) * (py - a.Y) - (b.Y - a.Y) * (px - a.X)) / area, wa = 1 - wb - wc;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    if (e.Ortho <= 0) { float ia = wa / a.Z, ib = wb / b.Z, ic = wc / c.Z, q = ia + ib + ic; wb = ib / q; wc = ic / q; wa = 1 - wb - wc; }
                    float z = wa * a.Z + wb * b.Z + wc * c.Z; int at = y * w + x;
                    if (z >= depth[at]) continue;
                    depth[at] = z; if (who != null) { who[at] = t; bary[at] = new(wb, wc); }
                }
            }
        });
    }

    /// <summary>One picture, transparent where nothing is; flat: the outline in black, the plate pale.</summary>
    static void Shot(string file, Scene s, int w, int h, N.Vector3 from, N.Vector3 at, float fov, float ortho, bool flat, int ss = 3)
    {
        int W = w * ss, H = h * ss; var depth = new float[W * H]; var who = new int[W * H]; var bary = new N.Vector2[W * H];
        Eye e = Eye.Look(from, at, fov, ortho);
        Raster(s, e, W, H, depth, who, bary, !flat);
        N.Vector3 sun = N.Vector3.Normalize(new N.Vector3(2.4f, 3.8f, 1.5f));
        const int S = 2200; const float Across = 7.6f; float[] shade = null; Eye se = default;
        if (!flat) { shade = new float[S * S]; se = Eye.Look(sun * 10, N.Vector3.Zero, 0, Across); Raster(s, se, S, S, shade, null, null, false); }
        var px = new N.Vector4[W * H];
        N.Vector3 Pos(int i) { int t = who[i] * 3; var b = bary[i]; return s.V[t] * (1 - b.X - b.Y) + s.V[t + 1] * b.X + s.V[t + 2] * b.Y; }
        N.Vector3 Nor(int i) { int t = who[i] * 3; var b = bary[i]; return N.Vector3.Normalize(s.Nm[t] * (1 - b.X - b.Y) + s.Nm[t + 1] * b.X + s.Nm[t + 2] * b.Y); }
        var ring = Enumerable.Range(0, 24).Select(k => { float a = k * 2.39996f, r = MathF.Sqrt((k + 0.5f) / 24); return new N.Vector2(r * MathF.Cos(a), r * MathF.Sin(a)); }).ToArray();
        Parallel.For(0, H, new ParallelOptions { MaxDegreeOfParallelism = 4 }, y =>
        {
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x; if (who[i] < 0) continue;
                byte kind = s.Kind[who[i]];
                if (flat) { float c = s.Mount[who[i]] ? 0.62f : 0.06f; px[i] = new(c, c, c, 1); continue; }
                N.Vector3 p = Pos(i), n = Nor(i);
                float lit = 0, ndl = N.Vector3.Dot(n, sun);
                if (ndl > 0)
                {
                    var q = se.To(p + n * 0.012f); float sx = S / 2f + q.X * S / 2f, sy = S / 2f - q.Y * S / 2f;
                    for (int k = 0; k < 12; k++) { int u = (int)(sx + ring[k * 2].X * 2.6f), v = (int)(sy + ring[k * 2].Y * 2.6f); lit += u < 0 || v < 0 || u >= S || v >= S || shade[v * S + u] > q.Z - 0.008f ? 1 : 0; }
                    lit /= 12;
                }
                // corners: how much of what lies round it in the picture stands in front of its own plane
                float scale = ortho > 0 ? H / ortho : H / 2f / (depth[i] * e.Tan), rad = 0.17f * scale, shut = 0; float turn = ((x * 73 ^ y * 151) & 15) * 0.39f, ct = MathF.Cos(turn), st = MathF.Sin(turn);
                for (int k = 0; k < 24; k++)
                {
                    int u = (int)(x + (ring[k].X * ct - ring[k].Y * st) * rad), v = (int)(y + (ring[k].X * st + ring[k].Y * ct) * rad); if (u < 0 || v < 0 || u >= W || v >= H) continue;
                    int j = v * W + u; if (who[j] < 0) continue;
                    N.Vector3 d = Pos(j) - p; float l = d.Length(); if (l < 1e-3f) continue;
                    shut += MathF.Max(0, N.Vector3.Dot(d / l, n) - 0.08f) * MathF.Max(0, 1 - l / 0.4f);
                }
                float ao = MathF.Max(0.25f, 1 - 2.1f * shut / 24 * 1.7f), g = MathF.Pow(s.G[who[i]], 2.2f);
                float sky = 0.5f + 0.5f * n.Y, light = 1.55f * MathF.Max(0, ndl) * lit + (0.38f + 0.30f * sky) * ao;
                N.Vector3 view = N.Vector3.Normalize(e.Ortho > 0 ? -e.F : e.From - p), half = N.Vector3.Normalize(view + sun);
                float shine = 0.12f * lit * MathF.Pow(MathF.Max(0, N.Vector3.Dot(n, half)), 26);
                N.Vector3 c3 = kind == 1 ? new N.Vector3(0.03f, 0.62f, 0.78f) * (0.75f + 0.25f * ao) : new N.Vector3(g * light + shine);
                px[i] = new(Out1(c3.X), Out1(c3.Y), Out1(c3.Z), 1);
            }
        });
        var img = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            N.Vector4 sum = default; for (int a = 0; a < ss; a++) for (int b = 0; b < ss; b++) sum += px[(y * ss + a) * W + x * ss + b];
            float al = sum.W / (ss * ss); if (al <= 0) continue; int o = (y * w + x) * 4;
            img[o] = (byte)(255 * MathF.Min(1, sum.X / sum.W)); img[o + 1] = (byte)(255 * MathF.Min(1, sum.Y / sum.W)); img[o + 2] = (byte)(255 * MathF.Min(1, sum.Z / sum.W)); img[o + 3] = (byte)(255 * al);
        }
        Png("F:/Galhack test/ship-guns/mini/out/" + file + ".png", w, h, img);
    }
    static float Out1(float v) => MathF.Pow(MathF.Max(0, v / (1 + 0.12f * v)), 1 / 2.2f);

    static void Png(string path, int w, int h, byte[] rgba)
    {
        using var f = File.Create(path); f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var table = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1; return c; }).ToArray();
        void Chunk(string t, byte[] d)
        {
            byte[] all = System.Text.Encoding.ASCII.GetBytes(t).Concat(d).ToArray(); uint c = 0xffffffff; foreach (byte b in all) c = table[(c ^ b) & 255] ^ (c >> 8); c ^= 0xffffffff;
            f.Write(Be(d.Length)); f.Write(all); f.Write(Be((int)c));
        }
        static byte[] Be(int v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
        Chunk("IHDR", Be(w).Concat(Be(h)).Concat(new byte[] { 8, 6, 0, 0, 0 }).ToArray());
        using var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Fastest, true)) for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgba, y * w * 4, w * 4); }
        Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }

    static void Pictures(Model m, List<Tri> tris, bool outline)
    {
        string name = m.Name; const float d2r = MathF.PI / 180; Scene rest = Pose(m, tris, 0, 0);
        float o = m.Turret ? 3.2f : 4.2f;
        foreach (var (v, dir) in new[] { ("front", new N.Vector3(0, 0, 1)), ("side", new N.Vector3(1, 0, 0)), ("top", new N.Vector3(0, 1, 0)) })
        {
            int w = !m.Turret && v == "front" ? 340 : 680, h = m.Turret ? (v == "top" ? 680 : 480) : v == "front" ? 340 : 200;
            float size = m.Turret ? o * h / w : v == "front" ? 1.25f : o * h / w;
            N.Vector3 at = v == "top" ? N.Vector3.Zero : new(0, m.Turret ? -1.5f + size / 2 - 0.08f : 0, 0);
            Shot($"{name}-{v}-black", rest, w, h, at + dir * 8, at, !m.Turret && v == "top" ? -1 : 0, size, true, 2);
            if (!outline) Shot($"{name}-{v}", rest, w, h, at + dir * 8, at, !m.Turret && v == "top" ? -1 : 0, size, false);
        }
        N.Vector3 look = N.Vector3.Normalize(m.Turret ? new(0.95f, 0.6f, 1.2f) : new(1.25f, 0.62f, 1.0f)), behind = N.Vector3.Normalize(m.Turret ? new(-0.95f, 0.65f, -1.2f) : new(-1.25f, 0.62f, -1.0f));
        N.Vector3 c = m.Turret ? new(0.05f, -0.8f, 0.1f) : new(0, -0.12f, 0.1f);
        Shot($"{name}-34", rest, 690, 500, c + look * 7.5f, c, m.Turret ? 27 : 24, 0, false);
        Shot($"{name}-back", rest, 690, 500, c + behind * 7.5f, c, m.Turret ? 27 : 24, 0, false);
        if (outline) return;
        if (m.Turret) Shot($"{name}-up", Pose(m, tris, 65 * d2r, 0), 345, 380, new N.Vector3(0, -0.1f, 0) + look * 8.6f, new(0, -0.1f, 0), 25, 0, false);
        const int px = 300; // as the owner sees it 15 m off: a 1440p screen, the game's 75 degree view, cut out pixel for pixel
        Shot($"{name}-15m", rest, 345, px, c + look * 15, c, 2 * MathF.Atan(MathF.Tan(37.5f * d2r) * px / 1440f) / d2r, 0, false);
    }
}
