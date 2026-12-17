using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The fabricators (F8b; owner, 17 Dec: "Can we have the fabricators as detailed as those healing booths, too?", "The fabricators need
/// not seal"; "make the styles represent different tiers, not styles"): self-contained factories, open to the room, nothing fed in or
/// handed out at them. Each tier is its own machine, drawn at its own size in true metres: the portable one a bench mill on a chest,
/// tier 1 a press, tier 2 a carousel of stations under a ring of spindles, tier 3 a robot cell round a turntable. Every side is its own
/// part of the machine. What moves moves while it makes something, and nothing on one glows: a light would say it works when it doesn't.
/// </summary>
public static partial class Looks
{
    public sealed partial class Sheet
    {
        /// <summary>A round bar between two sheet points, any way it lies, r0 at the first and r1 at the second.</summary>
        public Part Strut(Vector3 a, Vector3 b, float r0, float r1, uint col, int n = 16)
        {
            Vector3 d = Vector3.Normalize(b - a), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(d, u);
            return Hull(col, Enumerable.Range(0, n).SelectMany(i =>
            {
                Vector3 o = u * MathF.Cos(MathF.Tau * i / n) + v * MathF.Sin(MathF.Tau * i / n);
                return new[] { a + o * r0, b + o * r1 };
            }).ToArray());
        }

        /// <summary>
        /// A jointed arm: from its foot (a turret along <paramref name="up"/>) over its shoulder and elbow to its wrist, a tool there
        /// reaching the tip. Its joints turn about the line square to the bend, a drum each, its links flat-sided between them.
        /// </summary>
        public void RobotArm(Vector3 foot, Vector3 up, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 tip, float r, bool grips)
        {
            Vector3 hinge = Vector3.Normalize(Vector3.Cross(elbow - shoulder, wrist - elbow));
            Vector3 fore = Vector3.Normalize(wrist - elbow);
            Strut(foot, shoulder - up * r * 0.6f, r * 1.6f, r * 1.3f, YEL, 20);                            // the turret, through its ring
            Link3(shoulder, elbow, hinge, r * 1.05f, r * 0.8f, r * 1.2f, YEL);
            bool fine = Fine;
            Fine = true;
            Strut(elbow + fore * r * 0.6f, wrist, r * 0.72f, r * 0.5f, YEL);
            Strut(foot, foot + up * r * 0.7f, r * 2f, r * 2f, DK, 20);                                    // the bolted ring
            foreach (float k in new[] { -1f, 1f }) Link3(shoulder - up * r * 1.2f + hinge * k * r * 1.05f, shoulder + hinge * k * r * 1.05f, hinge, r * 1.1f, r * 1.1f, r * 0.45f, DK); // its cheeks
            Strut(shoulder - hinge * r * 1.6f, shoulder + hinge * r * 1.6f, r * 0.75f, r * 0.75f, LT);
            Strut(elbow - hinge * r * 1.25f, elbow + hinge * r * 1.25f, r * 0.85f, r * 0.85f, DK);
            Strut(elbow - hinge * r * 1.45f, elbow + hinge * r * 1.45f, r * 0.45f, r * 0.45f, LT);
            Strut(elbow - fore * r * 1.7f, elbow + fore * r * 1.2f, r * 0.72f, r * 0.72f, MID);              // the wrist's motors, behind the elbow
            Strut(wrist - hinge * r * 0.75f, wrist + hinge * r * 0.75f, r * 0.58f, r * 0.58f, DK);
            Vector3 d = Vector3.Normalize(tip - wrist), across = Vector3.Normalize(Vector3.Cross(d, hinge));
            float reach = Vector3.Distance(tip, wrist);
            Strut(wrist + d * r * 0.3f, wrist + d * reach * 0.45f, r * 0.5f, r * 0.5f, LT);
            if (!grips)
            {
                Strut(wrist + d * reach * 0.45f, wrist + d * reach * 0.8f, r * 0.42f, r * 0.2f, DK);          // a welder's nozzle
                Strut(wrist + d * reach * 0.8f, tip, r * 0.1f, r * 0.06f, LT, 8);
                Fine = fine;
                return;
            }
            Link3(wrist + d * reach * 0.5f - across * r * 0.7f, wrist + d * reach * 0.5f + across * r * 0.7f, hinge, r * 0.2f, r * 0.2f, r * 0.8f, DK);
            foreach (float k in new[] { -1f, 1f })
            {
                Vector3 knuckle = wrist + d * reach * 0.55f + across * k * r * 0.75f, nail = wrist + d * reach * 0.8f + across * k * r * 0.7f;
                Link3(knuckle, nail, hinge, r * 0.16f, r * 0.14f, r * 0.5f, LT);
                Link3(nail, tip + across * k * r * 0.22f, hinge, r * 0.14f, r * 0.07f, r * 0.5f, LT);
            }
            Fine = fine;
        }

        /// <summary>A flat link between two points: round-ended, r0 at the first and r1 at the second, <paramref name="wide"/> through along <paramref name="hinge"/>.</summary>
        public Part Link3(Vector3 a, Vector3 b, Vector3 hinge, float r0, float r1, float wide, uint col)
        {
            Vector3 u = Vector3.Normalize(b - a), v = Vector3.Normalize(Vector3.Cross(hinge, u));
            return Hull(col, new[] { (a, r0), (b, r1) }.SelectMany(e => Enumerable.Range(0, 12).SelectMany(i => new[] { -0.5f, 0.5f }.Select(k =>
                e.Item1 + (u * MathF.Cos(MathF.Tau * (i + 0.5f) / 12) + v * MathF.Sin(MathF.Tau * (i + 0.5f) / 12)) * e.Item2 + hinge * k * wide))).ToArray());
        }

        /// <summary>Fine pieces: what is drawn in it never collides or counts as a part of its own.</summary>
        public void Finely(Action draw)
        {
            Fine = true;
            draw();
            Fine = false;
        }
    }

    /// <summary>The underside every fabricator stands on: a tray with its cross beams and its levelling feet, its corners cut as the base's are.</summary>
    static void Underside(Sheet s, string shows, float corner)
    {
        float S = s.W, e = 0.1f * S, m = S / 2, k = S / 2, q = corner * S;
        var tray = s.Face("-y", shows).Cut(Octagon(e, e, S - e, S - e, MathF.Max(0.02f * S, q * 0.7f)), 0.07f * k);
        foreach (float u in new[] { 0.3f, 0.7f }) tray.Pad(u * S - 0.03f * S, e, u * S + 0.03f * S, S - e, 0.035f * k, MID);
        tray.Pad(e, m - 0.03f * S, S - e, m + 0.03f * S, 0.03f * k, MID);
        foreach (float u in new[] { 0.2f, 0.8f }) foreach (float v in new[] { 0.2f, 0.8f }) tray.Disc(u * S, v * S, 0.05f * S, 0.045f * k, MID).Disc(u * S, v * S, 0.022f * S, 0.062f * k, MID, 6);
    }

    // ==================================================================== tier 3: the robot cell
    /// <summary>
    /// Four jointed arms round a turntable, a half-built engine on it: a plinth with the table's drive in it, a cabinet up its back, a head
    /// on two front posts. The engine turns under the arms, and the one hung from the head rides to and fro on its rail.
    /// </summary>
    static void FabCell(Sheet s, float W, float H, float D)
    {
        float S = W;
        float b = 0.225f * S, hd = 0.14f * S, top = S - hd, c = 0.2f * S, cx = 0.5f * S, cz = 0.59f * S, k = S / 2; // k: what is deep or thick at T1's size, at this one's
        Underside(s, "levelling feet, cross beams", 0);

        // The plinth: the table's gearing in its front, its brake on the left, the oil cooler on the right.
        s.Box(0, 0, 0, S, b, S, ST);
        var gears = s.On("+z", "arms round a turntable").Cut(0.14f * S, 0.1f, 0.86f * S, b - 0.1f, 0.16f * k, HW);
        float gv = b / 2, gr = b / 2 - 0.1f;
        gears.Rod(true, gv, 0.075f * k, 0.03f * k, 0.14f * S, 0.86f * S, LT);
        foreach (float u in new[] { 0.22f, 0.78f }) gears.Pad(u * S - 0.05f * k, 0.1f, u * S + 0.05f * k, b - 0.1f, 0.12f * k, DK);
        gears.Finned(true, gv, 0.075f * k, 0.05f * k, 0.068f * k, cx - 0.16f * S, cx + 0.16f * S, 13, 0.011f * S, LT);       // the worm
        foreach (float u in new[] { 0.29f, 0.71f }) gears.Rod(true, gv, 0.075f * k, 0.06f * k, u * S - 0.03f * S, u * S + 0.02f * S, DK);
        for (int i = 0; i < 10; i++) gears.Disc((0.36f + 0.28f * i / 9) * S, 0.1f + 0.14f * (b - 0.2f), 0.012f * S, 0.03f * k, LT, 6);
        var brake = s.On("-x", "the table's drive and brake").Cut(0.12f * S, 0.09f, 0.88f * S, b - 0.09f, 0.16f * k, HW);
        float br = b / 2 - 0.165f;
        brake.Gear(0.3f * S, b / 2, br, 0.025f * k, 16, 0.06f * k).Disc(0.3f * S, b / 2, br * 0.4f, 0.1f * k, LT).Bolts(0.3f * S, b / 2, br * 0.66f, 6, 0.016f * k, 0.075f * k);
        brake.Belt(0, 0.022f * k, 0.12f * k, DK, (0.3f * S, b / 2, br * 0.28f), (0.62f * S, b / 2, br * 0.5f)).Disc(0.62f * S, b / 2, br * 0.5f + 0.01f, 0.1f * k, MID).Disc(0.62f * S, b / 2, 0.03f * k, 0.14f * k, LT, 6);
        brake.Pad(0.74f * S, 0.09f + 0.14f * (b - 0.18f), 0.85f * S, b - 0.09f - 0.14f * (b - 0.18f), 0.11f * k, MID);
        var cooler = s.On("+x", "the oil cooler and its tank").Cut(0.12f * S, 0.09f, 0.88f * S, b - 0.09f, 0.14f * k, HW);
        for (int i = 0; i < 30; i++) { float u = 0.14f * S + i * (0.5f * S) / 30; cooler.Pad(u, 0.12f, u + 0.008f * S, b - 0.12f, 0.1f * k, LT); }
        cooler.Tank(true, b / 2, 0.08f * k, 0.062f * k, 0.68f * S, 0.86f * S, MID);
        var drain = s.On("-z").Cut(0.12f * S, 0.1f, 0.88f * S, b - 0.1f, 0.13f * k, HW);                     // the table's pump behind: motor, lines, filter
        drain.Finned(true, b / 2, 0.065f * k, 0.04f * k, 0.05f * k, 0.18f * S, 0.4f * S, 12, 0.009f * S, MID).Rod(true, b / 2, 0.066f * k, 0.02f * k, 0.4f * S, 0.5f * S, LT).Pad(0.47f * S, 0.14f, 0.6f * S, b - 0.14f, 0.1f * k, DK)
            .Rod(true, 0.1f + 0.25f * (b - 0.2f), 0.06f * k, 0.018f * k, 0.6f * S, 0.88f * S, LT).Rod(true, 0.1f + 0.75f * (b - 0.2f), 0.06f * k, 0.018f * k, 0.6f * S, 0.88f * S, LT).Pad(0.7f * S, 0.1f, 0.78f * S, b - 0.1f, 0.095f * k, MID);

        // The table, its jaws and the engine being built on it: what isn't round on them turns.
        float table = 0.25f * S, t0 = b + 0.05f * S, t1 = b + 0.085f * S;
        s.Frustum(1, cx, cz, table * 1.08f, table * 1.08f, b, t0, DK, 32);
        s.Frustum(1, cx, cz, table, table, t0, t1, LT, 32);
        float core = 0.1f * S;
        var turn = PartMotion.Spin(s.Point(cx, 0, cz), s.Axis(1), 0.5f);
        s.Moving = turn;
        s.Finely(() => { for (int i = 0; i < 12; i++) { float a = MathF.Tau * i / 12; s.Frustum(1, cx + table * 0.88f * MathF.Cos(a), cz + table * 0.88f * MathF.Sin(a), 0.014f * S, 0.014f * S, t1, t1 + 0.008f * S, DK, 8); } });
        s.Fine = true;
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.Tau * i / 3 + MathF.PI / 2, x = MathF.Cos(a), z = MathF.Sin(a);
            Vector3 At(float r, float side, float y) => new(cx + x * r - z * side, y, cz + z * r + x * side);
            float j = 0.03f * S;
            s.Hull(DK, At(core, -j, t1), At(core, j, t1), At(table * 0.8f, -j, t1), At(table * 0.8f, j, t1), At(core, -j, t1 + 0.09f * S), At(core, j, t1 + 0.09f * S), At(core + 0.05f * S, -j, t1 + 0.09f * S), At(core + 0.05f * S, j, t1 + 0.09f * S));
        }
        s.Fine = false;
        s.Moving = null;
        float w0 = t1, w1 = w0 + 0.14f * S, w2 = w1 + 0.08f * S, w3 = w2 + 0.07f * S;
        s.Frustum(1, cx, cz, core, core, w0, w1, WHT, 24);
        s.Frustum(1, cx, cz, core * 0.72f, core * 0.5f, w1, w2, LT, 24);
        s.Frustum(1, cx, cz, core * 0.24f, core * 0.24f, w2, w3, MID, 16);
        s.Moving = turn;
        s.Finely(() =>
        {
            for (int i = 0; i < 4; i++) s.Frustum(1, cx, cz, core * 1.08f, core * 1.08f, w0 + (0.1f + 0.008f * i) * S, w0 + (0.104f + 0.008f * i) * S, MID, 24);
            for (int i = 0; i < 10; i++) // its vanes, still open to view
            {
                float a = MathF.Tau * i / 10, x = MathF.Cos(a), z = MathF.Sin(a), h = 0.005f * S;
                Vector3 V(float r, float side, float y) => new(cx + x * r - z * side, y, cz + z * r + x * side);
                s.Hull(LT, V(core * 0.5f, -h, w1 - 0.002f * S), V(core * 0.5f, h, w1 - 0.002f * S), V(core * 0.97f, -h, w1 - 0.002f * S), V(core * 0.97f, h, w1 - 0.002f * S), V(core * 0.4f, -h, w2 - 0.01f * S), V(core * 0.4f, h, w2 - 0.01f * S), V(core * 0.86f, -h, w2 - 0.03f * S), V(core * 0.86f, h, w2 - 0.03f * S));
            }
        });
        s.Moving = null;

        // The cabinet up the back: tools on their rack inside, the fans and the mains behind, the tool wheel left, valves right.
        float cab = 0.05f * S;
        s.Box(cab, b, 0, S - cab, top, c, ST);
        float ch = top - b, cw = S - 2 * cab;
        var rack = s.On("+z").Cut(0.06f * S, 0.1f * ch, cw - 0.06f * S, 0.9f * ch, 0.09f * k, HW);
        for (int row = 0; row < 4; row++)
        {
            float v = (0.2f + 0.175f * row) * ch;
            rack.Pad(0.08f * S, v, cw - 0.08f * S, v + 0.035f * k, 0.06f * k, MID);
            const int n = 9;
            for (int i = 0; i < n; i++)
            {
                float u = 0.12f * S + i * (cw - 0.24f * S) / (n - 1), long_ = new[] { 0.11f, 0.15f, 0.08f, 0.13f }[(i + row) % 4] * 1.5f;
                rack.Rod(false, u, 0.045f * k, 0.024f * k, v + 0.035f * k, v + 0.08f * k, DK).Rod(false, u, 0.045f * k, 0.015f * k, v - long_, v, LT, 0.008f * k);
            }
        }
        var rear = s.On("-z", "cooling fans, the mains trunk");
        float fr = MathF.Min(0.15f * S, 0.2f * ch);
        for (int i = 0; i < 2; i++)
        {
            float v = (0.27f + 0.46f * i) * ch, u = 0.3f * cw;
            rear.Hole(u, v, fr, 0.12f * k, HW).Ring(u, v, fr * 0.87f, fr * 0.94f, 0.1f * k, MID).Spokes(u, v, 0.02f, fr * 0.9f, 7, 0.03f * S, 0.07f * S, 0.05f * k, 0.3f * i, LT).Disc(u, v, fr * 0.26f, 0.08f * k, DK);
        }
        var mains = rear.Cut(0.62f * cw, 0.08f * ch, 0.92f * cw, 0.92f * ch, 0.11f * k, HW);
        foreach (float u in new[] { 0.69f, 0.77f, 0.85f }) mains.Rod(false, u * cw, 0.055f * k, 0.026f * k, 0.08f * ch, 0.92f * ch, LT);
        for (int i = 0; i < 5; i++) { float v = (0.2f + 0.15f * i) * ch; mains.Pad(0.64f * cw, v - 0.02f * k, 0.9f * cw, v + 0.02f * k, 0.1f * k, DK); }
        var wheel = s.On("-x").Cut(0.12f * c, 0.14f * ch, 0.88f * c, 0.86f * ch, 0.09f * k, HW);
        for (int i = 0; i < 8; i++)
        {
            float v = (0.2f + 0.6f * (i + 0.5f) / 8) * ch;
            wheel.Ring(0.5f * c, v, 0.1f * c, 0.2f * c, 0.06f * k, LT).Bar(0.2f * c, v, 0.3f * c, v, 0.03f * k, 0.03f * k, 0.04f * k, MID);
        }
        var valves = s.On("+x").Cut(0.12f * c, 0.14f * ch, 0.88f * c, 0.86f * ch, 0.12f * k, HW);
        valves.Rod(false, 0.32f * c, 0.07f * k, 0.022f * k, 0.14f * ch, 0.86f * ch, LT).Rod(false, 0.68f * c, 0.07f * k, 0.022f * k, 0.14f * ch, 0.86f * ch, LT);
        for (int i = 0; i < 4; i++)
        {
            float v = (0.26f + 0.5f * i / 3) * ch;
            valves.Pad(0.22f * c, v - 0.04f * k, 0.78f * c, v + 0.04f * k, 0.08f * k, MID).Ring(0.5f * c, v, 0.035f * k, 0.05f * k, 0.11f * k).Spokes(0.5f * c, v, 0.005f, 0.04f * k, 3, 0.012f * k, 0.012f * k, 0.1f * k);
        }

        // The head on its two posts: the rail the hung arm rides, its work lamps, the cable chain in its front, the hoist on top.
        const float cut = 0.14f;
        s.Coat = true;
        s.Raised(top, S, ST, (0, 0), (S, 0), (S, (1 - cut) * S), ((1 - cut) * S, S), (cut * S, S), (0, (1 - cut) * S));
        s.Coat = false;
        s.Plane(0, top, 0, S, S, S);
        var chain = s.On("+z").Cut(0.2f * S, 0.2f * hd, 0.8f * S, 0.8f * hd, 0.1f * k, HW);
        const int links = 18;
        for (int i = 0; i < links; i++) { float u = 0.22f * S + i * 0.54f * S / links; chain.Pad(u, 0.3f * hd, u + 0.4f * S / links, 0.7f * hd, (i % 2 == 0 ? 0.07f : 0.05f) * k, i % 2 == 0 ? LT : MID); }
        var breakers = s.On("-x").Cut(0.14f * S, 0.2f * hd, 0.76f * S, 0.8f * hd, 0.08f * k, HW);            // the head's sides: breakers left, the arms' air lines right
        for (int i = 0; i < 8; i++) { float u = (0.18f + 0.52f * i / 7) * S; breakers.Pad(u - 0.02f * S, 0.28f * hd, u + 0.02f * S, 0.72f * hd, 0.045f * k, MID).Pad(u - 0.008f * S, 0.5f * hd, u + 0.008f * S, 0.64f * hd, 0.068f * k, LT); }
        var air = s.On("+x").Cut(0.24f * S, 0.2f * hd, 0.86f * S, 0.8f * hd, 0.08f * k, HW);
        foreach (float v in new[] { 0.36f, 0.64f }) air.Rod(true, v * hd, 0.045f * k, 0.026f * k, 0.24f * S, 0.86f * S, LT);
        foreach (float u in new[] { 0.36f, 0.55f, 0.74f }) air.Pad((u - 0.022f) * S, 0.24f * hd, (u + 0.022f) * S, 0.76f * hd, 0.07f * k, DK);
        var hoist = s.On("+y", "the head's hoist and its fan").Cut(0.14f * S, 0.2f * S, 0.86f * S, 0.8f * S, 0.12f * k, HW);
        hoist.Finned(true, 0.36f * S, 0.055f * k, 0.032f * k, 0.045f * k, 0.24f * S, 0.62f * S, 14, 0.4f * S / 28, LT).Pad(0.19f * S, 0.28f * S, 0.24f * S, 0.44f * S, 0.1f * k).Pad(0.62f * S, 0.28f * S, 0.72f * S, 0.44f * S, 0.1f * k);
        hoist.Ring(0.36f * S, 0.64f * S, 0.1f * S, 0.12f * S, 0.1f * k, MID).Spokes(0.36f * S, 0.64f * S, 0.02f, 0.1f * S, 8, 0.02f * S, 0.045f * S, 0.05f * k, 0, LT).Disc(0.36f * S, 0.64f * S, 0.03f * S, 0.08f * k);
        for (int i = 0; i < 6; i++) hoist.Pad(0.58f * S, (0.54f + 0.035f * i) * S, 0.8f * S, (0.554f + 0.035f * i) * S, 0.06f * k, MID);
        foreach (float x in new[] { 0.055f, 0.945f })
        {
            float pz = 0.83f * S, r = 0.03f * S + 0.01f;
            s.Frustum(1, x * S, pz, r, r, b, top, LT, 16);
            s.Finely(() => { s.Frustum(1, x * S, pz, r * 1.35f, r * 1.35f, b, b + 0.04f * S, DK, 16); s.Frustum(1, x * S, pz, r * 1.35f, r * 1.35f, top - 0.04f * S, top, DK, 16); });
        }
        s.Finely(() =>
        {
            foreach (float z in new[] { 0.42f, 0.56f }) s.Box(0.1f * S, top - 0.03f * S, z * S - 0.015f * S, 0.9f * S, top, z * S + 0.015f * S, LT);
            s.Box(0.2f * S, top - 0.035f * S, 0.76f * S, 0.8f * S, top, 0.82f * S, DK);                  // the lamp bar
            for (int i = 0; i < 4; i++) s.Box((0.23f + 0.14f * i) * S, top - 0.045f * S, 0.77f * S, (0.33f + 0.14f * i) * S, top - 0.035f * S, 0.81f * S, WHT);
        });

        // The arms.
        float ar = 0.032f * S + 0.012f;
        Vector3 P(float x, float y, float z) => new(x * S, y, z * S);
        float U(float f) => b + f * (top - b);
        s.RobotArm(P(0.17f, b, 0.5f), Vector3.UnitY, P(0.17f, b + 4f * ar, 0.5f), P(0.13f, U(0.66f), 0.42f), P(0.28f, w1 + 0.1f * S, 0.54f), new Vector3(cx - core * 1.1f, w0 + 0.115f * S, cz), ar, grips: false);
        s.Moving = PartMotion.Slide(s.Vector(0.03f * S, 0, 0), 0.8f, -MathF.PI / 2);                        // the hung arm, its carriage riding the rail
        s.Box(0.74f * S, top - 0.06f * S, 0.445f * S, 0.84f * S, top, 0.535f * S, DK);
        s.Finely(() => s.Box(0.72f * S, top - 0.05f * S, 0.39f * S, 0.86f * S, top - 0.03f * S, 0.59f * S, DK)); // (its shoe)
        s.RobotArm(P(0.79f, top - 0.06f * S, 0.49f), -Vector3.UnitY, P(0.79f, top - 0.06f * S - 4f * ar, 0.49f), P(0.83f, U(0.42f), 0.42f), P(0.71f, w2 + 0.07f * S, 0.52f), new Vector3(cx + core * 1.06f + 0.03f * S, w1 + 0.03f * S, cz - 0.01f * S), ar, grips: false);
        s.Hose(0.016f * k, WHT, 0.08f, (0.86f * S, top - 0.045f * S, 0.49f * S), (0.9f * S, top - 0.045f * S, 0.49f * S), (0.9f * S, U(0.62f), 0.49f * S), (0.79f * S + 1.5f * ar, top - 0.06f * S - 4f * ar, 0.49f * S));
        s.Moving = null;
        s.RobotArm(P(0.5f, U(0.8f), 0.2f), Vector3.UnitZ, new Vector3(cx, U(0.8f), c + 4f * ar), P(0.5f, U(0.9f), 0.45f), P(0.5f, w3 + 0.14f * S, 0.55f), new Vector3(cx, w3 + 0.006f * S, cz), ar, grips: false);
        s.RobotArm(P(0.83f, b, 0.8f), Vector3.UnitY, P(0.83f, b + 4f * ar, 0.8f), P(0.89f, U(0.42f), 0.86f), P(0.72f, w1 + 0.02f * S, 0.72f), new Vector3(cx + core * 0.78f, w0 + 0.115f * S, cz + core * 0.78f), ar, grips: false);
        s.Hose(0.016f * k, WHT, 0.05f, (0.17f * S, b + 0.03f * k, c), (0.17f * S, b + 0.03f * k, 0.5f * S - 2f * ar)); // the deck arm's line, from the cabinet's foot
    }

    // ==================================================================== tier 1: the press
    /// <summary>
    /// A heavy bed and a crown on four polished columns, a ram between them driven down on a die, the part under it held in its heating
    /// coil. Open on all four sides. At work the ram comes down to the part and back up, the pump's flywheel turning; it rests raised.
    /// </summary>
    static void FabPress(Sheet s, float W, float H, float D)
    {
        float S = W;
        float bh = 0.26f * S, ch = 0.24f * S, cb = S - ch, m = S / 2, col = 0.15f * S, cr = 0.05f * S, k = S / 2;
        Underside(s, "levelling feet, cross beams", 0.08f);

        // The bed: the bolster's screw jacks in its front, its flywheel on the left, the oil tank's end on the right, the transformer behind.
        const float chamfer = 0.08f;
        s.Coat = true;
        s.Raised(0, bh, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, 0, 0, S, bh, S);
        var jacks = s.On("+z", "a ram over a die on four columns").Cut(0.16f * S, 0.2f * bh, 0.84f * S, 0.8f * bh, 0.14f * k);
        float jv = 0.5f * bh;
        jacks.Rod(true, jv, 0.08f * k, 0.025f * k, 0.16f * S, 0.84f * S, LT);
        for (int i = 0; i < 3; i++)
        {
            float u = (0.24f + 0.26f * i) * S;
            jacks.Pad(u - 0.06f * S, 0.2f * bh, u + 0.06f * S, 0.8f * bh, 0.05f * k, MID).Finned(false, u, 0.08f * k, 0.03f * k, 0.042f * k, 0.2f * bh, 0.8f * bh, 5, 0.009f * S, LT).Pad(u - 0.036f * S, jv - 0.12f * bh, u + 0.036f * S, jv + 0.12f * bh, 0.125f * k, DK);
        }
        float fw = 0.37f * bh;
        var fly = s.On("-x", "the pump's flywheel").Cut(0.14f * S, 0.1f * bh, 0.86f * S, 0.9f * bh, 0.15f * k);
        fly.Disc(0.34f * S, 0.5f * bh, fw * 0.95f, 0.05f * k, MID).Ring(0.34f * S, 0.5f * bh, fw * 0.74f, fw * 0.95f, 0.12f * k, LT);
        s.Moving = PartMotion.Spin(s.Point(0, 0.5f * bh, 0.34f * S), s.Axis(0), 3f);
        fly.Spokes(0.34f * S, 0.5f * bh, 0.02f, fw * 0.8f, 5, 0.03f * S, 0.022f * S, 0.1f * k, 0.2f, LT);
        s.Moving = null;
        fly.Disc(0.34f * S, 0.5f * bh, fw * 0.2f, 0.13f * k);
        fly.Belt(0, 0.018f * k, 0.075f * k, DK, (0.34f * S, 0.5f * bh, fw * 0.5f), (0.7f * S, 0.5f * bh, fw * 0.35f)).Disc(0.7f * S, 0.5f * bh, fw * 0.35f + 0.006f, 0.07f * k, MID).Disc(0.7f * S, 0.5f * bh, 0.03f * k, 0.11f * k, LT, 6);
        var oil = s.On("+x", "gas bottles that drive the ram").Cut(0.14f * S, 0.14f * bh, 0.86f * S, 0.86f * bh, 0.14f * k);
        oil.Tank(true, 0.5f * bh, 0.07f * k, MathF.Min(0.062f * k, 0.3f * bh), 0.18f * S, 0.56f * S, MID).Pad(0.25f * S, 0.2f * bh, 0.28f * S, 0.8f * bh, 0.06f * k).Pad(0.46f * S, 0.2f * bh, 0.49f * S, 0.8f * bh, 0.06f * k)
            .Pad(0.62f * S, 0.24f * bh, 0.82f * S, 0.76f * bh, 0.06f * k, MID).Disc(0.72f * S, 0.5f * bh, 0.22f * bh, 0.09f * k, WHT).Ring(0.72f * S, 0.5f * bh, 0.22f * bh, 0.27f * bh, 0.11f * k);
        var fins = s.On("-z", "the heating coil's transformer").Cut(0.14f * S, 0.12f * bh, 0.86f * S, 0.88f * bh, 0.12f * k);
        for (int i = 0; i < 20; i++) { float u = 0.16f * S + i * 0.034f * S; fins.Pad(u, 0.16f * bh, u + 0.009f * S, 0.84f * bh, 0.1f * k, LT); }

        // The columns, nutted over the bed and under the crown. The ram, its sleeves on them, drawn halfway and at rest at its highest.
        var stroke = PartMotion.Slide(s.Vector(0, 0.03f * S, 0), 2.5f, MathF.PI / 2);
        float ram0 = bh + 0.285f * S, ram1 = ram0 + 0.075f * S;
        foreach (float x in new[] { col, S - col })
            foreach (float z in new[] { col, S - col })
            {
                s.Frustum(1, x, z, cr, cr, bh, cb, LT, 24);
                s.Finely(() =>
                {
                    s.Frustum(1, x, z, cr * 1.7f, cr * 1.7f, bh, bh + 0.035f * S, DK, 6);
                    s.Frustum(1, x, z, cr * 1.7f, cr * 1.7f, cb - 0.035f * S, cb, DK, 6);
                    s.Moving = stroke;
                    foreach (var (y0, y1) in new[] { (ram0 - 0.035f * S, ram0), (ram1, ram1 + 0.045f * S) }) s.Frustum(1, x, z, cr * 1.4f, cr * 1.4f, y0, y1, MID, 20);
                    s.Moving = null;
                });
            }
        s.Coat = true;
        s.Moving = stroke;
        s.Raised(ram0, ram1, ST, Octagon(0.075f * S, 0.075f * S, 0.925f * S, 0.925f * S, 0.05f * S));
        s.Coat = false;
        s.Finely(() =>
        {
            foreach (float v in new[] { 0.014f, 0.046f }) // its ribs: front, back and left, the bottles close on its right
            {
                float y0 = ram0 + v * S, y1 = y0 + 0.015f * S;
                s.Box(0.16f * S, y0, 0.925f * S, 0.84f * S, y1, 0.937f * S, YEL);
                s.Box(0.16f * S, y0, 0.063f * S, 0.84f * S, y1, 0.075f * S, YEL);
                s.Box(0.063f * S, y0, 0.16f * S, 0.075f * S, y1, 0.84f * S, YEL);
            }
        });
        s.Moving = null;

        // The die and the part on it, its heating coil round it, the punch over it.
        float d0 = bh + 0.04f * S, d1 = d0 + 0.05f * S, p1 = d1 + 0.04f * S;
        s.Box(0.27f * S, bh, 0.27f * S, 0.73f * S, d0, 0.73f * S, MID);
        s.Finely(() => { foreach (float x in new[] { 0.3f, 0.7f }) foreach (float z in new[] { 0.3f, 0.7f }) s.Frustum(1, x * S, z * S, 0.016f * S, 0.016f * S, d0, d0 + 0.016f * S, LT, 6); });
        s.Fine = true;
        s.Frustum(1, m, m, 0.15f * S, 0.13f * S, d0, d1, DK, 28);
        s.Frustum(1, m, m, 0.1f * S, 0.1f * S, d1, p1, WHT, 24);
        s.Frustum(1, m, m, 0.06f * S, 0.045f * S, p1, p1 + 0.035f * S, WHT, 24);
        s.Moving = stroke;
        s.Frustum(1, m, m, 0.09f * S, 0.15f * S, ram0 - 0.06f * S, ram0, DK, 28);
        s.Frustum(1, m, m, 0.055f * S, 0.055f * S, ram0 - 0.075f * S, ram0 - 0.06f * S, LT, 24);
        s.Moving = null;
        s.Fine = false;
        float hr = 0.011f * S, round = 0.155f * S;
        for (int coil = 0; coil < 2; coil++)
        {
            float y = d1 + (0.012f + 0.034f * coil) * S, side = coil == 0 ? -1 : 1;
            var loop = Enumerable.Range(0, 33).Select(i => { float a = -MathF.PI / 2 + side * (0.12f + (MathF.Tau - 0.24f) * i / 32); return (m + round * MathF.Cos(a), y, m + round * MathF.Sin(a)); }).ToList();
            (float X, float Y, float Z) a0 = loop[0], a1 = loop[^1];
            s.Hose(hr, LT, 0.01f, loop.Prepend((a0.X, y, 0.14f * S)).Append((a1.X, y, 0.14f * S)).ToArray());
        }

        // The coil's power post behind, on the bed, between the rear columns.
        s.Box(0.36f * S, bh, 0.03f * S, 0.64f * S, ram0 - 0.05f * S, 0.14f * S, ST);
        var post = s.On("-z").Cut(0.04f * S, 0.03f * S, 0.24f * S, 0.2f * S, 0.05f * k);
        foreach (float u in new[] { 0.08f, 0.14f, 0.2f }) post.Finned(false, u * S, 0.026f * k, 0.01f * k, 0.018f * k, 0.04f * S, 0.19f * S, 7, 0.011f * S, LT);

        // Bottles on the right, bed to crown; the valve block and its pipes on the left.
        for (int i = 0; i < 4; i++)
        {
            float z = (0.5f + (i - 1.5f) * 0.085f) * S, r = 0.032f * S, x = 0.962f * S;
            s.Frustum(1, x, z, r, r, bh, cb - 0.12f * S, MID, 20);
            s.Finely(() => { s.Frustum(1, x, z, r, r * 0.4f, cb - 0.12f * S, cb - 0.08f * S, MID, 20); s.Frustum(1, x, z, r * 0.35f, r * 0.35f, cb - 0.08f * S, cb, LT, 12); s.Frustum(1, x, z, r * 1.08f, r * 1.08f, bh + 0.08f * S, bh + 0.1f * S, DK, 20); });
        }
        s.Box(0.01f * S, bh, 0.33f * S, 0.055f * S, ram0 - 0.05f * S, 0.67f * S, DK);
        var block = s.On("-x").Cut(0.03f * S, 0.02f * S, 0.31f * S, 0.2f * S, 0.04f * k);
        for (int i = 0; i < 3; i++) block.Disc((0.08f + 0.09f * i) * S, 0.1f * S, 0.032f * S, 0.018f * k, MID).Disc((0.08f + 0.09f * i) * S, 0.1f * S, 0.016f * S, 0.033f * k, LT, 6);
        foreach (float z in new[] { 0.46f * S, 0.54f * S })
        {
            s.Hose(0.014f * S, LT, 0.04f * S, (0.032f * S, ram0 - 0.05f * S, z), (0.032f * S, cb, z));
        }

        // The crown and its cylinder, the rod out of it fixed to the ram and running on up inside it.
        s.Coat = true;
        s.Raised(cb, S, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, cb, 0, S, S, S);
        float bore = 0.12f * S, low = ram1 + 0.085f * S;
        s.Frustum(1, m, m, bore, bore, low, cb, ST, 24);
        s.Finely(() =>
        {
            s.Frustum(1, m, m, bore * 1.12f, bore * 1.12f, low - 0.025f * S, low + 0.02f * S, DK, 24);
            s.Frustum(1, m, m, bore * 1.12f, bore * 1.12f, cb - 0.03f * S, cb, DK, 24);
            s.Moving = stroke;
            s.Frustum(1, m, m, bore * 0.55f, bore * 0.55f, ram1, low + 0.035f * S, LT, 20);
            s.Frustum(1, m, m, bore * 0.85f, bore * 0.85f, ram1, ram1 + 0.02f * S, DK, 24);
            s.Moving = null;
        });
        var gauges = s.On("+z").Cut(0.2f * S, 0.2f * ch, 0.8f * S, 0.8f * ch, 0.08f * k);
        gauges.Rod(true, 0.3f * ch, 0.045f * k, 0.018f * k, 0.2f * S, 0.8f * S, LT);
        for (int i = 0; i < 3; i++)
        {
            float u = (0.28f + 0.22f * i) * S, r = 0.17f * ch, a = 0.6f + 1.1f * i;
            gauges.Disc(u, 0.54f * ch, r, 0.045f * k, WHT).Ring(u, 0.54f * ch, r, r * 1.25f, 0.065f * k).Bar(u, 0.54f * ch, u + 0.8f * r * MathF.Cos(a), 0.54f * ch + 0.8f * r * MathF.Sin(a), 0.014f * k, 0.01f * k, 0.056f * k).Rod(false, u, 0.045f * k, 0.012f * k, 0.3f * ch, 0.4f * ch, LT);
        }
        var starters = s.On("-x").Cut(0.16f * S, 0.18f * ch, 0.84f * S, 0.82f * ch, 0.08f * k);        // the crown's sides: the pumps' starters left, its lifting ribs right
        for (int i = 0; i < 3; i++) starters.Pad((0.2f + 0.21f * i) * S, 0.26f * ch, (0.38f + 0.21f * i) * S, 0.74f * ch, 0.045f * k, MID).Disc((0.25f + 0.21f * i) * S, 0.5f * ch, 0.02f * S, 0.068f * k, LT).Pad((0.3f + 0.21f * i) * S, 0.36f * ch, (0.35f + 0.21f * i) * S, 0.64f * ch, 0.06f * k, DK);
        var ribs = s.On("+x").Cut(0.16f * S, 0.18f * ch, 0.84f * S, 0.82f * ch, 0.09f * k);
        foreach (float u in new[] { 0.28f, 0.44f, 0.56f, 0.72f }) ribs.Pad((u - 0.014f) * S, 0.18f * ch, (u + 0.014f) * S, 0.82f * ch, 0.07f * k, MID);
        ribs.Rod(true, 0.5f * ch, 0.045f * k, 0.028f * k, 0.44f * S, 0.56f * S, LT);
        var bus = s.On("-z").Cut(0.2f * S, 0.2f * ch, 0.8f * S, 0.8f * ch, 0.09f * k);
        for (int i = 0; i < 3; i++) bus.Rod(true, (0.32f + 0.18f * i) * ch, 0.048f * k, 0.036f * k, 0.2f * S, 0.8f * S, LT);
        foreach (float u in new[] { 0.3f, 0.7f }) bus.Pad(u * S - 0.02f * S, 0.2f * ch, u * S + 0.02f * S, 0.8f * ch, 0.08f * k);
        var pumps = s.On("+y", "the cylinder's cap and its pump").Cut(0.14f * S, 0.14f * S, 0.86f * S, 0.86f * S, 0.1f * k);
        float cap = 0.14f * S;
        pumps.Disc(0.5f * S, 0.62f * S, cap, 0.035f * k, MID).Ring(0.5f * S, 0.62f * S, cap * 0.5f, cap * 0.74f, 0.07f * k, LT).Bolts(0.5f * S, 0.62f * S, cap * 0.87f, 8, cap * 0.09f, 0.05f * k).Disc(0.5f * S, 0.62f * S, cap * 0.2f, 0.085f * k, DK, 6);
        pumps.Finned(true, 0.29f * S, 0.06f * k, 0.036f * k, 0.05f * k, 0.2f * S, 0.5f * S, 12, 0.012f * S, MID).Rod(true, 0.29f * S, 0.06f * k, 0.02f * k, 0.5f * S, 0.64f * S, LT).Disc(0.72f * S, 0.29f * S, 0.08f * S, 0.06f * k, DK).Ring(0.72f * S, 0.29f * S, 0.03f * S, 0.055f * S, 0.085f * k, LT);
    }

    // ==================================================================== tier 2: the carousel
    /// <summary>
    /// A round table of six stations turning about a central column, a spindle over each, the parts on it one step further on from station
    /// to station: round from every side, its mast behind. The spindles come down as a station comes under them, and rise to let it by.
    /// </summary>
    static void FabCarousel(Sheet s, float W, float H, float D)
    {
        const int n = 6;
        const float round = 0.35f; // radians a second, the table's
        float S = W;
        float bh = 0.28f * S, m = S / 2, table = 0.42f * S, cy = 0.52f * S, w = S / 2; // the table's middle stands a little forward of the mast
        Underside(s, "levelling feet, cross beams", 0.2f);

        // The base: the table's ring gear in its front, the drive motor left, the manifold right.
        const float chamfer = 0.2f;
        s.Coat = true;
        s.Raised(0, bh, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, 0, 0, S, bh, S);
        float gr = 0.31f * bh;
        var train = s.On("+z", "stations round a column, spindles over them").Cut(0.23f * S, 0.08f * bh, 0.77f * S, 0.92f * bh, 0.14f * w);
        float g2 = 0.36f * S + gr * 1.66f + 0.012f * S;
        s.Moving = PartMotion.Spin(s.Point(0.36f * S, 0.5f * bh, 0), s.Axis(2), 1.2f);
        train.Gear(0.36f * S, 0.5f * bh, gr, 0.022f * S, 14, 0.06f * w, 0, LT).Bolts(0.36f * S, 0.5f * bh, gr * 0.72f, 6, 0.012f * S, 0.075f * w).Disc(0.36f * S, 0.5f * bh, gr * 0.22f, 0.12f * w, LT, 6);
        s.Moving = PartMotion.Spin(s.Point(g2, 0.5f * bh, 0), s.Axis(2), -1.2f * 14 / 9);
        train.Gear(g2, 0.5f * bh, gr * 0.62f, 0.022f * S, 9, 0.045f * w, 0.32f, MID).Disc(g2, 0.5f * bh, gr * 0.25f, 0.1f * w, LT, 6);
        s.Moving = null;
        train.Disc(0.36f * S, 0.5f * bh, gr * 0.5f, 0.09f * w, DK).Pad(0.71f * S, 0.2f * bh, 0.75f * S, 0.8f * bh, 0.1f * w, DK);
        var motor = s.On("-x", "the table's drive motor").Cut(0.23f * S, 0.12f * bh, 0.77f * S, 0.88f * bh, 0.15f * w);
        motor.Finned(true, 0.5f * bh, 0.08f * w, 0.045f * w, 0.055f * w, 0.3f * S, 0.56f * S, 12, 0.011f * S, MID).Rod(true, 0.5f * bh, 0.08f * w, 0.028f * w, 0.56f * S, 0.64f * S, LT).Pad(0.64f * S, 0.2f * bh, 0.74f * S, 0.8f * bh, 0.12f * w).Pad(0.25f * S, 0.3f * bh, 0.306f * S, 0.7f * bh, 0.1f * w);
        var taps = s.On("+x", "the air manifold").Cut(0.23f * S, 0.12f * bh, 0.77f * S, 0.88f * bh, 0.12f * w);
        taps.Rod(true, 0.32f * bh, 0.07f * w, 0.03f * w, 0.23f * S, 0.77f * S, LT);
        for (int i = 0; i < 5; i++)
        {
            float u = (0.28f + 0.11f * i) * S;
            taps.Rod(false, u, 0.07f * w, 0.016f * w, 0.32f * bh, 0.88f * bh, LT).Pad(u - 0.022f * S, 0.55f * bh, u + 0.022f * S, 0.72f * bh, 0.09f * w, MID);
        }

        var tank = s.On("-z").Cut(0.23f * S, 0.12f * bh, 0.77f * S, 0.88f * bh, 0.14f * w);                // behind, under the mast: the coolant tank and its filter
        tank.Tank(true, 0.5f * bh, 0.07f * w, 0.06f * w, 0.27f * S, 0.55f * S, MID).Pad(0.32f * S, 0.12f * bh, 0.345f * S, 0.88f * bh, 0.07f * w).Pad(0.475f * S, 0.12f * bh, 0.5f * S, 0.88f * bh, 0.07f * w).Rod(true, 0.5f * bh, 0.07f * w, 0.02f * w, 0.55f * S, 0.64f * S, LT)
            .Disc(0.68f * S, 0.5f * bh, 0.05f * S, 0.07f * w, DK).Ring(0.68f * S, 0.5f * bh, 0.025f * S, 0.038f * S, 0.1f * w, LT);
        s.Finely(() => { foreach (float a in new[] { 45f, 135f, 225f, 315f }) foreach (float off in new[] { -0.06f, 0.06f }) // hold-down bolts on its cut corners
            { float q = a * MathF.PI / 180, x = m + 0.52f * S * MathF.Cos(q) - off * S * MathF.Sin(q), z = m + 0.52f * S * MathF.Sin(q) + off * S * MathF.Cos(q); s.Frustum(1, x, z, 0.018f * S, 0.018f * S, bh, bh + 0.014f * S, LT, 6); } });

        // The table, the column, the head that carries the spindles.
        float t0 = bh + 0.03f * S, t1 = bh + 0.075f * S, h0 = 0.72f * S, h1 = 0.8f * S;
        s.Frustum(1, m, cy, table * 0.8f, table * 0.8f, bh, t0, DK, 32);
        s.Frustum(1, m, cy, table, table, t0, t1, LT, 40);
        s.Frustum(1, m, cy, 0.1f * S, 0.1f * S, t1, h0, ST, 24);
        s.Finely(() =>
        {
            s.Frustum(1, m, cy, 0.15f * S, 0.11f * S, t1, t1 + 0.05f * S, DK, 24);
            s.Frustum(1, m, cy, 0.13f * S, 0.15f * S, h0 - 0.05f * S, h0, DK, 24);
            for (int i = 0; i < 5; i++) s.Frustum(1, m, cy, 0.112f * S, 0.112f * S, (0.47f + 0.035f * i) * S, (0.485f + 0.035f * i) * S, MID, 24);
        });
        s.Coat = true;
        s.Frustum(1, m, cy, table, table, h0, h1, ST, 40);
        s.Coat = false;
        s.Finely(() => s.Frustum(1, m, cy, table * 1.02f, table * 1.02f, h0 + 0.025f * S, h0 + 0.04f * S, YEL, 40));

        // The stations: a fixture each, its part a step further on than the last, all turning with the table. Over them the spindles, their
        // noses all at one height: at their lowest, a touch over the tallest part.
        float at = 0.3f * S, f0 = 0.062f * S, deck = t1 + 0.025f * S, tall = deck + 0.12f * S, dip = 0.02f * S;
        float nose = tall + 0.005f * S + dip, quill = h0 - 0.11f * S;
        var turn = PartMotion.Spin(s.Point(m, 0, cy), s.Axis(1), round);
        var plunge = PartMotion.Slide(s.Vector(0, dip, 0), n * round, -MathF.PI / 2);                          // once for each station that comes by
        s.Fine = true;
        s.Moving = turn;
        for (int i = 0; i < n; i++)
        {
            float a = MathF.Tau * (i + 0.5f) / n; // its bolts, on the table's rim between the stations
            s.Frustum(1, m + table * 0.9f * MathF.Cos(a), cy + table * 0.9f * MathF.Sin(a), 0.014f * S, 0.014f * S, t1, t1 + 0.01f * S, DK, 6);
        }
        for (int i = 0; i < n; i++)
        {
            float a = MathF.PI / 2 + MathF.PI / n + MathF.Tau * i / n, x = m + at * MathF.Cos(a), z = cy + at * MathF.Sin(a), step = (float)i / (n - 1);
            s.Moving = turn;
            s.Frustum(1, x, z, f0 * 1.2f, f0 * 1.2f, t1, deck, DK, 20);
            s.Frustum(1, x, z, f0 * 0.8f, f0 * (0.8f - 0.12f * step), deck, deck + (0.07f + 0.05f * step) * S, WHT, 18);
            for (int j = 0; j < (int)(1 + 3 * step); j++) s.Frustum(1, x, z, f0 * 0.92f, f0 * 0.92f, deck + (0.012f + 0.026f * j) * S, deck + (0.022f + 0.026f * j) * S, MID, 18); // what each step has added to it
            for (int j = 0; j < 3; j++) { float q = a + MathF.Tau * j / 3; s.Frustum(1, x + f0 * 1.05f * MathF.Cos(q), z + f0 * 1.05f * MathF.Sin(q), f0 * 0.14f, f0 * 0.14f, deck, deck + 0.025f * S, LT, 8); }
            s.Moving = plunge;
            s.Frustum(1, x, z, f0 * 0.1f, f0 * 0.16f, nose, nose + 0.03f * S, DK, 8);
            s.Frustum(1, x, z, f0 * 0.28f, f0 * 0.45f, nose + 0.03f * S, quill + 2 * dip, LT, 14);              // running on up inside its quill
            s.Moving = null;
            s.Frustum(1, x, z, f0 * 0.85f, f0 * 0.85f, quill, h0, MID, 18);
            s.Frustum(1, x, z, f0, f0, quill, quill + 0.02f * S, DK, 18);
            // Its motor over the head, its line in to the middle.
            s.Frustum(1, x, z, f0 * 0.8f, f0 * 0.8f, h1, h1 + 0.075f * S, MID, 18);
            for (int j = 0; j < 4; j++) s.Frustum(1, x, z, f0 * 0.9f, f0 * 0.9f, h1 + (0.01f + 0.016f * j) * S, h1 + (0.017f + 0.016f * j) * S, DK, 18);
            float into = 0.14f * S;
            s.Hose(0.01f * S, LT, 0.035f * S, (x, h1 + 0.07f * S, z), (x, h1 + 0.11f * S, z), (m + into * MathF.Cos(a), h1 + 0.11f * S, cy + into * MathF.Sin(a)));
        }
        s.Fine = false;

        // The slip ring all the lines meet at, the top of the machine.
        s.Face("+y", "a motor to each spindle, lines to the slip ring");
        s.Frustum(1, m, cy, 0.17f * S, 0.15f * S, h1, h1 + 0.15f * S, DK, 28);
        s.Frustum(1, m, cy, 0.1f * S, 0.1f * S, h1 + 0.15f * S, S, LT, 24);
        s.Finely(() => { for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6; s.Frustum(1, m + 0.128f * S * MathF.Cos(a), cy + 0.128f * S * MathF.Sin(a), 0.012f * S, 0.012f * S, h1 + 0.15f * S, h1 + 0.16f * S, LT, 6); } });

        // The mast behind: the lines up to the slip ring, its bracket on the head.
        float mz = cy - table - 0.012f * S;
        s.Box(0.34f * S, bh, 0, 0.66f * S, S, mz, ST);
        var trunk = s.On("-z", "the mast, its lines to the head").Cut(0.05f * S, 0.04f * S, 0.27f * S, S - bh - 0.05f * S, 0.06f * w);
        foreach (float u in new[] { 0.09f, 0.16f, 0.23f }) trunk.Rod(false, u * S, 0.032f * w, 0.022f * w, 0.04f * S, S - bh - 0.05f * S, LT);
        for (int i = 0; i < 4; i++) { float v = (0.12f + 0.5f * i / 3) * S; trunk.Pad(0.05f * S, v, 0.27f * S, v + 0.03f * S, 0.053f * w, DK); }
        s.Box(0.4f * S, h1 + 0.1f * S, mz, 0.6f * S, h1 + 0.15f * S, cy - 0.1f * S, DK);
        s.Box(0.42f * S, bh, mz, 0.58f * S, bh + 0.015f * S, cy - table * 0.79f, DK);
    }

    // ==================================================================== the portable one
    /// <summary>
    /// One block wide and two tall: a chest on skids with its motor and batteries in it, a bench mill on top, its head on a column over a part
    /// in a vice, a carrying bar across its top. What it makes is worked 1.1 m up, in front of whoever set it down.
    /// </summary>
    static void FabPortable(Sheet s, float W, float H, float D)
    {
        var under = s.Face("-y", "two skids, cleated");
        foreach (float x in new[] { 0.1f, 0.76f })
        {
            s.Hull(DK, new[] { x, x + 0.14f }.SelectMany(u => new[] { new Vector3(u, 0, 0.1f), new Vector3(u, 0, 0.9f), new Vector3(u, 0.09f, 0.02f), new Vector3(u, 0.09f, 0.98f) }).ToArray());
            s.Plane(x, 0, 0.1f, x + 0.14f, 0.09f, 0.9f);
            var sole = s.On("-y").Cut(0.035f, 0.06f, 0.105f, 0.74f, 0.03f);
            for (int i = 0; i < 6; i++) sole.Pad(0.035f, 0.08f + i * 0.11f, 0.105f, 0.14f + i * 0.11f, 0.02f, MID);
        }

        // The chest: the belt drive in its front, batteries on the left, the fan right, the cable reel behind.
        s.Coat = true;
        s.Raised(0.09f, 0.9f, ST, Octagon(0.06f, 0.06f, 0.94f, 0.94f, 0.07f));
        s.Coat = false;
        s.Plane(0.06f, 0.09f, 0.06f, 0.94f, 0.9f, 0.94f);
        var belt = s.On("+z", "a mill over a vice, its belt drive").Cut(0.14f, 0.1f, 0.74f, 0.7f, 0.13f);
        belt.Belt(0, 0.02f, 0.09f, DK, (0.3f, 0.28f, 0.1f), (0.6f, 0.28f, 0.055f), (0.58f, 0.58f, 0.04f));
        s.Moving = PartMotion.Spin(s.Point(0.36f, 0.37f, 0.94f), s.Axis(2), 3f);
        belt.Spokes(0.3f, 0.28f, 0.02f, 0.075f, 5, 0.02f, 0.02f, 0.1f, 0.2f, LT);
        s.Moving = null;
        belt.Disc(0.3f, 0.28f, 0.105f, 0.07f, MID).Disc(0.3f, 0.28f, 0.03f, 0.12f, LT, 6).Disc(0.6f, 0.28f, 0.059f, 0.1f, LT).Disc(0.58f, 0.58f, 0.044f, 0.1f, LT).Disc(0.6f, 0.28f, 0.02f, 0.12f, DK, 6).Disc(0.58f, 0.58f, 0.016f, 0.12f, DK, 6);
        belt.Tank(false, 0.215f, 0.065f, 0.042f, 0.45f, 0.67f, WHT).Rod(false, 0.215f, 0.065f, 0.045f, 0.52f, 0.545f, DK).Rod(false, 0.215f, 0.065f, 0.045f, 0.6f, 0.625f, DK).Pad(0.3f, 0.5f, 0.46f, 0.66f, 0.08f, MID).Bolts(0.38f, 0.58f, 0.055f, 4, 0.012f, 0.095f, MathF.PI / 4);
        var cells = s.On("-x", "its battery packs").Cut(0.12f, 0.1f, 0.74f, 0.7f, 0.11f);
        foreach (float v in new[] { 0.14f, 0.42f })
            for (int i = 0; i < 4; i++) cells.Pad(0.145f + i * 0.148f, v, 0.273f + i * 0.148f, v + 0.23f, 0.075f, MID).Pad(0.175f + i * 0.148f, v + 0.17f, 0.243f + i * 0.148f, v + 0.2f, 0.095f, LT);
        var fan = s.On("+x", "its fan").Hole(0.44f, 0.4f, 0.27f, 0.13f).Ring(0.44f, 0.4f, 0.222f, 0.243f, 0.11f, MID).Disc(0.44f, 0.4f, 0.07f, 0.09f);
        s.Moving = PartMotion.Spin(s.Point(0.94f, 0.49f, 0.5f), s.Axis(0), 5f);
        fan.Spokes(0.44f, 0.4f, 0.03f, 0.232f, 7, 0.05f, 0.11f, 0.05f, 0, LT);
        s.Moving = null;
        var reel = s.On("-z", "its power lead on a reel").Hole(0.44f, 0.4f, 0.28f, 0.13f);
        reel.Disc(0.44f, 0.4f, 0.11f, 0.1f, MID).Ring(0.44f, 0.4f, 0.228f, 0.252f, 0.11f, MID).Disc(0.44f, 0.4f, 0.03f, 0.12f, LT, 6);
        reel.Hose(0.018f, WHT, 0.01f, Enumerable.Range(0, 73).Select(i => { float a = MathF.Tau * i / 24, r = 0.135f + 0.024f * i / 24; return (0.44f + r * MathF.Cos(a), 0.4f + r * MathF.Sin(a), 0.08f); }).ToArray());

        // The cross-slide and its two handwheels, the vice on it, the part being cut.
        s.Box(0.2f, 0.9f, 0.4f, 0.8f, 0.94f, 0.9f, DK);
        s.Box(0.1f, 0.94f, 0.48f, 0.9f, 0.99f, 0.8f, LT);
        s.Finely(() =>
        {
            foreach (float z in new[] { 0.5f, 0.765f }) s.Box(0.1f, 0.99f, z, 0.9f, 0.994f, z + 0.02f, DK);
            foreach (float z in new[] { 0.55f, 0.73f }) s.Box(0.28f, 0.99f, z - 0.02f, 0.72f, 1.012f, z + 0.02f, DK);        // the vice's bed
            s.Frustum(0, 1.03f, 0.64f, 0.014f, 0.014f, 0.2f, 0.42f, LT, 10);                                                  // its screw and bar
            s.Box(0.205f, 0.99f, 0.632f, 0.22f, 1.09f, 0.648f, LT);
            Wheel(s, 0, 0.965f, 0.64f, 0.065f, 0.9f, 0.98f);
            Wheel(s, 2, 0.42f, 0.938f, 0.06f, 0.9f, 0.98f);
            s.Frustum(1, 0.5f, 0.64f, 0.045f, 0.045f, 1.07f, 1.1f, WHT, 20);
            s.Frustum(1, 0.5f, 0.64f, 0.058f, 0.058f, 1.07f, 1.078f, MID, 20);
        });
        foreach (float x in new[] { 0.36f, 0.58f }) s.Box(x, 0.99f, 0.54f, x + 0.06f, 1.065f, 0.74f, DK);
        s.Box(0.42f, 1.012f, 0.56f, 0.58f, 1.07f, 0.72f, WHT);

        // The column: switch box on its left, the head's lead screw up its back, the feed's gears on its right.
        s.Coat = true;
        s.Box(0.3f, 0.9f, 0.08f, 0.7f, 1.8f, 0.36f, ST);
        s.Coat = false;
        var screw = s.On("-z").Cut(0.1f, 0.08f, 0.3f, 0.82f, 0.06f);
        screw.Finned(false, 0.2f, 0.034f, 0.016f, 0.025f, 0.08f, 0.82f, 34, 0.011f, LT).Rod(false, 0.13f, 0.034f, 0.01f, 0.08f, 0.82f, MID).Rod(false, 0.27f, 0.034f, 0.01f, 0.08f, 0.82f, MID).Pad(0.1f, 0.5f, 0.3f, 0.62f, 0.048f, DK);
        var box = s.On("-x").Cut(0.05f, 0.1f, 0.23f, 0.4f, 0.05f);
        box.Pad(0.07f, 0.13f, 0.21f, 0.24f, 0.03f, MID).Disc(0.1f, 0.32f, 0.022f, 0.04f, LT).Disc(0.17f, 0.32f, 0.022f, 0.04f, DK).Bar(0.14f, 0.16f, 0.14f, 0.21f, 0.02f, 0.02f, 0.043f, LT);
        var feed = s.On("+x").Cut(0.05f, 0.1f, 0.23f, 0.42f, 0.06f);
        feed.Gear(0.14f, 0.19f, 0.06f, 0.01f, 14, 0.03f).Disc(0.14f, 0.19f, 0.02f, 0.05f, DK, 6).Gear(0.14f, 0.325f, 0.05f, 0.01f, 12, 0.03f, 0.2f, LT).Disc(0.14f, 0.325f, 0.016f, 0.05f, DK, 6);

        // The head: its depth dial in front, the quill's lever on its right, the spindle under it and the motor over it.
        s.Coat = true;
        s.Raised(1.4f, 1.7f, ST, Octagon(0.28f, 0.36f, 0.72f, 0.84f, 0.06f));
        s.Coat = false;
        s.Plane(0.28f, 1.4f, 0.36f, 0.72f, 1.7f, 0.84f);
        var face = s.On("+z").Cut(0.09f, 0.05f, 0.35f, 0.25f, 0.04f);
        face.Disc(0.16f, 0.15f, 0.05f, 0.018f, WHT).Ring(0.16f, 0.15f, 0.05f, 0.062f, 0.03f).Bar(0.16f, 0.15f, 0.19f, 0.18f, 0.01f, 0.006f, 0.025f).Rod(false, 0.29f, 0.02f, 0.01f, 0.05f, 0.25f, LT).Pad(0.265f, 0.12f, 0.315f, 0.16f, 0.033f, MID);
        s.Frustum(1, 0.5f, 0.64f, 0.07f, 0.07f, 1.3f, 1.4f, MID, 22);
        s.Frustum(1, 0.5f, 0.64f, 0.11f, 0.11f, 1.7f, 1.88f, MID, 24);
        s.Finely(() =>
        {
            s.Frustum(1, 0.5f, 0.64f, 0.032f, 0.052f, 1.22f, 1.3f, LT, 18);
            s.Frustum(1, 0.5f, 0.64f, 0.016f, 0.016f, 1.1f, 1.22f, DK, 10);
            s.Moving = PartMotion.Spin(s.Point(0.5f, 0, 0.64f), s.Axis(1), 8f);
            for (int i = 0; i < 3; i++) s.Frustum(1, 0.5f, 0.64f, 0.024f, 0.024f, 1.122f + 0.03f * i, 1.137f + 0.03f * i, LT, 6);          // the cutter's teeth
            s.Moving = null;
            for (int i = 0; i < 6; i++) s.Frustum(1, 0.5f, 0.64f, 0.122f, 0.122f, 1.722f + 0.024f * i, 1.732f + 0.024f * i, DK, 24);
            s.Frustum(1, 0.5f, 0.64f, 0.08f, 0.06f, 1.88f, 1.91f, DK, 24);
            s.Frustum(0, 1.52f, 0.56f, 0.035f, 0.035f, 0.72f, 0.79f, DK, 14);
            for (int i = 0; i < 3; i++)
            {
                float a = 0.5f + MathF.Tau * i / 3, y = MathF.Cos(a), z = MathF.Sin(a);
                s.Strut(new Vector3(0.77f, 1.52f, 0.56f), new Vector3(0.83f, 1.52f + 0.16f * y, 0.56f + 0.16f * z), 0.01f, 0.01f, LT, 10);
                s.Strut(new Vector3(0.83f, 1.52f + 0.15f * y, 0.56f + 0.15f * z), new Vector3(0.84f, 1.52f + 0.19f * y, 0.56f + 0.19f * z), 0.02f, 0.02f, DK, 12);
            }
        });
        s.Hose(0.012f, WHT, 0.06f, (0.36f, 1.25f, 0.36f), (0.36f, 1.25f, 0.6f), (0.46f, 1.13f, 0.635f));                             // coolant on the cut

        // The bar it is carried by, on the column's top.
        s.Face("+y", "its motor, its carrying bar");
        foreach (float x in new[] { 0.32f, 0.62f }) s.Box(x, 1.8f, 0.19f, x + 0.06f, 1.95f, 0.25f, DK);
        s.Frustum(0, 1.95f, 0.22f, 0.03f, 0.03f, 0.14f, 0.86f, YEL, 18);
        s.Finely(() => { foreach (float x in new[] { 0.15f, 0.68f }) s.Frustum(0, 1.95f, 0.22f, 0.042f, 0.042f, x, x + 0.17f, DK, 18); });
    }

    /// <summary>A handwheel: its rim, hub, two spokes and grip, along an axis (0 x, 2 z) from where its shaft comes out to its outer face.</summary>
    static void Wheel(Sheet s, int axis, float c0, float c1, float r, float t0, float t1)
    {
        float w = t1 - t0;
        s.Frustum(axis, c0, c1, r * 0.22f, r * 0.22f, t0, t1, LT, 10);
        Vector3 P(float a, float o, float t) => axis == 0 ? new(t, c0 + o * MathF.Cos(a), c1 + o * MathF.Sin(a)) : new(c0 + o * MathF.Cos(a), c1 + o * MathF.Sin(a), t);
        for (int i = 0; i < 16; i++) s.Strut(P(MathF.Tau * i / 16, r, t1 - 0.4f * w), P(MathF.Tau * (i + 1) / 16, r, t1 - 0.4f * w), r * 0.14f, r * 0.14f, LT, 8);
        for (int i = 0; i < 3; i++) s.Strut(P(MathF.Tau * i / 3, r * 0.15f, t1 - 0.4f * w), P(MathF.Tau * i / 3, r, t1 - 0.4f * w), r * 0.1f, r * 0.1f, LT, 8);
        s.Strut(P(0.7f, r, t1 - 0.4f * w), P(0.7f, r, t1 + 0.2f * w), r * 0.16f, r * 0.16f, DK, 10);
    }
}
