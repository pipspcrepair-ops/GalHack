using System;
using System.Linq;
using System.Numerics;

namespace GalHack.Structures;

/// <summary>
/// The salvage laser and the T3 mining laser: one machine at two sizes, each drawn at its own, in three styles (owner, 28 Dec, of blades, rails
/// and jaws: "A default, others as alts"). Two prongs reach past an emitter, one above and one below, with the bare beam between them and nothing under them
/// (owner, 23 Dec: "way cooler"; "why is there a slab of of metal at the based of the laser???"); its lens is lit and has no bore (13 Dec: "lasers don't").
/// </summary>
public static partial class Looks
{
    enum Prongs { Blades, Rails, Jaws }

    static void LaserBlades(Sheet s, float W, float H, float D) => LargeLaser(s, W, H, D, Prongs.Blades);
    static void LaserRails(Sheet s, float W, float H, float D) => LargeLaser(s, W, H, D, Prongs.Rails);
    static void LaserJaws(Sheet s, float W, float H, float D) => LargeLaser(s, W, H, D, Prongs.Jaws);

    public sealed partial class Sheet
    {
        /// <summary>The middle of a fixed laser's lens (box units), where its beam leaves it: named by the piece that draws it (<see cref="Emitter"/>).</summary>
        public Vector3? Lens;

        /// <summary>Draws a lit piece once for each of its block's modes, in the colour its beam has in it; only the one of the mode it is in shows, as its mode lights do.</summary>
        public void AsItsBeam(Action<uint> draw)
        {
            foreach (bool repair in new[] { false, true })
            {
                Mode = repair;
                draw(BeamColour(repair));
            }
            Mode = null;
        }
    }

    /// <summary>
    /// The colour of a laser's beam, and so of its lens and of the lit bar between its prongs: violet while it mines, green while it repairs (its block's
    /// other mode). The game draws its beam in it too (StructureWork), so the three never part.
    /// </summary>
    public static uint BeamColour(bool repair) => repair ? 0x59ff80u : 0xc9a3ffu;

    // ---- the pieces: each lies about the bore line (x, y), a prong above it (side 1) or below it (side -1)

    /// <summary>A prong's cross-section: half its width, and how far off the bore line it starts and ends.</summary>
    readonly record struct Section(float X, float In, float Out)
    {
        /// <summary>The section part of the way to another, <paramref name="more"/> larger all round (a band about the prong).</summary>
        public Section To(in Section b, float t, float more = 0f) => new(X + (b.X - X) * t + more, In + (b.In - In) * t - more, Out + (b.Out - Out) * t + more);
    }

    /// <summary>A convex piece from one section at z0 to another at z1.</summary>
    static void Taper(Sheet s, float x, float y, int side, float z0, in Section a, float z1, in Section b, uint col)
    {
        Vector3 P(float dx, float dy, float z) => new(x + dx, y + side * dy, z);
        s.Hull(col, P(-a.X, a.In, z0), P(a.X, a.In, z0), P(-a.X, a.Out, z0), P(a.X, a.Out, z0), P(-b.X, b.In, z1), P(b.X, b.In, z1), P(-b.X, b.Out, z1), P(b.X, b.Out, z1));
    }

    /// <summary>A step in a body's front or on its mount, square about the bore line: from half its sides at z0 to half its sides at z1.</summary>
    static void Step(Sheet s, float x, float y, float z0, (float X, float Y) a, float z1, (float X, float Y) b, uint col) =>
        Taper(s, x, y, 1, z0, new(a.X, -a.Y, a.Y), z1, new(b.X, -b.Y, b.Y), col);

    /// <summary>A straight bar, its middle <paramref name="dx"/> off the bore line.</summary>
    static void Straight(Sheet s, float x, float y, int side, float dx, in Section a, float z0, float z1, uint col) => Taper(s, x + dx, y, side, z0, a, z1, a, col);

    /// <summary>
    /// The emitter: a ribbed barrel stepped down to a lit lens in a collar, the lens at z1, and the beam from it to just short of the box's front (<paramref name="front"/>).
    /// It names the lens as the place the beam leaves, so the game's own beam starts there whatever the style or the size.
    /// </summary>
    static void Emitter(Sheet s, float x, float y, float r, float z0, float z1, int ribs, float front)
    {
        const int Round = 16; // (seven or eight rings and a lens to a laser: at 24 sides each they were a fifth of it)
        float len = z1 - z0, foot = z0 + 0.16f * len, collar = z1 - 0.18f * len;
        s.Frustum(2, x, y, r * 1.35f, r * 1.2f, z0, foot, DP, Round);
        s.Frustum(2, x, y, r, r * 0.82f, foot, collar, BORE, Round);
        for (int i = 0; i < ribs; i++)
        {
            float t = z0 + len * (0.27f + 0.5f * i / ribs);
            s.Frustum(2, x, y, r * 1.14f, r * 1.14f, t, t + 0.225f * len / ribs, i % 2 == 0 ? COPPER : DK, Round);
        }
        s.Frustum(2, x, y, r * 1.1f, r * 0.95f, collar, z1, DP, Round, lens: true);
        s.Lens = s.Point(x, y, z1);
        Beam(s, x, y, z1, front - 0.02f);
    }

    // ---- the two sizes

    /// <summary>
    /// The salvage laser, the mining laser on a fixed mount: a receiver two blocks long, then its prongs. It is held as any fixed gun (<see cref="Hold"/>):
    /// on feet from its receiver's ends, sealing nothing, or sealed on a plate.
    /// </summary>
    static void Salvage(Sheet s, Hold hold, Prongs kind)
    {
        const float back = 0.1f, depth = 2f, D = 4f, x = Mid1, low = 0.1f, y = 0.51f; // its receiver's back and front; its prongs' tips; its bore line
        s.Box(0.08f, low, back, 0.92f, 0.92f, depth, ST);
        s.Rect("+y", 0.12f, 0.15f, 0.19f, depth - back - 0.15f, CYN, true);
        SalvageWorks(s, depth - back);
        ModeLights(s, "+x", 0.3f, 0.6f);
        if (hold == Hold.Plate) s.Face("-y", "its sealing plate");
        if (hold == Hold.Back) s.Face("-z", "its sealing plate behind");
        for (int j = 0; j < 4; j++)
        {
            FootOn(s, hold, j, 0, false, 0.17f, 0.06f, 0.5f, new[] { (0.46f, 0.13f, 0.13f, 0.36f), (0.38f, 0.1f, 0.15f, 0.33f) });
            FootOn(s, hold, j, 1, false, 0.17f, 1.6f, 1.97f, new[] { (0.46f, 0.13f, 1.77f, 1.94f), (0.38f, 0.1f, 1.79f, 1.92f) });
            if (hold == Hold.Feet) foreach (int cell in new[] { 2, 3 }) Outrigger(s, j, cell);
        }
        // Behind, the crushers' mouth stays open: four stubs from its frame's corners to the foot, a collar round it to a plate that seals.
        if (hold == Hold.Feet) s.Stands = s.Place("-z", -1, false);
        if (hold != Hold.Plate) foreach (int i in new[] { -1, 1 }) foreach (int j in new[] { -1, 1 }) s.Box(x + i * 0.375f - 0.03f, y + j * 0.375f - 0.025f, 0.03f, x + i * 0.375f + 0.03f, y + j * 0.375f + 0.025f, 0.11f, MID);
        if (hold == Hold.Feet) s.Hull(MID, new[] { (0f, 0.44f), (0.04f, 0.41f) }.SelectMany(q => new[] { -1, 1 }.SelectMany(i => new[] { new Vector3(x + i * q.Item2, y - q.Item2, q.Item1), new(x + i * q.Item2, y + q.Item2, q.Item1) })).ToArray());
        s.Stands = null;
        Mounts(s, hold, D, 0.2f, false);
        Step(s, x, y, depth, (0.42f, 0.41f), depth + 0.1f, (0.35f, 0.35f), ST);
        switch (kind)
        {
            case Prongs.Blades:
                // Two blades, deep and broad at the root and drawn to a bright tip, three copper windings round each.
                Emitter(s, x, y, 0.13f, depth, 2.55f, 4, D);
                foreach (int side in new[] { 1, -1 })
                {
                    Section root = new(0.32f, 0.2f, 0.41f), tip = new(0.09f, 0.13f, 0.2f);
                    Taper(s, x, y, side, depth, root, 3.8f, root.To(tip, 0.9f), DP);
                    foreach (float t in new[] { 0.1f, 0.2f, 0.3f }) Taper(s, x, y, side, depth + 2f * t, root.To(tip, t, 0.02f), depth + 2f * t + 0.09f, root.To(tip, t + 0.045f, 0.02f), COPPER);
                    Taper(s, x, y, side, 3.74f, root.To(tip, 0.87f, 0.022f), D, root.To(tip, 1f, 0.022f), LT);
                }
                break;
            case Prongs.Rails:
                // Each prong two rails with rungs between, a shoe across their ends.
                Emitter(s, x, y, 0.15f, depth, 2.5f, 3, D);
                foreach (int side in new[] { 1, -1 })
                {
                    foreach (float dx in new[] { -0.27f, 0.27f }) Straight(s, x, y, side, dx, new(0.06f, 0.27f, 0.39f), depth, 3.78f, DP);
                    foreach (float z in new[] { 2.32f, 2.68f, 3.04f, 3.4f }) Straight(s, x, y, side, 0, new(0.21f, 0.3f, 0.36f), z, z + 0.08f, LT);
                    Straight(s, x, y, side, 0, new(0.33f, 0.19f, 0.39f), 3.78f, D, DK);
                }
                break;
            default:
                // A pair of jaws, bowed out from the body and closing on the beam at their tips, a copper band at each bend.
                Emitter(s, x, y, 0.14f, depth, 2.62f, 3, D);
                foreach (int side in new[] { 1, -1 })
                {
                    Section a = new(0.2f, 0.18f, 0.36f), b = new(0.24f, 0.32f, 0.47f), c = new(0.2f, 0.3f, 0.45f), tip = new(0.08f, 0.1f, 0.18f);
                    Taper(s, x, y, side, depth, a, 2.5f, b, DP);
                    Taper(s, x, y, side, 2.5f, b, 3.2f, c, DK);
                    Taper(s, x, y, side, 3.2f, c, D, tip, DP);
                    Taper(s, x, y, side, 2.46f, b.To(b, 0f, 0.02f), 2.56f, b.To(c, 0.08f, 0.02f), COPPER);
                    Taper(s, x, y, side, 3.14f, b.To(c, 0.92f, 0.02f), 3.24f, c.To(tip, 0.05f, 0.02f), COPPER);
                }
                break;
        }
    }

    /// <summary>A salvage laser's foot beside its prongs: two arms from the receiver's front corners, outside them, to a bar across the pad.</summary>
    static void Outrigger(Sheet s, int j, int cell)
    {
        s.Stands = s.Place(Round4[j], cell, true);
        PadOn(s, j, 0.17f, cell + 0.3f, cell + 0.7f);
        foreach (int k in new[] { -1, 1 })
            s.Hull(MID, new[] { 1.99f, cell + 0.5f }.SelectMany(z => new[] { 0.36f, 0.41f }.SelectMany(a => new[] { Side(j, 0.355f, k * a, z), Side(j, 0.41f, k * a, z) })).ToArray());
        s.Hull(MID, new[] { cell + 0.45f, cell + 0.55f }.SelectMany(z => new[] { -1, 1 }.SelectMany(k => new[] { Side(j, 0.325f, k * 0.415f, z), Side(j, 0.4f, k * 0.415f, z), Side(j, 0.46f, k * 0.13f, z) })).ToArray());
        s.Stands = null;
    }

    /// <summary>What each side of the salvage laser's receiver shows, <paramref name="depth"/> long.</summary>
    static void SalvageWorks(Sheet s, float depth)
    {
        s.Face("+z", "prongs, emitter");
        s.Face("-y", "slag grate");
        var c = s.On("-y").Cut(0.07f, 0.4f, 0.77f, depth - 0.45f, 0.038f);
        for (int i = 0; i < 5; i++) c.Pad(0.11f + i * 0.14f, 0.4f, 0.17f + i * 0.14f, depth - 0.45f, 0.018f);
        for (int i = 0; i < 4; i++) { float v = 0.5f + i * (depth - 1.11f) / 3; c.Pad(0.07f, v, 0.77f, v + 0.06f, 0.03f, MID); }
        s.Face("+x", "mode lights, scrap screw");
        s.On("+x").Cut(0.25f, 0.06f, depth - 0.42f, 0.53f, 0.24f).Finned(true, 0.29f, 0.24f, 0.07f, 0.215f, 0.25f, depth - 0.42f, 7, 0.1f, MID, foot: 0.08f, steps: 10);
        s.Face("-x", "pump and its ribbed hose");
        var l = s.On("-x").Cut(0.42f, 0.06f, depth - 0.25f, 0.68f, 0.24f);
        l.Disc(0.8f, 0.36f, 0.26f, 0.1f, MID, 14).Disc(0.8f, 0.36f, 0.12f, 0.16f, n: 10).Disc(0.8f, 0.36f, 0.05f, 0.21f, LT, 8).Bolts(0.8f, 0.36f, 0.2f, 8, 0.03f, 0.135f).Finned(true, 0.2f, 0.16f, 0.09f, 0.125f, 1.0f, depth - 0.25f, 7, 0.05f, DK, steps: 10);
        s.Face("-z", "crusher's toothed rollers");
        var b = s.On("-z").Cut(0.08f, 0.06f, 0.76f, 0.76f, 0.26f);
        b.Finned(true, 0.25f, 0.2f, 0.085f, 0.18f, 0.08f, 0.76f, 3, 0.1f, MID, foot: 0.12f, steps: 10).Finned(true, 0.57f, 0.2f, 0.085f, 0.18f, 0.19f, 0.65f, 2, 0.1f, MID, foot: 0.12f, steps: 10);
        s.Face("+y", "its power cable, clipped");
        var t = s.On("+y").Cut(0.36f, 0.25f, 0.66f, depth - 0.35f, 0.09f);
        t.Rod(false, 0.51f, 0.075f, 0.055f, 0.25f, depth - 0.35f, DK);
        for (int i = 0; i < 4; i++) { float v = 0.4f + i * (depth - 1.15f) / 3; t.Pad(0.4f, v, 0.62f, v + 0.08f, 0.078f, LT); }
    }

    /// <summary>A laser's beam, from its emitter to the prongs' tips: fine and lit, pulsing.</summary>
    static void Beam(Sheet s, float x, float y, float z0, float z1)
    {
        var moving = s.Moving;
        s.Moving = moving ?? PartMotion.Pulse(3f);
        s.Fine = true;
        s.AsItsBeam(colour => s.Box(x - 0.03f, y - 0.03f, z0, x + 0.03f, y + 0.03f, z1, colour, glow: true));
        s.Fine = false;
        s.Moving = moving;
    }

    /// <summary>The T3 mining laser: a mount plate over its back, a slim body on a sloped plinth, a stepped front, then its prongs.</summary>
    static void LargeLaser(Sheet s, float W, float H, float D, Prongs kind)
    {
        const float c = 1.5f, front = 1.9f, z0 = 2.12f, lens = 3.05f; // its middle; where its body ends, and its bezel; its lens
        LargeBody(s, W, H, c, front);
        s.Coat = true; Step(s, c, c, front, (0.798f, 0.78f), z0, (0.66f, 0.66f), HOUSE); s.Coat = false;
        switch (kind)
        {
            case Prongs.Blades:
                Emitter(s, c, c, 0.24f, z0, lens, 5, D);
                foreach (int side in new[] { 1, -1 })
                {
                    Section root = new(0.52f, 0.34f, 0.66f), tip = new(0.12f, 0.24f, 0.33f);
                    Taper(s, c, c, side, z0, root, 4.7f, root.To(tip, 0.896f), DP);
                    foreach (float t in new[] { 0.08f, 0.15f, 0.22f, 0.29f }) Taper(s, c, c, side, z0 + 2.88f * t, root.To(tip, t, 0.03f), z0 + 2.88f * (t + 0.035f), root.To(tip, t + 0.035f, 0.03f), COPPER);
                    Taper(s, c, c, side, 4.6f, root.To(tip, 0.861f, 0.03f), D, root.To(tip, 1f, 0.03f), LT);
                    Taper(s, c, c, side, 3.2f, new(0.05f, 0.5f, 0.6f), 4.5f, new(0.05f, 0.36f, 0.44f), DK); // a fin along its outside
                }
                break;
            case Prongs.Rails:
                Emitter(s, c, c, 0.28f, z0, lens, 4, D);
                foreach (int side in new[] { 1, -1 })
                {
                    foreach (float dx in new[] { -0.52f, 0.52f }) Straight(s, c, c, side, dx, new(0.1f, 0.44f, 0.64f), z0, 4.66f, DP);
                    foreach (float z in new[] { 2.5f, 2.95f, 3.4f, 3.85f, 4.3f }) Straight(s, c, c, side, 0, new(0.42f, 0.48f, 0.6f), z, z + 0.12f, LT);
                    Straight(s, c, c, side, 0, new(0.62f, 0.32f, 0.64f), 4.66f, D, DK);
                    Straight(s, c, c, side, 0, new(0.16f, 0.24f, 0.32f), 4.72f, 4.94f, COPPER); // a contact in its shoe
                }
                break;
            default:
                Emitter(s, c, c, 0.27f, z0, lens, 4, D);
                foreach (int side in new[] { 1, -1 })
                {
                    Section a = new(0.34f, 0.32f, 0.64f), b = new(0.44f, 0.72f, 1.06f), d = new(0.38f, 0.74f, 1.02f), tip = new(0.12f, 0.2f, 0.34f);
                    Taper(s, c, c, side, z0, a, 2.75f, b, DP);
                    Taper(s, c, c, side, 2.75f, b, 3.75f, d, DK);
                    Taper(s, c, c, side, 3.75f, d, 4.8f, d.To(tip, 0.84f), DP);
                    Taper(s, c, c, side, 2.68f, a.To(b, 0.89f, 0.03f), 2.84f, b.To(d, 0.09f, 0.03f), COPPER);
                    Taper(s, c, c, side, 3.66f, b.To(d, 0.91f, 0.03f), 3.82f, d.To(tip, 0.056f, 0.03f), COPPER);
                    Taper(s, c, c, side, 4.7f, d.To(tip, 0.76f, 0.025f), D, d.To(tip, 1f, 0.025f), LT);
                }
                break;
        }
    }

    /// <summary>
    /// The large laser's mount and body, its middle c up and across, its front at <paramref name="front"/>. In its sides: the lit crystal the beam is made in, the
    /// cells that fire it, what cools it; underneath, four mounts and a plug let into its own underside (owner, 23 Dec: "I still see part of a shelf under the laser").
    /// </summary>
    static void LargeBody(Sheet s, float W, float H, float c, float front)
    {
        s.Face("+z", "twin prongs, the emitter between");

        // Its mount: a plate over the whole back, its front edges cut as any device's that fills its block (Crimp), its sign and a bolt in each corner. In the back, three feeds meeting at a hub.
        const float plate = 0.3f;
        s.Coat = true;
        s.Hull(HOUSE, new[] { 0f, 1f }.SelectMany(u => new[] { 0f, 1f }.SelectMany(v => new[]
        {
            new Vector3(u * W, v * H, 0), new Vector3(u * W, v * H, plate - Crimp), new Vector3(u * W + (1 - 2 * u) * Crimp, v * H + (1 - 2 * v) * Crimp, plate),
        })).ToArray());
        s.Coat = false;
        s.Plane(0, 0, 0, W, H, plate);
        s.Warn(2.95f, c, 0.28f);
        Sheet.Rec feeds = s.On("-z", "three feeds to one hub").At(0, 0, 1, 0.7f).Hole(1.5f, 1.5f, 1.2f, 0.36f, HB, 24).Spokes(1.5f, 1.5f, 0.2f, 0.8f, 3, 0.24f, 0.24f, 0.16f, MathF.PI / 2, MID).Disc(1.5f, 1.5f, 0.36f, 0.24f, n: 12).Disc(1.5f, 1.5f, 0.15f, 0.3f, LT, 6);
        for (int i = 0; i < 3; i++)
        {
            float a = MathF.PI / 2 + MathF.Tau * i / 3, u = 1.5f + 0.78f * MathF.Cos(a), v = 1.5f + 0.78f * MathF.Sin(a);
            feeds.Disc(u, v, 0.34f, 0.2f, n: 12).Ring(u, v, 0.14f, 0.26f, 0.32f, LT, 6); // (a union's nut)
        }
        foreach (float u in new[] { 0.18f, 2.82f })
            foreach (float v in new[] { 0.18f, 2.82f })
            {
                s.Frustum(2, u, v, 0.1f, 0.1f, plate, 0.35f, MID, 8);
                s.Frustum(2, u, v, 0.055f, 0.055f, 0.35f, 0.4f, LT, 6);
            }
        Step(s, c, c, plate, (1.15f, 1.15f), 0.5f, (0.92f, 0.92f), DP);

        // Its body, its lit strip along the top.
        s.Coat = true; s.Box(c - 0.798f, 0.72f, 0.5f, c + 0.798f, 2.28f, front, HOUSE); s.Coat = false;
        Sheet.Side foot = s.On("-y", "four mounts round a plug").At(0.108f, 0.125f, 0.46f);
        foreach (float u in new[] { 0.55f, 2.45f }) foreach (float v in new[] { 0.5f, 2f }) foot.Hole(u, v, 0.32f, 0.16f, n: 16).Disc(u, v, 0.22f, 0.08f, MID, 12).Disc(u, v, 0.09f, 0.13f, LT, 6);
        Sheet.Rec plug = foot.Hole(1.5f, 1.25f, 0.46f, 0.2f, n: 16).Ring(1.5f, 1.25f, 0.32f, 0.4f, 0.17f, MID, 12);
        for (int i = 0; i < 6; i++) plug.Disc(1.5f + 0.19f * MathF.Cos(MathF.Tau * i / 6), 1.25f + 0.19f * MathF.Sin(MathF.Tau * i / 6), 0.055f, 0.12f, COPPER, 6);
        s.Tier(3, 1.56f, "+x");
        ModeLights(s, "+x", 0.9f, 1.2f);
        s.Rect("+y", 0.14f, 0.12f, 0.26f, 1.28f, VIO, true);

        // Left: the crystal between its flash lamps.
        Sheet.Rec bay = s.On("-x", "its crystal between flash lamps").At(-0.09f, -0.15f, 0.62f).Cut(0.4f, 0.5f, 2.15f, 2.5f, 0.36f, DP);
        foreach (float v in new[] { 0.86f, 2.14f }) bay.Rod(true, v, 0.2f, 0.11f, 0.5f, 2f, LT, n: 12).Rod(true, v, 0.2f, 0.17f, 0.4f, 0.6f, DK, n: 12).Rod(true, v, 0.2f, 0.17f, 1.94f, 2.15f, DK, n: 12);
        foreach (float u in new[] { 0.4f, 1.89f }) bay.Pad(u, 1.18f, u + 0.26f, 1.82f, 0.3f, MID);
        s.Moving = PartMotion.Pulse(3f);
        bay.Gem(VIO, true, Enumerable.Range(0, 6).SelectMany(i => new[] { 0.66f, 1.89f }.Select(u => (u, 1.5f + 0.2f * MathF.Cos(MathF.Tau * i / 6), 0.2f + 0.13f * MathF.Sin(MathF.Tau * i / 6)))).ToArray());
        s.Moving = null;

        // Right: three cells that fire it, under its mode lights.
        Sheet.Rec cells = s.On("+x", "the cells that fire it").At(0.03f, -0.1f, 0.55f).Cut(0.35f, 0.5f, 2.1f, 1.65f, 0.34f);
        foreach (float u in new[] { 0.68f, 1.25f, 1.82f }) cells.Rod(false, u, 0.26f, 0.22f, 0.6f, 1.45f, n: 12).Rod(false, u, 0.26f, 0.235f, 0.78f, 0.86f, COPPER, n: 12).Rod(false, u, 0.26f, 0.235f, 1.18f, 1.26f, COPPER, n: 12).Rod(false, u, 0.26f, 0.08f, 1.45f, 1.58f, LT, n: 8);
        cells.Pad(0.6f, 1.5f, 1.9f, 1.58f, 0.12f, COPPER);

        // Top: beside its strip, a radiator, its fins lengthwise between two headers.
        Sheet.Rec fins = s.On("+y", "a radiator, its two headers").At(0.185f, 0.1f, 0.5f).Cut(0.35f, 0.3f, 2.65f, 2.1f, 0.3f);
        for (int i = 0; i < 9; i++) fins.Pad(0.46f + i * 0.25f, 0.62f, 0.54f + i * 0.25f, 1.78f, 0.26f, MID);
        foreach (float v in new[] { 0.46f, 1.94f }) fins.Rod(true, v, 0.18f, 0.13f, 0.35f, 2.65f, LT, n: 8);
    }
}
