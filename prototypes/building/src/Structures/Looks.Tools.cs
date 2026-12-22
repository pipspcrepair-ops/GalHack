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
        Sheet.Rec grille = s.On("-y", "a grille for the spoil").Cut(0.3f, 0.14f, 2.7f, 0.86f, 0.18f);
        for (int i = 0; i < 9; i++) grille.Pad(0.4f + i * 0.27f, 0.14f, 0.5f + i * 0.27f, 0.86f, 0.15f);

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
        s.On("-z", "the barrel's rear mirror").At(0, 0, m).Hole(1, 1, 0.71f, 0.34f, HB, 36).Ring(1, 1, 0.63f, 0.68f, 0.08f).Ring(1, 1, 0.48f, 0.6f, 0.17f, MID).Ring(1, 1, 0.32f, 0.44f, 0.25f).Disc(1, 1, 0.26f, 0.14f, LT).Bolts(1, 1, 0.54f, 3, 0.075f, 0.3f, MathF.PI / 2);
        foreach (float u in new[] { 0.16f, 1.84f }) s.On("-z").At(0, 0, m).Hole(u, 0.16f, 0.1f, 0.12f).Ring(u, 0.16f, 0.03f, 0.07f, 0.1f, LT, 16);
        s.On("-x", "the barrel in its window").Cut(0.42f, 0.45f, 1.88f, 1.55f, 0.32f).Finned(true, 1, 0.48f, 0.4f, 0.46f, 0.42f, 1.88f, 6, 0.07f, DK);
        s.On("+x", "its power unit's louvre").Cut(0.62f, 0.5f, 1.58f, 1.22f, 0.14f).Louvre(false, 0.66f, 0.5f, 1.54f, 1.22f, 7);
        Sheet.Rec tanks = s.On("+y", "two coolant tanks").Cut(0.28f, 0.14f, 1.72f, 1.61f, 0.26f);
        foreach (float u in new[] { 0.66f, 1.34f }) tanks.Tank(false, u, 0.26f, 0.23f, 0.2f, 1.36f).Rod(false, u, 0.2f, 0.06f, 1.15f, 1.5f, LT).Pad(u - 0.27f, 0.46f, u + 0.27f, 0.54f, 0.24f).Pad(u - 0.27f, 1.02f, u + 0.27f, 1.1f, 0.24f);
        tanks.Rod(true, 1.5f, 0.2f, 0.06f, 0.6f, 1.4f, LT);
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
    /// T3, the larger mining laser, the salvage laser grown to its size (owner, 13 Dec: "have the scavenger laser look as an alter to the mining
    /// laser"; 23 Dec, of the two side by side: "The salvage lasers looks way cooler"): a mount plate, a slim body short of two blocks,
    /// then long twin prongs with nothing round them, the beam between. In its sides: the lit crystal the beam is made in, the cells that fire it, what cools it.
    /// </summary>
    static void LaserSalvage(Sheet s, float W, float H, float D)
    {
        const float k = 1.9f, c = 1.5f, front = 1.9f; // times the salvage laser's own size; its middle; where its prongs start
        s.Face("+z", "twin prongs, the emitter between");

        // Its mount: a plate over the whole back, a flange on it. In the back, three feeds meeting at a hub.
        s.Coat = true; s.Box(0, 0, 0, W, H, 0.3f, HOUSE); s.Coat = false;
        Sheet.Rec feeds = s.On("-z", "three feeds to one hub").At(0, 0, 1, 0.7f).Hole(1.5f, 1.5f, 1.2f, 0.36f, HB, 40).Spokes(1.5f, 1.5f, 0.2f, 0.8f, 3, 0.24f, 0.24f, 0.16f, MathF.PI / 2, MID).Disc(1.5f, 1.5f, 0.36f, 0.24f).Disc(1.5f, 1.5f, 0.15f, 0.3f, LT, 6);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, u = 1.5f + 0.78f * MathF.Cos(a), v = 1.5f + 0.78f * MathF.Sin(a);
            feeds.Disc(u, v, 0.34f, 0.2f).Ring(u, v, 0.14f, 0.26f, 0.32f, LT);
        }
        s.Box(0.35f, 0.35f, 0.3f, 2.65f, 2.65f, 0.5f, DP);

        // Its bed, as long as its body and no longer (owner, 23 Dec, of one under the prongs: "why is there a slab of of metal at the based of the laser???").
        // Beneath: four mounts and the plug between them.
        s.Box(c - 0.5f * k, 0.53f, 0.5f, c + 0.5f * k, 0.72f, front, DP);
        Sheet.Side foot = s.On("-y", "four mounts round a plug").At(0.125f, 0.1f, 0.55f);
        foreach (float u in new[] { 0.55f, 2.45f }) foreach (float v in new[] { 0.5f, 2f }) foot.Hole(u, v, 0.32f, 0.16f).Disc(u, v, 0.22f, 0.08f, MID).Disc(u, v, 0.09f, 0.13f, LT, 6);
        Sheet.Rec plug = foot.Hole(1.5f, 1.25f, 0.46f, 0.2f).Ring(1.5f, 1.25f, 0.32f, 0.4f, 0.17f, MID);
        for (int i = 0; i < 6; i++) plug.Disc(1.5f + 0.19f * MathF.Cos(MathF.Tau * i / 6), 1.25f + 0.19f * MathF.Sin(MathF.Tau * i / 6), 0.055f, 0.12f, COPPER);

        // Its body, its lit strip along the top.
        s.Coat = true; s.Box(c - 0.42f * k, 0.72f, 0.5f, c + 0.42f * k, 2.28f, front, HOUSE); s.Coat = false;
        s.Tier(3, 1.56f, "+x"); s.Warn(1.56f, 0.78f, 0.32f);
        ModeLights(s, "+x", 0.9f, 1.2f);
        s.Rect("+y", 0.14f, 0.12f, 0.26f, 1.28f, VIO, true);

        // Left: the crystal between its flash lamps.
        Sheet.Rec bay = s.On("-x", "its crystal between flash lamps").At(-0.09f, -0.15f, 0.62f).Cut(0.4f, 0.5f, 2.15f, 2.5f, 0.36f, DP);
        foreach (float v in new[] { 0.86f, 2.14f }) bay.Rod(true, v, 0.2f, 0.11f, 0.5f, 2f, LT).Rod(true, v, 0.2f, 0.17f, 0.4f, 0.6f, DK).Rod(true, v, 0.2f, 0.17f, 1.94f, 2.15f, DK);
        foreach (float u in new[] { 0.4f, 1.89f }) bay.Pad(u, 1.18f, u + 0.26f, 1.82f, 0.3f, MID);
        s.Moving = PartMotion.Pulse(3f);
        bay.Gem(VIO, true, Enumerable.Range(0, 6).SelectMany(i => new[] { 0.66f, 1.89f }.Select(u => (u, 1.5f + 0.2f * MathF.Cos(MathF.Tau * i / 6), 0.2f + 0.13f * MathF.Sin(MathF.Tau * i / 6)))).ToArray());
        s.Moving = null;

        // Right: three cells that fire it, under its mode lights.
        Sheet.Rec cells = s.On("+x", "the cells that fire it").At(0.03f, -0.1f, 0.55f).Cut(0.35f, 0.5f, 2.1f, 1.65f, 0.34f);
        foreach (float u in new[] { 0.68f, 1.25f, 1.82f }) cells.Rod(false, u, 0.26f, 0.22f, 0.6f, 1.45f).Rod(false, u, 0.26f, 0.235f, 0.78f, 0.86f, COPPER).Rod(false, u, 0.26f, 0.235f, 1.18f, 1.26f, COPPER).Rod(false, u, 0.26f, 0.08f, 1.45f, 1.58f, LT);
        cells.Pad(0.6f, 1.5f, 1.9f, 1.58f, 0.12f, COPPER);

        // Top: beside its strip, a radiator, its fins lengthwise between two headers.
        Sheet.Rec fins = s.On("+y", "a radiator, its two headers").At(0.185f, 0.1f, 0.5f).Cut(0.35f, 0.3f, 2.65f, 2.1f, 0.3f);
        for (int i = 0; i < 11; i++) fins.Pad(0.46f + i * 0.2f, 0.62f, 0.54f + i * 0.2f, 1.78f, 0.26f, MID);
        foreach (float v in new[] { 0.46f, 1.94f }) fins.Rod(true, v, 0.18f, 0.13f, 0.35f, 2.65f, LT);

        SalvageEnd(s, k, c, c, front, D);
    }

    /// <summary>
    /// What turns a harvester's shaft, seen in its back: a motor driving a chain to each end (T1), gearboxes on one shaft to both arms (T2),
    /// or a motor each side of one gear behind every drum (T3).
    /// </summary>
    static void Drive(Sheet s, int tier, float W, float H, int drums)
    {
        float c = H / 2;
        Sheet.Side back = s.On("-z", tier switch { 1 => "a chain to each end", 2 => "gearboxes on one long shaft", _ => "two motors on every gear" });
        if (tier == 1)
        {
            Sheet.Rec run = back.Cut(0.2f, 0.12f, W - 0.2f, H - 0.12f, 0.08f);
            foreach (int k in new[] { -1, 1 })
            {
                float far = W / 2 + k * (W / 2 - 0.62f), near = W / 2 + k * 0.62f, mid = (far + near) / 2;
                run.Belt(0, 0.04f, 0.055f, LT, (far, c, 0.24f), (near, c, 0.15f)).Disc(far, c, 0.245f, 0.04f, MID, 20).Disc(near, c, 0.155f, 0.04f, MID, 14)
                    .Disc(far, c, 0.08f, 0.07f, DK, 6).Disc(near, c, 0.06f, 0.07f, DK, 6);
                foreach (float u in new[] { mid - 0.75f, mid + 0.45f }) run.Pad(u, c - 0.07f, u + 0.3f, c + 0.07f, 0.05f);
            }
            run.Pad(W / 2 - 0.3f, 0.2f, W / 2 + 0.3f, H - 0.2f, 0.06f);
            return;
        }
        float span = W / drums;
        if (tier == 2)
        {
            Sheet.Rec box = back.Cut(0.2f, 0.2f, W - 0.2f, H - 0.2f, 0.2f).Rod(true, c, 0.14f, 0.1f, 0.6f, W - 0.6f, LT);
            for (int i = 0; i < drums; i++)
            {
                float mid = span * (i + 0.5f);
                box.Stand(Octagon(mid - 0.55f, 0.45f, mid + 0.55f, 1.55f, 0.25f), DK, false, 0.12f).Disc(mid, c, 0.36f, 0.16f, MID).Disc(mid, c, 0.15f, 0.185f, LT, 6);
                foreach (float u in new[] { mid - 1.8f, mid + 1.8f }) box.Pad(u - 0.09f, 0.2f, u + 0.09f, H - 0.2f, 0.187f);
            }
            foreach (float u in new[] { 0.72f, W - 0.72f }) box.Disc(u, c, 0.42f, 0.09f).Disc(u, c, 0.24f, 0.165f, MID).Bolts(u, c, 0.33f, 8, 0.035f, 0.12f);
            return;
        }
        for (int i = 0; i < drums; i++)
        {
            float mid = span * (i + 0.5f);
            Sheet.Rec bay = back.Cut(mid - span / 2 + 0.4f, 0.45f, mid + span / 2 - 0.4f, H - 0.45f, 0.29f).Gear(mid, c, 0.72f, 0.1f, 28, 0.14f).Disc(mid, c, 0.4f, 0.19f, DK).Disc(mid, c, 0.16f, 0.25f, LT, 6).Bolts(mid, c, 0.28f, 6, 0.04f, 0.22f);
            foreach (int k in new[] { -1, 1 })
            {
                (float, float) Span(float near, float far) => k > 0 ? (mid + near, mid + far) : (mid - far, mid - near);
                var (m0, m1) = Span(1.65f, 3.25f); var (j0, j1) = Span(0.86f, 1.65f);
                bay.Finned(true, c, 0.5f, 0.4f, 0.46f, m0, m1, 9, 0.07f).Rod(true, c, 0.28f, 0.16f, j0, j1, LT).Pad(m0 + 0.2f, 0.45f, m0 + 0.42f, 1.2f, 0.2f).Pad(m1 - 0.42f, 0.45f, m1 - 0.2f, 1.2f, 0.2f);
            }
        }
    }

    /// <summary>
    /// A harvester, drawn at its own size: a mount plate fills the back (the only face it seals); a shaped arm at each end runs
    /// from the plate to a bearing that holds the shaft. Nothing walls the ends or the top. Every drum, wheel and disc carries
    /// raked cutting blades round its rim (owner, 12 Dec), inside the box; B's wheels and C's discs stand close (owner, 12 Dec:
    /// "With the harvest blades, B and C should be more dense with wheels"). One look per tier (owner, 17 Dec): T1 bladed rings on a drum,
    /// T2 bladed hub wheels on a shaft, T3 toothed saw discs. 8, 16 and 24 m wide (owner, 17 Dec): a drum to every 8 m, an arm with
    /// its bearing between one and the next.
    /// </summary>
    static void Harv(Sheet s, float W, float H, float D, int tier)
    {
        float m = H, big = 0.42f * m, cy = big + 0.03f * m, cz = D - big - 0.02f * m, pl = 0.13f * m, ak = 0.14f * m;
        s.Coat = true; s.Box(0, 0, 0, W, H, pl, HOUSE); s.Coat = false;                                          // mount plate, the whole back
        s.Rect("+y", 0.15f, 0.03f, W - 0.15f, 0.06f, VIO);
        for (int i = 0; i < (int)m; i++) s.Rect("+y", 0.15f + i * 0.24f, pl - 0.1f, 0.28f + i * 0.24f, pl - 0.07f, 0xf2f2f2); // tier bars along the plate's top
        var arm = new[] { (0.1f * m, pl), (cy - 0.5f * big, cz - 0.1f * big), (cy, cz + 0.5f * big), (cy + 0.5f * big, cz - 0.1f * big), (0.9f * m, pl) };
        s.Warn(W - ak - 0.1f, (cy + big + H) / 2, 0.8f * (H - cy - big), HOUSE); // over the blades, where they are faced
        int drums = Math.Max(1, (int)MathF.Round(W / 8f));
        Drive(s, tier, W, H, drums);
        // An arm at each end and one between every two drums, each with its bearing.
        float[] arms = Enumerable.Range(0, drums + 1).Select(i => i == 0 ? 0f : i == drums ? W - ak : W * i / drums - ak / 2).ToArray();
        for (int i = 0; i <= drums; i++)
        {
            s.Coat = true; s.Prism(arm, arms[i], arms[i] + ak, HOUSE); s.Coat = false;
            s.Frustum(0, cy, cz, 0.3f * big, 0.3f * big, arms[i], arms[i] + ak, DP, 16, glowCap: i == drums ? VIO : null, keep: i == drums ? arms[i] : 0);
        }
        // The far bearing's cap, let into the arm round the shaft.
        Sheet.Rec cap = s.Face("-x", "the shaft's bearing cap").Hole(cz, cy, 0.22f * big, 0.5f * ak).Disc(cz, cy, 0.15f * big, 0.2f * ak, MID).Disc(cz, cy, 0.06f * big, 0.42f * ak, LT, 6);
        cap.Bolts(cz, cy, 0.11f * big, 2 + 2 * tier, 0.018f * big, 0.3f * ak);
        s.Face("+x", "its lit hub");
        string drum = tier switch { 1 => "bladed rings", 2 => "bladed wheels", _ => "saw discs" };
        s.Face("+z", drum); s.Face("+y", $"{drum}, its tier"); s.Face("-y", $"{drum}, from below");
        float p = tier switch { 1 => 0.22f + 0.14f * m, 2 => 0.2f + 0.1f * m, _ => 0.18f + 0.1f * m };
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
        // Each drum's shaft, and its rings, wheels or discs round it: how thick along it, their rim, the blades on it.
        var (shaft, rim, thick, steps, n, turn) = tier switch { 1 => (0.6f, 0.8f, 0.4f, 14, 10, 0.3f), 2 => (0.3f, 0.55f, 0.08f, 16, 6, 0.5f), _ => (0.25f, 0.84f, 0.16f, 18, 16, 0f) };
        for (int d = 0; d < drums; d++)
        {
            float x0 = arms[d] + ak, x1 = arms[d + 1], run = x1 - x0;
            int cnt = (int)((run - 0.1f * m) / p);
            s.Frustum(0, cy, cz, shaft * big, shaft * big, x0, x1, DK, steps);
            for (int i = 0; i < cnt; i++)
            {
                float at = x0 + (run - (cnt - 1) * p - thick * p) / 2 + p * i;
                s.Fine = true; s.Frustum(0, cy, cz, rim * big, rim * big, at, at + thick * p, tier == 2 ? 0x8b93a3u : 0xc8ccd4u, steps); s.Fine = false;
                Blades(at, at + thick * p, (rim - 0.02f) * big, n, i * turn);
            }
        }
        s.Moving = null;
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
