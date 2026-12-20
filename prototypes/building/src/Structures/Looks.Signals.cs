using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace GalHack.Structures;

/// <summary>
/// Shields, scanners and comms: each tier its own machine (owner, 17 Dec: "keep the look between tiers distinct"), drawn at its own
/// size in metres, told from any side. Shields: T1 a spire, T2 three emitters, T3 a dome (its sides from the owner's approved sheet).
/// Scanners: T1 a turning dish, T2 a slotted bar, T3 a ball between two panels. Comms: T1 a mast of crossbars, T2 a flat panel, T3 a dish.
/// </summary>
public static partial class Looks
{
    const uint AERIAL = 0xc3cad5;

    /// <summary>
    /// The signs a device carries for the dangers it poses (owner, 15 Dec: "they get the warning for the danger they pose"), from its own
    /// data: radiation from what gives it off while it runs; heat beside a thruster above the first tier (owner, 15 Dec: "heat for when
    /// you're beside a unit like a t2 or higher thruster", "as well as radiation"; those two are all a thruster carries); high voltage
    /// where anything else draws, makes or banks 5 MW or more (Planning, 17 Dec); and the air sign on what makes air to breathe.
    /// </summary>
    public static IEnumerable<string> Warnings(BlockType t)
    {
        if (t.IsThruster || t.Function is "generator" or "warp-drive" or "fold-drive") yield return "radiation";
        if (t.IsThruster && TierOf(t) > 1) yield return "extreme_heat";
        if (t.IsThruster) yield break;
        if (t.Function == "capacitor" || MathF.Max(t.Power, (float)t.FullLoad) >= 5) yield return "high_voltage";
        if (t.IsLifeSupport) yield return "life_support";
    }

    /// <summary>A type's tier, as its id names it ("thruster-t2": 2), 0 for one with none.</summary>
    static int TierOf(BlockType t) => Regex.Match(t.Id, @"-t(\d)$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    public sealed partial class Sheet
    {
        readonly string[] _warnings;

        /// <summary>The device's warnings (<see cref="Warnings"/>) side by side on the last box's front, in true metres: the last ending at <paramref name="right"/>, their middles at <paramref name="mid"/>, each <paramref name="size"/> wide.</summary>
        public void Warn(float right, float mid, float size, uint on = ST)
        {
            for (int i = 0; i < _warnings.Length; i++) Sign("+z", _warnings[i], right - size / 2 - (_warnings.Length - 1 - i) * size * 1.12f, mid, size, on);
        }

        /// <summary>
        /// An open dish along an axis (see <see cref="Frustum"/>), from its back at t0 to its rim at t1: a bowl's outside in bands, its rim,
        /// and the bowl inside it, <paramref name="wall"/> thick, its deepest at <paramref name="wall"/> past t0.
        /// </summary>
        public void Dish(int axis, float c0, float c1, float r0, float r1, float t0, float t1, float wall, uint col, uint inside, int n = 32)
        {
            const int Bands = 5;
            // Both bowls are the same parabola from the middle out: the outside from r0 at its back, the inside from nothing.
            float Depth(float r, float least, float most) => MathF.Pow((r - least) / (most - least), 2);
            float Out(int k) => r0 + (r1 - r0) * k / Bands;
            for (int k = 0; k < Bands; k++)
            {
                Part band = Frustum(axis, c0, c1, Out(k), Out(k + 1), t0 + (t1 - t0) * Depth(Out(k), r0, r1), t0 + (t1 - t0) * Depth(Out(k + 1), r0, r1), col, n, caps: false);
                if (k == 0) band.Polygons.Add(Relief.Flat(Enumerable.Range(0, n).Select(i => Round(axis, c0, c1, t0, r0 * MathF.Cos(MathF.Tau * i / n), r0 * MathF.Sin(MathF.Tau * i / n))).ToArray(), -Axis(axis)));
            }
            float ri = r1 - wall, floor = t0 + wall;
            float In(int k) => ri * k / (Bands + 1);
            Vector3 At(float r, float t, int i) => Round(axis, c0, c1, t, r * MathF.Cos(MathF.Tau * i / n), r * MathF.Sin(MathF.Tau * i / n));
            Vector3 up = Axis(axis);
            var bowl = new List<Polygon>();
            for (int i = 0; i < n; i++)
            {
                bowl.Add(Relief.Facet(new[] { At(ri, t1, i), At(r1, t1, i), At(r1, t1, i + 1), At(ri, t1, i + 1) }, up));
                for (int k = 0; k <= Bands; k++)
                {
                    float a = In(k), b = In(k + 1), ta = floor + (t1 - floor) * Depth(a, 0, ri), tb = floor + (t1 - floor) * Depth(b, 0, ri);
                    bowl.Add(Relief.Facet(k == 0 ? new[] { At(0, ta, i), At(b, tb, i), At(b, tb, i + 1) } : new[] { At(a, ta, i), At(b, tb, i), At(b, tb, i + 1), At(a, ta, i + 1) }, up));
                }
            }
            Add(bowl, inside, false, detail: true);
        }

        /// <summary>The feed a dish looks at: three legs from its bowl's wall to its focus, along the dish's axis.</summary>
        public void Feed(int axis, float c0, float c1, float r, float foot, float focus, float leg)
        {
            Vector3 At(float t, float a, float b) => axis == 1 ? new Vector3(c0 + a, t, c1 + b) : new Vector3(c0 + a, c1 + b, t);
            for (int i = 0; i < 3; i++)
            {
                float a = MathF.PI / 2 + MathF.Tau * i / 3;
                Strut(At(foot, r * MathF.Cos(a), r * MathF.Sin(a)), At(focus, 0, 0), leg, leg, DK, 8);
            }
        }
    }

    // ==================================================================== SHIELDS (cyan)

    /// <summary>A shield's plinth: its box, its tier, its strength on a display, and its warning.</summary>
    static void ShieldBase(Sheet s, float h, (float U0, float V0, float U1, float V1) bar, float sign, float mid)
    {
        s.Box(0, 0, 0, s.W, h, s.D, ST); s.Tier(s.Level, h);
        s.Display(bar.U0, bar.V0, bar.U1, bar.V1).Gauge(Reading.Shield, bar.U0 + 0.05f, bar.V0 + 0.05f, bar.U1 - 0.05f, bar.V1 - 0.05f, CYN);
        s.Warn(s.W - 0.12f, mid, sign);
        s.Face("+z", "its strength, under its emitter");
    }

    /// <summary>A coil under a shield, seen from below: rings within rings, tied by straps.</summary>
    static void FieldCoil(Sheet.Side under, float u, float v, float r, float depth, int rings)
    {
        Sheet.Rec coil = under.Hole(u, v, r, depth, HB, 40);
        float pitch = r / (rings + 0.5f);
        coil.Spokes(u, v, pitch * 0.5f, r - 0.03f, 8, pitch * 0.4f, pitch * 0.4f, depth * 0.35f, MathF.PI / 8, MID);
        for (int i = 0; i < rings; i++) coil.Ring(u, v, pitch * (i + 0.75f), pitch * (i + 1.2f), depth * 0.75f, LT);
        coil.Disc(u, v, pitch * 0.45f, depth * 0.6f);
    }

    /// <summary>A louvre across a side in true metres, its slats far enough in from the recess's walls that no hairline shows beside them.</summary>
    static void Vent(Sheet.Side side, float u0, float v0, float u1, float v1, float depth, int n, float lip = 0.016f) =>
        side.Cut(u0, v0, u1, v1, depth).Louvre(true, u0, v0 + 0.022f, u1, v1 - 0.022f, n, DK, lip);

    static void ShieldT1(Sheet s, float W, float H, float D)
    {
        const float h = 0.46f;
        ShieldBase(s, h, (0.2f, 0.15f, 1.35f, 0.31f), 0.3f, 0.23f);

        // The spire: an insulator's sheds up to a lit point, fed at its foot from four posts.
        s.Frustum(1, 1, 1, 0.6f, 0.5f, h, 0.55f, DK, 32);
        s.Frustum(1, 1, 1, 0.3f, 0.12f, 0.55f, 0.88f, AERIAL, 28);
        for (int i = 0; i < 4; i++) { float t = 0.58f + i * 0.075f, r = 0.42f - i * 0.065f; s.Frustum(1, 1, 1, r, r - 0.06f, t, t + 0.035f, LT, 28); }
        s.Frustum(1, 1, 1, 0.15f, 0.02f, 0.88f, 0.985f, CYN, 20, glow: true);
        foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                s.Frustum(1, 1 + x * 0.78f, 1 + z * 0.78f, 0.09f, 0.07f, h, 0.62f, LT, 16);
                s.Frustum(1, 1 + x * 0.78f, 1 + z * 0.78f, 0.045f, 0.045f, 0.62f, 0.67f, AMB, 12);
                s.Hose(0.022f, DP, 0.04f, (1 + x * 0.73f, 0.505f, 1 + z * 0.73f), (1 + x * 0.38f, 0.505f, 1 + z * 0.38f));
            }
        s.Face("+y", "the spire, its four feeds");

        var back = s.Face("-z", "the power coupling, a cable each way").Cut(0.5f, 0.14f, 1.5f, 0.38f, 0.2f);
        foreach (var (a, b) in new[] { (0.5f, 0.9f), (1.1f, 1.5f) }) back.Rod(true, 0.26f, 0.1f, 0.05f, a, b, DK);
        back.Disc(1, 0.26f, 0.095f, 0.08f, MID).Ring(1, 0.26f, 0.058f, 0.088f, 0.17f, LT).Disc(1, 0.26f, 0.035f, 0.14f, AMB);
        s.Face("-x", "its coil, on its side").Cut(0.3f, 0.14f, 1.7f, 0.38f, 0.2f).Finned(true, 0.26f, 0.125f, 0.05f, 0.095f, 0.3f, 1.7f, 12, 0.05f, LT);
        Vent(s.Face("+x", "the cooling louvre"), 0.3f, 0.14f, 1.7f, 0.38f, 0.1f, 4);
        FieldCoil(s.Face("-y", "the field coil, ring in ring"), 1, 1, 0.8f, 0.1f, 4);
    }

    static void ShieldT2(Sheet s, float W, float H, float D)
    {
        const float h = 1f;
        ShieldBase(s, h, (0.2f, 0.15f, 2.3f, 0.37f), 0.42f, 0.5f);
        var at = new[] { (X: 0.78f, Z: 0.78f), (X: 2.22f, Z: 0.78f), (X: 1.5f, Z: 2.2f) };

        // Three emitters, sheds up to a lit cap, each fed from the junction between them.
        s.Frustum(1, 1.5f, 1.27f, 0.26f, 0.26f, h, 1.16f, MID, 6); s.Frustum(1, 1.5f, 1.27f, 0.14f, 0.1f, 1.16f, 1.26f, DK, 6);
        foreach (var (x, z) in at)
        {
            s.Frustum(1, x, z, 0.46f, 0.42f, h, 1.08f, DK, 28);
            s.Frustum(1, x, z, 0.3f, 0.17f, 1.08f, 1.76f, AERIAL, 24);
            for (int i = 0; i < 4; i++) { float t = 1.18f + i * 0.14f, r = 0.4f - i * 0.04f; s.Frustum(1, x, z, r, r - 0.07f, t, t + 0.05f, LT, 24); }
            s.Frustum(1, x, z, 0.22f, 0.13f, 1.76f, 1.97f, CYN, 20, glow: true);
            Vector2 d = Vector2.Normalize(new Vector2(x - 1.5f, z - 1.27f)), a = new Vector2(1.5f, 1.27f) + d * 0.2f, b = new Vector2(x, z) - d * 0.28f;
            s.Hose(0.045f, DP, 0.05f, (a.X, 1.09f, a.Y), (b.X, 1.09f, b.Y));
        }
        s.Face("+y", "three emitters, fed from one junction");

        var back = s.Face("-z", "three feeds, one to an emitter").Cut(0.5f, 0.2f, 2.5f, 0.85f, 0.28f);
        foreach (float u in new[] { 0.85f, 1.5f, 2.15f })
            back.Rod(false, u, 0.16f, 0.07f, 0.42f, 0.85f, DK).Disc(u, 0.42f, 0.2f, 0.1f, MID).Ring(u, 0.42f, 0.12f, 0.18f, 0.24f, LT).Disc(u, 0.42f, 0.07f, 0.2f, AMB);
        var left = s.Face("-x", "two of its coils, one over the other").Cut(0.4f, 0.2f, 2.6f, 0.88f, 0.36f);
        foreach (float v in new[] { 0.37f, 0.71f }) left.Finned(true, v, 0.17f, 0.09f, 0.15f, 0.4f, 2.6f, 12, 0.08f, LT);
        var right = s.Face("+x", "a fan, and the louvre it blows out of");
        Vent(right, 0.35f, 0.2f, 1.75f, 0.85f, 0.12f, 7);
        right.Hole(2.25f, 0.53f, 0.33f, 0.2f).Ring(2.25f, 0.53f, 0.26f, 0.3f, 0.17f, MID).Spokes(2.25f, 0.53f, 0.06f, 0.225f, 7, 0.06f, 0.13f, 0.08f, 0.2f, LT).Disc(2.25f, 0.53f, 0.09f, 0.14f);
        var under = s.Face("-y", "three field coils, one under each emitter");
        foreach (var (x, z) in at) FieldCoil(under, x, z, 0.6f, 0.15f, 3);
    }

    static void ShieldT3(Sheet s, float W, float H, float D)
    {
        const float h = 1.4f;
        ShieldBase(s, h, (0.2f, 0.2f, 3.1f, 0.5f), 0.6f, 0.7f);

        // The dome, its panels between eight ribs, under a crown.
        s.Frustum(1, 2, 2, 1.78f, 1.72f, h, 1.5f, DK, 40);
        var dome = new[] { (R: 1.66f, T: 1.5f), (R: 1.5f, T: 1.95f), (R: 1.12f, T: 2.4f), (R: 0.5f, T: 2.75f) };
        var tints = new[] { CYN, 0x61dae7u, 0x8fe6efu };
        for (int i = 0; i < 3; i++) s.Frustum(1, 2, 2, dome[i].R, dome[i + 1].R, dome[i].T, dome[i + 1].T, tints[i], 40);
        for (int k = 0; k < 8; k++)
        {
            float a = MathF.PI / 8 + k * MathF.Tau / 8;
            Vector3 o = new(MathF.Cos(a), 0, MathF.Sin(a)), side = new(-o.Z * 0.05f, 0, o.X * 0.05f), mid = new(2, 0, 2);
            for (int i = 0; i < 3; i++)
                s.Hull(DK, new[] { dome[i], dome[i + 1] }.SelectMany(p => new[] { p.R - 0.06f, p.R + 0.045f }.SelectMany(r => new[] { -1, 1 }.Select(q => mid + o * r + side * q + Vector3.UnitY * p.T))).ToArray());
        }
        s.Frustum(1, 2, 2, 0.6f, 0.52f, 2.75f, 2.86f, DK, 32); s.Frustum(1, 2, 2, 0.4f, 0.28f, 2.86f, 2.97f, 0xb5f1f6, 28, glow: true);
        s.Face("+y", "the dome");

        var back = s.Face("-z", "three power couplings").Cut(0.6f, 0.28f, 3.4f, 1.15f, 0.35f);
        foreach (float u in new[] { 1.1f, 2f, 2.9f })
            back.Disc(u, 0.715f, 0.36f, 0.08f, MID).Bolts(u, 0.715f, 0.31f, 8, 0.03f, 0.11f).Ring(u, 0.715f, 0.17f, 0.25f, 0.3f, LT).Disc(u, 0.715f, 0.09f, 0.26f, AMB);
        s.Face("-x", "a coil's winding, on its side").Cut(0.5f, 0.28f, 3.5f, 1.2f, 0.5f).Finned(true, 0.74f, 0.4f, 0.27f, 0.37f, 0.5f, 3.5f, 12, 0.13f, LT);
        Vent(s.Face("+x", "the cooling louvre"), 0.5f, 0.28f, 3.5f, 1.15f, 0.14f, 8);
        FieldCoil(s.Face("-y", "the field coil, ring in ring"), 2, 2, 1.75f, 0.2f, 5);
    }

    // ==================================================================== SCANNERS and COMMS (white): their feet

    /// <summary>
    /// What an aerial stands on: a box, its front a bolted hatch, its back where its cables come in, its left a vent, its right the motor
    /// that turns it or its junction box, its bottom the bolted flange round its cables (the owner's approved sheet).
    /// </summary>
    static void Foot(Sheet s, float x0, float z0, float x1, float z1, float h, int cables = 1, bool turns = false)
    {
        s.Box(x0, 0, z0, x1, h, z1, DP);
        float w = x1 - x0, d = z1 - z0, e = MathF.Min(h, MathF.Min(w, d)) * 0.16f, v = h / 2;
        s.On("+z", "its hatch").Cut(e, e, w - e, h - e, 0.02f, HW).Pad(e + MathF.Max(0.024f, e * 0.5f), e + MathF.Max(0.024f, e * 0.5f), w - e - MathF.Max(0.024f, e * 0.5f), h - e - MathF.Max(0.024f, e * 0.5f), 0.012f, MID);
        var back = s.On("-z", "its cables").Cut(e, e, w - e, h - e, e, HB);
        foreach (float u in Spread(cables, e, w - e)) back.Ring(u, v, e * 0.8f, e * 1.4f, e * 0.6f, LT).Disc(u, v, e * 0.8f, e * 0.4f, DK);
        Vent(s.On("-x", "its vent"), e, e, d - e, h - e, e * 0.5f, 4, 0.008f);
        var right = s.On("+x", turns ? "the motor that turns it" : "its junction box").Cut(e, e, d - e, h - e, e);
        if (turns) right.Disc(d / 2, v, h / 2 - e * 1.3f, e * 0.5f, MID).Disc(d / 2, v, h * 0.14f, e * 0.8f, LT, 6);
        else
            foreach (float u in Spread(3, e, d - e)) right.Pad(u - d * 0.09f, e * 2, u + d * 0.09f, h - e * 2, e * 0.5f, MID).Disc(u, v, e * 0.5f, e * 0.75f, AMB, 8);
        float r = MathF.Min(w, d) / 2 - e;
        s.On("-y", "its foot, bolted round its cables").Cut(e, e, w - e, d - e, e * 0.9f, HW)
            .Bolts(w / 2, d / 2, r, 4, e * 0.35f, e * 0.5f, MathF.PI / 4).Ring(w / 2, d / 2, r * 0.45f, r * 0.62f, e * 0.6f, MID).Disc(w / 2, d / 2, r * 0.3f, e * 0.4f, DK);
    }

    static void ScannerT1(Sheet s, float W, float H, float D)
    {
        Foot(s, 0.24f, 0.24f, 0.76f, 0.76f, 0.24f, turns: true);
        s.Frustum(1, 0.5f, 0.5f, 0.17f, 0.15f, 0.24f, 0.29f, LT, 24); s.Frustum(1, 0.5f, 0.5f, 0.085f, 0.07f, 0.29f, 0.5f, DK, 16);
        s.Moving = PartMotion.Spin(s.Point(0.5f, 0, 0.5f), s.Axis(1), 0.8f); // the dish turns
        s.Box(0.4f, 0.36f, 0.57f, 0.6f, 0.46f, 0.68f, MID);                 // its receiver, riding with it
        s.Dish(1, 0.5f, 0.5f, 0.1f, 0.47f, 0.5f, 0.74f, 0.02f, AERIAL, LT);
        s.Feed(1, 0.5f, 0.5f, 0.3f, 0.595f, 0.9f, 0.009f);
        s.Frustum(1, 0.5f, 0.5f, 0.03f, 0.05f, 0.86f, 0.95f, WHT, 12);
        s.Moving = null;
        s.Face("+y", "the dish");
    }

    static void ScannerT2(Sheet s, float W, float H, float D)
    {
        Foot(s, 1.05f, 0.1f, 1.95f, 0.9f, 0.42f, 2);
        s.Frustum(1, 1.5f, 0.5f, 0.27f, 0.22f, 0.42f, 0.52f, LT, 28); s.Frustum(1, 1.5f, 0.5f, 0.15f, 0.13f, 0.52f, 1.0f, DK, 20);
        s.Box(1.2f, 1.0f, 0.2f, 1.8f, 1.16f, 0.8f, MID); // the saddle the bar lies on

        // The bar: a slotted face, its beam swept along it; waveguides on its back.
        s.Box(0.04f, 1.16f, 0.16f, 2.96f, 1.96f, 0.84f, AERIAL);
        var front = s.On("+z", "the slotted face, its beam sweeping").Cut(0.1f, 0.1f, 2.82f, 0.7f, 0.16f);
        foreach (float u in Spread(17, 0.14f, 2.78f)) front.Pad(u - 0.045f, 0.16f, u + 0.045f, 0.64f, 0.05f, LT);
        s.Moving = PartMotion.Slide(s.Vector(1.28f, 0, 0), 1.1f, 0); // out and back along the whole face, clear of the slots
        front.Gem(WHT, true, new[] { 1.43f, 1.49f }.SelectMany(u => new[] { 0.13f, 0.67f }.SelectMany(v => new[] { 0.03f, 0.07f }.Select(w => (u, v, w)))).ToArray());
        s.Moving = null;
        var back = s.On("-z", "its waveguide, a branch to each part of it").Cut(0.1f, 0.1f, 2.82f, 0.7f, 0.16f);
        back.Pad(0.1f, 0.16f, 2.82f, 0.28f, 0.12f, MID);
        foreach (float u in Spread(6, 0.2f, 2.72f)) back.Pad(u - 0.05f, 0.28f, u + 0.05f, 0.56f, 0.09f, LT).Disc(u, 0.56f, 0.085f, 0.13f, DK, 6);
        s.On("-x").Cut(0.08f, 0.1f, 0.6f, 0.7f, 0.05f, HW).Disc(0.34f, 0.4f, 0.17f, 0.03f, MID).Bolts(0.34f, 0.4f, 0.21f, 6, 0.02f, 0.025f);
        Vent(s.On("+x"), 0.08f, 0.1f, 0.6f, 0.7f, 0.05f, 6);
        var top = s.On("+y", "the bar's cooling fins").Cut(0.12f, 0.1f, 2.8f, 0.58f, 0.08f);
        foreach (float u in Spread(24, 0.12f, 2.8f)) top.Pad(u - 0.018f, 0.1f, u + 0.018f, 0.58f, 0.065f, MID);
    }

    static void ScannerT3(Sheet s, float W, float H, float D)
    {
        Foot(s, 0.75f, 0.08f, 2.25f, 0.92f, 0.5f, 3, true);
        s.Frustum(1, 1.5f, 0.5f, 0.34f, 0.28f, 0.5f, 0.62f, LT, 28); s.Frustum(1, 1.5f, 0.5f, 0.2f, 0.16f, 0.62f, 1.5f, DK, 20);

        // The ball on its mast, a collar turning under it.
        s.Moving = PartMotion.Spin(s.Point(1.5f, 0, 0.5f), s.Axis(1), 1.2f);
        s.Frustum(1, 1.5f, 0.5f, 0.3f, 0.3f, 1.39f, 1.46f, MID, 24);
        for (int i = 0; i < 3; i++) { float a = MathF.Tau * i / 3, x = 1.5f + 0.3f * MathF.Cos(a), z = 0.5f + 0.3f * MathF.Sin(a); s.Frustum(1, x, z, 0.06f, 0.06f, 1.37f, 1.48f, WHT, 12); }
        s.Moving = null;
        const float cy = 2.02f, r = 0.46f;
        float from = 1.5f;
        s.Frustum(1, 1.5f, 0.5f, 0.24f, 0.24f, from, from + 0.14f, DK, 24);
        float[] rise = Enumerable.Range(0, 11).Select(i => -0.94f + 1.94f * i / 10).ToArray();
        for (int i = 0; i < 10; i++) // (its foot is cut off flat, on the neck)
        {
            float R(float k) => r * MathF.Sqrt(MathF.Max(0, 1 - k * k));
            float a = i == 0 ? -0.83f : rise[i];
            s.Frustum(1, 1.5f, 0.5f, R(a), R(rise[i + 1]), cy + r * a, cy + r * rise[i + 1], i == 5 ? LT : 0xd3d9e2, 32);
        }
        s.Frustum(1, 1.5f, 0.5f, 0.03f, 0.015f, cy + r - 0.01f, 2.9f, DK, 10); s.Frustum(1, 1.5f, 0.5f, 0.035f, 0.035f, 2.9f, 2.97f, WHT, 12, glow: true);

        // Two panels on the arms either side of it.
        s.Box(0.98f, 0.85f, 0.4f, 2.02f, 1.05f, 0.6f, MID);
        foreach (int side in new[] { -1, 1 })
        {
            float x0 = side < 0 ? 0.04f : 2.02f;
            s.Box(x0, 0.7f, 0.3f, x0 + 0.94f, 2.8f, 0.7f, AERIAL);
            var face = s.On("+z", "the ball between its two panels").Cut(0.06f, 0.06f, 0.88f, 2.04f, 0.06f);
            foreach (float u in Spread(4, 0.08f, 0.86f)) foreach (float v in Spread(10, 0.08f, 2.02f)) face.Pad(u - 0.08f, v - 0.08f, u + 0.08f, v + 0.08f, 0.04f, LT);
            var back = s.On("-z", "the panels' backs, finned").Cut(0.06f, 0.06f, 0.88f, 2.04f, 0.14f);
            foreach (float u in Spread(9, 0.08f, 0.86f)) back.Pad(u - 0.016f, 0.5f, u + 0.016f, 2.0f, 0.11f, MID);
            back.Pad(0.14f, 0.12f, 0.8f, 0.42f, 0.1f, DK).Disc(0.3f, 0.27f, 0.07f, 0.125f, LT).Disc(0.64f, 0.27f, 0.07f, 0.125f, LT);
            var outer = s.On(side < 0 ? "-x" : "+x", side < 0 ? "a panel's edge, its vent" : "a panel's edge, its power pack");
            if (side < 0) { Vent(outer, 0.06f, 0.1f, 0.34f, 2.0f, 0.035f, 16, 0.008f); continue; }
            var pack = outer.Cut(0.06f, 0.1f, 0.34f, 2.0f, 0.035f);
            foreach (float v in new[] { 0.45f, 1.05f, 1.65f }) pack.Pad(0.09f, v - 0.24f, 0.31f, v + 0.24f, 0.018f, MID).Disc(0.2f, v, 0.06f, 0.028f, AMB);
        }
        s.Face("+y", "the ball's crown");
    }

    // ==================================================================== COMMS (white)

    /// <summary>A mast up from a foot's top, its cable up its back, clipped.</summary>
    static void Pole(Sheet s, float x, float z, float y0, float y1, float r0, float r1, float clips, float cable)
    {
        s.Frustum(1, x, z, r0 * 1.7f, r0 * 1.5f, y0, y0 + r0, LT, 20); s.Frustum(1, x, z, r0, r1, y0 + r0, y1, DK, 20);
        float w = z - r0 - cable * 0.9f;
        s.Hose(cable, DP, cable * 2, (x, y0, w - cable), (x, y0 + r0 * 2, w - cable), (x, y0 + (y1 - y0) * 0.5f, w), (x, y1 - clips * 0.5f, z - r1 - cable * 0.5f));
        for (float y = y0 + clips; y < y1 - clips * 0.4f; y += clips)
        {
            float r = r0 + (r1 - r0) * (y - y0) / (y1 - y0);
            s.Frustum(1, x, z, r + cable * 0.7f, r + cable * 0.7f, y, y + r0 * 0.5f, LT, 16);
        }
    }

    static void CommsT1(Sheet s, float W, float H, float D)
    {
        Foot(s, 0.22f, 0.22f, 0.78f, 0.78f, 0.3f);
        Pole(s, 0.5f, 0.5f, 0.3f, 2.8f, 0.065f, 0.045f, 0.6f, 0.018f);
        // Three crossbars, shorter going up, each a row of rods with capped ends.
        foreach (var (y, half, n) in new[] { (1.15f, 0.44f, 6), (1.72f, 0.34f, 4), (2.26f, 0.24f, 2) })
        {
            s.Box(0.5f - half, y, 0.45f, 0.5f + half, y + 0.07f, 0.55f, MID);
            foreach (int e in new[] { -1, 1 })
                for (int i = 0; i < n / 2; i++) { float x = 0.5f + e * (half - 0.04f - i * 0.13f); s.Frustum(1, x, 0.5f, 0.014f, 0.014f, y - 0.16f, y + 0.23f, LT, 8); s.Frustum(1, x, 0.5f, 0.024f, 0.024f, y + 0.23f, y + 0.26f, WHT, 8); }
        }
        s.Frustum(1, 0.5f, 0.5f, 0.08f, 0.07f, 2.8f, 2.86f, LT, 16); s.Frustum(1, 0.5f, 0.5f, 0.055f, 0.045f, 2.86f, 2.98f, WHT, 16, glow: true);
        s.Face("+y", "the mast's tip");
    }

    static void CommsT2(Sheet s, float W, float H, float D)
    {
        Foot(s, 0.18f, 0.14f, 0.82f, 0.78f, 0.4f, 2);
        Pole(s, 0.5f, 0.46f, 0.4f, 4.75f, 0.09f, 0.07f, 0.9f, 0.022f);
        // The radio behind the mast's foot, finned; its panel high on the mast's front, on two brackets.
        s.Box(0.24f, 1.0f, 0.56f, 0.76f, 1.9f, 0.86f, MID);
        var radio = s.On("+z", "the panel, and its radio under it").Cut(0.05f, 0.06f, 0.47f, 0.84f, 0.1f);
        foreach (float u in Spread(7, 0.06f, 0.46f)) radio.Pad(u - 0.01f, 0.06f, u + 0.01f, 0.84f, 0.08f, LT);
        foreach (float y in new[] { 2.85f, 4.15f }) s.Box(0.4f, y, 0.38f, 0.6f, y + 0.12f, 0.68f, LT);
        s.Box(0.04f, 2.45f, 0.68f, 0.96f, 4.55f, 0.94f, AERIAL);
        var face = s.On("+z").Cut(0.05f, 0.05f, 0.87f, 2.05f, 0.05f);
        foreach (float u in Spread(4, 0.07f, 0.85f)) foreach (float v in Spread(10, 0.07f, 2.03f)) face.Pad(u - 0.078f, v - 0.08f, u + 0.078f, v + 0.08f, 0.03f, LT);
        var back = s.On("-z", "the panel's back, ribbed").Cut(0.06f, 0.06f, 0.86f, 2.04f, 0.1f);
        foreach (float v in Spread(8, 0.06f, 2.04f)) back.Pad(0.06f, v - 0.03f, 0.86f, v + 0.03f, 0.07f, MID);
        s.Frustum(1, 0.5f, 0.46f, 0.11f, 0.1f, 4.75f, 4.83f, LT, 16); s.Frustum(1, 0.5f, 0.46f, 0.075f, 0.06f, 4.83f, 4.98f, WHT, 16, glow: true);
        s.Face("+y", "the mast's tip");
    }

    static void CommsT3(Sheet s, float W, float H, float D)
    {
        Foot(s, 0.5f, 0.3f, 2.5f, 2.3f, 0.7f, 4);
        Pole(s, 1.5f, 1.1f, 0.7f, 3.2f, 0.27f, 0.2f, 0.75f, 0.045f);
        // Ladder rungs of braces from the foot's corners, the yoke, and the dish in it.
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) s.Strut(new Vector3(1.5f + x * 0.8f, 0.7f, 1.3f + z * 0.8f), new Vector3(1.5f + x * 0.12f, 2.1f, 1.1f + z * 0.12f), 0.055f, 0.045f, MID, 12);
        s.Box(0.75f, 3.2f, 0.85f, 2.25f, 3.5f, 1.35f, MID);
        foreach (int x in new[] { -1, 1 })
        {
            float a = x < 0 ? 0.75f : 2.0f;
            s.Box(a, 3.5f, 0.9f, a + 0.25f, 4.5f, 1.3f, MID);
            s.Frustum(0, 4.3f, 1.1f, 0.17f, 0.17f, x < 0 ? 0.65f : 2.25f, x < 0 ? 0.75f : 2.35f, LT, 20); // the bearing it tips on
        }
        s.Box(1.0f, 3.85f, 0.65f, 2.0f, 4.75f, 1.45f, AERIAL);
        var works = s.On("-z", "the dish's works, in its yoke").Cut(0.1f, 0.1f, 0.9f, 0.8f, 0.2f);
        works.Disc(0.5f, 0.45f, 0.28f, 0.08f, MID).Ring(0.5f, 0.45f, 0.13f, 0.2f, 0.16f, LT).Bolts(0.5f, 0.45f, 0.24f, 8, 0.02f, 0.1f);
        s.Frustum(2, 1.5f, 4.3f, 0.4f, 0.4f, 1.45f, 1.55f, DK, 32);
        s.Dish(2, 1.5f, 4.3f, 0.34f, 1.42f, 1.55f, 2.2f, 0.05f, AERIAL, LT, 40);
        s.Feed(2, 1.5f, 4.3f, 0.9f, 1.79f, 2.75f, 0.028f);
        s.Frustum(2, 1.5f, 4.3f, 0.1f, 0.15f, 2.62f, 2.9f, WHT, 20);
        s.Face("+z", "the dish");
        s.Strut(new Vector3(1.5f, 4.75f, 0.95f), new Vector3(1.5f, 5.8f, 0.95f), 0.05f, 0.035f, DK, 12); s.Frustum(1, 1.5f, 0.95f, 0.07f, 0.055f, 5.8f, 5.97f, WHT, 16, glow: true);
        s.Face("+y", "its mast light, over the rim");
    }
}
