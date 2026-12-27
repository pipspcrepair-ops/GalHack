using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The doors' leaves (owner, 24 Dec: "Yes, redo all the doors together"): four styles, each two halves that part along the seam they show,
/// both faces with real depth. Everything here is laid out in true metres on the door's true size, so a bigger door gets more panels and
/// heavier pieces and never a small one stretched. Nothing on a leaf stands past its own faces: what looks raised is left standing where
/// the leaf round it is sunk, so a half slides into its slot with all it carries.
/// </summary>
public static partial class Looks
{
    /// <summary>What is worked into a door's leaf, true metres, seen from either side: u from the left, v from the sill.</summary>
    internal sealed class LeafWork
    {
        /// <summary>A rectangle set <see cref="In"/> below the leaf's face, its edge sloping over <see cref="Slope"/> inside it from what it is cut in; the later over the earlier. No colour: what lies under it.</summary>
        public readonly record struct Mark(float U0, float V0, float U1, float V1, float In, uint? Col, float Slope);
        /// <summary>A round bolt head standing <see cref="High"/> on what it is fixed to.</summary>
        public readonly record struct Bolt(float U, float V, float R, float High);

        public readonly List<Mark> Marks = new();
        public readonly List<Bolt> Bolts = new();
        /// <summary>Openings right through, each with one clear sheet at its middle.</summary>
        public readonly List<(float U0, float V0, float U1, float V1)> Panes = new();

        /// <summary>What is worked into the edges the halves meet at: the first half's (left, or low) and the second's. There u runs along the edge and v across it, from its middle.</summary>
        public LeafWork First, Second;

        /// <summary>
        /// The edges where the halves meet (owner, 24 Dec: "proper seals where the halves meet"): a rubber seal in a channel along each side of the
        /// edge, and between them the locks: a steel catch set into the first half and the dark well it lines up with in the second (nothing crosses the seam). Everything stops at the
        /// edge, so shut the seals press on each other and open nothing shows past the frame.
        /// </summary>
        public void Meets(float from, float to, float half, IEnumerable<float> locks, float size, uint well = DP)
        {
            LeafWork Side(bool bolts)
            {
                var e = new LeafWork();
                foreach (float at in new[] { -0.8f * half, 0.8f * half })
                {
                    // Broad flanks, so that the strip reads as standing in its groove; the groove's own sides stay steep. On a broad edge the strip stays a strip.
                    float w = 0.26f * MathF.Min(half, 0.15f);
                    e.Cut(from, at - w, to, at + w, 0.024f, DP, 0.003f).Cut(from + 0.012f, at - 0.76f * w, to - 0.012f, at + 0.76f * w, 0f, Rubber, 0.45f * w);
                }
                foreach (float l in locks)
                {
                    e.Cut(l - size, -0.46f * half, l + size, 0.46f * half, 0.045f, well, 0.012f);
                    if (bolts) e.Cut(l - 0.72f * size, -0.3f * half, l + 0.72f * size, 0.3f * half, 0f, LT, 0.012f);
                    else e.Cut(l - 0.78f * size, -0.34f * half, l + 0.78f * size, 0.34f * half, 0.085f, DP, 0.006f);
                }
                return e;
            }
            (First, Second) = (Side(true), Side(false));
        }

        const uint Rubber = 0x9da4ab;

        public LeafWork Cut(float u0, float v0, float u1, float v1, float deep, uint? col = null, float slope = 0.012f)
        {
            if (u1 - u0 > 0.004f && v1 - v0 > 0.004f) Marks.Add(new Mark(u0, v0, u1, v1, deep, col, MathF.Min(slope, MathF.Min(u1 - u0, v1 - v0) / 2.5f)));
            return this;
        }

        /// <summary>A bolt in a dimple of its own, its head just under the face it is in.</summary>
        public LeafWork Screw(float u, float v, float r, float face = 0f)
        {
            Cut(u - 1.5f * r, v - 1.5f * r, u + 1.5f * r, v + 1.5f * r, face + 0.014f, null, 0.006f);
            Bolts.Add(new Bolt(u, v, r, 0.011f));
            return this;
        }

        /// <summary>A pane in a splayed, dark reveal with a seal round its glass.</summary>
        public LeafWork Window(float u0, float v0, float u1, float v1, float splay, float deep)
        {
            Cut(u0 - splay - 0.03f, v0 - splay - 0.03f, u1 + splay + 0.03f, v1 + splay + 0.03f, 0.018f, DP, 0.008f);
            Cut(u0 - splay, v0 - splay, u1 + splay, v1 + splay, deep, HW, splay * 0.98f);
            Panes.Add((u0, v0, u1, v1));
            return this;
        }

        /// <summary>How far under the leaf's face a point lies.</summary>
        public float Deep(float u, float v)
        {
            float h = 0;
            foreach (Mark m in Marks)
            {
                float edge = MathF.Min(MathF.Min(u - m.U0, m.U1 - u), MathF.Min(v - m.V0, m.V1 - v));
                if (edge > 0) h += (m.In - h) * MathF.Min(1, edge / m.Slope);
            }
            return h;
        }

        /// <summary>
        /// A rectangle of the laid grid, split along the corners it crosses: where two of a cut's slopes meet they bend along a line at 45°, which
        /// no line of the grid follows, so a piece laid across it would stand proud on one side as a tooth. Each piece bends nowhere.
        /// </summary>
        public List<List<Vector2>> Pieces(float u0, float v0, float u1, float v1)
        {
            var pieces = new List<List<Vector2>> { new() { new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1) } };
            float u = (u0 + u1) / 2, v = (v0 + v1) / 2;
            foreach (Mark m in Marks)
            {
                (float cu, float su) = u - m.U0 < m.U1 - u ? (m.U0, 1f) : (m.U1, -1f);
                (float cv, float sv) = v - m.V0 < m.V1 - v ? (m.V0, 1f) : (m.V1, -1f);
                float inU = su * (u - cu), inV = sv * (v - cv);
                if (inU <= 0 || inV <= 0 || inU >= m.Slope || inV >= m.Slope) continue;
                float Side(Vector2 p) => su * (p.X - cu) - sv * (p.Y - cv);
                for (int i = pieces.Count - 1; i >= 0; i--)
                {
                    List<Vector2> whole = pieces[i], under = new(), over = new();
                    if (whole.Min(Side) > -1e-4f || whole.Max(Side) < 1e-4f) continue;
                    for (int k = 0; k < whole.Count; k++)
                    {
                        Vector2 a = whole[k], b = whole[(k + 1) % whole.Count];
                        float fa = Side(a), fb = Side(b);
                        if (fa <= 1e-4f) under.Add(a);
                        if (fa >= -1e-4f) over.Add(a);
                        if (fa < -1e-4f && fb > 1e-4f || fa > 1e-4f && fb < -1e-4f)
                        {
                            Vector2 at = a + (b - a) * (fa / (fa - fb));
                            under.Add(at);
                            over.Add(at);
                        }
                    }
                    pieces[i] = under;
                    pieces.Add(over);
                }
            }
            return pieces;
        }

        public uint? Colour(float u, float v) => Marks.LastOrDefault(m => m.Col != null && u > m.U0 && u < m.U1 && v > m.V0 && v < m.V1).Col;
    }

    /// <summary>
    /// A door: jambs, lintel and a 3 mm sill frame the leaf, set back <paramref name="depth"/> from each face, both faces alike,
    /// a lamp on the lintel. The leaf is two halves that part where the look says: at the middle, each sliding into the jamb on its side,
    /// or at <paramref name="seam"/> true metres up, the upper into the head and the lower into the sill, both there together
    /// (<see cref="PartMotion.Leaf"/>): the one thing drawn shut, moving and open. The leaf closes the doorway only while the door is shut;
    /// the sill is a plate lying flat on the deck, which nothing walking through meets. The frame stays thin on every size (owner, 17 Dec:
    /// "thin the frames on the bigger doors too"): the head is a fiftieth of the door's height, right across, which on a 2 m door leaves just the
    /// tallest person's height under it, and a side is <paramref name="jamb"/> in true metres, less on a door narrower than the sheet.
    /// The lamp sits in the middle of the head: green while the structure has power, so a force field across the open door, and red while it hasn't.
    /// </summary>
    static void DoorFrame(Sheet s, float W, float H, uint leaf, LeafWork work, uint frame = DP, float jamb = 0.12f, float depth = 0.3f, float? seam = null)
    {
        float side = MathF.Min(jamb, s.TrueX(jamb)), head = H / 50f, sill = s.TrueY(0.003f), top = H - head;
        // Each half slides into a slot in the frame (owner, 17 Dec: "some hint of recesses on the innerside of the door frame"), just as thick as it is, so what stands highest on a half goes in with the rest.
        float jambed = side * s.TrueW / W, headed = s.TrueH / 50f, open = s.TrueH - headed;
        // (What takes the slots runs past the other pieces at the corners, so a half's edge lies inside it there.)
        float post = seam == null ? H : top, beam = seam == null ? side : 0;
        s.Box(0, 0, 0, side, post, 1, frame); if (seam == null) LeafSlot(s.On("+x"), 0.003f, open, depth, jambed);
        s.Box(W - side, 0, 0, W, post, 1, frame); if (seam == null) LeafSlot(s.On("-x"), 0.003f, open, depth, jambed);
        s.Box(side, 0, 0, W - side, sill, 1, frame); if (seam != null) s.Rect("+y", side, depth, W - side, 1 - depth, SlotBack); // (the sill is too thin to cut)
        s.Box(beam, top, 0, W - beam, H, 1, frame); if (seam != null) LeafSlot(s.On("-y"), jambed, s.TrueW - jambed, depth, headed, along: true);
        s.Plane(0, 0, 0, W, H, 1);
        foreach (string f in new[] { "+z", "-z" }) s.Rect(f, W / 2 - 0.15f, H - 0.73f * head, W / 2 + 0.15f, H - 0.27f * head, GRN, true).Finish = DoorLamp;
        // A half runs a hair past the back of its slot and is cut away in there, so the cut ends never show on it; at the sill, too thin for one, it stands on it and is cut away half way in.
        float slot = seam != null ? s.TrueY(SlotDepth(headed) + 0.004f) : s.TrueX(SlotDepth(jambed) + 0.004f), at = seam is float up ? s.TrueY(up) : W / 2;
        s.Leaf = true;
        foreach (bool far in new[] { false, true })
        {
            var (x0, y0, x1, y1) = seam != null ? (side, far ? at : sill, W - side, far ? top + slot : at) : (far ? at : side - slot, sill, far ? W - side + slot : at, top);
            float end = seam != null ? far ? y1 : y0 - sill / 2 : far ? x1 : x0, reach = end - (seam != null ? far ? y0 : y1 : far ? x0 : x1);
            s.Moving = seam != null ? PartMotion.Leaf(s.Point(0, end, 0), s.Vector(0, reach, 0)) : PartMotion.Leaf(s.Point(end, 0, 0), s.Vector(reach, 0, 0));
            s.Worked(x0, y0, depth, x1, y1, 1 - depth, leaf, work, (far ? "-" : "+") + (seam != null ? "y" : "x"), far ? work.Second : work.First);
        }
        s.Moving = null;
        s.Leaf = false;
        DoorSides(s, jambed, headed);
    }

    static readonly PartFinish DoorLamp = new() { Color = GRN, Unpowered = RED, Texture = FaceTexture.Smooth };

    /// <summary>The opening a door's leaf fills, true metres: its left edge, its right, its top.</summary>
    static (float L, float R, float T) Doorway(Sheet s, float W, float jamb) =>
        (MathF.Min(jamb, s.TrueX(jamb)) * s.TrueW / W, s.TrueW - MathF.Min(jamb, s.TrueX(jamb)) * s.TrueW / W, s.TrueH * 0.98f);

    /// <summary>How many panes stand side by side in a door with windows: an odd number, so one is always dead ahead.</summary>
    static int Panes(Sheet s) => s.TrueW < 2.5f ? 1 : s.TrueW < 4.5f ? 3 : 5;

    /// <summary>How many pieces of about a size fit a run, one at the least.</summary>
    static int Fit(float run, float each) => Math.Max(1, (int)MathF.Round(run / each));

    /// <summary>A, the everyday door: parts sideways at its centre. Sunk plates in a heavy frame, a red band at hand height running into a grip beside the seam, a foot plate with treads; from 3 m a post beside the seam with latch blocks up it.</summary>
    static void DoorA(Sheet s, float W, float H, float D)
    {
        var (l, r, t) = Doorway(s, W, 0.12f);
        float c = s.TrueW / 2, rim = 0.055f + 0.012f * s.TrueW, half = c - l, bolt = 0.011f + 0.002f * s.TrueW;
        bool big = s.TrueW > 2.5f;
        var w = new LeafWork();
        int cols = Fit(half, 1.05f), rows = Fit(t - 1.2f, 1.0f);
        foreach (bool right in new[] { false, true })
        {
            float U(float u) => right ? 2 * c - u : u; // (u counted from the jamb)
            LeafWork Cut(float u0, float v0, float u1, float v1, float deep, uint? col = null, float slope = 0.012f) => w.Cut(MathF.Min(U(u0), U(u1)), v0, MathF.Max(U(u0), U(u1)), v1, deep, col, slope);
            float n = 0.05f + 0.022f * s.TrueW, a = l + rim * 0.8f, b = c - 0.03f - (big ? 2.4f * n + 0.06f : rim), each = (b - a + rim) / cols;
            for (int i = 0; i < cols; i++)
            {
                float u0 = a + i * each, u1 = u0 + each - rim;
                // The foot plate: treads left standing in it.
                Cut(u0, 0.09f, u1, 0.76f, 0.045f, null, 0.022f);
                for (int k = 0; k < 4; k++) Cut(u0 + 0.05f, 0.165f + k * 0.14f, u1 - 0.05f, 0.235f + k * 0.14f, 0.016f, null, 0.014f);
                float from = 1.16f, high = (t - 0.07f - from + rim) / rows;
                for (int k = 0; k < rows; k++)
                {
                    float v0 = from + k * high, v1 = v0 + high - rim;
                    Cut(u0, v0, u1, v1, 0.05f, null, 0.028f);
                    Cut(u0 + 0.065f, v0 + 0.065f, u1 - 0.065f, v1 - 0.065f, 0.012f, null, 0.034f); // the panel's field, raised in it and in the door's own paint: flat, dark and framed it looked like a window
                    if (u1 - u0 > 0.3f) foreach (float u in new[] { u0 + 0.13f, u1 - 0.13f }) foreach (float v in new[] { v0 + 0.13f, v1 - 0.13f }) w.Screw(U(u), v, bolt, 0.012f);
                }
            }
            // The band at hand height, running to the grip by the seam.
            float grip = MathF.Min(0.2f, half * 0.45f);
            Cut(l + 0.03f, 0.83f, c - 0.03f, 1.1f, 0f, null, 0.01f);
            Cut(l + 0.03f, 0.915f, c - 0.09f - grip, 1.015f, 0.012f, RED, 0.006f);
            Cut(c - 0.06f - grip, 0.86f, c - 0.06f, 1.07f, 0.075f, DP, 0.016f);
            Cut(c - 0.06f - grip, 0.945f, c - 0.06f, 0.985f, 0.012f, LT, 0.01f);
            if (big)
                for (int k = 0; k < rows; k++) // latch blocks up the seam, each half's own
                {
                    float v = 1.16f + (k + 0.5f) * (t - 0.07f - 1.16f + rim) / rows - rim / 2;
                    Cut(c - 0.05f - 2.4f * n, v - 1.35f * n, c + 0.02f, v + 1.35f * n, 0.06f, DP, 0.014f);
                    Cut(c - 0.05f - 1.8f * n, v - 0.85f * n, c + 0.02f, v + 0.85f * n, 0.012f, MID, 0.014f);
                    w.Screw(U(c - 0.05f - 1.2f * n), v, bolt * 1.4f, 0.012f);
                }
        }
        w.Cut(c - 0.022f, -1, c + 0.022f, t + 1, 0.022f, DP, 0.008f); // the seal where the halves meet
        w.Meets(0.03f, t - 0.03f, 0.13f, big ? Enumerable.Range(0, rows).Select(k => 1.16f + (k + 0.5f) * (t - 0.07f - 1.16f + rim) / rows - rim / 2).Prepend(0.42f) : new[] { 0.42f, 1.52f }, 0.05f + 0.012f * s.TrueW);
        DoorFrame(s, W, H, 0x8b93a3, w);
    }

    /// <summary>B, the door with a window: parts up and down. A row of panes at eye height, an odd number of them so that none of their posts stands in the middle of the view; two grips over the seam; a louvred foot with a red tag; from 3 m braced plates over the panes.</summary>
    static void DoorB(Sheet s, float W, float H, float D)
    {
        const float seam = 0.72f;
        var (l, r, t) = Doorway(s, W, 0.12f);
        float rim = 0.06f + 0.012f * s.TrueW, bolt = 0.011f + 0.002f * s.TrueW, run = r - l - 2 * rim;
        var w = new LeafWork();
        int cols = Panes(s);
        float each = (run + rim) / cols;
        // The foot: louvres, and the red tag at its left.
        w.Cut(l + 0.045f, 0.06f, r - 0.045f, seam - 0.06f, 0.02f, null, 0.014f);
        float tag = MathF.Min(0.16f, run * 0.22f);
        w.Cut(l + rim, 0.12f, l + rim + tag, seam - 0.12f, 0.006f, RED, 0.01f);
        w.Screw(l + rim + tag / 2, 0.165f, bolt, 0.006f).Screw(l + rim + tag / 2, seam - 0.165f, bolt, 0.006f);
        for (int i = 0; i < cols; i++)
        {
            float u0 = l + rim + i * each, u1 = u0 + each - rim;
            for (int k = 0; k < 5; k++) w.Cut(i == 0 ? u0 + tag + 0.08f : u0, 0.125f + k * 0.095f, u1, 0.18f + k * 0.095f, 0.06f, DP, 0.03f);
            w.Window(u0 + 0.09f, 1.19f, u1 - 0.09f, 1.69f, 0.055f, 0.11f);
            // The grip that lifts it, under its pane.
            float mid = (u0 + u1) / 2, g = MathF.Min(0.17f, (u1 - u0) * 0.3f);
            w.Cut(mid - g, 0.84f, mid + g, 1.0f, 0.075f, DP, 0.016f).Cut(mid - g, 0.905f, mid + g, 0.94f, 0.012f, LT, 0.01f);
            foreach (float u in new[] { u0 + 0.05f, u1 - 0.05f }) w.Screw(u, 0.92f, bolt);
            if (t > 2.4f)
            {
                int rows = Fit(t - 1.9f, 1.05f);
                float high = (t - 0.06f - 1.88f + rim) / rows;
                for (int k = 0; k < rows; k++)
                {
                    float v0 = 1.88f + k * high, v1 = v0 + high - rim;
                    w.Cut(u0, v0, u1, v1, 0.055f, null, 0.028f);
                    // A brace across the plate, bolted to it.
                    float m = (v0 + v1) / 2, b = 0.045f + 0.012f * s.TrueW;
                    w.Cut(u0 + 0.02f, m - b, u1 - 0.02f, m + b, 0.008f, 0x6c7585, 0.02f);
                    foreach (float u in new[] { u0 + 0.09f, u1 - 0.09f }) w.Screw(u, m, bolt * 1.3f, 0.008f);
                }
            }
        }
        w.Cut(-1, seam - 0.022f, s.TrueW + 1, seam + 0.022f, 0.022f, DP, 0.008f);
        w.Meets(l + 0.03f, r - 0.03f, 0.13f, Enumerable.Range(0, cols).Select(i => l + rim + i * each + (each - rim) / 2), 0.05f + 0.012f * s.TrueW);
        DoorFrame(s, W, H, 0x7d8697, w, seam: seam);
    }

    /// <summary>C, the blast door: parts down its locking bar. Deep ribs from the frame to the bar, thicker and wider apart on a bigger door, a bolt at each rib's end; the bar's red lock at hand height; from 3 m one more lock for each metre and a half.</summary>
    static void DoorC(Sheet s, float W, float H, float D)
    {
        var (l, r, t) = Doorway(s, W, 0.2f);
        float c = s.TrueW / 2, k = s.TrueW, bar = MathF.Min(0.09f + 0.035f * k, (c - l) * 0.4f), bolt = 0.013f + 0.004f * k;
        var w = new LeafWork();
        int ribs = Fit(t - 0.2f, 0.3f + 0.07f * k);
        float pitch = (t - 0.1f) / ribs, rib = pitch * 0.42f;
        // The troughs between the ribs, each side of the bar.
        foreach (bool right in new[] { false, true })
        {
            float U(float u) => right ? 2 * c - u : u;
            LeafWork Cut(float u0, float v0, float u1, float v1, float deep, uint? col, float slope) => w.Cut(MathF.Min(U(u0), U(u1)), v0, MathF.Max(U(u0), U(u1)), v1, deep, col, slope);
            // From 4 m the troughs are parted by an upright, bolted where each rib crosses it.
            float from = l + 0.05f, to = c - bar - 0.03f, post = 0.05f + 0.035f * k;
            int bays = Fit(to - from, 0.9f);
            float bay = (to - from + post) / bays;
            for (int i = 0; i < ribs; i++)
            {
                float v0 = 0.05f + i * pitch;
                for (int j = 0; j < bays; j++) Cut(from + j * bay, v0 + rib / 2, from + (j + 1) * bay - post, v0 + pitch - rib / 2, 0.1f, DK, 0.045f);
                if (i > 0) for (int j = 1; j < bays; j++) w.Screw(U(from + j * bay - post / 2), v0, bolt * 1.4f);
                if (i > 0) foreach (float u in new[] { l + 0.05f + 2.2f * bolt, c - bar - 0.03f - 2.2f * bolt }) if (c - l > 0.35f || u < (l + c) / 2) w.Screw(U(u), v0, bolt);
            }
            Cut(c - bar - 0.022f, 0.02f, c - bar, t - 0.02f, 0.03f, DP, 0.006f); // a line of shade down the bar's side
        }
        w.Cut(c - bar, 0.03f, c + bar, t - 0.03f, 0f, MID, 0.01f);
        // The locks on the bar: each half's own jaw in a dark well.
        int locks = Fit(t - 0.4f, 1.5f);
        for (int i = 0; i < locks; i++)
        {
            float v = 0.98f + i * 1.5f, g = bar * 0.78f, high = 0.13f + 0.02f * k;
            if (v + high > t - 0.08f) break;
            w.Cut(c - g, v - high, c + g, v + high, 0.05f, DP, 0.014f);
            w.Cut(c - g * 0.72f, v - high * 0.72f, c + g * 0.72f, v + high * 0.72f, 0.008f, RED, 0.016f);
        }
        w.Cut(c - 0.016f, -1, c + 0.016f, t + 1, 0.026f, DP, 0.006f);
        w.Meets(0.03f, t - 0.03f, 0.27f, Enumerable.Range(0, locks).Select(i => 0.98f + i * 1.5f).Where(v => v + 0.13f + 0.02f * k <= t - 0.08f), 0.1f + 0.015f * k, RED);
        DoorFrame(s, W, H, 0x8a8f97, w, 0x5d646f, 0.2f, 0.15f);
    }

    /// <summary>
    /// D, the tall window (owner, 24 Dec: "Yes, make the tall window door style"): glass from the shin to a hand under the head, so a standing
    /// sleeper, eyes at 1.6 m, sees the ground outside and the sky. Parts up and down at the foot plate: the plate goes down, the glazed half
    /// up with its panes. An odd number of panes, so the middle one is straight ahead; from 4 m a rail across, over the tallest head.
    /// </summary>
    static void DoorD(Sheet s, float W, float H, float D)
    {
        const float seam = 0.27f;
        var (l, r, t) = Doorway(s, W, 0.12f);
        float stile = s.TrueW < 2f ? 0.065f * s.TrueW : 0.13f + 0.03f * (s.TrueW - 2f), bolt = 0.01f + 0.002f * s.TrueW, run = r - l;
        var w = new LeafWork();
        int cols = Panes(s);
        float post = cols == 1 ? 0 : 0.1f + 0.012f * s.TrueW, each = (run - 2 * stile + post) / cols, rail = s.TrueH > 3.5f ? 2.75f : 0;
        const float splay = 0.03f, low = 0.40f;
        for (int i = 0; i < cols; i++)
        {
            float u0 = l + stile + i * each, u1 = u0 + each - post, over = t - 0.11f;
            w.Window(u0, low, u1, rail > 0 ? rail : over, splay, 0.13f);
            if (rail > 0) w.Window(u0, rail + 0.2f, u1, over, splay, 0.13f);
            if (rail > 0) foreach (float u in new[] { u0 + 0.12f, u1 - 0.12f }) w.Screw(u, rail + 0.1f, bolt * 1.3f);
        }
        // A grip set in each outer stile at hand height, red behind its bar.
        foreach (bool right in new[] { false, true })
        {
            float a = l + 0.014f, b = l + stile - splay - 0.012f;
            if (b - a < 0.03f) break; // (a door of one block has no room for them)
            float u0 = right ? 2 * (s.TrueW / 2) - b : a, u1 = right ? 2 * (s.TrueW / 2) - a : b;
            w.Cut(u0, 0.92f, u1, 1.26f, 0.055f, RED, 0.008f).Cut(u0, 1.04f, u1, 1.14f, 0.01f, LT, 0.01f);
        }
        // The foot plate: treads, a bolt at each end.
        w.Cut(-1, 0.04f, s.TrueW + 1, seam - 0.05f, 0.035f, null, 0.016f); // (to its very ends: half way down in the sill, posts left there looked like a chipped corner)
        int feet = Fit(run, 0.95f);
        float foot = (run - 0.16f) / feet;
        for (int i = 0; i < feet; i++)
            foreach (float v in new[] { 0.085f, 0.145f }) w.Cut(l + 0.08f + i * foot + 0.03f, v - 0.019f, l + 0.08f + (i + 1) * foot - 0.03f, v + 0.019f, 0.006f, MID, 0.01f);
        w.Cut(-1, seam - 0.02f, s.TrueW + 1, seam + 0.02f, 0.022f, DP, 0.008f);
        w.Meets(l + 0.03f, r - 0.03f, 0.13f, Enumerable.Range(0, cols).Select(i => l + stile + i * each + (each - post) / 2), 0.05f + 0.012f * s.TrueW);
        DoorFrame(s, W, H, 0x858d9b, w, seam: seam);
    }

    public sealed partial class Sheet
    {
        /// <summary>
        /// A box in the block's paint with a <see cref="LeafWork"/> worked into its front and its back, each seen from its own side, and its panes
        /// right through it. One closed skin: a grid laid through every edge of the work, each point as deep as the work says, so nothing lies on
        /// anything and a straight cut across it leaves every piece in its place. The work is in true metres, the box in the sheet's.
        /// </summary>
        void Work(List<Polygon> body, Dictionary<uint, List<Polygon>> painted, LeafWork work, float[] us, float[] vs, float z0, float z1, float x0, float x1, float y0, float y1, string meets, LeafWork edge)
        {
            float ku = TrueW / W, kv = TrueH / H;
            bool Through(float u, float v) => work.Panes.Any(p => u > p.U0 && u < p.U1 && v > p.V0 && v < p.V1);
            void Face(uint? col, Vector3 facing, params Vector3[] at)
            {
                var pts = at.ToList();
                for (int i = pts.Count - 1; i >= 0 && pts.Count > 2; i--) if ((pts[i] - pts[(i + 1) % pts.Count]).LengthSquared() < 1e-10f) pts.RemoveAt(i);
                if (pts.Count < 3) return;
                Vector3 n = Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]);
                if (n.LengthSquared() < 1e-16f) return;
                if (Vector3.Dot(n, facing) < 0) { pts.Reverse(); n = -n; }
                List<Polygon> into = col is uint c ? painted.TryGetValue(c, out var had) ? had : painted[c] = new List<Polygon>() : body;
                into.Add(Geometry.MakePolygon(pts, Vector3.Normalize(n)));
            }
            // One rectangle of a face's grid, in pieces that bend nowhere; a piece still not flat (a cut in another's slope) goes in triangles, the way its middle lies.
            void Lay(LeafWork on, uint? col, Vector3 way, float u0, float v0, float u1, float v1, Func<float, float, Vector3> at)
            {
                foreach (List<Vector2> piece in on.Pieces(u0, v0, u1, v1))
                {
                    Vector3[] p = piece.Select(c => at(c.X, c.Y)).ToArray();
                    float[] d = piece.Select(c => on.Deep(c.X, c.Y)).ToArray();
                    if (p.Length == 4 && MathF.Abs(u1 - u0 - MathF.Abs(piece[2].X - piece[0].X)) < 1e-6f && MathF.Abs(v1 - v0 - MathF.Abs(piece[2].Y - piece[0].Y)) < 1e-6f)
                    {
                        float mid = on.Deep((u0 + u1) / 2, (v0 + v1) / 2);
                        if (MathF.Abs(d[0] + d[2] - d[1] - d[3]) < 1e-5f) Face(col, way, p);
                        else if (MathF.Abs((d[0] + d[2]) / 2 - mid) < MathF.Abs((d[1] + d[3]) / 2 - mid)) { Face(col, way, p[0], p[1], p[2]); Face(col, way, p[0], p[2], p[3]); }
                        else { Face(col, way, p[0], p[1], p[3]); Face(col, way, p[1], p[2], p[3]); }
                    }
                    else for (int i = 1; i + 1 < p.Length; i++) Face(col, way, p[0], p[i], p[i + 1]);
                }
            }
            foreach (bool back in new[] { false, true })
            {
                float Seen(float u) => back ? TrueW - u : u;
                float Z(float u, float v) => back ? z0 + work.Deep(Seen(u), v) : z1 - work.Deep(Seen(u), v);
                Vector3 P(float u, float v, float z) => Point(u / ku, v / kv, z);
                Vector3 way = FaceDir(back ? "-z" : "+z").Normal();
                for (int a = 0; a + 1 < us.Length; a++)
                    for (int b = 0; b + 1 < vs.Length; b++)
                    {
                        float u0 = us[a], u1 = us[a + 1], v0 = vs[b], v1 = vs[b + 1], u = (u0 + u1) / 2, v = (v0 + v1) / 2;
                        if (Through(u, v)) continue;
                        Lay(work, work.Colour(Seen(u), v), way, back ? Seen(u1) : u0, v0, back ? Seen(u0) : u1, v1, (su, sv) => P(Seen(su), sv, Z(Seen(su), sv)));
                    }
                foreach (var m in work.Bolts)
                {
                    float u = Seen(m.U), r = m.R, from = Z(u, m.V), to = from + (back ? -m.High : m.High);
                    if (u < x0 * ku || u > x1 * ku || m.V < y0 * kv || m.V > y1 * kv) continue;
                    Vector3 Ring(int i, float z, float k) => P(u + k * r * MathF.Cos(MathF.Tau * (i + 0.5f) / 8), m.V + k * r * MathF.Sin(MathF.Tau * (i + 0.5f) / 8), z);
                    for (int i = 0; i < 8; i++) Face(MID, Ring(i, to, 1) - P(u, m.V, to), Ring(i, from, 1), Ring(i + 1, from, 1), Ring(i + 1, to, 0.82f), Ring(i, to, 0.82f));
                    Face(MID, way, Enumerable.Range(0, 8).Select(i => Ring(i, to, 0.82f)).ToArray());
                }
            }
            // Its edges and the sides of its openings, from one face's depth to the other's.
            float Near(float u, float v) => z0 + work.Deep(TrueW - u, v);
            float Far(float u, float v) => z1 - work.Deep(u, v);
            void Edge(uint? col, Vector3 facing, float ua, float va, float ub, float vb) =>
                Face(col, facing, Point(ua / ku, va / kv, Near(ua, va)), Point(ub / ku, vb / kv, Near(ub, vb)), Point(ub / ku, vb / kv, Far(ub, vb)), Point(ua / ku, va / kv, Far(ua, va)));
            Vector3 px = FaceDir("+x").Normal(), py = FaceDir("+y").Normal();
            for (int b = 0; b + 1 < vs.Length; b++) { if (meets != "-x") Edge(null, -px, us[0], vs[b], us[0], vs[b + 1]); if (meets != "+x") Edge(null, px, us[^1], vs[b], us[^1], vs[b + 1]); }
            for (int a = 0; a + 1 < us.Length; a++) { if (meets != "-y") Edge(null, -py, us[a], vs[0], us[a + 1], vs[0]); if (meets != "+y") Edge(null, py, us[a], vs[^1], us[a + 1], vs[^1]); }
            // The edge that meets the other half: the same laid grid, across its thickness and along it.
            if (meets != null)
            {
                bool level = meets[1] == 'y', high = meets[0] == '+';
                float[] along = level ? us : vs, across = edge.Marks.SelectMany(m => new[] { m.V0, m.V0 + m.Slope, m.V1 - m.Slope, m.V1 }).Order().Aggregate(new List<float>(), (l, a) => { if (l.Count == 0 || a - l[^1] > 1e-4f) l.Add(a); return l; }).ToArray();
                float at = level ? high ? vs[^1] : vs[0] : high ? us[^1] : us[0], mid = (z0 + z1) / 2;
                Vector3 way = (high ? 1 : -1) * (level ? py : px);
                Vector3 P(float l, int j)
                {
                    bool side = j < 0 || j == across.Length;
                    float d = at - (high ? 1 : -1) * (side ? 0 : edge.Deep(l, across[j])), u = level ? l : at, v = level ? at : l;
                    float z = j < 0 ? Near(u, v) : side ? Far(u, v) : mid + across[j];
                    return level ? Point(l / ku, d / kv, z) : Point(d / ku, l / kv, z);
                }
                Vector3 In(float l, float c)
                {
                    float d = at - (high ? 1 : -1) * edge.Deep(l, c);
                    return level ? Point(l / ku, d / kv, mid + c) : Point(d / ku, l / kv, mid + c);
                }
                for (int a = 0; a + 1 < along.Length; a++)
                    for (int j = -1; j < across.Length; j++)
                    {
                        float l0 = along[a], l1 = along[a + 1], l = (l0 + l1) / 2;
                        bool side = j < 0 || j + 1 == across.Length;
                        if (side) Face(null, way, P(l0, j), P(l1, j), P(l1, j + 1), P(l0, j + 1));
                        else Lay(edge, edge.Colour(l, (across[j] + across[j + 1]) / 2), way, l0, across[j], l1, across[j + 1], In);
                    }
            }
            foreach (var o in work.Panes)
            {
                if (o.V0 < y0 * kv || o.V1 > y1 * kv || o.U0 < x0 * ku || o.U1 > x1 * ku) continue;
                for (int b = 0; b + 1 < vs.Length; b++) if (vs[b] >= o.V0 - 1e-4f && vs[b + 1] <= o.V1 + 1e-4f) { Edge(DP, px, o.U0, vs[b], o.U0, vs[b + 1]); Edge(DP, -px, o.U1, vs[b], o.U1, vs[b + 1]); }
                for (int a = 0; a + 1 < us.Length; a++) if (us[a] >= o.U0 - 1e-4f && us[a + 1] <= o.U1 + 1e-4f) { Edge(DP, py, us[a], o.V0, us[a + 1], o.V0); Edge(DP, -py, us[a], o.V1, us[a + 1], o.V1); }
            }
        }

        internal void Worked(float x0, float y0, float z0, float x1, float y1, float z1, uint col, LeafWork work, string meets = null, LeafWork edge = null)
        {
            float ku = TrueW / W, kv = TrueH / H;
            float[] Lines(float lo, float hi, IEnumerable<float> at) => at.Where(a => a > lo && a < hi).Append(lo).Append(hi).Order().Aggregate(new List<float>(), (l, a) => { if (l.Count == 0 || a - l[^1] > 1e-4f) l.Add(a); return l; }).ToArray();
            var u = work.Marks.SelectMany(m => new[] { m.U0, m.U0 + m.Slope, m.U1 - m.Slope, m.U1 }).Concat(work.Panes.SelectMany(p => new[] { p.U0, p.U1 })).ToList();
            var v = work.Marks.SelectMany(m => new[] { m.V0, m.V0 + m.Slope, m.V1 - m.Slope, m.V1 }).Concat(work.Panes.SelectMany(p => new[] { p.V0, p.V1 })).ToList();
            // (The lines of what is worked into the meeting edge run on over the faces, so no corner of one skin meets the middle of a side of the other.)
            if (meets != null) (meets[1] == 'y' ? u : v).AddRange(edge.Marks.SelectMany(m => new[] { m.U0, m.U0 + m.Slope, m.U1 - m.Slope, m.U1 }));
            float[] us = Lines(x0 * ku, x1 * ku, u.Concat(u.Select(a => TrueW - a))), vs = Lines(y0 * kv, y1 * kv, v);
            var body = new List<Polygon>();
            var painted = new Dictionary<uint, List<Polygon>>();
            Work(body, painted, work, us, vs, z0, z1, x0, x1, y0, y1, meets, edge);
            Skin.Join(painted.Values.Prepend(body).ToList(), Moving is { Kind: MotionKind.Leaf } slide ? slide.Axis : null); // (the grid lays a plate as hundreds of pieces)
            Coat = true;
            Box(x0, y0, z0, x1, y1, z1, col).Shown = body; // what seals and collides is the plain slab the work is cut in
            Coat = false;
            foreach (var (c, polygons) in painted) Add(polygons, c, false, detail: true);
            float mid = (z0 + z1) / 2;
            foreach (var p in work.Panes)
                if (p.V0 >= y0 * kv && p.V1 <= y1 * kv && p.U0 >= x0 * ku && p.U1 <= x1 * ku) Box(p.U0 / ku, p.V0 / kv, mid - 0.01f, p.U1 / ku, p.V1 / kv, mid + 0.01f, WindowGlass);
        }
    }
}
