using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The thrusters' bodies (owner, 22 Dec: "All styles with the first default"; the approved drawings, F:\Galhack test\plain-looks\thrusters.png):
/// A finned, B open works, C plated, on every tier, more bays, fins and plates on a bigger one, never stretched ones. All of it is cut into the
/// body, which stays whole behind it, and each side shows works of its own round its warning signs. The nozzle is the one every style keeps
/// (<see cref="DeviceDetail.Nozzle"/>).
/// </summary>
public static partial class Looks
{
    const uint HOT = 0x783616, PIPE = 0xb26a3a, FLAME = 0xe27020, PLATE = 0x6f7782;

    /// <summary>Hazard stripes on a machine's own steel.</summary>
    static readonly PartFinish HazardBand = new() { Color = DeviceDetail.HazardYellow, Accent = DeviceDetail.HazardBlack, Pattern = DetailPattern.FineHazard, Metal = 1 };

    /// <summary>What stands in a bay stands on its wall or this far off it: nearer than 2 cm reads as a slit.</summary>
    const float Off = 0.024f;

    /// <summary>A side of a thruster's body in true metres: <c>a</c> along it from its mount, <c>b</c> across it from its middle, whichever side it is.</summary>
    sealed class NozzleSide
    {
        readonly Sheet _s;
        readonly Sheet.Side _side;
        readonly string _face;
        readonly float _half, _long;

        public NozzleSide(Sheet s, string face, float half, float length, string shows) => (_s, _face, _half, _long, _side) = (s, face, half, length, s.On(face, shows));

        (float U, float V) At(float a, float b)
        {
            float t = _face[0] == '+' ? a : _long - a;
            return _face[1] == 'x' ? (t, b + _half) : (b + _half, t);
        }

        (float U0, float V0, float U1, float V1) Span(float a0, float b0, float a1, float b1)
        {
            var (p, q) = (At(a0, b0), At(a1, b1));
            return (MathF.Min(p.U, q.U), MathF.Min(p.V, q.V), MathF.Max(p.U, q.U), MathF.Max(p.V, q.V));
        }

        public Bay Cut(float a0, float b0, float a1, float b1, float depth, uint back = DP)
        {
            var r = Span(a0, b0, a1, b1);
            return new Bay(this, _side.Cut(r.U0, r.V0, r.U1, r.V1, depth, back), a0, b0, a1, b1);
        }

        /// <summary>Hazard stripes painted on the side.</summary>
        public void Hazard(float a0, float b0, float a1, float b1, float z0)
        {
            var r = Span(a0, b0, a1, b1);
            _s.Plane(0, 0, z0, _s.W, _s.H, _s.D);
            _s.Rect(_face, r.U0, r.V0, r.U1, r.V1, DeviceDetail.HazardYellow).Finish = HazardBand;
        }

        /// <summary>A bay sunk in the side and what stands in it, each piece h high off its back or w in from the face.</summary>
        public sealed class Bay
        {
            readonly NozzleSide _f;
            readonly Sheet.Rec _r;
            public readonly float A0, B0, A1, B1;
            public float Depth => _r.Depth;

            internal Bay(NozzleSide f, Sheet.Rec r, float a0, float b0, float a1, float b1) => (_f, _r, A0, B0, A1, B1) = (f, r, a0, b0, a1, b1);

            public Bay Pad(float a0, float b0, float a1, float b1, float h, uint col)
            {
                var r = _f.Span(a0, b0, a1, b1);
                _r.Pad(r.U0, r.V0, r.U1, r.V1, h, col);
                return this;
            }

            public Bay Disc(float a, float b, float r, float h, uint col, int n = 0) { var p = _f.At(a, b); _r.Disc(p.U, p.V, r, h, col, n); return this; }
            public Bay Ring(float a, float b, float r0, float r1, float h, uint col) { var p = _f.At(a, b); _r.Ring(p.U, p.V, r0, r1, h, col); return this; }
            public Bay Spokes(float a, float b, float r0, float r1, int n, float w0, float w1, float h, uint col) { var p = _f.At(a, b); _r.Spokes(p.U, p.V, r0, r1, n, w0, w1, h, 0.2f, col); return this; }
            public Bay Bolt(float a, float b, float r, float h) => Disc(a, b, r, h, LT, 6);

            /// <summary>A round bar along the body at <paramref name="b"/>, or across it at a, its axis w in from the face, from t0 to t1, with collars where given.</summary>
            public Bay Rod(bool along, float at, float w, float r, float t0, float t1, uint col, params float[] collars)
            {
                var (p, q) = along ? (_f.At(t0, at), _f.At(t1, at)) : (_f.At(at, t0), _f.At(at, t1));
                bool alongU = MathF.Abs(p.U - q.U) > MathF.Abs(p.V - q.V);
                float from = alongU ? p.U : p.V, to = alongU ? q.U : q.V, across = alongU ? p.V : p.U;
                float On(float t) => from + (to - from) * (t - t0) / (t1 - t0);
                w = MathF.Max(w, r + (collars.Length > 0 ? 0.01f : 0f) + 0.013f); // clear of the face, its collars too
                float flat = r * 0.93f; // (its flats stand nearer its axis than its corners)
                if (Depth - w - flat < Off) w = MathF.Max(w, Depth - flat); // nearer the back than a gap may be: it lies on it
                var profile = new List<(float T, float R)> { (from, r), (to, r) };
                foreach (float c in collars) profile.AddRange(new[] { (On(c - 0.022f), r), (On(c - 0.022f), r + 0.01f), (On(c + 0.022f), r + 0.01f), (On(c + 0.022f), r) });
                // In order along it, each collar's steps out and in again whichever way the side runs.
                profile = profile.Select((x, i) => (x, i)).OrderBy(x => x.x.T).ThenBy(x => to > from ? x.i : -x.i).Select(x => x.x).ToList();
                _r.Turned(alongU, across, w, col, r < 0.05f ? 10 : 0, profile.ToArray()); // (a thin pipe reads round on fewer sides)
                return this;
            }

            /// <summary>Fins across the body, or along it, filling a part of the bay but for what stands in it already (<paramref name="clear"/>).</summary>
            public Bay Fins(bool along, float a0, float b0, float a1, float b1, float pitch, float h, float thick, uint col, (float A0, float B0, float A1, float B1)? clear = null)
            {
                const float gap = 0.03f;
                float span = along ? b1 - b0 : a1 - a0;
                int n = Math.Max(2, (int)(span / pitch));
                for (int i = 0; i < n; i++)
                {
                    float c = (along ? b0 : a0) + span * (i + 0.5f) / n, lo = along ? a0 : b0, hi = along ? a1 : b1;
                    void Fin(float from, float to)
                    {
                        if (to - from < 0.05f) return;
                        if (along) Pad(from, c - thick / 2, to, c + thick / 2, h, col);
                        else Pad(c - thick / 2, from, c + thick / 2, to, h, col);
                    }
                    if (clear is { } k && c + thick / 2 + gap > (along ? k.B0 : k.A0) && c - thick / 2 - gap < (along ? k.B1 : k.A1))
                    {
                        Fin(lo, (along ? k.A0 : k.B0) - gap);
                        Fin((along ? k.A1 : k.B1) + gap, hi);
                    }
                    else Fin(lo, hi);
                }
                return this;
            }

            /// <summary>A plate in the body's own coat standing almost to the face, warning signs on it, side by side across the body.</summary>
            public (float A0, float B0, float A1, float B1) Plate(float a0, float b0, float a1, float b1, float size, params string[] signs)
            {
                var r = _f.Span(a0, b0, a1, b1);
                float h = Depth - Sheet.StandOff;
                _f._s.Coat = true;
                _r.Pad(r.U0, r.V0, r.U1, r.V1, h, ST);
                _f._s.Coat = false;
                Label((a0 + a1) / 2, (b0 + b1) / 2, h, size, ST, signs);
                return (a0, b0, a1, b1);
            }

            public void Label(float a, float b, float h, float size, uint on, params string[] signs)
            {
                for (int i = 0; i < signs.Length; i++)
                {
                    var p = _f.At(a, b + (i - (signs.Length - 1) / 2f) * size * 1.12f);
                    _r.Label(signs[i], p.U, p.V, h, size, on);
                }
            }

            /// <summary>A sloped plate bolted over the bay, thick in its middle.</summary>
            public Bay Armour(float a0, float b0, float a1, float b1, uint col)
            {
                const float slope = 0.045f;
                (float, float, float)[] At(float w, float by) => new[] { (a0 + by, b0 + by), (a1 - by, b0 + by), (a0 + by, b1 - by), (a1 - by, b1 - by) }.Select(c => { var p = _f.At(c.Item1, c.Item2); return (p.U, p.V, w); }).ToArray();
                _r.Gem(col, At(Depth, 0).Concat(At(Depth * 0.55f, 0)).Concat(At(Sheet.StandOff, slope)).ToArray());
                return this;
            }
        }
    }

    /// <summary>What a thruster's styles share: its tier's body and nozzle, its mount end, and how its signs are set.</summary>
    sealed class Thrust
    {
        public readonly Sheet S;
        public readonly float W, H, Long, Size;
        public readonly string[] Signs;

        public Thrust(Sheet s)
        {
            (S, W, H) = (s, s.W, s.W / 2);
            Long = s.Housing();
            Size = Math.Clamp(0.2f * W, 0.3f, 0.8f); // a sign's width, the same on every style
            Signs = s.WarningSigns.ToArray();
            // The mount: a bolted ring, seen only until it stands against a hull.
            Shows("+z", "its mount").Hole(H, H, 0.36f * W, 0.03f, DP).Ring(H, H, 0.27f * W, MathF.Min(0.35f * W, 0.36f * W - Off), 0.02f, MID).Bolts(H, H, 0.31f * W, 8, 0.02f * MathF.Sqrt(W), 0.024f);
            Shows("-z", "its nozzle");
            S.Nozzle();
            // Bolts on the body's square end, in the corners the round flange leaves.
            float c = H - 0.085f * (1 + 0.25f * W);
            foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) S.Stud(H + x * c, H + y * c, 0.035f + 0.008f * W, 0.02f, Long);
        }

        Sheet.Side Shows(string face, string shows) => S.Face(face, shows);

        public NozzleSide Side(string face, string shows) { S.Plane(0, 0, S.D - Long, S.W, S.H, S.D); return new NozzleSide(S, face, H, Long, shows); }

        /// <summary>Spans from one end to another, n of them, <paramref name="rib"/> of body between.</summary>
        public static (float A, float B)[] Split(float from, float to, int n, float rib) =>
            Enumerable.Range(0, n).Select(i => (from + (to - from + rib) * i / n, from + (to - from + rib) * (i + 1) / n - rib)).ToArray();

        /// <summary>How long and how wide the plate for all its signs is.</summary>
        public float PlateLong => Size + 0.06f;
        public float PlateWide => Size * (1 + 1.12f * (Signs.Length - 1)) + 0.08f;
    }

    /// <summary>A: a steel frame, cooling fins along its top and bottom, hatches on one side, its feed pipes on the other.</summary>
    static void ThrusterFinned(Sheet s, float W, float H, float D)
    {
        const float depth = 0.1f;
        var t = new Thrust(s);
        float frame = 0.09f + 0.02f * W, half = t.H - frame, root = MathF.Sqrt(W), wide = MathF.Pow(W, 0.45f), thick = 0.028f * MathF.Pow(W, 0.35f), fin = depth - 0.02f;
        var bays = Thrust.Split(frame, t.Long - frame, Math.Max(1, (int)MathF.Round(t.Long / 2)), 0.7f * frame);
        NozzleSide top = t.Side("+y", "cooling fins across its spine"), bottom = t.Side("-y", "long cooling fins"), hatches = t.Side("-x", "its service hatches"), pipes = t.Side("+x", "its feed pipes");
        int sign = 0;
        for (int i = 0; i < bays.Length; i++)
        {
            var (a, b) = bays[i];
            float from = a + Off, to = b - Off, plate = from + t.PlateLong, spine = 0.05f * root;
            (float, float, float, float)? label = null;

            NozzleSide.Bay fins = top.Cut(a, -half, b, half, depth);
            if (i == 0) label = fins.Plate(from, -t.PlateWide / 2, plate, t.PlateWide / 2, t.Size, t.Signs);
            float head = i == 0 ? plate + 0.03f : a;
            if (i == 0) fins.Fins(false, from, -half + Off, plate + 0.02f, half - Off, 0.09f * wide, fin, thick, PLATE, label);
            foreach (int k in new[] { -1, 1 }) fins.Fins(false, head, k < 0 ? -half + Off : spine, to, k < 0 ? -spine : half - Off, 0.09f * wide, fin, thick, PLATE);
            fins.Pad(head, -spine, b, spine, fin + 0.004f, MID).Pad(head + 0.03f, -spine * 0.5f, b - 0.03f, spine * 0.5f, fin + 0.012f, FLAME);

            NozzleSide.Bay under = bottom.Cut(a, -half, b, half, depth);
            under.Fins(true, from, -half, to, half, 0.16f * wide, fin, thick, MID, i == 0 ? under.Plate(from, -t.PlateWide / 2, plate, t.PlateWide / 2, t.Size, t.Signs) : null);

            var cells = Thrust.Split(-half, half, Math.Max(1, (int)MathF.Round(W / 2)), 0.08f);
            for (int j = 0; j < cells.Length; j++)
            {
                var (c, d) = cells[j];
                NozzleSide.Bay cell = hatches.Cut(a, c, b, d, depth);
                if ((i + j) % 2 != 0) { cell.Fins(false, from, c + Off, to, d - Off, 0.1f * wide, fin, thick, PLATE); continue; }
                const float gap = 0.025f, lid = depth - 0.03f, bolt = 0.055f;
                cell.Pad(a + gap, c + gap, b - gap, d - gap, lid, PLATE);
                foreach (float x in new[] { a + gap + bolt, b - gap - bolt }) foreach (float y in new[] { c + gap + bolt, d - gap - bolt }) cell.Bolt(x, y, 0.016f * root, lid + 0.012f);
                float mid = (a + b) / 2, pull = d - gap - 0.1f;
                cell.Pad(mid - 0.09f, pull - 0.045f, mid + 0.09f, pull + 0.045f, lid + 0.004f, DK).Pad(mid - 0.075f, pull - 0.011f, mid + 0.075f, pull + 0.011f, lid + 0.018f, LT);
                // One hatch takes them both, or, where two stand side by side, one each.
                string[] on = cells.Length == 1 ? (i == 0 ? t.Signs : Array.Empty<string>()) : t.Signs.Skip(sign++).Take(1).ToArray();
                cell.Label(mid, (c + d) / 2 - 0.05f, lid, t.Size, PLATE, on);
            }

            NozzleSide.Bay feed = pipes.Cut(a, -half, b, half, depth);
            float edge = -half + 2 * half * 0.38f, r = 0.034f + 0.004f * W;
            int runs = Math.Max(2, (int)W);
            for (int j = 0; j < runs; j++)
                feed.Rod(true, -half + 0.02f + (edge + half - 0.02f) * (j + 0.5f) / runs, r + 0.022f, r, a, b, j % 2 == 0 ? PIPE : LT, a + (b - a) * 0.2f, a + (b - a) * 0.8f);
            feed.Pad(a, edge + 0.005f, b, edge + 0.035f, fin + 0.006f, PLATE);
            float middle = (edge + 0.035f + Off + half) / 2;
            feed.Fins(false, from, edge + 0.035f + Off, to, half - Off, 0.1f * wide, fin, thick, PLATE, i == 0 ? feed.Plate(from, middle - t.PlateWide / 2, plate, middle + t.PlateWide / 2, t.Size, t.Signs) : null);
        }
    }

    /// <summary>B: its works on show in deep bays: cooling fans on top, pump drums on one side, a bend of pipes round a valve on the other, fins under it.</summary>
    static void ThrusterOpen(Sheet s, float W, float H, float D)
    {
        const float depth = 0.16f;
        s.Trim = PLATE;
        var t = new Thrust(s);
        float frame = MathF.Max(0.185f, 0.1f + 0.02f * W), half = t.H - frame, end = 0.07f + 0.02f * W, wide = MathF.Pow(W, 0.45f), thick = 0.028f * MathF.Pow(W, 0.35f);
        var bays = Thrust.Split(end, t.Long - end, Math.Max(1, (int)MathF.Round(t.Long / 2)), 0.08f + 0.01f * W);
        var cells = Thrust.Split(-half, half, Math.Max(1, (int)MathF.Round(W / 2)), 0.07f);
        NozzleSide top = t.Side("+y", "its cooling fans"), bottom = t.Side("-y", "cooling fins"), pumps = t.Side("-x", "its pump drums"), pipes = t.Side("+x", "its pipes and their valve");
        for (int i = 0; i < bays.Length; i++)
        {
            var (a, b) = bays[i];
            NozzleSide.Bay under = bottom.Cut(a, -half, b, half, depth);
            under.Fins(false, a + Off, -half + Off, b - Off, half - Off, 0.14f * wide, depth - 0.03f, thick, MID,
                i == 0 ? under.Plate(a + Off, -t.PlateWide / 2, a + Off + t.PlateLong, t.PlateWide / 2, t.Size, t.Signs) : null);
            for (int j = 0; j < cells.Length; j++)
            {
                var (c, d) = cells[j];
                // Its signs at the mount end: both on the one column, or one on each.
                string[] signs = i > 0 ? Array.Empty<string>() : cells.Length == 1 ? t.Signs : t.Signs.Skip(j).Take(1).ToArray();
                float mid = (c + d) / 2, from = a;
                float Head(NozzleSide.Bay bay) => signs.Length == 0 ? a : bay.Plate(a + Off, c + Off, a + Off + t.PlateLong, d - Off, t.Size, signs).A1 + Off;

                NozzleSide.Bay fan = top.Cut(a, c, b, d, depth);
                from = Head(fan);
                float run = b - from, across = d - c;
                int fans = Math.Max(1, (int)MathF.Round(MathF.Max(run / across, across / run)));
                for (int k = 0; k < fans; k++)
                {
                    bool aside = across > run;
                    float r = MathF.Min(aside ? MathF.Min(run, across / fans) : MathF.Min(across, run / fans), 4f) * 0.46f;
                    float x = aside ? (from + b) / 2 : from + run * (k + 0.5f) / fans, y = aside ? c + across * (k + 0.5f) / fans : mid;
                    fan.Spokes(x, y, r * 0.2f, r * 0.84f, 7, r * 0.12f, r * 0.4f, depth * 0.5f, MID).Ring(x, y, r * 0.84f, r, depth - 0.025f, PLATE).Disc(x, y, r * 0.22f, depth - 0.05f, FLAME);
                }

                NozzleSide.Bay drums = pumps.Cut(a, c, b, d, depth);
                from = Head(drums);
                float drum = MathF.Min(0.135f, across * 0.2f);
                foreach (float z in new[] { 0.27f, 0.73f })
                    drums.Rod(true, c + across * z, depth, drum, from + 0.03f, b - 0.04f, z < 0.5f ? LT : PIPE, from + 0.1f, b - 0.11f);
                drums.Rod(false, (from + b) / 2, 0.05f, 0.026f, c + across * 0.3f, c + across * 0.7f, FLAME);

                NozzleSide.Bay bend = pipes.Cut(a, c, b, d, depth);
                from = Head(bend);
                float turn = from + (b - from) * 0.5f, low = c + across * 0.22f, on = c + across * 0.45f, valve = MathF.Min(0.085f, (b - from) * 0.2f);
                bend.Rod(true, low, 0.06f, 0.045f, from, b, PIPE, from + 0.08f, b - 0.08f)
                    .Rod(true, on, 0.055f, 0.036f, from, turn + 0.036f, LT).Rod(false, turn, 0.055f, 0.036f, on, d, LT)
                    .Disc(turn, (on + d) / 2, valve * 0.85f, depth - 0.03f, MID, 8).Ring(turn, (on + d) / 2, valve * 0.72f, valve, depth - 0.014f, FLAME);
                if (b - turn > valve + 0.12f) bend.Pad(turn + valve + 0.03f, on + 0.036f + Off, b - Off, d - Off, depth - 0.04f, PLATE);
            }
        }
    }

    /// <summary>C: thick sloped plates bolted over a hot core, hot slots between them, hazard stripes by the exhaust.</summary>
    static void ThrusterPlated(Sheet s, float W, float H, float D)
    {
        const float depth = 0.09f, slot = 0.036f;
        var t = new Thrust(s);
        float half = t.H - 0.115f, from = 0.115f, to = t.Long - 0.155f, first = MathF.Max(t.Size + 0.15f, (to - from) / Math.Max(2, MathF.Round(t.Long) + 1));
        int rest = Math.Max(1, (int)MathF.Round((to - from - first) / MathF.Max(0.3f, first)));
        var rows = new[] { (A: from, B: from + first - slot) }.Concat(Thrust.Split(from + first, to, rest, slot).Select(r => (r.A, r.B))).ToArray();
        var cells = Thrust.Split(-half, half, Math.Max(1, (int)MathF.Round(W / 2)), slot);
        foreach (string face in new[] { "+y", "-y", "-x", "+x" })
        {
            NozzleSide side = t.Side(face, face switch { "+y" => "sloped plates, its heat marks", "-y" => "sloped plates, its drains", "-x" => "sloped plates, its vents", _ => "sloped plates, its test port" });
            NozzleSide.Bay core = side.Cut(from, -half, to, half, depth, HOT);
            for (int i = 0; i < rows.Length; i++)
                for (int j = 0; j < cells.Length; j++)
                {
                    var ((a, b), (c, d)) = (rows[i], cells[j]);
                    core.Armour(a, c, b, d, face == "+y" && i % 2 == 0 ? MID : PLATE);
                    const float plate = depth - Sheet.StandOff;
                    float x = (a + b) / 2, y = (c + d) / 2;
                    if (i == 0) core.Label(x, y, plate, t.Size, face == "+y" ? MID : PLATE, cells.Length == 1 ? t.Signs : t.Signs.Skip(j).Take(1).ToArray());
                    bool last = i == rows.Length - 1;
                    if (face[1] == 'x') foreach (float at in new[] { c + 0.11f, d - 0.11f }) core.Bolt(x, at, 0.02f * MathF.Pow(W, 0.3f), plate + 0.005f);
                }
            var (p, q) = rows[^1];
            foreach (var (c, d) in cells)
            {
                float x = (p + q) / 2, y = (c + d) / 2;
                Works(side, core, face, p, q, c, d, x, y);
            }
            side.Hazard(t.Long - 0.125f, -t.H + 0.05f, t.Long - 0.035f, t.H - 0.05f, s.D - t.Long);
        }

        // What marks each side apart, on the plates nearest the exhaust.
        static void Works(NozzleSide side, NozzleSide.Bay core, string face, float p, float q, float c, float d, float x, float y)
        {
            const float top = depth - Sheet.StandOff, proud = top + 0.005f;
            float wide = MathF.Min(0.12f, (d - c) * 0.2f), inside = 0.06f;
            switch (face)
            {
                case "+y": core.Pad(x - 0.035f, c + 0.13f, x + 0.035f, d - 0.13f, proud, FLAME); break;
                case "-y": foreach (int k in new[] { -1, 1 }) core.Disc(x, y + k * (d - c) * 0.22f, 0.05f, proud, DK).Disc(x, y + k * (d - c) * 0.22f, 0.025f, proud + 0.001f, PIPE); break;
                case "-x": for (float a = p + inside; a < q - inside; a += 0.045f) core.Pad(a, y - wide, a + 0.02f, y + wide, proud, DK); break;
                default: core.Disc(x, y, 0.08f, proud, DK).Disc(x, y, 0.045f, proud + 0.001f, PIPE); break;
            }
        }
    }

    public sealed partial class Sheet
    {
        readonly BlockType _type;

        /// <summary>The colour of the body where it isn't the plain steel of the others: it takes the block's paint all the same.</summary>
        public uint Trim = ST;

        public IEnumerable<string> WarningSigns => _warnings;

        /// <summary>
        /// The body its data gives it (a thruster's, short of its nozzle), its edges cut (<see cref="Crimp"/>) where both faces at them are
        /// the block's own; how long it is, metres.
        /// </summary>
        public float Housing()
        {
            Part data = _type.Given.First(p => p.Style == PartStyle.Body);
            float length = (data.Max.Z - data.Min.Z) * D, z0 = D - length;
            Coat = true;
            Part body = Box(0, 0, z0, W, H, D, Trim);
            Coat = false;
            var points = new List<Vector3>();
            foreach (var (x, dx) in new[] { (0f, Crimp), (W, -Crimp) }) foreach (var (y, dy) in new[] { (0f, Crimp), (H, -Crimp) })
            {
                points.AddRange(new[] { Point(x + dx, y, z0), Point(x, y + dy, z0) });
                points.AddRange(new[] { Point(x, y + dy, D - Crimp), Point(x + dx, y, D - Crimp), Point(x + dx, y + dy, D) });
            }
            body.Shown = Geometry.ConvexHull(points);
            return length;
        }

        /// <summary>The nozzle its data and <see cref="DeviceDetail.Nozzle"/> give it, the same on every style.</summary>
        public void Nozzle()
        {
            Parts.AddRange(_type.Given.Where(p => p.Style != PartStyle.Body));
            Detail.AddRange(DeviceDetail.Nozzle(_type));
        }

        /// <summary>A bolt head on the body's nozzle end, <paramref name="high"/> off it, the body <paramref name="length"/> long: hidden with the nozzle's face.</summary>
        public void Stud(float x, float y, float r, float high, float length)
        {
            Fine = true;
            Part stud = Frustum(2, x, y, r, r, D - length - high, D - length, LT, 6);
            Fine = false;
            stud.Mount = FaceDir("-z");
            stud.Polygons.RemoveAll(p => Vector3.Dot(p.Normal, FaceDir("+z").Normal()) > 0.99f); // (its foot, on the body)
        }

        public sealed partial class Rec
        {
            /// <summary>A sign painted on the top of a piece <paramref name="h"/> high: its middle in the mouth's (u, v), its width in true metres.</summary>
            public Rec Label(string name, float u, float v, float h, float size, uint on)
            {
                _s.Signed(name, On(u, v, Top(h)), _ev, _d, size, on, _mount);
                return this;
            }
        }
    }
}
