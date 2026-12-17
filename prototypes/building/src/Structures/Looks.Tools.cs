using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// What digs and reaps, one look per tier (owner, 17 Dec): the drill, then the mining lasers that follow it at T2 and T3, and the harvesters.
/// Each told from any side (<see cref="Sheet.On"/>): T1's drill, T2's laser and T2's harvester as on the owner's approved sheets.
/// </summary>
public static partial class Looks
{
    // ==================================================================== UTILITY (violet)
    /// <summary>Whole blocks of housing at the back; tier bars and trim on the flank, the front being the bit.</summary>
    static void Housing(Sheet s, float W, float H, float depth, int bars)
    {
        s.Coat = true; s.Box(0, 0, 0, W, H, depth, HOUSE); s.Coat = false; s.Tier(bars, H, "+x"); s.Rect("+x", 0.15f, 0.2f, depth - 0.15f, 0.34f, VIO);
    }

    /// <summary>
    /// Spikes set on a bit along z round (cx, cy), raked out and forward (owner, 12 Dec): rows evenly from t0 to t1, each of
    /// <paramref name="per"/> spikes on the bit's radius there, every other row turned half a pitch.
    /// </summary>
    static void Spikes(Sheet s, float cx, float cy, Func<float, float> radius, float t0, float t1, int rows, int per, float size)
    {
        for (int j = 0; j < rows; j++)
        {
            float t = t0 + (t1 - t0) * (j + 0.5f) / rows, r = radius(t);
            for (int i = 0; i < per; i++)
            {
                float a = MathF.Tau * (i + 0.5f * (j % 2)) / per, dx = MathF.Cos(a), dy = MathF.Sin(a);
                s.Spike(new Vector3(cx + r * dx, cy + r * dy, t), new Vector3(dx, dy, 0.8f), size * 0.4f, size, 0xe3e7ee);
            }
        }
    }

    /// <summary>T1, the drill: one spiked cone on a housing one block deep (owner, 12 Dec), the gears that turn it going round with it at the back.</summary>
    static void DrillA(Sheet s, float W, float H, float D)
    {
        Housing(s, W, H, 1, 1);
        const float c = 1.5f;
        PartMotion turn = PartMotion.Spin(s.Point(c, c, 0), s.Axis(2), 4f);
        s.Face("+z", "a spiked cone");
        Sheet.Rec gears = s.On("-z", "the gears that turn it").Hole(c, c, 1.28f, 0.35f, HB, 40).Ring(c, c, 1.07f, 1.22f, 0.2f, MID).Bolts(c, c, 1.145f, 12, 0.045f, 0.25f, 0.13f);
        s.Moving = turn;
        gears.Gear(c, c, 0.25f, 0.05f, 10, 0.22f, 0, LT).Disc(c, c, 0.12f, 0.31f, DK, 6);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, u = c + 0.66f * MathF.Cos(a), v = c + 0.66f * MathF.Sin(a);
            gears.Gear(u, v, 0.32f, 0.06f, 14, 0.17f, a + MathF.PI).Disc(u, v, 0.1f, 0.27f, DK);
        }
        s.Moving = null;
        Sheet.Rec lines = s.On("-x", "hydraulic lines").Cut(0.42f, 0.4f, 0.9f, 2.6f, 0.16f);
        foreach (float u in new[] { 0.55f, 0.77f }) lines.Rod(false, u, 0.1f, 0.065f, 0.4f, 2.6f);
        foreach (float v in new[] { 0.7f, 1.43f, 2.16f }) lines.Pad(0.45f, v, 0.87f, v + 0.14f, 0.145f);
        Vent(s.On("+x", "its motor's louvre"), 0.14f, 0.6f, 0.58f, 2.2f, 0.14f, 10);
        Sheet.Side top = s.On("+y", "lifting lugs, a hatch");
        foreach (float u in new[] { 0.6f, 2.4f }) top.Hole(u, 0.3f, 0.21f, 0.18f).Pad(u - 0.05f, 0.11f, u + 0.05f, 0.49f, 0.15f, LT);
        top.Cut(1, 0.14f, 2, 0.5f, 0.07f).Pad(1.05f, 0.19f, 1.95f, 0.45f, 0.035f, MID).Bolts(c, 0.32f, 0.36f, 2, 0.04f, 0.055f);
        Sheet.Rec grille = s.On("-y", "a grille for the spoil").Cut(0.4f, 0.5f, 2.6f, 0.88f, 0.18f);
        for (int i = 0; i < 9; i++) grille.Pad(0.5f + i * 0.235f, 0.5f, 0.6f + i * 0.235f, 0.88f, 0.15f);

        s.Moving = turn;
        s.Frustum(2, c, c, 1.35f, 0.06f, 1.0f, 4.0f, 0xc8b89a);
        foreach (float t in new[] { 1.6f, 2.3f, 3.0f }) s.Frustum(2, c, c, 1.38f * (4 - t) / 3, 1.38f * (4 - t - 0.08f) / 3, t, t + 0.08f, 0x8a7b62);
        Spikes(s, c, c, t => 1.35f * (4 - t) / 3, 1.2f, 3.7f, 6, 10, 0.16f);
        s.Moving = null;
    }

    /// <summary>
    /// T2, a mining laser: a housing two whole blocks deep, then a round ribbed barrel to a focusing head. m is half the width: every
    /// radius scales with it.
    /// </summary>
    static void Laser(Sheet s, float W, float H, float D)
    {
        float m = W / 2, cx = W / 2, cy = H / 2;
        Housing(s, W, H, 2, (int)MathF.Round(m * 2));
        ModeLights(s, "+x", 1.3f, 0.7f * H);
        s.Face("+z", "a ribbed barrel, its lens");
        s.On("-z", "the barrel's rear mirror").At(0, 0, m).Hole(1, 1, 0.8f, 0.34f, HB, 36).Ring(1, 1, 0.64f, 0.75f, 0.08f).Ring(1, 1, 0.48f, 0.6f, 0.17f, MID).Ring(1, 1, 0.32f, 0.44f, 0.25f).Disc(1, 1, 0.26f, 0.14f, LT).Bolts(1, 1, 0.54f, 3, 0.075f, 0.3f, MathF.PI / 2);
        foreach (float u in new[] { 0.23f, 1.77f }) s.On("-z").At(0, 0, m).Hole(u, 0.23f, 0.14f, 0.12f).Ring(u, 0.23f, 0.05f, 0.1f, 0.1f, LT, 16);
        s.On("-x", "the barrel in its window").Cut(0.42f, 0.45f, 1.88f, 1.55f, 0.32f).Finned(true, 1, 0.48f, 0.4f, 0.46f, 0.42f, 1.88f, 6, 0.07f, DK);
        s.On("+x", "its power unit's louvre").Cut(0.62f, 0.5f, 1.58f, 1.22f, 0.14f).Louvre(false, 0.66f, 0.5f, 1.54f, 1.22f, 7);
        Sheet.Rec tanks = s.On("+y", "two coolant tanks").Cut(0.28f, 0.14f, 1.72f, 1.64f, 0.26f);
        foreach (float u in new[] { 0.66f, 1.34f }) tanks.Tank(false, u, 0.26f, 0.23f, 0.2f, 1.36f).Rod(false, u, 0.2f, 0.06f, 1.15f, 1.52f, LT).Pad(u - 0.27f, 0.46f, u + 0.27f, 0.54f, 0.24f).Pad(u - 0.27f, 1.02f, u + 0.27f, 1.1f, 0.24f);
        tanks.Rod(true, 1.52f, 0.2f, 0.06f, 0.6f, 1.4f, LT);
        s.On("-y", "mounting rails, its power cable").Cut(0.35f, 0.45f, 1.65f, 1.85f, 0.16f).Pad(0.45f, 0.45f, 0.65f, 1.85f, 0.14f, MID).Pad(1.35f, 0.45f, 1.55f, 1.85f, 0.14f, MID)
            .Rod(false, 1, 0.1f, 0.08f, 0.45f, 1.5f, DK).Pad(0.82f, 1.45f, 1.18f, 1.75f, 0.13f).Pad(0.85f, 0.8f, 1.15f, 0.9f, 0.145f);
        s.Decal("+z", s.Disc("+z", cx, cy, 0.9f * m), DK);                                                              // the barrel's seat, inlaid in the front
        s.Frustum(2, cx, cy, 0.85f * m, 0.85f * m, 2.0f, 2.0f + 0.25f * m, DP, 24, keep: 2.0f);                              // collar
        float tip = D - 0.4f * m;
        s.Frustum(2, cx, cy, 0.6f * m, 0.45f * m, 2.0f + 0.25f * m, tip, BORE, 24);                           // barrel
        for (float t = 2.0f + 0.45f * m; t + 0.06f < tip - 0.1f; t += 0.3f * m)                                   // cooling ribs
        {
            float r = 0.6f * m - 0.15f * m * (t - 2.0f - 0.25f * m) / (tip - 2.0f - 0.25f * m);
            s.Frustum(2, cx, cy, r + 0.07f * m, r + 0.07f * m, t, t + 0.06f, DK, 24, caps: false);
        }
        s.Frustum(2, cx, cy, 0.58f * m, 0.58f * m, tip, D - 0.1f * m, DP, 24);                                   // focusing head
        s.Moving = PartMotion.Pulse(3f);                                                                              // the beam from the lens
        s.Frustum(2, cx, cy, 0.3f * m, 0.3f * m, D - 0.1f * m, D, DK, 20, glowCap: 0xc9a2ff, keep: D - 0.1f * m);                    // lens
        s.Moving = null;
    }

    /// <summary>
    /// T3, the larger mining laser (owner, 13 Dec, of the salvage laser's look: "have the scavenger laser look as an alter to the mining
    /// laser"): a housing filling the back half (its mount face), then the salvage laser's working end, as many times the gun's as the
    /// laser is wide. In its sides: the lit crystal the beam is made in, the cells that fire it, what cools it.
    /// </summary>
    static void LaserSalvage(Sheet s, float W, float H, float D)
    {
        Housing(s, W, H, D / 2, (int)MathF.Round(W)); s.Warn(W - 0.12f, H - 0.4f, 0.5f);
        s.Face("+z", "twin prongs, the emitter between");

        // Left: the crystal between its flash lamps.
        Sheet.Rec bay = s.On("-x", "its crystal between flash lamps").Cut(0.35f, 0.5f, 2.15f, 2.5f, 0.36f, DP);
        foreach (float v in new[] { 0.86f, 2.14f }) bay.Rod(true, v, 0.2f, 0.11f, 0.5f, 2f, LT).Rod(true, v, 0.2f, 0.17f, 0.35f, 0.56f, DK).Rod(true, v, 0.2f, 0.17f, 1.94f, 2.15f, DK);
        foreach (float u in new[] { 0.35f, 1.89f }) bay.Pad(u, 1.18f, u + 0.26f, 1.82f, 0.3f, MID);
        s.Moving = PartMotion.Pulse(3f);
        bay.Gem(VIO, true, Enumerable.Range(0, 6).SelectMany(i => new[] { 0.61f, 1.89f }.Select(u => (u, 1.5f + 0.2f * MathF.Cos(MathF.Tau * i / 6), 0.22f + 0.13f * MathF.Sin(MathF.Tau * i / 6)))).ToArray());
        s.Moving = null;

        // Right: three cells that fire it, under its mode lights.
        Sheet.Rec cells = s.On("+x", "the cells that fire it").Cut(0.35f, 0.5f, 2.15f, 1.65f, 0.34f);
        foreach (float u in new[] { 0.68f, 1.25f, 1.82f }) cells.Rod(false, u, 0.26f, 0.22f, 0.6f, 1.45f).Rod(false, u, 0.26f, 0.235f, 0.78f, 0.86f, COPPER).Rod(false, u, 0.26f, 0.235f, 1.18f, 1.26f, COPPER).Rod(false, u, 0.26f, 0.08f, 1.45f, 1.58f, LT);
        cells.Pad(0.6f, 1.5f, 1.9f, 1.58f, 0.12f, COPPER);

        // Back: three feeds meeting at a hub.
        Sheet.Rec feeds = s.On("-z", "three feeds to one hub").Hole(1.5f, 1.5f, 1.2f, 0.36f, HB, 40).Spokes(1.5f, 1.5f, 0.2f, 0.8f, 3, 0.24f, 0.24f, 0.16f, MathF.PI / 2, MID).Disc(1.5f, 1.5f, 0.36f, 0.24f).Disc(1.5f, 1.5f, 0.15f, 0.3f, LT, 6);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, u = 1.5f + 0.78f * MathF.Cos(a), v = 1.5f + 0.78f * MathF.Sin(a);
            feeds.Disc(u, v, 0.34f, 0.2f).Ring(u, v, 0.14f, 0.26f, 0.32f, LT);
        }

        // Top: a radiator, its fins lengthwise between two headers.
        Sheet.Rec fins = s.On("+y", "a radiator, its two headers").Cut(0.35f, 0.3f, 2.65f, 2.2f, 0.3f);
        for (int i = 0; i < 11; i++) fins.Pad(0.46f + i * 0.2f, 0.62f, 0.54f + i * 0.2f, 1.88f, 0.26f, MID);
        foreach (float v in new[] { 0.46f, 2.04f }) fins.Rod(true, v, 0.17f, 0.13f, 0.35f, 2.65f, LT);

        // Bottom: four mounts and the plug between them.
        Sheet.Side foot = s.On("-y", "four mounts round a plug");
        foreach (float u in new[] { 0.55f, 2.45f }) foreach (float v in new[] { 0.5f, 2f }) foot.Hole(u, v, 0.32f, 0.16f).Disc(u, v, 0.22f, 0.08f, MID).Disc(u, v, 0.09f, 0.13f, LT, 6);
        Sheet.Rec plug = foot.Hole(1.5f, 1.25f, 0.46f, 0.2f).Ring(1.5f, 1.25f, 0.32f, 0.4f, 0.17f, MID);
        for (int i = 0; i < 6; i++) plug.Disc(1.5f + 0.19f * MathF.Cos(MathF.Tau * i / 6), 1.25f + 0.19f * MathF.Sin(MathF.Tau * i / 6), 0.055f, 0.12f, COPPER);

        SalvageEnd(s, W, W / 2, H / 2, D / 2, D);
    }

    /// <summary>What turns a harvester's shaft, seen in its back: a chain (T1), a gearbox with a shaft to both arms (T2), or a motor each side of one gear (T3).</summary>
    static void Drive(Sheet s, int tier, float W, float H)
    {
        float c = H / 2;
        if (tier == 1)
        {
            s.On("-z", "its chain, two sprockets").Cut(0.2f, 0.12f, W - 0.2f, H - 0.12f, 0.08f).Belt(0.012f, 0.05f, 0.055f, LT, (0.62f, c, 0.24f), (2.3f, c, 0.15f)).Disc(0.62f, c, 0.24f, 0.04f, MID, 20).Disc(2.3f, c, 0.15f, 0.04f, MID, 14)
                .Disc(0.62f, c, 0.08f, 0.07f, DK, 6).Disc(2.3f, c, 0.06f, 0.07f, DK, 6).Pad(1.2f, c - 0.1f, 1.75f, c + 0.1f, 0.05f);
            return;
        }
        if (tier == 2)
        {
            Sheet.Rec box = s.On("-z", "its gearbox, a shaft to both arms").Cut(0.2f, 0.2f, W - 0.2f, H - 0.2f, 0.2f).Rod(true, c, 0.14f, 0.1f, 0.6f, W - 0.6f, LT).Stand(Octagon(W / 2 - 0.55f, 0.45f, W / 2 + 0.55f, 1.55f, 0.25f), DK, false, 0.12f)
                .Disc(W / 2, c, 0.36f, 0.16f, MID).Disc(W / 2, c, 0.15f, 0.185f, LT, 6);
            foreach (float u in new[] { 0.72f, W - 0.72f }) box.Disc(u, c, 0.42f, 0.09f).Disc(u, c, 0.24f, 0.165f, MID).Bolts(u, c, 0.33f, 8, 0.035f, 0.12f);
            foreach (float u in new[] { 1.45f, W - 1.45f }) box.Pad(u - 0.09f, 0.2f, u + 0.09f, H - 0.2f, 0.187f);
            return;
        }
        Sheet.Rec bay = s.On("-z", "a motor each side of one gear").Cut(0.3f, 0.45f, W - 0.3f, H - 0.45f, 0.29f).Gear(W / 2, c, 0.72f, 0.1f, 28, 0.14f).Disc(W / 2, c, 0.4f, 0.19f, DK).Disc(W / 2, c, 0.16f, 0.25f, LT, 6).Bolts(W / 2, c, 0.28f, 6, 0.04f, 0.22f);
        foreach (int k in new[] { -1, 1 })
        {
            float Out(float far) => W / 2 + k * far;
            (float, float) Span(float a, float b) => (MathF.Min(Out(a), Out(b)), MathF.Max(Out(a), Out(b)));
            var (m0, m1) = Span(1.45f, 2.95f); var (j0, j1) = Span(1.15f, 1.45f);
            bay.Finned(true, c, 0.5f, 0.4f, 0.46f, m0, m1, 9, 0.07f).Rod(true, c, 0.28f, 0.16f, j0, j1, LT).Pad(m0 + 0.2f, 0.45f, m0 + 0.42f, 1.05f, 0.2f).Pad(m1 - 0.42f, 0.45f, m1 - 0.2f, 1.05f, 0.2f);
        }
    }

    /// <summary>
    /// A harvester, drawn at its own size: a mount plate fills the back (the only face it seals); a shaped arm at each end runs
    /// from the plate to a bearing that holds the shaft. Nothing walls the ends or the top. Every drum, wheel and disc carries
    /// raked cutting blades round its rim (owner, 12 Dec), inside the box; B's wheels and C's discs stand close (owner, 12 Dec:
    /// "With the harvest blades, B and C should be more dense with wheels"). One look per tier (owner, 17 Dec): T1 bladed rings on a drum,
    /// turned by a chain; T2 bladed hub wheels on a shaft, turned through a gearbox; T3 toothed saw discs, turned by two motors.
    /// </summary>
    static void Harv(Sheet s, float W, float H, float D, int tier)
    {
        float m = H, big = 0.42f * m, cy = big + 0.03f * m, cz = D - big - 0.02f * m, pl = 0.13f * m, ak = 0.14f * m;
        s.Coat = true; s.Box(0, 0, 0, W, H, pl, HOUSE); s.Coat = false;                                          // mount plate, the whole back
        s.Rect("+y", 0.15f, 0.03f, W - 0.15f, 0.06f, VIO);
        for (int i = 0; i < (int)m; i++) s.Rect("+y", 0.15f + i * 0.24f, pl - 0.1f, 0.28f + i * 0.24f, pl - 0.07f, 0xf2f2f2); // tier bars along the plate's top
        var arm = new[] { (0.1f * m, pl), (cy - 0.5f * big, cz - 0.1f * big), (cy, cz + 0.5f * big), (cy + 0.5f * big, cz - 0.1f * big), (0.9f * m, pl) };
        Drive(s, tier, W, H);
        s.Coat = true; s.Prism(arm, 0, ak, HOUSE); s.Coat = false; s.Frustum(0, cy, cz, 0.3f * big, 0.3f * big, 0, ak, DP, 16, keep: 0);                 // far arm and its bearing
        // The far bearing's cap, let into the arm round the shaft.
        Sheet.Rec cap = s.Face("-x", "the shaft's bearing cap").Hole(cz, cy, 0.22f * big, 0.5f * ak).Disc(cz, cy, 0.15f * big, 0.2f * ak, MID).Disc(cz, cy, 0.06f * big, 0.42f * ak, LT, 6);
        cap.Bolts(cz, cy, 0.11f * big, 2 + 2 * tier, 0.018f * big, 0.3f * ak);
        s.Face("+x", "its lit hub");
        string drum = tier switch { 1 => "bladed rings", 2 => "bladed wheels", _ => "saw discs" };
        s.Face("+z", drum); s.Face("+y", $"{drum}, its tier"); s.Face("-y", $"{drum}, from below");
        float run = W - 2 * ak, p = tier switch { 1 => 0.22f + 0.14f * m, 2 => 0.2f + 0.1f * m, _ => 0.18f + 0.1f * m };
        int cnt = (int)((run - 0.1f * m) / p);
        var teeth = Enumerable.Range(0, cnt).Select(k => ak + (run - (cnt - 1) * p) / 2 - 0.2f * p + p * k).ToArray();
        s.Moving = PartMotion.Spin(s.Point(0, cy, cz), s.Axis(0), 3f);
        void Blades(float x0, float x1, float r0, int n, float ph = 0)
        {
            s.Fine = true;
            for (int k = 0; k < n; k++)
            {
                float a = ph + MathF.Tau * k / n, d = MathF.PI / n;
                s.Prism(new[] { (cy + r0 * MathF.Sin(a - d), cz + r0 * MathF.Cos(a - d)), (cy + r0 * MathF.Sin(a + d), cz + r0 * MathF.Cos(a + d)),
                                (cy + big * MathF.Sin(a + 1.3f * d), cz + big * MathF.Cos(a + 1.3f * d)) }, x0, x1, BLADE);
            }
            s.Fine = false;
        }
        if (tier == 1)
        {
            s.Drum(0, cy, cz, ak, W - ak, 0.6f * big, 0.8f * big, teeth, 0.4f * p, DK, 0xc8ccd4);
            for (int i = 0; i < teeth.Length; i++) Blades(teeth[i], teeth[i] + 0.4f * p, 0.78f * big, 10, i * 0.3f);
        }
        else if (tier == 2)
        {
            s.Drum(0, cy, cz, ak, W - ak, 0.3f * big, 0.55f * big, teeth.Select(t => t + 0.1f * p).ToArray(), 0.08f * p, DK, 0x8b93a3, 16);
            for (int i = 0; i < teeth.Length; i++) Blades(teeth[i] + 0.1f * p, teeth[i] + 0.18f * p, 0.53f * big, 6, i * 0.5f);
        }
        else
        {
            s.Drum(0, cy, cz, ak, W - ak, 0.25f * big, 0.84f * big, teeth.Select(t => t + 0.12f * p).ToArray(), 0.16f * p, DK, 0xc8ccd4, 18);
            foreach (float t in teeth) Blades(t + 0.12f * p, t + 0.28f * p, 0.82f * big, 16);
        }
        s.Moving = null;
        s.Coat = true; s.Prism(arm, W - ak, W, HOUSE); s.Coat = false; s.Frustum(0, cy, cz, 0.3f * big, 0.3f * big, W - ak, W, DP, 16, glowCap: VIO, keep: W - ak);
    }

    /// <summary>A mining laser's mode lights on the last box's face: violet lit in mine mode, green lit in repair (its block's other mode), the other dark.</summary>
    static void ModeLights(Sheet s, string face, float u, float v)
    {
        foreach (bool repair in new[] { false, true })
        {
            s.Mode = repair;
            s.Rect(face, u, v, u + 0.15f, v + 0.14f, VIO, !repair); s.Rect(face, u + 0.25f, v, u + 0.4f, v + 0.14f, GRN, repair);
        }
        s.Mode = null;
    }
}
