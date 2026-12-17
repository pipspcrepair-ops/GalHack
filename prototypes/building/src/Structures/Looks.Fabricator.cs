using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The fabricators (F8b; owner, 17 Dec: "Can we have the fabricators as detailed as those healing booths, too?", "The fabricators need
/// not seal"): self-contained factories, open to the room, nothing fed in or handed out at them. Each style is its own machine: A a
/// robot cell, its arms round a turntable; B a press, its rams on four columns; C a carousel, its stations under a ring of spindles; and
/// the portable one a small gantry on a chest. Drawn at each tier's own size in true metres, a higher tier has more of the machine's
/// working parts (arms, rams, stations), not the same ones larger. Every side is its own part of the machine.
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
            Strut(foot + up * r * 0.7f, shoulder - up * r * 0.6f, r * 1.6f, r * 1.3f, ST, 20);             // the turret
            Link3(shoulder, elbow, hinge, r * 1.05f, r * 0.8f, r * 1.2f, ST);
            Strut(elbow + fore * r * 0.6f, wrist, r * 0.72f, r * 0.5f, ST);
            bool fine = Fine;
            Fine = true;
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

    /// <summary>The underside every fabricator stands on: a tray with its cross beams and its levelling feet.</summary>
    static void Underside(Sheet s, string shows)
    {
        float S = s.W, e = 0.08f * S, m = S / 2;
        var tray = s.Face("-y", shows).Cut(e, e, S - e, S - e, 0.07f);
        foreach (float k in new[] { 0.3f, 0.7f }) tray.Pad(k * S - 0.04f, e, k * S + 0.04f, S - e, 0.035f, MID);
        tray.Pad(e, m - 0.04f, S - e, m + 0.04f, 0.03f, MID);
        foreach (float u in new[] { 0.17f, 0.83f }) foreach (float v in new[] { 0.17f, 0.83f }) tray.Disc(u * S, v * S, 0.1f, 0.045f, MID).Disc(u * S, v * S, 0.045f, 0.062f, LT, 6);
    }

    // ==================================================================== A: the robot cell
    /// <summary>
    /// Jointed arms round a turntable, a half-built engine on it: a plinth with the table's drive in it, a cabinet up its back, a head
    /// on two front posts. Two arms at T1, one up from the deck and one down from the head; a third from the cabinet at T2; a fourth at T3.
    /// </summary>
    static void FabA(Sheet s, float W, float H, float D)
    {
        float S = W;
        int tier = s.Level;
        float b = 0.3f + 0.2f * tier, hd = 0.17f + 0.13f * tier, top = S - hd, c = 0.2f * S, cx = 0.5f * S, cz = 0.59f * S;
        Underside(s, "levelling feet, cross beams");

        // The plinth: the table's gearing in its front, its brake on the left, the oil cooler on the right.
        s.Box(0, 0, 0, S, b, S, ST);
        var gears = s.On("+z", "arms round a turntable").Cut(0.14f * S, 0.1f, 0.86f * S, b - 0.1f, 0.16f);
        float gv = b / 2, gr = b / 2 - 0.14f;
        gears.Rod(true, gv, 0.1f, 0.03f, 0.14f * S, 0.86f * S, LT);
        foreach (float u in new[] { 0.22f, 0.78f }) gears.Pad(u * S - 0.05f, 0.1f, u * S + 0.05f, b - 0.1f, 0.12f, DK);
        gears.Finned(true, gv, 0.1f, 0.05f, MathF.Min(0.085f, gr + 0.02f), cx - 0.16f * S, cx + 0.16f * S, 9 + 3 * tier, 0.02f, LT);       // the worm
        foreach (float u in new[] { 0.29f, 0.71f }) gears.Rod(true, gv, 0.1f, 0.075f, u * S - 0.04f, u * S + 0.04f, DK);
        var brake = s.On("-x", "the table's drive and brake").Cut(0.12f * S, 0.09f, 0.88f * S, b - 0.09f, 0.16f);
        float br = b / 2 - 0.12f;
        brake.Gear(0.3f * S, b / 2, br, 0.025f, 16, 0.06f).Disc(0.3f * S, b / 2, br * 0.4f, 0.1f, LT).Bolts(0.3f * S, b / 2, br * 0.66f, 6, 0.016f, 0.075f);
        brake.Belt(0, 0.022f, 0.12f, DK, (0.3f * S, b / 2, br * 0.28f), (0.62f * S, b / 2, br * 0.5f)).Disc(0.62f * S, b / 2, br * 0.5f, 0.1f, MID).Disc(0.62f * S, b / 2, 0.03f, 0.14f, LT, 6);
        var cooler = s.On("+x", "the oil cooler, a hose reel over it").Cut(0.12f * S, 0.09f, 0.88f * S, b - 0.09f, 0.14f);
        for (int i = 0; i < 12 + 6 * tier; i++) { float u = 0.14f * S + i * (0.5f * S) / (12 + 6 * tier); cooler.Pad(u, 0.12f, u + 0.016f, b - 0.12f, 0.1f, LT); }
        cooler.Tank(true, b / 2, 0.075f, MathF.Min(0.066f, br), 0.68f * S, 0.86f * S, MID);

        // The table, its jaws and the engine being built on it.
        float table = 0.25f * S, t0 = b + 0.05f * S, t1 = b + 0.085f * S;
        s.Frustum(1, cx, cz, table * 1.08f, table * 1.08f, b, t0, DK, 32);
        s.Frustum(1, cx, cz, table, table, t0, t1, LT, 32);
        s.Finely(() => { for (int i = 0; i < 12; i++) { float a = MathF.Tau * i / 12; s.Frustum(1, cx + table * 0.88f * MathF.Cos(a), cz + table * 0.88f * MathF.Sin(a), 0.014f * S, 0.014f * S, t1, t1 + 0.008f * S, DK, 8); } });
        float core = 0.1f * S;
        s.Fine = true;
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.Tau * i / 3 + MathF.PI / 2, x = MathF.Cos(a), z = MathF.Sin(a);
            Vector3 At(float r, float side, float y) => new(cx + x * r - z * side, y, cz + z * r + x * side);
            float j = 0.03f * S;
            s.Hull(DK, At(core, -j, t1), At(core, j, t1), At(table * 0.8f, -j, t1), At(table * 0.8f, j, t1), At(core, -j, t1 + 0.09f * S), At(core, j, t1 + 0.09f * S), At(core + 0.05f * S, -j, t1 + 0.09f * S), At(core + 0.05f * S, j, t1 + 0.09f * S));
        }
        float w0 = t1, w1 = w0 + 0.14f * S, w2 = w1 + 0.08f * S, w3 = w2 + 0.07f * S;
        s.Frustum(1, cx, cz, core, core, w0, w1, WHT, 24);
        s.Frustum(1, cx, cz, core * 0.72f, core * 0.5f, w1, w2, LT, 24);
        s.Frustum(1, cx, cz, core * 0.24f, core * 0.24f, w2, w3, MID, 16);
        s.Fine = false;
        s.Finely(() =>
        {
            for (int i = 0; i < 4; i++) s.Frustum(1, cx, cz, core * 1.08f, core * 1.08f, w0 + (0.105f + 0.008f * i) * S, w0 + (0.109f + 0.008f * i) * S, MID, 24);
            for (int i = 0; i < 10; i++) // its vanes, still open to view
            {
                float a = MathF.Tau * i / 10, x = MathF.Cos(a), z = MathF.Sin(a), h = 0.005f * S;
                Vector3 V(float r, float side, float y) => new(cx + x * r - z * side, y, cz + z * r + x * side);
                s.Hull(LT, V(core * 0.5f, -h, w1), V(core * 0.5f, h, w1), V(core * 0.97f, -h, w1), V(core * 0.97f, h, w1), V(core * 0.4f, -h, w2 - 0.01f * S), V(core * 0.4f, h, w2 - 0.01f * S), V(core * 0.86f, -h, w2 - 0.03f * S), V(core * 0.86f, h, w2 - 0.03f * S));
            }
        });

        // The cabinet up the back: tools on their rack inside, the fans and the mains behind, the tool wheel left, valves right.
        float cab = 0.05f * S;
        s.Box(cab, b, 0, S - cab, top, c, ST);
        float ch = top - b, cw = S - 2 * cab;
        var rack = s.On("+z").Cut(0.06f * S, 0.1f * ch, cw - 0.06f * S, 0.9f * ch, 0.09f);
        for (int row = 0; row < 1 + tier; row++)
        {
            float v = (0.2f + 0.7f * row / (1 + tier)) * ch;
            rack.Pad(0.08f * S, v, cw - 0.08f * S, v + 0.035f, 0.06f, MID);
            int n = 5 + 2 * tier;
            for (int i = 0; i < n; i++)
            {
                float u = 0.12f * S + i * (cw - 0.24f * S) / (n - 1), long_ = new[] { 0.11f, 0.15f, 0.08f, 0.13f }[(i + row) % 4] * MathF.Min(1.4f, S / 2);
                rack.Rod(false, u, 0.045f, 0.022f, v + 0.035f, v + 0.08f, DK).Rod(false, u, 0.045f, 0.013f, v - long_, v, LT, 0.006f);
            }
        }
        var rear = s.On("-z", "cooling fans, the mains trunk");
        float fr = MathF.Min(0.15f * S, 0.2f * ch);
        for (int i = 0; i < 2; i++)
        {
            float v = (0.27f + 0.46f * i) * ch, u = 0.3f * cw;
            rear.Hole(u, v, fr, 0.12f).Ring(u, v, fr * 0.9f, fr * 0.97f, 0.1f, MID).Spokes(u, v, 0.02f, fr * 0.86f, 7, 0.03f * S, 0.07f * S, 0.05f, 0.3f * i, LT).Disc(u, v, fr * 0.26f, 0.08f, DK);
        }
        var mains = rear.Cut(0.62f * cw, 0.08f * ch, 0.92f * cw, 0.92f * ch, 0.11f);
        foreach (float u in new[] { 0.69f, 0.77f, 0.85f }) mains.Rod(false, u * cw, 0.06f, 0.026f * MathF.Sqrt(S / 2), 0.08f * ch, 0.92f * ch, LT);
        for (int i = 0; i < 2 + tier; i++) { float v = (0.2f + 0.6f * i / (1 + tier)) * ch; mains.Pad(0.64f * cw, v - 0.025f, 0.9f * cw, v + 0.025f, 0.1f, DK); }
        var wheel = s.On("-x").Cut(0.12f * c, 0.14f * ch, 0.88f * c, 0.86f * ch, 0.09f);
        for (int i = 0; i < 2 * tier + 2; i++)
        {
            float v = (0.2f + 0.6f * (i + 0.5f) / (2 * tier + 2)) * ch;
            wheel.Ring(0.5f * c, v, 0.1f * c, 0.2f * c, 0.06f, LT).Bar(0.2f * c, v, 0.3f * c, v, 0.03f, 0.03f, 0.04f, MID);
        }
        var valves = s.On("+x").Cut(0.12f * c, 0.14f * ch, 0.88f * c, 0.86f * ch, 0.12f);
        valves.Rod(false, 0.32f * c, 0.07f, 0.022f, 0.14f * ch, 0.86f * ch, LT).Rod(false, 0.68f * c, 0.07f, 0.022f, 0.14f * ch, 0.86f * ch, LT);
        for (int i = 0; i < 1 + tier; i++)
        {
            float v = (0.26f + 0.5f * i / MathF.Max(1, tier)) * ch;
            valves.Pad(0.22f * c, v - 0.04f, 0.78f * c, v + 0.04f, 0.08f, MID).Ring(0.5f * c, v, 0.035f, 0.05f, 0.11f).Spokes(0.5f * c, v, 0.005f, 0.04f, 3, 0.012f, 0.012f, 0.1f);
        }

        // The head on its two posts: the rail the hung arm rides, its work lamps, the cable chain in its front, the hoist on top.
        const float cut = 0.14f;
        s.Coat = true;
        s.Raised(top, S, ST, (0, 0), (S, 0), (S, (1 - cut) * S), ((1 - cut) * S, S), (cut * S, S), (0, (1 - cut) * S));
        s.Coat = false;
        s.Plane(0, top, 0, S, S, S);
        var chain = s.On("+z").Cut(0.2f * S, 0.2f * hd, 0.8f * S, 0.8f * hd, 0.1f);
        int links = 10 + 4 * tier;
        for (int i = 0; i < links; i++) { float u = 0.22f * S + i * 0.54f * S / links; chain.Pad(u, 0.3f * hd, u + 0.4f * S / links, 0.7f * hd, i % 2 == 0 ? 0.07f : 0.05f, i % 2 == 0 ? LT : MID); }
        var hoist = s.On("+y", "the head's hoist and its fan").Cut(0.14f * S, 0.2f * S, 0.86f * S, 0.8f * S, 0.12f);
        hoist.Finned(true, 0.36f * S, 0.075f, 0.04f, 0.068f, 0.24f * S, 0.62f * S, 14, 0.4f * S / 28, LT).Pad(0.19f * S, 0.28f * S, 0.24f * S, 0.44f * S, 0.1f).Pad(0.62f * S, 0.28f * S, 0.72f * S, 0.44f * S, 0.1f);
        hoist.Ring(0.36f * S, 0.64f * S, 0.1f * S, 0.12f * S, 0.1f, MID).Spokes(0.36f * S, 0.64f * S, 0.02f, 0.1f * S, 8, 0.02f * S, 0.045f * S, 0.05f, 0, LT).Disc(0.36f * S, 0.64f * S, 0.03f * S, 0.08f);
        for (int i = 0; i < 6; i++) hoist.Pad(0.58f * S, (0.54f + 0.035f * i) * S, 0.8f * S, (0.554f + 0.035f * i) * S, 0.06f, MID);
        foreach (float x in new[] { 0.055f, 0.945f })
        {
            float pz = 0.83f * S, r = 0.03f * S + 0.01f;
            s.Frustum(1, x * S, pz, r, r, b, top, LT, 16);
            s.Finely(() => { s.Frustum(1, x * S, pz, r * 1.35f, r * 1.35f, b, b + 0.04f * S, DK, 16); s.Frustum(1, x * S, pz, r * 1.35f, r * 1.35f, top - 0.04f * S, top, DK, 16); });
        }
        foreach (float z in new[] { 0.42f, 0.56f }) s.Box(0.1f * S, top - 0.03f * S, z * S - 0.015f * S, 0.9f * S, top, z * S + 0.015f * S, LT);
        s.Box(0.2f * S, top - 0.035f * S, 0.76f * S, 0.8f * S, top, 0.82f * S, DK);                      // the lamp bar
        s.Finely(() => { for (int i = 0; i < 4; i++) s.Box((0.23f + 0.14f * i) * S, top - 0.045f * S, 0.77f * S, (0.33f + 0.14f * i) * S, top - 0.035f * S, 0.81f * S, WHT); });

        // The arms.
        float ar = 0.032f * S + 0.012f;
        Vector3 P(float x, float y, float z) => new(x * S, y, z * S);
        float U(float f) => b + f * (top - b);
        s.RobotArm(P(0.17f, b, 0.5f), Vector3.UnitY, P(0.17f, b + 4f * ar, 0.5f), P(0.13f, U(0.66f), 0.42f), P(0.28f, w1 + 0.1f * S, 0.54f), new Vector3(cx - core * 1.02f, w0 + 0.1f * S, cz), ar, grips: true);
        s.Box(0.75f * S, top - 0.06f * S, 0.39f * S, 0.89f * S, top - 0.03f * S, 0.59f * S, DK);             // the hung arm's carriage, on the rail
        s.RobotArm(P(0.82f, top - 0.06f * S, 0.49f), -Vector3.UnitY, P(0.82f, top - 0.06f * S - 4f * ar, 0.49f), P(0.86f, U(0.42f), 0.42f), P(0.7f, w2 + 0.07f * S, 0.52f), new Vector3(cx + core * 0.75f, w1 + 0.03f * S, cz - 0.01f * S), ar, grips: false);
        if (tier >= 2) s.RobotArm(P(0.5f, U(0.8f), 0.2f), Vector3.UnitZ, new Vector3(cx, U(0.8f), c + 4f * ar), P(0.5f, U(0.9f), 0.45f), P(0.5f, w3 + 0.14f * S, 0.55f), new Vector3(cx, w3, cz), ar, grips: true);
        if (tier >= 3) s.RobotArm(P(0.83f, b, 0.8f), Vector3.UnitY, P(0.83f, b + 4f * ar, 0.8f), P(0.89f, U(0.42f), 0.86f), P(0.72f, w1 + 0.02f * S, 0.72f), new Vector3(cx + core * 0.72f, w0 + 0.1f * S, cz + core * 0.72f), ar, grips: false);
        // Their lines: from the cabinet's foot to the deck arm, from the head to the hung one.
        s.Hose(0.016f, WHT, 0.05f, (0.17f * S, b + 0.03f, c), (0.17f * S, b + 0.03f, 0.5f * S - 2f * ar));
        s.Hose(0.016f, WHT, 0.08f, (0.93f * S, top, 0.49f * S), (0.93f * S, U(0.62f), 0.49f * S), (0.82f * S + 1.5f * ar, top - 0.06f * S - 4f * ar, 0.49f * S));
    }

    // ==================================================================== B: the press
    /// <summary>
    /// A press: a heavy bed and a crown on four polished columns, a ram between them driven down on a die, the part under it held in
    /// its heating coil. Open on all four sides. One cylinder at T1, two at T2, four at T3.
    /// </summary>
    static void FabB(Sheet s, float W, float H, float D)
    {
        float S = W;
        int tier = s.Level;
        float bh = 0.26f * S, ch = 0.24f * S, cb = S - ch, m = S / 2, col = 0.15f * S, cr = 0.05f * S;
        Underside(s, "levelling feet, cross beams");

        // The bed: the bolster's screw jacks in its front, its flywheel on the left, the oil tank's end on the right, the transformer behind.
        const float chamfer = 0.08f;
        s.Coat = true;
        s.Raised(0, bh, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, 0, 0, S, bh, S);
        var jacks = s.On("+z", "a ram over a die on four columns").Cut(0.16f * S, 0.2f * bh, 0.84f * S, 0.8f * bh, 0.14f);
        float jv = 0.5f * bh;
        jacks.Rod(true, jv, 0.08f, 0.025f, 0.16f * S, 0.84f * S, LT);
        for (int i = 0; i < 2 + tier; i++)
        {
            float u = (0.24f + 0.52f * i / (1 + tier)) * S;
            jacks.Pad(u - 0.06f * S, 0.2f * bh, u + 0.06f * S, 0.8f * bh, 0.05f, MID).Finned(false, u, 0.08f, 0.03f, 0.042f, 0.22f * bh, 0.78f * bh, 7, 0.018f, LT).Pad(u - 0.045f * S, jv - 0.1f * bh, u + 0.045f * S, jv + 0.1f * bh, 0.125f, DK);
        }
        float fw = 0.4f * bh;
        var fly = s.On("-x", "the pump's flywheel").Cut(0.14f * S, 0.1f * bh, 0.86f * S, 0.9f * bh, 0.15f);
        fly.Disc(0.34f * S, 0.5f * bh, fw * 0.95f, 0.05f, MID).Ring(0.34f * S, 0.5f * bh, fw * 0.74f, fw * 0.95f, 0.12f, LT).Spokes(0.34f * S, 0.5f * bh, 0.02f, fw * 0.8f, 5, 0.03f * S, 0.022f * S, 0.1f, 0.2f, LT).Disc(0.34f * S, 0.5f * bh, fw * 0.2f, 0.13f);
        fly.Belt(0, 0.018f, 0.075f, DK, (0.34f * S, 0.5f * bh, fw * 0.6f), (0.7f * S, 0.5f * bh, fw * 0.35f)).Disc(0.7f * S, 0.5f * bh, fw * 0.35f, 0.07f, MID).Disc(0.7f * S, 0.5f * bh, 0.03f, 0.11f, LT, 6);
        var oil = s.On("+x", "gas bottles that drive the ram").Cut(0.14f * S, 0.14f * bh, 0.86f * S, 0.86f * bh, 0.14f);
        oil.Tank(true, 0.5f * bh, 0.07f, MathF.Min(0.062f, 0.3f * bh), 0.18f * S, 0.56f * S, MID).Pad(0.25f * S, 0.2f * bh, 0.28f * S, 0.8f * bh, 0.06f).Pad(0.46f * S, 0.2f * bh, 0.49f * S, 0.8f * bh, 0.06f)
            .Pad(0.62f * S, 0.24f * bh, 0.82f * S, 0.76f * bh, 0.06f, MID).Disc(0.72f * S, 0.5f * bh, 0.22f * bh, 0.09f, WHT).Ring(0.72f * S, 0.5f * bh, 0.22f * bh, 0.27f * bh, 0.11f);
        var fins = s.On("-z", "the heating coil's transformer").Cut(0.14f * S, 0.12f * bh, 0.86f * S, 0.88f * bh, 0.12f);
        for (int i = 0; i < 14 + 6 * tier; i++) { float u = 0.16f * S + i * 0.68f * S / (14 + 6 * tier); fins.Pad(u, 0.16f * bh, u + 0.018f, 0.84f * bh, 0.1f, LT); }

        // The columns, nutted over the bed and under the crown, the ram's sleeves on them.
        float ram0 = bh + 0.25f * S, ram1 = ram0 + 0.09f * S;
        foreach (float x in new[] { col, S - col })
            foreach (float z in new[] { col, S - col })
            {
                s.Frustum(1, x, z, cr, cr, bh, cb, LT, 24);
                s.Finely(() =>
                {
                    s.Frustum(1, x, z, cr * 1.7f, cr * 1.7f, bh, bh + 0.035f * S, DK, 6);
                    s.Frustum(1, x, z, cr * 1.7f, cr * 1.7f, cb - 0.035f * S, cb, DK, 6);
                    foreach (var (y0, y1, r) in new[] { (ram0 - 0.035f * S, ram0, 1.4f), (ram1, ram1 + 0.06f * S, 1.4f) }) s.Frustum(1, x, z, cr * r, cr * r, y0, y1, MID, 20);
                });
            }
        s.Coat = true;
        s.Raised(ram0, ram1, ST, Octagon(0.06f * S, 0.06f * S, 0.94f * S, 0.94f * S, 0.06f * S));
        s.Coat = false;
        s.Plane(0.06f * S, ram0, 0.06f * S, 0.94f * S, ram1, 0.94f * S);
        foreach (string f in new[] { "+z", "-z", "-x", "+x" }) s.On(f).Cut(0.17f * S, 0.018f * S, 0.71f * S, 0.072f * S, 0.03f).Bolts(0.44f * S, 0.045f * S, 0.0001f, 1, 0.02f * S, 0.02f).Pad(0.2f * S, 0.035f * S, 0.36f * S, 0.055f * S, 0.02f, MID).Pad(0.52f * S, 0.035f * S, 0.68f * S, 0.055f * S, 0.02f, MID);

        // The die and the part on it, its heating coil round it, the punch over it.
        float d0 = bh + 0.04f * S, d1 = d0 + 0.05f * S, p1 = d1 + 0.04f * S;
        s.Box(0.27f * S, bh, 0.27f * S, 0.73f * S, d0, 0.73f * S, MID);
        s.Finely(() => { foreach (float x in new[] { 0.3f, 0.7f }) foreach (float z in new[] { 0.3f, 0.7f }) s.Frustum(1, x * S, z * S, 0.016f * S, 0.016f * S, d0, d0 + 0.016f * S, LT, 6); });
        s.Fine = true;
        s.Frustum(1, m, m, 0.15f * S, 0.13f * S, d0, d1, DK, 28);
        s.Frustum(1, m, m, 0.1f * S, 0.1f * S, d1, p1, WHT, 24);
        s.Frustum(1, m, m, 0.06f * S, 0.045f * S, p1, p1 + 0.035f * S, WHT, 24);
        s.Frustum(1, m, m, 0.09f * S, 0.15f * S, ram0 - 0.06f * S, ram0, DK, 28);
        s.Frustum(1, m, m, 0.055f * S, 0.055f * S, ram0 - 0.075f * S, ram0 - 0.06f * S, LT, 24);
        s.Fine = false;
        float hr = 0.011f * S, round = 0.155f * S;
        for (int k = 0; k < 2; k++)
        {
            float y = d1 + (0.012f + 0.034f * k) * S, side = k == 0 ? -1 : 1;
            var loop = Enumerable.Range(0, 33).Select(i => { float a = -MathF.PI / 2 + side * (0.12f + (MathF.Tau - 0.24f) * i / 32); return (m + round * MathF.Cos(a), y, m + round * MathF.Sin(a)); }).ToList();
            (float X, float Y, float Z) a0 = loop[0], a1 = loop[^1];
            s.Hose(hr, LT, 0.01f, loop.Prepend((a0.X, y, 0.14f * S)).Append((a1.X, y, 0.14f * S)).ToArray());
        }

        // The coil's power post behind, on the bed, between the rear columns.
        s.Box(0.36f * S, bh, 0.03f * S, 0.64f * S, ram0 - 0.05f * S, 0.14f * S, ST);
        var post = s.On("-z").Cut(0.04f * S, 0.03f * S, 0.24f * S, 0.17f * S, 0.04f);
        foreach (float u in new[] { 0.09f, 0.19f }) post.Finned(false, u * S, 0.024f, 0.008f, 0.014f, 0.04f * S, 0.16f * S, 6, 0.012f, LT);

        // Bottles on the right, bed to crown; the valve block and its pipes on the left.
        int bottles = 2 + tier;
        for (int i = 0; i < bottles; i++)
        {
            float z = (0.5f + (i - (bottles - 1) / 2f) * 0.115f) * S, r = 0.045f * S, x = 0.945f * S;
            if (MathF.Abs(z - m) > 0.27f * S) continue;
            s.Frustum(1, x, z, r, r, bh, cb - 0.12f * S, MID, 20);
            s.Finely(() => { s.Frustum(1, x, z, r, r * 0.4f, cb - 0.12f * S, cb - 0.08f * S, MID, 20); s.Frustum(1, x, z, r * 0.35f, r * 0.35f, cb - 0.08f * S, cb, LT, 12); s.Frustum(1, x, z, r * 1.08f, r * 1.08f, bh + 0.08f * S, bh + 0.1f * S, DK, 20); });
        }
        s.Box(0.01f * S, bh, 0.33f * S, 0.055f * S, ram0 - 0.05f * S, 0.67f * S, DK);
        var block = s.On("-x").Cut(0.03f * S, 0.02f * S, 0.31f * S, 0.18f * S, 0.025f);
        for (int i = 0; i < 3; i++) block.Disc((0.08f + 0.09f * i) * S, 0.1f * S, 0.03f * S, 0.018f, LT);
        for (int i = 0; i < 1 + tier; i++)
        {
            float z = (0.5f + (i - tier / 2f) * 0.08f) * S;
            s.Hose(0.014f * S, LT, 0.04f * S, (0.032f * S, ram0 - 0.05f * S, z), (0.032f * S, cb, z));
        }

        // The crown and its cylinders down to the ram.
        s.Coat = true;
        s.Raised(cb, S, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, cb, 0, S, S, S);
        foreach (var (x, z) in tier switch { 1 => new[] { (0.5f, 0.5f) }, 2 => new[] { (0.36f, 0.5f), (0.64f, 0.5f) }, _ => new[] { (0.37f, 0.37f), (0.63f, 0.37f), (0.37f, 0.63f), (0.63f, 0.63f) } })
        {
            float r = (tier == 1 ? 0.12f : tier == 2 ? 0.095f : 0.085f) * S, low = ram1 + 0.14f * S;
            s.Frustum(1, x * S, z * S, r, r, low, cb, ST, 24);
            s.Frustum(1, x * S, z * S, r * 0.55f, r * 0.55f, ram1, low, LT, 20);
            s.Finely(() =>
            {
                s.Frustum(1, x * S, z * S, r * 1.12f, r * 1.12f, low - 0.025f * S, low + 0.02f * S, DK, 24);
                s.Frustum(1, x * S, z * S, r * 1.12f, r * 1.12f, cb - 0.03f * S, cb, DK, 24);
                s.Frustum(1, x * S, z * S, r * 0.85f, r * 0.85f, ram1, ram1 + 0.02f * S, DK, 24);
            });
        }
        var gauges = s.On("+z").Cut(0.2f * S, 0.2f * ch, 0.8f * S, 0.8f * ch, 0.08f);
        gauges.Rod(true, 0.3f * ch, 0.045f, 0.018f, 0.2f * S, 0.8f * S, LT);
        for (int i = 0; i < 2 + tier; i++)
        {
            float u = (0.28f + 0.44f * i / (1 + tier)) * S, r = 0.17f * ch, a = 0.6f + 1.1f * i;
            gauges.Disc(u, 0.58f * ch, r, 0.045f, WHT).Ring(u, 0.58f * ch, r, r * 1.25f, 0.065f).Bar(u, 0.58f * ch, u + 0.8f * r * MathF.Cos(a), 0.58f * ch + 0.8f * r * MathF.Sin(a), 0.014f, 0.01f, 0.056f).Rod(false, u, 0.045f, 0.012f, 0.3f * ch, 0.4f * ch, LT);
        }
        foreach (var (f, n) in new[] { ("-x", 3), ("+x", 2) }) // the crown's ribs and lifting eyes
        {
            var ribs = s.On(f).Cut(0.16f * S, 0.18f * ch, 0.84f * S, 0.82f * ch, 0.07f);
            for (int i = 1; i <= n; i++) ribs.Pad((0.16f + 0.68f * i / (n + 1)) * S - 0.02f * S, 0.18f * ch, (0.16f + 0.68f * i / (n + 1)) * S + 0.02f * S, 0.82f * ch, 0.055f, MID);
        }
        var bus = s.On("-z").Cut(0.2f * S, 0.2f * ch, 0.8f * S, 0.8f * ch, 0.09f);
        for (int i = 0; i < 3; i++) bus.Rod(true, (0.32f + 0.18f * i) * ch, 0.05f, 0.022f * S, 0.2f * S, 0.8f * S, LT);
        foreach (float u in new[] { 0.3f, 0.7f }) bus.Pad(u * S - 0.02f * S, 0.22f * ch, u * S + 0.02f * S, 0.78f * ch, 0.08f);
        var pumps = s.On("+y", "the cylinders' caps and their pump").Cut(0.14f * S, 0.14f * S, 0.86f * S, 0.86f * S, 0.1f);
        foreach (var (u, v) in tier switch { 1 => new[] { (0.5f, 0.6f) }, 2 => new[] { (0.34f, 0.62f), (0.66f, 0.62f) }, _ => new[] { (0.3f, 0.72f), (0.5f, 0.72f), (0.7f, 0.72f), (0.5f, 0.5f) } })
            pumps.Disc(u * S, v * S, (tier == 1 ? 0.13f : 0.09f) * S, 0.04f, MID).Ring(u * S, v * S, (tier == 1 ? 0.07f : 0.045f) * S, (tier == 1 ? 0.1f : 0.07f) * S, 0.07f, LT).Bolts(u * S, v * S, (tier == 1 ? 0.115f : 0.08f) * S, 8, 0.01f * S, 0.052f);
        pumps.Finned(true, 0.29f * S, 0.06f, 0.035f, 0.05f, 0.24f * S, 0.54f * S, 10, 0.014f * S, MID).Rod(true, 0.29f * S, 0.06f, 0.02f, 0.54f * S, 0.66f * S, LT).Disc(0.71f * S, 0.29f * S, 0.055f * S, 0.08f, DK);
    }

    // ==================================================================== C: the carousel
    /// <summary>
    /// A round table of stations turning about a central column, a spindle over each, the parts on it one step further on from station to
    /// station: round from every side, its mast behind. Four stations at T1, six at T2, eight at T3.
    /// </summary>
    static void FabC(Sheet s, float W, float H, float D)
    {
        float S = W;
        int tier = s.Level, n = 2 + 2 * tier;
        float bh = 0.28f * S, m = S / 2, table = 0.42f * S, cy = 0.52f * S; // the table's middle stands a little forward of the mast
        Underside(s, "levelling feet, cross beams");

        // The base: the table's ring gear in its front, the drive motor left, the manifold right.
        const float chamfer = 0.2f;
        s.Coat = true;
        s.Raised(0, bh, ST, Octagon(0, 0, S, S, chamfer * S));
        s.Coat = false;
        s.Plane(0, 0, 0, S, bh, S);
        float gr = 0.34f * bh;
        var train = s.On("+z", "stations round a column, spindles over them").Cut(0.23f * S, 0.1f * bh, 0.77f * S, 0.9f * bh, 0.14f);
        train.Gear(0.36f * S, 0.5f * bh, gr, 0.022f * S, 14, 0.06f, 0, LT).Gear(0.36f * S + gr * 1.66f + 0.012f * S, 0.5f * bh, gr * 0.62f, 0.022f * S, 9, 0.06f, 0.35f, MID).Disc(0.36f * S, 0.5f * bh, gr * 0.5f, 0.09f, DK).Bolts(0.36f * S, 0.5f * bh, gr * 0.72f, 6, 0.012f * S, 0.075f)
            .Disc(0.36f * S, 0.5f * bh, gr * 0.22f, 0.12f, LT, 6).Disc(0.36f * S + gr * 1.66f + 0.012f * S, 0.5f * bh, gr * 0.25f, 0.1f, LT, 6);
        var motor = s.On("-x", "the table's drive motor").Cut(0.23f * S, 0.12f * bh, 0.77f * S, 0.88f * bh, 0.15f);
        motor.Finned(true, 0.5f * bh, 0.08f, MathF.Min(0.055f, 0.2f * bh), MathF.Min(0.068f, 0.25f * bh), 0.3f * S, 0.56f * S, 12, 0.011f * S, MID).Rod(true, 0.5f * bh, 0.08f, 0.028f, 0.56f * S, 0.64f * S, LT).Pad(0.64f * S, 0.2f * bh, 0.74f * S, 0.8f * bh, 0.12f).Pad(0.25f * S, 0.3f * bh, 0.3f * S, 0.7f * bh, 0.1f);
        var taps = s.On("+x", "the air manifold").Cut(0.23f * S, 0.12f * bh, 0.77f * S, 0.88f * bh, 0.12f);
        taps.Rod(true, 0.32f * bh, 0.07f, 0.03f, 0.23f * S, 0.77f * S, LT);
        for (int i = 0; i < 3 + tier; i++)
        {
            float u = (0.28f + 0.44f * i / (2 + tier)) * S;
            taps.Rod(false, u, 0.07f, 0.016f, 0.32f * bh, 0.88f * bh, LT).Pad(u - 0.022f * S, 0.55f * bh, u + 0.022f * S, 0.72f * bh, 0.09f, MID);
        }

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
        s.Finely(() => s.Frustum(1, m, cy, table * 1.02f, table * 1.02f, h0 + 0.025f * S, h0 + 0.04f * S, DK, 40));

        // The stations: a fixture each, its part a step further on than the last, its spindle down on it.
        float at = 0.3f * S, f0 = 0.062f * S * (tier == 3 ? 0.82f : 1f);
        for (int i = 0; i < n; i++)
        {
            float a = MathF.PI / 2 + MathF.PI / n + MathF.Tau * i / n, x = m + at * MathF.Cos(a), z = cy + at * MathF.Sin(a), y = t1, step = (float)i / (n - 1);
            s.Fine = true;
            s.Frustum(1, x, z, f0 * 1.2f, f0 * 1.2f, y, y + 0.025f * S, DK, 20);
            y += 0.025f * S;
            float up = y + (0.03f + 0.11f * step) * S;
            s.Frustum(1, x, z, f0 * 0.8f, f0 * (0.8f - 0.12f * step), y, up, WHT, 18);
            // What each step has added to it.
            {
                for (int k = 0; k < (int)(1 + 3 * step); k++) s.Frustum(1, x, z, f0 * 0.92f, f0 * 0.92f, y + (0.012f + 0.026f * k) * S, y + (0.022f + 0.026f * k) * S, MID, 18);
                for (int k = 0; k < 3; k++) { float q = a + MathF.Tau * k / 3; s.Frustum(1, x + f0 * 1.05f * MathF.Cos(q), z + f0 * 1.05f * MathF.Sin(q), f0 * 0.14f, f0 * 0.14f, t1 + 0.025f * S, t1 + 0.05f * S, LT, 8); }
            }
            float nose = up + (i % 2 == 0 ? 0.0f : 0.035f) * S, quill = MathF.Max(nose + 0.06f * S, h0 - 0.14f * S);
            s.Frustum(1, x, z, f0 * 0.85f, f0 * 0.85f, quill, h0, MID, 18);
            s.Frustum(1, x, z, f0 * 0.28f, f0 * 0.45f, nose + 0.03f * S, quill, LT, 14);
            s.Frustum(1, x, z, f0 * 0.1f, f0 * 0.16f, nose, nose + 0.03f * S, DK, 8);
            s.Frustum(1, x, z, f0, f0, quill, quill + 0.02f * S, DK, 18);
            // Its motor over the head, its line in to the middle.
            s.Frustum(1, x, z, f0 * 0.8f, f0 * 0.8f, h1, h1 + 0.075f * S, MID, 18);
            for (int k = 0; k < 4; k++) s.Frustum(1, x, z, f0 * 0.9f, f0 * 0.9f, h1 + (0.01f + 0.016f * k) * S, h1 + (0.017f + 0.016f * k) * S, DK, 18);
            s.Fine = false;
            float into = 0.14f * S;
            s.Hose(0.01f * S, LT, 0.035f * S, (x, h1 + 0.07f * S, z), (x, h1 + 0.11f * S, z), (m + into * MathF.Cos(a), h1 + 0.11f * S, cy + into * MathF.Sin(a)));
        }

        // The slip ring all the lines meet at, the top of the machine.
        s.Face("+y", "a motor to each spindle, lines to the slip ring");
        s.Frustum(1, m, cy, 0.17f * S, 0.15f * S, h1, h1 + 0.15f * S, DK, 28);
        s.Frustum(1, m, cy, 0.1f * S, 0.1f * S, h1 + 0.15f * S, S, LT, 24);
        s.Finely(() => { for (int i = 0; i < 6; i++) { float a = MathF.Tau * i / 6; s.Frustum(1, m + 0.128f * S * MathF.Cos(a), cy + 0.128f * S * MathF.Sin(a), 0.012f * S, 0.012f * S, h1 + 0.15f * S, h1 + 0.16f * S, LT, 6); } });

        // The mast behind: the lines up to the slip ring, its bracket on the head.
        float mz = cy - table - 0.012f * S;
        s.Box(0.34f * S, bh, 0, 0.66f * S, S, mz, ST);
        var trunk = s.On("-z", "the mast, its lines to the head").Cut(0.05f * S, 0.04f * S, 0.27f * S, S - bh - 0.05f * S, 0.05f);
        foreach (float u in new[] { 0.09f, 0.16f, 0.23f }) trunk.Rod(false, u * S, 0.028f, 0.018f, 0.04f * S, S - bh - 0.05f * S, LT);
        for (int i = 0; i < 2 + tier; i++) { float v = (0.12f + 0.5f * i / (1 + tier)) * S; trunk.Pad(0.05f * S, v, 0.27f * S, v + 0.03f * S, 0.044f, DK); }
        s.Box(0.4f * S, h1 + 0.1f * S, mz, 0.6f * S, h1 + 0.15f * S, cy - 0.1f * S, DK);
        s.Box(0.42f * S, bh, mz, 0.58f * S, t0 - 0.004f * S, cy - table * 0.79f, DK);
    }

    // ==================================================================== the portable one
    /// <summary>
    /// One block wide and two tall: a chest on skids with its motor and batteries in it, a small gantry on top with a tool head over the work
    /// plate, a carrying bar across its top. What it makes is worked 1.1 m up, in front of whoever set it down.
    /// </summary>
    static void FabPortable(Sheet s, float W, float H, float D)
    {
        var under = s.Face("-y", "two skids, the drain plug");
        foreach (float x in new[] { 0.1f, 0.76f })
        {
            s.Hull(DK, new[] { x, x + 0.14f }.SelectMany(u => new[] { new Vector3(u, 0, 0.1f), new Vector3(u, 0, 0.9f), new Vector3(u, 0.09f, 0.02f), new Vector3(u, 0.09f, 0.98f) }).ToArray());
            var sole = s.On("-y").Cut(0.035f, 0.12f, 0.105f, 0.76f, 0.03f);
            for (int i = 0; i < 6; i++) sole.Pad(0.035f, 0.13f + i * 0.105f, 0.105f, 0.19f + i * 0.105f, 0.02f, MID);
        }

        // The chest: the belt drive in its front, batteries on the left, the fan right, the cable reel behind.
        s.Coat = true;
        s.Raised(0.09f, 0.9f, ST, Octagon(0.06f, 0.06f, 0.94f, 0.94f, 0.07f));
        s.Coat = false;
        s.Plane(0.06f, 0.09f, 0.06f, 0.94f, 0.9f, 0.94f);
        var belt = s.On("+z", "a tool head on a gantry over its plate").Cut(0.12f, 0.1f, 0.76f, 0.7f, 0.15f);
        belt.Belt(0, 0.02f, 0.09f, DK, (0.3f, 0.28f, 0.1f), (0.6f, 0.28f, 0.055f), (0.58f, 0.58f, 0.04f));
        belt.Disc(0.3f, 0.28f, 0.1f, 0.07f, MID).Spokes(0.3f, 0.28f, 0.02f, 0.085f, 5, 0.02f, 0.02f, 0.1f, 0.2f, LT).Disc(0.3f, 0.28f, 0.03f, 0.12f, LT, 6).Disc(0.6f, 0.28f, 0.055f, 0.1f, LT).Disc(0.58f, 0.58f, 0.04f, 0.1f, LT).Disc(0.6f, 0.28f, 0.02f, 0.12f, DK, 6).Disc(0.58f, 0.58f, 0.016f, 0.12f, DK, 6);
        belt.Tank(false, 0.2f, 0.075f, 0.055f, 0.45f, 0.68f, WHT).Rod(false, 0.2f, 0.075f, 0.06f, 0.52f, 0.545f, DK).Rod(false, 0.2f, 0.075f, 0.06f, 0.6f, 0.625f, DK).Pad(0.3f, 0.5f, 0.46f, 0.66f, 0.08f, MID).Bolts(0.38f, 0.58f, 0.055f, 4, 0.012f, 0.095f, MathF.PI / 4);
        var cells = s.On("-x", "its battery packs").Cut(0.12f, 0.1f, 0.76f, 0.7f, 0.13f);
        foreach (float v in new[] { 0.14f, 0.42f })
            for (int i = 0; i < 4; i++) cells.Pad(0.15f + i * 0.15f, v, 0.28f + i * 0.15f, v + 0.23f, 0.09f, MID).Pad(0.18f + i * 0.15f, v + 0.17f, 0.25f + i * 0.15f, v + 0.2f, 0.115f, LT);
        s.On("+x", "its fan").Hole(0.44f, 0.4f, 0.27f, 0.13f).Ring(0.44f, 0.4f, 0.245f, 0.265f, 0.11f, MID).Spokes(0.44f, 0.4f, 0.03f, 0.235f, 7, 0.05f, 0.11f, 0.05f, 0, LT).Disc(0.44f, 0.4f, 0.07f, 0.09f);
        var reel = s.On("-z", "its power lead on a reel").Hole(0.44f, 0.4f, 0.28f, 0.13f);
        reel.Disc(0.44f, 0.4f, 0.11f, 0.1f, MID).Ring(0.44f, 0.4f, 0.25f, 0.275f, 0.11f, MID).Disc(0.44f, 0.4f, 0.03f, 0.12f, LT, 6);
        reel.Hose(0.018f, WHT, 0.01f, Enumerable.Range(0, 97).Select(i => { float a = MathF.Tau * i / 24, r = 0.135f + 0.024f * i / 24; return (0.44f + r * MathF.Cos(a), 0.4f + r * MathF.Sin(a), 0.08f); }).ToArray());

        // The plate and what is being made on it: a hand tool, held in two blocks.
        s.Box(0.12f, 0.9f, 0.14f, 0.88f, 0.94f, 0.88f, LT);
        s.Finely(() => { for (int i = 0; i < 5; i++) s.Box(0.2f + 0.14f * i, 0.94f, 0.18f, 0.22f + 0.14f * i, 0.946f, 0.84f, DK); });
        foreach (float x in new[] { 0.31f, 0.61f }) s.Box(x, 0.946f, 0.44f, x + 0.08f, 1.02f, 0.58f, DK);
        s.Frustum(0, 1.035f, 0.51f, 0.035f, 0.035f, 0.29f, 0.71f, WHT, 18);
        s.Finely(() => { s.Frustum(0, 1.035f, 0.51f, 0.026f, 0.026f, 0.71f, 0.8f, LT, 14); s.Frustum(0, 1.035f, 0.51f, 0.042f, 0.042f, 0.44f, 0.5f, MID, 18); });

        // The gantry: two masts on the chest's sides, the beam between them, the head on its slide.
        foreach (float x in new[] { 0.07f, 0.85f })
        {
            s.Box(x, 0.9f, 0.4f, x + 0.08f, 1.78f, 0.62f, ST);
            var slot = s.On(x < 0.5f ? "-x" : "+x").Cut(0.06f, 0.08f, 0.16f, 0.8f, 0.03f);
            slot.Finned(false, 0.11f, 0.02f, 0.008f, 0.013f, 0.08f, 0.8f, 24, 0.014f, LT);
        }
        s.Box(0.15f, 1.44f, 0.43f, 0.85f, 1.56f, 0.53f, DK);
        s.Finely(() => { foreach (float y in new[] { 1.465f, 1.515f }) s.Box(0.15f, y, 0.53f, 0.85f, y + 0.02f, 0.545f, LT); });
        s.Box(0.44f, 1.38f, 0.545f, 0.64f, 1.62f, 0.66f, ST);
        var face = s.On("+z").Cut(0.03f, 0.04f, 0.17f, 0.2f, 0.03f);
        face.Ring(0.1f, 0.12f, 0.035f, 0.055f, 0.02f, LT).Disc(0.1f, 0.12f, 0.02f, 0.015f, MID);
        s.Box(0.49f, 1.3f, 0.49f, 0.59f, 1.38f, 0.64f, MID);
        s.Frustum(1, 0.54f, 0.51f, 0.04f, 0.04f, 1.2f, 1.3f, DK, 18);
        s.Frustum(1, 0.54f, 0.51f, 0.018f, 0.032f, 1.12f, 1.2f, LT, 14);
        s.Frustum(1, 0.54f, 0.51f, 0.006f, 0.012f, 1.07f, 1.12f, DK, 10);
        s.Hose(0.016f, WHT, 0.07f, (0.6f, 1.62f, 0.59f), (0.6f, 1.72f, 0.59f), (0.8f, 1.72f, 0.5f), (0.85f, 1.7f, 0.5f));

        // Its lamp, its spares in a rail on the beam's back, and the bar it is carried by.
        var back = s.Face("+y", "its carrying bar");
        s.Box(0.07f, 1.78f, 0.4f, 0.93f, 1.83f, 0.62f, DK);
        s.Box(0.25f, 1.755f, 0.47f, 0.75f, 1.78f, 0.57f, WHT);
        foreach (float x in new[] { 0.16f, 0.78f }) s.Box(x, 1.83f, 0.48f, x + 0.06f, 1.95f, 0.54f, DK);
        s.Frustum(0, 1.95f, 0.51f, 0.03f, 0.03f, 0.14f, 0.86f, LT, 18);
        s.Finely(() => s.Frustum(0, 1.95f, 0.51f, 0.042f, 0.042f, 0.34f, 0.66f, DK, 18));
        s.Finely(() => { for (int i = 0; i < 5; i++) s.Frustum(1, 0.3f + 0.1f * i, 0.41f, 0.014f, 0.014f, 1.42f + 0.02f * (i % 3), 1.6f, LT, 10); });
    }
}
