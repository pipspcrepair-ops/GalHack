using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The healing booth's three looks (F8; owner, 17 Dec: "All of its very good": A the default, B and C its styles; owner, 15 Dec: "Instead of a booth, make it a unit we can interact with to
/// heal", "visually, it has to be distinct from the cryo booths"). Each is used from the front by someone standing before it, never
/// stood in, the place for the hand or arm about 1.1 m up, and each is its own body plan: A a bench with an arm cuff between a shelf and a
/// hood; B a cabinet of vials on a pillar, its injector on a folded arm; C an open drip frame with a grip bar. Every side is its own
/// machine part through the sides' one path (<see cref="Sheet.Face"/>, <see cref="Sheet.On"/>). The healing sign, a
/// heart with a + beside it (owner, 15 Dec), sits in a shallow square seat on each front (<see cref="SignSeat"/>).
/// </summary>
public static partial class Looks
{
    public sealed partial class Sheet
    {
        /// <summary>A point in true metres, in the sheet's axes, in box units (<see cref="ToTrue"/> back).</summary>
        Vector3 FromTrue(Vector3 q)
        {
            q = q / _true - new Vector3(0.5f);
            return _ex * q.X + _ey * q.Y + _ez * q.Z;
        }

        /// <summary>The most a hose turns at one of its rings, rad: 18 degrees, five to a square corner.</summary>
        const float MaxTurn = MathF.PI / 10;

        /// <summary>A round hose swept along a path in true metres, each corner rounded to <paramref name="bend"/>, its ends open: its straight runs, each a convex piece of its own.</summary>
        IEnumerable<List<Polygon>> Swept(Vector3[] path, float r, float bend)
        {
            int n = r < 0.015f ? 8 : 12;
            var at = new List<Vector3> { path[0] };
            for (int i = 1; i + 1 < path.Length; i++)
            {
                Vector3 a = path[i - 1] - path[i], b = path[i + 1] - path[i];
                float cut = MathF.Min(bend, 0.49f * MathF.Min(a.Length(), b.Length()));
                // Rounded in as many steps as it turns by: a loop laid as many short runs turns a little at each, and needs none.
                float turn = MathF.PI - MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f));
                int steps = Math.Min(6, (int)MathF.Ceiling(turn / MaxTurn - 0.05f));
                if (cut < 1e-3f || steps <= 1) { at.Add(path[i]); continue; }
                Vector3 p = path[i] + Vector3.Normalize(a) * cut, q = path[i] + Vector3.Normalize(b) * cut;
                for (int k = 0; k <= steps; k++) { float t = k / (float)steps; at.Add((1 - t) * (1 - t) * p + 2 * t * (1 - t) * path[i] + t * t * q); }
            }
            at.Add(path[^1]);
            Vector3 d = Vector3.Normalize(at[1] - at[0]), u = Vector3.Normalize(Vector3.Cross(d, MathF.Abs(d.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)), v = Vector3.Cross(d, u);
            Vector3[] ring = Enumerable.Range(0, n).Select(k => at[0] + r * (u * MathF.Cos(MathF.Tau * k / n) + v * MathF.Sin(MathF.Tau * k / n))).ToArray();
            for (int i = 0; i + 1 < at.Count; i++)
            {
                var run = new List<Polygon>();
                // Carried along the run to the plane that halves the corner after it: every side stays flat.
                d = Vector3.Normalize(at[i + 1] - at[i]);
                Vector3 across = i + 2 < at.Count ? Vector3.Normalize(d + Vector3.Normalize(at[i + 2] - at[i + 1])) : d;
                Vector3[] next = ring.Select(p => p + d * (Vector3.Dot(at[i + 1] - p, across) / Vector3.Dot(d, across))).ToArray();
                Vector3 Round(Vector3 p) { p -= at[i]; return TrueNormal(Vector3.Normalize(p - d * Vector3.Dot(p, d))); }
                for (int k = 0; k < n; k++)
                {
                    int m = (k + 1) % n;
                    Vector3 a = Round(ring[k]), b = Round(ring[m]);
                    run.Add(Relief.Facet(new[] { ring[k], ring[m], next[m], next[k] }.Select(FromTrue).ToArray(), a + b, new[] { a, b, b, a }));
                }
                ring = next;
                yield return run;
            }
        }

        /// <summary>A hose or pipe in the open through sheet points, fine detail, its ends open against what they meet.</summary>
        public void Hose(float r, uint col, float bend, params (float X, float Y, float Z)[] path)
        {
            foreach (List<Polygon> run in Swept(path.Select(p => ToTrue(Point(p.X, p.Y, p.Z))).ToArray(), r, bend)) Add(run, col, false, detail: true);
        }

        /// <summary>
        /// A device's foot over the whole floor of its box, its top edges crimped as a whole box's are (owner, 22 Dec: "the
        /// base of the device should have crimping along the top of its base"), drawn so only: solid it is the box. Its back edge stays
        /// square, flush with what stands on it there, and its floor whole, over what it stands on.
        /// </summary>
        public Part Foot(float high, uint col)
        {
            Part foot = Box(0, 0, 0, W, high, D, col);
            float cx = Crimp / _k.X, cy = Crimp / _k.Y, cz = Crimp / _k.Z;
            foot.Shown = Geometry.ConvexHull(new[] { (At: 0f, In: cx), (At: W, In: -cx) }.SelectMany(x => new[]
            {
                Point(x.At, 0, 0), Point(x.At, high - cy, 0), Point(x.At + x.In, high, 0),
                Point(x.At, 0, D), Point(x.At, high - cy, D), Point(x.At + x.In, high, D - cz),
            }).ToList());
            return foot;
        }

        /// <summary>A flat link between two joints turning about x, each at (y, z): its ends round, <paramref name="r"/>, from x0 to x1.</summary>
        public Part Link((float Y, float Z) from, (float Y, float Z) to, float r, float x0, float x1, uint col) =>
            Hull(col, new[] { from, to }.SelectMany(e => Enumerable.Range(0, 8).SelectMany(i => new[] { x0, x1 }.Select(x =>
                new Vector3(x, e.Y + r * MathF.Cos(MathF.Tau * (i + 0.5f) / 8), e.Z + r * MathF.Sin(MathF.Tau * (i + 0.5f) / 8))))).ToArray());

        /// <summary>A convex plan (x, z) raised from y0 to y1.</summary>
        public Part Raised(float y0, float y1, uint col, params (float X, float Z)[] plan) => Hull(col, plan.SelectMany(p => new[] { new Vector3(p.X, y0, p.Z), new Vector3(p.X, y1, p.Z) }).ToArray());

        /// <summary>A convex front (x, y) pushed back from z1 to z0.</summary>
        public Part Pushed(float z0, float z1, uint col, params (float X, float Y)[] front) => Hull(col, front.SelectMany(p => new[] { new Vector3(p.X, p.Y, z0), new Vector3(p.X, p.Y, z1) }).ToArray());
    }

    /// <summary>The healing sign, 30 cm, in a square seat 36 cm a side and 2 cm deep.</summary>
    static void SignSeat(Sheet.Side front, float u, float v) => front.Cut(u, v, u + 0.36f, v + 0.36f, 0.02f, ST).Sign("healing_booth", u + 0.18f, v + 0.18f, 0.3f, ST);

    // ==================================================================== A: the arm station
    /// <summary>
    /// A bench you put your forearm in: a padded cuff on a shelf 1.17 m up, open to you, a rest for the elbow before it and the scan head
    /// hanging over it from a hood. Seen from the side it is a C: the shelf and the hood reach out, the arm goes between.
    /// </summary>
    static void HealingArm(Sheet s, float W, float H, float D)
    {
        s.Foot(0.1f, DK); // the whole floor of its box
        var under = s.Face("-y", "levelling feet, the mains gland").Cut(0.08f, 0.08f, 0.92f, 0.92f, 0.08f);
        foreach (float u in new[] { 0.22f, 0.78f })
        {
            under.Pad(u - 0.03f, 0.32f, u + 0.03f, 0.68f, 0.03f, MID).Pad(0.32f, u - 0.03f, 0.68f, u + 0.03f, 0.03f, MID);
            foreach (float v in new[] { 0.22f, 0.78f }) under.Disc(u, v, 0.1f, 0.045f, MID).Disc(u, v, 0.045f, 0.07f, LT, 6);
        }
        under.Rod(false, 0.5f, 0.045f, 0.025f, 0.08f, 0.4f, LT).Disc(0.5f, 0.5f, 0.13f, 0.035f).Ring(0.5f, 0.5f, 0.05f, 0.085f, 0.065f, LT);

        // The cabinet under the shelf: the fluid canisters before, the roller pump on the left, the waste drawer right, the warmer behind.
        s.Box(0.12f, 0.1f, 0, 0.88f, 0.84f, 0.8f, ST);
        var bay = s.On("+z", "arm cuff, scan head over it, canisters").Cut(0.105f, 0.06f, 0.655f, 0.68f, 0.19f);
        foreach (float u in new[] { 0.2f, 0.38f, 0.56f })
            bay.Turned(false, u, 0.1f, LT, 20, (0.06f, 0.066f), (0.08f, 0.076f), (0.4f, 0.076f), (0.46f, 0.048f), (0.47f, 0.032f), (0.5f, 0.032f)).Rod(false, u, 0.1f, 0.082f, 0.2f, 0.25f, DK)
                .Rod(false, u, 0.1f, 0.046f, 0.5f, 0.55f, DK).Rod(false, u, 0.1f, 0.015f, 0.55f, 0.61f);
        bay.Rod(true, 0.61f, 0.1f, 0.022f, 0.17f, 0.59f).Rod(false, 0.38f, 0.1f, 0.015f, 0.63f, 0.68f);

        const float pu = 0.42f, pv = 0.37f;
        var pump = s.On("-x", "the roller pump, its tube").Cut(Octagon(0.11f, 0.06f, 0.73f, 0.68f, 0.13f), 0.09f);
        pump.Ring(pu, pv, 0.25f, 0.29f, 0.035f, MID, 32).Disc(pu, pv, 0.16f, 0.035f, DK, 28).Spokes(pu, pv, 0.01f, 0.145f, 3, 0.1f, 0.06f, 0.055f, 0.5f, MID);
        for (int i = 0; i < 3; i++) { float a = 0.5f + MathF.Tau * i / 3; pump.Disc(pu + 0.145f * MathF.Cos(a), pv + 0.145f * MathF.Sin(a), 0.035f, 0.075f, LT); }
        pump.Disc(pu, pv, 0.055f, 0.07f, LT).Disc(pu, pv, 0.028f, 0.083f, DK, 6);
        var loop = Enumerable.Range(0, 17).Select(i => (pu - 0.205f * MathF.Cos(MathF.PI * i / 16), pv - 0.205f * MathF.Sin(MathF.PI * i / 16), 0.045f));
        pump.Hose(0.024f, WHT, 0.01f, loop.Prepend((pu - 0.205f, 0.68f, 0.045f)).Append((pu + 0.205f, 0.68f, 0.045f)).ToArray());

        s.On("+x").Cut(0.1f, 0.08f, 0.7f, 0.36f, 0.06f).Pad(0.13f, 0.11f, 0.67f, 0.33f, 0.03f, MID).Pad(0.28f, 0.22f, 0.52f, 0.26f, 0.052f, LT);
        var low = s.On("-z").Cut(0.08f, 0.08f, 0.66f, 0.66f, 0.1f);
        low.Tank(false, 0.25f, 0.1f, 0.09f, 0.13f, 0.46f, DK).Pad(0.15f, 0.08f, 0.35f, 0.13f, 0.08f, MID).Rod(false, 0.25f, 0.1f, 0.094f, 0.27f, 0.31f, LT).Hose(0.018f, LT, 0.06f, (0.25f, 0.44f, 0.06f), (0.25f, 0.56f, 0.06f), (0.56f, 0.56f, 0.06f), (0.56f, 0.66f, 0.06f));
        low.Pad(0.45f, 0.14f, 0.63f, 0.36f, 0.06f, MID).Disc(0.5f, 0.25f, 0.028f, 0.085f, LT).Disc(0.58f, 0.25f, 0.028f, 0.085f, LT);

        // The back that carries the hood: the warming coil behind, the dosing syringe on the right, the filler caps on top.
        s.Box(0.12f, 0.84f, 0, 0.88f, 2.25f, 0.4f, ST);
        var coil = s.On("-z", "the fluid's warming coil, its pump").Cut(0.08f, 0.06f, 0.68f, 1.28f, 0.08f);
        foreach (float u in new[] { 0.22f, 0.5f }) coil.Pad(u, 0.1f, u + 0.04f, 1.24f, 0.024f, MID);
        var run = new List<(float, float, float)> { (0.56f, 0.06f, 0.035f) };
        for (int i = 0; i < 10; i++) { float v = 0.16f + i * 0.11f; run.Add((i % 2 == 0 ? 0.62f : 0.14f, v, 0.035f)); run.Add((i % 2 == 0 ? 0.14f : 0.62f, v, 0.035f)); }
        run[1] = (0.56f, 0.16f, 0.035f);
        run.Add((0.62f, 1.28f, 0.035f));
        coil.Hose(0.02f, LT, 0.055f, run.ToArray());

        var drive = s.On("+x", "the dosing syringe, its screw drive").Cut(0.05f, 0.06f, 0.31f, 1.28f, 0.15f);
        drive.Turned(false, 0.14f, 0.085f, WHT, 20, (0.16f, 0.015f), (0.25f, 0.02f), (0.25f, 0.034f), (0.28f, 0.038f), (0.31f, 0.072f), (0.76f, 0.072f), (0.76f, 0.078f), (0.79f, 0.078f), (0.79f, 0.024f), (1.04f, 0.024f), (1.04f, 0.07f), (1.07f, 0.07f));
        foreach (float v in new[] { 0.42f, 0.49f, 0.56f }) drive.Rod(false, 0.14f, 0.085f, 0.076f, v, v + 0.02f, MID);
        drive.Rod(false, 0.14f, 0.085f, 0.077f, 0.64f, 0.69f, DK).Rod(false, 0.14f, 0.085f, 0.02f, 0.06f, 0.16f, LT).Pad(0.05f, 0.34f, 0.215f, 0.38f, 0.05f);
        drive.Finned(false, 0.265f, 0.09f, 0.016f, 0.026f, 0.14f, 1.2f, 16, 0.033f, LT).Pad(0.09f, 1.07f, 0.285f, 1.14f, 0.115f, MID).Pad(0.23f, 0.06f, 0.285f, 0.14f, 0.11f).Pad(0.23f, 1.2f, 0.285f, 1.28f, 0.11f);

        var caps = s.On("+y", "the three canisters' filler caps").Cut(0.08f, 0.05f, 0.68f, 0.35f, 0.1f);
        foreach (float u in new[] { 0.18f, 0.38f, 0.58f }) caps.Ring(u, 0.2f, 0.06f, 0.092f, 0.03f, MID).Disc(u, 0.2f, 0.062f, 0.055f, LT).Pad(u - 0.05f, 0.186f, u + 0.05f, 0.214f, 0.085f);

        // The hood, its front the sign's seat, the scan head hanging under it.
        s.Coat = true;
        s.Prism(new[] { (1.62f, 0.4f), (1.62f, 0.82f), (1.72f, 0.9f), (2.17f, 0.9f), (2.25f, 0.82f), (2.25f, 0.4f) }, 0.12f, 0.88f, ST);
        s.Coat = false;
        s.Plane(0.12f, 1.62f, 0.4f, 0.88f, 2.25f, 0.9f);
        SignSeat(s.On("+z"), 0.2f, 0.145f);
        s.Frustum(1, 0.5f, 0.62f, 0.18f, 0.18f, 1.56f, 1.62f, DK);
        s.Frustum(1, 0.5f, 0.62f, 0.13f, 0.13f, 1.48f, 1.56f, LT);
        s.Frustum(1, 0.5f, 0.62f, 0.11f, 0.155f, 1.42f, 1.48f, DK);

        // The shelf, the cuff lying on it open to the front, the elbow's rest before it.
        s.Raised(0.84f, 0.96f, LT, (0.06f, 0.4f), (0.94f, 0.4f), (0.94f, 0.86f), (0.82f, 0.98f), (0.18f, 0.98f), (0.06f, 0.86f));
        const float cy = 1.17f;
        s.Frustum(2, 0.5f, cy, 0.2f, 0.2f, 0.5f, 0.75f, WHT, runsOn: true);
        foreach (float z in new[] { 0.54f, 0.67f }) s.Frustum(2, 0.5f, cy, 0.21f, 0.21f, z, z + 0.04f, DK);
        s.Frustum(2, 0.5f, cy, 0.2f, 0.17f, 0.75f, 0.8f, DK, runsOn: true);
        s.Bore(2, 0.5f, cy, 0.125f, 0.17f, DK, 0.8f, 0.28f, 24);
        foreach (float x in new[] { 0.23f, 0.71f }) s.Box(x, 0.96f, 0.52f, x + 0.06f, cy, 0.73f, MID);
        foreach (float k in new[] { -1f, 1f }) s.Pushed(0.8f, 0.97f, DK, (0.5f + k * 0.18f, 0.96f), (0.5f + k * 0.09f, 0.96f), (0.5f + k * 0.09f, 1.08f), (0.5f + k * 0.14f, 1.16f), (0.5f + k * 0.18f, 1.16f));
        s.Pushed(0.8f, 0.97f, DK, (0.41f, 0.96f), (0.59f, 0.96f), (0.59f, 1.08f), (0.41f, 1.08f));
        s.Hose(0.02f, LT, 0.07f, (0.23f, 1.06f, 0.62f), (0.16f, 1.06f, 0.62f), (0.16f, 1.4f, 0.6f), (0.22f, 1.4f, 0.4f));
        s.Hose(0.02f, LT, 0.07f, (0.77f, 1.06f, 0.62f), (0.84f, 1.06f, 0.62f), (0.84f, 1.32f, 0.6f), (0.78f, 1.32f, 0.4f));
    }

    // ==================================================================== B: the dispenser
    /// <summary>
    /// A cabinet of upturned vials on a pillar, its injector hung under it on a folded arm: you press your palm or forearm to the padded
    /// cup, 1.1 m up and facing you. Seen from the side it is a T, its arm reaching out under the cabinet.
    /// </summary>
    static void HealingDispenser(Sheet s, float W, float H, float D)
    {
        s.Foot(0.08f, DK); // the whole floor of its box
        var under = s.Face("-y", "a cast foot, ribbed corner to corner").Cut(Octagon(0.08f, 0.08f, 0.92f, 0.92f, 0.16f), 0.06f);
        foreach (int k in new[] { -1, 1 }) under.Bar(0.2f, 0.5f - 0.3f * k, 0.8f, 0.5f + 0.3f * k, 0.07f, 0.07f, 0.03f, MID);
        under.Disc(0.5f, 0.5f, 0.15f, 0.042f, MID).Ring(0.5f, 0.5f, 0.03f, 0.08f, 0.053f, LT).Bolts(0.5f, 0.5f, 0.4f, 4, 0.04f, 0.052f, MathF.PI / 4);

        // The pillar: the gas bottle that drives the injector in its front, the lines down its back.
        s.Box(0.3f, 0.08f, 0, 0.7f, 1.32f, 0.46f, ST);
        var gas = s.On("+z").Cut(0.06f, 0.1f, 0.34f, 1.16f, 0.2f);
        gas.Tank(false, 0.2f, 0.115f, 0.1f, 0.14f, 0.82f, LT).Rod(false, 0.2f, 0.115f, 0.104f, 0.3f, 0.34f, DK).Rod(false, 0.2f, 0.115f, 0.104f, 0.62f, 0.66f, DK).Rod(false, 0.2f, 0.115f, 0.03f, 0.8f, 0.94f)
            .Pad(0.14f, 0.94f, 0.26f, 1.02f, 0.14f, DK).Disc(0.2f, 0.98f, 0.045f, 0.18f, LT, 8).Rod(false, 0.2f, 0.115f, 0.018f, 1.02f, 1.16f, LT);
        var lines = s.On("-z").Cut(0.1f, 0.12f, 0.3f, 1.12f, 0.08f);
        foreach (float u in new[] { 0.16f, 0.24f }) lines.Rod(false, u, 0.05f, 0.022f, 0.12f, 1.12f, LT);
        foreach (float v in new[] { 0.3f, 0.62f, 0.94f }) lines.Pad(0.1f, v - 0.025f, 0.3f, v + 0.025f, 0.07f, DK);

        var vent = s.On("-x").Cut(0.11f, 0.1f, 0.35f, 1.14f, 0.045f); // the pump's louvres, the one side of the pillar that breathes
        for (int i = 0; i < 9; i++) vent.Pad(0.11f, 0.16f + i * 0.11f, 0.35f, 0.2f + i * 0.11f, 0.012f, MID);

        // The cabinet, its front corners cut.
        s.Coat = true;
        s.Raised(1.32f, 2.4f, ST, (0.02f, 0), (0.98f, 0), (0.98f, 0.42f), (0.9f, 0.5f), (0.1f, 0.5f), (0.02f, 0.42f));
        s.Coat = false;
        s.Plane(0.02f, 1.32f, 0, 0.98f, 2.4f, 0.5f);
        var front = s.On("+z", "upturned vials, the injector's cup");
        var rack = front.Cut(0.15f, 0.06f, 0.81f, 0.62f, 0.18f);
        rack.Pad(0.15f, 0.06f, 0.81f, 0.13f, 0.15f);
        for (int i = 0; i < 5; i++)
        {
            float u = 0.48f + (i - 2) * 0.125f;
            rack.Turned(false, u, 0.075f, WHT, 18, (0.13f, 0.034f), (0.17f, 0.034f), (0.17f, 0.022f), (0.21f, 0.022f), (0.26f, 0.052f), (0.55f, 0.052f), (0.57f, 0.043f)).Rod(false, u, 0.075f, 0.057f, 0.34f, 0.45f, MID);
        }
        SignSeat(front, 0.3f, 0.68f);

        // The back: the vials' feed chain round its two wheels, each link a vial.
        var feed = s.On("-z", "the vials' feed chain").Cut(0.15f, 0.28f, 0.81f, 0.82f, 0.12f);
        const float fv = 0.55f, fr = 0.1f;
        (float U, float V, float R)[] wheels = { (0.39f, fv, fr), (0.57f, fv, fr) };
        feed.Belt(0, 0.03f, 0.045f, DK, wheels);
        foreach (var w in wheels) feed.Gear(w.U, w.V, 0.06f, 0.042f, 10, 0.05f).Disc(w.U, w.V, 0.03f, 0.085f, LT, 6);
        void Fed(float u, float v, float a)
        {
            float c = MathF.Cos(a), q = MathF.Sin(a);
            feed.Bar(u + 0.125f * c, v + 0.125f * q, u + 0.205f * c, v + 0.205f * q, 0.05f, 0.05f, 0.075f, WHT).Bar(u + 0.205f * c, v + 0.205f * q, u + 0.228f * c, v + 0.228f * q, 0.028f, 0.028f, 0.06f, DK);
        }
        for (int i = 0; i < 6; i++) { Fed(wheels[1].U, fv, MathF.PI * (i / 5f - 0.5f)); Fed(wheels[0].U, fv, MathF.PI * (i / 5f + 0.5f)); }
        Fed(0.48f, fv, MathF.PI / 2); Fed(0.48f, fv, -MathF.PI / 2);

        // Left: the spent vials, lying in their bin; right: the regulator and its gauges; on top the loading lid.
        var bin = s.On("-x", "spent vials in their bin").Cut(0.05f, 0.1f, 0.39f, 0.92f, 0.13f);
        bin.Pad(0.05f, 0.1f, 0.39f, 0.22f, 0.11f, MID).Pad(0.15f, 0.145f, 0.29f, 0.175f, 0.122f, LT);
        for (int i = 0; i < 6; i++)
        {
            var vial = new[] { (0.08f, 0.046f), (0.25f, 0.046f), (0.285f, 0.02f), (0.31f, 0.02f), (0.31f, 0.03f), (0.35f, 0.03f) };
            bin.Turned(true, 0.275f + i * 0.104f, 0.07f, WHT, 16, i % 2 == 0 ? vial : vial.Reverse().Select(p => (0.43f - p.Item1, p.Item2)).ToArray());
        }
        var gauges = s.On("+x", "the pressure regulator, two gauges").Cut(0.12f, 0.1f, 0.46f, 0.98f, 0.15f);
        foreach (var (v, a) in new[] { (0.85f, 2.2f), (0.64f, 0.9f) })
            gauges.Disc(0.29f, v, 0.07f, 0.06f, WHT).Ring(0.29f, v, 0.07f, 0.092f, 0.1f).Bar(0.29f, v, 0.29f + 0.055f * MathF.Cos(a), v + 0.055f * MathF.Sin(a), 0.022f, 0.02f, 0.085f);
        gauges.Rod(false, 0.29f, 0.1f, 0.02f, 0.43f, 0.552f, LT).Pad(0.2f, 0.29f, 0.38f, 0.45f, 0.08f, MID).Ring(0.29f, 0.37f, 0.062f, 0.086f, 0.135f).Spokes(0.29f, 0.37f, 0.01f, 0.066f, 3, 0.024f, 0.024f, 0.125f, MathF.PI / 2).Disc(0.29f, 0.37f, 0.026f, 0.14f, LT)
            .Hose(0.02f, LT, 0.05f, (0.2f, 0.37f, 0.1f), (0.16f, 0.37f, 0.1f), (0.16f, 0.1f, 0.1f)).Hose(0.02f, LT, 0.05f, (0.38f, 0.37f, 0.1f), (0.42f, 0.37f, 0.1f), (0.42f, 0.1f, 0.1f));
        var lid = s.On("+y", "the loading lid over the five vials").Cut(0.1f, 0.1f, 0.86f, 0.44f, 0.08f);
        lid.Pad(0.13f, 0.13f, 0.83f, 0.385f, 0.03f, MID);
        for (int i = 0; i < 5; i++) lid.Ring(0.48f + (i - 2) * 0.135f, 0.27f, 0.032f, 0.054f, 0.052f, LT);
        foreach (float u in new[] { 0.2f, 0.62f }) lid.Rod(true, 0.41f, 0.035f, 0.022f, u, u + 0.14f, LT);
        lid.Pad(0.42f, 0.1f, 0.54f, 0.16f, 0.06f, LT);

        // The injector on its folded arm: shoulder, elbow, and the cup facing you.
        s.Frustum(1, 0.9f, 0.32f, 0.07f, 0.07f, 1.18f, 1.32f, DK, 20);
        s.Box(0.865f, 1.195f, 0.32f, 0.935f, 1.245f, 0.78f, LT);
        s.Frustum(1, 0.9f, 0.78f, 0.06f, 0.06f, 1.045f, 1.265f, DK, 20);
        s.Box(0.58f, 1.06f, 0.75f, 0.9f, 1.11f, 0.81f, LT);
        const float iy = 1.085f;
        s.Box(0.42f, iy - 0.075f, 0.7f, 0.58f, iy + 0.075f, 0.86f, WHT);
        s.Frustum(2, 0.5f, iy, 0.05f, 0.05f, 0.6f, 0.7f, DK, 16);
        s.Frustum(2, 0.5f, iy, 0.05f, 0.05f, 0.86f, 0.89f, DK, 16);
        s.Frustum(2, 0.5f, iy, 0.06f, 0.13f, 0.89f, 0.94f, WHT, 24);
        s.Frustum(2, 0.5f, iy, 0.14f, 0.14f, 0.94f, 0.985f, DK, 24, runsOn: true);
        s.Bore(2, 0.5f, iy, 0.07f, 0.14f, DK, 0.985f, 0.04f, 24);
        s.Frustum(1, 0.5f, 0.78f, 0.026f, 0.03f, 0.87f, iy - 0.075f, DK, 12); // its handle
        s.Hose(0.02f, LT, 0.08f, (0.4f, 1.32f, 0.483f), (0.4f, 1.18f, 0.5f), (0.46f, iy, 0.52f), (0.5f, iy, 0.6f));
    }

    // ==================================================================== C: the open frame
    /// <summary>
    /// A drip frame on two runners: fluid bags on its top bar, its tank and pump low between the posts. You take hold of the padded bar, 1.04 m up,
    /// and the scan head on its jointed arm faces your chest. No cabinet: you see through it from every side.
    /// </summary>
    static void HealingFrame(Sheet s, float W, float H, float D)
    {
        const float xl = 0.17f, xr = 0.83f, zp = 0.19f, post = 0.035f, grip = 1.04f;
        s.Face("-y", "two runners on pads, the cross beam");
        foreach (float x in new[] { 0.12f, 0.78f })
        {
            s.Box(x, 0, 0.02f, x + 0.1f, 0.08f, 0.98f, DK);
            var sole = s.On("-y").Cut(0.025f, 0.05f, 0.075f, 0.91f, 0.045f);
            foreach (float v in new[] { 0.05f, 0.42f, 0.79f }) sole.Pad(0.025f, v, 0.075f, v + 0.12f, 0.035f, MID);
        }
        s.Box(0.22f, 0, 0.1f, 0.78f, 0.08f, 0.28f, ST);
        s.On("-y").Cut(0.06f, 0.04f, 0.5f, 0.14f, 0.05f).Pad(0.1f, 0.04f, 0.46f, 0.14f, 0.02f, MID).Disc(0.16f, 0.09f, 0.028f, 0.04f, LT, 6).Disc(0.4f, 0.09f, 0.028f, 0.04f, LT, 6);
        foreach (float x in new[] { xl, xr }) s.Frustum(1, x, zp, post, post, 0.08f, 2.8f, ST, 16);
        s.Frustum(0, 2.835f, zp, post, post, 0.08f, 0.92f, ST, 16);

        // The fluid bags on the bar, each over its drip chamber and its line down.
        foreach (float x in new[] { 0.36f, 0.64f })
        {
            s.Box(x - 0.02f, 2.67f, zp - 0.012f, x + 0.02f, 2.8f, zp + 0.012f, DK);
            // Full and soft: widest at its middle, drawn in to the port below.
            s.Hull(WHT, new[] { (-0.06f, 0.04f), (-0.04f, 0.014f), (0, 0), (0.04f, 0.014f), (0.06f, 0.04f) }.SelectMany(e => new[] { (-0.04f, 2.24f), (0.04f, 2.24f), (0.1f, 2.3f), (0.115f, 2.37f), (0.115f, 2.63f), (0.08f, 2.67f), (-0.08f, 2.67f), (-0.115f, 2.63f), (-0.115f, 2.37f), (-0.1f, 2.3f) }
                .Select(p => new Vector3(x + p.Item1 * (1 - e.Item2 / 0.115f), 2.455f + (p.Item2 - 2.455f) * (1 - e.Item2 / 0.215f), zp + e.Item1))).ToArray());
            s.Fine = true;
            s.Frustum(1, x, zp, 0.014f, 0.014f, 2.19f, 2.245f, DK, 10);
            s.Frustum(1, x, zp, 0.026f, 0.026f, 2.1f, 2.19f, LT, 12);
            s.Frustum(1, x, zp, 0.012f, 0.012f, 2.02f, 2.1f, LT, 10);
            s.Fine = false;
        }

        // The control box between the posts, its front the sign's seat.
        foreach (float x in new[] { xl + post, 0.74f }) s.Box(x, 1.74f, 0.15f, x + 0.055f, 1.84f, 0.23f, DK);
        s.Box(0.26f, 1.56f, 0.06f, 0.74f, 2.02f, 0.32f, ST);
        SignSeat(s.On("+z", "a grip bar, the scan head over it"), 0.06f, 0.05f);
        var reel = s.On("-z", "the spare line on its hook; the pump").Cut(0.04f, 0.03f, 0.44f, 0.43f, 0.07f);
        const float cu = 0.24f, cv = 0.23f;
        reel.Hose(0.0125f, WHT, 0.005f, Enumerable.Range(0, 73).Select(i => { float a = MathF.Tau * i / 24 - MathF.PI / 2, r = 0.095f + 0.027f * i / 24; return (cu + r * MathF.Cos(a), cv + r * MathF.Sin(a), 0.03f); }).Prepend((cu - 0.03f, cv - 0.095f, 0.03f)).Prepend((cu - 0.03f, cv + 0.01f, 0.03f)).ToArray());
        reel.Pad(cu - 0.055f, cv, cu - 0.005f, cv + 0.07f, 0.05f);
        reel.Pad(cu - 0.025f, cv + 0.07f, cu + 0.025f, cv + 0.2f, 0.058f);
        var ports = s.On("+x", "the blood filter, its lines looped").Cut(0.05f, 0.06f, 0.18f, 0.4f, 0.05f);
        foreach (float v in new[] { 0.13f, 0.33f }) ports.Ring(0.125f, v, 0.028f, 0.048f, 0.03f, LT);
        var inlets = s.On("+y", "two bags on their bar, lines down").Cut(0.04f, 0.06f, 0.44f, 0.18f, 0.05f);
        foreach (float u in new[] { 0.1f, 0.38f }) inlets.Ring(u, 0.13f, 0.024f, 0.046f, 0.03f, LT);

        // Low: the tank in its saddles, the pump on its rail over it.
        const float ty = 0.46f, tz = 0.2f;
        foreach (float x in new[] { 0.31f, 0.63f }) { s.Box(x, 0.08f, 0.14f, x + 0.06f, 0.28f, 0.26f, DK); s.Frustum(0, ty, tz, 0.18f, 0.18f, x, x + 0.06f, DK); }
        s.Frustum(0, ty, tz, 0.09f, 0.17f, 0.23f, 0.28f, LT); s.Frustum(0, ty, tz, 0.17f, 0.17f, 0.28f, 0.72f, LT); s.Frustum(0, ty, tz, 0.17f, 0.09f, 0.72f, 0.77f, LT);
        s.Box(xl + post, 0.81f, 0.14f, xr - post, 0.86f, 0.24f, DK);
        s.Frustum(0, 0.94f, zp, 0.08f, 0.08f, 0.26f, 0.5f, MID, 20); // resting on the rail
        s.Fine = true;
        for (int i = 0; i < 5; i++) s.Frustum(0, 0.94f, zp, 0.09f, 0.09f, 0.27f + i * 0.046f, 0.295f + i * 0.046f, DK, 20);
        s.Fine = false;
        s.Frustum(0, 0.94f, zp, 0.065f, 0.065f, 0.5f, 0.6f, LT, 20);
        s.Hose(0.018f, WHT, 0.05f, (0.55f, 0.95f, 0.255f), (0.55f, 0.95f, 0.33f), (0.55f, 0.72f, 0.33f), (0.55f, 0.7f, 0.2f), (0.55f, 0.628f, 0.2f));

        // The bar you take hold of, on two braced arms.
        foreach (float x in new[] { xl, xr })
        {
            s.Frustum(1, x, zp, 0.05f, 0.05f, grip - 0.04f, grip + 0.04f, DK, 16);
            s.Frustum(2, x, grip, 0.025f, 0.025f, 0.238f, 0.88f, ST, 14);
            s.Prism(new[] { (0.62f, zp + post), (0.69f, zp + post), (grip - 0.025f, 0.62f), (grip - 0.025f, 0.56f) }, x - 0.015f, x + 0.015f, DK);
        }
        s.Frustum(0, grip, 0.905f, 0.025f, 0.025f, 0.12f, 0.88f, ST, 14);
        foreach (float x in new[] { 0.19f, 0.57f })
        {
            s.Frustum(0, grip, 0.905f, 0.042f, 0.042f, x, x + 0.24f, DK, 18);
            s.Fine = true;
            foreach (float at in new[] { x, x + 0.215f }) s.Frustum(0, grip, 0.905f, 0.054f, 0.054f, at, at + 0.025f, MID, 18);
            s.Fine = false;
        }

        // The scan head on its jointed arm, from a rail between the posts.
        s.Box(xl + post, 1.2f, 0.15f, xr - post, 1.26f, 0.23f, DK);
        foreach (float x in new[] { 0.4f, 0.56f }) s.Box(x, 1.18f, 0.23f, x + 0.04f, 1.28f, 0.32f, DK);
        foreach (float x in new[] { 0.44f, 0.53f }) s.Link((1.23f, 0.28f), (1.5f, 0.43f), 0.028f, x, x + 0.03f, LT);
        s.Link((1.5f, 0.43f), (1.34f, 0.63f), 0.028f, 0.47f, 0.53f, LT);
        s.Fine = true;
        foreach (var (y, z, x0, x1) in new[] { (1.23f, 0.28f, 0.385f, 0.615f), (1.5f, 0.43f, 0.425f, 0.575f), (1.34f, 0.63f, 0.425f, 0.575f) }) s.Frustum(0, y, z, 0.016f, 0.016f, x0, x1, DK, 10);
        s.Fine = false;
        foreach (float x in new[] { 0.44f, 0.53f }) s.Box(x, 1.3f, 0.6f, x + 0.03f, 1.38f, 0.68f, DK);
        s.Pushed(0.68f, 0.77f, WHT, Octagon(0.27f, 1.22f, 0.73f, 1.46f, 0.05f));
        s.Plane(0.27f, 1.22f, 0.68f, 0.73f, 1.46f, 0.77f);
        var lens = s.On("+z").Cut(Octagon(0.05f, 0.05f, 0.41f, 0.19f, 0.04f), 0.05f);
        foreach (float u in new[] { 0.12f, 0.23f, 0.34f }) lens.Disc(u, 0.12f, 0.048f, 0.022f, MID).Disc(u, 0.12f, 0.028f, 0.04f, LT);

        // Left: the flow tubes, on the post; right: the blood filter, on the other.
        s.Box(0.02f, 1.14f, 0.03f, xl - post, 1.66f, 0.35f, ST);
        var flow = s.On("-x", "three flow tubes and their valves").Cut(0.03f, 0.04f, 0.29f, 0.48f, 0.09f);
        int k = 0;
        foreach (float u in new[] { 0.08f, 0.16f, 0.24f })
        {
            flow.Rod(false, u, 0.045f, 0.02f, 0.19f, 0.43f, WHT).Pad(u - 0.028f, 0.15f, u + 0.028f, 0.19f, 0.075f).Pad(u - 0.028f, 0.43f, u + 0.028f, 0.48f, 0.075f);
            float f = 0.24f + 0.055f * (k++ * 2 % 3);
            flow.Rod(false, u, 0.045f, 0.028f, f, f + 0.03f, DK).Disc(u, 0.095f, 0.032f, 0.08f, LT, 8);
        }
        s.Fine = true;
        foreach (float y in new[] { 1.22f, 1.54f }) s.Frustum(1, xl, zp, 0.05f, 0.05f, y, y + 0.05f, DK, 16); // its clamps
        s.Fine = false;
        foreach (float y in new[] { 1.25f, 1.51f }) s.Frustum(1, xr, zp, 0.05f, 0.05f, y, y + 0.04f, DK, 16); // what the filter hangs on
        const float fx = 0.928f;
        s.Frustum(1, fx, zp, 0.05f, 0.05f, 1.22f, 1.58f, WHT, 20);
        foreach (var (y0, y1, r0, r1) in new[] { (1.16f, 1.22f, 0.06f, 0.06f), (1.12f, 1.16f, 0.025f, 0.06f), (1.58f, 1.64f, 0.06f, 0.06f), (1.64f, 1.68f, 0.06f, 0.025f) }) s.Frustum(1, fx, zp, r0, r1, y0, y1, DK, 20);
        s.Hose(0.018f, WHT, 0.06f, (fx, 1.68f, zp), (fx, 1.89f, zp), (fx, 1.89f, 0.31f), (0.8f, 1.89f, 0.31f), (0.775f, 1.89f, 0.195f), (0.72f, 1.89f, 0.195f));
        s.Hose(0.018f, WHT, 0.06f, (fx, 1.12f, zp), (fx, 0.93f, zp), (fx, 0.93f, 0.31f), (0.76f, 0.95f, 0.31f), (0.69f, 0.95f, zp), (0.6f, 0.95f, zp));
    }
}
